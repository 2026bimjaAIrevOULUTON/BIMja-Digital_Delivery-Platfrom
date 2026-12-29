# -*- coding: utf-8 -*-
from pyrevit import HOST_APP, forms, revit

from standards import record as records, run, ui
from standards.checks import ASK, AUTO


class Choice(forms.TemplateListItem):
    @property
    def name(self):
        i = self.item
        return "%s  |  %s  |  %s  ->  %s  |  %s" % (i.area, i.item, i.found, i.expected, i.why)


def main():
    doc, std = revit.doc, ui.the_standard()
    if std is None:
        return
    issues, r = run.check(HOST_APP.app, doc, std)
    auto, ask = [i for i in issues if i.how == AUTO], [i for i in issues if i.how == ASK]
    hand, chosen = len(issues) - len(auto) - len(ask), []
    fix, decide, report = "Fix %d now" % len(auto), "Choose from the %d that need a decision, then fix" % len(ask), "Only show the report"
    pick = forms.alert("%s\n\n%d to fix now, %d that need your decision, %d to do by hand." % (std.label(), len(auto), len(ask), hand), title="Project standardisation",
                       options=[fix] + ([decide] if ask else []) + [report])
    if not pick:
        return
    if pick == decide:
        chosen = forms.SelectFromList.show([Choice(i) for i in ask], title="Tick what to fix", multiselect=True, button_name="Fix", width=1000)
        if chosen is None:
            return
    if pick != report:
        r = run.standardise(HOST_APP.app, doc, std, [i.id for i in chosen])
    out = ui.show(doc, r)
    if r["mode"] == "run":
        out.print_md("**Undo** in Revit takes the whole run back until you synchronise or close. Nothing was saved: %s when you are happy with it." % ("synchronise" if doc.IsWorkshared else "save"))
    out.print_md("Record: %s" % ui.text(records.write(r, ui.folder(std))))


ui.guarded(main)
