// Installable app that keeps working on site: service worker, "make available offline", storage gauge and
// persistence request. Projects already live on the device (Save/Open); photos are in IndexedDB.
const $ = (s) => document.querySelector(s);
export function installOfflineUI({ bus }) {
  const info = (t) => { $("#offlineInfo").innerHTML = t; };
  const mb = (n) => `${Math.round(n / 1e6)} MB`;
  const gauge = async () => { if (!navigator.storage?.estimate) return ""; const e = await navigator.storage.estimate(); const p = await navigator.storage.persisted?.(); return `Using ${mb(e.usage || 0)} of ${mb(e.quota || 0)} on this device${p ? " · kept by the browser" : " · the browser may clear it if space runs low"}`; };
  const inPackage = document.documentElement.dataset.package === "windows"; // scripts/pack-app.mjs
  let reg = null;
  // Only the built app works offline. With "npm run dev" the page would outlive the server and open without its style and code.
  const dev = !!import.meta.env?.DEV, sw = (() => { try { return navigator.serviceWorker; } catch { return null; } })(), can = !!sw && !dev; // a sandboxed preview refuses even to name it
  if (dev) { sw?.getRegistrations().then((all) => all.forEach((r) => r.unregister())).catch(() => {}); globalThis.caches?.keys().then((ks) => ks.forEach((k) => k.startsWith("bimja-runtime-") && caches.delete(k))).catch(() => {}); }
  if (can && location.protocol !== "file:") sw.register("./sw.js").then((r) => { reg = r; if (inPackage) keepCopy(); }).catch(() => {});
  sw?.addEventListener("message", async (e) => { if (e.data?.type !== "precached") return; if (!e.data.failed) try { localStorage.setItem(COPY, e.data.version); } catch { /* private window */ } info(`Available offline: ${e.data.done} files${e.data.failed ? ` (${e.data.failed} could not be fetched)` : ""}. ${await gauge()}`); });
  // The package keeps its whole copy in the browser by itself, once per version, so an open window works on when BIMja's local
  // server has ended. It also tells that server that a window is open (plugin/chatgpt/connect.mjs), which then stays.
  const COPY = "bimja.copy.v1";
  async function keepCopy() { try { const { version } = await (await fetch("precache.json", { cache: "no-store" })).json(); if (localStorage.getItem(COPY) !== version) (await sw.ready).active?.postMessage({ type: "precache" }); } catch { /* next time */ } }
  if (inPackage) (function hold() { const s = new WebSocket(new URL("api/window", location.href).href.replace(/^http/, "ws")); s.onclose = () => setTimeout(hold, 5000); })();
  bus.register("offline", async (a) => {
    if (!can) return { supported: false, note: dev ? "The local app runs from this computer and needs no offline copy." : "This browser cannot keep an offline copy." };
    if (a.action === "status") return { supported: true, controlled: !!sw.controller, online: navigator.onLine, storage: await gauge() };
    const persisted = await navigator.storage?.persist?.().catch(() => false);
    const r = reg || (await sw.ready); (r.active || r.waiting || r.installing)?.postMessage({ type: "precache" });
    return { requested: true, persisted: !!persisted, note: persisted ? "the browser will keep the offline copy" : "the browser may clear the offline copy under storage pressure (Safari clears sites unused for 7 days unless installed to the Home Screen)" };
  }, { kind: "view" });
  $("#offlineBtn").onclick = async () => { info("Downloading the app for offline use…"); const r = await bus.execute({ name: "offline", args: { action: "download" }, actor: "human" }); const d = r?.data && typeof r.data.then === "function" ? await r.data : r?.data; if (d?.note) info(d.note); };
  let deferred = null; window.addEventListener("beforeinstallprompt", (e) => { e.preventDefault(); deferred = e; $("#installBtn").hidden = false; });
  $("#installBtn").onclick = async () => { if (!deferred) return; deferred.prompt(); await deferred.userChoice; deferred = null; $("#installBtn").hidden = true; };
  window.addEventListener("offline", () => info("Offline: everything you do is kept on this device. Save the project to share it when you are back online."));
  window.addEventListener("online", async () => info(`Back online. ${await gauge()}`));
}
