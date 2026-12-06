using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4a2: what the editor does to the graph, with no drawing and no input: connect, delete, add. The rules that decide whether a wire is
	// allowed live here and in PortRules (shared with the generator), so the panel only asks.
	public class GraphEditing
	{
		private readonly NodeValueReader reader = new NodeValueReader();

		public GraphEdge EdgeInto(GraphModel graph, string nodeId, string portName)
		{
			return graph.Edges.FirstOrDefault(e => e.ToNode == nodeId && e.ToPort == portName);
		}

		// A wire from an output to an input is allowed when: different nodes, PortRules says the widths fit, and it would not close a loop.
		// A Dynamic output counts as a scalar here (its real width depends on its inputs), so a few widening mistakes are only caught by the
		// type checker when you press Compile; the message then names the node.
		public bool CanConnect(GraphModel graph, NodeTable table, GraphNode outNode, int outIndex, GraphNode inNode, int inIndex)
		{
			if (outNode == inNode)
				return false;
			NodeDef outDef = table.Get(outNode.Type);
			NodeDef inDef = table.Get(inNode.Type);
			if (outDef == null || inDef == null || outIndex < 0 || outIndex >= outDef.Outputs.Count || inIndex < 0 || inIndex >= inDef.Inputs.Count)
				return false;
			if (!PortRules.CanConnect(outDef.Outputs[outIndex].Type, inDef.Inputs[inIndex].Type))
				return false;
			return !Reaches(graph, inNode.Id, outNode.Id);
		}

		// True when following wires downstream from startId arrives at targetId (connecting target -> start would then make a loop).
		private bool Reaches(GraphModel graph, string startId, string targetId)
		{
			HashSet<string> seen = new HashSet<string>();
			Stack<string> stack = new Stack<string>();
			stack.Push(startId);
			while (stack.Count > 0) {
				string id = stack.Pop();
				if (id == targetId)
					return true;
				if (!seen.Add(id))
					continue;
				foreach (GraphEdge edge in graph.Edges) {
					if (edge.FromNode == id)
						stack.Push(edge.ToNode);
				}
			}
			return false;
		}

		// An input takes one wire: connecting onto an occupied input replaces the old wire.
		public void Connect(GraphModel graph, GraphNode outNode, string outPort, GraphNode inNode, string inPort)
		{
			graph.Edges.RemoveAll(e => e.ToNode == inNode.Id && e.ToPort == inPort);
			graph.Edges.Add(new GraphEdge { FromNode = outNode.Id, FromPort = outPort, ToNode = inNode.Id, ToPort = inPort });
		}

		public void RemoveNode(GraphModel graph, GraphNode node)
		{
			graph.Edges.RemoveAll(e => e.FromNode == node.Id || e.ToNode == node.Id);
			graph.Nodes.Remove(node);
		}

		// P6g: a Split has as many outputs as its input is wide, so wiring in something narrower (or removing a wire further up) can take outputs away.
		// Removes the wires that start at an output that no longer exists and returns how many. A removed wire can narrow a Split further down the graph,
		// so it repeats until nothing changes. The caller records the undo step (EditorSystem.MarkChanged does), so the edit and the removal are one step.
		public int PruneSplitWires(GraphModel graph, NodeTable table)
		{
			int removed = 0;
			for (int pass = 0; pass < 32; pass++) {
				Dictionary<string, int> counts = new SplitWidths().Counts(graph, table);
				if (counts.Count == 0)
					return removed;
				int before = removed;
				graph.Edges.RemoveAll(edge => {
					if (edge == null || edge.FromNode == null || !counts.TryGetValue(edge.FromNode, out int live))
						return false;
					GraphNode from = graph.Nodes.FirstOrDefault(n => n != null && n.Id == edge.FromNode);
					NodeDef def = from == null ? null : table.Get(from.Type);
					int index = def == null ? -1 : def.Outputs.FindIndex(p => p.Name == edge.FromPort);
					if (index < live)
						return false;
					removed++;
					return true;
				});
				if (removed == before)
					break;
			}
			return removed;
		}

		// Float and Color nodes carry a property name (their "name" value); Rename edits that. Every other node gets a display label.
		public bool HasPropertyName(NodeDef def)
		{
			return def != null && def.IsProperty && def.Values.Any(v => v.Key == "name");
		}

		// P4b2b: renames a node. A property node takes a new property name: letters, digits and underscore, starting with a letter (the same rule the type checker
		// applies), and no other property node may already use it. Any other node gets a display Label (empty text clears it). Returns null when done, or the reason
		// the name was refused (nothing changes then). The caller marks the graph changed.
		public string Rename(GraphModel graph, NodeTable table, GraphNode node, string text)
		{
			string clean = (text ?? "").Trim();
			NodeDef def = table.Get(node.Type);
			if (HasPropertyName(def)) {
				if (!NameRules.IsIdentifier(clean, true))
					return "Not a usable name: letters, digits and _, starting with a letter.";
				foreach (GraphNode other in graph.Nodes) {
					NodeDef otherDef = table.Get(other.Type);
					if (other != node && otherDef != null && otherDef.IsProperty && reader.Text(other, otherDef, "name") == clean)
						return "Node " + other.Id + " already uses the name " + clean + ".";
				}
				NodeValue name = node.Values.FirstOrDefault(v => v.Key == "name");
				if (name == null)
					node.Values.Add(new NodeValue { Key = "name", Text = clean });
				else
					name.Text = clean;
				return null;
			}
			node.Label = clean.Length == 0 ? null : clean;
			return null;
		}

		// Copies the given nodes (in graph order) and the wires with both ends among them. Output nodes are skipped (a second Output is a compile
		// error) and counted in skippedOutputs. Returns null when nothing was left to copy.
		public EditorClipboard Copy(GraphModel graph, NodeTable table, IEnumerable<GraphNode> nodes, out int skippedOutputs)
		{
			skippedOutputs = 0;
			HashSet<GraphNode> wanted = new HashSet<GraphNode>(nodes);
			List<GraphNode> picked = new List<GraphNode>();
			foreach (GraphNode node in graph.Nodes) {
				if (!wanted.Contains(node))
					continue;
				NodeDef def = table.Get(node.Type);
				if (def != null && def.IsOutput) {
					skippedOutputs++;
					continue;
				}
				picked.Add(node);
			}
			if (picked.Count == 0)
				return null;
			EditorClipboard clip = new EditorClipboard { Origin = new Vector2(picked.Min(n => n.X), picked.Min(n => n.Y)) };
			Dictionary<string, int> index = new Dictionary<string, int>();
			for (int i = 0; i < picked.Count; i++) {
				if (picked[i].Id != null && !index.ContainsKey(picked[i].Id))
					index[picked[i].Id] = i;
				clip.Nodes.Add(new ClipNode { Type = picked[i].Type, Label = picked[i].Label, Offset = new Vector2(picked[i].X, picked[i].Y) - clip.Origin, Values = CloneValues(picked[i].Values) });
			}
			foreach (GraphEdge edge in graph.Edges) {
				if (edge.FromNode != null && edge.ToNode != null && index.TryGetValue(edge.FromNode, out int fromIndex) && index.TryGetValue(edge.ToNode, out int toIndex))
					clip.Edges.Add(new ClipEdge { From = fromIndex, FromPort = edge.FromPort, To = toIndex, ToPort = edge.ToPort });
			}
			return clip;
		}

		// Pastes the clipboard with its top-left corner at topLeft and returns the new nodes. Every node gets its own fresh id (each is added to the
		// graph before the next id is picked) and a property node gets a property name nobody else uses, the way AddNode does (Value, Value2, ...).
		public List<GraphNode> Paste(GraphModel graph, NodeTable table, EditorClipboard clip, Vector2 topLeft)
		{
			List<GraphNode> made = new List<GraphNode>();
			foreach (ClipNode source in clip.Nodes) {
				GraphNode node = new GraphNode { Id = NextId(graph), Type = source.Type, Label = source.Label, X = topLeft.X + source.Offset.X, Y = topLeft.Y + source.Offset.Y, Values = CloneValues(source.Values) };
				NodeDef def = table.Get(node.Type);
				if (def != null && def.IsProperty && def.Values.Any(v => v.Key == "name")) {
					string current = reader.Text(node, def, "name");
					string unique = PasteName(graph, table, current);
					NodeValue name = node.Values.FirstOrDefault(v => v.Key == "name");
					if (name != null)
						name.Text = unique;
					else if (unique != current)
						node.Values.Add(new NodeValue { Key = "name", Text = unique });
				}
				graph.Nodes.Add(node);
				made.Add(node);
			}
			foreach (ClipEdge edge in clip.Edges)
				Connect(graph, made[edge.From], edge.FromPort, made[edge.To], edge.ToPort);
			return made;
		}

		private List<NodeValue> CloneValues(List<NodeValue> values)
		{
			List<NodeValue> copy = new List<NodeValue>();
			foreach (NodeValue value in values)
				copy.Add(new NodeValue { Key = value.Key, Text = value.Text, Numbers = value.Numbers == null ? null : new List<float>(value.Numbers) });
			return copy;
		}

		// A pasted name is kept when nobody uses it; otherwise its trailing digits are dropped and the next free number is added (Value2 -> Value3).
		private string PasteName(GraphModel graph, NodeTable table, string name)
		{
			if (UniqueName(graph, table, name) == name)
				return name;
			int end = name.Length;
			while (end > 1 && name[end - 1] >= '0' && name[end - 1] <= '9')
				end--;
			return UniqueName(graph, table, name.Substring(0, end));
		}

		// New nodes get the next free id "n<number>". A property node (Float, Color) also gets a property name nobody else uses,
		// because two exposed properties with one name are a type-check error.
		public GraphNode AddNode(GraphModel graph, NodeTable table, NodeDef def, Vector2 position)
		{
			GraphNode node = new GraphNode { Id = NextId(graph), Type = def.Type, X = position.X, Y = position.Y };
			if (def.IsProperty) {
				ValueDef nameDef = def.Values.FirstOrDefault(v => v.Key == "name");
				if (nameDef != null)
					node.Values.Add(new NodeValue { Key = "name", Text = UniqueName(graph, table, nameDef.TextDefault ?? def.Type) });
			}
			graph.Nodes.Add(node);
			return node;
		}

		private string NextId(GraphModel graph)
		{
			HashSet<string> ids = new HashSet<string>(graph.Nodes.Where(n => n.Id != null).Select(n => n.Id));
			int next = 1;
			foreach (string id in ids) {
				if (id.Length > 1 && id[0] == 'n' && int.TryParse(id.Substring(1), out int number) && number >= next)
					next = number + 1;
			}
			while (ids.Contains("n" + next))
				next++;
			return "n" + next;
		}

		private string UniqueName(GraphModel graph, NodeTable table, string baseName)
		{
			HashSet<string> used = new HashSet<string>();
			foreach (GraphNode node in graph.Nodes) {
				NodeDef def = table.Get(node.Type);
				if (def != null && def.IsProperty)
					used.Add(reader.Text(node, def, "name"));
			}
			string name = baseName;
			int counter = 2;
			while (used.Contains(name))
				name = baseName + counter++;
			return name;
		}
	}
}