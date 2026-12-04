using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;
using tShader.Core.Graph;
using tShader.Preview;

namespace tShader.Editor
{
	// P4a1: the node editor. Holds the graph being edited and the visible flag, and puts EditorPanel in the UI layer list.
	// Client-only and singleplayer-only (DevToolGuard); nothing here syncs. The graph lives in memory only until P4b adds save.
	public class EditorSystem : ModSystem
	{
		private EditorPanel panel = new EditorPanel();

		public bool Visible { get; private set; }
		public GraphModel Graph { get; private set; }
		// File name (no extension) the generated shader gets under Assets\Generated: the graph file's name, or "Untitled" for a new graph.
		public string SourceName { get; private set; } = "Untitled";
		// What the Compile button last reported (a reply starting with "Preview" is a success), shown in the status bar.
		public string LastMessage { get; private set; } = "";
		public bool LastOk { get; private set; }
		// Set by the panel on every draw: the cursor is over the window or a drag that started in it is running. Read in PostUpdateInput.
		public bool MouseCaptured { get; set; }
		// Set by the panel on every draw: a popup text field (search menu, rename box) is being edited. Read in PostUpdateInput.
		public bool TextCaptured { get; set; }
		// Internal clipboard for Ctrl + C / Ctrl + V. It survives switching graphs, not the game.
		public EditorClipboard Clipboard { get; set; }

		private int version;
		private int signatureVersion = -1;
		private string currentSignature;
		private string compiledSignature;
		private int costVersion = -1;
		private GraphCostResult cost;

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
			SourceName = Path.GetFileNameWithoutExtension(loaded.FullPath);
			ResetCompileState();
			Show();
			return "Editor: opened " + Graph.Name + " (" + Graph.Nodes.Count + " node(s), " + Graph.Edges.Count + " wire(s)). Changes are not saved yet (save arrives in P4b).";
		}

		private void ResetCompileState()
		{
			compiledSignature = null;
			LastMessage = "";
			LastOk = false;
			version++;
		}

		// Call after any change that can alter the generated shader (wires, nodes). Moving a node is not one.
		public void MarkChanged()
		{
			version++;
		}

		// A line for the status bar from the editor itself (copy, paste, refused actions), shown like a Compile message.
		public void SetMessage(string text, bool ok)
		{
			LastMessage = text;
			LastOk = ok;
		}

		// True when the graph differs from what the last successful Compile sent (or nothing was compiled yet). Uses GraphSignature, so values and positions do not count.
		public bool IsDirty(NodeTable table)
		{
			if (Graph == null || table == null)
				return false;
			if (signatureVersion != version) {
				currentSignature = new GraphSignature().Of(Graph, table);
				signatureVersion = version;
			}
			return compiledSignature != currentSignature;
		}

		// The shader cost / budget readout. Recomputed only after MarkChanged or a graph load (moving a node or editing a value never changes it).
		public GraphCostResult GetCost(NodeTable table)
		{
			if (costVersion != version || cost == null) {
				cost = new GraphCost().Of(Graph, table);
				costVersion = version;
			}
			return cost;
		}

		// The Compile button: hands the graph to the preview (which regenerates the HLSL, recompiles with fxc and shows the result).
		public string Compile()
		{
			if (!DevToolGuard.Allowed || Graph == null)
				return "tShader editor only runs in singleplayer.";
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			string folder = ModSourceFinder.Find(Mod);
			string reply;
			if (table == null)
				reply = "Node table not loaded.";
			else if (folder == null)
				reply = "Mod source folder not found (see client.log).";
			else {
				string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
				reply = ModContent.GetInstance<PreviewSystem>().Submit(Graph, root, SourceName, true);
				if (reply.StartsWith("Preview")) {
					IsDirty(table);
					compiledSignature = currentSignature;
				}
			}
			LastOk = reply.StartsWith("Preview");
			LastMessage = reply;
			return reply;
		}

		// Middle mouse is not covered by Player.mouseInterface, so a hook (or anything else) bound to it would still fire while the player clicks in the editor.
		// This runs after the input is read and before the player uses it: any trigger bound to a blocked mouse button is switched off while the cursor is
		// over the window. MouseCaptured comes from the last draw, so it is one frame behind, which does not matter for a cursor that is already there.
		public override void PostUpdateInput()
		{
			// While a popup text field is open, Enter must not also open the chat box: chatRelease is what makes the game treat Enter as a fresh press.
			if (TextCaptured && Visible && DevToolGuard.Allowed && !Main.gameMenu)
				Main.chatRelease = false;
			if (!MouseCaptured || !Visible || !DevToolGuard.Allowed || Main.gameMenu)
				return;
			string[] blocked = panel.Controls.BlockedMouseBindings;
			if (!PlayerInput.CurrentProfile.InputModes.TryGetValue(InputMode.Keyboard, out KeyConfiguration config))
				return;
			foreach (string name in PlayerInput.Triggers.Current.KeyStatus.Keys.ToList()) {
				if (!config.KeyStatus.TryGetValue(name, out List<string> bindings) || !bindings.Any(binding => blocked.Contains(binding)))
					continue;
				PlayerInput.Triggers.Current.KeyStatus[name] = false;
				PlayerInput.Triggers.JustPressed.KeyStatus[name] = false;
			}
		}

		private void NewGraph()
		{
			Graph = new GraphModel { Name = "Untitled" };
			SourceName = "Untitled";
			ResetCompileState();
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