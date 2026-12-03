# CODEBASE INDEX - tShader
generated 2026-12-03 | 29 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)
GraphModel(10) NodeTable(9) NodeDef(9) GraphNode(8) NodeValue(6) DevToolGuard(6) ValueDef(5) PortType(5) PortDef(5) GraphEdge(5) NodeTableSystem(4) NameRules(4) ShaderWatcher(3) ShaderHelper(3) PortRules(3) ModSourceFinder(3) GraphLoader(3) GraphLoadResult(3) TypeCheckResult(2) PreviewSystem(2)

## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- ModSystem (4): FxcRunner, NodeTableSystem, PreviewSystem, ShaderWatcher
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
**GraphGen.cs** uses: DevToolGuard, EmitResult, GraphLoadResult, GraphLoader, GraphModel, HlslEmitter, NodeTable, NodeTableSystem, ShaderWatcher
  class GenOutcome
    +Error:string +Emitted:EmitResult +FileName:string +Unchanged:bool +Summary:string +WarningsText:string
  class GraphGen
    +Run(Mod,string) +Generate(Mod,GraphModel,string,string)
**GraphSignature.cs** uses: GraphModel, GraphNode, NodeDef, NodeTable, NodeValue, NodeValueReader
  class GraphSignature
    +Of(GraphModel,NodeTable)
**GraphSorter.cs** uses: GraphEdge, GraphModel, GraphNode, NodeDef, NodeTable, PortDef
  class SortResult
    +Order:List<GraphNode> +Output:GraphNode +Incoming:Dictionary<string, GraphEdge> +Errors:List<string> +Warnings:List<string>
  class GraphSorter
    +Sort(GraphModel,NodeTable)
    class Frame
      +Node:GraphNode +Def:NodeDef +Next:int
**GraphTypeChecker.cs** uses: GraphEdge, GraphModel, GraphNode, NameRules, NodeDef, NodeTable, NodeValue, PortDef, PortRules, PortType, ValueDef
  class TypeCheckResult
    +Errors:List<string> +Warnings:List<string>
  class GraphTypeChecker
    +Check(GraphModel,NodeTable)
**HlslEmitter.cs** uses: GraphEdge, GraphModel, GraphNode, GraphSorter, GraphTypeChecker, GraphValidator, InstructionEstimate, NameRules, NodeDef, NodeTable, NodeValue, PortDef, PortRules, PortType, SortResult, TypeCheckResult, ValueDef
  class EmitResult
    +Hlsl:string +Ok:bool +Errors:List<string> +Warnings:List<string> +Parameters:List<string> +Slots:List<int> +NodesEmitted:int +Estimate:InstructionEstimate
  class TokenSet
    +Values:Dictionary<string, string> +Fractional:HashSet<string> +UnsafeText:HashSet<string>
  class HlslEmitter
    +Emit(GraphModel,NodeTable,string)
**InstructionEstimate.cs** uses: NodeDef
  class InstructionEstimate
    +Arithmetic:int +Textures:int +Ps20Arithmetic:int +Ps20Textures:int +Ps30Slots:int +Add(NodeDef) +AddEpilogue() +Check(string) +Describe()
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
**NodeValueReader.cs** uses: GraphNode, NodeDef, NodeValue, ValueDef
  class NodeValueReader
    +Text(GraphNode,NodeDef,string) +Numbers(GraphNode,NodeDef,string) +Exposed(GraphNode,NodeDef) +SetNumbers(GraphNode,string,List<float>)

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
    +Effect:Effect +Loaded:bool +LastError:string +LoadFromBytes(byte,out string) +LoadFromAsset(string,out string) +Unload() +ClearValues() +TrySetParameter(string,float) +TrySetParameter(string,bool) +TrySetParameter(string,Vector2) +TrySetParameter(string,Vector3) +TrySetParameter(string,Vector4) +TrySetParameter(string,Color) +TrySetParameter(string,Texture2D) +SetTexture(int,Texture2D) +Apply()
**ShaderWatcher.cs** uses: DevToolGuard, FxcResult, FxcRunner, GraphCheck, GraphGen, ModSourceFinder, NodeTableSystem, PreviewSystem, ShaderHelper
  class ShaderWatcher : ModSystem
    +Helper:ShaderHelper +WatchedFx:string +Label:string +Status:string +Start(string) +Stop() +Unload()[ov]
  class TShaderCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**TShaderConfig.cs**
  class TShaderConfig : ModConfig
    +Mode:ConfigScope[ov] +FxcPath:string

### Core/Graph/
**GraphCheck.cs** uses: DevToolGuard, GraphJson, GraphLoadResult, GraphLoader, GraphModel, GraphTypeChecker, GraphValidator, NodeTable, NodeTableSystem, TypeCheckResult
  class GraphCheck
    +Run(Mod,string)
**GraphJson.cs** uses: GraphEdge, GraphModel, GraphNode, NodeValue
  class GraphJson
    +ToJson(GraphModel) +FromJson(string,out string) +Load(string,out string) +Save(GraphModel,string,out string)
**GraphLoader.cs** uses: GraphJson, GraphModel, ModSourceFinder
  class GraphLoadResult
    +Error:string +Graph:GraphModel +Root:string +FullPath:string +Raw:string
  class GraphLoader
    +Load(Mod,string,string)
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

### Preview/
**PreviewPanel.cs** uses: DevToolGuard, PreviewParam, PreviewSystem, ShaderHelper, ShaderWatcher
  class PreviewPanel
    +Draw(PreviewSystem,SpriteBatch)
**PreviewParam.cs**
  class PreviewParam
    +NodeId:string +Label:string +Parameter:string +IsColor:bool +Value:float +Min:float +Max:float
**PreviewSystem.cs** uses: DevToolGuard, GenOutcome, GraphGen, GraphLoadResult, GraphLoader, GraphModel, GraphNode, GraphSignature, ModSourceFinder, NodeDef, NodeTable, NodeTableSystem, NodeValueReader, PortRules, PreviewPanel, PreviewParam, PreviewTextures, ShaderHelper, ShaderWatcher
  class PreviewSystem : ModSystem
    +Visible:bool +Graph:GraphModel +Params:List<PreviewParam> +Slots:List<int> +Additive:bool +BlackBackdrop:bool +Message:string +Show() +Hide() +RunCommand(string) +Detach() +CheckAttached(ShaderWatcher) +SetValue(PreviewParam,int,float) +SlotLabel(int) +TextureFor(int) +CycleTexture(int) +ApplyTextures(ShaderHelper) +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov] +Unload()[ov]
**PreviewTextures.cs**
  class PreviewTextures
    +Names:string +Has(string) +Get(string) +LoadFile(string,out string) +Dispose()

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Generated/: dissolve.fx, dissolve_noise.fx, kitchen_sink.fx, missing_input.fx, over_budget.fx, types_ok.fx; dissolve.fxc, dissolve_noise.fxc, kitchen_sink.fxc, missing_input.fxc, over_budget.fxc, types_ok.fxc; kitchen_sink.lst, over_budget.lst
- Assets/Templates/: SpriteQuad.fx
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md
- docs/TestGraphs/: bad_structure.json, bad_types.json, cycle.json, dissolve.json, dissolve_noise.json, kitchen_sink.json, missing_input.json, mixed_width.json, over_budget.json, roundtrip.json, two_outputs.json, types_ok.json, unsupported_node.json
- tools/: patch_engine.ps1
