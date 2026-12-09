using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;
using tShader.Editor;
using tShader.Preview;

namespace tShader.Core.Compile
{
	// P1c: watches <mod source>\Assets for *.fx saves, recompiles off the main thread (debounced), reports in chat
	// and client.log, and hot-swaps the result into the one effect being displayed. A failed compile keeps the old shader.
	// Dev-tool rule: singleplayer only; events are ignored (and the draw is skipped) outside singleplayer.
	// The quad drawn here is a stand-in; the P3 preview panel replaces it.
	public class ShaderWatcher : ModSystem
	{
		private FileSystemWatcher watcher;
		private System.Threading.Timer timer;
		private object pendingLock = new object();
		private object compileLock = new object();
		private HashSet<string> pending = new HashSet<string>();
		private ShaderHelper helper = new ShaderHelper();
		private FxcRunner runner;
		private string watchedFx;
		private string activeLabel = "";

		// P3: read by the preview panel. Helper is the effect being displayed; Status is the last compile result of that file.
		public ShaderHelper Helper => helper;
		public string WatchedFx => watchedFx;
		public string Label => activeLabel;
		public string Status { get; private set; } = "";

		// relativePath is relative to the mod source folder and must be an .fx inside its Assets folder.
		public string Start(string relativePath)
		{
			if (!DevToolGuard.Allowed)
				return "tShader watch only runs in singleplayer.";
			string folder = ModSourceFinder.Find(Mod);
			if (folder == null)
				return "Mod source folder not found (see client.log).";

			if (string.IsNullOrWhiteSpace(relativePath))
				relativePath = Path.Combine("Assets", "Effects", "TestSpike.fx");
			string assets = Path.GetFullPath(Path.Combine(folder, "Assets"));
			string full = Path.GetFullPath(Path.Combine(folder, relativePath.Trim()));
			if (!full.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !full.EndsWith(".fx", StringComparison.OrdinalIgnoreCase))
				return "Pick an .fx file inside the Assets folder of the mod source.";
			if (!File.Exists(full))
				return "File not found: " + full;

			Stop();
			runner = ModContent.GetInstance<FxcRunner>();
			watchedFx = full;
			activeLabel = "waiting for first compile";

			timer = new System.Threading.Timer(OnTimer, null, Timeout.Infinite, Timeout.Infinite);
			watcher = new FileSystemWatcher(assets, "*.fx") {
				IncludeSubdirectories = true,
				NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
			};
			watcher.Changed += (s, e) => QueueCompile(e.FullPath);
			watcher.Created += (s, e) => QueueCompile(e.FullPath);
			watcher.Renamed += (s, e) => QueueCompile(e.FullPath);
			watcher.Error += (s, e) => Mod.Logger.Warn("tShader: file watcher error: " + e.GetException().Message);
			watcher.EnableRaisingEvents = true;

			Mod.Logger.Info("tShader: watching " + assets + " (displaying " + full + ")");
			Status = "compiling...";
			ModContent.GetInstance<PreviewSystem>()?.Show();
			QueueCompile(full);
			return "Watching " + Path.GetFileName(full) + ". Save any .fx in Assets to recompile it.";
		}

		public string Stop()
		{
			if (watcher == null && watchedFx == null)
				return "Not watching.";
			if (watcher != null) {
				watcher.EnableRaisingEvents = false;
				watcher.Dispose();
				watcher = null;
			}
			lock (pendingLock) {
				timer?.Dispose();
				timer = null;
				pending.Clear();
			}
			watchedFx = null;
			activeLabel = "";
			Status = "";
			helper.Unload();
			ModContent.GetInstance<PreviewSystem>()?.Hide();
			Mod.Logger.Info("tShader: stopped watching.");
			return "Stopped watching.";
		}

		// P5b: keeps an exception in a background callback from killing the game (an unhandled exception on a thread pool thread does that).
		public readonly CrashGuard Guard = new CrashGuard("compile watcher");

		// Called from the watcher's thread. Collects paths and restarts the 300 ms debounce.
		private void QueueCompile(string path)
		{
			Guard.Safe(Mod, () => QueueCompileCore(path));
		}

		private void QueueCompileCore(string path)
		{
			if (!path.EndsWith(".fx", StringComparison.OrdinalIgnoreCase) || !DevToolGuard.Allowed)
				return;
			lock (pendingLock) {
				if (timer == null)
					return;
				pending.Add(path);
				try {
					timer.Change(300, Timeout.Infinite);
				}
				catch (ObjectDisposedException) { }
			}
		}

		// Thread pool thread. Compiles run one at a time; results go back to the main thread.
		private void OnTimer(object state)
		{
			Guard.Safe(Mod, OnTimerCore);
		}

		private void OnTimerCore()
		{
			string[] paths;
			lock (pendingLock) {
				paths = pending.ToArray();
				pending.Clear();
			}
			FxcRunner fxcRunner = runner;
			if (fxcRunner == null)
				return;
			lock (compileLock) {
				foreach (string path in paths) {
					FxcResult result = fxcRunner.Compile(path);
					string compiledPath = path;
					Main.QueueMainThreadAction(() => Guard.Safe(Mod, () => OnCompiled(compiledPath, result)));
				}
			}
		}

		private void OnCompiled(string path, FxcResult result)
		{
			if (watchedFx == null)
				return;
			string name = Path.GetFileName(path);
			runner.Report(result, name);
			bool displayed = string.Equals(path, watchedFx, StringComparison.OrdinalIgnoreCase);
			if (displayed)
				ModContent.GetInstance<UiSound>()?.Play(result.Ok ? UiSoundKind.Success : UiSoundKind.Fail);
			if (displayed)
				Status = result.Ok ? "compiled in " + result.Milliseconds + " ms" : "compile FAILED, old shader kept: " + (result.Errors.Count > 0 ? result.Errors[0] : "unknown error");
			if (!result.Ok || !displayed)
				return;

			if (helper.LoadFromBytes(result.Bytes, out string error))
				activeLabel = name + " (live)";
			else {
				Mod.Logger.Error("tShader: loading compiled " + name + " failed: " + error);
				Main.NewText("tShader: load failed (old shader kept): " + error, Color.OrangeRed);
				Status = "load failed, old shader kept: " + error;
			}
		}

		public override void Unload()
		{
			Stop();
		}

		// The P1c stand-in quad is gone: the P3 preview panel (Preview/PreviewPanel.cs) draws the watched effect.
	}

	public class TShaderCommand : ModCommand
	{
		public override string Command => "tshader";
		public override CommandType Type => CommandType.Chat;
		public override string Usage => "/tshader watch [file under Assets] | /tshader watch off | /tshader graph check <name> | /tshader graph gen <name> | /tshader preview [<graph> | off | tex <slot> <name or png path>] | /tshader editor [<graph> | new | save [name] | export | throw draw/trip/preview/timer/command] | /tshader probe <graph> <nodeId> [port] | /tshader nodes";
		public override string Description => "tShader dev tool: recompile .fx on save and show the result on screen.";

		public override void Action(CommandCaller caller, string input, string[] args)
		{
			try {
				RunCommandBody(caller, input, args);
			}
			catch (Exception e) {
				Mod.Logger.Error("tShader command failed: " + e);
				caller.Reply("tShader: that command failed (" + e.GetType().Name + ": " + e.Message + "). See client.log.", Color.OrangeRed);
			}
		}

		private void RunCommandBody(CommandCaller caller, string input, string[] args)
		{
			ShaderWatcher watcher = ModContent.GetInstance<ShaderWatcher>();
			string reply;
			if (args.Length > 0 && args[0].ToLowerInvariant() == "watch") {
				if (args.Length > 1 && args[1].ToLowerInvariant() == "off")
					reply = watcher.Stop();
				else
					reply = watcher.Start(string.Join(" ", args.Skip(1)));
			}
			else if (args.Length > 1 && args[0].ToLowerInvariant() == "graph" && args[1].ToLowerInvariant() == "check")
				reply = new GraphCheck().Run(Mod, string.Join(" ", args.Skip(2)));
			else if (args.Length > 1 && args[0].ToLowerInvariant() == "graph" && args[1].ToLowerInvariant() == "gen")
				reply = new GraphGen().Run(Mod, string.Join(" ", args.Skip(2)));
			else if (args.Length > 0 && args[0].ToLowerInvariant() == "preview")
				reply = ModContent.GetInstance<PreviewSystem>().RunCommand(args.Skip(1).ToArray());
			else if (args.Length > 0 && args[0].ToLowerInvariant() == "editor")
				reply = ModContent.GetInstance<EditorSystem>().RunCommand(args.Skip(1).ToArray());
			else if (args.Length > 0 && args[0].ToLowerInvariant() == "probe")
				reply = new ProbeGen().Run(Mod, args.Skip(1).ToArray());
			else if (args.Length > 0 && args[0].ToLowerInvariant() == "nodes")
				reply = ModContent.GetInstance<NodeTableSystem>().Describe();
			else
				reply = "Usage: " + Usage;
			bool good = reply.StartsWith("Watching") || reply.StartsWith("Stopped") || reply.StartsWith("Not watching") || reply.StartsWith("Graph OK") || reply.StartsWith("Node table OK") || reply.StartsWith("Generated") || reply.StartsWith("Preview") || reply.StartsWith("Editor") || reply.StartsWith("Probe");
			caller.Reply(reply, good ? Color.LightGreen : Color.OrangeRed);
		}
	}
}