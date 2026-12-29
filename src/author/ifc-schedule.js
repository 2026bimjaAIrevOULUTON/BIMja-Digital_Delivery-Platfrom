// The 4D programme in the IFC file (IFC4 process entities): IfcWorkSchedule, IfcTask with its WBS above it, IfcTaskTime,
// IfcRelSequence with lags, and each task's elements (built: IfcRelAssignsToProduct, taken down: IfcRelAssignsToProcess).
// Dates are written as the programme holds them; a duration is not written, because it depends on the working calendar.
const SEQ = { FS: "FINISH_START", SS: "START_START", FF: "FINISH_FINISH", SF: "START_FINISH" };
const KIND = { construct: ".CONSTRUCTION.", demolish: ".DEMOLITION.", temporary: ".USERDEFINED." };
const when = (d) => (d ? `'${String(d).length <= 10 ? `${String(d).slice(0, 10)}T00:00:00` : String(d).slice(0, 19)}'` : "$");

/** Appends the programme with `add`; `product` gives an element's line number in this file, or null when it is not in it. */
export function writeSchedule({ time, add, g, str, f, project, product }) {
  const acts = Object.values(time?.activities || {}).sort((a, b) => (a.start < b.start ? -1 : a.start > b.start ? 1 : a.id < b.id ? -1 : 1)); if (!acts.length) return null;
  const ends = acts.map((a) => a.finish).sort(), ws = add(`IFCWORKSCHEDULE(${g("schedule")},$,${str(time.name || "Construction programme")},$,$,$,'1970-01-01T00:00:00',$,$,$,$,${when(acts[0].start)},${when(ends[ends.length - 1])},.PLANNED.)`);
  add(`IFCRELDECLARES(${g("schedule/project")},$,$,$,${project},(${ws}))`);
  const task = {}, wbs = {}, under = {}, tops = [], W = time.wbs || {};
  const used = new Set(); for (const a of acts) for (let w = a.wbs; w && W[w] && !used.has(w); w = W[w].parent) used.add(w); // only the headings that hold something
  for (const id of used) wbs[id] = add(`IFCTASK(${g(`wbs/${id}`)},$,${str(W[id].name || W[id].code || id)},$,$,${str(W[id].code || id)},$,$,$,.F.,$,$,.NOTDEFINED.)`);
  for (const id of used) { const p = W[id].parent; if (wbs[p]) (under[p] ||= []).push(wbs[id]); else tops.push(wbs[id]); }
  const built = {};
  for (const a of acts) {
    const share = a.percent > 0 ? Math.min(1, a.percent) : null, t = add(`IFCTASKTIME($,$,$,$,$,${when(a.start)},${when(a.finish)},$,$,$,$,$,$,$,$,$,${when(a.actual_start)},${when(a.actual_finish)},$,${share ? f(share) : "$"})`);
    const type = a.type || "construct", ref = (task[a.id] = add(`IFCTASK(${g(`task/${a.id}`)},$,${str(a.name || a.id)},$,${type === "temporary" ? "'TEMPORARY'" : "$"},${str(a.code || a.id)},$,$,$,${a.milestone || a.start === a.finish ? ".T." : ".F."},$,${t},${KIND[type] || ".NOTDEFINED."})`));
    if (wbs[a.wbs]) (under[a.wbs] ||= []).push(ref); else tops.push(ref);
    const els = (a.elements || []).map(product).filter(Boolean); if (!els.length) continue;
    if (type === "demolish") add(`IFCRELASSIGNSTOPROCESS(${g(`task-in/${a.id}`)},$,$,$,(${els.join(",")}),.PRODUCT.,${ref},$)`); else for (const e of els) (built[e] ||= []).push(ref);
  }
  for (const [e, list] of Object.entries(built)) add(`IFCRELASSIGNSTOPRODUCT(${g(`task-out/${e}`)},$,$,$,(${list.join(",")}),.PROCESS.,${e})`);
  for (const [p, list] of Object.entries(under)) add(`IFCRELNESTS(${g(`wbs-in/${p}`)},$,$,$,${wbs[p]},(${list.join(",")}))`);
  add(`IFCRELASSIGNSTOCONTROL(${g("schedule/tasks")},$,$,$,(${tops.join(",")}),.PROCESS.,${ws})`);
  (time.links || []).forEach((l, i) => { if (!task[l.from] || !task[l.to] || l.from === l.to) return; const h = +l.lag_hours || 0;
    const lag = h ? add(`IFCLAGTIME($,$,$,IFCDURATION('${h < 0 ? "-" : ""}PT${+Math.abs(h).toFixed(2)}H'),.WORKTIME.)`) : "$"; add(`IFCRELSEQUENCE(${g(`seq/${i}/${l.from}/${l.to}`)},$,$,$,${task[l.from]},${task[l.to]},${lag},.${SEQ[l.type] || "FINISH_START"}.,$)`); });
  return ws;
}
