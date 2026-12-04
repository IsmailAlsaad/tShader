using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Editor
{
	public enum ColorPickResult
	{
		None,
		// a slider moved or a valid hex was typed: write the color and refresh the preview
		Live,
		// Enter, or a click outside the popup
		Accept,
		// Escape
		Cancel
	}

	// P4b4b: the popup that edits the Color node's value (R, G, B, A, each 0 to 1). Four sliders and a hex field (RRGGBB or RRGGBBAA), a swatch on top.
	// It owns no graph state: it keeps its own copy of the four numbers and tells EditorPanel what happened (ColorPickResult); the panel writes the node,
	// refreshes the preview while it is live, and calls MarkChanged once when the popup is accepted, so one finished edit is one undo step.
	// The hex field is always active while the popup is open (UiTextInput), which also gives Enter and Escape and switches the editor hotkeys off.
	// Values are rounded to 2 decimals (sliders and hex alike), so the graph JSON stays short and equal colors compare equal.
	public class EditorColorPicker
	{
		private readonly EditorControls controls;
		private readonly UiTextInput hex = new UiTextInput();
		private readonly string[] channelNames = { "R", "G", "B", "A" };
		private readonly Color[] channelColors = { new Color(220, 70, 70), new Color(70, 200, 90), new Color(80, 130, 230), new Color(190, 190, 190) };
		private readonly float[] channels = new float[4];
		private readonly float[] original = new float[4];
		private Vector2 anchor;
		private Rectangle rect;
		private Rectangle bounds;
		private int dragChannel = -1;
		// the hex text was typed by the user (so Enter must check it) and not written by a slider
		private bool typed;
		private string problem;

		public bool Active { get; private set; }
		public GraphNode Node { get; private set; }
		public string Key { get; private set; }
		// the user moved a slider or typed a valid hex since the popup opened
		public bool Changed { get; private set; }
		// a slider drag is running (the editor keeps the mouse for it even over the preview panel)
		public bool Dragging => dragChannel >= 0;

		public EditorColorPicker(EditorControls controls)
		{
			this.controls = controls;
			hex.MaxLength = 9;
		}

		// anchorPoint is the popup's top-left corner in UI space; canvasBounds keeps it inside the editor's canvas.
		public void Open(GraphNode node, string key, List<float> numbers, Vector2 anchorPoint, Rectangle canvasBounds)
		{
			Node = node;
			Key = key;
			Active = true;
			anchor = anchorPoint;
			bounds = canvasBounds;
			for (int i = 0; i < 4; i++) {
				original[i] = i < numbers.Count ? numbers[i] : 1f;
				channels[i] = MathHelper.Clamp(original[i], 0f, 1f);
			}
			dragChannel = -1;
			typed = false;
			problem = null;
			Changed = false;
			hex.Begin(HexText());
			Layout();
		}

		public void Close()
		{
			hex.End();
			Active = false;
			Node = null;
			Key = null;
			dragChannel = -1;
		}

		public bool Covers(Vector2 point)
		{
			return Active && rect.Contains(point.ToPoint());
		}

		// the color as it is now / as it was when the popup opened
		public List<float> Numbers()
		{
			return new List<float>(channels);
		}

		public List<float> Original()
		{
			return new List<float>(original);
		}

		// Once per frame while Active (from the editor's draw callback: the hex field needs it). click and rightClick are this frame's presses.
		public ColorPickResult Update(Vector2 mouse, bool left, bool click, bool rightClick, Rectangle canvasBounds)
		{
			if (!Active)
				return ColorPickResult.None;
			bounds = canvasBounds;
			Layout();
			ColorPickResult result = ColorPickResult.None;
			TextInputResult typedResult = hex.Update();
			if (typedResult == TextInputResult.Cancelled)
				return ColorPickResult.Cancel;
			if (typedResult == TextInputResult.Accepted) {
				if (typed && !ApplyHex(hex.Text)) {
					problem = "Hex needs 6 or 8 digits: RRGGBB or RRGGBBAA.";
					return ColorPickResult.None;
				}
				return ColorPickResult.Accept;
			}
			if (typedResult == TextInputResult.Changed) {
				typed = true;
				problem = null;
				if (ApplyHex(hex.Text))
					result = ColorPickResult.Live;
			}
			bool inside = rect.Contains(mouse.ToPoint());
			if ((click || rightClick) && !inside)
				return ColorPickResult.Accept;
			if (click) {
				for (int i = 0; i < 4; i++) {
					if (TrackHit(i).Contains(mouse.ToPoint()))
						dragChannel = i;
				}
			}
			if (dragChannel >= 0) {
				if (!left)
					dragChannel = -1;
				else {
					Rectangle track = Track(dragChannel);
					float value = (float)Math.Round(MathHelper.Clamp((mouse.X - track.X) / (float)track.Width, 0f, 1f), 2);
					if (value != channels[dragChannel]) {
						channels[dragChannel] = value;
						Changed = true;
						typed = false;
						problem = null;
						hex.Begin(HexText());
						result = ColorPickResult.Live;
					}
				}
			}
			return result;
		}

		public void Draw(SpriteBatch spriteBatch, Vector2 mouse)
		{
			if (!Active)
				return;
			UiDraw.Fill(spriteBatch, new Rectangle(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), controls.PanelBorder);
			UiDraw.Fill(spriteBatch, rect, controls.MenuColor);
			UiDraw.Text(spriteBatch, "Color", new Vector2(rect.X + 8, rect.Y + 5), Color.White, 0.75f);
			// swatch: the left half is the opaque color, the right half is the color with its alpha over a dark backdrop
			Rectangle swatch = new Rectangle(rect.X + 8, rect.Y + 24, rect.Width - 16, 22);
			Color rgb = new Color(channels[0], channels[1], channels[2]);
			Rectangle solid = new Rectangle(swatch.X, swatch.Y, swatch.Width / 2, swatch.Height);
			Rectangle blended = new Rectangle(solid.Right, swatch.Y, swatch.Width - solid.Width, swatch.Height);
			UiDraw.Fill(spriteBatch, solid, rgb);
			UiDraw.Fill(spriteBatch, blended, new Color(40, 40, 48));
			UiDraw.Fill(spriteBatch, blended, rgb * channels[3]);
			for (int i = 0; i < 4; i++) {
				Rectangle track = Track(i);
				UiDraw.Text(spriteBatch, channelNames[i], new Vector2(rect.X + 8, RowTop(i) + 2), channelColors[i], 0.75f);
				UiDraw.Fill(spriteBatch, track, controls.FieldColor);
				int filled = (int)(track.Width * channels[i]);
				UiDraw.Fill(spriteBatch, new Rectangle(track.X, track.Y, filled, track.Height), channelColors[i]);
				bool hot = i == dragChannel || TrackHit(i).Contains(mouse.ToPoint());
				UiDraw.Fill(spriteBatch, new Rectangle(track.X + filled - 2, track.Y - 4, 4, track.Height + 8), hot ? Color.White : new Color(200, 205, 220));
				UiDraw.Text(spriteBatch, channels[i].ToString("0.00", CultureInfo.InvariantCulture), new Vector2(track.Right + 8, RowTop(i) + 2), controls.ValueText, 0.7f);
			}
			int hexTop = HexTop();
			Rectangle field = new Rectangle(rect.X + 36, hexTop, rect.Width - 44, 18);
			UiDraw.Text(spriteBatch, "Hex", new Vector2(rect.X + 8, hexTop + 1), Color.White, 0.75f);
			UiDraw.Fill(spriteBatch, field, controls.FieldColor);
			hex.Draw(spriteBatch, field, "RRGGBBAA", Color.White, controls.ValueText, 0.7f, 2);
			string note = problem ?? "Enter accepts, Esc cancels";
			UiDraw.Text(spriteBatch, UiDraw.Fit(note, 0.6f, rect.Width - 16), new Vector2(rect.X + 8, hexTop + 22), problem == null ? controls.MenuDim : controls.ErrorText, 0.6f);
		}

		// ---- layout (UI space) ----

		private int Height()
		{
			return 98 + 4 * controls.ColorPickerRowHeight;
		}

		private void Layout()
		{
			int width = controls.ColorPickerWidth;
			int height = Height();
			int x = Math.Max(bounds.X + 2, Math.Min((int)anchor.X, bounds.Right - width - 2));
			int y = Math.Max(bounds.Y + 2, Math.Min((int)anchor.Y, bounds.Bottom - height - 2));
			rect = new Rectangle(x, y, width, height);
		}

		private int RowTop(int channel)
		{
			return rect.Y + 52 + channel * controls.ColorPickerRowHeight;
		}

		private int HexTop()
		{
			return rect.Y + 52 + 4 * controls.ColorPickerRowHeight + 4;
		}

		// the visible bar of a slider
		private Rectangle Track(int channel)
		{
			return new Rectangle(rect.X + 26, RowTop(channel) + 7, rect.Width - 26 - 54, 6);
		}

		// the click area of a slider: the whole row, a little wider than the bar
		private Rectangle TrackHit(int channel)
		{
			Rectangle track = Track(channel);
			return new Rectangle(track.X - 4, RowTop(channel), track.Width + 8, controls.ColorPickerRowHeight);
		}

		// ---- hex ----

		private string HexText()
		{
			string text = "";
			for (int i = 0; i < 4; i++)
				text += ((int)Math.Round(channels[i] * 255f)).ToString("X2", CultureInfo.InvariantCulture);
			return text;
		}

		// RRGGBB (alpha stays) or RRGGBBAA, with an optional leading #. Returns false and changes nothing for anything else.
		private bool ApplyHex(string text)
		{
			string digits = text.Trim();
			if (digits.StartsWith("#"))
				digits = digits.Substring(1);
			if (digits.Length != 6 && digits.Length != 8)
				return false;
			foreach (char digit in digits) {
				if (!Uri.IsHexDigit(digit))
					return false;
			}
			float[] parsed = new float[4];
			parsed[3] = channels[3];
			for (int i = 0; i * 2 < digits.Length; i++) {
				int part = int.Parse(digits.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				parsed[i] = (float)Math.Round(part / 255f, 2);
			}
			for (int i = 0; i < 4; i++)
				channels[i] = parsed[i];
			Changed = true;
			return true;
		}
	}
}