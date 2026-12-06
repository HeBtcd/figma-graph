#!/usr/bin/env node
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";
import { fileURLToPath } from "node:url";
import { encode as encodeValue, decode as decodeValue, encodeContainer, decodeContainer } from "./pack-value.mjs";

export const HOT_FORMAT = "figma-graph-hot/1";
export const HOT_VERSION = 1;
export const EFFECT_KINDS = Object.freeze({
  INNER_SHADOW: 0,
  DROP_SHADOW: 1,
  BACKGROUND_BLUR: 2,
  LAYER_BLUR: 3,
  TEXTURE: 6,
  NOISE: 7,
  GLASS: 8,
  UNKNOWN: 255,
});
export const PAINT_KINDS = Object.freeze({
  SOLID: 0,
  GRADIENT_LINEAR: 1,
  GRADIENT_RADIAL: 2,
  GRADIENT_ANGULAR: 3,
  GRADIENT_DIAMOND: 4,
  IMAGE: 5,
  UNKNOWN: 255,
});
export const PAINT_SLOT_FILL = 0;
export const PAINT_SLOT_STROKE = 1;

export class ConversionError extends Error {
  constructor(message) {
    super(message);
    this.name = "ConversionError";
  }
}

const isObj = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
const has = (o, k) => Object.prototype.hasOwnProperty.call(o, k);
const fail = (path, message) => { throw new ConversionError(`${path}: ${message}`); };

function pick(o, names) {
  if (!isObj(o)) return undefined;
  for (const name of names) if (has(o, name) && o[name] !== undefined && o[name] !== null) return o[name];
  return undefined;
}
function num(o, names, fallback, path) {
  const v = pick(o, names);
  if (v === undefined) return fallback;
  if (typeof v !== "number" || !Number.isFinite(v)) fail(path, `expected finite number ${names[0]}`);
  return v;
}
function bool(o, names, fallback, path) {
  const v = pick(o, names);
  if (v === undefined) return fallback;
  if (typeof v !== "boolean") fail(path, `expected boolean ${names[0]}`);
  return v;
}
function str(o, names, fallback, path) {
  const v = pick(o, names);
  if (v === undefined) return fallback;
  if (typeof v !== "string") fail(path, `expected string ${names[0]}`);
  return v;
}
function arr(o, names, path) {
  const v = pick(o, names);
  if (v === undefined) return [];
  if (!Array.isArray(v)) fail(path, `expected array ${names[0]}`);
  return v;
}
function typed(owner, field, path) {
  const v = pick(owner, [field]);
  if (typeof v !== "string" || !v) fail(path, `expected ${field} to be a non-empty string`);
  return v;
}
function colorOf(value, missingAlpha, path) {
  if (!isObj(value)) return { r: 0, g: 0, b: 0, a: missingAlpha };
  return {
    r: num(value, ["r"], 0, path),
    g: num(value, ["g"], 0, path),
    b: num(value, ["b"], 0, path),
    a: num(value, ["a"], 1, path),
  };
}
function matrixOf(value, path) {
  const identity = { m00: 1, m01: 0, m02: 0, m10: 0, m11: 1, m12: 0 };
  if (value === undefined || value === null) return identity;
  if (Array.isArray(value) && Array.isArray(value[0]) && Array.isArray(value[1])) {
    value = { m00: value[0][0], m01: value[0][1], m02: value[0][2], m10: value[1][0], m11: value[1][1], m12: value[1][2] };
  }
  if (!isObj(value)) fail(path, "expected transform object");
  return {
    m00: num(value, ["m00"], 1, path),
    m01: num(value, ["m01"], 0, path),
    m02: num(value, ["m02"], 0, path),
    m10: num(value, ["m10"], 0, path),
    m11: num(value, ["m11"], 1, path),
    m12: num(value, ["m12"], 0, path),
  };
}
function putMatrix(row, m) {
  row.transformM00 = m.m00; row.transformM01 = m.m01; row.transformM02 = m.m02;
  row.transformM10 = m.m10; row.transformM11 = m.m11; row.transformM12 = m.m12;
}

function stableKey(v) {
  if (v === null) return "null";
  if (Array.isArray(v)) return `[${v.map(stableKey).join(",")}]`;
  const t = typeof v;
  if (t === "number") {
    if (!Number.isFinite(v)) throw new ConversionError("cannot dedupe non-finite number");
    return Object.is(v, -0) ? "0" : String(v);
  }
  if (t === "string") return JSON.stringify(v);
  if (t === "boolean") return String(v);
  if (t === "object") return `{${Object.keys(v).sort().map((k) => `${JSON.stringify(k)}:${stableKey(v[k])}`).join(",")}}`;
  throw new ConversionError(`cannot dedupe ${t}`);
}
function intern(rows, map, row, key = row) {
  const encoded = stableKey(key);
  if (map.has(encoded)) return map.get(encoded);
  const index = rows.length;
  rows.push(row);
  map.set(encoded, index);
  return index;
}
function columns(rows, names) {
  const out = { count: rows.length };
  for (const name of names) out[name] = rows.map((row) => row[name]);
  return out;
}

export function normalizeEffectType(type) {
  const upper = String(type ?? "").toUpperCase();
  if (upper === "FOREGROUND_BLUR") return "LAYER_BLUR";
  if (upper === "GRAIN") return "TEXTURE";
  return upper;
}

function effectCommon(e, path) {
  const visible = bool(e, ["visible", "enabled", "isEnabled"], true, path);
  const enabled = bool(e, ["enabled", "isEnabled", "visible"], true, path);
  return { enabled: visible && enabled, blendMode: str(e, ["blendMode"], "NORMAL", path) };
}
function effectXY(e, path) {
  const off = isObj(e.offset) ? e.offset : {};
  return {
    x: num(off, ["x"], num(e, ["offsetX", "blurOffsetX"], 0, path), `${path}.offset`),
    y: num(off, ["y"], num(e, ["offsetY", "blurOffsetY"], 0, path), `${path}.offset`),
  };
}
function effectRow(e, type, path) {
  const common = effectCommon(e, path);
  if (type === "DROP_SHADOW" || type === "INNER_SHADOW") {
    const c = colorOf(e.color, 0, path);
    const xy = effectXY(e, path);
    const row = {
      ...common,
      radius: num(e, ["radius", "blurRadius"], 0, path),
      offsetX: xy.x,
      offsetY: xy.y,
      spread: num(e, ["spread"], 0, path),
      colorR: c.r,
      colorG: c.g,
      colorB: c.b,
      colorA: c.a,
    };
    if (type === "DROP_SHADOW") {
      row.showShadowBehindNode = bool(e, ["showShadowBehindNode"], false, path);
      return { table: "dropShadows", kind: EFFECT_KINDS.DROP_SHADOW, row };
    }
    return { table: "innerShadows", kind: EFFECT_KINDS.INNER_SHADOW, row };
  }
  if (type === "BACKGROUND_BLUR" || type === "LAYER_BLUR") {
    const xy = effectXY(e, path);
    const row = {
      ...common,
      radius: num(e, ["radius", "blurRadius"], 0, path),
      blurType: str(e, ["blurType", "blurOpType"], "NORMAL", path),
      startRadius: num(e, ["startRadius", "blurStartRadius"], 0, path),
      offsetX: xy.x,
      offsetY: xy.y,
    };
    return { table: "blurs", kind: type === "BACKGROUND_BLUR" ? EFFECT_KINDS.BACKGROUND_BLUR : EFFECT_KINDS.LAYER_BLUR, row };
  }
  if (type === "TEXTURE") {
    const row = {
      ...common,
      radius: num(e, ["radius", "blurRadius"], 0, path),
      clipToShape: bool(e, ["clipToShape"], false, path),
      seed: num(e, ["seed"], 0, path),
      noiseSizeX: num(e, ["noiseSizeX", "noiseSize"], 0, path),
    };
    return { table: "textures", kind: EFFECT_KINDS.TEXTURE, row };
  }
  if (type === "NOISE") {
    const row = {
      ...common,
      density: num(e, ["density"], 0, path),
      noiseSizeX: num(e, ["noiseSizeX", "noiseSize"], 0, path),
      noiseType: str(e, ["noiseType"], "MONOTONE", path),
      secondaryColorAlpha: num(e, ["secondaryColorAlpha"], 0, path),
      seed: num(e, ["seed"], 0, path),
    };
    return { table: "noises", kind: EFFECT_KINDS.NOISE, row };
  }
  if (type === "GLASS") {
    const row = {
      ...common,
      radius: num(e, ["radius", "blurRadius"], 0, path),
      refractionIntensity: num(e, ["refractionIntensity"], 0, path),
      refractionDistance: num(e, ["refractionDistance"], 0, path),
      specularIntensity: num(e, ["specularIntensity"], 0, path),
      specularAngle: num(e, ["specularAngle"], 0, path),
      bevelSize: num(e, ["bevelSize"], 0, path),
      chromaticAberration: num(e, ["chromaticAberration"], 0, path),
      secondaryColorAlpha: num(e, ["secondaryColorAlpha"], 0, path),
      splay: num(e, ["splay"], 0, path),
    };
    return { table: "glasses", kind: EFFECT_KINDS.GLASS, row };
  }
  const row = { type: typeof e.type === "string" ? e.type : type, enabled: common.enabled, blendMode: common.blendMode };
  return { table: "unknownEffects", kind: EFFECT_KINDS.UNKNOWN, row };
}

function paintCommon(p, path) {
  return {
    visible: bool(p, ["visible"], true, path),
    opacity: num(p, ["opacity"], 1, path),
    blendMode: str(p, ["blendMode"], "NORMAL", path),
  };
}
function paintRow(p, path) {
  const rawType = typed(p, "type", path);
  const type = rawType.toUpperCase();
  const common = paintCommon(p, path);
  if (type === "SOLID") {
    const c = colorOf(p.color, 1, path);
    const row = { ...common, colorR: c.r, colorG: c.g, colorB: c.b, colorA: c.a };
    return { table: "solids", kind: PAINT_KINDS.SOLID, row };
  }
  if (type === "IMAGE") {
    const image = isObj(p.image) ? p.image : {};
    const filters = isObj(p.filters) ? p.filters : {};
    const row = {
      ...common,
      hash: str(image, ["hash"], str(p, ["imageHash", "hash"], "", path), `${path}.image`),
      scaleMode: str(p, ["imageScaleMode", "scaleMode"], "FILL", path),
      rotation: num(p, ["rotation"], 0, path),
      scalingFactor: num(p, ["scalingFactor"], 1, path),
      exposure: num(filters, ["exposure"], 0, `${path}.filters`),
      contrast: num(filters, ["contrast"], 0, `${path}.filters`),
      saturation: num(filters, ["saturation"], 0, `${path}.filters`),
      temperature: num(filters, ["temperature"], 0, `${path}.filters`),
      tint: num(filters, ["tint"], 0, `${path}.filters`),
      highlights: num(filters, ["highlights"], 0, `${path}.filters`),
      shadows: num(filters, ["shadows"], 0, `${path}.filters`),
    };
    putMatrix(row, matrixOf(p.transform, `${path}.transform`));
    return { table: "images", kind: PAINT_KINDS.IMAGE, row };
  }
  const gradientType = PAINT_KINDS[type];
  if (gradientType !== undefined && type.startsWith("GRADIENT_")) {
    const stops = arr(p, ["stops", "gradientStops"], path).map((stop, i) => {
      const sp = `${path}.stops[${i}]`;
      if (!isObj(stop)) fail(sp, "expected gradient stop object");
      const c = colorOf(stop.color, 1, sp);
      return { position: num(stop, ["position"], 0, sp), colorR: c.r, colorG: c.g, colorB: c.b, colorA: c.a };
    });
    const handles = arr(p, ["handles", "gradientHandles", "gradientHandlePositions"], path).map((handle, i) => {
      const hp = `${path}.handles[${i}]`;
      if (Array.isArray(handle)) {
        if (handle.length < 2 || typeof handle[0] !== "number" || typeof handle[1] !== "number" || !Number.isFinite(handle[0]) || !Number.isFinite(handle[1])) {
          fail(hp, "expected gradient handle array [x, y] of finite numbers");
        }
        return { x: handle[0], y: handle[1] };
      }
      if (!isObj(handle)) fail(hp, "expected gradient handle object");
      return { x: num(handle, ["x"], 0, hp), y: num(handle, ["y"], 0, hp) };
    });
    const row = { ...common, type: gradientType, stops, handles };
    putMatrix(row, matrixOf(p.transform ?? p.gradientTransform, `${path}.transform`));
    return { table: "gradients", kind: gradientType, row };
  }
  const row = { type: rawType, ...common };
  return { table: "unknownPaints", kind: PAINT_KINDS.UNKNOWN, row };
}

function flatten(root) {
  if (!isObj(root)) throw new ConversionError("invalid design JSON: document must be an object");
  const out = [];
  const active = new Set();
  const visit = (node, parent, nodePath) => {
    if (!isObj(node)) fail(nodePath, "expected node object");
    if (typeof node.type !== "string" || node.type.length === 0) fail(nodePath, "expected node.type to be a non-empty string");
    if (active.has(node)) fail(nodePath, "document tree contains a cycle");
    active.add(node);
    const index = out.length;
    const rec = { node, parent, children: [], path: nodePath };
    out.push(rec);
    try {
      const children = node.children === undefined || node.children === null ? [] : node.children;
      if (!Array.isArray(children)) fail(`${nodePath}.children`, "expected an array");
      for (let i = 0; i < children.length; i++) rec.children.push(visit(children[i], index, `${nodePath}.children[${i}]`));
    } finally {
      active.delete(node);
    }
    return index;
  };
  visit(root, -1, "document");
  return out;
}

function rootOf(input) {
  if (!isObj(input)) throw new ConversionError("invalid design JSON: expected input object");
  if (has(input, "document")) {
    if (!isObj(input.document)) throw new ConversionError("invalid design JSON: document must be an object");
    return input.document;
  }
  return input;
}

function cornerRadiiOf(node, path) {
  const rect = pick(node, ["rectangleCornerRadii"]);
  if (rect !== undefined) {
    if (!Array.isArray(rect) || rect.length !== 4) fail(path, "expected rectangleCornerRadii array of length 4");
    return rect.map((v) => {
      if (typeof v !== "number" || !Number.isFinite(v)) fail(path, "expected finite rectangleCornerRadii entry");
      return v;
    });
  }
  const c = pick(node, ["cornerRadius"]);
  if (c === undefined) return [0, 0, 0, 0];
  if (Array.isArray(c)) {
    if (c.length !== 1 && c.length !== 4) fail(path, "expected cornerRadius number or 4-element array");
    const nums = c.map((v) => {
      if (typeof v !== "number" || !Number.isFinite(v)) fail(path, "expected finite cornerRadius");
      return v;
    });
    return nums.length === 1 ? [nums[0], nums[0], nums[0], nums[0]] : nums;
  }
  if (typeof c !== "number" || !Number.isFinite(c)) fail(path, "expected finite cornerRadius");
  return [c, c, c, c];
}
function sizePart(node, axis, boxKey) {
  if (isObj(node.size) && typeof node.size[axis] === "number" && Number.isFinite(node.size[axis])) return node.size[axis];
  if (isObj(node.absoluteBoundingBox) && typeof node.absoluteBoundingBox[boxKey] === "number" && Number.isFinite(node.absoluteBoundingBox[boxKey])) return node.absoluteBoundingBox[boxKey];
  return 0;
}
function textRow(node, nodeIndex, path) {
  const font = isObj(node.fontName) ? node.fontName : {};
  const data = isObj(node.textData) ? node.textData : {};
  let fontSize = 0;
  if (isObj(node.fontSize)) fontSize = num(node.fontSize, ["value"], 0, `${path}.fontSize`);
  else if (node.fontSize !== undefined && node.fontSize !== null) {
    if (typeof node.fontSize !== "number" || !Number.isFinite(node.fontSize)) fail(path, "expected finite fontSize");
    fontSize = node.fontSize;
  }
  return {
    node: nodeIndex,
    characters: str(data, ["characters"], str(node, ["characters"], "", path), `${path}.textData`),
    fontFamily: str(font, ["family"], str(node, ["fontFamily"], "", path), `${path}.fontName`),
    fontStyle: str(font, ["style"], str(node, ["fontStyle"], "", path), `${path}.fontName`),
    fontPostscript: str(font, ["postscript", "postScript", "postScriptName"], str(node, ["fontPostscript", "fontPostScript"], "", path), `${path}.fontName`),
    fontSize,
    alignHorizontal: str(node, ["textAlignHorizontal", "alignHorizontal"], "", path),
    alignVertical: str(node, ["textAlignVertical", "alignVertical"], "", path),
    autoResize: str(node, ["textAutoResize", "autoResize"], "", path),
  };
}

function gradientTable(rows) {
  const out = {
    count: rows.length,
    type: [], visible: [], opacity: [], blendMode: [],
    transformM00: [], transformM01: [], transformM02: [], transformM10: [], transformM11: [], transformM12: [],
    stopOffset: [], stopCount: [], stopPosition: [], stopColorR: [], stopColorG: [], stopColorB: [], stopColorA: [],
    handleOffset: [], handleCount: [], handleX: [], handleY: [],
  };
  for (const row of rows) {
    out.type.push(row.type); out.visible.push(row.visible); out.opacity.push(row.opacity); out.blendMode.push(row.blendMode);
    out.transformM00.push(row.transformM00); out.transformM01.push(row.transformM01); out.transformM02.push(row.transformM02);
    out.transformM10.push(row.transformM10); out.transformM11.push(row.transformM11); out.transformM12.push(row.transformM12);
    out.stopOffset.push(out.stopPosition.length); out.stopCount.push(row.stops.length);
    for (const s of row.stops) {
      out.stopPosition.push(s.position); out.stopColorR.push(s.colorR); out.stopColorG.push(s.colorG); out.stopColorB.push(s.colorB); out.stopColorA.push(s.colorA);
    }
    out.handleOffset.push(out.handleX.length); out.handleCount.push(row.handles.length);
    for (const h of row.handles) { out.handleX.push(h.x); out.handleY.push(h.y); }
  }
  return out;
}

export function buildHotGraph(input, options = {}) {
  const profile = options.profile ?? "effect-local";
  const flat = flatten(rootOf(input));
  const childIndices = [];
  const childOffset = [];
  const childCount = [];
  for (const rec of flat) {
    childOffset.push(childIndices.length);
    childCount.push(rec.children.length);
    childIndices.push(...rec.children);
  }

  const nodes = {
    count: flat.length,
    id: [], type: [], parent: flat.map((r) => r.parent), childOffset, childCount, childIndices,
    visible: [], mask: [], maskType: [], clipsContent: [], opacity: [], blendMode: [],
    transform: { m00: [], m01: [], m02: [], m10: [], m11: [], m12: [] },
    size: { x: [], y: [] },
    cornerRadius: [], cornerRadii: { tl: [], tr: [], br: [], bl: [] }, cornerSmoothing: [],
    strokeWeight: [], strokeAlign: [], strokeCap: [], strokeJoin: [],
    fillPaintOffset: [], fillPaintCount: [], strokePaintOffset: [], strokePaintCount: [],
    effectOffset: [], effectCount: [],
    fillGeometryOffset: [], fillGeometryCount: [], strokeGeometryOffset: [], strokeGeometryCount: [], text: [],
  };
  const paintRefs = { count: 0, node: [], slot: [], kind: [], data: [], order: [] };
  const effectRefs = { count: 0, node: [], kind: [], data: [], order: [] };
  const geometry = { count: 0, node: [], slot: [], order: [], path: [], windingRule: [] };
  const textRows = [];

  const pr = { solids: [], images: [], gradients: [], unknownPaints: [] };
  const pk = { solids: new Map(), images: new Map(), gradients: new Map(), unknownPaints: new Map() };
  const er = { dropShadows: [], innerShadows: [], blurs: [], textures: [], noises: [], glasses: [], unknownEffects: [] };
  const ek = { dropShadows: new Map(), innerShadows: new Map(), blurs: new Map(), textures: new Map(), noises: new Map(), glasses: new Map(), unknownEffects: new Map() };

  const addPaints = (node, nodeIndex, slot, pathNow) => {
    const list = arr(node, slot === 0 ? ["fillPaints", "fills"] : ["strokePaints", "strokes"], pathNow);
    const start = paintRefs.node.length;
    for (let order = 0; order < list.length; order++) {
      const paintPath = `${pathNow}.${slot === 0 ? "fillPaints" : "strokePaints"}[${order}]`;
      if (!isObj(list[order])) fail(paintPath, "expected paint object");
      const built = paintRow(list[order], paintPath);
      const data = intern(pr[built.table], pk[built.table], built.row);
      paintRefs.node.push(nodeIndex); paintRefs.slot.push(slot); paintRefs.kind.push(built.kind); paintRefs.data.push(data); paintRefs.order.push(order);
    }
    return { start, count: list.length };
  };
  const addEffects = (node, nodeIndex, pathNow) => {
    const list = arr(node, ["effects"], pathNow);
    const start = effectRefs.node.length;
    let count = 0;
    for (let order = 0; order < list.length; order++) {
      const effectPath = `${pathNow}.effects[${order}]`;
      if (!isObj(list[order])) fail(effectPath, "expected effect object");
      const type = normalizeEffectType(typed(list[order], "type", effectPath));
      const built = effectRow(list[order], type, effectPath);
      const data = intern(er[built.table], ek[built.table], built.row);
      effectRefs.node.push(nodeIndex); effectRefs.kind.push(built.kind); effectRefs.data.push(data); effectRefs.order.push(order);
      count++;
    }
    return { start, count };
  };
  const addGeometry = (node, nodeIndex, slot, pathNow) => {
    const list = arr(node, slot === 0 ? ["fillGeometry"] : ["strokeGeometry"], pathNow);
    const start = geometry.node.length;
    for (let order = 0; order < list.length; order++) {
      const gp = `${pathNow}.${slot === 0 ? "fillGeometry" : "strokeGeometry"}[${order}]`;
      const g = list[order];
      if (!isObj(g)) fail(gp, "expected geometry object");
      geometry.node.push(nodeIndex); geometry.slot.push(slot); geometry.order.push(order);
      geometry.path.push(str(g, ["path", "data"], "", gp));
      geometry.windingRule.push(str(g, ["windingRule", "winding"], "NONZERO", gp));
    }
    return { start, count: list.length };
  };

  const CLIP_BY_DEFAULT = new Set(["FRAME", "INSTANCE", "COMPONENT", "COMPONENT_SET", "SECTION", "SYMBOL"]);
  const seenIds = new Set();
  for (let nodeIndex = 0; nodeIndex < flat.length; nodeIndex++) {
    const { node, path: p } = flat[nodeIndex];
    const nodeId = str(node, ["id"], "", p);
    if (!nodeId) fail(p, "expected node.id to be a non-empty string");
    if (seenIds.has(nodeId)) fail(p, `duplicate node.id ${JSON.stringify(nodeId)}`);
    seenIds.add(nodeId);
    nodes.id.push(nodeId);
    const nodeType = str(node, ["type"], "", p);
    nodes.type.push(nodeType);
    nodes.visible.push(bool(node, ["visible"], true, p));
    nodes.mask.push(bool(node, ["mask", "isMask"], false, p));
    nodes.maskType.push(str(node, ["maskType"], "ALPHA", p));
    nodes.clipsContent.push(
      has(node, "clipsContent")
        ? bool(node, ["clipsContent"], false, p)
        : (CLIP_BY_DEFAULT.has(nodeType) ? !bool(node, ["frameMaskDisabled"], false, p) : false),
    );
    nodes.opacity.push(num(node, ["opacity"], 1, p));
    nodes.blendMode.push(str(node, ["blendMode"], "", p));
    const m = matrixOf(node.transform, `${p}.transform`);
    nodes.transform.m00.push(m.m00); nodes.transform.m01.push(m.m01); nodes.transform.m02.push(m.m02);
    nodes.transform.m10.push(m.m10); nodes.transform.m11.push(m.m11); nodes.transform.m12.push(m.m12);
    nodes.size.x.push(sizePart(node, "x", "width")); nodes.size.y.push(sizePart(node, "y", "height"));
    const radii = cornerRadiiOf(node, p);
    const scalarCorner = typeof node.cornerRadius === "number" && Number.isFinite(node.cornerRadius) ? node.cornerRadius : radii[0];
    nodes.cornerRadius.push(scalarCorner);
    nodes.cornerRadii.tl.push(radii[0]); nodes.cornerRadii.tr.push(radii[1]);
    nodes.cornerRadii.br.push(radii[2]); nodes.cornerRadii.bl.push(radii[3]);
    nodes.cornerSmoothing.push(num(node, ["cornerSmoothing"], 0, p));
    nodes.strokeWeight.push(num(node, ["strokeWeight"], 0, p));
    nodes.strokeAlign.push(str(node, ["strokeAlign"], "", p));
    nodes.strokeCap.push(str(node, ["strokeCap"], "", p));
    nodes.strokeJoin.push(str(node, ["strokeJoin"], "", p));

    let part = addPaints(node, nodeIndex, 0, p); nodes.fillPaintOffset.push(part.start); nodes.fillPaintCount.push(part.count);
    part = addPaints(node, nodeIndex, 1, p); nodes.strokePaintOffset.push(part.start); nodes.strokePaintCount.push(part.count);
    part = addEffects(node, nodeIndex, p); nodes.effectOffset.push(part.start); nodes.effectCount.push(part.count);
    part = addGeometry(node, nodeIndex, 0, p); nodes.fillGeometryOffset.push(part.start); nodes.fillGeometryCount.push(part.count);
    part = addGeometry(node, nodeIndex, 1, p); nodes.strokeGeometryOffset.push(part.start); nodes.strokeGeometryCount.push(part.count);

    if (node.type === "TEXT") { nodes.text.push(textRows.length); textRows.push(textRow(node, nodeIndex, p)); }
    else nodes.text.push(-1);
  }
  paintRefs.count = paintRefs.node.length;
  effectRefs.count = effectRefs.node.length;
  geometry.count = geometry.node.length;

  const shadowCols = ["enabled", "blendMode", "radius", "offsetX", "offsetY", "spread", "colorR", "colorG", "colorB", "colorA"];
  const effects = {
    refs: effectRefs,
    dropShadows: columns(er.dropShadows, [...shadowCols, "showShadowBehindNode"]),
    innerShadows: columns(er.innerShadows, shadowCols),
    blurs: columns(er.blurs, ["enabled", "blendMode", "radius", "blurType", "startRadius", "offsetX", "offsetY"]),
    textures: columns(er.textures, ["enabled", "blendMode", "radius", "clipToShape", "seed", "noiseSizeX"]),
    noises: columns(er.noises, ["enabled", "blendMode", "density", "noiseSizeX", "noiseType", "secondaryColorAlpha", "seed"]),
    glasses: columns(er.glasses, ["enabled", "blendMode", "radius", "refractionIntensity", "refractionDistance", "specularIntensity", "specularAngle", "bevelSize", "chromaticAberration", "secondaryColorAlpha", "splay"]),
    unknownEffects: columns(er.unknownEffects, ["type", "enabled", "blendMode"]),
  };
  const paintBase = ["visible", "opacity", "blendMode"];
  const paints = {
    refs: paintRefs,
    solids: columns(pr.solids, [...paintBase, "colorR", "colorG", "colorB", "colorA"]),
    images: columns(pr.images, [...paintBase, "hash", "scaleMode", "rotation", "scalingFactor", "exposure", "contrast", "saturation", "temperature", "tint", "highlights", "shadows", "transformM00", "transformM01", "transformM02", "transformM10", "transformM11", "transformM12"]),
    gradients: gradientTable(pr.gradients),
    unknownPaints: columns(pr.unknownPaints, ["type", ...paintBase]),
  };
  const texts = columns(textRows, ["node", "characters", "fontFamily", "fontStyle", "fontPostscript", "fontSize", "alignHorizontal", "alignVertical", "autoResize"]);
  const hot = { format: HOT_FORMAT, version: HOT_VERSION, profile, nodes, paints, effects, geometry, texts };
  return {
    hot,
    stats: {
      nodeCount: flat.length,
      paintCount: paintRefs.count,
      uniquePaintCount: pr.solids.length + pr.images.length + pr.gradients.length + pr.unknownPaints.length,
      effectCount: effectRefs.count,
      uniqueEffectCount: er.dropShadows.length + er.innerShadows.length + er.blurs.length + er.textures.length + er.noises.length + er.glasses.length + er.unknownEffects.length,
      geometryCount: geometry.count,
      textCount: textRows.length,
    },
  };
}

const utf8 = new TextEncoder();
function sha256(bytes) { return createHash("sha256").update(bytes).digest("hex"); }
function parseInput(input, options) {
  if (typeof input === "string") {
    try { return { value: JSON.parse(input), inputBytes: utf8.encode(input).length, inputHash: sha256(utf8.encode(input)) }; }
    catch (error) { throw new ConversionError(`invalid JSON input: ${error.message}`); }
  }
  if (input instanceof Uint8Array || input instanceof ArrayBuffer || ArrayBuffer.isView(input)) {
    const bytes = input instanceof Uint8Array ? input : new Uint8Array(input instanceof ArrayBuffer ? input : input.buffer, input.byteOffset ?? 0, input.byteLength);
    try {
      const text = new TextDecoder("utf-8", { fatal: true }).decode(bytes);
      return { value: JSON.parse(text), inputBytes: bytes.byteLength, inputHash: sha256(bytes) };
    } catch (error) { throw new ConversionError(`invalid JSON input bytes: ${error.message}`); }
  }
  let inputBytes = 0;
  try { inputBytes = utf8.encode(JSON.stringify(input) ?? "").length; } catch { inputBytes = 0; }
  return { value: input, inputBytes: options.inputBytes ?? inputBytes, inputHash: null };
}

function findNodePath(input, rootId, profile) {
  if (typeof rootId !== "string" || !rootId) throw new ConversionError(`${profile} profile requires --root <node-id>`);
  const root = rootOf(input);
  const path = [];
  const active = new Set();
  const visit = (node, trail) => {
    if (!isObj(node)) return false;
    if (active.has(node)) throw new ConversionError(`${profile} search encountered a document cycle`);
    active.add(node);
    try {
      const next = [...trail, node];
      if (node.id === rootId) { path.push(...next); return true; }
      for (const child of Array.isArray(node.children) ? node.children : []) {
        if (visit(child, next)) return true;
      }
      return false;
    } finally {
      active.delete(node);
    }
  };
  if (!visit(root, [])) throw new ConversionError(`${profile} root ${JSON.stringify(rootId)} not found`);
  return path;
}

export function effectValueDocument(input, rootId) {
  const path = findNodePath(input, rootId, "effect-values");
  const shallow = (node) => {
    return {
      id: str(node, ["id"], "", "$"),
      type: str(node, ["type"], "", "$"),
    };
  };
  let child = null;
  for (let i = path.length - 1; i >= 0; i--) {
    const current = shallow(path[i]);
    if (i === path.length - 1 && Array.isArray(path[i].effects)) current.effects = path[i].effects;
    if (child) current.children = [child];
    child = current;
  }
  return { document: child };
}

export function effectLocalDocument(input, rootId) {
  const path = findNodePath(input, rootId, "effect-local");
  const clone = (value) => value === undefined ? undefined : JSON.parse(JSON.stringify(value));
  const ancestorKeys = new Set([
    "id", "type", "visible", "opacity", "blendMode", "transform", "size",
    "mask", "isMask", "maskType", "frameMaskDisabled", "clipsContent", "cornerRadius",
    "rectangleCornerRadii", "cornerSmoothing", "effects",
  ]);
  const appearanceKeys = new Set([
    ...ancestorKeys,
    "fillPaints", "fills", "strokePaints", "strokes", "fillGeometry", "strokeGeometry",
    "strokeWeight", "strokeAlign", "strokeCap", "strokeJoin", "miterLimit", "dashPattern",
    "arcData", "absoluteBoundingBox", "textData", "styledTextSegments", "fontName", "fontSize", "fontWeight",
    "textAlignHorizontal", "textAlignVertical", "textAutoResize", "componentId", "symbolData",
  ]);
  const copyKeys = (node, keys) => {
    const out = {};
    for (const key of keys) {
      if (has(node, key) && node[key] !== undefined) out[key] = clone(node[key]);
    }
    return out;
  };
  const copyAppearanceTree = (node) => {
    const out = copyKeys(node, appearanceKeys);
    if (Array.isArray(node.children) && node.children.length) out.children = node.children.map(copyAppearanceTree);
    return out;
  };

  let child = copyAppearanceTree(path[path.length - 1]);
  for (let i = path.length - 2; i >= 0; i--) {
    const current = copyKeys(path[i], ancestorKeys);
    const chainChild = path[i + 1];
    const siblings = Array.isArray(path[i].children) ? path[i].children : [];
    const masks = [];
    if (!bool(chainChild, ["mask", "isMask"], false, "document")) {
      const chainIndex = siblings.indexOf(chainChild);
      let collecting = false;
      for (let j = chainIndex - 1; j >= 0; j--) {
        const sibling = siblings[j];
        const sibMask = isObj(sibling) && bool(sibling, ["mask", "isMask"], false, "document");
        if (sibMask) {
          collecting = true;
          masks.unshift(copyAppearanceTree(sibling));
        } else if (collecting) {
          break;
        }
      }
    }
    current.children = [...masks, child];
    child = current;
  }
  return { document: child };
}

function scanLocalRequirements(input) {
  const requirements = new Set();
  const visit = (node) => {
    if (!isObj(node) || node.visible === false) return;
    const hasStrokes = (Array.isArray(node.strokePaints) && node.strokePaints.length > 0) || (Array.isArray(node.strokes) && node.strokes.length > 0);
    if (hasStrokes) {
      if (Array.isArray(node.dashPattern) && node.dashPattern.length > 0) requirements.add("stroke-fidelity");
      if (typeof node.miterLimit === "number" && node.miterLimit !== 4) requirements.add("stroke-fidelity");
    }
    if (Array.isArray(node.rectangleCornerRadii) && node.rectangleCornerRadii.some((v) => typeof v === "number" && v !== 0)) requirements.add("corner-fidelity");
    if (node.arcData !== undefined) requirements.add("shape-fidelity");
    const proceduralShape = node.type === "VECTOR" || node.type === "STAR" || node.type === "REGULAR_POLYGON" || node.type === "LINE" || node.type === "BOOLEAN_OPERATION";
    const hasGeometry = (Array.isArray(node.fillGeometry) && node.fillGeometry.length > 0) || (Array.isArray(node.strokeGeometry) && node.strokeGeometry.length > 0);
    if (proceduralShape && !hasGeometry) requirements.add("shape-geometry");
    if ((node.componentId !== undefined || node.symbolData !== undefined) && (!Array.isArray(node.children) || node.children.length === 0)) requirements.add("component-expansion");
    if (Array.isArray(node.styledTextSegments) && node.styledTextSegments.length > 1) requirements.add("text-shaping");
    for (const child of Array.isArray(node.children) ? node.children : []) visit(child);
  };
  visit(rootOf(input));
  return requirements;
}

function pruneEffectValuesHot(hot) {
  hot.nodes = {
    count: hot.nodes.count,
    id: hot.nodes.id,
    type: hot.nodes.type,
    parent: hot.nodes.parent,
  };
  delete hot.paints;
  delete hot.geometry;
  delete hot.texts;
}

function hotRequirements(hot, localRequirements) {
  const renderDependencies = localRequirements !== null;
  const requirements = new Set(localRequirements ?? []);
  const add = (name) => requirements.add(name);
  const effectivelyVisible = new Array(hot.nodes.count);
  for (let i = 0; i < hot.nodes.count; i++) {
    const parent = hot.nodes.parent[i];
    effectivelyVisible[i] = hot.nodes.visible[i] && (parent < 0 || effectivelyVisible[parent]);
  }
  if (renderDependencies && !effectivelyVisible[hot.target]) return [];
  if (renderDependencies) {
    for (let i = 0; i < hot.nodes.count; i++) {
      if (!effectivelyVisible[i]) continue;
      const type = hot.nodes.type[i];
      const blend = hot.nodes.blendMode[i];
      if (type === "TEXT") add("font-glyphs");
      if (blend && blend !== "NORMAL" && blend !== "PASS_THROUGH") add("backdrop");
      if ((type === "FRAME" || type === "GROUP" || type === "INSTANCE") && hot.nodes.effectCount[i] > 0) {
        for (let p = hot.nodes.parent[hot.target]; p >= 0; p = hot.nodes.parent[p]) {
          if (p === i) { add("group-compositing"); break; }
        }
      }
    }
    for (let i = 0; i < hot.paints.refs.count; i++) {
      if (!effectivelyVisible[hot.paints.refs.node[i]]) continue;
      const kind = hot.paints.refs.kind[i];
      if (kind === PAINT_KINDS.IMAGE) add("image-assets");
      if (kind === PAINT_KINDS.UNKNOWN) add("unsupported-paints");
    }
  }
  for (let i = 0; i < hot.effects.refs.count; i++) {
    if (renderDependencies && !effectivelyVisible[hot.effects.refs.node[i]]) continue;
    const kind = hot.effects.refs.kind[i];
    if (renderDependencies && (kind === EFFECT_KINDS.BACKGROUND_BLUR || kind === EFFECT_KINDS.GLASS)) add("backdrop");
    if (kind === EFFECT_KINDS.UNKNOWN) add("unsupported-effects");
  }
  return [...requirements].sort();
}

export function convertCanonToLgpack(input, options = {}) {
  const profile = options.profile ?? "effect-local";
  if (profile !== "effect-values" && profile !== "effect-local") throw new ConversionError("--profile must be effect-values or effect-local");
  const parsed = parseInput(input, options);
  if (profile === "effect-values") parsed.value = effectValueDocument(parsed.value, options.root);
  else parsed.value = effectLocalDocument(parsed.value, options.root);

  const localRequirements = profile === "effect-local" ? scanLocalRequirements(parsed.value) : null;
  const { hot, stats } = buildHotGraph(parsed.value, { profile });
  hot.target = hot.nodes.id.indexOf(options.root);
  if (hot.target < 0) throw new ConversionError(`compiled graph does not contain target ${JSON.stringify(options.root)}`);
  hot.requires = hotRequirements(hot, localRequirements);
  if (profile === "effect-values") pruneEffectValuesHot(hot);
  let hotPayload;
  try {
    hotPayload = encodeValue(hot);
  } catch (error) {
    throw new ConversionError(`effect graph cannot be represented: ${error.message}`);
  }
  const bytes = encodeContainer({ HOTB: hotPayload });
  const digest = sha256(bytes);
  const inputBytes = parsed.inputBytes;
  const sliceJsonBytes = utf8.encode(JSON.stringify(parsed.value)).length;
  const report = {
    format: "LGPK",
    hotFormat: HOT_FORMAT,
    sha256: digest,
    outputSha256: digest,
    inputSha256: parsed.inputHash,
    inputBytes,
    outputBytes: bytes.length,
    hotPayloadBytes: hotPayload.length,
    sameSliceMinifiedJsonBytes: sliceJsonBytes,
    wholeInputRatio: inputBytes > 0 ? bytes.length / inputBytes : null,
    encodingRatio: sliceJsonBytes > 0 ? bytes.length / sliceJsonBytes : null,
    nodeCount: stats.nodeCount,
    paintCount: stats.paintCount,
    uniquePaintCount: stats.uniquePaintCount,
    effectCount: stats.effectCount,
    uniqueEffectCount: stats.uniqueEffectCount,
    geometryCount: stats.geometryCount,
    textCount: stats.textCount,
    profile,
    requires: hot.requires,
    sections: ["HOTB"],
  };
  return { bytes, hot, hotPayload, report, outputBytes: bytes.length };
}

export const convert = convertCanonToLgpack;
export const convertCanonical = convertCanonToLgpack;

export function decodeLgpack(bytes) {
  const container = decodeContainer(bytes);
  if (!container.HOTB) throw new ConversionError("LGPK container has no HOTB section");
  const hot = decodeValue(container.HOTB);
  if (!isObj(hot) || hot.format !== HOT_FORMAT) throw new ConversionError(`LGPK HOTB payload does not contain ${HOT_FORMAT}`);
  return {
    container,
    hot,
    sections: container.sections.map((s) => s.id),
  };
}

export function usage() {
  return "usage: node tools/canon-to-lgpack.mjs <input.design.json> [output.lgpack] --root <node-id> [--profile effect-values|effect-local] [--report out.json] [--stdout-report]";
}
export function parseArgs(argv) {
  const positional = [];
  const out = { profile: "effect-local", reportPath: null, stdoutReport: false, help: false, root: null };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--stdout-report") out.stdoutReport = true;
    else if (a === "--help" || a === "-h") out.help = true;
    else if (a === "--profile") out.profile = argv[++i];
    else if (a === "--root") out.root = argv[++i];
    else if (a.startsWith("--root=")) out.root = a.slice(7);
    else if (a.startsWith("--profile=")) out.profile = a.slice(10);
    else if (a === "--report") out.reportPath = argv[++i];
    else if (a.startsWith("--report=")) out.reportPath = a.slice(9);
    else if (a.startsWith("--")) throw new ConversionError(`unknown option ${a}`);
    else positional.push(a);
  }
  if (out.help) return out;
  if (positional.length < 1 || positional.length > 2) throw new ConversionError("expected one input and at most one output path");
  if (out.profile !== "effect-values" && out.profile !== "effect-local") throw new ConversionError("--profile must be effect-values or effect-local");
  if (out.reportPath === undefined || positional.includes(undefined)) throw new ConversionError("missing option value");
  out.inputPath = positional[0];
  out.outputPath = positional[1] ?? (/\.json$/i.test(out.inputPath) ? out.inputPath.replace(/\.json$/i, ".lgpack") : `${out.inputPath}.lgpack`);
  return out;
}
export function main(argv = process.argv.slice(2)) {
  try {
    const args = parseArgs(argv);
    if (args.help) { console.log(usage()); return 0; }
    let text;
    try { text = fs.readFileSync(args.inputPath, "utf8"); }
    catch (error) { throw new ConversionError(`cannot read ${args.inputPath}: ${error.message}`); }
    const result = convertCanonToLgpack(text, { profile: args.profile, root: args.root });
    fs.writeFileSync(args.outputPath, result.bytes);
    const report = { ...result.report, input: args.inputPath, output: args.outputPath };
    if (args.reportPath) fs.writeFileSync(args.reportPath, `${JSON.stringify(report, null, 2)}\n`);
    if (args.stdoutReport) console.log(JSON.stringify(report, null, 2));
    else console.log(`LGPK ${args.outputPath}: ${report.inputBytes} -> ${report.outputBytes} bytes (slice JSON ${report.sameSliceMinifiedJsonBytes}, hot ${report.hotPayloadBytes}, sha256 ${report.sha256.slice(0, 12)}…)`);
    return 0;
  } catch (error) {
    console.error(error.message);
    console.error(usage());
    process.exitCode = 1;
    return 1;
  }
}

const thisFile = fileURLToPath(import.meta.url);
if (process.argv[1] && path.resolve(process.argv[1]) === thisFile) main();

export default {
  HOT_FORMAT,
  HOT_VERSION,
  EFFECT_KINDS,
  PAINT_KINDS,
  PAINT_SLOT_FILL,
  PAINT_SLOT_STROKE,
  ConversionError,
  normalizeEffectType,
  effectValueDocument,
  effectLocalDocument,
  buildHotGraph,
  convertCanonToLgpack,
  convert,
  convertCanonical,
  decodeLgpack,
  parseArgs,
  usage,
  main,
};
