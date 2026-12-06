using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P6j: the typed default of an input that has no wire. It is an ordinary node value with the key in.<PortName> (for example in.A), numbers only:
	// one for a Float or Dynamic port, two for a Vec2, three for a Vec3. No value means the port's table default. The editor shows and edits it in a small
	// box next to the port; the emitter uses it in place of PortDef.Default; GraphSignature counts it as a baked value while the input has no wire.
	// A port whose default is not a number (the UV inputs fall back to the pixel's coords) cannot hold one.
	public class PortDefaults
	{
		private readonly Regex vectorPattern = new Regex(@"^float([234])\((.*)\)$");
		private readonly NodeValueReader reader = new NodeValueReader();

		public string KeyOf(PortDef port)
		{
			return "in." + port.Name;
		}

		public bool IsKey(string key)
		{
			return key != null && key.Length > 3 && key.StartsWith("in.", StringComparison.Ordinal);
		}

		public string PortOf(string key)
		{
			return key.Substring(3);
		}

		// The port's table default as numbers ("0" gives one, "float2(0.5, 0.5)" gives two). False when it is anything else, for example "coords".
		public bool TryLiteral(PortDef port, out List<float> numbers)
		{
			numbers = null;
			string text = port.Default == null ? "" : port.Default.Trim();
			Match vector = vectorPattern.Match(text);
			string[] parts = vector.Success ? vector.Groups[2].Value.Split(',') : new[] { text };
			List<float> found = new List<float>();
			foreach (string part in parts) {
				if (!float.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || float.IsNaN(number) || float.IsInfinity(number))
					return false;
				found.Add(number);
			}
			if (vector.Success && found.Count != int.Parse(vector.Groups[1].Value, CultureInfo.InvariantCulture))
				return false;
			numbers = found;
			return true;
		}

		// The value typed on this node for this input, or null when there is none or it does not have one number per component of the port.
		public List<float> Typed(GraphNode node, PortDef port)
		{
			string key = KeyOf(port);
			NodeValue found = node.Values.FirstOrDefault(v => v != null && v.Key == key);
			if (found == null || found.Numbers == null || found.Numbers.Count != PortRules.Components(port.Type))
				return null;
			return new List<float>(found.Numbers);
		}

		// What the input uses while it has no wire: the typed value, otherwise the table default; null when that is not a number.
		public List<float> Effective(GraphNode node, PortDef port)
		{
			List<float> typed = Typed(node, port);
			if (typed != null)
				return typed;
			return TryLiteral(port, out List<float> fallback) ? fallback : null;
		}

		public void Set(GraphNode node, PortDef port, List<float> numbers)
		{
			reader.SetNumbers(node, KeyOf(port), numbers);
		}

		// Back to the table default. True when a typed value was there.
		public bool Clear(GraphNode node, PortDef port)
		{
			string key = KeyOf(port);
			return node.Values.RemoveAll(v => v != null && v.Key == key) > 0;
		}

		public bool Same(List<float> a, List<float> b)
		{
			if (a == null || b == null || a.Count != b.Count)
				return false;
			for (int i = 0; i < a.Count; i++) {
				if (a[i] != b[i])
					return false;
			}
			return true;
		}

		// Reads what the player typed: count numbers separated by commas or spaces (the comma is a separator, never a decimal point).
		// Returns null when it is fine, otherwise one line saying what is wrong.
		public string Parse(string text, int count, out List<float> numbers)
		{
			numbers = null;
			string[] parts = (text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length != count)
				return count == 1 ? "Type one number." : "Type " + count + " numbers separated by commas or spaces.";
			List<float> found = new List<float>();
			foreach (string part in parts) {
				if (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) || float.IsNaN(number) || float.IsInfinity(number))
					return "Not a number: " + part;
				found.Add(number);
			}
			numbers = found;
			return null;
		}
	}
}
