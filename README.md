# figma-graph

`com.roundtrip.figma-graph` is a pure C# semantic kernel for Unity and headless .NET that evaluates deterministic Figma geometry, paints, masks, effects, layer rows, and the `LGPK`/`HOTB` binary effect graph without Unity engine references or hidden I/O.

## C# Modules (`FigmaGraph`)

- `LayersPanel.cs`: reverse-z `Rows(page, collapsed)` view-model reducer and chrome-suffix formatter.
- `Path.cs`: bounded SVG path parser (`M/L/H/V/C/S/Q/T/Z`, explicit `PathError` on `A` or malformed data) and adaptive cubic flattener.
- `VectorMesh.cs`: closed fill ear-clipping (`evenodd` / `nonzero`, hole bridging) and `StrokeMesh` joins/caps.
- `Paint.cs`: linear/radial/angular/diamond gradient UV parameterization and zero-guarded `ComposePaintTransform`.
- `Mask.cs`: alpha, outline, and luminance mask coverage and compositing.
- `EffectBounds.cs`: 4:1 anisotropy-clamped blur reach (`ReachThroughBasis`, `ExpansionFactors`, `ProgressiveReach`) and 2×2 matrix inverse.
- `EffectSemantics.cs`: stencil/knockout/repaint-chain predicates, raster scale, blur/noise tap counts, and clip dispatch (`ClipMechanismId`).
- `PackValue.cs` / `PackContainer.cs`: strict `LGV1` binary DOM and canonical `LGPK` section container codecs.
- `PackedEffects.cs` / `PackedGraph.cs`: canonical effect normalization, visibility, draw-order stages, `EffectIdentity`, and typed `figma-graph-hot/1` (`HOTB`) reader with `Requires` diagnostics.

## Requirements

- Unity 2021.3 or newer when consumed as a Unity package; the core assembly itself remains engine-independent.
- Node.js 18 or newer and the .NET 8 SDK for the headless verification path.

## Tools (`Tools~/`)

- `Tools~/render-html/tools/canon-to-lgpack.mjs`: deterministic compiler lowering canonical `design.json` into `LGPK` (`HOTB` section) under `effect-values` or `effect-local` profiles.
- `Tools~/render-html/src/render.js` and `tools/render.mjs`: dependency-free SVG/PNG reference renderer.
- `Tools~/render-html/tools/compare-csharp.mjs`: host-gated Chromium visual diff harness against an explicit external `FigmaGraphSvg.dll`.

## Verification

`npm test` runs `canon-to-lgpack.mjs` on `fixtures/*.design.json`, verifies deterministic `LGPK` emission and invalid-input rejection, then executes `Tools~/lgpack-e2e` through `dotnet run` to verify JavaScript-to-C# container roundtrips and geometry pipeline invariants.

## Rectangle strokes

`RectStroke.Build(width, height, radii, weight, align, join)` meshes the stroke of a rectangle with per-corner radii (top-left, top-right, bottom-right, bottom-left) in node coordinates (origin top-left, y down). The stroke is the region between two offset contours of the outline: `CENTER` offsets by `(-W/2, +W/2)`, `INSIDE` by `(-W, 0)`, `OUTSIDE` by `(0, +W)`. Radii clamp to `[0, min(w, h)/2]`; the inner offset clamps to `-min(w, h)/2`, where the stroke fills the shape. Per corner, with `rho = r + t`: an arc of radius `rho` when `rho > 0` and the corner is rounded (or the join is `ROUND`), the chord between the two edge normals for `BEVEL`, and otherwise the single point `C + rho (n0 + n1)` (a miter, or a corner the inner offset has made sharp). A right-angle miter is √2 weights long, below every miter limit, so it never falls back to a bevel. Arcs use `ArcSegments` (8) per corner; everything else is exact. Unknown align or join values, non-finite or negative sizes and weights, and a radius array that is not four long are `StrokeError`s. `Tools~/rect-stroke-test` checks the mesh area against areas computed from these equations for every align and join.
