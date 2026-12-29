# -*- coding: utf-8 -*-
"""Saves the open Revit file as a standard: the standards file, and beside it a Revit content file with the view templates, title blocks, types and
chosen sheets. What cannot be read from a file (name rules, required values, which view gets which template) is kept from the standard that is updated."""
import os
import xml.etree.ElementTree as ET

from Autodesk.Revit import DB

from handover.build import every, type_name
from handover.run import Quiet
from standards import checks, standard
from standards.standard import StandardError

COPIED = ("ViewTemplate", "TitleBlock", "TextNoteType", "DimensionType", "FilledRegionType", "ParameterFilterElement")
KEPT = ("Record", "Names", "UseTemplates")


def shared_parameters(doc, root):
    s = ET.SubElement(root, "SharedParameters")
    shared = dict((e.Id, e) for e in every(doc, DB.SharedParameterElement))
    for name, found in sorted(checks.bound(doc).items()):
        for d, b in found:
            e = shared.get(d.Id)
            cats = sorted(n for n in (checks.category_name(c) for c in b.Categories) if n)
            if e is None or not cats:
                continue
            p = ET.SubElement(s, "Parameter", name=name, guid=("%s" % e.GuidValue).lower(), spec=d.GetDataType().TypeId, group=d.GetGroupTypeId().TypeId,
                              binding="type" if isinstance(b, DB.TypeBinding) else "instance")
            if d.VariesAcrossGroups:
                p.set("varies", "yes")
            for n in cats:
                ET.SubElement(p, "Category", name=n)


def units(doc, root):
    s, now = ET.SubElement(root, "Units"), doc.GetUnits()
    for spec in (DB.SpecTypeId.Length, DB.SpecTypeId.Area, DB.SpecTypeId.Volume, DB.SpecTypeId.Angle, DB.SpecTypeId.Slope):
        f = now.GetFormatOptions(spec)
        ET.SubElement(s, "Unit", spec=spec.TypeId, unit=f.GetUnitTypeId().TypeId, accuracy="%r" % f.Accuracy)


def coordinates(doc, root, link):
    if link:
        ET.SubElement(root, "Coordinates", source="link", link=link, tolerance_mm="1", pin="yes", fix="ask")
        return
    q = doc.ActiveProjectLocation.GetProjectPosition(DB.XYZ.Zero)
    ET.SubElement(root, "Coordinates", source="position", easting_m="%.6f" % (q.EastWest * 0.3048), northing_m="%.6f" % (q.NorthSouth * 0.3048),
                  elevation_m="%.6f" % (q.Elevation * 0.3048), angle_deg="%.9f" % (q.Angle * 57.29577951308232), tolerance_mm="1", fix="ask")


def project_information(doc, root, old):
    s = ET.SubElement(root, "Values")
    for p in doc.ProjectInformation.Parameters:
        if p.StorageType == DB.StorageType.String and not p.IsReadOnly and p.AsString():
            v = ET.SubElement(s, "Value", target="ProjectInformation", parameter=p.Definition.Name, value=p.AsString())
            if p.IsShared:
                v.set("guid", ("%s" % p.GUID).lower())
            elif p.Definition.BuiltInParameter != DB.BuiltInParameter.INVALID:
                v.set("builtin", checks.enum_name(p.Definition.BuiltInParameter))
    have = set(v.get("parameter") for v in s)
    for v in old.items("Values") if old else ():  # rules, and values of sheets, which are not in the project information
        if v.get("target") == "Sheet" or v.get("value") is None and v.get("parameter") not in have:
            s.append(v)


def start_sheet(doc):
    return DB.StartingViewSettings.GetStartingViewSettings(doc).ViewId


def sheet_rows(doc, root, chosen):
    s, first = ET.SubElement(root, "Sheets"), start_sheet(doc)
    for sh in chosen:
        r = ET.SubElement(s, "Sheet", number=sh.SheetNumber, name=sh.Name, content="yes")
        tb = next(iter(DB.FilteredElementCollector(doc, sh.Id).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType()), None)
        if tb is not None:
            t = doc.GetElement(tb.GetTypeId())
            r.set("titleblock", "%s : %s" % (t.FamilyName, type_name(t)))
        if sh.Id == first:
            r.set("start", "yes")


def content(app, doc, root, chosen, path, report):
    """Makes the content file: a new, empty Revit project that holds only what the standard copies into other files."""
    new, s = app.NewProjectDocument(DB.UnitSystem.Metric), ET.SubElement(root, "Content", file=os.path.basename(path))
    try:
        t = DB.Transaction(new, "Content of the standard")
        t.Start()
        options = t.GetFailureHandlingOptions()
        options.SetFailuresPreprocessor(Quiet())
        t.SetFailureHandlingOptions(options)
        used = set("%s : %s" % (doc.GetElement(b.GetTypeId()).FamilyName, type_name(doc.GetElement(b.GetTypeId()))) for b in
                   DB.FilteredElementCollector(doc).OfCategory(DB.BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType())
        for kind in COPIED:
            for name, el in sorted(checks.of_kind(doc, kind).items()):
                if kind == "TitleBlock" and name not in used:
                    continue
                try:
                    if name not in checks.of_kind(new, kind):
                        DB.ElementTransformUtils.CopyElements(doc, checks.ids([el]), new, DB.Transform.Identity, checks.copy_options())
                    if name not in checks.of_kind(new, kind):
                        raise StandardError("Revit gave it another name")
                except Exception as e:
                    report.append("%s %s was left out: %s" % (kind, name, e))
                    continue
                item = ET.SubElement(s, "Item", kind=kind, name=name)
                if kind == "ViewTemplate":
                    for key, value in sorted(checks.template_facts(doc, el).items()):
                        item.set(key, ";".join(value) if isinstance(value, list) else value)
        for sh in chosen:
            b = DB.ViewSheet.Create(new, DB.ElementId.InvalidElementId)
            b.SheetNumber, b.Name = sh.SheetNumber, sh.Name
            left = checks.copy_drawn(doc, sh, new, b)
            if left:
                report.append("Sheet %s: %d placed views or schedules are not kept in the standard." % (sh.SheetNumber, left))
        if t.Commit() != DB.TransactionStatus.Committed:
            raise StandardError("Revit could not make the content file")
        o = DB.SaveAsOptions()
        o.OverwriteExistingFile = True
        new.SaveAs(path, o)
    finally:
        new.Close(False)


def capture(app, doc, path, name, revision, chosen_sheets=(), link=None, old=None):
    """Writes the standard to path (an .xml) and its content file beside it. Returns what was left out, in plain words."""
    report, root = [], ET.Element(standard.ROOT, version="1", name=name, revision=revision, revit="%s" % app.VersionNumber)
    shared_parameters(doc, root)
    units(doc, root)
    content(app, doc, root, chosen_sheets, os.path.splitext(path)[0] + " content.rvt", report)
    if doc.IsWorkshared:
        s = ET.SubElement(root, "Worksets")
        for w in checks.user_worksets(doc):
            ET.SubElement(s, "Workset", name=w.Name)
    coordinates(doc, root, link)
    s, there = ET.SubElement(root, "TitleBlocks"), dict((t.get("family"), t) for t in old.items("TitleBlocks")) if old else {}
    for item in root.find("Content"):
        if item.get("kind") == "TitleBlock":
            family, typ = item.get("name").split(" : ", 1)
            t = ET.SubElement(s, "TitleBlock", family=family, type=typ)
            if family in there and there[family].get("replaces"):
                t.set("replaces", there[family].get("replaces"))
    sheet_rows(doc, root, chosen_sheets)
    project_information(doc, root, old)
    s = ET.SubElement(root, "Phases")
    for p in doc.Phases:
        ET.SubElement(s, "Phase", name=p.Name)
    b = ET.SubElement(root, "Browser")
    for key, now in (("views", DB.BrowserOrganization.GetCurrentBrowserOrganizationForViews(doc)), ("sheets", DB.BrowserOrganization.GetCurrentBrowserOrganizationForSheets(doc))):
        if now is not None:
            b.set(key, type_name(now))
    for tag in KEPT:
        s = old.section(tag) if old else None
        if s is not None:
            root.append(s)
    if root.find("Names") is None:
        report.append("Name rules cannot be read from a file. Add them to the Names section of the standard; the sample standard shows how.")
    standard.save(root, path)
    return report
