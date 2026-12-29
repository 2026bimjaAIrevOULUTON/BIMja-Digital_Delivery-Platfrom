// A file that a chat named for a command, as the command's own arguments: the same reading the Import buttons do. The bytes come
// from BIMja's server on this PC (mcp/disk.mjs) or from the page itself; they do not pass through the chat.
import { extOf, refuseFile } from "../commands/files.js";

const fromBase64 = (s) => { const b = atob(s), u = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) u[i] = b.charCodeAt(i); return u; };
const toBase64 = (u) => { let s = ""; for (let i = 0; i < u.length; i += 0x8000) s += String.fromCharCode(...u.subarray(i, i + 0x8000)); return btoa(s); };
const BINARY = ["las", "laz", "ply", "e57"], FORMAT = { txt: "csv", xyz: "csv", pts: "csv", xml: "landxml" };
export async function fileArgs(command, { name, base64, bytes = fromBase64(base64) }, { bus } = {}) {
  const no = refuseFile(command, name); if (no) throw new Error(no); const ext = extOf(name), text = () => new TextDecoder().decode(bytes), json = () => { try { return JSON.parse(text().replace(/^\uFEFF/, "")); } catch { throw new Error(`${name} is not valid JSON`); } }, b64 = () => base64 ?? toBase64(bytes);
  switch (command) {
    case "load": case "federate": return { bytes: command === "load" ? bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) : bytes, name };
    case "load_project": await globalThis.__bimjaKernel; return { project: json() };
    case "survey_import": return { format: FORMAT[ext] || ext, name, ...(BINARY.includes(ext) ? { base64: b64() } : { data: text() }) };
    case "site_plan_import": return { format: ext, name, base64: b64() };
    case "dwg_link": return { name, base64: b64() };
    case "scan_import": {
      const { sniff, warmLaz } = await import("../scan/readers.js"); if (sniff(name, bytes) === "laz") await warmLaz();
      const stage = `chat:${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`; bus.scanStage.set(stage, bytes); return { stage, name };
    }
    case "schedule_import": return { xml: text() };
    case "bcf_import": case "coordination_import": return { base64: b64() };
    case "sheet_import": { const { readPdf } = await import("../docs/pdfsheet.js"); return { name, pages: await readPdf(bytes.slice()) }; }
    case "photo": return { action: "attach", data: b64() };
    case "render_asset": { const { putAsset } = await import("../render/assets.js"); return putAsset(new File([bytes], name)); }
    case "overlay": return { geojson: json() };
    case "city_plan": return { osm: text() };
    case "logistics_import": return { scenario: json() };
    default: return { receipt: json() }; // revit_handover_receipt
  }
}
/** After a command that took a file: what the page keeps beside the project, as the Import buttons do. */
export function filed(command, { base64, bytes = base64 && fromBase64(base64) }, result, { bus }) {
  if (command === "photo" && result?.ok && result.data?.hash) bus.keepPhoto?.(result.data.hash, base64);
  if (command === "sheet_import" && result?.ok) for (const s of result.data?.sheets || []) (bus.pdfBytes ||= new Map()).set(s.sheet, { bytes, page: s.page });
}
/** Files that a chat asked for, where no BIMja server on this PC saves them: they go to the browser's downloads. */
export function downloadFiles(files) {
  return files.map((f) => {
    const a = document.createElement("a"), body = f.base64 !== undefined ? fromBase64(f.base64) : f.text; a.href = URL.createObjectURL(new Blob([body])); a.download = f.name; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 60000);
    return { download: f.name, bytes: body.length, where: "the browser's downloads on the person's side; the browser may ask once whether this page may download several files" };
  });
}
