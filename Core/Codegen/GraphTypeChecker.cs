using System.Collections.Generic;
using System.Linq;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	public class TypeCheckResult
	{
		public List<string> Errors { get; } = new List<string>();
		public List<string> Warnings { get; } = new List<string>();
	}

	// P2b: the graph checks that need the node table: value keys and counts, port names, connection widths, exposed property names.
	// A node type missing from the table is only a warning here (the generator warns and zeroes it in P2c).
	// Dynamic ports are resolved per node to the widest connected Dynamic input, so a Multiply fed by two float4s is a float4.
	// Run the structural GraphValidator first; this assumes ids and edges are sound.
	public class GraphTypeChecker
	{
		private NodeTable table;
		private Dictionary<string, GraphNode> nodes;
		private Dictionary<string, GraphEdge> incoming;
		private Dictionary<string, PortType> widths;
		private HashSet<string> resolving;
		private readonly PortDefaults portDefaults = new PortDefaults();

		public TypeCheckResult Check(GraphModel graph, NodeTable nodeTable)
		{
			table = nodeTable;
			nodes = new Dictionary<string, GraphNode>();
			incoming = new Dictionary<string, GraphEdge>();
			widths = new Dictionary<string, PortType>();
			resolving = new HashSet<string>();
			TypeCheckResult result = new TypeCheckResult();

			foreach (GraphNode node in graph.Nodes) {
				if (node != null && node.Id != null)
					nodes.TryAdd(node.Id, node);
			}
			CheckNodes(graph, result);
			CheckEdges(graph, result);
			return result;
		}

		private void CheckNodes(GraphModel graph, TypeCheckResult result)
		{
			Dictionary<string, string> propertyOwners = new Dictionary<string, string>();
			foreach (GraphNode node in graph.Nodes) {
				if (node == null)
					continue;
				NodeDef def = table.Get(node.Type);
				if (def == null) {
					result.Warnings.Add("Node '" + node.Id + "' has type '" + node.Type + "', which is not in the node table; its outputs become 0 in generated code.");
					continue;
				}
				CheckValues(node, def, result);
				if (def.IsProperty)
					CheckProperty(node, def, propertyOwners, result);
			}
		}

		private void CheckValues(GraphNode node, NodeDef def, TypeCheckResult result)
		{
			string label = "Node '" + node.Id + "' (" + def.Type + ")";
			foreach (NodeValue value in node.Values) {
				if (value == null || value.Key == null)
					continue;
				if (portDefaults.IsKey(value.Key)) {
					CheckInputValue(def, value, label, result);
					continue;
				}
				ValueDef valueDef = def.Values.FirstOrDefault(v => v.Key == value.Key);
				if (valueDef == null) {
					result.Errors.Add(label + " has an unknown value '" + value.Key + "' (known: " + (def.Values.Count == 0 ? "none" : string.Join(", ", def.Values.Select(v => v.Key))) + ").");
					continue;
				}
				if (valueDef.IsText) {
					if (string.IsNullOrWhiteSpace(value.Text))
						result.Errors.Add(label + " value '" + value.Key + "' needs text.");
					continue;
				}
				if (value.Numbers == null || value.Numbers.Count != valueDef.NumberDefaults.Count) {
					result.Errors.Add(label + " value '" + value.Key + "' needs " + valueDef.NumberDefaults.Count + " number(s).");
					continue;
				}
				if (valueDef.Max > valueDef.Min && value.Numbers.Any(n => n < valueDef.Min || n > valueDef.Max))
					result.Errors.Add(label + " value '" + value.Key + "' must be between " + valueDef.Min + " and " + valueDef.Max + ".");
			}
		}

		// P6j: a typed default for an input (key in.<Port>): the input must exist, must fall back to a number (not coords), and the count must match its width.
		private void CheckInputValue(NodeDef def, NodeValue value, string label, TypeCheckResult result)
		{
			string name = portDefaults.PortOf(value.Key);
			PortDef port = def.Inputs.FirstOrDefault(p => p.Name == name);
			if (port == null) {
				result.Errors.Add(label + " has a typed input value '" + value.Key + "' but no input named '" + name + "' (inputs: " + PortList(def.Inputs) + ").");
				return;
			}
			if (!portDefaults.TryLiteral(port, out _)) {
				result.Errors.Add(label + " input '" + name + "' falls back to " + port.Default + ", so it cannot hold a typed value.");
				return;
			}
			int width = PortRules.Components(port.Type);
			if (value.Numbers == null || value.Numbers.Count != width)
				result.Errors.Add(label + " value '" + value.Key + "' needs " + width + " number(s).");
		}

		private void CheckProperty(GraphNode node, NodeDef def, Dictionary<string, string> owners, TypeCheckResult result)
		{
			ValueDef nameDef = def.Values.FirstOrDefault(v => v.Key == "name");
			ValueDef exposedDef = def.Values.FirstOrDefault(v => v.Key == "exposed");
			if (nameDef == null || exposedDef == null)
				return;
			NodeValue nameValue = node.Values.FirstOrDefault(v => v != null && v.Key == "name");
			NodeValue exposedValue = node.Values.FirstOrDefault(v => v != null && v.Key == "exposed");
			string name = nameValue != null && !string.IsNullOrWhiteSpace(nameValue.Text) ? nameValue.Text : nameDef.TextDefault;
			float exposed = exposedValue != null && exposedValue.Numbers != null && exposedValue.Numbers.Count == 1 ? exposedValue.Numbers[0] : exposedDef.NumberDefaults[0];
			if (exposed < 0.5f)
				return;
			if (!NameRules.IsIdentifier(name, true))
				result.Errors.Add("Node '" + node.Id + "' has the property name '" + name + "', which is not usable (letters, digits and underscore, starting with a letter).");
			else if (owners.TryGetValue(name, out string first))
				result.Errors.Add("Node '" + node.Id + "' reuses the exposed property name '" + name + "' (already used by '" + first + "').");
			else
				owners.Add(name, node.Id);
		}

		private void CheckEdges(GraphModel graph, TypeCheckResult result)
		{
			// Pass 1: ports must exist. Only edges that pass are used to resolve widths.
			for (int i = 0; i < graph.Edges.Count; i++) {
				GraphEdge edge = graph.Edges[i];
				if (!Resolve(edge, out NodeDef fromDef, out NodeDef toDef))
					continue;
				string label = "Edge #" + (i + 1);
				PortDef outPort = fromDef.Outputs.FirstOrDefault(p => p.Name == edge.FromPort);
				PortDef inPort = toDef.Inputs.FirstOrDefault(p => p.Name == edge.ToPort);
				if (outPort == null)
					result.Errors.Add(label + " starts at port '" + edge.FromPort + "', which node '" + edge.FromNode + "' (" + fromDef.Type + ") does not have (outputs: " + PortList(fromDef.Outputs) + ").");
				if (inPort == null)
					result.Errors.Add(label + " ends at port '" + edge.ToPort + "', which node '" + edge.ToNode + "' (" + toDef.Type + ") does not have (inputs: " + PortList(toDef.Inputs) + ").");
				if (outPort != null && inPort != null)
					incoming[edge.ToNode + "." + edge.ToPort] = edge;
			}

			// Pass 2: widths. Only an edge that made it into 'incoming' is checked.
			for (int i = 0; i < graph.Edges.Count; i++) {
				GraphEdge edge = graph.Edges[i];
				if (edge == null || edge.ToNode == null || !incoming.TryGetValue(edge.ToNode + "." + edge.ToPort, out GraphEdge used) || !ReferenceEquals(used, edge))
					continue;
				NodeDef toDef = table.Get(nodes[edge.ToNode].Type);
				PortDef inPort = toDef.Inputs.First(p => p.Name == edge.ToPort);
				string splitProblem = SplitPortProblem(edge);
				if (splitProblem != null)
					result.Errors.Add("Edge #" + (i + 1) + " " + splitProblem);
				PortType sourceType = SourceType(edge);
				if (!PortRules.CanConnect(sourceType, inPort.Type))
					result.Errors.Add("Edge #" + (i + 1) + " " + edge.FromNode + "." + edge.FromPort + " (" + sourceType + ") cannot feed " + edge.ToNode + "." + edge.ToPort + " (" + inPort.Type + "): a vector cannot be widened (no Combine node yet).");
				else if (inPort.Type == PortType.Dynamic) {
					// Every Dynamic port of a node works at the widest connected width, so a narrower vector (not a scalar) would need widening.
					PortType nodeWidth = NodeWidth(nodes[edge.ToNode], toDef);
					int have = PortRules.Components(sourceType);
					if (have > 1 && have < PortRules.Components(nodeWidth))
						result.Errors.Add("Edge #" + (i + 1) + " " + edge.FromNode + "." + edge.FromPort + " (" + sourceType + ") feeds " + edge.ToNode + "." + edge.ToPort + ", but node '" + edge.ToNode + "' works at " + nodeWidth + " (its widest input): a vector cannot be widened (no Combine node yet). Feed that node vectors of one width, or scalars.");
				}
			}
		}

		// P6g: a Split only has as many outputs as its input has components. Null when the wire starts at a live output (or at any other kind of node).
		private string SplitPortProblem(GraphEdge edge)
		{
			GraphNode node = nodes[edge.FromNode];
			NodeDef def = table.Get(node.Type);
			if (def == null || !def.SplitsInput || def.Inputs.Count == 0)
				return null;
			int index = def.Outputs.FindIndex(p => p.Name == edge.FromPort);
			if (index < 0)
				return null;
			int count = def.Outputs.Count;
			PortType width = PortType.Float;
			if (incoming.ContainsKey(node.Id + "." + def.Inputs[0].Name)) {
				width = NodeWidth(node, def);
				if (PortRules.Components(width) < count)
					count = PortRules.Components(width);
			}
			if (index < count)
				return null;
			return "starts at output '" + edge.FromPort + "', but node '" + node.Id + "' (" + def.Type + ") only has " + string.Join(", ", def.Outputs.Take(count).Select(p => p.Name)) + " because its input carries a " + width + ": remove that wire, or feed the node something wider.";
		}

		// False when either end is missing or its type is unknown (those are other checks' business).
		private bool Resolve(GraphEdge edge, out NodeDef fromDef, out NodeDef toDef)
		{
			fromDef = null;
			toDef = null;
			if (edge == null || edge.FromNode == null || edge.ToNode == null)
				return false;
			if (!nodes.TryGetValue(edge.FromNode, out GraphNode fromNode) || !nodes.TryGetValue(edge.ToNode, out GraphNode toNode))
				return false;
			fromDef = table.Get(fromNode.Type);
			toDef = table.Get(toNode.Type);
			return fromDef != null && toDef != null;
		}

		private string PortList(List<PortDef> ports)
		{
			return ports.Count == 0 ? "none" : string.Join(", ", ports.Select(p => p.Name));
		}

		// The concrete type that flows along an edge. Only called for edges whose ports exist.
		private PortType SourceType(GraphEdge edge)
		{
			GraphNode node = nodes[edge.FromNode];
			NodeDef def = table.Get(node.Type);
			PortDef port = def.Outputs.First(p => p.Name == edge.FromPort);
			return port.Type == PortType.Dynamic ? NodeWidth(node, def) : port.Type;
		}

		// Width shared by a node's Dynamic ports: the widest connected Dynamic input, Float when none is connected.
		private PortType NodeWidth(GraphNode node, NodeDef def)
		{
			if (widths.TryGetValue(node.Id, out PortType known))
				return known;
			if (!resolving.Add(node.Id))
				return PortType.Float;   // a cycle: the sorter reports it (P2c)
			PortType width = PortType.Float;
			foreach (PortDef port in def.Inputs) {
				if (port.Type == PortType.Dynamic && incoming.TryGetValue(node.Id + "." + port.Name, out GraphEdge edge))
					width = PortRules.Widest(width, SourceType(edge));
			}
			resolving.Remove(node.Id);
			widths[node.Id] = width;
			return width;
		}
	}
}
