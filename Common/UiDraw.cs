using System;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace tShader.Common
{
	// P4a1: the small MagicPixel / vanilla-font helpers PreviewPanel had as private methods, extracted because the editor panel needs them too.
	// PreviewPanel keeps its private names and forwards to these. No art: everything is MagicPixel rectangles and the MouseText font.
	public static class UiDraw
	{
		public static void Fill(SpriteBatch spriteBatch, Rectangle rect, Color color)
		{
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, rect, color);
		}

		// Same as Fill with float position and size, for drawing inside a zoomed matrix without rounding to whole pixels.
		public static void FillF(SpriteBatch spriteBatch, Vector2 position, Vector2 size, Color color)
		{
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, position, new Rectangle(0, 0, 1, 1), color, 0f, Vector2.Zero, size, SpriteEffects.None, 0f);
		}

		// A straight line of the given thickness, centered on the line between a and b.
		public static void Line(SpriteBatch spriteBatch, Vector2 a, Vector2 b, float thickness, Color color)
		{
			Vector2 delta = b - a;
			float length = delta.Length();
			if (length < 0.01f)
				return;
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, a, new Rectangle(0, 0, 1, 1), color, (float)Math.Atan2(delta.Y, delta.X), new Vector2(0f, 0.5f), new Vector2(length, thickness), SpriteEffects.None, 0f);
		}

		public static void Text(SpriteBatch spriteBatch, string text, Vector2 position, Color color, float scale)
		{
			Utils.DrawBorderString(spriteBatch, text, position, color, scale);
		}

		public static float TextWidth(string text, float scale)
		{
			return FontAssets.MouseText.Value.MeasureString(text).X * scale;
		}

		// Keeps text on one line and inside maxWidth: characters the font may not have become '?', long text is cut and ends in "...".
		public static string Fit(string text, float scale, int maxWidth)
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

		// P6d2: breaks text into lines that each fit maxWidth (words stay whole; characters the font may not have become '?').
		public static System.Collections.Generic.List<string> Wrap(string text, float scale, int maxWidth)
		{
			System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
			StringBuilder clean = new StringBuilder();
			foreach (char c in text ?? "")
				clean.Append(c >= ' ' && c <= '~' ? c : '?');
			string line = "";
			foreach (string word in clean.ToString().Split(' ')) {
				if (word.Length == 0)
					continue;
				string next = line.Length == 0 ? word : line + " " + word;
				if (line.Length > 0 && TextWidth(next, scale) > maxWidth) {
					lines.Add(line);
					line = word;
				}
				else
					line = next;
			}
			if (line.Length > 0)
				lines.Add(line);
			return lines;
		}

		// A flat button. Returns true on the frame it is clicked (hover and click).
		public static bool Button(SpriteBatch spriteBatch, Rectangle rect, string label, Vector2 mouse, bool click, Color? normal = null)
		{
			bool hover = rect.Contains(mouse.ToPoint());
			Fill(spriteBatch, rect, hover ? (normal.HasValue ? Color.Lerp(normal.Value, Color.White, 0.25f) : new Color(70, 90, 140)) : (normal ?? new Color(48, 60, 96)));
			string shown = Fit(label, 0.8f, rect.Width - 8);
			Text(spriteBatch, shown, new Vector2(rect.X + (rect.Width - TextWidth(shown, 0.8f)) / 2f, rect.Y + 3f), Color.White, 0.8f);
			if (hover && click)
				Terraria.ModLoader.ModContent.GetInstance<UiSound>()?.Play(UiSoundKind.Click);
			return hover && click;
		}
	}
}