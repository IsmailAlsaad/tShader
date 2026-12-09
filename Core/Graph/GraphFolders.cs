using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace tShader.Core.Graph
{
	// P4b4d: one saved or test graph file offered by the editor's Open list.
	public class GraphFileEntry
	{
		public string Name { get; set; }
		// Path relative to the mod source folder, with backslashes. It has an extension, so GraphLoader reads it as a path.
		public string RelativePath { get; set; }
		public bool IsTest { get; set; }
	}

	// P4b4d: where graphs live and what a graph file may be called. Saved graphs go to Graphs\ (the editor never writes to docs\TestGraphs,
	// which holds the hand-written test graphs). Graphs\ is in buildIgnore, so it never ships in the mod.
	public class GraphFolders
	{
		public string Saved => "Graphs";
		public string Tests => Path.Combine("docs", "TestGraphs");

		// P6k1: where probe shaders (/tshader probe) are written and compiled. Absolute, in the system temp folder: the repo sits under OneDrive and repeated writes
		// should not sync. It is never the target mod's folder and never exported.
		public string ProbeFolder => Path.Combine(Path.GetTempPath(), "tShader", "Probes");

		// Graphs\<name>.json, relative to the mod source folder.
		public string FileFor(string name)
		{
			return Path.Combine(Saved, name + ".json");
		}

		// What the player typed, as a name: trimmed, and a typed ".json" is dropped.
		public string Clean(string text)
		{
			string name = (text ?? "").Trim();
			if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
				name = name.Substring(0, name.Length - 5).TrimEnd();
			return name;
		}

		// null when the name can be a file name here: letters, digits, - and _ only (so "/tshader editor open <name>" works without quotes).
		public string NameProblem(string name)
		{
			if (string.IsNullOrEmpty(name))
				return "Type a name.";
			foreach (char ch in name) {
				if (!char.IsLetterOrDigit(ch) && ch != '_' && ch != '-')
					return "Use letters, digits, - and _ only.";
			}
			string upper = name.ToUpperInvariant();
			bool numbered = name.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && char.IsDigit(name[3]);
			if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" || numbered)
				return "Windows does not allow that file name.";
			return null;
		}

		// Saved graphs (newest first), then the test graphs (by name). A folder that is missing or unreadable just contributes nothing.
		public List<GraphFileEntry> List(string root)
		{
			List<GraphFileEntry> files = new List<GraphFileEntry>();
			try {
				string savedDir = Path.Combine(root, Saved);
				if (Directory.Exists(savedDir)) {
					foreach (string path in Directory.GetFiles(savedDir, "*.json").OrderByDescending(p => File.GetLastWriteTimeUtc(p)))
						files.Add(Entry(path, Saved, false));
				}
				string testDir = Path.Combine(root, Tests);
				if (Directory.Exists(testDir)) {
					foreach (string path in Directory.GetFiles(testDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
						files.Add(Entry(path, Tests, true));
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				// the list is only a convenience: show what was read so far
			}
			return files;
		}

		private GraphFileEntry Entry(string path, string folder, bool test)
		{
			string file = Path.GetFileName(path);
			return new GraphFileEntry { Name = Path.GetFileNameWithoutExtension(file), RelativePath = Path.Combine(folder, file), IsTest = test };
		}
	}
}