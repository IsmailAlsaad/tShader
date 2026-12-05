using System;
using System.IO;
using System.Linq;
using System.Text;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;
using tShader.Core.Graph;

namespace tShader.Core.Export
{
	// P5a: what Export returns. Error is one line for the player (null on success).
	public class ExportOutcome
	{
		public string Error;
		public string Summary = "";
	}

	// P5a: writes a graph into the target mod's source folder (TShaderConfig.TargetModFolder): <Name>.fx, the compiled <Name>.fxc and the C# stub
	// <Name>Shader.cs, all under ExportSubfolder. The files do not depend on tShader. A file that tShader did not write (no marker in it) is never
	// overwritten. Dev-tool rule: singleplayer only. Nothing is written when the graph cannot be generated or the target is not usable;
	// when fxc fails the .fx stays (so the error can be looked at) and the stub is not written.
	public class ModExporter
	{
		// outputFolder (P5a3): the mod's root folder picked in the editor; null = the TargetModFolder / ExportSubfolder config (the command).
		public ExportOutcome Export(Mod mod, GraphModel graph, string root, string name, string outputFolder = null)
		{
			ExportOutcome outcome = new ExportOutcome();
			try {
				outcome.Error = Run(mod, graph, root, name, outputFolder, outcome);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) {
				mod.Logger.Warn("tShader export failed: " + ex);
				outcome.Error = "Export failed: " + ex.Message;
			}
			return outcome;
		}

		private string Run(Mod mod, GraphModel graph, string root, string name, string outputFolder, ExportOutcome outcome)
		{
			if (!DevToolGuard.Allowed)
				return "tShader export only runs in singleplayer.";
			if (graph == null)
				return "No graph is open.";
			TShaderConfig config = ModContent.GetInstance<TShaderConfig>();
			string configured = config?.TargetModFolder?.Trim() ?? "";
			bool picked = !string.IsNullOrWhiteSpace(outputFolder);
			if (!picked && configured.Length == 0)
				return "Click Export and select the Mod's root folder, or set TargetModFolder in the tShader config (Mod Config) for the command.";

			char[] separators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
			string target;
			string[] parts;
			if (picked) {
				// P5a3: the picked folder is the mod's root folder (the one with build.txt). The shader goes to Assets\Shaders in it; a missing folder is created.
				target = Path.GetFullPath(outputFolder.Trim()).TrimEnd(separators);
				if (!Directory.Exists(target) || !File.Exists(Path.Combine(target, "build.txt")))
					return "Select the Mod's root folder (the one with build.txt). There is no build.txt in " + target;
				string assets = ChildFolder(target, "Assets");
				parts = new[] { assets, ChildFolder(Path.Combine(target, assets), "Shaders") };
			}
			else {
				target = Path.GetFullPath(configured).TrimEnd(separators);
				if (!Directory.Exists(target) || !File.Exists(Path.Combine(target, "build.txt")))
					return "TargetModFolder must be a mod source folder (the one with build.txt): " + target;
				parts = (config.ExportSubfolder ?? "").Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToArray();
				if (parts.Length == 0)
					parts = new[] { "Assets", "Shaders" };
			}
			if (string.Equals(target, Path.GetFullPath(root).TrimEnd(separators), StringComparison.OrdinalIgnoreCase))
				return "That is tShader's own folder: choose the mod that will use the shader.";
			string modName = Path.GetFileName(target);
			if (!NameRules.IsIdentifier(modName, true))
				return "The folder name '" + modName + "' is not a mod name (letters, digits and _, starting with a letter), so the asset path of the shader cannot be written.";

			foreach (string part in parts) {
				if (part.Length == 0 || !part.All(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-'))
					return "The export folder inside the mod must use only letters, digits, - and _ in each folder name (it becomes the asset path). Not allowed: '" + part + "'.";
			}
			string subfolder = string.Join("\\", parts);
			string shownFolder = subfolder.Length == 0 ? modName : modName + "\\" + subfolder;

			if (!NameRules.IsIdentifier(name, true))
				return "Name the graph first (Save As): letters, digits and _, starting with a letter. The name now is '" + name + "'.";
			string className = name + "Shader";
			string ns = (config.StubNamespace ?? "").Trim();
			if (ns.Length == 0)
				ns = modName + ".Shaders";
			if (!ns.Split('.').All(p => NameRules.IsIdentifier(p, true)))
				return "StubNamespace '" + ns + "' is not a namespace (parts of letters, digits and _, separated by dots).";

			// The HLSL, with the graph embedded. The embedded copy must read back identical, or nothing is written.
			EmitResult emitted = new GraphGen().EmitFor(mod, graph, root, name + ".fx", out string emitError);
			if (emitError != null)
				return emitError;
			GraphEmbed embed = new GraphEmbed();
			GraphModel readBack = embed.Extract(emitted.Hlsl, out string embedError);
			GraphJson json = new GraphJson();
			if (readBack == null)
				return "Export stopped, nothing written: the embedded graph cannot be read back (" + embedError + ").";
			if (json.ToJson(readBack) != json.ToJson(graph))
				return "Export stopped, nothing written: the embedded graph does not match the graph (a bug, please report it).";

			StubWriter writer = new StubWriter();
			string stub = writer.Write(ns, className, graph.Name, string.Join("/", new[] { modName }.Concat(parts).Concat(new[] { name })), emitted);
			string folder = Path.Combine(target, Path.Combine(parts));
			string fxPath = Path.Combine(folder, name + ".fx");
			string stubPath = Path.Combine(folder, className + ".cs");
			string blocked = NotOurs(fxPath, embed.BeginMarker, target) ?? NotOurs(stubPath, writer.StubMarker, target);
			if (blocked != null)
				return blocked;

			Directory.CreateDirectory(folder);
			bool fxSame = File.Exists(fxPath) && File.ReadAllText(fxPath).Replace("\r\n", "\n") == emitted.Hlsl;
			if (!fxSame)
				File.WriteAllText(fxPath, emitted.Hlsl, new UTF8Encoding(false));

			FxcRunner fxc = ModContent.GetInstance<FxcRunner>();
			FxcResult compiled = fxc.Compile(fxPath);
			fxc.Report(compiled, name + ".fx (export)");
			if (!compiled.Ok)
				return "Export stopped: fxc could not compile " + name + ".fx (" + (compiled.Errors.Count > 0 ? compiled.Errors[0] : "no details") + "). The .fx is in " + shownFolder + "; the stub was not written.";

			string stubText = stub.Replace("\n", "\r\n");
			bool stubSame = File.Exists(stubPath) && File.ReadAllText(stubPath) == stubText;
			if (!stubSame)
				File.WriteAllText(stubPath, stubText, new UTF8Encoding(true));

			string note = "";
			try {
				string buildText = File.ReadAllText(Path.Combine(target, "build.txt"));
				if (!buildText.Contains("*.fx"))
					note = " Warning: the target build.txt buildIgnore has no *.fx, so the source .fx would ship in the mod.";
			}
			catch (IOException) { }
			outcome.Summary = "Exported " + name + " to " + shownFolder + ": " + name + ".fx (" + (fxSame ? "unchanged" : "written") + "), " + name + ".fxc ("
				+ compiled.Milliseconds + " ms), " + className + ".cs (" + (stubSame ? "unchanged" : "written") + "). Parameters: "
				+ (emitted.Parameters.Count == 0 ? "none" : string.Join(", ", emitted.Parameters)) + ". Estimate " + emitted.Estimate.Describe() + "."
				+ (emitted.Warnings.Count > 0 ? " " + emitted.Warnings.Count + " warning(s) (see client.log)." : "") + note;
			mod.Logger.Info("tShader export: " + outcome.Summary);
			return null;
		}

		// The existing subfolder of parent called name (any capitalization), or name itself when there is none yet.
		private string ChildFolder(string parent, string name)
		{
			if (!Directory.Exists(parent))
				return name;
			foreach (string dir in Directory.GetDirectories(parent)) {
				string found = Path.GetFileName(dir);
				if (string.Equals(found, name, StringComparison.OrdinalIgnoreCase))
					return found;
			}
			return name;
		}

		// null when the file does not exist or carries tShader's marker; otherwise the reason it must not be overwritten.
		private string NotOurs(string path, string marker, string target)
		{
			if (!File.Exists(path))
				return null;
			if (File.ReadAllText(path).Contains(marker))
				return null;
			return "Not overwriting " + path.Substring(target.Length + 1) + ": tShader did not write it. Move it away, or save the graph under another name.";
		}
	}
}