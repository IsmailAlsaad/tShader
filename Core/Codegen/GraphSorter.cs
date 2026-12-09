using System.Collections.Generic;
using System.Linq;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	public class SortResult
	{
		// Dependencies first, the Output node last. Only nodes that feed the Output are in it.
		public List<GraphNode> Order { get; } = new List<GraphNode>();
		public GraphNode Output { get; set; }
		// Key "<toNode>.<toPort>". Holds every edge that ends at a node of a known type; the emitter reads inputs from here.
		public Dictionary<string, GraphEdge> Incoming { get; } = new Dictionary<string, GraphEdge>();
		public List<string> Errors { get; } = new List<string>();
		public List<string> Warnings { get; } = new List<string>();
	}

	// P2c: post-order walk from the single Output node, inputs in port order, so the result is deterministic.
	// A revisit of a node that is still on the walk's stack is a cycle and is reported as a path in the direction the data flows.
	// A node whose type is not in the node table is a leaf (nothing upstream of it is walked). Run the structural checks first.
	// Iterative on purpose: a hand-written graph with a very long chain must not overflow the stack.
	public class GraphSorter
	{
		private class Frame
		{
			public GraphNode Node;
			public NodeDef Def;
			public int Next;
		}

		public SortResult Sort(GraphModel graph, NodeTable table)
		{
			return Run(graph, table, null);
		}

		// P6k1: the same walk started at any node instead of the Output, so a probe gets exactly the nodes upstream of the probed node (which is last in Order).
		// No Output check and no "does not feed the Output" warnings: everything that is not upstream is left out on purpose. A cycle upstream is still an error.
		public SortResult SortFrom(GraphModel graph, NodeTable table, GraphNode root)
		{
			return Run(graph, table, root);
		}

		// probeRoot null means the normal walk from the single Output node.
		private SortResult Run(GraphModel graph, NodeTable table, GraphNode probeRoot)
		{
			SortResult result = new SortResult();
			Dictionary<string, GraphNode> nodes = new Dictionary<string, GraphNode>();
			foreach (GraphNode node in graph.Nodes) {
				if (node != null && node.Id != null)
					nodes.TryAdd(node.Id, node);
			}
			foreach (GraphEdge edge in graph.Edges) {
				if (edge == null || edge.FromNode == null || edge.ToNode == null || edge.ToPort == null)
					continue;
				if (!nodes.ContainsKey(edge.FromNode) || !nodes.TryGetValue(edge.ToNode, out GraphNode target) || table.Get(target.Type) == null)
					continue;
				result.Incoming.TryAdd(edge.ToNode + "." + edge.ToPort, edge);
			}

			GraphNode root = probeRoot;
			if (root == null) {
				List<GraphNode> outputs = graph.Nodes.Where(n => n != null && n.Id != null && table.Get(n.Type) != null && table.Get(n.Type).IsOutput).ToList();
				if (outputs.Count == 0) {
					result.Errors.Add("The graph has no Output node.");
					return result;
				}
				if (outputs.Count > 1) {
					result.Errors.Add("The graph has " + outputs.Count + " Output nodes (" + string.Join(", ", outputs.Select(n => n.Id)) + "); it needs exactly one.");
					return result;
				}
				result.Output = outputs[0];
				root = result.Output;
			}

			// 1 = on the stack, 2 = finished.
			Dictionary<string, int> state = new Dictionary<string, int>();
			List<Frame> stack = new List<Frame>();
			Push(stack, state, table, root);
			while (stack.Count > 0) {
				Frame top = stack[stack.Count - 1];
				bool pushed = false;
				while (top.Def != null && top.Next < top.Def.Inputs.Count) {
					PortDef port = top.Def.Inputs[top.Next++];
					if (!result.Incoming.TryGetValue(top.Node.Id + "." + port.Name, out GraphEdge edge))
						continue;
					GraphNode source = nodes[edge.FromNode];
					state.TryGetValue(source.Id, out int sourceState);
					if (sourceState == 2)
						continue;
					if (sourceState == 1) {
						ReportCycle(result, stack, source.Id);
						continue;
					}
					Push(stack, state, table, source);
					pushed = true;
					break;
				}
				if (pushed)
					continue;
				state[top.Node.Id] = 2;
				result.Order.Add(top.Node);
				stack.RemoveAt(stack.Count - 1);
			}

			if (probeRoot == null) {
				foreach (GraphNode node in graph.Nodes.Where(n => n != null && n.Id != null && !state.ContainsKey(n.Id)).OrderBy(n => n.Id, System.StringComparer.Ordinal))
					result.Warnings.Add("Node '" + node.Id + "' (" + node.Type + ") does not feed the Output and is left out of the shader.");
			}
			return result;
		}

		private void Push(List<Frame> stack, Dictionary<string, int> state, NodeTable table, GraphNode node)
		{
			state[node.Id] = 1;
			stack.Add(new Frame { Node = node, Def = table.Get(node.Type) });
		}

		// The stack runs from the consumer to what feeds it, so the path is reversed to read in the direction the data flows.
		private void ReportCycle(SortResult result, List<Frame> stack, string repeated)
		{
			int start = stack.FindIndex(f => f.Node.Id == repeated);
			List<string> path = stack.Skip(start).Select(f => f.Node.Id).ToList();
			path.Add(repeated);
			path.Reverse();
			result.Errors.Add("Cycle: " + string.Join(" -> ", path) + " (a node cannot depend on its own output).");
		}
	}
}