using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.UI;

namespace tShader.Common
{
	// While the cursor is over a tShader window the game underneath must stay quiet: no keybind fires (Ctrl + C also pressing C, R mounting the player)
	// and no vanilla hover text or interact icon shows through. A window calls Mark() on every draw in which it holds the mouse (the cursor is over it, or a
	// drag that started in it is running). The state is read in PostUpdateInput and ModifyInterfaceLayers, which run before the next draw, so it is
	// one frame behind: Captured stays true for the frame of the mark and the next one.
	// The window's own hotkeys read the keyboard directly (Main.keyState), so clearing the game's triggers does not touch them.
	public class UiOcclusion : ModSystem
	{
		private uint markedAt;
		private bool marked;
		private Rectangle previewRect;
		private uint previewRectAt;
		private bool previewRectSet;

		public void Mark()
		{
			markedAt = Main.GameUpdateCount;
			marked = true;
		}

		public bool Captured => marked && Main.GameUpdateCount - markedAt <= 1;

		// The preview panel draws above the editor and reports its window rectangle (UI space) on every draw. The editor, which sits below it, asks
		// PreviewCovers, so it can ignore a cursor that is over the preview. Like Captured, the answer is valid for the frame of the report and the next one,
		// so a hidden preview covers nothing.
		public void SetPreviewRect(Rectangle rect)
		{
			previewRect = rect;
			previewRectAt = Main.GameUpdateCount;
			previewRectSet = true;
		}

		public bool PreviewCovers(Vector2 uiPoint)
		{
			return previewRectSet && Main.GameUpdateCount - previewRectAt <= 1 && previewRect.Contains(uiPoint.ToPoint());
		}

		// Runs after the input is read and before the player uses it: every trigger (keyboard and mouse bindings, held, just pressed, just released) is off.
		public override void PostUpdateInput()
		{
			if (!Captured || Main.gameMenu)
				return;
			ClearTriggers(PlayerInput.Triggers.Current);
			ClearTriggers(PlayerInput.Triggers.JustPressed);
			ClearTriggers(PlayerInput.Triggers.JustReleased);
		}

		private void ClearTriggers(TriggersSet set)
		{
			foreach (string name in set.KeyStatus.Keys.ToList())
				set.KeyStatus[name] = false;
		}

		// The vanilla layers that draw hover text and the interact icon next to the cursor are switched off while a window holds the mouse.
		// Anything a tShader window draws itself is in its own layer and stays.
		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			if (!Captured)
				return;
			foreach (GameInterfaceLayer layer in layers) {
				if (layer.Name == "Vanilla: Mouse Text" || layer.Name == "Vanilla: Mouse Over" || layer.Name == "Vanilla: Interact Item Icon")
					layer.Active = false;
			}
		}
	}
}