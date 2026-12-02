import { createRequire } from "node:module";
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));

const loadOpenfig = () => {
  const bases = [import.meta.url, join(here, "..", "package.json"), process.env.OPENFIG_DIR && join(process.env.OPENFIG_DIR, "package.json")].filter(Boolean);
  for (const base of bases) {
    try {
      return createRequire(base)("openfig-core");
    } catch {

    }
  }
  console.error("openfig-core not found. Install it where node can see it, or set OPENFIG_DIR to the directory that has it.");
  process.exit(2);
};

const { parseFig } = loadOpenfig();
const figPath = resolve(process.argv[2] ?? join(here, "..", "fixtures", "example.fig"));
const outPath = process.argv[3];

const doc = parseFig(new Uint8Array(readFileSync(figPath)));
const nodes = doc.nodes ?? [];

const keysOf = (obj) => Object.keys(obj).filter((k) => obj[k] !== undefined && obj[k] !== null);

const rows = new Map();
const types = new Map();
for (const n of nodes) {
  types.set(n.type, (types.get(n.type) ?? 0) + 1);
  for (const k of keysOf(n)) {
    if (["guid", "parentIndex", "phase", "styles"].includes(k)) continue;
    const row = rows.get(k) ?? { field: k, count: 0, types: new Set(), sample: null };
    row.count++;
    row.types.add(n.type);
    if (row.sample === null) row.sample = n[k];
    rows.set(k, row);
  }
  for (const k of ["fillPaints", "strokePaints", "effects", "textData", "symbolData", "vectorData"]) {
    const v = n[k];
    if (!Array.isArray(v) ? !v : !v.length) continue;
    const sub = Array.isArray(v) ? v[0] : v;
    for (const sk of keysOf(sub)) {
      const f = `${k}[].${sk}`;
      const row = rows.get(f) ?? { field: f, count: 0, types: new Set(), sample: null };
      row.count++;
      row.types.add(n.type);
      if (row.sample === null) row.sample = sub[sk];
      rows.set(f, row);
    }
  }
}

const fmt = (v) => {
  const s = JSON.stringify(v);
  return s && s.length > 60 ? s.slice(0, 57) + "..." : s;
};

const lines = [];
lines.push(`# ${figPath} — node types`);
lines.push("");
for (const [t, c] of [...types].sort((a, b) => b[1] - a[1])) lines.push(`- ${t}: ${c}`);
lines.push("");
lines.push(`# fields present (${rows.size})`);
lines.push("");
lines.push("| field | nodes | types | sample |");
lines.push("|---|---|---|---|");
for (const r of [...rows.values()].sort((a, b) => b.count - a.count)) {
  lines.push(`| \`${r.field}\` | ${r.count} | ${[...r.types].join(",")} | \`${fmt(r.sample).replace(/\|/g, "\\|")}\` |`);
}

const text = lines.join("\n");
if (outPath) writeFileSync(outPath, text);
console.log(text);