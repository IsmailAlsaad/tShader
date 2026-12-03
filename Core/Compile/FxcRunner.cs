using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using tShader.Common;

namespace tShader.Core.Compile
{
	public class FxcResult
	{
		public bool Ok;
		public bool MissingFxc;
		public string FxPath;
		public string FxcPath;
		public byte[] Bytes;
		public long Milliseconds;
		public List<string> Errors = new List<string>();
		public List<string> Warnings = new List<string>();
	}

	// Finds and runs fxc.exe (never bundled: it is Microsoft's binary). Compile() is safe to call off the main thread;
	// Report() touches chat and the clipboard, so call it on the main thread (Main.QueueMainThreadAction).
	public class FxcRunner : ModSystem
	{
		private bool missingReported;

		public string InstallCommand => "winget install Microsoft.WindowsSDK.10.0.22621";

		// Order: FxcPath from the client config, then the newest Windows Kits\10\bin\<version>\x64\fxc.exe.
		// Returns null and sets problem when none is found.
		public string FindFxc(out string problem)
		{
			problem = null;
			string configured = ModContent.GetInstance<TShaderConfig>()?.FxcPath?.Trim() ?? "";
			if (configured.Length > 0) {
				if (File.Exists(configured))
					return configured;
				problem = "Configured FxcPath not found: " + configured;
				return null;
			}

			string bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "bin");
			if (Directory.Exists(bin)) {
				Version bestVersion = null;
				string best = null;
				foreach (string dir in Directory.GetDirectories(bin)) {
					string exe = Path.Combine(dir, "x64", "fxc.exe");
					if (File.Exists(exe) && Version.TryParse(Path.GetFileName(dir), out Version v) && (bestVersion == null || v > bestVersion)) {
						bestVersion = v;
						best = exe;
					}
				}
				if (best != null)
					return best;
				string unversioned = Path.Combine(bin, "x64", "fxc.exe");
				if (File.Exists(unversioned))
					return unversioned;
			}

			problem = "fxc.exe not found in the Windows SDK folder.";
			return null;
		}

		// Compiles fxPath to a .fxc next to it (fx_2_0). Never throws. A failed compile leaves the old .fxc untouched.
		public FxcResult Compile(string fxPath)
		{
			FxcResult result = new FxcResult { FxPath = fxPath };
			if (!DevToolGuard.Allowed) {
				result.Errors.Add("tShader compile only runs in singleplayer.");
				return result;
			}
			if (!File.Exists(fxPath)) {
				result.Errors.Add("File not found: " + fxPath);
				return result;
			}
			string fxc = FindFxc(out string problem);
			if (fxc == null) {
				result.MissingFxc = true;
				result.Errors.Add(problem);
				return result;
			}

			string outPath = Path.ChangeExtension(fxPath, ".fxc");
			string tmpPath = outPath + ".tmp";
			Stopwatch watch = Stopwatch.StartNew();
			try {
				// Two attempts: an editor may still hold the .fx open while saving.
				for (int attempt = 0; attempt < 2; attempt++) {
					result.Errors.Clear();
					result.Warnings.Clear();
					RunFxc(fxc, fxPath, tmpPath, result);
					if (result.Ok)
						break;
					if (attempt == 0)
						Thread.Sleep(200);
				}
				if (result.Ok) {
					File.Copy(tmpPath, outPath, true);
					result.FxcPath = outPath;
					result.Bytes = File.ReadAllBytes(outPath);
				}
			}
			catch (Exception e) {
				result.Ok = false;
				result.Errors.Add(e.GetType().Name + ": " + e.Message);
			}
			finally {
				try {
					if (File.Exists(tmpPath))
						File.Delete(tmpPath);
				}
				catch { }
			}
			result.Milliseconds = watch.ElapsedMilliseconds;
			return result;
		}

		private void RunFxc(string fxc, string fxPath, string outPath, FxcResult result)
		{
			string workDir = Path.GetDirectoryName(fxPath);
			ProcessStartInfo info = new ProcessStartInfo(fxc, "/T fx_2_0 \"" + fxPath + "\" /Fo \"" + outPath + "\"") {
				WorkingDirectory = workDir,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			using (Process process = Process.Start(info)) {
				Task<string> stdout = process.StandardOutput.ReadToEndAsync();
				Task<string> stderr = process.StandardError.ReadToEndAsync();
				if (!process.WaitForExit(10000)) {
					try { process.Kill(); } catch { }
					result.Errors.Add("fxc timed out after 10 s.");
					return;
				}
				process.WaitForExit();
				ParseOutput(stdout.Result + "\n" + stderr.Result, workDir, result);
				result.Ok = process.ExitCode == 0 && File.Exists(outPath);
				if (!result.Ok && result.Errors.Count == 0)
					result.Errors.Add("fxc failed (exit code " + process.ExitCode + ").");
			}
		}

		// Splits fxc output into errors and warnings. X4717 (effects deprecated) is expected and dropped.
		private void ParseOutput(string text, string workDir, FxcResult result)
		{
			foreach (string raw in text.Split('\n')) {
				string line = raw.Trim();
				if (line.Length == 0 || line.Contains("X4717"))
					continue;
				line = line.Replace(workDir + Path.DirectorySeparatorChar, "");
				if (line.Contains(": error "))
					result.Errors.Add(line);
				else if (line.Contains(": warning "))
					result.Warnings.Add(line);
			}
		}

		// Main thread only. Writes chat and client.log. The missing-fxc message (with the install command on the
		// clipboard) is shown once per session; later misses only log.
		public void Report(FxcResult result, string label)
		{
			if (result.MissingFxc) {
				ReportMissing(result);
				return;
			}

			if (result.Ok) {
				missingReported = false;
				string warn = result.Warnings.Count > 0 ? ", " + result.Warnings.Count + " warning(s)" : "";
				Mod.Logger.Info("tShader: compiled " + label + " in " + result.Milliseconds + " ms" + warn);
				foreach (string w in result.Warnings)
					Mod.Logger.Info("tShader: " + w);
				Main.NewText("tShader: compiled " + label + " (" + result.Milliseconds + " ms" + warn + ")", Color.LightGreen);
				return;
			}

			Mod.Logger.Error("tShader: compile failed for " + label + ":\n" + string.Join("\n", result.Errors));
			Main.NewText("tShader: compile failed: " + label, Color.OrangeRed);
			int shown = Math.Min(result.Errors.Count, 6);
			for (int i = 0; i < shown; i++)
				Main.NewText("  " + result.Errors[i], Color.OrangeRed);
			if (result.Errors.Count > shown)
				Main.NewText("  (+" + (result.Errors.Count - shown) + " more, see client.log)", Color.OrangeRed);
		}

		private void ReportMissing(FxcResult result)
		{
			string reason = result.Errors.Count > 0 ? result.Errors[0] : "fxc.exe not found.";
			if (missingReported) {
				Mod.Logger.Info("tShader: fxc still missing: " + reason);
				return;
			}
			missingReported = true;

			Mod.Logger.Warn("tShader: " + reason + " Install it with: " + InstallCommand);
			Main.NewText("tShader: " + reason, Color.OrangeRed);
			Main.NewText("Run this in a terminal to install it (or set FxcPath in the tShader config):", Color.OrangeRed);
			Main.NewText(InstallCommand, Color.Yellow);
			try {
				ReLogic.OS.Platform.Get<ReLogic.OS.IClipboard>().Value = InstallCommand;
				Main.NewText("(copied to the clipboard)", Color.LightGray);
			}
			catch (Exception e) {
				Mod.Logger.Warn("tShader: could not copy to the clipboard: " + e.Message);
			}
		}
	}
}