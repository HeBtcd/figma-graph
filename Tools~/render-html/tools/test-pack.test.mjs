import test from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { normalizeDoc, renderCanon } from "../src/render.js";

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = resolve(here, "../../..");
const compiler = join(here, "canon-to-lgpack.mjs");
const renderCli = join(here, "render.mjs");
const examplePath = join(here, "../fixtures/example.design.json");
const richPath = join(here, "../fixtures/rich.design.json");
const csproj = join(repoRoot, "Tools~/lgpack-e2e/lgpack-e2e.csproj");

test("CLI canon-to-lgpack emits deterministic LGPK across profiles and passes C# FigmaGraph E2E", () => {
  const dir = mkdtempSync(join(tmpdir(), "lgpack-e2e-"));
  try {
    const outEx = join(dir, "example.lgpk");
    const outRich1 = join(dir, "rich-1.lgpk");
    const outRich2 = join(dir, "rich-2.lgpk");
    const outValues = join(dir, "rich-values.lgpk");
    const outReport = join(dir, "rich.report.json");

    execFileSync(process.execPath, [compiler, examplePath, outEx, "--root", "0:0"], { encoding: "utf8" });
    execFileSync(process.execPath, [compiler, richPath, outRich1, "--root", "22:3", "--report", outReport], { encoding: "utf8" });
    execFileSync(process.execPath, [compiler, richPath, outRich2, "--root", "22:3"], { encoding: "utf8" });
    execFileSync(process.execPath, [compiler, richPath, outValues, "--profile", "effect-values", "--root", "22:3"], { encoding: "utf8" });

    assert.equal(readFileSync(outRich1).equals(readFileSync(outRich2)), true);

    const report = JSON.parse(readFileSync(outReport, "utf8"));
    assert.equal(report.format, "LGPK");
    assert.equal(report.hotFormat, "figma-graph-hot/1");
    assert.equal(report.profile, "effect-local");
    assert.equal(report.outputBytes, readFileSync(outRich1).byteLength);

    const csharpOut = execFileSync("dotnet", ["run", "--project", csproj, "--", outEx, outRich1, outValues], {
      cwd: repoRoot,
      encoding: "utf8",
    });
    assert.match(csharpOut, /lgpack-e2e: PASS/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("PackedGraph preserves shadow RGB, deduplicates shared effects, and respects default clipping by node type", () => {
  const dir = mkdtempSync(join(tmpdir(), "lgpack-rgb-"));
  try {
    const docPath = join(dir, "synthetic.design.json");
    const outLgpk = join(dir, "synthetic.lgpk");
    const sharedShadow = {
      type: "DROP_SHADOW",
      visible: true,
      blendMode: "NORMAL",
      radius: 4,
      offset: { x: 1, y: 2 },
      spread: 0,
      color: { r: 0.9, g: 0.2, b: 0.1, a: 0.8 },
      showShadowBehindNode: true,
    };
    const doc = {
      name: "Synthetic",
      document: {
        id: "0:0",
        type: "DOCUMENT",
        children: [{
          id: "0:1",
          type: "CANVAS",
          name: "Page",
          children: [{
            id: "1:1",
            type: "FRAME",
            name: "RootFrame",
            transform: { m00: 1, m01: 0, m02: 0, m10: 0, m11: 1, m12: 0 },
            size: { x: 200, y: 120 },
            children: [
              {
                id: "1:2",
                type: "GROUP",
                name: "GroupA",
                transform: { m00: 1, m01: 0, m02: 10, m10: 0, m11: 1, m12: 10 },
                size: { x: 40, y: 40 },
                effects: [sharedShadow],
                children: [],
              },
              {
                id: "1:3",
                type: "TEXT",
                name: "LabelB",
                transform: { m00: 1, m01: 0, m02: 60, m10: 0, m11: 1, m12: 10 },
                size: { x: 80, y: 24 },
                fontSize: 16,
                textData: { characters: "Hi" },
                effects: [{ ...sharedShadow, color: { ...sharedShadow.color } }],
                children: [],
              },
            ],
          }],
        }],
      },
    };
    writeFileSync(docPath, JSON.stringify(doc));
    execFileSync(process.execPath, [compiler, docPath, outLgpk, "--root", "1:1"], { encoding: "utf8" });
    const csharpOut = execFileSync("dotnet", ["run", "--project", csproj, "--", outLgpk], {
      cwd: repoRoot,
      encoding: "utf8",
    });
    assert.match(csharpOut, /dropTable=1 dropRefs=2/);
    assert.match(csharpOut, /dropRgb=0\.9,0\.2,0\.1/);
    assert.match(csharpOut, /clips=\[0:0=0,0:1=0,1:1=1,1:2=0,1:3=0\]/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("render.js preserves rotated transforms, emits fallback strokes without strokeGeometry, and clips only containers", () => {
  const doc = {
    document: {
      id: "0:0",
      type: "DOCUMENT",
      children: [{
        id: "0:1",
        type: "CANVAS",
        name: "Page",
        children: [{
          id: "1:1",
          type: "FRAME",
          name: "Root",
          transform: { m00: 1, m01: 0, m02: 0, m10: 0, m11: 1, m12: 0 },
          size: { x: 240, y: 120 },
          clipsContent: false,
          children: [
            {
              id: "1:2",
              type: "GROUP",
              name: "UnclippedGroup",
              transform: { m00: 0, m01: -1, m02: 40, m10: 1, m11: 0, m12: 10 },
              size: { x: 50, y: 30 },
              children: [
                {
                  id: "1:3",
                  type: "RECTANGLE",
                  name: "StrokedRect",
                  transform: { m00: 1, m01: 0, m02: 5, m10: 0, m11: 1, m12: 5 },
                  size: { x: 30, y: 20 },
                  strokeWeight: 2,
                  strokeAlign: "INSIDE",
                  strokePaints: [{ type: "SOLID", visible: true, opacity: 1, color: { r: 1, g: 0, b: 0, a: 1 } }],
                  children: [],
                },
              ],
            },
          ],
        }],
      }],
    },
  };
  const { pages } = renderCanon(doc);
  const svg = pages[0].nodes[0].svg;
  assert.match(svg, /transform="matrix\(0 1 -1 0 40 10\)"/);
  assert.match(svg, /fill="none" stroke="#ff0000" stroke-width="2"/);
  assert.doesNotMatch(svg, /<clipPath/);
  assert.doesNotMatch(svg, /NaN/);

  const arrayTransformDoc = normalizeDoc({
    document: {
      children: [{
        type: "CANVAS",
        children: [{
          id: "n1",
          type: "RECTANGLE",
          transform: [[1, 0, 12], [0, 1, 24]],
          size: { x: 10, y: 10 },
          children: [{ id: "n2", type: "RECTANGLE", size: { x: 5, y: 5 } }],
        }],
      }],
    },
  });
  assert.equal(arrayTransformDoc.document.children[0].children[0].children[0].transform, undefined);
});

test("CLI canon-to-lgpack and render.mjs reject invalid or unsupported inputs with nonzero exit", () => {
  const dir = mkdtempSync(join(tmpdir(), "lgpack-bad-"));
  try {
    const badJson = join(dir, "bad.json");
    writeFileSync(badJson, "{not-json");
    assert.throws(() => execFileSync(process.execPath, [compiler, badJson, join(dir, "out.lgpk")], { stdio: "pipe" }));
    assert.throws(() => execFileSync(process.execPath, [compiler, richPath, join(dir, "out.lgpk"), "--root", "999:999"], { stdio: "pipe" }));
    const figFile = join(dir, "bad.fig");
    writeFileSync(figFile, "dummy");
    assert.throws(() => execFileSync(process.execPath, [renderCli, figFile], { stdio: "pipe" }));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
