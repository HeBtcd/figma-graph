# live-graph

`com.roundtrip.live-graph` is a pure C# semantic kernel for Unity and headless .NET that evaluates deterministic Figma geometry, paints, masks, effects, layer rows, and the `LGPK`/`HOTB` binary effect graph without Unity engine references or hidden I/O.

## C# Modules (`LiveGraph`)

- `LayersPanel.cs`: reverse-z `Rows(page, collapsed)` view-model reducer and chrome-suffix formatter.
- `Path.cs`: bounded SVG path parser (`M/L/H/V/C/S/Q/T/Z`, explicit `PathError` on `A` or malformed data) and adaptive cubic flattener.
- `VectorMesh.cs`: closed fill ear-clipping (`evenodd` / `nonzero`, hole bridging) and `StrokeMesh` joins/caps.
- `Paint.cs`: linear/radial/angular/diamond gradient UV parameterization and zero-guarded `ComposePaintTransform`.
- `Mask.cs`: alpha, outline, and luminance mask coverage and compositing.
- `EffectBounds.cs`: 4:1 anisotropy-clamped blur reach (`ReachThroughBasis`, `ExpansionFactors`, `ProgressiveReach`) and 2×2 matrix inverse.
- `EffectSemantics.cs`: stencil/knockout/repaint-chain predicates, raster scale, blur/noise tap counts, and clip dispatch (`ClipMechanismId`).
- `PackValue.cs` / `PackContainer.cs`: strict `LGV1` binary DOM and canonical `LGPK` section container codecs.
- `PackedEffects.cs` / `PackedGraph.cs`: canonical effect normalization, visibility, draw-order stages, `EffectIdentity`, and typed `live-graph-hot/1` (`HOTB`) reader with `Requires` diagnostics.

## Requirements

- Unity 2021.3 or newer when consumed as a Unity package; the core assembly itself remains engine-independent.
- Node.js 18 or newer and the .NET 8 SDK for the headless verification path.

## Tools (`Tools~/`)

- `Tools~/render-html/tools/canon-to-lgpack.mjs`: deterministic compiler lowering canonical `design.json` into `LGPK` (`HOTB` section) under `effect-values` or `effect-local` profiles.
- `Tools~/render-html/src/render.js` and `tools/render.mjs`: dependency-free SVG/PNG reference renderer.
- `Tools~/render-html/tools/compare-csharp.mjs`: host-gated Chromium visual diff harness against an explicit external `LiveGraphSvg.dll`.

## Verification

`npm test` runs `canon-to-lgpack.mjs` on `fixtures/*.design.json`, verifies deterministic `LGPK` emission and invalid-input rejection, then executes `Tools~/lgpack-e2e` through `dotnet run` to verify JavaScript-to-C# container roundtrips and geometry pipeline invariants.
