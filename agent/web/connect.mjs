#!/usr/bin/env node
// Lets ChatGPT on the web work in the BIMja app, Navisworks, Revit and AutoCAD on this PC, through OpenAI's own Secure MCP Tunnel.
//   CONNECT-CHATGPT-WEB.cmd, or: node connect.mjs [--check]
// A web chat cannot start a program on a PC. OpenAI's tunnel-client, started here by the person, makes an outbound connection to
// OpenAI and passes ChatGPT's calls to BIMja's server (server/bimjaagent.mjs). Nothing listens for the internet, and an app is still
// reached only while its own Agent Control is on. Closing this window ends it.
// The tunnel ID is remembered. The key is typed hidden at every start, handed to tunnel-client in its environment, and never saved or shown.
import { spawn, spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { homedir } from "node:os";
import { dirname, join } from "node:path";
import readline from "node:readline";
import { fileURLToPath } from "node:url";
import { dataDir } from "../server/link.mjs";

const HERE = dirname(fileURLToPath(import.meta.url)), ROOT = join(HERE, ".."), SERVER = join(ROOT, "server", "bimjaagent.mjs"), WIN = process.platform === "win32", PROFILE = "bimjaagent";
const beside = join(HERE, "win-proxy.mjs"), { systemProxy } = await import(existsSync(beside) ? "./win-proxy.mjs" : "../../plugin/chatgpt/win-proxy.mjs"); // in the package it lies beside this file
const FILE = join(dataDir(), "chatgpt-web.json"), ID = /^tunnel_([0-9a-z]{4}_)?[0-9a-z]{32}$/, CHECK = process.argv.includes("--check");
const read = (f) => { try { return JSON.parse(readFileSync(f, "utf8")); } catch { return {}; } }, say = (m = "") => process.stdout.write(`${m}\n`);

function findTunnel() {
  const exe = WIN ? "tunnel-client.exe" : "tunnel-client";
  for (const p of [process.env.BIMJA_TUNNEL_CLIENT, join(ROOT, "tunnel-client", exe), join(homedir(), ".bimja", "tunnel-client", exe)]) if (p && existsSync(p)) return p;
  const r = spawnSync(WIN ? "where" : "which", ["tunnel-client"], { encoding: "utf8", windowsHide: true }); return (r.status === 0 && r.stdout.split(/\r?\n/)[0].trim()) || null;
}
const rl = readline.createInterface({ input: process.stdin, output: process.stdout, terminal: !!process.stdin.isTTY }), given = [], asked = []; let ended = false;
rl.on("line", (l) => { const f = asked.shift(); f ? f(l) : given.push(l); }); rl.on("close", () => { ended = true; for (const f of asked.splice(0)) f(""); });
const line = () => new Promise((r) => (given.length ? r(given.shift()) : ended ? r("") : asked.push(r)));
const put = (q) => { if (!ended) { rl.setPrompt(`${q}: `); rl.prompt(); } }; // as readline's own prompt, so that Backspace leaves it there
const ask = async (q) => { put(q); return (await line()).trim().replace(/^"|"$/g, ""); };
async function askHidden(q) { put(q); const w = rl._writeToOutput; rl._writeToOutput = () => {}; const a = await line(); rl._writeToOutput = w; say(); return a.trim(); }
const stop = (why, code = 1) => { say(`\n${why}`); rl.close(); process.exit(code); };

say("BIMja: ChatGPT on the web, for the BIMja app, Navisworks, Revit and AutoCAD on this PC\n");
// One server serves all of BIMja, so one tunnel is enough: the ID that BIMja's own Settings (ChatGPT connection) keep is taken up here.
const tunnel = findTunnel(); let id = read(FILE).tunnelId || read(process.env.BIMJA_CHATGPT_CONFIG || join(homedir(), ".bimja", "chatgpt.json")).tunnelId || "";
if (CHECK) { say(`Tunnel program: ${tunnel || "not found"}\nTunnel ID:      ${id || "not given yet"}\nBIMja's server: ${existsSync(SERVER) ? SERVER : "not found"}`); rl.close(); process.exit(tunnel && existsSync(SERVER) ? 0 : 1); }
if (!tunnel) stop(`OpenAI's tunnel-client is not on this PC. Get the Windows zip from https://github.com/openai/tunnel-client/releases, unzip it into ${join(homedir(), ".bimja", "tunnel-client")} and start this again.`);
if (!id) {
  say("Once, on platform.openai.com with the account you use for ChatGPT:\n  1. Settings, Tunnels: create a tunnel and copy its ID.\n  2. API keys: create a Restricted key with Tunnels set to Read and Use.\n");
  id = await ask("Tunnel ID (starts with tunnel_)");
}
if (!ID.test(id)) stop("That is not a tunnel ID. It is tunnel_ followed by 32 small letters and digits.");
mkdirSync(dirname(FILE), { recursive: true }); writeFileSync(FILE, JSON.stringify({ tunnelId: id }, null, 1));
say(`Tunnel ${id} (to use another one, delete ${FILE})\n`);
say("What ChatGPT asks and what it reads from an open model passes through OpenAI. Do not use this for work that must not leave your PC.");
say("ChatGPT reaches Navisworks, Revit or AutoCAD only while Agent Control is on in it. Ask me shows every change in the app first.");
say("The BIMja app opens in a new, empty window. If the same tunnel is connected in BIMja's Settings, disconnect it there first: a tunnel carries one connection.");
if (!/^y(es)?$/i.test(await ask('\nType "yes" to connect'))) stop("Not connected.", 0);
const key = process.env.CONTROL_PLANE_API_KEY || (await askHidden("Tunnel key (hidden while you type or paste; not saved)")); if (!key) stop("No key given. Not connected.");

// Never shown: the key, anything that looks like one, and a name and password inside an address.
const clean = (s) => String(s).split(key).join("***").replace(/\bsk-[\w*.…-]{4,}/g, "***").replace(/([a-z][a-z0-9+.-]*:\/\/)[^\s/@"']+@/gi, "$1***@");
const port = await new Promise((ok, no) => { const s = createServer(); s.once("error", no); s.listen(0, "127.0.0.1", () => { const p = s.address().port; s.close(() => ok(p)); }); });
const env = { ...process.env, CONTROL_PLANE_API_KEY: key, HEALTH_LISTEN_ADDR: `127.0.0.1:${port}` }, proxy = systemProxy(); // it does not read the Windows proxy settings itself
if (proxy.url) { env.TUNNEL_CLIENT_HTTP_PROXY = proxy.url; say("Going out through the proxy that Windows uses."); } else if (proxy.script) say("Windows uses a proxy script here that could not be read. If OpenAI is not reached, ask IT for the proxy address and set HTTPS_PROXY to it.");
const slash = (p) => (WIN ? p.replace(/\\/g, "/") : p), command = `"${slash(process.execPath)}" "${slash(SERVER)}"`; // forward slashes stay whole whichever way the program splits this
const step = (args) => { const r = spawnSync(tunnel, args, { env, encoding: "utf8", windowsHide: true }); if (r.error) stop(`Windows did not let tunnel-client start (${r.error.code}). It is not signed, so a company PC can block it: ask IT to allow ${tunnel}.`); return { code: r.status, out: `${r.stdout}\n${r.stderr}`.trim() }; };
// OpenAI's documented order: make the profile, check it, run it. --force replaces only this profile, bimjaagent.
const made = step(["init", "--force", "--sample", "sample_mcp_stdio_local", "--profile", PROFILE, "--tunnel-id", id, "--health-listen-addr", `127.0.0.1:${port}`, "--mcp-command", command]);
if (made.code) stop(`The tunnel program could not write its settings:\n${clean(made.out).split(/\r?\n/).slice(-6).join("\n")}`);
const checked = step(["doctor", "--profile", PROFILE, "--explain"]);
if (checked.code) { const l = clean(checked.out).split(/\r?\n/), f = l.filter((x) => /FAIL/.test(x)); stop(`The tunnel program's own check on this PC failed, so nothing was connected:\n${(f.length ? f : l.slice(-8)).join("\n")}`); }

const WHY = {
  400: "OpenAI could not use the key or the tunnel ID (400). Check that both were pasted whole.",
  401: "OpenAI refused the key (401). Check that the whole key was pasted, and that it is from the account that owns the tunnel.",
  403: "OpenAI refused this key for this tunnel (403). It has to be a Restricted key with Tunnels set to Read and Use.",
  404: "OpenAI does not know this tunnel ID for this key (404).",
  407: "The company proxy asks for a sign-in that the tunnel program cannot give. Ask IT to let this PC reach api.openai.com.",
};
say("\nConnecting..."); const child = spawn(tunnel, ["run", "--profile", PROFILE], { env, windowsHide: true }), last = []; let was = "", closing = false;
const tell = (k, m) => { if (k !== was) { was = k; say(m); } };
for (const s of [child.stdout, child.stderr]) readline.createInterface({ input: s }).on("line", (l) => { let j; try { j = JSON.parse(l); } catch { /* plain text */ } last.push(j?.msg ? `${j.msg}${j.error ? `: ${j.error}` : ""}` : l); if (last.length > 6) last.shift(); });
child.on("error", (e) => stop(`Windows did not let tunnel-client start (${e.code}). It is not signed, so a company PC can block it: ask IT to allow ${tunnel}.`));
child.on("exit", (code) => stop(closing || !code ? "Disconnected." : `The tunnel program stopped:\n${clean(last.join("\n"))}`, closing ? 0 : code ?? 0));
for (const s of ["SIGINT", "SIGTERM", "SIGHUP"]) process.on(s, () => { closing = true; child.kill(); }); rl.on("SIGINT", () => { closing = true; child.kill(); });
let quiet = 0; setInterval(async () => {
  let c; try { c = (await (await fetch(`http://127.0.0.1:${port}/health?details=true`, { signal: AbortSignal.timeout(2000) })).json())?.components?.["control-plane"]; } catch { /* not up yet */ }
  if (!c) { if (++quiet === 8) tell("unknown", "The tunnel program runs, but it does not say whether it reached OpenAI. Try it in ChatGPT."); return; }
  const status = Number(c.details?.http_status) || 0; if (c.status !== "ok" && !(c.status === "degraded" || c.details?.consecutive_failures > 0)) return;
  if (c.status !== "ok") return tell(`bad${status}`, `NOT CONNECTED. ${WHY[status] || (status ? `OpenAI answered with an error (${status}). It keeps trying.` : "api.openai.com cannot be reached. It keeps trying. A company firewall may have to allow it.")}`);
  tell("ok", `CONNECTED. Leave this window open while you use ChatGPT; close it to disconnect.

The first time, in ChatGPT on the web (chatgpt.com):
  Plugins, the plus button, Add custom MCP server. Name: bimjaagent live. Connection: Tunnel, with the ID above.
  Authentication: none. Create as a plugin, then install it.
Every time:
  1. For Navisworks, Revit or AutoCAD: BIMja tab, Agent Control, Ask me, Turn on. For the BIMja app: nothing.
  2. In a new chat type @, choose bimjaagent live, and say what you want.`);
}, 1500);
