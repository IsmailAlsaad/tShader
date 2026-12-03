using System.Collections.Generic;

namespace tShader.Core.Codegen
{
	// P2c: adds up the per-node costs from the node table (Microsoft's slot tables, approximate; fxc folds and reorders, so the real
	// count differs). P2d compares this with what fxc reports. Going over a limit is a warning, never an error: fxc has the last word.
	public class InstructionEstimate
	{
		public int Arithmetic { get; private set; }
		public int Textures { get; private set; }
		public int Ps20Arithmetic { get; } = 64;
		public int Ps20Textures { get; } = 32;
		public int Ps30Slots { get; } = 512;

		public void Add(NodeDef def)
		{
			Arithmetic += def.Arithmetic;
			Textures += def.Textures;
		}

		// The template's return line (outColor * outAlpha) costs one multiply.
		public void AddEpilogue()
		{
			Arithmetic += 1;
		}

		public List<string> Check(string profile)
		{
			List<string> warnings = new List<string>();
			if (profile == "ps_2_0") {
				if (Arithmetic > Ps20Arithmetic)
					warnings.Add("Estimated " + Arithmetic + " arithmetic instructions; ps_2_0 allows " + Ps20Arithmetic + " (estimate is approximate, fxc decides).");
				if (Textures > Ps20Textures)
					warnings.Add("Estimated " + Textures + " texture instructions; ps_2_0 allows " + Ps20Textures + " (estimate is approximate, fxc decides).");
			}
			else if (Arithmetic + Textures > Ps30Slots)
				warnings.Add("Estimated " + (Arithmetic + Textures) + " instruction slots; ps_3_0 guarantees " + Ps30Slots + " (estimate is approximate, fxc decides).");
			return warnings;
		}

		public string Describe()
		{
			return "~" + Arithmetic + " arithmetic + " + Textures + " texture slot(s), approximate (ps_2_0 allows " + Ps20Arithmetic + " + " + Ps20Textures + ", ps_3_0 at least " + Ps30Slots + ")";
		}
	}
}