# -*- coding: utf-8 -*-
import os

from pyrevit import HOST_APP, forms, revit, script

from handover.build import every, type_name
from standards import capture, checks, record as records, run, standard, ui
from Autodesk.Revit import DB


def main():
    doc = revit.doc
    run.allowed(doc)
    old, path = None, None
    if forms.alert("Update a standard you have already?\n\nIts name rules and required values are kept. No makes a new one.", title="Project standards", yes=True, no=True):
        old = ui.the_standard(ask=True)
        if old is None:
            return
        path = old.path
    else:
        path = forms.save_file(file_ext="xml", title="Save the project standard")
    if not path:
        return
    name = forms.ask_for_string(prompt="Name of the standard", default=old.name if old else "Project standard", title="Project standards")
    revision = forms.ask_for_string(prompt="Revision", default=old.revision if old else "P01", title="Project standards") if name else None
    if not revision:
        return
    sheets = dict(("%s  %s" % (s.SheetNumber, s.Name), s) for s in checks.sheets(doc))
    chosen = forms.SelectFromList.show(sorted(sheets), title="Sheets every file must have, such as the cover page (none is fine)", multiselect=True, button_name="Continue") if sheets else []
    links, link = sorted(set(type_name(t) for t in every(doc, DB.RevitLinkType))), None
    if links and forms.alert("Do the shared coordinates come from a linked coordinates model (PCM)?\n\nNo keeps the numbers of this file, which only suits files with the same internal origin.", title="Project standards", yes=True, no=True):
        link = forms.SelectFromList.show(links, title="Which link is the coordinates model?", button_name="Continue")
        if not link:
            return
    left = capture.capture(HOST_APP.app, doc, path, name, revision, [sheets[s] for s in chosen or []], link, old)
    records.keep(standard=path)
    out = script.get_output()
    out.print_md("# %s %s is saved" % (ui.text(name), ui.text(revision)))
    out.print_md("Standards file: %s" % ui.text(path))
    out.print_md("Content file: %s" % ui.text(standard.load(path).content_path()))
    out.print_md("Move the two files together. They hold your project's details, so keep them where the project's files may be kept.")
    for x in left:
        out.print_md("- %s" % ui.text(x))


ui.guarded(main)
