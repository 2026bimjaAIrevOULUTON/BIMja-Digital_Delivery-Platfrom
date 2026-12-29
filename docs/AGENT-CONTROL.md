# Navisworks, Revit and AutoCAD from the chat

One **BIMja tab** with the same four buttons in Navisworks, Revit and AutoCAD, and one chat plugin, **bimjaagent**, whose server also opens the BIMja app and works in it ([CHATGPT.md](CHATGPT.md)).

| Button | What it does |
|---|---|
| **Task Context** | Writes what is open (files, units, levels, sets, tests, types, what you selected) to `X.bimjacontext.json`, for the chat to read |
| **Task Run** | Opens a task file, or takes a pasted one, shows every step in words, checks it, runs it, and writes `X.bimjaresult.json` |
| **Agent Control** | Lets a chat on this PC work in the app directly: off, read only, ask me before each change, or automatic. Off when the app starts |
| **MCP Control Centre** | Which apps and chats are connected, adding BIMja to a chat or taking it out, other MCP servers to pass on, the path of the plugin zip, and what ran |

```
any chat, web or phone ── bimjaagent.zip (skills) ──▶ X.bimjatask.json ──▶ Task Run ──┐
chat app on this PC ── bimjaagent server (MCP, stdio) ── named pipe + key ──▶ Agent Control ──▶ the same actions in the app
ChatGPT on the web ── OpenAI's tunnel, started by the person ──▶ the same server         │
                                                                                      └──▶ X.bimjaresult.json, back to the chat
```

## What works in which chat

| Chat | Task files | Directly in the app |
|---|---|---|
| Claude desktop, Claude Code | yes | yes: the installer adds the server, or open `bimjaagent.mcpb` |
| ChatGPT desktop, Codex | yes | in chats that run locally on the PC: the installer adds the plugin, with the server in it |
| ChatGPT on the web | yes, with `bimjaagent.zip`, which also runs all of [BIMja inside the chat](CHATGPT.md#inside-the-chat-with-no-server) | through your own OpenAI tunnel (`CONNECT-CHATGPT-WEB.cmd`), where your plan or workspace allows custom MCP servers that make changes |
| ChatGPT on the phone, Claude on the web or phone | yes, with `bimjaagent.zip` | no: an uploaded plugin cannot start a program on your PC |

### ChatGPT, checked against OpenAI's pages on 27 and 28 December 2026

- **The zip.** `bimjaagent.zip` has the root `plugin.json`, the skills and the icon that [Package your plugin](https://developers.openai.com/plugins/build/plugins) asks for, inside the [upload limits](https://developers.openai.com/plugins/deploy/submission) (`tests/agent/pack.mjs`). It holds no server on purpose: a plugin with a local server is [desktop only](https://developers.openai.com/plugins/deploy/desktop-only), and this one has to work on the web and phone too. Upload: Plugins, Add, Upload plugin archive, where the plan and the workspace show it.
- **ChatGPT desktop.** The installer names the plugin in `~/.codex/config.toml`, and the app installs it from the package by itself, with its server ([how](CHATGPT.md#route-1-chatgpts-desktop-app-with-the-package)). Local servers work only in chats that run locally.
- **ChatGPT on the web.** `agent/web/connect.mjs` runs OpenAI's `tunnel-client` ([Secure MCP Tunnel](https://developers.openai.com/api/docs/guides/secure-mcp-tunnels)) with BIMja's server behind it. In ChatGPT: Plugins, +, Add custom MCP server, Connection: Tunnel, Create as a plugin. OpenAI's [help page](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt) names Business, Enterprise and Edu for tools that make changes, and read-only for Pro; other plans are not settled there, so try it. ChatGPT asks before a tool that makes changes, and Agent Control asks in the app.
- **One tunnel.** The same server has the BIMja app's tools, so one tunnel is enough. A tunnel carries one connection: disconnect it in the BIMja app's Settings before CONNECT-CHATGPT-WEB.cmd uses it.
- **Run in OpenAI's own Codex program,** the engine of the desktop app, on Windows and Linux: the plugin, its server, its skills and calls to the app. **Not run:** a real ChatGPT with this plugin, on any plan.

## Files

All three are JSON, because a chat writes it without mistakes, a person can read it, and it can be checked before it runs. A task:

```json
{ "format": "bimjatask", "version": 1, "app": "navisworks", "title": "Ducts against walls",
  "steps": [
    { "id": "d", "do": "sets.create_search", "with": { "name": "Ducts", "where": [["Element", "Category", "equals", "Ducts"]] } } ] }
```

The buttons also take files that end in `.bimjatask`, `.bimjacontext` or `.txt`, and pasted text. Files go to `Documents\BIMja`.

## What it can do

180 actions, listed with their arguments in [`agent/actions`](../agent/actions). The same list is what the add-in runs, what the server offers and what the plugin's skills show.

- **Navisworks (48):** find and count items, search and selection sets (also one per value of a property), clash tests, a matrix of sets, run, group (by item, by a property such as level, or by distance), status, assign, reports; colour by a property, hide and isolate, viewpoints, section boxes, pictures; TimeLiner tasks; own properties; append, refresh, save as NWD.
- **Revit (80):** levels, grids, walls, floors, ceilings, roofs, rooms, families of every category, ducts, pipes, trays and conduits; parameters and numbering; views, filters, sheets, tags, dimensions, notes, schedules; phases, worksets, links, revisions, interference check, purge; PDF, DWG, IFC, NWC and schedule exports.
- **Revit family files (.rfa), title blocks first:** Task Context and Task Run work in an open family as in a project. The context has the size, lines, notes, labels, pictures, regions, revision table, types, parameters and styles; tasks draw, move, restyle, fill in types and parameters, link visibility, save under a new name and load into an open project. An action that needs a project is refused there before anything runs, and the other way round. From a project, the title block of the open sheet is read from a copy of its family.
- **AutoCAD (52):** layers, styles, blocks and attributes, all common drawing and changing, hatches, dimensions, leaders, tables, solids, find and replace, layouts, viewports, external references, PDF plots, audit, purge, clash of solids.
- **Everything else in the app's API:** `api.call` reaches public Autodesk API types by name. `app.command` presses a command of the app, and a window that opens is filled in by the person.

### What cannot be done, and the way round

| App | Not possible | Instead |
|---|---|---|
| Navisworks | Rendered pictures and films, materials and lights (Autodesk Rendering) | Export BIMja and the BIMja rendering studio, or its Navisworks film button |
| Navisworks | Animator and Scripter | Saved viewpoints (view.save) or a walkthrough from the rendering studio |
| Navisworks | Navisworks' own clash report | clash.report writes one as a web page and CSV |
| Navisworks | Clash rules (ignore clashes between items in the same layer and so on) | Better sets for both sides, clash.group, or tick the rules by hand once in the test |
| Navisworks | TimeLiner simulation and its video | timeliner.add prepares the tasks; press Simulate by hand |
| Navisworks | Quantification takeoff | model.count_by and export.table |
| Navisworks | Clash Detective in Navisworks Simulate or Freedom | Navisworks Manage |
| Revit | What a label in a title block or tag shows, and a new label (no call in any version; Revit 2027 is the first that lets it be read) | Edit Label by hand; a task moves, copies, aligns, deletes and restyles labels |
| Revit | Design options | app.command DesignOptions opens the window |
| Revit | New phases | app.command Phases opens the window, or start from a template that has them; items.phase then sets them |
| Revit | In-place families | A loadable family (the BIMja platform can build one) or app.command ModelInPlace |
| Revit | A first legend, and the parts of a legend | Keep one legend in the template; view.create copies it |
| Revit | Editing inside a group | Ungroup and group again by hand, or change the type |
| Revit | Editing the sketch of a roof, stacked wall types | Delete and make the roof again; bring stacked wall types from a template |
| Revit | Rendering | Export to the BIMja rendering studio, or app.command Render |
| Revit | Transfer Project Standards in one press | Project Standards on the BIMja tab (pyRevit); app.command opens it |
| Revit | Undo from the chat | Press Undo in Revit once: a task is one undo step |
| AutoCAD | AutoCAD LT | The full AutoCAD |
| AutoCAD | Commands that only work in a window (Sheet Set Manager, Render settings, Express Tools windows) | app.command opens them and the person fills them in; most have a form without a window, such as -PLOT |
| AutoCAD | Clash checks on surfaces, meshes or 2D linework | Export the drawing to Navisworks and use clash.create there |
| AutoCAD | AutoLISP or script files from the chat | The actions here, app.command and api.call |

## Safety

- A task is one undo step where the app allows it. In Revit a task that fails is taken back by itself, up to its last file step; in Navisworks and AutoCAD press Undo. Files that were written or saved are not undone.
- **Ask me** shows each change in the app in words, with how much it touches. Deleting, writing or opening files, app commands and `api.call` are shown even in automatic. Holding Esc stops after the step that runs.
- Only programs of the same Windows user with the key in `%LOCALAPPDATA%\BIMja\agent` reach the add-in. No network port is opened.
- No code, script, macro or LISP from a chat is run. `api.call` refuses every call that takes a file or folder, processes, reflection and everything outside the app's own API.
- What a chat reads from a model goes to the company that runs the chat. For work that must not leave the PC, keep Agent Control off and do not upload context files.

## How it fits the rest of BIMja

Clashes grouped here can go on to the BIMja platform with the *Clashes by zone* button of BIMja's rendering add-in for Navisworks; the BIMja tab of both is one tab. In Revit everything is on the one BIMja tab: BIMja Bridge, which sends approved platform changes to Revit, the four buttons, and with pyRevit also Project Standards and Revit handover. A chat can open those two for you (`app.command`, listed in the plugin's Revit skill), but their windows are answered by you. Rendering stays with Export BIMja and the rendering studio.

## State of testing

Checked by machine: the action lists against the code, task rules on both sides, the server over a real Windows pipe, the installer on Windows with stand-in programs, the plugin in OpenAI's Codex program, AutoCAD 2024 to 2027 and Revit 2025 to 2027 compiled against reference assemblies, the Navisworks actions on an invented model with a make-believe Navisworks, and the Revit family actions on an invented title block with a make-believe Revit (`tests/revit-family`). **Not yet run inside the real Navisworks, Revit or AutoCAD.** Try it on a copy first.

## Build

```
npm run test:agent                                    # rules, server, plugin files
dotnet build agent/autocad -c Release -p:Acad=2025    # 2024, 2025 (also 2026), 2027
dotnet build revit/BIMja.Bridge -c Release -p:RevitVersion=2026
dotnet run --project agent/navisworks/try -c Release  # Navisworks actions on an invented model
dotnet run --project tests/revit-family -c Release    # Revit family actions on an invented title block
npm run pack:agent                                    # the chat files, in dist-agent/chat
```

The package people install from is `BIMja-windows.zip` in the [latest release](https://github.com/2026bimjaAIrevOULUTON/BIMja-platform/releases/latest): the BIMja app, the add-ins and the plugin. It also installs the pyRevit buttons for Revit, on the same BIMja tab ([Project Standards](../revit/pyrevit/STANDARDS.md), [Revit handover](../revit/pyrevit/README.md)). Before a release it is the artifact `BIMja-windows` of the workflow *Agent for Navisworks, Revit and AutoCAD*. It holds nothing from Autodesk: the Navisworks add-in is compiled on the person's PC against their own Navisworks. First steps: [START-HERE.md](../agent/installer/START-HERE.md).

Works with Navisworks, Revit and AutoCAD; not made or endorsed by Autodesk.
