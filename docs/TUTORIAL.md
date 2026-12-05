# tShader tutorial

The graph `tutorial` is a small working shader: a sprite that breathes (its alpha pulses) and is tinted by a color. Every node title is a numbered step.

## Open it
1. Type `/tshader editor` in chat to show the editor (in singleplayer).
2. Click Open and pick `tutorial` under "Test graphs", or type `/tshader editor open tutorial`.
3. Press F to frame the whole graph (middle mouse drag or Alt + drag pans, the wheel zooms).

## Read it, left to right
1. UV: the position on the sprite (0 to 1). It feeds the sprite lookup.
2. Sprite: Texture Sample, slot 0 is the sprite the shader is drawn on.
3. to 7. Time x Speed goes through a Sine (a wave), the wave is scaled by Amount and moved up by Base: the pulse goes from 0.5 to 1.
8. The sprite color is multiplied by the Glow color.
9. The sprite alpha is multiplied by the pulse.
10. Output takes the color and the alpha. Every shader has exactly one Output.

## Try it
- Press Compile (or Ctrl + S). The preview panel appears and shows the shader.
- Change `Speed`, `Amount`, `Base` or `Glow` in the nodes or on the preview panel. Value changes are instant, no recompile.
- Wire something new: drag from an output dot to an input dot; drop a wire on empty canvas to get a node menu; right-click a node for Rename, Copy, Delete; Shift + click or drag a box to select several; Ctrl + C / Ctrl + V copies; Ctrl + Z / Ctrl + Y undoes and redoes. Wiring changes need Compile again (they recompile; the orange Compile button says so).
- The cost readout at the bottom shows the instruction estimate against the ps_2_0 / ps_3_0 limit.

## Keep it and use it
- Save As (Ctrl + Shift + S) keeps your own copy in the `Graphs` folder. The tutorial itself stays unchanged.
- Export asks for the root folder of the mod that will use the shader and writes `<Name>.fx`, `<Name>.fxc` and `<Name>Shader.cs` into its `Assets\Shaders`. The generated files do not depend on tShader.
- Import reads a `.fx` that tShader generated back into the editor (the graph is stored inside the file).