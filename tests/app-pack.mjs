// The BIMja app in the Windows package (scripts/pack-app.mjs). Checks: it runs away from the repository (the gateway lists its
// tools, the local server serves the built app to this computer only), it holds no key, tunnel ID or settings and no part that
// runs an agent or asks an AI, and the server finds OpenAI's tunnel-client where the package has it. Then how a window is opened.
import { spawn, spawnSync } from "node:child_process"; import assert from "assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs"; import { createServer } from "node:http"; import { createServer as createTcp } from "node:net"; import { tmpdir } from "node:os"; import { join } from "node:path"; import { fileURLToPath } from "node:url";
import { layPackage } from "./fixtures/package.mjs"; import { markPage } from "../scripts/pack-app.mjs"; import { appBrowser, openCommand } from "../mcp/window.mjs";
const REPO = fileURLToPath(new URL("..", import.meta.url)), tmp = mkdtempSync(join(tmpdir(), "bimja app ")), root = layPackage(join(tmp, "BIMja")), out = join(root, "app");
const pack = (...a) => spawnSync(process.execPath, [join(REPO, "scripts", "pack-app.mjs"), "--dist", `${root}-dist`, ...a], { encoding: "utf8" });
assert.notEqual(pack("--out", join(REPO, "office")).status, 0, "a folder inside the repository is refused"); assert.notEqual(pack("--out", out).status, 0, "a folder with something in it is not written over"); assert.equal(pack("--out", join(tmp, "alone")).status, 0);
mkdirSync(join(root, "tunnel-client")); writeFileSync(join(root, "tunnel-client", process.platform === "win32" ? "tunnel-client.exe" : "tunnel-client"), "stand-in");
for (const f of [join("dist", "index.html"), join("plugin", "chatgpt", "connect.mjs"), join("plugin", "chatgpt", "open.mjs"), join("mcp", "bimja-mcp.mjs"), join("node_modules", "ws", "package.json"), "LICENSE", "NOTICE"]) assert.ok(existsSync(join(out, f)), `${f} is in the folder`);
const all = (d) => readdirSync(d).flatMap((n) => { const p = join(d, n); return statSync(p).isDirectory() ? all(p) : [p]; });
const files = all(root); assert.ok(!files.some((f) => /chatgpt(-link)?\.json$|link\.json$|\.env$/.test(f)), "no settings, address or key file is packed");
assert.ok(!files.filter((f) => !f.includes("node_modules") && /\.(json|txt|cmd|md)$/.test(f)).some((f) => /tunnel_[0-9a-f]{16,}|sk-[A-Za-z0-9]{20,}/.test(readFileSync(f, "utf8"))), "no tunnel ID and no key in the folder");
// What the chat asks for is all that runs: the companion that starts a coding agent inside BIMja stays out, and nothing on the server's side names an AI service.
assert.ok(!files.some((f) => f.endsWith("bimja-agent.mjs")), "no agent companion in the package");
const own = files.filter((f) => !f.includes("node_modules") && !f.includes(`${join("app", "dist")}`) && !f.includes(join("app", "src")) && f.endsWith(".mjs")); assert.ok(own.length > 10);
assert.ok(!own.some((f) => /api\.openai\.com\/v1|api\.anthropic\.com|generativelanguage\.googleapis|(OPENAI|ANTHROPIC)_API_KEY/.test(readFileSync(f, "utf8"))), "no AI service is called");
assert.match(readFileSync(join(out, "dist", "index.html"), "utf8"), /<html lang="en" data-package="windows">/, "the page knows that it is the packaged one"); assert.ok(markPage(readFileSync(join(REPO, "index.html"), "utf8")).includes('data-package="windows"')); assert.throws(() => markPage("<html>"));
for (const [f, what] of [["src/main.js", /if \(!document\.documentElement\.dataset\.package\) \{ \/\/ Agent chat/], ["src/app/offline-ui.js", /inPackage\) keepCopy\(\)/]]) assert.match(readFileSync(join(REPO, f), "utf8"), what, `${f} heeds it`);
assert.match(readFileSync(join(root, "ADMIN-REQUEST.txt"), "utf8"), /OpenAI Platform organisation[\s\S]*ChatGPT workspace \(chatgpt\.com\)[\s\S]*To IT/, "the request names who does what: the organisation's owner, the workspace admin, IT");
assert.match(readFileSync(join(REPO, "START-BIMJA-FOR-CHATGPT.cmd"), "utf8"), /tools\\node\\node\.exe/, "the start file uses the Node.js in the folder first");
assert.ok(!spawnSync("git", ["ls-files", "*tunnel-client.exe", "*node.exe"], { cwd: REPO, encoding: "utf8" }).stdout.trim(), "neither program is in the repository");
{ // a window of its own in Edge or Chrome when that is the default browser, else a tab in whatever is: the projects are in that browser
  const url = "http://localhost:5173/", reg = (id, paths) => (key, name) => (name === "ProgId" ? id : paths[`${key.slice(0, 4)} ${key.split("\\").at(-1)}`] || ""), edge = "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe", chrome = "C:\\Users\\a b\\chrome.exe", find = (id, paths, there = () => true) => appBrowser({ ask: reg(id, paths), exists: there });
  assert.equal(find("MSEdgeHTM", { "HKLM msedge.exe": edge }), edge); assert.equal(find("ChromeHTML", { "HKCU chrome.exe": `"${chrome}"`, "HKLM chrome.exe": "x" }), chrome); assert.equal(find("FirefoxURL-1", { "HKLM msedge.exe": edge }), "", "Edge is not opened for a person who uses Firefox"); assert.equal(find("", {}), ""); assert.equal(find("ChromeHTML", { "HKLM chrome.exe": chrome }, () => false), "");
  const at = (o) => openCommand(url, { env: {}, platform: "win32", ...o }); assert.deepEqual(at({ own: true, find: () => edge }), [edge, [`--app=${url}`]]); assert.deepEqual(at({ own: true, find: () => "" }), ["cmd", ["/c", "start", "", url]]); assert.deepEqual(at({ find: () => edge }), ["cmd", ["/c", "start", "", url]]); assert.deepEqual(at({ own: true, env: { BIMJA_BROWSER: "b" } }), ["b", [url]]);
}

// Away from the repository: the gateway starts and lists the tools (every package it loads at start is in the folder).
const env = { ...process.env, BIMJA_CHATGPT_CONFIG: join(tmp, "chatgpt.json"), BIMJA_LINK_FILE: join(tmp, "link.json"), BIMJA_BROWSER: process.platform === "win32" ? "cmd" : "true", HOME: tmp, USERPROFILE: tmp };
const g = spawn(process.execPath, [join(out, "plugin", "chatgpt", "gateway.mjs")], { cwd: tmp, env, stdio: ["pipe", "pipe", "pipe"] }); let got = "", gerr = ""; g.stdout.on("data", (d) => { got += d; }); g.stderr.on("data", (d) => { gerr += d; });
const until = async (f, what, ms = 20000, who = null) => { const t = Date.now(); for (;;) { const v = await f(); if (v) return v; if (Date.now() - t > ms || (who && who.exitCode !== null)) throw new Error(`${who && who.exitCode !== null ? `ended with ${who.exitCode}` : "timed out"}: ${what}\n${who ? who.err : gerr}`); await new Promise((r) => setTimeout(r, 50)); } };
g.stdin.write('{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}\n{"jsonrpc":"2.0","id":2,"method":"tools/list"}\n');
try { await until(() => /"id":2/.test(got), "the packed gateway lists its tools"); assert.match(got, /bimja_batch/); } finally { g.kill(); }

// The start window serves the built app from the folder, to this computer only (--no-open is how it starts at sign-in: no
// browser tab). Another program, or another copy of BIMja, already at its address is never used: it takes the next free one.
const freePort = () => new Promise((res) => { const s = createServer(); s.listen(0, "127.0.0.1", () => { const p = s.address().port; s.close(() => res(p)); }); });
// Each start here has settings of its own: with shared settings a second start of this folder finds the first and only opens BIMja (tests/chatgpt-connect.mjs).
let nth = 0; const start = (port) => { const c = spawn(process.execPath, [join(out, "plugin", "chatgpt", "connect.mjs"), "--app", `http://127.0.0.1:${port}/`, "--port", "0", "--no-open"], { cwd: tmp, env: { ...env, BIMJA_CHATGPT_CONFIG: join(tmp, `start-${++nth}`, "chatgpt.json") }, stdio: ["ignore", "ignore", "pipe"] }); c.err = ""; c.stderr.on("data", (d) => { c.err += d; }); return c; };
const port = await freePort(), c = start(port);
// another copy of BIMja (same title, another build) sits where a second start window is told to go
// and the address after it is held by a program that is not a web server: nothing answers there, and it cannot be used either
let taken = 0; const mute = createTcp((s) => s.destroy()); while (!taken) { const p = await freePort(); if (await new Promise((r) => { mute.once("error", () => r(false)); mute.listen(p + 1, "127.0.0.1", () => r(true)); })) taken = p; }
const other = createServer((req, res) => { res.writeHead(200, { "content-type": "text/html" }); res.end(req.url === "/version.txt" ? "version 9\nsha another-copy\n" : "<!doctype html><title>BIMja: another copy</title>"); });
await new Promise((r) => other.listen(taken, "127.0.0.1", r)); let c2 = null, c3 = null, c4 = null;
try {
  await until(() => /Leave this window open/.test(c.err), "the start window is up"); assert.match(c.err, /served from this folder/);
  const page = await fetch(`http://127.0.0.1:${port}/`); assert.equal(page.status, 200); assert.match(await page.text(), /stand-in app/);
  assert.equal((await fetch(`http://127.0.0.1:${port}/%2e%2e/package.json`)).status, 404, "nothing outside dist is served");
  assert.equal((await fetch(`http://127.0.0.1:${port}/..%2f..%2fREADME-FIRST.txt`)).status, 403, "a path that climbs out is refused");
  c2 = start(taken); await until(() => /Leave this window open/.test(c2.err), "the second start window is up", 20000, c2);
  const moved = /It is not used: this BIMja is at (http:\/\/127\.0\.0\.1:(\d+)\/) instead/.exec(c2.err); assert.ok(moved && +moved[2] > taken + 1, `another copy at the address is not used:\n${c2.err}`);
  assert.match(await (await fetch(moved[1])).text(), /stand-in app/, "its own app is served at the address it says"); assert.ok(c2.err.includes(`${moved[1]}#chatgpt=`), "and its link points there");
  c3 = start(port); await until(() => /Leave this window open/.test(c3.err), "a start window at its own folder's address is up"); assert.match(c3.err, /This folder's BIMja is already served/, "its own app and build is recognised and used");
  // Its own app already served at the address after a taken one is recognised too, not served a second time one further on.
  c4 = start(taken); await until(() => /Leave this window open/.test(c4.err), "a third start window is up"); assert.ok(c4.err.includes(`this BIMja is at ${moved[1]} instead`) && /already served/.test(c4.err) && !/served from this folder/.test(c4.err), `its own app next to a taken address is recognised:\n${c4.err}`);
  if (process.platform === "win32") { const { WebSocket } = await import("ws"); const link = /#chatgpt=(ws:\/\/127\.0\.0\.1:\d+\/[\w-]+)/.exec(c.err)[1];
    const st = await new Promise((res, rej) => { const w = new WebSocket(link, { origin: `http://127.0.0.1:${port}` }); w.on("message", (b) => { res(JSON.parse(b).status); w.close(); }); w.on("error", rej); }); assert.equal(st.tunnelClient, true, "the packed tunnel program is found"); }
} finally { c.kill(); c2?.kill(); c3?.kill(); c4?.kill(); other.close(); mute.close(); }
console.log("ok app-pack: runs away from the repository, serves its own app locally and never another program at its address, no key, ID, settings, agent or AI service inside, opens as a window of its own");
