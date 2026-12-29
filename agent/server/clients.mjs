#!/usr/bin/env node
// Which chats on this PC know BIMja's server, and adding or taking it out. Used by the installer and the MCP Control Centre.
//   node clients.mjs status | add <id> [--no-server] | remove <id>          answers with one JSON object
// It writes only BIMja's own entries in the chat's settings file and keeps the earlier file as <name>.bimja-backup.
// ChatGPT's desktop app gets BIMja as a plugin that carries the server: the folder "chatgpt" of the package is a marketplace of
// OpenAI's form with that one plugin, and two entries in ~/.codex/config.toml name it and switch it on. The app installs it from
// there at its next start, and again when the version rises. With --no-server it is the plugin without a server, from the folder
// "chatgpt-inside": one of the two is there, never both. Where the PC's managed settings refuse local plugins, nothing is written. Entries of earlier BIMja versions are taken out in the same step.
import { spawnSync } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const HERE = dirname(fileURLToPath(import.meta.url)), SERVER = join(HERE, "bimjaagent.mjs"), NAME = "bimjaagent", home = homedir();
const node = process.env.BIMJA_AGENT_NODE || process.execPath;
const roaming = process.env.APPDATA || (process.platform === "darwin" ? join(home, "Library", "Application Support") : join(home, ".config"));

/** Claude's settings file: the usual folder, or the one Windows gives the Store version of the app. */
function claudeFile() {
  const usual = join(roaming, "Claude", "claude_desktop_config.json"); if (existsSync(dirname(usual)) || process.platform !== "win32") return usual;
  const packs = join(process.env.LOCALAPPDATA || "", "Packages"); try { for (const p of readdirSync(packs)) if (/^(AnthropicPBC\.)?Claude/i.test(p)) { const f = join(packs, p, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json"); if (existsSync(dirname(f))) return f; } } catch { /* no Store apps */ }
  return usual;
}
const codexFile = () => process.env.BIMJA_CODEX_CONFIG || join(process.env.CODEX_HOME || join(home, ".codex"), "config.toml");
const read = (f) => (existsSync(f) ? readFileSync(f, "utf8").replace(/^\uFEFF/, "") : "");
function write(f, text) { mkdirSync(dirname(f), { recursive: true }); if (existsSync(f)) copyFileSync(f, `${f}.bimja-backup`); writeFileSync(`${f}.new`, text); renameSync(`${f}.new`, f); }

const claudeJson = () => { const t = read(claudeFile()); if (!t.trim()) return {}; let d; try { d = JSON.parse(t); } catch { throw new Error(`Claude's settings file is not valid JSON, so BIMja did not touch it: ${claudeFile()}`); } if (d === null || typeof d !== "object" || Array.isArray(d) || (d.mcpServers !== undefined && (typeof d.mcpServers !== "object" || Array.isArray(d.mcpServers) || d.mcpServers === null))) throw new Error(`Claude's settings file is not in the form BIMja knows, so BIMja did not touch it: ${claudeFile()}`); return d; };
// BIMja's own tables, now and in earlier versions: the plugin and its marketplace; the servers bimjaagent (1.0 to 1.5) and
// bimja-agent (the app's own server up to 1.5); the plugin BIMja-agent from the repository's marketplace bimja-local.
const Q = `["']?`, SERVERS = new RegExp(`^\\[mcp_servers\\.${Q}(?:bimjaagent|bimja-agent)${Q}[.\\]]`), PLUGIN = new RegExp(`^\\[(?:marketplaces\\.${Q}bimja${Q}|plugins\\.["']bimjaagent@bimja["'])[.\\]]`), INSIDE = new RegExp(`^\\[(?:marketplaces\\.${Q}bimja-inside${Q}|plugins\\.["']bimjaagent@bimja-inside["'])[.\\]]`);
const OLD = new RegExp(`^\\[(?:marketplaces\\.${Q}bimja-local${Q}|plugins\\.["'](?:bimja-agent@[\\w-]+|bimjaagent@(?!bimja(?:-inside)?["'])[\\w-]+)["'])[.\\]]`);
const TABLE = { test: (t) => SERVERS.test(t) || PLUGIN.test(t) || INSIDE.test(t) || OLD.test(t) };
/** The TOML text without BIMja's tables and their sub-tables. Brackets inside a multi-line text are not tables. */
export function withoutToml(text, seen = () => {}) {
  const out = []; let skip = false, inside = null;
  for (const line of text.split(/\r?\n/)) {
    const t = line.trim(); if (!inside && t.startsWith("[")) { skip = TABLE.test(t); if (skip) seen(t); } if (!skip) out.push(line);
    for (const q of ['"""', "'''"]) { if (inside && inside !== q) continue; const n = line.split(q).length - 1; if (n % 2) inside = inside ? null : q; }
  }
  return out.join("\n").replace(/\n{3,}/g, "\n\n").trimEnd();
}
const lit = (s) => (/['\n\r]/.test(s) ? JSON.stringify(s) : `'${s}'`);
export const toml = () => `[mcp_servers.${NAME}]\ncommand = ${lit(node)}\nargs = [${lit(SERVER)}]\nstartup_timeout_sec = 30\ntool_timeout_sec = 120\n`;
// Only in the package; a clone gives the desktop app the server alone. With the server, and without one:
const KINDS = { server: { shop: join(HERE, "..", "chatgpt"), market: "bimja", heads: PLUGIN }, inside: { shop: join(HERE, "..", "chatgpt-inside"), market: "bimja-inside", heads: INSIDE } };
const shop = (k = KINDS.server) => existsSync(join(k.shop, ".agents", "plugins", "marketplace.json"));
export const pluginToml = (k = KINDS.server, on = true) => `[marketplaces.${k.market}]\nsource_type = "local"\nsource = ${lit(resolve(k.shop))}\n\n[plugins."${NAME}@${k.market}"]\nenabled = ${on}\n`;
/** Whether the settings name this folder's plugin and nothing of BIMja besides. The app writes the file too, in its own spelling. */
function named(t, own, k = KINDS.server) {
  if (!own.length || !own.every((h) => k.heads.test(h)) || !own.some((h) => h.startsWith("[plugins"))) return false; const at = new RegExp(`^\\[marketplaces\\.${Q}${k.market}${Q}\\]\\s*$([^[]*)`, "m").exec(t)?.[1] || "", v = /^\s*source\s*=\s*(".*"|'.*')\s*$/m.exec(at)?.[1]; if (!v) return false;
  let p = v.slice(1, -1); if (v[0] === '"') try { p = JSON.parse(v); } catch { return false; } const same = (x) => { const r = resolve(x.replace(/^\\\\\?\\/, "")); return process.platform === "win32" ? r.toLowerCase() : r; }; return same(p) === same(k.shop);
}
const ownOf = (t) => { const own = []; withoutToml(t, (h) => own.push(h)); return own; };
/** The desktop app's own copy of the plugin: taken away so that it takes the plugin of this folder afresh. */
const dropCopy = () => { for (const d of ["bimja", "bimja-inside", "bimja-local"]) try { rmSync(join(dirname(codexFile()), "plugins", "cache", d), { recursive: true, force: true }); } catch { /* the app has it open: it takes the new version by its number */ } };
/** Turned off in the app by the person: it stays off. */
const off = (t) => /^\[plugins\.["']bimjaagent@bimja[\w-]*["']\]\s*$[^[]*^\s*enabled\s*=\s*false/m.test(t);
/** Why the desktop app would not take a plugin from this PC, or null. Managed files are only read; what a workspace sends from the cloud cannot be seen here. */
export function refusal() {
  const machine = process.platform === "win32" ? join(process.env.ProgramData || "C:\\ProgramData", "OpenAI", "Codex") : "/etc/codex", places = [[process.env.BIMJA_CODEX_POLICY || join(machine, "requirements.toml"), true], [join(dirname(codexFile()), "managed_config.toml"), true], [codexFile(), false]];
  for (const [f, managed] of places) { let t; try { t = read(f); } catch { return managed ? `the managed settings of this PC cannot be read (${f})` : null; } let table = "", no = null; for (const line of t.split(/\r?\n/)) { const l = line.replace(/#.*$/, "").trim(), h = /^\[+\s*([^\]]+?)\s*\]+$/.exec(l); if (h) { table = h[1].replace(/["'\s]/g, ""); continue; } const m = /^([\w."'\s-]+?)\s*=\s*(.*)$/.exec(l); if (!m) continue; const key = `${table ? `${table}.` : ""}${m[1].replace(/["'\s]/g, "")}`;
      if (key === "features.plugins" && m[2] === "false" || key === "features" && /\bplugins\s*=\s*false/.test(m[2])) no = managed ? "plugins are turned off by the managed settings of this PC" : "plugins are turned off in ChatGPT's own settings"; if (managed && /(^|\.)restrict_to_allowed_sources$/.test(key) && m[2] === "true") no ||= "the managed settings of this PC allow plugins only from sources that the administrator chose"; if (managed && /restrict_to_allowed_sources\s*=\s*true/.test(m[2])) no ||= "the managed settings of this PC allow plugins only from sources that the administrator chose"; }
    if (no) return no; }
  return null;
}
const cli = (args) => spawnSync("claude", args, { encoding: "utf8", shell: process.platform === "win32", timeout: 15000, windowsHide: true });

export const CLIENTS = [
  {
    id: "claude", name: "Claude desktop app", file: claudeFile, found: () => existsSync(dirname(claudeFile())),
    added: () => { const e = claudeJson().mcpServers?.[NAME]; return e ? (e.args?.[0] === SERVER ? "here" : "other") : null; },
    add() { const d = claudeJson(); d.mcpServers = { ...(d.mcpServers || {}), [NAME]: { command: node, args: [SERVER] } }; write(claudeFile(), JSON.stringify(d, null, 2)); }, remove() { const d = claudeJson(); if (d.mcpServers) delete d.mcpServers[NAME]; write(claudeFile(), JSON.stringify(d, null, 2)); },
    next: "Close Claude completely (also its icon near the clock) and start it again.",
  },
  {
    id: "chatgpt", name: "ChatGPT desktop app, Codex", file: codexFile, found: () => existsSync(dirname(codexFile())),
    added: () => {
      const t = read(codexFile()), own = ownOf(t); if (!own.length) return null; if (named(t, own, KINDS.inside)) return "inside";
      return (shop() ? named(t, own) : own.every((h) => SERVERS.test(h) && !h.includes("bimja-agent")) && t.includes(lit(SERVER))) ? "here" : "other";
    },
    /** `server`: whether a plugin or entry with a local server is in the settings now, from this version or an earlier one. */
    more: () => { const t = read(codexFile()), own = ownOf(t); return { server: own.some((h) => !INSIDE.test(h)), off: off(t), refused: refusal() }; },
    add({ inside = false } = {}) {
      const k = inside ? KINDS.inside : KINDS.server; if (inside && !shop(k)) throw new Error("The plugin without a server is only in the package BIMja-windows.zip."); const no = refusal(); if (no && shop(k)) throw new Error(`Not added: ${no}. Nothing was changed.`);
      const now = read(codexFile()), t = withoutToml(now); if (shop(k)) { dropCopy(); if (named(now, ownOf(now), k)) return; } // named already: what the person allowed the plugin there stays
      write(codexFile(), (t ? `${t}\n\n` : "") + (shop(k) ? pluginToml(k, !(inside && off(now))) : toml()));
    },
    remove() { write(codexFile(), `${withoutToml(read(codexFile()))}\n`); dropCopy(); },
    next: "Restart the ChatGPT desktop app. In a chat that runs on this PC, type @, choose bimjaagent and write: open BIMja.",
  },
  {
    id: "claude-code", name: "Claude Code", file: () => "(added with its own command: claude mcp add)", found: () => cli(["--version"]).status === 0,
    added: () => { const r = cli(["mcp", "get", NAME]); return r.status === 0 ? (r.stdout.includes(SERVER) ? "here" : "other") : null; },
    add() { cli(["mcp", "remove", "--scope", "user", NAME]); const q = process.platform === "win32" ? (s) => `"${s}"` : (s) => s; const r = cli(["mcp", "add", "--scope", "user", NAME, "--", q(node), q(SERVER)]); if (r.status !== 0) throw new Error(`Claude Code did not take it: ${(r.stderr || r.stdout || "").trim().slice(0, 300)}`); }, remove() { const r = cli(["mcp", "remove", "--scope", "user", NAME]); if (r.status !== 0) throw new Error(`Claude Code did not take it out: ${(r.stderr || r.stdout || "").trim().slice(0, 300)}`); },
    next: "Start a new Claude Code session.",
  },
];
const words = { here: "added", inside: "added, without a server", other: "added by another BIMja version or folder" };
export const status = () => CLIENTS.map((c) => { const found = c.found(); let a = null, problem; if (found) try { a = c.added(); } catch (e) { problem = e.message; } let more = {}; if (found && c.more) try { more = c.more(); } catch { /* said above */ } return { id: c.id, name: c.name, found, added: !!a, words: problem || words[a] || (found ? "not added" : "not on this PC"), file: c.file(), ...more }; });

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [what, id, how] = process.argv.slice(2), inside = how === "--no-server"; let r;
  try {
    if (what === "status") r = { clients: status() };
    else if (what === "add" || what === "remove") {
      const c = CLIENTS.find((x) => x.id === id); if (!c) throw new Error(`Unknown chat ${id}.`); if (!c.found()) throw new Error(`${c.name} was not found on this PC.`); if (inside && id !== "chatgpt") throw new Error("Only ChatGPT has a plugin without a server.");
      if (what === "remove" && !c.added()) r = { in_words: `BIMja was not in ${c.name}.` }; else { c[what]({ inside }); if (!!c.added() !== (what === "add")) throw new Error(`The change did not stay in ${c.file()}.`); r = { in_words: what === "add" ? inside ? `The plugin without a server is in ${c.name}${c.more().off ? ", turned off as before: turn it on there under Plugins" : ""}. Restart it.` : `Added to ${c.name}. ${c.next}` : `Taken out of ${c.name}. Restart it.` }; }
    } else throw new Error("Use: status, add <id> or remove <id>.");
  } catch (e) { r = { error: e.message }; }
  console.log(JSON.stringify(r)); process.exit(r.error ? 1 : 0);
}
