using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace tShader.Common
{
	// P4a1: extracted from PreviewPanel because the editor panel needs the same number. The size of the visible screen in UI space,
	// that is the space inside an InterfaceScaleType.UI layer (where Main.mouseX/Y are also already in UI space).
	// It comes from the real viewport, which is always unscaled pixels, so it is right whether or not Main.screenWidth is already UI-scaled.
	public static class UiSpace
	{
		public static Vector2 VisibleSize()
		{
			Viewport viewport = Main.instance.GraphicsDevice.Viewport;
			return new Vector2(viewport.Width / Main.UIScale, viewport.Height / Main.UIScale);
		}
	}
}