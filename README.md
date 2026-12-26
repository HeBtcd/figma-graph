# figma-graph

[English](README.md) / [简体中文](README.zh-CN.md)

Use Figma paths, paints, masks and effects in C# without linking Unity. The geometry routines build meshes, while a separate Node.js compiler packs the effects of a selected node into an `LGPK` file. Your application supplies the renderer.

## Compile a fixture and read it in C#

Use Node.js 22+ and a .NET SDK with the .NET 8 runtime and targeting pack. Run these commands at the repository root. The sample [design](Tools~/render-html/fixtures/rich.design.json) contains node `22:3`.

```sh
node Tools~/render-html/tools/canon-to-lgpack.mjs Tools~/render-html/fixtures/rich.design.json sample.lgpk --root 22:3 --report sample.report.json
dotnet run --project Tools~/lgpack-e2e -- sample.lgpk
npm test
```

The [C# check](Tools~/lgpack-e2e/Program.cs) reads the `HOTB` section, verifies that decoding and re-encoding its `LGV1` payload preserves the bytes, and exercises the geometry code. Look for `lgpack-e2e: PASS`. [Tests](Tools~/render-html/tools/test-pack.test.mjs) also compile the same input twice and compare the outputs byte for byte.

The [compiler](Tools~/render-html/tools/canon-to-lgpack.mjs) requires `--root`. Its default `effect-local` profile retains local context for the selected node. Use `--profile effect-values` for the smaller set of effect values. Check the report for requirements before using the data in a renderer.

## Use the library

In Unity 2021.3 or later, add [package.json](package.json) as a local package and reference `FigmaGraph`. The [assembly](FigmaGraph.asmdef) has no engine references. Outside Unity, compile the root C# files as in the [test project](Tools~/figma-graph-test/figma-graph-test.csproj).

```csharp
var bytes = System.IO.File.ReadAllBytes("sample.lgpk");
var graph = FigmaGraph.PackedGraph.FromContainer(bytes);
```

[PackedGraph](PackedGraph.cs) also accepts extracted section data through `FromHotPayload`. For geometry, start with [path operations](Path.cs), [vector meshes](VectorMesh.cs) or [rectangle strokes](RectStroke.cs). [Paint](Paint.cs), [Mask](Mask.cs), [effect bounds](EffectBounds.cs) and [clipping rules](EffectSemantics.cs) can be used independently.

To inspect a design without Unity, the [preview CLI](Tools~/render-html/tools/render.mjs) accepts `--format md`, `svg`, `png` or `all`. PNG output requires Chromium. Use `CHROME_PATH` to select the executable.
