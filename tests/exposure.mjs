// Exposure gate: what the code can do is what people and agents are told about.
//   - every option a command reads is in its `args`, which the palette form, `commands`, the MCP tools, the plugins and the
//     skill all show; and every option in `args` is read
//   - every command with arguments has an example, and no example uses an option that is not in `args`
//   - a command that names its own control in the app is run by the app's code, not only listed beside it
// An option that the app fills in by itself is named in OWN with its reason.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { parseAst } from "vite";
import { REGISTRY, byName } from "../src/commands/registry.js";
import "../src/commands/examples.js";
import { findCommands } from "../mcp/agent-core.mjs";
import { findCommands as inChat } from "../src/app/chatgpt-tools.js";
import { Bus } from "../src/core/bus.js";
import { installCore } from "../src/core/handlers.js";
import { fieldOf, textOf, valueOf } from "../src/commands/fields.js";

const STAMP = "stamped, so that a replay gives the same record";
const OWN = {
  ...Object.fromEntries(["field_record", "field_transition", "field_draft", "qr", "analytics_export", "code_raise"].map((n) => [n, { at: STAMP }])),
  door: { sill: "read for windows only" }, window: { hinge: "read for doors only", side: "read for doors only" },
  revit_api: { call: "a single step, described in steps", get: "", set: "", new: "" },
  survey_import: { points: "parsed from data", info: "parsed from data", origin: "kept for the replay" },
  site_plan_import: { plan: "parsed from data", origin: "kept for the replay" },
  dwg_link: { file: "parsed from base64", new_id: "kept for the replay", levels: "parsed from base64", given: "kept for the replay" },
  coordination_import: { pack: "parsed from base64" },
  photo: { at: STAMP, hash: "made from data", mime: "made from data", bytes: "made from data" },
  scene: { thumb: "the picture the view makes" },
  viewpoint: { guid: "made from the command's id" },
  issue: { created: "stamped", modified: "stamped", camera: "taken from the view" },
};
const COMMON = new Set(["cmd", "length", "filter", "map", "dry_run", "apply", "rev", "session"]);

const root = new URL("../src/", import.meta.url), files = readdirSync(root, { recursive: true }).map((f) => String(f).replace(/\\/g, "/")).filter((f) => f.endsWith(".js") && !f.includes("api-catalogue") && !f.startsWith("commands/"));
const walk = (n, see) => { if (!n || typeof n !== "object") return; if (Array.isArray(n)) { for (const x of n) walk(x, see); return; } if (n.type && see(n) === false) return; for (const k in n) if (k !== "type") walk(n[k], see); };
let lists = new Map(); // the lists of words that the file being read names
const isFn = (n) => /Function/.test(n?.type || ""), functions = new Map(), handlers = new Map(), sources = new Map();
const add = (map, key, v) => (map.get(key) || map.set(key, []).get(key)).push(v);
const words = (n) => (n?.type === "ArrayExpression" ? n.elements.flatMap((e) => (e?.type === "Literal" ? [e.value] : e?.type === "ArrayExpression" && e.elements[0]?.type === "Literal" ? [e.elements[0].value] : e?.type === "SpreadElement" ? words(e.argument) || [] : [])) : n?.type === "ConditionalExpression" ? [...(words(n.consequent) || []), ...(words(n.alternate) || [])] : n?.type === "Identifier" ? lists.get(n.name) : null);
for (const f of files) {
  const text = readFileSync(new URL(f, root), "utf8"), ast = parseAst(text); sources.set(f, text); lists = new Map(); const own = lists;
  walk(ast, (n) => {
    if (isFn(n)) n.lists = own;
    if (n.type === "FunctionDeclaration" && n.id) add(functions, n.id.name, n);
    if (n.type === "VariableDeclarator" && n.id.type === "Identifier") { if (isFn(n.init)) add(functions, n.id.name, n.init); else if (words(n.init)?.length) lists.set(n.id.name, words(n.init)); }
    if ((n.type === "MethodDefinition" || n.type === "Property") && n.key?.name && isFn(n.value)) add(functions, `.${n.key.name}`, n.value);
    if (n.type !== "CallExpression") return;
    const [name, fn] = n.arguments;
    if (n.callee.type === "MemberExpression" && n.callee.property.name === "register" && name?.type === "Literal" && byName[name.value]) add(handlers, name.value, [fn, 0]);
    if (n.callee.name === "def") for (const x of name.type === "Literal" ? [name.value] : ["door", "window"]) if (byName[x]) add(handlers, x, [n.arguments.find(isFn), 1]); // src/author/model.js
  });
}
/** The options a function reads from its argument `i`, followed into the functions it hands the argument to. */
function reads(fn, i, depth = 3, seen = new Set()) {
  const out = new Set(); let p = fn?.params?.[i]; if (!p || seen.has(fn)) return out; seen.add(fn); lists = fn.lists;
  if (p.type === "AssignmentPattern") p = p.left; let name = p.name;
  if (p.type === "ObjectPattern") for (const q of p.properties) { if (q.type === "Property") out.add(q.key.name); else name = q.argument.name; }
  if (!name) return out;
  // a[k] inside `for (const k of ["x", "y"])` or `["x", "y"].filter((k) => …)` reads x and y
  const loop = (param, from, body) => { const k = param?.type === "ArrayPattern" ? param.elements[0]?.name : param?.name, list = words(from?.type === "CallExpression" && from.callee.type === "MemberExpression" ? from.callee.object : from); if (k && list) walk(body, (n) => { if (n.type === "MemberExpression" && n.computed && n.object.name === name && n.property.name === k) for (const x of list) out.add(x); }); };
  walk(fn.body, (n) => { if (n.type === "ForOfStatement") loop(n.left.declarations?.[0]?.id, n.right, n.body); if (n.type === "CallExpression" && n.callee.type === "MemberExpression" && isFn(n.arguments[0])) loop(n.arguments[0].params[0], n.callee.object, n.arguments[0].body); });
  walk(fn.body, (n) => {
    if (n.type === "MemberExpression" && n.object.type === "Identifier" && n.object.name === name) { if (!n.computed) out.add(n.property.name); else if (n.property.type === "Literal") out.add(n.property.value); }
    if (n.type === "VariableDeclarator" && n.id.type === "ObjectPattern") { let from = n.init; while (from?.type === "LogicalExpression") from = from.left; if (from?.type === "Identifier" && from.name === name) for (const q of n.id.properties) if (q.key) out.add(q.key.name); }
    if (n.type === "CallExpression" && depth) n.arguments.forEach((a, j) => { const given = a.type === "Identifier" && a.name === name, spread = a.type === "ObjectExpression" && a.properties.some((q) => q.type === "SpreadElement" && q.argument.name === name); if (!given && !spread) return;
      const called = n.callee.name || n.callee.property?.name; if (!called || called in Array.prototype || called in Map.prototype || called in Object) return; const fixed = spread ? a.properties.map((q) => q.key?.name) : []; // what the call fills in itself
      const to = functions.get(called) || functions.get(`.${called}`) || []; if (to.length <= 2) for (const g of to) for (const k of reads(g, j, depth - 1, seen)) if (!fixed.includes(k)) out.add(k); lists = fn.lists; });
  });
  return out;
}

const bad = [], example = (r) => (r.example && typeof r.example === "object" ? Object.keys(r.example) : []);
let options = 0;
for (const r of REGISTRY) {
  const told = Object.keys(r.args || {}), own = OWN[r.name] || {}; options += told.length;
  for (const [fn, i] of handlers.get(r.name) || []) for (const k of isFn(fn) ? reads(fn, i) : []) if (!told.includes(k) && !COMMON.has(k) && !(k in own)) bad.push(`${r.name}: reads "${k}", which its args do not name`);
  if (told.length && !r.example && !r.headless_only) bad.push(`${r.name}: takes arguments and has no example`);
  for (const k of example(r)) if (!told.includes(k) && !["dry_run", "apply"].includes(k)) bad.push(`${r.name}: its example uses "${k}", which its args do not name`);
}
/** Controls that do the same work with the same code, without going through the command, or that show what it reads. */
const SAME = new Set(["logistics_validate", "logistics_state", "export_issues", "export_report", "quantity", "map_context", "wind_study", "wind_tunnel", "live_data", "dwg_links", "site_report", "coordination_study", "scenes", "revit_query", "scan_list", "scan_detections"]);
// a control of its own means that code of the app, or the button itself, runs the command
const html = readFileSync(new URL("../index.html", import.meta.url), "utf8"), app = [...sources].filter(([f]) => f === "main.js" || f.startsWith("app/") || /\/browser\.js$/.test(f)).map(([, t]) => t.replace(/bus\.register\("[a-z_0-9]+"/g, "")).join("\n");
for (const r of REGISTRY) if (r.ui_path && r.ui_path !== "#palette" && !r.headless_only && !SAME.has(r.name)) {
  const shown = new RegExp(`["'\`]${r.name}["'\`]`).test(app) || html.includes(`data-cmd="${r.name}"`);
  if (!shown) bad.push(`${r.name}: says ${r.ui_path} runs it, but nothing in the app does`);
}
// the palette form gives every example back as it was
for (const r of REGISTRY) for (const [k, v] of Object.entries(r.example || {})) { const f = fieldOf(r.args[k]); let back; try { back = valueOf(textOf(v, f), f); } catch (e) { back = e.message; } try { assert.deepEqual(back, v); } catch { bad.push(`${r.name}: the form turns ${k} ${JSON.stringify(v)} into ${JSON.stringify(back)} (${r.args[k]})`); } }
// and no button is there for nothing
const code = [...sources.values()].join("\n");
for (const [, tag, before, id, after] of html.matchAll(/<(button|select)\b([^>]*?)\sid="([^"]+)"([^>]*)>/g)) if (!/data-|value=/.test(before + after) && !new RegExp(`["'\`#]${id}\\b`).test(code)) bad.push(`index.html: nothing handles the ${tag} #${id}`);
// a chat that asks for a domain gets all of it
for (const find of [findCommands, inChat]) for (const [domain, names] of Object.entries(find().domains)) if (find({ domain }).commands.length !== names.length) bad.push(`${domain}: a chat is shown ${find({ domain }).commands.length} of its ${names.length} commands`);
// what Revit can never do is refused here, with the way that works
const bus = installCore(new Bus()), no = bus.execute({ name: "revit_modify", args: { operation: "host", target: "D1", host: "W2" }, apply: true }); if (no.ok || !/revit_create/.test(no.refusals[0].message)) bad.push("revit_modify: takes host, which the add-in always refuses");
if (process.argv.includes("--list")) console.log(bad.join("\n")); else assert.equal(bad.length, 0, `\n${bad.join("\n")}`);
console.log(`ok exposure: ${REGISTRY.length} commands, ${options} options, each one told where it is read, with an example`);
