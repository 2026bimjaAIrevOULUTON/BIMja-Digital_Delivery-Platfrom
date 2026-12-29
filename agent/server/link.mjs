// Reaches the apps whose Agent Control is on: finds their link files and talks to their named pipe (agent/core/Link.cs).
import { existsSync, mkdirSync, readFileSync, readdirSync, unlinkSync } from "node:fs";
import net from "node:net";
import { homedir, tmpdir } from "node:os";
import { join } from "node:path";
import { appName } from "./tasks.mjs";

export const dataDir = () => process.env.BIMJA_AGENT_DATA || (process.platform === "win32" ? join(process.env.LOCALAPPDATA || join(homedir(), "AppData", "Local"), "BIMja", "agent") : join(process.env.XDG_DATA_HOME || join(homedir(), ".local", "share"), "BIMja", "agent"));
export const settings = () => { try { return JSON.parse(readFileSync(join(dataDir(), "settings.json"), "utf8")); } catch { return {}; } };
/** Where the add-ins keep the person's files. They write it down when an app starts, and the installer does before that: Documents can be in OneDrive or on a network folder. */
export const filesDir = () => { let told = ""; try { told = readFileSync(join(dataDir(), "files.txt"), "utf8").replace(/^\uFEFF/, "").trim(); } catch { /* no app has started yet */ } return process.env.BIMJA_AGENT_FILES || settings().files || told || installed().files || join(homedir(), "Documents", "BIMja"); };
export const installed = () => { try { return JSON.parse(readFileSync(join(dataDir(), "install.json"), "utf8").replace(/^\uFEFF/, "")); } catch { return {}; } };
export const made = (d) => { mkdirSync(d, { recursive: true }); return d; };

const alive = (pid) => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === "EPERM"; } };
/** The apps that can be reached now. Files of apps that have closed are taken away. */
export function links() {
  const dir = join(dataDir(), "links"); if (!existsSync(dir)) return [];
  return readdirSync(dir).filter((f) => f.endsWith(".json")).flatMap((f) => {
    let l; try { l = JSON.parse(readFileSync(join(dir, f), "utf8")); } catch { return []; }
    if (!Number.isInteger(l.pid) || !/^[A-Za-z0-9-]+$/.test(l.pipe || "") || typeof l.key !== "string") return [];
    if (!alive(l.pid)) { try { unlinkSync(join(dir, f)); } catch { /* another server did */ } return []; }
    return [l];
  });
}
const address = (pipe) => (process.platform === "win32" ? `\\\\.\\pipe\\${pipe}` : join(tmpdir(), `CoreFxPipe_${pipe}`)); // where .NET puts its pipes

export class NotConnected extends Error {}
/** The one app meant: by name, and by process number when it is open twice. */
export function pick(app, pid) {
  const on = links().filter((l) => l.app === app && (!pid || l.pid === pid));
  if (!on.length) throw new NotConnected(`${appName(app)} is not connected. The person opens ${appName(app)} with a file and presses Agent Control on its BIMja tab, then Turn on. Without that, write a task file instead (bimja_save_task): they open it there with Task Run.`);
  if (on.length > 1) throw new Error(`${appName(app)} is open ${on.length} times. Say which with "pid": ${on.map((l) => `${l.pid} (${l.document || "no file"})`).join(", ")}.`);
  return on[0];
}

/** One request to an app. For a moment after another chat connected there can be no free place on the pipe: tried again for 1.5 s. */
export async function ask(link, method, params = {}, how = {}) {
  for (let i = 0; ; i++) try { return await once(link, method, params, how); } catch (e) { if (!["ENOENT", "ECONNREFUSED", "EBUSY", "EAGAIN"].includes(e.code)) throw e; if (i === 6 || !links().some((l) => l.key === link.key)) throw new NotConnected(`Agent Control in ${appName(link.app)} was turned off just now.`); await new Promise((r) => setTimeout(r, 250)); }
}
function once(link, method, params, { timeout = 60000, client = "" }) {
  return new Promise((ok, no) => {
    const s = net.connect(address(link.pipe)); let text = "", over = false;
    const end = (f, v) => { if (over) return; over = true; clearTimeout(t); s.destroy(); f(v); };
    const t = setTimeout(() => end(no, new Error(`${appName(link.app)} did not answer in ${Math.round(timeout / 1000)} seconds.`)), timeout);
    s.setEncoding("utf8"); s.on("connect", () => s.write(JSON.stringify({ id: 1, key: link.key, method, params: { ...params, client } }) + "\n"));
    s.on("data", (d) => { text += d; const n = text.indexOf("\n"); if (n < 0) return; try { const m = JSON.parse(text.slice(0, n)); m.error ? end(no, new Error(m.error)) : end(ok, m.result); } catch { end(no, new Error(`${appName(link.app)} gave an answer BIMja could not read.`)); } });
    s.on("error", (e) => end(no, e)); s.on("close", () => end(no, new Error(`${appName(link.app)} ended the connection.`)));
  });
}
