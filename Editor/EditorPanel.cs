using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4a1: draws the editor window and handles its mouse input: drag the title bar, resize from the corner, pan (middle mouse or Alt + left),
	// zoom at the cursor (wheel), select and drag nodes. Wires are only drawn here; making them is P4a2.
	// Space rules (lesson of P3c): the layer is InterfaceScaleType.UI, so Main.mouseX/Y are already UI units, the same units the panel is placed
	// and clamped in, and the visible size is UiSpace.VisibleSize(). The canvas draws through its own matrix (zoom, pan) on top of Main.UIScaleMatrix,
	// so everything scales with the UI scale as well as with the zoom. Canvas input uses the same math in reverse (ToWorld).
	public class EditorPanel
	{
		public EditorControls Controls { get; } = new EditorControls();

		private readonly EditorLayout layout;
		private RasterizerState scissor;

		private bool placed;
		private Vector2 position;
		private Vector2 size;
		private Vector2 pan;
		private float zoom = 1f;
		private GraphModel shownGraph;
		private GraphNode selected;

		private bool previousLeft;
		private bool previousMiddle;
		private bool movingPanel;
		private Vector2 movingOffset;
		private bool resizing;
		private Vector2 resizeOffset;
		private bool panning;
		private bool panWithLeft;
		private Vector2 panLast;
		private GraphNode draggedNode;
		private Vector2 draggedOffset;

		public EditorPanel()
		{
			layout = new EditorLayout(Controls);
		}

		public void Draw(EditorSystem editor, SpriteBatch spriteBatch)
		{
			bool left = Main.mouseLeft;
			bool click = left && !previousLeft;
			previousLeft = left;
			bool middle = Main.mouseMiddle;
			bool middleClick = middle && !previousMiddle;
			previousMiddle = middle;

			GraphModel graph = editor.Graph;
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (!editor.Visible || !DevToolGuard.Allowed || Main.gameMenu || graph == null) {
				movingPanel = false;
				resizing = false;
				panning = false;
				draggedNode = null;
				return;
			}

			EditorControls c = Controls;
			Vector2 ui = UiSpace.VisibleSize();
			if (!placed) {
				placed = true;
				position = c.PanelStartPosition;
				size = c.PanelStartSize;
				zoom = c.ZoomStart;
			}
			size.X = MathHelper.Clamp(size.X, c.PanelMinSize.X, Math.Max(c.PanelMinSize.X, ui.X - 8f));
			size.Y = MathHelper.Clamp(size.Y, c.PanelMinSize.Y, Math.Max(c.PanelMinSize.Y, ui.Y - 8f));
			position.X = MathHelper.Clamp(position.X, 0f, Math.Max(0f, ui.X - size.X));
			position.Y = MathHelper.Clamp(position.Y, 0f, Math.Max(0f, ui.Y - size.Y));

			int x = (int)position.X;
			int y = (int)position.Y;
			int w = (int)size.X;
			int h = (int)size.Y;
			Rectangle panelRect = new Rectangle(x, y, w, h);
			Rectangle canvasRect = new Rectangle(x + 1, y + 1 + c.TitleHeight, w - 2, h - 2 - c.TitleHeight - c.StatusHeight);
			Rectangle statusRect = new Rectangle(x + 1, canvasRect.Bottom, w - 2, c.StatusHeight);
			Vector2 canvasOrigin = new Vector2(canvasRect.X, canvasRect.Y);
			Vector2 canvasSize = new Vector2(canvasRect.Width, canvasRect.Height);
			Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY);

			if (graph != shownGraph) {
				shownGraph = graph;
				selected = null;
				draggedNode = null;
				FitView(graph, table, canvasSize);
			}

			if (panelRect.Contains(mouse.ToPoint()) || movingPanel || resizing || panning || draggedNode != null)
				Main.LocalPlayer.mouseInterface = true;

			// frame, title bar, buttons
			UiDraw.Fill(spriteBatch, panelRect, c.PanelColor);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y + h - 1, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + w - 1, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + 1, y + 1, w - 2, c.TitleHeight), c.TitleColor);
			UiDraw.Text(spriteBatch, UiDraw.Fit("tShader editor: " + graph.Name, 0.85f, w - 100), new Vector2(x + 8, y + 5), Color.White, 0.85f);
			if (UiDraw.Button(spriteBatch, new Rectangle(x + w - 24, y + 3, 20, 20), "x", mouse, click)) {
				editor.Hide();
				click = false;
			}
			if (UiDraw.Button(spriteBatch, new Rectangle(x + w - 24 - 46, y + 3, 42, 20), "Fit", mouse, click)) {
				FitView(graph, table, canvasSize);
				click = false;
			}

			// move the window, resize it from the bottom-right corner
			Rectangle titleDrag = new Rectangle(x, y, w - 76, c.TitleHeight);
			Rectangle grip = new Rectangle(x + w - c.GripSize, y + h - c.GripSize, c.GripSize, c.GripSize);
			if (click && titleDrag.Contains(mouse.ToPoint())) {
				movingPanel = true;
				movingOffset = mouse - position;
				click = false;
			}
			if (click && grip.Contains(mouse.ToPoint())) {
				resizing = true;
				resizeOffset = position + size - mouse;
				click = false;
			}
			if (movingPanel) {
				if (left)
					position = mouse - movingOffset;
				else
					movingPanel = false;
			}
			if (resizing) {
				if (left)
					size = mouse + resizeOffset - position;
				else
					resizing = false;
			}

			// canvas input
			bool overCanvas = canvasRect.Contains(mouse.ToPoint()) && !movingPanel && !resizing;
			if (overCanvas) {
				PlayerInput.LockVanillaMouseScroll("tShader/Editor");
				float notches = PlayerInput.ScrollWheelDeltaForUI / 120f;
				if (notches != 0f)
					ZoomAt(mouse - canvasOrigin, (float)Math.Pow(c.ZoomStep, notches));
				if (Main.keyState.IsKeyDown(c.FitKey) && !Main.oldKeyState.IsKeyDown(c.FitKey))
					FitView(graph, table, canvasSize);
			}

			bool altDown = Main.keyState.IsKeyDown(c.PanModifierKey);
			if (!panning && overCanvas) {
				if (c.PanWithMiddleMouse && middleClick) {
					panning = true;
					panWithLeft = false;
					panLast = mouse;
				}
				else if (click && altDown) {
					panning = true;
					panWithLeft = true;
					panLast = mouse;
					click = false;
				}
			}
			if (panning) {
				if (panWithLeft ? left : middle) {
					pan += mouse - panLast;
					panLast = mouse;
				}
				else
					panning = false;
			}

			Vector2 world = ToWorld(mouse, canvasOrigin);
			if (click && overCanvas) {
				selected = HitNode(graph, table, world);
				if (selected != null) {
					draggedNode = selected;
					draggedOffset = world - new Vector2(selected.X, selected.Y);
				}
			}
			if (draggedNode != null) {
				if (left) {
					draggedNode.X = world.X - draggedOffset.X;
					draggedNode.Y = world.Y - draggedOffset.Y;
				}
				else
					draggedNode = null;
			}

			// the canvas: clipped to its rectangle, drawn through the zoom/pan matrix on top of the UI-scale matrix
			GraphicsDevice device = Main.instance.GraphicsDevice;
			Rectangle clip = Rectangle.Intersect(new Rectangle((int)Math.Floor(canvasRect.X * Main.UIScale), (int)Math.Floor(canvasRect.Y * Main.UIScale), (int)Math.Ceiling(canvasRect.Width * Main.UIScale), (int)Math.Ceiling(canvasRect.Height * Main.UIScale)), device.Viewport.Bounds);
			int skippedWires = 0;
			if (clip.Width > 0 && clip.Height > 0) {
				if (scissor == null)
					scissor = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
				Rectangle oldClip = device.ScissorRectangle;
				spriteBatch.End();
				device.ScissorRectangle = clip;
				Matrix canvasMatrix = Matrix.CreateScale(zoom, zoom, 1f) * Matrix.CreateTranslation(canvasOrigin.X + pan.X, canvasOrigin.Y + pan.Y, 0f) * Main.UIScaleMatrix;
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, scissor, null, canvasMatrix);
				DrawGrid(spriteBatch, canvasSize);
				skippedWires = DrawWires(spriteBatch, graph, table);
				foreach (GraphNode node in graph.Nodes) {
					if (node != selected)
						DrawNode(spriteBatch, node, table, canvasSize);
				}
				if (selected != null)
					DrawNode(spriteBatch, selected, table, canvasSize);
				spriteBatch.End();
				device.ScissorRectangle = oldClip;
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.UIScaleMatrix);
			}

			// status bar and resize grip, in plain UI space again
			UiDraw.Fill(spriteBatch, statusRect, c.TitleColor);
			string status = graph.Nodes.Count + " node(s), " + graph.Edges.Count + " wire(s)";
			if (skippedWires > 0)
				status += " (" + skippedWires + " not drawn: unknown node or port)";
			status += "  |  zoom " + (int)Math.Round(zoom * 100f) + "%";
			if (selected != null)
				status += "  |  selected " + selected.Id + " (" + selected.Type + ")";
			UiDraw.Text(spriteBatch, UiDraw.Fit(status, 0.75f, w - c.GripSize - 12), new Vector2(statusRect.X + 6, statusRect.Y + 2), Color.White, 0.75f);
			for (int i = 0; i < 3; i++)
				UiDraw.Fill(spriteBatch, new Rectangle(grip.Right - 4 - i * 4, grip.Bottom - 3, 2, 2), c.PanelBorder);
		}

		private Vector2 ToWorld(Vector2 uiPoint, Vector2 canvasOrigin)
		{
			return (uiPoint - canvasOrigin - pan) / zoom;
		}

		// Zooms about a point given relative to the canvas corner, so the world point under it stays under it.
		private void ZoomAt(Vector2 local, float factor)
		{
			Vector2 world = (local - pan) / zoom;
			zoom = MathHelper.Clamp(zoom * factor, Controls.ZoomMin, Controls.ZoomMax);
			pan = local - world * zoom;
		}

		// Frames every node: zoom to fit (never enlarged past 100%) and center.
		private void FitView(GraphModel graph, NodeTable table, Vector2 canvasSize)
		{
			if (graph.Nodes.Count == 0) {
				zoom = Controls.ZoomStart;
				pan = canvasSize / 2f;
				return;
			}
			float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
			foreach (GraphNode node in graph.Nodes) {
				Vector2 nodeSize = layout.Size(table?.Get(node.Type));
				minX = Math.Min(minX, node.X);
				minY = Math.Min(minY, node.Y);
				maxX = Math.Max(maxX, node.X + nodeSize.X);
				maxY = Math.Max(maxY, node.Y + nodeSize.Y);
			}
			float pad = Controls.FitPadding;
			float fit = Math.Min((canvasSize.X - 2f * pad) / Math.Max(maxX - minX, 1f), (canvasSize.Y - 2f * pad) / Math.Max(maxY - minY, 1f));
			zoom = MathHelper.Clamp(Math.Min(fit, 1f), Controls.ZoomMin, Controls.ZoomMax);
			pan = canvasSize / 2f - new Vector2((minX + maxX) / 2f, (minY + maxY) / 2f) * zoom;
		}

		// The selected node is drawn last, so it is tested first; then the rest from the top of the draw order down.
		private GraphNode HitNode(GraphModel graph, NodeTable table, Vector2 world)
		{
			if (selected != null && layout.Contains(selected, table?.Get(selected.Type), world))
				return selected;
			for (int i = graph.Nodes.Count - 1; i >= 0; i--) {
				GraphNode node = graph.Nodes[i];
				if (layout.Contains(node, table?.Get(node.Type), world))
					return node;
			}
			return null;
		}

		private void DrawGrid(SpriteBatch spriteBatch, Vector2 canvasSize)
		{
			EditorControls c = Controls;
			Vector2 min = -pan / zoom;
			Vector2 max = (canvasSize - pan) / zoom;
			UiDraw.FillF(spriteBatch, min, max - min, c.CanvasColor);
			if (c.GridSize * zoom < c.GridMinPixels)
				return;
			float line = 1f / zoom;
			int major = Math.Max(1, c.GridMajorEvery);
			for (int gx = (int)Math.Floor(min.X / c.GridSize); gx <= (int)Math.Ceiling(max.X / c.GridSize); gx++)
				UiDraw.FillF(spriteBatch, new Vector2(gx * c.GridSize, min.Y), new Vector2(line, max.Y - min.Y), ((gx % major) + major) % major == 0 ? c.GridMajorColor : c.GridColor);
			for (int gy = (int)Math.Floor(min.Y / c.GridSize); gy <= (int)Math.Ceiling(max.Y / c.GridSize); gy++)
				UiDraw.FillF(spriteBatch, new Vector2(min.X, gy * c.GridSize), new Vector2(max.X - min.X, line), ((gy % major) + major) % major == 0 ? c.GridMajorColor : c.GridColor);
		}

		// Draws every wire as a cubic curve that leaves the output to the right and enters the input from the left.
		// Returns how many wires could not be drawn (unknown node, node type or port name); the status bar shows that count.
		private int DrawWires(SpriteBatch spriteBatch, GraphModel graph, NodeTable table)
		{
			Dictionary<string, GraphNode> byId = new Dictionary<string, GraphNode>();
			foreach (GraphNode node in graph.Nodes) {
				if (node.Id != null && !byId.ContainsKey(node.Id))
					byId.Add(node.Id, node);
			}
			int skipped = 0;
			foreach (GraphEdge edge in graph.Edges) {
				if (edge.FromNode == null || edge.ToNode == null || !byId.TryGetValue(edge.FromNode, out GraphNode source) || !byId.TryGetValue(edge.ToNode, out GraphNode target)) {
					skipped++;
					continue;
				}
				NodeDef fromDef = table?.Get(source.Type);
				NodeDef toDef = table?.Get(target.Type);
				int outIndex = fromDef == null ? -1 : fromDef.Outputs.FindIndex(p => p.Name == edge.FromPort);
				int inIndex = toDef == null ? -1 : toDef.Inputs.FindIndex(p => p.Name == edge.ToPort);
				if (outIndex < 0 || inIndex < 0) {
					skipped++;
					continue;
				}
				Vector2 a = layout.OutputPort(source, outIndex);
				Vector2 d = layout.InputPort(target, inIndex);
				float reach = Math.Max(40f, Math.Abs(d.X - a.X) * 0.5f);
				Vector2 b = a + new Vector2(reach, 0f);
				Vector2 cc = d - new Vector2(reach, 0f);
				Color color = Controls.PortColor(fromDef.Outputs[outIndex].Type);
				Vector2 last = a;
				int segments = Math.Max(2, Controls.WireSegments);
				for (int i = 1; i <= segments; i++) {
					float t = i / (float)segments;
					float u = 1f - t;
					Vector2 point = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * cc + t * t * t * d;
					UiDraw.Line(spriteBatch, last, point, Controls.WireThickness, color);
					last = point;
				}
			}
			return skipped;
		}

		private void DrawNode(SpriteBatch spriteBatch, GraphNode node, NodeTable table, Vector2 canvasSize)
		{
			EditorControls c = Controls;
			NodeDef def = table?.Get(node.Type);
			Vector2 pos = new Vector2(node.X, node.Y);
			Vector2 nodeSize = layout.Size(def);

			// not visible: skip
			Vector2 min = -pan / zoom;
			Vector2 max = (canvasSize - pan) / zoom;
			if (pos.X > max.X || pos.Y > max.Y || pos.X + nodeSize.X < min.X || pos.Y + nodeSize.Y < min.Y)
				return;

			bool isSelected = node == selected;
			Vector2 border = new Vector2(c.BorderWidth);
			UiDraw.FillF(spriteBatch, pos - border, nodeSize + border * 2f, isSelected ? c.SelectedBorder : c.NodeBorder);
			UiDraw.FillF(spriteBatch, pos, nodeSize, c.NodeBody);
			UiDraw.FillF(spriteBatch, pos, new Vector2(nodeSize.X, c.HeaderHeight), c.HeaderColor(def));
			bool text = zoom >= c.TextHideZoom;
			if (text) {
				string title = def == null ? "Unknown: " + node.Type : def.DisplayName;
				UiDraw.Text(spriteBatch, UiDraw.Fit(title, c.HeaderTextScale, (int)(nodeSize.X - 44f)), pos + new Vector2(6f, 3f), Color.White, c.HeaderTextScale);
				string id = UiDraw.Fit(node.Id, c.ValueTextScale, 40);
				UiDraw.Text(spriteBatch, id, pos + new Vector2(nodeSize.X - 6f - UiDraw.TextWidth(id, c.ValueTextScale), 4f), c.ValueText, c.ValueTextScale);
			}
			if (def == null)
				return;

			Vector2 dot = new Vector2(c.PortRadius * 2f);
			for (int i = 0; i < def.Inputs.Count; i++) {
				Vector2 port = layout.InputPort(node, i);
				UiDraw.FillF(spriteBatch, port - dot / 2f - border, dot + border * 2f, c.NodeBorder);
				UiDraw.FillF(spriteBatch, port - dot / 2f, dot, c.PortColor(def.Inputs[i].Type));
				if (text)
					UiDraw.Text(spriteBatch, UiDraw.Fit(def.Inputs[i].Name, c.TextScale, (int)(nodeSize.X / 2f - 12f)), new Vector2(port.X + c.PortRadius + 4f, layout.RowTop(node, i) + c.TextTopOffset), Color.White, c.TextScale);
			}
			for (int i = 0; i < def.Outputs.Count; i++) {
				Vector2 port = layout.OutputPort(node, i);
				UiDraw.FillF(spriteBatch, port - dot / 2f - border, dot + border * 2f, c.NodeBorder);
				UiDraw.FillF(spriteBatch, port - dot / 2f, dot, c.PortColor(def.Outputs[i].Type));
				if (text) {
					string label = UiDraw.Fit(def.Outputs[i].Name, c.TextScale, (int)(nodeSize.X / 2f - 12f));
					UiDraw.Text(spriteBatch, label, new Vector2(port.X - c.PortRadius - 4f - UiDraw.TextWidth(label, c.TextScale), layout.RowTop(node, i) + c.TextTopOffset), Color.White, c.TextScale);
				}
			}

			// the node's own values, read-only until P4b adds fields
			if (text) {
				NodeValueReader reader = new NodeValueReader();
				for (int i = 0; i < def.Values.Count; i++) {
					ValueDef value = def.Values[i];
					string shown = value.IsText
						? reader.Text(node, def, value.Key)
						: string.Join(", ", reader.Numbers(node, def, value.Key).Select(n => n.ToString("0.##", CultureInfo.InvariantCulture)));
					UiDraw.Text(spriteBatch, UiDraw.Fit(value.Key + ": " + shown, c.ValueTextScale, (int)(nodeSize.X - 16f)), new Vector2(pos.X + 8f, layout.ValueTop(node, def, i) + c.TextTopOffset), c.ValueText, c.ValueTextScale);
				}
			}
		}
	}
}