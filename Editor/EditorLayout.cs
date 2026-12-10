using System;
using System.Collections.Generic;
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
			float values = def == null ? 0 : def.ShownValues;
			return new Vector2(controls.NodeWidth, controls.HeaderHeight + Rows(def) * controls.RowHeight + values * controls.ValueRowHeight + controls.NodeBottomPad);
		}

		// P6g: how many outputs a Split has live, by node id. The panel refills it every frame from SplitWidths; a node that is not in it (every node but a
		// Split) has all of its outputs. Ports, hit-testing and the node's height all go through OutputCount, so a Split with a Vec2 input is two rows tall.
		public Dictionary<string, int> OutputCounts { get; set; }

		public int OutputCount(GraphNode node, NodeDef def)
		{
			if (def == null)
				return 0;
			if (def.SplitsInput && OutputCounts != null && node != null && node.Id != null && OutputCounts.TryGetValue(node.Id, out int live))
				return Math.Min(live, def.Outputs.Count);
			return def.Outputs.Count;
		}

		// P6n: the names drawn on a Split's outputs (U V, R G B A, X Y Z W), by node id. Refilled every frame with OutputCounts; any other node, or a Split not in it,
		// shows its table names.
		public Dictionary<string, string[]> OutputLabels { get; set; }

		public string OutputLabel(GraphNode node, NodeDef def, int index)
		{
			if (def.SplitsInput && OutputLabels != null && node != null && node.Id != null && OutputLabels.TryGetValue(node.Id, out string[] names) && index < names.Length)
				return names[index];
			return def.Outputs[index].Name;
		}

		public int Rows(GraphNode node, NodeDef def)
		{
			return def == null ? 1 : Math.Max(1, Math.Max(def.Inputs.Count, OutputCount(node, def)));
		}

		public Vector2 Size(GraphNode node, NodeDef def)
		{
			float values = def == null ? 0 : def.ShownValues;
			return new Vector2(controls.NodeWidth, controls.HeaderHeight + Rows(node, def) * controls.RowHeight + values * controls.ValueRowHeight + ThumbHeight(node, def) + controls.NodeBottomPad);
		}

		// P6k2: ids of the nodes whose thumbnail is open. Owned by ThumbnailSystem; the panel hands it over every frame. An open thumbnail grows the node
		// downward (Size), so drawing, hit-testing, box select and the menus all see the grown node; the ports stay where they are.
		public HashSet<string> OpenThumbs { get; set; }

		// Every node but the Output has a thumbnail toggle (a node with no outputs live, or of an unknown type, has none).
		public bool HasThumb(GraphNode node, NodeDef def)
		{
			return node != null && def != null && !def.IsOutput && OutputCount(node, def) > 0;
		}

		public bool ThumbOpen(GraphNode node, NodeDef def)
		{
			return HasThumb(node, def) && OpenThumbs != null && node.Id != null && OpenThumbs.Contains(node.Id);
		}

		public float ThumbHeight(GraphNode node, NodeDef def)
		{
			return ThumbOpen(node, def) ? controls.ThumbPad + controls.ThumbSize : 0f;
		}

		public Vector2 TogglePos(GraphNode node)
		{
			return new Vector2(node.X + controls.NodeWidth - controls.ToggleRight - controls.ToggleSize, node.Y + controls.ToggleTop);
		}

		public bool ToggleContains(GraphNode node, Vector2 point)
		{
			Vector2 pos = TogglePos(node);
			return point.X >= pos.X && point.X <= pos.X + controls.ToggleSize && point.Y >= pos.Y && point.Y <= pos.Y + controls.ToggleSize;
		}

		// Top-left of the thumbnail square: centered under the node's value rows.
		public Vector2 ThumbPos(GraphNode node, NodeDef def)
		{
			return new Vector2(node.X + (controls.NodeWidth - controls.ThumbSize) / 2f, ValueTop(node, def, def.ShownValues) + controls.ThumbPad);
		}

		public bool ThumbContains(GraphNode node, NodeDef def, Vector2 point)
		{
			if (!ThumbOpen(node, def))
				return false;
			Vector2 pos = ThumbPos(node, def);
			return point.X >= pos.X && point.X <= pos.X + controls.ThumbSize && point.Y >= pos.Y && point.Y <= pos.Y + controls.ThumbSize;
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
			return RowTop(node, Rows(node, def)) + index * controls.ValueRowHeight;
		}

		public bool Contains(GraphNode node, NodeDef def, Vector2 point)
		{
			Vector2 size = Size(node, def);
			return point.X >= node.X && point.X <= node.X + size.X && point.Y >= node.Y && point.Y <= node.Y + size.Y;
		}

		public Dictionary<string, GraphNode> NodesById(GraphModel graph)
		{
			Dictionary<string, GraphNode> byId = new Dictionary<string, GraphNode>();
			foreach (GraphNode node in graph.Nodes) {
				if (node.Id != null && !byId.ContainsKey(node.Id))
					byId.Add(node.Id, node);
			}
			return byId;
		}

		// Where a wire starts (output port) and ends (input port) and what it carries. False when it names an unknown node, node type or port.
		public bool EdgeEnds(Dictionary<string, GraphNode> byId, NodeTable table, GraphEdge edge, out Vector2 start, out Vector2 end, out PortType type)
		{
			start = Vector2.Zero;
			end = Vector2.Zero;
			type = PortType.Float;
			if (edge.FromNode == null || edge.ToNode == null || !byId.TryGetValue(edge.FromNode, out GraphNode source) || !byId.TryGetValue(edge.ToNode, out GraphNode target))
				return false;
			NodeDef sourceDef = table?.Get(source.Type);
			NodeDef targetDef = table?.Get(target.Type);
			int outIndex = sourceDef == null ? -1 : sourceDef.Outputs.FindIndex(p => p.Name == edge.FromPort);
			int inIndex = targetDef == null ? -1 : targetDef.Inputs.FindIndex(p => p.Name == edge.ToPort);
			if (outIndex < 0 || inIndex < 0)
				return false;
			start = OutputPort(source, outIndex);
			end = InputPort(target, inIndex);
			type = sourceDef.Outputs[outIndex].Type;
			return true;
		}

		// The curve of a wire: it leaves a to the right and enters d from the left. Drawing and hit-testing use the same points.
		public Vector2[] WirePoints(Vector2 a, Vector2 d)
		{
			int segments = Math.Max(2, controls.WireSegments);
			float reach = Math.Max(40f, Math.Abs(d.X - a.X) * 0.5f);
			Vector2 b = a + new Vector2(reach, 0f);
			Vector2 c = d - new Vector2(reach, 0f);
			Vector2[] points = new Vector2[segments + 1];
			points[0] = a;
			for (int i = 1; i <= segments; i++) {
				float t = i / (float)segments;
				float u = 1f - t;
				points[i] = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
			}
			return points;
		}

		// The closest port within radius of a point. outputs: true = only outputs, false = only inputs, null = both. exclude skips one node's ports.
		public bool FindPort(GraphModel graph, NodeTable table, Vector2 point, float radius, bool? outputs, GraphNode exclude, out GraphNode node, out int index, out bool isOutput)
		{
			node = null;
			index = -1;
			isOutput = false;
			float best = radius;
			foreach (GraphNode candidate in graph.Nodes) {
				NodeDef def = table?.Get(candidate.Type);
				if (candidate == exclude || def == null)
					continue;
				if (!outputs.HasValue || outputs.Value) {
					for (int i = 0; i < OutputCount(candidate, def); i++) {
						float distance = Vector2.Distance(OutputPort(candidate, i), point);
						if (distance <= best) {
							best = distance;
							node = candidate;
							index = i;
							isOutput = true;
						}
					}
				}
				if (!outputs.HasValue || !outputs.Value) {
					for (int i = 0; i < def.Inputs.Count; i++) {
						float distance = Vector2.Distance(InputPort(candidate, i), point);
						if (distance <= best) {
							best = distance;
							node = candidate;
							index = i;
							isOutput = false;
						}
					}
				}
			}
			return node != null;
		}

		// The wire closest to a point, within radius, or null.
		public GraphEdge HitEdge(GraphModel graph, NodeTable table, Vector2 point, float radius)
		{
			Dictionary<string, GraphNode> byId = NodesById(graph);
			GraphEdge hit = null;
			float best = radius;
			foreach (GraphEdge edge in graph.Edges) {
				if (!EdgeEnds(byId, table, edge, out Vector2 start, out Vector2 end, out PortType type))
					continue;
				Vector2[] points = WirePoints(start, end);
				for (int i = 1; i < points.Length; i++) {
					float distance = DistanceToSegment(point, points[i - 1], points[i]);
					if (distance <= best) {
						best = distance;
						hit = edge;
					}
				}
			}
			return hit;
		}

		// Every wire the box (min to max, canvas units) touches: one of the wire's curve segments crosses the box or lies inside it. Unknown nodes or ports are skipped.
		public List<GraphEdge> EdgesInBox(GraphModel graph, NodeTable table, Vector2 min, Vector2 max)
		{
			Dictionary<string, GraphNode> byId = NodesById(graph);
			List<GraphEdge> hits = new List<GraphEdge>();
			foreach (GraphEdge edge in graph.Edges) {
				if (!EdgeEnds(byId, table, edge, out Vector2 start, out Vector2 end, out PortType type))
					continue;
				Vector2[] points = WirePoints(start, end);
				for (int i = 1; i < points.Length; i++) {
					if (SegmentTouchesBox(points[i - 1], points[i], min, max)) {
						hits.Add(edge);
						break;
					}
				}
			}
			return hits;
		}

		// Liang-Barsky: clips the segment against the four sides of the box; it touches the box when something of it is left.
		private bool SegmentTouchesBox(Vector2 a, Vector2 b, Vector2 min, Vector2 max)
		{
			Vector2 d = b - a;
			float t0 = 0f;
			float t1 = 1f;
			return ClipSide(-d.X, a.X - min.X, ref t0, ref t1) && ClipSide(d.X, max.X - a.X, ref t0, ref t1) && ClipSide(-d.Y, a.Y - min.Y, ref t0, ref t1) && ClipSide(d.Y, max.Y - a.Y, ref t0, ref t1);
		}

		private bool ClipSide(float p, float q, ref float t0, ref float t1)
		{
			if (Math.Abs(p) < 0.000001f)
				return q >= 0f;
			float r = q / p;
			if (p < 0f) {
				if (r > t1)
					return false;
				if (r > t0)
					t0 = r;
			}
			else {
				if (r < t0)
					return false;
				if (r < t1)
					t1 = r;
			}
			return true;
		}

		private float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
		{
			Vector2 ab = b - a;
			float lengthSquared = ab.LengthSquared();
			float t = lengthSquared < 0.0001f ? 0f : MathHelper.Clamp(Vector2.Dot(p - a, ab) / lengthSquared, 0f, 1f);
			return Vector2.Distance(p, a + ab * t);
		}
	}
}