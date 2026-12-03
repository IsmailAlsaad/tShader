# CODEBASE INDEX - tShader
generated 2026-12-03 | 8 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)
DevToolGuard(3) ShaderHelper(2) ModSourceFinder(2) FxcRunner(2) FxcResult(2) TShaderConfig(1)

## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- ModSystem (3): FxcRunner, ShaderSpikeSystem, ShaderWatcher
- ModCommand (2): ShaderSpikeCommand, TShaderCommand
- Mod (1): tShader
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
**ShaderSpike.cs** uses: DevToolGuard, FxcResult, FxcRunner, ModSourceFinder, ShaderHelper
  class ShaderSpikeSystem : ModSystem
    +DevToolAllowed:bool +FindSourceFolder() +Run(string) +Unload()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
  class ShaderSpikeCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**ShaderWatcher.cs** uses: DevToolGuard, FxcResult, FxcRunner, ModSourceFinder, ShaderHelper
  class ShaderWatcher : ModSystem
    +Start(string) +Stop() +Unload()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
  class TShaderCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]
**TShaderConfig.cs**
  class TShaderConfig : ModConfig
    +Mode:ConfigScope[ov] +FxcPath:string

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Templates/: SpriteQuad.fx
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md
- tools/: patch_engine.ps1
