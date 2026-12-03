using System.Collections.Generic;

namespace tShader.Core.Graph
{
	// P2a: structural checks only (ids, edges, versions). Anything that needs the node table (unknown ports, type
	// compatibility, missing required inputs) comes in P2b/P2c, and cycles in the sorter (P2c).
	// Returns one readable line per problem; an empty list means the structure is sound.
	public class GraphValidator
	{
		public List<string> Validate(GraphModel graph)
		{
			List<string> errors = new List<string>();
			if (graph.Version != 1)
				errors.Add("Unsupported graph version " + graph.Version + " (this build reads version 1).");
			if (graph.Profile != "ps_3_0" && graph.Profile != "ps_2_0")
				errors.Add("Profile must be ps_3_0 or ps_2_0, found '" + graph.Profile + "'.");

			HashSet<string> ids = new HashSet<string>();
			for (int i = 0; i < graph.Nodes.Count; i++) {
				GraphNode node = graph.Nodes[i];
				string label = "Node #" + (i + 1);
				if (node == null) {
					errors.Add(label + " is empty (null).");
					continue;
				}
				if (!IsIdentifier(node.Id))
					errors.Add(label + " has an invalid id '" + node.Id + "' (letters and digits only, starting with a letter).");
				else if (!ids.Add(node.Id))
					errors.Add("Duplicate node id '" + node.Id + "'.");
				if (string.IsNullOrWhiteSpace(node.Type))
					errors.Add(label + " ('" + node.Id + "') has no type.");

				HashSet<string> keys = new HashSet<string>();
				foreach (NodeValue value in node.Values) {
					if (value == null || string.IsNullOrWhiteSpace(value.Key))
						errors.Add(label + " ('" + node.Id + "') has a value without a key.");
					else if (!keys.Add(value.Key))
						errors.Add(label + " ('" + node.Id + "') has the value key '" + value.Key + "' twice.");
				}
			}

			HashSet<string> seenEdges = new HashSet<string>();
			HashSet<string> usedInputs = new HashSet<string>();
			for (int i = 0; i < graph.Edges.Count; i++) {
				GraphEdge edge = graph.Edges[i];
				string label = "Edge #" + (i + 1);
				if (edge == null) {
					errors.Add(label + " is empty (null).");
					continue;
				}
				bool broken = false;
				if (string.IsNullOrWhiteSpace(edge.FromPort) || string.IsNullOrWhiteSpace(edge.ToPort)) {
					errors.Add(label + " has an empty port name.");
					broken = true;
				}
				if (edge.FromNode == null || !ids.Contains(edge.FromNode)) {
					errors.Add(label + " starts at a missing node '" + edge.FromNode + "'.");
					broken = true;
				}
				if (edge.ToNode == null || !ids.Contains(edge.ToNode)) {
					errors.Add(label + " ends at a missing node '" + edge.ToNode + "'.");
					broken = true;
				}
				if (broken)
					continue;

				if (edge.FromNode == edge.ToNode) {
					errors.Add(label + " connects node '" + edge.FromNode + "' to itself.");
					continue;
				}
				string key = edge.FromNode + "." + edge.FromPort + ">" + edge.ToNode + "." + edge.ToPort;
				if (!seenEdges.Add(key)) {
					errors.Add("Duplicate edge " + key + ".");
					continue;
				}
				string input = edge.ToNode + "." + edge.ToPort;
				if (!usedInputs.Add(input))
					errors.Add("Input " + input + " has more than one connection.");
			}
			return errors;
		}

		private bool IsIdentifier(string text)
		{
			if (string.IsNullOrEmpty(text) || !IsLetter(text[0]))
				return false;
			for (int i = 1; i < text.Length; i++) {
				if (!IsLetter(text[i]) && !(text[i] >= '0' && text[i] <= '9'))
					return false;
			}
			return true;
		}

		private bool IsLetter(char c)
		{
			return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
		}
	}
}
