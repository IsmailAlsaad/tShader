using System;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Editor
{
	public enum PropsResult
	{
		None,
		// the slider moved or a valid range was typed: write it and refresh the preview
		Live,
		// Enter, or a click outside the popup
		Accept,
		// Escape
		Cancel
	}

	// P6e: the popup behind "Properties" in a Float node's menu: a slider for the node's value over a range, and two boxes (Min, Max) that set that range.
	// P6m: a Vector2 node uses the same popup with two sliders, X and Y, that share the one range (Count is 1 or 2).
	// Like EditorColorPicker it owns no graph state: it keeps its own copy of the value and the range and tells EditorPanel what happened (PropsResult);
	// the panel writes the node (value, and min / max once the user typed a range), refreshes the preview while it is live and calls MarkChanged once when
	// the popup is accepted, so one finished edit is one undo step. The range is editor and preview data only: the generated HLSL and GraphSignature ignore it.
	// One of the two boxes is always active (UiTextInput), which gives Enter and Escape and switches the editor hotkeys off; a click on a box switches to it.
	// Numbers use the dot as decimal point and are rounded to 3 decimals. A range needs Max above Min; while the boxes hold something else the last valid
	// range stays in use, Enter is refused with a message, and a click outside the popup keeps the last valid range.
	public class EditorFloatProps
	{
		private readonly EditorControls controls;
		private readonly UiTextInput minField = new UiTextInput();
		private readonly UiTextInput maxField = new UiTextInput();
		private readonly Color sliderColor = new Color(80, 130, 230);
		private Vector2 anchor;
		private Rectangle rect;
		private Rectangle bounds;
		private string title = "";
		private bool dragging;
		// which slider the drag moves
		private int dragIndex;
		// 1: the Min box has the keyboard, 2: the Max box
		private int focus = 1;
		private string problem;
		private float min;
		private float max;

		public bool Active { get; private set; }
		public GraphNode Node { get; private set; }
		// P6m: one slider per component: 1 for a Float, 2 (X and Y) for a Vector2. They all run over the one range below.
		public int Count { get; private set; } = 1;
		// the values now / as they were when the popup opened
		public float[] Values { get; private set; } = new float[1];
		public float[] OriginalValues { get; private set; } = new float[1];
		public bool ValuesChanged => !Values.SequenceEqual(OriginalValues);
		// the node had its own range when the popup opened, and which one
		public bool OriginalHadRange { get; private set; }
		public float OriginalMin { get; private set; }
		public float OriginalMax { get; private set; }
		// the range the slider runs over now (the last valid one typed)
		public float Min => min;
		public float Max => max;
		// the user typed a range: it is stored on the node
		public bool RangeEdited { get; private set; }
		// the user moved the slider or typed a range since the popup opened
		public bool Changed { get; private set; }
		// a slider drag is running (the editor keeps the mouse for it even over the preview panel)
		public bool Dragging => dragging;

		public EditorFloatProps(EditorControls controls)
		{
			this.controls = controls;
			minField.MaxLength = 10;
			maxField.MaxLength = 10;
		}

		// anchorPoint is the popup's top-left corner in UI space; canvasBounds keeps it inside the editor's canvas. low and high are the range the slider
		// starts with: the node's own (hadRange) or the automatic one.
		public void Open(GraphNode node, string name, float[] startValues, bool hadRange, float low, float high, Vector2 anchorPoint, Rectangle canvasBounds)
		{
			Node = node;
			Active = true;
			anchor = anchorPoint;
			bounds = canvasBounds;
			title = "Properties: " + name;
			Count = startValues.Length;
			Values = (float[])startValues.Clone();
			OriginalValues = (float[])startValues.Clone();
			OriginalHadRange = hadRange;
			OriginalMin = low;
			OriginalMax = high;
			min = low;
			max = high;
			RangeEdited = false;
			Changed = false;
			dragging = false;
			problem = null;
			focus = 1;
			maxField.Begin(Format(high));
			maxField.End();
			minField.Begin(Format(low));
			Layout();
		}

		public void Close()
		{
			minField.End();
			maxField.End();
			Active = false;
			Node = null;
			dragging = false;
		}

		public bool Covers(Vector2 point)
		{
			return Active && rect.Contains(point.ToPoint());
		}

		// Once per frame while Active (from the editor's draw callback: the boxes need it). click and rightClick are this frame's presses.
		public PropsResult Update(Vector2 mouse, bool left, bool click, bool rightClick, Rectangle canvasBounds)
		{
			if (!Active)
				return PropsResult.None;
			bounds = canvasBounds;
			Layout();
			PropsResult result = PropsResult.None;
			UiTextInput focused = focus == 1 ? minField : maxField;
			TextInputResult typed = focused.Update();
			if (typed == TextInputResult.Cancelled)
				return PropsResult.Cancel;
			if (typed == TextInputResult.Accepted) {
				if (!TryRange(out float lo, out float hi, out string why)) {
					problem = why;
					return PropsResult.None;
				}
				UseRange(lo, hi);
				return PropsResult.Accept;
			}
			if (typed == TextInputResult.Changed) {
				if (TryRange(out float low, out float high, out string reason)) {
					problem = null;
					if (UseRange(low, high))
						result = PropsResult.Live;
				}
				else
					problem = reason;
			}
			bool inside = rect.Contains(mouse.ToPoint());
			if ((click || rightClick) && !inside)
				return PropsResult.Accept;
			if (click) {
				if (MinBox().Contains(mouse.ToPoint())) {
					if (focus != 1)
						SwitchFocus(1);
				}
				else if (MaxBox().Contains(mouse.ToPoint())) {
					if (focus != 2)
						SwitchFocus(2);
				}
				else {
					for (int i = 0; i < Count; i++) {
						if (TrackHit(i).Contains(mouse.ToPoint())) {
							dragging = true;
							dragIndex = i;
						}
					}
				}
			}
			if (dragging) {
				if (!left)
					dragging = false;
				else {
					Rectangle track = Track(dragIndex);
					float t = MathHelper.Clamp((mouse.X - track.X) / (float)track.Width, 0f, 1f);
					float value = (float)Math.Round(min + t * (max - min), 3);
					if (value != Values[dragIndex]) {
						Values[dragIndex] = value;
						Changed = true;
						result = PropsResult.Live;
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
			UiDraw.Text(spriteBatch, UiDraw.Fit(title, 0.75f, rect.Width - 16), new Vector2(rect.X + 8, rect.Y + 5), Color.White, 0.75f);
			for (int i = 0; i < Count; i++) {
				Rectangle track = Track(i);
				UiDraw.Text(spriteBatch, Count == 1 ? "Value" : (i == 0 ? "X" : "Y"), new Vector2(rect.X + 8, ValueTop(i) + 2), Color.White, 0.75f);
				UiDraw.Fill(spriteBatch, track, controls.FieldColor);
				float t = MathHelper.Clamp((Values[i] - min) / (max - min), 0f, 1f);
				int filled = (int)(track.Width * t);
				UiDraw.Fill(spriteBatch, new Rectangle(track.X, track.Y, filled, track.Height), sliderColor);
				bool hot = (dragging && dragIndex == i) || TrackHit(i).Contains(mouse.ToPoint());
				UiDraw.Fill(spriteBatch, new Rectangle(track.X + filled - 2, track.Y - 4, 4, track.Height + 8), hot ? Color.White : new Color(200, 205, 220));
				UiDraw.Text(spriteBatch, UiDraw.Fit(Format(Values[i]), 0.7f, rect.Right - track.Right - 12), new Vector2(track.Right + 8, ValueTop(i) + 2), controls.ValueText, 0.7f);
			}
			Rectangle minBox = MinBox();
			Rectangle maxBox = MaxBox();
			UiDraw.Text(spriteBatch, "Min", new Vector2(rect.X + 8, FieldsTop() + 1), Color.White, 0.75f);
			UiDraw.Fill(spriteBatch, minBox, focus == 1 ? controls.MenuHover : controls.FieldColor);
			minField.Draw(spriteBatch, minBox, "min", Color.White, controls.ValueText, 0.7f, 2);
			UiDraw.Text(spriteBatch, "Max", new Vector2(maxBox.X - 28, FieldsTop() + 1), Color.White, 0.75f);
			UiDraw.Fill(spriteBatch, maxBox, focus == 2 ? controls.MenuHover : controls.FieldColor);
			maxField.Draw(spriteBatch, maxBox, "max", Color.White, controls.ValueText, 0.7f, 2);
			string note = problem ?? "Click a box to type, Enter accepts, Esc cancels";
			UiDraw.Text(spriteBatch, UiDraw.Fit(note, 0.6f, rect.Width - 16), new Vector2(rect.X + 8, FieldsTop() + 26), problem == null ? controls.MenuDim : controls.ErrorText, 0.6f);
		}

		// ---- layout (UI space) ----

		private void Layout()
		{
			int width = controls.PropsWidth;
			int height = controls.PropsHeight + (Count - 1) * controls.PropsRowPitch;
			int x = Math.Max(bounds.X + 2, Math.Min((int)anchor.X, bounds.Right - width - 2));
			int y = Math.Max(bounds.Y + 2, Math.Min((int)anchor.Y, bounds.Bottom - height - 2));
			rect = new Rectangle(x, y, width, height);
		}

		// top of slider row i
		private int ValueTop(int i)
		{
			return rect.Y + 26 + i * controls.PropsRowPitch;
		}

		// the Min / Max row sits under the last slider
		private int FieldsTop()
		{
			return rect.Y + 26 + Count * controls.PropsRowPitch;
		}

		// the visible bar of slider i
		private Rectangle Track(int i)
		{
			return new Rectangle(rect.X + 44, ValueTop(i) + 7, rect.Width - 44 - 54, 6);
		}

		// the click area of slider i: the whole row, a little wider than the bar
		private Rectangle TrackHit(int i)
		{
			Rectangle track = Track(i);
			return new Rectangle(track.X - 4, ValueTop(i), track.Width + 8, controls.ColorPickerRowHeight);
		}

		private Rectangle MinBox()
		{
			return new Rectangle(rect.X + 34, FieldsTop(), 72, 18);
		}

		private Rectangle MaxBox()
		{
			return new Rectangle(rect.X + 142, FieldsTop(), rect.Width - 142 - 8, 18);
		}

		// ---- range ----

		private void SwitchFocus(int to)
		{
			UiTextInput from = focus == 1 ? minField : maxField;
			UiTextInput target = to == 1 ? minField : maxField;
			from.End();
			target.Begin(target.Text);
			focus = to;
		}

		// Both boxes read as a valid range: numbers with the dot as decimal point, at most PropsLimit in size, Max above Min.
		private bool TryRange(out float low, out float high, out string why)
		{
			why = null;
			high = 0f;
			if (!Parse(minField.Text, out low) || !Parse(maxField.Text, out high)) {
				why = "Min and Max must be numbers (up to " + controls.PropsLimit.ToString("0", CultureInfo.InvariantCulture) + ").";
				return false;
			}
			if (high <= low) {
				why = "Max must be above Min.";
				return false;
			}
			return true;
		}

		private bool Parse(string text, out float number)
		{
			if (!float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
				return false;
			if (float.IsNaN(number) || float.IsInfinity(number) || Math.Abs(number) > controls.PropsLimit)
				return false;
			number = (float)Math.Round(number, 3);
			return true;
		}

		// Takes a valid range as the one in use. False when it is the one already in use (nothing to write).
		private bool UseRange(float low, float high)
		{
			if (low == min && high == max)
				return false;
			min = low;
			max = high;
			RangeEdited = true;
			Changed = true;
			return true;
		}

		private string Format(float number)
		{
			return number.ToString("0.###", CultureInfo.InvariantCulture);
		}
	}
}