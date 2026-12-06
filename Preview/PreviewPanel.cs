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
		// P6d: the panel's one text field: a number typed over a slider (double-click) or a hex color typed in the Hex box (fieldChannel -1)
		private readonly UiTextInput field = new UiTextInput();
		private readonly HexColor hexColor = new HexColor();
		private PreviewParam fieldParam;
		private int fieldChannel;
		private Rectangle fieldRect;
		private string fieldProblem;
		private string lastClickId;
		private uint lastClickTick;
		private Vector2 lastClickMouse;
		// two presses on the same slider within this many game ticks (60 per second) and this many pixels are a double-click
		private int doubleClickTicks = 20;
		private float doubleClickPixels = 4f;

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
				EndField(preview);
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
			Vector2 uiSize = UiSpace.VisibleSize();
			float uiWidth = uiSize.X;
			float uiHeight = uiSize.Y;
			float fit = MathHelper.Clamp(Math.Min((uiWidth - 8f) / width, (uiHeight - 8f) / height), 0.4f, 1f);
			Matrix panelMatrix = Matrix.CreateScale(fit, fit, 1f) * Main.UIScaleMatrix;
			// This panel draws above the editor, so it always sees the cursor. It reports its rectangle (in UI space; the panel's own hit tests use panel space)
			// so the editor below can ignore a cursor that is over it.
			UiOcclusion occlusion = ModContent.GetInstance<UiOcclusion>();
			Vector2 mouse = new Vector2(Main.mouseX, Main.mouseY) / fit;
			UpdateField(preview, mouse, ref click);
			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, panelMatrix);
			float maxX = Math.Max(0f, uiWidth / fit - width);
			float maxY = Math.Max(0f, uiHeight / fit - height);
			position.X = MathHelper.Clamp(position.X, 0f, maxX);
			position.Y = MathHelper.Clamp(position.Y, 0f, maxY);
			int x = (int)position.X;
			int y = (int)position.Y;
			Rectangle panelRect = new Rectangle(x, y, width, height);
			occlusion.SetPreviewRect(new Rectangle((int)(x * fit), (int)(y * fit), (int)Math.Ceiling(width * fit), (int)Math.Ceiling(height * fit)));
			if (panelRect.Contains(mouse.ToPoint()) || dragging || activeSlider != null) {
				Main.LocalPlayer.mouseInterface = true;
				occlusion.Mark();
			}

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
			string shownMessage = fieldProblem ?? preview.Message;
			if (!string.IsNullOrEmpty(shownMessage))
				Text(spriteBatch, Fit(shownMessage, 0.75f, width - 2 * pad), new Vector2(x + pad, y), Color.OrangeRed, 0.75f);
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
					HexBox(spriteBatch, param, new Rectangle(x + pad + 30, y, 104, 16), mouse, click);
					y += 20;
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
			if (field.Active)
				DrawField(spriteBatch);
			preview.TextCaptured = field.Active;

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
				total += preview.Params[i].IsColor ? 100 : 34;
			return total;
		}

		// Dragging a slider sets the parameter on every frame the value changes. activeSlider keeps the drag going outside the track.
		private void Slider(SpriteBatch spriteBatch, PreviewSystem preview, PreviewParam param, int c, Rectangle track, string tag, Vector2 mouse, bool click)
		{
			string id = param.NodeId + "#" + c;
			Rectangle hit = new Rectangle(track.X, track.Y - 3, track.Width, track.Height + 6);
			bool editing = field.Active && fieldParam == param && fieldChannel == c;
			if (click && !editing && hit.Contains(mouse.ToPoint())) {
				if (lastClickId == id && Main.GameUpdateCount - lastClickTick <= (uint)doubleClickTicks && (mouse - lastClickMouse).Length() <= doubleClickPixels) {
					// the second press: no drag, the number field opens with the value as it is now (the first press already set the slider where it landed)
					lastClickId = null;
					BeginField(param, c, track, param.Value[c].ToString("0.###", CultureInfo.InvariantCulture));
					editing = true;
				}
				else {
					lastClickId = id;
					lastClickTick = Main.GameUpdateCount;
					lastClickMouse = mouse;
					activeSlider = id;
					ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
				}
			}
			if (activeSlider == id && Main.mouseLeft) {
				float t = MathHelper.Clamp((mouse.X - track.X) / track.Width, 0f, 1f);
				float value = MathHelper.Lerp(param.Min[c], param.Max[c], t);
				if (value != param.Value[c]) {
					preview.SetValue(param, c, value);
					ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Tick);
				}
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
			if (editing)
				fieldRect = new Rectangle(track.X, track.Y - 4, track.Width, 18);
		}

		// P6d: opens the panel's text field over a slider track (channel 0 to 3) or the Hex box (channel -1). rect is where it is drawn (panel space).
		private void BeginField(PreviewParam param, int channel, Rectangle rect, string text)
		{
			fieldParam = param;
			fieldChannel = channel;
			fieldRect = rect;
			fieldProblem = null;
			activeSlider = null;
			field.MaxLength = channel < 0 ? 9 : 12;
			field.Begin(text);
			ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Open);
		}

		private void EndField(PreviewSystem preview)
		{
			field.End();
			fieldParam = null;
			fieldProblem = null;
			preview.TextCaptured = false;
		}

		// Once per frame while a field is open: Enter accepts, Escape cancels, a click outside the field accepts (and is used up, so nothing under it reacts).
		// A refused value keeps the field open with a red message; Escape always gets out.
		private void UpdateField(PreviewSystem preview, Vector2 mouse, ref bool click)
		{
			if (!field.Active)
				return;
			// the graph was reloaded under the field: the parameter it edited is gone
			if (fieldParam == null || !preview.Params.Contains(fieldParam)) {
				EndField(preview);
				return;
			}
			bool outside = click && !fieldRect.Contains(mouse.ToPoint());
			TextInputResult result = field.Update();
			if (result == TextInputResult.Changed)
				fieldProblem = null;
			if (result == TextInputResult.Cancelled) {
				EndField(preview);
				return;
			}
			if (result == TextInputResult.Accepted || outside) {
				if (outside)
					click = false;
				if (Commit(preview))
					EndField(preview);
				else
					ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Fail);
			}
		}

		// Writes the typed value through the same path as a slider drag (SetValue: in-memory graph and the shader parameter, no recompile). A Float outside the
		// slider's range widens the range; Color channels are clamped to 0 to 1 and rounded to 2 decimals; ',' works as the decimal point.
		private bool Commit(PreviewSystem preview)
		{
			PreviewParam param = fieldParam;
			if (fieldChannel < 0) {
				if (!hexColor.TryParse(field.Text, param.Value[3], out float[] parsed)) {
					fieldProblem = "Hex needs 6 or 8 digits: RRGGBB or RRGGBBAA.";
					return false;
				}
				for (int i = 0; i < 4; i++)
					preview.SetValue(param, i, parsed[i]);
				ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
				return true;
			}
			string text = field.Text.Trim().Replace(',', '.');
			if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || float.IsNaN(value) || float.IsInfinity(value)) {
				fieldProblem = "Type a number, for example 0.5";
				return false;
			}
			if (param.IsColor)
				value = (float)Math.Round(MathHelper.Clamp(value, 0f, 1f), 2);
			else {
				param.Min[fieldChannel] = Math.Min(param.Min[fieldChannel], value);
				param.Max[fieldChannel] = Math.Max(param.Max[fieldChannel], value);
			}
			preview.SetValue(param, fieldChannel, value);
			ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
			return true;
		}

		// The Hex box of a Color: shows the color as RRGGBBAA; a click opens it for typing (Enter accepts).
		private void HexBox(SpriteBatch spriteBatch, PreviewParam param, Rectangle box, Vector2 mouse, bool click)
		{
			Text(spriteBatch, "Hex", new Vector2(box.X - 30, box.Y + 1), Color.LightGray, 0.7f);
			if (click && !(field.Active && fieldParam == param && fieldChannel < 0) && box.Contains(mouse.ToPoint()))
				BeginField(param, -1, box, hexColor.Format(param.Value));
			if (field.Active && fieldParam == param && fieldChannel < 0) {
				fieldRect = box;
				return;
			}
			Fill(spriteBatch, box, new Color(12, 14, 22));
			Text(spriteBatch, hexColor.Format(param.Value), new Vector2(box.X + 6, box.Y + 1), Color.White, 0.7f);
		}

		// The open field is drawn after everything else, so a neighbouring slider never covers its edge.
		private void DrawField(SpriteBatch spriteBatch)
		{
			Fill(spriteBatch, new Rectangle(fieldRect.X - 1, fieldRect.Y - 1, fieldRect.Width + 2, fieldRect.Height + 2), new Color(110, 150, 230));
			Fill(spriteBatch, fieldRect, new Color(12, 14, 22));
			field.Draw(spriteBatch, fieldRect, "", Color.White, Color.Gray, 0.7f, 1);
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
			return UiDraw.Button(spriteBatch, rect, label, mouse, click);
		}

		private void Fill(SpriteBatch spriteBatch, Rectangle rect, Color color)
		{
			UiDraw.Fill(spriteBatch, rect, color);
		}

		private void Text(SpriteBatch spriteBatch, string text, Vector2 position, Color color, float scale)
		{
			UiDraw.Text(spriteBatch, text, position, color, scale);
		}

		private float TextWidth(string text, float scale)
		{
			return UiDraw.TextWidth(text, scale);
		}

		// Keeps text on one line and inside maxWidth: characters the font may not have become '?', long text is cut and ends in "...".
		private string Fit(string text, float scale, int maxWidth)
		{
			return UiDraw.Fit(text, scale, maxWidth);
		}
	}
}