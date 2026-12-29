// Clashes by zone in the app: the list under Coordinate, the clashing items in the 3D view, the moves that fit, the decision
// and the way back to Navisworks. Loaded only when a project holds such clashes or the add-in's link opens the page.
import * as THREE from "three";
import { loadZones } from "../coord/zones.js";

const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const MANY = 60, COLORS = { a: 0xe63346, b: 0x3aa0ff, move: 0x46c37b }, plural = (n, w) => `${n} ${w}${n === 1 ? "" : w.endsWith("sh") ? "es" : "s"}`;
const CSS = `#navis .z{border-top:1px solid var(--line)}#navis .z>summary{cursor:pointer;padding:7px 2px;list-style-position:inside}#navis .z>summary b{font-weight:600}
#navis .c{display:block;width:100%;text-align:left;font:inherit;color:inherit;background:var(--sunk);border:0;border-left:3px solid var(--line);border-radius:0 6px 6px 0;padding:6px 8px;margin:3px 0;cursor:pointer}
#navis .c.open{border-color:var(--hi)}#navis .c.on{background:var(--raised)}#navis .c small{display:block;color:var(--muted)}#navis .do{padding:4px 0 8px 11px}#navis .do .btn{margin:3px 4px 3px 0}#navis .do .btn[aria-pressed=true]{border-color:var(--ok)}
#navis .do input{width:100%;margin:4px 0}`;

export async function installZonesUI({ bus, viewer, run, toast, downloadBlob }) {
  const K = await loadZones(), $box = document.querySelector("#navis"); let link = null, zone = null, sel = null, options = null, pick = null, busy = false, drawnFor = "";
  document.head.append(Object.assign(document.createElement("style"), { textContent: CSS }));
  const root = new THREE.Group(); root.name = "clashes by zone"; viewer.scene.add(root);
  const N = () => bus.extra.coord?.navis, by = () => document.querySelector("#fldBy")?.value.trim() || undefined;
  const must = (r) => { if (!r.ok) throw new Error(r.refusals[0].message); return r.data; };
  const act = async (fn) => { if (busy) return; busy = true; try { await fn(); } catch (e) { toast(e.message); } finally { busy = false; draw(); } };

  // ---------- 3D: the zone's clashing items, what stands around the chosen clash, and the move being looked at ----------
  /** Navisworks metres to the view: beside an opened IFC in the same coordinates, or in the project's own frame. */
  function toView() { const n = N(), o = viewer.offset, L = o ? null : K.frame(bus, n); return (p) => { if (o) return [p[0] - o[0], p[2] - o[1], -p[1] - o[2]]; const q = L(p); return [q[0] / 1000, q[2] / 1000, -q[1] / 1000]; }; }
  const clear = () => { for (const c of root.children.slice()) { c.geometry.dispose(); c.material.dispose(); root.remove(c); } };
  function solid(tris, box, V, color, opacity, d = [0, 0, 0]) {
    let g; const at = (p) => V([p[0] + d[0], p[1] + d[1], p[2] + d[2]]);
    if (tris) { const a = new Float32Array(tris.length); for (let i = 0; i < tris.length; i += 3) a.set(at([tris[i], tris[i + 1], tris[i + 2]]), i); g = new THREE.BufferGeometry(); g.setAttribute("position", new THREE.BufferAttribute(a, 3)); }
    else { g = new THREE.BoxGeometry(box[3] - box[0], box[5] - box[2], box[4] - box[1]); g.translate(...at([(box[0] + box[3]) / 2, (box[1] + box[4]) / 2, (box[2] + box[5]) / 2])); }
    g.computeVertexNormals(); root.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial({ color, side: THREE.DoubleSide, transparent: opacity < 1, opacity, depthWrite: opacity === 1, roughness: 0.8 })));
  }
  const edges = (box, V, color, opacity) => { const v = (i) => V([box[i & 1 ? 3 : 0], box[i & 2 ? 4 : 1], box[i & 4 ? 5 : 2]]), a = []; for (const [i, j] of [[0, 1], [1, 3], [3, 2], [2, 0], [4, 5], [5, 7], [7, 6], [6, 4], [0, 4], [1, 5], [2, 6], [3, 7]]) a.push(...v(i), ...v(j));
    const g = new THREE.BufferGeometry(); g.setAttribute("position", new THREE.BufferAttribute(new Float32Array(a), 3)); root.add(new THREE.LineSegments(g, new THREE.LineBasicMaterial({ color, transparent: true, opacity }))); };
  function scene(fly) {
    const n = N(), key = JSON.stringify([n?.id, zone, sel, pick, bus.rev]); if (key === drawnFor && !fly) return; drawnFor = key; clear(); viewer.touch(); if (!n || !zone) return;
    const h = K.heavyOf(bus), V = toView(), ks = n.clashes.filter((k) => (sel ? k.guid === sel : k.zone === zone)), done = new Set(), gone = new Set((n.fixes || []).filter((f) => f.clashes.every((g) => /^(Res|Clo)/.test(bus.extra.coord.issues.find((t) => t.guid === g)?.status))).map((f) => f.item)), view = new THREE.Box3();
    if (n.zones[zone]?.box) edges(n.zones[zone].box, V, 0xf3f0ea, 0.5);
    for (const k of ks) { view.expandByPoint(new THREE.Vector3(...V(k.point))); for (const s of ["a", "b"]) { const x = n.items[k[s]]; if (!x || done.has(x.id)) continue; done.add(x.id); solid(h?.tris.get(x.id), x.box, V, COLORS[s], pick?.item === x.id || gone.has(x.id) ? 0.25 : 1); } }
    if (sel && h) { const p = ks[0].point; for (const b of h.around) if (b.slice(0, 3).every((v, i) => v < p[i] + 2) && b.slice(3, 6).every((v, i) => v > p[i] - 2)) edges(b, V, 0x8d8990, 0.35); }
    if (pick) { const x = n.items[pick.item]; solid(h?.tris.get(x.id), x.box, V, COLORS.move, 1, pick.move_mm.map((v) => v / 1000)); }
    if (fly && !view.isEmpty()) { document.querySelector("#welcome").hidden = true; const c = view.getCenter(new THREE.Vector3()), r = Math.max(sel ? 3 : 6, view.getSize(new THREE.Vector3()).length() * 0.8), cam = viewer.camera; cam.position.copy(c).add(new THREE.Vector3(0.6, 0.55, 0.75).normalize().multiplyScalar(r * 1.6)); viewer.controls.target.copy(c); cam.near = r / 200; cam.far = Math.max(2000, r * 100); cam.updateProjectionMatrix(); viewer.controls.update(); viewer.touch(); }
  }

  // ---------- the list ----------
  const reach = (v) => (v >= 1500 ? "1.5 m or more" : `${v} mm`);
  function draw() {
    const n = N(); if (!n) { $box.innerHTML = `<p class="note">No clashes by zone in this project.</p>`; return scene(); }
    const st = K.coordination_study(bus, {}), h = K.heavyOf(bus), top = $box.scrollTop;
    $box.innerHTML = `<div class="note"><b>${esc(n.document)}</b>: ${st.open} of ${plural(st.total, "clash")} open, ${plural(st.zones.length, "zone")}. Read in Navisworks: ${esc(n.zones_from)}${n.left_out ? ` ${n.left_out} more were left out of the file.` : ""}${h ? "" : " Open the file from Navisworks again to see the shapes and look for moves."}</div>
      <div class="row">${link ? `<button class="btn primary" data-do="send">Send decisions to Navisworks</button>` : ""}<button class="btn" data-do="save">Save decisions (.bcfzip)</button></div>
      ${st.zones.map((z) => `<details class="z" data-zone="${esc(z.zone)}"${z.zone === zone ? " open" : ""}><summary><b>${esc(z.name)}</b>${z.level ? ` <span class="note">${esc(z.level)}</span>` : ""} · ${z.open ? `${z.open} open` : "all decided"}</summary>${z.zone === zone ? inside(z) : ""}</details>`).join("")}`;
    $box.scrollTop = top; scene();
  }
  function inside(z) {
    const list = K.coordination_study(bus, { zone }).zones[0].list, f = z.most?.free_mm;
    return `<div class="note">${z.most ? `Most clashes: ${esc(z.most.name)}, ${z.most.clashes}.${f ? ` Free space: ${reach(f.down)} below, ${reach(f.up)} above.` : ""} Deepest: ${z.deepest_mm} mm.` : ""}</div>
      ${list.sort((a, b) => /^(Res|Clo)/.test(a.status) - /^(Res|Clo)/.test(b.status) || b.depth_mm - a.depth_mm).slice(0, MANY).map((k) => `<button class="c${/^(Res|Clo)/.test(k.status) ? "" : " open"}${k.guid === sel ? " on" : ""}" data-clash="${k.guid}">${esc(k.a_name)} × ${esc(k.b_name)}<small>${esc(k.name)} · ${k.depth_mm} mm · ${esc(k.status)}</small></button>${k.guid === sel ? decide(k) : ""}`).join("")}
      ${list.length > MANY ? `<p class="note">${list.length - MANY} more in this zone.</p>` : ""}`;
  }
  function decide(k) {
    const said = (bus.extra.coord.issues.find((t) => t.guid === k.guid)?.comments || []).map((c) => `<div class="note">${esc(c.author)}: ${esc(c.text)}</div>`).join("");
    if (/^(Res|Clo)/.test(k.status)) return `<div class="do">${said}<button class="btn mini" data-do="reopen">Open again</button></div>`;
    const o = options?.options || [], touches = (x) => (x.touches_count ? `then touches ${x.touches_count} more` : "touches nothing nearby");
    return `<div class="do">${said}${options?.error || options?.reason ? `<div class="note">${esc(options.error || options.reason)}</div>` : !options ? `<div class="note">Looking for moves that fit…</div>` : o.length ? `<div class="note">Moves that clear it. Press one to see it.</div>${o.slice(0, 6).map((x, i) => `<button class="btn" data-opt="${i}" aria-pressed="${pick === x}">${esc(x.name.replace(/ \(Revit.*/, ""))} ${esc(x.words)}</button>`).join("")}` : `<div class="note">No straight move up to ${options.searched_to_mm} mm clears it. It needs a reroute or a change to the other item.</div>`}
      ${pick ? `<div class="note">Clears ${plural(pick.clears, "clash")} of this item, ${touches(pick)}.${pick.above_floor_mm != null ? ` ${(pick.above_floor_mm / 1000).toFixed(2)} m above ${esc(pick.floor)}.` : ""}${pick.stays_in_zone === false ? " It leaves the room." : ""} ${options.surroundings_complete ? "" : "Not everything around it was read in Navisworks."} What it connects to has to follow.</div><button class="btn primary" data-do="use">Use this move and model it</button>` : ""}
      <input id="navisSay" placeholder="How it was resolved, or why it can stay" aria-label="Comment"><button class="btn" data-do="resolved">Mark resolved</button><button class="btn" data-do="stay">Can stay: for review</button></div>`;
  }
  async function choose(guid) { sel = guid; pick = null; options = null; draw(); scene(true); const r = await run("coordination_options", { clash: guid }, { quiet: true }); if (sel !== guid) return; options = r.ok ? r.data : { options: [], error: r.refusals[0].message }; draw(); }
  const decisions = async () => must(await run("coordination_export", {})), bin = (b) => Uint8Array.from(atob(b), (c) => c.charCodeAt(0));
  const DO = {
    use: async () => { const r = must(await run("coordination_resolve", { item: pick.item, move_mm: pick.move_mm, by: by() })); toast(`${plural(r.clashes.length, "clash")} resolved. Modelled as ${r.element}.`); pick = options = null; },
    resolved: async () => { must(await run("coordination_resolve", { clash: sel, comment: document.querySelector("#navisSay").value.trim(), by: by() })); options = null; },
    stay: async () => { const comment = document.querySelector("#navisSay").value.trim(); if (!comment) throw new Error("Say why it can stay. A person then approves it in Navisworks."); must(await run("coordination_resolve", { clash: sel, status: "In progress", comment, by: by() })); },
    reopen: async () => { must(await run("coordination_resolve", { clash: sel, status: "Open", by: by() })); setTimeout(() => choose(sel)); },
    save: async () => { const r = await decisions(); downloadBlob(r.name, new Blob([bin(r.base64)], { type: "application/zip" })); },
    send: async () => { const r = await decisions(), a = await ask("api/coordination/decisions", { method: "POST", body: JSON.stringify({ base64: r.base64 }), headers: { "Content-Type": "application/json" } }); toast(`${a.topics} clashes sent, ${r.resolved} resolved. In Navisworks press Get decisions.`); },
  };
  $box.addEventListener("click", (e) => { const c = e.target.closest("[data-clash]"), o = e.target.closest("[data-opt]"), d = e.target.closest("[data-do]"), s = e.target.closest("summary");
    if (d) act(DO[d.dataset.do]); else if (o) { const x = options.options[+o.dataset.opt], say = document.querySelector("#navisSay").value; pick = pick === x ? null : x; draw(); document.querySelector("#navisSay").value = say; } else if (c) (c.dataset.clash === sel ? (sel = pick = null, draw()) : choose(c.dataset.clash)).catch?.((x) => toast(x.message));
    else if (s) { e.preventDefault(); const z = s.parentElement.dataset.zone; zone = zone === z ? null : z; sel = pick = options = null; draw(); scene(!!zone); } });

  // ---------- the link to the add-in: this PC only, with the token that came with the address ----------
  async function ask(path, o = {}) {
    let r; try { r = await fetch(link.url + path, { ...o, headers: { ...o.headers, Authorization: `Bearer ${link.token}` } }); } catch { throw new Error("Navisworks did not answer. Keep it open, and allow this page to reach apps on this device if the browser asks. Or use the saved .bcfzip file."); }
    const j = await r.json().catch(() => ({})); if (!r.ok) throw new Error(j.error || `Navisworks answered ${r.status}`); return j;
  }
  async function open(url, token) {
    link = { url, token }; document.querySelector('#subtabs [data-tab="coord"]')?.click(); $box.innerHTML = `<p class="note">Taking the clashes from Navisworks…</p>`;
    try { const f = await ask("api/coordination"), r = must(await run("coordination_import", { base64: f.base64 })); toast(`${plural(r.clashes, "clash")} in ${plural(r.zones, "zone")} from Navisworks${r.not_in_file ? `. ${r.not_in_file} earlier ones are not in this file: see Issues` : ""}`); setTimeout(() => $box.previousElementSibling?.scrollIntoView({ block: "start" }), 50); }
    catch (e) { link = null; $box.innerHTML = `<p class="note">${esc(e.message)}</p>`; toast(e.message); }
  }
  bus.onSettled(() => draw()); if (N()) draw();
  return { open, draw };
}
