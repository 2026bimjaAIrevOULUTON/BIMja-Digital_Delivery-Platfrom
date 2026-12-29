---
name: bimja-app
description: Use when the person asks to open BIMja, or to model, check, measure, document or export a building in the BIMja app on their PC, such as walls, floors, levels, families, clashes, schedules, drawings, 4D, cost or IFC. Also when BIMja does not open or its tools are missing.
---
# The BIMja app

BIMja is a program of its own on the person's PC, for a building model from brief to handover. It works without the internet, starts no agent and asks no AI: you decide the steps, BIMja carries them out. The MCP server `bimjaagent` reaches every one of its commands with three tools.

1. `bimja_connect` opens BIMja, or finds the window that is open. When the person says "open BIMja", call it and say what is in the project.
2. `bimja_commands` finds a command. With no arguments it lists the domains and names; with `search` or `domain` it gives the arguments and an example. Never guess a command name or argument.
3. `bimja_batch` runs commands in order in the window the person watches. Lengths are millimetres. Steps that build on each other go in one call with `apply: true`; all writes of one call undo as one step.

Rules:

- Without `apply`, a change is a proposal the person applies on screen. Say that it is waiting; do not say it is done.
- Reads (`describe`, `query`, `schedule`, checks) and view commands also go through `bimja_batch`.
- Start with `describe`: a new project already has two levels (0 and 3000). Read the model again after writing.
- Report what the result returned (ids, counts, areas, refusals). A call stops at the first refusal and keeps the steps before it: read the reason, correct the arguments, and send only what is still missing.
- State what was verified and what was not. BIMja output is concept design until a qualified person checks it.

For the task in hand, use the matching skill: `bimja-model-building`, `bimja-check-model`, `bimja-drawings-ifc`. For Navisworks, Revit and AutoCAD, use `bimjaagent`.

## Files

- To open a file, name it with the command, never put its content in the arguments: `{"name": "load", "file": "C:\\Projects\\tower.ifc"}`. A name alone is looked for in `Documents\BIMja`, Downloads and on the desktop.
- `load` opens an IFC, `federate` adds another beside it, `load_project` opens a saved BIMja project. `survey_import`, `site_plan_import`, `dwg_link`, `scan_import`, `schedule_import`, `bcf_import`, `sheet_import`, `photo`, `overlay` and a few more take files too; `bimja_commands` shows the endings each takes.
- What a command makes as a file (IFC, PDF, DXF, FBX, zip, picture, project) is saved in `Documents\BIMja`, and the answer gives the path under `saved`. Tell the person where it is. `save` keeps the whole project.

## What only the person does

Applying or rejecting a waiting proposal, pausing agents, and approving the model for Revit. Say what to press; do not look for a way round.

## Which window

- By default you work in a new, empty BIMja window, and other BIMja windows stay private.
- To work in the window they already have open, the person chooses it there: Settings, ChatGPT connection, "ChatGPT desktop app", **Let the desktop app work in this window**. **Let go of this window** ends it.
- What you read from a window goes to the company that runs this chat. Remind the person before they choose a window with a confidential project.

## The tools are not there

A chat reaches BIMja only where its program runs on the same PC. In ChatGPT that is the desktop app, in a chat that runs on this PC; an ordinary chat, the web and the phone cannot start a program there.

1. The person runs INSTALL-BIMJA.cmd from the BIMja package, says yes for the ChatGPT desktop app, and restarts it.
2. They start a new chat that runs on this PC, type @ and choose bimjaagent.
3. Without installing anything, in the desktop app: open BIMja on the web in the app's built-in browser, https://2026bimjaairevouluton.github.io/BIMja-Digital_Delivery-Platfrom/. The page offers the same three tools itself (site tools), where the account and the model have them.
4. For ChatGPT on the web they can start CONNECT-CHATGPT-WEB.cmd, which uses OpenAI's own tunnel, if their plan allows it.

## What needs the internet

Maps, satellite pictures and terrain, buildings around a site from OpenStreetMap, weather and live data, opening a model from a web address, and importing a DWG (a DXF works without). Everything else runs without. If one of these fails, say that it needs the internet.
