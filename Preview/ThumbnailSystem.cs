using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Codegen;
using tShader.Core.Compile;
using tShader.Core.Graph;
using tShader.Editor;

namespace tShader.Preview
{
	// P6k2: the per-node thumbnails. A node with its thumbnail open shows what the graph produces at that node, live: its probe shader (the graph cut at the node,
	// P6k1) is compiled by fxc in the background and drawn into the node. A thumbnail borrows the preview's textures, parameter values and time, so sliders, the
	// Hex box and Time move it with no recompile; it recompiles only when the signature of its cut graph (or the chosen output) changes, 300 ms after the last change.
	// The effect is drawn straight into the editor's canvas with a nested SpriteBatch pass, the way the preview panel draws its quad (no render targets).
	// Open or closed lives here for the session only; nothing is written to the graph. Dev-tool rule: the editor only calls this in singleplayer.
	public class ThumbnailSystem : ModSystem
	{
		private class Thumb
		{
			public readonly ShaderHelper Helper = new ShaderHelper();
			// which output is shown (an index into the node's outputs)
			public int Port;
			public int Version = -1;
			public int SignedPort = -1;
			public string Signature;
			public long ChangedAt;
			public bool Pending;
			// the HLSL last handed to fxc: the same text again needs no compile
			public string LastHlsl;
			public int Request;
			// the last emit problem: the cut cannot be probed. Retried whenever the graph changes, because the cause may be somewhere else in the graph.
			public bool EmitFailed;
			// shown inside the thumbnail instead of the picture: an emit problem or the first fxc error
			public string Error;
		}

		// ids of the nodes whose thumbnail is open; the editor's layout reads this to grow those nodes
		public readonly HashSet<string> Open = new HashSet<string>();
		private readonly Dictionary<string, Thumb> thumbs = new Dictionary<string, Thumb>();
		// P6k4: one dedicated worker thread (not the .NET thread pool) takes jobs from this list, newest job per node only. A pool thread per compile blocked on a lock
		// starved the pool when many thumbnails were open, which deadlocked the game's own FastParallel light blur and then crashed the game.
		private class CompileJob
		{
			public string Id;
			public int Request;
			public string Path;
		}
		private readonly object queueLock = new object();
		private readonly List<CompileJob> jobs = new List<CompileJob>();
		private bool workerRunning;
		private int nextRequest;
		private GraphModel trackedGraph;
		private string sourceRoot;

		// keeps an exception in a background compile or its callback from killing the game; see CrashGuard
		public readonly CrashGuard Guard = new CrashGuard("thumbnails");

		// P6k3: there is no limit on open thumbnails (P6k2 capped them at 4). Compiles run one at a time on a single worker thread, so many open ones just fill in one by one.
		public void Toggle(string id)
		{
			if (Open.Contains(id))
				Close(id);
			else
				OpenOne(id);
		}

		private void OpenOne(string id)
		{
			if (Open.Add(id))
				thumbs[id] = new Thumb();
		}

		// P6k3: the "Expand nodes" button. Opens the thumbnail of every given node id that is not open yet.
		public void OpenAll(IEnumerable<string> ids)
		{
			foreach (string id in ids)
				OpenOne(id);
		}

		// Click on an open thumbnail: the node's next output (the node has outputCount of them live).
		public void CyclePort(string id, int outputCount)
		{
			if (outputCount > 1 && thumbs.TryGetValue(id, out Thumb thumb))
				thumb.Port = (thumb.Port + 1) % outputCount;
		}

		private void Close(string id)
		{
			Open.Remove(id);
			if (thumbs.TryGetValue(id, out Thumb thumb)) {
				thumb.Helper.Unload();
				thumbs.Remove(id);
			}
		}

		public void CloseAll()
		{
			foreach (Thumb thumb in thumbs.Values)
				thumb.Helper.Unload();
			thumbs.Clear();
			Open.Clear();
			lock (queueLock)
				jobs.Clear();
		}

		public override void OnWorldUnload()
		{
			CloseAll();
		}

		public override void Unload()
		{
			CloseAll();
		}

		// Every frame while the editor is open. Costs nothing with no thumbnail open. A node that was deleted or changed into one with no thumbnail is closed;
		// opening another graph closes them all.
		public void Update(EditorSystem editor, GraphModel graph, NodeTable table, EditorLayout layout, EditorControls c)
		{
			if (!ReferenceEquals(graph, trackedGraph)) {
				CloseAll();
				trackedGraph = graph;
			}
			if (Open.Count == 0 || graph == null || table == null)
				return;
			PreviewSystem preview = ModContent.GetInstance<PreviewSystem>();
			long now = Environment.TickCount64;
			foreach (string id in Open.ToList()) {
				GraphNode node = graph.Nodes.FirstOrDefault(n => n != null && n.Id == id);
				NodeDef def = node == null ? null : table.Get(node.Type);
				int count = def == null ? 0 : layout.OutputCount(node, def);
				if (node == null || def == null || def.IsOutput || count == 0 || !thumbs.TryGetValue(id, out Thumb thumb)) {
					Close(id);
					continue;
				}
				if (thumb.Port >= count)
					thumb.Port = 0;
				string port = def.Outputs[thumb.Port].Name;
				if (thumb.Version != editor.Version || thumb.SignedPort != thumb.Port) {
					string signature = Signature(graph, table, node, port);
					thumb.Version = editor.Version;
					thumb.SignedPort = thumb.Port;
					if (signature != thumb.Signature || thumb.EmitFailed) {
						thumb.Signature = signature;
						thumb.ChangedAt = now;
						thumb.Pending = true;
					}
				}
				if (thumb.Pending && now - thumb.ChangedAt >= c.ThumbDebounceMs && ReferenceEquals(preview.Graph, graph))
					StartCompile(thumb, node, graph, port);
			}
		}

		// The signature of the cut graph (only the nodes upstream of this one) plus the output, so an edit elsewhere in the graph never recompiles the thumbnail.
		private string Signature(GraphModel graph, NodeTable table, GraphNode node, string port)
		{
			SortResult sorted = new GraphSorter().SortFrom(graph, table, node);
			HashSet<string> ids = new HashSet<string>(sorted.Order.Where(n => n.Id != null).Select(n => n.Id));
			GraphModel cut = new GraphModel { Name = graph.Name, Profile = graph.Profile };
			cut.Nodes.AddRange(sorted.Order);
			cut.Edges.AddRange(graph.Edges.Where(e => e != null && e.ToNode != null && ids.Contains(e.ToNode)));
			return new GraphSignature().Of(cut, table) + "probe " + node.Id + "." + port + "\n";
		}

		// Main thread: emit the probe now (the graph may change under a background thread), then fxc in the background. Compiles run one at a time.
		private void StartCompile(Thumb thumb, GraphNode node, GraphModel graph, string port)
		{
			thumb.Pending = false;
			if (sourceRoot == null)
				sourceRoot = ModSourceFinder.Find(Mod);
			if (sourceRoot == null) {
				thumb.Error = "Mod source folder not found.";
				thumb.EmitFailed = true;
				thumb.LastHlsl = null;
				return;
			}
			EmitResult emitted = new GraphGen().EmitFor(Mod, graph, sourceRoot, "thumbnail " + node.Id, out string error, node.Id, port);
			if (error != null) {
				thumb.Error = emitted != null && emitted.Errors.Count > 0 ? emitted.Errors[0] : error;
				thumb.EmitFailed = true;
				thumb.LastHlsl = null;
				return;
			}
			thumb.EmitFailed = false;
			if (emitted.Hlsl == thumb.LastHlsl)
				return;
			thumb.LastHlsl = emitted.Hlsl;
			thumb.Error = null;
			string path = Path.Combine(new GraphFolders().ProbeFolder, "thumb_" + node.Id + "_" + port + ".fx");
			try {
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, emitted.Hlsl, new UTF8Encoding(false));
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				thumb.Error = "Could not write the probe: " + ex.Message;
				thumb.LastHlsl = null;
				return;
			}
			int request = ++nextRequest;
			thumb.Request = request;
			string id = node.Id;
			lock (queueLock) {
				// a newer job for the same node replaces the one still waiting: only the latest graph is worth compiling
				jobs.RemoveAll(j => j.Id == id);
				jobs.Add(new CompileJob { Id = id, Request = request, Path = path });
				if (!workerRunning) {
					workerRunning = true;
					new Thread(CompileWorker) { IsBackground = true, Name = "tShader thumbnail compiler" }.Start();
				}
			}
		}

		// Worker thread: takes jobs until the list is empty, then ends (the next job starts a new one). Never touches the GPU; results go back through the main thread.
		private void CompileWorker()
		{
			FxcRunner runner = ModContent.GetInstance<FxcRunner>();
			while (true) {
				CompileJob job;
				lock (queueLock) {
					if (jobs.Count == 0) {
						workerRunning = false;
						return;
					}
					job = jobs[0];
					jobs.RemoveAt(0);
				}
				Guard.Safe(Mod, () => {
					FxcResult result = runner.Compile(job.Path);
					Main.QueueMainThreadAction(() => Guard.Safe(Mod, () => OnCompiled(job.Id, job.Request, result)));
				});
			}
		}

		// Main thread. A result for a thumbnail that was closed, or that has asked for a newer compile since, is dropped.
		private void OnCompiled(string id, int request, FxcResult result)
		{
			if (!thumbs.TryGetValue(id, out Thumb thumb) || thumb.Request != request)
				return;
			if (!result.Ok) {
				thumb.Error = result.MissingFxc || result.Errors.Count == 0 ? "fxc failed (press Compile in the editor for details)" : result.Errors[0];
				return;
			}
			if (!thumb.Helper.LoadFromBytes(result.Bytes, out string loadError)) {
				thumb.Error = "load failed: " + loadError;
				return;
			}
			thumb.Error = null;
		}

		// Draws the open thumbnail of a node at pos (canvas units). Called from inside the canvas batch (matrix and raster are that batch's); the batch is
		// ended and restarted around the effect pass and is in the same state again when this returns.
		public void Draw(SpriteBatch spriteBatch, GraphNode node, NodeDef def, Vector2 pos, int outputCount, Matrix matrix, RasterizerState raster, EditorControls c, EditorLayout layout)
		{
			if (!thumbs.TryGetValue(node.Id, out Thumb thumb))
				return;
			float size = c.ThumbSize;
			UiDraw.FillF(spriteBatch, pos - new Vector2(1f), new Vector2(size + 2f), c.ThumbBorder);
			DrawChecker(spriteBatch, pos, size, c);

			PreviewSystem preview = ModContent.GetInstance<PreviewSystem>();
			string note = null;
			Color noteColor = c.MenuDim;
			if (!ReferenceEquals(preview.Graph, trackedGraph))
				note = "Compile first";
			else if (thumb.Error != null) {
				note = thumb.Error;
				noteColor = c.ThumbError;
			}
			else if (!thumb.Helper.Loaded)
				note = "compiling...";

			if (note == null)
				DrawEffect(spriteBatch, thumb, preview, pos, size, matrix, raster);
			else {
				int line = 0;
				foreach (string text in UiDraw.Wrap(note, c.ValueTextScale, (int)size - 8)) {
					if (line == 5)
						break;
					UiDraw.Text(spriteBatch, text, pos + new Vector2(4f, 16f + line * 13f), noteColor, c.ValueTextScale);
					line++;
				}
			}

			string label = layout.OutputLabel(node, def, Math.Min(thumb.Port, def.Outputs.Count - 1)) + (outputCount > 1 ? "  (click: next)" : "");
			UiDraw.FillF(spriteBatch, pos, new Vector2(UiDraw.TextWidth(label, c.ValueTextScale) + 6f, 13f), c.ThumbLabelBack);
			UiDraw.Text(spriteBatch, label, pos + new Vector2(3f, 0f), Color.White, c.ValueTextScale);
		}

		// Light and dark squares, so a probe's alpha shows.
		private void DrawChecker(SpriteBatch spriteBatch, Vector2 pos, float size, EditorControls c)
		{
			UiDraw.FillF(spriteBatch, pos, new Vector2(size), c.ThumbCheckA);
			float cell = c.ThumbCheckCell;
			int cells = (int)Math.Ceiling(size / cell);
			for (int y = 0; y < cells; y++) {
				for (int x = 0; x < cells; x++) {
					if ((x + y) % 2 == 0)
						continue;
					Vector2 at = pos + new Vector2(x * cell, y * cell);
					UiDraw.FillF(spriteBatch, at, new Vector2(Math.Min(cell, pos.X + size - at.X), Math.Min(cell, pos.Y + size - at.Y)), c.ThumbCheckB);
				}
			}
		}

		// The preview panel's quad pass, in the canvas: premultiplied output through the thumbnail's own effect, slots 1 to 3 bound on the device.
		private void DrawEffect(SpriteBatch spriteBatch, Thumb thumb, PreviewSystem preview, Vector2 pos, float size, Matrix matrix, RasterizerState raster)
		{
			ShaderHelper helper = thumb.Helper;
			preview.PushParams(helper);
			preview.ApplyTexturesTo(helper);
			GraphicsDevice device = Main.instance.GraphicsDevice;
			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, raster, helper.Effect, matrix);
			helper.Apply();
			foreach (int slot in preview.Slots) {
				Texture2D slotTexture = slot == 0 ? null : preview.TextureFor(slot);
				if (slotTexture == null)
					continue;
				device.Textures[slot] = slotTexture;
				device.SamplerStates[slot] = SamplerState.LinearWrap;
			}
			Texture2D sprite = preview.TextureFor(0) ?? TextureAssets.MagicPixel.Value;
			spriteBatch.Draw(sprite, pos, null, Color.White, 0f, Vector2.Zero, new Vector2(size / sprite.Width, size / sprite.Height), SpriteEffects.None, 0f);
			spriteBatch.End();
			foreach (int slot in preview.Slots) {
				if (slot > 0)
					device.Textures[slot] = null;
			}
			spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, raster, null, matrix);
		}
	}
}