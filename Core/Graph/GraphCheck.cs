using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;

namespace tShader.Core.Graph
{
	// P2a dev tool behind "/tshader graph check <name>": loads a graph file, runs the structural checks and proves that
	// save/load is stable. A bare name means docs\TestGraphs\<name>.json; anything with an extension is a path inside the mod source folder.
	// Dev-tool rule: singleplayer only, and only when the mod source folder exists. Replies starting with "Graph OK" are shown green.
	public class GraphCheck
	{
		public string Run(Mod mod, string name)
		{
			if (!DevToolGuard.Allowed)
				return "tShader graph tools only run in singleplayer.";
			name = (name ?? "").Trim();
			if (name.Length == 0)
				return "Usage: /tshader graph check <name>  (loads docs\\TestGraphs\\<name>.json)";
			GraphLoadResult loaded = new GraphLoader().Load(mod, name, "graph check");
			if (loaded.Error != null)
				return loaded.Error;
			GraphModel graph = loaded.Graph;
			string full = loaded.FullPath;
			string raw = loaded.Raw;
			GraphJson json = new GraphJson();

			List<string> problems = new GraphValidator().Validate(graph);
			if (problems.Count > 0) {
				mod.Logger.Warn("tShader graph check: " + problems.Count + " problem(s) in " + full + ":\n" + string.Join("\n", problems));
				return "Graph has " + problems.Count + " problem(s): " + string.Join(" | ", problems.Take(4)) + (problems.Count > 4 ? " | ... (rest in client.log)" : "");
			}

			// P2b: checks that need the node table (value keys, ports, connection widths). Unknown node types are only warnings here.
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (table == null)
				return "Node table not loaded.";
			TypeCheckResult typed = new GraphTypeChecker().Check(graph, table);
			foreach (string warning in typed.Warnings)
				mod.Logger.Warn("tShader graph check: " + warning);
			if (typed.Errors.Count > 0) {
				mod.Logger.Warn("tShader graph check: " + typed.Errors.Count + " problem(s) in " + full + ":\n" + string.Join("\n", typed.Errors));
				return "Graph has " + typed.Errors.Count + " problem(s): " + string.Join(" | ", typed.Errors.Take(4)) + (typed.Errors.Count > 4 ? " | ... (rest in client.log)" : "") + (typed.Warnings.Count > 0 ? " (+" + typed.Warnings.Count + " warning(s))" : "");
			}

			// Stability: text -> model -> text must give the same text. "Canonical" only says whether the file on disk is already in that form.
			string first = json.ToJson(graph);
			GraphModel again = json.FromJson(first, out string error2);
			bool stable = again != null && json.ToJson(again) == first;
			bool canonical = raw.Replace("\r\n", "\n") == first;
			string summary = graph.Name + ", " + graph.Nodes.Count + " nodes, " + graph.Edges.Count + " edges. Save/load stable: " + (stable ? "yes" : "NO") + ". File already canonical: " + (canonical ? "yes" : "no") + "." + (typed.Warnings.Count > 0 ? " " + typed.Warnings.Count + " warning(s): " + string.Join(" | ", typed.Warnings.Take(2)) : "");
			mod.Logger.Info("tShader graph check: " + full + ": " + summary);
			return (stable ? "Graph OK: " : "Graph round-trip differs: ") + summary;
		}
	}
}
