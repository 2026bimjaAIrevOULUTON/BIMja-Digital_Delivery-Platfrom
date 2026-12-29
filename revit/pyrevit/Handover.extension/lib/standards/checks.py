# -*- coding: utf-8 -*-
"""Compares a Revit file with the standards file. Every check reads only; an Issue carries the fix, and run.py carries it out.
Elements are kept by their UniqueId, never by a number, because ElementId numbers changed type in Revit 2024."""
import fnmatch
import math
import os
import re
import tempfile

import System
from Autodesk.Revit import DB
from System.Collections.Generic import List

from handover.build import active, every, ft, type_name
from standards.standard import StandardError, listed, number, plan_name, yes

AUTO, ASK, HAND = "auto", "ask", "by hand"
HOW = {"auto": AUTO, "ask": ASK, "no": HAND}


class Issue(object):
    def __init__(self, area, key, item, found, expected, how, why="", fix=None, uid=None):
        self.area, self.id, self.item = area, "%s|%s" % (area, key), u"%s" % item
        self.found, self.expected, self.why = u"%s" % found, u"%s" % expected, u"%s" % why
        self.how, self.fix, self.uid, self.result = (how if fix else HAND), fix, uid, "open"
        if how == HAND and fix and not why:
            self.why = "the standard says to report this and not to change it"

    def data(self):
        return {"area": self.area, "item": self.item, "found": self.found, "expected": self.expected, "how": self.how,
                "why": self.why, "result": self.result, "element": self.uid}


class Context(object):
    """The open file, the standard and what a run opens on the way. close() puts everything back."""

    def __init__(self, app, doc, std):
        self.app, self.doc, self.std, self.notes = app, doc, std, []
        self.copies = False  # whether a fix takes something from the content file
        self._content, self._mine, self._externals, self._sp, self._old_sp = None, False, None, None, None

    def note(self, text):
        if text not in self.notes:
            self.notes.append(text)

    def policy(self, section, node, default):
        return HOW[self.std.policy(section, node, default)]

    def content(self):
        if self._content is None:
            path = self.std.content_path()
            if not path:
                raise StandardError("the standard has no content file to copy it from")
            for d in self.app.Documents:
                if d.PathName and os.path.normcase(d.PathName) == os.path.normcase(path):
                    self._content = d
                    return d
            if not os.path.exists(path):
                raise StandardError("the content file %s is not beside the standards file" % os.path.basename(path))
            self._content, self._mine = self.app.OpenDocumentFile(path), True
        return self._content

    def external(self, guid):
        """The definition of a shared parameter, made in a temporary shared parameter file with the GUID of the standard."""
        if self._externals is None:
            self._old_sp = self.app.SharedParametersFilename
            self._sp = os.path.join(tempfile.gettempdir(), "bimja-%s.txt" % System.Guid.NewGuid())
            open(self._sp, "w").close()
            self.app.SharedParametersFilename = self._sp
            group = self.app.OpenSharedParameterFile().Groups.Create("Project standard")
            self._externals = {}
            for p in self.std.items("SharedParameters"):
                o = DB.ExternalDefinitionCreationOptions(p.get("name"), resolve(p.get("spec"), DB.SpecUtils.GetAllSpecs()))
                o.GUID = System.Guid(p.get("guid"))
                o.Description = p.get("description") or ""
                o.Visible, o.UserModifiable = (p.get("visible") or "yes") == "yes", (p.get("modifiable") or "yes") == "yes"
                self._externals[p.get("guid").lower()] = group.Definitions.Create(o)
        return self._externals[guid.lower()]

    def close(self):
        if self._sp:
            try:
                self.app.SharedParametersFilename = self._old_sp or ""
            finally:
                if os.path.exists(self._sp):
                    os.remove(self._sp)
            self._sp = self._externals = None
        if self._mine:
            self._content.Close(False)
        self._content, self._mine = None, False


# ---------- small helpers ----------
def enum_name(e):
    return ("%s" % e).split(".")[-1]


def forge(text):
    """A Forge id without its version number: Revit versions write the same unit or group with other numbers."""
    return (text or "").rsplit("-", 1)[0]


def resolve(text, offered):
    """The id as this Revit version writes it, version number included; the text as it is when Revit does not offer it."""
    return next((x for x in offered if forge(x.TypeId) == forge(text)), None) or DB.ForgeTypeId(text)


def category(doc, name):
    bic = getattr(DB.BuiltInCategory, name, None)
    return DB.Category.GetCategory(doc, bic) if bic is not None else None


def category_name(cat):
    """OST_Walls for the walls category; None for a category that is not built in."""
    try:
        name = enum_name(cat.BuiltInCategory)
    except AttributeError:  # Revit 2022
        name = enum_name(System.Enum.ToObject(DB.BuiltInCategory, cat.Id.IntegerValue))
    return name if name.startswith("OST_") else None


def same_name(a, b):
    return (a or "").strip().lower() == (b or "").strip().lower()


def views(doc):
    return [v for v in every(doc, DB.View) if not v.IsTemplate]


def templates(doc):
    return dict((v.Name, v) for v in every(doc, DB.View) if v.IsTemplate)


def sheets(doc):
    return [s for s in every(doc, DB.ViewSheet) if not s.IsTemplate]


def title_blocks(doc):
    return list(DB.FilteredElementCollector(doc).OfClass(DB.FamilySymbol).OfCategory(DB.BuiltInCategory.OST_TitleBlocks))


def of_kind(doc, kind):
    """name -> element, for one kind of content."""
    if kind == "ViewTemplate":
        return templates(doc)
    if kind == "TitleBlock":
        return dict(("%s : %s" % (t.FamilyName, type_name(t)), t) for t in title_blocks(doc))
    return dict((type_name(e), e) for e in every(doc, getattr(DB, kind)))


def ids(elements):
    out = List[DB.ElementId]()
    for e in elements:
        out.Add(e.Id)
    return out


class KeepMine(DB.IDuplicateTypeNamesHandler):
    """When a copied item brings a type the file has already, the file keeps its own instead of showing a window."""

    def OnDuplicateTypeNamesFound(self, args):
        return DB.DuplicateTypeAction.UseDestinationTypes


def copy_options():
    o = DB.CopyPasteOptions()
    o.SetDuplicateTypeNamesHandler(KeepMine())
    return o


def copy_item(ctx, kind, name):
    target = ctx.doc
    if name in of_kind(target, kind):  # a rename earlier in the run gave it
        return
    source = ctx.content()
    el = of_kind(source, kind).get(name)
    if el is None:
        raise StandardError("the content file has no %s of that name" % kind)
    DB.ElementTransformUtils.CopyElements(source, ids([el]), target, DB.Transform.Identity, copy_options())
    if name not in of_kind(target, kind):
        raise StandardError("Revit copied it under another name")


def copy_drawn(source, a, target, b):
    """What is drawn on a sheet itself (text, lines, pictures, symbols), from sheet a to sheet b. Placed views, schedules and the title block stay behind."""
    keep, left = [], 0
    for e in DB.FilteredElementCollector(source, a.Id).WhereElementIsNotElementType():
        if e.OwnerViewId != a.Id or (e.Category is not None and category_name(e.Category) == "OST_TitleBlocks"):
            continue
        if isinstance(e, (DB.Viewport, DB.ScheduleSheetInstance)):
            left += 1
        elif e.Category is not None:
            keep.append(e)
    if keep:
        DB.ElementTransformUtils.CopyElements(a, ids(keep), b, DB.Transform.Identity, copy_options())
    return left


def owner(doc, uid):
    """Who else holds this element in a workshared file, as far as this copy knows; '' when nobody does."""
    el = doc.GetElement(uid) if uid and doc.IsWorkshared else None
    if el is None:
        return ""
    if DB.WorksharingUtils.GetCheckoutStatus(doc, el.Id) == DB.CheckoutStatus.OwnedByOtherUser:
        return "held by %s; it can be fixed once they sync" % (DB.WorksharingUtils.GetWorksharingTooltipInfo(doc, el.Id).Owner or "another person")
    if DB.WorksharingUtils.GetModelUpdatesStatus(doc, el.Id) in (DB.ModelUpdatesStatus.UpdatedInCentral, DB.ModelUpdatesStatus.DeletedInCentral):
        return "changed in the central model since this copy was opened; reload the latest and run again"
    return ""


def by_uid(doc, uid):
    el = doc.GetElement(uid)
    if el is None:
        raise StandardError("it is not in the file any more")
    return el


# ---------- shared parameters ----------
def bound(doc):
    """name -> [(definition, binding)] of every project and shared parameter in the file."""
    out, it = {}, doc.ParameterBindings.ForwardIterator()
    while it.MoveNext():
        out.setdefault(it.Key.Name, []).append((it.Key, it.Current))
    return out


def shared_parameters(ctx):
    doc, out, area, there = ctx.doc, [], "Shared parameters", None
    for p in ctx.std.items("SharedParameters"):
        there = bound(doc) if there is None else there
        name, want = p.get("name"), [c.get("name") for c in p]
        how = ctx.policy("SharedParameters", p, "auto")
        el = DB.SharedParameterElement.Lookup(doc, System.Guid(p.get("guid")))
        have = [(d, b) for d, b in there.get(name, []) if el is None or d.Id != el.Id]
        if have:
            out.append(Issue(area, name + "|other", name, "another parameter of this name, with another GUID or none", "GUID " + p.get("guid"), HAND,
                             "Revit cannot give a parameter another GUID. Move its values to the right parameter, delete the old one and run again"))
            if el is None:
                continue
        cats = [(n, category(doc, n)) for n in want]
        for n, c in cats:
            if c is None or not c.AllowsBoundParameters:
                out.append(Issue(area, name + "|" + n, name, "%s cannot carry it" % n, n, HAND, "Revit has no such category or lets no parameter be added to it"))
        cats = [(n, c) for n, c in cats if c is not None and c.AllowsBoundParameters]
        mine = next(((d, b) for bs in there.values() for d, b in bs if el is not None and d.Id == el.Id), None)
        if mine is None:
            out.append(Issue(area, name, name, "missing", "%s, on %d categories" % (p.get("binding"), len(cats)), how,
                             fix=lambda p=p, cats=cats: bind(ctx, p, cats)))
            continue
        d, b = mine
        if forge(d.GetDataType().TypeId) != forge(p.get("spec")):
            out.append(Issue(area, name + "|type", name, forge(d.GetDataType().TypeId), forge(p.get("spec")), HAND, "Revit cannot change the data type of a parameter that exists"))
        if isinstance(b, DB.TypeBinding) != (p.get("binding") == "type"):
            out.append(Issue(area, name + "|binding", name, "type" if isinstance(b, DB.TypeBinding) else "instance", p.get("binding"), HAND,
                             "changing between type and instance would lose the values that are filled in"))
            continue
        missing = [n for n, c in cats if not b.Categories.Contains(c)]
        if missing:
            out.append(Issue(area, name + "|categories", name, "not on " + ", ".join(missing), "on " + ", ".join(n for n, c in cats), how,
                             fix=lambda d=d, b=b, p=p, cats=cats: widen(ctx, d, b, cats)))
        if p.get("varies") and p.get("binding") == "instance" and yes(p, "varies") != d.VariesAcrossGroups:
            out.append(Issue(area, name + "|varies", name, "varies between groups: %s" % ("yes" if d.VariesAcrossGroups else "no"), p.get("varies"), how,
                             fix=lambda d=d, p=p: d.SetAllowVaryBetweenGroups(doc, yes(p, "varies"))))
    return out


def binding_of(kind, cats):
    s = DB.CategorySet()
    for c in cats:
        s.Insert(c)
    return DB.TypeBinding(s) if kind == "type" else DB.InstanceBinding(s)


def bind(ctx, p, cats):
    if not cats:
        raise StandardError("none of its categories can carry it")
    group = resolve(p.get("group") or "autodesk.parameter.group:data", DB.ParameterUtils.GetAllBuiltInGroups())
    if not ctx.doc.ParameterBindings.Insert(ctx.external(p.get("guid")), binding_of(p.get("binding"), [c for n, c in cats]), group):
        raise StandardError("Revit did not add the parameter")


def widen(ctx, d, b, cats):
    """Adds the missing categories and keeps the ones the file has, so that no value is lost."""
    keep = [c for c in b.Categories]
    new = binding_of("type" if isinstance(b, DB.TypeBinding) else "instance", keep + [c for n, c in cats if not b.Categories.Contains(c)])
    if not ctx.doc.ParameterBindings.ReInsert(d, new, d.GetGroupTypeId()):
        raise StandardError("Revit did not change the categories")


# ---------- units ----------
def units(ctx):
    out, now = [], ctx.doc.GetUnits()
    for u in ctx.std.items("Units"):
        spec = resolve(u.get("spec"), DB.Units.GetModifiableSpecs())
        unit = resolve(u.get("unit"), DB.UnitUtils.GetValidUnits(spec))
        f = now.GetFormatOptions(spec)
        step = number(u, "accuracy", f.Accuracy, "Unit")
        if forge(f.GetUnitTypeId().TypeId) != forge(u.get("unit")) or abs(f.Accuracy - step) > 1e-9:
            say = lambda t, a: "%s, rounded to %g" % (forge(t).split(":")[-1], a)
            out.append(Issue("Units", u.get("spec"), forge(u.get("spec")).split(":")[-1], say(f.GetUnitTypeId().TypeId, f.Accuracy), say(u.get("unit"), step),
                             ctx.policy("Units", u, "auto"), fix=lambda spec=spec, unit=unit, step=step: set_unit(ctx.doc, spec, unit, step)))
    return out


def set_unit(doc, spec, unit, step):
    all_units = doc.GetUnits()
    f = all_units.GetFormatOptions(spec)
    if forge(f.GetUnitTypeId().TypeId) != forge(unit.TypeId):
        f = DB.FormatOptions(unit)  # the old symbol may not fit the new unit
    if not f.IsValidAccuracy(step):
        raise StandardError("Revit does not round this unit to %g" % step)
    f.Accuracy = step
    all_units.SetFormatOptions(spec, f)
    doc.SetUnits(all_units)


# ---------- content: view templates, title blocks, types ----------
def template_facts(doc, v):
    """What a view template sets, as far as the Revit API can read and set it in place."""
    out = {"filters": sorted(type_name(doc.GetElement(i)) for i in v.GetFilters()) if v.AreGraphicsOverridesAllowed() else []}
    if v.ViewType not in (DB.ViewType.Schedule, DB.ViewType.DrawingSheet, DB.ViewType.PanelSchedule, DB.ViewType.ColumnSchedule):
        out["scale"] = "%d" % v.Scale
    if v.HasDetailLevel():
        out["detail"] = enum_name(v.DetailLevel)
    if v.HasViewDiscipline():
        out["discipline"] = enum_name(v.Discipline)
    hidden = []
    for c in doc.Settings.Categories:
        name = category_name(c)
        if name and v.CanCategoryBeHidden(c.Id) and v.GetCategoryHidden(c.Id):
            hidden.append(name)
    out["hidden"] = sorted(hidden)
    return out


def set_template(doc, uid, key, value):
    v = by_uid(doc, uid)
    if key == "scale":
        v.Scale = int(value)
    elif key == "detail":
        v.DetailLevel = getattr(DB.ViewDetailLevel, value)
    elif key == "discipline":
        v.Discipline = getattr(DB.ViewDiscipline, value)
    else:
        show, hide = value
        for name, off in [(n, False) for n in show] + [(n, True) for n in hide]:
            v.SetCategoryHidden(category(doc, name).Id, off)


def content(ctx):
    doc, out, cache = ctx.doc, [], {}
    wanted = [(c, c.get("kind"), c.get("name"), "Content") for c in ctx.std.items("Content")]
    known = set((k, n) for c, k, n, s in wanted)
    for t in ctx.std.items("TitleBlocks"):
        name = "%s : %s" % (t.get("family"), t.get("type"))
        if ("TitleBlock", name) not in known:
            wanted.append((t, "TitleBlock", name, "TitleBlocks"))
    for c, kind, name, section in wanted:
        area = {"ViewTemplate": "View templates", "TitleBlock": "Title blocks"}.get(kind, "Types and styles")
        if kind not in cache:
            cache[kind] = of_kind(doc, kind)
        el, how = cache[kind].get(name), ctx.policy(section, c, "auto")
        if el is None:
            label = name if area != "Types and styles" else "%s %s" % (kind, name)
            if ctx.std.content_path():
                ctx.copies = ctx.copies or how != HAND
                out.append(Issue(area, kind + "|" + name, label, "missing", "in the file", how, fix=lambda kind=kind, name=name: copy_item(ctx, kind, name)))
            else:
                out.append(Issue(area, kind + "|" + name, label, "missing", "in the file", HAND, "the standard has no content file to copy it from; load it, or save the standard again from a file that has it"))
        elif kind == "ViewTemplate":
            out += template(ctx, c, el, how)
    return out


def template(ctx, c, v, how):
    doc, out, facts, area, name = ctx.doc, [], template_facts(ctx.doc, v), "View templates", c.get("name")
    for key in ("scale", "detail", "discipline"):
        if c.get(key) and key in facts and facts[key] != c.get(key):
            out.append(Issue(area, name + "|" + key, "%s: %s" % (name, key), facts[key], c.get(key), how, uid=v.UniqueId,
                             fix=lambda key=key: set_template(doc, v.UniqueId, key, c.get(key))))
    if c.get("hidden") is not None:
        want = set(n for n in listed(c.get("hidden")) if category(doc, n) is not None and v.CanCategoryBeHidden(category(doc, n).Id))
        show, hide = sorted(set(facts["hidden"]) - want), sorted(want - set(facts["hidden"]))
        if show or hide:
            text = "; ".join(x for x in ("hidden but should show: " + ", ".join(show) if show else "", "shown but should be hidden: " + ", ".join(hide) if hide else "") if x)
            out.append(Issue(area, name + "|hidden", name + ": categories", text, "as in the standard", how, uid=v.UniqueId,
                             fix=lambda: set_template(doc, v.UniqueId, "hidden", (show, hide))))
    if c.get("filters") is not None and sorted(listed(c.get("filters"))) != facts["filters"]:
        out.append(Issue(area, name + "|filters", name + ": filters", "; ".join(facts["filters"]) or "none", c.get("filters") or "none", HAND,
                         "the colours of a filter are kept in the template itself. Rename this template, run again to copy in the standard one, and give the views the new one"))
    return out


def use_templates(ctx):
    doc, out, rules = ctx.doc, [], ctx.std.items("UseTemplates")
    if not rules:
        return out
    names = dict((v.Id, n) for n, v in templates(doc).items())
    for v in views(doc):
        for r in rules:
            if enum_name(v.ViewType) != r.get("view_type") or not re.search(r.get("name") or "", v.Name):
                continue
            now = names.get(v.ViewTemplateId)
            if now != r.get("template"):
                how = ctx.policy("UseTemplates", r, "ask" if now else "auto")
                out.append(Issue("Views", v.UniqueId, v.Name, "template " + now if now else "no view template", "template " + r.get("template"), how,
                                 "it changes how the view looks" if now else "", uid=v.UniqueId, fix=lambda uid=v.UniqueId, t=r.get("template"): give_template(doc, uid, t)))
            break
    return out


def give_template(doc, uid, name):
    t, v = templates(doc).get(name), by_uid(doc, uid)
    if t is None:
        raise StandardError("the view template %s is not in the file" % name)
    if not v.IsValidViewTemplate(t.Id):
        raise StandardError("the view template %s does not fit this kind of view" % name)
    v.ViewTemplateId = t.Id


# ---------- worksets, phases, browser: project set-up ----------
def worksets(ctx):
    doc, want = ctx.doc, ctx.std.items("Worksets")
    if not want:
        return []
    if not doc.IsWorkshared:
        return [Issue("Project set-up", "worksharing", "Worksets", "the file is not workshared", "%d worksets" % len(want), HAND,
                      "turning worksharing on cannot be undone, so it is left to a person (Collaborate tab)")]
    have = [w.Name for w in user_worksets(doc)]
    return [Issue("Project set-up", "workset|" + w.get("name"), "Workset " + w.get("name"), "missing", "in the file", ctx.policy("Worksets", w, "auto"),
                  fix=lambda n=w.get("name"): make_workset(doc, n)) for w in want if not any(same_name(w.get("name"), h) for h in have)]


def make_workset(doc, name):
    if DB.WorksetTable.IsWorksetNameUnique(doc, name):  # a rename earlier in the run may have given it
        DB.Workset.Create(doc, name)


def user_worksets(doc):
    return list(DB.FilteredWorksetCollector(doc).OfKind(DB.WorksetKind.UserWorkset).ToWorksets()) if doc.IsWorkshared else []


def set_up(ctx):
    out, doc = worksets(ctx), ctx.doc
    have = [p.Name for p in doc.Phases]
    for p in ctx.std.items("Phases"):
        if p.get("name") not in have:
            out.append(Issue("Project set-up", "phase|" + p.get("name"), "Phase " + p.get("name"), "missing", "in the file", HAND, "the Revit API cannot make a phase (Manage tab, Phases)"))
    b = ctx.std.section("Browser")
    for key, now in (("views", DB.BrowserOrganization.GetCurrentBrowserOrganizationForViews), ("sheets", DB.BrowserOrganization.GetCurrentBrowserOrganizationForSheets)):
        want = b.get(key) if b is not None else None
        if want:
            o = now(doc)
            if o is None or type_name(o) != want:
                out.append(Issue("Project set-up", "browser|" + key, "Project browser, " + key, type_name(o) if o is not None else "none", want, HAND,
                                 "the Revit API can read the browser organisation and not choose it (right-click %s in the Project Browser)" % key.title()))
    return out


# ---------- shared coordinates ----------
def shared_at(doc, p):
    q = doc.ActiveProjectLocation.GetProjectPosition(p)
    return (q.EastWest * 304.8, q.NorthSouth * 304.8, q.Elevation * 304.8)


POINTS = ((0.0, 0.0, 0.0), (300.0, 0.0, 0.0), (0.0, 300.0, 30.0))  # feet; three points give position, rotation and height


def expected_at(c, p):
    a = math.radians(number(c, "angle_deg", 0, "Coordinates"))
    e, n, z = [number(c, k, 0, "Coordinates") * 1000 for k in ("easting_m", "northing_m", "elevation_m")]
    return (e + (p[0] * math.cos(a) - p[1] * math.sin(a)) * 304.8, n + (p[0] * math.sin(a) + p[1] * math.cos(a)) * 304.8, z + p[2] * 304.8)


def gap(ctx, c, link=None):
    """The largest distance in mm between the file's shared coordinates and the right ones, at three points."""
    worst = 0.0
    for p in POINTS:
        x = DB.XYZ(*p)
        if link is None:
            want, got = expected_at(c, p), shared_at(ctx.doc, x)
        else:
            want, got = shared_at(link.GetLinkDocument(), x), shared_at(ctx.doc, link.GetTotalTransform().OfPoint(x))
        worst = max(worst, math.sqrt(sum((a - b) ** 2 for a, b in zip(want, got))))
    return worst


def coordinates(ctx):
    c, doc, area = ctx.std.section("Coordinates"), ctx.doc, "Shared coordinates"
    if c is None:
        return []
    limit, how, link = number(c, "tolerance_mm", 1, "Coordinates"), ctx.policy("Coordinates", c, "ask"), None
    risk = "every model that is linked by shared coordinates moves with it; agree it with the team first"
    if c.get("source") == "link":
        want = c.get("link")
        found = [i for i in every(doc, DB.RevitLinkInstance) if fnmatch.fnmatch(type_name(doc.GetElement(i.GetTypeId())).lower(), want.lower())]
        if len(found) != 1:
            return [Issue(area, "link", "Coordinates model", "linked %d times" % len(found) if found else "not linked", want, HAND,
                          "link it once, at its right place, and run again" if not found else "Revit takes coordinates only from a model that is linked once")]
        link = found[0]
        if link.GetLinkDocument() is None:
            return [Issue(area, "link", "Coordinates model", "unloaded", "loaded", HAND, "reload it (Manage Links) and run again; its coordinates cannot be read while it is unloaded")]
    d, out = gap(ctx, c, link), []
    if d > limit:
        out.append(Issue(area, "position", "Shared coordinates", "%.1f mm away" % d, "within %g mm of %s" % (limit, "the coordinates model" if link else "the standard"), how,
                         risk, fix=lambda: set_coordinates(ctx, c, link.UniqueId if link else None, limit)))
    elif link is not None:
        ctx.note("Shared coordinates agree with the coordinates model within %.1f mm%s." % (d, ". The link is placed by position (Revit shows Not Shared), which does not change this" if "<" in (link.Name or "") else ""))
    if link is not None and yes(c, "pin") and not link.Pinned:
        out.append(Issue(area, "pin", "Coordinates model", "not pinned", "pinned", AUTO, uid=link.UniqueId, fix=lambda: setattr(by_uid(doc, link.UniqueId), "Pinned", True)))
    return out


def set_coordinates(ctx, c, uid, limit):
    doc, link = ctx.doc, None
    if uid:
        link = by_uid(doc, uid)
        doc.AcquireCoordinates(link.Id)
        doc.Regenerate()
        if gap(ctx, c, link) <= limit:
            return
    else:
        e, n, z = [ft(number(c, k, 0, "Coordinates") * 1000) for k in ("easting_m", "northing_m", "elevation_m")]
        for sign in (1, -1):  # the points decide which way Revit counts the angle
            doc.ActiveProjectLocation.SetProjectPosition(DB.XYZ.Zero, DB.ProjectPosition(e, n, z, sign * math.radians(number(c, "angle_deg", 0, "Coordinates"))))
            doc.Regenerate()
            if gap(ctx, c) <= limit:
                return
    raise StandardError("Revit still puts the file %.1f mm away, so the change was undone" % gap(ctx, c, link))


# ---------- names ----------
def named(doc, target, cats):
    """[(element or workset, its name, how to give another)] for one kind of name."""
    put = lambda key: lambda el, new: setattr(el, key, new)
    if target in ("Family", "FamilyType"):
        els = every(doc, DB.Family if target == "Family" else DB.FamilySymbol)
        if cats:
            of = lambda e: e.FamilyCategory if target == "Family" else e.Category
            els = [e for e in els if of(e) is not None and category_name(of(e)) in cats]
        return [(e, type_name(e), put("Name")) for e in els]
    if target == "View":
        skip = ("DrawingSheet", "ProjectBrowser", "SystemBrowser", "Internal", "Undefined", "Report", "CostReport", "LoadsReport")
        return [(v, v.Name, put("Name")) for v in views(doc) if enum_name(v.ViewType) not in skip and not v.Name.startswith("<")]
    if target == "ViewTemplate":
        return [(v, n, put("Name")) for n, v in templates(doc).items()]
    if target == "Sheet":
        return [(s, s.Name, put("Name")) for s in sheets(doc)]
    if target == "SheetNumber":
        return [(s, s.SheetNumber, put("SheetNumber")) for s in sheets(doc)]
    if target == "Workset":
        return [(w, w.Name, lambda w, new: DB.WorksetTable.RenameWorkset(doc, w.Id, new)) for w in user_worksets(doc)]
    if target == "Link":
        return [(t, type_name(t), None) for t in every(doc, DB.RevitLinkType)]
    if target == "File":
        return [(None, doc.Title, None)]
    cls = {"Level": DB.Level, "Grid": DB.Grid, "Material": DB.Material, "Filter": DB.ParameterFilterElement}[target]
    return [(e, type_name(e), put("Name")) for e in every(doc, cls)]


REPEATS = ("Sheet", "FamilyType")  # names that may be there more than once
NO_RENAME = {"File": "Revit cannot rename the file it has open; use Save As, or rename it where it is stored", "Link": "a link is called what its file is called; rename the file"}
NAME_ASK = {"SheetNumber": "issued drawings and registers refer to the number", "Level": "schedules, views and other models refer to the level", "Grid": "drawings and other models refer to the grid"}
TITLE = {"FamilyType": "Family type", "SheetNumber": "Sheet number", "ViewTemplate": "View template"}


def names(ctx):
    out, doc, done = [], ctx.doc, set()
    for r in ctx.std.items("Names"):
        target = r.get("target")
        found = named(doc, target, listed(r.get("categories")))
        used = set(n.lower() for e, n, put in named(doc, target, None))
        for e, name, put in found:
            uid = None if e is None or target == "Workset" else e.UniqueId  # a file and a workset are no elements
            key = "%s|%s" % (target, uid or name)
            plan = plan_name(r, name)
            if plan is None or key in done:
                continue
            done.add(key)
            new, why = plan
            want = new or r.get("example") or "a name that follows %s" % r.get("pattern")
            if target in NO_RENAME:
                why = NO_RENAME[target]
            elif new and target not in REPEATS and new.lower() != name.lower() and new.lower() in used:
                why = "the name %s is taken already" % new
            elif new and not DB.NamingUtils.IsValidName(new):
                why = "Revit does not allow a character in %s" % new
            elif new:
                used.add(new.lower())
                out.append(Issue("Names", key, "%s %s" % (TITLE.get(target, target), name), name, new, ctx.policy("Names", r, "ask" if target in NAME_ASK else "auto"), NAME_ASK.get(target, ""),
                                 uid=uid, fix=lambda e=e, new=new, put=put: put(e, new)))
                continue
            out.append(Issue("Names", key, "%s %s" % (TITLE.get(target, target), name), name, want, HAND, why, uid=uid))
    return out


# ---------- sheets and title blocks ----------
def sheet_title_blocks(ctx):
    doc, rules, out = ctx.doc, ctx.std.items("TitleBlocks"), []
    if not rules:
        return out
    right = set((t.get("family"), t.get("type")) for t in rules)
    label = dict((s.Id, "%s %s" % (s.SheetNumber, s.Name)) for s in sheets(doc))
    for b in DB.FilteredElementCollector(doc).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType():
        sym = doc.GetElement(b.GetTypeId())
        now, item = "%s : %s" % (sym.FamilyName, type_name(sym)), "Sheet " + label.get(b.OwnerViewId, "")
        if (sym.FamilyName, type_name(sym)) in right:
            continue
        to = next((t for t in rules if any(x in (sym.FamilyName, now) for x in listed(t.get("replaces")))), None)
        if to is None:
            out.append(Issue("Title blocks", b.UniqueId, item, now, " or ".join("%s : %s" % x for x in sorted(right)), HAND,
                             "the standard does not say which title block replaces this one (replaces=\"%s\")" % sym.FamilyName, uid=b.UniqueId))
        else:
            name = "%s : %s" % (to.get("family"), to.get("type"))
            out.append(Issue("Title blocks", b.UniqueId, item, now, name, ctx.policy("TitleBlocks", to, "auto"), uid=b.UniqueId,
                             fix=lambda uid=b.UniqueId, name=name: by_uid(doc, uid).ChangeTypeId(title_block(doc, name).Id)))
    return out


def title_block(doc, name):
    t = of_kind(doc, "TitleBlock").get(name)
    if t is None:
        raise StandardError("the title block %s is not in the file" % name)
    return active(doc, t)


def required_sheets(ctx):
    doc, out, there, soon = ctx.doc, [], dict((s.SheetNumber, s) for s in sheets(ctx.doc)), {}
    for rule in ctx.std.items("Names"):
        for n in there if rule.get("target") == "SheetNumber" else ():
            soon.setdefault((plan_name(rule, n) or (None, None))[0], n)
    for r in ctx.std.items("Sheets"):
        num, name, how = r.get("number"), r.get("name"), ctx.policy("Sheets", r, "auto")
        s, item = there.get(num), "Sheet %s %s" % (r.get("number"), r.get("name"))
        if s is None and num in soon:
            out.append(Issue("Sheets", num, item, "missing", "in the file", HAND, "sheet %s would get this number: accept that rename instead of making a second sheet" % soon[num]))
            continue
        if s is None:
            ctx.copies = ctx.copies or (yes(r, "content") and how != HAND)
            out.append(Issue("Sheets", num, item, "missing", "in the file", how, fix=lambda r=r: make_sheet(ctx, r)))
            continue
        if s.IsPlaceholder:
            out.append(Issue("Sheets", num, item, "a placeholder", "a real sheet", HAND, "turn the placeholder into a sheet in the sheet list, with the title block you want"))
            continue
        if s.Name != name:
            out.append(Issue("Sheets", num + "|name", item, s.Name, name, how, uid=s.UniqueId, fix=lambda uid=s.UniqueId, name=name: setattr(by_uid(doc, uid), "Name", name)))
        if yes(r, "start"):
            v = DB.StartingViewSettings.GetStartingViewSettings(doc)
            if v.ViewId != s.Id:
                now = doc.GetElement(v.ViewId)
                out.append(Issue("Project set-up", "start", "Starting view", now.Name if now is not None else "last viewed", item, how, uid=v.UniqueId,
                                 fix=lambda uid=s.UniqueId: setattr(DB.StartingViewSettings.GetStartingViewSettings(doc), "ViewId", by_uid(doc, uid).Id)))
    return out


def make_sheet(ctx, r):
    doc, tb = ctx.doc, r.get("titleblock")
    if any(x.SheetNumber == r.get("number") for x in sheets(doc)):
        return
    s = DB.ViewSheet.Create(doc, title_block(doc, tb).Id if tb else DB.ElementId.InvalidElementId)
    s.SheetNumber, s.Name = r.get("number"), r.get("name")
    if yes(r, "content"):
        source = ctx.content()
        a = next((x for x in sheets(source) if x.SheetNumber == r.get("number")), None)
        if a is None:
            raise StandardError("the content file has no sheet %s" % r.get("number"))
        left = copy_drawn(source, a, doc, s)
        if left:
            ctx.note("Sheet %s: %d views or schedules that are on it in the content file are not copied; place them by hand." % (r.get("number"), left))


# ---------- parameter values ----------
def find_parameter(el, v):
    if v.get("builtin"):
        bip = getattr(DB.BuiltInParameter, v.get("builtin"), None)
        return el.get_Parameter(bip) if bip is not None else None
    if v.get("guid"):
        return el.get_Parameter(System.Guid(v.get("guid")))
    return el.LookupParameter(v.get("parameter"))


def values(ctx):
    doc, out = ctx.doc, []
    for v in ctx.std.items("Values"):
        sheet = v.get("target") == "Sheet"
        for el in (sheets(doc) if sheet else [doc.ProjectInformation]):
            name, want = v.get("parameter"), v.get("value")
            area, item = ("Sheets", "Sheet %s: %s" % (el.SheetNumber, name)) if sheet else ("Project information", name)
            key, p = "%s|value|%s" % (el.UniqueId, name), find_parameter(el, v)
            if p is None:
                out.append(Issue(area, key, item, "no such parameter", want or "filled in", HAND, "add the parameter to the standard's shared parameters, or load the title block that brings it"))
                continue
            if p.StorageType != DB.StorageType.String:
                out.append(Issue(area, key, item, "not a text parameter", want or "filled in", HAND, "these buttons fill in text only"))
                continue
            now = (p.AsString() or "").strip()
            if want is not None:
                if now != want:
                    how = ctx.policy("Values", v, "ask" if sheet and now else "auto")
                    fix = None if p.IsReadOnly else (lambda uid=el.UniqueId, v=v, want=want: set_value(doc, uid, v, want))
                    out.append(Issue(area, key, item, now or "blank", want, how, "Revit does not let it be filled in" if p.IsReadOnly else ("the sheet has another value" if sheet and now else ""), fix, el.UniqueId))
            elif yes(v, "required") and not now:
                out.append(Issue(area, key, item, "blank", "filled in", HAND, "only the project team knows the value", uid=el.UniqueId))
            elif v.get("pattern") and now and not re.search(v.get("pattern"), now):
                out.append(Issue(area, key, item, now, "a value that follows %s" % v.get("pattern"), HAND, "only the project team knows the right value", uid=el.UniqueId))
    return out


def set_value(doc, uid, v, want):
    if not find_parameter(by_uid(doc, uid), v).Set(want):
        raise StandardError("Revit did not take the value")


# in the order they are fixed: what others need comes first
AREAS = (names, shared_parameters, units, content, set_up, coordinates, sheet_title_blocks, required_sheets, use_templates, values)
