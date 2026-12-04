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

namespace tShader.Editor
{
	public enum MenuKind
	{
		None,
		Search,
		Node,
		Rename
	}

	public enum MenuResultKind
	{
		None,
		// a node type was picked in the search menu (Def)
		Pick,
		// "Rename" was chosen in the node menu: the panel opens the rename box
		StartRename,
		// Enter in the rename box (Text); the box stays open until the panel closes it or reports an error
		Rename,
		Copy,
		Delete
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
		private List<NodeDef> shown = new List<NodeDef>();
		private Vector2 anchor;
		private bool anchorAbove;
		private Rectangle rect;
		private Rectangle layoutBounds;
		private int hot;
		private int scroll;
		private Vector2 lastMouse;
		private string hint = "";
		private string error;
		private readonly string[] nodeItems = { "Rename", "Copy", "Delete" };

		public EditorMenus(EditorControls controls)
		{
			this.controls = controls;
		}

		public MenuKind Kind { get; private set; }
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
			Kind = MenuKind.Search;
			anchor = at;
			anchorAbove = above;
			candidates = nodes;
			error = null;
			input.MaxLength = controls.SearchMaxLength;
			input.Begin("");
			Refilter();
		}

		public void OpenNode(Vector2 at)
		{
			input.End();
			Kind = MenuKind.Node;
			anchor = at;
			anchorAbove = false;
			error = null;
		}

		public void OpenRename(Vector2 at, string text, string hintText)
		{
			Kind = MenuKind.Rename;
			anchor = at;
			anchorAbove = false;
			hint = hintText;
			error = null;
			input.MaxLength = controls.NameMaxLength;
			input.Begin(text);
		}

		public void Close()
		{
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
			TextInputResult typed = Kind == MenuKind.Node ? TextInputResult.None : input.Update();
			if (typed == TextInputResult.Cancelled) {
				Close();
				return result;
			}
			if (Kind == MenuKind.Search && typed == TextInputResult.Changed)
				Refilter();
			Layout(bounds);
			bool inside = rect.Contains(mouse.ToPoint());

			if (Kind == MenuKind.Node && Pressed(Keys.Escape)) {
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
					result.Kind = MenuResultKind.Pick;
					result.Def = shown[Math.Min(hot, shown.Count - 1)];
					Close();
					return result;
				}
			}
			else if (Kind == MenuKind.Rename && typed == TextInputResult.Accepted) {
				result.Kind = MenuResultKind.Rename;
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
				if (Kind == MenuKind.Search) {
					int row = RowAt(mouse);
					if (row >= 0) {
						result.Kind = MenuResultKind.Pick;
						result.Def = shown[row];
						Close();
						return result;
					}
				}
				else if (Kind == MenuKind.Node) {
					for (int i = 0; i < nodeItems.Length; i++) {
						if (NodeRow(i).Contains(mouse.ToPoint())) {
							result.Kind = i == 0 ? MenuResultKind.StartRename : i == 1 ? MenuResultKind.Copy : MenuResultKind.Delete;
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
				for (int i = 0; i < nodeItems.Length; i++) {
					Rectangle row = NodeRow(i);
					if (row.Contains(mouse.ToPoint()))
						UiDraw.Fill(spriteBatch, row, controls.MenuHover);
					UiDraw.Text(spriteBatch, nodeItems[i], new Vector2(row.X + 8, row.Y + 2), Color.White, 0.8f);
				}
				return;
			}

			Rectangle field = new Rectangle(rect.X + pad, rect.Y + pad, rect.Width - 2 * pad, controls.SearchFieldHeight);
			UiDraw.Fill(spriteBatch, field, controls.FieldColor);
			input.Draw(spriteBatch, field, Kind == MenuKind.Search ? "Search nodes..." : hint, Color.White, controls.MenuDim);
			if (Kind == MenuKind.Rename) {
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
				NodeDef def = shown[index];
				Rectangle row = RowRect(i);
				if (index == hot)
					UiDraw.Fill(spriteBatch, row, controls.MenuHover);
				UiDraw.Fill(spriteBatch, new Rectangle(row.X, row.Y, 4, row.Height), controls.HeaderColor(def));
				string category = UiDraw.Fit(def.Category ?? "", 0.7f, 70);
				float categoryWidth = UiDraw.TextWidth(category, 0.7f);
				UiDraw.Text(spriteBatch, UiDraw.Fit(def.DisplayName ?? def.Type, 0.8f, (int)(row.Width - 24 - categoryWidth)), new Vector2(row.X + 9, row.Y + 2), Color.White, 0.8f);
				UiDraw.Text(spriteBatch, category, new Vector2(row.Right - 10 - categoryWidth, row.Y + 3), controls.MenuDim, 0.7f);
			}
			if (shown.Count > rows) {
				int trackHeight = rows * controls.MenuItemHeight;
				int thumbHeight = Math.Max(8, trackHeight * rows / shown.Count);
				int thumbTop = (trackHeight - thumbHeight) * scroll / Math.Max(1, shown.Count - rows);
				UiDraw.Fill(spriteBatch, new Rectangle(rect.Right - pad - 3, RowRect(0).Y + thumbTop, 3, thumbHeight), controls.PanelBorder);
			}
		}

		// Types whose name, internal name or category contains the typed text; names that start with it come first, then names that contain it.
		private void Refilter()
		{
			string needle = input.Text.Trim();
			if (needle.Length == 0)
				shown = new List<NodeDef>(candidates);
			else {
				shown = candidates
					.Where(d => Has(d.DisplayName, needle) || Has(d.Type, needle) || Has(d.Category, needle))
					.OrderBy(d => (d.DisplayName ?? "").StartsWith(needle, StringComparison.OrdinalIgnoreCase) ? 0 : Has(d.DisplayName, needle) ? 1 : 2)
					.ToList();
			}
			hot = 0;
			scroll = 0;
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
				height = pad * 2 + nodeItems.Length * controls.MenuItemHeight;
			}
			else {
				width = controls.RenameWidth;
				height = pad + controls.SearchFieldHeight + pad + controls.MenuItemHeight + pad;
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