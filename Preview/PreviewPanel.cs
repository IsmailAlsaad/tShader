using System;
using System.Globalization;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Compile;

namespace tShader.Preview
{
	// P3: draws the preview window and handles its mouse input (drag the title bar, close button, toggles, texture slots, sliders).
	// Drawn with MagicPixel and the vanilla font; no art. The quad is drawn last, through the compiled effect, in the premultiplied-alpha
	// format the contract requires (BlendState.AlphaBlend, or a premultiplied additive state). Everything it changes goes through PreviewSystem.
	public class PreviewPanel
	{
		private Vector2 position = new Vector2(100f, 120f);
		private bool dragging;
		private Vector2 dragOffset;
		private string activeSlider;
		private bool previousLeft;
		private BlendState additive;
		private int width = 300;
		private int pad = 12;
		private int titleHeight = 26;
		private int quadSize = 256;
		private int maxParams = 8;

		public void Draw(PreviewSystem preview, SpriteBatch spriteBatch)
		{
			bool left = Main.mouseLeft;
			bool click = left && !previousLeft;
			previousLeft = left;

			ShaderWatcher watcher = ModContent.GetInstance<ShaderWatcher>();
			preview.CheckAttached(watcher);
			if (!preview.Visible || !DevToolGuard.Allowed || Main.gameMenu) {
				dragging = false;
				activeSlider = null;
				return;
			}

			ShaderHelper helper = watcher.Helper;
			preview.ApplyTextures(helper);

			int shown = Math.Min(preview.Params.Count, maxParams);
			int height = titleHeight + pad + quadSize + 8 + 52 + 28 + preview.Slots.Count * 24 + 8 + ParamsHeight(preview, shown) + pad;
			if (preview.Params.Count > shown)
				height += 16;

			// Panel space: the panel is shrunk (never enlarged) so the whole of it fits the screen at the current UI scale.
			// Inside a UI-scale layer Main.mouseX/Y are already in UI space (the space this panel draws in), so the mouse is only divided by fit.
			// The visible UI size comes from the real viewport (always unscaled pixels), so it is right whether or not Main.screenWidth is already UI-scaled here.
			Viewport viewport = Main.instance.GraphicsDevice.Viewport;
			float uiWidth = viewport.Width / Main.UIScale;
			float uiHeight = viewport.Height / Main.UIScale;
			float fit = MathHelper.Clamp(Math.Min((uiWidth - 8f) / width, (uiHeight - 8f) / height), 0.4f, 1f);
			Matrix panelMatrix = Matrix.CreateScale(fit, fit, 1f) * Main.UIScaleMatrix;
			Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY) / fit;
			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, panelMatrix);
			float maxX = Math.Max(0f, uiWidth / fit - width);
			float maxY = Math.Max(0f, uiHeight / fit - height);
			position.X = MathHelper.Clamp(position.X, 0f, maxX);
			position.Y = MathHelper.Clamp(position.Y, 0f, maxY);
			int x = (int)position.X;
			int y = (int)position.Y;
			Rectangle panelRect = new Rectangle(x, y, width, height);
			if (panelRect.Contains(mouse.ToPoint()) || dragging || activeSlider != null)
				Main.LocalPlayer.mouseInterface = true;

			// frame and title bar
			Fill(spriteBatch, panelRect, new Color(20, 24, 36) * 0.95f);
			Fill(spriteBatch, new Rectangle(x, y, width, 1), new Color(90, 110, 160));
			Fill(spriteBatch, new Rectangle(x, y + height - 1, width, 1), new Color(90, 110, 160));
			Fill(spriteBatch, new Rectangle(x, y, 1, height), new Color(90, 110, 160));
			Fill(spriteBatch, new Rectangle(x + width - 1, y, 1, height), new Color(90, 110, 160));
			Fill(spriteBatch, new Rectangle(x + 1, y + 1, width - 2, titleHeight), new Color(40, 50, 80));
			string title = "tShader preview" + (preview.Graph != null ? ": " + preview.Graph.Name : "");
			Text(spriteBatch, Fit(title, 0.85f, width - 40), new Vector2(x + 8, y + 5), Color.White, 0.85f);
			if (Button(spriteBatch, new Rectangle(x + width - 24, y + 3, 20, 20), "x", mouse, click))
				preview.Hide();

			Rectangle dragRect = new Rectangle(x, y, width - 28, titleHeight);
			if (click && dragRect.Contains(mouse.ToPoint())) {
				dragging = true;
				dragOffset = mouse - position;
			}
			if (dragging) {
				if (left)
					position = mouse - dragOffset;
				else
					dragging = false;
			}

			// backdrop under the quad
			y += titleHeight + pad;
			Rectangle quadRect = new Rectangle(x + (width - quadSize) / 2, y, quadSize, quadSize);
			DrawBackdrop(spriteBatch, quadRect, preview.BlackBackdrop);
			if (!helper.Loaded)
				Text(spriteBatch, "waiting for a compiled shader", new Vector2(quadRect.X + 40, quadRect.Y + quadSize / 2 - 8), Color.White, 0.8f);
			y += quadSize + 8;

			// status: what is shown, the last compile result, the last problem
			int statusTop = y;
			Text(spriteBatch, Fit(watcher.WatchedFx == null ? "nothing watched: /tshader preview <graph>" : watcher.Label, 0.75f, width - 2 * pad), new Vector2(x + pad, y), Color.White, 0.75f);
			y += 16;
			string status = watcher.Status ?? "";
			Text(spriteBatch, Fit(status, 0.75f, width - 2 * pad), new Vector2(x + pad, y), status.StartsWith("compiled") ? Color.LightGreen : Color.Orange, 0.75f);
			y += 16;
			if (!string.IsNullOrEmpty(preview.Message))
				Text(spriteBatch, Fit(preview.Message, 0.75f, width - 2 * pad), new Vector2(x + pad, y), Color.OrangeRed, 0.75f);
			y = statusTop + 52;

			// toggles
			int half = (width - 2 * pad - 6) / 2;
			if (Button(spriteBatch, new Rectangle(x + pad, y, half, 22), "Blend: " + (preview.Additive ? "Additive" : "Alpha"), mouse, click))
				preview.Additive = !preview.Additive;
			if (Button(spriteBatch, new Rectangle(x + pad + half + 6, y, half, 22), "Back: " + (preview.BlackBackdrop ? "Black" : "Checker"), mouse, click))
				preview.BlackBackdrop = !preview.BlackBackdrop;
			y += 28;

			// texture slots
			foreach (int slot in preview.Slots) {
				Text(spriteBatch, "Slot " + slot + (slot == 0 ? " (sprite)" : ""), new Vector2(x + pad, y + 3), Color.White, 0.75f);
				if (Button(spriteBatch, new Rectangle(x + pad + 100, y, width - 2 * pad - 100, 22), preview.SlotLabel(slot), mouse, click))
					preview.CycleTexture(slot);
				y += 24;
			}
			y += 8;

			// parameters
			string[] channel = { "R", "G", "B", "A" };
			for (int i = 0; i < shown; i++) {
				PreviewParam param = preview.Params[i];
				Text(spriteBatch, Fit(param.Label, 0.8f, width - 2 * pad - 70), new Vector2(x + pad, y), Color.White, 0.8f);
				if (param.IsColor) {
					Color swatch = new Color(MathHelper.Clamp(param.Value[0], 0f, 1f), MathHelper.Clamp(param.Value[1], 0f, 1f), MathHelper.Clamp(param.Value[2], 0f, 1f));
					Fill(spriteBatch, new Rectangle(x + width - pad - 18, y + 1, 18, 14), swatch);
					y += 18;
					for (int c = 0; c < 4; c++) {
						Slider(spriteBatch, preview, param, c, new Rectangle(x + pad + 14, y + 2, width - 2 * pad - 14, 10), channel[c], mouse, click);
						y += 14;
					}
					y += 6;
				}
				else {
					string valueText = param.Value[0].ToString("0.00", CultureInfo.InvariantCulture);
					Text(spriteBatch, valueText, new Vector2(x + width - pad - TextWidth(valueText, 0.8f), y), Color.LightGray, 0.8f);
					y += 18;
					Slider(spriteBatch, preview, param, 0, new Rectangle(x + pad, y, width - 2 * pad, 10), null, mouse, click);
					y += 16;
				}
			}
			if (preview.Params.Count > shown)
				Text(spriteBatch, "+" + (preview.Params.Count - shown) + " more parameter(s) not shown", new Vector2(x + pad, y), Color.Gray, 0.75f);

			if (!left)
				activeSlider = null;

			// the quad, through the compiled effect (premultiplied output)
			if (helper.Loaded) {
				if (additive == null) {
					additive = new BlendState {
						ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
						AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One
					};
				}
				spriteBatch.End();
				spriteBatch.Begin(SpriteSortMode.Immediate, preview.Additive ? additive : BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, helper.Effect, panelMatrix);
				helper.Apply();
				// Slots 1 to 3 are bound on the device as well as through the effect parameters (SpriteBatch only binds slot 0).
				GraphicsDevice device = Main.instance.GraphicsDevice;
				foreach (int slot in preview.Slots) {
					Texture2D slotTexture = slot == 0 ? null : preview.TextureFor(slot);
					if (slotTexture == null)
						continue;
					device.Textures[slot] = slotTexture;
					device.SamplerStates[slot] = SamplerState.LinearWrap;
				}
				Texture2D sprite = preview.TextureFor(0);
				spriteBatch.Draw(sprite ?? TextureAssets.MagicPixel.Value, quadRect, Color.White);
				spriteBatch.End();
				foreach (int slot in preview.Slots) {
					if (slot > 0)
						device.Textures[slot] = null;
				}
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, panelMatrix);
			}

			// back to the layer's own UI matrix for whatever draws after the panel
			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.UIScaleMatrix);
		}

		private int ParamsHeight(PreviewSystem preview, int shown)
		{
			int total = 0;
			for (int i = 0; i < shown; i++)
				total += preview.Params[i].IsColor ? 80 : 34;
			return total;
		}

		// Dragging a slider sets the parameter on every frame the value changes. activeSlider keeps the drag going outside the track.
		private void Slider(SpriteBatch spriteBatch, PreviewSystem preview, PreviewParam param, int c, Rectangle track, string tag, Vector2 mouse, bool click)
		{
			string id = param.NodeId + "#" + c;
			Rectangle hit = new Rectangle(track.X, track.Y - 3, track.Width, track.Height + 6);
			if (click && hit.Contains(mouse.ToPoint()))
				activeSlider = id;
			if (activeSlider == id && Main.mouseLeft) {
				float t = MathHelper.Clamp((mouse.X - track.X) / track.Width, 0f, 1f);
				float value = MathHelper.Lerp(param.Min[c], param.Max[c], t);
				if (value != param.Value[c])
					preview.SetValue(param, c, value);
			}
			float fill = MathHelper.Clamp((param.Value[c] - param.Min[c]) / Math.Max(0.0001f, param.Max[c] - param.Min[c]), 0f, 1f);
			int fillWidth = (int)(track.Width * fill);
			Fill(spriteBatch, track, new Color(50, 56, 76));
			Fill(spriteBatch, new Rectangle(track.X, track.Y, fillWidth, track.Height), new Color(110, 150, 230));
			Fill(spriteBatch, new Rectangle(track.X + fillWidth - 2, track.Y - 2, 4, track.Height + 4), Color.White);
			if (tag != null) {
				Text(spriteBatch, tag, new Vector2(track.X - 14, track.Y - 4), Color.LightGray, 0.7f);
				Text(spriteBatch, param.Value[c].ToString("0.00", CultureInfo.InvariantCulture), new Vector2(track.Right - 34, track.Y - 4), Color.LightGray, 0.6f);
			}
		}

		private void DrawBackdrop(SpriteBatch spriteBatch, Rectangle area, bool black)
		{
			if (black) {
				Fill(spriteBatch, area, Color.Black);
				return;
			}
			Fill(spriteBatch, area, new Color(200, 200, 200));
			int cell = 16;
			for (int cy = 0; cy < area.Height / cell; cy++) {
				for (int cx = 0; cx < area.Width / cell; cx++) {
					if (((cx + cy) & 1) == 0)
						Fill(spriteBatch, new Rectangle(area.X + cx * cell, area.Y + cy * cell, cell, cell), new Color(150, 150, 150));
				}
			}
		}

		private bool Button(SpriteBatch spriteBatch, Rectangle rect, string label, Vector2 mouse, bool click)
		{
			bool hover = rect.Contains(mouse.ToPoint());
			Fill(spriteBatch, rect, hover ? new Color(70, 90, 140) : new Color(48, 60, 96));
			string shown = Fit(label, 0.8f, rect.Width - 8);
			Text(spriteBatch, shown, new Vector2(rect.X + (rect.Width - TextWidth(shown, 0.8f)) / 2f, rect.Y + 3f), Color.White, 0.8f);
			return hover && click;
		}

		private void Fill(SpriteBatch spriteBatch, Rectangle rect, Color color)
		{
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, rect, color);
		}

		private void Text(SpriteBatch spriteBatch, string text, Vector2 position, Color color, float scale)
		{
			Utils.DrawBorderString(spriteBatch, text, position, color, scale);
		}

		private float TextWidth(string text, float scale)
		{
			return FontAssets.MouseText.Value.MeasureString(text).X * scale;
		}

		// Keeps text on one line and inside maxWidth: characters the font may not have become '?', long text is cut and ends in "...".
		private string Fit(string text, float scale, int maxWidth)
		{
			StringBuilder clean = new StringBuilder();
			foreach (char c in text ?? "") {
				if (clean.Length >= 140)
					break;
				clean.Append(c >= ' ' && c <= '~' ? c : '?');
			}
			string result = clean.ToString();
			if (TextWidth(result, scale) <= maxWidth)
				return result;
			while (result.Length > 1 && TextWidth(result + "...", scale) > maxWidth)
				result = result.Substring(0, result.Length - 1);
			return result + "...";
		}
	}
}