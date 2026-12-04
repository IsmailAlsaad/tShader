using System.Collections.Generic;
using Microsoft.Xna.Framework;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4b2a: what Ctrl + C keeps. Deep copies only (no GraphNode references), so deleting or editing the originals never changes the clipboard.
	// Positions are relative to the group's top-left corner; wires are stored by index into Nodes and only when both ends were copied.
	public class EditorClipboard
	{
		public Vector2 Origin { get; set; }
		public List<ClipNode> Nodes { get; set; } = new List<ClipNode>();
		public List<ClipEdge> Edges { get; set; } = new List<ClipEdge>();
	}

	public class ClipNode
	{
		public string Type { get; set; }
		public string Label { get; set; }
		public Vector2 Offset { get; set; }
		public List<NodeValue> Values { get; set; } = new List<NodeValue>();
	}

	public class ClipEdge
	{
		public int From { get; set; }
		public string FromPort { get; set; }
		public int To { get; set; }
		public string ToPort { get; set; }
	}
}