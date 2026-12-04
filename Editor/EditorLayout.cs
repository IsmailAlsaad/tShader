using System;
using Microsoft.Xna.Framework;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4a1: where a node's parts are, in canvas units (GraphNode.X/Y is the top-left corner). The size comes from the port count and the ValueDefs,
	// nothing is stored. P4a2 wire snapping uses the same port positions, so it lives apart from the drawing.
	// A node whose type is not in the node table (def == null) is one row tall with no ports.
	public class EditorLayout
	{
		private readonly EditorControls controls;

		public EditorLayout(EditorControls controls)
		{
			this.controls = controls;
		}

		public int Rows(NodeDef def)
		{
			return def == null ? 1 : Math.Max(1, Math.Max(def.Inputs.Count, def.Outputs.Count));
		}

		public Vector2 Size(NodeDef def)
		{
			float values = def == null ? 0 : def.Values.Count;
			return new Vector2(controls.NodeWidth, controls.HeaderHeight + Rows(def) * controls.RowHeight + values * controls.ValueRowHeight + controls.NodeBottomPad);
		}

		// Top of row i (ports and their labels).
		public float RowTop(GraphNode node, int row)
		{
			return node.Y + controls.HeaderHeight + row * controls.RowHeight;
		}

		public Vector2 InputPort(GraphNode node, int index)
		{
			return new Vector2(node.X, RowTop(node, index) + controls.RowHeight / 2f);
		}

		public Vector2 OutputPort(GraphNode node, int index)
		{
			return new Vector2(node.X + controls.NodeWidth, RowTop(node, index) + controls.RowHeight / 2f);
		}

		// Top of value row i, which sits under the port rows.
		public float ValueTop(GraphNode node, NodeDef def, int index)
		{
			return RowTop(node, Rows(def)) + index * controls.ValueRowHeight;
		}

		public bool Contains(GraphNode node, NodeDef def, Vector2 point)
		{
			Vector2 size = Size(def);
			return point.X >= node.X && point.X <= node.X + size.X && point.Y >= node.Y && point.Y <= node.Y + size.Y;
		}
	}
}