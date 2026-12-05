using System.Collections.Generic;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P2b: the 15 MVP nodes as data. Defaults follow the operation: multiply/power-like inputs default to 1, add-like to 0,
	// colors to white, so an unconnected input never breaks a graph. Costs come from Microsoft's slot tables
	// (sincos 8, pow 3, lrp 2, mad/mul/add/sub/rcp 1, texld 1) and are approximate: P2d compares them with fxc.
	// Not static on purpose (project rule 6): NodeTableSystem owns the one instance.
	public class NodeTable
	{
		private readonly List<NodeDef> defs = new List<NodeDef>();
		private readonly Dictionary<string, NodeDef> byType = new Dictionary<string, NodeDef>();

		public IReadOnlyList<NodeDef> All => defs;

		public NodeDef Get(string type)
		{
			if (type == null)
				return null;
			byType.TryGetValue(type, out NodeDef def);
			return def;
		}

		public NodeTable()
		{
			Add(new NodeDef {
				Type = "Float", DisplayName = "Float", Category = "Input", IsProperty = true,
				Values = { TextVal("name", "Value"), NumVal("value", 0, 0, 0), NumVal("exposed", 0, 1, 1) },
				Outputs = { Out("Out", PortType.Float, "{Param}") }
			});
			Add(new NodeDef {
				Type = "Color", DisplayName = "Color", Category = "Input", IsProperty = true,
				Values = { TextVal("name", "Color"), NumVal("value", 0, 0, 1, 1, 1, 1), NumVal("exposed", 0, 1, 1) },
				Outputs = { Out("Out", PortType.Vec4, "{Param}") }
			});
			Add(new NodeDef {
				Type = "Time", DisplayName = "Time", Category = "Input",
				Outputs = { Out("Time", PortType.Float, "globalTime") }
			});
			Add(new NodeDef {
				Type = "UV", DisplayName = "UV", Category = "Input",
				Outputs = { Out("Out", PortType.Vec2, "coords") }
			});
			Add(new NodeDef {
				Type = "TextureSample", DisplayName = "Texture Sample", Category = "Texture", Textures = 1,
				Inputs = { In("UV", PortType.Vec2, "coords") },
				Values = { TextVal("file", TextureSlots.NoFile), NumVal("slot", 0, 3, 0) },
				Pre = { "float4 {id}_s = tex2D(uImage{slot}, {UV});" },
				Outputs = {
					Out("RGBA", PortType.Vec4, "{id}_s"), Out("R", PortType.Float, "{id}_s.r"), Out("G", PortType.Float, "{id}_s.g"),
					Out("B", PortType.Float, "{id}_s.b"), Out("A", PortType.Float, "{id}_s.a")
				}
			});
			Add(new NodeDef {
				Type = "Add", DisplayName = "Add", Category = "Math", Arithmetic = 1,
				Inputs = { In("A", PortType.Dynamic, "0"), In("B", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "{A} + {B}") }
			});
			Add(new NodeDef {
				Type = "Multiply", DisplayName = "Multiply", Category = "Math", Arithmetic = 1,
				Inputs = { In("A", PortType.Dynamic, "1"), In("B", PortType.Dynamic, "1") },
				Outputs = { Out("Out", PortType.Dynamic, "{A} * {B}") }
			});
			// T is a scalar in the MVP: per-channel blending needs a vector T, which can come later.
			Add(new NodeDef {
				Type = "Lerp", DisplayName = "Lerp", Category = "Math", Arithmetic = 2,
				Inputs = { In("A", PortType.Dynamic, "0"), In("B", PortType.Dynamic, "1"), In("T", PortType.Float, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "lerp({A}, {B}, {T})") }
			});
			// sub + sub + rcp + mul (saturated) + mad + mul + mul = 7 slots.
			Add(new NodeDef {
				Type = "Smoothstep", DisplayName = "Smoothstep", Category = "Math", Arithmetic = 7,
				Inputs = { In("Edge1", PortType.Dynamic, "0"), In("Edge2", PortType.Dynamic, "1"), In("In", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "smoothstep({Edge1}, {Edge2}, {In})") }
			});
			Add(new NodeDef {
				Type = "Power", DisplayName = "Power", Category = "Math", Arithmetic = 3,
				Inputs = { In("A", PortType.Dynamic, "1"), In("B", PortType.Dynamic, "1") },
				Outputs = { Out("Out", PortType.Dynamic, "pow({A}, {B})") }
			});
			// Often folds into the previous instruction as a modifier, so 1 is an upper estimate.
			Add(new NodeDef {
				Type = "Saturate", DisplayName = "Saturate", Category = "Math", Arithmetic = 1,
				Inputs = { In("In", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "saturate({In})") }
			});
			Add(new NodeDef {
				Type = "Sine", DisplayName = "Sine", Category = "Math", Arithmetic = 8,
				Inputs = { In("In", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "sin({In})") }
			});
			// Same maths as Unity's Rotate node (radians): rotate around Center with float2x2(c, -s, s, c).
			// sincos 8 + sub 1 + matrix multiply about 3 + add 1.
			Add(new NodeDef {
				Type = "RotateUV", DisplayName = "Rotate UV", Category = "UV", Arithmetic = 13,
				Inputs = { In("UV", PortType.Vec2, "coords"), In("Center", PortType.Vec2, "float2(0.5, 0.5)"), In("Rotation", PortType.Float, "0") },
				Pre = { "float {id}_c = cos({Rotation});", "float {id}_s = sin({Rotation});" },
				Outputs = { Out("Out", PortType.Vec2, "mul({UV} - {Center}, float2x2({id}_c, -{id}_s, {id}_s, {id}_c)) + {Center}") }
			});
			Add(new NodeDef {
				Type = "TilingOffset", DisplayName = "Tiling/Offset", Category = "UV", Arithmetic = 1,
				Inputs = { In("UV", PortType.Vec2, "coords"), In("Tiling", PortType.Vec2, "float2(1, 1)"), In("Offset", PortType.Vec2, "float2(0, 0)") },
				Outputs = { Out("Out", PortType.Vec2, "{UV} * {Tiling} + {Offset}") }
			});
			// The template epilogue (outColor * outAlpha) costs 1 slot; the estimator in P2c adds it once.
			Add(new NodeDef {
				Type = "Output", DisplayName = "Output", Category = "Output", IsOutput = true,
				Inputs = { In("Color", PortType.Vec3, "float3(1, 1, 1)"), In("Alpha", PortType.Float, "1") },
				Pre = { "float3 outColor = {Color};", "float outAlpha = {Alpha};" }
			});
		}

		private void Add(NodeDef def)
		{
			defs.Add(def);
			if (def.Type != null)
				byType.TryAdd(def.Type, def);
		}

		private PortDef In(string name, PortType type, string defaultExpr)
		{
			return new PortDef { Name = name, Type = type, Default = defaultExpr };
		}

		private PortDef Out(string name, PortType type, string expr)
		{
			return new PortDef { Name = name, Type = type, Expr = expr };
		}

		private ValueDef TextVal(string key, string defaultText)
		{
			return new ValueDef { Key = key, IsText = true, TextDefault = defaultText };
		}

		private ValueDef NumVal(string key, float min, float max, params float[] defaults)
		{
			return new ValueDef { Key = key, Min = min, Max = max, NumberDefaults = new List<float>(defaults) };
		}
	}
}
