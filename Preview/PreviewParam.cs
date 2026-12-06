namespace tShader.Preview
{
	// P3: one exposed Float or Color property shown as sliders in the preview panel. Value, Min and Max have one entry per component
	// (1 for a Float, 4 for a Color). Parameter is the HLSL name ("uSpeed"). The ranges are chosen when the graph is loaded and kept
	// while the value stays inside them, so a slider does not jump around between reloads.
	public class PreviewParam
	{
		public string NodeId;
		public string Label;
		public string Parameter;
		public bool IsColor;
		public float[] Value;
		public float[] Min;
		public float[] Max;
		// P6e: the range came from the node's own min and max (Properties), not from the automatic rule
		public bool Ranged;
	}
}