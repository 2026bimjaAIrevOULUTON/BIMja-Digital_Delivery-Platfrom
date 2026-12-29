// How BIMja opens one of its pages on this computer. In the default browser, always: projects are kept in that browser, so
// another browser would show none of them. In the Windows package, when the default browser is Edge or Chrome, the page opens as
// a window of its own, without tabs and address bar (that browser's --app switch, same profile, same projects).
import { spawn, spawnSync } from "node:child_process";
import { existsSync } from "node:fs";

const query = (key, name) => { const r = spawnSync("reg", ["query", key, ...(name ? ["/v", name] : ["/ve"])], { encoding: "utf8", windowsHide: true, timeout: 3000 }); return (r.status === 0 && /REG_(?:EXPAND_)?SZ\s+(.+?)\s*$/m.exec(r.stdout)?.[1]) || ""; };
/** The program of the default browser when it is Edge or Chrome, else "". `ask`: reads one registry value (for tests). */
export function appBrowser({ ask = query, exists = existsSync } = {}) {
  const id = ask("HKCU\\Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\http\\UserChoice", "ProgId"), exe = /^MSEdgeHTM/i.test(id) ? "msedge.exe" : /^ChromeHTML/i.test(id) ? "chrome.exe" : "";
  if (!exe) return ""; for (const root of ["HKCU", "HKLM"]) { const p = ask(`${root}\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\${exe}`).replace(/^"|"$/g, ""); if (p && exists(p)) return p; }
  return "";
}
/** The command that opens `url`: [program, arguments]. `own`: as a window of its own where that can be done. */
export function openCommand(url, { own = false, platform = process.platform, env = process.env, find = appBrowser } = {}) {
  if (env.BIMJA_BROWSER) return [env.BIMJA_BROWSER, [url]];
  if (platform === "win32") { const app = own ? find() : ""; return app ? [app, [`--app=${url}`]] : ["cmd", ["/c", "start", "", url]]; }
  return platform === "darwin" ? ["open", [url]] : ["xdg-open", [url]];
}
export function openPage(url, { own = false, log = () => {} } = {}) {
  const [cmd, args] = openCommand(url, { own });
  try { spawn(cmd, args, { stdio: "ignore", detached: true }).on("error", (e) => log(`could not open a browser: ${e.message}`)).unref(); } catch (e) { log(`could not open a browser: ${e.message}`); }
}
