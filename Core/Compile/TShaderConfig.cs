using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace tShader.Core.Compile
{
	public class TShaderConfig : ModConfig
	{
		public override ConfigScope Mode => ConfigScope.ClientSide;

		// Full path to fxc.exe. Empty = auto-detect in the Windows SDK folder.
		// A path to a file that does not exist makes tShader act as if fxc is missing (handy for testing the message).
		[DefaultValue("")]
		public string FxcPath = "";

		// P5a: the source folder of the mod that will use the exported shaders (the folder with its build.txt). Empty = Export is off.
		[DefaultValue("")]
		public string TargetModFolder = "";

		// Folder inside the target mod where Export writes <name>.fx, <name>.fxc and <name>Shader.cs. Also the asset path of the shader.
		[DefaultValue("Assets\\Shaders")]
		public string ExportSubfolder = "Assets\\Shaders";

		// Namespace of the exported C# stub. Empty = <target mod name>.Shaders.
		[DefaultValue("")]
		public string StubNamespace = "";

		// P6b: sounds for clicks, drags, buttons and menus in the tShader editor and preview (vanilla sounds).
		[DefaultValue(true)]
		public bool MenuSounds = true;

		[Range(0f, 1f)]
		[Increment(0.05f)]
		[DrawTicks]
		[DefaultValue(0.7f)]
		public float MenuSoundVolume = 0.7f;
	}
}