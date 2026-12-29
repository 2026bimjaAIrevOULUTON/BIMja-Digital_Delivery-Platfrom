// A picture of the model with no browser and no graphics card: triangles with a depth buffer, plain light and dark outlines, as PNG.
// "plan" cuts the model 1.2 m above a level and looks down on it, what is cut in black, as a floor plan. A replay is one PNG with the
// steps as its animation (APNG): where moving pictures are not shown, the same file shows the finished model.
import { deflateSync } from "node:zlib"; import { modelTriangles } from "../../src/docs/mesh.js";
const COLOURS = [[/Slab|Floor|Footing/i, [198, 196, 190]], [/Roof/i, [176, 98, 76]], [/Window|CurtainWall|Plate/i, [128, 178, 208]], [/Door/i, [150, 106, 66]], [/Column|Beam|Member/i, [150, 158, 170]], [/Pipe|Duct|Flow|Cable|Distribution/i, [84, 148, 200]], [/Stair|Railing/i, [168, 160, 146]], [/Site|Geographic/i, [150, 170, 128]], [/./, [226, 220, 208]]];
const FROM = { sw: [-1, -1.25, 0.8], se: [1, -1.25, 0.8], nw: [-1, 1.25, 0.8], ne: [1, 1.25, 0.8], s: [0, -1, 0.02], n: [0, 1, 0.02], e: [1, 0, 0.02], w: [-1, 0, 0.02], top: [0, -0.0001, 1] };
const unit = (v) => { const l = Math.hypot(...v) || 1; return v.map((x) => x / l); }, cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

/** Parts to show: { id, cls, colour, alpha?, tris: [x, y, z …] } in metres, z up. `model`: the project; `bus`: for the IFC models that are open beside it. */
export function parts(model, bus) {
  const out = model ? modelTriangles(model).filter((e) => !/IfcSpace/.test(e.cls || "") && e.kind !== "room").map((e) => ({ id: e.id, cls: model.data.elements[e.id]?.ifc_class || e.cls || e.kind || "", tris: e.tris.map((v) => v / 1000) })) : [];
  for (const ifc of [bus?.ifc?.model, ...(bus?.fed || []).map((f) => f.model)].filter(Boolean)) for (const m of ifc.meshes) { const cls = ifc.index.elements.get(m.expressID)?.ifcClass || ""; if (/Space|Opening/i.test(cls)) continue; for (const g of m.geometries) { const M = g.matrix, t = []; for (const i of g.index) { const x = g.positions[i * 3], y = g.positions[i * 3 + 1], z = g.positions[i * 3 + 2]; const X = M[0] * x + M[4] * y + M[8] * z + M[12], Y = M[1] * x + M[5] * y + M[9] * z + M[13], Z = M[2] * x + M[6] * y + M[10] * z + M[14]; t.push(X, -Z, Y); } out.push({ cls, tris: t, colour: g.color && [g.color.x, g.color.y, g.color.z].map((c) => c * 255), alpha: g.color?.w }); } }
  for (const p of out) p.colour ||= COLOURS.find(([r]) => r.test(p.cls))[1]; return out.filter((p) => p.tris.length);
}
const size = (v) => Math.max(200, Math.min(3000, Math.round(v)));
/** What `list` looks like, as rows of a PNG. `frame`: the box to keep in view (another list), so that pictures of steps stand still. `cut`: height of the plan's cut, in metres. */
function draw(list, { from, width, height, cut, frame = list }) {
  const S = 2, W = width * S, H = height * S, back = unit(FROM[from] || FROM.top), right = unit(Math.abs(back[2]) > 0.99 ? [1, 0, 0] : cross([0, 0, 1], back)), up = cross(back, right), sun = unit([back[0] * 0.4 + right[0] * 0.75, back[1] * 0.4 + right[1] * 0.75, 1.1]);
  let x0 = Infinity, x1 = -Infinity, y0 = Infinity, y1 = -Infinity; for (const p of frame) for (let i = 0; i < p.tris.length; i += 3) { const v = [p.tris[i], p.tris[i + 1], p.tris[i + 2]], x = dot(v, right), y = dot(v, up); if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
  const k = Math.min(W * 0.9 / (x1 - x0 || 1), H * 0.88 / (y1 - y0 || 1)), ox = W / 2 - k * (x0 + x1) / 2, oy = H / 2 + k * (y0 + y1) / 2;
  const depth = new Float32Array(W * H).fill(-Infinity), rgb = new Uint8Array(W * H * 3), who = new Int32Array(W * H).fill(-1), inside = cut === undefined ? null : new Int32Array(W * H); let id = 0;
  for (let y = 0; y < H; y++) { const t = y / H, c = cut === undefined ? [238 - 16 * t, 242 - 14 * t, 246 - 12 * t] : [255, 255, 255]; for (let o = y * W * 3, end = o + W * 3; o < end; o += 3) { rgb[o] = c[0]; rgb[o + 1] = c[1]; rgb[o + 2] = c[2]; } }
  for (const p of list) { id++; const base = p.colour, T = p.tris;
    for (let i = 0; i < T.length; i += 9) {
      const a = [T[i], T[i + 1], T[i + 2]], b = [T[i + 3], T[i + 4], T[i + 5]], c = [T[i + 6], T[i + 7], T[i + 8]]; let n = cross([b[0] - a[0], b[1] - a[1], b[2] - a[2]], [c[0] - a[0], c[1] - a[1], c[2] - a[2]]); if (!Math.hypot(...n)) continue; n = unit(n); if (dot(n, back) < 0) n = n.map((v) => -v);
      const light = 0.46 + 0.5 * Math.max(0, dot(n, sun)) + 0.1 * Math.max(0, n[2]), col = base.map((v) => Math.min(255, v * light)), P = [a, b, c].map((v) => [ox + k * dot(v, right), oy - k * dot(v, up), dot(v, back)]);
      const det = (P[1][0] - P[0][0]) * (P[2][1] - P[0][1]) - (P[2][0] - P[0][0]) * (P[1][1] - P[0][1]); if (Math.abs(det) < 1e-9) continue; const key = id * 64 + (Math.round((n[0] + 1) * 1.5) * 16 + Math.round((n[1] + 1) * 1.5) * 4 + Math.round((n[2] + 1) * 1.5)) % 64;
      const xa = Math.max(0, Math.floor(Math.min(P[0][0], P[1][0], P[2][0]))), xb = Math.min(W - 1, Math.ceil(Math.max(P[0][0], P[1][0], P[2][0]))), ya = Math.max(0, Math.floor(Math.min(P[0][1], P[1][1], P[2][1]))), yb = Math.min(H - 1, Math.ceil(Math.max(P[0][1], P[1][1], P[2][1])));
      const [[px, py, pz], [qx, qy, qz], [rx, ry, rz]] = P, ux = (ry - py) / det, uy = (px - rx) / det, vx = (py - qy) / det, vy = (qx - px) / det, du = qz - pz, dv = rz - pz, sg = Math.sign(det), top = (dx, dy) => sg * dy > 0 || (dy === 0 && sg * dx < 0), on = [top(rx - px, ry - py), top(qx - px, qy - py), top(rx - qx, ry - qy)]; // a point on an edge that two triangles share belongs to one of them, so that the faces under it are counted right
      for (let y = ya; y <= yb; y++) { let o = y * W + xa; for (let x = xa; x <= xb; x++, o++) { const u = (x - px) * ux + (y - py) * uy; if (u < -1e-6) continue; const v = (x - px) * vx + (y - py) * vy; if (v < -1e-6 || u + v > 1.000001) continue; const z = pz + u * du + v * dv;
        if (inside) { if (z > cut) continue; const w = 1 - u - v; if ((u > 1e-9 || (u > -1e-9 && on[0])) && (v > 1e-9 || (v > -1e-9 && !on[1])) && (w > 1e-9 || (w > -1e-9 && !on[2]))) inside[o] = inside[o] >> 1 === id ? inside[o] ^ 1 : id << 1 | 1; }
        if (z > depth[o]) { depth[o] = z; who[o] = key; rgb[o * 3] = col[0]; rgb[o * 3 + 1] = col[1]; rgb[o * 3 + 2] = col[2]; } } }
    }
    if (inside) for (let o = 0; o < inside.length; o++) if (inside[o] === (id << 1 | 1)) { depth[o] = Infinity; who[o] = 7; const c = /Window|Door|CurtainWall|Plate/i.test(p.cls) ? base : [48, 50, 56]; rgb[o * 3] = c[0]; rgb[o * 3 + 1] = c[1]; rgb[o * 3 + 2] = c[2]; }
  }
  const raw = Buffer.alloc((width * 3 + 1) * height); // two by two pixels make one, with a dark line where one part or face meets another
  for (let y = 0; y < height; y++) { let q = y * (width * 3 + 1) + 1; for (let x = 0; x < width; x++, q += 3) { let r = 0, g = 0, b = 0; for (let j = 0; j < 2; j++) for (let i = 0; i < 2; i++) { const X = x * 2 + i, Y = y * 2 + j, o = Y * W + X, k = who[o], line = (X + 1 < W && k !== who[o + 1]) || (Y + 1 < H && k !== who[o + W]) ? 0.45 : 1; r += rgb[o * 3] * line; g += rgb[o * 3 + 1] * line; b += rgb[o * 3 + 2] * line; } raw[q] = r / 4; raw[q + 1] = g / 4; raw[q + 2] = b / 4; } }
  return { raw, across: x1 - x0 };
}
/** One picture, as PNG. `level`: name or id of the plan's level, the lowest with walls if none is given. */
export function picture(bus, { from = "sw", width = 1400, height = 900, level } = {}) {
  const list = parts(bus.model, bus); if (!list.length) return null; if (from !== "plan" && !FROM[from]) throw new Error(`--from is one of ${[...Object.keys(FROM), "plan"].join(", ")}`); width = size(width); height = size(height); let cut, at = "";
  if (from === "plan") { const all = Object.values(bus.model.data.elements), l = level ? bus.model.level(level) : [...bus.model.data.levels].sort((a, b) => a.elevation - b.elevation).find((x) => all.some((e) => e.kind === "wall" && e.level === x.id)) || bus.model.data.levels[0]; cut = l.elevation / 1000 + 1.2; at = ` of ${l.name}, cut at ${cut.toFixed(1)} m`; }
  const seen = cut === undefined ? list : list.filter((p) => { for (let i = 2; i < p.tris.length; i += 3) if (p.tris[i] <= cut) return true; return false; }); if (!seen.length) return null;
  const d = draw(seen, { from, width, height, cut }); return { data: png(width, height, [d.raw]), shows: `${seen.length} parts, ${from === "plan" ? `plan${at}` : `seen from ${from}`}, ${d.across.toFixed(1)} m across` };
}
/** The steps as one moving PNG. `lists`: the parts at each step; the last is what a still picture shows. */
export function moving(lists, { from = "sw", width = 960, height = 620, ms = 900 } = {}) { width = size(width); height = size(height); const last = lists.at(-1); return png(width, height, [last, ...lists].map((l) => draw(l, { from, width, height, frame: last }).raw), ms); }
const TABLE = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; }), crc = (b) => { let c = 0xffffffff; for (let i = 0; i < b.length; i++) c = TABLE[(c ^ b[i]) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
/** `raws`: one picture, or a still followed by the frames of an animation that plays twice and stays on the last. */
function png(w, h, raws, ms = 900) {
  const chunk = (type, data) => { const b = Buffer.alloc(data.length + 12); b.writeUInt32BE(data.length); b.write(type, 4, "latin1"); data.copy(b, 8); b.writeUInt32BE(crc(b.subarray(4, data.length + 8)), data.length + 8); return b; }, words = (...v) => { const b = Buffer.alloc(v.length * 4); v.forEach((x, i) => b.writeUInt32BE(x, i * 4)); return b; }, pack = (raw) => deflateSync(raw, { level: 9 });
  const out = [Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", Buffer.concat([words(w, h), Buffer.from([8, 2, 0, 0, 0])]))], [still, ...frames] = raws; let n = 0;
  if (frames.length) out.push(chunk("acTL", words(frames.length, 2))); out.push(chunk("IDAT", pack(still)));
  frames.forEach((raw, i) => { const wait = Buffer.alloc(6); wait.writeUInt16BE(i === frames.length - 1 ? 4000 : ms, 0); wait.writeUInt16BE(1000, 2); out.push(chunk("fcTL", Buffer.concat([words(n++, w, h, 0, 0), wait])), chunk("fdAT", Buffer.concat([words(n++), pack(raw)]))); });
  return Buffer.concat([...out, chunk("IEND", Buffer.alloc(0))]);
}
