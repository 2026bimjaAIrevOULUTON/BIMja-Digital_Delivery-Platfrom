// Where the project is on the map, and its sensors: the changes of state behind the map and the twin (src/app/geotwin-ui.js). Also
// used by BIMja inside a chat (plugin/inside), so nothing here needs a page.
import { definitionFor, proj4, proj4Sync } from "./geo.js"; import { defaultSensor } from "../twin/twin.js";
const err = (m, code = "bad_arg") => Object.assign(new Error(m), { code });
export function installPlace({ bus, resolveElement, redraw = () => {}, drawSensors = () => {} }) {
  const geo = () => (bus.extra.geo ||= {}), twin = () => (bus.extra.twin ||= { sensors: {}, seed: 7 });
  bus.register("crs", (a) => { const c = definitionFor(a.epsg || a.crs, a.proj4); geo().crs = c.code; geo().def = c.def; proj4().then(redraw).catch(() => {}); return { crs: c.code }; });
  bus.register("anchor", (a) => {
    let e = a.easting, n = a.northing;
    if (a.lat != null && a.lon != null) {
      const P = proj4Sync(); if (!geo().def) throw err("set a CRS first (crs)"); if (!P) { proj4(); throw err("loading the projection library, try again in a moment", "unavailable"); }
      [e, n] = P("EPSG:4326", geo().def, [+a.lon, +a.lat]); a.easting = e; a.northing = n; // recorded in the log, so a replay is exact
    }
    if (!Number.isFinite(+e) || !Number.isFinite(+n)) throw err("give easting and northing (map units), or lat and lon");
    geo().anchor = { easting: +e, northing: +n, height: +(a.height || 0), rotation_deg: +(a.rotation_deg || 0), scale: +(a.scale || 1) };
    setTimeout(redraw); return { anchor: geo().anchor };
  });
  bus.register("sensor", (a) => {
    const t = twin(); const id = String(a.id || `S${Object.keys(t.sensors).length + 1}`);
    t.sensors[id] = { ...defaultSensor(id, a.kind || "temperature", a), ...(t.sensors[id] && !a.kind ? t.sensors[id] : {}) };
    if (a.min != null) t.sensors[id].min = +a.min; if (a.max != null) t.sensors[id].max = +a.max; if (a.element) t.sensors[id].element = String(a.element);
    drawSensors(); return { id };
  });
  bus.register("bind", (a) => { const s = twin().sensors[a.sensor]; if (!s) throw err(`no sensor ${a.sensor}`, "no_such_element"); if (!resolveElement(a.element)) throw err(`no element ${a.element} in the scene`, "no_such_element"); s.element = String(a.element); drawSensors(); return { sensor: s.id, element: s.element }; });
}
