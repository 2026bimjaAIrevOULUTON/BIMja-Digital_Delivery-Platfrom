// BIMja's plugin in OpenAI's own program: Codex (npm @openai/codex, Apache 2.0), the engine inside the ChatGPT desktop app. It needs no
// account for this: it reads the settings the installer wrote, installs the plugin by itself, starts the one server, and its tools are called
// the way a chat calls them. No model is asked. With --work, a real browser window of BIMja is opened and worked in.
//   BIMJA_CODEX=<codex or codex.exe> node tests/agent/codex.mjs [--gone] [--work]      (CODEX_HOME and LOCALAPPDATA as the installer had them)
// Without BIMJA_CODEX nothing is tested, and it says so. The installer's test runs it (tests/agent/installer.ps1).
import { spawn } from "node:child_process"; import { existsSync, readFileSync } from "node:fs"; import { createInterface } from "node:readline"; import { tmpdir } from "node:os";
const has = (x) => process.argv.includes(x), exe = process.env.BIMJA_CODEX; let bad = 0; const ok = (c, what, got) => { console.log(`${c ? "  ok " : "  BAD"} ${what}`); if (!c) { bad++; if (got !== undefined) console.log("     ", JSON.stringify(got)?.slice(0, 900)); } };
if (!exe) { console.log("agent codex: not tested, BIMJA_CODEX is not set"); process.exit(0); }
const VERSION = readFileSync(new URL("../../agent/version.txt", import.meta.url), "utf8").trim(), wait = (ms) => new Promise((r) => setTimeout(r, ms));
const p = spawn(exe, ["app-server"], { stdio: ["pipe", "pipe", "pipe"] }), open = new Map(); let n = 0, log = ""; p.stderr.on("data", (d) => { log = (log + d).slice(-4000); }); p.on("error", (e) => { console.log(`agent codex: ${e.message}`); process.exit(1); });
createInterface({ input: p.stdout }).on("line", (l) => { let m; try { m = JSON.parse(l); } catch { return; } if (!m.method && open.has(m.id)) { open.get(m.id)(m); open.delete(m.id); } });
const ask = (method, params = {}, ms = 90000) => new Promise((r) => { const id = ++n, t = setTimeout(() => r({ error: `no answer to ${method}` }), ms); open.set(id, (m) => { clearTimeout(t); r(m); }); p.stdin.write(`${JSON.stringify({ id, method, params })}\n`); });
await ask("initialize", { clientInfo: { name: "bimja-test", version: "1" }, capabilities: { experimentalApi: true } }); p.stdin.write(`${JSON.stringify({ method: "initialized" })}\n`);
const ours = async () => ((await ask("mcpServerStatus/list")).result?.data || []).filter((x) => /bimja/i.test(x.name)), list = async () => ((await ask("plugin/list", { marketplaceKinds: ["local"] })).result?.marketplaces || []).flatMap((m) => m.plugins).filter((x) => /bimja/i.test(x.id));
if (has("--gone")) { await wait(2500); const l = await list(), s = await ours(); ok(!l.length && !s.length, "nothing of BIMja is left in it", [l, s]); }
else {
  let plugins = await list(), servers = []; for (let i = 0; i < 20 && !Object.keys(servers[0]?.tools || {}).length; i++) { await wait(1000); servers = await ours(); }
  ok(plugins.length === 1 && plugins[0].id === "bimjaagent@bimja" && plugins[0].enabled, "one BIMja plugin, and it is on", plugins.map((x) => [x.id, x.enabled])); plugins = await list(); ok(plugins[0]?.localVersion === VERSION, `it took version ${VERSION} by itself`, plugins[0]?.localVersion);
  ok(servers.length === 1 && servers[0].name === "bimjaagent" && Object.keys(servers[0].tools).length === 12, "one BIMja server, started by the plugin, with twelve tools", [servers.map((x) => [x.name, Object.keys(x.tools)]), log.slice(-800)]);
  const skills = ((await ask("skills/list", { cwds: [tmpdir()] })).result?.data?.[0]?.skills || []).map((s) => s.name).filter((s) => /^bimjaagent:/.test(s)); ok(new Set(skills).size === 8 && skills.length === 8, "its eight skills, once each", skills);
  const thread = (await ask("thread/start", { cwd: tmpdir(), approvalPolicy: "never" })).result?.thread?.id, call = async (tool, a = {}) => { const m = await ask("mcpServer/tool/call", { server: "bimjaagent", threadId: thread, tool, arguments: a }), t = m.result?.content?.[0]?.text; try { return JSON.parse(t); } catch { return t ?? m; } };
  let r = await call("bimja_apps"); ok(String(r.bimja_app).startsWith("on this PC"), "a chat's call finds the BIMja app", r); r = await call("bimja_commands", { search: "wall" }); ok(JSON.stringify(r).includes('"name":"walls"'), "and its commands", r);
  if (has("--work")) {
    let t0 = Date.now(); r = await call("bimja_connect"); ok(r.ok === true && r.project, `"open BIMja": the window opens and connects (${((Date.now() - t0) / 1000).toFixed(1)} s)`, r);
    t0 = Date.now(); const commands = JSON.parse(/```json\r?\n([\s\S]*?)```/.exec(readFileSync(new URL("../../agent/plugin/skills/bimja-model-building/SKILL.md", import.meta.url), "utf8"))[1]).commands; r = await call("bimja_batch", { commands, apply: true });
    const d = await call("bimja_batch", { commands: [{ name: "describe", args: {} }] }); ok(r.ok === true && r.ran === commands.length && d.ok === true && /wall/i.test(JSON.stringify(d)), `it builds the skill's example there and reads it back (${((Date.now() - t0) / 1000).toFixed(1)} s)`, [r, d]); 
    t0 = Date.now(); r = await call("bimja_batch", { commands: [{ name: "export_ifc" }, { name: "drawing", args: { sheet: "D1", format: "pdf" } }], keep_going: true }); const ifc = r.results?.[0]?.saved?.[0]?.file; ok(ifc && existsSync(ifc) && readFileSync(ifc, "utf8").startsWith("ISO-10303-21"), `an export is saved on the PC and named: ${ifc}`, r);
    r = await call("bimja_batch", { commands: [{ name: "load", file: ifc }] }); ok(r.ok === true && r.results[0].data.elements >= 7, `and a file on the PC is opened by its path (${((Date.now() - t0) / 1000).toFixed(1)} s for both)`, r); console.log(JSON.stringify(d).slice(0, 500));
  }
}
const gone = new Promise((r) => p.on("exit", r)); p.stdin.end(); if (!(await Promise.race([gone.then(() => true), wait(8000)]))) p.kill();
console.log(bad ? `agent codex: ${bad} BAD` : "agent codex OK"); process.exit(bad ? 1 : 0);
