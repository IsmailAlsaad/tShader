using System;
using System.Globalization;

namespace tShader.Common
{
	// P6d: the hex text of a color, shared by the editor's color picker and the preview panel's Hex box (extracted from EditorColorPicker).
	// Four channels, each 0 to 1, written as RRGGBBAA. Values are rounded to 2 decimals when read, like the sliders, so the graph JSON stays short.
	public class HexColor
	{
		// "RRGGBBAA" for the four channels (each clamped to 0 to 1 first).
		public string Format(float[] rgba)
		{
			string text = "";
			for (int i = 0; i < 4; i++)
				text += ((int)Math.Round(Math.Min(1f, Math.Max(0f, rgba[i])) * 255f)).ToString("X2", CultureInfo.InvariantCulture);
			return text;
		}

		// RRGGBB (alpha stays as given) or RRGGBBAA, with an optional leading #. Returns false for anything else.
		public bool TryParse(string text, float alpha, out float[] rgba)
		{
			rgba = null;
			string digits = (text ?? "").Trim();
			if (digits.StartsWith("#"))
				digits = digits.Substring(1);
			if (digits.Length != 6 && digits.Length != 8)
				return false;
			foreach (char digit in digits) {
				if (!Uri.IsHexDigit(digit))
					return false;
			}
			float[] parsed = new float[4];
			parsed[3] = alpha;
			for (int i = 0; i * 2 < digits.Length; i++) {
				int part = int.Parse(digits.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				parsed[i] = (float)Math.Round(part / 255f, 2);
			}
			rgba = parsed;
			return true;
		}
	}
}