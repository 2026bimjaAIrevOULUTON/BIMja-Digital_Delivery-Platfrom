// Survey control check: is the model where the surveyor's control points say it is? Pure functions, no projection library.
// Each point has surveyed map coordinates (E, N, H in metres, in the project CRS) and its place in the model (mm, or a
// grid intersection). The check reports every difference; when all points are out together it works out whether the
// model only has to be moved and turned (its shape fits the survey) or whether single points disagree.
import { localToMap } from "./geo.js";

const fail = (m, code = "bad_arg") => { throw Object.assign(new Error(m), { code }); };
const r = (x, k = 1) => +(+x).toFixed(k) + 0;

/** "1/A" -> the crossing of the grid lines 1 and A, in model mm. */
export function gridCrossing(grids, label, zone = null) {
  const names = String(label).split("/").map((s) => s.trim()); if (names.length !== 2) fail(`"${label}": give a grid crossing such as 1/A, or at: [x, y, z] mm`);
  const find = (n) => { const hit = (grids || []).filter((g) => g.name === n && (!zone || g.zone === zone)); if (!hit.length) fail(`no grid line ${n}`, "no_such_element"); if (hit.length > 1) fail(`grid line ${n} is in ${hit.length} zones: give the zone`); return hit[0]; };
  const p = find(names[0]), q = find(names[1]); const d = [p.b[0] - p.a[0], p.b[1] - p.a[1]], f = [q.b[0] - q.a[0], q.b[1] - q.a[1]]; const det = d[0] * f[1] - d[1] * f[0];
  if (Math.abs(det) < 1e-6 * Math.hypot(...d) * Math.hypot(...f)) fail(`grid lines ${names.join(" and ")} do not cross`);
  const t = ((q.a[0] - p.a[0]) * f[1] - (q.a[1] - p.a[1]) * f[0]) / det; return [p.a[0] + d[0] * t, p.a[1] + d[1] * t, 0];
}

/** Lines "name, E, N, H, x, y, z" or "name, E, N, H, 1/A" (H may be empty). A heading line is skipped. */
export function parseControl(text) {
  const out = []; const lines = String(text).split(/\r?\n/).map((l) => l.trim()).filter((l) => l && !l.startsWith("#"));
  lines.forEach((l, i) => { const c = l.split(/[,;\t]/).map((x) => x.trim()); const e = Number(c[1]), n = Number(c[2]);
    if (c[1] === "" || c[2] === "" || !Number.isFinite(e) || !Number.isFinite(n)) { if (i === 0) return; fail(`line ${i + 1}: expected name, E, N, H and then x, y, z in mm or a grid crossing`); }
    const xyz = c.slice(4, 7).map(Number), grid = /^[^/]+\/[^/]+$/.test(c[4] || "");
    if (!grid && (c.length < 6 || c[4] === "" || c[5] === "" || !xyz.every(Number.isFinite))) fail(`line ${i + 1}: after H give x, y, z in mm or a grid crossing such as 1/A`);
    out.push({ name: c[0], e, n, ...(c[3] ? { h: Number(c[3]) } : {}), at: grid ? c[4] : xyz }); });
  return out;
}

/** Best move and turn (least squares) from model metres to map; scale is free or fixed. */
function fit(P, scale) {
  const n = P.length, m = (f) => P.reduce((s, p) => s + f(p), 0) / n; const cx = m((p) => p.x), cy = m((p) => p.y), cE = m((p) => p.e), cN = m((p) => p.n); let a = 0, b = 0, d = 0;
  for (const p of P) { const x = p.x - cx, y = p.y - cy, E = p.e - cE, N = p.n - cN; a += x * E + y * N; b += x * N - y * E; d += x * x + y * y; }
  if (d < 1e-6) return null; const rot = Math.atan2(b, a), s = scale ?? Math.hypot(a, b) / d, c = Math.cos(rot) * s, k = Math.sin(rot) * s;
  const easting = cE - (cx * c - cy * k), northing = cN - (cx * k + cy * c); return { easting, northing, rotation_deg: (rot * 180) / Math.PI, scale: s, left: P.map((p) => Math.hypot(easting + p.x * c - p.y * k - p.e, northing + p.x * k + p.y * c - p.n) * 1000) };
}

export function controlCheck({ points, anchor, grids, tolerance_mm = 25, height_tolerance_mm = 15 }) {
  if (!Array.isArray(points) || !points.length) fail("points: the surveyed control points [{name, e, n, h?, at: [x, y, z] mm or \"1/A\"}], or csv"); if (points.length > 1000) fail("at most 1000 points");
  const tol = +tolerance_mm, tolH = +height_tolerance_mm; if (!(tol > 0) || !(tolH > 0)) fail("tolerances are in mm, above 0");
  const seen = new Set(); const P = points.map((p, i) => { const name = String(p?.name ?? `CP${i + 1}`).slice(0, 40); if (seen.has(name)) fail(`two points are called ${name}`); seen.add(name);
    const e = Number(p?.e), n = Number(p?.n), h = p?.h == null ? null : Number(p.h); if (p?.e == null || p?.n == null || !Number.isFinite(e) || !Number.isFinite(n) || (h != null && !Number.isFinite(h))) fail(`${name}: e and n (and h) in metres`);
    const at = typeof p.at === "string" ? gridCrossing(grids, p.at, p.zone) : p.at; if (!Array.isArray(at) || at.length < 2 || !at.every((v) => Number.isFinite(v))) fail(`${name}: at is the point in the model, [x, y, z] mm or a grid crossing such as 1/A`);
    return { name, e, n, h, x: at[0] / 1000, y: at[1] / 1000, z: (at[2] || 0) / 1000 }; });
  const rows = P.map((p) => { const [E, N, H] = localToMap([p.x, p.y, p.z], anchor); const dE = (E - p.e) * 1000, dN = (N - p.n) * 1000, d = Math.hypot(dE, dN), dH = p.h == null ? null : (H - p.h) * 1000;
    return { name: p.name, dE_mm: r(dE), dN_mm: r(dN), plan_mm: r(d), dH_mm: dH == null ? null : r(dH), pass: d <= tol && (dH == null || Math.abs(dH) <= tolH) }; });
  const pass = rows.every((x) => x.pass), worst = rows.reduce((w, x) => (x.plan_mm > w.plan_mm ? x : w)); const planOut = worst.plan_mm > tol;
  const heights = P.map((p, i) => ({ p, d: rows[i].dH_mm })).filter((x) => x.d != null); const out = { pass, points: rows.length, failed: rows.filter((x) => !x.pass).map((x) => x.name), tolerance_mm: tol, height_tolerance_mm: tolH,
    rms_plan_mm: r(Math.sqrt(rows.reduce((s, x) => s + x.plan_mm ** 2, 0) / rows.length)), worst: worst.name, heights_checked: heights.length, rows };
  const say = []; const fixed = P.length > 1 ? fit(P, anchor.scale || 1) : null;
  if (pass) say.push(`All ${rows.length} points agree with the survey.`);
  if (P.length < 3) say.push(P.length === 1 ? "One point cannot show whether the model is turned: use at least three." : "Two points cannot show which of them is wrong: use at least three.");
  const off = rows.filter((x) => x.plan_mm > tol);
  if (planOut && P.length >= 3 && off.length * 2 < P.length) { // most points agree: the model stands right, these points do not
    out.disagree = off.map((x) => ({ name: x.name, mm: x.plan_mm })).sort((x, y) => y.mm - x.mm); say.push(`${P.length - off.length} of ${P.length} points agree in plan; ${out.disagree.map((x) => x.name).slice(0, 5).join(", ")} ${off.length > 1 ? "do" : "does"} not. Check ${off.length > 1 ? "those points" : "that point"} first.`);
  } else if (planOut && fixed && P.length >= 3) {
    const bad = fixed.left.map((v, i) => ({ name: P[i].name, mm: r(v) })).filter((x) => x.mm > tol), free = fit(P, null);
    if (!bad.length) { out.suggested_anchor = { easting: r(fixed.easting, 3), northing: r(fixed.northing, 3), rotation_deg: r(fixed.rotation_deg, 6), scale: anchor.scale || 1, height: anchor.height || 0 }; say.push("The model's shape fits the survey; its position or direction does not. suggested_anchor puts it right in plan."); }
    else if (free.left.every((v) => v <= tol)) { out.measured_scale = r(free.scale, 6); say.push(`The points fit only at a scale of ${r(free.scale, 6)}: check whether the survey is in grid or ground distances, and its units.`); }
    else { out.disagree = bad.sort((x, y) => y.mm - x.mm); say.push(`Moving and turning the model does not make it fit. Largest difference left after the best fit: ${out.disagree[0].name}. Check that point first.`); }
  }
  if (heights.some((x) => Math.abs(x.d) > tolH)) { const mean = heights.reduce((s, x) => s + x.d, 0) / heights.length; if (heights.length > 1 && heights.every((x) => Math.abs(x.d - mean) <= tolH)) { out.height_shift_mm = r(-mean); if (out.suggested_anchor) out.suggested_anchor.height = r((anchor.height || 0) - mean / 1000, 3); say.push(`All heights are out by about the same amount: the model's height differs by ${r(mean)} mm.`); } else say.push("The heights are out by different amounts."); }
  out.finding = say.join(" "); return out;
}
