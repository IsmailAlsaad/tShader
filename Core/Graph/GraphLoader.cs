using System;
using System.IO;
using Terraria.ModLoader;
using tShader.Core.Compile;

namespace tShader.Core.Graph
{
	// P2c: finds, reads and parses a graph file. Shared by "/tshader graph check" and "/tshader graph gen" (extracted from GraphCheck;
	// the messages are unchanged). A bare name means Graphs\<name>.json when that file exists (P4b4d), otherwise docs\TestGraphs\<name>.json;
	// anything with an extension is a path inside the mod
	// source folder. It does not validate: callers run GraphValidator, GraphTypeChecker or the emitter themselves.
	public class GraphLoadResult
	{
		// One line for the player when loading failed; null when Graph is set.
		public string Error { get; set; }
		public GraphModel Graph { get; set; }
		public string Root { get; set; }
		public string FullPath { get; set; }
		public string Raw { get; set; }
	}

	public class GraphLoader
	{
		// tag names the caller in client.log, for example "graph check".
		public GraphLoadResult Load(Mod mod, string name, string tag)
		{
			GraphLoadResult result = new GraphLoadResult();
			string folder = ModSourceFinder.Find(mod);
			if (folder == null) {
				result.Error = "Mod source folder not found (see client.log).";
				return result;
			}

			string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			string relative = name;
			if (!Path.HasExtension(name)) {
				GraphFolders folders = new GraphFolders();
				relative = folders.FileFor(name);
				if (!File.Exists(Path.GetFullPath(Path.Combine(root, relative))))
					relative = Path.Combine(folders.Tests, name + ".json");
			}
			string full = Path.GetFullPath(Path.Combine(root, relative));
			if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !full.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
				result.Error = "Pick a .json file inside the mod source folder.";
				return result;
			}
			if (!File.Exists(full)) {
				result.Error = "File not found: " + full;
				return result;
			}

			string raw;
			try {
				raw = File.ReadAllText(full);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				result.Error = "Could not read " + Path.GetFileName(full) + ": " + ex.Message;
				return result;
			}

			GraphModel graph = new GraphJson().FromJson(raw, out string error);
			if (graph == null) {
				mod.Logger.Warn("tShader " + tag + ": " + full + ": " + error);
				result.Error = "Graph unreadable: " + error;
				return result;
			}

			// P5b: a position that is NaN or infinite (a hand-edited file) would break drawing; every position is made finite and kept within +-1,000,000.
			Clean(graph);

			result.Graph = graph;
			result.Root = root;
			result.FullPath = full;
			result.Raw = raw;
			return result;
		}

		// Also used by the editor's Import (P5c), which reads a graph out of a .fx instead of a .json file.
		public void Clean(GraphModel graph)
		{
			foreach (GraphNode node in graph.Nodes) {
				node.X = CleanPosition(node.X);
				node.Y = CleanPosition(node.Y);
			}
		}

		private float CleanPosition(float value)
		{
			if (float.IsNaN(value) || float.IsInfinity(value))
				return 0f;
			return Math.Max(-1000000f, Math.Min(1000000f, value));
		}
	}
}