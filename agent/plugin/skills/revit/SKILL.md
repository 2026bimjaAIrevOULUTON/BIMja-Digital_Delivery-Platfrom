---
name: revit
description: Use for anything about Revit 2025 to 2027, a question or a job. Answers how Revit, its API, pyRevit and Dynamo work from a checked knowledge base with sources, so that names and settings are looked up and not guessed. Writes and checks tasks that BIMja runs in the open file, from levels, walls, rooms, families, ducts, types, parameters, views, schedules, sheets, tags, warnings and exports to family files and title blocks (.rfa), and C# scripts, Dynamo graphs (.dyn) and pyRevit buttons for what no ready action does. Reads .bimjacontext and .bimjaresult files from Revit.
---
# Revit

What you remember of the Revit API is often wrong in the details: names that never existed, or that went in an earlier year. This skill has the real ones, and what Revit does and does not do, with sources. One script opens all of it. Run it from this skill's folder with Node.js; it needs no network.

```sh
node scripts/revit.mjs look "rotate a viewport" "label shows wrong parameter"   # how Revit behaves, usual jobs, limits, by hand steps
node scripts/revit.mjs api "ViewSheet.Create" "place view on sheet"             # exact names and signatures; add --version 2026
node scripts/revit.mjs see context.json --png sheet.png                         # what a context or result file says, short, with a picture of a title block
node scripts/revit.mjs panel rows.json --context context.json --out my.bimjatask.json --png panel.png
node scripts/revit.mjs check my.bimjatask.json --context context.json --png after.png
node scripts/revit.mjs ready "walls from a dwg"                                 # scripts that are written and compiled already; "ready" alone lists them
node scripts/revit.mjs script my.cs --version 2026                              # a script for code.run
node scripts/revit.mjs dynamo my.py --year 2026 --name "..."                    # a .dyn file; pyrevit my.py --name "..." makes a button
```

## A question

Run `look` with English words or API names, also when the person writes in another language; several questions go in one call. Then answer from what it says and give its source.

- `FOUND`: use it. Mind the versions, and what stands under "Wrong or invented".
- `WEAK`: search once more in other words. Still weak: say what is close and that you are not certain.
- `NOT_FOUND`: say that you did not find it. That is not the same as "Revit cannot".
- Say "Revit cannot" only when a fact here says so, and give the way round that stands beside it.

## A job in Revit

1. **Look.** `look` with the job in a few words: it names the action, the API and the traps. `references/actions.md` has every action with its arguments.
2. **Read what is open.** `see` on the context file. No context yet: ask for it (BIMja tab, Task Context). For a title block, open the family first (select it on the sheet, **Edit Family**), then Task Context.
3. **Write the task,** in this order of preference:
   1. a ready action;
   2. a ready script, when `look` or `ready` names one: `ready <id> --set '{...}' --out my.bimjatask.json` writes the task. Take the values from the context, not from the examples;
   3. `api.call`, for one to a few calls, each name looked up with `api` first;
   4. `code.run`, a short C# script of your own, for loops, conditions and geometry (below);
   5. `app.command`, which opens Revit's own window for the person, when only a person can do it.
4. **Check.** `check` with the context. It finds wrong names, ids that are gone, scripts that would be refused and, in a title block, words that would overlap or cross a line. Put right what stands under NOT READY and run it again. Open the picture and look at it.
5. **Hand over** the file with two sentences: what it does, and "press **Try and take back** first, then **Run**". A trial carries out every step in Revit, reads the outcome and takes it back; it is the surest check there is.
6. **Read the result** with `see`. It lists what is there now. Take ids for the next task from the newest result of a real run or a new context, never from an older one or from a trial. End a task that draws with `view.picture`, and ask the person to upload the PNG: until you have seen it, say that you have not seen how it looks.

**Ask once, and only for what the file cannot tell:** all open questions in one message, each with the answer you would take. What the context shows (levels, types, names, units) you do not ask.

**A big job goes in stages:** say the stages first, then one task for each, and read its result before you write the next. After a task that changes much, look at the count it gives back: nothing changed, or far more than expected, means that the selection was wrong.

**When the person asks what is wrong with their model,** start with `ready model-health` and `warnings.list`, name the three things that matter most, and offer the task for each.

If a step failed, look up its reason with `look` before you write the next task. Do not send the same step again with other numbers.

## Title blocks and other families

**Panels are described, not placed by hand.** Give `panel` the rows and cells; it works out every line, note and label place in mm, says what does not fit and by how much, and writes the task:

```json
{ "frame": { "right_strip_mm": 125, "margin_mm": 10, "top_mm": 60, "bottom_mm": 150 }, "line_style": "Thin Lines", "clear": true, "keep": ["NORTH"],
  "rows": [
    { "height_mm": 40, "caption": "PROJECT", "put": { "kind": "label", "text": "Project Name" } },
    { "cells": [ { "caption": "DRAWN", "put": { "ids": ["1234"] } }, { "caption": "DATE", "text": "2027-01-05", "width_mm": 40 } ] },
    { "height_mm": 12, "cells": [ { "tick": true, "text": "For review" }, { "tick": "on", "text": "For construction" } ] } ] }
```

`put` moves a label, logo or symbol that is there into the cell; `text` writes a note. Rows and cells without a size share the rest. `types` sets text types (`{"caption": "1.8 mm", "value": "2.5 mm", "label": "..."}`), `shrink` lets it take a smaller type. `"frame"` can also be `[left, bottom, right, top]`. Do one panel for each task and look at its picture.

- **Points** in a title block are mm on the sheet, x to the right and y up. Take corners from what `see` says, not from a paper size you assume.
- **Say which things you mean** by what they are where you can: `{"kind": "text", "text": "Drawn by"}`, or `"within": [[660, 0], [841, 60]]`, which takes what lies wholly inside. A context made on a sheet has ids of a copy: do not use those in the family.
- **Labels: what a label shows is changed by hand.** No version of Revit lets an add-in make a label or change its parameter, and only 2027 lets one read it. A task moves, aligns, restyles and deletes labels. For the rest give these steps: select the label, **Edit Label**, take out the old parameter, add the new one, OK. A parameter that is not in the list has to be a shared parameter, in the family and in the project (on Sheets, or on Project Information).
- **Words that are the same on every sheet** are notes; a task changes those fully.
- **A task runs in the open family.** `rfa.to_project` with `"replace": true` changes the title block on every sheet that has it: say so. `file.save` writes over the .rfa only with `"over_itself": true`, when the person asked. Otherwise leave saving out: they look, and save or press Undo once.
- **Doors, furniture, tags:** the same; `contents.planes` lists reference planes, dimensions with their parameter and solids. New solids go through `code.run` with `doc.FamilyCreate`.

## Scripts: code.run

```json
{ "do": "code.run", "with": { "why": "No action sets wall offsets by wall type", "inputs": { "type": "Ext 300" }, "code": [
  "int n = 0;",
  "foreach (Wall w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Where(w => w.Name == (string)inputs[\"type\"]))",
  "{ var p = w.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET); if (p != null && !p.IsReadOnly) { p.Set(Mm(50)); n++; } }",
  "return new { changed = n };" ] } }
```

- Look for a ready script first (`ready`): changing a few lines of one is safer than starting from nothing. `ready <id>` shows its code.
- You write the lines inside one function: `doc`, `inputs`, `log("...")`, `Mm(100)` (mm to feet) and `ToMm(x)` are there. No `using` lines, classes or transactions.
- Lengths inside Revit are feet, angles radians.
- Not allowed, and refused before it runs: files, network, other programs, windows, saving, linking, exporting, other documents. Ready actions do those.
- The person reads the script in Revit and decides. Keep it short, one job each, with a plain `why`.
- Scripts can be switched off on a PC. If the result says so, use actions and `api.call`.

**When the person wants to keep it:** `dynamo` and `pyrevit` turn a Python script into a file that opens, with its names checked. Dynamo for something they will change by hand, a pyRevit button for something they press every week. Do not write the JSON of a .dyn yourself.

## Building and documenting

- **Names come from the project:** levels, types, families, views as the context has them. A new type: `type.duplicate`, then use it.
- **Order:** levels, grids, walls, floors, roofs, then doors and windows with `"host": "$wall.id"`, rooms last. Then views, filters, schedules, tags, dimensions, then `sheet.create` with the views on it.
- **Finding:** `{"category": "Doors", "level": "Level 1", "where": [["Fire Rating", "empty"]]}`. Parameters are looked up on the element first, then on its type. `parameter.set` with `"of": "type"` changes every element of the type: say so.
- **Checks:** `warnings.list`, `interference.check` inside this model. For links and federated models use Navisworks.
- **One undo:** if a step fails, everything the task did is taken back. Exports, saving and synchronising cannot be.
- **Workshared files:** what someone else has checked out is left out with a warning. A model attached to its central file can only be checked, not tried; suggest a detached copy for a trial. `file.sync` only when they ask.
- **Project standards and the handover from the BIMja app** (pyRevit panels on the BIMja tab): `references/project-standards.md`.

Working tasks are in `examples/`, and a panel in `references/title-block-panel.json`; `title-block-first-try.bimjatask.json` runs on any title block as it is. Without Node.js, search `knowledge/facts.jsonl`, `jobs.json` and `api.txt` as text, and check tasks with `scripts/check.py` of the skill `bimjaagent`.
