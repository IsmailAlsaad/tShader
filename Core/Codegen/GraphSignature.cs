using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P3: a text fingerprint of everything that changes the generated HLSL, except what the preview can set as a parameter without a recompile:
	// the "value" of an exposed Float or Color property. Node positions are left out too (codegen ignores them). Two graphs with the same
	// signature produce the same code apart from parameter defaults, so a changed signature means "regenerate and recompile" and an
	// unchanged one means "only set parameters".
	public class GraphSignature
	{
		private NodeValueReader reader = new NodeValueReader();
		private PortDefaults portDefaults = new PortDefaults();

		public string Of(GraphModel graph, NodeTable table)
		{
			StringBuilder text = new StringBuilder();
			text.Append(graph.Profile).Append('\n');
			// P6j: a number typed into an input (in.<Port>) changes the code only while that input has no wire
			HashSet<string> wired = new HashSet<string>(graph.Edges.Where(e => e != null).Select(e => e.ToNode + "." + e.ToPort));
			foreach (GraphNode node in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal)) {
				NodeDef def = table.Get(node.Type);
				bool skipValue = def != null && def.IsProperty && reader.Exposed(node, def);
				text.Append(node.Id).Append('|').Append(node.Type);
				List<string> typedInputs = new List<string>();
				foreach (NodeValue value in node.Values) {
					if (skipValue && value.Key == "value")
						continue;
					if (def != null && def.Values.Exists(v => v.Hidden && v.Key == value.Key))
						continue;
					string part = Part(value);
					if (portDefaults.IsKey(value.Key)) {
						if (!wired.Contains(node.Id + "." + portDefaults.PortOf(value.Key)))
							typedInputs.Add(part);
						continue;
					}
					text.Append(part);
				}
				// in the order of their keys, so typing them in another order gives the same signature
				foreach (string part in typedInputs.OrderBy(p => p, StringComparer.Ordinal))
					text.Append(part);
				text.Append('\n');
			}
			foreach (string edge in graph.Edges.Select(e => e.FromNode + "." + e.FromPort + ">" + e.ToNode + "." + e.ToPort).OrderBy(e => e, StringComparer.Ordinal))
				text.Append(edge).Append('\n');
			return text.ToString();
		}

		private string Part(NodeValue value)
		{
			StringBuilder part = new StringBuilder();
			part.Append('|').Append(value.Key).Append('=').Append(value.Text ?? "");
			if (value.Numbers != null) {
				foreach (float number in value.Numbers)
					part.Append(',').Append(number.ToString("R", CultureInfo.InvariantCulture));
			}
			return part.ToString();
		}
	}
}