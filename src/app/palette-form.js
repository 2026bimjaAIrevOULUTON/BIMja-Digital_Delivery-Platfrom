// The form of the command palette: every command with a field for each of its options, filled with an example, so that a person
// can run anything an agent can without writing JSON. The JSON stays below for who prefers it; both show the same arguments.
// Loaded when a command is first picked.
import "./palette-form.css";
import { byName } from "../commands/registry.js";
import "../commands/examples.js";
import { OPENS, splitFiles } from "../commands/files.js";
import { fieldOf, textOf, valueOf } from "../commands/fields.js";

const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

export function installPaletteForm({ bus, run }) {
  const $ = (s) => document.querySelector(s), dialog = $("#palette"), box = $("#palForm"), json = $("#palArgs"), out = $("#palOut"); let command = null, file = null;
  const args = () => JSON.parse(json.value || "{}"), write = (a) => { json.value = JSON.stringify(a, null, 2); };
  const field = (name, doc, a) => {
    const f = fieldOf(doc), v = textOf(a[name], f), attr = `name="${esc(name)}" data-arg`, pick = (list) => `<select ${attr}><option value=""></option>${[...new Set([...list, ...(v && !list.includes(v) ? [v] : [])])].map((x) => `<option${x === v ? " selected" : ""}>${esc(x)}</option>`).join("")}</select>`;
    return `<label class="pf${f.required ? " must" : ""}"><span>${esc(name.replace(/_/g, " "))}</span>${f.yes_no ? pick(["yes", "no"]) : f.choices ? pick(f.choices) : `<input ${attr} value="${esc(v)}" autocomplete="off" spellcheck="false">`}<small>${esc(String(doc).replace(/\?(?=\s|$)/, ""))}</small></label>`;
  };
  function draw(a) {
    const all = Object.entries(command.args || {}), first = all.filter(([k, d]) => fieldOf(d).required || a[k] !== undefined), rest = all.filter((x) => !first.includes(x)), open = $("#palMore")?.open;
    box.innerHTML = (OPENS[command.name] ? `<label class="pf"><span>file</span><input type="file" id="palFile" accept="${OPENS[command.name].split(" ").map((x) => `.${x}`).join(",")}"><small>read on this PC, in place of its data below</small></label>` : "")
      + first.map(([k, d]) => field(k, d, a)).join("") + (rest.length ? `<details id="palMore"${open || !first.length ? " open" : ""}><summary>${first.length ? `${rest.length} more option${rest.length > 1 ? "s" : ""}` : "Options"}</summary>${rest.map(([k, d]) => field(k, d, a)).join("")}</details>` : "") || `<p class="note">This command takes no options.</p>`;
  }
  /** The example with the selected element in the place of the example's ids. */
  function start(given) {
    const a = given ? { ...given } : structuredClone(command.example || {}), id = window.__bimjaSelectedAuthored; if (!id || given) return a;
    if ("ids" in a) a.ids = [id]; else if ("elements" in a && command.domain !== "coord") a.elements = [id]; else if ("element" in a) a.element = id; else if ("id" in a && /^(author|view)$/.test(command.domain)) a.id = id; return a;
  }
  box.addEventListener("input", (e) => {
    const el = e.target; if (el.id === "palFile") { file = el.files[0] || null; return; } if (!("arg" in el.dataset)) return;
    let a; try { a = args(); } catch { a = {}; } try { const v = valueOf(el.value, fieldOf(command.args[el.name])); if (v === undefined) delete a[el.name]; else a[el.name] = v; el.setCustomValidity(""); write(a); } catch { el.setCustomValidity("Not complete: a list is [1, 2], an object is {\"name\": \"value\"}"); }
    el.classList.toggle("bad", !el.checkValidity());
  });
  json.addEventListener("change", () => { try { draw(args()); } catch { /* said when it is run */ } });
  async function send(how) {
    const wrong = box.querySelector(".bad"); if (wrong) { out.textContent = `${wrong.name}: ${wrong.validationMessage}`; if (wrong.closest("details")) wrong.closest("details").open = true; wrong.focus(); return; }
    let a; try { a = args(); } catch (err) { out.textContent = `Arguments are not valid JSON: ${err.message}`; return; }
    const { name } = command; out.textContent = "Running…"; let given = null;
    if (file) try { const m = await import("./agent-files.js"); given = { name: file.name, bytes: new Uint8Array(await file.arrayBuffer()) }; for (const k of Object.keys(command.example || {})) if (JSON.stringify(a[k]) === JSON.stringify(command.example[k])) delete a[k]; a = { ...a, ...await m.fileArgs(name, given, { bus }) }; } catch (err) { out.textContent = err.message; return; }
    const r = await run(name, a, { dry_run: how === "dry" }); if (given && r.ok && how === "run") (await import("./agent-files.js")).filed(name, given, r, { bus });
    if (!r.ok) { out.textContent = r.refusals.map((x) => x.message).join("\n"); return; }
    const { data, files } = splitFiles(name, r.data, bus.model.data.name || undefined); if (files.length && how === "run") (await import("./agent-files.js")).downloadFiles(files);
    const text = data === undefined ? "" : typeof data === "string" ? data : JSON.stringify(data, null, 2), d = r.diff || {}, n = (k) => d[k]?.length || 0;
    out.textContent = [how === "dry" ? `Nothing was changed. It would add ${n("added")}, change ${n("modified")} and remove ${n("removed")} elements.` : files.length ? `Saved to your downloads: ${files.map((f) => f.name).join(", ")}` : "Done.", text.length > 20000 ? `${text.slice(0, 20000)}…` : text].filter(Boolean).join("\n\n");
    if (how === "run" && command.kind !== "read" && !files.length) setTimeout(() => dialog.close(), 350);
  }
  return { send, show(name, given) { command = byName[name]; file = null; out.textContent = ""; const a = start(given); write(a); draw(a); (box.querySelector("input,select") || json).focus(); } };
}
