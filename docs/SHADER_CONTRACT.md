# tShader Shader Contract v1.2

Locked in P0c. Generated shaders in other mods rely on this: change it only through a roadmap patch. Based on what P0b proved in game and on Luminance's conventions (study only, no dependency).

## Compile
- Command: `fxc.exe /T fx_2_0 file.fx /Fo file.fxc`. The `.fxc` is what ships; `.fx` sources are excluded from the mod (`buildIgnore`).
- Run fxc with full paths or from the project folder. Warning X4717 ("Effects deprecated for D3DCompiler_47") is expected.
- `.fx` files are written WITHOUT a BOM (fxc fails with X3000 at line 1, column 1). Applies to the patch engine and to the P2 generator.
- Pixel profile: `ps_3_0` by default. Strict mode switches the `PS_PROFILE` define to `ps_2_0` (about 64 arithmetic instructions, no real loops).
- fxc is never bundled. It comes from the Windows SDK (see ROADMAP, P0 findings).

## Sprite template (`Assets/Templates/SpriteQuad.fx`)
- `sampler uImage0 : register(s0)` is the sprite texture.
- Pixel shader `PixelShaderFunction(float4 baseColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0`.
- Output is premultiplied alpha: the template epilogue returns `float4(outColor * outAlpha, outAlpha)`.
- The generated body must define `float3 outColor` and `float outAlpha`. The graph's Output node maps to these two.
- Technique `Technique1`, pass `AutoloadPass` (keeps the output usable with Luminance's autoloader).
- Only a pixel shader; no vertex shader (proven to draw through SpriteBatch in P0b).
- UVs are what the game gives (origin top-left, V grows downward). There is no Y flip anywhere: neither the template nor the node table flips, and a UV node outputs `coords` unchanged. A Unity graph that relies on V = 0 at the bottom needs `1 - V` when ported. (Decided in P2b.)

### Template markers (replaced by the generator)
- `#define PS_PROFILE ps_3_0`: profile line.
- `// @@SAMPLERS@@`: extra texture samplers.
- `// @@PROPERTIES@@`: graph property parameters.
- `// @@BODY_BEGIN@@` ... `// @@BODY_END@@`: everything between is replaced by the node code (one commented line per node). Unreplaced, the template compiles and draws the sprite times the vertex color.

## Parameters (set from C# by name; setting a missing parameter must be a silent no-op)
| Name | Type | Meaning |
| --- | --- | --- |
| `globalTime` | float | Seconds: `Main.timeForVisualEffects / 60`. Set automatically by `ShaderHelper`. |
| `textureSizeN` | float2 | Pixel size of the texture in slot N. Set automatically with the texture. |
| `uImage1` .. `uImage3` | sampler | Extra textures in slots s1..s3 (MVP limit: 3 extra). |
| `u<Name>` | float / float2 / float4 | One per graph property. Property "Tint" becomes `uTint`. Color properties are float4. Vector2 properties (v1.2, additive) are float2 and become a `Vector2` field in the exported stub. |

## Embedded graph (v1.1, P5a)
- Every generated `.fx` ends with the graph it came from, as comment lines: a note, `// @@TSHADER_GRAPH_BEGIN@@`, the canonical graph JSON (each line after `// `), `// @@TSHADER_GRAPH_END@@`. Comment lines only, so the shader depends on nothing and fxc ignores them. The Import button (P5c) reads it back; a file without the block cannot be imported.
- The block also marks a file as tShader's: Export never overwrites an `.fx` without it.
- Texture `file` values are stored as the graph has them: relative to the tShader source folder when the file is inside it, otherwise the full path on the machine that exported.

## Exported files (v1.1, P5a)
- Export writes three files into the target mod, under `ExportSubfolder` (default `Assets\Shaders`): `<Name>.fx` (no BOM, LF), `<Name>.fxc` (the compiled effect, the only one that ships) and `<Name>Shader.cs` (the C# stub, BOM and CRLF).
- The target mod's `build.txt` needs `*.fx` in `buildIgnore`; Export warns when it is missing.
- The stub is a plain instance class in `StubNamespace` (default `<ModName>.Shaders`): one public field per exposed parameter (first letter capital, default = the graph's value), `Load()` (`ModContent.RequestIfExists<Effect>("<Mod>/<subfolder>/<Name>", ..., ImmediateLoad)`), `SetTexture(slot, texture)` for slots 1 to 3, `Apply()` (sets `globalTime`, the parameters and the textures, skips any the shader lacks, applies the first pass) and `Effect`. It starts with `// @@TSHADER_STUB@@`, which marks it as tShader's. It never references tShader.

## Not in v1
Primitive-trail and screen-filter templates, vertex-stage nodes, scene nodes. They get their own contract section when their phase starts.