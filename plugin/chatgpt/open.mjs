// Opens BIMja on this PC from its icon (Start menu, desktop) or BIMja.cmd: starts the app's local server unseen when it does
// not run yet, opens the window, and ends. The server stays for as long as a BIMja window or a chat uses it (connect.mjs).
// Nothing here needs the internet.
import { spawnSync } from "node:child_process";
import { openPage } from "../../mcp/window.mjs";
import { ensureStart, packed } from "./local.mjs";

const at = await ensureStart({ keeper: 0 });
if (at) openPage(at.app, { own: packed() });
else {
  const why = "BIMja did not start. Restart the PC and try again. If it still does not start, run INSTALL-BIMJA.cmd again."; console.error(why);
  if (process.platform === "win32" && !process.env.BIMJA_BROWSER) spawnSync("powershell", ["-NoProfile", "-Command", `Add-Type -AssemblyName System.Windows.Forms; [void][Windows.Forms.MessageBox]::Show('${why}', 'BIMja')`], { windowsHide: true });
  process.exit(1);
}
