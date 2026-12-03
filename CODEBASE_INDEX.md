# CODEBASE INDEX - tShader
generated 2026-12-03 | 11 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)
GraphModel(3) DevToolGuard(3) NodeValue(2) ModSourceFinder(2) GraphNode(2) GraphEdge(2) TShaderConfig(1) ShaderHelper(1) GraphValidator(1) GraphJson(1) GraphCheck(1) FxcRunner(1) FxcResult(1)

## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- ModSystem (2): FxcRunner, ShaderWatcher
- Mod (1): tShader
- ModCommand (1): TShaderCommand
- ModConfig (1): TShaderConfig

## Files

### (root)/
**tShader.cs**
  class tShader : Mod

### Common/
**DevToolGuard.cs**
  static class DevToolGuard
    +Allowed:bool[s]

### Core/Compile/
**FxcRunner.cs** uses: DevToolGuard, TShaderConfig
  class FxcResult
    +Ok:bool +MissingFxc:bool +FxPath:string +FxcPath:string +Bytes:byte +Milliseconds:long +Errors:List<string> +Warnings:List<string>
  class FxcRunner : ModSystem
    +InstallCommand:string +FindFxc(out string) +Compile(string) +Report(FxcResult,string)
**ModSourceFinder.cs**
  static class ModSourceFinder
    +Find(Mod)[s]
**ShaderHelper.cs**
  class ShaderHelper
    +Effect:Effect +Loaded:bool +LastError:string +LoadFromBytes(byte,out string) +LoadFromAsset(string,out string) +Unload() +TrySetParameter(string,float) +TrySetParameter(string,bool) +TrySetParameter(string,Vector2) +TrySetParameter(string,Vector3) +TrySetParameter(string,Vector4) +TrySetParameter(string,Color) +TrySetParameter(string,Texture2D) +SetTexture(int,Texture2D) +Apply()
**ShaderWatcher.cs** uses: DevToolGuard, FxcResult, FxcRunner, GraphCheck, ModSourceFinder, ShaderHelper
  class ShaderWatcher : ModSystem
    +Start(string) +Stop() +Unload()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
  class TShaderCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**TShaderConfig.cs**
  class TShaderConfig : ModConfig
    +Mode:ConfigScope[ov] +FxcPath:string

### Core/Graph/
**GraphCheck.cs** uses: DevToolGuard, GraphJson, GraphModel, GraphValidator, ModSourceFinder
  class GraphCheck
    +Run(Mod,string)
**GraphJson.cs** uses: GraphEdge, GraphModel, GraphNode, NodeValue
  class GraphJson
    +ToJson(GraphModel) +FromJson(string,out string) +Load(string,out string) +Save(GraphModel,string,out string)
**GraphModel.cs**
  class GraphModel
    +Version:int +Name:string +Profile:string +Nodes:List<GraphNode> +Edges:List<GraphEdge>
  class GraphNode
    +Id:string +Type:string +X:float +Y:float +Values:List<NodeValue>
  class NodeValue
    +Key:string +Text:string +Numbers:List<float>
  class GraphEdge
    +FromNode:string +FromPort:string +ToNode:string +ToPort:string
**GraphValidator.cs** uses: GraphEdge, GraphModel, GraphNode, NodeValue
  class GraphValidator
    +Validate(GraphModel)

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Templates/: SpriteQuad.fx
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md
- docs/TestGraphs/: bad_structure.json, roundtrip.json
- tools/: patch_engine.ps1
