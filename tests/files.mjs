// Files that go in and out with a chat's commands: named by the chat, read and saved on the PC or handed to the browser, never
// carried through the chat as text. And the page's own tools for a browser that a chat works (WebMCP).
import assert from "node:assert/strict"; import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs"; import { tmpdir } from "node:os"; import { join } from "node:path";
import { OPENS, refuseFile, splitFiles } from "../src/commands/files.js"; import { byName } from "../src/commands/registry.js"; import { TOOLS, callTool } from "../src/app/chatgpt-tools.js";
import { fileArgs, filed } from "../src/app/agent-files.js"; import { offerTools } from "../src/app/site-tools.js";
const tmp = mkdtempSync(join(tmpdir(), "bimja files ")); process.env.HOME = process.env.USERPROFILE = join(tmp, "home"); process.env.BIMJA_FILES = join(tmp, "home", "Documents", "BIMja"); mkdirSync(join(tmp, "home", "Downloads"), { recursive: true });
const { keep, readFor } = await import("../mcp/disk.mjs");
assert.ok(Object.keys(OPENS).every((n) => byName[n]), "only commands BIMja has"); assert.equal(refuseFile("load", "C:\\x\\A.IFC"), ""); assert.match(refuseFile("load", "a.dwg"), /takes \.ifc/); assert.match(refuseFile("walls", "a.ifc"), /opens no file/);

// out: what is a file leaves the answer, what a chat reads stays
const b64 = (s) => Buffer.from(s).toString("base64"), long = "some words ".repeat(300), one = (c, d) => { const r = splitFiles(c, d, "Tower: A/B"); return [r.files[0]?.name, r]; };
let [n, r] = one("export_ifc", "ISO-10303-21;"); assert.equal(n, "Tower- A-B.ifc"); assert.equal(r.files[0].text, "ISO-10303-21;"); assert.ok(!JSON.stringify(r.data).includes("ISO"));
[n, r] = one("bcf_export", { bytes: 3, base64: b64("PK\x03\x04") }); assert.equal(n, "Tower- A-B.bcfzip"); assert.equal(r.data.bytes, 3);
[n, r] = one("publish", { files: ["a", "b"], filename: "SET_S1.zip", base64: b64(long) }); assert.equal(n, "SET_S1.zip"); assert.deepEqual(r.data.files, ["a", "b"]);
[n, r] = one("drawing", { number: { container: "P-0002" }, dxf: long.repeat(3) }); assert.equal(n, "P-0002.dxf"); assert.ok(r.data.dxf.length < 100);
[n, r] = one("im_bep", { filename: "BEP.md", text: long }); assert.equal(n, "BEP.md"); assert.equal(r.data.text, long, "a text a chat can read stays in the answer too");
[n, r] = one("render", `data:image/png;base64,${b64("\x89PNG")}`); assert.equal(n, "Tower- A-B render.png");
[n, r] = one("save", { rev: 7, model: {} }); assert.equal(n, "Tower- A-B.bimja.json"); assert.equal(r.data.rev, 7);
for (const [c, d] of [["describe", { name: "x", note: "short" }], ["commands", [{ help: long }]], ["query", null], ["schedule", [{ id: "W1" }]]]) { const x = splitFiles(c, d); assert.equal(x.files.length, 0, c); assert.deepEqual(x.data, d); }

// on the PC: nothing overwritten, nothing outside the folder, no network address, no other kind of file
let s = keep([{ name: "a.ifc", text: "1" }]); assert.equal(s[0].file, join(process.env.BIMJA_FILES, "a.ifc")); s = keep([{ name: "a.ifc", text: "2" }, { name: "../../b:c.bimja.json", text: "3" }, { name: "p.pdf", base64: b64("4") }]); keep([{ name: "b-c.bimja.json", text: "5" }]);
assert.deepEqual(readdirSync(process.env.BIMJA_FILES).sort(), ["a (2).ifc", "a.ifc", ...readdirSync(process.env.BIMJA_FILES).filter((f) => /bimja\.json$/.test(f)), "p.pdf"].sort()); assert.equal(readFileSync(join(process.env.BIMJA_FILES, "a.ifc"), "utf8"), "1"); assert.ok(!existsSync(join(tmp, "b-c.bimja.json")));
writeFileSync(join(tmp, "home", "Downloads", "plan.dxf"), "dxf"); assert.deepEqual(readFor("site_plan_import", "plan.dxf"), { name: "plan.dxf", base64: b64("dxf") }); assert.equal(readFor("load", `"${join(process.env.BIMJA_FILES, "a.ifc")}"`).name, "a.ifc");
for (const [f, why] of [["\\\\server\\share\\a.ifc", /on this PC/], ["//server/a.ifc", /on this PC/], ["https://x.y/a.ifc", /on this PC/], ["none.ifc", /was not found/], ["../a.ifc", /was not found/], [join(tmp, "home"), /takes/], ["", /takes/]]) assert.throws(() => readFor("load", f), why, f);

// in the page: the command's own arguments
const f = (name, text) => ({ name, base64: b64(text) }), bus = { scanStage: new Map() };
let a = await fileArgs("load", f("a.ifc", "ISO"), { bus }); assert.equal(Buffer.from(a.bytes).toString(), "ISO"); assert.equal(a.name, "a.ifc");
assert.deepEqual(await fileArgs("survey_import", f("p.xyz", "1 2 3")), { format: "csv", name: "p.xyz", data: "1 2 3" }); assert.deepEqual(await fileArgs("survey_import", f("p.las", "LASF")), { format: "las", name: "p.las", base64: b64("LASF") });
assert.deepEqual(await fileArgs("load_project", f("p.bimja.json", '\uFEFF{"model":1}')), { project: { model: 1 } }); await assert.rejects(fileArgs("load_project", f("p.json", "{")), /not valid JSON/); assert.deepEqual(await fileArgs("schedule_import", f("p.xml", "<a/>")), { xml: "<a/>" });
a = await fileArgs("scan_import", f("c.xyz", "0 0 0"), { bus }); assert.equal(Buffer.from(bus.scanStage.get(a.stage)).toString(), "0 0 0"); await assert.rejects(fileArgs("walls", f("a.ifc", "")), /opens no file/);
filed("sheet_import", f("a.pdf", "PDF"), { ok: true, data: { sheets: [{ sheet: "S1", page: 2 }] } }, { bus }); assert.equal(bus.pdfBytes.get("S1").page, 2);

// over the online link and as the page's own tools: files go to the person, the answer names them, a picture is shown
const kept = [], keepIt = (x) => { kept.push(...x); return x.map((y) => ({ download: y.name })); }, run = async (name) => ({ ok: true, data: name === "describe" ? { authored: { name: "House" } } : name === "render" ? `data:image/png;base64,${b64("png")}` : "ISO-10303-21;" });
r = await callTool("bimja_batch", { commands: [{ name: "export_ifc" }, { name: "render" }] }, { run, keep: keepIt }); assert.deepEqual(kept.map((x) => x.name), ["House.ifc", "House render.png"]); assert.equal(r.content[1].type, "image"); assert.deepEqual(JSON.parse(r.content[0].text).results[0].saved, [{ download: "House.ifc" }]);
r = await callTool("bimja_batch", { commands: [{ name: "export_ifc" }] }, { run }); assert.match(r.content[0].text, /ISO-10303/, "without a place for files the answer stays as it was");
let slow = 0; r = await callTool("bimja_batch", { commands: [{ name: "anchor" }] }, { waitMs: 1, run: async () => (++slow < 3 ? { ok: false, refusals: [{ code: "unavailable", message: "loading the projection library, try again in a moment" }] } : { ok: true, data: 1 }) }); assert.equal(r.isError, false, "a part that is loading is waited for");
const tools = []; let used = 0; assert.equal(await offerTools({ context: { registerTool: async (t) => tools.push(t) }, run, onUse: () => used++ }), 3); assert.deepEqual(tools.map((t) => t.name), TOOLS.map((t) => t.name)); assert.ok(tools.every((t) => t.inputSchema && typeof t.annotations.readOnlyHint === "boolean"));
r = await tools.find((t) => t.name === "bimja_connect").execute({}); assert.equal(r.project.authored.name, "House"); assert.equal(used, 1); assert.equal(await offerTools({ context: {}, run }), 0, "a browser without WebMCP is left alone");
rmSync(tmp, { recursive: true, force: true }); console.log("ok files: a chat names files and gets names back; nothing is overwritten, no network address is opened, and the page offers its tools to a browser that a chat works");
