using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tShader.Core.Graph
{
	// P2a: graph <-> JSON text. Output is canonical: fixed property order, 2-space indent, LF line endings, final newline,
	// UTF-8 without BOM. Reading is forgiving (comments, trailing commas, any key casing) so test graphs can be written by hand.
	public class GraphJson
	{
		private readonly JsonSerializerOptions options = new JsonSerializerOptions {
			WriteIndented = true,
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
			PropertyNameCaseInsensitive = true,
			ReadCommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true
		};

		public string ToJson(GraphModel graph)
		{
			// WriteIndented uses the OS line ending; normalize so the same graph gives the same text everywhere.
			return JsonSerializer.Serialize(graph, options).Replace("\r\n", "\n") + "\n";
		}

		// Returns null and sets error when the text is not a graph.
		public GraphModel FromJson(string json, out string error)
		{
			error = null;
			try {
				GraphModel graph = JsonSerializer.Deserialize<GraphModel>(json, options);
				if (graph == null) {
					error = "The file is empty.";
					return null;
				}
				// "nodes": null in the file would leave these null; give callers real lists.
				graph.Nodes ??= new List<GraphNode>();
				graph.Edges ??= new List<GraphEdge>();
				foreach (GraphNode node in graph.Nodes) {
					if (node == null)
						continue;
					node.Values ??= new List<NodeValue>();
					// P6i: Saturate was renamed Clamp. Every way a graph is read (file, Open, Import, undo) comes through here, so old files,
					// old exported .fx graphs and old history all load as Clamp; its Min and Max fall back to 0 and 1, which is what saturate did.
					if (node.Type == "Saturate")
						node.Type = "Clamp";
				}
				return graph;
			}
			catch (JsonException ex) {
				error = "Not valid graph JSON: " + ex.Message;
				return null;
			}
		}

		public GraphModel Load(string path, out string error)
		{
			error = null;
			try {
				return FromJson(File.ReadAllText(path), out error);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				error = "Could not read " + path + ": " + ex.Message;
				return null;
			}
		}

		public bool Save(GraphModel graph, string path, out string error)
		{
			error = null;
			try {
				string folder = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(folder))
					Directory.CreateDirectory(folder);
				File.WriteAllText(path, ToJson(graph), new UTF8Encoding(false));
				return true;
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
				error = "Could not write " + path + ": " + ex.Message;
				return false;
			}
		}
	}
}
