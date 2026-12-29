#!/usr/bin/env node
// Changes the address of this repository everywhere: links, downloads, the live app, the add-ins and the plugin files.
//   node scripts/set-address.mjs            checks that every file names the address in package.json
//   node scripts/set-address.mjs NEW-NAME   moves everything to that repository name (same owner)
// The name in package.json ("repository") is the one that counts; tests/address.mjs keeps the rest in step with it.
// The live app's address follows the name: https://<owner in small letters>.github.io/<name>/
import { execFileSync } from "node:child_process";
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const ROOT = fileURLToPath(new URL("..", import.meta.url));
const KEEP = "earlier-name"; // a line with this word names an earlier address on purpose
const pkg = () => JSON.parse(readFileSync(join(ROOT, "package.json"), "utf8"));
export const address = () => { const [, owner, name] = pkg().repository.url.match(/github\.com\/([^/]+)\/([\w.-]+?)(?:\.git)?$/); return { owner, name, repo: `https://github.com/${owner}/${name}`, app: `https://${owner.toLowerCase()}.github.io/${name}/` }; };
const files = () => execFileSync("git", ["ls-files", "-z"], { cwd: ROOT, encoding: "utf8", maxBuffer: 1e8 }).split("\0").filter((f) => f && !/\.(png|jpe?g|ico|gif|woff2?|ttf|zip|mcpb|dwg|wasm|glb|e57|laz|las|bin)$/i.test(f));
const read = (f) => { try { const s = readFileSync(join(ROOT, f), "utf8"); return s.includes("\0") ? null : s; } catch { return null; } };

/** Links to a repository or live app of this owner that are not the one in package.json: [{file, line, found}]. */
export function strays() {
  const { owner, name } = address(), out = []; const re = new RegExp(`(?:github\\.com/|githubusercontent\\.com/|marketplace add |repo \`)${owner}/([\\w.-]*[\\w-])|${owner}\\.github\\.io/([\\w.-]*[\\w-])`, "gi");
  for (const f of files()) { const s = read(f); if (s == null || !s.toLowerCase().includes(owner.toLowerCase())) continue;
    s.split("\n").forEach((l, i) => { if (l.includes(KEEP)) return; for (const m of l.matchAll(re)) { const n = (m[1] || m[2]).replace(/\.git$/, ""); if (n !== name && !OTHERS.has(n)) out.push({ file: f, line: i + 1, found: m[0] }); } }); }
  return out;
}
const OTHERS = new Set(["BIMja-Rendering-And-viz-platform-"]); // this owner's other repositories that may be linked

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const to = process.argv[2], from = address().name;
  if (to) {
    if (!/^[A-Za-z0-9][\w.-]{2,99}$/.test(to)) { console.error("give the repository's name, without the owner"); process.exit(2); }
    const word = new RegExp(`(?<![\\w-])${from.replace(/[.\-]/g, "\\$&")}(?![\\w-])`, "g"); let n = 0;
    for (const f of files()) { const s = read(f); if (s == null || !s.includes(from)) continue; const t = s.split("\n").map((l) => (l.includes(KEEP) ? l : l.replace(word, to))).join("\n"); if (t !== s) { writeFileSync(join(ROOT, f), t); n++; } }
    execFileSync(process.execPath, [join(ROOT, "scripts", "pack-plugin.mjs")], { stdio: "inherit" }); console.log(`${from} -> ${to}: ${n} files`);
  }
  const left = strays(); for (const x of left) console.error(`${x.file}:${x.line}  ${x.found}`); console.log(left.length ? `${left.length} links name another address` : `every link names ${address().repo} and ${address().app}`); process.exit(left.length ? 1 : 0);
}
