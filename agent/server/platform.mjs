// The BIMja app itself, behind the same server as Navisworks, Revit and AutoCAD: three tools that find and run BIMja's own
// commands in the BIMja window. The app's part (plugin/chatgpt/gateway.mjs) is started at the first use, so a chat that only
// lists the tools starts nothing. No agent runs here and no AI is asked: the chat decides, BIMja carries out.
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import readline from "node:readline";
import { fileURLToPath } from "node:url";
import { filesDir, installed } from "./link.mjs";

const HERE = dirname(fileURLToPath(import.meta.url)), GATE = join("plugin", "chatgpt", "gateway.mjs");
/** The plugin that carries the whole app (scripts/pack-agent.mjs): there an installed BIMja comes first, so that its icon and the chat open the same one. */
const ALONE = existsSync(resolve(HERE, "..", "plugin.json"));
/** Where the app is: beside this server in the package or the plugin, in this clone, or in the folder the installer noted. "" when it is not here. */
export const appDir = () => [process.env.BIMJA_APP_DIR, ALONE && installed().root && join(installed().root, "app"), resolve(HERE, "..", "app"), resolve(HERE, "..", ".."), join(installed().root || HERE, "app")].find((d) => d && existsSync(join(d, GATE))) || "";
// Which window: --app and --link-file, given by the app's own Settings when the person connects a window through the tunnel.
const passed = () => { const a = process.argv.slice(2), out = []; for (const k of ["--app", "--link-file"]) { const i = a.indexOf(k); if (i >= 0 && a[i + 1]) out.push(k, a[i + 1]); } return out; };

const notes = (title, more) => ({ title, readOnlyHint: false, destructiveHint: false, idempotentHint: false, openWorldHint: false, ...more });
export const PLATFORM = [
  { name: "bimja_connect", title: "Open the BIMja app", description: "Opens the BIMja app on this PC, or finds its window when it is open, and says what is in the project. BIMja is a program of its own, for a building model from brief to handover, and works without the internet. Use this when the person says to open or start BIMja.",
    inputSchema: { type: "object", properties: { launch: { type: "boolean", description: "false: only look for an open window" } } }, annotations: notes("Open the BIMja app", { idempotentHint: true }) },
  { name: "bimja_commands", title: "List BIMja's own commands", description: "Finds commands of the BIMja app: with no arguments the domains and names; with search or domain, the matching commands with their arguments and an example. Look a command up before bimja_batch: never guess a name or an argument. For Navisworks, Revit and AutoCAD use bimja_actions instead.",
    inputSchema: { type: "object", properties: { search: { type: "string" }, domain: { type: "string" } } }, annotations: notes("List BIMja's own commands", { readOnlyHint: true, idempotentHint: true }) },
  { name: "bimja_batch", title: "Work in the BIMja app", description: "Runs commands of the BIMja app in order, in the BIMja window the person watches: draw, change, check, measure, make drawings, plan, price, export. It opens BIMja when it is not open. Lengths are millimetres. Without apply, each write waits as a proposal that the person applies; for steps that build on each other pass apply: true, and they undo as one step. It stops at the first refusal unless keep_going. A command that opens a file (IFC, DXF, DWG, PDF, point cloud, P6 or MS Project XML, BCF, project) takes it as file, a path on this PC. What a command makes as a file is saved in Documents\\BIMja and the answer says where.",
    inputSchema: { type: "object", required: ["commands"], properties: { commands: { type: "array", items: { type: "object", required: ["name"], properties: { name: { type: "string" }, args: { type: "object", additionalProperties: true }, file: { type: "string", description: "the file to open: a full path on this PC, or a name in Documents\\BIMja, Downloads or on the desktop" } } } }, apply: { type: "boolean" }, dry_run: { type: "boolean" }, keep_going: { type: "boolean" } } }, annotations: notes("Work in the BIMja app", { destructiveHint: true }) },
];
export const isPlatform = (name) => PLATFORM.some((t) => t.name === name);

let part = null; // { child, waiting, ready }
function start(client) {
  if (part) return part; const dir = appDir(); if (!dir) throw new Error("The BIMja app is not on this PC. It comes with the BIMja package: the person runs INSTALL-BIMJA.cmd again.");
  const s = { waiting: new Map(), n: 0 }; part = s;
  const own = join(dir, "..", "tools", "node", process.platform === "win32" ? "node.exe" : "node"); // the package's own Node.js, also when a chat's program started this server with another
  s.child = spawn(existsSync(own) ? own : process.execPath, [join(dir, GATE), ...passed()], { cwd: dir, stdio: ["pipe", "pipe", "inherit"], windowsHide: true, env: { ...process.env, BIMJA_FILES: filesDir() } });
  const gone = (why) => { if (part === s) part = null; for (const f of s.waiting.values()) f({ error: { message: why } }); s.waiting.clear(); };
  s.child.on("error", (e) => gone(`BIMja could not be started: ${e.message}`)); s.child.on("exit", (code) => gone(`BIMja's part of the server stopped (${code}). Try again.`)); s.child.stdin.on("error", () => {});
  readline.createInterface({ input: s.child.stdout }).on("line", (l) => { let m; try { m = JSON.parse(l); } catch { return; } const f = s.waiting.get(m.id); if (f) { s.waiting.delete(m.id); f(m); } });
  s.ask = (method, params) => new Promise((ok, no) => { const id = ++s.n; s.waiting.set(id, (m) => (m.error ? no(new Error(m.error.message)) : ok(m.result))); s.child.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n"); });
  s.ready = s.ask("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: client } }); s.ready.catch(() => {});
  return s;
}
/** Runs one of the three tools in the app; the answer is the app's own. */
export async function inPlatform(name, args, client = "chat") { const s = start(client); await s.ready; return s.ask("tools/call", { name, arguments: args }); }
/** A window chosen in Settings waits for this side: with one named at the start, the app's part is started at once. */
export const startChosen = () => { if (process.argv.includes("--link-file")) try { start("chatgpt"); } catch (e) { process.stderr.write(`[bimjaagent] ${e.message}\n`); } };
/** Ends it by closing its input, so that it ends its own children too. */
export const stopPlatform = () => { try { part?.child.stdin.end(); } catch { /* gone */ } };
