// The preview for a chat: one small piece of HTML that shows the model in 3D and plays how it was built. No library, nothing loaded
// from an address, under the 1 MB that a chat takes for a page it shows in the conversation. It is markup only (no doctype, html,
// head or body), as those chats want it, and a browser opens the same file. What it does on screen: preview-view.js.
import { deflateRawSync } from "node:zlib"; import VIEW from "./preview-view.js?raw"; import STYLE from "./preview.css?raw";
export const MOST = 900_000;
const ascii = (s) => s.replace(/[\u007f-\uffff]/g, (c) => `\\u${c.charCodeAt(0).toString(16).padStart(4, "0")}`), html = (s) => String(s).replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]).replace(/[\u007f-\uffff]/g, (c) => `&#${c.charCodeAt(0)};`);

/** `lists`: [{ label, parts }] in order, the last is the model as it is. `from`: the step to start playing at. */
export function preview(lists, { title = "BIMja", from = 0, most = MOST } = {}) {
  let lo = [Infinity, Infinity, Infinity], hi = [-Infinity, -Infinity, -Infinity]; for (const f of lists) for (const p of f.parts) for (let i = 0; i < p.tris.length; i++) { const v = p.tris[i], a = i % 3; if (v < lo[a]) lo[a] = v; if (v > hi[a]) hi[a] = v; }
  if (!Number.isFinite(lo[0])) return null; const span = Math.max(...hi.map((v, a) => v - lo[a])) || 1, q = 65535 / span, made = new Map(), shapes = [];
  for (const f of lists) f.on = f.parts.map((p) => { // the same shape in the same colour is kept once, whatever step it is in
    const grid = p.tris.map((v, i) => Math.round((v - lo[i % 3]) * q)), key = `${p.colour.map(Math.round)}|${p.alpha ?? ""}|${grid.join()}`; let n = made.get(key); if (n !== undefined) return n;
    n = shapes.length; made.set(key, n); const at = new Map(), pos = [], idx = []; let x0 = [1e9, 1e9, 1e9], x1 = [-1, -1, -1];
    for (let i = 0; i < grid.length; i += 9) { const t = [0, 3, 6].map((o) => [grid[i + o], grid[i + o + 1], grid[i + o + 2]]); if (`${t[0]}` === `${t[1]}` || `${t[1]}` === `${t[2]}` || `${t[0]}` === `${t[2]}`) continue; for (const v of t) { const k = v.join(); let m = at.get(k); if (m === undefined) { m = pos.length / 3; at.set(k, m); pos.push(...v); for (let a = 0; a < 3; a++) { x0[a] = Math.min(x0[a], v[a]); x1[a] = Math.max(x1[a], v[a]); } } idx.push(m); } }
    shapes.push({ pos, idx, colour: p.colour.map((c) => Math.max(0, Math.min(255, Math.round(c)))), alpha: p.alpha !== undefined && p.alpha < 0.98 ? Math.max(0.25, p.alpha) : /Window|CurtainWall|Plate/i.test(p.cls) ? 0.55 : 1, big: Math.hypot(x1[0] - x0[0], x1[1] - x0[1], x1[2] - x0[2]) }); return n; });
  let left = shapes.map((_, i) => i).filter((i) => shapes[i].idx.length), out; const all = left.length;
  for (let turn = 0; turn < 12; turn++) { out = page(left); if (out.length <= most || left.length < 2) break; const keep = Math.max(1, Math.floor(left.length * Math.min(0.9, (most / out.length) * 0.95))); left = [...left].sort((a, b) => shapes[b].big - shapes[a].big).slice(0, keep).sort((a, b) => a - b); }
  return { html: out, steps: lists.length, parts: left.length, ...(left.length < all ? { left_out: all - left.length } : {}) };

  function page(use) {
    const number = new Map(use.map((s, i) => [s, i])), verts = use.reduce((t, s) => t + shapes[s].pos.length, 0), P = new Uint16Array(verts), I = new Uint32Array(use.reduce((t, s) => t + shapes[s].idx.length, 0)); let v = 0, n = 0; const about = use.map((i) => { const s = shapes[i]; P.set(s.pos, v); I.set(s.idx, n); v += s.pos.length; n += s.idx.length; return [s.pos.length / 3, s.idx.length, ...s.colour, s.alpha]; });
    const body = deflateRawSync(Buffer.concat([Buffer.from(P.buffer), Buffer.alloc((4 - (P.byteLength % 4)) % 4), Buffer.from(I.buffer)]), { level: 9 }).toString("base64"), put = (list) => [...new Set(list.map((x) => number.get(x)).filter((x) => x !== undefined))].sort((a, b) => a - b), steps = lists.map((f, i) => { const had = new Set(i ? lists[i - 1].parts.map((p) => p.id) : []); return [f.label, put(f.on), i ? put(f.on.filter((_, j) => !had.has(f.parts[j].id))) : []]; }); // the third: what is new here, not a wall that only got a window
    const data = ascii(JSON.stringify({ title, lo, k: span / 65535, verts, about, steps, from: Math.max(0, Math.min(from, lists.length - 1)), left: all - use.length })).replace(/</g, "\\u003c");
    return `<style>${STYLE.trim()}</style>\n<div class="bimja-preview" role="group" aria-label="${html(title)}, 3D model"><canvas tabindex="0" aria-label="3D model. Drag to turn it, plus and minus to come closer."></canvas><p class="bj-say" aria-live="polite">${html(title)}: ${lists.length} step${lists.length === 1 ? "" : "s"}</p><div class="bj-row"></div></div>\n<script type="application/json" data-bimja="model">${data}</script>\n<script type="application/octet-stream" data-bimja="shapes">${body}</script>\n<script>${VIEW.trim().replace(/<\/(script)/gi, "<\\/$1")}</script>\n`;
  }
}
