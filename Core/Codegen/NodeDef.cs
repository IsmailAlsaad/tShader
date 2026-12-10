using System.Collections.Generic;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P2b: one entry of the node table. Pure data, so adding a node is one entry in NodeTable plus a test graph.
	// HLSL text in Pre and in output Expr may contain these tokens (the emitter in P2c fills them in):
	//   {PortName}  an input port: the connected output's variable, or the port's Default, cast to the port's width
	//   {id}        the node id, for temporaries such as {id}_s
	//   {key}       a value on the node, for example {slot}
	//   {Param}     property nodes only: u<Name> when exposed, otherwise the value baked in as a literal
	public class PortDef
	{
		public string Name { get; set; }
		public PortType Type { get; set; }
		// Inputs only: HLSL expression used when nothing is connected (no tokens). May name the pixel-shader input, for example "coords".
		public string Default { get; set; }
		// Outputs only: HLSL expression template for this output.
		public string Expr { get; set; }
		// P6n (outputs only, optional): how the channels of this output are named when a Split shows them, one letter per channel in order ("UV", "RGBA"). Null means X, Y, Z, W.
		// Only the label drawn on the Split changes: wires, saved graphs and the HLSL keep the Split's stored output names (R, G, B, A).
		public string Family { get; set; }
	}

	// A literal stored on the node itself (a property name, a slot number, a color).
	public class ValueDef
	{
		public string Key { get; set; }
		public bool IsText { get; set; }
		public string TextDefault { get; set; }
		public List<float> NumberDefaults { get; set; } = new List<float>();
		// A range is enforced only when Max > Min.
		public float Min { get; set; }
		public float Max { get; set; }
		// P6e: editor-only data (a Float's slider range): not drawn as a row in the node and not part of GraphSignature, so changing it never
		// turns Compile orange. Hidden values must be listed after the shown ones (the row index of a shown value is its index in Values).
		public bool Hidden { get; set; }
	}

	public class NodeDef
	{
		// Key used in graph JSON: letters and digits, no spaces.
		public string Type { get; set; }
		public string DisplayName { get; set; }
		public string Category { get; set; }
		// P6d2: what the node does and how to use it, a short paragraph shown by Info in the node's right-click menu (plain ASCII, no quotes).
		public string Info { get; set; }
		public List<PortDef> Inputs { get; } = new List<PortDef>();
		public List<PortDef> Outputs { get; } = new List<PortDef>();
		public List<ValueDef> Values { get; } = new List<ValueDef>();
		// Statement templates emitted before the outputs are declared.
		public List<string> Pre { get; } = new List<string>();
		// Float and Color nodes: keys name / value / exposed, one output, {Param} token.
		public bool IsProperty { get; set; }
		// The single sink node: no outputs, its Pre lines define outColor and outAlpha.
		public bool IsOutput { get; set; }
		// P6g (Split): the node has one Dynamic input and its outputs are the channels of that input, in order. Only as many outputs are live as the
		// input has components (Vec4 four, Vec3 three, Vec2 two, Float one); an unconnected input keeps all of them. See SplitWidths.
		public bool SplitsInput { get; set; }
		// Approximate cost in instruction slots (see the P2 notes in docs/ROADMAP.md).
		public int Arithmetic { get; set; }
		public int Textures { get; set; }
		// P6e: how many values are drawn as rows in the node (all but the Hidden ones)
		public int ShownValues {
			get {
				int count = 0;
				foreach (ValueDef value in Values) {
					if (!value.Hidden)
						count++;
				}
				return count;
			}
		}
	}
}
