// The Windows package as it is installed, without the add-ins and the two programs of others: the app (scripts/pack-app.mjs), the
// one server for the chats and the plugin's marketplace (scripts/pack-agent.mjs). A stand-in page takes the place of the built app.
import { cpSync, mkdirSync, writeFileSync } from "node:fs"; import { dirname, join } from "node:path"; import { fileURLToPath } from "node:url";
import { packApp } from "../../scripts/pack-app.mjs"; import { shopFiles } from "../../scripts/pack-agent.mjs";
const REPO = fileURLToPath(new URL("../..", import.meta.url));
export function layPackage(root, { dist } = {}) {
  if (!dist) { dist = `${root}-dist`; mkdirSync(dist, { recursive: true }); writeFileSync(join(dist, "index.html"), '<!doctype html><html lang="en"><title>BIMja: stand-in app</title>'); writeFileSync(join(dist, "version.txt"), "version 0\nsha stand-in\n"); }
  mkdirSync(root, { recursive: true }); packApp(join(root, "app"), { dist });
  cpSync(join(REPO, "agent", "server"), join(root, "server"), { recursive: true }); cpSync(join(REPO, "agent", "actions"), join(root, "actions"), { recursive: true }); cpSync(join(REPO, "agent", "web"), join(root, "web"), { recursive: true }); cpSync(join(REPO, "plugin", "chatgpt", "ADMIN-REQUEST.txt"), join(root, "ADMIN-REQUEST.txt"));
  for (const f of shopFiles()) { const to = join(root, "chatgpt", f.name); mkdirSync(dirname(to), { recursive: true }); writeFileSync(to, f.data); }
  return root;
}
