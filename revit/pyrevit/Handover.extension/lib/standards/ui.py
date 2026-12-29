# -*- coding: utf-8 -*-
"""What the buttons share. Only this module and the button scripts use pyRevit's windows; a Clarity run never loads it."""
import os

from pyrevit import forms, script

from standards import record as records, standard
from standards.checks import ASK, AUTO, HAND


def the_standard(ask=False):
    path = records.settings().get("standard")
    if ask or not path or not os.path.exists(path):
        path = forms.pick_file(file_ext="xml", title="Choose the project standards file")
        if not path:
            return None
        std = standard.load(path)
        records.keep(standard=path)
        return std
    return standard.load(path)


def folder(std):
    s = std.section("Record")
    return (s.get("folder") if s is not None else None) or records.settings().get("records") or records.default_folder()


def text(x):
    return (u"%s" % ("" if x is None else x)).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("|", "&#124;")


def link(out, doc, uid):
    el = doc.GetElement(uid) if uid and doc is not None else None
    return out.linkify(el.Id) if el is not None else ""


def show(doc, r, limit=300):
    """The result in pyRevit's output window: what was fixed, what is left and why. Click an element to go to it."""
    out, n = script.get_output(), records.summary(r)
    out.print_md("# %s" % text(r["file"]))
    out.print_md("Standard: **%s %s**. Fixed: **%d**. Not fixed: **%d**. Open: **%d**." % (text(r["standard"]), text(r["revision"]), n["fixed"], n["failed"], n["open"]))
    if r["changes"]:
        out.print_md("## Changed in this run")
        out.print_table([[text(c["area"]), text(c["item"]), text(c["found"]), text(c["expected"]), text(c["result"])] for c in r["changes"][:limit]], columns=["Area", "Item", "Before", "Standard", "Result"])
    for how, title in ((AUTO, "Can be fixed by Run project standardisation"), (ASK, "Needs your decision"), (HAND, "To do by hand")):
        rows = [c for c in r["open"] if c["how"] == how]
        if rows:
            out.print_md("## %s: %d" % (title, len(rows)))
            out.print_table([[text(c["area"]), text(c["item"]), text(c["found"]), text(c["expected"]), text(c["why"]), link(out, doc, c["element"])] for c in rows[:limit]],
                            columns=["Area", "Item", "Found", "Standard", "Why", "Element"])
            if len(rows) > limit:
                out.print_md("The first %d are shown; the record has all of them." % limit)
    for x in r["notes"]:
        out.print_md("- %s" % text(x))
    return out


def guarded(main):
    try:
        main()
    except standard.HandoverError as e:
        forms.alert("%s" % e, title="Project standards")
