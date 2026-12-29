// Other MCP servers on this PC that the person added in the MCP Control Centre: started when the chat asks for the list of
// tools, their tools shown as <server>__<tool>.
import { spawn } from "node:child_process";
import readline from "node:readline";
import { settings } from "./link.mjs";

const log = (m) => process.stderr.write(`[bimjaagent] ${m}\n`);
const running = new Map();

function start(c) {
  const s = { name: c.name, sign: JSON.stringify(c), waiting: new Map(), n: 0, tools: null };
  s.child = spawn(c.command, c.args || [], { cwd: c.cwd || undefined, stdio: ["pipe", "pipe", "inherit"], windowsHide: true });
  const gone = (why) => { s.dead = why; for (const f of s.waiting.values()) f({ error: { message: why } }); s.waiting.clear(); if (running.get(c.name) === s) running.delete(c.name); };
  s.child.on("error", (e) => gone(`${c.name} could not be started: ${e.message}`)); s.child.on("exit", (code) => gone(`${c.name} stopped (${code}).`)); s.child.stdin.on("error", () => {});
  readline.createInterface({ input: s.child.stdout }).on("line", (l) => { let m; try { m = JSON.parse(l); } catch { return; } const f = s.waiting.get(m.id); if (f) { s.waiting.delete(m.id); f(m); } });
  s.ask = (method, params, ms) => new Promise((ok, no) => {
    if (s.dead) return no(new Error(s.dead)); const id = ++s.n, t = setTimeout(() => { s.waiting.delete(id); no(new Error(`${c.name} did not answer in ${ms / 1000} seconds.`)); }, ms);
    s.waiting.set(id, (m) => { clearTimeout(t); m.error ? no(new Error(m.error.message)) : ok(m.result); }); s.child.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n");
  });
  s.ready = s.ask("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "bimjaagent", version: "1" } }, 15000)
    .then(() => { s.child.stdin.write(JSON.stringify({ jsonrpc: "2.0", method: "notifications/initialized" }) + "\n"); return s.ask("tools/list", {}, 15000); }).then((r) => { s.tools = r.tools || []; });
  s.ready.catch(() => {}); running.set(c.name, s); return s;
}
// The BIMja app was passed on this way up to 1.5.0. It is part of this server now (platform.mjs): an entry left from then is not started a second time.
const builtIn = (c) => (c.args || []).some((a) => /(^|[\\/])(plugin[\\/]chatgpt[\\/]gateway|mcp[\\/]bimja-mcp)\.mjs$/.test(String(a)));
const wanted = () => (settings().servers || []).filter((c) => c && c.on && !builtIn(c) && /^[a-z][a-z0-9_]{0,19}$/.test(c.name || "") && c.command);
function current() {
  const want = wanted(); for (const [n, s] of running) if (!want.some((c) => c.name === n && JSON.stringify(c) === s.sign)) { running.delete(n); s.child.kill(); }
  return want.map((c) => running.get(c.name) || start(c));
}
export async function passedTools() {
  const all = []; await Promise.all(current().map(async (s) => { try { await s.ready; for (const t of s.tools) { const name = `${s.name}__${t.name}`; if (name.length <= 64) all.push({ ...t, name }); else log(`${name} is left out: its name is longer than chats allow`); } } catch (e) { log(e.message); } }));
  return all.sort((a, b) => (a.name < b.name ? -1 : 1));
}
export async function passOn(name, args) {
  const k = name.indexOf("__"), s = current().find((x) => x.name === name.slice(0, k)); if (!s) return null; await s.ready;
  if (!s.tools.some((t) => t.name === name.slice(k + 2))) return null; return s.ask("tools/call", { name: name.slice(k + 2), arguments: args }, 600000);
}
export const stopAll = () => { for (const s of running.values()) s.child.kill(); };
