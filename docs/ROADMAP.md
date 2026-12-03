# tShader Roadmap

Legend: `[ ]` not started, `[~]` applied untested, `[x]` tested done. One chat = one patch (or a few small ones for the same phase). New ideas go in the Expansion backlog, not silently into a phase.

## Progress
- [~] P0 Foundation (skeleton and repo set up; spikes not started)
- [ ] P1 Compile loop (template, fxc hot-recompile, ShaderHelper)
- [ ] P2 Codegen (graph JSON to HLSL, 15 nodes)
- [ ] P3 Preview (quad panel, parameter-only value edits)
- [ ] P4a Editor UI: canvas, nodes, wires
- [ ] P4b Editor UI: search menu, pickers, save/load
- [ ] P5 Export and polish

## Decisions
- Separate dev-tool mod, client-only, singleplayer-only, depends on nothing.
- Output is plain `.fx` plus a C# parameter stub written into the target mod's folder.
- Wiring changes recompile; value/color/texture changes set parameters only.
- Restricted node vocabulary: anything outside the node table is a warning, not a guess.

## P0 Foundation
**Goal:** the mod loads, the repo is healthy, and the two biggest unknowns are answered.
**Design:** client-only mod skeleton (`side = Client`), JSON graph format drafted (nodes with id/type/position/values, edges with from/to port).
**Patches:**
1. P0a: mod class, `build.txt` check, patch engine and indexer copied in, first CODEBASE_INDEX.
2. P0b spike: does tML 2026.08 compile `.fx` on build? Where does fxc come from? Compile a hand-written test `.fx`, load it as an `Effect`, draw a quad with it.
3. P0c: lock the shader contract (pass name, parameters, template).
**Test checklist:**
- [ ] Mod enables and loads with no errors in the log.
- [ ] Dry run and apply of an empty patch work against the repo.
- [ ] A hand-written `.fx` compiles via fxc and draws in game.

## P1 Compile loop
**Goal:** save an `.fx`, see it change in game with no reload.
**Design:** `FxcRunner` (process, timeout, error capture), `FileSystemWatcher` on the target mod's source folder, `ShaderHelper` (load with `RequestIfExists`-style safety, type-dispatching `TrySetParameter` with cache, auto `globalTime`, `textureSizeN`). Errors shown in chat. Runs only in singleplayer with the source folder present.
**Test checklist:**
- [ ] Editing a test `.fx` updates the on-screen effect within about a second.
- [ ] A syntax error shows a readable message and keeps the old shader running.
- [ ] Loading a world on a server or in multiplayer does nothing and logs nothing scary.

## P2 Codegen
**Goal:** a JSON graph becomes a valid `.fx`.
**Design:** topological sort with cycle detection, node table (data entries), HLSL emitter with one commented line per node, property list becomes `float`/`float4`/sampler parameters, instruction estimate, unsupported-node warnings.
**MVP nodes (15):** Float, Color, Time, UV, Texture Sample, Add, Multiply, Lerp, Smoothstep, Power, Saturate, Sine, Rotate UV, Tiling/Offset, Output.
**Test checklist:**
- [ ] A hand-written dissolve-style graph JSON generates HLSL that fxc accepts.
- [ ] A graph with a cycle or a missing input reports an error instead of output.
- [ ] Unsupported node type warns by name.

## P3 Preview
**Goal:** see the generated effect live.
**Design:** preview panel draws a quad (checker/black backdrop) with the compiled effect and additive/alpha toggle. Value edits go straight to parameters; wiring edits regenerate and recompile.
**Test checklist:**
- [ ] Slider drag changes the preview with no recompile.
- [ ] Adding a node and wiring it recompiles and the preview updates.
- [ ] Texture swap updates the preview instantly.

## P4a Editor UI: canvas, nodes, wires
**Goal:** build a graph with the mouse.
**Design:** pan and zoom canvas, draggable nodes, input/output ports, wire dragging with curves and snapping, delete. Drawn with `MagicPixel` and vanilla fonts.
**Test checklist:**
- [ ] Pan/zoom feels stable; nodes stay under the cursor while dragging.
- [ ] A wire can only connect compatible ports; invalid drops do nothing.
- [ ] Deleting a node removes its wires.

## P4b Editor UI: menus, pickers, save/load
**Goal:** a usable editor.
**Design:** node search menu (right-click), value fields, color picker, texture picker (file path), save/load graph JSON.
**Test checklist:**
- [ ] A saved graph reloads identically.
- [ ] Texture picker survives a missing file (placeholder, warning).

## P5 Export and polish
**Goal:** ship a shader into another mod.
**Design:** "Export to mod" writes `.fx` plus a C# stub (parameter names and a setter) into the target mod's folder; crash guards; a tutorial graph; test checklist pass.
**Test checklist:**
- [ ] Exported shader compiles and works in the Weapon Reworks mod with no tShader reference.
- [ ] Removing tShader leaves the target mod fully working.

## Expansion backlog
1. Undo/redo, copy/paste, multi-select, comments and groups.
2. Per-node preview thumbnails.
3. More nodes: noise via texture lookup, dissolve with edge glow, color ramp, polar coordinates, distortion.
4. Primitive-trail template (GPU trail strips, fixed vertex layout).
5. Screen-filter template (render-target effects like shockwaves).
6. Sub-graphs (flattened at codegen).
7. Presets library (fire, ice, lava, dissolve).
8. Budget meter predicting ps_2_0 vs ps_3_0 fit.
9. Live link: push parameters to a running weapon's effect while testing it.
