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
using Terraria.Utilities.FileBrowser;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;
using tShader.Preview;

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
		private ThumbnailSystem thumbs => ModContent.GetInstance<ThumbnailSystem>();
		// P6k2: the canvas matrix of this frame, for the thumbnails' nested SpriteBatch passes
		private Matrix drawMatrix;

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
		// every selected node (drawn last, moved and deleted together), and every selected wire (the box and Shift / Ctrl + click add to them)
		private readonly HashSet<GraphNode> selection = new HashSet<GraphNode>();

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
		// each dragged node's offset from the cursor at the press, so the whole selection keeps its shape
		private readonly Dictionary<GraphNode, Vector2> dragOffsets = new Dictionary<GraphNode, Vector2>();
		private Vector2 dragPress;
		private bool dragMoved;
		// a click (no movement) on a node inside a multi-selection narrows the selection to that node on release
		private GraphNode collapseTo;
		// marquee: pending from the press on empty canvas until the cursor moves far enough, then a box until release
		private bool boxPending;
		private bool boxActive;
		private bool boxAdditive;
		private Vector2 boxPress;
		private Vector2 boxWorldStart;
		private Vector2 boxWorldEnd;
		private readonly HashSet<GraphNode> boxBase = new HashSet<GraphNode>();
		private readonly HashSet<GraphEdge> edgeBase = new HashSet<GraphEdge>();

		private readonly GraphEditing editing = new GraphEditing();
		private readonly EditorMenus menus;
		private readonly EditorValueEdit valueEdit;
		// P4b4b: the color picker popup of the Color node's value, and the reader that writes the live numbers into the node
		private readonly EditorColorPicker colorPicker;
		private readonly NodeValueReader colorReader = new NodeValueReader();
		// P6e: the Float Properties popup, and the canvas rectangle of the last frame (so a popup opened from a menu result can place itself)
		private readonly EditorFloatProps floatProps;
		private Rectangle lastCanvasRect;
		private readonly TextureSlots textureSlots = new TextureSlots();
		// P4b4c: the slots of the graph being drawn (cached in EditorSystem), for the automatic slot rows
		private TextureSlotMap slotMap;
		private readonly HashSet<GraphEdge> selectedEdges = new HashSet<GraphEdge>();
		private bool previousRight;
		private UiSound Sound => Terraria.ModLoader.ModContent.GetInstance<UiSound>();
		// what the open popup is for: the world point a picked node goes to, the wire that opened the
		// search menu (searchFromNode is its fixed end: port index and side; null when no wire is involved), and the node the node menu / rename box acts on
		private Vector2 searchWorld;
		private GraphNode searchFromNode;
		private int searchFromPort;
		private bool searchFromOutput;
		private GraphNode menuNode;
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
			menus = new EditorMenus(Controls);
			valueEdit = new EditorValueEdit(Controls, layout);
			colorPicker = new EditorColorPicker(Controls);
			floatProps = new EditorFloatProps(Controls);
		}

		public void Draw(EditorSystem editor, SpriteBatch spriteBatch)
		{
			bool left = Main.mouseLeft;
			bool click = left && !previousLeft;
			previousLeft = left;
			bool middle = Main.mouseMiddle;
			bool middleClick = middle && !previousMiddle;
			previousMiddle = middle;
			bool right = Main.mouseRight;
			bool rightClick = right && !previousRight;
			previousRight = right;

			GraphModel graph = editor.Graph;
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			slotMap = editor.Visible && graph != null && table != null ? editor.GetTextureSlots(table) : null;
			SplitWidths splitWidths = new SplitWidths();
			layout.OutputCounts = editor.Visible && graph != null && table != null ? splitWidths.Counts(graph, table) : null;
			layout.OutputLabels = layout.OutputCounts == null ? null : splitWidths.Labels(layout.OutputCounts);
			layout.OpenThumbs = thumbs.Open;
			if (!editor.Visible || !DevToolGuard.Allowed || Main.gameMenu || graph == null) {
				movingPanel = false;
				resizing = false;
				panning = false;
				draggedNode = null;
				boxPending = false;
				boxActive = false;
				collapseTo = null;
				wiring = false;
				menus.Close();
				valueEdit.Cancel();
				AbortColorPicker(editor);
				AbortFloatProps(editor);
				editor.TextCaptured = false;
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
			lastCanvasRect = canvasRect;
			Rectangle statusRect = new Rectangle(x + 1, canvasRect.Bottom, w - 2, c.StatusHeight);
			Vector2 canvasOrigin = new Vector2(canvasRect.X, canvasRect.Y);
			Vector2 canvasSize = new Vector2(canvasRect.Width, canvasRect.Height);
			Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY);
			// The preview panel draws above this window. While the cursor is over it this window sees no cursor and no click (a drag, a wire, a box or a color
			// slider that already started goes on).
			bool gestureRunning = movingPanel || resizing || panning || draggedNode != null || boxPending || boxActive || wiring || colorPicker.Dragging || floatProps.Dragging;
			if (!gestureRunning && ModContent.GetInstance<UiOcclusion>().PreviewCovers(mouse)) {
				mouse = new Vector2(-10000f, -10000f);
				click = false;
				rightClick = false;
				middleClick = false;
			}

			if (graph != shownGraph) {
				shownGraph = graph;
				AbortColorPicker(editor);
				AbortFloatProps(editor);
				selection.Clear();
				selectedEdges.Clear();
				draggedNode = null;
				boxPending = false;
				boxActive = false;
				collapseTo = null;
				wiring = false;
				menus.Close();
				FitView(graph, table, canvasSize);
			}
			// a wire that left the graph (its node was deleted, an input was rewired) is no longer selected
			selectedEdges.RemoveWhere(edge => !graph.Edges.Contains(edge));

			// P6l: the leave-unsaved question. SyncLeave opens or drops the popup for the pending action. While the popup is open it is handled first and the rest of
			// the window sees no cursor and no click (the real cursor is kept for the capture test below and for the popup's own hover).
			SyncLeave(editor);
			Vector2 realMouse = mouse;
			bool leaveModal = menus.Modal;
			if (leaveModal) {
				MenuResult leaveResult = menus.HandleInput(mouse, ref click, ref rightClick, canvasRect);
				if (leaveResult.Kind != MenuResultKind.None)
					RunMenuResult(editor, graph, table, leaveResult, canvasSize);
				click = false;
				rightClick = false;
				middleClick = false;
				mouse = new Vector2(-10000f, -10000f);
			}

			bool capture = panelRect.Contains((leaveModal ? realMouse : mouse).ToPoint()) || movingPanel || resizing || panning || draggedNode != null || boxPending || wiring;

			if (capture) {
				Main.LocalPlayer.mouseInterface = true;
				ModContent.GetInstance<UiOcclusion>().Mark();
			}

			// frame, title bar, buttons
			UiDraw.Fill(spriteBatch, panelRect, c.PanelColor);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y + h - 1, w, 1), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + w - 1, y, 1, h), c.PanelBorder);
			UiDraw.Fill(spriteBatch, new Rectangle(x + 1, y + 1, w - 2, c.TitleHeight), c.TitleColor);
			UiDraw.Text(spriteBatch, UiDraw.Fit("tShader editor: " + graph.Name + (editor.IsUnsaved() ? " *" : ""), 0.85f, w - 150), new Vector2(x + 8, y + 5), Color.White, 0.85f);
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

			// The Import, Export, Save, Open and Compile buttons sit in the bottom-right of the canvas. They are hit-tested here, before the canvas reacts,
			// and drawn after the canvas (the canvas draw would cover them). Ctrl + S compiles while the cursor is over the window.
			Rectangle compileRect = new Rectangle(canvasRect.Right - c.CanvasButtonMargin - c.CompileButtonWidth, canvasRect.Bottom - c.CanvasButtonMargin - c.CanvasButtonHeight, c.CompileButtonWidth, c.CanvasButtonHeight);
			Rectangle openRect = new Rectangle(compileRect.X - c.CanvasButtonGap - c.OpenButtonWidth, compileRect.Y, c.OpenButtonWidth, c.CanvasButtonHeight);
			Rectangle saveRect = new Rectangle(openRect.X - c.CanvasButtonGap - c.SaveButtonWidth, compileRect.Y, c.SaveButtonWidth, c.CanvasButtonHeight);
			Rectangle exportRect = new Rectangle(saveRect.X - c.CanvasButtonGap - c.ExportButtonWidth, compileRect.Y, c.ExportButtonWidth, c.CanvasButtonHeight);
			Rectangle importRect = new Rectangle(exportRect.X - c.CanvasButtonGap - c.ImportButtonWidth, compileRect.Y, c.ImportButtonWidth, c.CanvasButtonHeight);
			// P6k3: Expand / Collapse nodes and Mute sit in the top-left corner of the canvas (Mute used to be in the title bar)
			Rectangle thumbAllRect = new Rectangle(canvasRect.X + c.CanvasButtonMargin, canvasRect.Y + c.CanvasButtonMargin, c.ThumbAllButtonWidth, c.CanvasButtonHeight);
			Rectangle muteRect = new Rectangle(thumbAllRect.Right + c.CanvasButtonGap, thumbAllRect.Y, c.MuteButtonWidth, c.CanvasButtonHeight);
			bool overButtons = !movingPanel && !resizing && !colorPicker.Covers(mouse) && !floatProps.Covers(mouse) && (compileRect.Contains(mouse.ToPoint()) || openRect.Contains(mouse.ToPoint()) || saveRect.Contains(mouse.ToPoint()) || exportRect.Contains(mouse.ToPoint()) || importRect.Contains(mouse.ToPoint()) || thumbAllRect.Contains(mouse.ToPoint()) || muteRect.Contains(mouse.ToPoint()));
			// P4b4a: the open value field. Enter accepts, Escape cancels, a click anywhere else accepts first, so Compile and every other control see the new value.
			if (valueEdit.Active) {
				if (table == null || !graph.Nodes.Contains(valueEdit.Node))
					valueEdit.Cancel();
				else {
					TextInputResult typed = valueEdit.Update();
					if (typed == TextInputResult.Accepted)
						FinishValueEdit(editor, graph, table, false);
					else if (typed == TextInputResult.Cancelled)
						valueEdit.Cancel();
					else if ((click || rightClick) && !valueEdit.ActiveField(table).Contains(ToWorld(mouse, canvasOrigin).ToPoint()))
						FinishValueEdit(editor, graph, table, true);
				}
			}
			// P4b4b: the open color picker. Sliders and the hex field write the live color into the node and the preview; Enter or a click elsewhere accepts
			// (one undo step), Escape restores the old color. A click on the node's own color row closes it, and a click inside it never reaches the canvas.
			if (colorPicker.Active) {
				NodeDef pickDef = table == null || colorPicker.Node == null ? null : table.Get(colorPicker.Node.Type);
				int pickRow = pickDef == null ? -1 : pickDef.Values.FindIndex(v => v.Key == colorPicker.Key);
				if (pickRow < 0 || !graph.Nodes.Contains(colorPicker.Node))
					colorPicker.Close();
				else if (click && !colorPicker.Covers(mouse) && valueEdit.Field(colorPicker.Node, pickDef, pickRow).Contains(ToWorld(mouse, canvasOrigin).ToPoint())) {
					FinishColorPicker(editor, true);
					click = false;
				}
				else {
					ColorPickResult picked = colorPicker.Update(mouse, left, click, rightClick, canvasRect);
					if (picked == ColorPickResult.Live) {
						WriteColor(editor, colorPicker.Numbers());
						Sound?.Play(UiSoundKind.Tick);
					}
					else if (picked == ColorPickResult.Accept)
						FinishColorPicker(editor, true);
					else if (picked == ColorPickResult.Cancel)
						FinishColorPicker(editor, false);
					if (colorPicker.Active && colorPicker.Covers(mouse)) {
						click = false;
						rightClick = false;
						middleClick = false;
					}
				}
			}
			// P6e: the open Properties popup (EditorFloatProps), handled like the color picker above: live edits, Enter or a click elsewhere accepts
			// (one undo step), Escape restores. A click inside it never reaches the canvas.
			if (floatProps.Active) {
				if (!graph.Nodes.Contains(floatProps.Node))
					floatProps.Close();
				else {
					PropsResult propsResult = floatProps.Update(mouse, left, click, rightClick, canvasRect);
					if (propsResult == PropsResult.Live) {
						WriteProps(editor);
						Sound?.Play(UiSoundKind.Tick);
					}
					else if (propsResult == PropsResult.Accept)
						FinishFloatProps(editor, true);
					else if (propsResult == PropsResult.Cancel)
						FinishFloatProps(editor, false);
					if (floatProps.Active && floatProps.Covers(mouse)) {
						click = false;
						rightClick = false;
						middleClick = false;
					}
				}
			}
			if (click && overButtons) {
				// the Open button's own sound is the list opening
				if (!openRect.Contains(mouse.ToPoint()))
					Sound?.Play(UiSoundKind.Click);
				if (compileRect.Contains(mouse.ToPoint())) {
					menus.Close();
					editor.Compile();
				}
				else if (importRect.Contains(mouse.ToPoint())) {
					menus.Close();
					PickImportFile(editor);
				}
				else if (thumbAllRect.Contains(mouse.ToPoint())) {
					menus.Close();
					ToggleAllThumbs(graph, table);
				}
				else if (muteRect.Contains(mouse.ToPoint())) {
					UiSound muteSound = ModContent.GetInstance<UiSound>();
					muteSound.Muted = !muteSound.Muted;
				}
				else if (exportRect.Contains(mouse.ToPoint())) {
					menus.Close();
					PickExportFolder(editor);
				}
				else if (saveRect.Contains(mouse.ToPoint())) {
					menus.Close();
					RunSave(editor, saveRect);
				}
				else if (openRect.Contains(mouse.ToPoint())) {
					// Open toggles the file list; it opens upward from the button
					bool wasOpen = menus.Kind == MenuKind.Open;
					menus.Close();
					if (!wasOpen)
						menus.OpenFiles(new Vector2(openRect.X, openRect.Y - 4), true, editor.ListGraphFiles());
				}
				click = false;
			}
			bool ctrlDown = Main.keyState.IsKeyDown(c.CompileModifierKey) || Main.keyState.IsKeyDown(c.CompileModifierKeyAlt);
			// while a popup text field is open every editor hotkey is off (the typed letters, Backspace and Ctrl + V belong to the field)
			bool typing = menus.TextActive || menus.Modal || valueEdit.Active || colorPicker.Active || floatProps.Active || Terraria.ModLoader.ModContent.GetInstance<PreviewSystem>().TextCaptured;
			// Ctrl + S compiles; Ctrl + Shift + S opens the Save As box (P4b4d)
			bool shiftHeld = Main.keyState.IsKeyDown(c.AddModifierKey) || Main.keyState.IsKeyDown(c.AddModifierKeyAlt);
			if (ctrlDown && !typing && Pressed(c.CompileKey) && panelRect.Contains(mouse.ToPoint()) && !Main.drawingPlayerChat) {
				if (shiftHeld)
					OpenSaveAsBox(editor, saveRect);
				else
					editor.Compile();
			}
			// Ctrl + Z undoes; Ctrl + Y or Ctrl + Shift + Z redoes. Off while a drag, a wire or a box is in progress, so a step is never taken mid-gesture.
			if (ctrlDown && !typing && !wiring && draggedNode == null && !boxPending && !Main.drawingPlayerChat && panelRect.Contains(mouse.ToPoint())) {
				bool shiftDown = Main.keyState.IsKeyDown(c.AddModifierKey) || Main.keyState.IsKeyDown(c.AddModifierKeyAlt);
				if (Pressed(c.RedoKey) || (shiftDown && Pressed(c.UndoKey)))
					RunHistory(editor, graph, true);
				else if (Pressed(c.UndoKey))
					RunHistory(editor, graph, false);
			}
			// Ctrl + C / Ctrl + V work while the cursor is over the window; paste drops the group's top-left at the cursor when it is over the canvas
			if (ctrlDown && !typing && table != null && !wiring && !Main.drawingPlayerChat && panelRect.Contains(mouse.ToPoint())) {
				if (Pressed(c.CopyKey))
					CopySelection(editor, graph, table);
				else if (Pressed(c.PasteKey))
					PasteClipboard(editor, graph, table, canvasRect.Contains(mouse.ToPoint()) && !overButtons ? ToWorld(mouse, canvasOrigin) : (Vector2?)null);
			}

			// canvas input
			// the popups (search menu, node menu, rename box) take every click while one is open and cover the canvas under them
			if (table != null) {
				MenuResult picked = menus.HandleInput(mouse, ref click, ref rightClick, canvasRect);
				if (picked.Kind != MenuResultKind.None)
					RunMenuResult(editor, graph, table, picked, canvasSize);
			}
			editor.TextCaptured = menus.TextActive || menus.Modal || valueEdit.Active || colorPicker.Active || floatProps.Active || Terraria.ModLoader.ModContent.GetInstance<PreviewSystem>().TextCaptured;
			bool overCanvas = canvasRect.Contains(mouse.ToPoint()) && !movingPanel && !resizing && !overButtons && !menus.Covers(mouse) && !colorPicker.Covers(mouse) && !floatProps.Covers(mouse);
			if (overCanvas) {
				PlayerInput.LockVanillaMouseScroll("tShader/Editor");
				float notches = PlayerInput.ScrollWheelDeltaForUI / 120f;
				if (notches != 0f)
					ZoomAt(mouse - canvasOrigin, (float)Math.Pow(c.ZoomStep, notches));
				if (!typing && Main.keyState.IsKeyDown(c.FitKey) && !Main.oldKeyState.IsKeyDown(c.FitKey))
					FitView(graph, table, canvasSize);
				if (!typing && !wiring && !Main.drawingPlayerChat && (Pressed(c.DeleteKey) || Pressed(c.DeleteKeyAlt))) {
					if (selection.Count > 0 || selectedEdges.Count > 0)
						DeleteSelection(editor, graph);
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
			// Click a node: select only it. Shift or Ctrl + click toggles it. A press on empty canvas waits to see whether it becomes a box.
			bool additive = ctrlDown || Main.keyState.IsKeyDown(c.AddModifierKey) || Main.keyState.IsKeyDown(c.AddModifierKeyAlt);
			// P6k2: a click on a node's thumbnail toggle opens or closes it; a click on an open thumbnail shows the node's next output
			if (click && overCanvas && hoverNode == null && table != null && zoom >= c.TextHideZoom && !altDown && TryThumbClick(editor, graph, table, world)) {
				click = false;
				Sound?.Play(UiSoundKind.Click);
			}
			// P4b4a: a click on an editable value row edits it instead of selecting or dragging the node
			if (click && overCanvas && hoverNode == null && table != null && zoom >= c.TextHideZoom && !altDown && TryValueClick(editor, graph, table, world, canvasOrigin, canvasRect)) {
				click = false;
				Sound?.Play(UiSoundKind.Click);
			}
			if (click && overCanvas) {
				if (hoverNode != null) {
					selection.Clear();
					selectedEdges.Clear();
					StartWire(graph, table);
				}
				else {
					GraphNode hit = HitNode(graph, table, world);
					if (hit != null) {
						if (!additive)
							selectedEdges.Clear();
						bool wasSelected = selection.Contains(hit);
						if (additive && wasSelected)
							selection.Remove(hit);
						else {
							if (!additive && !wasSelected)
								selection.Clear();
							selection.Add(hit);
							BeginDrag(hit, world, mouse);
							if (!additive && wasSelected && selection.Count > 1)
								collapseTo = hit;
						}
					}
					else {
						boxPending = true;
						boxActive = false;
						boxAdditive = additive;
						boxPress = mouse;
						boxWorldStart = world;
						boxWorldEnd = world;
						boxBase.Clear();
						edgeBase.Clear();
						if (additive) {
							foreach (GraphNode node in selection)
								boxBase.Add(node);
							foreach (GraphEdge edge in selectedEdges)
								edgeBase.Add(edge);
						}
					}
				}
			}
			// P6j: right-click on an input box puts the table default back (no menu)
			if (rightClick && overCanvas && table != null && !panning && !wiring && draggedNode == null && !boxPending && zoom >= c.TextHideZoom && TryInputBoxReset(editor, graph, table, world)) {
				rightClick = false;
				Sound?.Play(UiSoundKind.Click);
			}
			// right-click: on a node its menu (the clicked node joins the selection unless it is already in it), on empty canvas the search menu at the cursor
			if (rightClick && overCanvas && table != null && !panning && !wiring && draggedNode == null && !boxPending) {
				GraphNode rightHit = HitNode(graph, table, world);
				if (rightHit != null) {
					if (!selection.Contains(rightHit)) {
						selection.Clear();
						selection.Add(rightHit);
					}
					selectedEdges.Clear();
					menuNode = rightHit;
					menus.OpenNode(mouse, table.Get(rightHit.Type));
				}
				else {
					searchFromNode = null;
					BeginSearch(graph, table, mouse, false, world);
				}
			}
			if (wiring) {
				// the port the wire would land on: the closest port of the other kind (never the fixed end's own node)
				layout.FindPort(graph, table, world, c.SnapPixels / zoom, !wireFromOutput, wireNode, out snapNode, out snapIndex, out _);
				snapValid = snapNode != null && (wireFromOutput ? editing.CanConnect(graph, table, wireNode, wirePort, snapNode, snapIndex) : editing.CanConnect(graph, table, snapNode, snapIndex, wireNode, wirePort));
				if (!left) {
					FinishWire(editor, graph, table, world, mouse, overCanvas);
					wiring = false;
				}
			}
			if (draggedNode != null) {
				if (left) {
					if (!dragMoved && Vector2.Distance(mouse, dragPress) > c.MarqueeStartPixels) {
						dragMoved = true;
						Sound?.Play(UiSoundKind.Grab);
					}
					// a click on a node inside a multi-selection waits for real movement, so a plain click can narrow the selection instead
					if (dragMoved || collapseTo == null) {
						foreach (KeyValuePair<GraphNode, Vector2> offset in dragOffsets) {
							offset.Key.X = world.X - offset.Value.X;
							offset.Key.Y = world.Y - offset.Value.Y;
						}
					}
				}
				else {
					if (!dragMoved && collapseTo != null) {
						selection.Clear();
						selection.Add(collapseTo);
					}
					if (dragMoved)
						Sound?.Play(UiSoundKind.Drop);
					draggedNode = null;
					collapseTo = null;
					dragOffsets.Clear();
					editor.NoteMoved();
				}
			}
			if (boxPending) {
				if (left) {
					boxWorldEnd = world;
					if (!boxActive && Vector2.Distance(mouse, boxPress) > c.MarqueeStartPixels)
						boxActive = true;
					if (boxActive)
						SelectBox(graph, table);
				}
				else {
					// released without moving: a plain click on empty canvas clears the selection and picks the wire under the cursor, if any; with Shift or Ctrl the wire is toggled
					if (!boxActive) {
						if (!boxAdditive) {
							selection.Clear();
							selectedEdges.Clear();
						}
						GraphEdge clicked = layout.HitEdge(graph, table, boxWorldStart, c.WireHitPixels / zoom);
						if (clicked != null && (!boxAdditive || !selectedEdges.Remove(clicked)))
							selectedEdges.Add(clicked);
					}
					boxPending = false;
					boxActive = false;
				}
			}

			// one undo step per finished user action: nothing is recorded while a node, a wire or a box is still being dragged
			if (draggedNode == null && !wiring && !boxPending)
				editor.CommitHistory();

			thumbs.Update(editor, graph, table, layout, c);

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
				drawMatrix = canvasMatrix;
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, scissor, null, canvasMatrix);
				DrawGrid(spriteBatch, canvasSize);
				skippedWires = DrawWires(spriteBatch, graph, table);
				DrawWireDrag(spriteBatch, table, ToWorld(mouse, canvasOrigin));
				DrawPendingWire(spriteBatch, table);
				foreach (GraphNode node in graph.Nodes) {
					if (!selection.Contains(node))
						DrawNode(spriteBatch, graph, node, table, canvasSize);
				}
				foreach (GraphNode node in graph.Nodes) {
					if (selection.Contains(node))
						DrawNode(spriteBatch, graph, node, table, canvasSize);
				}
				if (boxActive)
					DrawBox(spriteBatch);
				spriteBatch.End();
				device.ScissorRectangle = oldClip;
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.UIScaleMatrix);
			}

			// buttons, status bar and resize grip, in plain UI space again
			UiDraw.Button(spriteBatch, importRect, "Import", mouse, false);
			UiDraw.Button(spriteBatch, exportRect, "Export", mouse, false);
			UiDraw.Button(spriteBatch, saveRect, "Save", mouse, false);
			UiDraw.Button(spriteBatch, openRect, "Open", mouse, false);
			UiDraw.Button(spriteBatch, compileRect, "Compile", mouse, false, dirty ? c.DirtyButton : (Color?)null);
			UiDraw.Button(spriteBatch, thumbAllRect, AllThumbsOpen(graph, table) ? "Collapse nodes" : "Expand nodes", mouse, false);
			UiSound muteDraw = ModContent.GetInstance<UiSound>();
			UiDraw.Button(spriteBatch, muteRect, muteDraw.Muted ? "Unmute" : "Mute", mouse, false, muteDraw.Muted ? c.MuteButtonColor : (Color?)null);
			if (menus.Modal)
				UiDraw.Fill(spriteBatch, panelRect, c.LeaveDim);
			menus.Draw(spriteBatch, menus.Modal ? realMouse : mouse);
			colorPicker.Draw(spriteBatch, mouse);
			floatProps.Draw(spriteBatch, mouse);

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

		// Starts dragging the selection: every selected node keeps its offset from the cursor.
		private void BeginDrag(GraphNode hit, Vector2 world, Vector2 mouse)
		{
			draggedNode = hit;
			collapseTo = null;
			dragMoved = false;
			dragPress = mouse;
			dragOffsets.Clear();
			foreach (GraphNode node in selection)
				dragOffsets[node] = world - new Vector2(node.X, node.Y);
		}

		// The box selects every node whose rectangle it touches and every wire whose curve it touches; with Shift or Ctrl held at the press it adds to what was selected before.
		private void SelectBox(GraphModel graph, NodeTable table)
		{
			Vector2 min = Vector2.Min(boxWorldStart, boxWorldEnd);
			Vector2 max = Vector2.Max(boxWorldStart, boxWorldEnd);
			selection.Clear();
			foreach (GraphNode node in boxBase) {
				if (graph.Nodes.Contains(node))
					selection.Add(node);
			}
			foreach (GraphNode node in graph.Nodes) {
				Vector2 nodeSize = layout.Size(node, table?.Get(node.Type));
				if (node.X <= max.X && node.X + nodeSize.X >= min.X && node.Y <= max.Y && node.Y + nodeSize.Y >= min.Y)
					selection.Add(node);
			}
			selectedEdges.Clear();
			foreach (GraphEdge edge in edgeBase) {
				if (graph.Edges.Contains(edge))
					selectedEdges.Add(edge);
			}
			foreach (GraphEdge edge in layout.EdgesInBox(graph, table, min, max))
				selectedEdges.Add(edge);
		}

		// A translucent fill with a border, in canvas space.
		private void DrawBox(SpriteBatch spriteBatch)
		{
			Vector2 min = Vector2.Min(boxWorldStart, boxWorldEnd);
			Vector2 span = Vector2.Max(boxWorldStart, boxWorldEnd) - min;
			float line = Math.Max(1f, 1f / zoom);
			UiDraw.FillF(spriteBatch, min, span, Controls.MarqueeFill);
			UiDraw.FillF(spriteBatch, min, new Vector2(span.X, line), Controls.MarqueeBorder);
			UiDraw.FillF(spriteBatch, new Vector2(min.X, min.Y + span.Y - line), new Vector2(span.X, line), Controls.MarqueeBorder);
			UiDraw.FillF(spriteBatch, min, new Vector2(line, span.Y), Controls.MarqueeBorder);
			UiDraw.FillF(spriteBatch, new Vector2(min.X + span.X - line, min.Y), new Vector2(line, span.Y), Controls.MarqueeBorder);
		}

		// Ctrl + C: copies the selected nodes and the wires between them into the editor's clipboard. Output nodes are skipped.
		private void CopySelection(EditorSystem editor, GraphModel graph, NodeTable table)
		{
			if (selection.Count == 0)
				return;
			EditorClipboard clip = editing.Copy(graph, table, selection, out int skipped);
			if (clip == null) {
				editor.SetMessage("Nothing copied: an Output node cannot be copied (a graph has only one).", false);
				return;
			}
			editor.Clipboard = clip;
			editor.SetMessage("Copied " + clip.Nodes.Count + " node(s)" + (skipped > 0 ? "; the Output node was skipped." : "."), true);
			Sound?.Play(UiSoundKind.Click);
		}

		// Ctrl + V: pastes with fresh ids. The group's top-left goes to the cursor when it is over the canvas (at is not null), otherwise
		// PasteOffset from where the nodes were copied. The pasted nodes become the selection.
		private void PasteClipboard(EditorSystem editor, GraphModel graph, NodeTable table, Vector2? at)
		{
			EditorClipboard clip = editor.Clipboard;
			if (clip == null || clip.Nodes.Count == 0)
				return;
			Vector2 topLeft = at ?? clip.Origin + new Vector2(Controls.PasteOffset);
			topLeft = new Vector2((float)Math.Round(topLeft.X), (float)Math.Round(topLeft.Y));
			List<GraphNode> made = editing.Paste(graph, table, clip, topLeft);
			selection.Clear();
			foreach (GraphNode node in made)
				selection.Add(node);
			selectedEdges.Clear();
			editor.MarkChanged();
			editor.SetMessage("Pasted " + made.Count + " node(s).", true);
			Sound?.Play(UiSoundKind.Drop);
		}

		// P4b4a: a click on one of a node's value rows. Returns true when the click was taken (a field opened, a toggle or step changed, or it landed on the open field).
		// P6j: a click on the small box left of an input that has no wire opens a text field for its numbers. The box sticks out of the node, so it is looked up
		// before the node's own rows. A chip (an input that falls back to the pixel's UV) does nothing.
		private bool TryInputBoxClick(GraphModel graph, NodeTable table, Vector2 world)
		{
			GraphNode node = valueEdit.InputBoxHit(graph, table, world, HitNode(graph, table, world), out int index);
			if (node == null)
				return false;
			NodeDef def = table.Get(node.Type);
			PortDef port = def.Inputs[index];
			if (!valueEdit.CanEditInput(port))
				return false;
			if (valueEdit.IsEditingInput(node, port))
				return true;
			menus.Close();
			if (!selection.Contains(node)) {
				selection.Clear();
				selection.Add(node);
			}
			selectedEdges.Clear();
			valueEdit.BeginInput(node, def, port);
			return true;
		}

		private bool TryInputBoxReset(EditorSystem editor, GraphModel graph, NodeTable table, Vector2 world)
		{
			GraphNode node = valueEdit.InputBoxHit(graph, table, world, HitNode(graph, table, world), out int index);
			if (node == null)
				return false;
			PortDef port = table.Get(node.Type).Inputs[index];
			if (!valueEdit.CanEditInput(port))
				return false;
			menus.Close();
			if (valueEdit.ResetInput(node, port)) {
				editor.MarkChanged();
				editor.SetMessage(valueEdit.Summary, true);
			}
			return true;
		}

		// P6k2: the thumbnail toggle (header) and the thumbnail itself. The click is consumed, so it neither selects nor drags the node.
		private bool TryThumbClick(EditorSystem editor, GraphModel graph, NodeTable table, Vector2 world)
		{
			GraphNode node = HitNode(graph, table, world);
			NodeDef def = node == null ? null : table.Get(node.Type);
			if (!layout.HasThumb(node, def))
				return false;
			if (layout.ToggleContains(node, world)) {
				menus.Close();
				thumbs.Toggle(node.Id);
				return true;
			}
			if (layout.ThumbContains(node, def, world)) {
				thumbs.CyclePort(node.Id, layout.OutputCount(node, def));
				return true;
			}
			return false;
		}

		// P6k3: the nodes that have a thumbnail toggle (every node but Output)
		private List<GraphNode> ThumbNodes(GraphModel graph, NodeTable table)
		{
			List<GraphNode> list = new List<GraphNode>();
			if (graph == null || table == null)
				return list;
			foreach (GraphNode node in graph.Nodes) {
				NodeDef def = node == null ? null : table.Get(node.Type);
				if (node != null && node.Id != null && layout.HasThumb(node, def))
					list.Add(node);
			}
			return list;
		}

		// the button says "Collapse nodes" only when every node that can open its thumbnail has it open
		private bool AllThumbsOpen(GraphModel graph, NodeTable table)
		{
			List<GraphNode> nodes = ThumbNodes(graph, table);
			return nodes.Count > 0 && nodes.All(n => thumbs.Open.Contains(n.Id));
		}

		// Expand nodes opens every thumbnail that is closed; Collapse nodes (everything already open) closes them all. Session-only, nothing is written to the graph.
		private void ToggleAllThumbs(GraphModel graph, NodeTable table)
		{
			List<GraphNode> nodes = ThumbNodes(graph, table);
			if (nodes.Count == 0)
				return;
			if (nodes.All(n => thumbs.Open.Contains(n.Id)))
				thumbs.CloseAll();
			else
				thumbs.OpenAll(nodes.Select(n => n.Id));
		}

		private bool TryValueClick(EditorSystem editor, GraphModel graph, NodeTable table, Vector2 world, Vector2 canvasOrigin, Rectangle canvasRect)
		{
			if (TryInputBoxClick(graph, table, world))
				return true;
			GraphNode node = HitNode(graph, table, world);
			NodeDef def = node == null ? null : table.Get(node.Type);
			if (def == null)
				return false;
			int row = valueEdit.RowAt(node, def, world);
			if (row < 0)
				return false;
			ValueDef value = def.Values[row];
			ValueEditKind kind = valueEdit.KindOf(def, value, editing.HasPropertyName(def));
			if (kind == ValueEditKind.None)
				return false;
			if (valueEdit.Active && valueEdit.Node == node && valueEdit.Key == value.Key)
				return true;
			menus.Close();
			if (!selection.Contains(node)) {
				selection.Clear();
				selection.Add(node);
			}
			selectedEdges.Clear();
			if (kind == ValueEditKind.File) {
				if (valueEdit.ClearButton(node, def, row).Contains((int)world.X, (int)world.Y))
					editor.SetTextureFile(node, null);
				else
					LoadTextureFile(editor, node);
				return true;
			}
			if (kind == ValueEditKind.Step && value.Key == "slot" && textureSlots.HasFile(colorReader.Text(node, def, "file"))) {
				editor.SetMessage(node.Id + ": the slot is automatic while a file is set. Clear the file (x) to pick a slot by hand.", false);
				return true;
			}
			if (kind == ValueEditKind.Toggle || kind == ValueEditKind.Step) {
				valueEdit.Cycle(node, def, value, kind);
				editor.MarkChanged();
				editor.SetMessage(valueEdit.Summary, true);
				return true;
			}
			if (kind == ValueEditKind.Color) {
				List<float> start = colorReader.Numbers(node, def, value.Key);
				if (start.Count < 4)
					return false;
				// the popup opens to the right of the node, level with the clicked row
				Vector2 anchor = new Vector2(node.X + Controls.NodeWidth + 8f, layout.ValueTop(node, def, row)) * zoom + canvasOrigin + pan;
				colorPicker.Open(node, value.Key, start, anchor, canvasRect);
				return true;
			}
			valueEdit.Begin(node, def, value, kind);
			return true;
		}

		// P4b4c: a click on a Texture Sample node's file row (not on the x). Picks a png / jpg with the game's native file dialog and stores it in the node
		// (EditorSystem.SetTextureFile). A cancelled dialog does nothing.
		private void LoadTextureFile(EditorSystem editor, GraphNode node)
		{
			string path;
			try {
				ExtensionFilter[] filters = new ExtensionFilter[] { new ExtensionFilter("Image files", "png", "jpg", "jpeg") };
				path = FileBrowser.OpenFilePanel("Load texture", filters);
			}
			catch (Exception e) {
				editor.SetMessage("The file dialog is not available here (" + e.GetType().Name + ").", false);
				return;
			}
			if (!string.IsNullOrEmpty(path))
				editor.SetTextureFile(node, path);
		}

		// P5c: the Import button. Same file dialog as the texture Load button; pick a .fx that tShader generated (it carries its graph, see GraphEmbed).
		// Unsaved changes: the leave-unsaved question comes first (P6l), then the dialog. A cancelled dialog does nothing.
		private void PickImportFile(EditorSystem editor)
		{
			editor.AskLeave("import a shader", () => {
				ImportFromDialog(editor);
				return "";
			});
		}

		private void ImportFromDialog(EditorSystem editor)
		{
			string path;
			try {
				ExtensionFilter[] filters = new ExtensionFilter[] { new ExtensionFilter("Shader made by tShader (.fx)", "fx") };
				path = FileBrowser.OpenFilePanel("Import a shader made by tShader", filters);
			}
			catch (Exception e) {
				editor.SetMessage("The file dialog is not available here (" + e.GetType().Name + ").", false);
				return;
			}
			if (!string.IsNullOrEmpty(path))
				editor.Import(path);
		}

		// P5a3: the Export button. Asks for the mod's root folder: a real folder dialog when tModLoader's FileBrowser has one (looked up by name, so a
		// missing method cannot break the build), otherwise the file dialog, where you pick the mod's build.txt and its folder is used. A cancelled dialog does nothing.
		private void PickExportFolder(EditorSystem editor)
		{
			string folder = null;
			bool asked = false;
			try {
				System.Reflection.MethodInfo folderDialog = typeof(FileBrowser).GetMethod("OpenFolderPanel", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new[] { typeof(string) }, null);
				if (folderDialog != null && folderDialog.ReturnType == typeof(string)) {
					folder = (string)folderDialog.Invoke(null, new object[] { "Select the Mod's root folder" });
					asked = true;
				}
			}
			catch (Exception) {
				asked = false;
			}
			if (!asked) {
				string path;
				try {
					ExtensionFilter[] filters = new ExtensionFilter[] { new ExtensionFilter("The Mod's root folder (pick its build.txt)", "txt") };
					path = FileBrowser.OpenFilePanel("Select the Mod's root folder (pick its build.txt)", filters);
				}
				catch (Exception e) {
					editor.SetMessage("The file dialog is not available here (" + e.GetType().Name + ").", false);
					return;
				}
				folder = string.IsNullOrEmpty(path) ? null : System.IO.Path.GetDirectoryName(path);
			}
			if (string.IsNullOrEmpty(folder))
				return;
			editor.Export(folder);
		}

		// P4b4c: "file: noise.png" with a Load... button and, when a file is set, an x button that clears it.
		private void DrawFileRow(SpriteBatch spriteBatch, GraphNode node, NodeDef def, int index, Vector2 pos, Vector2 nodeSize)
		{
			EditorControls c = Controls;
			float top = layout.ValueTop(node, def, index);
			string file = colorReader.Text(node, def, "file");
			bool has = textureSlots.HasFile(file);
			string shown = has ? file.Substring(file.LastIndexOfAny(new char[] { '/', '\\' }) + 1) : "(none)";
			UiDraw.Text(spriteBatch, UiDraw.Fit("file: " + shown, c.ValueTextScale, (int)(nodeSize.X - 16f - c.LoadButtonWidth - c.ClearButtonWidth)), new Vector2(pos.X + 8f, top + c.TextTopOffset), c.ValueText, c.ValueTextScale);
			float right = pos.X + nodeSize.X - 6f;
			Vector2 loadAt = new Vector2(right - c.ClearButtonWidth - c.LoadButtonWidth + 2f, top + 2f);
			Vector2 loadSize = new Vector2(c.LoadButtonWidth - 4f, c.ValueRowHeight - 4f);
			UiDraw.FillF(spriteBatch, loadAt, loadSize, c.LoadButtonColor);
			string caption = "Load...";
			UiDraw.Text(spriteBatch, caption, new Vector2(loadAt.X + (loadSize.X - UiDraw.TextWidth(caption, c.ValueTextScale)) / 2f, top + c.TextTopOffset), Color.White, c.ValueTextScale);
			if (!has)
				return;
			Vector2 clearAt = new Vector2(right - c.ClearButtonWidth + 2f, top + 2f);
			Vector2 clearSize = new Vector2(c.ClearButtonWidth - 4f, c.ValueRowHeight - 4f);
			UiDraw.FillF(spriteBatch, clearAt, clearSize, c.ClearButtonColor);
			UiDraw.Text(spriteBatch, "x", new Vector2(clearAt.X + (clearSize.X - UiDraw.TextWidth("x", c.ValueTextScale)) / 2f, top + c.TextTopOffset), Color.White, c.ValueTextScale);
		}

		// P4b4b: writes the picker's live color into the node and the preview (no undo step yet).
		private void WriteColor(EditorSystem editor, List<float> numbers)
		{
			colorReader.SetNumbers(colorPicker.Node, colorPicker.Key, numbers);
			editor.RefreshPreview();
		}

		// Closes the picker. accept keeps the color (one MarkChanged, only when it really differs from the one the picker opened with);
		// otherwise the old color comes back and nothing is recorded.
		private void FinishColorPicker(EditorSystem editor, bool accept)
		{
			if (!colorPicker.Active)
				return;
			GraphNode node = colorPicker.Node;
			List<float> old = colorPicker.Original();
			List<float> current = colorPicker.Numbers();
			bool changed = accept && colorPicker.Changed && !current.SequenceEqual(old);
			WriteColor(editor, changed ? current : old);
			colorPicker.Close();
			if (changed) {
				editor.MarkChanged();
				editor.SetMessage(node.Id + ": value = " + string.Join(", ", current.Select(n => n.ToString("0.##", CultureInfo.InvariantCulture))) + ".", true);
			}
		}

		// P6e: "Properties" in a Float node's menu. The popup opens where the menu was. A node with no range of its own shows the automatic range the
		// preview slider would use, so the boxes always hold the numbers the slider really runs over.
		private void OpenFloatProps(EditorSystem editor, GraphModel graph, NodeTable table)
		{
			NodeDef def = menuNode == null ? null : table.Get(menuNode.Type);
			if (def == null || !graph.Nodes.Contains(menuNode))
				return;
			// P6m: a Float has one slider, a Vector2 two (X and Y) over one shared range
			int count = def.Outputs.Count == 0 ? 1 : Math.Max(1, PortRules.Components(def.Outputs[0].Type));
			List<float> numbers = colorReader.Numbers(menuNode, def, "value");
			if (numbers.Count < count)
				return;
			bool stored = colorReader.Range(menuNode, def, out float low, out float high);
			if (!stored) {
				// no range of its own: the boxes show the span of the automatic ranges of the components, so they hold numbers the sliders really run over
				PreviewSystem previewSystem = ModContent.GetInstance<PreviewSystem>();
				low = float.MaxValue;
				high = float.MinValue;
				for (int i = 0; i < count; i++) {
					previewSystem.AutoRange(numbers[i], out float autoLow, out float autoHigh);
					low = Math.Min(low, autoLow);
					high = Math.Max(high, autoHigh);
				}
			}
			floatProps.Open(menuNode, colorReader.Text(menuNode, def, "name"), numbers.Take(count).ToArray(), stored, low, high, menus.Anchor, lastCanvasRect);
		}

		// Writes the popup's live value (and its range once the user typed one) into the node and the preview. No undo step yet.
		private void WriteProps(EditorSystem editor)
		{
			colorReader.SetNumbers(floatProps.Node, "value", floatProps.Values.ToList());
			if (floatProps.RangeEdited)
				colorReader.SetRange(floatProps.Node, floatProps.Min, floatProps.Max);
			editor.RefreshPreview();
		}

		// Closes the popup. accept keeps what was written (one MarkChanged, only when something really differs from how the popup opened);
		// otherwise the old value and range come back and nothing is recorded.
		private void FinishFloatProps(EditorSystem editor, bool accept)
		{
			if (!floatProps.Active)
				return;
			GraphNode node = floatProps.Node;
			bool rangeChanged = floatProps.RangeEdited && (!floatProps.OriginalHadRange || floatProps.Min != floatProps.OriginalMin || floatProps.Max != floatProps.OriginalMax);
			bool changed = accept && floatProps.Changed && (floatProps.ValuesChanged || rangeChanged);
			if (changed)
				WriteProps(editor);
			else if (floatProps.Changed) {
				colorReader.SetNumbers(node, "value", floatProps.OriginalValues.ToList());
				if (floatProps.OriginalHadRange)
					colorReader.SetRange(node, floatProps.OriginalMin, floatProps.OriginalMax);
				else
					colorReader.ClearRange(node);
				editor.RefreshPreview();
			}
			string summary = node.Id + ": value = " + string.Join(", ", floatProps.Values.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)))
				+ (floatProps.RangeEdited ? ", range " + floatProps.Min.ToString("0.###", CultureInfo.InvariantCulture) + " to " + floatProps.Max.ToString("0.###", CultureInfo.InvariantCulture) : "") + ".";
			floatProps.Close();
			if (changed) {
				editor.MarkChanged();
				editor.SetMessage(summary, true);
			}
		}

		// The popup is dropped without a step (editor hidden, another graph opened): the node gets its old value and range back.
		private void AbortFloatProps(EditorSystem editor)
		{
			if (floatProps.Active)
				FinishFloatProps(editor, false);
		}

		// The picker is dropped without a step (editor hidden, another graph opened): the node gets its old color back.
		private void AbortColorPicker(EditorSystem editor)
		{
			if (colorPicker.Active)
				FinishColorPicker(editor, false);
		}

		// Ends the open field: writes the value and records one undo step. A refused value (bad name, not a number) is explained on the status line;
		// the field stays open for Enter (closeOnError false) and is dropped when the user clicked elsewhere.
		private void FinishValueEdit(EditorSystem editor, GraphModel graph, NodeTable table, bool closeOnError)
		{
			string problem = valueEdit.Finish(graph, table, editing, out bool changed);
			if (problem != null) {
				editor.SetMessage(problem, false);
				if (closeOnError)
					valueEdit.Cancel();
				return;
			}
			valueEdit.Cancel();
			if (changed) {
				editor.MarkChanged();
				editor.SetMessage(valueEdit.Summary, true);
			}
		}

		// The Color node's value row: the label and a swatch (the left half opaque, the right half over a dark backdrop so the alpha shows).
		private void DrawColorRow(SpriteBatch spriteBatch, GraphNode node, NodeDef def, ValueDef value, int index, Vector2 pos, Vector2 nodeSize)
		{
			EditorControls c = Controls;
			float top = layout.ValueTop(node, def, index);
			string label = value.Key + ":";
			UiDraw.Text(spriteBatch, label, new Vector2(pos.X + 8f, top + c.TextTopOffset), c.ValueText, c.ValueTextScale);
			float swatchX = pos.X + 8f + UiDraw.TextWidth(label, c.ValueTextScale) + 6f;
			float swatchWidth = pos.X + nodeSize.X - 10f - swatchX;
			List<float> n = colorReader.Numbers(node, def, value.Key);
			if (swatchWidth < 4f || n.Count < 4)
				return;
			Color rgb = new Color(MathHelper.Clamp(n[0], 0f, 1f), MathHelper.Clamp(n[1], 0f, 1f), MathHelper.Clamp(n[2], 0f, 1f));
			Vector2 at = new Vector2(swatchX, top + 3f);
			Vector2 half = new Vector2(swatchWidth / 2f, c.ValueRowHeight - 6f);
			UiDraw.FillF(spriteBatch, at, half, rgb);
			UiDraw.FillF(spriteBatch, at + new Vector2(half.X, 0f), half, new Color(40, 40, 48));
			UiDraw.FillF(spriteBatch, at + new Vector2(half.X, 0f), half, rgb * MathHelper.Clamp(n[3], 0f, 1f));
		}

		// Undo or redo one step. Selected nodes are kept by id (the nodes themselves are new objects after a restore); selected wires are dropped.
		private void RunHistory(EditorSystem editor, GraphModel graph, bool redo)
		{
			menus.Close();
			List<string> keep = selection.Select(node => node.Id).ToList();
			if (redo)
				editor.Redo();
			else
				editor.Undo();
			Sound?.Play(redo ? UiSoundKind.Redo : UiSoundKind.Undo);
			selection.Clear();
			selectedEdges.Clear();
			foreach (GraphNode node in graph.Nodes) {
				if (keep.Contains(node.Id))
					selection.Add(node);
			}
		}

		private bool Pressed(Keys key)
		{
			return Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);
		}

		// A click on a port (hoverNode): from an output or a free input it starts a new wire; from an input that already has a wire it picks that wire up,
		// so the wire follows the cursor from its output end. The picked wire is out of the graph until the drop (FinishWire puts it back or leaves it removed).
		private void StartWire(GraphModel graph, NodeTable table)
		{
			Sound?.Play(UiSoundKind.Grab);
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
		private void FinishWire(EditorSystem editor, GraphModel graph, NodeTable table, Vector2 world, Vector2 mouse, bool overCanvas)
		{
			if (snapNode != null && snapValid) {
				GraphNode outNode = wireFromOutput ? wireNode : snapNode;
				int outIndex = wireFromOutput ? wirePort : snapIndex;
				GraphNode inNode = wireFromOutput ? snapNode : wireNode;
				int inIndex = wireFromOutput ? snapIndex : wirePort;
				editing.Connect(graph, outNode, table.Get(outNode.Type).Outputs[outIndex].Name, inNode, table.Get(inNode.Type).Inputs[inIndex].Name);
				editor.MarkChanged();
				Sound?.Play(UiSoundKind.Connect);
			}
			else if (pickedEdge != null) {
				if (snapNode != null || HitNode(graph, table, world) != null) {
					graph.Edges.Insert(Math.Min(pickedIndex, graph.Edges.Count), pickedEdge);
					Sound?.Play(UiSoundKind.Refused);
				}
				else {
					editor.MarkChanged();
					Sound?.Play(UiSoundKind.Delete);
				}
			}
			else if (overCanvas && snapNode == null && HitNode(graph, table, world) == null) {
				// a new wire (from an output or a free input) dropped on empty canvas: offer the nodes it can go to; the wire is made when one is picked,
				// and Escape or a click outside leaves the graph as it was. A wire picked up from a connected input never gets here: it still deletes.
				searchFromNode = wireNode;
				searchFromPort = wirePort;
				searchFromOutput = wireFromOutput;
				BeginSearch(graph, table, mouse, false, world);
			}
			else if (snapNode != null)
				Sound?.Play(UiSoundKind.Refused);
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

		// Which node types the search menu offers: every type, except a second Output node (a graph has one), and for a dropped wire only the types that have
		// a port the wire can go to.
		private List<NodeDef> SearchCandidates(GraphModel graph, NodeTable table)
		{
			bool hasOutput = graph.Nodes.Any(n => table.Get(n.Type) != null && table.Get(n.Type).IsOutput);
			return table.All.Where(d => !(d.IsOutput && hasOutput) && (searchFromNode == null || FirstPort(table, d) >= 0)).ToList();
		}

		// For a dropped wire: the first port of def on the other side that the wire may connect to (an input when the wire comes from an output, an output when
		// it comes from an input), or -1. The same rule decides which types the menu lists and which port the new node is wired by.
		private int FirstPort(NodeTable table, NodeDef def)
		{
			NodeDef fromDef = table.Get(searchFromNode.Type);
			if (fromDef == null)
				return -1;
			if (searchFromOutput) {
				PortType source = fromDef.Outputs[searchFromPort].Type;
				return def.Inputs.FindIndex(p => PortRules.CanConnect(source, p.Type));
			}
			PortType target = fromDef.Inputs[searchFromPort].Type;
			return def.Outputs.FindIndex(p => PortRules.CanConnect(p.Type, target));
		}

		// Opens the search menu. world is where a picked node goes. The caller sets searchFromNode first.
		private void BeginSearch(GraphModel graph, NodeTable table, Vector2 at, bool above, Vector2 world)
		{
			searchWorld = world;
			menus.OpenSearch(at, above, SearchCandidates(graph, table));
		}

		// P4b4d: the Save button. A graph that already has a Graphs\ file is saved to it; any other asks for a name first.
		private void RunSave(EditorSystem editor, Rectangle saveRect)
		{
			if (editor.SavedName != null)
				editor.Save(null);
			else
				OpenSaveAsBox(editor, saveRect);
		}

		// The Save As box opens upward from the Save button and starts with the graph's current name.
		private void OpenSaveAsBox(EditorSystem editor, Rectangle saveRect)
		{
			menus.OpenSaveAs(new Vector2(saveRect.X, saveRect.Y - 4), true, editor.DefaultSaveName, "Graph name (saved in Graphs)");
		}

		// What a popup asked for: the search menu picked a node; the node menu renames (opens the rename box), copies or deletes; the rename box commits a name.
		private void RunMenuResult(EditorSystem editor, GraphModel graph, NodeTable table, MenuResult result, Vector2 canvasSize)
		{
			switch (result.Kind) {
				case MenuResultKind.Pick: {
					CompleteSearch(editor, graph, table, result.Def, canvasSize);
					break;
				}
				case MenuResultKind.StartRename: {
					NodeDef def = menuNode == null ? null : table.Get(menuNode.Type);
					if (def != null && graph.Nodes.Contains(menuNode)) {
						bool property = editing.HasPropertyName(def);
						menus.OpenRename(menus.Anchor, property ? new NodeValueReader().Text(menuNode, def, "name") : menuNode.Label ?? "", property ? "Property name" : "Label (empty: default title)");
					}
					break;
				}
				case MenuResultKind.Properties: {
					OpenFloatProps(editor, graph, table);
					break;
				}
				case MenuResultKind.Rename: {
					if (menuNode == null || !graph.Nodes.Contains(menuNode)) {
						menus.Close();
						break;
					}
					string problem = editing.Rename(graph, table, menuNode, result.Text);
					if (problem != null) {
						menus.SetError(problem);
						break;
					}
					menus.Close();
					editor.MarkChanged();
					editor.SetMessage("Renamed " + menuNode.Id + ".", true);
					break;
				}
				case MenuResultKind.SaveAs: {
					string saveProblem = editor.CheckSaveName(result.Text);
					if (saveProblem != null) {
						menus.SetError(saveProblem);
						break;
					}
					menus.Close();
					editor.Save(result.Text);
					// P6l: the Save As box came from the leave-unsaved popup: a saved graph carries the pending action on, a failed save drops it
					if (editor.LeaveStage == LeaveStage.Naming) {
						if (editor.IsUnsaved())
							editor.CancelLeave();
						else
							editor.FinishLeave();
					}
					break;
				}
				case MenuResultKind.OpenFile: {
					editor.Open(result.Text);
					break;
				}
				case MenuResultKind.NewGraph: {
					// same as /tshader editor new: unsaved changes go through the P6l question first
					editor.New();
					break;
				}
				case MenuResultKind.LeaveSave: {
					if (editor.SavedName != null) {
						editor.Save(null);
						if (editor.IsUnsaved())
							editor.CancelLeave();
						else
							editor.FinishLeave();
					}
					else {
						// never saved: Save As first, in the middle of the canvas; the action stays pending until a name is accepted
						menus.OpenSaveAs(Vector2.Zero, false, editor.DefaultSaveName, "Graph name (saved in Graphs)", true);
						editor.LeaveNaming();
					}
					break;
				}
				case MenuResultKind.LeaveLeave: {
					editor.FinishLeave();
					break;
				}
				case MenuResultKind.Delete: {
					DeleteSelection(editor, graph);
					break;
				}
			}
		}

		// P6l: keeps the leave-unsaved question and the panel in step, once per frame. A request opens the popup (dropping any open field or picker first);
		// if the popup closed by itself (x, Escape, a click outside) or the Save As box that followed it was dismissed, the pending action is dropped.
		private void SyncLeave(EditorSystem editor)
		{
			if (editor.LeaveStage == LeaveStage.Requested) {
				valueEdit.Cancel();
				AbortColorPicker(editor);
				AbortFloatProps(editor);
				menus.OpenLeave();
				editor.LeaveAsking();
			}
			else if (editor.LeaveStage == LeaveStage.Asking && menus.Kind != MenuKind.LeaveUnsaved)
				editor.CancelLeave();
			else if (editor.LeaveStage == LeaveStage.Naming && menus.Kind != MenuKind.SaveAs)
				editor.CancelLeave();
		}

		private void DeleteSelection(EditorSystem editor, GraphModel graph)
		{
			Sound?.Play(UiSoundKind.Delete);
			foreach (GraphNode node in selection.ToList())
				editing.RemoveNode(graph, node);
			foreach (GraphEdge edge in selectedEdges.ToList())
				graph.Edges.Remove(edge);
			selection.Clear();
			selectedEdges.Clear();
			draggedNode = null;
			editor.MarkChanged();
		}

		// A node picked in the search menu is added and selected. Free (right-click): its top-left goes to the menu's world point.
		// It is nudged so a node never lands exactly on another. Wire-drop: the first port the dragged wire can use lands under the drop point
		// and the wire is made.
		private void CompleteSearch(EditorSystem editor, GraphModel graph, NodeTable table, NodeDef def, Vector2 canvasSize)
		{
			int port = searchFromNode != null && graph.Nodes.Contains(searchFromNode) ? FirstPort(table, def) : -1;
			Vector2 position;
			if (port >= 0)
				position = searchWorld - (searchFromOutput ? layout.InputPort(new GraphNode(), port) : layout.OutputPort(new GraphNode(), port));
			else {
				position = searchWorld;
				position = new Vector2((float)Math.Round(position.X), (float)Math.Round(position.Y));
				while (graph.Nodes.Any(n => Math.Abs(n.X - position.X) < 8f && Math.Abs(n.Y - position.Y) < 8f))
					position += new Vector2(24f, 24f);
			}
			position = new Vector2((float)Math.Round(position.X), (float)Math.Round(position.Y));
			GraphNode node = editing.AddNode(graph, table, def, position);
			if (port >= 0) {
				GraphNode outNode = searchFromOutput ? searchFromNode : node;
				GraphNode inNode = searchFromOutput ? node : searchFromNode;
				int outIndex = searchFromOutput ? searchFromPort : port;
				int inIndex = searchFromOutput ? port : searchFromPort;
				if (editing.CanConnect(graph, table, outNode, outIndex, inNode, inIndex))
					editing.Connect(graph, outNode, table.Get(outNode.Type).Outputs[outIndex].Name, inNode, table.Get(inNode.Type).Inputs[inIndex].Name);
			}
			selection.Clear();
			selection.Add(node);
			selectedEdges.Clear();
			editor.MarkChanged();
		}

		// While the search menu is open because a wire was dropped on empty canvas, that wire stays drawn from its fixed port to the drop point.
		private void DrawPendingWire(SpriteBatch spriteBatch, NodeTable table)
		{
			if (searchFromNode == null || menus.Kind != MenuKind.Search)
				return;
			NodeDef def = table?.Get(searchFromNode.Type);
			if (def == null || searchFromPort >= (searchFromOutput ? def.Outputs.Count : def.Inputs.Count))
				return;
			PortDef port = searchFromOutput ? def.Outputs[searchFromPort] : def.Inputs[searchFromPort];
			if (searchFromOutput)
				DrawCurve(spriteBatch, layout.OutputPort(searchFromNode, searchFromPort), searchWorld, Controls.PortColor(port.Type), Controls.WireThickness);
			else
				DrawCurve(spriteBatch, searchWorld, layout.InputPort(searchFromNode, searchFromPort), Controls.PortColor(port.Type), Controls.WireThickness);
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
				Vector2 nodeSize = layout.Size(node, table?.Get(node.Type));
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

		// Selected nodes are drawn last, so they are tested first; then the rest from the top of the draw order down.
		private GraphNode HitNode(GraphModel graph, NodeTable table, Vector2 world)
		{
			for (int i = graph.Nodes.Count - 1; i >= 0; i--) {
				GraphNode node = graph.Nodes[i];
				if (selection.Contains(node) && layout.Contains(node, table?.Get(node.Type), world))
					return node;
			}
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
				bool isSelected = selectedEdges.Contains(edge);
				DrawCurve(spriteBatch, start, end, isSelected ? Controls.SelectedBorder : Controls.PortColor(type), isSelected ? Controls.WireThickness * Controls.SelectedWireScale : Controls.WireThickness);
			}
			return skipped;
		}

		// P6j: the boxes next to the inputs that have no wire, drawn before the node so its edge covers their right end. The one being typed in is drawn last (DrawInputField).
		private void DrawInputBoxes(SpriteBatch spriteBatch, GraphModel graph, GraphNode node, NodeDef def)
		{
			EditorControls c = Controls;
			for (int i = 0; i < def.Inputs.Count; i++) {
				PortDef port = def.Inputs[i];
				if (valueEdit.IsWired(graph, node, port) || valueEdit.IsEditingInput(node, port))
					continue;
				string shown = valueEdit.InputText(node, port, out bool typed);
				bool chip = shown == null;
				if (chip)
					shown = valueEdit.ChipText(port);
				Rectangle rect = valueEdit.InputBox(node, def, i, shown);
				UiDraw.Fill(spriteBatch, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), c.NodeBorder);
				UiDraw.Fill(spriteBatch, rect, c.FieldColor);
				UiDraw.Text(spriteBatch, shown, new Vector2(rect.X + c.InputBoxPad, rect.Y + c.InputBoxTextTop), chip ? c.InputBoxChipText : typed ? c.InputBoxTypedText : c.InputBoxDefaultText, c.ValueTextScale);
			}
		}

		private void DrawInputField(SpriteBatch spriteBatch, NodeTable table)
		{
			EditorControls c = Controls;
			Rectangle field = valueEdit.ActiveField(table);
			UiDraw.Fill(spriteBatch, new Rectangle(field.X - 1, field.Y - 1, field.Width + 2, field.Height + 2), Color.White);
			UiDraw.Fill(spriteBatch, field, c.FieldColor);
			valueEdit.DrawField(spriteBatch, field, c.ValueTextScale);
		}

		private void DrawNode(SpriteBatch spriteBatch, GraphModel graph, GraphNode node, NodeTable table, Vector2 canvasSize)
		{
			EditorControls c = Controls;
			NodeDef def = table?.Get(node.Type);
			Vector2 pos = new Vector2(node.X, node.Y);
			Vector2 nodeSize = layout.Size(node, def);

			// not visible: skip
			Vector2 min = -pan / zoom;
			Vector2 max = (canvasSize - pan) / zoom;
			if (pos.X > max.X || pos.Y > max.Y || pos.X + nodeSize.X < min.X || pos.Y + nodeSize.Y < min.Y)
				return;

			if (def != null && zoom >= c.TextHideZoom)
				DrawInputBoxes(spriteBatch, graph, node, def);
			bool isSelected = selection.Contains(node);
			Vector2 border = new Vector2(c.BorderWidth);
			UiDraw.FillF(spriteBatch, pos - border, nodeSize + border * 2f, isSelected ? c.SelectedBorder : c.NodeBorder);
			UiDraw.FillF(spriteBatch, pos, nodeSize, c.NodeBody);
			UiDraw.FillF(spriteBatch, pos, new Vector2(nodeSize.X, c.HeaderHeight), c.HeaderColor(def));
			bool text = zoom >= c.TextHideZoom;
			string title = def == null ? "Unknown: " + node.Type : string.IsNullOrEmpty(node.Label) ? def.DisplayName : node.Label;
			// P6k2: the thumbnail toggle sits at the right end of the header; the title and the id make room for it
			bool hasThumb = layout.HasThumb(node, def);
			float toggleRoom = hasThumb ? c.ToggleSize + 4f : 0f;
			UiDraw.Text(spriteBatch, UiDraw.Fit(title, c.HeaderTextScale, (int)(nodeSize.X - (text ? 44f : 12f) - toggleRoom)), pos + new Vector2(6f, 3f), Color.White, c.HeaderTextScale);
			if (text) {
				string id = UiDraw.Fit(node.Id, c.ValueTextScale, 40);
				UiDraw.Text(spriteBatch, id, pos + new Vector2(nodeSize.X - 6f - toggleRoom - UiDraw.TextWidth(id, c.ValueTextScale), 4f), c.ValueText, c.ValueTextScale);
			}
			if (hasThumb) {
				bool open = layout.ThumbOpen(node, def);
				Vector2 togglePos = layout.TogglePos(node);
				UiDraw.FillF(spriteBatch, togglePos, new Vector2(c.ToggleSize), open ? c.ToggleOnColor : c.ToggleColor);
				if (text)
					UiDraw.Text(spriteBatch, open ? "v" : ">", togglePos + new Vector2(open ? 4f : 5f, 0f), Color.White, c.ValueTextScale);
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
			for (int i = 0; i < layout.OutputCount(node, def); i++) {
				Vector2 port = layout.OutputPort(node, i);
				DrawPort(spriteBatch, node, i, true, port, c.PortColor(def.Outputs[i].Type));
				if (text) {
					string label = UiDraw.Fit(layout.OutputLabel(node, def, i), c.TextScale, (int)(nodeSize.X / 2f - 12f));
					UiDraw.Text(spriteBatch, label, new Vector2(port.X - c.PortRadius - 4f - UiDraw.TextWidth(label, c.TextScale), layout.RowTop(node, i) + c.TextTopOffset), Color.White, c.TextScale);
				}
			}

			// the node's own values: a dark box marks the ones that can be edited (click to type, toggle or step); the field being typed in replaces its row
			if (text) {
				bool propertyName = editing.HasPropertyName(def);
				for (int i = 0; i < def.ShownValues; i++) {
					ValueDef value = def.Values[i];
					ValueEditKind kind = valueEdit.KindOf(def, value, propertyName);
					if (kind != ValueEditKind.None)
						UiDraw.FillF(spriteBatch, new Vector2(pos.X + 6f, layout.ValueTop(node, def, i)), new Vector2(nodeSize.X - 12f, c.ValueRowHeight), c.FieldColor);
					if (valueEdit.Active && valueEdit.Node == node && valueEdit.Key == value.Key) {
						valueEdit.DrawField(spriteBatch, valueEdit.Field(node, def, i), c.ValueTextScale);
						continue;
					}
					if (kind == ValueEditKind.Color) {
						DrawColorRow(spriteBatch, node, def, value, i, pos, nodeSize);
						continue;
					}
					if (kind == ValueEditKind.File) {
						DrawFileRow(spriteBatch, node, def, i, pos, nodeSize);
						continue;
					}
					if (kind == ValueEditKind.Step && value.Key == "slot" && slotMap != null && slotMap.SlotOf.TryGetValue(node.Id, out int autoSlot) && textureSlots.HasFile(colorReader.Text(node, def, "file"))) {
						UiDraw.Text(spriteBatch, "slot: " + autoSlot + " (automatic)", new Vector2(pos.X + 8f, layout.ValueTop(node, def, i) + c.TextTopOffset), c.MenuDim, c.ValueTextScale);
						continue;
					}
					string shown = valueEdit.Display(node, def, value, kind);
					UiDraw.Text(spriteBatch, UiDraw.Fit(value.Key + ": " + shown, c.ValueTextScale, (int)(nodeSize.X - 16f)), new Vector2(pos.X + 8f, layout.ValueTop(node, def, i) + c.TextTopOffset), c.ValueText, c.ValueTextScale);
				}
				// P6j: the input box being typed in covers the node's edge
				if (valueEdit.Active && valueEdit.Node == node && valueEdit.Kind == ValueEditKind.InputDefault)
					DrawInputField(spriteBatch, table);
			}
			// P6k2: the open thumbnail, under the values (it does its own nested SpriteBatch pass for the effect, then returns to this batch's state)
			if (layout.ThumbOpen(node, def))
				thumbs.Draw(spriteBatch, node, def, layout.ThumbPos(node, def), layout.OutputCount(node, def), drawMatrix, scissor, c, layout);
		}
	}
}