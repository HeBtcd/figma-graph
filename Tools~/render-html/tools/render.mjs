import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { renderCanon } from "../src/render.js";

const here = dirname(fileURLToPath(import.meta.url));
const argv = process.argv.slice(2);
const flag = (name, fallback) => {
  const i = argv.indexOf(name);
  return i >= 0 ? argv[i + 1] : fallback;
};
const input = argv[0] && !argv[0].startsWith("--") ? argv[0] : null;

if (!input || argv.includes("--help")) {
  console.log("usage: node tools/render.mjs <design.json> [--out dir] [--format md|svg|png|all] [--stdout] [--scale n]");
  console.log("");
  console.log("  --format all  (default) writes .md + .svg + .png");
  console.log("  --stdout      print the markdown instead of writing files");
  console.log("  --scale       2 for a retina png (default 1)");
  console.log("  png needs a local Chromium-class browser; set CHROME_PATH to point at one.");
  process.exit(input ? 0 : 2);
}

const src = resolve(input);
const stem = basename(src).replace(/\.(canon\.)?json$/i, "");
const outDir = resolve(flag("--out", dirname(src)));
const format = flag("--format", "all");
const scale = Number(flag("--scale", "1")) || 1;
const toStdout = argv.includes("--stdout");
const want = (f) => format === "all" || format === f;

if (src.toLowerCase().endsWith(".fig")) {
  throw new Error(`${src}: bare .fig input is not supported; convert to canonical design.json with figma-adapter first`);
}
const doc = JSON.parse(readFileSync(src, "utf8"));
const result = renderCanon(doc);
const safe = (name) => name.replace(/[^\w.-]+/g, "_");
const img = (node) => `<img src="data:image/svg+xml;base64,${Buffer.from(node.svg, "utf8").toString("base64")}" width="${node.w}" height="${node.h}" alt="${node.name}">`;

const md = `# ${stem}\n\n${result.pages
  .map((p) => p.nodes.map((node) => `## ${node.name}\n\n${img(node)}`).join("\n\n"))
  .join("\n\n")}\n`;

if (toStdout) process.stdout.write(md);

if (!toStdout) {
  mkdirSync(outDir, { recursive: true });
  if (want("md")) writeFileSync(join(outDir, `${stem}.md`), md);
  if (want("svg")) {
    for (const page of result.pages) {
      for (const node of page.nodes) writeFileSync(join(outDir, `${safe(node.name)}.svg`), node.svg);
    }
  }
}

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

if (want("png") && !toStdout) {
  const browser = findBrowser();
  if (!browser) {
    if (format === "png") {
      console.error("png: no Chromium-class browser found (set CHROME_PATH)");
      process.exit(1);
    }
    console.error("png: no Chromium-class browser found (set CHROME_PATH) — .md and .svg still written");
  } else {
    for (const page of result.pages) {
      for (const node of page.nodes) {
        const stage = join(outDir, `.${safe(node.name)}.stage.html`);
        writeFileSync(stage, `<!doctype html><meta charset="utf-8"><style>html,body{margin:0;padding:0}svg{display:block}</style>${node.svg}`);
        execFileSync(browser, [
          "--headless=new",
          "--disable-gpu",
          "--hide-scrollbars",
          "--default-background-color=00000000",
          `--force-device-scale-factor=${scale}`,
          `--window-size=${Math.max(1, Math.round(node.w))},${Math.max(1, Math.round(node.h))}`,
          `--screenshot=${join(outDir, `${safe(node.name)}.png`)}`,
          `file:///${stage.replace(/\\/g, "/").replace(/^\//, "")}`,
        ], { stdio: "ignore" });
        rmSync(stage, { force: true });
      }
    }
  }
}

const total = result.pages.reduce((k, p) => k + p.nodes.length, 0);
console.log(`${total} node(s) · ${result.pages.length} page(s) · ${format} → ${toStdout ? "stdout" : outDir}`);
for (const row of result.report.approx) console.error(`  approx ${row.key} ×${row.count}  ${row.nodes.join(", ")}`);
for (const row of result.report.gaps) console.error(`  gap    ${row.key} ×${row.count}  ${row.nodes.join(", ")}`);
