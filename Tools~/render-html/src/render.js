const CLIP_BY_DEFAULT = new Set(["FRAME", "INSTANCE", "COMPONENT", "COMPONENT_SET", "SECTION", "SYMBOL"]);

const M = {
  id: { a: 1, b: 0, c: 0, d: 1, e: 0, f: 0 },
  of(t) {
    if (t == null || typeof t !== 'object') return null;
    if (Array.isArray(t)) {
      return {
        a: Number(t[0]?.[0] ?? 1),
        c: Number(t[0]?.[1] ?? 0),
        e: Number(t[0]?.[2] ?? 0),
        b: Number(t[1]?.[0] ?? 0),
        d: Number(t[1]?.[1] ?? 1),
        f: Number(t[1]?.[2] ?? 0),
      };
    }
    return { a: t.m00, c: t.m01, e: t.m02, b: t.m10, d: t.m11, f: t.m12 };
  },
  mul(p, c) {
    return {
      a: p.a * c.a + p.c * c.b,
      b: p.b * c.a + p.d * c.b,
      c: p.a * c.c + p.c * c.d,
      d: p.b * c.c + p.d * c.d,
      e: p.a * c.e + p.c * c.f + p.e,
      f: p.b * c.e + p.d * c.f + p.f,
    };
  },
  svg(m) {
    return `matrix(${n(m.a)} ${n(m.b)} ${n(m.c)} ${n(m.d)} ${n(m.e)} ${n(m.f)})`;
  },
};

const n = (v) => {
  if (!Number.isFinite(v)) return "0";
  const r = Math.round(v * 1000) / 1000;
  return String(r === 0 ? 0 : r);
};
const esc = (s) => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const hex = (c) => `#${[c.r, c.g, c.b].map((v) => Math.round(Math.min(1, Math.max(0, v ?? 0)) * 255).toString(16).padStart(2, "0")).join("")}`;

const report = () => {
  const approx = new Map();
  const gaps = new Map();
  const note = (bag, key, node) => {
    const prev = bag.get(key) ?? { key, count: 0, nodes: [] };
    prev.count++;
    if (node && prev.nodes.length < 4) prev.nodes.push(node.name ?? node.id ?? "?");
    bag.set(key, prev);
  };
  return {
    approx: (key, node) => note(approx, key, node),
    gap: (key, node) => note(gaps, key, node),
    rows() {
      return {
        approx: [...approx.values()],
        gaps: [...gaps.values()],
      };
    },
  };
};

const visiblePaint = (paints) => (Array.isArray(paints) ? paints.find((p) => p && p.visible !== false) : null);

const gradientHandles = (paint, isRadial) => {
  const raw = paint.handles ?? paint.gradientHandles ?? paint.gradientHandlePositions;
  if (Array.isArray(raw) && raw.length >= 2) {
    return raw.map((p) => (Array.isArray(p) ? { x: Number(p[0] ?? 0), y: Number(p[1] ?? 0) } : { x: Number(p?.x ?? 0), y: Number(p?.y ?? 0) }));
  }
  const t = M.of(paint.transform ?? paint.gradientTransform) ?? M.id;
  const toLocal = (p) => ({
    x: t.a * p.x + t.c * p.y + t.e,
    y: t.b * p.x + t.d * p.y + t.f,
  });
  const base = isRadial
    ? [{ x: 0.5, y: 0.5 }, { x: 1, y: 0.5 }, { x: 0.5, y: 1 }]
    : [{ x: 0, y: 0.5 }, { x: 1, y: 0.5 }, { x: 0.5, y: 1 }];
  return base.map(toLocal);
};

const gradientDef = (paint, defs, id, w, h) => {
  const stops = (paint.stops ?? paint.gradientStops ?? [])
    .slice()
    .sort((a, b) => (a.position ?? 0) - (b.position ?? 0))
    .map((s) => `<stop offset="${n(s.position ?? 0)}" stop-color="${hex(s.color ?? { r: 0, g: 0, b: 0 })}" stop-opacity="${n(s.color?.a ?? 1)}"/>`)
    .join("");
  const sx = w > 0 ? w : 1;
  const sy = h > 0 ? h : 1;
  const pts = gradientHandles(paint, paint.type === "GRADIENT_RADIAL");
  if (paint.type === "GRADIENT_LINEAR" && pts.length >= 2) {
    const p0 = pts[0];
    const p1 = pts[1];
    defs.push(
      `<linearGradient id="${id}" gradientUnits="userSpaceOnUse" x1="${n(p0.x * sx)}" y1="${n(p0.y * sy)}" x2="${n(p1.x * sx)}" y2="${n(p1.y * sy)}">${stops}</linearGradient>`,
    );
    return `url(#${id})`;
  }
  if (paint.type === "GRADIENT_RADIAL" && pts.length >= 2) {
    const c0 = pts[0];
    const c1 = pts[1];
    const r = Math.hypot((c1.x - c0.x) * sx, (c1.y - c0.y) * sy);
    defs.push(
      `<radialGradient id="${id}" gradientUnits="userSpaceOnUse" cx="${n(c0.x * sx)}" cy="${n(c0.y * sy)}" r="${n(r)}">${stops}</radialGradient>`,
    );
    return `url(#${id})`;
  }
  return null;
};

const SHADOW_SIGMA = 1 / 2;

const shadowFilter = (e, id, pad) => {
  const c = e.color ?? { r: 0, g: 0, b: 0, a: 1 };
  const sigma = Math.max(0, (e.radius ?? 0) * SHADOW_SIGMA);
  const spread = e.spread ?? 0;
  const grow = spread > 0
    ? `<feMorphology in="SourceAlpha" operator="dilate" radius="${n(spread)}" result="a"/>`
    : spread < 0
      ? `<feMorphology in="SourceAlpha" operator="erode" radius="${n(-spread)}" result="a"/>`
      : "";
  const src = spread !== 0 ? "a" : "SourceAlpha";
  return (
    `<filter id="${id}" x="${n(-pad)}" y="${n(-pad)}" width="${n(1 + 2 * pad)}" height="${n(1 + 2 * pad)}" filterUnits="objectBoundingBox">` +
    `${grow}<feGaussianBlur in="${src}" stdDeviation="${n(sigma)}" result="b"/>` +
    `<feOffset in="b" dx="${n(e.offset?.x ?? 0)}" dy="${n(e.offset?.y ?? 0)}" result="o"/>` +
    `<feFlood flood-color="${hex(c)}" flood-opacity="${n(c.a ?? 1)}" result="c"/>` +
    `<feComposite in="c" in2="o" operator="in"/></filter>`
  );
};

const blurFilter = (effects, id, pad) => {
  const sigma = Math.max(...effects.map((e) => Math.max(0, e.radius ?? 0) * SHADOW_SIGMA));
  return `<filter id="${id}" x="${n(-pad)}" y="${n(-pad)}" width="${n(1 + 2 * pad)}" height="${n(1 + 2 * pad)}" filterUnits="objectBoundingBox"><feGaussianBlur stdDeviation="${n(sigma)}"/></filter>`;
};


const innerShadowFilter = (e, id, pad) => {
  const c = e.color ?? { r: 0, g: 0, b: 0, a: 1 };
  const sigma = Math.max(0, (e.radius ?? 0) * SHADOW_SIGMA);
  const spread = e.spread ?? 0;
  const shrink = spread > 0
    ? `<feMorphology in="inv0" operator="dilate" radius="${n(spread)}" result="inv"/>`
    : spread < 0
      ? `<feMorphology in="inv0" operator="erode" radius="${n(-spread)}" result="inv"/>`
      : `<feComponentTransfer in="inv0" result="inv"><feFuncA type="linear" slope="1"/></feComponentTransfer>`;
  return (
    `<filter id="${id}" x="${n(-pad)}" y="${n(-pad)}" width="${n(1 + 2 * pad)}" height="${n(1 + 2 * pad)}" filterUnits="objectBoundingBox">` +
    `<feComponentTransfer in="SourceAlpha" result="inv0"><feFuncA type="table" tableValues="1 0"/></feComponentTransfer>` +
    `${shrink}<feGaussianBlur in="inv" stdDeviation="${n(sigma)}" result="b"/>` +
    `<feOffset in="b" dx="${n(e.offset?.x ?? 0)}" dy="${n(e.offset?.y ?? 0)}" result="o"/>` +
    `<feFlood flood-color="${hex(c)}" flood-opacity="${n(c.a ?? 1)}" result="f"/>` +
    `<feComposite in="f" in2="o" operator="in" result="s"/>` +
    `<feComposite in="s" in2="SourceAlpha" operator="in"/></filter>`
  );
};


const diamondDef = (paint, defs, id, ctm) => {
  const t = paint.transform ?? paint.gradientTransform;
  const stops = (paint.stops ?? paint.gradientStops ?? [])
    .slice()
    .sort((a, b) => (a.position ?? 0) - (b.position ?? 0))
    .map((s) => `<stop offset="${n(s.position ?? 0)}" stop-color="${hex(s.color ?? { r: 0, g: 0, b: 0 })}" stop-opacity="${n(s.color?.a ?? 1)}"/>`)
    .join("");
  const quads = [
    { sx: 1, sy: 1, pts: ".5,.5 1,.5 1,1 .5,1" },
    { sx: -1, sy: 1, pts: ".5,.5 .5,1 0,1 0,.5" },
    { sx: -1, sy: -1, pts: ".5,.5 0,.5 0,0 .5,0" },
    { sx: 1, sy: -1, pts: ".5,.5 .5,0 1,0 1,.5" },
  ];
  let body = "";
  for (const q of quads) {
    const gid = `${id}q${quads.indexOf(q)}`;

    defs.push(`<linearGradient id="${gid}" gradientUnits="userSpaceOnUse" x1="0.5" y1="0.5" x2="${n(0.5 + 0.25 * q.sx)}" y2="${n(0.5 + 0.25 * q.sy)}">${stops}</linearGradient>`);
    body += `<polygon points="${q.pts}" fill="url(#${gid})"/>`;
  }
  defs.push(`<pattern id="${id}" patternUnits="objectBoundingBox" patternContentUnits="objectBoundingBox" width="1" height="1"><g transform="${M.svg(M.of(t) ?? M.id)}">${body}</g></pattern>`);
  return `url(#${id})`;
};


const angularDef = (paint, defs, id, ctm, ctx, node) => {
  ctx.report.approx("GRADIENT_ANGULAR wedge-fan", node);
  const t = paint.transform ?? paint.gradientTransform;
  const stops = (paint.stops ?? paint.gradientStops ?? []).slice().sort((a, b) => (a.position ?? 0) - (b.position ?? 0));
  if (!stops.length) return null;
  const lerp = (a, b, k) => a + (b - a) * k;
  const sample = (pos) => {
    let lo = stops[0], hi = stops[stops.length - 1];
    for (let i = 0; i < stops.length - 1; i++)
      if (pos >= stops[i].position && pos <= stops[i + 1].position) { lo = stops[i]; hi = stops[i + 1]; break; }
    const k = hi.position === lo.position ? 0 : (pos - lo.position) / (hi.position - lo.position);
    const c = { r: lerp(lo.color.r, hi.color.r, k), g: lerp(lo.color.g, hi.color.g, k), b: lerp(lo.color.b, hi.color.b, k), a: lerp(lo.color.a ?? 1, hi.color.a ?? 1, k) };
    return hex(c) + (c.a < 1 ? `;fill-opacity:${n(c.a)}` : "");
  };
  const N = 360;
  const center = sample(0).split(";")[0];
  let body = `<circle cx="0.5" cy="0.5" r="0.06" fill="${center}"/>`;
  for (let i = 0; i < N; i++) {
    const a0 = (i / N) * Math.PI * 2, a1 = ((i + 1.6) / N) * Math.PI * 2;
    const spec = sample((i + 0.5) / N);
    const [color, op] = spec.split(";");
    body += `<path d="M.5,.5 L${n(0.5 + 1.2 * Math.cos(a0))},${n(0.5 + 1.2 * Math.sin(a0))} L${n(0.5 + 1.2 * Math.cos(a1))},${n(0.5 + 1.2 * Math.sin(a1))} Z" fill="${color}"${op ? ` ${op.replace(":", '="')}"` : ""}/>`;
  }
  defs.push(`<pattern id="${id}" patternUnits="objectBoundingBox" patternContentUnits="objectBoundingBox" width="1" height="1"><g transform="${M.svg(M.of(t) ?? M.id)}">${body}</g></pattern>`);
  return `url(#${id})`;
};

const named = new Set(["DROP_SHADOW", "LAYER_BLUR", "INNER_SHADOW"]);

const imagePaintDef = (paint, defs, id, ctx, node) => {
  const files = ctx.files ?? {};
  const hash = paint.image?.hash ?? paint.imageHash;
  const key = `images/${hash}.png`;
  const b64 = files[key] ?? files[hash];
  if (!b64) { ctx.report.gap("IMAGE fill bytes missing (doc.files)", node); return null; }
  const scale = paint.imageScaleMode ?? paint.scaleMode;
  const par = scale === "FIT" ? "xMidYMid meet" : scale === "STRETCH" ? "none" : "xMidYMid slice";
  if (scale === "TILE") ctx.report.approx("IMAGE scaleMode TILE as slice", node);
  ctx.report.approx("IMAGE resample pixelated", node);
  const t = paint.transform;
  const nonIdentity = t && (t.m00 !== 1 || t.m01 !== 0 || t.m02 !== 0 || t.m10 !== 0 || t.m11 !== 1 || t.m12 !== 0);
  if (nonIdentity) ctx.report.approx("IMAGE transform ignored", node);
  defs.push(
    `<pattern id="${id}" patternUnits="objectBoundingBox" patternContentUnits="objectBoundingBox" width="1" height="1">` +
    `<image href="data:image/png;base64,${b64}" x="0" y="0" width="1" height="1" preserveAspectRatio="${par}" image-rendering="pixelated"/>` +
    `</pattern>`,
  );
  return `url(#${id})`;
};


const paintAttr = (paint, node, ctx, ctm, w, h, channel = "fill") => {
  const a = paint.opacity ?? 1;
  const opAttr = channel === "stroke" ? "stroke-opacity" : "fill-opacity";
  if (paint.type === "SOLID") {
    const c = paint.color ?? { r: 0, g: 0, b: 0, a: 1 };
    const al = (c.a ?? 1) * a;
    return `${channel}="${hex(c)}"${al < 1 ? ` ${opAttr}="${n(al)}"` : ""}`;
  }
  if (paint.type === "GRADIENT_LINEAR" || paint.type === "GRADIENT_RADIAL") {
    const ref = gradientDef(paint, ctx.defs, `g${ctx.uid()}`, w, h);
    if (ref) return `${channel}="${ref}"${a < 1 ? ` ${opAttr}="${n(a)}"` : ""}`;
    ctx.report.gap(`paint ${paint.type}`, node);
    return null;
  }
  if (paint.type === "IMAGE") {
    const ref = imagePaintDef(paint, ctx.defs, `p${ctx.uid()}`, ctx, node);
    if (ref) return `${channel}="${ref}"${a < 1 ? ` ${opAttr}="${n(a)}"` : ""}`;
    return null;
  }
  if (paint.type === "GRADIENT_DIAMOND") {
    const ref = diamondDef(paint, ctx.defs, `d${ctx.uid()}`, ctm);
    if (ref) return `${channel}="${ref}"${a < 1 ? ` ${opAttr}="${n(a)}"` : ""}`;
    return null;
  }
  if (paint.type === "GRADIENT_ANGULAR") {
    const ref = angularDef(paint, ctx.defs, `a${ctx.uid()}`, ctm, ctx, node);
    if (ref) return `${channel}="${ref}"${a < 1 ? ` ${opAttr}="${n(a)}"` : ""}`;
    return null;
  }
  ctx.report.gap(`paint ${paint.type ?? "unknown"}`, node);
  return null;
};

const fillPaintsOf = (node) => (Array.isArray(node.fillPaints) ? node.fillPaints : Array.isArray(node.fills) ? node.fills : []);
const strokePaintsOf = (node) => (Array.isArray(node.strokePaints) ? node.strokePaints : Array.isArray(node.strokes) ? node.strokes : []);

const fillAttrs = (node, ctx, ctm, w, h) => {
  const paints = fillPaintsOf(node).filter((p) => p && p.visible !== false);
  const attrs = [];
  for (const p of paints) {
    const attr = paintAttr(p, node, ctx, ctm, w, h);
    if (attr) attrs.push(attr);
  }
  return attrs;
};

const geomOf = (node) => {
  const src = Array.isArray(node.fillGeometry) ? node.fillGeometry : [];
  const d = src
    .filter((g) => g && (g.path || g.data))
    .map((g) => ({ d: g.path ?? g.data, rule: String(g.windingRule ?? "").toUpperCase() === "EVENODD" ? "evenodd" : "nonzero" }));
  return d.length ? d : null;
};

const rectOf = (node) => {
  const s = node.size ?? {};
  const w = s.x ?? node.absoluteBoundingBox?.width ?? 0;
  const h = s.y ?? node.absoluteBoundingBox?.height ?? 0;
  const r = Array.isArray(node.cornerRadius) ? node.cornerRadius[0] : node.cornerRadius;
  return { w, h, r: r > 0 ? r : 0 };
};

const shapeBody = (node, ctx, ctm, d) => {
  const t = node.type;
  const geo = geomOf(node);
  if (geo) {
    return geo.map((g) => ({ d: g.d, rule: g.rule, box: false }));
  }
  if (t === "ELLIPSE" || t === "STAR" || t === "REGULAR_POLYGON" || t === "LINE" || t === "BOOLEAN_OPERATION" || t === "VECTOR") {
    if (t !== "ELLIPSE") ctx.report.gap(`${t} without fillGeometry`, node);
    return [{ d: null, rule: "nonzero", box: "ellipse" }];
  }
  return [{ d: null, rule: "nonzero", box: "rect" }];
};

const renderNode = (node, ctx, outer) => {
  if (!node || node.visible === false) return "";
  const local = M.of(node.transform);
  const ctm = outer === null ? M.id : M.mul(outer, local ?? M.id);
  const opacity = typeof node.opacity === "number" ? node.opacity : 1;
  const effects = Array.isArray(node.effects) ? node.effects.filter((e) => e && e.visible !== false) : [];
  for (const e of effects) if (!named.has(e.type)) ctx.report.gap(`effect ${e.type}`, node);

  const attrs = [];
  if (outer !== null && local) attrs.push(`transform="${M.svg(local)}"`);
  if (opacity < 1) attrs.push(`opacity="${n(opacity)}"`);

  const kids = Array.isArray(node.children) ? node.children : [];
  const isText = node.type === "TEXT";
  const hasShape = !isText && (visiblePaint(fillPaintsOf(node)) || visiblePaint(strokePaintsOf(node)) || node.type === "FRAME");

  let inner = "";
  if (hasShape) {
    const { w, h, r } = rectOf(node);
    const fAttrs = fillAttrs(node, ctx, ctm, w, h);
    const parts = shapeBody(node, ctx, ctm);
    const draw = (fillAttr) =>
      parts
        .map((part) => {
          if (part.box === "ellipse") return `<ellipse cx="${n(w / 2)}" cy="${n(h / 2)}" rx="${n(w / 2)}" ry="${n(h / 2)}" ${fillAttr}/>`;
          if (part.box === "rect") return `<rect width="${n(w)}" height="${n(h)}"${r ? ` rx="${n(r)}"` : ""} ${fillAttr}/>`;
          return `<path d="${esc(part.d)}" fill-rule="${part.rule}" ${fillAttr}/>`;
        })
        .join("");

    for (const e of effects) {
      if (e.type !== "DROP_SHADOW") continue;
      const id = `f${ctx.uid()}`;
      ctx.defs.push(shadowFilter(e, id, 0.5 + Math.min(1, ((e.radius ?? 0) + Math.abs(e.offset?.y ?? 0)) / Math.max(1, h))));
      inner += `<g filter="url(#${id})">${draw('fill="#000"')}</g>`;
    }
    for (const attr of fAttrs) inner += draw(attr);
    if (node.cornerSmoothing > 0) ctx.report.gap(`cornerSmoothing ${node.cornerSmoothing}`, node);

    const strokeGeo = Array.isArray(node.strokeGeometry) ? node.strokeGeometry : [];
    const strokePaints = strokePaintsOf(node).filter((p) => p && p.visible !== false);
    if (strokePaints.length && strokeGeo.length) {
      const align = String(node.strokeAlign ?? "CENTER").toUpperCase();
      let clipAttr = "";
      if (align === "INSIDE" || align === "OUTSIDE") {
        const clipId = `c${ctx.uid()}`;
        const fillGeo = geomOf(node);
        const insideD = fillGeo
          ? fillGeo.map((g) => `<path d="${esc(g.d)}" clip-rule="${g.rule}"/>`).join("")
          : `<path d="M0 0 H${n(w)} V${n(h)} H0 Z"/>`;
        const clipBody =
          align === "INSIDE"
            ? insideD
            : `<path d="M-10000 -10000 H10000 V10000 H-10000 Z${fillGeo ? " " + fillGeo.map((g) => g.d).join(" ") : ` M0 0 H${n(w)} V${n(h)} H0 Z`}" clip-rule="evenodd"/>`;
        ctx.defs.push(`<clipPath id="${clipId}" clipPathUnits="userSpaceOnUse">${clipBody}</clipPath>`);
        clipAttr = ` clip-path="url(#${clipId})"`;
      }
      const body = strokeGeo
        .map((g) => {
          const d = g?.path ?? g?.data;
          return d ? `<path d="${esc(d)}" FILL fill-rule="nonzero"/>` : "";
        })
        .join("");
      for (const p of strokePaints) {
        const attr = paintAttr(p, node, ctx, ctm, w, h);
        if (attr) inner += `<g${clipAttr}>${body.replaceAll("FILL", attr)}</g>`;
      }
    } else if (strokePaints.length) {
      const align = String(node.strokeAlign ?? "CENTER").toUpperCase();
      if (align !== "CENTER") ctx.report.approx("strokeAlign via centered stroke", node);
      const sw = node.strokeWeight ?? 1;
      for (const p of strokePaints) {
        const attr = paintAttr(p, node, ctx, ctm, w, h, "stroke");
        if (attr) inner += draw(`fill="none" ${attr} stroke-width="${n(sw)}"`);
      }
    }


    for (const e of effects) {
      if (e.type !== "INNER_SHADOW") continue;
      const id = `is${ctx.uid()}`;
      ctx.defs.push(innerShadowFilter(e, id, 0.3));
      inner += `<g filter="url(#${id})">${draw('fill="#000"')}</g>`;
    }
  }

  if (isText) {
    ctx.report.approx("text:no-shaping", node);
    const s = node;
    const fs = (s.fontSize?.value ?? s.fontSize ?? 14);
    const fill = visiblePaint(fillPaintsOf(node));
    const color = fill?.color ? hex(fill.color) : "#000";
    inner += `<text x="0" y="${n(fs * 0.8)}" font-family="${esc(s.fontName?.family ?? "sans-serif")}" font-size="${n(fs)}" fill="${color}">${esc(node.textData?.characters ?? node.characters ?? "")}</text>`;
  }



  const regions = [];
  let pending = [];
  for (let i = 0; i < kids.length; i++) {
    const k = kids[i];
    if (k && (k.mask || k.isMask)) { pending.push(k); continue; }
    if (pending.length) { regions.push({ masks: pending, kids: [] }); pending = []; }
    if (regions.length) regions[regions.length - 1].kids.push(k);
    else regions.push({ masks: [], kids: [k] });
  }
  let content = inner;
  for (const r of regions) {
    const innerKids = r.kids.map((k) => renderNode(k, ctx, ctm)).join("");
    if (!r.masks.length) { content += innerKids; continue; }
    const mid = `m${ctx.uid()}`;
    let md = "";
    for (const m of r.masks) md += renderNode({ ...m, mask: false, isMask: false, effects: [] }, ctx, ctm);
    ctx.defs.push(`<mask id="${mid}" maskUnits="userSpaceOnUse">${md.replace(/fill="[^"]*"/g, 'fill="#fff"')}</mask>`);
    content += `<g mask="url(#${mid})">${innerKids}</g>`;
  }

  if (CLIP_BY_DEFAULT.has(node.type) && node.clipsContent !== false && !node.frameMaskDisabled && kids.length) {
    const { w, h, r } = rectOf(node);
    const cid = `c${ctx.uid()}`;
    ctx.defs.push(`<clipPath id="${cid}" clipPathUnits="userSpaceOnUse"><rect width="${n(w)}" height="${n(h)}"${r ? ` rx="${n(r)}"` : ""}/></clipPath>`);
    content = `<g clip-path="url(#${cid})">${content}</g>`;
  }

  const blurs = effects.filter((e) => e.type === "LAYER_BLUR");
  if (blurs.length) {
    const id = `b${ctx.uid()}`;
    ctx.defs.push(blurFilter(blurs, id, 0.5));
    attrs.push(`filter="url(#${id})"`);
  }

  return `<g${attrs.length ? ` ${attrs.join(" ")}` : ""}>${content}</g>`;
};

const cloneDocTree = (node) => {
  if (!node || typeof node !== "object") return node;
  if (Array.isArray(node)) return node.map(cloneDocTree);
  const copy = { ...node };
  if (Array.isArray(node.children)) copy.children = node.children.map(cloneDocTree);
  if (node.document && typeof node.document === "object") copy.document = cloneDocTree(node.document);
  return copy;
};

const normalizeDoc = (doc) => {
  const cloned = cloneDocTree(doc);
  const walk = (node, parentAbs) => {
    if (!node || typeof node !== "object") return;
    const size = node.size ?? { x: node.absoluteBoundingBox?.width ?? 0, y: node.absoluteBoundingBox?.height ?? 0 };
    const abs = node.absoluteBoundingBox ?? null;
    if (node.transform == null && (abs || typeof node.x === "number")) {
      const x = abs ? abs.x - parentAbs.x : node.x;
      const y = abs ? abs.y - parentAbs.y : node.y;
      node.transform = { m00: 1, m01: 0, m02: x, m10: 0, m11: 1, m12: y };
    }
    const t = M.of(node.transform) ?? M.id;
    const here = abs ?? { x: parentAbs.x + (Number.isFinite(t.e) ? t.e : 0), y: parentAbs.y + (Number.isFinite(t.f) ? t.f : 0), width: size.x, height: size.y };
    if (!node.size) node.size = { x: size.x, y: size.y };
    for (const c of node.children ?? []) walk(c, { x: here.x, y: here.y });
  };
  for (const page of (cloned.document ?? cloned).children ?? []) {
    for (const c of page.children ?? []) walk(c, { x: 0, y: 0 });
  }
  return cloned;
};

const renderCanon = (doc) => {
  const root = normalizeDoc(doc).document ?? doc;
  const pages = [];
  const outer = {};
  for (const page of root.children ?? []) {
    if (page.type !== "CANVAS" && page.type !== "PAGE") continue;
    const nodes = [];
    for (const top of page.children ?? []) {
      const ctx = { defs: [], files: doc.files ?? {}, uid: (() => { let i = 0; return () => ++i; })(), report: outer.report ?? (outer.report = report()) };
      const body = renderNode(top, ctx, null);
      if (!body) continue;
      const s = top.size ?? {};
      const w = s.x ?? top.absoluteBoundingBox?.width ?? 0;
      const h = s.y ?? top.absoluteBoundingBox?.height ?? 0;
      if (!(w > 0 && h > 0)) continue;
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${n(w)}" height="${n(h)}" viewBox="0 0 ${n(w)} ${n(h)}"><defs>${ctx.defs.join("")}</defs>${body}</svg>`;
      nodes.push({ id: top.id, name: top.name ?? top.id ?? "node", type: top.type, w, h, svg });
    }
    if (nodes.length) pages.push({ name: page.name ?? "page", nodes });
  }
  return { pages, report: (outer.report ?? report()).rows() };
};

export { renderCanon, normalizeDoc };
