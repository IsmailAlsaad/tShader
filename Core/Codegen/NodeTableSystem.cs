using System.Linq;
using Terraria.ModLoader;

namespace tShader.Core.Codegen
{
	// P2b: owns the node table for the session and logs its self-check at load. The type checker and the emitter (P2c)
	// get the table from here: ModContent.GetInstance<NodeTableSystem>().Table.
	public class NodeTableSystem : ModSystem
	{
		public NodeTable Table { get; private set; }
		private string[] problems = new string[0];

		public override void Load()
		{
			Table = new NodeTable();
			problems = new NodeTableCheck().Check(Table).ToArray();
			if (problems.Length == 0)
				Mod.Logger.Info("tShader: node table has " + Table.All.Count + " node types, self-check passed.");
			else
				Mod.Logger.Warn("tShader: node table self-check found " + problems.Length + " problem(s):\n" + string.Join("\n", problems));
		}

		public override void Unload()
		{
			Table = null;
		}

		// Text for "/tshader nodes". Starts with "Node table OK" only when the self-check passed (shown green).
		public string Describe()
		{
			if (Table == null)
				return "Node table not loaded.";
			if (problems.Length == 0)
				return "Node table OK: " + Table.All.Count + " node types, self-check passed.";
			return "Node table has " + problems.Length + " problem(s): " + string.Join(" | ", problems.Take(3)) + (problems.Length > 3 ? " | ... (rest in client.log)" : "");
		}
	}
}
