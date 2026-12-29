#!/usr/bin/env node
// node check.mjs <task file> [--context <context file>] [--png after.png]: checks a BIMja task the way the add-in does, before anyone opens it. Node.js 20 or later, no packages.
// A task for Revit is looked at more closely, by the script of the Revit skill: names of the API, ids, scripts, and what a title block would look like.
import { existsSync, readFileSync } from "node:fs";
import { APPS, appName, effect, problems } from "./tasks.mjs";
const file = process.argv[2]; if (!file) { console.error("node check.mjs <task file> [--context <context file>] [--png <picture>]"); process.exit(2); }
let task; try { task = JSON.parse(readFileSync(file, "utf8").replace(/^\uFEFF/, "")); } catch (e) { console.error(`Not valid JSON: ${e.message}`); process.exit(1); }
if (!APPS.includes(task?.app)) { console.error(`"app" should be one of: ${APPS.join(", ")}.`); process.exit(1); }
const bad = problems(task, task.app); if (bad.length) { console.error(bad.join("\n")); process.exit(1); }
const more = new URL("../../revit/scripts/revit.mjs", import.meta.url);
if (task.app === "revit" && existsSync(more)) { let r; try { r = (await import(more)).run(["check", ...process.argv.slice(2)]); } catch (e) { r = { bad: true, text: e.message }; } (r.bad ? console.error : console.log)(r.text); process.exit(r.bad ? 1 : 0); }
console.log(`OK. In ${appName(task.app)} it has ${effect(task, task.app)}. Whether the names in it exist in the model shows with Check only in Task Run.`);
