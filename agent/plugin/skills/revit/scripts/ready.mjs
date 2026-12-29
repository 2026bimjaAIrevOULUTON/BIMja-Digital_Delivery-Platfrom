// The ready C# scripts for code.run (../knowledge/ready-scripts.txt): found by words, filled in with the person's values and written as a task. No network, no packages.
import { readFileSync } from "node:fs"; import { fileURLToPath } from "node:url"; import { stem, words } from "./look.mjs";
const FILE = fileURLToPath(new URL("../knowledge/ready-scripts.txt", import.meta.url)); let all;
/** Every script: { id, job, words, inputs: [{ name, example, about }], mind, reads, code }. */
export function scripts() {
  return all ??= readFileSync(FILE, "utf8").replace(/\r\n/g, "\n").split(/^=== /m).slice(1).map((part) => {
    const cut = part.indexOf("\n---\n"), [id, ...head] = part.slice(0, cut).split("\n"), s = { id: id.trim(), job: "", words: "", inputs: [], mind: "", reads: false, code: part.slice(cut + 5).trim() };
    for (const l of head) { const m = /^(\w+): (.*)$/.exec(l); if (!m) continue; if (m[1] === "input") { const i = /^(\w+) = (.*) \| (.*)$/.exec(m[2]); s.inputs.push({ name: i[1], example: JSON.parse(i[2]), about: i[3] }); } else s[m[1]] = m[1] === "reads" ? m[2] === "yes" : m[2]; }
    return s;
  });
}
const THIN = new Set("a an the of to in on at by for from with and or is are all every each my me i it that this do does how can make create new add set change get find list check show read which what where into them their revit script name auto automatic automatically".split(" ").map(stem));
/** The scripts that fit a question, best first. Only close ones: a script about something else is worse than none. */
export function find(question, limit = 3) {
  const every = [...new Set(words(question))]; let want = every.filter((w) => !THIN.has(w)); if (want.length < 2) want = every.filter((w) => !/^(my|the|a|an|i|to|in|on|of|for|please)$/.test(w)); if (!want.length) return [];
  return scripts().map((s) => { const main = new Set([...words(s.job), ...words(s.id.replace(/-/g, " "))]), phrases = s.words.split(",").map((p) => new Set(words(p))), loose = new Set([...main, ...phrases.flatMap((p) => [...p])]);
    const got = want.filter((w) => loose.has(w)).length / want.length, whole = Math.max(0, ...[new Set(words(s.id.replace(/-/g, " "))), ...phrases, ...(want.length > 2 && want.every((w) => main.has(w)) ? [main] : [])].map((p) => want.filter((w) => p.has(w)).length / want.length)); return { s, whole, got, score: whole + 0.4 * got }; })
    .filter((x) => x.whole === 1 || (x.whole >= 0.6 && x.got === 1 && want.length > 2)).sort((a, b) => b.score - a.score).slice(0, limit).map((x) => x.s);
}
export const line = (s) => `${s.id}: ${s.job}${s.reads ? " (only reads)" : ""}`;
export function describe(s) {
  return [`READY SCRIPT ${line(s)}`, s.inputs.length ? `Values:\n${s.inputs.map((i) => `  ${i.name}: ${i.about}. Example: ${JSON.stringify(i.example)}`).join("\n")}` : "It needs no values.", s.mind && `Mind: ${s.mind}`,
    `Write the task: node scripts/revit.mjs ready ${s.id}${s.inputs.length ? ` --set '${JSON.stringify(Object.fromEntries(s.inputs.map((i) => [i.name, i.example])))}'` : ""} --out my.bimjatask.json`,
    "It was compiled against the Revit API of 2025, 2026 and 2027, and has not run in a real Revit yet: Try and take back comes first."].filter(Boolean).join("\n");
}
const kind = (v) => (Array.isArray(v) ? "a list" : v === null ? "nothing" : typeof v === "object" ? "an object" : { string: "text", number: "a number", boolean: "true or false" }[typeof v]);
/** The task that runs a script with the person's values. Every value has to be given: an example is never taken over in silence. */
export function task(id, values = {}) {
  const s = scripts().find((x) => x.id === id); if (!s) throw new Error(`There is no ready script "${id}".`);
  const wrong = []; for (const i of s.inputs) if (!(i.name in values)) wrong.push(`"${i.name}" is missing: ${i.about} (example: ${JSON.stringify(i.example)})`); else if (kind(values[i.name]) !== kind(i.example)) wrong.push(`"${i.name}" should be ${kind(i.example)}, not ${kind(values[i.name])}`);
  for (const k of Object.keys(values)) if (!s.inputs.some((i) => i.name === k)) wrong.push(`"${k}" is not a value of this script`); if (wrong.length) throw new Error(`${s.id}:\n- ${wrong.join("\n- ")}`);
  return { format: "bimjatask", version: 1, app: "revit", title: s.job, steps: [{ id: "script", do: "code.run", with: { why: `${s.job}.${s.mind ? ` ${s.mind}` : ""}`, ...(s.inputs.length && { inputs: values }), ...(s.reads && { read_only: true }), code: s.code.split("\n") } }] };
}
