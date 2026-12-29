// Terrain around the site pin from open elevation tiles (Site, Terrain from pin). Loaded when it is first used.
import { proj4 } from "../geo/geo.js";

const $ = (s) => document.querySelector(s);
export const TERRAIN_TILES = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png"; // AWS Open Data "Terrain Tiles"
/** Terrarium RGB -> metres. */
export const terrariumZ = (r, g, b) => r * 256 + g + b / 256 - 32768;

export async function terrainFromPin({ bus, run, done }, { radius = 150, zoom = 15 } = {}) {
  const lat = +$("#pinLat").value, lon = +$("#pinLon").value; const pin = await run("site_pin", { lat, lon }); if (!pin.ok) return;
  $("#pinStatus").textContent = "Fetching elevation tiles…"; await proj4();
  if (!bus.extra.geo?.crs) { const c = await run("crs", { epsg: pin.data.suggested_crs }); if (!c.ok) throw new Error(c.refusals[0].message); }
  if (!bus.extra.geo?.anchor) { const a = await run("anchor", { lat, lon }); if (!a.ok) throw new Error(a.refusals[0].message); }
  const n = 2 ** zoom; const tx = (lo) => ((lo + 180) / 360) * n, ty = (la) => ((1 - Math.log(Math.tan((la * Math.PI) / 180) + 1 / Math.cos((la * Math.PI) / 180)) / Math.PI) / 2) * n;
  const dLat = radius / 111320, dLon = radius / (111320 * Math.cos((lat * Math.PI) / 180));
  const x0 = Math.floor(tx(lon - dLon)), x1 = Math.floor(tx(lon + dLon)), y0 = Math.floor(ty(lat + dLat)), y1 = Math.floor(ty(lat - dLat));
  const P = (await proj4()); const def = bus.extra.geo.def; const rows = ["E,N,Z"];
  for (let x = x0; x <= x1; x++) for (let y = y0; y <= y1; y++) {
    const img = new Image(); img.crossOrigin = "anonymous"; img.src = TERRAIN_TILES.replace("{z}", zoom).replace("{x}", x).replace("{y}", y);
    await img.decode(); const cv = document.createElement("canvas"); cv.width = img.width; cv.height = img.height; const ctx = cv.getContext("2d"); ctx.drawImage(img, 0, 0); const d = ctx.getImageData(0, 0, cv.width, cv.height).data;
    for (let py = 0; py < cv.height; py += 2) for (let px = 0; px < cv.width; px += 2) {
      const fx = x + (px + 0.5) / cv.width, fy = y + (py + 0.5) / cv.height; const lo = (fx / n) * 360 - 180, la = (Math.atan(Math.sinh(Math.PI * (1 - (2 * fy) / n))) * 180) / Math.PI;
      if (Math.abs(la - lat) > dLat || Math.abs(lo - lon) > dLon) continue;
      const i = (py * cv.width + px) * 4; const [E, N] = P("EPSG:4326", def, [lo, la]); rows.push(`${E.toFixed(2)},${N.toFixed(2)},${terrariumZ(d[i], d[i + 1], d[i + 2]).toFixed(2)}`);
    }
  }
  const r = await run("survey_import", { format: "csv", name: `Terrain tiles z${zoom} around ${lat.toFixed(5)}, ${lon.toFixed(5)}`, data: rows.join("\n"), coords: "map" });
  $("#pinStatus").textContent = r.ok ? `${r.data.points} points from open elevation tiles (approx. ${Math.round((40075016 * Math.cos((lat * Math.PI) / 180)) / n / 256 * 2)} m spacing)` : r.refusals[0].message; done();
}
