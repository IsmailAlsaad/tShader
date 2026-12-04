using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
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
		private bool fullScreen;
		private Vector2 restorePosition;
		private Vector2 restoreSize;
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

		private readonly GraphEditing editing = new GraphEditing();
		private GraphEdge selectedEdge;
		private bool addMenuOpen;
		// a wire being dragged: the end that stays put (node, port index, output or input) and, when it was picked up from an input, the wire it came from
		private bool wiring;
		private GraphNode wireNode;
		private int wirePort;
		private bool wireFromOutput;
		private GraphEdge pickedEdge;
		private int pickedIndex;
		// port under the cursor, and the port a dragged wire would snap to (snapValid: the connection is allowed); refreshed every frame
		private GraphNode hoverNode;
		private int hoverIndex;
		private bool hoverIsOutput;
		private GraphNode snapNode;
		private int snapIndex;
		private bool snapValid;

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
				wiring = false;
				addMenuOpen = false;
				editor.MouseCaptured = false;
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
			if (fullScreen) {
				position = Vector2.Zero;
				size = ui;
			}
			float margin = fullScreen ? 0f : 8f;
			size.X = MathHelper.Clamp(size.X, c.PanelMinSize.X, Math.Max(c.PanelMinSize.X, ui.X - margin));
			size.Y = MathHelper.Clamp(size.Y, c.PanelMinSize.Y, Math.Max(c.PanelMinSize.Y, ui.Y - margin));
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
				selectedEdge = null;
				draggedNode = null;
				wiring = false;
				addMenuOpen = false;
				FitView(graph, table, canvasSize);
			}

			bool capture = panelRect.Contains(mouse.ToPoint()) || movingPanel || resizing || panning || draggedNode != null || wiring;
			editor.MouseCaptured = capture;
			if (capture)
				Main.LocalPlayer.mouseInterface = true;

			// frame, title bar, buttons
			UiDraw.Fill(spriteBatch, panelRect, c.PanelColor);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y + h - 1, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + w - 1, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + 1, y + 1, w - 2, c.TitleHeight), c.TitleColor);
			UiDraw.Text(spriteBatch, UiDraw.Fit("tShader editor: " + graph.Name, 0.85f, w - 150), new Vector2(x + 8, y + 5), Color.White, 0.85f);
			bool dirty = editor.IsDirty(table);
			if (UiDraw.Button(spriteBatch, new Rectangle(x + w - 24, y + 3, 20, 20), "x", mouse, click)) {
				editor.Hide();
				click = false;
			}
			if (UiDraw.Button(spriteBatch, new Rectangle(x + w - 24 - c.TitleButtonGap - c.TitleButtonWidth, y + 3, c.TitleButtonWidth, 20), fullScreen ? "Restore" : "Full screen", mouse, click)) {
				if (fullScreen) {
					fullScreen = false;
					position = restorePosition;
					size = restoreSize;
				}
				else {
					fullScreen = true;
					restorePosition = position;
					restoreSize = size;
				}
				movingPanel = false;
				resizing = false;
				click = false;
			}

			// move the window, resize it from the bottom-right corner
			Rectangle titleDrag = fullScreen ? Rectangle.Empty : new Rectangle(x, y, w - 24 - c.TitleButtonGap - c.TitleButtonWidth - 4, c.TitleHeight);
			Rectangle grip = new Rectangle(x + w - c.GripSize, y + h - c.GripSize, c.GripSize, c.GripSize);
			if (click && titleDrag.Contains(mouse.ToPoint())) {
				movingPanel = true;
				movingOffset = mouse - position;
				click = false;
			}
			if (click && !fullScreen && grip.Contains(mouse.ToPoint())) {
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

			// The + Node and Compile buttons sit in the bottom-right of the canvas. They are hit-tested here, before the canvas reacts,
			// and drawn after the canvas (the canvas draw would cover them). Ctrl + S compiles while the cursor is over the window.
			Rectangle compileRect = new Rectangle(canvasRect.Right - c.CanvasButtonMargin - c.CompileButtonWidth, canvasRect.Bottom - c.CanvasButtonMargin - c.CanvasButtonHeight, c.CompileButtonWidth, c.CanvasButtonHeight);
			Rectangle nodeButtonRect = new Rectangle(compileRect.X - c.CanvasButtonGap - c.NodeButtonWidth, compileRect.Y, c.NodeButtonWidth, c.CanvasButtonHeight);
			bool overButtons = !movingPanel && !resizing && (compileRect.Contains(mouse.ToPoint()) || nodeButtonRect.Contains(mouse.ToPoint()));
			if (click && overButtons) {
				if (compileRect.Contains(mouse.ToPoint()))
					editor.Compile();
				else
					addMenuOpen = !addMenuOpen;
				click = false;
			}
			bool ctrlDown = Main.keyState.IsKeyDown(c.CompileModifierKey) || Main.keyState.IsKeyDown(c.CompileModifierKeyAlt);
			if (ctrlDown && Pressed(c.CompileKey) && panelRect.Contains(mouse.ToPoint()) && !Main.drawingPlayerChat)
				editor.Compile();

			// canvas input
			// the temporary "+ Node" list: any click closes it (picking an item first), and it covers the canvas under it
			Rectangle menuRect = Rectangle.Empty;
			List<KeyValuePair<NodeDef, Rectangle>> menuItems = addMenuOpen && table != null ? BuildMenu(table, canvasRect, out menuRect) : new List<KeyValuePair<NodeDef, Rectangle>>();
			if (addMenuOpen && click) {
				foreach (KeyValuePair<NodeDef, Rectangle> item in menuItems) {
					if (item.Value.Contains(mouse.ToPoint())) {
						AddNodeFromMenu(editor, graph, table, item.Key, canvasSize);
						break;
					}
				}
				addMenuOpen = false;
				click = false;
			}
			bool overCanvas = canvasRect.Contains(mouse.ToPoint()) && !movingPanel && !resizing && !overButtons && !(addMenuOpen && menuRect.Contains(mouse.ToPoint()));
			if (overCanvas) {
				PlayerInput.LockVanillaMouseScroll("tShader/Editor");
				float notches = PlayerInput.ScrollWheelDeltaForUI / 120f;
				if (notches != 0f)
					ZoomAt(mouse - canvasOrigin, (float)Math.Pow(c.ZoomStep, notches));
				if (Main.keyState.IsKeyDown(c.FitKey) && !Main.oldKeyState.IsKeyDown(c.FitKey))
					FitView(graph, table, canvasSize);
				if (!wiring && !Main.drawingPlayerChat && (Pressed(c.DeleteKey) || Pressed(c.DeleteKeyAlt))) {
					if (selected != null) {
						editing.RemoveNode(graph, selected);
						selected = null;
						draggedNode = null;
						editor.MarkChanged();
					}
					else if (selectedEdge != null) {
						graph.Edges.Remove(selectedEdge);
						selectedEdge = null;
						editor.MarkChanged();
					}
				}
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
			hoverNode = null;
			if (overCanvas && !panning && !wiring && draggedNode == null)
				layout.FindPort(graph, table, world, c.PortHitPixels / zoom, null, null, out hoverNode, out hoverIndex, out hoverIsOutput);
			if (click && overCanvas) {
				if (hoverNode != null) {
					selected = null;
					selectedEdge = null;
					StartWire(graph, table);
				}
				else {
					selected = HitNode(graph, table, world);
					selectedEdge = null;
					if (selected != null) {
						draggedNode = selected;
						draggedOffset = world - new Vector2(selected.X, selected.Y);
					}
					else
						selectedEdge = layout.HitEdge(graph, table, world, c.WireHitPixels / zoom);
				}
			}
			if (wiring) {
				// the port the wire would land on: the closest port of the other kind (never the fixed end's own node)
				layout.FindPort(graph, table, world, c.SnapPixels / zoom, !wireFromOutput, wireNode, out snapNode, out snapIndex, out _);
				snapValid = snapNode != null && (wireFromOutput ? editing.CanConnect(graph, table, wireNode, wirePort, snapNode, snapIndex) : editing.CanConnect(graph, table, snapNode, snapIndex, wireNode, wirePort));
				if (!left) {
					FinishWire(editor, graph, table, world);
					wiring = false;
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
				DrawWireDrag(spriteBatch, table, ToWorld(mouse, canvasOrigin));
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

			// buttons, status bar and resize grip, in plain UI space again
			UiDraw.Button(spriteBatch, nodeButtonRect, "+ Node", mouse, false);
			UiDraw.Button(spriteBatch, compileRect, "Compile", mouse, false, dirty ? c.DirtyButton : (Color?)null);
			if (addMenuOpen && menuItems.Count > 0) {
				UiDraw.Fill(spriteBatch, new Rectangle(menuRect.X - 1, menuRect.Y - 1, menuRect.Width + 2, menuRect.Height + 2), c.PanelBorder);
				UiDraw.Fill(spriteBatch, menuRect, c.MenuColor);
				foreach (KeyValuePair<NodeDef, Rectangle> item in menuItems) {
					if (item.Value.Contains(mouse.ToPoint()))
						UiDraw.Fill(spriteBatch, item.Value, new Color(70, 90, 140));
					UiDraw.Fill(spriteBatch, new Rectangle(item.Value.X, item.Value.Y, 4, item.Value.Height), c.HeaderColor(item.Key));
					UiDraw.Text(spriteBatch, UiDraw.Fit(item.Key.DisplayName, 0.8f, item.Value.Width - 14), new Vector2(item.Value.X + 9, item.Value.Y + 2), Color.White, 0.8f);
				}
			}

			UiDraw.Fill(spriteBatch, statusRect, c.TitleColor);
			GraphCostResult cost = editor.GetCost(table);
			Color costColor = !cost.Computed ? c.BudgetUnknown : cost.Fraction > 1f ? c.BudgetOver : cost.Fraction >= c.BudgetNearFraction ? c.BudgetNear : c.BudgetOk;
			string status = cost.Text;
			if (skippedWires > 0)
				status += "  |  " + skippedWires + " wire(s) not drawn: unknown node or port";
			UiDraw.Text(spriteBatch, UiDraw.Fit(status, 0.75f, w - c.GripSize - 12), new Vector2(statusRect.X + 6, statusRect.Y + 2), costColor, 0.75f);
			if (!string.IsNullOrEmpty(editor.LastMessage))
				UiDraw.Text(spriteBatch, UiDraw.Fit(editor.LastMessage, 0.75f, w - c.GripSize - 12), new Vector2(statusRect.X + 6, statusRect.Y + 18), editor.LastOk ? Color.LightGreen : Color.OrangeRed, 0.75f);
			for (int i = 0; i < 3; i++)
				UiDraw.Fill(spriteBatch, new Rectangle(grip.Right - 4 - i * 4, grip.Bottom - 3, 2, 2), c.PanelBorder);
		}

		private bool Pressed(Keys key)
		{
			return Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);
		}

		// A click on a port (hoverNode): from an output or a free input it starts a new wire; from an input that already has a wire it picks that wire up,
		// so the wire follows the cursor from its output end. The picked wire is out of the graph until the drop (FinishWire puts it back or leaves it removed).
		private void StartWire(GraphModel graph, NodeTable table)
		{
			pickedEdge = null;
			NodeDef hoverDef = table.Get(hoverNode.Type);
			GraphEdge existing = hoverIsOutput ? null : editing.EdgeInto(graph, hoverNode.Id, hoverDef.Inputs[hoverIndex].Name);
			if (existing != null) {
				GraphNode source = layout.NodesById(graph).TryGetValue(existing.FromNode ?? "", out GraphNode found) ? found : null;
				NodeDef sourceDef = source == null ? null : table.Get(source.Type);
				int sourceIndex = sourceDef == null ? -1 : sourceDef.Outputs.FindIndex(p => p.Name == existing.FromPort);
				if (sourceIndex >= 0) {
					pickedIndex = graph.Edges.IndexOf(existing);
					pickedEdge = existing;
					graph.Edges.RemoveAt(pickedIndex);
					wireNode = source;
					wirePort = sourceIndex;
					wireFromOutput = true;
					wiring = true;
					return;
				}
			}
			wireNode = hoverNode;
			wirePort = hoverIndex;
			wireFromOutput = hoverIsOutput;
			wiring = true;
		}

		// The drop. A valid snap connects (replacing whatever was on that input). Otherwise a new wire is simply discarded; a picked-up wire goes back
		// where it was if it was dropped on a port or a node that does not accept it, and stays removed if it was dropped on empty canvas.
		private void FinishWire(EditorSystem editor, GraphModel graph, NodeTable table, Vector2 world)
		{
			if (snapNode != null && snapValid) {
				GraphNode outNode = wireFromOutput ? wireNode : snapNode;
				int outIndex = wireFromOutput ? wirePort : snapIndex;
				GraphNode inNode = wireFromOutput ? snapNode : wireNode;
				int inIndex = wireFromOutput ? snapIndex : wirePort;
				editing.Connect(graph, outNode, table.Get(outNode.Type).Outputs[outIndex].Name, inNode, table.Get(inNode.Type).Inputs[inIndex].Name);
				editor.MarkChanged();
			}
			else if (pickedEdge != null) {
				if (snapNode != null || HitNode(graph, table, world) != null)
					graph.Edges.Insert(Math.Min(pickedIndex, graph.Edges.Count), pickedEdge);
				else
					editor.MarkChanged();
			}
			pickedEdge = null;
		}

		private void DrawCurve(SpriteBatch spriteBatch, Vector2 a, Vector2 d, Color color, float thickness)
		{
			Vector2[] points = layout.WirePoints(a, d);
			for (int i = 1; i < points.Length; i++)
				UiDraw.Line(spriteBatch, points[i - 1], points[i], thickness, color);
		}

		// The wire being dragged: from the fixed end to the cursor, or to the port it would snap to (red when that connection is not allowed).
		private void DrawWireDrag(SpriteBatch spriteBatch, NodeTable table, Vector2 world)
		{
			NodeDef def = wiring ? table?.Get(wireNode.Type) : null;
			if (def == null)
				return;
			PortDef port = wireFromOutput ? def.Outputs[wirePort] : def.Inputs[wirePort];
			Vector2 anchor = wireFromOutput ? layout.OutputPort(wireNode, wirePort) : layout.InputPort(wireNode, wirePort);
			Vector2 free = world;
			Color color = Controls.PortColor(port.Type);
			if (snapNode != null) {
				free = wireFromOutput ? layout.InputPort(snapNode, snapIndex) : layout.OutputPort(snapNode, snapIndex);
				if (!snapValid)
					color = Controls.SnapInvalid;
			}
			if (wireFromOutput)
				DrawCurve(spriteBatch, anchor, free, color, Controls.WireThickness);
			else
				DrawCurve(spriteBatch, free, anchor, color, Controls.WireThickness);
		}

		private void DrawPort(SpriteBatch spriteBatch, GraphNode node, int index, bool isOutput, Vector2 port, Color color)
		{
			EditorControls c = Controls;
			bool hover = node == hoverNode && index == hoverIndex && isOutput == hoverIsOutput;
			bool anchor = wiring && node == wireNode && index == wirePort && isOutput == wireFromOutput;
			bool snap = wiring && node == snapNode && index == snapIndex && isOutput != wireFromOutput;
			Color ring = c.NodeBorder;
			float grow = 1f;
			if (snap) {
				ring = snapValid ? c.SnapValid : c.SnapInvalid;
				grow = 1.5f;
			}
			else if (hover || anchor) {
				ring = Color.White;
				grow = 1.35f;
			}
			Vector2 dot = new Vector2(c.PortRadius * 2f * grow);
			Vector2 border = new Vector2(c.BorderWidth);
			UiDraw.FillF(spriteBatch, port - dot / 2f - border, dot + border * 2f, ring);
			UiDraw.FillF(spriteBatch, port - dot / 2f, dot, color);
		}

		// The temporary "+ Node" list: every node-table entry, in columns that fit the canvas height, in the canvas corner.
		private List<KeyValuePair<NodeDef, Rectangle>> BuildMenu(NodeTable table, Rectangle canvasRect, out Rectangle menuRect)
		{
			EditorControls c = Controls;
			List<NodeDef> defs = table.All.ToList();
			int perColumn = Math.Max(1, (canvasRect.Height - 8) / c.MenuItemHeight);
			int columns = (defs.Count + perColumn - 1) / perColumn;
			menuRect = new Rectangle(canvasRect.X + 4, canvasRect.Y + 4, columns * c.MenuColumnWidth, Math.Min(defs.Count, perColumn) * c.MenuItemHeight);
			List<KeyValuePair<NodeDef, Rectangle>> items = new List<KeyValuePair<NodeDef, Rectangle>>();
			for (int i = 0; i < defs.Count; i++)
				items.Add(new KeyValuePair<NodeDef, Rectangle>(defs[i], new Rectangle(menuRect.X + i / perColumn * c.MenuColumnWidth, menuRect.Y + i % perColumn * c.MenuItemHeight, c.MenuColumnWidth, c.MenuItemHeight)));
			return items;
		}

		// A new node goes in the middle of the visible canvas, nudged so it never lands exactly on another one, and is selected.
		private void AddNodeFromMenu(EditorSystem editor, GraphModel graph, NodeTable table, NodeDef def, Vector2 canvasSize)
		{
			Vector2 position = (canvasSize / 2f - pan) / zoom - layout.Size(def) / 2f;
			position = new Vector2((float)Math.Round(position.X), (float)Math.Round(position.Y));
			while (graph.Nodes.Any(n => Math.Abs(n.X - position.X) < 8f && Math.Abs(n.Y - position.Y) < 8f))
				position += new Vector2(24f, 24f);
			selected = editing.AddNode(graph, table, def, position);
			selectedEdge = null;
			editor.MarkChanged();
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
			Dictionary<string, GraphNode> byId = layout.NodesById(graph);
			int skipped = 0;
			foreach (GraphEdge edge in graph.Edges) {
				if (!layout.EdgeEnds(byId, table, edge, out Vector2 start, out Vector2 end, out PortType type)) {
					skipped++;
					continue;
				}
				bool isSelected = edge == selectedEdge;
				DrawCurve(spriteBatch, start, end, isSelected ? Controls.SelectedBorder : Controls.PortColor(type), isSelected ? Controls.WireThickness * Controls.SelectedWireScale : Controls.WireThickness);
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
			string title = def == null ? "Unknown: " + node.Type : def.DisplayName;
			UiDraw.Text(spriteBatch, UiDraw.Fit(title, c.HeaderTextScale, (int)(nodeSize.X - (text ? 44f : 12f))), pos + new Vector2(6f, 3f), Color.White, c.HeaderTextScale);
			if (text) {
				string id = UiDraw.Fit(node.Id, c.ValueTextScale, 40);
				UiDraw.Text(spriteBatch, id, pos + new Vector2(nodeSize.X - 6f - UiDraw.TextWidth(id, c.ValueTextScale), 4f), c.ValueText, c.ValueTextScale);
			}
			if (def == null)
				return;

			Vector2 dot = new Vector2(c.PortRadius * 2f);
			for (int i = 0; i < def.Inputs.Count; i++) {
				Vector2 port = layout.InputPort(node, i);
				DrawPort(spriteBatch, node, i, false, port, c.PortColor(def.Inputs[i].Type));
				if (text)
					UiDraw.Text(spriteBatch, UiDraw.Fit(def.Inputs[i].Name, c.TextScale, (int)(nodeSize.X / 2f - 12f)), new Vector2(port.X + c.PortRadius + 4f, layout.RowTop(node, i) + c.TextTopOffset), Color.White, c.TextScale);
			}
			for (int i = 0; i < def.Outputs.Count; i++) {
				Vector2 port = layout.OutputPort(node, i);
				DrawPort(spriteBatch, node, i, true, port, c.PortColor(def.Outputs[i].Type));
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