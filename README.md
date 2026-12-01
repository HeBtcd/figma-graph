# live-graph

`com.roundtrip.live-graph` is a small Unity package whose assembly `LiveGraph` has `noEngineReferences: true` and no assembly references. The C# files are pure semantic/decision code: they implement deterministic geometry, paint, mask, effect, clipping, and layers-panel rules without Unity types or file I/O.

## Layers panel semantics

`LayersPanel.cs` is a view-model reducer, not a UI control. A `Node` carries id, name, type, visible/locked/is-mask flags, and children. `Rows(page, collapsed)` walks a page in reverse child order, emits depth-first `Row` records starting at depth 1, and descends only when a node has children and its id is not collapsed. `Row.Text` appends fixed chrome suffixes for mask, locked, and hidden state; `RowHeightPx` is 32. `Appears(type)` excludes only `DOCUMENT` and `CANVAS`.

## Path and vector meshing

`Path.cs` parses a bounded SVG path dialect: absolute or relative `M/L/H/V/C/S/Q/T/Z`. Horizontal/vertical and smooth commands are normalized into line, cubic, or quadratic commands; implicit repeated `M` becomes `L`; relative coordinates are resolved during parsing. Arc command `A`, unknown commands, missing leading `M`, malformed numbers, empty input, and non-positive flattening tolerance are explicit `PathError`s.

`Path.Flatten` converts quadratic curves to cubics and adaptively flattens cubics using derivative-aware arc error. The subdivision budget is bounded (`MinStep`, 48 pieces, 128 retries with tolerance growth), so flattening is deterministic rather than recursive to arbitrary depth. Output is a list of point arrays with closed flags plus bounds as `[x, y, width, height]`, or null bounds for no points.

`VectorMesh.cs` turns flattened rings into triangles. Fill input must be closed and supports `evenodd` or `nonzero`; open subpaths, unsupported fill rules, overlapping non-contained rings, ambiguous shared boundaries, self-intersection symptoms, and missing hole bridges throw `MeshError`. Rings are simplified at `EPS`, duplicate point sequences are deduplicated according to the fill rule, containment is classified with point-in-ring tests, holes are orientation-normalized and bridged into their outer ring, and the merged ring is ear-clipped. `Mesh.Dropped` counts rings abandoned when no convex vertex remains.

`StrokeMesh` independently builds segment quads, joins, and caps. Joins are `miter`, `bevel`, or `round`; miter falls back to bevel beyond `miterLimit`, and round joins are tessellated by angle. Caps are `none`, `round` (8 segments), or `square`. Unsupported caps and zero-length segments after simplification are explicit errors; empty/degenerate input can produce an empty mesh.

## Paint and masks

`Paint.cs` fixes four gradient parameterizations in unit UV space: linear is horizontal distance, radial is twice distance from center, angular is `atan2` normalized by the shader pi constant, and diamond is twice the maximum rotated Manhattan component. `SampleUV` pairs that parameter with a fixed ramp coordinate of `0.25 + 0.5/256`, matching a ramp texel center. `ComposePaintTransform` scales the first two matrix columns by inverse paint width and height.

`Mask.cs` defines alpha, outline, and luminance mask vocabulary. Binary coverage is inverted alpha presence (`a == 0` gives 1); alpha and outline both use alpha; luminance multiplies alpha by square-root weighted squared RGB using Rec.601-like weights. `MaskComposite` either isolates the target by multiplying all channels by coverage or, in pass-through mode, linearly mixes target over backdrop by coverage.

## Effects and bounds

`Effects.cs` canonicalizes Figma/render-tree effect names. `FOREGROUND_BLUR` normalizes to `LAYER_BLUR`; `GRAIN` normalizes to `TEXTURE`; render-tree naming maps those canonical names back. Visibility is type-specific: shadows require enabled nonzero alpha, inner shadows additionally require blur/offset/spread, blurs require radius or start radius, texture requires radius, noise/glass/custom require only enabled, and unknown types are invisible.

`Effects.DrawOrder` filters visible effects into fixed stages: backdrop, drop shadows, fill, stroke, inner shadows, top effects. Only the first visible backdrop-dependent effect (`BACKGROUND_BLUR` or `GLASS`) is kept in the backdrop stage; `IgnoredBackdropEffects` reports the rest. `EffectIdentity` produces sorted type-specific identity dictionaries using fields relevant to the canonical effect type.

`EffectBounds.cs` computes transformed blur reach. Basis vectors are first anisotropy-clamped to a maximum 4:1 ratio while preserving geometric mean length. Nearly isotropic perpendicular bases use uniform radius times scale; otherwise reach is the sum of absolute basis contributions. Progressive blur rotates the basis into the start/end offset direction before applying the same reach logic. `InverseTransformPoint` inverts only the linear 2×2 matrix and fails on zero or non-finite determinants.

## Effect and clip dispatch semantics

`EffectSemantics.cs` is a predicate layer for renderer implementation decisions. It computes stencil references as `(1 << depth) - 1`, shifts stencil bits by ancestor depth, decides when knockout is required, identifies soft-source gates and isolation owners, and centralizes when repaint chains, frame masks, or caster captures are needed. It also centralizes raster scale and blur tap-count decisions, including half-blur thresholds, chain blur reduction, inner-shadow sample count 4, drop-shadow count 1, and noise sample-count selection.

Noise semantics distinguish `MULTITONE` id 0, `MONOTONE` id 1, and `DUOTONE` id 2; only multitone applies opacity and only duotone has a secondary color. `ChainStrata` separates inner shadows from repaint effects (`LAYER_BLUR`, `TEXTURE`, `NOISE`), and `NeedsChain` requires multiple post-paint effects with at least one repaint effect. `PostPaint` classifies inner shadow/layer blur/texture/noise as post-paint.

`TransformClip.cs` is a vocabulary inventory derived from shader naming data: 398 programs, 614 distinct uniforms, named coordinate-space conversions, and clip-related uniform groups. It parses names such as `tileUVToNodeSpace` into source/target spaces and groups mechanisms as scissor, mask texture, corner radius, mask mode, or prototype hotspot. `EffectSemantics.DispatchClip` chooses no clip, mask mode for alpha-mask drawing, corner radius when a clip shape exists, scissor for nearly unrotated rectangles, or scissor-plus-stencil (`mask-texture`) otherwise; mechanism lookup throws if the vocabulary no longer declares the selected id.

## Tools~ reference renderer

`Tools~/render-html` is outside Unity's asset import because of the tilde. It is a dependency-free Node reference harness, not part of the pure C# assembly. `src/render.js` normalizes `design.json` transforms, renders page children to standalone SVG strings, approximates text as unshaped SVG `<text>`, uses vector fill/stroke geometry when present, synthesizes drop/inner-shadow and blur filters, clips frames, groups mask nodes with following siblings, and reports approximations/gaps.

`tools/render.mjs` accepts design JSON or `.fig` input. `.fig` is converted through `fig-to-canon.mjs` using `openfig-core` resolved from the harness or `OPENFIG_DIR`; the conversion maps ids, transforms, paints, effects, text data, masks, constraints, and vector fill/stroke paths into the canonical JSON shape. The CLI writes markdown, SVG, and optional PNG screenshots through a local Chromium-class browser.

`tools/compare-csharp.mjs` is a visual comparison harness: it renders every page child once through the JavaScript renderer and once through an external `LiveGraphSvg.dll`, screenshots both with Chromium, decodes PNGs itself, and writes side-by-side diff sheets. Fixtures under `fixtures/` include canonical design JSON, `.fig` input, expected reports, and reference PNGs for paint/effect/mask/stroke/text cases; they are test/reference data, not runtime package code.

## Packed deterministic effect compiler

`Tools~/render-html/tools/canon-to-lgpack.mjs` is a deterministic source-first compiler, not a lossless archive format. Canonical design JSON is the input program; the output artifact contains only the data needed to evaluate or render effects for one selected node. If more source data is needed later, the compiler is rerun from the source with different target/options rather than carrying unknown static data in the artifact.

The emitted `LGPK` container currently has one semantic section:

- `HOTB`: a columnar `live-graph-hot/1` effect graph with deduplicated type-specific payload tables, a selected target index, and an explicit sorted `requires` diagnostic list. `effect-local` also carries preorder node/child, paint, geometry, and render-state columns; `effect-values` intentionally omits them.

There is no `SRCB`, no `_fig` fidelity ledger, and no unknown-source payload in the compiled artifact. Unknown effects or paints are represented only as explicit typed unknown rows; data the effect compiler cannot use is not preserved.

Two profiles exist:

- `--profile effect-values --root <node-id>` compiles the owner/addressing chain plus the target node's typed effect rows. Its node table contains only count/id/type/parent; paints, geometry, text, images, siblings, masks, component data, and render-state columns are absent rather than defaulted.
- `--profile effect-local --root <node-id>` compiles the local appearance closure: target subtree silhouette data, fill/stroke paints, effect rows, ancestor transform/opacity/clip state, and the nearest preceding run of mask siblings. Ordinary siblings are excluded.

`effect-local` is an isolated local-appearance artifact, not a promise of final document compositing. If correct evaluation needs data outside the artifact, `hot.requires` names the missing input instead of pretending completeness. Current requirement vocabulary includes `backdrop`, `image-assets`, `font-glyphs`, `component-expansion`, `group-compositing`, `unsupported-effects`, `unsupported-paints`, `stroke-fidelity`, `corner-fidelity`, `shape-fidelity`, `shape-geometry`, and `text-shaping`.

The report distinguishes two different numbers: `wholeInputRatio` measures how much source was not needed for the selected target; `encodingRatio` compares the binary output with minified JSON for the same selected slice. The former is a slicing measurement, not evidence that the binary encoding itself is smaller.

The pure C# counterpart is:

- `PackValue.cs` / `PackContainer.cs`: strict LGV1/LGPK codecs and malformed-input rejection. LGPK sections are generic opaque canonical sections; archive policy is not part of the container mechanism.
- `PackedEffects.cs`: type-specific effect structs, allocation-free enum/collection APIs, draw-order and identity semantics matching `Effects.cs`;
- `PackedGraph.cs`: typed access to `HOTB`, including profile/target/requires inspection, node lookup, and conversion of effect columns into `PackedEffectSet`.

Validation harnesses live in `Tools~/packed-test` and `Tools~/packed-effects-test`; Node coverage and the compact-fixture benchmark are in `Tools~/render-html/tools/test-pack.mjs`.
