using System.Collections.Generic;

namespace tShader.Core.Graph
{
	// P2a: the graph as plain data. Lists only (no dictionaries) so JSON output order is stable and codegen is deterministic.
	// Nothing here knows about node types; the node table (P2b) gives them meaning.
	public class GraphModel
	{
		public int Version { get; set; } = 1;
		public string Name { get; set; } = "Untitled";
		public string Profile { get; set; } = "ps_3_0";
		public List<GraphNode> Nodes { get; set; } = new List<GraphNode>();
		public List<GraphEdge> Edges { get; set; } = new List<GraphEdge>();
	}

	public class GraphNode
	{
		// Letters and digits only, starting with a letter: the id becomes part of HLSL variable names later.
		public string Id { get; set; }
		// Key into the node table, for example "Multiply".
		public string Type { get; set; }
		// Optional display name shown as the node's title (set with Rename). Editor only: codegen and GraphSignature ignore it, and it is left out of the JSON when null.
		public string Label { get; set; }
		// Editor position only; codegen ignores it.
		public float X { get; set; }
		public float Y { get; set; }
		public List<NodeValue> Values { get; set; } = new List<NodeValue>();
	}

	// One literal on a node: text (a property name) or numbers (a float, a color, a slot number). Unused parts stay null and are not written.
	public class NodeValue
	{
		public string Key { get; set; }
		public string Text { get; set; }
		public List<float> Numbers { get; set; }
	}

	public class GraphEdge
	{
		public string FromNode { get; set; }
		public string FromPort { get; set; }
		public string ToNode { get; set; }
		public string ToPort { get; set; }
	}
}
