# CODEBASE INDEX - tShader
generated 2026-12-03 | 18 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)
PortType(4) NodeTable(4) GraphModel(4) ValueDef(3) PortDef(3) NodeValue(3) NodeDef(3) NameRules(3) GraphNode(3) GraphEdge(3) DevToolGuard(3) NodeTableSystem(2) ModSourceFinder(2) TypeCheckResult(1) TShaderConfig(1) ShaderHelper(1) PortRules(1) NodeTableCheck(1) GraphValidator(1) GraphTypeChecker(1)

## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- ModSystem (3): FxcRunner, NodeTableSystem, ShaderWatcher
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
**NameRules.cs**
  static class NameRules
    +IsIdentifier(string,bool)[s]

### Core/Codegen/
**GraphTypeChecker.cs** uses: GraphEdge, GraphModel, GraphNode, NameRules, NodeDef, NodeTable, NodeValue, PortDef, PortRules, PortType, ValueDef
  class TypeCheckResult
    +Errors:List<string> +Warnings:List<string>
  class GraphTypeChecker
    +Check(GraphModel,NodeTable)
**NodeDef.cs** uses: PortType
  class PortDef
    +Name:string +Type:PortType +Default:string +Expr:string
  class ValueDef
    +Key:string +IsText:bool +TextDefault:string +NumberDefaults:List<float> +Min:float +Max:float
  class NodeDef
    +Type:string +DisplayName:string +Category:string +Inputs:List<PortDef> +Outputs:List<PortDef> +Values:List<ValueDef> +Pre:List<string> +IsProperty:bool +IsOutput:bool +Arithmetic:int +Textures:int
**NodeTable.cs** uses: NodeDef, PortDef, PortType, ValueDef
  class NodeTable
    +All:IReadOnlyList<NodeDef> +Get(string)
**NodeTableCheck.cs** uses: NameRules, NodeDef, NodeTable, PortDef, PortType, ValueDef
  class NodeTableCheck
    +Check(NodeTable)
**NodeTableSystem.cs** uses: NodeTable, NodeTableCheck
  class NodeTableSystem : ModSystem
    +Table:NodeTable +Load()[ov] +Unload()[ov] +Describe()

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
**ShaderWatcher.cs** uses: DevToolGuard, FxcResult, FxcRunner, GraphCheck, ModSourceFinder, NodeTableSystem, ShaderHelper
  class ShaderWatcher : ModSystem
    +Start(string) +Stop() +Unload()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
  class TShaderCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**TShaderConfig.cs**
  class TShaderConfig : ModConfig
    +Mode:ConfigScope[ov] +FxcPath:string

### Core/Graph/
**GraphCheck.cs** uses: DevToolGuard, GraphJson, GraphModel, GraphTypeChecker, GraphValidator, ModSourceFinder, NodeTable, NodeTableSystem, TypeCheckResult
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
**GraphValidator.cs** uses: GraphEdge, GraphModel, GraphNode, NameRules, NodeValue
  class GraphValidator
    +Validate(GraphModel)
**PortType.cs**
  enum PortType
    {Float, Vec2, Vec3, Vec4, Dynamic}
  static class PortRules
    +Components(PortType)[s] +Widest(PortType,PortType)[s] +CanConnect(PortType,PortType)[s]

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Templates/: SpriteQuad.fx
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md
- docs/TestGraphs/: bad_structure.json, bad_types.json, roundtrip.json, types_ok.json
- tools/: patch_engine.ps1
