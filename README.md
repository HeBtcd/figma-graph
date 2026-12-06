# Figma Graph

`com.roundtrip.figma-graph` is a pure C# library (`FigmaGraph.asmdef`, `noEngineReferences: true`, Unity `2021.3+`, `MIT` license) and companion Node.js/.NET tooling for deterministic Figma document geometry, paints, masks, effects, and `LGPK` binary containers.

## C# Library (`FigmaGraph`)

| File | Public Types |
| --- | --- |
| `PackedGraph.cs` | `PackedGraph` (`HotFormat = "figma-graph-hot/1"`, `FromHotPayload`, `FromContainer`) |
| `PackContainer.cs` | `PackContainer`, `PackContainerSection`, `PackContainerException` (`LGPK` container / `HOTB` section) |
| `PackValue.cs` | `PackValue`, `PackValueKind`, `PackCodec`, `PackFormatException` (`LGV1` value codec) |
| `PackedEffects.cs` | `PackedEffects`, `PackedEffectSet`, `PackedEffectSetBuilder`, effect data structs |
| `EffectBounds.cs`, `EffectSemantics.cs` | `EffectBounds`, `EffectSemantics` (`ClipDispatchKind`) |
| `Path.cs`, `VectorMesh.cs`, `RectStroke.cs` | `Path`, `VectorMesh`, `RectStroke` (`Align`, `Join`, `StrokeError`) |
| `Paint.cs`, `Mask.cs` | `Paint`, `Mask` |

## Tooling (`Tools~/`)

- `Tools~/render-html/tools/canon-to-lgpack.mjs`: compiles canonical design JSON to deterministic `LGPK` containers (`--profile effect-local|effect-values`, `--root <id>`, `--report <path>`).
- `Tools~/render-html/tools/render.mjs`: renders canonical `design.json` via `Tools~/render-html/src/render.js` to `.md`, `.svg`, and optional `.png` (set `CHROME_PATH` for Chromium-backed PNG output).
- `Tools~/lgpack-e2e/lgpack-e2e.csproj`, `Tools~/rect-stroke-test/rect-stroke-test.csproj`, and `Tools~/figma-graph-test/figma-graph-test.csproj`: .NET verification harnesses for `LGPK`/`PackedGraph`, `RectStroke`, and core geometry/codec/mask invariants.

## Test

Requires Node.js 22+ and the .NET SDK.

```sh
npm test
```

Runs `node --test Tools~/render-html/tools/test-pack.test.mjs`, `dotnet run -c Release --project Tools~/rect-stroke-test`, and `dotnet run -c Release --project Tools~/figma-graph-test`.
