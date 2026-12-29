# Status and limits

What BIMja 1.8.2 does, what has been checked and what has not.

## In this version

- **One Windows package.** `BIMja-windows.zip` has one installer: the whole BIMja app, which works without the internet; the BIMja tab for Navisworks, Revit, pyRevit and AutoCAD; and the ChatGPT plugin.
- **BIMja in a chat.** The plugin works with no server inside the chat, or on the PC in the open BIMja window ([how](CHATGPT.md)).
- **3D and FBX:** upright plates and beam ends with a concave outline are drawn whole, and `describe` works after a boolean.
- **AutoCAD:** Task Context works with "Layouts and viewports" ticked. A part that cannot be read no longer loses the rest.
- **Revit:** the BIMja tab also works on an open family, title blocks first. Nothing is written over unless the task says so.

## What BIMja does

There are 259 commands, and every one is reachable from the UI, from `window.bimja` and from the runner. Over MCP, the 219 that do not need the 3D view run headless. All of them go through one command bus, which keeps an attributed, undoable log. Agent writes are proposals until a person applies them.

| Area | What works |
|---|---|
| Authoring and geometry | Levels, walls, doors, windows, floors, rooms, roofs, mass/revolve/sweep/loft/boolean/array, families with parameters, ornament (mouldings from a profile library, chhajja with brackets, jali screens, inlay), IFC export |
| Information management (ISO 19650) | Standards, naming check and fix, TIDP/MIDP, LOIN, IDS, CDE states, BEP, audit |
| Rendering | WebGL by default; optional realtime PBR, WebGPU raster and path tracing; OIDN denoising and FSR; one-call presets with physical sky, sun, ground and entourage; procedural materials with approvals; camera paths; frozen 4D renders; PNG, WebM and Blender/Cycles exchange; path-traced stills through the Cycles worker (`render_job`) |
| Revit bridge | Two-way commands with the BIMja Bridge add-in (Revit 2025–2027 builds in CI); sheet-transform export; API search |
| Revit handover (pyRevit) | After a person approves the model: plan the Revit files, coordinates, levels, grids, elements, views, schedules, sheets and links; pyRevit buttons build them; a receipt comes back. Run against a simulated Revit only |
| Site and field | Survey import (CSV, DXF, LandXML, LAS, PLY), grading, site report; RFIs, submittals, inspections, NCRs and permits to work with FIDIC/NEC references; photos; QR codes; offline app |
| Documents | Drafted sheets with QA, drawing packs, a full construction set and a UP 2026 submission set, Revit-style GA plans, elevations and sections, a drafting standards check, ISO 19650 publish (PDF with embedded fonts, DXF, register); sheets anchored to the model; PDF alignment from grid bubbles; plain-language check of site and drawing text (`ste_check`) |
| Session and agents | describe, script (atomic batches), log, proposals, apply/reject, undo/redo, pause agents |
| Geo and twin | Geolocation, CRS, city context from OSM, sun and solar studies, live sensors (MQTT), history |
| Project controls | Working calendars (UAE midday break, P6 and MS Project calendars), CPM, DCMA 14-point, EVM with earned schedule, delay risk (Monte Carlo), dashboard |
| Team and delivery | Project brief, agent team by project type (8 types), RACI, delivery status, delivery review, blocker investigations dispatched to role agents with independent verification |
| Coordination | Clashes by zone from Navisworks: study, moves that fit, the fix modelled, decisions back ([Clashes by zone](CLASHES-BY-ZONE.md); not yet run with a real Navisworks). Federation, clash (masses, walls with voids, floors, roofs), issues, BCF import, export and merge |
| 3D view | Selection, isolate, section, walkthrough, sheet overlay |
| Cost and handover | 5D estimate, assets, COBie with system and space links, handover checks |
| 4D | Activities, links, P6/MSPDI import, auto sequence, timeline, animation |
| Scan to BIM | E57/LAS/PLY/PTS/PTX import, wall/column/pipe detection, modelling with provenance, deviation |
| 4D logistics | Equipment with joints, routes, timed zones, excavation cells, material ledger, swept-envelope screening, Blender and Unity exports |
| Analytics, QS, code, handover | Power BI star schema (full and delta); NRM2 BOQ and valuations; Dubai Building Code screening and RFIs |

The **team server** (`server/`, Docker) adds:
- accounts and project roles (viewer, field, editor, manager, owner);
- server-side command execution with an audit log;
- live updates between browsers;
- photo storage;
- read-only Power BI keys.

## What is checked on every change

- The full test suite (`npm test`), the first-load size limit and a list of every package used.
- Exported IFC files with IfcOpenShell, clashes against IfcOpenShell and coordinates against PROJ.
- The app in Chromium, Firefox and WebKit.
- The Windows package: install, open, update and remove on a Windows machine, with stand-ins for the Autodesk programs.
- The add-ins compile for Navisworks, Revit 2025 to 2027 and AutoCAD 2024 to 2027.

## Not yet verified

- The add-ins and pyRevit buttons inside a real Navisworks, Revit, pyRevit, AutoCAD or IMAGINiT Clarity, except where a person has reported a result. Try them on a copy of a model first.
- The current plugin inside ChatGPT itself.
- Rendering on a range of physical graphics cards, and Safari on an iPhone.
- The logistics export inside the Unity Editor, and the Docker image.

## Known limits

- Structural sheets are indicative until a licensed engineer designs and signs them. Submission sheets do not imply approval by an authority.
- `auto_sequence` makes a generic floor-by-floor sequence, not a programme.
- Not available offline: maps, satellite and terrain, OpenStreetMap buildings, weather, opening from a web address, and DWG import (DXF works).
- The pitched roof covers the bounding rectangle of its outline, without hips or valleys. The stair is one straight flight without landings.
- Opening a very large IFC blocks the page while it is read.
- Team server: no undo after a restart, proposals are not kept across restarts, no single sign-on or two-factor sign-in, SQLite only.

## What comes next

- **Agents:** one work queue with acceptance checks per task, role permissions, and a 3D and property comparison before a proposal is applied.
- **Drawings and model together:** sheet and 3D view side by side, shared issue pins, and comparison of two revisions.
- **Connectors:** prove the Revit, Navisworks and AutoCAD routes on real projects, version by version.
- **Depth:** more element types from scans, clash rules, and measured quantities for services and finishes.
