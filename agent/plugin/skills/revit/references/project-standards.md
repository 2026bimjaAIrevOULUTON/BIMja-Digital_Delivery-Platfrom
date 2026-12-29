# Project Standards and Revit handover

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
