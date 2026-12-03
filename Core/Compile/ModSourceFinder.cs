using System.IO;
using Terraria;
using Terraria.ModLoader;

namespace tShader.Core.Compile
{
	// Finds this mod's source folder on disk (the folder with build.txt) and logs which candidate matched.
	public static class ModSourceFinder
	{
		public static string Find(Mod mod)
		{
			string[] labels = { "Main.SavePath\\ModSources", "sibling ..\\tModLoader\\ModSources" };
			string[] candidates = {
				Path.Combine(Main.SavePath, "ModSources", mod.Name),
				Path.GetFullPath(Path.Combine(Main.SavePath, "..", "tModLoader", "ModSources", mod.Name))
			};
			for (int i = 0; i < candidates.Length; i++) {
				if (Directory.Exists(candidates[i]) && File.Exists(Path.Combine(candidates[i], "build.txt"))) {
					mod.Logger.Info("tShader: mod source folder found via " + labels[i] + ": " + candidates[i]);
					return candidates[i];
				}
			}
			mod.Logger.Warn("tShader: mod source folder not found. Tried:\n" + string.Join("\n", candidates) + "\nMain.SavePath = " + Main.SavePath);
			return null;
		}
	}
}