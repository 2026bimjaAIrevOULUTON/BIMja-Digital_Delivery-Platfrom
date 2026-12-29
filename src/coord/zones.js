// Clashes by zone from Navisworks: the commands' front door. The work is in by-zone.js, loaded on first use.
let K = null; const load = () => import("./by-zone.js").then((m) => (K = m));
export const loadZones = load;
export function installZones(bus) {
  const wait = (bus.prepare ||= {});
  for (const [name, kind] of [["coordination_import", "write"], ["coordination_study", "read"], ["coordination_options", "read"], ["coordination_resolve", "write"], ["coordination_export", "read"]]) {
    bus.register(name, (a, cmd) => { if (!K) throw Object.assign(new Error("clashes by zone are loading: run the command again in a moment"), { code: "unavailable" }); return K[name](bus, a, cmd); }, { kind });
    wait[name] = async (a) => { await load(); if (name === "coordination_import") await K.read(a); };
  }
}
