// Commands that need BIMja's 3D view, in a chat's workspace that has a browser: the one-file page is opened unseen, does the steps
// and is closed. Spoken to through two pipes of the process itself: no port is opened, and the page can reach no address.
import { spawn } from "node:child_process"; import { existsSync, mkdtempSync, readdirSync, rmSync, writeFileSync } from "node:fs"; import { homedir, tmpdir } from "node:os"; import { delimiter, join } from "node:path"; import { pathToFileURL } from "node:url";
/** A Chromium of the workspace: named by BIMJA_CHROMIUM, on the PATH, or the one its page tools brought. Never the person's own browser on Windows or a Mac. */
export function findBrowser() {
  const given = process.env.BIMJA_CHROMIUM; if (given) return existsSync(given) ? given : ""; if (process.platform !== "linux") return "";
  for (const d of (process.env.PATH || "").split(delimiter)) for (const n of ["chromium", "chromium-browser", "google-chrome", "google-chrome-stable", "chrome-headless-shell"]) if (d && existsSync(join(d, n))) return join(d, n);
  for (const root of [process.env.PLAYWRIGHT_BROWSERS_PATH, join(homedir(), ".cache", "ms-playwright"), "/ms-playwright", "/opt/pw-browsers"].filter(Boolean)) { let l = []; try { l = readdirSync(root).filter((n) => /^chromium/.test(n)).sort().reverse(); } catch { continue; } for (const n of l) for (const p of [["chrome-linux", "chrome"], ["chrome-linux64", "chrome"], ["chrome-linux", "headless_shell"], ["chrome-headless-shell-linux64", "chrome-headless-shell"]]) { const at = join(root, n, ...p); if (existsSync(at)) return at; } }
  return "";
}
/** Opens `file` unseen in `browser`, cut off from every address. { run(js), ask(method, params), logs, close() } */
export async function openPage(browser, file) {
  const dir = mkdtempSync(join(tmpdir(), "bimja-browser-"));
  const p = spawn(browser, ["--headless=new", "--no-sandbox", "--disable-dev-shm-usage", "--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist", "--host-resolver-rules=MAP * ~NOTFOUND", "--disable-background-networking", "--no-first-run", "--window-size=1600,1000", `--user-data-dir=${dir}`, "--remote-debugging-pipe", "about:blank"], { stdio: ["ignore", "ignore", "ignore", "pipe", "pipe"] });
  let n = 0, buf = Buffer.alloc(0), gone = null; const waiting = new Map(), logs = [], fail = (e) => { gone = e; for (const w of waiting.values()) w.no(e); waiting.clear(); }; p.on("error", fail); p.on("exit", () => fail(new Error("The browser of this workspace ended before BIMja was done."))); p.stdio[3].on("error", () => {});
  p.stdio[4].on("data", (d) => { buf = Buffer.concat([buf, d]); for (let i; (i = buf.indexOf(0)) >= 0; ) { const m = JSON.parse(buf.subarray(0, i).toString("utf8")); buf = buf.subarray(i + 1); const w = waiting.get(m.id); if (w) { waiting.delete(m.id); m.error ? w.no(new Error(m.error.message)) : w.ok(m.result); } else if (m.method === "Runtime.exceptionThrown") logs.push(`error: ${m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text}`); else if (m.method === "Runtime.consoleAPICalled" && /error|warning/.test(m.params.type)) logs.push(`${m.params.type}: ${m.params.args.map((x) => x.value ?? x.description).join(" ")}`); else if (m.method === "Log.entryAdded") logs.push(`${m.params.entry.level}: ${m.params.entry.text} ${m.params.entry.url || ""}`); } });
  const send = (method, params = {}, sessionId) => new Promise((ok, no) => { if (gone) return no(gone); const id = ++n; waiting.set(id, { ok, no }); p.stdio[3].write(`${JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) })}\0`); });
  const close = async () => { p.removeAllListeners("exit"); p.kill("SIGKILL"); await new Promise((r) => setTimeout(r, 100)); rmSync(dir, { recursive: true, force: true, maxRetries: 5 }); };
  try {
    const { targetId } = await send("Target.createTarget", { url: "about:blank" }), { sessionId } = await send("Target.attachToTarget", { targetId, flatten: true }), ask = (m, x) => send(m, x, sessionId); await ask("Runtime.enable"); await ask("Log.enable"); await ask("Page.enable"); await ask("Page.navigate", { url: pathToFileURL(file).href });
    const run = async (expression, more = {}) => { const r = await ask("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true, ...more }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description?.split("\n")[0] || r.exceptionDetails.text); return r.result.value; };
    return { run, ask, logs, close };
  } catch (e) { await close(); throw e; }
}
export async function inBrowser({ browser, page, before = [], steps, keepGoing, dryRun, waitMs = 90000 }) {
  const dir = mkdtempSync(join(tmpdir(), "bimja-page-")), file = join(dir, "BIMja.html"); writeFileSync(file, page); const until = Date.now() + waitMs, { run, close } = await openPage(browser, file);
  try {
    for (;;) { if (await run("!!(window.bimja && window.__bimjaInside)").catch(() => false)) break; if (Date.now() > until) throw new Error("The BIMja page did not start in this workspace's browser."); await new Promise((r) => setTimeout(r, 150)); }
    const problem = await run("window.__bimjaInside.ready"); if (problem) throw new Error(problem); for (const c of before) await run(`window.__bimjaInside.step(${JSON.stringify(c)})`);
    const out = [], rev = await run("window.__bimjaBus.rev");
    for (const c of steps) { const r = await run(`window.__bimjaInside.step(${JSON.stringify({ name: c.name, args: c.args, file: c.file, dryRun })})`); out.push({ name: c.name, ...r }); if (!r.ok && !keepGoing && !c.continue) break; }
    const now = await run("window.__bimjaBus.rev"), saved = now !== rev && !dryRun ? await run('window.bimja.run("save").then((r) => r.data)') : null;
    return { steps: out, rev: now, changed: !!saved, project: saved, name: await run('window.__bimjaBus.model.data.name || "BIMja project"') };
  } finally { await close(); rmSync(dir, { recursive: true, force: true }); }
}
