


import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));

const loadOpenfig = () => {
  const bases = [import.meta.url, join(here, "..", "package.json"), process.env.OPENFIG_DIR && join(process.env.OPENFIG_DIR, "package.json")].filter(Boolean);
  for (const base of bases) {
    try { return createRequire(base)("openfig-core"); } catch {  }
  }
  console.error("openfig-core not found. Set OPENFIG_DIR to a dir that has it (e.g. figma-adapter).");
  process.exit(2);
};
const KNOWN_TYPES = new Set(["DOCUMENT", "CANVAS", "FRAME", "ROUNDED_RECTANGLE", "ELLIPSE", "SYMBOL", "INSTANCE", "VECTOR", "TEXT", "STAR", "REGULAR_POLYGON", "LINE", "BOOLEAN_OPERATION", "GROUP"]);

const guidId = (g) => (g ? `${g.sessionID}:${g.localID}` : null);

const hexBytes = (b) => (b instanceof Uint8Array ? [...b].map((x) => x.toString(16).padStart(2, "0")).join("") : b);

const mapPaint = (p) => {
  if (!p || typeof p !== "object") return null;
  const out = { ...p };
  for (const k of ["image", "imageThumbnail", "animatedImage"])
    if (out[k]?.hash !== undefined) out[k] = { ...out[k], hash: hexBytes(out[k].hash) };
  if (out.hash !== undefined) out.hash = hexBytes(out.hash);
  return out;
};

const mapEffect = (e) => {
  if (!e || typeof e !== "object") return null;
  return { ...e };
};

export function figToCanon(figBytes, { report } = {}) {
  const { parseFig, resolveVectorNodePaths } = loadOpenfig();
  const doc = parseFig(figBytes);
  const nodes = doc.nodes ?? [];
  const note = report ?? (() => {});

  const geoCache = new WeakMap();
  const resolvedGeo = (n) => {
    if (!geoCache.has(n)) {
      const has = Array.isArray(n.fillGeometry) || Array.isArray(n.strokeGeometry);
      if (!has) geoCache.set(n, null);
      else {
        const r = resolveVectorNodePaths(doc, n);
        const one = (p) => ({
          path: p.svgPath,
          windingRule: p.windingRule === "ODD" ? "EVENODD" : "NONZERO",
          overrideID: p.styleID || 0,
        });
        geoCache.set(n, { fill: r.fill.map(one), stroke: r.stroke.map(one) });
      }
    }
    return geoCache.get(n);
  };

  const byGuid = new Map(nodes.map((n) => [guidId(n.guid), n]));
  const childrenOf = (n) => {
    const id = guidId(n.guid);
    const kids = doc.childrenMap?.get(id) ?? [];
    return kids.map((k) => (typeof k === "object" && k.guid ? k : byGuid.get(guidId(k.guid ?? k)))).filter(Boolean);
  };

  const mapNode = (n) => {
    const type = n.type;
    if (!KNOWN_TYPES.has(type)) note(`fig type ${type} (unknown)`, n.name);
    const out = {
      id: guidId(n.guid), type, name: n.name,
      visible: n.visible, opacity: n.opacity, locked: n.locked, blendMode: n.blendMode,
      size: n.size ? { x: n.size.x, y: n.size.y } : undefined,
      transform: n.transform,
      fillPaints: Array.isArray(n.fillPaints) ? n.fillPaints.map(mapPaint).filter(Boolean) : undefined,
      strokePaints: Array.isArray(n.strokePaints) ? n.strokePaints.map(mapPaint).filter(Boolean) : undefined,
      effects: Array.isArray(n.effects) ? n.effects.map(mapEffect).filter(Boolean) : undefined,
      strokeWeight: n.strokeWeight, strokeAlign: n.strokeAlign, strokeCap: n.strokeCap, strokeJoin: n.strokeJoin,
      cornerRadius: n.cornerRadius, cornerSmoothing: n.cornerSmoothing, arcData: n.arcData,
      frameMaskDisabled: n.frameMaskDisabled,
      mask: n.mask, maskType: n.maskType,
      horizontalConstraint: n.horizontalConstraint, verticalConstraint: n.verticalConstraint,
    };
    const geo = resolvedGeo(n);
    if (geo) {
      if (geo.fill.length) out.fillGeometry = geo.fill;
      if (geo.stroke.length) out.strokeGeometry = geo.stroke;
    }
    if (n.textData) {
      out.textData = n.textData;
      for (const k of ["fontName", "fontSize", "lineHeight", "letterSpacing", "textAutoResize",
        "textAlignHorizontal", "textAlignVertical", "textCase", "textDecoration", "paragraphSpacing", "paragraphIndent"])
        if (n[k] !== undefined) out[k] = n[k];
    }
    if (type === "VECTOR" || type === "BOOLEAN_OPERATION" || type === "STAR" || type === "REGULAR_POLYGON" || type === "LINE") {
      if (!geo) note("fig vector geometry unresolved (no fillGeometry)", n.name);
    }

    const kids = childrenOf(n);
    if (type === "INSTANCE") {
      const symId = n.symbolData?.symbolID ?? n.symbolData;
      const sym = byGuid.get(guidId(symId));
      out.componentId = sym?.componentKey ?? sym?.key;
      if (sym) {
        out.children = childrenOf(sym).map(mapNode);
        note("instance:inlined from SYMBOL subtree", n.name);
      }
    } else if (kids.length) {
      out.children = kids.map(mapNode);
    }
    return out;
  };

  const docNode = nodes.find((n) => n.type === "DOCUMENT");
  const pages = childrenOf(docNode ?? {}).filter((c) => c.type === "CANVAS" && !c.internalOnly);
  const root = {
    id: "0:0", type: "DOCUMENT", name: doc.header?.title ?? docNode?.name ?? "fig",
    children: pages.map(mapNode),
  };
  return { name: root.name, schemaVersion: 0, editorType: "figma", document: root, components: {}, componentSets: {}, styles: {}, images: doc.images ?? {} };
}


const isMain = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  const src = process.argv[2];
  const out = process.argv[3];
  if (!src) { console.error("usage: node tools/fig-to-canon.mjs <file.fig> [out.json]"); process.exit(2); }
  const notes = [];
  const canon = figToCanon(new Uint8Array(readFileSync(resolve(src))), { report: (k, n) => notes.push(`${k} — ${n}`) });
  const json = JSON.stringify(canon, null, 2) + "\n";
  if (out) { const { writeFileSync } = await import("node:fs"); writeFileSync(out, json); console.log(out); }
  else console.log(json);
  for (const s of notes) console.error(`  note  ${s}`);
}