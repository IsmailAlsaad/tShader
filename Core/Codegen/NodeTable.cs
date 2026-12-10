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
				Info = "A single number. Give it a name and leave Exposed on: the shader then gets a parameter with that name that you can change live in the preview panel and from your mod's code, with no recompile. Turn Exposed off to bake the value into the shader as a constant. Right-click the node and choose Properties to set the range of its slider (this never changes the shader).",
				Values = { TextVal("name", "Value"), NumVal("value", 0, 0, 0), NumVal("exposed", 0, 1, 1), HiddenNum("min", 0), HiddenNum("max", 0) },
				Outputs = { Out("Out", PortType.Float, "{Param}") }
			});
			Add(new NodeDef {
				Type = "Color", DisplayName = "Color", Category = "Input", IsProperty = true,
				Info = "A color with red, green, blue and alpha, each from 0 to 1. Exposed works like on Float: on gives a live parameter (change it with the sliders or the Hex box in the preview panel), off bakes the color in. Plug Out into a Multiply to tint another value.",
				Values = { TextVal("name", "Color"), NumVal("value", 0, 0, 1, 1, 1, 1), NumVal("exposed", 0, 1, 1) },
				Outputs = { Out("Out", PortType.Vec4, "{Param}", "RGBA") }
			});
			// P6f: the first property node that is not a scalar or a color. Exposed it is a float2 parameter (uName), unexposed the pair is baked in.
			Add(new NodeDef {
				Type = "Vector2", DisplayName = "Vector2", Category = "Input", IsProperty = true,
				Info = "Two numbers, X and Y, in one value. Exposed works like on Float: on gives a live parameter (the preview panel shows an X slider and a Y slider, and your mod code gets a Vector2 field), off bakes the pair into the shader. Click the value row to type both numbers, separated by a comma or a space, for example 0.5, 0.5. Plug Out into a two-number input such as Tiling, Offset, Center or the ranges of Remap. Right-click, Properties, opens an X and a Y slider with one Min and Max range for both; the preview panel's sliders use it.",
				Values = { TextVal("name", "Vec"), NumVal("value", 0, 0, 0, 0), NumVal("exposed", 0, 1, 1), HiddenNum("min", 0), HiddenNum("max", 0) },
				Outputs = { Out("Out", PortType.Vec2, "{Param}") }
			});
			Add(new NodeDef {
				Type = "Time", DisplayName = "Time", Category = "Input",
				Info = "Seconds since the shader started, as one float (the game sets it as globalTime). Use it to animate: multiply it first to change the speed, then feed it into Sine, or into the Rotation of Rotate UV.",
				Outputs = { Out("Time", PortType.Float, "globalTime") }
			});
			Add(new NodeDef {
				Type = "UV", DisplayName = "UV", Category = "Input",
				Info = "The position of the pixel being drawn on the sprite, as two numbers from 0 to 1: (0, 0) is the top left corner and (1, 1) the bottom right. Inputs named UV already use it when left unconnected. Run it through Tiling/Offset or Rotate UV before a Texture Sample to move, repeat or spin the texture.",
				Outputs = { Out("Out", PortType.Vec2, "coords", "UV") }
			});
			Add(new NodeDef {
				Type = "TextureSample", DisplayName = "Texture Sample", Category = "Texture", Textures = 1,
				Info = "Reads the color of a texture at the UV you give it (the sprite's own UV when nothing is connected). Slot 0 is the sprite the shader is drawn on; slots 1 to 3 are extra textures loaded from the File you set. RGBA gives the whole color; R, G, B and A give single channels, handy as masks.",
				Inputs = { In("UV", PortType.Vec2, "coords") },
				Values = { TextVal("file", TextureSlots.NoFile), NumVal("slot", 0, 3, 0) },
				Pre = { "float4 {id}_s = tex2D(uImage{slot}, {UV});" },
				Outputs = {
					Out("RGBA", PortType.Vec4, "{id}_s", "RGBA"), Out("R", PortType.Float, "{id}_s.r"), Out("G", PortType.Float, "{id}_s.g"),
					Out("B", PortType.Float, "{id}_s.b"), Out("A", PortType.Float, "{id}_s.a")
				}
			});
			Add(new NodeDef {
				Type = "Add", DisplayName = "Add", Category = "Math", Arithmetic = 1,
				Info = "Adds A and B channel by channel. A single float added to a vector is added to every channel. Use it to brighten a color, shift a gradient or combine two masks.",
				Inputs = { In("A", PortType.Dynamic, "0"), In("B", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "{A} + {B}") }
			});
			Add(new NodeDef {
				Type = "Multiply", DisplayName = "Multiply", Category = "Math", Arithmetic = 1,
				Info = "Multiplies A and B channel by channel. Multiply a color by a float to dim or brighten it, or multiply two masks to keep only the area where both are on.",
				Inputs = { In("A", PortType.Dynamic, "1"), In("B", PortType.Dynamic, "1") },
				Outputs = { Out("Out", PortType.Dynamic, "{A} * {B}") }
			});
			// T is a scalar in the MVP: per-channel blending needs a vector T, which can come later.
			Add(new NodeDef {
				Type = "Lerp", DisplayName = "Lerp", Category = "Math", Arithmetic = 2,
				Info = "Blends from A to B: T = 0 gives A, T = 1 gives B, and in between mixes them. T is a single float and is not clamped, so values outside 0 to 1 push past A or B. Feed T from Sine, Smoothstep or a Texture Sample channel to animate or mask the blend.",
				Inputs = { In("A", PortType.Dynamic, "0"), In("B", PortType.Dynamic, "1"), In("T", PortType.Float, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "lerp({A}, {B}, {T})") }
			});
			// sub + sub + rcp + mul (saturated) + mad + mul + mul = 7 slots.
			Add(new NodeDef {
				Type = "Smoothstep", DisplayName = "Smoothstep", Category = "Math", Arithmetic = 7,
				Info = "A smooth 0 to 1 ramp: In below Edge1 gives 0, above Edge2 gives 1, and between them it eases along an S curve. Use it to soften a hard edge or turn a gradient into a clean mask. Keep Edge1 lower than Edge2.",
				Inputs = { In("Edge1", PortType.Dynamic, "0"), In("Edge2", PortType.Dynamic, "1"), In("In", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "smoothstep({Edge1}, {Edge2}, {In})") }
			});
			Add(new NodeDef {
				Type = "Power", DisplayName = "Power", Category = "Math", Arithmetic = 3,
				Info = "Raises A to the power of B. With B above 1 a 0 to 1 gradient tightens toward its bright end; below 1 it spreads out. Keep A at 0 or higher, because a negative A gives undefined results.",
				Inputs = { In("A", PortType.Dynamic, "1"), In("B", PortType.Dynamic, "1") },
				Outputs = { Out("Out", PortType.Dynamic, "pow({A}, {B})") }
			});
			// P6i: the old Saturate, now with a range. max + min = 2 slots (Saturate was counted 1 because it often folds into the
			// previous instruction as a modifier; clamp(x, 0, 1) is always emitted as written, so a graph pays about 1 slot more per node).
			// Min and Max are scalars, so they apply to every channel of In and no Dynamic width mixing arises.
			Add(new NodeDef {
				Type = "Clamp", DisplayName = "Clamp", Category = "Math", Arithmetic = 2,
				Info = "Limits In to the range from Min to Max: anything below Min becomes Min and anything above Max becomes Max. With the defaults, 0 and 1, it keeps a value inside 0 to 1, so put it after an Add or Multiply that could overshoot, and before the Output so colors stay in range. Min and Max are single floats that apply to every channel. Keep Min below Max. This node was called Saturate before, and old graphs that used it load as Clamp.",
				Inputs = { In("In", PortType.Dynamic, "0"), In("Min", PortType.Float, "0"), In("Max", PortType.Float, "1") },
				Outputs = { Out("Out", PortType.Dynamic, "clamp({In}, {Min}, {Max})") }
			});
			// P6f: Unity's Remap, OutMin + (In - InMin) * (OutMax - OutMin) / (InMax - InMin). The scale is worked out once in {id}_k (sub, sub, rcp, mul = 4 slots),
			// then every channel costs a sub and a mad, counted once: about 5 in all (approximate like every cost). InMin equal to InMax divides by zero and is not guarded.
			Add(new NodeDef {
				Type = "Remap", DisplayName = "Remap", Category = "Math", Arithmetic = 5,
				Info = "Moves a value from one range to another: In = InMin becomes OutMin and In = InMax becomes OutMax, with everything between scaled in step. With the defaults it turns -1 to 1 into 0 to 1, so Sine into Remap gives a wave between 0 and 1 (In 0.5 gives 0.75). The two ranges are two-number inputs, (min, max); wire a Vector2 into them or type them in the boxes. Do not give InMin and InMax the same number, because that divides by zero.",
				Inputs = { In("In", PortType.Dynamic, "0"), In("InMinMax", PortType.Vec2, "float2(-1, 1)"), In("OutMinMax", PortType.Vec2, "float2(0, 1)") },
				Pre = { "float2 {id}_i = {InMinMax};", "float2 {id}_o = {OutMinMax};", "float {id}_k = ({id}_o.y - {id}_o.x) / ({id}_i.y - {id}_i.x);" },
				Outputs = { Out("Out", PortType.Dynamic, "{id}_o.x + ({In} - {id}_i.x) * {id}_k") }
			});
			Add(new NodeDef {
				Type = "Sine", DisplayName = "Sine", Category = "Math", Arithmetic = 8,
				Info = "The sine of In (in radians), a smooth wave between -1 and 1. Time into Sine gives a back and forth motion. To turn the wave into 0 to 1, multiply it by 0.5 and add 0.5. This is one of the more expensive nodes, so use it sparingly.",
				Inputs = { In("In", PortType.Dynamic, "0") },
				Outputs = { Out("Out", PortType.Dynamic, "sin({In})") }
			});
			// Same maths as Unity's Rotate node (radians): rotate around Center with float2x2(c, -s, s, c).
			// sincos 8 + sub 1 + matrix multiply about 3 + add 1.
			Add(new NodeDef {
				Type = "RotateUV", DisplayName = "Rotate UV", Category = "UV", Arithmetic = 13,
				Info = "Spins UV around Center by Rotation, in radians (6.28 is one full turn). Center defaults to the middle of the sprite, (0.5, 0.5). Connect the result to a Texture Sample UV, and feed Time into Rotation (multiply it to set the speed) to make the texture spin.",
				Inputs = { In("UV", PortType.Vec2, "coords"), In("Center", PortType.Vec2, "float2(0.5, 0.5)"), In("Rotation", PortType.Float, "0") },
				Pre = { "float {id}_c = cos({Rotation});", "float {id}_s = sin({Rotation});" },
				Outputs = { Out("Out", PortType.Vec2, "mul({UV} - {Center}, float2x2({id}_c, -{id}_s, {id}_s, {id}_c)) + {Center}", "UV") }
			});
			Add(new NodeDef {
				Type = "TilingOffset", DisplayName = "Tiling/Offset", Category = "UV", Arithmetic = 1,
				Info = "Multiplies UV by Tiling, then adds Offset. Tiling above 1 repeats the texture and below 1 zooms in; Offset slides it sideways or up and down. Connect the result to a Texture Sample UV.",
				Inputs = { In("UV", PortType.Vec2, "coords"), In("Tiling", PortType.Vec2, "float2(1, 1)"), In("Offset", PortType.Vec2, "float2(0, 0)") },
				Outputs = { Out("Out", PortType.Vec2, "{UV} * {Tiling} + {Offset}", "UV") }
			});
			// P6g: one channel per output. The expressions here only document what is emitted: the emitter swizzles the input itself (HlslEmitter.ChannelExpression),
			// because the swizzle depends on the input's width. Costs nothing: a swizzle is free.
			Add(new NodeDef {
				Type = "Split", DisplayName = "Split", Category = "Channel", SplitsInput = true,
				Info = "Splits a value into its channels, one float each. The labels follow what is connected: U and V for a UV, R, G, B and A for a color or a Texture Sample, X, Y, Z and W for other vectors and for a single float, and R, G, B and A with nothing connected (saved graphs and the generated code always call them R, G, B and A). Only the channels the input really has are shown: a Color or Vec4 gives four, a Vec3 three, a Vec2 two and a Float one; with nothing connected all four show and each reads as the typed default. If you connect something narrower, the wires that left the channels that went away are removed (one Ctrl+Z puts them back). Use it to take the red channel as a mask, or the X of a UV on its own.",
				Inputs = { In("In", PortType.Dynamic, "0") },
				Outputs = { Out("R", PortType.Float, "{In}.x"), Out("G", PortType.Float, "{In}.y"), Out("B", PortType.Float, "{In}.z"), Out("A", PortType.Float, "{In}.w") }
			});
			// The template epilogue (outColor * outAlpha) costs 1 slot; the estimator in P2c adds it once.
			Add(new NodeDef {
				Type = "Output", DisplayName = "Output", Category = "Output", IsOutput = true,
				Info = "The end of the graph, and there is only one. Color and Alpha become the pixel the shader draws, and nothing shows unless it is connected here. The shader contract wants premultiplied alpha, so the generated code multiplies Color by Alpha for you.",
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

		private PortDef Out(string name, PortType type, string expr, string family = null)
		{
			return new PortDef { Name = name, Type = type, Expr = expr, Family = family };
		}

		private ValueDef TextVal(string key, string defaultText)
		{
			return new ValueDef { Key = key, IsText = true, TextDefault = defaultText };
		}

		private ValueDef NumVal(string key, float min, float max, params float[] defaults)
		{
			return new ValueDef { Key = key, Min = min, Max = max, NumberDefaults = new List<float>(defaults) };
		}

		// P6e: an editor-only number (not drawn in the node, ignored by GraphSignature)
		private ValueDef HiddenNum(string key, float defaultValue)
		{
			return new ValueDef { Key = key, Hidden = true, NumberDefaults = new List<float> { defaultValue } };
		}
	}
}
