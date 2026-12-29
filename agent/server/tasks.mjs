// The actions each app knows, and the check of a task, with the same rules and words as the add-ins (agent/core/TaskFile.cs).
// tests/agent/vectors.json is run through both.
import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

export const APPS = ["navisworks", "revit", "autocad"];
export const LEVELS = { read: "reads", write: "changes the file", delete: "deletes", file: "opens or writes a file", command: "runs an app command", code: "runs a script" };
export const appName = (a) => ({ navisworks: "Navisworks", revit: "Revit", autocad: "AutoCAD" })[a] || a || "no app";
export const MAX = { steps: 500, repeats: 2000, text: 5 * 1024 * 1024 };

const HERE = dirname(fileURLToPath(import.meta.url));
const cache = new Map();
/** The catalogue of an app: { app, units, items, actions: {name: {level, about, args: [{name, type, required, choices, about}], ...}}, gaps }. */
export function catalogue(app) {
  if (cache.has(app)) return cache.get(app);
  const file = [join(HERE, "..", "actions", `${app}.json`), join(HERE, "..", "testhost", `${app}.json`)].find(existsSync);
  if (!file || !/^[a-z]+$/.test(app)) throw new Error(`There is no list of actions for "${app}".`);
  const c = JSON.parse(readFileSync(file, "utf8"));
  for (const a of Object.values(c.actions)) a.args = Object.entries(a.args || {}).map(([name, text]) => argument(name, text));
  cache.set(app, c); return c;
}
export function argument(name, text) {
  const sp = text.indexOf(" "); let t = sp < 0 ? text : text.slice(0, sp); const a = { name, about: sp < 0 ? "" : text.slice(sp + 1), required: false };
  if (t.endsWith("!")) { a.required = true; t = t.slice(0, -1); }
  const m = /^one\((.*)\)$/.exec(t); if (m) { a.choices = m[1].split("|"); t = "one"; }
  a.type = t; return a;
}
/** Revit: where an action works, when that is not simply a project. */
export const where = (a) => ({ family: "In a family file (.rfa) only.", both: "Also in a family file (.rfa)." })[a.in] || "";
/** One action as a line a chat can read. */
export const describe = (name, a) => ({ name, does: a.about, level: LEVELS[a.level], with: Object.fromEntries(a.args.map((p) => [p.name, `${p.required ? "needed, " : ""}${p.choices ? p.choices.join(" | ") : p.type}${p.about ? `: ${p.about}` : ""}`])), ...(a.note ? { note: a.note } : {}), ...(where(a) ? { works: where(a) } : {}) });

const num = (v) => typeof v === "number" && Number.isFinite(v), str = (v) => typeof v === "string", obj = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
const REF = /^\$([A-Za-z][A-Za-z0-9_]*)((?:\.[A-Za-z0-9_ \-]+)*)$/, INSIDE = /\$\{([A-Za-z][A-Za-z0-9_]*)((?:\.[A-Za-z0-9_ \-]+)*)\}/g, ID = /^[A-Za-z][A-Za-z0-9_]{0,40}$/;
const point = (v) => (str(v) && v.startsWith("$")) || (Array.isArray(v) && (v.length === 2 || v.length === 3) && v.every((x) => num(x) || (str(x) && x.startsWith("$"))));
export function wrong(p, v) {
  switch (p.type) {
    case "string": return str(v) ? null : "should be a text";
    case "code": return str(v) || (Array.isArray(v) && v.length > 0 && v.every(str)) ? null : "should be a text, or a list of its lines";
    case "number": return num(v) ? null : "should be a number";
    case "int": return Number.isInteger(v) ? null : "should be a whole number";
    case "bool": return typeof v === "boolean" ? null : "should be true or false";
    case "object": return obj(v) ? null : "should be an object in { }";
    case "list": return Array.isArray(v) ? null : "should be a list in [ ]";
    case "strings": return str(v) || (Array.isArray(v) && v.every(str)) ? null : "should be a text or a list of texts";
    case "point": return point(v) ? null : "should be a point [x, y] or [x, y, z]";
    case "points": return Array.isArray(v) && v.length > 0 && v.every(point) ? null : "should be a list of points";
    case "one": return p.choices.includes(v) ? null : `should be one of: ${p.choices.join(", ")}`;
    default: return null;
  }
}
function* names(v) {
  if (str(v)) { if (v.startsWith("$$")) return; const m = REF.exec(v); if (m) { yield m[1]; return; } for (const x of v.matchAll(INSIDE)) yield x[1]; }
  else if (Array.isArray(v)) for (const x of v) yield* names(x);
  else if (obj(v)) for (const x of Object.values(v)) yield* names(x);
}
function distance(a, b) {
  let p = Array.from({ length: b.length + 1 }, (_, i) => i);
  for (let i = 1; i <= a.length; i++) { const q = [i]; for (let j = 1; j <= b.length; j++) q[j] = Math.min(q[j - 1] + 1, p[j] + 1, p[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1)); p = q; }
  return p[b.length];
}
const order = (a, b) => (a < b ? -1 : a > b ? 1 : 0);
export const near = (cat, name) => Object.keys(cat.actions).map((k) => [distance(k, name || ""), k]).sort((a, b) => a[0] - b[0] || order(a[1], b[1])).slice(0, 3).map((x) => x[1]);

/** The arguments that references are looked for in: all but a script, where "$" is the language's own. */
const noCode = (act, w) => { const c = act.args.filter((p) => p.type === "code").map((p) => p.name); return c.length ? Object.fromEntries(Object.entries(w).filter(([k]) => !c.includes(k))) : w; };
/** The script of a step, as text; null when it has none. */
export const codeOf = (act, w) => { const p = act.args.find((x) => x.type === "code"), v = p && w?.[p.name]; return Array.isArray(v) ? v.join("\n") : str(v) ? v : null; };

/** What is wrong with a task, in words. Empty: it can run. */
export function problems(task, app) {
  const cat = catalogue(app), out = [], bad = (m) => { if (out.length < 50) out.push(m); };
  if (!obj(task)) return ["A task should be a JSON object in { }."];
  if (task.format !== "bimjatask") return [task.format === "bimjacontext" ? "This is a context file (what is open), not a task. Give it to the chat and ask for a task." : '"format" should be "bimjatask".'];
  if (task.version !== 1) return [Number.isInteger(task.version) && task.version > 1 ? `This task needs a newer BIMja (task version ${task.version}, this add-in reads 1).` : '"version" should be 1.'];
  if (task.app !== cat.app) return [`This task is for ${appName(task.app)}, not for ${appName(cat.app)}.`];
  if (!str(task.title) || !task.title.trim()) bad('"title" is needed.');
  for (const k of Object.keys(task)) if (!["format", "version", "app", "title", "about", "for_document", "for_state", "steps", "made_by"].includes(k)) bad(`"${k}" is not part of a task.`);
  if (!Array.isArray(task.steps) || !task.steps.length) { bad('"steps" should be a list with one or more steps.'); return out; }
  if (task.steps.length > MAX.steps) { bad(`A task has at most ${MAX.steps} steps; this one has ${task.steps.length}.`); return out; }
  const ids = new Set();
  task.steps.forEach((s, i) => {
    let at = `Step ${i + 1}`; if (!obj(s)) return bad(`${at} should be an object in { }.`);
    const id = str(s.id) ? s.id : `step${i + 1}`;
    for (const k of Object.keys(s)) if (!["id", "do", "with", "each", "note", "on_error"].includes(k)) bad(`${at}: "${k}" is not part of a step.`);
    if (!ID.test(id) || id === "item" || id === "index") bad(`${at}: "id" should be letters, digits and _, starting with a letter, and not item or index.`);
    else if (ids.has(id)) bad(`${at}: the id "${id}" is used twice.`); const known = new Set(ids); known.delete(id); if (ID.test(id) && id !== "item" && id !== "index") ids.add(id);
    if ("on_error" in s && s.on_error !== "stop" && s.on_error !== "continue") bad(`${at}: "on_error" should be stop or continue.`);
    const act = str(s.do) && Object.hasOwn(cat.actions, s.do) ? cat.actions[s.do] : null;
    if (!act) return bad(!str(s.do) ? `${at}: "do" is needed.` : `${at}: there is no action "${s.do}" in ${appName(cat.app)}. Close to it: ${near(cat, s.do).join(", ")}.`);
    if ("with" in s && !obj(s.with)) return bad(`${at}: "with" should be an object in { }.`);
    const w = s.with || {}; at += ` (${s.do})`;
    for (const k of Object.keys(w)) if (!act.args.some((p) => p.name === k)) bad(`${at}: "${k}" is not known. It takes: ${act.args.length ? act.args.map((p) => p.name).join(", ") : "nothing"}.`);
    for (const p of act.args) {
      const v = w[p.name]; if (v === undefined || v === null) { if (p.required) bad(`${at}: "${p.name}" is needed.`); continue; }
      if (str(v) && REF.test(v)) continue; const m = wrong(p, v); if (m) bad(`${at}: "${p.name}" ${m}.`);
    }
    const each = "each" in s;
    if (each) {
      if (!Array.isArray(s.each) && !(str(s.each) && REF.test(s.each))) bad(`${at}: "each" should be a list, or a reference to a list such as "$rooms.items".`);
      else if (Array.isArray(s.each) && s.each.length > MAX.repeats) bad(`${at}: "each" has more than ${MAX.repeats} entries.`);
      for (const n of names(s.each)) if (!known.has(n)) bad(`${at}: "each" uses $${n}, but no earlier step has that id.`);
    }
    for (const n of new Set(names(noCode(act, w)))) if (!known.has(n) && !(each && (n === "item" || n === "index"))) bad(n === "item" || n === "index" ? `${at}: $${n} works only in a step with "each".` : `${at}: $${n} is used, but no earlier step has that id.`);
  });
  return out;
}
/** What a task does, for the person: how many steps of each level. */
export function effect(task, app) {
  const cat = catalogue(app), n = {}; for (const s of task.steps) { const l = cat.actions[s.do].level; n[l] = (n[l] || 0) + 1; }
  return Object.entries(n).map(([l, k]) => `${k} step${k > 1 ? "s" : ""} ${k > 1 ? LEVELS[l].replace(/^(\w+?)s\b/, "$1") : LEVELS[l]}`).join(", ");
}
