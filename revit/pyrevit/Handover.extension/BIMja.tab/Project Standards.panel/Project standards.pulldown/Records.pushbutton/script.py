# -*- coding: utf-8 -*-
from pyrevit import forms, revit, script

from standards import record as records, run, ui


def table(out, found):
    rows = []
    for r in found:
        n = records.summary(r)
        rows.append([ui.text(r["file"]), r["at"][:16].replace("T", " ") + " UTC", ui.text(r["by"]), ui.text("%s %s" % (r["standard"], r["revision"])), r["mode"], n["fixed"], n["failed"], n["open"]])
    out.print_table(rows, columns=["File", "When", "By", "Standard", "What", "Fixed", "Not fixed", "Open"])


def main():
    out, doc = script.get_output(), revit.doc
    here = "Runs in the open file"
    pick = forms.alert("Which records?", title="Project standards", options=([here] if doc is not None else []) + ["Every file in a records folder"])
    if pick == here:
        found = run.history(doc)
        if not found:
            forms.alert("No standardisation is recorded in this file.", title="Project standards")
            return
        table(out, found)
        ui.show(doc, found[0])
    elif pick:
        folder = forms.pick_folder(title="Folder with the records")
        if folder:
            table(out, records.read_folder(folder))


ui.guarded(main)
