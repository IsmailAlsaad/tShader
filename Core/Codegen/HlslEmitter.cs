using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	public class EmitResult
	{
		public string Hlsl { get; set; }
		public bool Ok => Hlsl != null && Errors.Count == 0;
		public List<string> Errors { get; } = new List<string>();
		public List<string> Warnings { get; } = new List<string>();
		// Exposed properties in file order, for example "uSpeed (float)".
		public List<string> Parameters { get; } = new List<string>();
		// Texture slots used by Texture Sample nodes, ascending.
		public List<int> Slots { get; } = new List<int>();
		public int NodesEmitted { get; set; }
		public InstructionEstimate Estimate { get; set; }
		// P6k1: probe mode only: the output that was shown as the pixel, and its component count (1 to 4).
		public string ProbePort { get; set; }
		public int ProbeWidth { get; set; }
		// P5a: what the exporter needs to write the C# stub: each exposed parameter with its default, and the file each used slot (1 to 3) was given.
		public List<EmitParameter> ParameterInfo { get; } = new List<EmitParameter>();
		public SortedDictionary<int, string> SlotFiles { get; } = new SortedDictionary<int, string>();
	}

	// P5a: one exposed parameter. Name is the HLSL name (uSpeed), Defaults has one number per component.
	public class EmitParameter
	{
		public string Name { get; set; }
		public int Components { get; set; }
		public List<float> Defaults { get; set; } = new List<float>();
	}

	// The values a node's template tokens expand to, plus which ones may only be used in some places.
	public class TokenSet
	{
		public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
		// Single numbers with a fractional part: fine as a literal, wrong inside a name (uImage1.5).
		public HashSet<string> Fractional { get; } = new HashSet<string>();
		// Text values that are not a plain name: fine in a comment, wrong in code.
		public HashSet<string> UnsafeText { get; } = new HashSet<string>();
	}

	// P2c: turns a graph into the text of an .fx file by filling in the sprite template (docs/SHADER_CONTRACT.md).
	// Runs the structural checks, the type checks and the sorter itself, so it is safe to call on any graph (the P4 editor will).
	// Deterministic: no timestamps, nodes in sorted order, parameters in node order, LF line endings.
	// One comment line per node, then its statements. Only outputs that something uses get a variable (<id>_<Port>).
	// An input that is not connected uses the port's default; a scalar splats to the width it is needed at, a wider vector truncates.
	// A node whose type is not in the table becomes a comment, and whatever it feeds sees 0.
	public class HlslEmitter
	{
		private readonly Regex tokenPattern = new Regex(@"\{([A-Za-z0-9_]+)\}");
		private readonly Regex atomPattern = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$|^-?[0-9]+(\.[0-9]+)?$");
		private readonly Regex integerPattern = new Regex(@"^-?[0-9]+$");
		private readonly Regex samplerNamePattern = new Regex(@"^uImage[0-3]$");
		private readonly PortDefaults portDefaults = new PortDefaults();

		private NodeTable table;
		private SortResult sorted;
		private EmitResult result;
		private Dictionary<string, GraphNode> nodes;
		// Components (1 to 4) at which each emitted node works. Unsupported nodes count as 1.
		private Dictionary<string, int> widths;
		// P4b4c: the slot every Texture Sample node really uses (TextureSlots.Assign)
		private TextureSlotMap slotMap;
		// P6k1: probe mode. The node whose output becomes the pixel, and that output. Both null in a normal emit.
		private GraphNode probeNode;
		private PortDef probeOut;

		// P6k1: with probeId set this emits a probe instead of the full shader: only the nodes upstream of that node, and its output (probePort, or its first
		// output) written to outColor / outAlpha (Float grey, Vec2 as x y 0, Vec3 as the color, Vec4 as color and alpha). The checks, the type check and the texture
		// slot assignment still run on the whole graph, so slot numbers match the full shader and an error anywhere blocks every probe. No graph is embedded.
		public EmitResult Emit(GraphModel graph, NodeTable nodeTable, string template, string probeId = null, string probePort = null)
		{
			table = nodeTable;
			result = new EmitResult();
			probeNode = null;
			probeOut = null;

			List<string> problems = new GraphValidator().Validate(graph);
			if (problems.Count > 0) {
				result.Errors.AddRange(problems);
				return result;
			}
			TypeCheckResult typed = new GraphTypeChecker().Check(graph, table);
			result.Warnings.AddRange(typed.Warnings);
			if (typed.Errors.Count > 0) {
				result.Errors.AddRange(typed.Errors);
				return result;
			}
			if (probeId != null) {
				string probeProblem = ResolveProbe(graph, probeId, probePort);
				if (probeProblem != null) {
					result.Errors.Add(probeProblem);
					return result;
				}
			}
			sorted = probeNode == null ? new GraphSorter().Sort(graph, table) : new GraphSorter().SortFrom(graph, table, probeNode);
			result.Warnings.AddRange(sorted.Warnings);
			if (sorted.Errors.Count > 0) {
				result.Errors.AddRange(sorted.Errors);
				return result;
			}

			string[] lines = (template ?? "").Replace("\r\n", "\n").Replace("\r", "\n").TrimEnd('\n').Split('\n');
			int profileLine = FindLine(lines, l => l.StartsWith("#define PS_PROFILE ", StringComparison.Ordinal), "#define PS_PROFILE");
			int samplersLine = FindLine(lines, l => l.Trim() == "// @@SAMPLERS@@", "// @@SAMPLERS@@");
			int propertiesLine = FindLine(lines, l => l.Trim() == "// @@PROPERTIES@@", "// @@PROPERTIES@@");
			int beginLine = FindLine(lines, l => l.Trim() == "// @@BODY_BEGIN@@", "// @@BODY_BEGIN@@");
			int endLine = FindLine(lines, l => l.Trim() == "// @@BODY_END@@", "// @@BODY_END@@");
			if (result.Errors.Count == 0 && beginLine > endLine)
				result.Errors.Add("Template has // @@BODY_END@@ before // @@BODY_BEGIN@@.");
			if (result.Errors.Count > 0)
				return result;

			nodes = new Dictionary<string, GraphNode>();
			foreach (GraphNode node in graph.Nodes)
				nodes.TryAdd(node.Id, node);
			widths = new Dictionary<string, int>();
			slotMap = new TextureSlots().Assign(graph, table);
			result.Errors.AddRange(slotMap.Errors);

			List<string> body = new List<string>();
			List<string> propertyLines = new List<string>();
			SortedSet<int> slots = new SortedSet<int>();
			InstructionEstimate estimate = new InstructionEstimate();
			BuildBody(body, propertyLines, slots, estimate);
			if (result.Errors.Count > 0)
				return result;
			estimate.AddEpilogue();
			result.Estimate = estimate;
			result.Warnings.AddRange(estimate.Check(graph.Profile));
			result.Slots.AddRange(slots);
			foreach (KeyValuePair<int, string> slotFile in slotMap.FileOf) {
				if (slots.Contains(slotFile.Key))
					result.SlotFiles[slotFile.Key] = slotFile.Value;
			}

			List<string> samplerLines = new List<string>();
			foreach (int slot in slots.Where(s => s > 0)) {
				if (slotMap.FileOf.TryGetValue(slot, out string slotFile))
					samplerLines.Add("// uImage" + slot + " = " + SafeComment(slotFile));
				samplerLines.Add("sampler uImage" + slot + " : register(s" + slot + ");");
				samplerLines.Add("float2 textureSize" + slot + ";");
			}

			// Drop the template's own leading comment block (it says the file compiles as-is, which a generated file does not claim).
			int start = 0;
			while (start < lines.Length && lines[start].TrimStart().StartsWith("//", StringComparison.Ordinal) && !lines[start].TrimStart().StartsWith("// @@", StringComparison.Ordinal))
				start++;
			string headline = probeNode == null
				? "// Generated by tShader from graph \"" + SafeComment(graph.Name) + "\" (profile " + graph.Profile + "). Edit the graph, not this file: it is overwritten on every generation."
				: "// tShader PROBE of node " + probeNode.Id + " output " + probeOut.Name + " (" + SafeComment(table.Get(probeNode.Type).DisplayName) + ") from graph \"" + SafeComment(graph.Name) + "\" (profile " + graph.Profile + "). A debugging shader: not for export, and it has no embedded graph, so Import refuses it.";
			List<string> output = new List<string> {
				headline,
				"// Sprite template, see docs/SHADER_CONTRACT.md in the tShader repo."
			};
			string indent = new string(lines[beginLine].TakeWhile(char.IsWhiteSpace).ToArray());
			for (int i = start; i < lines.Length; i++) {
				if (i == profileLine)
					output.Add("#define PS_PROFILE " + graph.Profile);
				else if (i == samplersLine)
					output.AddRange(samplerLines);
				else if (i == propertiesLine)
					output.AddRange(propertyLines);
				else if (i == beginLine) {
					output.AddRange(body.Select(l => indent + l));
					i = endLine;
				}
				else
					output.Add(lines[i]);
			}
			if (probeNode == null) {
				output.Add("");
				output.AddRange(new GraphEmbed().Lines(graph));
			}
			result.Hlsl = string.Join("\n", output) + "\n";
			return result;
		}

		private int FindLine(string[] lines, Func<string, bool> match, string label)
		{
			int found = -1;
			for (int i = 0; i < lines.Length; i++) {
				if (!match(lines[i]))
					continue;
				if (found >= 0) {
					result.Errors.Add("Template has '" + label + "' more than once.");
					return found;
				}
				found = i;
			}
			if (found < 0)
				result.Errors.Add("Template is missing '" + label + "'.");
			return found;
		}

		private void BuildBody(List<string> body, List<string> propertyLines, SortedSet<int> slots, InstructionEstimate estimate)
		{
			// Which outputs something reachable reads. Everything in Incoming that ends at an emitted node is read.
			HashSet<string> emitted = new HashSet<string>(sorted.Order.Select(n => n.Id));
			HashSet<string> used = new HashSet<string>();
			foreach (GraphEdge edge in sorted.Incoming.Values) {
				if (emitted.Contains(edge.ToNode))
					used.Add(edge.FromNode + "." + edge.FromPort);
			}
			if (probeNode != null)
				used.Add(probeNode.Id + "." + probeOut.Name);

			foreach (GraphNode node in sorted.Order) {
				NodeDef def = table.Get(node.Type);
				if (def == null) {
					body.Add("// " + node.Id + " " + SafeComment(node.Type) + ": UNSUPPORTED node type, whatever it feeds sees 0");
					widths[node.Id] = 1;
					continue;
				}
				string label = "Node '" + node.Id + "' (" + def.Type + ")";
				foreach (NodeValue value in node.Values) {
					if (value != null && value.Numbers != null && value.Numbers.Any(n => float.IsNaN(n) || float.IsInfinity(n)))
						result.Errors.Add(label + " value '" + value.Key + "' is not a finite number.");
				}

				int width = 1;
				foreach (PortDef port in def.Inputs) {
					if (port.Type == PortType.Dynamic && sorted.Incoming.TryGetValue(node.Id + "." + port.Name, out GraphEdge edge))
						width = Math.Max(width, SourceWidth(edge));
				}
				widths[node.Id] = width;

				TokenSet tokens = new TokenSet();
				tokens.Values["id"] = node.Id;
				foreach (PortDef port in def.Inputs)
					tokens.Values[port.Name] = InputExpression(node, def, port, label);
				foreach (ValueDef valueDef in def.Values)
					AddValueToken(node, def, valueDef, tokens);
				if (def.Textures > 0 && tokens.Values.ContainsKey("slot") && slotMap.SlotOf.TryGetValue(node.Id, out int assignedSlot))
					tokens.Values["slot"] = assignedSlot.ToString(CultureInfo.InvariantCulture);
				string description = def.IsProperty ? PropertyToken(node, def, tokens, propertyLines, label) : ValuesComment(node, def);
				body.Add("// " + node.Id + " " + SafeComment(def.DisplayName) + description);

				foreach (string pre in def.Pre)
					body.Add(Substitute(pre, tokens, label));
				foreach (PortDef port in def.Outputs) {
					if (!used.Contains(node.Id + "." + port.Name))
						continue;
					int outWidth = port.Type == PortType.Dynamic ? width : PortRules.Components(port.Type);
					string expression = def.SplitsInput ? ChannelExpression(def, port, tokens, width) : Substitute(port.Expr, tokens, label);
					body.Add(TypeName(outWidth) + " " + node.Id + "_" + port.Name + " = " + expression + ";");
				}

				estimate.Add(def);
				result.NodesEmitted++;
				if (def.Textures > 0 && slotMap.SlotOf.TryGetValue(node.Id, out int usedSlot))
					slots.Add(usedSlot);
			}
			if (probeNode != null)
				ProbeTail(body);
		}

		// P6k1: finds the probed node and output. Returns a problem for the player, or null with probeNode and probeOut set.
		private string ResolveProbe(GraphModel graph, string id, string port)
		{
			GraphNode node = graph.Nodes.FirstOrDefault(n => n != null && n.Id == id);
			if (node == null)
				return "Node '" + id + "' is not in the graph.";
			NodeDef def = table.Get(node.Type);
			if (def == null)
				return "Node '" + id + "' has the type '" + node.Type + "', which is not in the node table, so it cannot be probed.";
			if (def.IsOutput || def.Outputs.Count == 0)
				return "Node '" + id + "' is the Output node: it has no value of its own to probe (the preview panel shows it). Probe a node that feeds it.";
			PortDef chosen = port == null ? def.Outputs[0] : def.Outputs.FirstOrDefault(p => string.Equals(p.Name, port, StringComparison.OrdinalIgnoreCase));
			if (chosen == null)
				return "Node '" + id + "' (" + def.DisplayName + ") has no output '" + port + "'. Its outputs: " + string.Join(", ", def.Outputs.Select(p => p.Name)) + ".";
			probeNode = node;
			probeOut = chosen;
			return null;
		}

		// P6k1: what the pixel is in a probe. The template's own epilogue then premultiplies, like the main output.
		private void ProbeTail(List<string> body)
		{
			int width = probeOut.Type == PortType.Dynamic ? widths[probeNode.Id] : PortRules.Components(probeOut.Type);
			string v = probeNode.Id + "_" + probeOut.Name;
			string color;
			string alpha = "1.0";
			switch (width) {
				case 1:
					color = "float3(" + v + ", " + v + ", " + v + ")";
					break;
				case 2:
					color = "float3(" + v + ".x, " + v + ".y, 0.0)";
					break;
				case 3:
					color = v;
					break;
				default:
					color = v + ".xyz";
					alpha = v + ".w";
					break;
			}
			result.ProbePort = probeOut.Name;
			result.ProbeWidth = width;
			body.Add("// probe: " + probeNode.Id + "." + probeOut.Name + " (" + TypeName(width) + ") is the pixel");
			body.Add("float3 outColor = " + color + ";");
			body.Add("float outAlpha = " + alpha + ";");
		}

		// Components of what flows along an edge. Everything upstream is already in 'widths' because the order puts it first.
		private int SourceWidth(GraphEdge edge)
		{
			GraphNode source = nodes[edge.FromNode];
			NodeDef def = table.Get(source.Type);
			if (def == null)
				return 1;
			PortDef port = def.Outputs.FirstOrDefault(p => p.Name == edge.FromPort);
			if (port == null)
				return 1;
			return port.Type == PortType.Dynamic ? widths[source.Id] : PortRules.Components(port.Type);
		}

		// P6g: one output of a Split is one channel of its input: the input's variable swizzled (n3_Out.y), or the input itself when it is a single float
		// (an unconnected Split reads its typed default on every channel). The type checker already refused wires from channels the input does not have.
		private string ChannelExpression(NodeDef def, PortDef port, TokenSet tokens, int width)
		{
			string input = tokens.Values[def.Inputs[0].Name];
			if (width == 1)
				return input;
			int index = Math.Min(def.Outputs.IndexOf(port), 3);
			return Atom(input) + "." + "xyzw"[index];
		}

		private string InputExpression(GraphNode node, NodeDef def, PortDef port, string label)
		{
			int target = port.Type == PortType.Dynamic ? widths[node.Id] : PortRules.Components(port.Type);
			string expression;
			int have;
			if (sorted.Incoming.TryGetValue(node.Id + "." + port.Name, out GraphEdge edge)) {
				GraphNode source = nodes[edge.FromNode];
				if (table.Get(source.Type) == null) {
					expression = "0.0";
					have = 1;
				}
				else {
					expression = source.Id + "_" + edge.FromPort;
					have = SourceWidth(edge);
				}
			}
			else {
				// A default is a scalar on a Dynamic port and as wide as the port otherwise. Whole numbers get a decimal point.
				// P6j: a value typed into the input's box (in.<Port>) takes the place of the table default.
				List<float> typed = portDefaults.Typed(node, port);
				if (typed != null)
					expression = VectorLiteral(typed);
				else
					expression = integerPattern.IsMatch(port.Default) ? port.Default + ".0" : port.Default;
				have = port.Type == PortType.Dynamic ? 1 : PortRules.Components(port.Type);
			}

			if (have == target)
				return expression;
			if (have == 1)
				return "(" + TypeName(target) + ")" + Atom(expression);
			if (have > target)
				return Atom(expression) + "." + "xyzw".Substring(0, target);
			result.Errors.Add(label + " input " + port.Name + " carries a " + TypeName(have) + " but the node works at " + TypeName(target) + ": a vector cannot be widened (no Combine node yet). Feed that node vectors of one width, or scalars.");
			return expression;
		}

		private string Atom(string expression)
		{
			return atomPattern.IsMatch(expression) ? expression : "(" + expression + ")";
		}

		// Property nodes: declares the parameter (or bakes the literal in) and sets the {Param} token. Returns the node's comment tail.
		private string PropertyToken(GraphNode node, NodeDef def, TokenSet tokens, List<string> propertyLines, string label)
		{
			ValueDef nameDef = def.Values.FirstOrDefault(v => v.Key == "name");
			ValueDef valueDef = def.Values.FirstOrDefault(v => v.Key == "value");
			ValueDef exposedDef = def.Values.FirstOrDefault(v => v.Key == "exposed");
			if (nameDef == null || valueDef == null || exposedDef == null || def.Outputs.Count != 1) {
				result.Errors.Add(label + " is marked as a property but does not have name, value and exposed values and one output.");
				tokens.Values["Param"] = "0.0";
				return "";
			}
			string name = Text(node, def, "name");
			List<float> value = Numbers(node, def, "value");
			bool exposed = Numbers(node, def, "exposed")[0] >= 0.5f;
			string literal = VectorLiteral(value);
			string typeName = TypeName(PortRules.Components(def.Outputs[0].Type));
			string shown = " \"" + SafeComment(name) + "\" = " + string.Join(", ", value.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
			if (!exposed) {
				tokens.Values["Param"] = literal;
				return shown + " (baked in)";
			}
			string parameter = "u" + name;
			if (samplerNamePattern.IsMatch(parameter))
				result.Errors.Add(label + " property name '" + name + "' would clash with the texture sampler " + parameter + ".");
			propertyLines.Add(typeName + " " + parameter + " = " + literal + ";");
			result.Parameters.Add(parameter + " (" + typeName + ")");
			result.ParameterInfo.Add(new EmitParameter { Name = parameter, Components = PortRules.Components(def.Outputs[0].Type), Defaults = new List<float>(value) });
			tokens.Values["Param"] = parameter;
			return shown + " -> parameter " + parameter;
		}

		private string ValuesComment(GraphNode node, NodeDef def)
		{
			List<string> parts = new List<string>();
			foreach (ValueDef valueDef in def.Values) {
				string text = valueDef.IsText ? SafeComment(Text(node, def, valueDef.Key)) : string.Join(" ", Numbers(node, def, valueDef.Key).Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
				if (valueDef.Key == "slot" && slotMap.SlotOf.TryGetValue(node.Id, out int effectiveSlot))
					text = effectiveSlot.ToString(CultureInfo.InvariantCulture);
				parts.Add(valueDef.Key + "=" + text);
			}
			// P6j: a number typed into an input that has no wire
			foreach (PortDef port in def.Inputs) {
				List<float> typed = portDefaults.Typed(node, port);
				if (typed != null && !sorted.Incoming.ContainsKey(node.Id + "." + port.Name))
					parts.Add(port.Name + "=" + string.Join(" ", typed.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
			}
			return parts.Count == 0 ? "" : " (" + string.Join(", ", parts) + ")";
		}

		// Fills in the {key} token of one value. A text value is only checked when a template uses it (an unexposed property's name
		// may be any text), and a number that is part of a name (uImage{slot}) must be whole.
		private void AddValueToken(GraphNode node, NodeDef def, ValueDef valueDef, TokenSet tokens)
		{
			if (valueDef.IsText) {
				string text = Text(node, def, valueDef.Key);
				tokens.Values[valueDef.Key] = text;
				if (!NameRules.IsIdentifier(text, true))
					tokens.UnsafeText.Add(valueDef.Key);
				return;
			}
			List<float> numbers = Numbers(node, def, valueDef.Key);
			if (numbers.Count == 1 && numbers[0] == Math.Floor(numbers[0]))
				tokens.Values[valueDef.Key] = ((long)numbers[0]).ToString(CultureInfo.InvariantCulture);
			else {
				if (numbers.Count == 1)
					tokens.Fractional.Add(valueDef.Key);
				tokens.Values[valueDef.Key] = VectorLiteral(numbers);
			}
		}

		private string Substitute(string text, TokenSet tokens, string label)
		{
			return tokenPattern.Replace(text, m => {
				string key = m.Groups[1].Value;
				if (!tokens.Values.TryGetValue(key, out string replacement)) {
					result.Errors.Add(label + ": the node table uses {" + key + "}, which that node does not define.");
					return m.Value;
				}
				if (tokens.UnsafeText.Contains(key))
					result.Errors.Add(label + " value '" + key + "' cannot be used in code (letters, digits and underscore, starting with a letter).");
				bool gluedToName = m.Index > 0 && (char.IsLetterOrDigit(text[m.Index - 1]) || text[m.Index - 1] == '_');
				if (gluedToName && tokens.Fractional.Contains(key))
					result.Errors.Add(label + " value '" + key + "' must be a whole number (it becomes part of a name).");
				return replacement;
			});
		}

		// The node's own value when it has one of the right shape, otherwise the node table's default. The type checker already
		// rejected wrong counts, so the fallback only covers values the node leaves out.
		private List<float> Numbers(GraphNode node, NodeDef def, string key)
		{
			NodeValue value = node.Values.FirstOrDefault(v => v != null && v.Key == key);
			ValueDef valueDef = def.Values.First(v => v.Key == key);
			if (value != null && value.Numbers != null && value.Numbers.Count == valueDef.NumberDefaults.Count)
				return value.Numbers;
			return valueDef.NumberDefaults;
		}

		private string Text(GraphNode node, NodeDef def, string key)
		{
			NodeValue value = node.Values.FirstOrDefault(v => v != null && v.Key == key);
			if (value != null && !string.IsNullOrWhiteSpace(value.Text))
				return value.Text;
			return def.Values.First(v => v.Key == key).TextDefault;
		}

		private string VectorLiteral(List<float> numbers)
		{
			if (numbers.Count == 1)
				return FormatFloat(numbers[0]);
			return "float" + numbers.Count + "(" + string.Join(", ", numbers.Select(FormatFloat)) + ")";
		}

		// Always has a decimal point or an exponent, so it is a float literal in HLSL. Negatives are parenthesized.
		private string FormatFloat(float value)
		{
			string text = value.ToString("R", CultureInfo.InvariantCulture);
			if (text.IndexOf('E') < 0 && text.IndexOf('.') < 0)
				text += ".0";
			return text.StartsWith("-", StringComparison.Ordinal) ? "(" + text + ")" : text;
		}

		private string TypeName(int components)
		{
			return components == 1 ? "float" : "float" + components;
		}

		// Text that ends up after // in the .fx: no line breaks (they would end the comment) and no backslash (a trailing one continues the comment).
		private string SafeComment(string text)
		{
			if (text == null)
				return "";
			char[] chars = text.ToCharArray();
			for (int i = 0; i < chars.Length; i++) {
				if (char.IsControl(chars[i]))
					chars[i] = ' ';
				else if (chars[i] == '\\')
					chars[i] = '/';
			}
			return new string(chars);
		}
	}
}