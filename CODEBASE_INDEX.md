# CODEBASE INDEX - tShader
generated 2026-12-10 | 57 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)
GraphModel(22) GraphNode(21) NodeDef(19) NodeTable(18) DevToolGuard(11) NodeValue(10) PortType(9) PortRules(9) PortDef(9) GraphEdge(9) ValueDef(8) UiDraw(8) NodeValueReader(8) EditorControls(7) UiSoundKind(6) UiSound(6) TextInputResult(6) NodeTableSystem(6) NameRules(6) GraphJson(6)

## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- ModSystem (8): EditorSystem, FxcRunner, NodeTableSystem, PreviewSystem, ShaderWatcher, ThumbnailSystem, UiOcclusion, UiSound
- Mod (1): tShader
- ModCommand (1): TShaderCommand
- ModConfig (1): TShaderConfig

## Files

### (root)/
**tShader.cs**
  class tShader : Mod

### Common/
**CrashGuard.cs**
  class CrashGuard
    +ThrowFrames:int +Failures:int +Tripped:bool +LastError:string +Reset() +RunFrame(Mod,SpriteBatch,Action,Action<string>,Action) +Safe(Mod,Action)
**DevToolGuard.cs**
  static class DevToolGuard
    +Allowed:bool[s]
**HexColor.cs**
  class HexColor
    +Format(float) +TryParse(string,float,out float)
**NameRules.cs**
  static class NameRules
    +IsIdentifier(string,bool)[s]
**UiDraw.cs** uses: UiSound, UiSoundKind
  static class UiDraw
    +Fill(SpriteBatch,Rectangle,Color)[s] +FillF(SpriteBatch,Vector2,Vector2,Color)[s] +Line(SpriteBatch,Vector2,Vector2,float,Color)[s] +Text(SpriteBatch,string,Vector2,Color,float)[s] +TextWidth(string,float)[s] +Fit(string,float,int)[s] +Wrap(string,float,int)[s] +Button(SpriteBatch,Rectangle,string,Vector2,bool,Color?)[s]
**UiOcclusion.cs**
  class UiOcclusion : ModSystem
    +Mark() +Captured:bool +SetPreviewRect(Rectangle) +PreviewCovers(Vector2) +PostUpdateInput()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
**UiSound.cs** uses: DevToolGuard, TShaderConfig
  enum UiSoundKind
    {Click, Open, Close, Grab, Drop, Connect, Refused, Delete, Undo, Redo, Success, Fail, Tick}
  class UiSound : ModSystem
    +Muted:bool +Play(UiSoundKind)
**UiSpace.cs**
  static class UiSpace
    +VisibleSize()[s]
**UiTextInput.cs** uses: UiDraw
  enum TextInputResult
    {None, Changed, Accepted, Cancelled}
  class UiTextInput
    +Active:bool +Text:string +MaxLength:int +Begin(string) +End() +Update() +Draw(SpriteBatch,Rectangle,string,Color,Color,float,int)

### Core/Codegen/
**GraphCost.cs** uses: GraphModel, GraphNode, GraphSorter, InstructionEstimate, NodeDef, NodeTable, SortResult
  class GraphCostResult
    +Computed:bool +Text:string +Fraction:float +Estimate:InstructionEstimate
  class GraphCost
    +Of(GraphModel,NodeTable)
**GraphEmbed.cs** uses: GraphJson, GraphModel
  class GraphEmbed
    +BeginMarker:string +EndMarker:string +Lines(GraphModel) +Extract(string,out string)
**GraphGen.cs** uses: DevToolGuard, EmitResult, GraphLoadResult, GraphLoader, GraphModel, HlslEmitter, NodeTable, NodeTableSystem, ShaderWatcher
  class GenOutcome
    +Error:string +Emitted:EmitResult +FileName:string +Unchanged:bool +Summary:string +WarningsText:string
  class GraphGen
    +Run(Mod,string) +EmitFor(Mod,GraphModel,string,string,out string,string,string) +Generate(Mod,GraphModel,string,string)
**GraphSignature.cs** uses: GraphModel, GraphNode, NodeDef, NodeTable, NodeValue, NodeValueReader, PortDefaults
  class GraphSignature
    +Of(GraphModel,NodeTable)
**GraphSorter.cs** uses: GraphEdge, GraphModel, GraphNode, NodeDef, NodeTable, PortDef
  class SortResult
    +Order:List<GraphNode> +Output:GraphNode +Incoming:Dictionary<string, GraphEdge> +Errors:List<string> +Warnings:List<string>
  class GraphSorter
    +Sort(GraphModel,NodeTable) +SortFrom(GraphModel,NodeTable,GraphNode)
    class Frame
      +Node:GraphNode +Def:NodeDef +Next:int
**GraphTypeChecker.cs** uses: GraphEdge, GraphModel, GraphNode, NameRules, NodeDef, NodeTable, NodeValue, PortDef, PortDefaults, PortRules, PortType, ValueDef
  class TypeCheckResult
    +Errors:List<string> +Warnings:List<string>
  class GraphTypeChecker
    +Check(GraphModel,NodeTable)
**HlslEmitter.cs** uses: GraphEdge, GraphEmbed, GraphModel, GraphNode, GraphSorter, GraphTypeChecker, GraphValidator, InstructionEstimate, NameRules, NodeDef, NodeTable, NodeValue, PortDef, PortDefaults, PortRules, PortType, SortResult, TextureSlotMap, TextureSlots, TypeCheckResult, ValueDef
  class EmitResult
    +Hlsl:string +Ok:bool +Errors:List<string> +Warnings:List<string> +Parameters:List<string> +Slots:List<int> +NodesEmitted:int +Estimate:InstructionEstimate +ProbePort:string +ProbeWidth:int +ParameterInfo:List<EmitParameter> +SlotFiles:SortedDictionary<int, string>
  class EmitParameter
    +Name:string +Components:int +Defaults:List<float>
  class TokenSet
    +Values:Dictionary<string, string> +Fractional:HashSet<string> +UnsafeText:HashSet<string>
  class HlslEmitter
    +Emit(GraphModel,NodeTable,string,string,string)
**InstructionEstimate.cs** uses: NodeDef
  class InstructionEstimate
    +Arithmetic:int +Textures:int +Ps20Arithmetic:int +Ps20Textures:int +Ps30Slots:int +Add(NodeDef) +AddEpilogue() +Check(string) +Describe()
**NodeDef.cs** uses: PortType
  class PortDef
    +Name:string +Type:PortType +Default:string +Expr:string +Family:string
  class ValueDef
    +Key:string +IsText:bool +TextDefault:string +NumberDefaults:List<float> +Min:float +Max:float +Hidden:bool
  class NodeDef
    +Type:string +DisplayName:string +Category:string +Info:string +Inputs:List<PortDef> +Outputs:List<PortDef> +Values:List<ValueDef> +Pre:List<string> +IsProperty:bool +IsOutput:bool +SplitsInput:bool +Arithmetic:int +Textures:int +ShownValues:int
**NodeTable.cs** uses: NodeDef, PortDef, PortType, TextureSlots, ValueDef
  class NodeTable
    +All:IReadOnlyList<NodeDef> +Get(string)
**NodeTableCheck.cs** uses: NameRules, NodeDef, NodeTable, PortDef, PortDefaults, PortRules, PortType, ValueDef
  class NodeTableCheck
    +Check(NodeTable)
**NodeTableSystem.cs** uses: NodeTable, NodeTableCheck
  class NodeTableSystem : ModSystem
    +Table:NodeTable +Load()[ov] +Unload()[ov] +Describe()
**NodeValueReader.cs** uses: GraphNode, NodeDef, NodeValue, ValueDef
  class NodeValueReader
    +Text(GraphNode,NodeDef,string) +Numbers(GraphNode,NodeDef,string) +Exposed(GraphNode,NodeDef) +Range(GraphNode,NodeDef,out float,out float) +SetRange(GraphNode,float,float) +ClearRange(GraphNode) +SetText(GraphNode,string,string) +SetNumbers(GraphNode,string,List<float>)
**PortDefaults.cs** uses: GraphNode, NodeValue, NodeValueReader, PortDef, PortRules
  class PortDefaults
    +KeyOf(PortDef) +IsKey(string) +PortOf(string) +TryLiteral(PortDef,out List<float>) +Typed(GraphNode,PortDef) +Effective(GraphNode,PortDef) +Set(GraphNode,PortDef,List<float>) +Clear(GraphNode,PortDef) +Same(List<float>,List<float>) +Parse(string,int,out List<float>)
**ProbeGen.cs** uses: CrashGuard, DevToolGuard, EmitResult, FxcResult, FxcRunner, GraphFolders, GraphGen, GraphLoadResult, GraphLoader, ShaderWatcher
  class ProbeGen
    +Run(Mod,string)
**SplitWidths.cs** uses: GraphEdge, GraphModel, GraphNode, NodeDef, NodeTable, PortDef, PortRules, PortType
  class SplitWidths
    +Counts(GraphModel,NodeTable) +Labels(Dictionary<string, int>)
**TextureSlots.cs** uses: GraphModel, GraphNode, NodeDef, NodeTable, NodeValueReader
  class TextureSlotMap
    +SlotOf:Dictionary<string, int> +FileOf:SortedDictionary<int, string> +Errors:List<string>
  class TextureSlots
    +NoFile:string[c] +HasFile(string) +Assign(GraphModel,NodeTable) +Store(string,string) +Resolve(string,string)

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
**ShaderWatcher.cs** uses: CrashGuard, DevToolGuard, EditorSystem, FxcResult, FxcRunner, GraphCheck, GraphGen, ModSourceFinder, NodeTableSystem, PreviewSystem, ProbeGen, ShaderHelper, UiSound, UiSoundKind
  class ShaderWatcher : ModSystem
    +Helper:ShaderHelper +WatchedFx:string +Label:string +Status:string +Start(string) +Stop() +Guard:CrashGuard +Unload()[ov]
  class TShaderCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**TShaderConfig.cs**
  class TShaderConfig : ModConfig
    +Mode:ConfigScope[ov] +FxcPath:string +TargetModFolder:string +ExportSubfolder:string +StubNamespace:string +MenuSounds:bool +MenuSoundVolume:float

### Core/Export/
**ModExporter.cs** uses: DevToolGuard, EmitResult, FxcResult, FxcRunner, GraphEmbed, GraphGen, GraphJson, GraphModel, NameRules, StubWriter, TShaderConfig
  class ExportOutcome
    +Error:string +Summary:string
  class ModExporter
    +Export(Mod,GraphModel,string,string,string)
**StubWriter.cs** uses: EmitParameter, EmitResult
  class StubWriter
    +StubMarker:string +Write(string,string,string,string,EmitResult)

### Core/Graph/
**GraphCheck.cs** uses: DevToolGuard, GraphJson, GraphLoadResult, GraphLoader, GraphModel, GraphTypeChecker, GraphValidator, NodeTable, NodeTableSystem, TypeCheckResult
  class GraphCheck
    +Run(Mod,string)
**GraphFolders.cs**
  class GraphFileEntry
    +Name:string +RelativePath:string +IsTest:bool
  class GraphFolders
    +Saved:string +Tests:string +ProbeFolder:string +FileFor(string) +Clean(string) +NameProblem(string) +List(string)
**GraphJson.cs** uses: GraphEdge, GraphModel, GraphNode, NodeValue
  class GraphJson
    +ToJson(GraphModel) +FromJson(string,out string) +Load(string,out string) +Save(GraphModel,string,out string)
**GraphLoader.cs** uses: GraphFolders, GraphJson, GraphModel, GraphNode, ModSourceFinder
  class GraphLoadResult
    +Error:string +Graph:GraphModel +Root:string +FullPath:string +Raw:string
  class GraphLoader
    +Load(Mod,string,string) +Clean(GraphModel)
**GraphModel.cs**
  class GraphModel
    +Version:int +Name:string +Profile:string +Nodes:List<GraphNode> +Edges:List<GraphEdge>
  class GraphNode
    +Id:string +Type:string +Label:string +X:float +Y:float +Values:List<NodeValue>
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

### Editor/
**EditorClipboard.cs** uses: NodeValue
  class EditorClipboard
    +Origin:Vector2 +Nodes:List<ClipNode> +Edges:List<ClipEdge>
  class ClipNode
    +Type:string +Label:string +Offset:Vector2 +Values:List<NodeValue>
  class ClipEdge
    +From:int +FromPort:string +To:int +ToPort:string
**EditorColorPicker.cs** uses: EditorControls, GraphNode, HexColor, TextInputResult, UiDraw, UiTextInput
  enum ColorPickResult
    {None, Live, Accept, Cancel}
  class EditorColorPicker
    +Active:bool +Node:GraphNode +Key:string +Changed:bool +Dragging:bool +Open(GraphNode,string,List<float>,Vector2,Rectangle) +Close() +Covers(Vector2) +Numbers() +Original() +Update(Vector2,bool,bool,bool,Rectangle) +Draw(SpriteBatch,Vector2)
**EditorControls.cs** uses: NodeDef, PortType
  class EditorControls
    +PanWithMiddleMouse:bool +PanModifierKey:Keys +FitKey:Keys +CompileKey:Keys +CompileModifierKey:Keys +CompileModifierKeyAlt:Keys +DeleteKey:Keys +DeleteKeyAlt:Keys +AddModifierKey:Keys +AddModifierKeyAlt:Keys +CopyKey:Keys +PasteKey:Keys +UndoKey:Keys +RedoKey:Keys +HistoryLimit:int +ZoomStart:float +ZoomMin:float +ZoomMax:float +ZoomStep:float +TextHideZoom:float +FitPadding:float +PortHitPixels:float +SnapPixels:float +WireHitPixels:float +MarqueeStartPixels:float +PasteOffset:float +PanelStartPosition:Vector2 +PanelStartSize:Vector2 +PanelMinSize:Vector2 +TitleHeight:int +StatusHeight:int +GripSize:int +TitleButtonWidth:int +TitleButtonGap:int +CanvasButtonHeight:int +CanvasButtonMargin:int +CompileButtonWidth:int +SaveButtonWidth:int +OpenButtonWidth:int +ExportButtonWidth:int +ImportButtonWidth:int +CanvasButtonGap:int +BudgetNearFraction:float +MenuItemHeight:int +MenuPadding:int +SearchWidth:int +SearchFieldHeight:int +SearchMaxRows:int +SearchMaxLength:int +NodeMenuWidth:int +InfoWidth:int +InfoLineHeight:int +InfoTextScale:float +MuteButtonWidth:int +ThumbAllButtonWidth:int +MuteButtonColor:Color +OpenWidth:int +OpenMaxRows:int +OpenNewColor:Color +RenameWidth:int +NameMaxLength:int +NodeWidth:float +HeaderHeight:float +RowHeight:float +ValueRowHeight:float +InputBoxHeight:float +InputBoxMinWidth:float +InputBoxPad:float +InputBoxOverlap:float +InputBoxTextTop:float +InputBoxDefaultText:Color +InputBoxTypedText:Color +InputBoxChipText:Color +LoadButtonWidth:float +ClearButtonWidth:float +ClearButtonColor:Color +LoadButtonColor:Color +ColorPickerWidth:int +ColorPickerRowHeight:int +PropsWidth:int +PropsHeight:int +PropsRowPitch:int +PropsLimit:float +NodeBottomPad:float +ToggleSize:float +ToggleRight:float +ToggleTop:float +ThumbSize:float +ThumbPad:float +ThumbCheckCell:float +ThumbDebounceMs:int +ToggleColor:Color +ToggleOnColor:Color +ThumbBorder:Color +ThumbCheckA:Color +ThumbCheckB:Color +ThumbError:Color +ThumbLabelBack:Color +PortRadius:float +BorderWidth:float +TextScale:float +ValueTextScale:float +HeaderTextScale:float +TextTopOffset:float +GridSize:float +GridMajorEvery:int +GridMinPixels:float +WireThickness:float +WireSegments:int +SelectedWireScale:float +PanelColor:Color +PanelBorder:Color +TitleColor:Color +CanvasColor:Color +GridColor:Color +GridMajorColor:Color +NodeBody:Color +NodeBorder:Color +SelectedBorder:Color +ValueText:Color +UnknownHeader:Color +SnapValid:Color +SnapInvalid:Color +DirtyButton:Color +MenuColor:Color +MenuHover:Color +MenuHeaderColor:Color +FieldColor:Color +MenuDim:Color +ErrorText:Color +LeaveWidth:int +LeaveTextScale:float +LeaveLineHeight:int +LeaveCloseSize:int +LeaveButtonWidth:int +LeaveButtonHeight:int +LeaveButtonGap:int +LeaveGap:int +LeaveDim:Color +LeaveButtonColor:Color +MarqueeFill:Color +MarqueeBorder:Color +BudgetOk:Color +BudgetNear:Color +BudgetOver:Color +BudgetUnknown:Color +HeaderColor(NodeDef) +PortColor(PortType)
**EditorFloatProps.cs** uses: EditorControls, GraphNode, TextInputResult, UiDraw, UiTextInput
  enum PropsResult
    {None, Live, Accept, Cancel}
  class EditorFloatProps
    +Active:bool +Node:GraphNode +Count:int +Values:float +OriginalValues:float +ValuesChanged:bool +OriginalHadRange:bool +OriginalMin:float +OriginalMax:float +Min:float +Max:float +RangeEdited:bool +Changed:bool +Dragging:bool +Open(GraphNode,string,float,bool,float,float,Vector2,Rectangle) +Close() +Covers(Vector2) +Update(Vector2,bool,bool,bool,Rectangle) +Draw(SpriteBatch,Vector2)
**EditorHistory.cs** uses: GraphJson, GraphModel
  class EditorHistory
    +UndoCount:int +RedoCount:int +Reset(GraphModel) +Commit(GraphModel,int) +TryUndo(out GraphModel) +TryRedo(out GraphModel)
**EditorLayout.cs** uses: EditorControls, GraphEdge, GraphModel, GraphNode, NodeDef, NodeTable, PortType
  class EditorLayout
    +Rows(NodeDef) +Size(NodeDef) +OutputCounts:Dictionary<string, int> +OutputCount(GraphNode,NodeDef) +OutputLabels:Dictionary<string, string > +OutputLabel(GraphNode,NodeDef,int) +Rows(GraphNode,NodeDef) +Size(GraphNode,NodeDef) +OpenThumbs:HashSet<string> +HasThumb(GraphNode,NodeDef) +ThumbOpen(GraphNode,NodeDef) +ThumbHeight(GraphNode,NodeDef) +TogglePos(GraphNode) +ToggleContains(GraphNode,Vector2) +ThumbPos(GraphNode,NodeDef) +ThumbContains(GraphNode,NodeDef,Vector2) +RowTop(GraphNode,int) +InputPort(GraphNode,int) +OutputPort(GraphNode,int) +ValueTop(GraphNode,NodeDef,int) +Contains(GraphNode,NodeDef,Vector2) +NodesById(GraphModel) +EdgeEnds(Dictionary<string, GraphNode>,NodeTable,GraphEdge,out Vector2,out Vector2,out PortType) +WirePoints(Vector2,Vector2) +FindPort(GraphModel,NodeTable,Vector2,float,bool?,GraphNode,out GraphNode,out int,out bool) +HitEdge(GraphModel,NodeTable,Vector2,float) +EdgesInBox(GraphModel,NodeTable,Vector2,Vector2)
**EditorMenus.cs** uses: EditorControls, GraphFileEntry, NodeDef, TextInputResult, UiDraw, UiSound, UiSoundKind, UiTextInput
  enum MenuKind
    {None, Search, Node, Info, Rename, SaveAs, Open, LeaveUnsaved}
  enum MenuResultKind
    {None, Pick, StartRename, Properties, Rename, Delete, SaveAs, OpenFile, NewGraph, LeaveSave, LeaveLeave}
  struct MenuResult
    +Kind:MenuResultKind +Def:NodeDef +Text:string
  class EditorMenus
    +Kind:MenuKind +Modal:bool +TextActive:bool +Anchor:Vector2 +Covers(Vector2) +OpenSearch(Vector2,bool,List<NodeDef>) +OpenNode(Vector2,NodeDef) +OpenRename(Vector2,string,string) +OpenSaveAs(Vector2,bool,string,string,bool) +OpenLeave() +OpenFiles(Vector2,bool,List<GraphFileEntry>) +Close() +SetError(string) +HandleInput(Vector2,ref bool,ref bool,Rectangle) +Draw(SpriteBatch,Vector2)
    class SearchRow
      +Def:NodeDef +Category:string +Count:int +First:NodeDef
    class OpenRow
      +Header:bool +Text:string +RelativePath:string
**EditorPanel.cs** uses: ColorPickResult, DevToolGuard, EditorClipboard, EditorColorPicker, EditorControls, EditorFloatProps, EditorLayout, EditorMenus, EditorSystem, EditorValueEdit, GraphCostResult, GraphEdge, GraphEditing, GraphModel, GraphNode, LeaveStage, MenuKind, MenuResult, MenuResultKind, NodeDef, NodeTable, NodeTableSystem, NodeValueReader, PortDef, PortRules, PortType, PreviewSystem, PropsResult, SplitWidths, TextInputResult, TextureSlotMap, TextureSlots, ThumbnailSystem, UiDraw, UiOcclusion, UiSound, UiSoundKind, UiSpace, ValueDef, ValueEditKind
  class EditorPanel
    +Controls:EditorControls +Draw(EditorSystem,SpriteBatch)
**EditorSystem.cs** uses: CrashGuard, DevToolGuard, EditorClipboard, EditorHistory, EditorPanel, ExportOutcome, GraphCost, GraphCostResult, GraphEditing, GraphEmbed, GraphFileEntry, GraphFolders, GraphJson, GraphLoadResult, GraphLoader, GraphModel, GraphNode, GraphSignature, ModExporter, ModSourceFinder, NodeTable, NodeTableSystem, NodeValue, NodeValueReader, PreviewSystem, ShaderWatcher, TextureSlotMap, TextureSlots, UiSound, UiSoundKind
  enum LeaveStage
    {None, Requested, Asking, Naming}
  class EditorSystem : ModSystem
    +Visible:bool +Graph:GraphModel +SourceName:string +LastMessage:string +LastOk:bool +TextCaptured:bool +Clipboard:EditorClipboard +History:EditorHistory +SavedName:string +LeaveStage:LeaveStage +LeaveActive:bool +Version:int +Guard:CrashGuard +Load()[ov] +Unload()[ov] +Toggle() +Show() +Hide() +RunCommand(string) +New() +Open(string) +IsUnsaved() +DefaultSaveName:string +CheckSaveName(string) +Save(string) +ListGraphFiles() +AskLeave(string,Func<string>) +LeaveAsking() +LeaveNaming() +CancelLeave() +FinishLeave() +MarkChanged() +RefreshPreview() +NoteMoved() +CommitHistory() +Undo() +Redo() +SetMessage(string,bool) +IsDirty(NodeTable) +GetCost(NodeTable) +GetTextureSlots(NodeTable) +SetTextureFile(GraphNode,string) +Import(string) +Export(string) +Compile() +PostUpdateInput()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
**EditorValueEdit.cs** uses: EditorControls, EditorLayout, GraphEditing, GraphModel, GraphNode, NodeDef, NodeTable, NodeValueReader, PortDef, PortDefaults, PortRules, TextInputResult, UiDraw, UiTextInput, ValueDef
  enum ValueEditKind
    {None, Text, Number, Toggle, Step, Color, File, InputDefault, Vector}
  class EditorValueEdit
    +Active:bool +Node:GraphNode +Key:string +Kind:ValueEditKind +Summary:string +KindOf(NodeDef,ValueDef,bool) +Field(GraphNode,NodeDef,int) +LoadButton(GraphNode,NodeDef,int) +ClearButton(GraphNode,NodeDef,int) +ActiveField(NodeTable) +RowAt(GraphNode,NodeDef,Vector2) +Display(GraphNode,NodeDef,ValueDef,ValueEditKind) +Begin(GraphNode,NodeDef,ValueDef,ValueEditKind) +Cycle(GraphNode,NodeDef,ValueDef,ValueEditKind) +Cancel() +Update() +DrawField(SpriteBatch,Rectangle,float) +Finish(GraphModel,NodeTable,GraphEditing,out bool) +InputBox(GraphNode,NodeDef,int,string) +IsWired(GraphModel,GraphNode,PortDef) +CanEditInput(PortDef) +ChipText(PortDef) +InputText(GraphNode,PortDef,out bool) +IsEditingInput(GraphNode,PortDef) +InputBoxHit(GraphModel,NodeTable,Vector2,GraphNode,out int) +BeginInput(GraphNode,NodeDef,PortDef) +ResetInput(GraphNode,PortDef)
**GraphEditing.cs** uses: ClipEdge, ClipNode, EditorClipboard, GraphEdge, GraphModel, GraphNode, NameRules, NodeDef, NodeTable, NodeValue, NodeValueReader, PortRules, SplitWidths, ValueDef
  class GraphEditing
    +EdgeInto(GraphModel,string,string) +CanConnect(GraphModel,NodeTable,GraphNode,int,GraphNode,int) +Connect(GraphModel,GraphNode,string,GraphNode,string) +RemoveNode(GraphModel,GraphNode) +PruneSplitWires(GraphModel,NodeTable) +HasPropertyName(NodeDef) +Rename(GraphModel,NodeTable,GraphNode,string) +Copy(GraphModel,NodeTable,IEnumerable<GraphNode>,out int) +Paste(GraphModel,NodeTable,EditorClipboard,Vector2) +AddNode(GraphModel,NodeTable,NodeDef,Vector2)

### Preview/
**PreviewPanel.cs** uses: DevToolGuard, EditorSystem, HexColor, PreviewParam, PreviewSystem, ShaderHelper, ShaderWatcher, TextInputResult, UiDraw, UiOcclusion, UiSound, UiSoundKind, UiSpace, UiTextInput
  class PreviewPanel
    +Draw(PreviewSystem,SpriteBatch)
**PreviewParam.cs**
  class PreviewParam
    +NodeId:string +Label:string +Parameter:string +IsColor:bool +Value:float +Min:float +Max:float +Ranged:bool
**PreviewSystem.cs** uses: CrashGuard, DevToolGuard, GenOutcome, GraphGen, GraphLoadResult, GraphLoader, GraphModel, GraphNode, GraphSignature, ModSourceFinder, NodeDef, NodeTable, NodeTableSystem, NodeValueReader, PortRules, PreviewPanel, PreviewParam, PreviewTextures, ShaderHelper, ShaderWatcher, TextureSlotMap, TextureSlots
  class PreviewSystem : ModSystem
    +Visible:bool +Graph:GraphModel +Params:List<PreviewParam> +Slots:List<int> +Additive:bool +BlackBackdrop:bool +TextCaptured:bool +Message:string +TextureWarning:string +Guard:CrashGuard +Show() +Hide() +RunCommand(string) +Submit(GraphModel,string,string,bool) +Detach() +CheckAttached(ShaderWatcher) +AutoRange(float,out float,out float) +PushParams(ShaderHelper) +SetValue(PreviewParam,int,float) +RefreshValues() +SlotLabel(int) +TextureFor(int) +CycleTexture(int) +ApplyTextures(ShaderHelper) +ApplyTexturesTo(ShaderHelper) +SetSlot(int,string) +PostUpdateInput()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov] +Unload()[ov]
**PreviewTextures.cs**
  class PreviewTextures
    +Names:string +Has(string) +Get(string) +LoadFile(string,out string) +Dispose()
**ThumbnailSystem.cs** uses: CrashGuard, EditorControls, EditorLayout, EditorSystem, EmitResult, FxcResult, FxcRunner, GraphFolders, GraphGen, GraphModel, GraphNode, GraphSignature, GraphSorter, ModSourceFinder, NodeDef, NodeTable, PreviewSystem, ShaderHelper, SortResult, UiDraw
  class ThumbnailSystem : ModSystem
    +Open:HashSet<string> +Guard:CrashGuard +Toggle(string) +OpenAll(IEnumerable<string>) +CyclePort(string,int) +CloseAll() +OnWorldUnload()[ov] +Unload()[ov] +Update(EditorSystem,GraphModel,NodeTable,EditorLayout,EditorControls) +Draw(SpriteBatch,GraphNode,NodeDef,Vector2,int,Matrix,RasterizerState,EditorControls,EditorLayout)
    class Thumb
      +Helper:ShaderHelper +Port:int +Version:int +SignedPort:int +Signature:string +ChangedAt:long +Pending:bool +LastHlsl:string +Request:int +EmitFailed:bool +Error:string
    class CompileJob
      +Id:string +Request:int +Path:string

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Generated/: Color_test.fx, Untitled.fx, dissolve.fx, dissolve_noise.fx, kitchen_sink.fx, missing_input.fx, over_budget.fx, roundtrip.fx, scrolling_noise.fx, tutorial.fx, types_ok.fx, unsupported_node.fx; Color_test.fxc, Untitled.fxc, dissolve.fxc, dissolve_noise.fxc, kitchen_sink.fxc, missing_input.fxc, over_budget.fxc, roundtrip.fxc, scrolling_noise.fxc, tutorial.fxc, types_ok.fxc, unsupported_node.fxc; kitchen_sink.lst, over_budget.lst
- Assets/Templates/: SpriteQuad.fx
- Graphs/: Color_test.json, roundtrip_Test.json, scrolling_noise.json
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md, TUTORIAL.md
- docs/TestGraphs/: bad_structure.json, bad_types.json, clamp.json, cycle.json, dissolve.json, dissolve_noise.json, input_defaults.json, kitchen_sink.json, missing_input.json, mixed_width.json, over_budget.json, roundtrip.json, split.json, tutorial.json, two_outputs.json, types_ok.json, unsupported_node.json, vector_remap.json
- tools/: patch_engine.ps1
