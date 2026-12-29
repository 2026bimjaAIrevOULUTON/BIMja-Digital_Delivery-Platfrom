// ChatGPT on the web (agent/web/connect.mjs). Here a stand-in plays OpenAI's tunnel-client and ChatGPT behind it: it starts BIMja's server
// from the command it was given and works in the make-believe app through it. On Windows OpenAI's own program is used when it is there
// (BIMJA_TUNNEL_CLIENT), with a made-up tunnel and key: OpenAI refuses them, and the window has to say so in plain words.
import { spawn } from "node:child_process"; import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs"; import { tmpdir } from "node:os"; import { join } from "node:path"; import readline from "node:readline"; import { fileURLToPath } from "node:url";
const at = (p) => fileURLToPath(new URL(`../../agent/${p}`, import.meta.url)), host = process.env.BIMJA_AGENT_HOST, WIN = process.platform === "win32", KEY = `${"sk"}-made-up-${"0123456789".repeat(4)}`, ID = "tunnel_0123456789abcdef0123456789abcdef";
let bad = 0; const ok = (b, what, more) => { if (b) console.log(`  ok  ${what}`); else { bad++; console.log(`  BAD ${what}${more === undefined ? "" : `\n${String(more).slice(0, 1500)}`}`); } };
const dir = mkdtempSync(join(tmpdir(), "bimja web ")), home = join(dir, "home"), log = join(dir, "calls.jsonl"); mkdirSync(home, { recursive: true });
const env = { ...process.env, HOME: home, USERPROFILE: home, BIMJA_AGENT_DATA: join(dir, "data"), BIMJA_AGENT_FILES: join(dir, "files"), BIMJA_AGENT_TEST: "1", STAND_IN_LOG: log, CONTROL_PLANE_API_KEY: KEY };
const files = (d) => (existsSync(d) ? readdirSync(d, { withFileTypes: true }).flatMap((e) => (e.isDirectory() ? files(join(d, e.name)) : [join(d, e.name)])) : []);

/** Runs the window until it says one of the words or ends; then closes it. */
function open(answers, more = {}, until = /CONNECTED|\n[^\n]*(Not connected|failed)/, ms = 60000) {
  return new Promise((done) => {
    const p = spawn(process.execPath, [at("web/connect.mjs")], { env: { ...env, ...more } }); let out = "", closing = false; const t = setTimeout(() => p.kill("SIGKILL"), ms);
    const see = (d) => { out += d; if (!closing && until.test(out)) { closing = true; setTimeout(() => p.kill("SIGTERM"), 1200); } }; p.stdout.on("data", see); p.stderr.on("data", see); p.on("close", (code) => { clearTimeout(t); done({ out, code }); }); p.stdin.write(answers);
  });
}
try {
  if (WIN) {
    if (!process.env.BIMJA_TUNNEL_CLIENT) console.log("  --  not run on Windows without OpenAI's tunnel-client (BIMJA_TUNNEL_CLIENT)");
    else { const r = await open(`${ID}\nyes\n`); console.log(r.out); ok(/NOT CONNECTED\. OpenAI (refused the key \(401\)|could not use the key or the tunnel ID \(400\))/.test(r.out), "OpenAI's own program starts, takes the settings, and a refused key is said in plain words"); ok(!r.out.includes(KEY) && files(dir).every((f) => !readFileSync(f, "utf8").includes(KEY)), "the key is not shown and not on disk"); }
  } else {
    const fake = join(dir, "tunnel client"); writeFileSync(fake, `#!/usr/bin/env node
const { appendFileSync, readFileSync, writeFileSync } = require("fs"), { spawn } = require("child_process"), http = require("http"), a = process.argv.slice(2), note = (x) => appendFileSync(process.env.STAND_IN_LOG, JSON.stringify(x) + "\\n"), profile = process.env.HOME + "/profile.json";
note({ args: a, key: !!process.env.CONTROL_PLANE_API_KEY });
if (a[0] === "init") writeFileSync(profile, JSON.stringify({ command: a[a.indexOf("--mcp-command") + 1] }));
if (a[0] === "doctor" && process.env.STAND_IN === "doctor") { console.log("PASS profile\\nFAIL mcp command"); process.exit(1); }
if (a[0] === "run") {
  const [h, port] = process.env.HEALTH_LISTEN_ADDR.split(":"), refused = process.env.STAND_IN === "refused"; console.error(JSON.stringify({ level: "info", msg: "key " + process.env.CONTROL_PLANE_API_KEY }));
  http.createServer((q, r) => r.end(JSON.stringify({ components: { "control-plane": refused ? { status: "degraded", details: { http_status: 401, consecutive_failures: 2 } } : { status: "ok" } } }))).listen(+port, h);
  if (process.env.STAND_IN === "falls") setTimeout(() => { console.error(JSON.stringify({ level: "error", msg: "lost", error: "with " + process.env.CONTROL_PLANE_API_KEY })); process.exit(3); }, 300);
  if (process.env.STAND_IN) return;
  const [program, ...args] = JSON.parse(readFileSync(profile)).command.match(/"[^"]*"|\\S+/g).map((x) => x.replace(/^"|"$/g, "")), s = spawn(program, args, { stdio: ["pipe", "pipe", "inherit"] }), wait = {}; let n = 0;
  require("readline").createInterface({ input: s.stdout }).on("line", (l) => { const m = JSON.parse(l); wait[m.id](m.result); }); const send = (method, params) => new Promise((r) => { wait[++n] = r; s.stdin.write(JSON.stringify({ jsonrpc: "2.0", id: n, method, params }) + "\\n"); });
  (async () => { const hi = await send("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "ChatGPT" } }), { tools } = await send("tools/list", {}), use = async (name, x) => JSON.parse((await send("tools/call", { name, arguments: x })).content[0].text);
    note({ head: hi.instructions.split("\\n")[0], tools: tools.map((t) => t.name), apps: await use("bimja_apps", {}) }); if (process.env.BIMJA_AGENT_HOST) note({ ran: await use("bimja_run", { app: "testapp", title: "A room from the web", steps: [{ do: "room.create", with: { name: "From ChatGPT" } }] }) }); })();
}
`, { mode: 0o755 });
    const go = { BIMJA_TUNNEL_CLIENT: fake }, calls = () => readFileSync(log, "utf8").trim().split("\n").map((l) => JSON.parse(l)); let app, next;
    if (host) { app = spawn("dotnet", [host, "serve", "ask", "yes"], { env, stdio: ["pipe", "pipe", "inherit"] }); const q = [], w = []; readline.createInterface({ input: app.stdout }).on("line", (l) => (w.length ? w.shift()(l) : q.push(l))); next = () => (q.length ? q.shift() : new Promise((r) => w.push(r))); await next(); }
    let r = await open(`${ID}\nyes\n`, go); let l = calls(); ok(/\nCONNECTED/.test(r.out) && r.out.includes("Add custom MCP server") && r.out.includes("Agent Control"), "connects, and says what to do in ChatGPT and in the app", r.out); ok(/Disconnected\.\s*$/.test(r.out) && r.code === 0, "closing the window disconnects", r.out);
    ok(l.slice(0, 3).map((x) => x.args[0]).join() === "init,doctor,run" && l[0].args.includes(ID) && l.slice(0, 3).every((x) => x.key && !JSON.stringify(x.args).includes(KEY)), "OpenAI's order of commands, the key only in the environment", JSON.stringify(l.slice(0, 3)));
    const seen = l.find((x) => x.tools); ok(seen?.tools.length === 12 && seen.head.length <= 512 && seen.head.includes("bimja_apps"), "ChatGPT gets the twelve tools, and the order of work in the first 512 characters", JSON.stringify(seen));
    if (host) { const ran = l.find((x) => x.ran)?.ran; app.stdin.write("state\n"); const s = JSON.parse(await next()); ok(ran?.result?.state === "done" && s.rooms.includes("From ChatGPT") && s.asked === 1, "what ChatGPT asks for is shown in the app first, then done there", JSON.stringify([ran, s])); const gone = new Promise((r) => app.on("exit", r)); app.stdin.write("end\n"); await gone; } else console.log("  --  the app's side was not run (BIMJA_AGENT_HOST)");
    ok(!r.out.includes(KEY) && files(join(dir, "data")).concat(files(home)).every((f) => !readFileSync(f, "utf8").includes(KEY)), "the key is not shown and not on disk");
    r = await open("yes\n", { ...go, STAND_IN: "refused" }); ok(/NOT CONNECTED\. OpenAI refused the key \(401\)/.test(r.out) && !/\nCONNECTED/.test(r.out) && !r.out.includes("Tunnel ID (starts"), "a refused key is said plainly, and the ID was remembered", r.out);
    r = await open("yes\n", { ...go, STAND_IN: "doctor" }); ok(r.code === 1 && r.out.includes("FAIL mcp command") && !r.out.includes("PASS profile"), "a failed check connects nothing", r.out);
    r = await open("yes\n", { ...go, STAND_IN: "falls" }, /The tunnel program stopped/); ok(r.code === 3 && r.out.includes("lost: with ***") && !r.out.includes(KEY), "says why it stopped, without the key", r.out);
    const before = calls().length; r = await open("no\n", go); ok(r.code === 0 && r.out.includes("Not connected") && calls().length === before, "nothing starts without a yes", r.out);
    writeFileSync(join(dir, "data", "chatgpt-web.json"), "{}"); mkdirSync(join(home, ".bimja"), { recursive: true }); writeFileSync(join(home, ".bimja", "chatgpt.json"), JSON.stringify({ tunnelId: ID })); r = await open("no\n", go); ok(r.code === 0 && r.out.includes(`Tunnel ${ID}`) && calls().length === before, "one tunnel serves all: the ID that the BIMja app's Settings keep is taken up", r.out);
    rmSync(join(home, ".bimja"), { recursive: true }); writeFileSync(join(dir, "data", "chatgpt-web.json"), "{}"); r = await open("not an id\n", go); ok(r.code === 1 && r.out.includes("not a tunnel ID"), "a wrong ID is refused", r.out);
  }
} finally { rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 300 }); }
console.log(bad ? `agent web: ${bad} BAD` : "agent web: OK"); process.exit(bad ? 1 : 0);
