# Project standards in Revit

One file holds the project standard. **Run project standardisation** compares the open Revit file with it, fixes what it may, lists the rest with the reason, and keeps a record. The same run works on many files through IMAGINiT Clarity.

**Status:** tested in Python 3 and IronPython 2.7 against a simulated Revit, with every Revit API name checked against the Revit 2025, 2026 and 2027 API. **Not yet run in a real Revit, a real pyRevit or a real Clarity.** Try it on a detached copy first.

## Install
Needs Revit 2022 or later and [pyRevit](https://github.com/pyrevitlabs/pyRevit/releases) with its default IronPython engine. No admin rights.

1. Download `BIMja-windows.zip` from the [latest release](https://github.com/2026bimjaAIrevOULUTON/BIMja-Digital_Delivery-Platfrom/releases/latest) and extract it.
2. Close Revit and run `INSTALL-BIMJA.cmd`. It installs these buttons and the BIMja add-in, all on one BIMja tab. For these buttons alone, use `INSTALL-BIMJA-IN-REVIT.cmd` in the main folder of this repository.
3. Restart Revit. The **BIMja** tab has a panel **Project Standards**. The panel **Revit handover** ([guide](README.md)) comes with it.

If `Handover.extension` was added earlier through *Custom Extension Folders*, remove that entry, or the buttons appear twice and the old tabs stay.

## Use
| Button | What it does |
|---|---|
| **Project Standards → Save this file as the standard** | Writes the standard from an open file that is right already |
| **Project Standards → Load a standard** | Chooses the standard that Run and Check use on this PC |
| **Run project standardisation** | Checks, asks what to fix, fixes, checks again, records |
| **Check only** | The same check. Changes nothing |
| **Project Standards → Records** | Every run in the open file, or the newest record of each file in a folder |
| **All files (Clarity)** | Starts the task that your Clarity administrator set up |

1. Open a file that is right and press **Save this file as the standard**. Tick the sheets every file must have, such as the cover page, and choose the linked coordinates model (PCM).
2. Add the name rules to the file with a text editor. [Sample project standard.xml](sample-standard/Sample%20project%20standard.xml) shows every part.
3. Open another file, press **Load a standard** once, then **Run project standardisation**.

## The standard
Two files that move together:

- `<name>.xml`: parameters, units, worksets, coordinates, name rules, title blocks, sheets, values, phases.
- `<name> content.rvt`: a small Revit file with the view templates, filters, title blocks, text, dimension and filled region types, and what is drawn on the chosen sheets. XML cannot hold these.

Revit can open a content file only in the version it was saved in or a newer one. Save the standard in the oldest Revit version that the project uses.

The saved standard includes the project information (number, client, address). For another project, change the `Values` section first. Keep both files where the project's own files may be kept, and out of public repositories.

## What a run does
**Fixes** happen in the run. **Asks** happen only when a person ticks them. **Reports** are listed with the reason and left alone. Set `fix="auto"`, `"ask"` or `"no"` on a section or on one item to change the first two.

| Subject | Fixes | Asks | Only reports, and why |
|---|---|---|---|
| Shared parameters | Adds missing ones with the right GUID; adds missing categories; sets *varies between groups* | | Same name with another GUID: Revit cannot change a GUID. Other data type: Revit cannot change it. Type instead of instance: the values would be lost |
| Units | Unit and rounding | | |
| View templates | Copies missing ones; sets scale, detail level, discipline and hidden categories | Changing a template that a view has already | Filters inside a template that is there already: their colours sit in the template |
| Views without a template | Gives them the one of the rule | | |
| Text, dimension and filled region types; any wall, floor, ceiling and roof types, materials and patterns you list | Copies missing ones | | A type of the same name with other content is not noticed |
| Shared coordinates (PCM) | Pins the linked model | Acquires the coordinates, checks three points, and undoes it when they are more than the tolerance away | Linked model missing, unloaded or linked twice: Revit cannot take coordinates from it |
| Title blocks | Loads the right one; swaps the ones named in `replaces` | | Others: the standard does not say what replaces them |
| Family, type, view, template, workset, material and filter names | Renames by your rules | | No rule fits, the name is taken, or Revit does not allow a character |
| Sheet numbers, level and grid names | | Renames by your rules: registers, schedules and other models refer to them | As above |
| File name and link names | | | Revit cannot rename an open file |
| Sheets every file needs | Makes them, with title block and what is drawn on them; sets the starting view | | Views and schedules placed on them are not copied. A placeholder sheet is left |
| Project information | Fills in and corrects fixed values | | A required value that is blank: only the team knows it |
| Sheet values | Fills in blank ones | Changes one that is filled in | A value that does not follow its pattern |
| Worksets | Makes missing ones; renames by your rules | | File not workshared: turning it on cannot be undone |
| Phases, project browser | | | The Revit API cannot make a phase or choose the browser organisation |

Nothing is deleted. Old title blocks, types and templates stay in the file.

Not covered: object styles, line weights, legends, and differences inside a title block or type that has the right name.

## Undo and record
- **One Undo in Revit** takes the whole run back, record included. It works until you synchronise or close the file.
- A run **never saves or synchronises**. Close without saving, and the model is as it was.
- After synchronising there is no Undo. Restore an earlier version of the central model.
- One fix that fails is undone alone and listed. The others stay.
- The record is kept **in the Revit file**, so it moves with it, and in a records folder as JSON and as CSV for Excel. It holds: file, who, when (UTC), Revit version, standard, revision and its fingerprint, every change with before and after, every open point with the reason.
- The folder is `Documents\BIMja standards records`, or the one in `<Record folder="..." />` of the standard.

## Workshared and cloud models
- Work in your local copy as usual. Something that another person holds is listed with their name and left alone. Run again after they synchronise.
- An element that changed in the central model since you opened the file is left alone. Reload the latest first.
- A detached copy can be fixed for a trial.
- Cloud models work the same way in Revit: the run changes your open session, and you synchronise.

## All files through Clarity
Clarity opens each model, runs the check or the fix, and synchronises. These steps follow IMAGINiT's Clarity 2025 help. **They have not been tried on a real Clarity server.**

**Your Clarity administrator needs:** Clarity 2022.1 or later with the *PyRevit Script* task; pyRevit on every task server that runs it; rights to put files on the task servers; a list of the models in a *Common Task Target*; for the button in Revit, access to Clarity's REST service.

1. On each task server, copy `Handover.extension` to `C:\ProgramData\BIMja\`.
2. Put the standard's two files where every task server can read them, and choose a records folder that it can write to.
3. Copy `BIMja Project Standards.py` and `BIMja Project Standards.xml` from [clarity](clarity) to the task server's **Script Folder**. Clarity then lists a task type **PYREVIT:BIMja Project Standards**.
4. Make a task of that type for **one test model**. Set `BIMjaStandard` to the full path of the standard, `BIMjaMode` to **Check only**, `BIMjaRecords` to the records folder, and *Live Model Update* to **No**.
5. Run it and read the record.
6. On a copy of a model, set `BIMjaMode` to **Fix** and *Live Model Update* to **Yes**. Clarity synchronises when the script ends without an error. With **No**, Clarity throws the changes away.
7. When both are right, set the target to all models and give the task a schedule outside working hours.

What needs a decision is never fixed by Clarity; it stays in the record as *asks*. After you have agreed one with the team, for example the coordinates, set that item to `fix="auto"` in the standard.

**From Revit:** the button **All files (Clarity)** sends the one call that starts a task.

1. The administrator opens the API page of the Clarity server, `http://<server>/CentralServerWebservices/api/docs/index`, and finds the call that starts a task (*Task*, POST).
2. They give you its full address with the number of the BIMja task, and a token from *Authorization*.
3. Press the button and enter both. The address is kept on your PC. The token is not; you can set it as `BIMJA_CLARITY_TOKEN`.

A token made with a client ID and secret runs as administrator. A token made with a name and password runs as that person. Use https where the server has it.

## What only a real run can show
- In Revit: the buttons on the ribbon, copying templates, title blocks and the drawn content of a cover sheet between files, *Acquire Coordinates* on your PCM, warnings that Revit shows by itself, and the time it takes on a large model.
- In Clarity: how the script receives the open model and its settings, the name of the task type, synchronising at the end, cloud models, and the REST address and token of your server.

Works with Revit and Clarity; not made or endorsed by Autodesk, IMAGINiT or pyRevit.
