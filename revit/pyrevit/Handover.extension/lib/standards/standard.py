# -*- coding: utf-8 -*-
"""The standards file: read, checked, written. No Revit here. Runs in IronPython 2.7 (pyRevit's default) and in Python 3."""
import hashlib
import io
import os
import re
import xml.etree.ElementTree as ET

from handover.pack import HandoverError

ROOT = "BimjaProjectStandard"
FIX = ("auto", "ask", "no")  # what a run may do: fix it, fix it when a person ticks it, only report it
KINDS = ("ViewTemplate", "TitleBlock", "TextNoteType", "DimensionType", "FilledRegionType", "Material", "ParameterFilterElement",
         "LinePatternElement", "FillPatternElement", "WallType", "FloorType", "CeilingType", "RoofType")
NAMED = ("Family", "FamilyType", "View", "Sheet", "SheetNumber", "ViewTemplate", "Level", "Grid", "Workset", "Material", "Filter", "File", "Link")
# section -> item -> (attributes it needs, attributes it may have, items inside it)
SHAPE = {
    "Record": ((), ("folder",), {}),
    "SharedParameters": ((), ("fix",), {"Parameter": (("guid", "name", "spec", "binding"), ("group", "description", "visible", "modifiable", "varies", "fix"), {"Category": (("name",), (), {})})}),
    "Units": ((), ("fix",), {"Unit": (("spec", "unit"), ("accuracy", "fix"), {})}),
    "Content": ((), ("file", "fix"), {"Item": (("kind", "name"), ("scale", "detail", "discipline", "hidden", "filters", "fix"), {})}),
    "Worksets": ((), ("fix",), {"Workset": (("name",), ("fix",), {})}),
    "Coordinates": (("source",), ("link", "easting_m", "northing_m", "elevation_m", "angle_deg", "tolerance_mm", "pin", "fix"), {}),
    "Names": ((), ("fix",), {"Rule": (("target",), ("pattern", "example", "categories", "ignore", "fix"), {"Replace": (("find", "with"), (), {}), "Rename": (("from", "to"), (), {})})}),
    "UseTemplates": ((), ("fix",), {"Use": (("view_type", "template"), ("name", "fix"), {})}),
    "TitleBlocks": ((), ("fix",), {"TitleBlock": (("family", "type"), ("replaces", "fix"), {})}),
    "Sheets": ((), ("fix",), {"Sheet": (("number", "name"), ("titleblock", "content", "start", "fix"), {})}),
    "Values": ((), ("fix",), {"Value": (("target", "parameter"), ("builtin", "guid", "value", "required", "pattern", "fix"), {})}),
    "Phases": ((), (), {"Phase": (("name",), (), {})}),
    "Browser": ((), ("views", "sheets"), {}),
}
GUID = re.compile("^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$")


class StandardError(HandoverError):
    """A problem with the standards file that a person can act on; its text is shown as it is."""


def regex(text, where):
    try:
        return re.compile(text)
    except re.error as e:
        raise StandardError("%s: the pattern %s cannot be read (%s)." % (where, text, e))


def yes(node, key):
    return (node.get(key) or "").lower() in ("yes", "true", "1")


def listed(text):
    return [x.strip() for x in (text or "").split(";") if x.strip()]


def check(node, shape, where):
    needs, may, inside = shape
    for key in needs:
        if node.get(key) is None:
            raise StandardError("%s needs %s." % (where, key))
    for key in node.keys():
        if key not in needs and key not in may:
            raise StandardError("%s has an attribute these buttons do not know: %s." % (where, key))
    if node.get("fix") is not None and node.get("fix") not in FIX:
        raise StandardError("%s: fix is %s, and can be auto, ask or no." % (where, node.get("fix")))
    for child in node:
        if child.tag not in inside:
            raise StandardError("%s holds %s, which these buttons do not know." % (where, child.tag))
        check(child, inside[child.tag], "%s > %s %s" % (where, child.tag, child.get("name") or child.get("target") or child.get("number") or ""))


def number(node, key, default, where):
    try:
        return float(node.get(key, default))
    except ValueError:
        raise StandardError("%s: %s is not a number." % (where, key))


class Standard(object):
    def __init__(self, root, path=None, data=b""):
        self.root, self.path = root, path
        self.folder = os.path.dirname(os.path.abspath(path)) if path else None
        self.name, self.revision = root.get("name") or "Unnamed standard", root.get("revision") or ""
        self.hash = hashlib.sha256(data).hexdigest()
        self.validate()

    def label(self):
        return (self.name + " " + self.revision).strip()

    def section(self, name):
        return self.root.find(name)

    def items(self, name):
        s = self.section(name)
        return [] if s is None else list(s)

    def policy(self, section, node, default):
        s = self.section(section)
        return node.get("fix") or (s.get("fix") if s is not None else None) or default

    def content_path(self):
        s = self.section("Content")
        name = s.get("file") if s is not None else None
        return os.path.join(self.folder or "", name) if name else None

    def validate(self):
        if self.root.tag != ROOT:
            raise StandardError("This is not a BIMja project standards file.")
        if self.root.get("version") != "1":
            raise StandardError("This standards file has version %s; these buttons read version 1." % self.root.get("version"))
        seen = set()
        for node in self.root:
            if node.tag not in SHAPE:
                raise StandardError("The standards file has a section these buttons do not know: %s." % node.tag)
            if node.tag in seen:
                raise StandardError("The section %s is there twice." % node.tag)
            seen.add(node.tag)
            check(node, SHAPE[node.tag], node.tag)
        for p in self.items("SharedParameters"):
            where = "Shared parameter %s" % p.get("name")
            if not GUID.match(p.get("guid")):
                raise StandardError("%s: %s is not a GUID." % (where, p.get("guid")))
            if p.get("binding") not in ("instance", "type"):
                raise StandardError("%s: binding is instance or type." % where)
            if not len(p):
                raise StandardError("%s has no category." % where)
        for c in self.items("Content"):
            if c.get("kind") not in KINDS:
                raise StandardError("Content %s: these buttons do not know the kind %s." % (c.get("name"), c.get("kind")))
        for r in self.items("Names"):
            where = "Name rule for %s" % r.get("target")
            if r.get("target") not in NAMED:
                raise StandardError("%s: a rule can be for %s." % (where, ", ".join(NAMED)))
            for key in ("pattern", "ignore"):
                if r.get(key):
                    regex(r.get(key), where)
            for x in r.findall("Replace"):
                regex(x.get("find"), where)
        for u in self.items("UseTemplates"):
            regex(u.get("name") or "", "View template rule")
        for v in self.items("Values"):
            if v.get("target") not in ("ProjectInformation", "Sheet"):
                raise StandardError("Value %s: the target is ProjectInformation or Sheet." % v.get("parameter"))
            regex(v.get("pattern") or "", "Value %s" % v.get("parameter"))
        c = self.section("Coordinates")
        if c is not None:
            if c.get("source") not in ("link", "position") or (c.get("source") == "link" and not c.get("link")):
                raise StandardError("Coordinates: the source is position, or link with the name of the coordinates model.")
            for key in ("easting_m", "northing_m", "elevation_m", "angle_deg", "tolerance_mm"):
                if c.get("source") == "position" and key != "tolerance_mm" and c.get(key) is None:
                    raise StandardError("Coordinates need %s." % key)
                number(c, key, 0, "Coordinates")


def load(path):
    try:
        with io.open(path, "rb") as f:
            data = f.read()
    except (IOError, OSError) as e:
        raise StandardError("The standards file could not be opened: %s" % e)
    if b"<!DOCTYPE" in data or b"<!ENTITY" in data:
        raise StandardError("This standards file holds a DOCTYPE, which is not allowed.")
    try:
        root = ET.fromstring(data)
    except Exception as e:  # the XML error class differs between the two Pythons
        raise StandardError("The standards file is not readable as XML: %s" % e)
    return Standard(root, path, data)


def escape(text):
    for a, b in (("&", "&amp;"), ("<", "&lt;"), (">", "&gt;"), ('"', "&quot;"), ("\r", "&#13;"), ("\n", "&#10;"), ("\t", "&#9;")):
        text = text.replace(a, b)
    return text


def dump(node, indent=0):
    pad = u"  " * indent
    head = pad + u"<" + node.tag + u"".join(u' %s="%s"' % (k, escape(u"%s" % v)) for k, v in node.items() if v is not None)
    if not len(node):
        return head + u" />\n"
    return head + u">\n" + u"".join(dump(c, indent + 1) for c in node) + pad + u"</" + node.tag + u">\n"


def save(root, path):
    data = (u'<?xml version="1.0" encoding="utf-8"?>\n' + dump(root)).encode("utf-8")
    Standard(ET.fromstring(data), path, data)  # never writes a file it could not read back
    with io.open(path, "wb") as f:
        f.write(data)


# ---------- names ----------
def plan_name(rule, name):
    """What a name rule says of a name: None when it is right, otherwise (the right name or None, why there is none)."""
    if rule.get("ignore") and re.search(rule.get("ignore"), name):
        return None
    for x in rule.findall("Rename"):
        if x.get("from") == name:
            return x.get("to"), None
    pattern = rule.get("pattern")
    if pattern and re.search(pattern, name):
        return None
    new = name
    for x in rule.findall("Replace"):
        new = re.sub(x.get("find"), x.get("with"), new)
    if new == name:
        return (None, "no rule in the standard says what this name should become") if pattern else None
    if pattern and not re.search(pattern, new):
        return None, "the replacements of the standard give %s, which does not follow the pattern either" % new
    return new, None
