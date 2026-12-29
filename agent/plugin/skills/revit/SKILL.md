---
name: revit
description: Revit 2025 to 2027 through BIMja. Levels, grids, walls, floors, roofs, rooms, families, ducts and pipes, types and parameters, numbering, views, filters, schedules, sheets, tags, dimensions, warnings, clash checks and exports to PDF, DWG, IFC and NWC; and family files (.rfa), title blocks first, with their lines, notes, labels, pictures, types and parameters. Use with the bimjaagent skill to write a task or work directly.
---
# Revit

Exact names and arguments are in `references/actions.md`. Working examples are in `examples/`.

- **Names come from the project.** Levels, types, families, parameters and views are used by the names in the context. A name that is not there is refused, never made up. Need a new type? `type.duplicate`, then use it.
- **Order for a building.** Levels, grids, walls, floors, roofs, then doors and windows with `"host": "$wall.id"`, rooms last. `wall.create` with several points gives `ids`, one for each wall, in order.
- **Finding elements.** `{"category": "Doors", "level": "Level 1", "where": [["Fire Rating", "empty"]]}`. Parameters are looked up on the element first and then on its type.
- **Parameters.** `parameter.set` with `"of": "type"` changes the type, so every element of it: say so. Grey (worked out) parameters cannot be filled in.
- **Documents.** `view.create`, `view.filter`, `schedule.create`, `tag.create`, `dimension.create`, then `sheet.create` with the views on it. A view can be on one sheet only.
- **Checks.** `warnings.list`, `interference.check` inside this model, `rooms.list` for rooms that are not enclosed. For links and federated models use Navisworks.
- **One transaction group.** If a step fails, everything the task did is taken back. Exports, saving and synchronising cannot be.
- **Workshared projects.** Elements someone else has checked out are left out with a warning. Synchronising (`file.sync`) is the person's call: put it in only when they ask.
- **A family file, a title block above all:** its own way of working, below.
- **A project standard, or building Revit files from the BIMja app:** not by a task. See below.
- **Anything else** goes through `api.find` (names and arguments) and `api.call`, for example stairs, railings or curtain grids. Try it on a detached copy first.

## Family files (.rfa), title blocks first

**A family is changed in its own window.** The person opens the .rfa, or selects the title block on a sheet and presses **Edit Family**. Task Context and Task Run work there as in a project. The context says which one it is: a family has `contents.family`, and its `actions` leave out what needs a project (levels, rooms, sheets). If the context comes from a sheet, the title block is under `contents.titleblock`: it was read from a copy, so the task still has to run in the family. Say that when you hand the task over.

**Where things are.** In a title block, points are millimetres on the sheet, x to the right and y up. `family.from_to` is [left, bottom, right, top] of all lines, so take corners and margins from there, never from a paper size you assume. Every line, note, label and picture has an id and a place.

**Say which things you mean** with `items`: ids from a context of this same open family, or better by what they are: `{"kind": "text", "text": "Drawn by"}`, `{"kind": "line", "style": "Wide Lines"}`, `{"kind": ["text", "label"], "within": [[660, 0], [841, 60]]}`. `within` takes only what lies wholly inside the frame, so a line that crosses it stays. With a context from a sheet, do not use ids.

| To do | Action |
|---|---|
| Lines and frames, another line style | `detail.line` (`"closed": true` for a frame), `detail.style`, `style.line` |
| Notes: write, change words, type, width, place | `text.create`, `text.set`, `style.text` |
| Logo or stamp picture | `image.place`; with `"instead_of": {"kind": "image"}` it takes the place and width of the old one |
| White or filled areas | `detail.region` |
| Move, copy, turn, delete | `items.move`, `items.copy`, `items.rotate`, `items.delete` |
| Types, parameters, formulas | `rfa.type`, `rfa.parameter`, `rfa.parameter_delete`, `rfa.type_delete` |
| Something that shows only sometimes | a yes/no `rfa.parameter`, then `rfa.link` with `"parameter": "Visible"` |
| Save, or back into the project | `file.save` with a new path, `rfa.to_project` |

**Labels: say plainly what a task cannot do.** A label shows a parameter of the sheet or the project. No version of Revit lets an add-in make a label or change what it shows, and only Revit 2027 lets one read it (`shows` in the context). Before 2027 you see `sample`, the words the family editor writes in its place; that is usually the parameter's name, but ask if it matters. A task can move, copy, align, delete and restyle labels. For the rest, give the person these steps:

1. Select the label, press **Edit Label**, take out the old parameter, add the new one, OK.
2. A label that is missing: copy one with `items.copy` in the task, then step 1 on the copy.
3. A parameter that is not in that list: it has to be a **shared** parameter: in Edit Label, press the button that adds a parameter and take it from the shared parameter file. The project needs the same shared parameter too, on Sheets, or on Project Information when it is the same for the whole project (Manage tab, Project Parameters). `rfa.parameter` makes a parameter of the family itself; it does not put it in the list of Edit Label.

Words that are the same on every sheet are notes, and a task changes those fully.

**Files.** `file.save` refuses a name that is taken, and writes over the open .rfa only with `"over_itself": true`: use that only when the person asked for it. `rfa.to_project` changes a title block that is in the project already only with `"replace": true`, and then on every sheet that has it: say so. Put saving in a task only when asked; without it they look at the result and save it themselves, or press Undo once.

**Order of a title block job:** context, then a task with Check only, Run, look, then the label steps by hand, then save or Load into Project. `examples/title-block-change.bimjatask.json` shows the actions; its picture path is a placeholder. `examples/title-block-first-try.bimjatask.json` runs on any title block as it is: offer it when they have not used this before.

**Other families** (doors, furniture, tags): the same, and `contents.planes` lists reference planes, dimensions with their parameter, solids and connectors. New solids go through `api.call` with `@doc.FamilyCreate`.

## Project Standards and Revit handover

Two panels on the same **BIMja** tab, run by pyRevit in Revit 2022 or later. **Project Standards** compares the open file with the project's standard (parameters, units, templates, title blocks, coordinates, names, sheets), fixes what it may, and records it. **Revit handover** builds Revit files, views and sheets from the handover file of the BIMja app.

You cannot run them to the end: each opens windows that only the person can answer. You can:

1. **Open one for the person.** Working directly or in a task, one `app.command` with this id. It is shown to them first, and it starts when the task has ended. "Revit has no command" means that pyRevit or its BIMja buttons are missing; say so.

| Button | `id` for `app.command` |
|---|---|
| Check only (changes nothing) | `CustomCtrl_%CustomCtrl_%BIMja%Project Standards%Check` |
| Run project standardisation | `CustomCtrl_%CustomCtrl_%BIMja%Project Standards%Run` |
| Preview (changes nothing) | `CustomCtrl_%CustomCtrl_%BIMja%Revit handover%Preview` |
| Run handover | `CustomCtrl_%CustomCtrl_%BIMja%Revit handover%Run` |
| Check file (changes nothing) | `CustomCtrl_%CustomCtrl_%BIMja%Revit handover%Check` |

   Load a standard, Save this file as the standard, Records and All files (Clarity): the person presses these.
2. **Read what they wrote.** Ask for the file: a record (JSON or CSV) from `Documents\BIMja standards records`, or `<id>-receipt.json` from the handover folder. Explain the open points, and fix with a task those that an action can fix, such as empty parameter values.
3. **Help with the standard.** It is an XML file. If they upload it, explain it or write the change they ask for.

Suggest Check only or Preview first, on a detached copy. Neither panel has been proven in a real Revit yet.
