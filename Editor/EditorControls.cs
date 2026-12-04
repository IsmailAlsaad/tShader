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

		// zoom
		public float ZoomStart => 1f;
		public float ZoomMin => 0.25f;
		public float ZoomMax => 2.5f;
		// factor per wheel notch
		public float ZoomStep => 1.1f;
		// below this zoom node text is not drawn (it would be unreadable)
		public float TextHideZoom => 0.35f;
		public float FitPadding => 40f;

		// panel (UI units)
		public Vector2 PanelStartPosition => new Vector2(480f, 120f);
		public Vector2 PanelStartSize => new Vector2(640f, 420f);
		public Vector2 PanelMinSize => new Vector2(360f, 240f);
		public int TitleHeight => 26;
		public int StatusHeight => 20;
		public int GripSize => 14;

		// node layout (canvas units, so they scale with zoom)
		public float NodeWidth => 170f;
		public float HeaderHeight => 24f;
		public float RowHeight => 20f;
		public float ValueRowHeight => 18f;
		public float NodeBottomPad => 6f;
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