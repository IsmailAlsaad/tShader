using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;
using tShader.Core.Export;
using tShader.Core.Graph;
using tShader.Preview;

namespace tShader.Editor
{
	// P6l: where the leave-unsaved question stands. None: nothing is pending. Requested: an action wants to replace the graph while it has unsaved changes and the
	// panel has not opened the popup yet. Asking: the popup is open. Naming: Save was chosen for a graph that has no file, and the Save As box is open.
	public enum LeaveStage
	{
		None,
		Requested,
		Asking,
		Naming
	}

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
		// P6a: the keybind that opens and closes the editor (Settings > Controls > Mod Controls; default: the comma key)
		private ModKeybind toggleKeybind;
		private UiSound Sound => ModContent.GetInstance<UiSound>();
		// Internal clipboard for Ctrl + C / Ctrl + V. It survives switching graphs, not the game.
		public EditorClipboard Clipboard { get; set; }
		// Undo/redo snapshots of the graph being edited; reset whenever another graph is opened or created.
		public EditorHistory History { get; } = new EditorHistory();
		// P4b4d: the name (no extension) of the Graphs\ file this graph was last opened from or saved to. Null when it has none (a new graph, or one opened
		// from docs\TestGraphs), so Save asks for a name.
		public string SavedName { get; private set; }
		// P6l: the leave-unsaved question (replaces the press-twice warning of P4b4d). The action that wanted to replace the graph waits in pendingLeave until the
		// player answers the popup: Save or Leave carry it on (FinishLeave), the x, Escape or a click outside drop it (CancelLeave).
		public LeaveStage LeaveStage { get; private set; }
		// True while the question is open; the preview panel is hidden meanwhile so nothing sits on top of the popup.
		public bool LeaveActive => LeaveStage != LeaveStage.None;
		private System.Func<string> pendingLeave;

		private readonly GraphFolders folders = new GraphFolders();
		// canonical JSON of the graph at the last open / new / save; the graph is "unsaved" when it differs
		private string savedText;
		private int editCount;
		private int unsavedFor = -1;
		private bool unsaved;

		private int version;
		// P6k2: counts every change to the graph (edits, undo and redo, loading another graph). The thumbnails recompute their cut graph's signature only when it moves.
		public int Version => version;
		private int signatureVersion = -1;
		private string currentSignature;
		private string compiledSignature;
		private int costVersion = -1;
		private GraphCostResult cost;
		// something that may have changed the graph happened since the last recorded step (set by MarkChanged and NoteMoved, cleared by CommitHistory)
		private bool historyPending;

		// P5b: keeps an exception in the editor from crashing the game; see CrashGuard.
		private readonly CrashGuard guard = new CrashGuard("editor");
		public CrashGuard Guard => guard;

		public override void Load()
		{
			toggleKeybind = KeybindLoader.RegisterKeybind(Mod, "ToggleEditor", Keys.OemComma);
		}

		public override void Unload()
		{
			toggleKeybind = null;
		}

		// Shows the editor (creating a new graph when none is open) or hides it. Used by "/tshader editor" with no argument and by the keybind.
		public string Toggle()
		{
			if (Visible) {
				Hide();
				Sound?.Play(UiSoundKind.Close);
				return "Editor hidden.";
			}
			if (Graph == null)
				NewGraph();
			Show();
			Sound?.Play(UiSoundKind.Open);
			return "Editor shown: " + Graph.Name + ".";
		}

		public void Show()
		{
			Visible = true;
			guard.Reset();
		}

		public void Hide()
		{
			Visible = false;
			CancelLeave();
		}

		// "/tshader editor ..." (args are what follows the word editor).
		public string RunCommand(string[] args)
		{
			if (!DevToolGuard.Allowed)
				return "tShader editor only runs in singleplayer.";
			if (args.Length == 0)
				return Toggle();
			string verb = args[0].ToLowerInvariant();
			if (verb == "new")
				return New();
			if (verb == "save")
				return SaveCommand(string.Join(" ", args.Skip(1)));
			if (verb == "export")
				return Export();
			if (verb == "import") {
				string importPath = string.Join(" ", args.Skip(1)).Trim();
				if (importPath.Length == 0)
					return "Usage: /tshader editor import <path to a .fx made by tShader> (or use the Import button).";
				return AskLeave("import " + Path.GetFileName(importPath), () => Import(importPath));
			}
			if (verb == "throw")
				return ThrowTest(args.Length > 1 ? args[1].ToLowerInvariant() : "");
			string name = string.Join(" ", verb == "open" ? args.Skip(1) : args).Trim();
			if (name.Length == 0)
				return "Usage: /tshader editor open <name>.";
			return Open(name);
		}

		// "/tshader editor save [name]": no name saves to the graph's own Graphs\ file.
		private string SaveCommand(string text)
		{
			if (Graph == null)
				return "No graph is open. Use /tshader editor new or /tshader editor open <name> first.";
			if (text.Trim().Length == 0) {
				if (SavedName == null)
					return "This graph has no file yet. Use /tshader editor save <name>.";
				return Save(null);
			}
			string problem = CheckSaveName(text);
			if (problem != null) {
				SetMessage(problem, false);
				return problem;
			}
			return Save(text);
		}

		// A new graph with one Output node. Unsaved changes in the current graph ask the leave-unsaved question first (P6l).
		public string New()
		{
			return AskLeave("start a new graph", NewNow);
		}

		private string NewNow()
		{
			NewGraph();
			Show();
			string text = "Editor: new graph. Save it with the Save button or Ctrl+Shift+S.";
			SetMessage(text, true);
			return text;
		}

		// Opens a graph by bare name (Graphs first, then docs\TestGraphs) or by a path with an extension inside the mod source folder.
		// Unsaved changes in the current graph ask the leave-unsaved question first (P6l).
		public string Open(string name)
		{
			if (!DevToolGuard.Allowed)
				return "tShader editor only runs in singleplayer.";
			return AskLeave("open " + name.Trim(), () => OpenNow(name));
		}

		private string OpenNow(string name)
		{
			GraphLoadResult loaded = new GraphLoader().Load(Mod, name, "editor");
			if (loaded.Error != null)
				return Fail(loaded.Error);
			Graph = loaded.Graph;
			SourceName = Path.GetFileNameWithoutExtension(loaded.FullPath);
			string savedFolder = Path.Combine(loaded.Root, folders.Saved);
			SavedName = string.Equals(Path.GetDirectoryName(loaded.FullPath), savedFolder, System.StringComparison.OrdinalIgnoreCase) ? SourceName : null;
			ResetCompileState();
			ResetHistory();
			MarkSaved();
			Show();
			string text = "Editor: opened " + Graph.Name + " (" + Graph.Nodes.Count + " node(s), " + Graph.Edges.Count + " wire(s)).";
			SetMessage(text, true);
			return text;
		}

		// P4b4d: the graph differs from what was last opened or saved (a node move counts). Recomputed only after an edit.
		public bool IsUnsaved()
		{
			if (Graph == null || savedText == null)
				return false;
			if (unsavedFor != editCount) {
				unsaved = !string.Equals(savedText, new GraphJson().ToJson(Graph), System.StringComparison.Ordinal);
				unsavedFor = editCount;
			}
			return unsaved;
		}

		private void MarkSaved()
		{
			savedText = new GraphJson().ToJson(Graph);
			editCount++;
			unsavedFor = -1;
		}

		// The name the Save As box starts with.
		public string DefaultSaveName => SavedName ?? SourceName;

		// Null when the graph can be saved under this name; otherwise the reason (the Save As box shows it). A name that belongs to another file is refused.
		public string CheckSaveName(string text)
		{
			string name = folders.Clean(text);
			string problem = folders.NameProblem(name);
			if (problem != null)
				return problem;
			string folder = ModSourceFinder.Find(Mod);
			if (folder != null && !string.Equals(name, SavedName, System.StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(folder, folders.FileFor(name))))
				return "A graph named " + name + " already exists. Pick another name.";
			return null;
		}

		// Saves to Graphs\<name>.json (name null: the graph's own file, SavedName). A new name also becomes the graph's name and the name of the generated shader.
		// Compile state and the preview are not touched.
		public string Save(string name)
		{
			if (!DevToolGuard.Allowed || Graph == null)
				return "tShader editor only runs in singleplayer.";
			string folder = ModSourceFinder.Find(Mod);
			if (folder == null)
				return Fail("Mod source folder not found (see client.log).");
			string target = name == null ? SavedName : folders.Clean(name);
			if (target == null)
				return Fail("This graph has no file yet: use Save As (Ctrl+Shift+S).");
			string problem = CheckSaveName(target);
			if (problem != null)
				return Fail(problem);
			CommitHistory();
			if (name != null && !string.Equals(Graph.Name, target, System.StringComparison.Ordinal)) {
				Graph.Name = target;
				historyPending = true;
				CommitHistory();
			}
			string relative = folders.FileFor(target);
			if (!new GraphJson().Save(Graph, Path.Combine(folder, relative), out string error))
				return Fail("Could not save " + relative + ": " + error);
			SavedName = target;
			SourceName = target;
			MarkSaved();
			string text = "Saved " + relative + " (" + Graph.Nodes.Count + " node(s), " + Graph.Edges.Count + " wire(s)).";
			SetMessage(text, true);
			Sound?.Play(UiSoundKind.Success);
			return text;
		}

		// The Open list: saved graphs, then test graphs.
		public List<GraphFileEntry> ListGraphFiles()
		{
			string folder = ModSourceFinder.Find(Mod);
			return folder == null ? new List<GraphFileEntry>() : folders.List(Path.GetFullPath(folder));
		}

		private string Fail(string text)
		{
			SetMessage(text, false);
			return text;
		}

		// P6l: every action that replaces the graph (Open, New, Import) goes through here. With nothing unsaved (or no graph yet) carryOn runs at once and its text is
		// returned. Otherwise the editor is shown, carryOn waits, and the panel opens the popup on its next frame; the returned text says so (for a chat command).
		// carryOn's own result reaches the player through the status line, as it always did.
		public string AskLeave(string what, System.Func<string> carryOn)
		{
			if (Graph == null || !IsUnsaved())
				return carryOn();
			pendingLeave = carryOn;
			LeaveStage = LeaveStage.Requested;
			Show();
			return "Unsaved changes in " + Graph.Name + ". Answer the popup in the editor (Save or Leave) to " + what + ", or cancel it.";
		}

		// The panel opened the popup.
		public void LeaveAsking()
		{
			if (LeaveStage == LeaveStage.Requested)
				LeaveStage = LeaveStage.Asking;
		}

		// Save was chosen for a graph with no file: the Save As box is open and the action stays pending.
		public void LeaveNaming()
		{
			if (pendingLeave != null)
				LeaveStage = LeaveStage.Naming;
		}

		// The x, Escape, a click outside, a refused save, or the editor hiding: nothing changes and the action is forgotten.
		public void CancelLeave()
		{
			pendingLeave = null;
			LeaveStage = LeaveStage.None;
		}

		// Save or Leave was answered (and the save worked): clears the question first, then carries the action on.
		public void FinishLeave()
		{
			System.Func<string> action = pendingLeave;
			CancelLeave();
			action?.Invoke();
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
			PruneSplitWires();
			version++;
			editCount++;
			historyPending = true;
			SyncPreviewValues();
		}

		// P6g: whatever the edit was, a Split may now have fewer outputs than before. The wires that left the outputs that went away are removed here,
		// before the undo step is recorded, so the edit and the removal are one step (Ctrl+Z puts both back).
		private void PruneSplitWires()
		{
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (Graph == null || table == null)
				return;
			int removed = new GraphEditing().PruneSplitWires(Graph, table);
			if (removed > 0)
				SetMessage(removed == 1 ? "1 wire was removed: it left a Split output that no longer exists (its input got narrower). Ctrl+Z brings it back." : removed + " wires were removed: they left Split outputs that no longer exist (their input got narrower). Ctrl+Z brings them back.", true);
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
			editCount++;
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
			editCount++;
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
			if (!ok)
				Sound?.Play(UiSoundKind.Fail);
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

		// P5c: replaces the open graph with the graph embedded in a shader tShader generated (GraphEmbed.Extract; positions are kept, the round trip is exact).
		// A path that is not rooted is relative to the mod source folder. The imported graph has no Graphs\ file yet (use Save As); its name is the .fx file name.
		// A .fx without the graph block (hand-written, or from before P5a) is refused with a message and nothing changes.
		public string Import(string path)
		{
			if (!DevToolGuard.Allowed)
				return "tShader editor only runs in singleplayer.";
			path = (path ?? "").Trim().Trim('"');
			string full = Path.IsPathRooted(path) ? path : Path.Combine(ModSourceFinder.Find(Mod) ?? "", path);
			if (!full.EndsWith(".fx", System.StringComparison.OrdinalIgnoreCase))
				return Fail("Import reads a .fx file that tShader generated.");
			if (!File.Exists(full))
				return Fail("File not found: " + full);
			string text;
			try {
				text = File.ReadAllText(full);
			}
			catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException) {
				return Fail("Could not read " + Path.GetFileName(full) + ": " + ex.Message);
			}
			GraphModel imported = new GraphEmbed().Extract(text, out string error);
			if (imported == null)
				return Fail("Not imported: " + error + " Only shaders generated by tShader carry a graph.");
			new GraphLoader().Clean(imported);
			Graph = imported;
			SourceName = Path.GetFileNameWithoutExtension(full);
			ResetCompileState();
			ResetHistory();
			SavedName = null;
			MarkSaved();
			Show();
			string message = "Editor: imported " + Path.GetFileName(full) + " (" + Graph.Nodes.Count + " node(s), " + Graph.Edges.Count + " wire(s)). Use Save As to keep it in Graphs.";
			SetMessage(message, true);
			return message;
		}

		// P5a: the Export button and "/tshader editor export": writes the graph as <name>.fx, <name>.fxc and a C# stub into the target mod's folder
		// (TShaderConfig.TargetModFolder). It uses the graph as it is now, saved or not, under the name the generated shader already has.
		// P5a2: the folder the last successful button export went to; the command reuses it (without a dialog).
		private string exportFolder;

		public string Export(string outputFolder = null)
		{
			if (!DevToolGuard.Allowed || Graph == null)
				return "tShader editor only runs in singleplayer.";
			string folder = ModSourceFinder.Find(Mod);
			if (folder == null)
				return Fail("Mod source folder not found (see client.log).");
			string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			ExportOutcome outcome = new ModExporter().Export(Mod, Graph, root, SourceName, outputFolder ?? exportFolder);
			if (outcome.Error == null && outputFolder != null)
				exportFolder = outputFolder;
			string text = outcome.Error ?? outcome.Summary;
			SetMessage(text, outcome.Error == null);
			if (outcome.Error == null)
				Sound?.Play(UiSoundKind.Success);
			return text;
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
			if (!LastOk)
				Sound?.Play(UiSoundKind.Fail);
			return reply;
		}

		// While a popup text field is open, Enter must not also open the chat box: chatRelease is what makes the game treat Enter as a fresh press.
		// Keybinds and hover text while the cursor is over the window are handled by UiOcclusion.
		public override void PostUpdateInput()
		{
			if (TextCaptured && Visible && DevToolGuard.Allowed && !Main.gameMenu)
				Main.chatRelease = false;
			CheckToggleKey();
		}

		// P6a: UiOcclusion switches off every trigger while the cursor is over the editor, and that includes this keybind, so the key is read from the keyboard
		// state directly (the way the editor's own hotkeys are): a press this frame of any key the player assigned. It is ignored while any text field is
		// being typed in (the editor's popups, value fields and color picker, the vanilla chat, a sign), in the main menu and outside singleplayer.
		private void CheckToggleKey()
		{
			if (toggleKeybind == null || !DevToolGuard.Allowed || Main.gameMenu)
				return;
			if (TextCaptured || ModContent.GetInstance<PreviewSystem>().TextCaptured || PlayerInput.WritingText || Main.drawingPlayerChat || Main.editSign)
				return;
			foreach (string name in toggleKeybind.GetAssignedKeys()) {
				if (System.Enum.TryParse(name, out Keys key) && Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key)) {
					Toggle();
					return;
				}
			}
		}

		// P5b: the editor failed three frames in a row. Close it and keep the work: an unsaved graph goes to Graphs\_recovery.json.
		private void TripEditor()
		{
			Hide();
			SaveRecovery();
		}

		private void SaveRecovery()
		{
			try {
				if (Graph == null || (SavedName != null && !IsUnsaved()))
					return;
				string folder = ModSourceFinder.Find(Mod);
				if (folder == null)
					return;
				string path = Path.Combine(folder, folders.FileFor("_recovery"));
				if (new GraphJson().Save(Graph, path, out string error))
					Main.NewText("tShader: your graph was saved to " + folders.FileFor("_recovery") + " (open it from the Open list).", Microsoft.Xna.Framework.Color.LightGreen);
				else
					Mod.Logger.Warn("tShader: recovery save failed: " + error);
			}
			catch (System.Exception e) {
				Mod.Logger.Warn("tShader: recovery save failed: " + e.Message);
			}
		}

		// P5b test hooks: "/tshader editor throw draw | trip | preview | timer | command". Each makes the named guarded path fail on purpose.
		private string ThrowTest(string what)
		{
			if (what == "draw") {
				guard.ThrowFrames = 1;
				return "The next editor frame throws once. Expected: the window keeps working and the status line shows an internal error.";
			}
			if (what == "trip") {
				guard.ThrowFrames = 3;
				return "The next 3 editor frames throw. Expected: the editor closes, a red chat line, and an unsaved graph goes to Graphs\\_recovery.json.";
			}
			if (what == "preview") {
				ModContent.GetInstance<PreviewSystem>().Guard.ThrowFrames = 1;
				return "The next preview frame throws once. Expected: the preview keeps working (its message shows an internal error).";
			}
			if (what == "timer") {
				ModContent.GetInstance<ShaderWatcher>().Guard.ThrowFrames = 1;
				return "The next compile in the .fx watcher throws once. Expected: one red chat line, the game keeps running (save a watched .fx to trigger it).";
			}
			if (what == "command")
				throw new System.InvalidOperationException("tShader test fault in the command");
			return "Usage: /tshader editor throw draw | trip | preview | timer | command (test hooks for the crash guards).";
		}

		private void NewGraph()
		{
			Graph = new GraphModel { Name = "Untitled" };
			SourceName = "Untitled";
			ResetCompileState();
			Graph.Nodes.Add(new GraphNode { Id = "n1", Type = "Output", X = 200f, Y = 0f });
			ResetHistory();
			SavedName = null;
			MarkSaved();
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
				guard.RunFrame(Mod, Main.spriteBatch, () => panel.Draw(this, Main.spriteBatch), text => SetMessage("Internal error: " + text + " (see client.log)", false), TripEditor);
				return true;
			}, InterfaceScaleType.UI));
		}
	}
}