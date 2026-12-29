// Coordination without a page: which elements a clash run compares and how it answers, issues with viewpoints, BCF in and out.
// Used by the Coordination tab (src/app/coord-ui.js) and by BIMja inside a chat (plugin/inside). Issues live in bus.extra.coord.
import { dispatch } from "../agents/blockers.js";
const BCF = () => import("./bcf.js"); // off the first load
const err = (msg, code = "bad_arg") => Object.assign(new Error(msg), { code });
// deterministic UUID (BCF needs xxxxxxxx-xxxx-4xxx-8xxx-xxxxxxxxxxxx) from a seed such as the command id
export function uuidFrom(seed) {
  let h = [0x811c9dc5, 0x01000193, 0x9e3779b1, 0x85ebca6b];
  for (let i = 0; i < seed.length; i++) h = h.map((x, k) => Math.imul(x ^ seed.charCodeAt(i), 0x01000193 + k * 2654435761) >>> 0);
  const hex = h.map((x) => x.toString(16).padStart(8, "0")).join("");
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-4${hex.slice(13, 16)}-8${hex.slice(17, 20)}-${hex.slice(20, 32)}`;
}

const pick = (all, sel) => {
  if (!sel || sel === "all") return all;
  const sels = [].concat(sel); return all.filter((e) => sels.some((s) => e.model === s || e.ifcClass === s || e.key.startsWith(s + "#")));
};
/** The job for src/coord/clash.worker.js. all: [{ key, viewId, globalId, ifcClass, name, model, tris }]. */
export function clashSets(all, a) {
  if (!all.length) throw err("nothing to clash: load or federate models, or author some");
  const A = pick(all, a.a), same = !a.b || a.b === a.a, B = same ? A : pick(all, a.b);
  const options = { tolerance: a.tolerance ?? 0.01, clearance: a.clearance ?? 0, ignoreSameClass: a.ignore_same_class ?? same };
  const strip = (e) => ({ key: e.key, globalId: e.globalId, ifcClass: e.ifcClass, name: e.name, model: e.model, tris: e.tris });
  // hosted openings (doors/windows in their walls) are never clashes: they sit in voids by design
  const hosts = []; for (const e of all) if (/IfcDoor|IfcWindow/.test(e.ifcClass)) for (const w of all) if (/IfcWall/.test(w.ifcClass) && w.model === e.model) hosts.push(`${e.key}|${w.key}`);
  options.ignorePairs = hosts; return { A: A.map(strip), B: same ? [] : B.map(strip), same, options };
}
export function clashAnswer(all, a, { options }, res) {
  if (!res.ok) throw err(res.error);
  const view = new Map(all.map((e) => [e.key, e.viewId]));
  const last = { ...res, options, clashes: res.clashes.map((c, i) => ({ index: i, ...c, a: { ...c.a, viewId: view.get(c.a.key) }, b: { ...c.b, viewId: view.get(c.b.key) } })) };
  return { last, answer: { stats: res.stats, total: res.clashes.length, hard: res.clashes.filter((c) => c.type === "hard").length, clashes: last.clashes.slice(0, a.limit || 200) } };
}
/** run: the app's own run. lastClash, camera, selection, snapshot: what the view knows, when there is one. */
export function installIssues({ bus, run, lastClash = () => null, camera = () => undefined, selection = () => [], snapshot = () => undefined, redraw = () => {} }) {
  const coord = () => (bus.extra.coord ||= { issues: [], models: [] });
  bus.register("viewpoint", (a, cmd) => {
    a.guid ||= uuidFrom(`vp/${cmd.id}`); a.camera ||= camera(); a.selection ||= selection();
    if (a.snapshot === undefined) a.snapshot = snapshot();
    (coord().viewpoints ||= {})[a.guid] = { guid: a.guid, camera: a.camera, selection: a.selection, snapshot: a.snapshot };
    return { guid: a.guid };
  });
  const investigateIssue = t => {
    if (!["closed","resolved"].includes(String(t.status).toLowerCase())) dispatch(bus,{scope:"coordination",key:t.guid,role:"coordinator",
      message:t.title || "Coordination issue",action:t.description || "Review the linked elements, reproduce the issue and document a correction.",assets:t.elements || []});
  };
  bus.register("issue", (a, cmd) => {
    const c = coord();
    if (a.id) { // update
      const t = c.issues.find((x) => x.guid === a.id); if (!t) throw err(`no issue ${a.id}`, "no_such_element");
      a.modified ||= new Date().toISOString().replace(/\.\d+Z$/, "Z");
      for (const k of ["title", "status", "priority", "assigned", "description"]) if (a[k] !== undefined) t[k] = a[k];
      if (a.comment) (t.comments ||= []).push({ guid: uuidFrom(`c/${cmd.id}`), date: a.modified, author: cmd.actor, text: String(a.comment) });
      t.modified = a.modified; t.modifiedBy = cmd.actor; investigateIssue(t); redraw(); return { guid: t.guid };
    }
    if (!a.title) throw err("an issue needs a title");
    a.created ||= new Date().toISOString().replace(/\.\d+Z$/, "Z");
    let elements = a.elements || [], vps = [];
    if (a.clash_index != null) { const cl = lastClash()?.clashes[a.clash_index]; if (!cl) throw err(`no clash #${a.clash_index} in the last run`, "no_such_element"); elements = [cl.a.globalId, cl.b.globalId]; a.description ||= `${cl.type} clash (${cl.severity}), ${Math.round(cl.penetration * 1000)} mm: ${cl.a.ifcClass} "${cl.a.name}" × ${cl.b.ifcClass} "${cl.b.name}"`; a.point = cl.point; }
    if (a.viewpoint) { const vp = coord().viewpoints?.[a.viewpoint]; if (vp) vps.push(vp); }
    const t = { guid: uuidFrom(`issue/${cmd.id}`), title: String(a.title), type: a.type || (a.clash_index != null ? "Clash" : "Issue"), status: a.status || "Open", priority: a.priority || "Normal",
      labels: a.labels || [], created: a.created, author: cmd.actor, ...(a.assigned ? { assigned: a.assigned } : {}), ...(a.description ? { description: a.description } : {}),
      comments: [], viewpoints: vps, elements };
    if (!vps.length && elements.length) t.viewpoints.push({ guid: uuidFrom(`issue-vp/${cmd.id}`), selection: elements, camera: a.camera || camera() });
    c.issues.push(t); investigateIssue(t); redraw(); return { guid: t.guid };
  });
  bus.register("bcf_export", async () => { const { exportBCF } = await BCF(), bytes = exportBCF(coord().issues.map(({ elements, ...t }) => t)); let s = ""; for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000)); return { bytes: bytes.length, base64: btoa(s), topics: coord().issues.length }; }, { kind: "read" });
  bus.register("bcf_import", async (a, cmd) => {
    const raw = atob(a.base64 || ""), who = { actor: cmd.actor, apply: cmd.apply, session: cmd.session };
    if (raw.includes("bimja-coordination.json")) { const z = await run("coordination_import", { base64: a.base64 }, who); if (!z.ok) throw err(z.refusals[0].message); return { topics: z.data?.clashes || 0, errors: [], merged: true, zones: z.data?.zones, ...(z.proposal ? { proposal: z.proposal } : {}) }; } // sent from Navisworks, with its zones
    const { importBCF } = await BCF(), r = await importBCF(Uint8Array.from(raw, (ch) => ch.charCodeAt(0)));
    if (!r.ok) throw err(r.errors?.join("; ") || "not a BCF file");
    // importing changes state, so it goes back through the bus as an atomic, attributed write
    const m = await run("bcf_merge", { topics: r.topics }, who);
    return { topics: r.topics.length, errors: r.errors, merged: m.ok, ...(m.proposal ? { proposal: m.proposal } : {}) };
  }, { kind: "view" });
  bus.register("bcf_merge", (a) => { const c = coord(); let added = 0, updated = 0; for (const t of a.topics || []) { const was = c.issues.find((x) => x.guid === t.guid);
      if (was) { // known here: a newer answer from another tool brings its status, its fields and the comments not seen yet
        const said = new Set((was.comments || []).map((k) => k.guid)), more = (t.comments || []).filter((k) => !said.has(k.guid)), newer = String(t.modified || "") > String(was.modified || was.created || "");
        if (newer) for (const k of ["title", "status", "priority", "assigned", "description", "modified", "modifiedBy"]) if (t[k] !== undefined) was[k] = t[k]; if (more.length) was.comments = [...(was.comments || []), ...more]; if (newer || more.length) updated++; continue; }
      const issue = { ...t, elements: t.viewpoints?.[0]?.selection || [] }; c.issues.push(issue); investigateIssue(issue); added++; } redraw(); return { added, updated }; });
}
