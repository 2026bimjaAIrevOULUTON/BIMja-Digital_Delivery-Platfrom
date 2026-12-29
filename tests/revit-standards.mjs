// Project standards in Revit: the pyRevit buttons, the run, the record and the Clarity script against a simulated Revit (tests/pyrevit),
// whose calls are checked against the Revit 2025-2027 API catalogue. BIMJA_IPY=<path to ipy.dll> also runs it in IronPython 2.7,
// which pyRevit uses. Real Revit and a real Clarity server are not part of this test.
import assert from "node:assert/strict"; import fs from "node:fs"; import os from "node:os"; import path from "node:path";
import { spawnSync } from "node:child_process"; import { fileURLToPath } from "node:url"; import API from "../src/revit/api-catalogue.js";

if (spawnSync("python3", ["--version"]).error) { console.log("ok revit standards: not run, it needs python3, which is not on this computer"); process.exit(0); }
const here = path.dirname(fileURLToPath(import.meta.url)), tmp = fs.mkdtempSync(path.join(os.tmpdir(), "standards-")), at = (n) => path.join(tmp, n), api = JSON.stringify(API);
const sample = path.join(here, "../revit/pyrevit/sample-standard/Sample project standard.xml"), ipy = process.env.BIMJA_IPY;
const py = (bin, pre, env, script, args, input) => { const r = spawnSync(bin, [...pre, path.join(here, "pyrevit", script), ...args], { input, encoding: "utf8", env: { ...process.env, PYTHONDONTWRITEBYTECODE: "1", ...env }, maxBuffer: 1 << 26 }); assert.equal(r.status, 0, `${bin} ${script}\n${r.error || ""}${r.stdout}${r.stderr}`); return r.stdout.trim().split("\n").at(-1); };
{ // one BIMja tab: pyRevit uses the add-in's tab only if the folder has exactly its name, and the skill's button ids are the folder names
  const ext = path.join(here, "../revit/pyrevit/Handover.extension"), tab = /const string Tab = "(.+?)"/.exec(fs.readFileSync(path.join(here, "../revit/BIMja.Bridge/Ribbon.cs"), "utf8"))[1];
  assert.deepEqual(fs.readdirSync(ext).filter((n) => n.endsWith(".tab")), [`${tab}.tab`]); const ids = [...fs.readFileSync(path.join(here, "../agent/plugin/skills/revit/references/project-standards.md"), "utf8").matchAll(/`CustomCtrl_%CustomCtrl_%(.+?)%(.+?)%(.+?)`/g)]; assert.equal(ids.length, 5);
  for (const [id, t, panel, button] of ids) assert.ok(fs.existsSync(path.join(ext, `${t}.tab`, `${panel}.panel`, `${button}.pushbutton`, "script.py")), id);
}
fs.writeFileSync(at("api.json"), api);
const names = py("python3", [], {}, "check_api.py", ["standards"], api), engines = [["Python 3", "python3", [], {}]]; let found;
if (ipy) engines.push(["IronPython 2.7", "dotnet", [ipy], { DOTNET_ROLL_FORWARD: "Major", IRONPYTHONPATH: process.env.BIMJA_IPY_LIB || path.join(path.dirname(ipy), "..", "Lib") }]);
for (const [name, bin, pre, env] of engines) { fs.mkdirSync(at(name)); found = py(bin, pre, env, "run_standards.py", [at("api.json"), sample, at(name)]); }
fs.rmSync(tmp, { recursive: true });
console.log(`ok revit standards: ${found}; ${names}; buttons and Clarity script run against a simulated Revit in ${engines.map((e) => e[0]).join(" and ")}`);
