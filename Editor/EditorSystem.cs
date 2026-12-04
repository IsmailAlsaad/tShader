using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4a1: the node editor. Holds the graph being edited and the visible flag, and puts EditorPanel in the UI layer list.
	// Client-only and singleplayer-only (DevToolGuard); nothing here syncs. The graph lives in memory only until P4b adds save.
	public class EditorSystem : ModSystem
	{
		private EditorPanel panel = new EditorPanel();

		public bool Visible { get; private set; }
		public GraphModel Graph { get; private set; }

		public void Show()
		{
			Visible = true;
		}

		public void Hide()
		{
			Visible = false;
		}

		// "/tshader editor ..." (args are what follows the word editor).
		public string RunCommand(string[] args)
		{
			if (!DevToolGuard.Allowed)
				return "tShader editor only runs in singleplayer.";
			if (args.Length == 0) {
				if (Visible) {
					Hide();
					return "Editor hidden.";
				}
				if (Graph == null)
					NewGraph();
				Show();
				return "Editor shown: " + Graph.Name + ".";
			}
			if (args[0].ToLowerInvariant() == "new") {
				NewGraph();
				Show();
				return "Editor: new graph. Nothing is saved yet (save arrives in P4b).";
			}
			GraphLoadResult loaded = new GraphLoader().Load(Mod, string.Join(" ", args), "editor");
			if (loaded.Error != null)
				return loaded.Error;
			Graph = loaded.Graph;
			Show();
			return "Editor: opened " + Graph.Name + " (" + Graph.Nodes.Count + " node(s), " + Graph.Edges.Count + " wire(s)). Changes are not saved yet (save arrives in P4b).";
		}

		private void NewGraph()
		{
			Graph = new GraphModel { Name = "Untitled" };
			Graph.Nodes.Add(new GraphNode { Id = "n1", Type = "Output", X = 200f, Y = 0f });
		}

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
			if (index < 0)
				return;
			layers.Insert(index, new LegacyGameInterfaceLayer("tShader: Editor", delegate {
				panel.Draw(this, Main.spriteBatch);
				return true;
			}, InterfaceScaleType.UI));
		}
	}
}