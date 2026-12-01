import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { performance } from "node:perf_hooks";
import { encode, decode, canonicalEquals, encodeContainer, decodeContainer } from "./pack-value.mjs";
import {
  convertCanonToLgpack,
  decodeLgpack,
  buildHotGraph,
  EFFECT_KINDS,
  PAINT_KINDS,
} from "./canon-to-lgpack.mjs";

const exampleUrl = new URL("../fixtures/example.design.json", import.meta.url);
const richUrl = new URL("../fixtures/rich.design.json", import.meta.url);
const exampleRaw = readFileSync(exampleUrl, "utf8");
const richRaw = readFileSync(richUrl, "utf8");
const exampleInputBytes = readFileSync(exampleUrl).byteLength;
const richInputBytes = readFileSync(richUrl).byteLength;
const whole = { root: "0:0" };

function bytesEqual(a, b) {
  return Buffer.from(a).equals(Buffer.from(b));
}

function flattenExpected(document) {
  const out = [];
  const visit = (node, parent) => {
    const index = out.length;
    const record = { node, parent, children: [] };
    out.push(record);
    for (const child of node.children ?? []) record.children.push(visit(child, index));
    return index;
  };
  visit(document, -1);
  return out;
}

test("LGV1 roundtrips nested canonical JSON values", () => {
  const value = {
    z: [
      null,
      false,
      true,
      "hello",
      "hello",
      "unicode π😀",
      0,
      1,
      -1,
      2147483647,
      -2147483648,
      2147483648,
      -2147483649,
      0.5,
      -0.25,
      Math.PI,
    ],
    a: {
      nested: { objects: [{ k: "v" }, { k: "v" }], empty: {} },
      array: [],
    },
    keyOrder: "does not matter",
  };

  const payload = encode(value);
  assert.equal(String.fromCharCode(...payload.slice(0, 4)), "LGV1");
  const roundtrip = decode(payload);
  assert.equal(canonicalEquals(roundtrip, value), true);
  assert.equal(roundtrip.z[9], 2147483647);
  assert.equal(roundtrip.z[10], -2147483648);
  assert.equal(roundtrip.z[11], 2147483648);
  assert.equal(roundtrip.z[14], -0.25);

  const shuffled = { keyOrder: "does not matter", a: value.a, z: value.z };
  assert.equal(bytesEqual(encode(shuffled), payload), true);

  assert.throws(() => decode(payload.slice(0, payload.length - 1)), /truncated|LGV1/);
  assert.throws(() => decode(new Uint8Array([...payload, 0])), /trailing/);
  assert.throws(() => encode({ bad: Number.NaN }), /non-finite/);
  assert.throws(() => encode({ bad: undefined }), /undefined/);
  assert.throws(() => encode({ bad: "\uD800" }), /unpaired high surrogate/);
  const nanPayload = new Uint8Array([0x4c, 0x47, 0x56, 0x31, 0, 3, 0, 0, 0, 0, 0, 0, 0xf8, 0x7f]);
  assert.throws(() => decode(nanPayload), /non-finite/);
});

test("LGPK containers are generic canonical sections, not an archive format", () => {
  const encoded = encodeContainer([
    ["XTRA", new Uint8Array([4, 5])],
    ["HOTB", new Uint8Array([1, 2, 3])],
  ]);
  assert.equal(Buffer.from(encoded).toString("hex"), "4c47504b010200484f54420300000001020358545241020000000405");
  const decoded = decodeContainer(encoded);
  assert.deepEqual(decoded.sections.map((section) => section.id), ["HOTB", "XTRA"]);
  assert.deepEqual([...decoded.HOTB], [1, 2, 3]);
  assert.deepEqual([...decoded.XTRA], [4, 5]);
  assert.throws(() => encodeContainer([["HOTB", new Uint8Array()], ["HOTB", new Uint8Array()]]), /duplicate/);
  assert.throws(() => encodeContainer([["BAD_ID", new Uint8Array()]]), /invalid section id/);
});

test("effect compilation is byte deterministic for independently parsed fixtures", () => {
  const first = convertCanonToLgpack(JSON.parse(richRaw), { inputBytes: richInputBytes, ...whole });
  const second = convertCanonToLgpack(JSON.parse(richRaw), { inputBytes: richInputBytes, ...whole });
  assert.equal(bytesEqual(first.bytes, second.bytes), true);
  assert.equal(first.report.sha256, second.report.sha256);

  const exampleA = convertCanonToLgpack(JSON.parse(exampleRaw), { inputBytes: exampleInputBytes, ...whole });
  const exampleB = convertCanonToLgpack(JSON.parse(exampleRaw), { inputBytes: exampleInputBytes, ...whole });
  assert.equal(bytesEqual(exampleA.bytes, exampleB.bytes), true);
  assert.equal(exampleA.report.sha256, exampleB.report.sha256);
});

test("effect compilation is insensitive to source object key order", () => {
  const reorder = (value) => {
    if (Array.isArray(value)) return value.map(reorder);
    if (!value || typeof value !== "object") return value;
    const out = {};
    for (const key of Object.keys(value).sort().reverse()) out[key] = reorder(value[key]);
    return out;
  };
  const source = JSON.parse(richRaw);
  const normal = convertCanonToLgpack(source, { profile: "effect-local", root: "22:3" });
  const reordered = convertCanonToLgpack(reorder(JSON.parse(richRaw)), { profile: "effect-local", root: "22:3" });
  assert.equal(bytesEqual(normal.bytes, reordered.bytes), true);
  assert.equal(normal.report.sha256, reordered.report.sha256);
});

test("LGPK is HOTB-only and carries no source archive or fidelity payload", () => {
  for (const [name, raw, inputBytes] of [
    ["example.design.json", exampleRaw, exampleInputBytes],
    ["rich.design.json", richRaw, richInputBytes],
  ]) {
    const converted = convertCanonToLgpack(JSON.parse(raw), { inputBytes, ...whole });
    const unpacked = decodeLgpack(converted.bytes);
    assert.deepEqual(unpacked.sections, ["HOTB"], name);
    assert.equal(Object.hasOwn(unpacked, "source"), false, name);
    assert.equal(Object.hasOwn(unpacked, "runtimeOnly"), false, name);
    assert.equal(unpacked.hot.format, "live-graph-hot/1", name);
    assert.equal(Object.hasOwn(converted.report, "sourcePayloadBytes"), false, name);
    assert.equal(Object.hasOwn(converted.report, "runtimeOnly"), false, name);
    assert.equal(Object.hasOwn(converted.report, "sourceOmitted"), false, name);
  }
});

test("hot schema omits static editor and roundtrip metadata", () => {
  const { hot } = decodeLgpack(convertCanonToLgpack(JSON.parse(richRaw), { inputBytes: richInputBytes, ...whole }).bytes);
  for (const key of ["name", "locked", "frameMaskDisabled"]) assert.equal(Object.hasOwn(hot.nodes, key), false, `nodes.${key}`);
  assert.equal(Object.hasOwn(hot.geometry, "overrideID"), false);
  assert.equal(Object.hasOwn(hot.paints.gradients, "typeName"), false);
  assert.equal(Object.hasOwn(hot.effects.dropShadows, "visible"), false);
  assert.equal(Object.hasOwn(hot.effects.dropShadows, "enabled"), true);
  assert.equal(Object.hasOwn(hot.effects, "kinds"), false);
  assert.equal(Object.hasOwn(hot.paints, "kinds"), false);
  assert.equal(Object.hasOwn(hot.paints, "slots"), false);
});

test("report separates whole-input reduction from same-slice encoding cost", () => {
  const converted = convertCanonToLgpack(JSON.parse(richRaw), { inputBytes: richInputBytes, root: "22:3" });
  assert.equal(converted.report.inputBytes, richInputBytes);
  assert.equal(converted.report.outputBytes, converted.bytes.length);
  assert.equal(converted.report.sameSliceMinifiedJsonBytes > 0, true);
  assert.equal(converted.report.sameSliceMinifiedJsonBytes < richInputBytes, true);
  assert.equal(typeof converted.report.wholeInputRatio, "number");
  assert.equal(typeof converted.report.encodingRatio, "number");
  assert.deepEqual(converted.report.sections, ["HOTB"]);
});

test("hot nodes are flattened in preorder with consistent parent/child columns", () => {
  const source = JSON.parse(richRaw);
  const converted = convertCanonToLgpack(source, { inputBytes: richInputBytes, ...whole });
  const { hot } = decodeLgpack(converted.bytes);
  const expected = flattenExpected(source.document);
  const nodes = hot.nodes;

  assert.equal(nodes.count, expected.length);
  assert.deepEqual(nodes.id, expected.map((record) => record.node.id ?? ""));
  assert.deepEqual(nodes.parent, expected.map((record) => record.parent));
  assert.equal(nodes.parent[0], -1);

  let totalChildren = 0;
  for (let i = 0; i < expected.length; i++) {
    const offset = nodes.childOffset[i];
    const count = nodes.childCount[i];
    const children = nodes.childIndices.slice(offset, offset + count);
    assert.deepEqual(children, expected[i].children, `child order at node ${i}`);
    for (const child of children) assert.equal(nodes.parent[child], i);
    totalChildren += count;
  }
  assert.equal(nodes.childIndices.length, totalChildren);
  assert.equal(nodes.transform.m00.length, nodes.count);
  assert.equal(nodes.size.x.length, nodes.count);
  assert.equal(nodes.fillPaintOffset.length, nodes.count);
  assert.equal(nodes.effectOffset.length, nodes.count);
  assert.equal(nodes.fillGeometryOffset.length, nodes.count);
});

test("type-specific effect extraction keeps every supported effect kind", () => {
  const source = JSON.parse(richRaw);
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { inputBytes: richInputBytes, ...whole }).bytes);
  const effects = hot.effects;

  assert.equal(effects.dropShadows.count, 1);
  assert.equal(effects.innerShadows.count, 1);
  assert.equal(effects.blurs.count, 1);
  assert.equal(effects.dropShadows.radius[0], 24);
  assert.equal(effects.dropShadows.offsetY[0], 8);
  assert.equal(effects.dropShadows.colorA[0], 0.5);
  assert.equal(effects.dropShadows.showShadowBehindNode[0], true);
  assert.equal(effects.innerShadows.radius[0], 8);
  assert.equal(effects.innerShadows.offsetX[0], 4);
  assert.equal(effects.blurs.radius[0], 6);
  assert.equal(effects.blurs.blurType[0], "NORMAL");
  assert.equal(effects.refs.kind.includes(EFFECT_KINDS.DROP_SHADOW), true);
  assert.equal(effects.refs.kind.includes(EFFECT_KINDS.INNER_SHADOW), true);
  assert.equal(effects.refs.kind.includes(EFFECT_KINDS.BACKGROUND_BLUR), true);
});

test("effect-values keeps only the owner chain and effect values", () => {
  const source = JSON.parse(richRaw);
  const result = convertCanonToLgpack(source, {
    inputBytes: richInputBytes,
    profile: "effect-values",
    root: "22:3",
  });
  const unpacked = decodeLgpack(result.bytes);
  assert.equal(unpacked.hot.profile, "effect-values");
  assert.equal(unpacked.hot.nodes.count, 4);
  assert.equal(unpacked.hot.effects.refs.count, 1);
  assert.equal(unpacked.hot.effects.dropShadows.count, 1);
  assert.equal(Object.hasOwn(unpacked.hot, "paints"), false);
  assert.equal(Object.hasOwn(unpacked.hot, "geometry"), false);
  assert.equal(Object.hasOwn(unpacked.hot, "texts"), false);
  assert.deepEqual(Object.keys(unpacked.hot.nodes).sort(), ["count", "id", "parent", "type"]);
  assert.deepEqual(unpacked.hot.nodes.id, ["0:0", "0:1", "22:2", "22:3"]);
  assert.deepEqual(unpacked.hot.requires, []);
  assert.equal(result.bytes.length < 1024, true);
});

test("compiled artifacts identify the selected target even when it has children", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{
        id: "target",
        type: "FRAME",
        effects: [{ type: "DROP_SHADOW", radius: 2, color: { r: 0, g: 0, b: 0, a: 1 } }],
        children: [{ id: "child", type: "RECTANGLE" }],
      }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.equal(hot.target, 1);
  assert.equal(hot.nodes.id[hot.target], "target");
  assert.equal(hot.requires.includes("group-compositing"), false);
});

test("ancestor group effects explicitly require omitted group compositing", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      effects: [{ type: "DROP_SHADOW", radius: 2, color: { r: 0, g: 0, b: 0, a: 1 } }],
      children: [
        { id: "omitted", type: "RECTANGLE" },
        { id: "target", type: "RECTANGLE", effects: [{ type: "DROP_SHADOW", radius: 2, color: { r: 0, g: 0, b: 0, a: 1 } }] },
      ],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.requires, ["group-compositing"]);
});

test("effect-values does not claim missing render dependencies", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{
        id: "target",
        type: "TEXT",
        blendMode: "COLOR_BURN",
        effects: [{ type: "BACKGROUND_BLUR", radius: 3 }],
        fillPaints: [{ type: "IMAGE", imageHash: "abc" }],
      }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-values", root: "target" }).bytes);
  assert.deepEqual(hot.requires, []);
  assert.equal(Object.hasOwn(hot, "paints"), false);
  assert.equal(Object.hasOwn(hot, "geometry"), false);
});

test("effect-local keeps the local appearance closure without ordinary siblings", () => {
  const source = JSON.parse(richRaw);
  const result = convertCanonToLgpack(source, {
    inputBytes: richInputBytes,
    profile: "effect-local",
    root: "22:3",
  });
  const unpacked = decodeLgpack(result.bytes);
  assert.equal(unpacked.hot.profile, "effect-local");
  assert.deepEqual(unpacked.hot.nodes.id, ["0:0", "0:1", "22:2", "22:3"]);
  assert.equal(unpacked.hot.nodes.count, 4);
  assert.equal(unpacked.hot.effects.refs.count, 1);
  assert.equal(unpacked.hot.effects.dropShadows.count, 1);
  assert.equal(unpacked.hot.paints.refs.count, 1);
  assert.equal(unpacked.hot.geometry.count, 1);
  assert.equal(unpacked.hot.texts.count, 0);
  assert.equal(result.bytes.length < 3072, true);
  assert.throws(() => convertCanonToLgpack(source, { profile: "effect-local", root: "missing" }), /not found/);
});

test("effect-local keeps only the nearest preceding mask region and omits ordinary siblings", () => {
  const shape = (id, extra = {}) => ({
    id,
    type: "RECTANGLE",
    name: id,
    size: { x: 10, y: 10 },
    transform: { m00: 1, m01: 0, m02: 0, m10: 0, m11: 1, m12: 0 },
    fillPaints: [{ type: "SOLID", color: { r: 1, g: 1, b: 1, a: 1 } }],
    fillGeometry: [{ windingRule: "NONZERO", data: "M0 0 L10 0 L10 10 L0 10 Z" }],
    ...extra,
  });
  const source = {
    document: {
      id: "root", type: "FRAME", name: "root", clipsContent: true, blendMode: "PASS_THROUGH",
      children: [
        shape("old-mask", { mask: true, maskType: "ALPHA" }),
        shape("ordinary-before"),
        shape("helper-mask", { mask: true, maskType: "ALPHA" }),
        shape("new-mask", { mask: true, maskType: "LUMINANCE" }),
        shape("target", { effects: [{ type: "DROP_SHADOW", radius: 4, color: { r: 0, g: 0, b: 0, a: 1 } }] }),
        shape("ordinary-after"),
      ],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.nodes.id, ["root", "helper-mask", "new-mask", "target"]);
  assert.equal(hot.nodes.count, 4);
  assert.equal(hot.geometry.count, 3);
  assert.equal(hot.effects.dropShadows.count, 1);
  assert.equal(hot.nodes.clipsContent[0], true);
  assert.equal(hot.nodes.blendMode[0], "PASS_THROUGH");
  assert.equal(hot.nodes.mask[1], true);
  assert.equal(hot.nodes.mask[2], true);
  assert.equal(hot.nodes.maskType[1], "ALPHA");
  assert.equal(hot.nodes.maskType[2], "LUMINANCE");
});

test("effect aliases normalize and unknown effects stay explicit requirements", () => {
  const bare = {
    id: "root",
    type: "FRAME",
    name: "aliases",
    effects: [
      { type: "FOREGROUND_BLUR", radius: 2 },
      { type: "GRAIN", radius: 1, seed: 7 },
      { type: "SOMETHING_ELSE", visible: false },
    ],
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(bare, { root: "root" }).bytes);
  assert.equal(hot.effects.refs.kind[0], EFFECT_KINDS.LAYER_BLUR);
  assert.equal(hot.effects.refs.kind[1], EFFECT_KINDS.TEXTURE);
  assert.equal(hot.effects.refs.kind[2], EFFECT_KINDS.UNKNOWN);
  assert.equal(hot.effects.blurs.count, 1);
  assert.equal(hot.effects.textures.count, 1);
  assert.equal(hot.effects.unknownEffects.count, 1);
  assert.deepEqual(hot.requires, ["unsupported-effects"]);
});

test("requirements name missing render inputs instead of pretending completeness", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{
        id: "target",
        type: "TEXT",
        blendMode: "COLOR_BURN",
        effects: [{ type: "BACKGROUND_BLUR", radius: 3 }],
        fillPaints: [{ type: "IMAGE", imageHash: "abc" }],
        textData: { characters: "hello" },
      }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.requires, ["backdrop", "font-glyphs", "image-assets"]);
});

test("source-shape fidelity losses are explicit compiler requirements", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{
        id: "target",
        type: "RECTANGLE",
        componentId: "component",
        rectangleCornerRadii: [4, 0, 0, 0],
        arcData: { startingAngle: 0, endingAngle: 1, innerRadius: 0 },
        dashPattern: [2, 2],
        styledTextSegments: [{}, {}],
        strokePaints: [{ type: "SOLID", color: { r: 0, g: 0, b: 0, a: 1 } }],
        effects: [{ type: "DROP_SHADOW", radius: 2 }],
      }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.requires, ["component-expansion", "corner-fidelity", "shape-fidelity", "stroke-fidelity", "text-shaping"]);
});

test("invisible subtrees do not create render requirements", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{
        id: "target",
        type: "FRAME",
        effects: [{ type: "DROP_SHADOW", radius: 2, color: { r: 0, g: 0, b: 0, a: 1 } }],
        children: [{
          id: "hidden",
          type: "TEXT",
          visible: false,
          blendMode: "COLOR_BURN",
          effects: [{ type: "BACKGROUND_BLUR", radius: 2 }],
          fillPaints: [{ type: "IMAGE", imageHash: "abc" }],
        }],
      }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.requires, []);
});

test("procedural shapes without lowered geometry are explicit requirements", () => {
  const source = {
    document: {
      id: "root",
      type: "FRAME",
      children: [{ id: "target", type: "STAR", effects: [{ type: "DROP_SHADOW", radius: 2 }] }],
    },
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(source, { profile: "effect-local", root: "target" }).bytes);
  assert.deepEqual(hot.requires, ["shape-geometry"]);
});

test("paint refs and type-specific tables preserve slots and dedupe repeated rows", () => {
  const { hot } = decodeLgpack(convertCanonToLgpack(JSON.parse(richRaw), { inputBytes: richInputBytes, ...whole }).bytes);
  assert.equal(hot.paints.refs.count, 29);
  assert.equal(hot.paints.refs.slot.includes(0), true);
  assert.equal(hot.paints.refs.slot.includes(1), true);
  assert.equal(hot.paints.solids.count, 18);
  assert.equal(hot.paints.images.count, 1);
  assert.equal(hot.paints.gradients.count, 2);
  assert.equal(hot.paints.refs.kind.includes(PAINT_KINDS.SOLID), true);
  assert.equal(hot.paints.refs.kind.includes(PAINT_KINDS.IMAGE), true);
  assert.equal(hot.paints.refs.kind.includes(PAINT_KINDS.GRADIENT_ANGULAR), true);
  assert.equal(hot.paints.refs.kind.includes(PAINT_KINDS.GRADIENT_DIAMOND), true);
  assert.equal(hot.requires.includes("image-assets"), true);
});

test("gradient stops, handles, and transforms are columnar and ordered", () => {
  const bare = {
    id: "gradient",
    type: "RECTANGLE",
    fillPaints: [{
      type: "GRADIENT_LINEAR",
      stops: [
        { position: 0, color: { r: 1, g: 0, b: 0, a: 1 } },
        { position: 1, color: { r: 0, g: 0, b: 1, a: 0.5 } },
      ],
      handles: [{ x: 0, y: 0.5 }, { x: 1, y: 0.5 }],
      transform: { m00: 2, m01: 0, m02: 3, m10: 0, m11: 4, m12: 5 },
    }],
  };
  const { hot } = decodeLgpack(convertCanonToLgpack(bare, { root: "gradient" }).bytes);
  const gradient = hot.paints.gradients;
  assert.equal(gradient.count, 1);
  assert.equal(gradient.type[0], PAINT_KINDS.GRADIENT_LINEAR);
  assert.equal(gradient.stopCount[0], 2);
  assert.deepEqual(gradient.stopPosition.slice(0, 2), [0, 1]);
  assert.equal(gradient.stopColorA[1], 0.5);
  assert.equal(gradient.handleCount[0], 2);
  assert.deepEqual(gradient.handleX.slice(0, 2), [0, 1]);
  assert.equal(gradient.transformM00[0], 2);
  assert.equal(gradient.transformM12[0], 5);
});

test("malformed input fails with clear errors at the right compiler stage", () => {
  assert.throws(() => convertCanonToLgpack("{not json", { root: "root" }), /invalid JSON input/);
  assert.throws(() => convertCanonToLgpack({ document: null }, { root: "root" }), /document must be an object/);
  assert.throws(() => convertCanonToLgpack({ document: { id: "root", type: "FRAME" } }, { root: "missing" }), /not found/);
  assert.throws(() => buildHotGraph({}), /node.type/);
  assert.throws(() => buildHotGraph({ document: { type: "DOCUMENT", children: {} } }), /children/);
  assert.throws(() => buildHotGraph({ id: "root", type: "FRAME", effects: [{}] }), /expected type to be a non-empty string/);
  assert.throws(() => convertCanonToLgpack({ document: { id: "root", type: "FRAME" } }, { profile: "full", root: "root" }), /--profile must be effect-values or effect-local/);
});

function timeOp(iterations, operation) {
  const start = performance.now();
  let result;
  for (let i = 0; i < iterations; i++) result = operation();
  return { ms: (performance.now() - start) / iterations, result };
}

test("compact rich fixture benchmark", () => {
  const iterations = 16;
  const source = JSON.parse(richRaw);

  JSON.stringify(JSON.parse(richRaw));
  decodeLgpack(convertCanonToLgpack(source, whole).bytes);

  const json = timeOp(iterations, () => JSON.stringify(JSON.parse(richRaw)));
  const packed = timeOp(iterations, () => convertCanonToLgpack(source, whole).bytes);
  const packedBytes = packed.result;
  const unpacked = timeOp(iterations, () => decodeLgpack(packedBytes));

  assert.equal(unpacked.result.hot.nodes.count, 38);
  console.log(
    `benchmark rich.design.json: input ${richInputBytes} B, output ${packedBytes.length} B; ` +
      `JSON parse+stringify ${json.ms.toFixed(3)} ms/op; ` +
      `lgpack compile ${packed.ms.toFixed(3)} ms/op, decode ${unpacked.ms.toFixed(3)} ms/op`,
  );
});
