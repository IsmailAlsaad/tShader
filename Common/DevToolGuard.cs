using Terraria;
using Terraria.ID;

namespace tShader.Common
{
	// Dev-tool rule (project rule 8): editor, preview and fxc only run in singleplayer, never on a dedicated server.
	public static class DevToolGuard
	{
		public static bool Allowed => Main.netMode == NetmodeID.SinglePlayer && !Main.dedServ;
	}
}