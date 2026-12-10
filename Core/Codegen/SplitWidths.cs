using System;
using System.Collections.Generic;
using System.Linq;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P6g: how many outputs a Split node has live. It follows the width of what is wired into its input: a Vec4 gives four, a Vec3 three, a Vec2 two and a Float one;
	// an input with no wire keeps all of them. The width of a Dynamic output is worked out the same way the type checker and the emitter do it (the widest wired Dynamic
	// input of the source node), so the editor, the checker and the emitter agree. Nothing is stored: it is recomputed from the graph.
	// A node of an unknown type, an unknown port or a cycle counts as one float, like in the emitter.
	// P6n: Labels gives the names drawn on those outputs. They follow the naming family of what is wired in (PortDef.Family: UV, RGBA; any other vector or a
	// float is XYZW, nothing wired is RGBA). A Dynamic node passes on the family of its first wired Dynamic input that is as wide as the node, the same
	// walk the width takes. Only drawn text: nothing here is stored or reaches the HLSL.
	public class SplitWidths
	{
		private NodeTable table;
		private Dictionary<string, GraphNode> nodes;
		private Dictionary<string, GraphEdge> incoming;
		private Dictionary<string, int> known;
		private HashSet<string> visiting;
		private Dictionary<string, string> families;
		private HashSet<string> familyVisiting;

		// The live output count of every node whose table entry has SplitsInput, by node id. Other nodes are not in it. Empty when the graph has no Split.
		public Dictionary<string, int> Counts(GraphModel graph, NodeTable nodeTable)
		{
			Dictionary<string, int> counts = new Dictionary<string, int>();
			if (graph == null || nodeTable == null)
				return counts;
			table = nodeTable;
			nodes = new Dictionary<string, GraphNode>();
			incoming = new Dictionary<string, GraphEdge>();
			known = new Dictionary<string, int>();
			visiting = new HashSet<string>();
			foreach (GraphNode node in graph.Nodes) {
				if (node != null && node.Id != null)
					nodes.TryAdd(node.Id, node);
			}
			foreach (GraphEdge edge in graph.Edges) {
				if (edge != null && edge.ToNode != null && edge.ToPort != null)
					incoming[edge.ToNode + "." + edge.ToPort] = edge;
			}
			foreach (GraphNode node in nodes.Values) {
				NodeDef def = table.Get(node.Type);
				if (def == null || !def.SplitsInput || def.Inputs.Count == 0)
					continue;
				int count = def.Outputs.Count;
				if (incoming.ContainsKey(node.Id + "." + def.Inputs[0].Name))
					count = Math.Max(1, Math.Min(count, NodeWidth(node, def)));
				counts[node.Id] = count;
			}
			return counts;
		}

		// P6n: the label of every live output of every Split, by node id (the same ids as in counts). Call it right after Counts on the same instance, with its result.
		public Dictionary<string, string[]> Labels(Dictionary<string, int> counts)
		{
			Dictionary<string, string[]> labels = new Dictionary<string, string[]>();
			if (table == null || counts == null)
				return labels;
			families = new Dictionary<string, string>();
			familyVisiting = new HashSet<string>();
			foreach (KeyValuePair<string, int> pair in counts) {
				if (!nodes.TryGetValue(pair.Key, out GraphNode node))
					continue;
				NodeDef def = table.Get(node.Type);
				if (def == null || def.Inputs.Count == 0)
					continue;
				// nothing wired in: all four channels, named like a color
				string family = incoming.TryGetValue(node.Id + "." + def.Inputs[0].Name, out GraphEdge edge) ? SourceFamily(edge) : "RGBA";
				string[] names = new string[pair.Value];
				for (int i = 0; i < names.Length; i++)
					names[i] = i < family.Length ? family[i].ToString() : def.Outputs[i].Name;
				labels[node.Id] = names;
			}
			return labels;
		}

		// The naming family (one letter per channel) of what comes out of the wire's start.
		private string SourceFamily(GraphEdge edge)
		{
			if (edge.FromNode == null || !nodes.TryGetValue(edge.FromNode, out GraphNode source))
				return "XYZW";
			NodeDef def = table.Get(source.Type);
			PortDef port = def == null ? null : def.Outputs.FirstOrDefault(p => p.Name == edge.FromPort);
			if (port == null)
				return "XYZW";
			return port.Type == PortType.Dynamic ? NodeFamily(source, def) : (port.Family ?? "XYZW");
		}

		// A Dynamic node: the family of its first wired Dynamic input that is as wide as the node. XYZW when none is wired (or on a cycle).
		private string NodeFamily(GraphNode node, NodeDef def)
		{
			if (families.TryGetValue(node.Id, out string found))
				return found;
			if (!familyVisiting.Add(node.Id))
				return "XYZW";
			int width = NodeWidth(node, def);
			string family = "XYZW";
			foreach (PortDef port in def.Inputs) {
				if (port.Type == PortType.Dynamic && incoming.TryGetValue(node.Id + "." + port.Name, out GraphEdge edge) && SourceWidth(edge) == width) {
					family = SourceFamily(edge);
					break;
				}
			}
			familyVisiting.Remove(node.Id);
			families[node.Id] = family;
			return family;
		}

		// Components shared by a node's Dynamic ports: the widest wired Dynamic input, one when none is wired.
		private int NodeWidth(GraphNode node, NodeDef def)
		{
			if (known.TryGetValue(node.Id, out int width))
				return width;
			if (!visiting.Add(node.Id))
				return 1;
			width = 1;
			foreach (PortDef port in def.Inputs) {
				if (port.Type == PortType.Dynamic && incoming.TryGetValue(node.Id + "." + port.Name, out GraphEdge edge))
					width = Math.Max(width, SourceWidth(edge));
			}
			visiting.Remove(node.Id);
			known[node.Id] = width;
			return width;
		}

		private int SourceWidth(GraphEdge edge)
		{
			if (edge.FromNode == null || !nodes.TryGetValue(edge.FromNode, out GraphNode source))
				return 1;
			NodeDef def = table.Get(source.Type);
			if (def == null)
				return 1;
			PortDef port = def.Outputs.FirstOrDefault(p => p.Name == edge.FromPort);
			if (port == null)
				return 1;
			return port.Type == PortType.Dynamic ? NodeWidth(source, def) : PortRules.Components(port.Type);
		}
	}
}
