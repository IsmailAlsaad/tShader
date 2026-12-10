using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4a1: every number, key and color the editor uses, in one place. They are expression-bodied properties on purpose: a hot reload picks up
	// an edited property body, but not an edited field initializer on an object that already exists. Nothing here is const or static.
	// Controls follow Unity Shader Graph: middle mouse (or Alt + left mouse) pans, the wheel zooms at the cursor, left mouse drags nodes.
	public class EditorControls
	{
		// input
		public bool PanWithMiddleMouse => true;
		public Keys PanModifierKey => Keys.LeftAlt;
		public Keys FitKey => Keys.F;
		// Ctrl + S compiles while the cursor is over the editor window
		public Keys CompileKey => Keys.S;
		public Keys CompileModifierKey => Keys.LeftControl;
		public Keys CompileModifierKeyAlt => Keys.RightControl;
		public Keys DeleteKey => Keys.Delete;
		public Keys DeleteKeyAlt => Keys.Back;
		// Shift or Ctrl while clicking a node or dragging a box adds to the selection (clicking a selected node then removes it).
		// Ctrl + C / Ctrl + V copy and paste (Ctrl is CompileModifierKey / CompileModifierKeyAlt).
		public Keys AddModifierKey => Keys.LeftShift;
		public Keys AddModifierKeyAlt => Keys.RightShift;
		public Keys CopyKey => Keys.C;
		public Keys PasteKey => Keys.V;
		// Ctrl + Z undoes, Ctrl + Y or Ctrl + Shift + Z (Shift is AddModifierKey) redoes.
		public Keys UndoKey => Keys.Z;
		public Keys RedoKey => Keys.Y;
		// How many undo steps are kept; the oldest is dropped first.
		public int HistoryLimit => 100;

		// zoom
		public float ZoomStart => 1f;
		public float ZoomMin => 0.25f;
		public float ZoomMax => 2.5f;
		// factor per wheel notch
		public float ZoomStep => 1.1f;
		// below this zoom port labels, values and ids are not drawn (unreadable); node titles are always drawn
		public float TextHideZoom => 0.35f;
		public float FitPadding => 40f;

		// wiring, in screen pixels (divided by the zoom to get canvas units, so they feel the same at any zoom)
		public float PortHitPixels => 10f;
		public float SnapPixels => 26f;
		public float WireHitPixels => 7f;
		// the cursor must move this far (screen pixels) from the press before a drag on empty canvas becomes a selection box,
		// or before a click on a node inside a multi-selection counts as a drag
		public float MarqueeStartPixels => 4f;
		// pasted nodes land this far from the originals when the cursor is not over the canvas (canvas units)
		public float PasteOffset => 24f;

		// panel (UI units)
		public Vector2 PanelStartPosition => new Vector2(480f, 120f);
		public Vector2 PanelStartSize => new Vector2(640f, 420f);
		public Vector2 PanelMinSize => new Vector2(480f, 240f);
		public int TitleHeight => 26;
		public int StatusHeight => 36;
		public int GripSize => 14;
		// title bar full-screen button, and the buttons in the bottom-right of the canvas
		public int TitleButtonWidth => 84;
		public int TitleButtonGap => 4;
		public int CanvasButtonHeight => 24;
		public int CanvasButtonMargin => 8;
		public int CompileButtonWidth => 80;
		// P4b4d: Save and Open sit left of Compile
		public int SaveButtonWidth => 52;
		public int OpenButtonWidth => 52;
		// P5a: Export sits left of Save
		public int ExportButtonWidth => 60;
		// P5c: Import sits left of Export
		public int ImportButtonWidth => 60;
		public int CanvasButtonGap => 6;
		// the cost readout turns orange from this fraction of the budget, red above 1
		public float BudgetNearFraction => 0.8f;
		// popups: the node search menu, the node context menu and the rename box (UI units)
		public int MenuItemHeight => 20;
		public int MenuPadding => 4;
		public int SearchWidth => 230;
		public int SearchFieldHeight => 24;
		public int SearchMaxRows => 10;
		public int SearchMaxLength => 24;
		public int NodeMenuWidth => 120;
		// P6d2: the node Info popup (width, line height, text scale) and the Mute button (since P6k3 in the canvas's top-left corner, next to Expand / Collapse nodes)
		public int InfoWidth => 300;
		public int InfoLineHeight => 16;
		public float InfoTextScale => 0.75f;
		public int MuteButtonWidth => 56;
		// P6k3: the Expand nodes / Collapse nodes button
		public int ThumbAllButtonWidth => 104;
		public Color MuteButtonColor => new Color(120, 60, 60);
		// P4b4d: the Open list
		public int OpenWidth => 280;
		public int OpenMaxRows => 12;
		// P6o: the pinned "+ New graph" row of the Open list
		public Color OpenNewColor => new Color(130, 220, 140);
		public int RenameWidth => 240;
		public int NameMaxLength => 32;

		// node layout (canvas units, so they scale with zoom)
		public float NodeWidth => 170f;
		public float HeaderHeight => 24f;
		public float RowHeight => 20f;
		public float ValueRowHeight => 18f;
		// P6j: the small box left of an input without a wire (canvas units). It reaches InputBoxOverlap into the node, so the node's edge covers its right end;
		// its width follows its text (at least InputBoxMinWidth) and the text sits InputBoxPad from each side.
		public float InputBoxHeight => 16f;
		public float InputBoxMinWidth => 26f;
		public float InputBoxPad => 6f;
		public float InputBoxOverlap => -6f;
		public float InputBoxTextTop => 2f;
		public Color InputBoxDefaultText => new Color(140, 148, 172);
		public Color InputBoxTypedText => new Color(240, 214, 140);
		public Color InputBoxChipText => new Color(110, 116, 140);
		// P4b4c: the Load... button at the right end of a Texture Sample's slot row (canvas units)
		public float LoadButtonWidth => 54f;
		public float ClearButtonWidth => 16f;
		public Color ClearButtonColor => new Color(104, 56, 56);
		public Color LoadButtonColor => new Color(52, 66, 104);
		// P4b4b: the color picker popup (width, and the height of one slider row)
		public int ColorPickerWidth => 200;
		public int ColorPickerRowHeight => 20;
		// P6e: the Float Properties popup (size, and the largest number a range box accepts)
		public int PropsWidth => 220;
		public int PropsHeight => 100;
		// P6m: how far the Min / Max row moves down for each extra slider
		public int PropsRowPitch => 28;
		public float PropsLimit => 100000f;
		public float NodeBottomPad => 6f;
		// P6k2: the per-node thumbnail (canvas units): the toggle in the node's header, the square under the node's values, and what runs it
		public float ToggleSize => 14f;
		public float ToggleRight => 5f;
		public float ToggleTop => 5f;
		public float ThumbSize => 96f;
		public float ThumbPad => 6f;
		public float ThumbCheckCell => 12f;
		public int ThumbDebounceMs => 300;
		public Color ToggleColor => new Color(52, 66, 104);
		public Color ToggleOnColor => new Color(86, 116, 178);
		public Color ThumbBorder => new Color(10, 12, 18);
		public Color ThumbCheckA => new Color(74, 78, 92);
		public Color ThumbCheckB => new Color(48, 52, 64);
		public Color ThumbError => new Color(230, 150, 60);
		public Color ThumbLabelBack => new Color(0, 0, 0, 150);
		public float PortRadius => 5f;
		public float BorderWidth => 1.5f;
		public float TextScale => 0.75f;
		public float ValueTextScale => 0.7f;
		public float HeaderTextScale => 0.8f;
		// text top, measured from the top of its row
		public float TextTopOffset => 2f;

		// grid
		public float GridSize => 32f;
		public int GridMajorEvery => 4;
		// the grid is hidden when its cells would be smaller than this on screen
		public float GridMinPixels => 6f;

		// wires
		public float WireThickness => 2.5f;
		public int WireSegments => 24;
		public float SelectedWireScale => 1.7f;

		// colors
		public Color PanelColor => new Color(20, 24, 36) * 0.95f;
		public Color PanelBorder => new Color(90, 110, 160);
		public Color TitleColor => new Color(40, 50, 80);
		public Color CanvasColor => new Color(26, 28, 38);
		public Color GridColor => new Color(255, 255, 255) * 0.05f;
		public Color GridMajorColor => new Color(255, 255, 255) * 0.10f;
		public Color NodeBody => new Color(34, 38, 54);
		public Color NodeBorder => new Color(12, 14, 20);
		public Color SelectedBorder => new Color(255, 214, 90);
		public Color ValueText => new Color(170, 176, 196);
		public Color UnknownHeader => new Color(130, 40, 40);
		public Color SnapValid => new Color(120, 235, 140);
		public Color SnapInvalid => new Color(235, 90, 90);
		public Color DirtyButton => new Color(190, 110, 40);
		public Color MenuColor => new Color(24, 28, 42);
		public Color MenuHover => new Color(70, 90, 140);
		public Color MenuHeaderColor => new Color(38, 44, 66);
		public Color FieldColor => new Color(12, 14, 22);
		public Color MenuDim => new Color(140, 148, 172);
		public Color ErrorText => new Color(240, 110, 110);
		// P6l: the leave-unsaved popup: size, text, buttons, the dimming over the window behind it, and the Leave button's color
		public int LeaveWidth => 280;
		public float LeaveTextScale => 0.85f;
		public int LeaveLineHeight => 20;
		public int LeaveCloseSize => 20;
		public int LeaveButtonWidth => 84;
		public int LeaveButtonHeight => 24;
		public int LeaveButtonGap => 12;
		public int LeaveGap => 14;
		public Color LeaveDim => new Color(0, 0, 0) * 0.45f;
		public Color LeaveButtonColor => new Color(120, 56, 56);
		public Color MarqueeFill => new Color(120, 160, 255) * 0.18f;
		public Color MarqueeBorder => new Color(150, 185, 255) * 0.9f;
		public Color BudgetOk => new Color(210, 214, 226);
		public Color BudgetNear => new Color(240, 170, 70);
		public Color BudgetOver => new Color(240, 90, 90);
		public Color BudgetUnknown => new Color(150, 156, 176);

		public Color HeaderColor(NodeDef def)
		{
			if (def == null)
				return UnknownHeader;
			if (def.IsOutput)
				return new Color(120, 56, 56);
			if (def.IsProperty)
				return new Color(56, 110, 70);
			return new Color(52, 68, 112);
		}

		public Color PortColor(PortType type)
		{
			switch (type) {
				case PortType.Vec2:
					return new Color(150, 230, 140);
				case PortType.Vec3:
					return new Color(240, 230, 120);
				case PortType.Vec4:
					return new Color(240, 140, 220);
				case PortType.Dynamic:
					return new Color(120, 210, 240);
				default:
					return new Color(210, 210, 210);
			}
		}
	}
}