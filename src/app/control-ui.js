// Site, Survey control: reads the chosen list of control points, runs control_check and shows every point (loaded on first use).
const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
export async function checkFile(input, { run, toast, box, tolerance_mm }) {
  const f = input.files[0]; input.value = ""; if (!f) return;
  const r = await run("control_check", { csv: await f.text(), tolerance_mm }); if (!r.ok) { box.textContent = ""; return toast(r.refusals[0].message); }
  const d = r.data, c = (v) => (v == null ? "–" : v); toast(d.pass ? `Control: all ${d.points} points within tolerance` : `Control: ${d.failed.length} of ${d.points} points out of tolerance`);
  box.innerHTML = `<p class="note"><b>${d.pass ? "Pass" : "Fail"}</b> · ${esc(d.finding)}</p><table><tr><th>Point</th><th>dE mm</th><th>dN mm</th><th>dH mm</th><th></th></tr>${d.rows.slice(0, 200).map((x) => `<tr><th>${esc(x.name)}</th><td>${x.dE_mm}</td><td>${x.dN_mm}</td><td>${c(x.dH_mm)}</td><td>${x.pass ? "pass" : "<b>fail</b>"}</td></tr>`).join("")}</table>`;
}
