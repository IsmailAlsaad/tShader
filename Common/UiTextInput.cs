using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;

namespace tShader.Common
{
	public enum TextInputResult
	{
		None,
		Changed,
		Accepted,
		Cancelled
	}

	// P4b2b: one single-line text field, built on the same calls tModLoader's own text boxes use (UIFocusInputTextField):
	// PlayerInput.WritingText makes the game ignore its key bindings, Main.GetInputText collects the typed characters
	// (paste and backspace included), and Enter / Escape are read from Main.inputTextEnter / Main.inputTextEscape.
	// Update must run once per frame while Active, from a draw callback (the editor's interface layer is one), because WritingText only counts for the frame it is set in.
	// The owner decides what Accepted and Cancelled mean; the field never closes itself.
	public class UiTextInput
	{
		private int blink;

		public bool Active { get; private set; }
		public string Text { get; private set; } = "";
		public int MaxLength { get; set; } = 32;

		// Starts editing with the given text. Main.clrInput drops keys pressed before the field existed.
		public void Begin(string text)
		{
			Active = true;
			Text = text ?? "";
			if (Text.Length > MaxLength)
				Text = Text.Substring(0, MaxLength);
			blink = 0;
			Main.clrInput();
		}

		public void End()
		{
			Active = false;
		}

		public TextInputResult Update()
		{
			if (!Active)
				return TextInputResult.None;
			PlayerInput.WritingText = true;
			Main.instance.HandleIME();
			string next = Main.GetInputText(Text) ?? Text;
			if (next.Length > MaxLength)
				next = next.Substring(0, MaxLength);
			bool changed = next != Text;
			Text = next;
			if (Main.inputTextEscape) {
				Main.inputTextEscape = false;
				return TextInputResult.Cancelled;
			}
			if (Main.inputTextEnter) {
				Main.inputTextEnter = false;
				return TextInputResult.Accepted;
			}
			return changed ? TextInputResult.Changed : TextInputResult.None;
		}

		// The box: text (its end when it is too long for the box), a blinking caret, or the hint when the text is empty.
		public void Draw(SpriteBatch spriteBatch, Rectangle field, string hint, Color textColor, Color hintColor, float scale = 0.85f, int top = 4)
		{
			int room = field.Width - 12;
			blink++;
			string visible = Clean(Text);
			while (visible.Length > 1 && UiDraw.TextWidth(visible, scale) > room)
				visible = visible.Substring(1);
			if (Text.Length == 0) {
				if (!string.IsNullOrEmpty(hint))
					UiDraw.Text(spriteBatch, UiDraw.Fit(hint, scale, room), new Vector2(field.X + 6, field.Y + top), hintColor, scale);
			}
			else
				UiDraw.Text(spriteBatch, visible, new Vector2(field.X + 6, field.Y + top), textColor, scale);
			if (Active && blink / 20 % 2 == 0) {
				int caretX = field.X + 6 + (Text.Length == 0 ? 0 : (int)UiDraw.TextWidth(visible, scale)) + 1;
				UiDraw.Fill(spriteBatch, new Rectangle(caretX, field.Y + top, 1, field.Height - top * 2), textColor);
			}
		}

		// Same characters rule as UiDraw.Fit: anything the font may not have is drawn as '?'.
		private string Clean(string text)
		{
			char[] chars = text.ToCharArray();
			for (int i = 0; i < chars.Length; i++) {
				if (chars[i] < ' ' || chars[i] > '~')
					chars[i] = '?';
			}
			return new string(chars);
		}
	}
}