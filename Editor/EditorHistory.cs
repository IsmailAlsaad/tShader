using System.Collections.Generic;
using tShader.Core.Graph;

namespace tShader.Editor
{
	// P4b3: undo/redo as a history of whole-graph snapshots (canonical JSON text from GraphJson, so positions, labels, wires and values are all in it).
	// The graph is small, so a snapshot per finished user action is simpler and safer than command objects. Nothing here touches the graph itself;
	// EditorSystem decides when to Commit and applies what TryUndo / TryRedo hand back.
	public class EditorHistory
	{
		private readonly GraphJson json = new GraphJson();
		private readonly List<string> undo = new List<string>();
		private readonly List<string> redo = new List<string>();
		// the state after the last recorded action; an undo step goes back to the entry on top of the undo list
		private string current;

		public int UndoCount => undo.Count;
		public int RedoCount => redo.Count;

		// Forget everything and take the graph as it is now as the starting point (another graph was opened or created).
		public void Reset(GraphModel graph)
		{
			undo.Clear();
			redo.Clear();
			current = graph == null ? null : json.ToJson(graph);
		}

		// Records the graph as one step when it differs from the last recorded state; a new step drops the redo list. limit caps the undo list.
		public void Commit(GraphModel graph, int limit)
		{
			if (graph == null)
				return;
			string now = json.ToJson(graph);
			if (now == current)
				return;
			if (current != null) {
				undo.Add(current);
				while (undo.Count > limit && undo.Count > 0)
					undo.RemoveAt(0);
			}
			redo.Clear();
			current = now;
		}

		public bool TryUndo(out GraphModel restored)
		{
			return Step(undo, redo, out restored);
		}

		public bool TryRedo(out GraphModel restored)
		{
			return Step(redo, undo, out restored);
		}

		// Moves one entry from one list to the other and returns that entry as a graph. Nothing changes when the list is empty or the text does not parse.
		private bool Step(List<string> from, List<string> to, out GraphModel restored)
		{
			restored = null;
			if (from.Count == 0 || current == null)
				return false;
			string target = from[from.Count - 1];
			restored = json.FromJson(target, out _);
			if (restored == null)
				return false;
			from.RemoveAt(from.Count - 1);
			to.Add(current);
			current = target;
			return true;
		}
	}
}