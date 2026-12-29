// Structural and editing commands (column, beam, stair, pitched_roof, copy, rotate), their schedules and IFC classes,
// and presentation scenes (saved with the project, undoable, ordered). Volumes are checked against hand calculations.
import assert from "node:assert/strict";
import { Bus } from "../src/core/bus.js";
import { installCore } from "../src/core/handlers.js";
import { solidOf } from "../src/author/solids.js";
import { exportIFC } from "../src/author/ifc-export.js";
import { SAMPLE_HOUSE, SAMPLE_FRAME } from "./fixtures/house.js";

const bus = installCore(new Bus()); const ex = (name, args = {}) => bus.execute({ name, args, actor: "human", apply: true });
const ok = (r, what) => { assert.ok(r.ok, `${what}: ${JSON.stringify(r.refusals || r.error)}`); return r.data; };
const refusal = (r) => { assert.equal(r.ok, false); return r.refusals[0].code; };
const near = (a, b, tol, what) => assert.ok(Math.abs(a - b) <= tol, `${what}: ${a} vs ${b}`);
const el = (id) => bus.model.data.elements[id];

ok(ex("walls", { points: [[0, 0], [10000, 0], [10000, 8000], [0, 8000]], closed: true }), "walls");
// column: to the level above (3 m), marks count up, round columns are 24-gons
const c1 = ok(ex("column", { at: [0, 0], width: 300, depth: 450 }), "column"); near(c1.volume_m3, 0.3 * 0.45 * 3, 1e-3, "column volume"); assert.equal(c1.mark, "C01"); assert.equal(el(c1.id).ifc_class, "IfcColumn"); assert.equal(el(c1.id).discipline, "S");
const c2 = ok(ex("column", { at: [5000, 0], diameter: 400, height: 2500 }), "round column"); assert.equal(c2.mark, "C02"); near(c2.volume_m3, Math.PI * 0.2 * 0.2 * 2.5, 0.01, "round column volume"); near(c2.height_m, 2.5, 1e-6, "height");
assert.equal(refusal(ex("column", { at: [0, 0], width: 10 })), "bad_arg");
// beam: top at the level above, hangs below it
const b1 = ok(ex("beam", { start: [0, 0], end: [10000, 0], width: 230, depth: 450 }), "beam"); near(b1.volume_m3, 0.23 * 0.45 * 10, 1e-3, "beam volume"); const bs = solidOf(el(b1.id)); near(bs.zmax, 3000, 1e-6, "beam top"); near(bs.zmin, 2550, 1e-6, "beam soffit");
assert.equal(refusal(ex("beam", { start: [0, 0], end: [50, 0] })), "bad_arg");
// stair: risers divide the storey height exactly; a 150 mm waist under each step
const s1 = ok(ex("stair", { start: [2000, 2000], dir_deg: 90, width: 1000 }), "stair"); assert.equal(s1.risers, 18); near(s1.riser_mm * s1.risers, 3000, 1, "risers reach the level above"); near(s1.height_m, 3, 1e-6, "stair height");
const ss = solidOf(el(s1.id)); near(ss.ymax - ss.ymin, 18 * 270, 1e-3, "run along +y"); near(ss.xmax - ss.xmin, 1000, 1e-3, "width");
assert.equal(refusal(ex("stair", { start: [0, 0], risers: 1 })), "bad_arg");
// the stair keeps its riser, going and width on the element, so the code check judges it instead of "cannot check"
{ const p = el(s1.id).params; assert.equal(p.riser, s1.riser_mm); assert.equal(p.going, 270); assert.equal(p.width, 1000);
  const cc = ok(ex("code_check"), "code check").results.filter((x) => /STAIR/.test(x.rule) && x.status !== "not_applicable"); assert.ok(cc.length > 0, "the stair is checked"); assert.ok(cc.every((x) => x.status !== "cannot_check"), "stair dimensions are read"); }
// pitched roof: two sloping slabs of the given thickness; volume = 2 x slope length x thickness x ridge length
const g = ok(ex("pitched_roof", { shape: "gable", pitch_deg: 30, overhang: 400, thickness: 150 }), "gable"); near(g.volume_m3, (2 * (4400 / Math.cos(Math.PI / 6)) * 150 * 10800) / 1e9, 0.01, "gable volume");
near(g.rise_m, 4 * Math.tan(Math.PI / 6), 1e-3, "ridge rise"); assert.deepEqual(g.plan_m, [10, 8]); assert.equal(g.gables.length, 2); assert.equal(el(g.id).ifc_class, "IfcRoof"); assert.equal(el(g.gables[0]).ifc_class, "IfcWall");
const gs = solidOf(el(g.id)); near(gs.xmin, -400, 1e-3, "overhang past the gable"); near(gs.ymin, -400, 1e-3, "eave overhang"); // the ridge runs along the long (x) side
const mono = ok(ex("pitched_roof", { shape: "mono", pitch_deg: 10, ridge: "short", gables: false, boundary: [[20000, 0], [26000, 0], [26000, 4000], [20000, 4000]] }), "mono"); near(mono.rise_m, 6 * Math.tan(Math.PI / 18), 1e-3, "mono rise across the long side"); assert.equal(mono.gables.length, 0);
assert.equal(refusal(ex("pitched_roof", { shape: "dome" })), "bad_arg");
// copy: a wall takes its openings; columns get the next marks; count makes a row; to_level moves storeys
ok(ex("door", { wall: "W1", offset: 2000 }), "door");
const cp = ok(ex("copy", { ids: ["W1", c1.id], by: [0, 12000], count: 2 }), "copy"); assert.equal(cp.ids.length, 6, "2 walls, 2 doors, 2 columns");
const walls = cp.ids.filter((id) => el(id).kind === "wall"); assert.deepEqual(el(walls[1]).a, [0, 24000]); assert.equal(bus.model.hosted(walls[0]).length, 1);
const cols = cp.ids.filter((id) => el(id).ifc_class === "IfcColumn").map((id) => el(id).mark); assert.deepEqual(cols, ["C03", "C04"]);
const up = ok(ex("copy", { ids: [c2.id], to_level: "L2" }), "copy to level"); assert.equal(el(up.ids[0]).level, "L2");
assert.equal(refusal(ex("copy", { ids: ["W1"] })), "bad_arg"); assert.equal(refusal(ex("copy", { ids: ["nope"], by: [1000, 0] })), "no_such_element");
// rotate: a wall about a point; a solid about its own middle keeps its volume
ok(ex("rotate", { ids: [walls[1]], angle_deg: 90, center: [0, 24000] }), "rotate wall"); near(el(walls[1]).b[0], 0, 1e-3, "rotated x"); near(el(walls[1]).b[1], 34000, 1e-3, "rotated y");
const v0 = solidOf(el(b1.id)).volume; ok(ex("rotate", { ids: [b1.id], angle_deg: 30 }), "rotate beam"); near(solidOf(el(b1.id)).volume, v0, 1000, "volume kept (mm³)");
assert.equal(refusal(ex("rotate", { ids: ["D1"], angle_deg: 10 })), "no_such_element");
// schedules and IFC
const sc = ok(ex("schedule", { kind: "column" }), "column schedule"); assert.equal(sc.length, 5); assert.equal(sc[0].mark, "C01"); assert.ok(sc[0].volume_m3 > 0);
assert.equal(ok(ex("schedule", { kind: "beam" }), "beam schedule")[0].length_m, 10); assert.equal(ok(ex("schedule", { kind: "stair" }), "stair schedule").length, 1);
const ifc = exportIFC(bus.model, {}); for (const cls of ["IFCCOLUMN", "IFCBEAM", "IFCSTAIR", "IFCROOF"]) assert.ok(ifc.includes(`=${cls}(`) || ifc.includes(`= ${cls}(`), `${cls} in the IFC export`);
// the sample frame builds on the sample house as one undo step
const b2 = installCore(new Bus()); const run2 = (name, args) => b2.execute({ name, args, actor: "human" });
assert.ok(run2("script", { commands: SAMPLE_HOUSE }).ok); const n0 = Object.keys(b2.model.data.elements).length; const fr = run2("script", { commands: SAMPLE_FRAME }); assert.ok(fr.ok, JSON.stringify(fr.refusals));
assert.ok(Object.keys(b2.model.data.elements).length >= n0 + 12); run2("undo", {}); assert.equal(Object.keys(b2.model.data.elements).length, n0);

// ---------- presentation scenes ----------
const cam = (x) => ({ position: [x, 12, 20], target: [5, 1.5, -4], fov: 45 });
assert.equal(refusal(ex("scene", { title: "No view" })), "bad_arg", "headless needs a camera");
const a = ok(ex("scene", { title: "  Arrival  ", note: "From the street", camera: cam(10) }), "scene"); assert.equal(a.id, "SC1"); assert.equal(a.title, "Arrival");
const b = ok(ex("scene", { camera: cam(-10), section: 0.4, xray: true }), "scene 2"); assert.equal(b.title, "Scene 2");
ok(ex("scene", { title: "Roof", camera: cam(0) }), "scene 3");
let list = ok(ex("scenes"), "scenes"); assert.deepEqual(list.map((x) => x.id), ["SC1", "SC2", "SC3"]); assert.equal(list[1].section, 0.4); assert.equal(list[1].xray, true); assert.equal(list[0].thumb, undefined);
ok(ex("scene", { id: "SC2", title: "Plan cut" }), "rename"); ok(ex("scene", { move: "SC3", to: 1 }), "move"); list = ok(ex("scenes"), "scenes");
assert.deepEqual(list.map((x) => x.title), ["Roof", "Arrival", "Plan cut"]); assert.deepEqual(list[2].camera.position, [-10, 12, 20], "an edit keeps the camera");
ok(ex("scene", { id: "SC2", camera: cam(3), thumb: "data:image/jpeg;base64,AAAA" }), "recapture"); assert.equal(ok(ex("scenes", { thumbs: true }), "thumbs")[2].thumb, "data:image/jpeg;base64,AAAA");
assert.equal(refusal(ex("scene", { camera: { position: [0, 0], target: [0, 0, 0] } })), "bad_arg"); assert.equal(refusal(ex("scene", { camera: cam(1), section: 2 })), "bad_arg"); assert.equal(refusal(ex("scene", { delete: "SC9" })), "no_such_element");
ok(ex("scene", { delete: "SC1" }), "delete"); assert.equal(ok(ex("scenes"), "scenes").length, 2); ex("undo"); assert.equal(ok(ex("scenes"), "scenes").length, 3, "undo restores the scene");
// recapturing a scene takes the live section cut and x-ray with the camera; a plain title edit keeps them
{ const keep = bus.present.capture; bus.present.capture = () => ({ camera: cam(7), section: 0.25, xray: true });
  ok(ex("scene", { id: "SC3", title: "Renamed" }), "title edit"); let sc = ok(ex("scenes"), "scenes").find((x) => x.id === "SC3"); assert.equal(sc.section, 1, "a title edit keeps the section"); assert.equal(sc.xray, false);
  ok(ex("scene", { id: "SC3", recapture: true }), "recapture live"); sc = ok(ex("scenes"), "scenes").find((x) => x.id === "SC3"); assert.equal(sc.section, 0.25, "recapture takes the live section"); assert.equal(sc.xray, true, "recapture takes the live x-ray");
  bus.present.capture = keep; }
// ---------- upright and concave faces are drawn whole: a steel section's ends, a gusset plate; describe after a boolean ----------
{ const { buildAuthored } = await import("../src/author/build3d.js"), { modelTriangles } = await import("../src/docs/mesh.js"); const b3 = installCore(new Bus()); await (await import("../src/author/kernel.js")).loadKernel(); const run3 = (name, args) => ok(b3.execute({ name, args, actor: "human" }), name);
  const I = [[-100, -250], [100, -250], [100, -234], [5, -234], [5, 234], [100, 234], [100, 250], [-100, 250], [-100, 234], [-5, 234], [-5, -234], [-100, -234]];
  const ids = [run3("sweep", { profile: I, path: [[0, 0, 0], [6000, 0, 0]], ifc_class: "IfcBeam" }).id, run3("sweep", { profile: I, path: [[0, 0, 0], [3000, 4000, 2500]] }).id,
    run3("mesh", { verts: [[0, 0, 0], [800, 0, 0], [850, 0, 80], [780, 0, 250], [0, 0, 190], [0, 12, 0], [800, 12, 0], [850, 12, 80], [780, 12, 250], [0, 12, 190]], faces: [[0, 1, 2, 3, 4], [9, 8, 7, 6, 5], [0, 5, 6, 1], [1, 6, 7, 2], [2, 7, 8, 3], [3, 8, 9, 4], [4, 9, 5, 0]] }).id];
  const area = (P) => { let s = 0; for (let i = 0; i < P.length; i += 9) { const u = [0, 1, 2].map((k) => P[i + 3 + k] - P[i + k]), v = [0, 1, 2].map((k) => P[i + 6 + k] - P[i + k]); s += Math.hypot(u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]) / 2; } return s; };
  const volume = (P) => { let s = 0; for (let i = 0; i < P.length; i += 9) s += (P[i] * (P[i + 4] * P[i + 8] - P[i + 5] * P[i + 7]) + P[i + 1] * (P[i + 5] * P[i + 6] - P[i + 3] * P[i + 8]) + P[i + 2] * (P[i + 3] * P[i + 7] - P[i + 4] * P[i + 6])) / 6; return s; };
  const seen = buildAuthored(b3.model), tris = modelTriangles(b3.model);
  for (const id of ids) { const e = b3.model.data.elements[id], sol = solidOf(e), P = seen.children.find((m) => m.userData.authoredId === id).geometry.attributes.position.array; near(area(P), sol.area / 1e6, 1e-3, `${id}: every face is in the 3D view (m²)`); near(volume(P), sol.volume / 1e9, 1e-4, `${id}: and faces outwards (m³)`); near(area(tris.find((t) => t.id === id).tris) / 1e6, sol.area / 1e6, 1e-3, `${id}: and in drawings`); }
  run3("boolean", { base: ids[0], tools: [{ shape: "box", min: [-10, -110, 200], max: [120, 110, 260] }], op: "difference" }); assert.equal(run3("describe").authored.counts.mass, 3, "describe works on a model with a cut solid"); }
const saved = bus.saveProject(); assert.equal(saved.extra.present.scenes.length, 3, "scenes are saved with the project");
// mirror: every shape against its vertices mirrored by hand; walls keep their sides, doors their place and swing
{ const { mirrorSpec, specSolid } = await import("../src/author/solids.js"); const { loadKernel } = await import("../src/author/kernel.js").then((k) => ({ loadKernel: k.loadKernel || k.default || (async () => {}) })); await loadKernel?.();
  const tri = [[0, 0], [900, 0], [0, 400]], box = { shape: "box", min: [100, 50, 0], max: [700, 250, 300] };
  const shapes = { extrude: { shape: "extrude", outline: tri, height: 500, base: 20 }, leaning: { shape: "extrude", outline: tri, height: 900, top_scale: 0.6, top_shift: [200, 50], twist_deg: 25, segments: 6, lean_deg: 8, lean_dir_deg: 30 }, holes: { outline: [[0, 0], [2000, 0], [2000, 1500], [0, 900]], holes: [[[200, 200], [600, 200], [300, 500]]], height: 200 }, box, revolve: { shape: "revolve", center: [300, 200], profile: [[0, 0], [200, 0], [100, 500], [0, 500]], segments: 8 },
    sweep: { shape: "sweep", profile: [[0, 0], [120, 0], [0, 60]], path: [[0, 0, 0], [1000, 0, 100], [1500, 900, 200]] }, cornice: { shape: "sweep", closed: true, profile: [[0, 0], [120, 0], [0, 60]], path: [[0, 0, 100], [3000, 0, 100], [2000, 1500, 100]] }, riser: { shape: "sweep", profile: [[0, 0], [120, 0], [0, 60]], path: [[50, 60, 0], [50, 60, 2000]] }, opening: { shape: "opening", at: [400, 100, 0], dir_deg: 35, width: 900, height: 2100, depth: 300, arch: "pointed" }, loft: { shape: "loft", sections: [{ z: 0, outline: tri }, { z: 300, outline: [[50, 50], [500, 60], [80, 300]] }] },
    bars: { shape: "bars", w: 40, d: 25, normal: [0, -1, 0], offset: 12, segs: [[[0, 0, 0], [500, 0, 700]]] }, mesh: { shape: "mesh", verts: [[0, 0, 0], [400, 0, 0], [0, 300, 0], [0, 0, 500]], faces: [[0, 2, 1], [0, 1, 3], [1, 2, 3], [2, 0, 3]] }, group: { shape: "group", parts: [box, { outline: tri, height: 100 }], lean_deg: 5, lean_dir_deg: 200, pivot: [0, 0, 0] } };
  const c = [120, -80]; for (const deg of [0, 90, 27]) for (const [name, sp] of Object.entries(shapes)) { const a = specSolid(sp), b = specSolid(mirrorSpec(sp, c, deg)); const t = (2 * deg * Math.PI) / 180;
    near(b.volume, a.volume, Math.max(200, a.volume * 1e-5), `${name} ${deg}: volume`); const want = a.verts.map(([x, y, z]) => [c[0] + (x - c[0]) * Math.cos(t) + (y - c[1]) * Math.sin(t), c[1] + (x - c[0]) * Math.sin(t) - (y - c[1]) * Math.cos(t), z]);
    for (const w of want) assert.ok(b.verts.some((v) => Math.hypot(v[0] - w[0], v[1] - w[1], v[2] - w[2]) < 0.05), `${name} at ${deg}°: ${w.map(Math.round)} is where the mirror puts it`); }
  const mb = installCore(new Bus()), mx = (n, a) => mb.execute({ name: n, args: a, actor: "human", apply: true }), at = (id) => mb.model.data.elements[id];
  const w = ok(mx("wall", { start: [1000, 0], end: [7000, 0] }), "wall").id, d = ok(mx("door", { wall: w, offset: 1500, hinge: "start", side: "right" }), "door").id; const f0 = ok(mx("floor", { boundary: [[1000, 0], [7000, 0], [7000, 4000]] }), "floor").id;
  const r = ok(mx("mirror", { ids: [w, f0], line: [[0, 0], [0, 1000]], copy: true }), "mirror"); assert.equal(r.ids.length, 3, "wall, its door and the floor"); const [nw, nd, nf] = ["wall", "door", "floor"].map((k) => at(r.ids.find((id) => at(id).kind === k)));
  assert.deepEqual([nw.a, nw.b], [[-7000, 0], [-1000, 0]], "turned end for end"); near(nw.a[0] + nd.offset, -2500, 1e-6, "the door is where the mirror puts it"); assert.equal(nd.hinge, "end"); assert.equal(nd.side, "right"); assert.deepEqual(at(w).a, [1000, 0], "the original stays"); assert.deepEqual(nf.boundary, [[-7000, 4000], [-7000, 0], [-1000, 0]]);
  ok(mx("mirror", { ids: [w], line: [[0, 0], [0, 1000]] }), "mirror in place"); assert.deepEqual(at(w).a, [-7000, 0]); assert.equal(mx("undo", {}).ok, true); assert.deepEqual(at(w).a, [1000, 0], "undone");
  assert.equal(refusal(mx("mirror", { ids: [d], line: [[0, 0], [0, 1]] })), "bad_arg"); assert.equal(refusal(mx("mirror", { ids: [w], line: [[5, 5], [5, 5]] })), "bad_arg"); assert.equal(refusal(mx("mirror", { ids: ["W99"], line: [[0, 0], [0, 1000]] })), "no_such_element"); }
console.log("ok modelling: column, beam, stair, pitched roof (volumes by hand), copy, rotate, mirror (13 shapes, 3 angles), schedules, IFC classes, sample frame; presentation scenes save, order, edit and undo");
