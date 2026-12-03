using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace tShader.Preview
{
	// P3: textures for the preview slots. Four built-ins are generated in code (the mod needs no art): white, checker, gradient (black to
	// white, left to right) and noise (smooth value noise that tiles). Files are loaded straight from disk. Main thread only.
	public class PreviewTextures
	{
		public string[] Names = { "white", "checker", "gradient", "noise" };
		private Texture2D[] built = new Texture2D[4];

		public bool Has(string name)
		{
			return Array.IndexOf(Names, name) >= 0;
		}

		public Texture2D Get(string name)
		{
			int index = Array.IndexOf(Names, name);
			if (index < 0)
				return null;
			if (built[index] == null)
				built[index] = Make(index);
			return built[index];
		}

		// Straight (non-premultiplied) pixels as stored in the file; no premultiply step in P3.
		public Texture2D LoadFile(string path, out string error)
		{
			error = null;
			try {
				using (FileStream stream = File.OpenRead(path))
					return Texture2D.FromStream(Main.instance.GraphicsDevice, stream);
			}
			catch (Exception e) {
				error = e.GetType().Name + ": " + e.Message;
				return null;
			}
		}

		// Queued to the main thread, like ShaderHelper does for effects.
		public void Dispose()
		{
			Texture2D[] old = built;
			built = new Texture2D[4];
			Main.QueueMainThreadAction(() => {
				foreach (Texture2D texture in old)
					texture?.Dispose();
			});
		}

		private Texture2D Make(int index)
		{
			int size = index == 0 ? 2 : 64;
			Color[] pixels = new Color[size * size];
			float[,] grid = null;
			if (index == 3) {
				Random random = new Random(12345);
				grid = new float[8, 8];
				for (int y = 0; y < 8; y++) {
					for (int x = 0; x < 8; x++)
						grid[x, y] = (float)random.NextDouble();
				}
			}
			for (int y = 0; y < size; y++) {
				for (int x = 0; x < size; x++) {
					byte value = 255;
					if (index == 1)
						value = (byte)((((x / 8) + (y / 8)) & 1) == 0 ? 220 : 90);
					else if (index == 2)
						value = (byte)(x * 255 / (size - 1));
					else if (index == 3)
						value = (byte)(Noise(grid, x, y, size) * 255f);
					pixels[y * size + x] = new Color(value, value, value, (byte)255);
				}
			}
			Texture2D texture = new Texture2D(Main.instance.GraphicsDevice, size, size);
			texture.SetData(pixels);
			return texture;
		}

		// Bilinear interpolation (smoothstep weights) over an 8x8 random grid that wraps, so the result tiles.
		private float Noise(float[,] grid, int x, int y, int size)
		{
			float fx = x * 8f / size;
			float fy = y * 8f / size;
			int x0 = (int)fx;
			int y0 = (int)fy;
			float tx = fx - x0;
			float ty = fy - y0;
			tx = tx * tx * (3f - 2f * tx);
			ty = ty * ty * (3f - 2f * ty);
			int x1 = (x0 + 1) % 8;
			int y1 = (y0 + 1) % 8;
			float top = MathHelper.Lerp(grid[x0, y0], grid[x1, y0], tx);
			float bottom = MathHelper.Lerp(grid[x0, y1], grid[x1, y1], tx);
			return MathHelper.Lerp(top, bottom, ty);
		}
	}
}