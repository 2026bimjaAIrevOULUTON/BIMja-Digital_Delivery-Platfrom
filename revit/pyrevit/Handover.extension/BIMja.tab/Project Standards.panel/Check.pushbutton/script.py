# -*- coding: utf-8 -*-
from pyrevit import HOST_APP, revit

from standards import record as records, run, ui


def main():
    std = ui.the_standard()
    if std is not None:
        issues, r = run.check(HOST_APP.app, revit.doc, std)
        ui.show(revit.doc, r).print_md("Record: %s" % ui.text(records.write(r, ui.folder(std))))


ui.guarded(main)
