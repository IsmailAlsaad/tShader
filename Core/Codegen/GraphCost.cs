using tShader.Core.Graph;

namespace tShader.Core.Codegen
{
	// P4b1: what the editor's status bar shows. Text is the readout, Fraction is how much of the profile's budget is used (above 1 = over).
	public class GraphCostResult
	{
		public bool Computed { get; set; }
		public string Text { get; set; } = "";
		public float Fraction { get; set; }
		public InstructionEstimate Estimate { get; set; }
	}

	// P4b1: the same cost HlslEmitter adds up (the node table's per-node costs for every node that feeds the Output, plus the template's
	// return multiply), but without a template, without writing anything and without the type checks, so the editor can ask for it on any
	// graph. If the emitter's rule changes (HlslEmitter.BuildBody / Emit), change it here too. Costs and limits are approximate (see
	// InstructionEstimate and the P2 findings in docs/ROADMAP.md); the readout says so.
	public class GraphCost
	{
		public GraphCostResult Of(GraphModel graph, NodeTable table)
		{
			GraphCostResult result = new GraphCostResult();
			if (graph == null || table == null) {
				result.Text = "Cost: not available";
				return result;
			}
			SortResult sorted = new GraphSorter().Sort(graph, table);
			if (sorted.Errors.Count > 0) {
				result.Text = "Cost: not available (" + sorted.Errors[0] + ")";
				return result;
			}
			InstructionEstimate estimate = new InstructionEstimate();
			foreach (GraphNode node in sorted.Order) {
				NodeDef def = table.Get(node.Type);
				if (def != null)
					estimate.Add(def);
			}
			estimate.AddEpilogue();

			result.Computed = true;
			result.Estimate = estimate;
			if (graph.Profile == "ps_2_0") {
				result.Fraction = System.Math.Max(estimate.Arithmetic / (float)estimate.Ps20Arithmetic, estimate.Textures / (float)estimate.Ps20Textures);
				result.Text = "Cost ~" + estimate.Arithmetic + "/" + estimate.Ps20Arithmetic + " ALU, " + estimate.Textures + "/" + estimate.Ps20Textures + " TEX (ps_2_0, approximate)";
			}
			else {
				int slots = estimate.Arithmetic + estimate.Textures;
				result.Fraction = slots / (float)estimate.Ps30Slots;
				result.Text = "Cost ~" + slots + "/" + estimate.Ps30Slots + " slots (ps_3_0, approximate)";
			}
			return result;
		}
	}
}