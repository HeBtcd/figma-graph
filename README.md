# live-graph

`com.roundtrip.live-graph` is a pure C# (`noEngineReferences: true`, zero assembly references) semantic kernel for Figma geometry, paints, masks, effects, layers-panel projection, and the `LGPK`/`HOTB` binary effect graph.

## C# Modules (`LiveGraph`)

- `LayersPanel.cs`: reverse-z `Rows(page, collapsed)` view-model reducer and chrome-suffix formatter.
- `Path.cs`: bounded SVG path parser (`M/L/H/V/C/S/Q/T/Z`, explicit `PathError` on `A` or malformed data) and adaptive cubic flattener.
- `VectorMesh.cs`: closed fill ear-clipping (`evenodd` / `nonzero`, hole bridging) and `StrokeMesh` joins/caps.
- `Paint.cs`: linear/radial/angular/diamond gradient UV parameterization and zero-guarded `ComposePaintTransform`.
- `Mask.cs`: alpha, outline, and luminance mask coverage and compositing.
- `EffectBounds.cs`: 4:1 anisotropy-clamped blur reach (`ReachThroughBasis`, `ExpansionFactors`, `ProgressiveReach`) and 2×2 matrix inverse.
- `EffectSemantics.cs`: stencil/knockout/repaint-chain predicates, raster scale, blur/noise tap counts, and clip dispatch (`ClipMechanismId`).
- `PackValue.cs` / `PackContainer.cs`: strict `LGV1` binary DOM and canonical `LGPK` section container codecs.
- `PackedEffects.cs` / `PackedGraph.cs`: canonical effect type normalization, visibility, draw-order stages, `EffectIdentity`, and typed `live-graph-hot/1` (`HOTB`) reader with `Requires` diagnostics.

## Tools (`Tools~/`)

- `Tools~/render-html/tools/canon-to-lgpack.mjs`: deterministic compiler lowering canonical `design.json` into `LGPK` (`HOTB` section) under `effect-values` or `effect-local` profiles.
- `Tools~/render-html/src/render.js` & `tools/render.mjs`: dependency-free SVG/PNG reference renderer.
- `Tools~/render-html/tools/compare-csharp.mjs`: Chromium visual diff harness against external `LiveGraphSvg.dll`.

## Verification

- `node --test Tools~/render-html/tools/test-pack.mjs`: runs `canon-to-lgpack.mjs` CLI on `fixtures/*.design.json`, verifies deterministic `LGPK` emission and invalid-input rejection, and executes `Tools~/lgpack-e2e` (`dotnet run`) to verify JS->`.lgpk`->C# `PackedGraph`/`PackedEffectSet`/`PackCodec`/`PackContainer` roundtrips and geometry pipeline invariants.
