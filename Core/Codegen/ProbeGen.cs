using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Terraria;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Compile;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P6k1 dev tool behind "/tshader probe <graph> <nodeId> [port]": loads a graph like "graph gen" does (Graphs\ first, then docs\TestGraphs), emits the
	// probe of that node (the graph cut at the node, see HlslEmitter.Emit) and writes <graph>_<nodeId>_<Port>.fx into GraphFolders.ProbeFolder, only when the
	// text changed. The reply gives the node count, the instruction estimate and the warnings; fxc then runs on a background thread and the result is
	// posted in chat when it finishes, so a slow compile never freezes the game. Without [port] the node's first output is probed.
	// Dev-tool rule: singleplayer only. Replies starting with "Probe" are shown green.
	public class ProbeGen
	{
		public string Run(Mod mod, string[] args)
		{
			if (!DevToolGuard.Allowed)
				return "tShader graph tools only run in singleplayer.";
			if (args == null || args.Length < 2)
				return "Usage: /tshader probe <graph> <nodeId> [port]  (writes the graph cut at that node to the probe folder and compiles it with fxc)";
			string nodeId = args[1];
			string port = args.Length > 2 ? args[2] : null;

			GraphLoadResult loaded = new GraphLoader().Load(mod, args[0], "probe");
			if (loaded.Error != null)
				return loaded.Error;
			string graphName = Path.GetFileNameWithoutExtension(loaded.FullPath);

			EmitResult emitted = new GraphGen().EmitFor(mod, loaded.Graph, loaded.Root, graphName + "_" + nodeId + ".fx", out string emitError, nodeId, port);
			if (emitError != null)
				return emitError;

			string fileName = graphName + "_" + nodeId + "_" + emitted.ProbePort + ".fx";
			string folder = new GraphFolders().ProbeFolder;
			string path = Path.Combine(folder, fileName);
			bool unchanged;
			try {
				unchanged = File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == emitted.Hlsl;
				if (!unchanged) {
					Directory.CreateDirectory(folder);
					File.WriteAllText(path, emitted.Hlsl, new UTF8Encoding(false));
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				return "Could not write " + path + ": " + ex.Message;
			}

			string shown = nodeId + "." + emitted.ProbePort + " (" + (emitted.ProbeWidth == 1 ? "float" : "float" + emitted.ProbeWidth) + ")";
			string summary = "Probe " + shown + " of " + graphName + ": " + path + " (" + (unchanged ? "unchanged" : "written") + "): " + emitted.NodesEmitted + " node(s), parameters: "
				+ (emitted.Parameters.Count == 0 ? "none" : string.Join(", ", emitted.Parameters)) + ", texture slots: "
				+ (emitted.Slots.Count == 0 ? "none" : string.Join(", ", emitted.Slots)) + ". Estimate " + emitted.Estimate.Describe() + ".";
			mod.Logger.Info("tShader probe: " + summary);
			string warnings = emitted.Warnings.Count == 0 ? "" : " " + emitted.Warnings.Count + " warning(s): " + string.Join(" | ", emitted.Warnings.Take(3)) + (emitted.Warnings.Count > 3 ? " | ... (rest in client.log)" : "");

			// fxc off the main thread (same guard as the compile watcher); the result comes back through the main thread like a watcher compile.
			FxcRunner runner = ModContent.GetInstance<FxcRunner>();
			CrashGuard guard = ModContent.GetInstance<ShaderWatcher>().Guard;
			Task.Run(() => {
				guard.Safe(mod, () => {
					FxcResult compiled = runner.Compile(path);
					Main.QueueMainThreadAction(() => guard.Safe(mod, () => runner.Report(compiled, fileName)));
				});
			});
			return summary + warnings + " Compiling it with fxc in the background; the result follows in chat.";
		}
	}
}