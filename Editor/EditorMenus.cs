using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	public enum MenuKind
	{
		None,
		Search,
		Node,
		// P6d2: the Info popup of a node, opened from the node menu
		Info,
		Rename,
		// P4b4d: the name box of Save As (same box as Rename, another result)
		SaveAs,
		// P4b4d: the list of graph files
		Open,
		// P6l: the modal "Do you want to leave unsaved changes?" popup, centered in the canvas
		LeaveUnsaved
	}

	public enum MenuResultKind
	{
		None,
		// a node type was picked in the search menu (Def)
		Pick,
		// "Rename" was chosen in the node menu: the panel opens the rename box
		StartRename,
		// P6e: "Properties" was chosen in a Float node's menu: the panel opens the Properties popup
		Properties,
		// Enter in the rename box (Text); the box stays open until the panel closes it or reports an error
		Rename,
		Delete,
		// Enter in the Save As box (Text); like Rename the box stays open until the panel closes it or reports an error
		SaveAs,
		// a file was picked in the Open list (Text = its path relative to the mod source folder)
		OpenFile,
		// P6o: the pinned "+ New graph" row of the Open list was picked (the popup is already closed; the panel starts the new graph, through the P6l question when needed)
		NewGraph,
		// P6l: Save / Leave was pressed in the leave-unsaved popup (the popup is already closed; the panel carries the answer out)
		LeaveSave,
		LeaveLeave
	}

	public struct MenuResult
	{
		public MenuResultKind Kind;
		public NodeDef Def;
		public string Text;
	}

	// P4b2b: the popups of the editor: the node search menu (right-click on empty canvas, the + Node button, a wire dropped on empty canvas),
	// the node context menu (right-click on a node) and the rename box. One is open at a time. They do not touch the graph: input is handled
	// in HandleInput, which returns what the user asked for as a MenuResult, and EditorPanel carries it out through GraphEditing.
	// While one is open it takes every click, and the text popups own the keyboard (UiTextInput).
	public class EditorMenus
	{
		private readonly EditorControls controls;
		private readonly UiTextInput input = new UiTextInput();
		private List<NodeDef> candidates = new List<NodeDef>();
		private List<SearchRow> shown = new List<SearchRow>();
		// P6c: category names the user collapsed; kept for the session (not saved), so the menu opens the way it was left
		private readonly HashSet<string> collapsed = new HashSet<string>();
		// P6c: true while the filter field is empty: category header rows are shown; with text the list is flat
		private bool grouped;
		private Vector2 anchor;
		private bool anchorAbove;
		private Rectangle rect;
		private Rectangle layoutBounds;
		private int hot;
		// P6o: the mouse is over the pinned "+ New graph" row of the Open list
		private bool newHot;
		private int scroll;
		private Vector2 lastMouse;
		private string hint = "";
		private string error;
		private readonly string[] nodeItems = { "Rename", "Info", "Delete" };
		// P6e: a node with a slider range (Float) also gets Properties
		private readonly string[] nodeItemsRanged = { "Rename", "Properties", "Info", "Delete" };
		private string[] Items => infoDef != null && infoDef.Values.Exists(v => v.Hidden && v.Key == "min") ? nodeItemsRanged : nodeItems;
		// P6d2: the Info popup: the node's type (null for an unknown type), its wrapped paragraph and a dim line with ports and cost
		private NodeDef infoDef;
		private List<string> infoLines = new List<string>();
		private List<string> infoFooter = new List<string>();
		private List<OpenRow> openRows = new List<OpenRow>();
		// P6l: the wrapped question of the leave-unsaved popup, and whether the Save As box is centered in the canvas (it is, when it follows that popup)
		private List<string> leaveLines = new List<string>();
		private bool centerSaveAs;

		public EditorMenus(EditorControls controls)
		{
			this.controls = controls;
		}

		public MenuKind Kind { get; private set; }
		// P6l: the leave-unsaved popup is open. It is handled before everything else in the window, and every editor hotkey is off while it is.
		public bool Modal => Kind == MenuKind.LeaveUnsaved;
		// a text field is being edited: the editor must ignore its own hotkeys and the game must not open chat
		public bool TextActive => input.Active;
		// where the last popup was opened (the rename box opens where the node menu was)
		public Vector2 Anchor => anchor;

		// Is the point inside the open popup? The canvas uses this to ignore clicks and the wheel under it.
		public bool Covers(Vector2 point)
		{
			return Kind != MenuKind.None && rect.Contains(point.ToPoint());
		}

		// The search menu with a filter field. nodes is what it may offer (already filtered by the caller). at is the top-left corner, or with
		// above the bottom-left corner (the + Node button: the list opens upward and never covers the buttons).
		public void OpenSearch(Vector2 at, bool above, List<NodeDef> nodes)
		{
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.Search;
			anchor = at;
			anchorAbove = above;
			candidates = nodes;
			error = null;
			input.MaxLength = controls.SearchMaxLength;
			input.Begin("");
			Refilter();
		}

		// def is the right-clicked node's type; the Info item shows its description.
		public void OpenNode(Vector2 at, NodeDef def)
		{
			infoDef = def;
			input.End();
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.Node;
			anchor = at;
			anchorAbove = false;
			error = null;
		}

		// P6d2: the node menu's Info item: the popup takes the node menu's place, wraps the description to its width and closes on any click or Escape.
		private void OpenInfo()
		{
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.Info;
			int textWidth = controls.InfoWidth - 2 * controls.MenuPadding - 8;
			string text = string.IsNullOrEmpty(infoDef?.Info) ? "No description has been written for this node yet." : infoDef.Info;
			infoLines = UiDraw.Wrap(text, controls.InfoTextScale, textWidth);
			infoFooter = UiDraw.Wrap(InfoPorts(infoDef), 0.7f, textWidth);
		}

		private string InfoPorts(NodeDef def)
		{
			if (def == null)
				return "";
			string inputs = def.Inputs.Count == 0 ? "none" : string.Join(", ", def.Inputs.Select(p => p.Name));
			string outputs = def.Outputs.Count == 0 ? "none" : string.Join(", ", def.Outputs.Select(p => p.Name));
			return "Inputs: " + inputs + ". Outputs: " + outputs + ". Cost: " + def.Arithmetic + " arithmetic, " + def.Textures + " texture.";
		}

		public void OpenRename(Vector2 at, string text, string hintText)
		{
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.Rename;
			anchor = at;
			anchorAbove = false;
			hint = hintText;
			error = null;
			input.MaxLength = controls.NameMaxLength;
			input.Begin(text);
		}

		// P4b4d: the Save As box: the rename box with another meaning (its Enter gives MenuResultKind.SaveAs). above puts the bottom-left corner at at.
		// P6l: centered puts the box in the middle of the canvas instead of at the anchor (used when Save As follows the leave-unsaved popup).
		public void OpenSaveAs(Vector2 at, bool above, string text, string hintText, bool centered = false)
		{
			OpenRename(at, text, hintText);
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.SaveAs;
			anchorAbove = above;
			centerSaveAs = centered;
		}

		// P6l: the modal question. Centered in the canvas; Save and Leave give results, the x, Escape and a click outside just close it (the panel notices and drops the action).
		public void OpenLeave()
		{
			input.End();
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.LeaveUnsaved;
			anchorAbove = false;
			error = null;
			leaveLines = UiDraw.Wrap("Do you want to leave unsaved changes?", controls.LeaveTextScale, controls.LeaveWidth - 2 * controls.MenuPadding - controls.LeaveCloseSize - 8);
		}

		// P4b4d: the Open list: saved graphs first (newest first), then the test graphs. Heading rows cannot be picked. Mouse only (click, wheel, Escape).
		public void OpenFiles(Vector2 at, bool above, List<GraphFileEntry> files)
		{
			input.End();
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
			Kind = MenuKind.Open;
			anchor = at;
			anchorAbove = above;
			error = null;
			List<GraphFileEntry> saved = files.Where(f => !f.IsTest).ToList();
			List<GraphFileEntry> tests = files.Where(f => f.IsTest).ToList();
			openRows = new List<OpenRow>();
			openRows.Add(new OpenRow { Header = true, Text = "Saved graphs (Graphs folder)" });
			if (saved.Count == 0)
				openRows.Add(new OpenRow { Header = true, Text = "(none saved yet)" });
			foreach (GraphFileEntry file in saved)
				openRows.Add(new OpenRow { Text = file.Name, RelativePath = file.RelativePath });
			if (tests.Count > 0) {
				openRows.Add(new OpenRow { Header = true, Text = "Test graphs (docs\\TestGraphs)" });
				foreach (GraphFileEntry file in tests)
					openRows.Add(new OpenRow { Text = file.Name, RelativePath = file.RelativePath });
			}
			hot = Math.Max(0, openRows.FindIndex(r => !r.Header));
			newHot = false;
			scroll = 0;
		}

		public void Close()
		{
			if (Kind != MenuKind.None)
				Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Close);
			Kind = MenuKind.None;
			input.End();
			error = null;
		}

		// The rename box stays open with the reason when the panel refuses the name.
		public void SetError(string text)
		{
			error = text;
		}

		// Runs once per frame, before the canvas reacts. click / rightClick are the press edges of the left / right button; a press the popup used
		// (or closed itself on) is set to false so nothing under it reacts. bounds keeps the popup inside the canvas.
		public MenuResult HandleInput(Vector2 mouse, ref bool click, ref bool rightClick, Rectangle bounds)
		{
			MenuResult result = new MenuResult();
			layoutBounds = bounds;
			if (Kind == MenuKind.None)
				return result;
			TextInputResult typed = Kind == MenuKind.Node || Kind == MenuKind.Info || Kind == MenuKind.Open || Kind == MenuKind.LeaveUnsaved ? TextInputResult.None : input.Update();
			if (typed == TextInputResult.Cancelled) {
				Close();
				return result;
			}
			if (Kind == MenuKind.Search && typed == TextInputResult.Changed)
				Refilter();
			Layout(bounds);
			bool inside = rect.Contains(mouse.ToPoint());

			if ((Kind == MenuKind.Node || Kind == MenuKind.Info || Kind == MenuKind.Open || Kind == MenuKind.LeaveUnsaved) && Pressed(Keys.Escape)) {
				Close();
				return result;
			}
			if (Kind == MenuKind.Search) {
				int rows = Math.Min(shown.Count, controls.SearchMaxRows);
				bool moved = false;
				if (shown.Count > 0) {
					if (Pressed(Keys.Down)) {
						hot = (hot + 1) % shown.Count;
						moved = true;
					}
					if (Pressed(Keys.Up)) {
						hot = (hot + shown.Count - 1) % shown.Count;
						moved = true;
					}
				}
				if (inside) {
					PlayerInput.LockVanillaMouseScroll("tShader/Editor");
					scroll -= Math.Sign(PlayerInput.ScrollWheelDeltaForUI);
				}
				scroll = Math.Max(0, Math.Min(scroll, shown.Count - rows));
				if (moved) {
					if (hot < scroll)
						scroll = hot;
					else if (hot >= scroll + rows)
						scroll = hot - rows + 1;
				}
				if (inside && mouse != lastMouse) {
					int row = RowAt(mouse);
					if (row >= 0)
						hot = row;
				}
				if (typed == TextInputResult.Accepted && shown.Count > 0) {
					SearchRow chosen = shown[Math.Min(hot, shown.Count - 1)];
					if (chosen.Def == null)
						ToggleCategory(chosen.Category);
					else {
						result.Kind = MenuResultKind.Pick;
						result.Def = chosen.Def;
						Close();
						return result;
					}
				}
			}
			else if (Kind == MenuKind.Open) {
				int rows = Math.Min(openRows.Count, controls.OpenMaxRows);
				if (inside) {
					PlayerInput.LockVanillaMouseScroll("tShader/Editor");
					scroll -= Math.Sign(PlayerInput.ScrollWheelDeltaForUI);
				}
				scroll = Math.Max(0, Math.Min(scroll, openRows.Count - rows));
				if (inside && mouse != lastMouse) {
					newHot = NewRowRect().Contains(mouse.ToPoint());
					int row = OpenRowAt(mouse);
					if (row >= 0 && !openRows[row].Header)
						hot = row;
				}
			}
			else if (TextBox && typed == TextInputResult.Accepted) {
				result.Kind = Kind == MenuKind.SaveAs ? MenuResultKind.SaveAs : MenuResultKind.Rename;
				result.Text = input.Text;
				lastMouse = mouse;
				return result;
			}

			if (click) {
				click = false;
				if (!inside) {
					Close();
					return result;
				}
				if (Kind == MenuKind.Info) {
					Close();
					return result;
				}
				if (Kind == MenuKind.LeaveUnsaved) {
					Point point = mouse.ToPoint();
					if (LeaveCloseRect().Contains(point)) {
						Close();
					}
					else if (LeaveButtonRect(0).Contains(point)) {
						Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
						result.Kind = MenuResultKind.LeaveSave;
						Close();
					}
					else if (LeaveButtonRect(1).Contains(point)) {
						Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
						result.Kind = MenuResultKind.LeaveLeave;
						Close();
					}
					lastMouse = mouse;
					return result;
				}
				if (Kind == MenuKind.Search) {
					int row = RowAt(mouse);
					if (row >= 0 && shown[row].Def == null) {
						ToggleCategory(shown[row].Category);
						lastMouse = mouse;
						return result;
					}
					if (row >= 0) {
						result.Kind = MenuResultKind.Pick;
						result.Def = shown[row].Def;
						Close();
						return result;
					}
				}
				else if (Kind == MenuKind.Open) {
					if (NewRowRect().Contains(mouse.ToPoint())) {
						result.Kind = MenuResultKind.NewGraph;
						Close();
						return result;
					}
					int row = OpenRowAt(mouse);
					if (row >= 0 && !openRows[row].Header) {
						result.Kind = MenuResultKind.OpenFile;
						result.Text = openRows[row].RelativePath;
						Close();
						return result;
					}
				}
				else if (Kind == MenuKind.Node) {
					string[] items = Items;
					for (int i = 0; i < items.Length; i++) {
						if (NodeRow(i).Contains(mouse.ToPoint())) {
							if (items[i] == "Info") {
								OpenInfo();
								lastMouse = mouse;
								return result;
							}
							result.Kind = items[i] == "Rename" ? MenuResultKind.StartRename : items[i] == "Properties" ? MenuResultKind.Properties : MenuResultKind.Delete;
							Close();
							return result;
						}
					}
				}
			}
			if (rightClick) {
				rightClick = false;
				if (!inside)
					Close();
			}
			lastMouse = mouse;
			return result;
		}

		public void Draw(SpriteBatch spriteBatch, Vector2 mouse)
		{
			if (Kind == MenuKind.None)
				return;
			// the popup can open after HandleInput ran this frame (right-click), so place it again here instead of drawing the previous rectangle
			Layout(layoutBounds);
			int pad = controls.MenuPadding;
			UiDraw.Fill(spriteBatch, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), controls.PanelBorder);
			UiDraw.Fill(spriteBatch, rect, controls.MenuColor);
			if (Kind == MenuKind.Node) {
				string[] items = Items;
				for (int i = 0; i < items.Length; i++) {
					Rectangle row = NodeRow(i);
					if (row.Contains(mouse.ToPoint()))
						UiDraw.Fill(spriteBatch, row, controls.MenuHover);
					UiDraw.Text(spriteBatch, items[i], new Vector2(row.X + 8, row.Y + 2), Color.White, 0.8f);
				}
				return;
			}

			if (Kind == MenuKind.LeaveUnsaved) {
				int textY = rect.Y + pad + 4;
				foreach (string line in leaveLines) {
					UiDraw.Text(spriteBatch, line, new Vector2(rect.X + pad + 2, textY), Color.White, controls.LeaveTextScale);
					textY += controls.LeaveLineHeight;
				}
				UiDraw.Button(spriteBatch, LeaveCloseRect(), "x", mouse, false);
				UiDraw.Button(spriteBatch, LeaveButtonRect(0), "Save", mouse, false);
				UiDraw.Button(spriteBatch, LeaveButtonRect(1), "Leave", mouse, false, controls.LeaveButtonColor);
				return;
			}

			if (Kind == MenuKind.Info) {
				Rectangle titleRow = new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - 2 * pad, controls.MenuItemHeight);
				if (infoDef != null)
					UiDraw.Fill(spriteBatch, new Rectangle(titleRow.X, titleRow.Y, 4, titleRow.Height), controls.HeaderColor(infoDef));
				UiDraw.Text(spriteBatch, UiDraw.Fit(infoDef?.DisplayName ?? "Unknown node", 0.85f, titleRow.Width - 14), new Vector2(titleRow.X + 9, titleRow.Y + 2), Color.White, 0.85f);
				int lineY = titleRow.Bottom;
				foreach (string line in infoLines) {
					UiDraw.Text(spriteBatch, line, new Vector2(titleRow.X + 4, lineY), Color.LightGray, controls.InfoTextScale);
					lineY += controls.InfoLineHeight;
				}
				lineY += 6;
				foreach (string line in infoFooter) {
					UiDraw.Text(spriteBatch, line, new Vector2(titleRow.X + 4, lineY), controls.MenuDim, 0.7f);
					lineY += controls.InfoLineHeight - 2;
				}
				return;
			}

			if (Kind == MenuKind.Open) {
				// P6o: the pinned row, in its own color, with a thin line under it; the list scrolls below it
				Rectangle newRow = NewRowRect();
				if (newHot)
					UiDraw.Fill(spriteBatch, newRow, controls.MenuHover);
				UiDraw.Text(spriteBatch, "+ New graph", new Vector2(newRow.X + 10, newRow.Y + 2), controls.OpenNewColor, 0.8f);
				UiDraw.Fill(spriteBatch, new Rectangle(newRow.X, newRow.Bottom - 1, newRow.Width, 1), controls.PanelBorder);
				int visible = Math.Min(openRows.Count, controls.OpenMaxRows);
				for (int i = 0; i < visible; i++) {
					int index = scroll + i;
					OpenRow item = openRows[index];
					Rectangle row = OpenRowRect(i);
					if (!item.Header && index == hot)
						UiDraw.Fill(spriteBatch, row, controls.MenuHover);
					UiDraw.Text(spriteBatch, UiDraw.Fit(item.Text, item.Header ? 0.7f : 0.8f, row.Width - 16), new Vector2(row.X + (item.Header ? 4 : 10), row.Y + (item.Header ? 3 : 2)), item.Header ? controls.MenuDim : Color.White, item.Header ? 0.7f : 0.8f);
				}
				if (openRows.Count > visible) {
					int trackHeight = visible * controls.MenuItemHeight;
					int thumbHeight = Math.Max(8, trackHeight * visible / openRows.Count);
					int thumbTop = (trackHeight - thumbHeight) * scroll / Math.Max(1, openRows.Count - visible);
					UiDraw.Fill(spriteBatch, new Rectangle(rect.Right - pad - 3, OpenRowRect(0).Y + thumbTop, 3, thumbHeight), controls.PanelBorder);
				}
				return;
			}

			Rectangle field = new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - 2 * pad, controls.SearchFieldHeight);
			UiDraw.Fill(spriteBatch, field, controls.FieldColor);
			input.Draw(spriteBatch, field, Kind == MenuKind.Search ? "Search nodes..." : hint, Color.White, controls.MenuDim);
			if (TextBox) {
				Rectangle line = RowRect(0);
				if (error != null)
					UiDraw.Text(spriteBatch, UiDraw.Fit(error, 0.7f, line.Width - 8), new Vector2(line.X + 4, line.Y + 3), controls.ErrorText, 0.7f);
				else
					UiDraw.Text(spriteBatch, "Enter: accept   Esc: cancel", new Vector2(line.X + 4, line.Y + 3), controls.MenuDim, 0.7f);
				return;
			}

			int rows = Math.Min(shown.Count, controls.SearchMaxRows);
			if (shown.Count == 0)
				UiDraw.Text(spriteBatch, "No matching node", new Vector2(RowRect(0).X + 6, RowRect(0).Y + 2), controls.MenuDim, 0.8f);
			for (int i = 0; i < rows; i++) {
				int index = scroll + i;
				SearchRow item = shown[index];
				Rectangle row = RowRect(i);
				if (index == hot)
					UiDraw.Fill(spriteBatch, row, controls.MenuHover);
				else if (item.Def == null)
					UiDraw.Fill(spriteBatch, row, controls.MenuHeaderColor);
				if (item.Def == null) {
					UiDraw.Fill(spriteBatch, new Rectangle(row.X, row.Y, 4, row.Height), controls.HeaderColor(item.First));
					string title = (collapsed.Contains(item.Category) ? "[+] " : "[-] ") + item.Category + " (" + item.Count + ")";
					UiDraw.Text(spriteBatch, UiDraw.Fit(title, 0.8f, row.Width - 16), new Vector2(row.X + 9, row.Y + 2), Color.White, 0.8f);
					continue;
				}
				NodeDef def = item.Def;
				UiDraw.Fill(spriteBatch, new Rectangle(row.X, row.Y, 4, row.Height), controls.HeaderColor(def));
				// with the headers shown the category is already the header, so the right-hand label is only for the flat filtered list
				string category = grouped ? "" : UiDraw.Fit(def.Category ?? "", 0.7f, 70);
				float categoryWidth = grouped ? 0f : UiDraw.TextWidth(category, 0.7f);
				int nameX = grouped ? 18 : 9;
				UiDraw.Text(spriteBatch, UiDraw.Fit(def.DisplayName ?? def.Type, 0.8f, (int)(row.Width - nameX - 15 - categoryWidth)), new Vector2(row.X + nameX, row.Y + 2), Color.White, 0.8f);
				if (!grouped)
					UiDraw.Text(spriteBatch, category, new Vector2(row.Right - 10 - categoryWidth, row.Y + 3), controls.MenuDim, 0.7f);
			}
			if (shown.Count > rows) {
				int trackHeight = rows * controls.MenuItemHeight;
				int thumbHeight = Math.Max(8, trackHeight * rows / shown.Count);
				int thumbTop = (trackHeight - thumbHeight) * scroll / Math.Max(1, shown.Count - rows);
				UiDraw.Fill(spriteBatch, new Rectangle(rect.Right - pad - 3, RowRect(0).Y + thumbTop, 3, thumbHeight), controls.PanelBorder);
			}
		}

		// P6c: with an empty field the rows are the candidates grouped under one header row per category (in the order the categories first appear; a
		// collapsed category shows only its header; a category with no candidate has no header). With text the list is flat, as before: types whose name,
		// internal name or category contains the typed text; names that start with it come first, then names that contain it.
		private void Refilter()
		{
			string needle = input.Text.Trim();
			grouped = needle.Length == 0;
			shown = new List<SearchRow>();
			if (grouped) {
				foreach (IGrouping<string, NodeDef> group in candidates.GroupBy(d => d.Category ?? "Other")) {
					shown.Add(new SearchRow { Category = group.Key, Count = group.Count(), First = group.First() });
					if (collapsed.Contains(group.Key))
						continue;
					foreach (NodeDef def in group)
						shown.Add(new SearchRow { Def = def, Category = group.Key });
				}
			}
			else {
				shown = candidates
					.Where(d => Has(d.DisplayName, needle) || Has(d.Type, needle) || Has(d.Category, needle))
					.OrderBy(d => (d.DisplayName ?? "").StartsWith(needle, StringComparison.OrdinalIgnoreCase) ? 0 : Has(d.DisplayName, needle) ? 1 : 2)
					.Select(d => new SearchRow { Def = d, Category = d.Category })
					.ToList();
			}
			// Enter picks the first node, as before, not a header
			hot = grouped ? Math.Max(0, shown.FindIndex(r => r.Def != null)) : 0;
			scroll = 0;
		}

		// P6c: collapses or expands a category (header clicked, or Enter on it). The highlight stays on that header and the list keeps its scroll.
		private void ToggleCategory(string category)
		{
			Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
			if (!collapsed.Remove(category))
				collapsed.Add(category);
			int keepScroll = scroll;
			Refilter();
			hot = Math.Max(0, shown.FindIndex(r => r.Def == null && r.Category == category));
			int rows = Math.Min(shown.Count, controls.SearchMaxRows);
			scroll = Math.Max(0, Math.Min(keepScroll, shown.Count - rows));
			if (hot < scroll)
				scroll = hot;
			else if (hot >= scroll + rows)
				scroll = hot - rows + 1;
		}

		private bool Has(string text, string needle)
		{
			return text != null && text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private bool Pressed(Keys key)
		{
			return Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);
		}

		// Size from the content, then placed at the anchor and pushed back inside bounds.
		private void Layout(Rectangle bounds)
		{
			int pad = controls.MenuPadding;
			int width;
			int height;
			if (Kind == MenuKind.Search) {
				width = controls.SearchWidth;
				height = pad + controls.SearchFieldHeight + pad + Math.Max(1, Math.Min(shown.Count, controls.SearchMaxRows)) * controls.MenuItemHeight + pad;
			}
			else if (Kind == MenuKind.Node) {
				width = controls.NodeMenuWidth;
				height = pad * 2 + Items.Length * controls.MenuItemHeight;
			}
			else if (Kind == MenuKind.Info) {
				width = controls.InfoWidth;
				height = pad * 2 + controls.MenuItemHeight + infoLines.Count * controls.InfoLineHeight + (infoFooter.Count > 0 ? 6 + infoFooter.Count * (controls.InfoLineHeight - 2) : 0);
			}
			else if (Kind == MenuKind.Open) {
				width = controls.OpenWidth;
				height = pad * 2 + (1 + Math.Max(1, Math.Min(openRows.Count, controls.OpenMaxRows))) * controls.MenuItemHeight;
			}
			else if (Kind == MenuKind.LeaveUnsaved) {
				width = controls.LeaveWidth;
				height = pad + 4 + Math.Max(1, leaveLines.Count) * controls.LeaveLineHeight + controls.LeaveGap + controls.LeaveButtonHeight + pad;
			}
			else {
				width = controls.RenameWidth;
				height = pad + controls.SearchFieldHeight + pad + controls.MenuItemHeight + pad;
			}
			// P6l: the leave-unsaved popup, and the Save As box that follows it, sit in the middle of the canvas
			if (Kind == MenuKind.LeaveUnsaved || (Kind == MenuKind.SaveAs && centerSaveAs)) {
				rect = new Rectangle(Math.Max(bounds.X + 2, bounds.X + (bounds.Width - width) / 2), Math.Max(bounds.Y + 2, bounds.Y + (bounds.Height - height) / 2), width, height);
				return;
			}
			float top = anchorAbove ? anchor.Y - height : anchor.Y;
			int x = (int)Math.Max(bounds.X + 2, Math.Min(anchor.X, bounds.Right - width - 2));
			int y = (int)Math.Max(bounds.Y + 2, Math.Min(top, bounds.Bottom - height - 2));
			rect = new Rectangle(x, y, width, height);
		}

		// Row i of the list (or the message line of the rename box, row 0), under the filter field.
		private Rectangle RowRect(int i)
		{
			int pad = controls.MenuPadding;
			return new Rectangle(rect.X + pad, rect.Y + pad + controls.SearchFieldHeight + pad + i * controls.MenuItemHeight, rect.Width - 2 * pad, controls.MenuItemHeight);
		}

		private Rectangle NodeRow(int i)
		{
			int pad = controls.MenuPadding;
			return new Rectangle(rect.X + pad, rect.Y + pad + i * controls.MenuItemHeight, rect.Width - 2 * pad, controls.MenuItemHeight);
		}

		// P6l: the x at the popup's top right
		private Rectangle LeaveCloseRect()
		{
			int pad = controls.MenuPadding;
			return new Rectangle(rect.Right - pad - controls.LeaveCloseSize, rect.Y + pad, controls.LeaveCloseSize, controls.LeaveCloseSize);
		}

		// P6l: button 0 is Save, button 1 is Leave, side by side along the popup's bottom
		private Rectangle LeaveButtonRect(int index)
		{
			int pad = controls.MenuPadding;
			int total = 2 * controls.LeaveButtonWidth + controls.LeaveButtonGap;
			int left = rect.X + (rect.Width - total) / 2;
			return new Rectangle(left + index * (controls.LeaveButtonWidth + controls.LeaveButtonGap), rect.Bottom - pad - controls.LeaveButtonHeight, controls.LeaveButtonWidth, controls.LeaveButtonHeight);
		}

		// The rename box and the Save As box are the same box.
		private bool TextBox => Kind == MenuKind.Rename || Kind == MenuKind.SaveAs;

		// P6c: one row of the search list: a category header (Def is null; Category, Count and First, a node of it for the color stripe) or a node type (Def).
		private class SearchRow
		{
			public NodeDef Def;
			public string Category;
			public int Count;
			public NodeDef First;
		}

		// One row of the Open list: a heading (Header, not pickable) or a graph file.
		private class OpenRow
		{
			public bool Header;
			public string Text;
			public string RelativePath;
		}

		// P6o: the pinned "+ New graph" row, first in the Open popup (it does not scroll).
		private Rectangle NewRowRect()
		{
			int pad = controls.MenuPadding;
			return new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - 2 * pad, controls.MenuItemHeight);
		}

		// Visible row i of the Open list (no filter field above it; the pinned New graph row is above row 0).
		private Rectangle OpenRowRect(int i)
		{
			int pad = controls.MenuPadding;
			return new Rectangle(rect.X + pad, rect.Y + pad + (i + 1) * controls.MenuItemHeight, rect.Width - 2 * pad, controls.MenuItemHeight);
		}

		// Index into openRows of the visible row under the mouse, or -1.
		private int OpenRowAt(Vector2 mouse)
		{
			int visible = Math.Min(openRows.Count, controls.OpenMaxRows);
			for (int i = 0; i < visible; i++) {
				if (OpenRowRect(i).Contains(mouse.ToPoint()))
					return scroll + i;
			}
			return -1;
		}

		// Index into shown of the visible row under the mouse, or -1.
		private int RowAt(Vector2 mouse)
		{
			int rows = Math.Min(shown.Count, controls.SearchMaxRows);
			for (int i = 0; i < rows; i++) {
				if (RowRect(i).Contains(mouse.ToPoint()))
					return scroll + i;
			}
			return -1;
		}
	}
}