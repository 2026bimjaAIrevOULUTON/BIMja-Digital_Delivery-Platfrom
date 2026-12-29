// Files that go in and out with a command, so that a chat never has to carry a model, a drawing set or a picture as text.
//   in:  a chat names a file on the PC ({name: "load", file: "tower.ifc"}); the server on the PC reads it (mcp/disk.mjs) and
//        the page turns it into the command's own arguments (src/app/agent-files.js)
//   out: what a command returns as a file (an IFC, a PDF set, a zip, a picture) is taken out of the answer and saved: in the
//        person's BIMja folder by the server, or as a download by the page when there is no server
// Nothing here needs a browser or Node.

/** The commands that open a file, with the endings each takes. */
export const OPENS = {
  load: "ifc", federate: "ifc", load_project: "json", survey_import: "csv txt xyz pts dxf xml landxml las laz ply e57", site_plan_import: "dxf dwg", dwg_link: "dwg",
  scan_import: "e57 las laz ply pts ptx xyz txt csv asc", schedule_import: "xml", bcf_import: "bcf bcfzip zip", coordination_import: "bcfzip zip", sheet_import: "pdf",
  photo: "jpg jpeg png", render_asset: "hdr jpg jpeg png webp tza", overlay: "geojson json", city_plan: "osm xml json", logistics_import: "json", revit_handover_receipt: "json",
};
export const extOf = (name) => (/\.([a-z0-9]+)$/i.exec(String(name || ""))?.[1] || "").toLowerCase();
/** Why a file is not taken by a command, or "". */
export function refuseFile(command, name) {
  const takes = OPENS[command]; if (!takes) return `${command} opens no file. These do: ${Object.keys(OPENS).join(", ")}`;
  return takes.split(" ").includes(extOf(name)) ? "" : `${command} takes ${takes.split(" ").map((x) => `.${x}`).join(", ")}`;
}

const LONG = 1500, READABLE = 6000; // a short text stays in the answer as well: the chat may want to read it
const MAGIC = [["JVBERi", "pdf"], ["UEsDB", "zip"], ["Z2xURg", "glb"], ["iVBORw0KGgo", "png"], ["/9j/", "jpg"], ["S2F5ZGFyYSBGQlg", "fbx"], ["GkXfo", "webm"]];
const TEXTS = { ifc: "ifc", dxf: "dxf", svg: "svg", html: "html", csv: "csv", xml: "xml", text: "txt", content: "json" };
const isBase64 = (s) => s.length % 4 === 0 && /^[A-Za-z0-9+/]{400}/.test(s) && /^[A-Za-z0-9+/]+={0,2}$/.test(s.slice(-400));
const clean = (s) => String(s).replace(/[^\p{L}\p{N}._ -]+/gu, "-").replace(/^[ .]+|[ .]+$/g, "").slice(0, 80) || "bimja";

/** Takes the files out of what `command` returned: { data, files: [{ name, base64 | text }] }. `project`: the name for files without one. */
export function splitFiles(command, data, project = "BIMja project") {
  // "Tower.ifc", "Tower publish.zip": what an export makes is named after the project
  const label = command.replace(/^export_|_export$/g, ""), named = (ext) => `${clean(project)}${label === ext || ext.startsWith(label) ? "" : ` ${label.replace(/_/g, " ")}`}.${ext}`;
  const files = [], put = (name, body) => { const f = { name, ...body }; files.push(f); return `(saved as file ${files.length})`; };
  if (data === null || data === undefined) return { data, files };
  if (command === "save") { put(`${clean(project)}.bimja.json`, { text: JSON.stringify(data, null, 1) }); return { data: { project, rev: data.rev }, files }; }
  const one = (v, key, given) => {
    if (typeof v !== "string") return undefined;
    const url = /^data:([\w.+-]+\/([\w.+-]+));base64,/.exec(v), raw = url ? v.slice(url[0].length) : v;
    if (url || (key === "base64" && v) || (v.length > LONG && isBase64(v))) { const ext = url && !/^(octet|vnd)/.test(url[2]) ? url[2].replace("jpeg", "jpg").replace(/\+.*/, "") : /^(bcf|coordination)_export$/.test(command) ? "bcfzip" : MAGIC.find(([m]) => raw.startsWith(m))?.[1] || "bin"; return put(given || named(ext), { base64: raw }); }
    const ext = key === "" ? { export_ifc: "ifc", export_issues: "csv" }[command] : TEXTS[key]; if (!ext || !v || (key && v.length <= LONG)) return undefined;
    const said = put(given || named(ext), { text: v }); return v.length <= READABLE && !["ifc", "dxf", "svg", "html"].includes(ext) ? v : said;
  };
  const walk = (v, key, up) => {
    if (typeof v === "string") { const given = up && [up.filename, up.file].find((n) => typeof n === "string" && extOf(n)); return one(v, key, given ? clean(given) : up?.number?.container && extOf2(key, v) ? `${clean(up.number.container)}.${extOf2(key, v)}` : "") ?? v; }
    if (Array.isArray(v)) return v.map((x) => walk(x, key, null)); if (!v || typeof v !== "object") return v;
    return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, walk(x, k, v)]));
  };
  const extOf2 = (key, v) => TEXTS[key] || MAGIC.find(([m]) => v.startsWith(m))?.[1] || "";
  return { data: command === "commands" ? data : walk(data, "", null), files };
}
