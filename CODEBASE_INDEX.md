# CODEBASE INDEX - tShader
generated 2026-12-03 | 2 .cs files | regenerate: `python index_codebase.py` (project root)

Legend: `+` public `#` protected `~` internal | s=static ab=abstract v=virtual ov=override c=const | `Name(Types)` method, `Name:Type` field/prop | `uses:` other project types used in file | `ns!=X` namespace differs from folder path (matters for `using`) | no line numbers: grep the name | private members and SetDefaults/SetStaticDefaults omitted

## Most-referenced types (files referencing them)


## Inheritance
Project bases -> derived:
tModLoader/other bases -> project types:
- Mod (1): tShader
- ModCommand (1): ShaderSpikeCommand
- ModSystem (1): ShaderSpikeSystem

## Files

### (root)/
**tShader.cs**
  class tShader : Mod

### Core/Compile/
**ShaderSpike.cs**
  class ShaderSpikeSystem : ModSystem
    +DevToolAllowed:bool +FindSourceFolder() +Run(string) +Unload()[ov] +ModifyInterfaceLayers(List<GameInterfaceLayer>)[ov]
  class ShaderSpikeCommand : ModCommand
    +Command:string[ov] +Type:CommandType[ov] +Usage:string[ov] +Description:string[ov] +Action(CommandCaller,string,string)[ov]

## Non-code files (png omitted; sprites follow <Name>_On/_Off/_On_FirstLiquid naming)
- (root)/: .gitattributes, .gitignore, LICENSE; tShader.csproj; README.md; build.txt, description.txt, description_workshop.txt
- Assets/Effects/: TestSpike.fx; TestSpike.fxc
- Assets/Templates/: SpriteQuad.fx
- Localization/: en-US_Mods.tShader.hjson
- Properties/: launchSettings.json
- docs/: ROADMAP.md, SHADER_CONTRACT.md
- tools/: patch_engine.ps1
