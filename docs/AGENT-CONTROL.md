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

182 actions, listed with their arguments in [`agent/actions`](../agent/actions). The same list is what the add-in runs, what the server offers and what the plugin's skills show.

- **Navisworks (48):** find and count items, search and selection sets (also one per value of a property), clash tests, a matrix of sets, run, group (by item, by a property such as level, or by distance), status, assign, reports; colour by a property, hide and isolate, viewpoints, section boxes, pictures; TimeLiner tasks; own properties; append, refresh, save as NWD.
- **Revit (82):** levels, grids, walls, floors, ceilings, roofs, rooms, families of every category, ducts, pipes, trays and conduits; parameters and numbering; views, filters, sheets, tags, dimensions, notes, schedules; phases, worksets, links, revisions, interference check, purge; PDF, DWG, IFC, NWC and schedule exports.
- **Revit family files (.rfa), title blocks first:** Task Context and Task Run work in an open family as in a project. The context has the size, lines, notes, labels, pictures, regions, revision table, types, parameters and styles; tasks draw, move, restyle, fill in types and parameters, link visibility, save under a new name and load into an open project. An action that needs a project is refused there before anything runs, and the other way round. From a project, the title block of the open sheet is read from a copy of its family.
- **Try and take back (Revit):** a trial carries out every step that can be undone, reads what comes out, makes the picture, and takes everything back. The result says what the file would be like. It is refused in a model that is attached to its central file, where taking back is not certain: use a detached copy there. After a real run the result holds what is there now, so the next task does not start from old ids; `for_state` in a task lets the add-in say when the file has changed since.
- **Pictures (Revit):** `view.picture` saves a PNG of a view, a sheet or the open family. The person uploads it; a chat cannot see it otherwise.
- **Scripts (Revit):** `code.run` takes a short C# script for what no action does ([below](#scripts-in-revit)).
- **AutoCAD (52):** layers, styles, blocks and attributes, all common drawing and changing, hatches, dimensions, leaders, tables, solids, find and replace, layouts, viewports, external references, PDF plots, audit, purge, clash of solids.
- **Everything else in the app's API:** `api.call` reaches public Autodesk API types by name. `app.command` presses a command of the app, and a window that opens is filled in by the person.

### Scripts in Revit

A task can hold a C# script for loops, conditions and geometry that no action covers. Before it runs:

1. Task Run opens the script in full, and the person reads it and decides. A chat with Agent Control cannot run one without that window, also when it may do other things by itself.
2. The add-in compiles it against the Revit that is open and goes through every name in it. Only names on a list may be used ([the rules](../agent/script/Rules.cs), [the Revit names](../agent/script/revit-members.txt)): no files, network, other programs, windows, saving, linking, exporting or other documents.
3. It runs inside the task's own undo step, with a time limit.

This keeps out mistakes and ordinary misuse. It is not a prison for a hostile program: read a script as you would read a macro. To switch scripts off on a PC, put `"scripts": false` into BIMja's `settings.json`; for all users of a PC, an administrator puts `{ "scripts": false }` into `%ProgramData%\BIMja\policy.json`, which a person's own settings cannot change.

### What the chat knows about Revit

The plugin carries a knowledge base, so that a chat looks things up in place of guessing: every public name of the Revit API of 2025 to 2027 with its signature and the years it is in, about 700 facts on how Revit, pyRevit and Dynamo behave, each with the page it comes from, and which action or API does which job. `node scripts/revit.mjs` in the Revit skill opens it, reads context and result files, works out the panels of a title block in mm, and checks a task before Revit sees it: names, ids that are gone, scripts, and words that would overlap in a title block. It runs in the chat's own workspace and contacts nothing.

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
| Revit | What a label in a title block or tag shows (its parameters, sample value, prefix, suffix). No version of Revit has a public call that changes it; only Revit 2027 lets an add-in read it | By hand: select the label, Edit Label, choose the parameters. A task can add the shared parameter first (rfa.parameter), and move, align, delete and restyle labels |
| Revit | A new label. No public call makes one in any version | Keep a title block that has all labels and only move them; or by hand: Create tab, Label (app.command Label starts the tool). items.copy may copy one: that is not confirmed in Revit, so look at the result with view.picture |
| Revit | A title block changed from the sheet, without opening it. Revit can do it (it edits the family in the background and loads it back), BIMja's tasks do not yet | titleblock.read reads it from the sheet; the person selects it, presses Edit Family and runs the task there; rfa.to_project puts it back |
| Revit | Making, renaming or switching design options. An add-in can read them and filter by them, and what it makes lands in the option that the person has open; the rest has no call | app.command DesignOptions opens the window; the person picks the option, then the task runs |
| Revit | New phases. No public call makes, copies or renames one; phase filters can be made | app.command Phases opens the window, or start from a template that has them; items.phase then sets them, code.run makes phase filters (PhaseFilter.Create) |
| Revit | In-place families. No public call makes or edits one; it can be found, read, filled in and deleted | A loadable family (the BIMja platform can build one) or app.command ModelInPlace |
| Revit | A first legend in a project that has none. No call makes one from nothing | Keep one legend in the template; view.create copies it. Parts of a legend can be made: copy one that is there and give it another type with code.run (LEGEND_COMPONENT) |
| Revit | Editing inside a group that is placed more than once. There is no group edit mode for add-ins. Values that may vary by group, and a group placed only once, can be changed | Set the values with parameter.set; for the shape the person presses Edit Group, or changes the type |
| Revit | Lines of a roof's sketch, stacked wall types. A roof's slopes, offsets and shape points can be changed with code.run, its sketch lines cannot; a stacked wall type can only be read. Sketches of floors, ceilings and wall profiles can be edited by the API, but not inside a BIMja task yet | Make the roof again and delete the old one; bring stacked wall types from a template |
| Revit | Starting a rendering. No call starts one; the settings of a 3D view can be prepared | view.picture for a plain picture now, the BIMja rendering studio, or app.command Render |
| Revit | Transfer Project Standards in one press. There is no single call; types, styles, templates and filters can be copied one kind at a time | Project Standards on the BIMja tab (pyRevit); app.command opens it |
| Revit | Undo from the chat. No call takes back a finished task. In a workshared model Revit can also lose its undo list when it borrows elements | The person presses Undo in Revit once: a task is one undo step. Try and take back shows the result without leaving anything |
| AutoCAD | AutoCAD LT | The full AutoCAD |
| AutoCAD | Commands that only work in a window (Sheet Set Manager, Render settings, Express Tools windows) | app.command opens them and the person fills them in; most have a form without a window, such as -PLOT |
| AutoCAD | Clash checks on surfaces, meshes or 2D linework | Export the drawing to Navisworks and use clash.create there |
| AutoCAD | AutoLISP or script files from the chat | The actions here, app.command and api.call |

## Safety

- A task is one undo step where the app allows it. In Revit a task that fails is taken back by itself, up to its last file step; in Navisworks and AutoCAD press Undo. Files that were written or saved are not undone.
- **Ask me** shows each change in the app in words, with how much it touches. Deleting, writing or opening files, app commands and `api.call` are shown even in automatic. Holding Esc stops after the step that runs.
- Only programs of the same Windows user with the key in `%LOCALAPPDATA%\BIMja\agent` reach the add-in. No network port is opened.
- No macro, LISP or program from a chat is run. The one exception is a script in a Revit task, which the person reads in full and allows each time ([how](#scripts-in-revit)). `api.call` refuses every call that takes a file or folder, processes, reflection and everything outside the app's own API.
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

The package people install from is `BIMja-windows.zip` in the [latest release](https://github.com/2026bimjaAIrevOULUTON/BIMja-Digital_Delivery-Platfrom/releases/latest): the BIMja app, the add-ins and the plugin. It also installs the pyRevit buttons for Revit, on the same BIMja tab ([Project Standards](../revit/pyrevit/STANDARDS.md), [Revit handover](../revit/pyrevit/README.md)). Before a release it is the artifact `BIMja-windows` of the workflow *Agent for Navisworks, Revit and AutoCAD*. It holds nothing from Autodesk: the Navisworks add-in is compiled on the person's PC against their own Navisworks. First steps: [START-HERE.md](../agent/installer/START-HERE.md).

Works with Navisworks, Revit and AutoCAD; not made or endorsed by Autodesk.
