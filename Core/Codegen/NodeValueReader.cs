using System.Collections.Generic;
using System.Linq;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P3: reads a node's literals with the node table's defaults filled in (the emitter does the same privately) and writes number values back.
	// Shared by GraphSignature and the preview panel.
	public class NodeValueReader
	{
		public string Text(GraphNode node, NodeDef def, string key)
		{
			NodeValue found = node.Values.FirstOrDefault(v => v.Key == key);
			if (found != null && found.Text != null)
				return found.Text;
			ValueDef valueDef = def.Values.FirstOrDefault(v => v.Key == key);
			return valueDef == null ? "" : valueDef.TextDefault ?? "";
		}

		public List<float> Numbers(GraphNode node, NodeDef def, string key)
		{
			NodeValue found = node.Values.FirstOrDefault(v => v.Key == key);
			if (found != null && found.Numbers != null)
				return new List<float>(found.Numbers);
			ValueDef valueDef = def.Values.FirstOrDefault(v => v.Key == key);
			return valueDef == null || valueDef.NumberDefaults == null ? new List<float>() : new List<float>(valueDef.NumberDefaults);
		}

		public bool Exposed(GraphNode node, NodeDef def)
		{
			List<float> numbers = Numbers(node, def, "exposed");
			return numbers.Count > 0 && numbers[0] >= 0.5f;
		}

		// P6e: the slider range stored on a Float node (hidden values min and max). False when the node has none (both 0, the default)
		// or the pair is not usable (not finite, or max not above min).
		public bool Range(GraphNode node, NodeDef def, out float min, out float max)
		{
			min = 0f;
			max = 0f;
			if (!def.Values.Exists(v => v.Key == "min") || !def.Values.Exists(v => v.Key == "max"))
				return false;
			List<float> low = Numbers(node, def, "min");
			List<float> high = Numbers(node, def, "max");
			if (low.Count < 1 || high.Count < 1)
				return false;
			min = low[0];
			max = high[0];
			return !float.IsNaN(min) && !float.IsNaN(max) && !float.IsInfinity(min) && !float.IsInfinity(max) && max > min;
		}

		public void SetRange(GraphNode node, float min, float max)
		{
			SetNumbers(node, "min", new List<float> { min });
			SetNumbers(node, "max", new List<float> { max });
		}

		// Back to the default: no range stored on the node.
		public void ClearRange(GraphNode node)
		{
			node.Values.RemoveAll(v => v.Key == "min" || v.Key == "max");
		}

		public void SetText(GraphNode node, string key, string text)
		{
			NodeValue found = node.Values.FirstOrDefault(v => v.Key == key);
			if (found == null) {
				node.Values.Add(new NodeValue { Key = key, Text = text });
				return;
			}
			found.Text = text;
		}

		public void SetNumbers(GraphNode node, string key, List<float> numbers)
		{
			NodeValue found = node.Values.FirstOrDefault(v => v.Key == key);
			if (found == null) {
				node.Values.Add(new NodeValue { Key = key, Numbers = new List<float>(numbers) });
				return;
			}
			found.Numbers = new List<float>(numbers);
		}
	}
}