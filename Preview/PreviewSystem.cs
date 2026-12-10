using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;
using tShader.Core.Graph;

namespace tShader.Preview
{
	// P3: the preview. Holds the graph being previewed and drives the panel (PreviewPanel draws it).
	// Two kinds of change, decided by GraphSignature:
	//  - values only (an exposed Float/Color value): set as effect parameters through ShaderHelper, no HLSL, no fxc;
	//  - anything else (nodes, wires, names, profile, unexposed values): GraphGen writes the .fx and the P1c watcher recompiles and hot-swaps it.
	// Until the P4 editor exists the graph comes from a JSON file in the mod source folder, which is watched (300 ms debounce).
	// Sliders edit the in-memory graph only (nothing is saved until P4b); reloading the file replaces them with the file's values.
	// Dev-tool rule: singleplayer only; nothing is drawn or loaded otherwise.
	public class PreviewSystem : ModSystem
	{
		public bool Visible { get; private set; }
		public GraphModel Graph { get; private set; }
		public List<PreviewParam> Params { get; } = new List<PreviewParam>();
		public List<int> Slots { get; } = new List<int> { 0 };
		public bool Additive;
		public bool BlackBackdrop;
		// P6d: a text field of the preview panel (slider number, Hex box) is open; the editor's hotkeys and the editor keybind stay off while it is
		public bool TextCaptured;
		// A problem from the last generate or reload, shown in red in the panel; empty when all is well.
		public string Message { get; private set; } = "";

		private PreviewPanel panel = new PreviewPanel();
		private PreviewTextures textures = new PreviewTextures();
		private NodeValueReader reader = new NodeValueReader();
		private string[] slotName = { "white", "noise", "noise", "noise" };
		private Texture2D[] fileTextures = new Texture2D[4];
		// P4b4c: the file (full path) each slot was last loaded from because a Texture Sample node names it; null for a slot no node file feeds
		private string[] fileKey = new string[4];
		private string sourceRoot;
		// The first problem the last SyncFiles met (a slot error or an unreadable file), or null.
		public string TextureWarning { get; private set; }
		private bool texturesDirty = true;
		private string lastSignature;
		private string lastFx;
		private string jsonName;
		private FileSystemWatcher jsonWatcher;
		private System.Threading.Timer jsonTimer;
		private object jsonLock = new object();

		// P5b: keeps an exception in the preview from crashing the game; see CrashGuard.
		public readonly CrashGuard Guard = new CrashGuard("preview");

		public void Show()
		{
			Visible = true;
			texturesDirty = true;
			Guard.Reset();
		}

		public void Hide()
		{
			Visible = false;
		}

		// "/tshader preview ..." (args are what follows the word preview).
		public string RunCommand(string[] args)
		{
			if (!DevToolGuard.Allowed)
				return "tShader preview only runs in singleplayer.";
			if (args.Length == 0) {
				if (Visible) {
					Hide();
					return "Preview hidden.";
				}
				Show();
				return "Preview shown." + (Graph == null ? " Nothing loaded yet: /tshader preview <graph name>." : "");
			}
			string first = args[0].ToLowerInvariant();
			if (first == "off") {
				Detach();
				ModContent.GetInstance<ShaderWatcher>().Stop();
				Hide();
				return "Preview closed.";
			}
			if (first == "tex") {
				if (args.Length < 3 || !int.TryParse(args[1], out int slot))
					return "Usage: /tshader preview tex <slot 0-3> <white|checker|gradient|noise|path to a png>";
				return SetSlot(slot, string.Join(" ", args.Skip(2)));
			}
			return Open(string.Join(" ", args));
		}

		// Loads docs\TestGraphs\<name>.json (or a path inside the mod source folder), previews it and watches the file.
		private string Open(string name)
		{
			GraphLoadResult loaded = new GraphLoader().Load(Mod, name, "preview");
			if (loaded.Error != null)
				return loaded.Error;
			string reply = Submit(loaded.Graph, loaded.Root, Path.GetFileNameWithoutExtension(loaded.FullPath), true);
			StartJsonWatch(name, loaded.FullPath);
			return reply;
		}

		// Takes a graph (from the file now, from the P4 editor later) and shows it. Returns a reply starting with "Preview" on success.
		// On a problem the previous graph and shader stay as they were and Message says what went wrong.
		public string Submit(GraphModel graph, string root, string baseName, bool show)
		{
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (table == null)
				return "Node table not loaded.";
			ShaderWatcher watcher = ModContent.GetInstance<ShaderWatcher>();
			string fxName = baseName + ".fx";
			string relative = Path.Combine("Assets", "Generated", fxName);
			string fxFull = Path.GetFullPath(Path.Combine(root, relative));
			string signature = new GraphSignature().Of(graph, table);
			bool sameGraph = Graph != null && string.Equals(lastFx, fxFull, StringComparison.OrdinalIgnoreCase);
			bool watching = watcher.WatchedFx != null && string.Equals(watcher.WatchedFx, fxFull, StringComparison.OrdinalIgnoreCase);

			string how;
			if (sameGraph && watching && signature == lastSignature)
				how = "values only, no recompile";
			else {
				GenOutcome outcome = new GraphGen().Generate(Mod, graph, root, fxName);
				if (outcome.Error != null) {
					Message = outcome.Error;
					return outcome.Error;
				}
				if (!sameGraph)
					watcher.Helper.ClearValues();
				if (!watching) {
					string watch = watcher.Start(relative);
					if (!watch.StartsWith("Watching")) {
						Message = watch;
						return watch;
					}
				}
				lastSignature = signature;
				lastFx = fxFull;
				int warnings = outcome.Emitted.Warnings.Count;
				how = (outcome.Unchanged ? "generated HLSL unchanged" : "regenerated HLSL, recompiling") + (warnings > 0 ? ", " + warnings + " warning(s) in client.log" : "");
			}

			Message = "";
			Graph = graph;
			sourceRoot = root;
			fileKey = new string[4];
			RebuildParams(table);
			PushParams(watcher.Helper);
			texturesDirty = true;
			SyncFiles(table);
			if (show)
				Show();
			return "Preview " + graph.Name + ": " + how + " (" + Params.Count + " parameter(s)).";
		}

		// Forgets the graph (the watcher is left alone). Called when the shader on screen is no longer ours.
		public void Detach()
		{
			StopJsonWatch();
			Graph = null;
			Params.Clear();
			Slots.Clear();
			Slots.Add(0);
			lastSignature = null;
			lastFx = null;
			Message = "";
		}

		// Called every frame by the panel: if the P1c watcher moved to another file (or stopped), the graph no longer matches the shader.
		public void CheckAttached(ShaderWatcher watcher)
		{
			if (Graph != null && !string.Equals(watcher.WatchedFx, lastFx, StringComparison.OrdinalIgnoreCase))
				Detach();
		}

		private void RebuildParams(NodeTable table)
		{
			List<PreviewParam> old = new List<PreviewParam>(Params);
			Params.Clear();
			Slots.Clear();
			Slots.Add(0);
			TextureSlotMap slotMap = new TextureSlots().Assign(Graph, table);
			foreach (GraphNode node in Graph.Nodes) {
				NodeDef def = table.Get(node.Type);
				if (def == null)
					continue;
				if (slotMap.SlotOf.TryGetValue(node.Id, out int slot) && slot >= 0 && slot <= 3 && !Slots.Contains(slot))
					Slots.Add(slot);
				if (!def.IsProperty || def.Outputs.Count != 1 || !reader.Exposed(node, def))
					continue;
				int count = PortRules.Components(def.Outputs[0].Type);
				List<float> value = reader.Numbers(node, def, "value");
				if (value.Count < count)
					continue;
				string label = reader.Text(node, def, "name");
				PreviewParam previous = old.FirstOrDefault(p => p.NodeId == node.Id && p.Value.Length == count);
				if (previous != null && previous.Ranged)
					previous = null;
				PreviewParam param = new PreviewParam {
					NodeId = node.Id, Label = label, Parameter = "u" + label, IsColor = count == 4,
					Value = new float[count], Min = new float[count], Max = new float[count]
				};
				for (int i = 0; i < count; i++) {
					param.Value[i] = value[i];
					ChooseRange(param, i, previous);
				}
				ApplyRange(node, def, param);
				Params.Add(param);
			}
			Slots.Sort();
		}

		// Floats run from 0 (or minus the limit when the value is negative) to about twice the value, at least 1. Colors run 0 to 1 (more if above 1).
		private void ChooseRange(PreviewParam param, int i, PreviewParam previous)
		{
			float v = param.Value[i];
			if (previous != null && v >= previous.Min[i] && v <= previous.Max[i]) {
				param.Min[i] = previous.Min[i];
				param.Max[i] = previous.Max[i];
				return;
			}
			if (param.IsColor) {
				param.Min[i] = 0f;
				param.Max[i] = Math.Max(1f, (float)Math.Ceiling(v));
				return;
			}
			AutoRange(v, out param.Min[i], out param.Max[i]);
		}

		// The automatic Float range: 0 (or minus the limit when the value is negative) to about twice the value, at least 1. Also used by the editor's
		// Properties popup to show what the slider runs over when the node has no range of its own.
		public void AutoRange(float v, out float min, out float max)
		{
			float limit = Math.Max(1f, (float)Math.Ceiling(Math.Abs(v) * 2f));
			max = limit;
			min = v < 0f ? -limit : 0f;
		}

		// P6e / P6m: a Float or Vector2 node with its own range (min and max, set in its Properties; a Vector2's X and Y share it) uses it instead of the automatic one; a value outside it still
		// widens it. When the node's range was removed again the automatic range comes back.
		private void ApplyRange(GraphNode node, NodeDef def, PreviewParam param)
		{
			if (param.IsColor)
				return;
			if (reader.Range(node, def, out float low, out float high)) {
				for (int i = 0; i < param.Value.Length; i++) {
					param.Min[i] = Math.Min(low, param.Value[i]);
					param.Max[i] = Math.Max(high, param.Value[i]);
				}
				param.Ranged = true;
			}
			else if (param.Ranged) {
				param.Ranged = false;
				for (int i = 0; i < param.Value.Length; i++)
					ChooseRange(param, i, null);
			}
		}

		// P6k2: public so the node thumbnails can put the preview's current values on their own effects (parameters a thumbnail's shader lacks are skipped).
		public void PushParams(ShaderHelper helper)
		{
			foreach (PreviewParam param in Params)
				PushParam(helper, param);
		}

		private void PushParam(ShaderHelper helper, PreviewParam param)
		{
			if (param.IsColor)
				helper.TrySetParameter(param.Parameter, new Vector4(param.Value[0], param.Value[1], param.Value[2], param.Value[3]));
			else if (param.Value.Length == 2)
				helper.TrySetParameter(param.Parameter, new Vector2(param.Value[0], param.Value[1]));
			else
				helper.TrySetParameter(param.Parameter, param.Value[0]);
		}

		// A slider moved: update the in-memory graph and set the parameter. No HLSL, no fxc.
		public void SetValue(PreviewParam param, int component, float value)
		{
			param.Value[component] = value;
			GraphNode node = Graph?.Nodes.FirstOrDefault(n => n.Id == param.NodeId);
			if (node != null)
				reader.SetNumbers(node, "value", param.Value.ToList());
			PushParam(ModContent.GetInstance<ShaderWatcher>().Helper, param);
		}

		// P4b4a: the editor changed or restored node values. Copies each existing parameter's value from the graph and sets it on the shader: no HLSL,
		// no fxc, and the parameter list itself is left alone (only Compile changes it). A value outside its slider range widens the range.
		public void RefreshValues()
		{
			NodeTable table = ModContent.GetInstance<NodeTableSystem>().Table;
			if (Graph == null || table == null)
				return;
			ShaderHelper helper = ModContent.GetInstance<ShaderWatcher>().Helper;
			foreach (PreviewParam param in Params) {
				GraphNode node = Graph.Nodes.FirstOrDefault(n => n.Id == param.NodeId);
				NodeDef def = node == null ? null : table.Get(node.Type);
				if (def == null || !def.IsProperty)
					continue;
				List<float> value = reader.Numbers(node, def, "value");
				if (value.Count < param.Value.Length)
					continue;
				for (int i = 0; i < param.Value.Length; i++) {
					param.Value[i] = value[i];
					param.Min[i] = Math.Min(param.Min[i], value[i]);
					param.Max[i] = Math.Max(param.Max[i], value[i]);
				}
				ApplyRange(node, def, param);
				PushParam(helper, param);
			}
			SyncFiles(table);
		}

		// P4b4c: loads the files Texture Sample nodes name into the slots TextureSlots gave them, so the preview shows what an export would use. A slot is only
		// reloaded when its file changed (Submit forces a reload). A file that cannot be loaded keeps the slot's old texture and sets TextureWarning.
		private void SyncFiles(NodeTable table)
		{
			TextureWarning = null;
			if (Graph == null || sourceRoot == null)
				return;
			TextureSlots rule = new TextureSlots();
			TextureSlotMap map = rule.Assign(Graph, table);
			if (map.Errors.Count > 0)
				TextureWarning = map.Errors[0];
			for (int slot = 1; slot <= 3; slot++) {
				if (!map.FileOf.TryGetValue(slot, out string file)) {
					fileKey[slot] = null;
					continue;
				}
				string full = rule.Resolve(file, sourceRoot);
				if (string.Equals(fileKey[slot], full, StringComparison.OrdinalIgnoreCase))
					continue;
				fileKey[slot] = full;
				string reply = SetSlot(slot, full);
				if (!reply.StartsWith("Preview slot") && TextureWarning == null)
					TextureWarning = reply;
			}
		}

		// ---- textures ----

		public string SlotLabel(int slot)
		{
			return slotName[slot];
		}

		public Texture2D TextureFor(int slot)
		{
			return slotName[slot] == "file" ? fileTextures[slot] : textures.Get(slotName[slot]);
		}

		// Click on a slot button: next built-in texture (then the loaded file, if there is one), then back to the first.
		public void CycleTexture(int slot)
		{
			if (fileKey[slot] != null)
				return;
			List<string> choices = textures.Names.ToList();
			if (fileTextures[slot] != null)
				choices.Add("file");
			int index = choices.IndexOf(slotName[slot]);
			slotName[slot] = choices[(index + 1) % choices.Count];
			texturesDirty = true;
		}

		// Sets uImageN and textureSizeN for slots 1 to 3 and textureSize0 for the sprite (slot 0 is the texture the quad is drawn with).
		// Only does work after a change; the panel calls it before drawing.
		public void ApplyTextures(ShaderHelper helper)
		{
			if (!texturesDirty)
				return;
			texturesDirty = false;
			for (int slot = 0; slot < 4; slot++) {
				Texture2D texture = TextureFor(slot);
				if (texture == null)
					continue;
				if (slot == 0)
					helper.TrySetParameter("textureSize0", new Vector2(texture.Width, texture.Height));
				else
					helper.SetTexture(slot, texture);
			}
		}

		// P6k2: the same textures as ApplyTextures, set on another helper (a node thumbnail's), every call. ShaderHelper skips values it already holds.
		public void ApplyTexturesTo(ShaderHelper helper)
		{
			for (int slot = 0; slot < 4; slot++) {
				Texture2D texture = TextureFor(slot);
				if (texture == null)
					continue;
				if (slot == 0)
					helper.TrySetParameter("textureSize0", new Vector2(texture.Width, texture.Height));
				else
					helper.SetTexture(slot, texture);
			}
		}

		// Also called by the editor's Texture Sample Load... button (P4b4c).
		public string SetSlot(int slot, string source)
		{
			if (slot < 0 || slot > 3)
				return "Slot must be 0 to 3.";
			source = source.Trim();
			string builtIn = source.ToLowerInvariant();
			if (textures.Has(builtIn)) {
				slotName[slot] = builtIn;
				texturesDirty = true;
				return "Preview slot " + slot + " = " + builtIn + ".";
			}
			string path = Path.IsPathRooted(source) ? source : Path.Combine(ModSourceFinder.Find(Mod) ?? "", source);
			if (!File.Exists(path))
				return "Texture file not found: " + path;
			Texture2D loaded = textures.LoadFile(path, out string error);
			if (loaded == null)
				return "Could not load the texture: " + error;
			Texture2D previous = fileTextures[slot];
			fileTextures[slot] = loaded;
			slotName[slot] = "file";
			texturesDirty = true;
			if (previous != null)
				previous.Dispose();
			return "Preview slot " + slot + " = " + Path.GetFileName(path) + ".";
		}

		// ---- watching the graph file (dev feed until the P4 editor exists) ----

		private void StartJsonWatch(string name, string fullPath)
		{
			StopJsonWatch();
			jsonName = name;
			jsonTimer = new System.Threading.Timer(OnJsonTimer, null, Timeout.Infinite, Timeout.Infinite);
			jsonWatcher = new FileSystemWatcher(Path.GetDirectoryName(fullPath), Path.GetFileName(fullPath)) {
				NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
			};
			jsonWatcher.Changed += (s, e) => QueueReload();
			jsonWatcher.Created += (s, e) => QueueReload();
			jsonWatcher.Renamed += (s, e) => QueueReload();
			jsonWatcher.Error += (s, e) => Mod.Logger.Warn("tShader: graph file watcher error: " + e.GetException().Message);
			jsonWatcher.EnableRaisingEvents = true;
			Mod.Logger.Info("tShader: preview watching " + fullPath);
		}

		private void StopJsonWatch()
		{
			if (jsonWatcher != null) {
				jsonWatcher.EnableRaisingEvents = false;
				jsonWatcher.Dispose();
				jsonWatcher = null;
			}
			lock (jsonLock) {
				jsonTimer?.Dispose();
				jsonTimer = null;
			}
			jsonName = null;
		}

		// Watcher thread: restart the 300 ms debounce.
		private void QueueReload()
		{
			Guard.Safe(Mod, QueueReloadCore);
		}

		private void QueueReloadCore()
		{
			lock (jsonLock) {
				if (jsonTimer == null)
					return;
				try {
					jsonTimer.Change(300, Timeout.Infinite);
				}
				catch (ObjectDisposedException) { }
			}
		}

		// Thread pool thread: hand over to the main thread (GraphicsDevice, chat).
		private void OnJsonTimer(object state)
		{
			Guard.Safe(Mod, () => Main.QueueMainThreadAction(() => Guard.Safe(Mod, Reload)));
		}

		private void Reload()
		{
			if (jsonName == null || Main.gameMenu || !DevToolGuard.Allowed)
				return;
			ShaderWatcher watcher = ModContent.GetInstance<ShaderWatcher>();
			CheckAttached(watcher);
			if (Graph == null) {
				StopJsonWatch();
				return;
			}
			GraphLoadResult loaded = new GraphLoader().Load(Mod, jsonName, "preview");
			string reply;
			if (loaded.Error != null)
				reply = loaded.Error + " (old preview kept)";
			else
				reply = Submit(loaded.Graph, loaded.Root, Path.GetFileNameWithoutExtension(loaded.FullPath), false);
			bool good = reply.StartsWith("Preview");
			if (!good)
				Message = reply;
			Main.NewText("tShader: " + reply, good ? Color.LightGreen : Color.OrangeRed);
		}

		// P6d: while a preview text field is open, Enter must not also open the chat box (same rule as the editor's popups; the editor may be closed).
		public override void PostUpdateInput()
		{
			if (TextCaptured && Visible && DevToolGuard.Allowed && !Main.gameMenu)
				Main.chatRelease = false;
		}

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			int index = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
			if (index < 0)
				return;
			// this panel always draws above the editor, whichever of the two systems adds its layer first
			int editorIndex = layers.FindIndex(l => l.Name == "tShader: Editor");
			if (editorIndex >= 0)
				index = editorIndex + 1;
			layers.Insert(index, new LegacyGameInterfaceLayer("tShader: Preview", delegate {
				Guard.RunFrame(Mod, Main.spriteBatch, () => panel.Draw(this, Main.spriteBatch), text => Message = "Internal error: " + text + " (see client.log)", Hide);
				return true;
			}, InterfaceScaleType.UI));
		}

		public override void Unload()
		{
			StopJsonWatch();
			Texture2D[] files = fileTextures;
			fileTextures = new Texture2D[4];
			Main.QueueMainThreadAction(() => {
				foreach (Texture2D texture in files)
					texture?.Dispose();
			});
			textures.Dispose();
		}
	}
}