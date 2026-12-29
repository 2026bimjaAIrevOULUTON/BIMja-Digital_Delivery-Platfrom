// The chat's side and the add-ins' side check a task with the same rules: every vector gives the same words in both.
import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { effect, problems } from "../../agent/server/tasks.mjs";
const file = fileURLToPath(new URL("vectors.json", import.meta.url)), host = process.env.BIMJA_AGENT_HOST; let bad = 0;
const raw = JSON.parse(readFileSync(file, "utf8")), tasks = raw.map((v) => v.task ?? JSON.parse(v.text.replace(/^```\w*\n|\n```$/g, ""))), js = raw.map((v, i) => ({ name: v.name, problems: problems(tasks[i], v.app) }));
if (host) {
  const r = spawnSync(host.endsWith(".exe") ? host : "dotnet", [...(host.endsWith(".exe") ? [] : [host]), "check", file], { encoding: "utf8" }); if (r.status !== 0) { console.error(r.stderr || r.stdout); process.exit(1); }
  const cs = r.stdout.trim().split(/\r?\n/).map((l) => JSON.parse(l));
  js.forEach((v, i) => { if (JSON.stringify(v) !== JSON.stringify(cs[i])) { bad++; console.log(`  BAD ${v.name}\n   chat:   ${JSON.stringify(v.problems, null, 1)}\n   add-in: ${JSON.stringify(cs[i]?.problems, null, 1)}`); } else console.log(`  ok  ${v.name}${v.problems.length ? `: ${v.problems.length} said` : ""}`); });
} else console.log("  --  the add-ins' side was not run (BIMJA_AGENT_HOST)");
// the same check in Python, for chats that run no Node.js
const PY = `import json,sys;sys.dont_write_bytecode=True;sys.path.insert(0,sys.argv[1]);import check;check.FOLDERS=sys.argv[2:4]
import re
for v in json.load(open(sys.argv[4],encoding="utf-8")):
    t=v["task"] if v.get("task") is not None else json.loads(re.sub(r"^\`\`\`\\w*\\n|\\n\`\`\`\\Z","",v["text"]))
    p=check.problems(t,v["app"]);print(json.dumps({"name":v["name"],"problems":p,"effect":"" if p else check.effect(t,v["app"])}))`;
const here = (p) => fileURLToPath(new URL(p, import.meta.url)), py = ["python3", "python"].map((c) => spawnSync(c, ["-c", PY, here("../../agent/plugin/skills/bimjaagent/scripts"), here("../../agent/actions"), here("../../agent/testhost"), file], { encoding: "utf8", env: { ...process.env, PYTHONUTF8: "1" } })).find((r) => r.status === 0 || /Traceback/.test(r.stderr || ""));
if (!py || py.status !== 0) { bad++; console.log(`  BAD the Python check did not run: ${py?.stderr || "no Python here"}`); }
else { const pl = py.stdout.trim().split(/\r?\n/).map((l) => JSON.parse(l)); js.forEach((v, i) => { const e = v.problems.length ? "" : effect(tasks[i], raw[i].app); if (JSON.stringify(v.problems) !== JSON.stringify(pl[i]?.problems) || e !== pl[i].effect) { bad++; console.log(`  BAD in Python, ${v.name}\n   ${JSON.stringify(v.problems)} ${e}\n   ${JSON.stringify(pl[i])}`); } }); console.log(`  ok  the Python check says the same for all ${js.length}`); }
const want = { "good task": 0, "references everywhere": 0, "in a code block": 0, "a script": 0, "a script that is not one": 5, ids: 5, "unknown action": 4 }; for (const [n, k] of Object.entries(want)) { const v = js.find((x) => x.name === n); if (v.problems.length !== k) { bad++; console.log(`  BAD ${n}: ${JSON.stringify(v.problems)}`); } }
console.log(bad ? `agent rules: ${bad} BAD` : "agent rules: OK"); process.exit(bad ? 1 : 0);
