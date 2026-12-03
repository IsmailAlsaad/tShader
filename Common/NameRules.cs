namespace tShader.Common
{
	// Shared by the graph validator, the node-table self-check and the type checker: one definition of a usable name.
	public static class NameRules
	{
		// Letters and digits (plus underscore when allowed), starting with a letter. ASCII only, so the name is also safe inside HLSL identifiers.
		public static bool IsIdentifier(string text, bool allowUnderscore)
		{
			if (string.IsNullOrEmpty(text) || !IsLetter(text[0]))
				return false;
			for (int i = 1; i < text.Length; i++) {
				char c = text[i];
				if (!IsLetter(c) && !(c >= '0' && c <= '9') && !(allowUnderscore && c == '_'))
					return false;
			}
			return true;
		}

		private static bool IsLetter(char c)
		{
			return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
		}
	}
}
