using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace tShader.Core.Compile
{
	// Owns one Effect: loads it from compiled bytes or a packed asset, sets parameters by name, applies the pass.
	// Main thread only (GraphicsDevice). Setting a parameter the shader does not have is a silent no-op (it returns false).
	// Every value set is remembered, so a reload (new Effect from fresh bytes) gets the same values back.
	public class ShaderHelper
	{
		private Effect effect;
		private bool ownsEffect;
		private Dictionary<string, object> values = new Dictionary<string, object>();

		public Effect Effect => effect;
		public bool Loaded => effect != null;
		public string LastError { get; private set; } = "";

		// Compiled .fxc bytes (the hot-reload path). On failure the current effect stays in place.
		public bool LoadFromBytes(byte[] bytes, out string error)
		{
			error = null;
			try {
				Swap(new Effect(Main.instance.GraphicsDevice, bytes), true);
				return true;
			}
			catch (Exception e) {
				error = e.GetType().Name + ": " + e.Message;
				return false;
			}
		}

		// A packed mod asset, e.g. "tShader/Assets/Effects/TestSpike". Never disposed by us (the asset system owns it).
		public bool LoadFromAsset(string assetPath, out string error)
		{
			error = null;
			if (!ModContent.RequestIfExists<Effect>(assetPath, out Asset<Effect> asset, AssetRequestMode.ImmediateLoad)) {
				error = "No packed asset " + assetPath + ".";
				return false;
			}
			Swap(asset.Value, false);
			return true;
		}

		public void Unload()
		{
			Swap(null, false);
		}

		// P3: forget every remembered value (used when the preview switches to a different graph, so old parameters do not leak into it).
		public void ClearValues()
		{
			values.Clear();
		}

		private void Swap(Effect next, bool owns)
		{
			if (effect != null && ownsEffect) {
				Effect old = effect;
				Main.QueueMainThreadAction(() => old.Dispose());
			}
			effect = next;
			ownsEffect = owns;
			if (effect == null)
				return;
			foreach (KeyValuePair<string, object> pair in values) {
				EffectParameter parameter = effect.Parameters[pair.Key];
				if (parameter != null)
					Write(parameter, pair.Value);
			}
		}

		public bool TrySetParameter(string name, float value) => Set(name, value);
		public bool TrySetParameter(string name, bool value) => Set(name, value);
		public bool TrySetParameter(string name, Vector2 value) => Set(name, value);
		public bool TrySetParameter(string name, Vector3 value) => Set(name, value);
		public bool TrySetParameter(string name, Vector4 value) => Set(name, value);
		public bool TrySetParameter(string name, Color value) => Set(name, value.ToVector4());
		public bool TrySetParameter(string name, Texture2D value) => value != null && Set(name, value);

		// Sets uImage<slot> and textureSize<slot> together (contract: textureSizeN is the pixel size of the texture in slot N).
		public bool SetTexture(int slot, Texture2D texture)
		{
			if (texture == null)
				return false;
			bool found = Set("uImage" + slot, texture);
			found |= Set("textureSize" + slot, new Vector2(texture.Width, texture.Height));
			return found;
		}

		// Sets globalTime (seconds) and applies the first pass. Call after SpriteBatch.Begin(..., effect, ...).
		public void Apply()
		{
			if (effect == null)
				return;
			Set("globalTime", (float)(Main.timeForVisualEffects / 60.0));
			effect.CurrentTechnique.Passes[0].Apply();
		}

		private bool Set(string name, object value)
		{
			bool same = values.TryGetValue(name, out object old) && value.Equals(old);
			values[name] = value;
			EffectParameter parameter = effect?.Parameters[name];
			if (parameter == null)
				return false;
			if (!same)
				Write(parameter, value);
			return true;
		}

		private void Write(EffectParameter parameter, object value)
		{
			try {
				switch (value) {
					case float f: parameter.SetValue(f); break;
					case bool b: parameter.SetValue(b); break;
					case Vector2 v2: parameter.SetValue(v2); break;
					case Vector3 v3: parameter.SetValue(v3); break;
					case Vector4 v4: parameter.SetValue(v4); break;
					case Texture2D t: parameter.SetValue(t); break;
				}
			}
			catch (Exception e) {
				LastError = parameter.Name + ": " + e.GetType().Name + ": " + e.Message;
			}
		}
	}
}