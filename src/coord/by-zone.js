// Clashes by zone: reads the file that Clashes by zone in the BIMja add-in for Navisworks sends (BCF 2.1 with
// bimja-coordination.json inside), studies each zone, looks for moves that fit, records decisions and models the fix, and
// writes the decisions back as BCF. Runs in the browser and in Node, no DOM.
// Frames: the file is in metres, z up, in Navisworks' model coordinates. frame() brings it to the project's own (mm).
// Project state (bus.extra.coord): issues, one per clash, and navis: zones, items (boxes and ids) and clashes. The heavy part
// (triangles of the clashing items, boxes of what stands around them) stays in memory only: opening the file again brings it back.
import { unzip } from "./zip.js";
import { exportBCF } from "./bcf.js";
import { clash as meshClash } from "./clash.js";
import { mapToLocal } from "../geo/geo.js";

const fail = (m, code = "bad_arg") => { throw Object.assign(new Error(m), { code }); };
const FILE = "bimja-coordination.json", MAX = 5000, REACH = 1.5; // m of surroundings the add-in sends around each clash
const text = (v, n = 160) => (v == null ? undefined : String(v).replace(/[\u0000-\u001f]/g, " ").trim().slice(0, n) || undefined);
const nums = (v, n) => Array.isArray(v) && v.length >= n && v.slice(0, n).every((x) => Number.isFinite(x)) ? v.slice(0, n) : null;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const mm = (m) => Math.round(m * 1000), DONE = /^(resolved|closed)$/i;
const uuid = (seed) => { let h = [0x811c9dc5, 0x01000193, 0x9e3779b1, 0x85ebca6b]; for (let i = 0; i < seed.length; i++) h = h.map((x, k) => Math.imul(x ^ seed.charCodeAt(i), 0x01000193 + k * 2654435761) >>> 0);
  const s = h.map((x) => x.toString(16).padStart(8, "0")).join(""); return `${s.slice(0, 8)}-${s.slice(8, 12)}-4${s.slice(13, 16)}-8${s.slice(17, 20)}-${s.slice(20, 32)}`; };
export const DISCIPLINE = { A: "architecture", S: "structure", M: "mechanical", E: "electrical", P: "plumbing", F: "fire", C: "civil", L: "landscape" };

// ---------- reading the file ----------
const heavy = new Map(); // file id -> { tris: Map(item id -> Float64Array, m), around: [[x0,y0,z0,x1,y1,z1,discipline]], complete }
export const heavyOf = (bus) => heavy.get(bus.extra.coord?.navis?.id);

/** Turns { base64 } into { pack }, checked and cleaned; the triangles stay in memory. Called before the command runs. */
export async function read(a) {
  if (!a || a.pack || typeof a.base64 !== "string") return;
  let files; try { const bin = atob(a.base64), u = new Uint8Array(bin.length); for (let i = 0; i < bin.length; i++) u[i] = bin.charCodeAt(i); files = await unzip(u); } catch (e) { a.problem = `this is not a clash file: ${e.message}`; delete a.base64; return; }
  delete a.base64; const raw = files.get(FILE); if (!raw) { a.problem = "this BCF file holds no zones: make it with Clashes by zone in Navisworks, or use Import BCF for plain issues"; return; }
  try { a.pack = clean(JSON.parse(new TextDecoder().decode(raw))); } catch (e) { a.problem = `the clash file could not be read: ${e.message}`; }
}
function clean(p) {
  if (p?.format !== "bimja-coordination") throw new Error("not a coordination file"); if (p.version !== 1) throw new Error(`version ${p.version} is newer than this BIMja: reload the page to get the latest one`);
  const zones = {}, items = {}, tris = new Map(), origin = nums(p.origin, 3) || [0, 0, 0];
  for (const z of (p.zones || []).slice(0, MAX)) { const id = text(z.id, 200); if (id) zones[id] = { id, name: text(z.name) || id, level: text(z.level), source: text(z.source, 20), ...(nums(z.box, 6) ? { box: nums(z.box, 6) } : {}) }; }
  for (const x of (p.items || []).slice(0, MAX * 2)) {
    const id = text(x.id, 20), box = nums(x.box, 6); if (!id || !box) continue;
    items[id] = { id, name: text(x.name) || "Item", category: text(x.category, 60), discipline: DISCIPLINE[x.discipline] ? x.discipline : undefined, file: text(x.file), box, revit_id: text(x.revit_id, 20), unique_id: text(x.unique_id, 60), ifc_guid: text(x.ifc_guid, 22) };
    for (const k in items[id]) if (items[id][k] === undefined) delete items[id][k];
    if (Array.isArray(x.mesh) && Array.isArray(x.faces) && x.faces.length % 3 === 0 && x.faces.length <= 60000) {
      const n = x.mesh.length / 3, t = new Float64Array(x.faces.length * 3); let ok = true;
      x.faces.forEach((f, i) => { if (!(f >= 0 && f < n)) ok = false; else for (let k = 0; k < 3; k++) t[i * 3 + k] = x.mesh[f * 3 + k] / 1000 + origin[k]; }); if (ok && t.length && t.every(Number.isFinite)) tris.set(id, t);
    }
  }
  const clashes = []; for (const c of p.clashes || []) { const point = nums(c.point, 3), zone = text(c.zone, 200); if (clashes.length >= MAX || !GUID.test(c.guid) || !point || !zones[zone] || !(items[c.a] || items[c.b])) continue;
    clashes.push({ guid: String(c.guid).toLowerCase(), name: text(c.name) || "Clash", test: text(c.test), type: text(c.type, 30), status: text(c.status, 20) || "New", distance: Number.isFinite(c.distance) ? c.distance : 0, point, zone, a: items[c.a] ? c.a : null, b: items[c.b] ? c.b : null }); }
  if (!clashes.length) throw new Error("it holds no clashes");
  const around = (p.around || []).filter((r) => nums(r, 6)).map((r) => [...r.slice(0, 6), DISCIPLINE[r[6]] ? r[6] : ""]);
  const s = p.source || {}, pack = { document: text(s.document) || "Navisworks model", created: text(p.created, 40), zones_from: text(p.zones_from, 400), levels: (p.levels || []).filter((l) => text(l.name) && Number.isFinite(l.elevation)).map((l) => ({ name: text(l.name), elevation: l.elevation })), zones, items, clashes, left_out: +p.left_out || 0 };
  pack.id = uuid(`${pack.document}|${pack.created}|${clashes.length}`); heavy.set(pack.id, { tris, around, complete: p.around_complete !== false }); while (heavy.size > 3) heavy.delete(heavy.keys().next().value);
  return pack;
}

// ---------- frames ----------
/** Navisworks metres -> project mm. Map coordinates follow the project's georeference; without one, a far model is brought near the origin. */
export function frame(bus, n = bus.extra.coord?.navis) {
  const g = bus.extra.geo?.anchor; if (n.map && g && Number.isFinite(g.easting)) return (p) => mapToLocal(p, g).map((v) => v * 1000);
  const s = n.shift || [0, 0, 0]; return (p) => p.map((v, k) => (v - s[k]) * 1000);
}

// ---------- commands ----------
const navis = (bus) => bus.extra.coord?.navis || fail("no clashes by zone in this project yet: open the file from Navisworks first", "no_such_element");
const issueOf = (bus) => new Map((bus.extra.coord?.issues || []).map((t) => [t.guid, t]));
const label = (x) => (x ? `${x.name}${x.revit_id ? ` (Revit ${x.revit_id})` : ""}` : "an item that is no longer in the model");
const stamp = () => new Date().toISOString().replace(/\.\d+Z$/, "Z");

export function coordination_import(bus, a, cmd) {
  if (!a.pack) fail(a.problem || "give base64: the .bcfzip that Clashes by zone in Navisworks saved"); const p = a.pack, c = (bus.extra.coord ||= { issues: [], models: [] }), have = issueOf(bus); a.at ||= stamp();
  const far = p.clashes[0].point.some((v) => Math.abs(v) > 2000), g = bus.extra.geo?.anchor, map = far && Number.isFinite(g?.easting) && Math.hypot(...mapToLocal(p.clashes[0].point, g)) < 20000, old = c.navis;
  const n = { ...p, map, ...(far && !map ? { shift: old?.shift && Math.hypot(...old.shift.map((v, k) => v - p.clashes[0].point[k])) < 5000 ? old.shift : [Math.round(p.clashes[0].point[0]), Math.round(p.clashes[0].point[1]), 0] } : {}), fixes: old?.document === p.document ? old.fixes || [] : [] };
  let added = 0, updated = 0, back = 0;
  for (const k of n.clashes) {
    const A = n.items[k.a], B = n.items[k.b], z = n.zones[k.zone], depth = k.distance < 0 ? mm(-k.distance) : 0;
    const facts = { title: `${z.level ? `${z.level} | ` : ""}${z.name}: ${A?.name || "?"} x ${B?.name || "?"}`.slice(0, 250), priority: depth >= 50 ? "High" : "Normal", labels: [`Zone: ${z.name}`, ...(z.level ? [`Level: ${z.level}`] : []), ...(k.test ? [`Test: ${k.test}`] : [])],
      description: `${[k.test, k.name].filter(Boolean).join(", ")}. ${depth ? `${depth} mm into each other. ` : ""}${label(A)} x ${label(B)}.`, elements: [A?.ifc_guid, B?.ifc_guid].filter(Boolean), zone: k.zone };
    const t = have.get(k.guid), seen = /reviewed/i.test(k.status) ? "In progress" : "Open";
    if (!t) { c.issues.push({ guid: k.guid, type: "Clash", status: seen, created: a.at, author: cmd?.actor || "human", comments: [], viewpoints: [], ...facts }); added++; continue; }
    Object.assign(t, facts); updated++;
    if (DONE.test(t.status)) { t.status = "Open"; t.modified = a.at; (t.comments ||= []).push({ guid: uuid(`${k.guid}|${a.at}`), date: a.at, author: "Navisworks", text: `Open again: the clash is still in ${p.document}.` }); back++; }
  }
  const here = new Set(n.clashes.map((k) => k.guid)); let gone = 0; // not in this file: kept with its history in the Issues list. It may be fixed, or only filtered out: the file does not say.
  for (const t of c.issues) if (t.zone && !here.has(t.guid)) { delete t.zone; gone++; }
  c.navis = n;
  return { document: n.document, clashes: n.clashes.length, zones: new Set(n.clashes.map((k) => k.zone)).size, added, updated, open_again: back, not_in_file: gone, left_out: n.left_out, zones_from: n.zones_from, ...(n.shift ? { moved_near_origin_m: n.shift.map((v) => 0 - v) } : {}) };
}

const isOpen = (t) => t && !DONE.test(t.status);
export function coordination_study(bus, a = {}) {
  const n = navis(bus), issues = issueOf(bus), h = heavyOf(bus), by = new Map();
  for (const k of n.clashes) { if (a.zone && k.zone !== a.zone && n.zones[k.zone].name !== a.zone) continue; const r = by.get(k.zone) || by.set(k.zone, { zone: k.zone, name: n.zones[k.zone].name, level: n.zones[k.zone].level, source: n.zones[k.zone].source, clashes: 0, open: 0, deepest_mm: 0, pairs: {}, items: new Map(), list: [] }).get(k.zone);
    const t = issues.get(k.guid), open = isOpen(t), A = n.items[k.a], B = n.items[k.b], depth = mm(Math.max(0, -k.distance)); r.clashes++; if (open) { r.open++; r.deepest_mm = Math.max(r.deepest_mm, depth); const p = [A?.discipline || "?", B?.discipline || "?"].sort().join("-"); r.pairs[p] = (r.pairs[p] || 0) + 1; for (const x of [k.a, k.b]) if (x) r.items.set(x, (r.items.get(x) || 0) + 1); }
    r.list.push({ guid: k.guid, name: k.name, status: t?.status || "Open", depth_mm: depth, a: k.a, b: k.b, a_name: label(A), b_name: label(B) }); }
  if (a.zone && !by.size) fail(`no zone ${a.zone}`, "no_such_element");
  const zones = [...by.values()].sort((x, y) => y.open - x.open || y.clashes - x.clashes || (x.name < y.name ? -1 : 1)).map(({ items, list, ...r }) => {
    const top = [...items].sort((x, y) => y[1] - x[1] || (movable(n.items[y[0]]) - movable(n.items[x[0]])) || (x[0] < y[0] ? -1 : 1))[0];
    return { ...r, ...(top ? { most: { item: top[0], name: label(n.items[top[0]]), clashes: top[1], ...(h ? { free_mm: freeAround(n.items[top[0]].box, [...h.around, ...Object.values(n.items).filter((x) => x.id !== top[0]).map((x) => x.box)]) } : {}) } } : {}), ...(a.zone ? { list } : {}) }; });
  return { document: n.document, zones_from: n.zones_from, total: zones.reduce((s, z) => s + z.clashes, 0), open: zones.reduce((s, z) => s + z.open, 0), left_out: n.left_out, surroundings: !h ? "not loaded: open the file from Navisworks again" : h.complete ? `what stands within ${REACH} m of each clash` : "incomplete: Navisworks stopped reading them after a while", zones };
}

// ---------- space ----------
const shifted = (b, d) => [b[0] + d[0], b[1] + d[1], b[2] + d[2], b[3] + d[0], b[4] + d[1], b[5] + d[2]];
const touch = (a, b, c = 0) => a[0] < b[3] + c && b[0] < a[3] + c && a[1] < b[4] + c && b[1] < a[4] + c && a[2] < b[5] + c && b[2] < a[5] + c;
const DIRS = [["down", 2, -1], ["up", 2, 1], ["east", 0, 1], ["west", 0, -1], ["north", 1, 1], ["south", 1, -1]];
/** Clear distance from a box to the next box on each side (mm; REACH means that much or more: the add-in sends no further). What it already touches does not count. */
export function freeAround(box, around) {
  const out = {}; for (const [name, k, s] of DIRS) { let gap = REACH; const [i, j] = [0, 1, 2].filter((x) => x !== k);
    for (const b of around) { if (b[i] >= box[i + 3] - 0.005 || box[i] >= b[i + 3] - 0.005 || b[j] >= box[j + 3] - 0.005 || box[j] >= b[j + 3] - 0.005 || touch(box, b)) continue; const g = s > 0 ? b[k] - box[k + 3] : box[k] - b[k + 3]; if (g >= 0 && g < gap) gap = g; }
    out[name] = mm(gap); } return out;
}
const FIXED = new Set(["S", "A", "C", "L"]); function movable(x) { return x && !FIXED.has(x.discipline) ? 1 : 0; }
const boxTris = (b) => { const v = (i) => [b[i & 1 ? 3 : 0], b[i & 2 ? 4 : 1], b[i & 4 ? 5 : 2]], t = []; for (const q of [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]]) for (const i of [q[0], q[1], q[2], q[0], q[2], q[3]]) t.push(...v(i)); return Float64Array.from(t); };
const moved = (t, d) => { const o = new Float64Array(t.length); for (let i = 0; i < t.length; i++) o[i] = t[i] + d[i % 3]; return o; };
const words = (d) => DIRS.filter(([, k, s]) => d[k] * s > 1e-9).map(([name, k]) => `${name} ${mm(Math.abs(d[k]))} mm`).join(", ");

/** Which clashes of an item a move clears, and what it would newly touch. */
function tryMove(n, h, item, others, d, clear) {
  const x = n.items[item], box = shifted(x.box, d), mine = moved(h.tris.get(item) || boxTris(x.box), d);
  const left = others.filter((o) => touch(box, n.items[o].box, clear) && meshClash([{ key: "x", tris: mine }], [{ key: "o", tris: h.tris.get(o) || boxTris(n.items[o].box) }], { tolerance: 0, clearance: clear }).clashes.length);
  const hits = {}; let count = 0; const add = (k) => { hits[k || "?"] = (hits[k || "?"] || 0) + 1; count++; };
  for (const b of h.around) if (touch(box, b, clear) && !touch(x.box, b)) add(b[6]);
  for (const [id, o] of Object.entries(n.items)) if (id !== item && !others.includes(id) && touch(box, o.box, clear) && !touch(x.box, o.box)) add(o.discipline);
  return { left, hits, count };
}
const partners = (bus, n, item) => { const issues = issueOf(bus); return n.clashes.filter((k) => k.a && k.b && (k.a === item || k.b === item) && isOpen(issues.get(k.guid))); }; // a clash whose other item has gone from the model is not cleared by a move

export function coordination_options(bus, a = {}) {
  const n = navis(bus), h = heavyOf(bus) || fail("the shapes around the clashes are not loaded: open the file from Navisworks again", "unavailable");
  const clear = Math.min(0.5, Math.max(0, (a.clearance_mm ?? 25) / 1000)), step = Math.min(0.5, Math.max(0.005, (a.step_mm ?? 25) / 1000)), max = Math.min(REACH, Math.max(step, (a.max_mm ?? 600) / 1000));
  let items, short = ""; if (a.item) { n.items[a.item] || fail(`no item ${a.item}`, "no_such_element"); items = [a.item]; } else { const k = n.clashes.find((x) => x.guid === String(a.clash).toLowerCase()) || fail("give clash (its guid) or item", "no_such_element"); items = [k.a, k.b].filter(Boolean); if (items.length < 2) short = "one of the two items is no longer in the model: run the clash test again in Navisworks"; const m = items.filter((i) => movable(n.items[i])); if (m.length) items = m; }
  const options = [];
  for (const item of items) {
    const x = n.items[item], ks = partners(bus, n, item), others = [...new Set(ks.map((k) => (k.a === item ? k.b : k.a)))]; if (!others.length) continue;
    const size = [0, 1, 2].map((k) => x.box[k + 3] - x.box[k]), run = size.indexOf(Math.max(...size)), long = size[run] > 3 * Math.max(...size.filter((_, k) => k !== run)); // a run is not moved along itself
    const floor = n.levels.filter((l) => l.elevation <= x.box[2] + 0.3).sort((p, q) => q.elevation - p.elevation)[0];
    for (const [, k, s] of DIRS) { if (long && k === run) continue; let best = null;
      for (let q = step; q <= max + 1e-9; q += step) { const d = [0, 0, 0]; d[k] = s * q; const r = tryMove(n, h, item, others, d, clear); if (r.left.length) continue; if (!best || r.count < best.count) best = { d, ...r }; if (!r.count) break; }
      if (best) { const z = ks[0] && n.zones[ks[0].zone].box, b = shifted(x.box, best.d); options.push({ item, name: label(x), move_mm: best.d.map(mm), words: words(best.d), clears: ks.length, touches: best.hits, touches_count: best.count, ...(floor ? { above_floor_mm: mm(b[2] - floor.elevation), floor: floor.name } : {}), ...(z ? { stays_in_zone: k === 2 || (b[k] >= z[k] - 0.01 || x.box[k] < z[k]) && (b[k + 3] <= z[k + 3] + 0.01 || x.box[k + 3] > z[k + 3]) } : {}) }); } }
  }
  options.sort((p, q) => p.touches_count - q.touches_count || Math.hypot(...p.move_mm) - Math.hypot(...q.move_mm) || (p.item < q.item ? -1 : 1));
  return { options: short ? [] : options.slice(0, 12), ...(short ? { reason: short } : {}), clearance_mm: mm(clear), searched_to_mm: mm(max), surroundings_complete: h.complete,
    note: `Straight moves only, checked against the clashing items' own shapes and the outer boxes of what stands within ${REACH} m. What the item is connected to has to follow, and slopes, supports and access are for a person to judge.` };
}

const CLASS = [[/duct/i, "IfcDuctSegment", "M"], [/pipe|sprinkler/i, "IfcPipeSegment", "P"], [/cable|conduit|tray/i, "IfcCableCarrierSegment", "E"], [/framing|beam/i, "IfcBeam", "S"], [/column/i, "IfcColumn", "S"], [/wall/i, "IfcWall", "A"], [/floor|slab/i, "IfcSlab", "S"]];
/** The item in its new place, as an element of the BIMja model: a round run for a pipe or conduit along an axis, else its outer box. */
function model(bus, n, item, d, cmd, name) {
  const x = n.items[item], b = shifted(x.box, d), R = (v) => Math.round(v * 10) / 10, to = frame(bus, n), L = (p) => to(p).map(R), size = [0, 1, 2].map((k) => b[k + 3] - b[k]), run = size.indexOf(Math.max(...size)), [i, j] = [0, 1, 2].filter((k) => k !== run), [, cls, disc] = CLASS.find(([re]) => re.test(x.category || "")) || [, "IfcBuildingElementProxy", x.discipline];
  const at = bus.model.level(bus.model.defaultLevel()).elevation, base = { ifc_class: cls, ...(/^[ASMEPCLF]$/.test(x.discipline || disc) ? { discipline: x.discipline || disc } : {}), name: `${name || x.name} (moved)`.slice(0, 120), params: { SourceFile: (x.file || n.document).slice(0, 80), ...(x.revit_id ? { RevitId: x.revit_id } : {}) } };
  const mid = (k) => (b[k] + b[k + 3]) / 2, put = (c) => (r) => bus.handlers.get(c).run(r, cmd, bus);
  if (/pipe|conduit|sprinkler/i.test(x.category || "") && size[run] > 3 * size[i] && Math.abs(size[i] - size[j]) < 0.05 * Math.max(size[i], size[j]) + 0.002) {
    const ends = [b[run], b[run + 3]].map((v) => { const p = [mid(0), mid(1), mid(2)]; p[run] = v; const q = L(p); return [q[0], q[1], q[2] - at]; }), r = (size[i] + size[j]) * 250;
    return { ...put("sweep")({ ...base, profile: Array.from({ length: 16 }, (_, k) => [r * Math.cos((k * Math.PI) / 8), r * Math.sin((k * Math.PI) / 8)]), path: ends }), shape: "round run" };
  }
  const c = [[b[0], b[1]], [b[3], b[1]], [b[3], b[4]], [b[0], b[4]]].map(([p, q]) => L([p, q, b[2]])); return { ...put("mass")({ ...base, outline: c.map((q) => [q[0], q[1]]), base: R(c[0][2] - at), height: Math.max(10, R(size[2] * 1000)) }), shape: "outer box" };
}

export function coordination_resolve(bus, a, cmd) {
  const n = navis(bus), issues = issueOf(bus), status = a.status || "Resolved"; if (!["Resolved", "Closed", "In progress", "Open"].includes(status)) fail("status must be Resolved, Closed, In progress or Open"); a.at ||= stamp();
  let ks, said, made = null;
  if (a.item && a.move_mm) {
    n.items[a.item] || fail(`no item ${a.item}`, "no_such_element"); const d = (nums(a.move_mm, 3) || fail("move_mm must be [x, y, z] in mm")).map((v) => v / 1000), h = heavyOf(bus) || fail("the shapes around the clashes are not loaded: open the file from Navisworks again", "unavailable");
    const all = partners(bus, n, a.item), others = [...new Set(all.map((k) => (k.a === a.item ? k.b : k.a)))], r = tryMove(n, h, a.item, others, d, 0); ks = all.filter((k) => !r.left.includes(k.a === a.item ? k.b : k.a));
    if (!ks.length) fail("this move clears none of the item's open clashes", "would_overlap");
    if (a.model !== false) made = model(bus, n, a.item, d, cmd, a.name);
    said = `Move ${label(n.items[a.item])} ${words(d)}.${r.count ? ` It then touches ${r.count} more ${r.count === 1 ? "item" : "items"}: check that.` : ""}${made ? ` Modelled in BIMja as ${made.id} (${made.shape}).` : ""}`;
    n.fixes.push({ item: a.item, move_mm: d.map(mm), clashes: ks.map((k) => k.guid), ...(made ? { element: made.id } : {}), at: a.at, by: text(a.by, 60) || cmd?.actor || "human" });
  } else {
    const want = new Set([].concat(a.clashes || a.clash || []).map((g) => String(g).toLowerCase())); ks = n.clashes.filter((k) => want.has(k.guid) || (a.zone && k.zone === a.zone && isOpen(issues.get(k.guid)))); if (!ks.length) fail("give clash, clashes or zone, or item with move_mm", "no_such_element");
    if (DONE.test(status) && !text(a.comment, 1000) && !a.elements) fail("say how it was resolved: a comment, the ids of what you modelled (elements), or item with move_mm");
    for (const id of a.elements || []) if (!bus.model.data.elements[id]) fail(`no element ${id}`, "no_such_element"); if (a.elements?.length) said = `Modelled in BIMja: ${a.elements.join(", ")}.`;
  }
  const words_ = [said, text(a.comment, 1000)].filter(Boolean).join(" "), who = text(a.by, 60) || cmd?.actor || "human";
  for (const k of ks) { const t = issues.get(k.guid); if (!t) continue; t.status = status; t.modified = a.at; t.modifiedBy = who; if (words_) (t.comments ||= []).push({ guid: uuid(`${cmd?.id}|${k.guid}`), date: a.at, author: who, text: words_ }); }
  return { clashes: ks.map((k) => k.guid), status, ...(made ? { element: made.id, shape: made.shape } : {}), ...(words_ ? { comment: words_ } : {}) };
}

/** The decisions as BCF 2.1, for Get decisions in Navisworks and for any other BCF tool. */
export function coordination_export(bus) {
  const n = navis(bus), issues = issueOf(bus), topics = [];
  for (const k of n.clashes) { const t = issues.get(k.guid); if (!t) continue; const { elements, zone, ...rest } = t, d = [1, 1, -0.7], l = Math.hypot(...d), p = k.point.map((v, i) => v - (d[i] / l) * 4);
    topics.push({ ...rest, viewpoints: [{ guid: uuid(`view|${k.guid}`), selection: elements || [], camera: { position: p, direction: d.map((v) => v / l), up: [0, 0, 1], fov: 50 } }] }); }
  const u = exportBCF(topics); let s = ""; for (let i = 0; i < u.length; i += 0x8000) s += String.fromCharCode(...u.subarray(i, i + 0x8000));
  return { base64: btoa(s), topics: topics.length, resolved: topics.filter((t) => DONE.test(t.status)).length, name: `${n.document.replace(/\.[^.]+$/, "").replace(/[^\w.-]+/g, "_").slice(0, 60)}-decisions.bcfzip` };
}
