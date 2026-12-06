using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Graph;

namespace tShader.Editor
{
	public enum ValueEditKind
	{
		None,
		// a property node's name, typed in a field (same rules as the right-click Rename)
		Text,
		// one number typed in a field (the Float node's value)
		Number,
		// a 0 / 1 value flipped by a click (exposed)
		Toggle,
		// a small whole number that steps up on each click and wraps (the Texture Sample slot)
		Step,
		// four numbers (the Color node's value), edited in the color picker popup (EditorColorPicker)
		Color,
		// P4b4c: the Texture Sample node's texture file, picked with the file dialog (Load... button) or cleared (x button)
		File,
		// P6j: the numbers typed into the box next to an input that has no wire (key in.<Port>); the box is not a row of the node
		InputDefault,
		// P6f: the two numbers of the Vector2 node's value, typed in one field as X, Y (comma or space between, the same rule as the input boxes)
		Vector
	}

	// P4b4a: editing the values shown inside a node. Pure editing logic and the one text field; EditorPanel decides when a click reaches it.
	// Nothing is written while typing: Finish writes the value once (Enter, or a click elsewhere) and the panel then calls MarkChanged once,
	// so one finished edit is one undo step. The Color node's value (four numbers) is edited in EditorColorPicker (P4b4b); this class only reports its kind.
	public class EditorValueEdit
	{
		private readonly EditorControls controls;
		private readonly EditorLayout layout;
		private readonly NodeValueReader reader = new NodeValueReader();
		private readonly UiTextInput input = new UiTextInput();
		private readonly PortDefaults portDefaults = new PortDefaults();
		// P6j: the text the open input box started with, so accepting it unchanged writes nothing
		private string beginText = "";

		public bool Active => input.Active;
		public GraphNode Node { get; private set; }
		public string Key { get; private set; }
		public ValueEditKind Kind { get; private set; }
		// what the last finished edit did, for the status line
		public string Summary { get; private set; } = "";

		public EditorValueEdit(EditorControls controls, EditorLayout layout)
		{
			this.controls = controls;
			this.layout = layout;
			input.MaxLength = controls.NameMaxLength;
		}

		public ValueEditKind KindOf(NodeDef def, ValueDef value, bool propertyName)
		{
			if (value.IsText) {
				if (value.Key == "file" && def != null && def.Type == "TextureSample")
					return ValueEditKind.File;
				return propertyName && value.Key == "name" ? ValueEditKind.Text : ValueEditKind.None;
			}
			if (value.NumberDefaults != null && value.NumberDefaults.Count == 4 && value.Key == "value")
				return ValueEditKind.Color;
			if (value.NumberDefaults != null && value.NumberDefaults.Count == 2 && value.Key == "value")
				return ValueEditKind.Vector;
			if (value.NumberDefaults == null || value.NumberDefaults.Count != 1)
				return ValueEditKind.None;
			if (value.Key == "exposed")
				return ValueEditKind.Toggle;
			if (value.Key == "slot")
				return ValueEditKind.Step;
			return ValueEditKind.Number;
		}

		// The row's field in canvas units (the click area, and where the text field is drawn).
		public Rectangle Field(GraphNode node, NodeDef def, int index)
		{
			return new Rectangle((int)(node.X + 6f), (int)layout.ValueTop(node, def, index), (int)(controls.NodeWidth - 12f), (int)controls.ValueRowHeight);
		}

		// P4b4c: the file row of a Texture Sample node ends in a Load... button and an x button (clear). Both are click areas in canvas units.
		public Rectangle LoadButton(GraphNode node, NodeDef def, int index)
		{
			Rectangle field = Field(node, def, index);
			int width = (int)controls.LoadButtonWidth;
			return new Rectangle(field.Right - (int)controls.ClearButtonWidth - width, field.Y, width, field.Height);
		}

		public Rectangle ClearButton(GraphNode node, NodeDef def, int index)
		{
			Rectangle field = Field(node, def, index);
			int width = (int)controls.ClearButtonWidth;
			return new Rectangle(field.Right - width, field.Y, width, field.Height);
		}

		// The open field's rectangle; empty when nothing is open or the node is unknown.
		public Rectangle ActiveField(NodeTable table)
		{
			NodeDef def = Node == null ? null : table.Get(Node.Type);
			if (Kind == ValueEditKind.InputDefault) {
				int portIndex = def == null ? -1 : def.Inputs.FindIndex(p => portDefaults.KeyOf(p) == Key);
				return portIndex < 0 ? Rectangle.Empty : InputBox(Node, def, portIndex, input.Text);
			}
			int index = def == null ? -1 : def.Values.FindIndex(v => v.Key == Key);
			return index < 0 ? Rectangle.Empty : Field(Node, def, index);
		}

		// The value row under a canvas point, or -1.
		public int RowAt(GraphNode node, NodeDef def, Vector2 world)
		{
			if (world.X < node.X || world.X > node.X + controls.NodeWidth)
				return -1;
			for (int i = 0; i < def.ShownValues; i++) {
				float top = layout.ValueTop(node, def, i);
				if (world.Y >= top && world.Y < top + controls.ValueRowHeight)
					return i;
			}
			return -1;
		}

		public string Display(GraphNode node, NodeDef def, ValueDef value, ValueEditKind kind)
		{
			if (value.IsText)
				return reader.Text(node, def, value.Key);
			List<float> numbers = reader.Numbers(node, def, value.Key);
			if (kind == ValueEditKind.Toggle)
				return numbers.Count > 0 && numbers[0] >= 0.5f ? "on" : "off";
			return string.Join(", ", numbers.Select(Format));
		}

		// Opens the text field on a Text or Number value, filled with the current value.
		public void Begin(GraphNode node, NodeDef def, ValueDef value, ValueEditKind kind)
		{
			Node = node;
			Key = value.Key;
			Kind = kind;
			string start;
			if (kind == ValueEditKind.Text)
				start = reader.Text(node, def, value.Key);
			else {
				List<float> numbers = reader.Numbers(node, def, value.Key);
				if (kind == ValueEditKind.Vector)
					start = string.Join(", ", numbers.Select(n => n.ToString("0.######", CultureInfo.InvariantCulture)));
				else
					start = numbers.Count > 0 ? Format(numbers[0]) : "0";
			}
			input.Begin(start);
		}

		// Flips a Toggle or steps a Step value right away. The caller calls MarkChanged.
		public void Cycle(GraphNode node, NodeDef def, ValueDef value, ValueEditKind kind)
		{
			List<float> current = reader.Numbers(node, def, value.Key);
			float old = current.Count > 0 ? current[0] : 0f;
			float next;
			if (kind == ValueEditKind.Toggle)
				next = old >= 0.5f ? 0f : 1f;
			else {
				int step = (int)Math.Round(old) + 1;
				next = step > (int)value.Max || step < (int)value.Min ? (int)value.Min : step;
			}
			reader.SetNumbers(node, value.Key, new List<float> { next });
			Summary = node.Id + ": " + value.Key + " = " + (kind == ValueEditKind.Toggle ? (next >= 0.5f ? "on" : "off") : Format(next)) + ".";
		}

		public void Cancel()
		{
			input.End();
			Node = null;
			Key = null;
		}

		// Once per frame while a field is open (from the editor's draw callback, see UiTextInput).
		public TextInputResult Update()
		{
			return input.Update();
		}

		public void DrawField(SpriteBatch spriteBatch, Rectangle field, float scale)
		{
			input.Draw(spriteBatch, field, "", Color.White, controls.ValueText, scale, 2);
		}

		// Writes the typed value to the node. Returns null when it was accepted (changed says whether the node differs now), or why it was refused
		// (nothing is written then). It does not close the field and does not call MarkChanged; the panel does both.
		public string Finish(GraphModel graph, NodeTable table, GraphEditing editing, out bool changed)
		{
			changed = false;
			Summary = "";
			if (!Active || Node == null)
				return null;
			NodeDef def = table.Get(Node.Type);
			if (def == null)
				return "Unknown node type.";
			if (Kind == ValueEditKind.Text) {
				string before = reader.Text(Node, def, Key);
				string problem = editing.Rename(graph, table, Node, input.Text);
				if (problem != null)
					return problem;
				string after = reader.Text(Node, def, Key);
				changed = after != before;
				Summary = Node.Id + ": name = " + after + ".";
				return null;
			}
			if (Kind == ValueEditKind.InputDefault) {
				PortDef port = def.Inputs.FirstOrDefault(p => portDefaults.KeyOf(p) == Key);
				if (port == null)
					return "Unknown input.";
				string text = input.Text.Trim();
				if (text == beginText)
					return null;
				List<float> before = portDefaults.Typed(Node, port);
				if (text.Length == 0) {
					changed = portDefaults.Clear(Node, port);
					Summary = Node.Id + ": " + port.Name + " back to its default.";
					return null;
				}
				string problem = portDefaults.Parse(text, PortRules.Components(port.Type), out List<float> numbers);
				if (problem != null)
					return problem;
				// typing the table default itself stores nothing
				if (portDefaults.TryLiteral(port, out List<float> fallback) && portDefaults.Same(numbers, fallback))
					changed = portDefaults.Clear(Node, port);
				else {
					changed = !portDefaults.Same(before, numbers);
					if (changed)
						portDefaults.Set(Node, port, numbers);
				}
				Summary = Node.Id + ": " + port.Name + " = " + string.Join(", ", numbers.Select(n => n.ToString("0.###", CultureInfo.InvariantCulture))) + ".";
				return null;
			}
			ValueDef value = def.Values.FirstOrDefault(v => v.Key == Key);
			if (value == null)
				return "Unknown value.";
			if (Kind == ValueEditKind.Vector) {
				string vectorProblem = portDefaults.Parse(input.Text, value.NumberDefaults.Count, out List<float> parsed);
				if (vectorProblem != null)
					return vectorProblem;
				changed = !portDefaults.Same(reader.Numbers(Node, def, Key), parsed);
				if (changed)
					reader.SetNumbers(Node, Key, parsed);
				Summary = Node.Id + ": " + Key + " = " + string.Join(", ", parsed.Select(Format)) + ".";
				return null;
			}
			string typed = input.Text.Trim();
			if (!float.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || float.IsNaN(number) || float.IsInfinity(number))
				return "Not a number: " + input.Text.Trim();
			if (value.Max > value.Min)
				number = Math.Min(value.Max, Math.Max(value.Min, number));
			List<float> current = reader.Numbers(Node, def, Key);
			changed = current.Count == 0 || current[0] != number;
			if (changed)
				reader.SetNumbers(Node, Key, new List<float> { number });
			Summary = Node.Id + ": " + Key + " = " + Format(number) + ".";
			return null;
		}

		// P6j: the small box left of an input that has no wire. It shows the number(s) the input will use (the table default, or what was typed) and can be
		// typed into; an input whose default is not a number (the UV inputs use the pixel's coords) shows a dim chip instead and cannot be edited.
		// The box is as wide as its text and reaches InputBoxOverlap into the node, so the node's edge covers its right end.
		public Rectangle InputBox(GraphNode node, NodeDef def, int index, string text)
		{
			Vector2 port = layout.InputPort(node, index);
			int width = (int)Math.Max(controls.InputBoxMinWidth, UiDraw.TextWidth(text ?? "", controls.ValueTextScale) + controls.InputBoxPad * 2f);
			int right = (int)(node.X + controls.InputBoxOverlap);
			return new Rectangle(right - width, (int)(port.Y - controls.InputBoxHeight / 2f), width, (int)controls.InputBoxHeight);
		}

		public bool IsWired(GraphModel graph, GraphNode node, PortDef port)
		{
			return graph.Edges.Any(e => e != null && e.ToNode == node.Id && e.ToPort == port.Name);
		}

		public bool CanEditInput(PortDef port)
		{
			return portDefaults.TryLiteral(port, out _);
		}

		// The chip text of an input that falls back to something that is not a number.
		public string ChipText(PortDef port)
		{
			return port.Default == "coords" ? "UV" : port.Default;
		}

		// The numbers the box shows, or null when the input falls back to something that is not a number (the box is then a chip). typed: they were typed by the player.
		public string InputText(GraphNode node, PortDef port, out bool typed)
		{
			List<float> numbers = portDefaults.Typed(node, port);
			typed = numbers != null;
			if (numbers == null && !portDefaults.TryLiteral(port, out numbers))
				return null;
			return string.Join(", ", numbers.Select(n => n.ToString("0.###", CultureInfo.InvariantCulture)));
		}

		public bool IsEditingInput(GraphNode node, PortDef port)
		{
			return Active && Kind == ValueEditKind.InputDefault && Node == node && Key == portDefaults.KeyOf(port);
		}

		// The topmost node whose input box (or chip) is under a canvas point, and which input. bodyHit is the node whose body is under the point, if any:
		// a box hidden behind another node is not reachable. A box on an input that has a wire does not exist.
		public GraphNode InputBoxHit(GraphModel graph, NodeTable table, Vector2 world, GraphNode bodyHit, out int index)
		{
			index = -1;
			Point point = world.ToPoint();
			for (int n = graph.Nodes.Count - 1; n >= 0; n--) {
				GraphNode node = graph.Nodes[n];
				NodeDef def = table.Get(node.Type);
				if (def == null || (bodyHit != null && bodyHit != node))
					continue;
				for (int i = 0; i < def.Inputs.Count; i++) {
					PortDef port = def.Inputs[i];
					if (IsWired(graph, node, port))
						continue;
					string shown = IsEditingInput(node, port) ? input.Text : InputText(node, port, out _) ?? ChipText(port);
					if (InputBox(node, def, i, shown).Contains(point)) {
						index = i;
						return node;
					}
				}
			}
			return null;
		}

		// Opens the text field on an input box, filled with the numbers the input uses now.
		public void BeginInput(GraphNode node, NodeDef def, PortDef port)
		{
			Node = node;
			Key = portDefaults.KeyOf(port);
			Kind = ValueEditKind.InputDefault;
			List<float> numbers = portDefaults.Effective(node, port) ?? new List<float>();
			beginText = string.Join(", ", numbers.Select(n => n.ToString("0.######", CultureInfo.InvariantCulture)));
			input.Begin(beginText);
		}

		// Right-click on the box: back to the table default. True when a typed value was removed (the caller calls MarkChanged).
		public bool ResetInput(GraphNode node, PortDef port)
		{
			if (IsEditingInput(node, port))
				Cancel();
			bool removed = portDefaults.Clear(node, port);
			Summary = removed ? node.Id + ": " + port.Name + " back to its default." : "";
			return removed;
		}

		private string Format(float number)
		{
			return number.ToString("0.##", CultureInfo.InvariantCulture);
		}
	}
}