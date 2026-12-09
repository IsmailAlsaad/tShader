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
	// P3: what Generate returns. Error is one line for the player (null on success); nothing was written when it is set.
	public class GenOutcome
	{
		public string Error;
		public EmitResult Emitted;
		public string FileName;
		public bool Unchanged;
		public string Summary = "";
		public string WarningsText = "";
	}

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
			string fileName = Path.GetFileNameWithoutExtension(loaded.FullPath) + ".fx";
			GenOutcome outcome = Generate(mod, loaded.Graph, loaded.Root, fileName);
			if (outcome.Error != null)
				return outcome.Error;

			// P2d: show the result. The watcher compiles the file (even when unchanged) and hot-swaps it into the on-screen quad.
			string watch = ModContent.GetInstance<ShaderWatcher>().Start(Path.Combine("Assets", "Generated", fileName));
			return "Generated " + outcome.Summary + outcome.WarningsText + (watch.StartsWith("Watching") ? " Compiling it now." : " " + watch);
		}

		// P5a: the first half of Generate, shared with the exporter: the node table, the template and the emitter, with the warnings and problems logged.
		// Returns null and sets error when the table or the template is missing; otherwise the result, with error set when the graph cannot be generated.
		// P6k1: probeId and probePort (both optional) make it a probe emit, see HlslEmitter.Emit.
		public EmitResult EmitFor(Mod mod, GraphModel graph, string root, string fileName, out string error, string probeId = null, string probePort = null)
		{
			error = null;
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (table == null) {
				error = "Node table not loaded.";
				return null;
			}

			string templatePath = Path.Combine(root, "Assets", "Templates", "SpriteQuad.fx");
			if (!File.Exists(templatePath)) {
				error = "Template not found: " + templatePath;
				return null;
			}
			string template;
			try {
				template = File.ReadAllText(templatePath);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				error = "Could not read the template: " + ex.Message;
				return null;
			}

			EmitResult emitted = new HlslEmitter().Emit(graph, table, template, probeId, probePort);
			string tag = probeId == null ? "tShader graph gen: " : "tShader probe: ";
			foreach (string warning in emitted.Warnings)
				mod.Logger.Warn(tag + warning);
			if (!emitted.Ok) {
				mod.Logger.Warn(tag + emitted.Errors.Count + " problem(s) in " + fileName + ", nothing written:\n" + string.Join("\n", emitted.Errors));
				error = (probeId == null ? "Cannot generate: " : "Cannot probe: ") + emitted.Errors.Count + " problem(s): " + string.Join(" | ", emitted.Errors.Take(4)) + (emitted.Errors.Count > 4 ? " | ... (rest in client.log)" : "") + (emitted.Warnings.Count > 0 ? " (+" + emitted.Warnings.Count + " warning(s))" : "");
			}
			return emitted;
		}

		// P3: the load-free half of Run, so the preview can generate from a graph it already holds. Writes Assets\Generated\<fileName> only when
		// the text changed; does not start the watcher. outcome.Error is set (and nothing is written) when the graph cannot be generated.
		public GenOutcome Generate(Mod mod, GraphModel graph, string root, string fileName)
		{
			GenOutcome outcome = new GenOutcome { FileName = fileName };
			EmitResult emitted = EmitFor(mod, graph, root, fileName, out string emitError);
			outcome.Emitted = emitted;
			if (emitError != null) {
				outcome.Error = emitError;
				return outcome;
			}

			string outPath = Path.Combine(root, "Assets", "Generated", fileName);
			try {
				outcome.Unchanged = File.Exists(outPath) && File.ReadAllText(outPath).Replace("\r\n", "\n") == emitted.Hlsl;
				if (!outcome.Unchanged) {
					Directory.CreateDirectory(Path.GetDirectoryName(outPath));
					File.WriteAllText(outPath, emitted.Hlsl, new UTF8Encoding(false));
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				outcome.Error = "Could not write " + outPath + ": " + ex.Message;
				return outcome;
			}

			outcome.Summary = "Assets\\Generated\\" + fileName + " (" + (outcome.Unchanged ? "unchanged" : "written") + "): " + emitted.NodesEmitted + " node(s), parameters: "
				+ (emitted.Parameters.Count == 0 ? "none" : string.Join(", ", emitted.Parameters)) + ", texture slots: "
				+ (emitted.Slots.Count == 0 ? "none" : string.Join(", ", emitted.Slots)) + ". Estimate " + emitted.Estimate.Describe() + ".";
			mod.Logger.Info("tShader graph gen: " + outcome.Summary);
			outcome.WarningsText = emitted.Warnings.Count == 0 ? "" : " " + emitted.Warnings.Count + " warning(s): " + string.Join(" | ", emitted.Warnings.Take(3)) + (emitted.Warnings.Count > 3 ? " | ... (rest in client.log)" : "");
			return outcome;
		}
	}
}