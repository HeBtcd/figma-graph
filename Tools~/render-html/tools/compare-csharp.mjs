import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { deflateSync, inflateSync } from "node:zlib";

const here = dirname(fileURLToPath(import.meta.url));
const argv = process.argv.slice(2);
const flag = (name, fallback) => {
  const i = argv.indexOf(name);
  return i >= 0 ? argv[i + 1] : fallback;
};
const input = argv[0] && !argv[0].startsWith("--") ? argv[0] : null;
if (!input) {
  console.log("usage: node tools/compare-csharp.mjs <design.json> [--out dir] [--dll FigmaGraphSvg.dll] [--panel 1200]");
  console.log("  renders every page child with FigmaGraph (C#) and with src/render.js, screenshots both, writes side-by-side diff sheets");
  console.log("  --dll or FIGMAGRAPH_SVG_DLL must point at an externally built FigmaGraphSvg.dll");
  process.exit(2);
}

const source = resolve(input);
const outDir = resolve(flag("--out", join(dirname(source), "cmp")));
const work = join(outDir, "work");
const dllArg = flag("--dll", process.env.FIGMAGRAPH_SVG_DLL);
if (!dllArg) {
  console.error("pass --dll or set FIGMAGRAPH_SVG_DLL to an externally built FigmaGraphSvg.dll");
  process.exit(2);
}
const dll = resolve(dllArg);
const panel = Number(flag("--panel", "1200")) || 1200;
const { renderCanon } = await import(pathToFileURL(join(here, "..", "src", "render.js")).href);

const BG = [13, 16, 20];
const GUTTER = 10;
const ROW_GAP = 18;

const findBrowser = () => {
  const candidates = [
    process.env.CHROME_PATH,
    process.env.CHROME_BIN,
    ...["google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome", "msedge"].flatMap((bin) =>
      (process.env.PATH ?? "").split(process.platform === "win32" ? ";" : ":").map((dir) => (dir ? join(dir, process.platform === "win32" ? `${bin}.exe` : bin) : "")),
    ),
    ...(process.platform === "win32"
      ? [process.env.ProgramFiles, process.env["ProgramFiles(x86)"]]
          .filter(Boolean)
          .flatMap((root) => [
            join(root, "Google", "Chrome", "Application", "chrome.exe"),
            join(root, "Microsoft", "Edge", "Application", "msedge.exe"),
          ])
      : []),
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
  ].filter(Boolean);
  return candidates.find((p) => existsSync(p));
};
const browser = findBrowser();
if (!browser) {
  console.error("no Chromium-class browser found (set CHROME_PATH)");
  process.exit(2);
}
if (!existsSync(dll)) {
  console.error(`no FigmaGraph SVG dumper at ${dll}; pass --dll or set FIGMAGRAPH_SVG_DLL`);
  process.exit(2);
}

rmSync(work, { recursive: true, force: true });
mkdirSync(work, { recursive: true });

const decodePng = (buf) => {
  let p = 8;
  let w = 0;
  let h = 0;
  let type = 0;
  const idat = [];
  while (p < buf.length) {
    const len = buf.readUInt32BE(p);
    const kind = buf.toString("ascii", p + 4, p + 8);
    const data = buf.subarray(p + 8, p + 8 + len);
    if (kind === "IHDR") {
      w = data.readUInt32BE(0);
      h = data.readUInt32BE(4);
      type = data[9];
    } else if (kind === "IDAT") idat.push(data);
    else if (kind === "IEND") break;
    p += 12 + len;
  }
  const bpp = type === 6 ? 4 : type === 2 ? 3 : 1;
  const raw = inflateSync(Buffer.concat(idat));
  const stride = w * bpp;
  const out = Buffer.alloc(w * h * 4);
  let prev = Buffer.alloc(stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)];
    const cur = Buffer.from(raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1)));
    for (let i = 0; i < stride; i++) {
      const a = i >= bpp ? cur[i - bpp] : 0;
      const b = prev[i];
      const c = i >= bpp ? prev[i - bpp] : 0;
      if (f === 1) cur[i] = (cur[i] + a) & 255;
      else if (f === 2) cur[i] = (cur[i] + b) & 255;
      else if (f === 3) cur[i] = (cur[i] + ((a + b) >> 1)) & 255;
      else if (f === 4) {
        const pa = Math.abs(b - c);
        const pb = Math.abs(a - c);
        const pc = Math.abs(a + b - 2 * c);
        cur[i] = (cur[i] + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c)) & 255;
      }
    }
    for (let x = 0; x < w; x++) {
      const o = (y * w + x) * 4;
      out[o] = cur[x * bpp];
      out[o + 1] = cur[x * bpp + (bpp > 1 ? 1 : 0)];
      out[o + 2] = cur[x * bpp + (bpp > 2 ? 2 : 0)];
      out[o + 3] = bpp === 4 ? cur[x * bpp + 3] : 255;
    }
    prev = cur;
  }
  return { w, h, rgba: out };
};

const CRC = (() => {
  const table = new Int32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    table[n] = c;
  }
  return table;
})();
const crc32 = (buf) => {
  let c = -1;
  for (let i = 0; i < buf.length; i++) c = CRC[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  return (c ^ -1) >>> 0;
};
const chunk = (type, data) => {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([len, body, crc]);
};
const png = (w, h, rgba) => {
  const raw = Buffer.alloc((w * 4 + 1) * h);
  for (let y = 0; y < h; y++) {
    raw[y * (w * 4 + 1)] = 0;
    rgba.copy(raw, y * (w * 4 + 1) + 1, y * w * 4, (y + 1) * w * 4);
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(w, 0);
  ihdr.writeUInt32BE(h, 4);
  ihdr[8] = 8;
  ihdr[9] = 6;
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", ihdr),
    chunk("IDAT", deflateSync(raw, { level: 9 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
};

const shoot = (svg, w, h, file) => {
  const stage = file.replace(/\.png$/, ".html");
  writeFileSync(
    stage,
    `<!doctype html><meta charset="utf-8"><style>html,body{margin:0;padding:0;background:rgb(${BG.join(",")})}svg{display:block}</style>${svg}`,
  );
  execFileSync(
    browser,
    [
      "--headless=new",
      "--disable-gpu",
      "--hide-scrollbars",
      "--run-all-compositor-stages-before-draw",
      "--virtual-time-budget=2000",
      "--force-device-scale-factor=1",
      `--window-size=${Math.max(1, Math.round(w))},${Math.max(1, Math.round(h))}`,
      `--screenshot=${file}`,
      `file:///${stage.replace(/\\/g, "/").replace(/^\//, "")}`,
    ],
    { stdio: "ignore" },
  );
  rmSync(stage, { force: true });
  return decodePng(readFileSync(file));
};

const csharpSvg = (node, w, h, file) => {
  const src = file.replace(/\.svg$/, ".json");
  writeFileSync(src, JSON.stringify({ document: { children: [{ type: "CANVAS", name: "single", children: [node] }] } }));
  execFileSync(process.env.DOTNET ?? "dotnet", [dll, src, file], { stdio: "pipe" });
  const t = node.transform ?? { m00: 1, m01: 0, m02: 0, m10: 0, m11: 1, m12: 0 };
  const root = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">`;
  const shift = `<g transform="translate(${-t.m02} ${-t.m12})">`;
  return readFileSync(file, "utf8").replace(/<svg[^>]*>([\s\S]*)<\/svg>/, `${root}${shift}$1</g></svg>`);
};

const stats = (a, b) => {
  let differing = 0;
  let over8 = 0;
  let maxD = 0;
  const diff = Buffer.alloc(a.w * a.h * 4);
  for (let i = 0; i < a.w * a.h; i++) {
    let d = 0;
    for (let k = 0; k < 3; k++) d = Math.max(d, Math.abs(a.rgba[i * 4 + k] - b.rgba[i * 4 + k]));
    const o = i * 4;
    if (d > 0) {
      differing++;
      if (d > 8) over8++;
      maxD = Math.max(maxD, d);
      diff[o] = d > 8 ? 255 : 70;
      diff[o + 1] = d > 8 ? 60 : 120;
      diff[o + 2] = d > 8 ? 60 : 220;
    } else {
      diff[o] = Math.round(b.rgba[o] * 0.3);
      diff[o + 1] = Math.round(b.rgba[o + 1] * 0.3);
      diff[o + 2] = Math.round(b.rgba[o + 2] * 0.3);
    }
    diff[o + 3] = 255;
  }
  return { differing, over8, maxD, diff };
};

const sheet = (rows, file) => {
  const width = Math.max(...rows.map((r) => 3 * r.pw + 4 * GUTTER));
  const height = rows.reduce((k, r) => k + r.ph + ROW_GAP, ROW_GAP);
  const canvas = Buffer.alloc(width * height * 4);
  for (let i = 0; i < width * height; i++) {
    canvas[i * 4] = BG[0];
    canvas[i * 4 + 1] = BG[1];
    canvas[i * 4 + 2] = BG[2];
    canvas[i * 4 + 3] = 255;
  }
  let y = ROW_GAP;
  for (const row of rows) {
    row.panels.forEach((img, i) => {
      const dx = GUTTER + i * (row.pw + GUTTER);
      for (let py = 0; py < row.ph; py++) {
        for (let px = 0; px < row.pw; px++) {
          const sx = Math.min(img.w - 1, Math.floor((px / row.pw) * img.w));
          const sy = Math.min(img.h - 1, Math.floor((py / row.ph) * img.h));
          const so = (sy * img.w + sx) * 4;
          const o = ((y + py) * width + dx + px) * 4;
          canvas[o] = img.rgba[so];
          canvas[o + 1] = img.rgba[so + 1];
          canvas[o + 2] = img.rgba[so + 2];
          canvas[o + 3] = 255;
        }
      }
    });
    y += row.ph + ROW_GAP;
  }
  writeFileSync(file, png(width, height, canvas));
};

const doc = JSON.parse(readFileSync(source, "utf8"));
const root = doc.document ?? doc;
const pages = (root.children ?? []).filter((p) => p.type === "CANVAS" || p.type === "PAGE");
const js = renderCanon(structuredClone(doc));

const totals = [];
for (let pi = 0; pi < pages.length; pi++) {
  const page = pages[pi];
  const jsPage = js.pages.find((p) => p.name === page.name);
  const rows = [];
  const slug = String(page.name).replace(/[^\w.-]+/g, "_");
  let pagePx = 0;
  let pageDiff = 0;
  let pageOver8 = 0;
  console.log(`\nPAGE ${pi} ${page.name}`);
  for (let ni = 0; ni < (page.children ?? []).length; ni++) {
    const node = page.children[ni];
    if (!node || node.visible === false) continue;
    const jsNode = jsPage?.nodes.find((x) => x.id === node.id);
    if (!jsNode) {
      console.log(`  skip ${node.type} ${node.name} 路 js render skipped`);
      continue;
    }
    const w = Math.round(jsNode.w);
    const h = Math.round(jsNode.h);
    if (!(w > 0 && h > 0)) continue;
    const stem = join(work, `p${pi}-${ni}`);
    const mine = shoot(jsNode.svg, w, h, `${stem}-js.png`);
    const other = shoot(csharpSvg(node, jsNode.w, jsNode.h, `${stem}-cs.svg`), w, h, `${stem}-cs.png`);
    if (other.w !== mine.w || other.h !== mine.h) {
      console.log(`  size mismatch ${node.name}: cs ${other.w}x${other.h} js ${mine.w}x${mine.h}`);
      continue;
    }
    const s = stats(other, mine);
    writeFileSync(`${stem}-diff.png`, png(other.w, other.h, s.diff));
    const px = other.w * other.h;
    pagePx += px;
    pageDiff += s.differing;
    pageOver8 += s.over8;
    const k = Math.min(1, panel / Math.max(other.w, 1));
    rows.push({ panels: [other, mine, { w: other.w, h: other.h, rgba: s.diff }], pw: Math.max(1, Math.round(other.w * k)), ph: Math.max(1, Math.round(other.h * k)) });
    console.log(
      `  ${String(ni).padStart(2)} ${String(node.type).padEnd(9)} ${JSON.stringify(node.name).padEnd(26)} ${w}x${h} 路 diff ${s.differing} px (${((s.differing / px) * 100).toFixed(2)}%) 路 >8 ${s.over8} 路 max ${s.maxD}`,
    );
  }
  if (!rows.length) continue;
  const file = join(outDir, `p${pi}-${slug}.png`);
  sheet(rows, file);
  totals.push({ page: page.name, px: pagePx, diff: pageDiff, over8: pageOver8, file });
  console.log(`  page total ${pageDiff}/${pagePx} px = ${((pageDiff / pagePx) * 100).toFixed(3)}% 路 >8 ${pageOver8} 路 sheet ${file}`);
}

const px = totals.reduce((k, t) => k + t.px, 0);
const diff = totals.reduce((k, t) => k + t.diff, 0);
console.log(`\nTOTAL ${diff}/${px} px = ${((diff / px) * 100).toFixed(3)}%`);
for (const row of js.report.approx) console.error(`  approx ${row.key} 脳${row.count}  ${row.nodes.join(", ")}`);
for (const row of js.report.gaps) console.error(`  gap    ${row.key} 脳${row.count}  ${row.nodes.join(", ")}`);
console.log(`sheets + per-node shots: ${outDir}`);
