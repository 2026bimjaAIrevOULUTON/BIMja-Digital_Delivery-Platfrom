# -*- coding: utf-8 -*-
"""More of the simulated Revit (fake_revit.py), for the project standards: parameters, units, templates, worksets, links, copies between files.
What a transaction must be able to undo is kept on elements, because that is what fake_revit restores."""
import math
import os
import sys
import types
import uuid

import fake_revit as fake
from fake_revit import Base, V, add, c, chain, does, new

OWN = {"Phase": "Element", "TextNoteType": "ElementType", "Binding": None}  # in the Revit API, but without members of their own, so the scan leaves them out
NAMES = {"PROJECT_NUMBER": "Project Number", "CLIENT_NAME": "Client Name", "PROJECT_STATUS": "Project Status"}
BAD = set('{}[]|;<>?`~:\\')


def install(api):
    fake.install(api)
    for t, base in OWN.items():
        fake.API.setdefault(t, {"kind": "class", "members": {}, "base": base})
        fake.INDEX.setdefault(t, {})
    if sys.platform != "cli":  # outside IronPython: a stand-in for .NET's Guid
        sys.modules["System"].Guid = type("Guid", (str,), {"NewGuid": staticmethod(lambda: "%s" % uuid.uuid4())})


def need(doc):
    if not doc.p["open"]:
        raise RuntimeError("Attempt to modify the model outside of transaction.")


def els(doc, typ):
    return [e for e in list(doc.p["els"].values()) if typ in chain(e.typ)]


def info(doc):
    return doc.p["ProjectInformation"].p


is_text = lambda x: isinstance(x, fake.text)
forge = lambda s: new("ForgeTypeId", TypeId=s)
eid = lambda x: new("ElementId", n=x)


# ---------- elements ----------
does("Element.UniqueId")(lambda e: "uid-%s" % e.p["Id"].p["n"])
does("Document.GetElement")(lambda d, i: next((e for e in d.p["els"].values() if "uid-%s" % e.p["Id"].p["n"] == i), None) if is_text(i) else d.p["els"].get(i.p["n"]))
does("Element.OwnerViewId")(lambda e: e.p.get("owner") or eid(-1))
does("Element.GetTypeId")(lambda e: e.p.get("type") or eid(-1))
does("Element.Category")(lambda e: cat(e.p["doc"], e.p["cat"]) if e.p.get("cat") else None)
does("ElementType.FamilyName")(lambda s: s.p["family"].p["Name"] if "family" in s.p else s.p.get("FamilyName", ""))
does("Family.FamilyCategory")(lambda s: cat(s.p["doc"], s.p["fcat"]))
does("NamingUtils.IsValidName")(lambda s: bool(s.strip()) and not set(s) & BAD)


@does("Element.ChangeTypeId")
def change_type(e, t):
    need(e.p["doc"])
    e.p["type"] = t
    return eid(-1)


@does("Element.Name=")
def rename(el, name):
    doc = el.p["doc"]
    need(doc)
    if set(name) & BAD:
        raise ValueError("The name has a character that is not allowed.")
    kind = "View" if "View" in chain(el.typ) else el.typ
    if el.typ in ("ViewSheet", "DirectShape", "Architecture.Room"):
        return
    for e in els(doc, kind):
        if e is not el and e.typ != "ViewSheet" and e.p["Name"] == name and e.p.get("family") is el.p.get("family") and bool(e.p.get("IsTemplate")) == bool(el.p.get("IsTemplate")):
            raise ValueError("Name must be unique.")


@does("ViewSheet.SheetNumber=")
def renumber(s, number):
    if any(e is not s and e.p["SheetNumber"] == number for e in els(s.p["doc"], "ViewSheet")):
        raise ValueError("Sheet number is already in use.")


# ---------- categories ----------
CATS = ("OST_Walls", "OST_Doors", "OST_Windows", "OST_Rooms", "OST_Sheets", "OST_TitleBlocks", "OST_Lines", "OST_Grids", "OST_Levels", "OST_GenericModel", "OST_TextNotes")


def cat(doc, name):
    if name not in CATS:
        return None
    return doc.p["cats"].setdefault(name, new("Category", Id=eid(name), Name=name[4:], AllowsBoundParameters=name != "OST_Lines", BuiltInCategory=getattr(fake.DB.BuiltInCategory, name)))


does("Category.GetCategory")(lambda doc, bic: cat(doc, bic.name))
does("CategorySet.ctor")(lambda s, *a: s.p.update(lines=[]))
does("CategorySet.Insert")(lambda s, x: s.p["lines"].append(x) or True)
does("CategorySet.Contains")(lambda s, x: any(y.p["Name"] == x.p["Name"] for y in s.p["lines"]))


# ---------- shared parameters: the binding lives on the parameter's element ----------
does("ForgeTypeId.ctor")(lambda s, *t: s.p.update(TypeId=t[0] if t else ""))
for _n, _id in (("Length", "length"), ("Area", "area"), ("Volume", "volume"), ("Angle", "angle"), ("Slope", "slope")):
    does("SpecTypeId." + _n)(lambda _id=_id: forge("autodesk.spec.aec:%s-2.0.0" % _id))
for _k in ("Instance", "Type"):
    does(_k + "Binding.ctor")(lambda s, *a: s.p.update(Categories=a[0]))
does("ExternalDefinitionCreationOptions.ctor")(lambda s, n, t: s.p.update(Name=n, spec=t))
does("DefinitionGroups.Create")(lambda s, n: new("DefinitionGroup", Definitions=new("Definitions")))
does("Definitions.Create")(lambda s, o: new("ExternalDefinition", **dict(o.p)))
does("SharedParameterElement.Lookup")(lambda doc, g: next((e for e in els(doc, "SharedParameterElement") if ("%s" % e.p["GuidValue"]).lower() == ("%s" % g).lower()), None))
does("ParameterElement.GetDefinition")(lambda e: definition(e))
does("Definition.GetDataType", "InternalDefinition.GetDataType")(lambda d: forge(d.p["el"].p["spec"]))
does("Definition.GetGroupTypeId", "InternalDefinition.GetGroupTypeId")(lambda d: forge(d.p["el"].p["group"]))
does("InternalDefinition.VariesAcrossGroups")(lambda d: d.p["el"].p.get("varies", False))


def definition(e):
    return new("InternalDefinition", el=e, Name=e.p["Name"], Id=e.p["Id"], BuiltInParameter=fake.DB.BuiltInParameter.INVALID)


@does("InternalDefinition.SetAllowVaryBetweenGroups")
def vary(d, doc, on):
    need(doc)
    d.p["el"].p["varies"] = on


def project_parameter(doc, name, spec, cats, kind="Instance", guid=None, group="autodesk.parameter.group:data-1.0.0"):
    import System
    more = {"GuidValue": System.Guid(guid)} if guid else {}
    return add(doc, new("SharedParameterElement" if guid else "ParameterElement", spec=spec, group=group, kind=kind, on=tuple(cats), **more), name)


does("Document.ParameterBindings")(lambda d: new("BindingMap", doc=d))
does("DefinitionBindingMap.ForwardIterator")(lambda m: new("DefinitionBindingMapIterator", todo=[e for e in els(m.p["doc"], "ParameterElement") if e.p.get("on")], at=[-1]))


@does("DefinitionBindingMapIterator.MoveNext")
def step(i):
    i.p["at"][0] += 1
    return i.p["at"][0] < len(i.p["todo"])


does("DefinitionBindingMapIterator.Key")(lambda i: definition(i.p["todo"][i.p["at"][0]]))


@does("DefinitionBindingMapIterator.Current")
def current(i):
    e = i.p["todo"][i.p["at"][0]]
    return new(e.p["kind"] + "Binding", Categories=new("CategorySet", lines=[cat(e.p["doc"], n) for n in e.p["on"]]))


on = lambda b: tuple("OST_" + x.p["Name"] for x in b.p["Categories"].p["lines"])


@does("BindingMap.Insert")
def insert(m, d, b, group):
    doc = m.p["doc"]
    need(doc)
    if d.typ != "ExternalDefinition" or not os.path.exists(doc.p["app"].SharedParametersFilename):
        raise ValueError("The definition is not in an open shared parameter file.")
    project_parameter(doc, d.p["Name"], d.p["spec"].TypeId, on(b), b.typ[:-7], "%s" % d.p["GUID"], group.TypeId)
    return True


@does("BindingMap.ReInsert")
def reinsert(m, d, b, group):
    need(m.p["doc"])
    d.p["el"].p.update(on=on(b), kind=b.typ[:-7])
    return True


# ---------- parameter values ----------
def value(el, key):
    if key in el.p.get("no", ()):
        return None
    texts = el.p.get("texts", ())
    if texts and key not in texts:
        return None
    return new("Parameter", el=el, key=key, IsReadOnly=key in el.p.get("locked", ()), StorageType=fake.DB.StorageType.String, IsShared=False,
               Definition=new("InternalDefinition", Name=key, BuiltInParameter=next((getattr(fake.DB.BuiltInParameter, b) for b, n in NAMES.items() if n == key), fake.DB.BuiltInParameter.INVALID)))


plain = Base.__getattr__


def with_guid(self, name):
    if name == "get_Parameter":
        return lambda by: value(self, NAMES.get(by.name, by.name)) if isinstance(by, fake.Enum) else next((value(self, e.p["Name"]) for e in els(self.p["doc"], "SharedParameterElement") if ("%s" % e.p["GuidValue"]) == ("%s" % by)), None)
    return plain(self, name)


Base.__getattr__ = with_guid
does("Element.LookupParameter")(value)
does("Element.Parameters")(lambda e: [value(e, n) for n in e.p["texts"]])


@does("Parameter.Set")
def put(p, v):
    need(p.p["el"].p["doc"])
    p.p["el"].p["params"][p.p["key"]] = v
    return True


# ---------- units ----------
does("Document.GetUnits")(lambda d: new("Units", all=dict(info(d)["units"])))
does("Units.GetFormatOptions")(lambda u, s: new("FormatOptions", unit=u.p["all"][s.TypeId][0], Accuracy=u.p["all"][s.TypeId][1]))
does("Units.SetFormatOptions")(lambda u, s, f: u.p["all"].__setitem__(s.TypeId, (f.p["unit"], f.Accuracy)))
does("FormatOptions.ctor")(lambda f, t: f.p.update(unit=t.TypeId, Accuracy=0.01))
does("FormatOptions.GetUnitTypeId")(lambda f: forge(f.p["unit"]))
does("FormatOptions.IsValidAccuracy")(lambda f, a: a > 0)


@does("Document.SetUnits")
def set_units(d, u):
    need(d)
    info(d)["units"] = dict(u.p["all"])


SPECS = ("length", "area", "volume", "angle", "slope")
does("Units.GetModifiableSpecs")(lambda: [forge("autodesk.spec.aec:%s-2.0.0" % k) for k in SPECS])
does("UnitUtils.GetValidUnits")(lambda s: [forge("autodesk.unit.unit:%s-1.0.1" % k) for k in ("millimeters", "squareMeters", "degrees")])
does("SpecUtils.GetAllSpecs")(lambda: [forge("autodesk.spec:spec.string-2.0.0")])
does("ParameterUtils.GetAllBuiltInGroups")(lambda: [forge("autodesk.parameter.group:data-1.0.0")])


# ---------- groups of transactions ----------
does("TransactionGroup.ctor")(lambda s, doc, *n: s.p.update(doc=doc, name=n[0] if n else ""))
does("TransactionGroup.Start")(lambda s: s.p.update(was=fake.state(s.p["doc"])))
does("TransactionGroup.RollBack")(lambda s: fake.restore(s.p["doc"], s.p["was"]))


@does("TransactionGroup.Assimilate")
def assimilate(s):
    s.p["doc"].p["undo"].append((s.p["name"], s.p["was"]))
    return fake.DB.TransactionStatus.Committed


def undo(doc):
    fake.restore(doc, doc.p["undo"].pop()[1])


does("ExtensibleStorage.DataStorage.Create")(lambda doc: add(doc, new("ExtensibleStorage.DataStorage")))


# ---------- worksets and worksharing ----------
does("FilteredWorksetCollector.ctor")(lambda s, d: s.p.update(doc=d))
does("FilteredWorksetCollector.OfKind")(lambda s, k: s)
does("FilteredWorksetCollector.ToWorksets")(lambda s: [new("Workset", Name=n, Id=new("WorksetId", n=i)) for i, n in enumerate(info(s.p["doc"])["worksets"])])
does("WorksetTable.IsWorksetNameUnique")(lambda d, n: n not in info(d)["worksets"])


@does("Workset.Create")
def workset(d, n):
    need(d)
    if not d.IsWorkshared or n in info(d)["worksets"]:
        raise ValueError("The given workset name is already in use.")
    info(d)["worksets"] += (n,)


@does("WorksetTable.RenameWorkset")
def rename_workset(d, i, n):
    need(d)
    info(d)["worksets"] = tuple(n if k == i.p["n"] else x for k, x in enumerate(info(d)["worksets"]))


does("WorksharingUtils.GetCheckoutStatus")(lambda d, i: fake.DB.CheckoutStatus.OwnedByOtherUser if d.p["els"][i.p["n"]].p.get("held") else fake.DB.CheckoutStatus.NotOwned)
does("WorksharingUtils.GetModelUpdatesStatus")(lambda d, i: fake.DB.ModelUpdatesStatus.CurrentWithCentral)
does("WorksharingUtils.GetWorksharingTooltipInfo")(lambda d, i: new("WorksharingTooltipInfo", Owner=d.p["els"][i.p["n"]].p["held"]))


# ---------- views, templates, sheets ----------
def view(doc, name, template=False, typ="FloorPlan", hidden=(), filters=(), **p):
    q = dict(IsTemplate=template, ViewType=getattr(fake.DB.ViewType, typ), Scale=100, DetailLevel=fake.DB.ViewDetailLevel.Medium, Discipline=fake.DB.ViewDiscipline.Coordination, hidden=tuple(hidden), filters=tuple(filters), ViewTemplateId=eid(-1))
    q.update(p)
    return add(doc, new("ViewPlan", **q), name)


does("View.AreGraphicsOverridesAllowed", "View.HasDetailLevel", "View.HasViewDiscipline")(lambda v: True)
does("View.GetFilters")(lambda v: [e.p["Id"] for e in els(v.p["doc"], "ParameterFilterElement") if e.p["Name"] in v.p["filters"]])
does("View.CanCategoryBeHidden")(lambda v, i: i.p["n"] != "OST_Rooms")
does("View.GetCategoryHidden")(lambda v, i: i.p["n"] in v.p["hidden"])
does("View.SetCategoryHidden")(lambda v, i, off: v.p.update(hidden=tuple(sorted(set(v.p["hidden"]) - set([i.p["n"]]) | (set([i.p["n"]]) if off else set())))))
does("View.IsValidViewTemplate")(lambda v, i: v.p["doc"].p["els"][i.p["n"]].p["ViewType"] is v.p["ViewType"])
does("StartingViewSettings.GetStartingViewSettings")(lambda d: els(d, "StartingViewSettings")[0])
does("BrowserOrganization.GetCurrentBrowserOrganizationForViews")(lambda d: els(d, "BrowserOrganization")[0])
does("BrowserOrganization.GetCurrentBrowserOrganizationForSheets")(lambda d: els(d, "BrowserOrganization")[0])


@does("ViewSheet.Create")
def new_sheet(doc, tb):
    need(doc)
    s = add(doc, new("ViewSheet", IsTemplate=False, IsPlaceholder=False, ViewType=fake.DB.ViewType.DrawingSheet, SheetNumber="A%d" % doc.p["next"], texts=("Status", "Drawn By")), "Unnamed")
    if tb.p["n"] != -1:
        if not doc.GetElement(tb).IsActive:
            raise RuntimeError("The title block is not active.")
        on_sheet(doc, s, tb)
    return s


def on_sheet(doc, s, tb):
    return add(doc, new("FamilyInstance", owner=s.p["Id"], type=tb), "", "OST_TitleBlocks")


def family(doc, name, category, types, **p):
    f = add(doc, new("Family", fcat=category), name)
    return [add(doc, new("FamilySymbol", family=f, IsActive=False, **p), t, category) for t in types]


@does("ElementTransformUtils.CopyElements")
def copy(source, which, target, t, options):
    a, b = (source.p.get("doc") or source), (target.p.get("doc") or target)
    need(b)
    out = []
    for i in which:
        e = a.p["els"][i.p["n"]]
        if e.typ == "FamilySymbol":
            if not any(x.FamilyName == e.FamilyName and x.p["Name"] == e.p["Name"] for x in els(b, "FamilySymbol")):
                out += family(b, e.FamilyName, e.p["cat"], [e.p["Name"]])
            continue
        q = dict((k, v) for k, v in e.p.items() if k not in ("doc", "Id", "entity"))
        q["params"] = dict(e.p["params"])
        if target is not b:
            q["owner"] = target.p["Id"]
        for f in q.get("filters", ()):  # a view template brings its filters
            if not any(x.p["Name"] == f for x in els(b, "ParameterFilterElement")):
                add(b, new("ParameterFilterElement"), f)
        out.append(add(b, new(e.typ, **q), None, e.p.get("cat")))
    return [x.p["Id"] for x in out]


# ---------- links and coordinates ----------
def turn(a, x, y):
    return x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)


does("RevitLinkInstance.GetLinkDocument")(lambda s: s.p["linked"])
does("Instance.GetTotalTransform")(lambda s: new("Transform", move=s.p["move"], angle=s.p["angle"]))
old_point = fake.BEHAVIOUR["Transform.OfPoint"]


@does("Transform.OfPoint")
def of_point(t, p):
    if "move" not in t.p:
        return old_point(t, p)
    x, y = turn(t.p["angle"], c(p)[0], c(p)[1])
    return V(x + t.p["move"][0], y + t.p["move"][1], c(p)[2] + t.p["move"][2])


@does("Document.AcquireCoordinates")
def acquire(doc, i):
    need(doc)
    s = doc.p["els"][i.p["n"]]
    o, t, a = s.p["linked"].ActiveProjectLocation.p["at"], s.p["move"], 0.0
    a = o.Angle - s.p["angle"]
    x, y = turn(a, t[0], t[1])
    doc.ActiveProjectLocation.p["at"] = fake.DB.ProjectPosition(o.EastWest - x + fake.SIM["shift"], o.NorthSouth - y, o.Elevation - t[2], a)


def link(doc, name, linked, move=(0.0, 0.0, 0.0), angle=0.0):
    t = add(doc, new("RevitLinkType"), name)
    return add(doc, new("RevitLinkInstance", type=t.p["Id"], linked=linked, move=move, angle=angle, Pinned=False), name + " : 1 : location <Not Shared>")


# ---------- files ----------

class App(object):
    VersionNumber, Username = "2026", "tester"

    def __init__(self):
        self.saved, self.Documents, self.SharedParametersFilename, self.closed = {}, [], "C:\\mine\\my parameters.txt", []

    def NewProjectDocument(self, how):
        return self.blank("Project1")

    def blank(self, title, **p):
        q = dict(els={}, next=100, open=1, PathName="", Title=title, app=self, Application=self, cats={}, undo=[], IsWorkshared=False, IsDetached=False, IsReadOnly=False, IsFamilyDocument=False, IsLinked=False, IsModelInCloud=False)
        q.update(p)
        doc = new("Document", **q)
        doc.p["Settings"] = new("Settings", Categories=[cat(doc, n) for n in CATS])
        doc.p["ActiveProjectLocation"] = add(doc, new("ProjectLocation", at=fake.DB.ProjectPosition(0.0, 0.0, 0.0, 0.0)))
        units = dict(("autodesk.spec.aec:%s-2.0.0" % k, ("autodesk.unit.unit:%s-1.0.1" % u, 0.01)) for k, u in (("length", "feetFractionalInches"), ("area", "squareFeet"), ("volume", "cubicFeet"), ("angle", "degrees"), ("slope", "percentage")))
        doc.p["ProjectInformation"] = add(doc, new("ProjectInfo", texts=("Project Number", "Client Name", "Project Status"), units=units, worksets=("Workset1",) if doc.IsWorkshared else ()))
        doc.p["Phases"] = [add(doc, new("Phase"), n) for n in ("Existing", "New Construction")]
        add(doc, new("StartingViewSettings", ViewId=eid(-1)))
        add(doc, new("BrowserOrganization"), "all")
        doc.p["open"] = 0
        return doc

    def OpenDocumentFile(self, path):
        return self.saved[path]

    def OpenSharedParameterFile(self):
        return new("DefinitionFile", Groups=new("DefinitionGroups")) if os.path.exists(self.SharedParametersFilename) else None


@does("Document.SaveAs")
def save_as(doc, path, options):
    if os.path.exists(path) and not options.p.get("OverwriteExistingFile"):
        raise IOError("The file exists.")
    open(path, "w").close()
    doc.p.update(PathName=path, Title=os.path.basename(path)[:-4])
    doc.p["app"].saved[path] = doc


does("CopyPasteOptions.SetDuplicateTypeNamesHandler")(lambda o, h: o.p.update(handler=h))
does("Document.Close")(lambda doc, save: doc.p["app"].closed.append(doc.Title) or True)


# ---------- pyRevit's windows: each answer is given beforehand, in order ----------
class Windows(object):
    def __init__(self, app):
        self.said, self.answers, self.tables = [], [], []
        m = dict((n, types.ModuleType(n)) for n in ("pyrevit", "forms", "script", "revit"))
        p, f = m["pyrevit"], m["forms"]
        p.forms, p.script, p.revit, p.HOST_APP = f, m["script"], m["revit"], type("Host", (), {"app": app})()
        self.revit, self.selected = m["revit"], []

        class TemplateListItem(object):
            def __init__(self, item):
                self.item = item

        class SelectFromList(object):
            @staticmethod
            def show(items, title="", multiselect=False, button_name="", width=0):
                names = [x.name if isinstance(x, TemplateListItem) else x for x in items]
                self.selected.append(names)
                want = self.answers.pop(0)
                if want is None:
                    return None
                got = [x.item if isinstance(x, TemplateListItem) else x for x, n in zip(items, names) if any(w in n for w in want)]
                return got if multiselect else got[0]

        def alert(msg, title=None, options=None, yes=False, no=False):
            self.said.append(msg)
            if not options and not yes:
                return True
            a = self.answers.pop(0)
            return next(o for o in options if o.startswith(a)) if options and a else a

        f.alert, f.SelectFromList, f.TemplateListItem = alert, SelectFromList, TemplateListItem
        f.ask_for_string = lambda default=None, prompt=None, title=None: self.answers.pop(0)
        f.pick_file = lambda file_ext="*", title=None: self.answers.pop(0)
        f.save_file = lambda file_ext="", title=None: self.answers.pop(0)
        f.pick_folder = lambda title=None: self.answers.pop(0)
        m["script"].get_output = lambda: self
        sys.modules["pyrevit"] = p

    def print_md(self, s):
        self.said.append(s)

    def print_table(self, rows, columns=None):
        assert rows and all(len(r) == len(columns) for r in rows), (columns, rows[:1])
        self.tables.append(rows)

    def linkify(self, i):
        return "link"
