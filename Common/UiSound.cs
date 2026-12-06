using System.Collections.Generic;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tShader.Common;
using tShader.Core.Compile;

namespace tShader.Common
{
	// P6b: what a sound is for. The editor and preview ask for a kind; UiSound decides which vanilla sound it is and whether it plays.
	public enum UiSoundKind
	{
		Click,
		Open,
		Close,
		Grab,
		Drop,
		Connect,
		Refused,
		Delete,
		Undo,
		Redo,
		Success,
		Fail,
		Tick
	}

	// P6b: vanilla menu sounds for the tShader windows (rule 10: no art, no new assets). One entry point, Play(kind), called from the panel and system
	// layers where an action is handled (never from GraphEditing). Rules: at most one sound per game tick (so a click that also opens a popup is one sound),
	// a cooldown per kind for the repeating ones (slider ticks), nothing on a dedicated server or outside singleplayer, and the client config
	// (MenuSounds, MenuSoundVolume) turns everything off or down. Which vanilla sound each kind uses is the Style method: change it there.
	public class UiSound : ModSystem
	{
		// P6d2: the Mute button in the editor's title bar. Muted is the MenuSounds config option turned around, so the button and the config setting are one
		// switch and the choice is remembered between sessions. Setting it also saves the config file; ConfigManager.Save is internal in tModLoader, so it is
		// called by reflection (if that ever fails, the choice still holds until the game closes).
		public bool Muted {
			get {
				TShaderConfig config = ModContent.GetInstance<TShaderConfig>();
				return config != null && !config.MenuSounds;
			}
			set {
				TShaderConfig config = ModContent.GetInstance<TShaderConfig>();
				if (config == null)
					return;
				config.MenuSounds = !value;
				try {
					System.Reflection.MethodInfo save = typeof(Terraria.ModLoader.Config.ConfigManager).GetMethod("Save", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(Terraria.ModLoader.Config.ModConfig) }, null);
					save?.Invoke(null, new object[] { config });
				}
				catch (System.Exception) {
				}
			}
		}
		private long lastTick = -1;
		private readonly Dictionary<UiSoundKind, long> lastByKind = new Dictionary<UiSoundKind, long>();

		public void Play(UiSoundKind kind)
		{
			if (Main.dedServ || Main.gameMenu || !DevToolGuard.Allowed)
				return;
			TShaderConfig config = ModContent.GetInstance<TShaderConfig>();
			if (config != null && !config.MenuSounds)
				return;
			long now = Main.GameUpdateCount;
			if (now == lastTick)
				return;
			if (lastByKind.TryGetValue(kind, out long last) && now - last < Cooldown(kind))
				return;
			lastTick = now;
			lastByKind[kind] = now;
			SoundStyle style = Style(kind);
			float volume = config == null ? 0.7f : config.MenuSoundVolume;
			SoundEngine.PlaySound(style with { Volume = style.Volume * volume });
		}

		// Game ticks that must pass before the same kind plays again (60 ticks = 1 second).
		private int Cooldown(UiSoundKind kind)
		{
			switch (kind) {
				case UiSoundKind.Tick:
					return 6;
				default:
					return 0;
			}
		}

		private SoundStyle Style(UiSoundKind kind)
		{
			switch (kind) {
				case UiSoundKind.Click:
					return SoundID.MenuTick;
				case UiSoundKind.Open:
					return SoundID.MenuOpen;
				case UiSoundKind.Close:
					return SoundID.MenuClose;
				case UiSoundKind.Grab:
                    return SoundID.MenuTick with { Volume = 0f };
                    //return SoundID.MenuTick with { Pitch = -0.2f, Volume = 0.5f };
                //return SoundID.Grab with { Volume = 0.3f };
                case UiSoundKind.Drop:
                    return SoundID.MenuTick with { Volume = 0f};
                    //return SoundID.MenuTick with { Pitch = -0.4f, Volume = 0.5f };
                case UiSoundKind.Connect:
					return SoundID.Unlock with { Volume = 0.5f };
				case UiSoundKind.Refused:
					return SoundID.Tink with { Volume = 0.4f, Pitch = -0.4f };
				case UiSoundKind.Delete:
					return SoundID.Dig with { Volume = 0.4f, Pitch = -0.2f };
				case UiSoundKind.Undo:
					return SoundID.MenuTick with { Pitch = -0.6f };
				case UiSoundKind.Redo:
					return SoundID.MenuTick with { Pitch = 0.5f };
				case UiSoundKind.Success:
					return SoundID.Coins with { Volume = 0.5f };
				case UiSoundKind.Fail:
					return SoundID.Tink with { Volume = 0.5f, Pitch = -0.7f };
				case UiSoundKind.Tick:
					return SoundID.MenuTick with { Volume = 0.5f, Pitch = 0.2f };
				default:
					return SoundID.MenuTick;
			}
		}
	}
}