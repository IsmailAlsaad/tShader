using System;
using System.IO;
using System.Linq;
using System.Text;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Compile;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P2c dev tool behind "/tshader graph gen <name>": loads a graph, generates the HLSL from Assets\Templates\SpriteQuad.fx and writes
	// Assets\Generated\<name>.fx (no BOM, LF). It does not compile (P2d starts the watcher). Nothing is written when the graph has errors,
	// and an identical file is left alone so a repeated run does not trigger a recompile. The full report goes to client.log.
	// Dev-tool rule: singleplayer only, and only when the mod source folder exists. Replies starting with "Generated" are shown green.
	public class GraphGen
	{
		public string Run(Mod mod, string name)
		{
			if (!DevToolGuard.Allowed)
				return "tShader graph tools only run in singleplayer.";
			name = (name ?? "").Trim();
			if (name.Length == 0)
				return "Usage: /tshader graph gen <name>  (reads docs\\TestGraphs\\<name>.json, writes Assets\\Generated\\<name>.fx)";

			GraphLoadResult loaded = new GraphLoader().Load(mod, name, "graph gen");
			if (loaded.Error != null)
				return loaded.Error;
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (table == null)
				return "Node table not loaded.";

			string templatePath = Path.Combine(loaded.Root, "Assets", "Templates", "SpriteQuad.fx");
			if (!File.Exists(templatePath))
				return "Template not found: " + templatePath;
			string template;
			try {
				template = File.ReadAllText(templatePath);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				return "Could not read the template: " + ex.Message;
			}

			EmitResult emitted = new HlslEmitter().Emit(loaded.Graph, table, template);
			foreach (string warning in emitted.Warnings)
				mod.Logger.Warn("tShader graph gen: " + warning);
			if (!emitted.Ok) {
				mod.Logger.Warn("tShader graph gen: " + emitted.Errors.Count + " problem(s) in " + loaded.FullPath + ", nothing written:\n" + string.Join("\n", emitted.Errors));
				return "Cannot generate: " + emitted.Errors.Count + " problem(s): " + string.Join(" | ", emitted.Errors.Take(4)) + (emitted.Errors.Count > 4 ? " | ... (rest in client.log)" : "") + (emitted.Warnings.Count > 0 ? " (+" + emitted.Warnings.Count + " warning(s))" : "");
			}

			string fileName = Path.GetFileNameWithoutExtension(loaded.FullPath) + ".fx";
			string outPath = Path.Combine(loaded.Root, "Assets", "Generated", fileName);
			bool unchanged;
			try {
				unchanged = File.Exists(outPath) && File.ReadAllText(outPath).Replace("\r\n", "\n") == emitted.Hlsl;
				if (!unchanged) {
					Directory.CreateDirectory(Path.GetDirectoryName(outPath));
					File.WriteAllText(outPath, emitted.Hlsl, new UTF8Encoding(false));
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				return "Could not write " + outPath + ": " + ex.Message;
			}

			string summary = "Assets\\Generated\\" + fileName + " (" + (unchanged ? "unchanged" : "written") + "): " + emitted.NodesEmitted + " node(s), parameters: "
				+ (emitted.Parameters.Count == 0 ? "none" : string.Join(", ", emitted.Parameters)) + ", texture slots: "
				+ (emitted.Slots.Count == 0 ? "none" : string.Join(", ", emitted.Slots)) + ". Estimate " + emitted.Estimate.Describe() + ".";
			mod.Logger.Info("tShader graph gen: " + summary);
			string warnings = emitted.Warnings.Count == 0 ? "" : " " + emitted.Warnings.Count + " warning(s): " + string.Join(" | ", emitted.Warnings.Take(3)) + (emitted.Warnings.Count > 3 ? " | ... (rest in client.log)" : "");
			// P2d: show the result. The watcher compiles the file (even when unchanged) and hot-swaps it into the on-screen quad.
			string watch = ModContent.GetInstance<ShaderWatcher>().Start(Path.Combine("Assets", "Generated", fileName));
			return "Generated " + summary + warnings + (watch.StartsWith("Watching") ? " Compiling it now." : " " + watch);
		}
	}
}