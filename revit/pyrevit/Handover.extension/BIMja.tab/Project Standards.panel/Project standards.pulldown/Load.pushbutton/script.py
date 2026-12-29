# -*- coding: utf-8 -*-
import os

from pyrevit import script

from standards import ui


def main():
    std = ui.the_standard(ask=True)
    if std is None:
        return
    out = script.get_output()
    out.print_md("# %s" % ui.text(std.label()))
    out.print_md("Run and Check now use this standard: %s" % ui.text(std.path))
    out.print_table([[s.tag, len(s) or ", ".join("%s: %s" % (k, ui.text(v)) for k, v in s.items())] for s in std.root], columns=["Part of the standard", "Holds"])
    c = std.content_path()
    if c and not os.path.exists(c):
        out.print_md("**The content file %s is missing.** Copy it beside the standards file; templates and title blocks come from it." % ui.text(os.path.basename(c)))


ui.guarded(main)
