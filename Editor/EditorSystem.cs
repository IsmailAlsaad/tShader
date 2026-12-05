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
		// Set by the panel on every draw: a popup text field (search menu, rename box) is being edited. Read in PostUpdateInput.
		public bool TextCaptured { get; set; }
		// Internal clipboard for Ctrl + C / Ctrl + V. It survives switching graphs, not the game.
		public EditorClipboard Clipboard { get; set; }
		// Undo/redo snapshots of the graph being edited; reset whenever another graph is opened or created.
		public EditorHistory History { get; } = new EditorHistory();

		private int version;
		private int signatureVersion = -1;
		private string currentSignature;
		private string compiledSignature;
		private int costVersion = -1;
		private GraphCostResult cost;
		// something that may have changed the graph happened since the last recorded step (set by MarkChanged and NoteMoved, cleared by CommitHistory)
		private bool historyPending;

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
			ResetHistory();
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
			historyPending = true;
			SyncPreviewValues();
		}

		// P4b4b: a value that is still being edited (the color picker while a slider is dragged) reaches the live preview without recording an undo step;
		// MarkChanged is for the finished edit.
		public void RefreshPreview()
		{
			SyncPreviewValues();
		}

		// P4b4a: an exposed value edited (or restored by undo) in the editor reaches the live preview without a recompile, when the preview shows this very graph.
		private void SyncPreviewValues()
		{
			PreviewSystem preview = ModContent.GetInstance<PreviewSystem>();
			if (preview.Graph != null && preview.Graph == Graph)
				preview.RefreshValues();
		}

		// A node drag ended: positions changed, which MarkChanged does not cover. Costs nothing when nothing actually moved (CommitHistory compares the snapshots).
		public void NoteMoved()
		{
			historyPending = true;
		}

		// Records one undo step if the graph changed since the last one. The panel calls it every frame in which no drag, wire or box is in progress,
		// so a whole drag is one step and a wire that is put back records nothing.
		public void CommitHistory()
		{
			if (!historyPending || Graph == null)
				return;
			historyPending = false;
			History.Commit(Graph, panel.Controls.HistoryLimit);
		}

		public void Undo()
		{
			StepHistory(false);
		}

		public void Redo()
		{
			StepHistory(true);
		}

		// The graph object stays the same (its lists are refilled) so the panel keeps its view; the panel re-selects nodes by id afterwards.
		private void StepHistory(bool redo)
		{
			if (Graph == null)
				return;
			CommitHistory();
			GraphModel restored;
			bool done = redo ? History.TryRedo(out restored) : History.TryUndo(out restored);
			if (!done) {
				SetMessage(redo ? "Nothing to redo." : "Nothing to undo.", false);
				return;
			}
			Graph.Name = restored.Name;
			Graph.Profile = restored.Profile;
			Graph.Nodes.Clear();
			Graph.Nodes.AddRange(restored.Nodes);
			Graph.Edges.Clear();
			Graph.Edges.AddRange(restored.Edges);
			version++;
			historyPending = false;
			SyncPreviewValues();
			SetMessage((redo ? "Redo" : "Undo") + " done (" + (redo ? History.RedoCount : History.UndoCount) + " step(s) left).", true);
		}

		private void ResetHistory()
		{
			historyPending = false;
			History.Reset(Graph);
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

		private int slotsVersion = -1;
		private TextureSlotMap slotMap;

		// P4b4c: the slot each Texture Sample node really uses (see TextureSlots). Recomputed only after MarkChanged or a graph load.
		public TextureSlotMap GetTextureSlots(NodeTable table)
		{
			if (slotsVersion != version || slotMap == null) {
				slotMap = new TextureSlots().Assign(Graph, table);
				slotsVersion = version;
			}
			return slotMap;
		}

		// P4b4c: stores the texture file a Texture Sample node uses (null clears it). The path is kept relative to the mod source folder when the file is inside it.
		// One undo step, and Compile turns orange (the slot assignment can change the HLSL). The preview loads the file at once when it shows this graph.
		public void SetTextureFile(GraphNode node, string fullPath)
		{
			TextureSlots slots = new TextureSlots();
			string text = TextureSlots.NoFile;
			if (fullPath != null) {
				string folder = ModSourceFinder.Find(Mod);
				text = folder == null ? fullPath.Replace('\\', '/') : slots.Store(fullPath, folder);
			}
			NodeValue current = node.Values.FirstOrDefault(v => v.Key == "file");
			string before = current == null || string.IsNullOrWhiteSpace(current.Text) ? TextureSlots.NoFile : current.Text;
			if (string.Equals(before, text, System.StringComparison.Ordinal))
				return;
			new NodeValueReader().SetText(node, "file", text);
			MarkChanged();
			PreviewSystem preview = ModContent.GetInstance<PreviewSystem>();
			bool showing = preview.Graph != null && preview.Graph == Graph;
			if (text == TextureSlots.NoFile)
				SetMessage(node.Id + ": file cleared.", true);
			else if (showing && preview.TextureWarning != null)
				SetMessage(preview.TextureWarning, false);
			else
				SetMessage(node.Id + ": file = " + Path.GetFileName(text) + (showing ? ". Press Compile to give it a slot in the shader." : ". Compile to see it in the preview."), true);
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

		// While a popup text field is open, Enter must not also open the chat box: chatRelease is what makes the game treat Enter as a fresh press.
		// Keybinds and hover text while the cursor is over the window are handled by UiOcclusion.
		public override void PostUpdateInput()
		{
			if (TextCaptured && Visible && DevToolGuard.Allowed && !Main.gameMenu)
				Main.chatRelease = false;
		}

		private void NewGraph()
		{
			Graph = new GraphModel { Name = "Untitled" };
			SourceName = "Untitled";
			ResetCompileState();
			Graph.Nodes.Add(new GraphNode { Id = "n1", Type = "Output", X = 200f, Y = 0f });
			ResetHistory();
		}

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
			if (index < 0)
				return;
			// the preview panel always draws above the editor, whichever of the two systems adds its layer first (the editor ignores a cursor that is over the preview)
			int previewIndex = layers.FindIndex(layer => layer.Name == "tShader: Preview");
			if (previewIndex >= 0)
				index = previewIndex;
			layers.Insert(index, new LegacyGameInterfaceLayer("tShader: Editor", delegate {
				panel.Draw(this, Main.spriteBatch);
				return true;
			}, InterfaceScaleType.UI));
		}
	}
}