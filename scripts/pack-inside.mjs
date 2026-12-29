// Packs BIMja to run entirely inside a chat: one script with BIMja's engine and one HTML file with the whole app. No server, no
// connection, nothing to install; Node.js of the chat's own workspace runs the script (plugin/inside/bimja.mjs).
//   node scripts/pack-inside.mjs [--out <new folder>]     into dist-agent/inside/ (needs npm ci)
// scripts/pack-agent.mjs puts the result into bimjaagent.zip, the chat plugin without a server.
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os"; import { dirname, extname, join, resolve } from "node:path"; import { fileURLToPath } from "node:url"; import { MARK } from "../plugin/inside/page.mjs";
const REPO = fileURLToPath(new URL("..", import.meta.url)), VERSION = JSON.parse(readFileSync(join(REPO, "package.json"), "utf8")).version, TYPES = { ".png": "image/png", ".jpg": "image/jpeg", ".svg": "image/svg+xml" };
// The report BIMja writes is HTML too: its end tags are written so that nobody takes them for the page's own.
const uri = (f) => `data:${TYPES[extname(f)]};base64,${readFileSync(f).toString("base64")}`, inScript = (s) => s.replace(/<\/(script|body|head|html)/gi, "<\\/$1").replace(/<!--/g, "<\\!--");

/** The engine as one script, with the WebAssembly parts and pdf.js beside it. */
async function engine(out) {
  const { build } = await import("vite"), dir = join(out, "scripts"); mkdirSync(dir, { recursive: true });
  await build({ root: REPO, configFile: false, logLevel: "error", publicDir: false, plugins: [{ name: "bimja-pdf", enforce: "pre", transform(code, id) { if (/\/src\/docs\/pdfsheet\.js$/.test(id.replace(/\\/g, "/"))) { const c = code.replace('const name = "pdfjs-dist/legacy/build/pdf.mjs"', 'const name = new URL("./pdf/pdf.mjs", import.meta.url).href'); if (c === code) throw new Error("src/docs/pdfsheet.js changed: pdf.js is not found from the packed script"); return { code: c, map: null }; } } }], define: { "globalThis.__BIMJA_VERSION__": JSON.stringify(VERSION) }, resolve: { alias: [{ find: /^web-ifc$/, replacement: join(REPO, "node_modules", "web-ifc", "web-ifc-api-node.js") }] },
    ssr: { noExternal: true }, build: { ssr: join(REPO, "plugin", "inside", "bimja.mjs"), outDir: dir, emptyOutDir: false, target: "node20", minify: true, rolldownOptions: { output: { codeSplitting: false, entryFileNames: "bimja.mjs", banner: 'import{createRequire as __cr}from"node:module";import{fileURLToPath as __fu}from"node:url";import{dirname as __dn}from"node:path";const require=__cr(import.meta.url),__filename=__fu(import.meta.url),__dirname=__dn(__filename);' } } } });
  for (const [from, to] of [["manifold-3d/manifold.wasm"], ["web-ifc/web-ifc-node.wasm"], ["laz-perf/lib/node/laz-perf.wasm"]]) cpSync(join(REPO, "node_modules", from), join(dir, to || from.split("/").pop()));
  mkdirSync(join(dir, "pdf")); for (const f of ["pdf.min.mjs", "pdf.worker.min.mjs"]) cpSync(join(REPO, "node_modules", "pdfjs-dist", "legacy", "build", f), join(dir, "pdf", f.replace(".min", "")));
}
// Left out of the page: every way in which BIMja is worked from outside or speaks to an address. Here the chat works through files.
const OUT = {
  "agent-link.js": "export const installAgentLink = () => {};", "site-tools.js": "export const offerTools = async () => 0;", "agent-chat.js": "export const installAgentChat = () => ({ toggle() {} });", "server-ui.js": "export const installServerUI = () => {};", "status-ui.js": "export const installStatusUI = () => null;", "usage.js": "export const installUsage = async () => false;",
  "chatgpt-connect.js": 'export const DEFAULT_LINK = ""; export const mountChatgptConnect = (at) => { at.textContent = "This copy of BIMja runs inside a chat. The chat works on the project with files: save it here and give it back to the chat."; return { retry() {} }; };',
};
// The light page: for a preview that does not take a file of this size. It models, checks, documents and shows; what is named here is only in the full page.
const no = (what) => `throw new Error("${what} is not in this light page. It is in the full BIMja page.");`;
const LIGHT = [[/\/web-ifc\/web-ifc-api/, `export const none = 1; export class IfcAPI { constructor() { ${no("Opening an IFC")} } }`], [/\/src\/revit\/api-catalogue\.js$/, "export default {};"], [/\/src\/render\/backends\/quality\.js$/, `export const createQuality = async () => { ${no("The path-traced render")} };`], [/\/pdfjs-dist\//, `export const GlobalWorkerOptions = {}; export const getDocument = () => { ${no("Reading a PDF")} }; export default "";`]];
const light = { name: "bimja-light", enforce: "pre", load(id) { const p = id.replace(/\\/g, "/").split("?")[0]; return LIGHT.find(([r]) => r.test(p))?.[1]; } };
const REPLAY = 'window.__bimjaReplay = installReplay({ bus, view: $("#view"), toast, draw: (model) => { if (!model) return refreshAuthored(true); drawn = null; viewer.setAuthored(buildAuthored(model)); } });';
const forChat = { name: "bimja-for-chat", enforce: "pre",
  load(id) { const m = /\/src\/app\/([\w-]+\.js)$/.exec(id.replace(/\\/g, "/")); if (m && OUT[m[1]]) return OUT[m[1]]; },
  transform(code, id) { if (/\/src\/main\.js$/.test(id.replace(/\\/g, "/"))) { const at = "const plan = initPlan("; if (code.split(at).length !== 2) throw new Error("src/main.js changed: the replay has no place"); return { code: `${code.replace(at, () => `${REPLAY}\n${at}`)}\nimport * as chatFiles from "./app/agent-files.js"; window.__bimjaFiles = chatFiles; import { installReplay } from "../plugin/inside/replay.js";\n`, map: null }; } if (/\/src\/app\/session-ui\.js$/.test(id.replace(/\\/g, "/"))) return { code: code.replace("document.modelContext?.registerTool", "false"), map: null };
    const W = /new Worker\(new URL\("([^"]+)", ?import\.meta\.url\), ?\{ ?type: ?"module" ?\}\)/g; if (W.test(code) && !/node_modules/.test(id)) { let n = 0, top = ""; const c = code.replace(W, (_, f) => { top += `import InPage${n} from "${f}?worker&inline";\n`; return `new InPage${n++}()`; }); return { code: top + c, map: null }; } } }; // a worker is in the page too
/** The app as one HTML file: script, style, pictures and WebAssembly are in it, and it asks for nothing outside itself. */
async function page(out, small = false) {
  const { build } = await import("vite"), tmp = mkdtempSync(join(tmpdir(), "bimja-page-"));
  try {
    await build({ root: REPO, configFile: join(REPO, "vite.config.js"), logLevel: "error", plugins: small ? [forChat, light] : [forChat], publicDir: false, worker: { format: "iife" }, build: { outDir: tmp, emptyOutDir: true, minify: true, cssCodeSplit: false, assetsInlineLimit: () => true, modulePreload: false, rolldownOptions: { output: { codeSplitting: false } } } });
    let html = readFileSync(join(tmp, "index.html"), "utf8"); const wasm = small ? "" : readFileSync(join(REPO, "public", "wasm", "web-ifc.wasm")).toString("base64");
    html = html.replace('<html lang="en">', '<html lang="en" data-package="chat">').replace(/<link rel="(manifest|icon|apple-touch-icon)"[^>]*>\s*/g, "").replace(/<meta property="og:image"[^>]*>\s*/, "").replace(/(src|href)="\.\/((?:brand|icons)\/[^"]+)"/g, (_, a, f) => `${a}="${uri(join(REPO, "public", f))}"`).replace(/\.\/(terms|privacy)\.html/g, "https://2026bimjaairevouluton.github.io/BIMja-Digital_Delivery-Platfrom/$1.html");
    const css = [], js = []; html = html.replace(/<link rel="stylesheet"[^>]*href="\.\/([^"]+)"[^>]*>/g, (_, f) => { css.push(readFileSync(join(tmp, f), "utf8")); return ""; }).replace(/<script type="module"[^>]*src="\.\/([^"]+)"[^>]*><\/script>/g, (_, f) => { js.push(readFileSync(join(tmp, f), "utf8")); return ""; });
    if (js.length !== 1 || css.length !== 1) throw new Error(`The page has ${js.length} scripts and ${css.length} style sheets, one of each was expected: ${readdirSync(join(tmp, "assets"))}`);
    const first = readFileSync(join(REPO, "plugin", "inside", "page-first.js"), "utf8"), last = readFileSync(join(REPO, "plugin", "inside", "page-last.js"), "utf8");
    html = html.replace(/<script>\s*\/\/ If the page's own style[\s\S]*?<\/script>/, () => `<script>${inScript(first)}</script>`); if (!html.includes("__bimjaWasm")) throw new Error("index.html changed: the first script was not found");
    html = html.replace("</head>", () => `<style>${css[0].replace(/<\/style/gi, "<\\/style")}</style>\n</head>`).replace("</body>", () => `${MARK}\n<script type="application/octet-stream" id="bimja-wasm">${wasm}</script>\n<script type="module">${inScript(js[0])}</script>\n<script type="module">${inScript(last)}</script>\n</body>`);
    const left = [...html.replace(/<script[\s\S]*?<\/script>/g, "").matchAll(/(?:src|href)="(\.\/[^"]+)"/g)].map((m) => m[1]).filter((x) => x !== "./"); for (const w of ["modelContext", "bimja_batch", "modelcontextprotocol"]) if (html.includes(w)) throw new Error(`The page still holds "${w}"`); if (left.length) throw new Error(`The page still asks for ${left.join(", ")}`);
    mkdirSync(join(out, "assets"), { recursive: true }); writeFileSync(join(out, "assets", small ? "BIMja-light.html" : "BIMja.html"), html);
    if (!small) cpSync(join(tmp, "licenses", "third-party.txt"), join(out, "third-party.txt"));
  } finally { rmSync(tmp, { recursive: true, force: true }); }
}
export async function packInside(out = join(REPO, "dist-agent", "inside")) {
  rmSync(out, { recursive: true, force: true }); mkdirSync(out, { recursive: true }); await engine(out); await page(out); await page(out, true); cpSync(join(REPO, "NOTICE"), join(out, "NOTICE")); cpSync(join(REPO, "public", "licenses"), join(out, "licenses"), { recursive: true }); return out;
}
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) { const i = process.argv.indexOf("--out"), out = await packInside(i > 0 ? resolve(process.argv[i + 1]) : undefined); for (const f of readdirSync(out, { recursive: true })) { const s = statSync(join(out, f)); if (s.isFile()) console.log(`${f}  ${(s.size / 1048576).toFixed(2)} MB`); } }
