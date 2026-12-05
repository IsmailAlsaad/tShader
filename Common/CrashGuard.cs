using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

namespace tShader.Common
{
	// P5b: keeps an exception in tShader's own code from taking the game down. One instance per area (editor, preview, compile watcher).
	// RunFrame wraps a draw layer: the frame is skipped, the SpriteBatch and the scissor rectangle are put back, and after three failing frames in a row
	// the window is closed (onTrip). Safe wraps background callbacks and queued main-thread actions: it logs and swallows. Both write the full exception
	// to client.log once per distinct message and say it once in chat. Native faults (a crash inside the file dialog itself) cannot be caught.
	public class CrashGuard
	{
		private readonly string area;
		private readonly int tripAfter;
		private string lastLogged = "";

		// Test hook (/tshader editor throw ...): how many of the next guarded calls throw on purpose.
		public int ThrowFrames;

		public int Failures { get; private set; }
		public bool Tripped { get; private set; }
		public string LastError { get; private set; } = "";

		public CrashGuard(string area, int tripAfter = 3)
		{
			this.area = area;
			this.tripAfter = tripAfter;
		}

		// A window that was closed by the guard calls this when it is opened again.
		public void Reset()
		{
			Failures = 0;
			Tripped = false;
		}

		private void TestFault()
		{
			if (ThrowFrames > 0) {
				ThrowFrames--;
				throw new InvalidOperationException("tShader test fault in the " + area);
			}
		}

		// Records the exception; true when this message is new (so it is logged and shown once, not 60 times a second).
		private bool Note(Mod mod, Exception e)
		{
			string text = e.GetType().Name + ": " + e.Message;
			LastError = text;
			if (text == lastLogged)
				return false;
			lastLogged = text;
			mod?.Logger.Error("tShader " + area + " error: " + e);
			return true;
		}

		// Main thread, inside a draw layer. Returns true when the frame ran without an exception.
		public bool RunFrame(Mod mod, SpriteBatch spriteBatch, Action frame, Action<string> onFail, Action onTrip)
		{
			GraphicsDevice device = Main.instance.GraphicsDevice;
			Rectangle clip = device.ScissorRectangle;
			try {
				TestFault();
				frame();
				Failures = 0;
				return true;
			}
			catch (Exception e) {
				Note(mod, e);
				// the frame may have stopped between a Begin and an End of its own: end whatever is open, then begin the plain UI state vanilla expects
				try {
					spriteBatch.End();
				}
				catch (InvalidOperationException) { }
				device.ScissorRectangle = clip;
				spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.UIScaleMatrix);
				Failures++;
				onFail?.Invoke(LastError);
				if (Failures >= tripAfter && !Tripped) {
					Tripped = true;
					Main.NewText("tShader: the " + area + " was closed after repeated errors (" + LastError + "). See client.log.", Color.OrangeRed);
					onTrip?.Invoke();
				}
				return false;
			}
		}

		// Any thread. Logs and swallows; a new message is also shown once in chat (queued to the main thread). Returns true when the action ran without an exception.
		public bool Safe(Mod mod, Action action)
		{
			try {
				TestFault();
				action();
				return true;
			}
			catch (Exception e) {
				if (Note(mod, e)) {
					string text = LastError;
					Main.QueueMainThreadAction(() => Main.NewText("tShader: error in the " + area + " (" + text + "). See client.log.", Color.OrangeRed));
				}
				return false;
			}
		}
	}
}