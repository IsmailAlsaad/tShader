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
	}
}