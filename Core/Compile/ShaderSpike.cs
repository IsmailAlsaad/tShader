using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using tShader.Common;

namespace tShader.Core.Compile
{
	// P0b spike (temporary; ShaderHelper replaces it in P1). Loads Assets/Effects/TestSpike.fxc two ways and
	// draws a quad with it, so we learn which load paths work on this tModLoader install.
	// Dev-tool rule: singleplayer only, never on a dedicated server.
	public class ShaderSpikeSystem : ModSystem
	{
		private ShaderHelper helper = new ShaderHelper();
		private string activeLabel = "";

		public bool DevToolAllowed => DevToolGuard.Allowed;

		public string FindSourceFolder()
		{
			return ModSourceFinder.Find(Mod);
		}

		public string Run(string mode)
		{
			if (!DevToolAllowed)
				return "tShader spike only runs in singleplayer.";

			if (mode == "compile") {
				string sourceFolder = FindSourceFolder();
				if (sourceFolder == null)
					return "Mod source folder not found. Main.SavePath = " + Main.SavePath;
				string fxPath = Path.Combine(sourceFolder, "Assets", "Effects", "TestSpike.fx");
				FxcRunner runner = ModContent.GetInstance<FxcRunner>();
				Task.Run(() => {
					FxcResult compiled = runner.Compile(fxPath);
					Main.QueueMainThreadAction(() => {
						runner.Report(compiled, "TestSpike.fx");
						if (!compiled.Ok)
							return;
						if (helper.LoadFromBytes(compiled.Bytes, out string reloadError)) {
							activeLabel = "compiled";
							Main.NewText("tShader: TestSpike.fx loaded into the spike.", Color.LightGreen);
						}
						else {
							Mod.Logger.Error("tShader: loading compiled TestSpike.fx failed: " + reloadError);
							Main.NewText("tShader: load failed (old shader kept): " + reloadError, Color.OrangeRed);
						}
					});
				});
				return "Spike: compiling TestSpike.fx...";
			}

			if (mode == "off") {
				helper.Unload();
				activeLabel = "";
				return "Spike off.";
			}

			try {
				if (mode == "asset") {
					if (!helper.LoadFromAsset("tShader/Assets/Effects/TestSpike", out string assetError))
						return assetError + " Compile the .fxc first, then Build + Reload.";
					activeLabel = "asset";
					Mod.Logger.Info("tShader spike: loaded packed asset OK.");
					return "Spike on: loaded from the packed mod asset.";
				}

				if (mode == "disk") {
					string folder = FindSourceFolder();
					if (folder == null)
						return "Mod source folder not found (tried Main.SavePath\\ModSources and ..\\tModLoader\\ModSources). Main.SavePath = " + Main.SavePath;
					string path = Path.Combine(folder, "Assets", "Effects", "TestSpike.fxc");
					if (!File.Exists(path))
						return "File not found: " + path;
					if (!helper.LoadFromBytes(File.ReadAllBytes(path), out string diskError))
						return "Load failed: " + diskError;
					activeLabel = "disk";
					Mod.Logger.Info("tShader spike: loaded from disk OK: " + path);
					return "Spike on: loaded straight from disk (" + path + ").";
				}
			}
			catch (Exception e) {
				Mod.Logger.Error("tShader spike load failed", e);
				return "Load failed: " + e.GetType().Name + ": " + e.Message;
			}

			return "Usage: /tshaderspike asset | disk | compile | off";
		}

		public override void Unload()
		{
			helper.Unload();
		}

		public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
		{
			int index = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
			if (index < 0)
				return;
			layers.Insert(index, new LegacyGameInterfaceLayer("tShader: Spike", delegate {
				DrawSpike(Main.spriteBatch);
				return true;
			}, InterfaceScaleType.UI));
		}

		private void DrawSpike(SpriteBatch spriteBatch)
		{
			if (!helper.Loaded || !DevToolAllowed)
				return;

			helper.TrySetParameter("uColor", new Vector4(0.2f, 0.8f, 1f, 1f));
			helper.TrySetParameter("uNoSuchParameter", 1f);

			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, helper.Effect, Main.UIScaleMatrix);
			helper.Apply();
			spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(100, 200, 256, 256), Color.White);
			spriteBatch.End();
			spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.UIScaleMatrix);

			Utils.DrawBorderString(spriteBatch, "tShader spike: " + activeLabel, new Vector2(100f, 464f), Color.White);
		}
	}

	public class ShaderSpikeCommand : ModCommand
	{
		public override string Command => "tshaderspike";
		public override CommandType Type => CommandType.Chat;
		public override string Usage => "/tshaderspike asset | disk | compile | off";
		public override string Description => "tShader P0b spike: draw a quad with TestSpike.fxc.";

		public override void Action(CommandCaller caller, string input, string[] args)
		{
			string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
			string reply = ModContent.GetInstance<ShaderSpikeSystem>().Run(mode);
			caller.Reply(reply, reply.StartsWith("Spike on") || reply.StartsWith("Spike: compiling") ? Color.LightGreen : Color.OrangeRed);
		}
	}
}