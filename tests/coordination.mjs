// Clashes by zone gate: the file the Navisworks add-in writes is read, studied, given moves that fit, decided, modelled and
// sent back as BCF. The first file is one the add-in's own test run wrote; the others are built here. All models are invented.
import assert from "assert/strict"; import fs from "fs";
import { Bus } from "../src/core/bus.js"; import { installCore } from "../src/core/handlers.js";
import { zip } from "../src/coord/zip.js"; import { importBCF } from "../src/coord/bcf.js"; import { heavyOf } from "../src/coord/by-zone.js";

const make = () => installCore(new Bus());
const run = async (bus, name, args = {}, o = {}) => { await bus.prepare?.[name]?.(args); return bus.execute({ name, args, actor: "human", ...o }); };
const ok = async (p) => { const r = await p; assert.ok(r.ok, JSON.stringify(r.refusals)); return r.data?.then ? await r.data : r.data; };
const refused = async (p, code) => { const r = await p; assert.ok(!r.ok, "should be refused"); if (code) assert.equal(r.refusals[0].code, code, r.refusals[0].message); return r.refusals[0].message; };
const b64 = (u) => Buffer.from(u).toString("base64"), pack = (p) => b64(zip([{ name: "bcf.version", data: "<Version/>" }, { name: "bimja-coordination.json", data: JSON.stringify(p) }]));
const G = (n) => `${String(n).padStart(8, "0")}-0000-4000-8000-000000000000`;

// ---------- the add-in's own file ----------
{
  const bus = make(), file = b64(fs.readFileSync(new URL("./fixtures/coordination.bcfzip", import.meta.url)));
  await refused(run(bus, "coordination_study"), "no_such_element");
  const r = await ok(run(bus, "coordination_import", { base64: file })); assert.deepEqual([r.clashes, r.zones, r.added, r.updated], [5, 3, 5, 0]);
  const log = JSON.stringify(bus.extra); assert.ok(!log.includes("mesh") && !log.includes("around\":[") && log.length < 12000, "triangles and surroundings stay out of the project");
  const s = await ok(run(bus, "coordination_study")); assert.equal(s.open, 5); assert.deepEqual(s.zones.map((z) => z.source).sort(), ["grid", "room", "room"]); assert.match(s.zones_from, /beside a room/);
  const out = await ok(run(bus, "coordination_export")), back = await importBCF(Buffer.from(out.base64, "base64")); assert.ok(back.ok); assert.equal(back.topics.length, 5);
  assert.deepEqual(new Set(back.topics.map((t) => t.guid)), new Set(bus.extra.coord.navis.clashes.map((k) => k.guid)), "the clash guids come back unchanged");
}

// ---------- a corridor: a duct through a beam, a cable tray under it, a pipe across it ----------
const O = [0, 0, 0], beam = [2, 0, 3, 2.3, 6, 3.5], duct = [0, 2, 2.9, 5, 2.6, 3.2], tray = [0, 2.1, 2.55, 5, 2.4, 2.6], pipe = [4, 0, 3.0, 4.1, 6, 3.1], pump = [0.5, 4, 0, 1.5, 5, 1.2];
const move = (b, d) => b.map((v, i) => v + d[i % 3]);
const corridor = (d = O, over = {}) => ({ format: "bimja-coordination", version: 1, created: "2026-12-26T10:00:00Z", source: { document: "corridor.nwf" }, origin: d, zones_from: "Clashes placed: 3 in or beside a room.", levels: [{ name: "Level 1", elevation: d[2] }],
  zones: [{ id: "room:1", name: "1.01 Corridor", level: "Level 1", source: "room", box: move([0, 0, 0, 5, 6, 3.6], d) }, { id: "room:2", name: "1.02 Plant", level: "Level 1", source: "room" }],
  items: [{ id: "i1", name: "Supply duct", category: "Ducts", discipline: "M", box: move(duct, d), revit_id: "7001", ifc_guid: "2O2Fr$t4X7Zf8NOew3FLOH" }, { id: "i2", name: "Beam", category: "Structural Framing", discipline: "S", box: move(beam, d) }, { id: "i3", name: "Chilled water pipe", category: "Pipes", discipline: "P", box: move(pipe, d) }, { id: "i4", name: "Pump", category: "Mechanical Equipment", discipline: "M", box: move(pump, d) }],
  clashes: [{ guid: G(1), name: "Clash1", test: "MEP v Structure", type: "Hard", status: "New", distance: -0.2, point: move([2.15, 2.3, 3.1, 0, 0, 0], d).slice(0, 3), zone: "room:1", a: "i1", b: "i2" }, { guid: G(2), name: "Clash2", test: "MEP v MEP", type: "Hard", status: "Reviewed", distance: -0.1, point: move([4.05, 2.3, 3.05, 0, 0, 0], d).slice(0, 3), zone: "room:1", a: "i3", b: "i1" },
    { guid: G(3), name: "Clash3", test: "MEP v MEP", type: "Hard", status: "New", distance: -0.02, point: move([1, 4.5, 1, 0, 0, 0], d).slice(0, 3), zone: "room:2", a: "i4", b: null }],
  around: [[...move(beam, d), "S"], [...move(tray, d), "E"], [...move(duct, d), "M"]], around_complete: true, left_out: 0, ...over });

const bus = make(); await ok(run(bus, "coordination_import", { base64: pack(corridor()) }));
{ // study
  const s = await ok(run(bus, "coordination_study")), z = s.zones[0]; assert.equal(z.name, "1.01 Corridor"); assert.equal(z.deepest_mm, 200); assert.deepEqual(z.pairs, { "M-S": 1, "M-P": 1 });
  assert.equal(z.most.item, "i1", "the duct is in both"); assert.equal(z.most.clashes, 2); assert.equal(z.most.free_mm.down, 300, "0.3 m down to the tray"); assert.equal(z.most.free_mm.up, 1500);
  assert.equal(bus.extra.coord.issues.find((t) => t.guid === G(2)).status, "In progress", "Reviewed in Navisworks is in progress here"); assert.equal((await ok(run(bus, "coordination_study", { zone: "1.01 Corridor" }))).zones[0].list.length, 2); await refused(run(bus, "coordination_study", { zone: "9" }), "no_such_element");
}
let best;
{ // moves
  const r = await ok(run(bus, "coordination_options", { clash: G(1) })); assert.equal(r.surroundings_complete, true); assert.ok(r.options.every((o) => o.item === "i1"), "the beam is not offered a move"); assert.ok(r.options.every((o) => o.move_mm[0] === 0), "a run is not moved along itself");
  best = r.options[0]; assert.deepEqual(best.move_mm, [0, 0, -225], "the shortest: 25 mm under the beam and the pipe, 75 mm above the tray"); assert.equal(best.touches_count, 0); assert.equal(best.above_floor_mm, 2675);
  assert.ok(!r.options.some((o) => o.move_mm[2] > 0), "over the beam is further than the 600 mm looked at"); assert.deepEqual((await ok(run(bus, "coordination_options", { clash: G(1), max_mm: 800 }))).options.find((o) => o.move_mm[2] > 0).move_mm, [0, 0, 625]);
  const wide = await ok(run(bus, "coordination_options", { item: "i1", clearance_mm: 100 })); assert.ok(wide.options.find((o) => o.move_mm[2] < 0).touches.E, "with 100 mm clear all round, the tray is in the way below");
  const gone = await ok(run(bus, "coordination_options", { clash: G(3) })); assert.equal(gone.options.length, 0); assert.match(gone.reason, /no longer in the model/); await refused(run(bus, "coordination_options", { clash: G(9) }), "no_such_element");
}
{ // decide: the fix is modelled, both clashes get the decision, undo takes all of it back
  await refused(run(bus, "coordination_resolve", { clash: G(1) }), "bad_arg"); await refused(run(bus, "coordination_resolve", { item: "i1", move_mm: [0, 0, 10] }), "would_overlap"); await refused(run(bus, "coordination_resolve", { clash: G(1), elements: ["none"] }), "no_such_element");
  const r = await ok(run(bus, "coordination_resolve", { item: "i1", move_mm: best.move_mm, by: "Coordinator" })); assert.equal(r.clashes.length, 2); assert.equal(r.shape, "outer box");
  const e = bus.model.data.elements[r.element]; assert.equal(e.ifc_class, "IfcDuctSegment"); assert.equal(e.discipline, "M"); assert.equal(e.params.RevitId, "7001"); assert.equal(e.height, 300); assert.equal(bus.model.level(e.level).elevation + (e.base || 0), 2675); assert.deepEqual(e.outline.map((p) => p.map(Math.round)), [[0, 2000], [5000, 2000], [5000, 2600], [0, 2600]]);
  const t = bus.extra.coord.issues.find((x) => x.guid === G(1)); assert.equal(t.status, "Resolved"); assert.match(t.comments.at(-1).text, /down 225 mm.*Modelled in BIMja/); assert.equal(t.comments.at(-1).author, "Coordinator");
  await ok(run(bus, "undo")); assert.ok(!bus.model.data.elements[r.element]); assert.equal(bus.extra.coord.issues.find((x) => x.guid === G(1)).status, "Open"); await ok(run(bus, "redo")); assert.equal(bus.extra.coord.issues.find((x) => x.guid === G(1)).status, "Resolved");
  const p = await run(bus, "coordination_resolve", { clash: G(3), comment: "reroute" }, { actor: "agent:test", apply: false }); assert.ok(p.proposal || p.ok); assert.notEqual(bus.extra.coord.issues.find((x) => x.guid === G(3)).status, "Resolved", "an agent proposes; a person applies");
  await ok(run(bus, "coordination_resolve", { clash: G(3), status: "In progress", comment: "Can stay: inside the insulation" }));
}
{ // the way back, and the same clashes found again
  const out = await ok(run(bus, "coordination_export")); assert.deepEqual([out.topics, out.resolved], [3, 2]); const t = (await importBCF(Buffer.from(out.base64, "base64"))).topics.find((x) => x.guid === G(1)); assert.equal(t.status, "Resolved"); assert.match(t.comments[0].text, /Move Supply duct/); assert.equal(t.viewpoints.length, 1);
  assert.equal((await ok(run(bus, "coordination_export"))).base64, out.base64, "the same decisions give the same file");
  const later = corridor(O, { created: "2026-12-27T10:00:00Z" }); later.clashes = later.clashes.slice(0, 1); const r = await ok(run(bus, "coordination_import", { base64: pack(later) })); assert.deepEqual([r.added, r.updated, r.open_again, r.not_in_file], [0, 1, 1, 2]);
  const x = bus.extra.coord.issues; assert.equal(x.length, 3, "nothing is lost"); assert.equal(x.find((k) => k.guid === G(1)).status, "Open"); assert.match(x.find((k) => k.guid === G(1)).comments.at(-1).text, /still in corridor\.nwf/); assert.equal(x.find((k) => k.guid === G(2)).status, "Resolved"); assert.equal(x.find((k) => k.guid === G(2)).zone, undefined, "it moves to the Issues list");
}
{ // a pipe becomes a round run; a clash with nothing modelled needs its reason
  const b = make(); await ok(run(b, "coordination_import", { base64: pack(corridor()) })); const o = (await ok(run(b, "coordination_options", { item: "i3" }))).options[0], r = await ok(run(b, "coordination_resolve", { item: "i3", move_mm: o.move_mm })); assert.equal(r.shape, "round run"); assert.equal(b.model.data.elements[r.element].ifc_class, "IfcPipeSegment");
  const saved = JSON.parse(JSON.stringify(await ok(run(b, "save")))), c = make(); await ok(run(c, "load_project", { project: saved })); assert.equal(c.extra.coord.navis.clashes.length, 3, "saved with the project"); assert.equal((await ok(run(c, "coordination_study"))).total, 3);
  assert.ok(!JSON.stringify(saved).includes("base64"), "the file itself is not kept in the log");
}
{ // map coordinates: near the origin without a georeference, in place with one
  const far = [512000, 5412000, 80], b = make(), r = await ok(run(b, "coordination_import", { base64: pack(corridor(far)) })); assert.deepEqual(r.moved_near_origin_m, [-512002, -5412002, 0]); const e = await ok(run(b, "coordination_resolve", { item: "i1", move_mm: [0, 0, -225] })), x = b.model.data.elements[e.element]; assert.ok(x.outline.flat().every((v) => Math.abs(v) < 10000), "drawn near the origin");
  const g = make(); g.extra.geo = { anchor: { easting: 512000, northing: 5412000, height: 80, rotation_deg: 90, scale: 1 } }; const q = await ok(run(g, "coordination_import", { base64: pack(corridor(far)) })); assert.equal(q.moved_near_origin_m, undefined); const y = g.model.data.elements[(await ok(run(g, "coordination_resolve", { item: "i1", move_mm: [0, 0, -225] }))).element];
  assert.deepEqual(y.outline[0].map(Math.round), [2000, 0], "turned into the project's own frame"); assert.equal(g.model.level(y.level).elevation + (y.base || 0), 2675);
}
{ // files that are not what they say
  const b = make(); assert.match(await refused(run(b, "coordination_import", { base64: b64(Buffer.from("hello")) })), /not a clash file/); assert.match(await refused(run(b, "coordination_import", { base64: b64(zip([{ name: "a.txt", data: "x" }])) })), /no zones/); assert.match(await refused(run(b, "coordination_import", { base64: pack(corridor(O, { version: 2 })) })), /newer/); assert.match(await refused(run(b, "coordination_import", { base64: pack(corridor(O, { clashes: [] })) })), /no clashes/); await refused(run(b, "coordination_import", {}));
  const bad = corridor(); bad.items[0].mesh = [0, 0, 0]; bad.items[0].faces = [0, 5, 9]; bad.items[1].name = "<img src=x onerror=1>"; bad.clashes.push({ guid: "../x", point: O, zone: "room:1", a: "i1" }, { guid: G(8), point: ["a"], zone: "room:1", a: "i1" }); const r = await ok(run(b, "coordination_import", { base64: pack(bad) })); assert.equal(r.clashes, 3); assert.equal(heavyOf(b).tris.size, 0, "a broken mesh is left out; its box stands in");
}
{ // thousands of clashes stay quick
  const n = 2000, p = corridor(), b = make(); p.items = []; p.clashes = []; p.around = []; p.zones = Array.from({ length: 40 }, (_, z) => ({ id: `r${z}`, name: `Room ${z}`, source: "room" })); for (let i = 0; i < n; i++) { const x = (i % 50) * 6, y = Math.floor(i / 50) * 7; p.items.push({ id: `a${i}`, name: "Duct", discipline: "M", category: "Ducts", box: move(duct, [x, y, 0]) }, { id: `b${i}`, name: "Beam", discipline: "S", box: move(beam, [x, y, 0]) }); p.clashes.push({ guid: G(100 + i), name: `C${i}`, status: "New", distance: -0.2, point: [x + 2, y + 2, 3], zone: `r${i % 40}`, a: `a${i}`, b: `b${i}` }); p.around.push([...move(beam, [x, y, 0]), "S"]); }
  const t0 = performance.now(); await ok(run(b, "coordination_import", { base64: pack(p) })); await ok(run(b, "coordination_study")); const t1 = performance.now(); const o = await ok(run(b, "coordination_options", { clash: G(100) })); assert.ok(o.options.length); const t2 = performance.now(); assert.ok(t1 - t0 < 8000 && t2 - t1 < 3000, `${t1 - t0} ms, ${t2 - t1} ms`);
  console.log(`ok coordination: zones, study, moves, fix modelled, decisions back as BCF; 2,000 clashes read and studied in ${Math.round(t1 - t0)} ms, moves for one in ${Math.round(t2 - t1)} ms`);
}
