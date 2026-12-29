// Writes the BIMja app as a folder that runs on a PC with no internet and nothing installed but Node.js: the part of the
// Windows package that is BIMja itself (scripts/pack-agent.mjs puts it into the package as "app", next to the add-ins, the
// one server for the chats, Node.js and OpenAI's tunnel-client).
//   node scripts/pack-app.mjs --out <new folder> [--dist <built app>]
// What goes in: the built app (dist, built here unless --dist names one), its local server and its part of the chat server
// (plugin/chatgpt, mcp, src and the few packages they load), and the licences.
// What stays out: a tunnel key, a tunnel ID, settings of this PC (~/.bimja), projects, and the companion that runs a coding
// agent inside BIMja (mcp/bimja-agent.mjs): in the package a chat does the thinking, and BIMja starts no agent and asks no AI.
import { execFileSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { basename, dirname, isAbsolute, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const REPO = fileURLToPath(new URL("..", import.meta.url));
/** Marks the packaged copy of the page: no Agent button (its companion is not in the package) and a copy kept in the browser by itself. */
export function markPage(html) { const out = html.replace(/<html lang="en">/, '<html lang="en" data-package="windows">'); if (out === html) throw new Error("index.html has no <html lang=\"en\"> to mark"); return out; }

/** Writes the folder `out` (new or empty). `dist`: the built app; built here when none is named. Returns the folder. */
export function packApp(out, { dist } = {}) {
  const OUT = resolve(out); if (existsSync(OUT) && readdirSync(OUT).length) throw new Error(`${OUT} is not empty. Name a new folder.`);
  if (!dist) { console.log("Building the app…"); execFileSync(process.execPath, [join(REPO, "node_modules", "vite", "bin", "vite.js"), "build"], { cwd: REPO, stdio: "inherit" }); dist = join(REPO, "dist"); }
  if (!existsSync(join(dist, "index.html"))) throw new Error(`${dist} has no index.html.`);
  mkdirSync(OUT, { recursive: true });
  const copy = (from, to, filter) => cpSync(from, join(OUT, to), { recursive: true, filter });
  copy(resolve(dist), "dist"); writeFileSync(join(OUT, "dist", "index.html"), markPage(readFileSync(join(dist, "index.html"), "utf8")));
  for (const f of ["gateway.mjs", "connect.mjs", "local.mjs", "open.mjs", "win-proxy.mjs", "ADMIN-REQUEST.txt"]) copy(join(REPO, "plugin", "chatgpt", f), join("plugin", "chatgpt", f));
  copy(join(REPO, "mcp"), "mcp", (f) => basename(f) !== "bimja-agent.mjs"); copy(join(REPO, "src"), "src");
  // The npm packages the server loads at start: found by following its static imports, then each package's own dependencies.
  const seen = new Set(), wanted = new Set(["ws"]); // ws is loaded with import()
  (function follow(file) {
    if (seen.has(file)) return; seen.add(file);
    for (const m of readFileSync(file, "utf8").matchAll(/^\s*(?:import|export)\s(?:[^"'`;]*?\sfrom\s*)?["']([^"']+)["']/gm)) {
      const x = m[1]; if (x.startsWith("node:")) continue;
      if (x.startsWith(".")) { const t = resolve(dirname(file), x); if (existsSync(t)) follow(t); } else wanted.add(x.startsWith("@") ? x.split("/").slice(0, 2).join("/") : x.split("/")[0]);
    }
  })(join(REPO, "mcp", "bimja-mcp.mjs"));
  const packed = new Set(), extra = join("node_modules", "three", "examples"); // three's examples (11 MB) are for pages; the server loads none
  for (const n of wanted) (function take(name) {
    if (packed.has(name)) return; const dir = join(REPO, "node_modules", name); if (!existsSync(dir)) throw new Error(`node_modules/${name} is missing: run npm ci first.`);
    packed.add(name); copy(dir, join("node_modules", name), (f) => !f.endsWith(".map") && !relative(REPO, f).startsWith(extra));
    for (const d of Object.keys(JSON.parse(readFileSync(join(dir, "package.json"), "utf8")).dependencies || {})) take(d);
  })(n);
  for (const f of ["LICENSE", "NOTICE", "licenses"]) copy(join(REPO, f), f);
  const pkg = JSON.parse(readFileSync(join(REPO, "package.json"), "utf8"));
  writeFileSync(join(OUT, "package.json"), JSON.stringify({ name: pkg.name, version: pkg.version, private: true, type: "module" }, null, 1));
  return OUT;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const val = (k) => { const i = process.argv.indexOf(k); return i < 0 ? "" : process.argv[i + 1] || ""; }, fail = (m) => { console.error(m); process.exit(1); };
  const out = val("--out"); if (!out) fail("Name the folder to write: --out <new folder>");
  const rel = relative(REPO, resolve(out)); if (!rel.startsWith("..") && !isAbsolute(rel)) fail("The folder must be outside the repository."); // on Windows a folder on another drive has no relative path: it is outside
  try { console.log(`Written: ${packApp(out, { dist: val("--dist") || undefined })}`); } catch (e) { fail(e.message); }
}
