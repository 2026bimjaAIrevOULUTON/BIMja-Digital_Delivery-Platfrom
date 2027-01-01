// In a real browser: every command opens as a form that has a field for each of its options and holds its example; a command run
// from the form changes the model, one that makes a file downloads it, and one that takes a file reads it; every command that
// needs the 3D view runs there. No network is used.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { spawn } from "node:child_process";
import { chromium } from "playwright";
import { REGISTRY } from "../src/commands/registry.js";
import "../src/commands/examples.js";

const PORT = 5175, URL_ = `http://127.0.0.1:${PORT}`, server = spawn(process.execPath, ["node_modules/vite/bin/vite.js", "--host", "127.0.0.1", "--port", String(PORT), "--strictPort"], { stdio: "ignore" }); let browser;
try {
  for (let i = 0; i < 100; i++) { try { if ((await fetch(URL_)).ok) break; } catch { /* starting */ } await new Promise((r) => setTimeout(r, 200)); }
  browser = await chromium.launch({ headless: true, ...(process.env.BIMJA_CHROME ? { executablePath: process.env.BIMJA_CHROME } : {}), args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, acceptDownloads: true }), errors = []; page.on("pageerror", (e) => errors.push(e.message));
  await page.route(/^https?:\/\/(?!127\.0\.0\.1)/, (r) => r.abort()); await page.goto(URL_); await page.waitForFunction(() => window.bimja?.walls);
  const run = (name, args = {}) => page.evaluate(([n, a]) => window.bimja.run(n, a, { actor: "human" }), [name, args]);
  const open = async (name) => { await page.evaluate(() => document.querySelector("#palette").open && document.querySelector("#palette").close()); await page.evaluate(() => document.querySelector("#paletteBtn").click()); await page.fill("#paletteSearch", name); await page.evaluate((n) => document.querySelector(`.pal-item[data-name="${n}"]`).click(), name); await page.waitForFunction((n) => document.querySelector("#palName").textContent === n && document.querySelector("#palForm").childElementCount > 0, name); };
  const field = (k) => page.locator(`#palForm [data-arg][name="${k}"]`), ok = (r, what) => assert.ok(r.ok, `${what}: ${JSON.stringify(r.refusals)}`);

  // every command, one after the other
  await open("walls"); const wrong = [];
  for (const r of REGISTRY) { await open(r.name); const got = await page.evaluate(() => ({ fields: [...document.querySelectorAll("#palForm [data-arg]")].map((x) => x.name), json: document.querySelector("#palArgs").value })); if (got.fields.length !== Object.keys(r.args).length) wrong.push(`${r.name}: ${got.fields.length} fields for ${Object.keys(r.args).length} options`); if (JSON.stringify(JSON.parse(got.json)) !== JSON.stringify(r.example || {})) wrong.push(`${r.name}: the form does not hold its example`); }
  assert.deepEqual(wrong, []);

  // a person fills in a form
  await open("walls"); await field("points").fill("[[0,0],[8000,0],[8000,6000],[0,6000]]"); await field("closed").selectOption("yes"); await page.click("#palDry"); await page.waitForFunction(() => /would add 4/.test(document.querySelector("#palOut").textContent));
  assert.equal((await run("describe")).data.authored.counts.wall || 0, 0, "a dry run changes nothing"); await page.click("#palRun"); await page.waitForFunction(() => !document.querySelector("#palette").open); assert.equal((await run("describe")).data.authored.counts.wall, 4);
  await open("walls"); await field("points").fill("[[0,0],[80"); await page.click("#palRun"); await page.waitForFunction(() => /points: Not complete/.test(document.querySelector("#palOut").textContent)); await page.click('#paletteForm [value="cancel"]'); await page.waitForFunction(() => !document.querySelector("#palette").open);
  // what a command makes as a file is downloaded
  ok(await run("im_setup"), "im_setup"); await open("im_midp"); let wait = page.waitForEvent("download"); await page.click("#palRun"); assert.match((await wait).suggestedFilename(), /\.xlsx$/);
  // a command that opens a file takes it in the form, and the address in its example is left out
  const ifc = (await run("export_ifc")).data; await open("load"); await page.locator("#palFile").setInputFiles({ name: "house.ifc", mimeType: "text/plain", buffer: Buffer.from(ifc) }); await page.click("#palRun"); await page.waitForFunction(() => window.bimja.elements().length > 0, null, { timeout: 60000 });
  await page.evaluate(() => document.querySelector("#palette").close());

  // the button that did nothing, and a list opened for one subject
  await page.evaluate(() => document.querySelector("#handoverMark").click()); await page.waitForFunction(() => /Handed over on \d{4}/.test(document.querySelector("#toast")?.textContent)); assert.match((await run("save")).data.extra.handover.at, /^\d{4}-\d\d-\d\d$/);
  await page.evaluate(() => document.querySelector('[data-find="im_"]').click()); assert.ok((await page.locator('.pal-item[data-name^="im_"]').count()) >= 25); await page.evaluate(() => document.querySelector("#palette").close());

  // every command that needs the view answers there: done, or a reason of its own, never "needs the browser" or an error of the program
  const views = REGISTRY.filter((r) => r.needs === "viewer"), given = { load: { bytes: null }, federate: { bytes: null }, isolate: { ids: [] }, select: { id: "W1" }, render: { width: 320, height: 180 }, walkthrough: { on: false }, render_preview: { on: false }, feed: { mode: "off" }, offline: { action: "status" } }, said = {};
  for (const r of views) { if (["load", "federate"].includes(r.name)) continue; const x = await Promise.race([run(r.name, given[r.name] || r.example || {}), new Promise((d) => setTimeout(() => d({ ok: false, refusals: [{ code: "timeout", message: "no answer in 40 s" }] }), 40000))]); said[r.name] = x.ok ? "ok" : `${x.refusals[0].code}: ${x.refusals[0].message}`; }
  const broken = Object.entries(said).filter(([, s]) => /needs the browser|unknown_command|not_implemented|timeout|is not a function|undefined|Cannot read/.test(s)); console.log(Object.entries(said).map(([n, s]) => `  ${n}: ${s.slice(0, 140)}`).join("\n")); assert.deepEqual(broken, []);
  const list = (await run("commands")).data; assert.equal(list.length, REGISTRY.length); assert.ok(list.find((c) => c.name === "wall").example, "the list carries the examples");
  assert.deepEqual(errors, []); console.log(`ok exposure browser: ${REGISTRY.length} forms, files in and out, ${views.length} view commands answered`);
} finally { await browser?.close(); server.kill(); }
