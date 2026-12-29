#!/usr/bin/env node
// node check.mjs <task file>: checks a BIMja task the way the add-in does, before anyone opens it. Node.js 20 or later, no packages.
import { readFileSync } from "node:fs";
import { APPS, appName, effect, problems } from "./tasks.mjs";
const file = process.argv[2]; if (!file) { console.error("node check.mjs <task file>"); process.exit(2); }
let task; try { task = JSON.parse(readFileSync(file, "utf8").replace(/^\uFEFF/, "")); } catch (e) { console.error(`Not valid JSON: ${e.message}`); process.exit(1); }
if (!APPS.includes(task?.app)) { console.error(`"app" should be one of: ${APPS.join(", ")}.`); process.exit(1); }
const bad = problems(task, task.app); if (bad.length) { console.error(bad.join("\n")); process.exit(1); }
console.log(`OK. In ${appName(task.app)} it has ${effect(task, task.app)}. Whether the names in it exist in the model shows with Check only in Task Run.`);
