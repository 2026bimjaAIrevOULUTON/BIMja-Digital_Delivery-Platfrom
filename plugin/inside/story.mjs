// The story of a project in a chat: what each command changed, so that the work can be shown again step by step. It is kept in the
// project file as "story": [{ rev, name, label, el: { id: element or null }, model: { key: value or null } }]. State n is steps 1 to n.
const PARTS = ["name", "levels", "types", "grids", "models"], LIMIT = 3_000_000, NAMES = { pitched_roof: "Roof", script: "Several steps", load_project: "Project opened", delete: "Removed", set: "Changed", set_type: "Type changed", from_walls: "Floor" };
const plural = (n, k) => `${n} ${k === "mass" ? "part" : k.replace(/_/g, " ")}${n === 1 ? "" : "s"}`, titled = (s) => s.charAt(0).toUpperCase() + s.slice(1).replace(/_/g, " ");
/** What a step says of itself: "4 walls", "Roof: 3 parts", "Changed: 2 elements". */
export function labelOf(name, el, had) {
  const added = {}, n = { changed: 0, removed: 0 }; for (const [id, e] of Object.entries(el)) if (!e) n.removed++; else if (had?.has(id)) n.changed++; else added[e.kind] = (added[e.kind] || 0) + 1;
  const what = [Object.entries(added).map(([k, c]) => plural(c, k)).join(", "), n.changed && (name === "set" || !Object.keys(added).length) && plural(n.changed, "element"), n.removed && (name === "delete" ? plural(n.removed, "element") : `${n.removed} removed`)].filter(Boolean); return Object.keys(added).length && !added.mass && !n.removed ? what[0] : `${NAMES[name] || titled(name)}${what.length ? `: ${what.join(", ")}` : ""}`;
}
const strings = (data) => ({ el: new Map(Object.entries(data.elements || {}).map(([k, v]) => [k, JSON.stringify(v)])), model: new Map(PARTS.filter((k) => data[k] !== undefined).map((k) => [k, JSON.stringify(data[k])])) });
function changes(was, now) { const out = {}; for (const [k, s] of now) if (was.get(k) !== s) out[k] = JSON.parse(s); for (const k of was.keys()) if (!now.has(k)) out[k] = null; return out; }
/** Steps in order for a file: the oldest become one when it grows too large. */
function kept(steps) { let size = steps.reduce((t, s) => t + (s.size ||= JSON.stringify(s).length), 0); const out = [...steps]; while (out.length > 1 && (size > LIMIT || out.length > 400)) { const [a, b] = out, one = { rev: b.rev, name: "earlier", label: "Earlier work", el: { ...a.el, ...b.el }, model: { ...a.model, ...b.model } }; one.size = JSON.stringify(one).length; size += one.size - a.size - b.size; out.splice(0, 2, one); } return out; }

/** Follows a project from here on. `earlier`: the steps before, as the project file has them. */
export function follow(bus, earlier = []) {
  const steps = [...earlier]; let was = strings(bus.model.data);
  if (!steps.length && was.el.size) steps.push({ rev: bus.rev, name: "load_project", label: `Project opened: ${plural(was.el.size, "element")}`, el: changes(new Map(), was.el), model: changes(new Map(), was.model) }); else if (!steps.length) steps.push({ rev: bus.rev, name: "start", label: "Empty project", el: {}, model: changes(new Map(), was.model) });
  const step = (name) => { const now = strings(bus.model.data), el = changes(was.el, now.el), model = changes(was.model, now.model); if (!Object.keys(el).length && !Object.keys(model).length) return; if (name === "load_project") steps.length = 0; const first = name === "load_project"; steps.push({ rev: bus.rev, name, label: labelOf(name, first ? {} : el, was.el), el: first ? changes(new Map(), now.el) : el, model: first ? changes(new Map(), now.model) : model }); was = now; };
  const off = bus.on((ev) => { if (ev.type === "applied") step(ev.entry.name); });
  return { steps, step, off, file: () => kept(steps).map(({ size, ...s }) => s) };
}
/** Every state of a story, first to last, as model data that a Model can be made of. `base` gives what the steps do not hold. */
export function states(steps, base) { let el = {}, model = {}; return steps.map((s) => { el = { ...el, ...s.el }; for (const k of Object.keys(s.el)) if (!s.el[k]) delete el[k]; model = { ...model, ...s.model }; const data = { ...base, ...model, elements: el }; for (const k of PARTS) if (data[k] === null) delete data[k]; return { label: s.label, name: s.name, rev: s.rev, data, touched: Object.keys(s.el) }; }); }
/** The states worth stopping at: only those that change something to see, and no more than `most` (steps next to each other become one). */
export function frames(all, most = 60) { const seen = all.filter((s, i) => i === 0 ? Object.keys(s.data.elements).length : s.touched.length); if (seen.length <= most) return seen; const out = []; for (let i = 0; i < most; i++) { const a = Math.floor((i * seen.length) / most), b = Math.floor(((i + 1) * seen.length) / most) - 1; out.push(a === b ? seen[a] : { ...seen[b], label: `${seen[a].label} … ${seen[b].label}`, touched: [...new Set(seen.slice(a, b + 1).flatMap((s) => s.touched))] }); } return out; }
