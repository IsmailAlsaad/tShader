using System.Collections.Generic;
using System.Linq;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P2b: sanity checks on the node table itself, run once at load. Catches a typo in an entry (a token that names no port,
	// a Dynamic output with nothing to resolve from, a duplicate type) before a graph ever hits it. One line per problem.
	public class NodeTableCheck
	{
		private readonly PortDefaults portDefaults = new PortDefaults();

		public List<string> Check(NodeTable table)
		{
			List<string> problems = new List<string>();
			HashSet<string> types = new HashSet<string>();
			int outputNodes = 0;
			foreach (NodeDef def in table.All) {
				string label = "Node type '" + def.Type + "'";
				if (!NameRules.IsIdentifier(def.Type, false)) {
					problems.Add("A node type has an invalid name '" + def.Type + "' (letters and digits only).");
					continue;
				}
				if (!types.Add(def.Type))
					problems.Add(label + " is defined twice.");
				if (string.IsNullOrWhiteSpace(def.DisplayName) || string.IsNullOrWhiteSpace(def.Category))
					problems.Add(label + " needs a display name and a category.");
				if (def.Arithmetic < 0 || def.Textures < 0)
					problems.Add(label + " has a negative cost.");
				if (def.IsOutput)
					outputNodes++;
				if (def.IsOutput && def.Outputs.Count > 0)
					problems.Add(label + " is the Output node but has outputs.");
				if (def.IsOutput && def.IsProperty)
					problems.Add(label + " cannot be both the Output node and a property node.");

				HashSet<string> tokens = CheckPortsAndValues(def, label, problems);
				if (def.Outputs.Any(p => p.Type == PortType.Dynamic) && !def.Inputs.Any(p => p.Type == PortType.Dynamic))
					problems.Add(label + " has a Dynamic output but no Dynamic input to take its width from.");
				if (def.IsProperty)
					CheckPropertyShape(def, label, problems);
				if (def.SplitsInput)
					CheckSplitShape(def, label, problems);

				foreach (string line in def.Pre)
					CheckTemplate(line, def, tokens, label + " Pre", problems);
				foreach (PortDef port in def.Outputs) {
					if (port.Family != null && (port.Type == PortType.Dynamic || port.Family.Length < PortRules.Components(port.Type) || port.Family.Length > 4 || !port.Family.All(char.IsLetter)))
						problems.Add(label + " output '" + port.Name + "' has a naming family that does not fit its type (one letter per channel, at most four, none on a Dynamic output).");
					if (string.IsNullOrWhiteSpace(port.Expr))
						problems.Add(label + " output '" + port.Name + "' has no expression.");
					else
						CheckTemplate(port.Expr, def, tokens, label + " output '" + port.Name + "'", problems);
				}
			}
			if (outputNodes != 1)
				problems.Add("The table must have exactly one Output node, found " + outputNodes + ".");
			return problems;
		}

		// Returns the set of tokens a template of this node may use.
		private HashSet<string> CheckPortsAndValues(NodeDef def, string label, List<string> problems)
		{
			HashSet<string> tokens = new HashSet<string> { "id" };
			if (def.IsProperty)
				tokens.Add("Param");

			HashSet<string> inputNames = new HashSet<string>();
			foreach (PortDef port in def.Inputs) {
				if (!NameRules.IsIdentifier(port.Name, false))
					problems.Add(label + " has an input with an invalid name '" + port.Name + "'.");
				else if (!inputNames.Add(port.Name))
					problems.Add(label + " has two inputs named '" + port.Name + "'.");
				else if (port.Name == "id" || port.Name == "Param")
					problems.Add(label + " has an input named '" + port.Name + "', which is a reserved token.");
				else
					tokens.Add(port.Name);
				if (string.IsNullOrWhiteSpace(port.Default) || port.Default.Contains("{") || port.Default.Contains("}"))
					problems.Add(label + " input '" + port.Name + "' needs a default HLSL expression without tokens.");
			// P6j: a default that is a number (or floatN of numbers) must have one number per component, because the editor shows it in a box
			if (portDefaults.TryLiteral(port, out List<float> literal) && literal.Count != PortRules.Components(port.Type))
				problems.Add(label + " input '" + port.Name + "' has a default with " + literal.Count + " number(s) but the port is " + port.Type + ".");
			}

			HashSet<string> outputNames = new HashSet<string>();
			foreach (PortDef port in def.Outputs) {
				if (!NameRules.IsIdentifier(port.Name, false))
					problems.Add(label + " has an output with an invalid name '" + port.Name + "'.");
				else if (!outputNames.Add(port.Name))
					problems.Add(label + " has two outputs named '" + port.Name + "'.");
			}

			HashSet<string> keys = new HashSet<string>();
			foreach (ValueDef value in def.Values) {
				if (!NameRules.IsIdentifier(value.Key, false)) {
					problems.Add(label + " has a value with an invalid key '" + value.Key + "'.");
					continue;
				}
				if (!keys.Add(value.Key) || inputNames.Contains(value.Key) || value.Key == "id" || value.Key == "Param") {
					problems.Add(label + " value key '" + value.Key + "' collides with another key, an input or a reserved token.");
					continue;
				}
				tokens.Add(value.Key);
				if (value.IsText) {
					if (string.IsNullOrWhiteSpace(value.TextDefault))
						problems.Add(label + " text value '" + value.Key + "' needs a default.");
				}
				else {
					if (value.NumberDefaults.Count < 1)
						problems.Add(label + " number value '" + value.Key + "' needs at least one default.");
					if (value.Max > value.Min && value.NumberDefaults.Any(n => n < value.Min || n > value.Max))
						problems.Add(label + " number value '" + value.Key + "' has a default outside its range.");
				}
			}
			return tokens;
		}

		private void CheckPropertyShape(NodeDef def, string label, List<string> problems)
		{
			ValueDef name = def.Values.FirstOrDefault(v => v.Key == "name");
			ValueDef value = def.Values.FirstOrDefault(v => v.Key == "value");
			ValueDef exposed = def.Values.FirstOrDefault(v => v.Key == "exposed");
			if (name == null || !name.IsText || value == null || value.IsText || exposed == null || exposed.IsText || exposed.NumberDefaults.Count != 1)
				problems.Add(label + " is a property node and needs values 'name' (text), 'value' (numbers) and 'exposed' (one number).");
			if (def.Outputs.Count != 1)
				problems.Add(label + " is a property node and needs exactly one output.");
		}

		// P6g: a node whose outputs follow its input's width has exactly one input (Dynamic) and one to four Float outputs, the channels in order.
		private void CheckSplitShape(NodeDef def, string label, List<string> problems)
		{
			if (def.Inputs.Count != 1 || def.Inputs[0].Type != PortType.Dynamic)
				problems.Add(label + " splits its input, so it needs exactly one input and that input must be Dynamic.");
			if (def.Outputs.Count < 1 || def.Outputs.Count > 4 || def.Outputs.Any(p => p.Type != PortType.Float))
				problems.Add(label + " splits its input, so it needs one to four Float outputs (the channels, in order).");
			if (def.IsProperty || def.IsOutput || def.Pre.Count > 0)
				problems.Add(label + " splits its input, so it cannot be a property node, the Output node or have Pre lines.");
		}

		// Every {token} must be a known token and every brace must pair up.
		private void CheckTemplate(string template, NodeDef def, HashSet<string> tokens, string context, List<string> problems)
		{
			int i = 0;
			while (i < template.Length) {
				char c = template[i];
				if (c == '}') {
					problems.Add(context + ": stray '}' in \"" + template + "\".");
					return;
				}
				if (c != '{') {
					i++;
					continue;
				}
				int close = template.IndexOf('}', i + 1);
				if (close < 0 || template.IndexOf('{', i + 1, close - i - 1) >= 0) {
					problems.Add(context + ": unmatched '{' in \"" + template + "\".");
					return;
				}
				string token = template.Substring(i + 1, close - i - 1);
				if (!tokens.Contains(token))
					problems.Add(context + ": token {" + token + "} is not an input, a value, {id}" + (def.IsProperty ? " or {Param}" : "") + ".");
				i = close + 1;
			}
		}
	}
}
