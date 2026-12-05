using System.Collections.Generic;
using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P5a: the graph JSON stored inside every generated .fx as `// ` comment lines (docs/SHADER_CONTRACT.md v1.1), so a generated file can be imported
	// again (the Import button comes in P5c). Comment lines only: the shader still depends on nothing and fxc ignores them.
	// The block is the canonical graph JSON (GraphJson.ToJson), one line per comment line, between two marker lines.
	public class GraphEmbed
	{
		public string BeginMarker => "// @@TSHADER_GRAPH_BEGIN@@";
		public string EndMarker => "// @@TSHADER_GRAPH_END@@";

		// The lines to append to a generated file: a note, the begin marker, the JSON, the end marker.
		public List<string> Lines(GraphModel graph)
		{
			List<string> lines = new List<string> {
				"// The block below is the graph this file was generated from. tShader reads it back to import the file. Keep it as it is.",
				BeginMarker
			};
			foreach (string line in new GraphJson().ToJson(graph).TrimEnd('\n').Split('\n'))
				lines.Add("// " + line);
			lines.Add(EndMarker);
			return lines;
		}

		// Reads the graph back out of generated text. Returns null and sets error when the markers are missing or what is between them is not a graph.
		public GraphModel Extract(string hlsl, out string error)
		{
			error = null;
			string[] lines = (hlsl ?? "").Replace("\r\n", "\n").Split('\n');
			int begin = -1;
			int end = -1;
			for (int i = 0; i < lines.Length; i++) {
				string marker = lines[i].TrimEnd();
				if (begin < 0 && marker == BeginMarker)
					begin = i;
				else if (begin >= 0 && marker == EndMarker) {
					end = i;
					break;
				}
			}
			if (begin < 0 || end < 0) {
				error = "No tShader graph block found (it sits between " + BeginMarker + " and " + EndMarker + ").";
				return null;
			}

			List<string> json = new List<string>();
			for (int i = begin + 1; i < end; i++) {
				string line = lines[i];
				if (line.StartsWith("// ", System.StringComparison.Ordinal))
					json.Add(line.Substring(3));
				else if (line.TrimEnd() == "//")
					json.Add("");
				else {
					error = "Line " + (i + 1) + " of the graph block does not start with // .";
					return null;
				}
			}
			return new GraphJson().FromJson(string.Join("\n", json), out error);
		}
	}
}