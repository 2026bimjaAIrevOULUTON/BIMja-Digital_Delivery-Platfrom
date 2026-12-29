// Survey control check: known moves, turns, scales, single wrong points and heights are found and named; bad input is refused.
import assert from "node:assert/strict";
import { Bus } from "../src/core/bus.js";
import { installCore } from "../src/core/handlers.js";
import { localToMap } from "../src/geo/geo.js";
import { gridCrossing, parseControl } from "../src/geo/control.js";

const bus = installCore(new Bus()); const exec = (name, args) => bus.execute({ name, args, actor: "human" });
const run = async (name, args) => { const r = exec(name, args); try { return r.data?.then ? { ...r, data: await r.data } : r; } catch (e) { return { ok: false, refusals: [{ code: e.code, message: e.message }] }; } };
const ok = (r) => { assert.ok(r.ok, JSON.stringify(r.refusals)); return r.data; }, no = (r) => { assert.equal(r.ok, false); return r.refusals[0].code; };
const near = (a, b, t, w) => assert.ok(Math.abs(a - b) <= t, `${w}: ${a} vs ${b}`);
const one = { name: "CP1", e: 1, n: 1, at: [0, 0, 0] };
assert.equal(no(await run("control_check", { points: [one] })), "no_location", "no map position, no check");
ok(await run("geolocate", { lat: 27.175, lon: 78.042, height_m: 170, orient_deg: 12 })); const truth = { ...bus.extra.geo.anchor };
for (const [n, a, b] of [["1", [0, -2000], [0, 30000]], ["4", [24000, -2000], [24000, 30000]], ["A", [-2000, 0], [30000, 0]], ["C", [-2000, 18000], [30000, 18000]]]) ok(await run("grid", { name: n, start: a, end: b }));
const at = ["1/A", "4/A", "4/C", "1/C", [12000, 9000, 3000]], mm = at.map((p) => (typeof p === "string" ? gridCrossing(bus.model.data.grids, p) : p)); assert.deepEqual(mm[2].slice(0, 2), [24000, 18000], "grid crossing");
// what a surveyor would measure if the building stood at `anchor`
const survey = (anchor, spoil = {}) => mm.map((p, i) => { const [e, n, h] = localToMap(p.map((v) => v / 1000), anchor); const d = spoil[i] || [0, 0, 0]; return { name: `CP${i + 1}`, e: +(e + d[0]).toFixed(4), n: +(n + d[1]).toFixed(4), h: +(h + d[2]).toFixed(4), at: at[i] }; });
const check = async (points, more = {}) => ok(await run("control_check", { points, ...more }));

const good = await check(survey(truth, { 1: [0.008, -0.006, 0.004] })); assert.equal(good.pass, true); assert.equal(good.points, 5); near(good.rows[1].plan_mm, 10, 0.2, "10 mm off is reported"); near(good.rows[1].dE_mm, -8, 0.2, "sign: model minus survey");
assert.equal((await check(survey(truth, { 1: [0.008, -0.006, 0] }), { tolerance_mm: 5 })).pass, false, "a tighter tolerance fails it");
// the building really stands 1.2 m further east and is turned by 0.4 degrees: one correction, and it is the right one
const real = { ...truth, easting: truth.easting + 1.2, northing: truth.northing - 0.35, rotation_deg: truth.rotation_deg + 0.4 }; const moved = await check(survey(real)); assert.equal(moved.pass, false); assert.equal(moved.failed.length, 5);
near(moved.suggested_anchor.easting, real.easting, 0.002, "easting"); near(moved.suggested_anchor.northing, real.northing, 0.002, "northing"); near(moved.suggested_anchor.rotation_deg, real.rotation_deg, 0.001, "turn"); assert.equal(moved.disagree, undefined);
bus.extra.geo.anchor = moved.suggested_anchor; assert.equal((await check(survey(real))).pass, true, "with the suggested anchor every point agrees"); bus.extra.geo.anchor = truth;
// one point typed wrong: it is named, and no correction is suggested that would spread the mistake
const wrong = await check(survey(truth, { 2: [0, 1, 0] })); assert.equal(wrong.pass, false); assert.deepEqual(wrong.failed, ["CP3"]); assert.deepEqual(wrong.disagree.map((x) => x.name), ["CP3"]); assert.match(wrong.finding, /4 of 5 points agree in plan; CP3 does not/); assert.equal(wrong.suggested_anchor, undefined);
// three of five wrong, each its own way: no correction is offered
const mess = await check(survey(truth, { 0: [0.4, 0, 0], 2: [0, 1, 0], 3: [-0.7, 0.2, 0] })); assert.equal(mess.suggested_anchor, undefined); assert.match(mess.finding, /does not make it fit/);
// a survey in another unit or in ground distances shows as a scale; heights out by one amount are one shift
const c = mm.map((p) => localToMap(p.map((v) => v / 1000), truth)); const scaled = await check(survey({ ...truth, scale: 1.01 })); near(scaled.measured_scale, 1.01, 1e-4, "scale"); assert.ok(c.length === 5);
const high = await check(survey({ ...truth, height: truth.height + 0.5 })); assert.equal(high.pass, false); near(high.height_shift_mm, 500, 0.2, "height shift"); assert.equal(high.suggested_anchor, undefined, "the plan position is right");
assert.match((await check(survey(truth).slice(0, 2))).finding, /at least three/); assert.match((await check([survey(real)[0]])).finding, /One point/);
// text from a file, with and without a heading, a grid crossing and a missing height
const rows = parseControl("Name,E,N,H,X,Y,Z\nCP1,100.5,200.25,12.5,0,0,0\nCP2;101;202;;1/A\n"); assert.deepEqual(rows, [{ name: "CP1", e: 100.5, n: 200.25, h: 12.5, at: [0, 0, 0] }, { name: "CP2", e: 101, n: 202, at: "1/A" }]);
const s = survey(truth); assert.equal(ok(await run("control_check", { csv: s.map((p) => [p.name, p.e, p.n, p.h, ...[].concat(p.at)].join(",")).join("\n") })).pass, true, "the same points as text");
for (const bad of [{ points: [] }, {}, { points: [one, one] }, { points: [{ ...one, e: "x" }] }, { points: [{ ...one, e: null }] }, { points: [{ ...one, at: "1" }] }, { points: [{ ...one, at: "1/4" }] }, { points: [one], tolerance_mm: 0 }, { csv: "CP1,1,2,3" }, { csv: "a,1,2,3,0,0,0\nb,x,2,3,0,0,0" }, { csv: "a,1,2,3,0,0,0", points: [one] }]) assert.equal(no(await run("control_check", bad)), "bad_arg", JSON.stringify(bad));
assert.equal(no(await run("control_check", { points: [{ ...one, at: "1/Z" }] })), "no_such_element");
console.log("ok control: pass and fail against known positions; a move and turn, a wrong point, a scale and a height shift are each told apart; grid crossings and text files");
