// In a real browser: the survey control list is chosen in the Site panel and every point is shown; the 4D panel gives
// the IFC with its programme; the mirror button is there. No network is used.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { spawn } from "node:child_process";
import { chromium } from "playwright";

const server = spawn(process.execPath, ["node_modules/vite/bin/vite.js", "--host", "127.0.0.1", "--port", "5174", "--strictPort"], { stdio: "ignore" }); let browser;
try {
  for (let i = 0; i < 100; i++) { try { if ((await fetch("http://127.0.0.1:5174")).ok) break; } catch { /* starting */ } await new Promise((r) => setTimeout(r, 200)); }
  browser = await chromium.launch({ headless: true, ...(process.env.BIMJA_CHROME ? { executablePath: process.env.BIMJA_CHROME } : {}), args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } }), errors = []; page.on("pageerror", (e) => errors.push(e.message));
  await page.goto("http://127.0.0.1:5174"); await page.waitForFunction(() => window.bimja);
  const run = (name, args = {}) => page.evaluate(([n, a]) => window.bimja.run(n, a, { actor: "human" }), [name, args]);
  const steps = JSON.parse(readFileSync("examples/capabilities/18-control-mirror-4d-ifc.json", "utf8")).commands; const house = JSON.parse(readFileSync("examples/capabilities/00-house.json", "utf8")).commands;
  for (const s of [...house, ...steps.slice(0, 5)]) { const r = await run(s.name, s.args); assert.ok(r.ok, `${s.name}: ${JSON.stringify(r.refusals)}`); }
  await page.locator("#controlFile").setInputFiles({ name: "control.csv", mimeType: "text/csv", buffer: Buffer.from(steps[5].args.csv) });
  await page.waitForFunction(() => /CP3/.test(document.querySelector("#controlInfo").textContent)); const text = await page.locator("#controlInfo").textContent(); assert.match(text, /Fail/); assert.match(text, /CP4/); assert.equal(await page.locator("#controlInfo tr").count(), 5, "a heading and four points");
  assert.equal(await page.locator("#toolMirror svg").count(), 1, "the mirror button has its picture");
  assert.ok((await run("auto_sequence", { start: "2026-01-05" })).ok); const wait = page.waitForEvent("download"); await page.evaluate(() => document.querySelector("#ifc4d").click());
  const file = await wait; assert.match(file.suggestedFilename(), /-4D\.ifc$/); assert.match(readFileSync(await file.path(), "utf8"), /IFCWORKSCHEDULE/); assert.deepEqual(errors, []);
  console.log("ok control browser: control points checked from a file, mirror button, IFC with its programme downloaded");
} finally { await browser?.close(); server.kill(); }
