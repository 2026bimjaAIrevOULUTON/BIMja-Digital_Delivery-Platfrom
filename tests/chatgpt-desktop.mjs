// The BIMja app behind the one server for the chats (STDIO): ChatGPT's desktop app starts server/bimjaagent.mjs with nothing but
// its path, from the Windows package in any folder. Checks: nothing runs before ChatGPT first uses BIMja; then the folder's own
// local server is started unseen and a new, empty window is opened at its address; a window the person chooses in
// Settings is the only one worked in from then on, with its address in a file of this user only; letting go of it, or
// a file left behind, leads back to a new window; a tunnel and the desktop app never share a window; the unseen server
// stays while any BIMja-agent of the desktop app uses it and ends with the last, or with the last open BIMja window.
import { spawn, spawnSync } from "node:child_process"; import assert from "assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs"; import { tmpdir } from "node:os"; import { join } from "node:path"; import { createServer } from "node:net"; import { fileURLToPath, pathToFileURL } from "node:url";
import WebSocket from "ws";
const WIN = process.platform === "win32"; // there the stand-ins for the browser and the tunnel program (scripts) cannot be started: what was opened is read from the gateway's own notes
const REPO = fileURLToPath(new URL("..", import.meta.url)), tmp = mkdtempSync(join(tmpdir(), "bimja-desk-")), first = join(tmp, "Downloads", "BIMja"), out = join(tmp, "D", "BIMja");
const { layPackage } = await import("./fixtures/package.mjs"); layPackage(first);
mkdirSync(join(tmp, "D")); renameSync(first, out); // unzipped in one place, then the folder is moved to where it stays

const home = join(tmp, "home"), cfg = join(home, ".bimja", "chatgpt.json"), startFile = join(home, ".bimja", "chatgpt-start.json"), linkFile = join(home, ".bimja", "chatgpt-local-link.json"), openedTxt = join(tmp, "opened.txt");
const tunnel = join(tmp, "tunnel-client"); writeFileSync(tunnel, `#!/usr/bin/env node\nif (process.argv[2] === "run") setInterval(() => {}, 1000);\n`, { mode: 0o755 }); // stands in for OpenAI's program: it only stays up
const browser = join(tmp, "browser"); writeFileSync(browser, `#!/bin/sh\necho "$1" >> ${openedTxt}\n`, { mode: 0o755 }); // stands in for the browser
const asked = () => existsSync(openedTxt) ? readFileSync(openedTxt, "utf8").split("\n").filter(Boolean) : []; // what the browser was asked for so far, one address to a line
const env = { ...process.env, HOME: home, USERPROFILE: home, BIMJA_CHATGPT_CONFIG: cfg, BIMJA_CHATGPT_PORT: "0", BIMJA_BROWSER: WIN ? "cmd" : browser, BIMJA_TUNNEL_CLIENT: tunnel, BIMJA_AGENT_DATA: join(home, "data"), BIMJA_IDLE_MS: "2500" };
for (const k of ["BIMJA_APP", "BIMJA_LINK_FILE", "BIMJA_KEEPER"]) delete env[k];
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const until = async (f, what, ms = 30000) => { const t = Date.now(); for (;;) { const v = await f(); if (v) return v; if (Date.now() - t > ms) throw new Error(`timed out: ${what}\n${gate?.err || ""}`); await sleep(60); } };
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
process.env.BIMJA_CHATGPT_CONFIG = cfg; const { findStart, localChoice } = await import(pathToFileURL(join(out, "app", "plugin", "chatgpt", "local.mjs")).href); // the package's own way to find its local server, in this test's settings folder
const opens = () => (gate.err.match(/\] opening BIMja/g) || []).length, links = () => [...gate.err.matchAll(/#bimja=(ws:\/\/127\.0\.0\.1:\d+\/[\w-]+)/g)].map((m) => m[1]);

// The desktop app's side, played here: it starts the server with only its path, from another folder.
let gate = null; const all = [];
const desktop = () => { const g = spawn(process.execPath, [join(out, "server", "bimjaagent.mjs")], { cwd: tmp, env, stdio: ["pipe", "pipe", "pipe"] }); g.err = ""; g.got = new Map(); let buf = ""; all.push(g);
  g.stderr.on("data", (d) => { g.err += d; }); g.stdout.on("data", (d) => { buf += d; let i; while ((i = buf.indexOf("\n")) >= 0) { const l = buf.slice(0, i); buf = buf.slice(i + 1); try { const m = JSON.parse(l); g.got.set(m.id, m); } catch { /* not a message */ } } });
  g.send = (id, method, params) => g.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n");
  g.call = async (id, commands = [{ name: "describe" }]) => { g.send(id, "tools/call", { name: "bimja_batch", arguments: { commands } }); return JSON.stringify(await until(() => g.got.get(id), `call ${id} is answered`)); }; return g; };
// A BIMja window's side: it answers what the agent asks with the name of what it has open.
const windowAt = (address, origin, project) => new Promise((res) => { const w = new WebSocket(address, { origin }); w.on("open", () => res(w)); w.on("error", () => res(null));
  w.on("message", (b) => { const m = JSON.parse(b); if (m.type === "execute") w.send(JSON.stringify({ id: m.id, result: { ok: true, rev: 1, changed: [], data: { project, actor: m.cmd.actor } } })); }); });
const startOf = () => { try { return Object.values(JSON.parse(readFileSync(startFile, "utf8")))[0]; } catch { return null; } };
// Settings in a BIMja window: the section's socket to the start window.
const settings = (port, origin) => new Promise((res, rej) => { const w = new WebSocket(`ws://127.0.0.1:${port}/pair`, { origin }); w.seen = []; w.status = null; w.on("message", (b) => { const m = JSON.parse(b); w.seen.push(m); if (m.status) w.status = m.status; }); w.on("open", () => res(w)); w.on("error", rej); });

let server = 0;
try {
  gate = desktop(); gate.send(1, "initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "desktop" } }); gate.send(2, "tools/list");
  const tools = (await until(() => gate.got.get(2), "the tools are listed")).result.tools.map((t) => t.name); assert.equal(tools.length, 12); for (const t of ["bimja_connect", "bimja_commands", "bimja_batch", "bimja_apps", "bimja_run"]) assert.ok(tools.includes(t), `one server for all: ${t}`);
  await sleep(1500); assert.ok(!existsSync(startFile) && !existsSync(openedTxt) && !opens(), "listing the tools starts nothing and opens nothing");

  // First use: the folder's own local server is started unseen, and a new, empty window is opened at its address.
  gate.send(3, "tools/call", { name: "bimja_batch", arguments: { commands: [{ name: "describe" }] } });
  await until(() => opens() === 1, "BIMja is opened at the first use");
  const mine = startOf(); assert.ok(mine?.port, "the local server wrote where it is, for this user"); server = mine.pid;
  const at = await findStart(); assert.ok(at && /^http:\/\/(localhost|127\.0\.0\.1):\d+\/$/.test(at.app), "the local server proves itself and names a local address");
  const app = [null, at.app.slice(0, -1), links().at(-1)], opened = `${at.app}#bimja=${app[2]}`; assert.ok(!gate.err.includes("~pair"), "a private one-time link, no lasting pairing");
  if (!WIN) assert.equal(await until(() => existsSync(openedTxt) && readFileSync(openedTxt, "utf8").trim(), "the browser is asked"), opened, "the browser is asked for this folder's own address with the one-time link");
  assert.match(await (await fetch(`${app[1]}/`)).text(), /stand-in app/, "the address serves this folder's own app");
  const empty = await windowAt(app[2], app[1], "new empty window"); assert.ok(empty, "the new window reaches the agent");
  assert.ok((await until(() => gate.got.get(3), "the first call is answered")) && JSON.stringify(gate.got.get(3)).includes("new empty window"), "the first call is answered from the new window");
  assert.ok(Number.isInteger(server) && alive(server), "the local server runs");

  // The person opens Settings in a window with their project and lets the desktop app work there.
  const s1 = await settings(mine.port, app[1]); await until(() => s1.status, "Settings hears from the start window");
  assert.deepEqual(s1.status.desktop, { name: "bimjaagent", command: process.execPath, args: [join(out, "server", "bimjaagent.mjs")], cwd: out, plugin: true }, "Settings names the plugin and the one server of this package");
  assert.equal(s1.status.local.on, false);
  s1.send(JSON.stringify({ type: "cg.local", on: true }));
  const handed = (await until(() => s1.seen.find((m) => m.type === "cg.link" && m.local), "the window is handed its address")).url;
  const file = JSON.parse(readFileSync(linkFile, "utf8")); assert.equal(`ws://127.0.0.1:${file.port}/${file.token}`, handed); assert.equal(file.app, `${app[1]}/`);
  if (!WIN) assert.equal(statSync(linkFile).mode & 0o077, 0, "the address file is readable by this user only");
  await until(() => s1.status.local.on && s1.status.local.here, "Settings says the desktop app works in this window");
  assert.ok(!JSON.stringify(s1.status).includes(file.token), "the status never carries the one-time key");
  const chosen = await until(async () => await windowAt(handed, app[1], "made-up office block"), "the chosen window reaches the agent");
  assert.equal(await windowAt(handed, "https://evil.example", "x"), null, "another site is refused, even with the address");
  await until(() => empty.readyState === 3, "the empty window is let go");
  const a4 = await gate.call(4); assert.ok(a4.includes("made-up office block") && a4.includes("agent:chatgpt"), `the next call is answered from the chosen window: ${a4}`);
  assert.equal(opens(), 1, "no other window was opened");

  // A second window sees that another window is chosen, and may take it over; the first is told.
  const s2 = await settings(mine.port, app[1]); await until(() => s2.status, "the second Settings hears"); assert.ok(s2.status.local.on && !s2.status.local.here, "another window sees that it is not the chosen one");
  // The chosen window is reloaded: its Settings asks with the address it kept, and is the chosen one again.
  s1.close(); const s1b = await settings(mine.port, app[1]); s1b.send(JSON.stringify({ type: "cg.local.have", url: handed }));
  await until(() => s1b.seen.some((m) => m.type === "cg.link" && m.local && m.url === handed) && s1b.status?.local.here, "a reloaded window is the chosen one again");
  s2.send(JSON.stringify({ type: "cg.local.have", url: "ws://127.0.0.1:1/not-the-address" })); await until(() => s2.seen.some((m) => m.type === "cg.local.none"), "a wrong address gets nothing");

  // Letting go: the file is removed, the window loses the agent, and the next call opens a new, empty window.
  s1b.send(JSON.stringify({ type: "cg.local", on: false }));
  await until(() => !existsSync(linkFile) && s1b.status.local.on === false, "the choice is taken back"); assert.ok(s1b.seen.some((m) => m.type === "cg.unlink" && m.local), "the window is told");
  await until(() => chosen.readyState === 3, "the window loses the agent");
  gate.send(5, "tools/call", { name: "bimja_batch", arguments: { commands: [{ name: "describe" }] } });
  await until(() => opens() === 2, "a new window is opened after letting go"); const again = links().at(-1);
  assert.ok(again !== app[2] && again !== handed, "with a fresh one-time link");
  // the gateway notes the opening before the stand-in browser, a program of its own, has written its line: wait for the second line
  if (!WIN) assert.equal(await until(() => asked().length > 1 && asked().at(-1), "the browser is asked again"), `${at.app}#bimja=${again}`, "at the same local address");
  const empty2 = await windowAt(again, app[1], "second empty window");
  assert.ok(JSON.stringify(await until(() => gate.got.get(5), "the call after letting go is answered")).includes("second empty window"));

  // A tunnel and the desktop app never share a window. The window is chosen for the desktop app again; a tunnel connected into
  // "this window" takes it over, and while that tunnel runs the desktop app cannot be given a window.
  empty2.close();
  if (!WIN) {
    s1b.send(JSON.stringify({ type: "cg.local", on: true })); await until(() => existsSync(linkFile) && s1b.status.local.here, "the window is chosen again");
    s2.send(JSON.stringify({ type: "cg.connect", tunnelId: "tunnel_0123456789abcdef0123456789abcdef", key: "sk-test-NOT-A-REAL-KEY", target: "window" }));
    await until(() => !existsSync(linkFile) && s2.status.state === "running" && s2.status.target === "window", "the tunnel takes the window; the desktop app's choice is dropped");
    assert.ok(s1b.seen.filter((m) => m.type === "cg.unlink" && m.local).length === 2 && s1b.status.local.on === false, "the window that had the desktop app is told");
    s1b.send(JSON.stringify({ type: "cg.local", on: true })); await until(() => JSON.stringify(s1b.seen.slice(-3)).includes("Disconnect the tunnel first"), "while the tunnel works in a window, the desktop app gets none");
    assert.ok(!existsSync(linkFile) && s1b.status.local.on === false);
    s2.send(JSON.stringify({ type: "cg.stop" })); await until(() => s2.status.state === "idle", "the tunnel is stopped");
  }

  // A file left behind by a start window that is gone is not a choice.
  s1b.close(); s2.close();
  // The desktop app may run BIMja-agent more than once. A second one uses the server that runs; it stays for as long as either lives.
  const first = gate, second = desktop(); second.send(1, "initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "desktop" } });
  second.send(7, "tools/call", { name: "bimja_batch", arguments: { commands: [{ name: "describe" }] } }); gate = second;
  await until(() => opens() === 1, "the second one opens its own window"); assert.equal(startOf().pid, server, "no second local server was started");
  const w2 = await windowAt(links().at(-1), app[1], "the second one's window"); assert.ok(JSON.stringify(await until(() => second.got.get(7), "its call is answered")).includes("the second one's window"));
  first.kill(); await sleep(7000); assert.ok(alive(server), "the local server stays while another BIMja-agent uses it");
  w2.close(); gate.kill(); await until(() => !alive(server), "the unseen local server ends with the last program that used it", 15000);
  assert.ok(!existsSync(linkFile) && !startOf(), "and leaves no address behind");
  // Through the tunnel, Settings starts the same server with the window it chose: that window is reached before the chat asks for anything.
  { const port = await new Promise((r) => { const t = createServer(); t.listen(0, "127.0.0.1", () => { const n = t.address().port; t.close(() => r(n)); }); }), token = "t".repeat(24), f = join(tmp, "a link.json"); writeFileSync(f, JSON.stringify({ port, token, app: "http://localhost:5173/" }));
    const g = spawn(process.execPath, [join(out, "server", "bimjaagent.mjs"), "--app", "http://localhost:5173/", "--link-file", f], { cwd: tmp, env, stdio: ["pipe", "ignore", "ignore"] }); all.push(g);
    const w = await until(() => windowAt(`ws://127.0.0.1:${port}/${token}`, "http://localhost:5173", "x"), "the window chosen for the tunnel is reached"); g.stdin.end(); await until(() => w.readyState === 3, "and let go when the chat ends", 8000); }
  // BIMja's icon: no chat at all. The server starts unseen, stays while a BIMja window is open, and ends after the last one.
  const icon = () => spawnSync(process.execPath, [join(out, "app", "plugin", "chatgpt", "open.mjs")], { cwd: tmp, env, encoding: "utf8" }), had = asked().length, i1 = icon(); assert.equal(i1.status, 0, i1.stderr); server = startOf().pid; const its = (await findStart()).app;
  if (!WIN) assert.equal(await until(() => asked().length > had && asked().at(-1), "the browser is asked"), its, "the icon opens the app's own address, with no link to a chat in it");
  const hold = new WebSocket(`${its.replace("http", "ws")}api/window`, { origin: its.slice(0, -1) }); await new Promise((r, no) => { hold.on("open", r); hold.on("error", no); });
  assert.equal(await new Promise((r) => { const w = new WebSocket(`${its.replace("http", "ws")}api/window`, { origin: "https://evil.example" }); w.on("open", () => r("in")); w.on("error", () => r("refused")); }), "refused", "another site cannot hold it");
  await sleep(6500); assert.ok(alive(server), "it stays while a window is open"); assert.equal(icon().status, 0); assert.equal(startOf().pid, server, "a second press starts no second server");
  hold.close(); await until(() => !alive(server), "it ends after the last window", 12000); assert.ok(!startOf());
  mkdirSync(join(home, ".bimja"), { recursive: true }); writeFileSync(linkFile, JSON.stringify({ port: 1, token: "x".repeat(32), app: "http://localhost:5173/" }));
  assert.equal(await localChoice(), "", "a file left behind with no start window is ignored");
  rmSync(linkFile, { force: true });
} finally { for (const g of all) try { g.kill(); } catch { /* gone */ } if (server && alive(server)) { await sleep(4500); if (alive(server)) try { process.kill(server); } catch { /* gone */ } } }
console.log("ok chatgpt-desktop: the local server starts BIMja by itself from any folder, works in the window the person chose and in no other, falls back to a new window, and ends with the desktop app or the last open window");
