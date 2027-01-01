#!/usr/bin/env node
// BIMja inside a chat: all of BIMja's own commands as one script that the chat runs in its own workspace, with files in and files
// out. Nothing is started that stays, nothing listens, no address is contacted. scripts/pack-inside.mjs bundles this file with
// BIMja's engine into skills/bimja/scripts/bimja.mjs of the chat plugin. How a chat uses it: agent/plugin/inside/SKILL.md.
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs";
import { basename, dirname, isAbsolute, join, relative, resolve } from "node:path"; import { fileURLToPath } from "node:url"; import { totalmem } from "node:os";
import "../../src/commands/examples.js"; import { Bus } from "../../src/core/bus.js"; import { installCore } from "../../src/core/handlers.js"; import { loadKernel } from "../../src/author/kernel.js"; import { REGISTRY } from "../../src/commands/registry.js";
import { OPENS, extOf, refuseFile, splitFiles } from "../../src/commands/files.js"; import { fileArgs, filed } from "../../src/app/agent-files.js";
import { openIfc } from "./open-ifc.mjs"; import { moving, parts, picture } from "./picture.mjs"; import { preview } from "./preview.mjs"; import { follow, frames, states } from "./story.mjs"; import { Model } from "../../src/author/model.js"; import { findBrowser, inBrowser } from "./browser.mjs"; import { withProject } from "./page.mjs";

const warn = console.warn; console.warn = (...a) => { if (!/napi-rs|polyfill/.test(String(a[0]))) warn(...a); }; // pdf.js asks for a drawing library; only text and lines are read here
const HERE = dirname(fileURLToPath(import.meta.url)), PAGE = join(HERE, "..", "assets", "BIMja.html"), LIGHT = join(HERE, "..", "assets", "BIMja-light.html"), VERSION = globalThis.__BIMJA_VERSION__ || "dev";
const HELP = `BIMja ${VERSION}, run by a chat in its own workspace. Lengths are millimetres.
  node bimja.mjs check                     what works here: Node.js, memory, geometry, IFC, browser
  node bimja.mjs find [words]              commands that fit the words, with arguments and an example; without words: all names
  node bimja.mjs run <plan.json | JSON | ->   runs commands in order: [{"name": "wall", "args": {…}}, {"name": "load", "file": "tower.ifc"}]
  node bimja.mjs app [--light]             the BIMja app as one HTML file with this project in it (--light: a third of the size, without opening IFC and PDF)
  node bimja.mjs picture [--from sw|se|nw|ne|top|n|s|e|w|plan] [--level "Level 1"]   a picture of the model (PNG); plan: a floor plan
  node bimja.mjs preview                   a small 3D page for the conversation itself, with play, pause and step (under 1 MB)
  node bimja.mjs replay                    how the model was built, as one moving picture (PNG)
  node bimja.mjs drawings [--formats pdf,svg,dxf]   every sheet in the drawing register
  node bimja.mjs undo                      back to the project before the last run that changed it
  A run that changes the model also makes a picture and a preview of it, and says how to show them ("show"); --no-show leaves them out.
  --folder <dir>  where the project and the files are kept (default: ${"/mnt/data/BIMja"} in a chat's workspace, else ./BIMja)
  --keep-going    a refusal does not stop the run        --dry-run   says what would change, changes nothing`;

const argv = process.argv.slice(2), FLAGS = new Set(["keep-going", "dry-run", "no-browser", "light", "help", "no-show"]), opts = {}, words = [];
for (let i = 0; i < argv.length; i++) { const m = /^--([\w-]+)$/.exec(argv[i]); if (!m) words.push(argv[i]); else opts[m[1]] = FLAGS.has(m[1]) ? true : argv[++i]; }
const [action = "help", ...rest] = words, writable = (d) => { try { return statSync(d).isDirectory(); } catch { return false; } };
const FOLDER = resolve(opts.folder || process.env.BIMJA_FOLDER || (writable("/mnt/data") ? "/mnt/data/BIMja" : "BIMja")), PROJECT = join(FOLDER, "project.bimja.json"), EARLIER = join(FOLDER, "earlier"), OPEN = join(FOLDER, "open-ifc.json");
const CHAT = FOLDER === resolve("/mnt/data/BIMja"), FILES = CHAT ? resolve("/mnt/data") : FOLDER; // files for the person lie where a chat gives its files from
// One line for each command or step: a chat reads all of it, so no space is spent on layout.
const lines = (o) => (Array.isArray(o) ? `[\n${o.map((x) => JSON.stringify(x)).join(",\n")}\n]` : `{\n${Object.entries(o).filter(([, v]) => v !== undefined).map(([k, v]) => `"${k}": ${Array.isArray(v) && typeof v[0] === "object" ? lines(v) : JSON.stringify(v)}`).join(",\n")}\n}`);
const say = (o) => { process.stdout.write(`${typeof o === "string" ? o : lines(o)}\n`); }, stop = (m, code = 1) => { process.stderr.write(`${m}\n`); process.exit(code); };
const near = (f) => relative(process.cwd(), f).startsWith("..") ? f : relative(process.cwd(), f) || f;

/** A new file for the person: an older one of the same name is never overwritten. No spaces in its name, or the chat cannot show or link it. */
function put(name, data) {
  mkdirSync(FILES, { recursive: true }); const clean = basename(String(name)).replace(/[\s<>:"/\\|?*()[\]#%&\x00-\x1f]+/g, "-").replace(/-+(?=\.[^.]*$)|^-+/g, ""), ext = /\.bimja\.json$/i.exec(clean)?.[0] || /\.[^.]*$/.exec(clean)?.[0] || "", stem = clean.slice(0, clean.length - ext.length);
  for (let n = 1; ; n++) { const at = join(FILES, n === 1 ? clean : `${stem}-${n}${ext}`); try { writeFileSync(at, data, { flag: "wx" }); return at; } catch (e) { if (e.code !== "EEXIST" || n > 5000) throw e; } }
}
/** The file a step names: as given, in the folder, or where the chat keeps uploads. */
function readFile(command, given) {
  const no = refuseFile(command, given); if (no) throw new Error(no); if (/^[a-z][a-z0-9+.-]+:\/\//i.test(given)) throw new Error("Nothing is fetched from an address here: upload the file to the chat and give its name.");
  const at = (isAbsolute(given) ? [given] : [resolve(given), join(FOLDER, given), join(FILES, given), join("/mnt/data", given)]).find((f) => existsSync(f) && statSync(f).isFile()); if (!at) throw new Error(`${given} was not found here, in ${FOLDER} or in /mnt/data.`);
  const b = readFileSync(at); return { at, name: basename(at), bytes: new Uint8Array(b.buffer, b.byteOffset, b.length), base64: b.toString("base64") };
}
const readProject = () => { if (!existsSync(PROJECT)) return null; try { return JSON.parse(readFileSync(PROJECT, "utf8")); } catch (e) { return stop(`${PROJECT} cannot be read (${e.message}). An earlier copy is in ${EARLIER}.`); } };
/** Keeps the project between runs; the one before is moved to earlier/, the newest 20 stay. */
function keepProject(project, story) {
  mkdirSync(EARLIER, { recursive: true }); if (existsSync(PROJECT)) { const n = Math.max(0, ...readdirSync(EARLIER).map((f) => +/^(\d+)\./.exec(f)?.[1] || 0)) + 1; copyFileSync(PROJECT, join(EARLIER, `${String(n).padStart(5, "0")}.bimja.json`)); for (const f of readdirSync(EARLIER).sort().slice(0, -20)) rmSync(join(EARLIER, f)); }
  const next = `${PROJECT}.new`; writeFileSync(next, JSON.stringify({ ...project, story: story.file() })); renameSync(next, PROJECT);
}

async function start() {
  try { await loadKernel(); } catch (e) { process.stderr.write(`Booleans and solid clashes are not available here: ${e.message}\n`); }
  const bus = installCore(new Bus()); await bus.scanReady;
  const run = async (name, args = {}, how = {}) => {
    try { for (const c of name === "script" ? args.commands || [] : [{ name, args }]) await bus.prepare?.[c?.name]?.(c.args); } catch { /* the command says what is missing */ }
    const r = bus.execute({ name, args, actor: "agent:chat", apply: true, ...how }); if (r.ok && typeof r.data?.then === "function") try { r.data = await r.data; } catch (e) { return { ok: false, refusals: [{ code: typeof e.code === "string" ? e.code : "bad_arg", message: e.message }] }; } return r;
  };
  openIfc(bus, { dir: HERE, run }); const was = readProject(); if (was) { const r = bus.adopt(was); if (!r.ok) stop(`The kept project was refused: ${JSON.stringify(r.refusals)}`); }
  const story = follow(bus, was?.story);
  let open = {}; if (existsSync(OPEN)) try { open = JSON.parse(readFileSync(OPEN, "utf8")); } catch { /* none */ }
  const ifc = open.file && existsSync(open.file) ? open.file : null, fed = (open.federated || []).filter((f) => existsSync(f));
  /** The IFC models of an earlier run, opened again: the project keeps no copy of them. */
  const reopen = async (list = []) => { if (ifc && !list.some((c) => c.name === "load")) await bus.openIfc(new Uint8Array(readFileSync(ifc)), basename(ifc)); if (list.some((c) => /^(clash|issue|federation|describe|picture)$/.test(c.name))) for (const f of fed) await bus.federate(new Uint8Array(readFileSync(f)), basename(f)); };
  return { bus, run, was, ifc, fed, reopen, story };
}
const nameOf = (bus) => bus.model.data.name || "BIMja project";
const linked = (at) => { const p = at.replace(/\\/g, "/"); return encodeURI(CHAT ? `sandbox:${p}` : p); }, short = (bus) => nameOf(bus).replace(/[^\p{L}\p{N}._-]+/gu, "-");
/** The steps as parts to draw; IFC models that are open stand in all of them. */
function shown(s, most) {
  const { elements, ...base } = s.bus.model.data, n = Object.keys(elements).length, all = frames(states(s.story.file(), base), Math.max(4, Math.min(most, Math.round(40000 / (n || 1))))), beside = parts(null, s.bus);
  const list = all.map((f) => ({ label: f.label, rev: f.rev, parts: [...parts(new Model(f.data)), ...beside] })).filter((f) => f.parts.length);
  for (let i = list.length - 1; i > 0; i--) if (JSON.stringify(list[i].parts) === JSON.stringify(list[i - 1].parts)) { list[i - 1].label += `; ${list[i].label}`; list[i - 1].rev = list[i].rev; list.splice(i, 1); } // a room, a name: nothing to see in 3D
  return list.length || !beside.length ? list : [{ label: "Opened model", rev: s.bus.rev, parts: beside }];
}
function makePreview(s, since) { const list = shown(s, 60); if (!list.length) return null; const first = since === undefined ? 0 : Math.max(0, list.findIndex((f) => f.rev > since) - 1), p = preview(list, { title: nameOf(s.bus), from: first }); return p && { at: put(`${short(s.bus)}-preview-${String(list.length).padStart(2, "0")}.html`, p.html), ...p }; }
/** After a change: what the person should see of it, as files, with the line that shows the picture in the conversation. */
async function look(s, since) {
  if (s.ifc && !s.bus.ifc?.model && statSync(s.ifc).size < 30e6) await s.reopen([{ name: "picture" }]); const n = String(s.story.steps.length - 1).padStart(2, "0"), png = picture(s.bus, { from: "sw", width: 1200, height: 780 }); if (!png) return undefined;
  const at = put(`${short(s.bus)}-step-${n}.png`, png.data), v = makePreview(s, since), said = s.bus.rev === since && s.bus.ifc?.model ? `${s.bus.ifc.name || "The opened model"}` : s.story.steps.at(-1)?.label || "The model"; return { picture: `![${said.replace(/[[\]\n]/g, " ")}](${linked(at)})`, ...(v ? { preview: v.at } : {}), how: "Show the picture to the person now, before the next stage, and a preview at the end of the turn: SKILL.md, \"Let the person see it\"." };
}
const countOf = (bus) => { const n = {}; for (const e of Object.values(bus.model.data.elements)) n[e.kind] = (n[e.kind] || 0) + 1; return n; };

function plan() {
  const given = rest.join(" ").trim(); let text = given; if (!given || given === "-") text = readFileSync(0, "utf8"); else if (!/^[[{]/.test(given)) { if (!existsSync(given)) stop(`${given} was not found. Give a plan file, the JSON itself, or - to read it from the input.`); text = readFileSync(given, "utf8"); }
  let v; try { v = JSON.parse(text.replace(/^\uFEFF/, "")); } catch (e) { stop(`The plan is not valid JSON: ${e.message}`); }
  const list = Array.isArray(v) ? v : v?.commands || (v?.name ? [v] : null); if (!Array.isArray(list) || !list.length || list.some((c) => typeof c?.name !== "string")) stop('A plan is a list of commands: [{"name": "describe"}, {"name": "wall", "args": {"from": [0, 0], "to": [6000, 0]}}]');
  return list;
}
/** Saves what a step made and says in its answer under which name. */
function taken(name, data, project, files) {
  const { data: rest, files: made } = splitFiles(name, data, project), names = made.map((f) => { const at = put(f.name, f.base64 !== undefined ? Buffer.from(f.base64, "base64") : f.text); files.push(near(at)); return basename(at); });
  return trimmed(names.length ? JSON.parse(JSON.stringify(rest ?? null), (_, v) => (typeof v === "string" ? v.replace(/^\(saved as file (\d+)\)$/, (_x, n) => `saved: ${names[n - 1]}`) : v)) : rest);
}
const trimmed = (v) => { const s = JSON.stringify(v); return s === undefined || s.length <= 12000 ? v : { shortened: `${s.length} characters; ask a narrower question (query, schedule with a kind) or read the saved file`, start: s.slice(0, 4000) }; };

async function runPlan(list, { quiet = false } = {}) {
  const s = await start(), since = s.bus.rev, known = new Set(REGISTRY.map((r) => r.name)), unseen = list.filter((c) => !s.bus.has(c.name) && known.has(c.name)), steps = [], files = [];
  const browser = unseen.length && !opts["no-browser"] && existsSync(PAGE) ? findBrowser() : ""; let r, changed = false;
  if (browser) { // a command that needs the 3D view: the same page, run unseen by the browser that is in the chat's workspace
    const sent = list.map((c) => { if (c.file === undefined) return c; const { at, name, base64 } = readFile(c.name, c.file); writeOpen(c.name, at); return { ...c, file: { name, base64 } }; });
    const out = await inBrowser({ browser, page: withProject(readFileSync(PAGE, "utf8"), s.was), before: [...(s.ifc && !list.some((c) => c.name === "load") ? [["load", s.ifc]] : []), ...s.fed.map((f) => ["federate", f])].map(([name, f]) => ({ name, file: { name: basename(f), base64: readFileSync(f).toString("base64") } })), steps: sent, keepGoing: !!opts["keep-going"], dryRun: !!opts["dry-run"] });
    for (const x of out.steps) steps.push({ name: x.name, ok: x.ok, ...(x.ok ? { data: taken(x.name, x.data, out.name, files) } : { refusals: x.refusals }) });
    changed = out.changed; if (changed && !opts["dry-run"]) { const did = out.steps.filter((x) => x.ok).map((x) => x.name); s.bus.model.data = out.project.model; s.bus.rev = out.rev; s.story.step(did.length === 1 ? did[0] : "script"); keepProject(out.project, s.story); } r = { in: "the BIMja page, unseen", rev: out.rev };
  } else {
    if (list.some((c) => /^(check_handover|quantity|export_issues|export_report|describe|clash|issue|bind)$/.test(c.name))) await s.reopen(list);
    const rev = s.bus.rev;
    for (const c of list) {
      let x, file; try {
        if (!s.bus.has(c.name)) x = { ok: false, refusals: [known.has(c.name) ? { code: "unavailable", message: `${c.name} needs the 3D view, and no browser was found in this workspace. Make the page with "app": the person can do it there.` } : { code: "unknown_command", message: `${c.name} is not a BIMja command. Look with: find ${c.name}` }] };
        else { if (c.file !== undefined) { file = readFile(c.name, String(c.file)); writeOpen(c.name, file.at); } x = await s.run(c.name, { ...(c.args || {}), ...(file ? await fileArgs(c.name, file, { bus: s.bus }) : {}) }, opts["dry-run"] ? { dry_run: true, apply: false } : {}); if (file) filed(c.name, file, x, { bus: s.bus }); }
      } catch (e) { x = { ok: false, refusals: [{ code: "bad_arg", message: e.message }] }; }
      if (x.ok) steps.push({ name: c.name, ok: true, ...(x.diff && opts["dry-run"] ? { would_change: x.diff } : {}), data: taken(c.name, x.data, nameOf(s.bus), files) });
      else { steps.push({ name: c.name, ok: false, refusals: x.refusals }); if (!opts["keep-going"] && !c.continue) break; }
    }
    changed = s.bus.rev !== rev; if (changed && !opts["dry-run"]) keepProject((await s.run("save")).data, s.story); r = { rev: s.bus.rev };
  }
  let show; if ((changed || steps.some((x) => x.ok && /^(load|federate)$/.test(x.name))) && !quiet && !opts["dry-run"] && !opts["no-show"]) try { show = await look(s, since); } catch (e) { show = { none: `No picture could be made: ${e.message}` }; }
  const refused = steps.filter((x) => !x.ok).length, out = { ok: !refused, ran: `${steps.length} of ${list.length}`, ...(refused ? { refused } : {}), ...r, project: changed ? near(PROJECT) : existsSync(PROJECT) ? `${near(PROJECT)} (unchanged)` : "nothing changed", ...(files.length ? { files } : {}), ...(show ? { show } : {}), steps };
  if (!quiet) say(out); return out;
}
function writeOpen(command, file) { if (command !== "load" && command !== "federate") return; let was = {}; try { was = JSON.parse(readFileSync(OPEN, "utf8")); } catch { /* the first */ } mkdirSync(FOLDER, { recursive: true }); writeFileSync(OPEN, JSON.stringify(command === "load" ? { ...was, file } : { ...was, federated: [...new Set([...(was.federated || []), file])] })); }

const actions = {
  help: () => say(HELP),
  async check() {
    const t = performance.now(), s = await start(), started = Math.round(performance.now() - t), out = { bimja: VERSION, node: process.version, platform: `${process.platform} ${process.arch}`, memory_gb: +(totalmem() / 2 ** 30).toFixed(1), started_ms: started, folder: FOLDER, project: s.was ? `${nameOf(s.bus)}, ${Object.keys(s.bus.model.data.elements).length} elements` : "none yet" };
    const b = installCore(new Bus()); await b.scanReady; const x = (name, args) => { const r = b.execute({ name, args, actor: "agent:chat", apply: true }); if (!r.ok) throw new Error(`${name}: ${r.refusals[0].message}`); return r.data; };
    try { x("walls", { points: [[0, 0], [6000, 0], [6000, 4000], [0, 4000]], closed: true }); const ifc = x("export_ifc", {}); out.modelling = "works"; const c = installCore(new Bus()); openIfc(c, { dir: HERE, run: null }); const o = await c.openIfc(new TextEncoder().encode(ifc), "check.ifc"); out.ifc = `works: ${o.elements} elements written and read again`; } catch (e) { out.problem = e.message; }
    const browser = opts["no-browser"] ? "" : findBrowser(); out.app_page = existsSync(PAGE) ? "here" : "missing"; out.view_commands = browser ? `with ${browser}` : "no browser here: they are done on the page by the person"; out.commands = REGISTRY.length; out.without_view = REGISTRY.filter((r) => s.bus.has(r.name)).length; out.ok = !out.problem; say(out); if (!out.ok) process.exitCode = 1;
  },
  find() {
    const q = rest.join(" ").toLowerCase().split(/\s+/).filter(Boolean); if (!q.length) { const by = {}; for (const r of REGISTRY) (by[r.domain] ||= []).push(r.name); return say(by); }
    const score = (r) => { const n = r.name.toLowerCase(), all = `${n} ${r.domain} ${r.help} ${JSON.stringify(r.args || {})}`.toLowerCase(); return q.reduce((t, w) => t + (n === w ? 12 : n.split("_").includes(w) ? 6 : n.includes(w) ? 4 : all.includes(w) ? 1 : -2), 0); };
    const hit = REGISTRY.map((r) => [score(r), r]).filter(([n]) => n > 0).sort((a, b) => b[0] - a[0]).slice(0, 8).map(([, r]) => ({ name: r.name, help: r.help, args: r.args, ...(r.example ? { example: r.example } : {}), ...(OPENS[r.name] ? { file: `opens ${OPENS[r.name].split(" ").map((x) => `.${x}`).join(", ")}: {"name": "${r.name}", "file": "…"}` } : {}) }));
    say(hit.length ? hit : `No command fits "${q.join(" ")}". Without words, find lists all names.`);
  },
  run: async () => { const r = await runPlan(plan()); if (!r.ok) process.exitCode = 1; },
  async app() {
    const from = opts.light ? LIGHT : PAGE; if (!existsSync(from)) stop("The page is not in this copy of the plugin."); const p = readProject(), at = put(`${p?.model?.name || "BIMja"}${opts.light ? "-light" : ""}.html`, withProject(readFileSync(from, "utf8"), p && { ...p, follow: !CHAT }));
    say({ ok: true, files: [near(at)], bytes: statSync(at).size, link: linked(at), note: "One file with the BIMja app and this project. It opens in any browser, without the internet, and plays how the model was built.", ...(CHAT ? {} : { follow: `"Follow the chat" on the page, with ${PROJECT} picked, shows each new step while you work.` }) });
  },
  async picture() { const s = await start(); await s.reopen([{ name: "picture" }]); const png = picture(s.bus, { from: opts.from || "sw", level: opts.level, width: +opts.width || 1400, height: +opts.height || 900 }); if (!png) stop("There is nothing to show yet: the project has no elements."); const at = put(`${short(s.bus)}-${opts.from || "sw"}.png`, png.data); say({ ok: true, files: [near(at)], shows: png.shows, show: { picture: `![${png.shows}](${linked(at)})` } }); },
  async preview() { const s = await start(); await s.reopen([{ name: "picture" }]); const v = makePreview(s); if (!v) stop("There is nothing to show yet: the project has no elements."); say({ ok: true, files: [near(v.at)], bytes: v.html.length, steps: v.steps, parts: v.parts, ...(v.left_out ? { left_out: v.left_out } : {}), show: { preview: v.at } }); },
  async replay() { const s = await start(); await s.reopen([{ name: "picture" }]); const list = shown(s, 24); if (!list.length) stop("There is nothing to show yet: the project has no elements."); const at = put(`${short(s.bus)}-replay.png`, moving(list.map((f) => f.parts), { from: opts.from || "sw" })); say({ ok: true, files: [near(at)], bytes: statSync(at).size, steps: list.map((f) => f.label), show: { picture: `![How the model was built](${linked(at)})` } }); },
  async drawings() {
    const formats = String(opts.formats || "pdf").split(",").map((x) => x.trim()).filter(Boolean), s = await start(); let sheets = (await s.run("register")).data?.sheets || [];
    if (!sheets.length) { const r = await s.run("sheets_auto"); if (!r.ok) stop(`No sheet can be made yet: ${r.refusals[0].message}`); keepProject((await s.run("save")).data, s.story); sheets = (await s.run("register")).data.sheets; } // the standard set, made from the model
    const r = await runPlan(sheets.flatMap((x) => formats.map((format) => ({ name: "drawing", args: { sheet: x.id, format }, continue: true }))), { quiet: true }); say({ ok: r.ok, files: r.files, steps: r.steps.map((x, i) => (x.ok ? { sheet: sheets[Math.floor(i / formats.length)].id, qa: x.data?.qa } : { sheet: sheets[Math.floor(i / formats.length)].id, refusals: x.refusals })) }); if (!r.ok) process.exitCode = 1;
  },
  async undo() { const all = existsSync(EARLIER) ? readdirSync(EARLIER).sort() : []; if (!all.length) stop("There is no earlier project."); renameSync(join(EARLIER, all.at(-1)), PROJECT); const s = await start(); say({ ok: true, project: near(PROJECT), elements: countOf(s.bus), left: all.length - 1 }); },
};
if (opts.help || !actions[action]) { say(HELP); if (!opts.help && action !== "help") process.exitCode = 2; }
else try { await actions[action](); } catch (e) { stop(e.message); }
