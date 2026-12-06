using System;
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

		public string Of(GraphModel graph, NodeTable table)
		{
			StringBuilder text = new StringBuilder();
			text.Append(graph.Profile).Append('\n');
			foreach (GraphNode node in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal)) {
				NodeDef def = table.Get(node.Type);
				bool skipValue = def != null && def.IsProperty && reader.Exposed(node, def);
				text.Append(node.Id).Append('|').Append(node.Type);
				foreach (NodeValue value in node.Values) {
					if (skipValue && value.Key == "value")
						continue;
					if (def != null && def.Values.Exists(v => v.Hidden && v.Key == value.Key))
						continue;
					text.Append('|').Append(value.Key).Append('=').Append(value.Text ?? "");
					if (value.Numbers != null) {
						foreach (float number in value.Numbers)
							text.Append(',').Append(number.ToString("R", CultureInfo.InvariantCulture));
					}
				}
				text.Append('\n');
			}
			foreach (string edge in graph.Edges.Select(e => e.FromNode + "." + e.FromPort + ">" + e.ToNode + "." + e.ToPort).OrderBy(e => e, StringComparer.Ordinal))
				text.Append(edge).Append('\n');
			return text.ToString();
		}
	}
}