import test from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const repoRoot = resolve(here, "../../..");
const compiler = join(here, "canon-to-lgpack.mjs");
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

test("CLI canon-to-lgpack rejects invalid inputs with nonzero exit", () => {
  const dir = mkdtempSync(join(tmpdir(), "lgpack-bad-"));
  try {
    const badJson = join(dir, "bad.json");
    writeFileSync(badJson, "{not-json");
    assert.throws(() => execFileSync(process.execPath, [compiler, badJson, join(dir, "out.lgpk")], { stdio: "pipe" }));
    assert.throws(() => execFileSync(process.execPath, [compiler, richPath, join(dir, "out.lgpk"), "--root", "999:999"], { stdio: "pipe" }));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
