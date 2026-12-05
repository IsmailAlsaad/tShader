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