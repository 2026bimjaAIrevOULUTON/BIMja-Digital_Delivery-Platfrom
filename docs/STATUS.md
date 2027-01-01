# Status and limits

What BIMja 1.10.0 does, what has been checked and what has not.

## In this version

- **One Windows package.** `BIMja-windows.zip` has one installer: the whole BIMja app, which works without the internet; the BIMja tab for Navisworks, Revit, pyRevit and AutoCAD; and the ChatGPT plugin.
- **BIMja in a chat.** The plugin works with no server inside the chat, or on the PC in the open BIMja window ([how](CHATGPT.md)).
- **The chat looks Revit up instead of guessing.** The plugin holds every public name of the Revit API of 2025, 2026 and 2027 with its signature, 725 facts on Revit, pyRevit and Dynamo with their sources, and the usual jobs with the action or call that does them. It says so when a name does not exist.
- **37 ready Revit scripts in the plugin.** For jobs that no single action does, such as walls from the lines of a DWG, floor finishes by room, door numbers after rooms, rooms against the brief, openings for ducts and pipes, a model health report and terrain from survey points, the chat fills in the person's values and writes the task, instead of writing new code each time. A value that is missing or of the wrong kind is said, and no example is taken over in silence.
- **16 more usual jobs in the Revit knowledge,** among them panel schedules, point clouds, beam systems, wall sweeps, excavation, gbXML and ramps, which were answered with another subject or not at all.
- **A task is checked before Revit sees it:** wrong names, ids that are gone, scripts that would be refused, and in a title block words that would overlap or cross a line, with a picture of the outcome.
- **In Revit:** **Try and take back** carries out a whole task, reads the outcome and undoes it. `view.picture` saves a picture of what was drawn. `code.run` runs a C# script that a person reads first and the add-in checks against a list ([how](AGENT-CONTROL.md#scripts-in-revit)). The plugin also writes Dynamo graphs and pyRevit buttons with checked names.
- **Survey control:** `control_check` (Site, Survey control) compares the model with surveyed points and tells a wrong position, a wrong point, a scale and a height shift apart.
- **4D in IFC:** `export_ifc {schedule: true}` (4D schedule, Export IFC with schedule) writes tasks, WBS, dates, links and the elements of each task as IFC4. A duration is left out, because it depends on the calendar.
- **Mirror:** in place or as a copy. Doors and windows go with their wall. A twisted or sloping solid becomes a mesh.
- **3D and FBX:** upright plates and beam ends with a concave outline are drawn whole, and `describe` works after a boolean.
- **AutoCAD:** Task Context works with "Layouts and viewports" ticked. A part that cannot be read no longer loses the rest.
- **Revit:** the BIMja tab also works on an open family, title blocks first. Nothing is written over unless the task says so.

## What BIMja does

There are 261 commands, and every one is reachable from the UI, from `window.bimja` and from the runner. Over MCP, the 220 that do not need the 3D view run headless. In the app, `Ctrl+K` opens each one as a form with a field for every option. A test fails when a command reads an option that is not listed. All of them go through one command bus, which keeps an attributed, undoable log. Agent writes are proposals until a person applies them.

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
- The Revit work of 1.9.0 and 1.10.0 in a real Revit: the trial, the picture and scripts first of all. The 37 ready scripts are compiled against the real API names of the three versions by the checks, and none has run in Revit. It is compiled for Revit 2025 to 2027 and run with a make-believe Revit. In a comparison on ten invented jobs, each done twice by the same chat model (Claude), 20 of 20 came out ready to run, against 17 with 1.8.0; nothing in it ran in Revit, so it shows a direction and not a rate.
- The current plugin inside ChatGPT itself.
- The IFC programme in other programs: IfcOpenShell reads it without errors; Navisworks, Synchro and others are not tried.
- Rendering on a range of physical graphics cards, and Safari on an iPhone.
- The logistics export inside the Unity Editor, and the Docker image.

## Known limits

- What a label in a Revit title block shows is changed by hand (Edit Label), in every version of Revit.
- `control_check` checks the numbers it is given. It is not a survey.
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
