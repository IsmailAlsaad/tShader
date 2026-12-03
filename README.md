# tShader

An in-game, Shader Graph-style node editor for Terraria `.fx` shaders (a tModLoader mod). You wire nodes, edit values and textures, and see the result live; tShader writes a plain HLSL `.fx` file plus a C# parameter stub for use in other mods.

Status: early development. The editor does not exist yet; see `docs/ROADMAP.md`.

## Requirements (Windows only)

tShader compiles shaders with Microsoft's `fxc.exe`, which comes with the free Windows SDK. tShader does not include it. Install it once.

**1. Open PowerShell and paste this** (it is a large download and may ask for administrator approval):

```
winget install Microsoft.WindowsSDK.10.0.22621
```

**2. Check that it worked** (this should list an `fxc.exe`):

```
dir "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter fxc.exe
```

If `winget` is not recognized, download and install the Windows 11 SDK (10.0.22621) from Microsoft's SDK archive instead: https://developer.microsoft.com/en-us/windows/downloads/sdk-archive/

You only need this to compile shaders inside tShader. Shaders you export are plain compiled files and do not need the SDK or tShader to run in another mod.