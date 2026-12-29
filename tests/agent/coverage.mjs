// Every action a chat is told about has code behind it in the add-in, and every action in the code is in the list.
import { readFileSync, readdirSync, existsSync } from "node:fs";
const at = (p) => new URL("../../" + p, import.meta.url), bad = [];
const where = { navisworks: "agent/navisworks/", autocad: "agent/autocad/", revit: "revit/BIMja.Bridge/Agent/" };
for (const [app, dir] of Object.entries(where)) {
  if (!existsSync(at(dir))) { bad.push(`${app}: ${dir} is missing`); continue; }
  const code = readdirSync(at(dir)).filter((f) => f.endsWith(".cs")).map((f) => readFileSync(new URL(f, at(dir)), "utf8")).join("\n");
  const list = Object.keys(JSON.parse(readFileSync(at(`agent/actions/${app}.json`), "utf8")).actions);
  const built = new Set([...code.matchAll(/(?:case|action == )\s*"([a-z_]+(?:\.[a-z_]+)?)"/g)].map((m) => m[1]));
  for (const a of list) if (!built.has(a)) bad.push(`${app}: ${a} is in the list but not in the add-in`);
  const groups = new Set(list.map((a) => a.split(".")[0]));
  for (const a of built) if (a.includes(".") && groups.has(a.split(".")[0]) && !list.includes(a)) bad.push(`${app}: ${a} is in the add-in but not in the list`);
  console.log(`${app}: ${list.length} actions`);
}
if (bad.length) { console.error(bad.join("\n")); process.exit(1); }
console.log("agent coverage OK");
