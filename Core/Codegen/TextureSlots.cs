using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P4b4c: which texture slot each Texture Sample node really uses, and which file feeds which slot.
	public class TextureSlotMap
	{
		// node id -> the slot the shader samples (every node of a type with a slot and a texture read)
		public Dictionary<string, int> SlotOf { get; } = new Dictionary<string, int>();
		// slot -> the file text stored in the nodes, only for slots a file feeds
		public SortedDictionary<int, string> FileOf { get; } = new SortedDictionary<int, string>();
		public List<string> Errors { get; } = new List<string>();
	}

	// The slot rule, in one place so the emitter, the preview and the editor agree. A node whose `file` is "none" keeps its manual `slot`. Nodes with a file
	// share one slot per distinct file (same text, ignoring case), handed out in node id order to the lowest free slot of 1 to 3 that no manual node uses
	// (slot 0 is the sprite). A fourth distinct file is an error naming the node. Every node counts, reachable or not, so the result never depends on wiring.
	public class TextureSlots
	{
		// Stored in a node that has no file. A text value cannot be empty (the node table check and the type checker need text), so this word means "no file".
		public const string NoFile = "none";

		private readonly NodeValueReader reader = new NodeValueReader();

		public bool HasFile(string text)
		{
			return !string.IsNullOrWhiteSpace(text) && !string.Equals(text.Trim(), NoFile, StringComparison.OrdinalIgnoreCase);
		}

		public TextureSlotMap Assign(GraphModel graph, NodeTable table)
		{
			TextureSlotMap map = new TextureSlotMap();
			List<GraphNode> samples = new List<GraphNode>();
			foreach (GraphNode node in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal)) {
				NodeDef def = node.Id == null ? null : table.Get(node.Type);
				if (def != null && def.Textures > 0 && def.Values.Any(v => v.Key == "slot"))
					samples.Add(node);
			}

			HashSet<int> taken = new HashSet<int>();
			foreach (GraphNode node in samples) {
				NodeDef def = table.Get(node.Type);
				if (HasFile(reader.Text(node, def, "file")))
					continue;
				List<float> numbers = reader.Numbers(node, def, "slot");
				int slot = numbers.Count > 0 ? (int)Math.Round(numbers[0]) : 0;
				map.SlotOf[node.Id] = slot;
				taken.Add(slot);
			}

			Dictionary<string, int> byFile = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			foreach (GraphNode node in samples) {
				NodeDef def = table.Get(node.Type);
				string file = reader.Text(node, def, "file").Trim();
				if (!HasFile(file))
					continue;
				if (!byFile.TryGetValue(file, out int slot)) {
					slot = 1;
					while (slot <= 3 && taken.Contains(slot))
						slot++;
					if (slot > 3) {
						map.Errors.Add("Texture Sample '" + node.Id + "': no free texture slot for " + file + " (slots 1 to 3 hold three different textures, slot 0 is the sprite).");
						slot = 1;
					}
					else {
						byFile[file] = slot;
						taken.Add(slot);
						map.FileOf[slot] = file;
					}
				}
				map.SlotOf[node.Id] = slot;
			}
			return map;
		}

		// What a node stores for a picked file: forward slashes, relative to the mod source folder when the file is inside it, otherwise the full path.
		public string Store(string fullPath, string root)
		{
			string full = Path.GetFullPath(fullPath);
			string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
			string text = full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) ? full.Substring(rootFull.Length) : full;
			return text.Replace('\\', '/');
		}

		// The reverse: a stored text to a full path on disk.
		public string Resolve(string stored, string root)
		{
			string native = stored.Trim().Replace('/', Path.DirectorySeparatorChar);
			return Path.IsPathRooted(native) ? native : Path.GetFullPath(Path.Combine(root, native));
		}
	}
}