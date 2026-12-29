# -*- coding: utf-8 -*-
"""Runs the project standards against the simulated Revit.   python run_standards.py <api.json> <sample standard> <empty folder>"""
from __future__ import print_function
import io
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PYREVIT = os.path.join(HERE, "..", "..", "revit", "pyrevit")
sys.path[:0] = [HERE, os.path.join(PYREVIT, "Handover.extension", "lib")]
import fake_revit as fake  # noqa: E402
import fake_standards as more  # noqa: E402

if sys.platform == "cli" and os.name == "posix":  # as in run_tests.py: IronPython 2.7 on Linux answers False for every file
    import System
    os.path.exists = os.path.isfile = lambda p: System.IO.File.Exists(p) or System.IO.Directory.Exists(p)
    os.path.isdir = lambda p: System.IO.Directory.Exists(p)

more.install(sys.argv[1])
from standards import capture, checks, clarity, record as records, run, standard  # noqa: E402

if os.environ.get("HANDOVER_TRACE"):
    import traceback
    seen = run.text_of
    run.text_of = lambda e: (traceback.print_exc(), seen(e))[1]

DB, folder = fake.DB, sys.argv[3]
os.environ["APPDATA"] = folder  # the settings of whoever runs the test are left alone
G1, G2, G3, G4 = ["%s1f8b60-5a53-4c0e-8a0e-0d9b7c1e20f%s" % (a, a) for a in ("a0", "b0", "c0", "d0")]
G1, G2, G3, G4 = [g[:36] for g in (G1, G2, G3, G4)]
TEXT = "autodesk.spec:spec.string-2.0.0"


def file_with(name, xml):
    path = os.path.join(folder, name)
    with io.open(path, "wb") as f:
        f.write((u'<BimjaProjectStandard version="1" name="Test é मानक" revision="P01">' + xml + u"</BimjaProjectStandard>").encode("utf-8"))
    return path


def refused(xml, words, name="bad.xml"):
    try:
        standard.load(file_with(name, xml))
    except standard.StandardError as e:
        assert words in "%s" % e, "%s" % e
        return
    raise AssertionError("accepted: " + xml)


def by_item(rows):
    return dict((r["item"], r) for r in rows)


def named(doc, typ):
    return sorted(e.p["Name"] for e in more.els(doc, typ))


def standardise(app, doc, std, tick=True):
    issues, _ = run.check(app, doc, std)
    return run.standardise(app, doc, std, [i.id for i in issues if i.how == checks.ASK] if tick else [])


# 1. the standards file: the sample is read, mistakes are named
sample = standard.load(sys.argv[2])
assert sample.section("Names") is not None
refused(u"<Nmaes />", "Nmaes")
refused(u'<Values><Value target="Sheet" parameter="x" requird="yes" /></Values>', "requird")
refused(u'<SharedParameters><Parameter guid="1" name="x" spec="s" binding="type"><Category name="OST_Walls" /></Parameter></SharedParameters>', "not a GUID")
refused(u'<Names><Rule target="View" pattern="(" /></Names>', "cannot be read")
refused(u'<Coordinates source="link" />', "coordinates model")
with io.open(os.path.join(folder, "bomb.xml"), "wb") as f:
    f.write(b'<!DOCTYPE a [<!ENTITY b "c">]><a>&b;</a>')
try:
    standard.load(os.path.join(folder, "bomb.xml"))
    raise AssertionError("a DOCTYPE was accepted")
except standard.StandardError:
    pass

XML = u"""
<SharedParameters>
  <Parameter guid="%s" name="Zone" spec="%s" binding="instance" varies="yes"><Category name="OST_Walls" /><Category name="OST_Doors" /></Parameter>
  <Parameter guid="%s" name="Asset" spec="%s" binding="instance"><Category name="OST_Walls" /><Category name="OST_Rooms" /><Category name="OST_Lines" /></Parameter>
  <Parameter guid="%s" name="Status" spec="%s" binding="instance"><Category name="OST_Sheets" /></Parameter>
  <Parameter guid="%s" name="Maker" spec="%s" binding="type"><Category name="OST_Doors" /></Parameter>
</SharedParameters>
<Units><Unit spec="autodesk.spec.aec:length-1.0.0" unit="autodesk.unit.unit:millimeters-1.0.0" accuracy="1" /></Units>
<Content file="content.rvt">
  <Item kind="ViewTemplate" name="PLAN 100" scale="100" detail="Medium" discipline="Coordination" hidden="OST_Lines" filters="F1" />
  <Item kind="ViewTemplate" name="OLD PLAN" scale="50" detail="Fine" hidden="OST_Grids" filters="F1" />
  <Item kind="TextNoteType" name="3.5 mm" />
  <Item kind="Material" name="Not in the content file" />
</Content>
<Worksets><Workset name="Architecture" /><Workset name="Links" /></Worksets>
<Coordinates source="link" link="*PCM*.rvt" tolerance_mm="1" pin="yes" />
<Names>
  <Rule target="Family" categories="OST_Doors" pattern="^BJ_DOR_[A-Za-z0-9-]+$" example="BJ_DOR_SingleFlush"><Replace find="[ _]+" with="-" /><Replace find="^(?!BJ_DOR_)" with="BJ_DOR_" /><Rename from="M_Door!" to="BJ_DOR_Flush" /></Rule>
  <Rule target="SheetNumber" pattern="^[A-Z]-[0-9]{4}$"><Replace find="^([A-Z])([0-9]{4})$" with="\\1-\\2" /></Rule>
  <Rule target="View" pattern="^[^a-z]*$" ignore="^\\{3D\\}" />
  <Rule target="Workset"><Rename from="Workset1" to="Architecture" /></Rule>
  <Rule target="File" pattern="^BJ-[0-9]{3}$" />
</Names>
<UseTemplates><Use view_type="FloorPlan" name="PLAN" template="PLAN 100" /></UseTemplates>
<TitleBlocks><TitleBlock family="BJ A1" type="A1" replaces="Old A1" /></TitleBlocks>
<Sheets>
  <Sheet number="G-0000" name="Cover" titleblock="BJ A1 : A1" content="yes" start="yes" />
  <Sheet number="A-0101" name="Ground floor" titleblock="BJ A1 : A1" />
</Sheets>
<Values>
  <Value target="ProjectInformation" parameter="Project Number" builtin="PROJECT_NUMBER" value="P-100" />
  <Value target="ProjectInformation" parameter="Client Name" builtin="CLIENT_NAME" required="yes" />
  <Value target="Sheet" parameter="Status" value="S2" />
  <Value target="Sheet" parameter="Checked" value="x" />
</Values>
<Phases><Phase name="New Construction" /><Phase name="Demolition" /></Phases>
<Browser sheets="BJ sheets" />
""" % (G1, TEXT, G2, TEXT, G3, TEXT, G4, TEXT)


def content_file(app):
    d = app.blank("content")
    d.p["open"] = 1
    more.add(d, more.new("ParameterFilterElement"), "F1")
    more.view(d, "PLAN 100", True, hidden=("OST_Lines",), filters=("F1",))
    more.add(d, more.new("TextNoteType"), "3.5 mm")
    more.family(d, "BJ A1", "OST_TitleBlocks", ["A1"])
    s = DB.ViewSheet.Create(d, more.eid(-1))
    s.SheetNumber, s.Name = "G-0000", "Cover"
    for text in ("PROJECT TITLE", "NOTES"):
        more.add(d, more.new("TextNote", owner=s.p["Id"]), text, "OST_TextNotes")
    more.add(d, more.new("Viewport", owner=s.p["Id"]), "", "OST_GenericModel")
    d.p["open"] = 0
    d.SaveAs(os.path.join(folder, "content.rvt"), overwrite())
    return d


def overwrite():
    o = DB.SaveAsOptions()
    o.OverwriteExistingFile = True
    return o


def project(app, workshared=True, coordinates=(100.0, 200.0, 10.0, 0.3), **p):
    """A file with something wrong in every part of the standard."""
    d = app.blank("Tower", PathName="C:\\work\\Tower.rvt", IsWorkshared=workshared, **p)
    d.p["open"] = 1
    more.project_parameter(d, "Asset", TEXT, ["OST_Walls"], guid=G2)
    more.project_parameter(d, "Status", TEXT, ["OST_Sheets"])  # same name, not shared
    more.project_parameter(d, "Maker", TEXT, ["OST_Doors"], guid=G4)  # instance, should be type
    d.p["ProjectInformation"].p["params"]["Project Number"] = "old"
    for n in ("M_Door!", "Single flush", "BJ_DOR_Good", "Slide_door"):
        more.family(d, n, "OST_Doors", ["900"])
    more.family(d, "Fixed window", "OST_Windows", ["900"])
    old, odd = more.family(d, "Old A1", "OST_TitleBlocks", ["A1"], )[0], more.family(d, "Client A1", "OST_TitleBlocks", ["A1"])[0]
    for number, name, tb in (("A0101", "ground", old), ("A-0102", "First floor", odd), ("X9", "Sketch", old)):
        s = more.add(d, more.new("ViewSheet", IsTemplate=False, IsPlaceholder=False, ViewType=DB.ViewType.DrawingSheet, SheetNumber=number, texts=("Status", "Drawn By")), name)
        more.on_sheet(d, s, tb.p["Id"])
    more.view(d, "OLD PLAN", True, hidden=("OST_Lines",))
    wrong = more.view(d, "OTHER", True)
    more.view(d, "PLAN L1")
    more.view(d, "PLAN L2", ViewTemplateId=wrong.p["Id"])
    more.view(d, "working plan")
    pcm = app.blank("PCM")
    pcm.p["ActiveProjectLocation"].p["at"] = DB.ProjectPosition(*coordinates)
    more.link(d, "Site PCM R1.rvt", pcm, (12.0, -7.0, 3.0), 0.2)
    d.p["open"] = 0
    return d


# 2. the check finds each thing, says how it can be solved, and changes nothing
app = more.App()
content_file(app)
std = standard.load(file_with("test.xml", XML))
doc = project(app)
before = json.dumps(sorted((k, e.typ, e.p["Name"]) for k, e in doc.p["els"].items()))
issues, r = run.check(app, doc, std)
how = dict((i.item, i.how) for i in issues)
assert json.dumps(sorted((k, e.typ, e.p["Name"]) for k, e in doc.p["els"].items())) == before and not doc.p["undo"]
assert not [i for i in issues if i.area == "Check"], [i.data() for i in issues if i.area == "Check"]
for item, want in {"Zone": "auto", "Asset": "auto", "Maker": "by hand", "length": "auto", "PLAN 100": "auto", "OLD PLAN: scale": "auto", "OLD PLAN: categories": "auto", "OLD PLAN: filters": "by hand",
                   "TextNoteType 3.5 mm": "auto", "Workset Links": "auto", "Shared coordinates": "ask", "Coordinates model": "auto", "Family M_Door!": "auto", "Family Single flush": "auto", "Family Slide_door": "auto",
                   "Sheet number A0101": "ask", "Sheet number X9": "by hand", "View working plan": "by hand", "Workset Workset1": "auto", "File Tower": "by hand", "PLAN L1": "auto", "PLAN L2": "ask",
                   "BJ A1 : A1": "auto", "Sheet A0101 ground": "auto", "Sheet A-0102 First floor": "by hand", "Sheet G-0000 Cover": "auto", "Sheet A-0101 Ground floor": "by hand", "Project Number": "auto",
                   "Client Name": "by hand", "Sheet X9: Status": "auto", "Sheet X9: Checked": "by hand", "Phase Demolition": "by hand", "Project browser, sheets": "by hand"}.items():
    assert how.get(item) == want, (item, how.get(item), want)
assert "Family BJ_DOR_Good" not in how and "Family Fixed window" not in how
assert all(i.why for i in issues if i.how != "auto"), [i.data() for i in issues if i.how != "auto" and not i.why]

# 3. a run without ticks leaves what needs a decision; the shared parameter file of the person is put back
r = run.standardise(app, doc, std)
done, left = by_item(r["changes"]), by_item(r["open"])
assert app.SharedParametersFilename == "C:\\mine\\my parameters.txt" and app.closed == ["content"]
assert left["Shared coordinates"]["how"] == left["Sheet number A0101"]["how"] == left["PLAN L2"]["how"] == "ask"
assert "accept that rename" in left["Sheet A-0101 Ground floor"]["why"], "no second sheet is made beside one that only has the wrong number"
assert done["Material Not in the content file"]["result"].startswith("not fixed") and "no Material" in done["Material Not in the content file"]["result"]
bad = [c for c in r["changes"] if c["result"] != "fixed" and c["item"] != "Material Not in the content file"]
assert not bad, bad
zone = [e for e in more.els(doc, "SharedParameterElement") if e.p["Name"] == "Zone"][0]
assert zone.p["on"] == ("OST_Walls", "OST_Doors") and zone.p["varies"] and ("%s" % zone.p["GuidValue"]).lower() == G1
assert [e for e in more.els(doc, "SharedParameterElement") if e.p["Name"] == "Asset"][0].p["on"] == ("OST_Walls", "OST_Rooms")
assert more.info(doc)["units"]["autodesk.spec.aec:length-2.0.0"] == ("autodesk.unit.unit:millimeters-1.0.1", 1.0)
assert more.info(doc)["worksets"] == ("Architecture", "Links"), "the old workset is renamed and not doubled"
assert named(doc, "Family") == sorted(["BJ_DOR_Flush", "BJ_DOR_Single-flush", "BJ_DOR_Good", "BJ_DOR_Slide-door", "Fixed window", "Old A1", "Client A1", "BJ A1"]), named(doc, "Family")
cover = [s for s in more.els(doc, "ViewSheet") if s.SheetNumber == "G-0000"][0]
assert sorted(e.p["Name"] for e in more.els(doc, "TextNote") if e.p["owner"] == cover.p["Id"]) == ["NOTES", "PROJECT TITLE"] and not more.els(doc, "Viewport")
assert more.els(doc, "StartingViewSettings")[0].ViewId == cover.Id and cover.p["params"]["Status"] == "S2", "a new sheet gets its values in the same run"
assert any("not copied" in n for n in r["notes"])
old_plan = [v for v in more.els(doc, "ViewPlan") if v.p["Name"] == "OLD PLAN"][0]
assert old_plan.Scale == 50 and old_plan.p["hidden"] == ("OST_Grids",) and old_plan.DetailLevel is DB.ViewDetailLevel.Fine
assert doc.p["ProjectInformation"].p["params"]["Project Number"] == "P-100"

# 4. the record is in the file; a second run fixes nothing; one undo takes a run back
assert [h["standard"] for h in run.history(doc)] == [std.name] and run.history(doc)[0]["changes"] == r["changes"]
again = run.standardise(app, doc, std)
assert not [c for c in again["changes"] if c["result"] == "fixed"], again["changes"]
assert len(run.history(doc)) == 2 and len(doc.p["undo"]) == 2
more.undo(doc)
more.undo(doc)
assert json.dumps(sorted((k, e.typ, e.p["Name"]) for k, e in doc.p["els"].items())) == before and more.info(doc)["worksets"] == ("Workset1",)

# 5. with the decisions ticked: coordinates come from the PCM as it is placed, the sheet is renumbered and then recognised
r = standardise(app, doc, std)
left = by_item(r["open"])
assert "Shared coordinates" not in left and "Sheet number A0101" not in left and "PLAN L2" not in left, r["open"]
assert sorted(s.SheetNumber for s in more.els(doc, "ViewSheet")) == ["A-0101", "A-0102", "G-0000", "X9"]
assert [s.p["Name"] for s in more.els(doc, "ViewSheet") if s.SheetNumber == "A-0101"] == ["Ground floor"], "the name follows in the same run"
issues, r = run.check(app, doc, std)
assert any("Not Shared" in n and "0.0 mm" in n for n in r["notes"]), r["notes"]
assert all(c["how"] != "auto" or c["item"].startswith("Material") for c in r["open"]), r["open"]

# 6. coordinates that Revit puts wrong are undone; a PCM that is unloaded or linked twice is reported; numbers instead of a link
doc = project(app)
fake.SIM["shift"] = 0.5
r = standardise(app, doc, std)
c = by_item(r["changes"])["Shared coordinates"]
assert "the change was undone" in c["result"] and doc.ActiveProjectLocation.p["at"].EastWest == 0.0, c
fake.SIM["shift"] = 0.0
more.els(doc, "RevitLinkInstance")[0].p["linked"] = None
assert by_item(run.check(app, doc, std)[1]["open"])["Coordinates model"]["found"] == "unloaded"
more.els(doc, "RevitLinkInstance")[0].p["linked"] = app.blank("PCM")
doc.p["open"] = 1
more.link(doc, "Second PCM.rvt", app.blank("PCM"))
doc.p["open"] = 0
assert by_item(run.check(app, doc, std)[1]["open"])["Coordinates model"]["found"] == "linked 2 times"
numbers = standard.load(file_with("numbers.xml", u'<Coordinates source="position" easting_m="4000.5" northing_m="200" elevation_m="12" angle_deg="21.5" fix="auto" />'))
for sign in (1, -1):
    fake.SIM["north"], doc = sign, project(app)
    r = run.standardise(app, doc, numbers)
    assert r["changes"][0]["result"] == "fixed" and not r["open"], r
    assert abs(doc.ActiveProjectLocation.p["at"].EastWest * 0.3048 - 4000.5) < 1e-6
fake.SIM["north"] = 1

# 7. a colleague holds an element; Revit refuses one change; neither costs the others
doc = project(app)
door = [f for f in more.els(doc, "Family") if f.p["Name"] == "Single flush"][0]
door.p["held"] = "Another person"
fake.SIM["refuse"] = "3.5 mm"
r = run.standardise(app, doc, std)
c = by_item(r["changes"])
assert "held by Another person" in c["Family Single flush"]["result"] and door.p["Name"] == "Single flush", (c["Family Single flush"], door.p["Name"])
assert "Can't make" in c["TextNoteType 3.5 mm"]["result"] and c["PLAN 100"]["result"] == c["Family Slide_door"]["result"] == "fixed", c
fake.SIM["refuse"] = None

# 8. not workshared, a family, no content file, a name that is taken, "report only"
doc = project(app, workshared=False)
left = by_item(run.check(app, doc, std)[1]["open"])
assert "cannot be undone" in left["Worksets"]["why"]
less = standard.load(file_with("less.xml", u'<Content><Item kind="TextNoteType" name="z" /></Content><Names fix="no"><Rule target="Family"><Rename from="Single flush" to="Slide_door" /><Rename from="M_Door!" to="Fine" /></Rule></Names>'))
left = by_item(run.standardise(app, doc, less)["open"])
assert left["TextNoteType z"]["how"] == "by hand" and "taken already" in left["Family Single flush"]["why"] and left["Family M_Door!"]["how"] == "by hand" and "M_Door!" in named(doc, "Family")
for p, words in ((dict(IsFamilyDocument=True), "family"), (dict(IsReadOnly=True), "reading only")):
    try:
        run.standardise(app, app.blank("x", **p), std)
        raise AssertionError(words)
    except standard.StandardError as e:
        assert words in "%s" % e

# 9. from one file to another: save a good file as the standard, load it, run it on another file
good = project(app)
standardise(app, good, std)
path = os.path.join(folder, "saved.xml")
notes = capture.capture(app, good, path, u"Saved é", "P02", [s for s in more.els(good, "ViewSheet") if s.SheetNumber == "G-0000"], "Site PCM R1.rvt", std)
saved = standard.load(path)
assert saved.name == u"Saved é" and saved.content_path() == os.path.join(folder, "saved content.rvt") and saved.content_path() in app.saved
assert [len(saved.items(s)) for s in ("Sheets", "Worksets", "Names", "UseTemplates")] == [1, 2, 5, 1]
assert set(p.get("name") for p in saved.items("SharedParameters")) == set(["Zone", "Asset", "Maker"]) and any("placed views" in n for n in notes) is False
assert not [i.data() for i in run.check(app, good, saved)[0] if i.area != "Names" and i.item not in ("Client Name",) and "title block" not in i.why and "Checked" not in i.item], "a file follows the standard that was saved from it"
other = project(app)
r = standardise(app, other, saved)
assert not [c for c in r["changes"] if c["result"] != "fixed"], r["changes"]
assert "G-0000" in [s.SheetNumber for s in more.els(other, "ViewSheet")] and "PLAN 100" in named(other, "ViewPlan")

# 10. the record files: any script, never overwritten, safe in Excel
out = os.path.join(folder, "records")
r["changes"][0]["item"] = u"=1+1 कक्ष"
one, two = records.write(r, out), records.write(r, out)
assert one != two and len(records.read_folder(out)) == 1 and records.read_folder(out)[0]["changes"][0]["item"] == u"=1+1 कक्ष"
with io.open(one[:-5] + ".csv", "rb") as f:
    assert u"\"'=1+1 कक्ष\"" in f.read().decode("utf-8-sig")

# 11. Clarity: its script runs with nothing on the screen, checks by default, fixes only a live model, and lets an error through
with io.open(os.path.join(PYREVIT, "clarity", "BIMja Project Standards.py"), "rb") as f:
    script = compile(f.read(), "clarity", "exec")


def through_clarity(doc, **env):
    ui = type("UI", (), {})()
    ui.ActiveUIDocument, ui.Application = None, app
    app.Documents = [doc]
    old = dict(os.environ)
    os.environ.update(BIMjaFolder=os.path.join(PYREVIT, "Handover.extension"), CLARITYTASKID="77", BIMjaRecords=os.path.join(folder, "clarity"), **env)
    try:
        exec(script, {"__revit__": ui, "__name__": "clarity"})
    finally:
        for k in ("BIMjaStandard", "BIMjaMode", "BIMjaRecords", "BIMjaFolder", "CLARITYTASKID"):
            os.environ.pop(k, None)
        os.environ.update(old)
        app.Documents = []
    return records.read_folder(os.path.join(folder, "clarity"))[0]


doc = project(app)
r = through_clarity(doc, BIMjaStandard=std.path)
assert r["mode"] == "check" and r["clarity_task"] == "77" and not doc.p["undo"]
doc = project(app, IsDetached=True)
assert "Live Model Update" in through_clarity(doc, BIMjaStandard=std.path, BIMjaMode="Fix")["notes"][-1] and not doc.p["undo"]
doc = project(app)
r = through_clarity(doc, BIMjaStandard=std.path, BIMjaMode="Fix")
assert r["mode"] == "run" and records.summary(r)["fixed"] > 20 and "Shared coordinates" in by_item(r["open"]), "what needs a decision is left alone"
try:
    through_clarity(doc)
    raise AssertionError("ran without a standard")
except standard.StandardError as e:
    assert "BIMjaStandard" in "%s" % e

# 12. the call that starts a Clarity task: complete address only, and the token never in a message
calls = []
assert clarity.launch({"url": "https://clarity.example/REST/Task/12"}, "secret", lambda *a: calls.append(a) or "ok") == "ok"
assert calls[0][0].endswith("/12") and calls[0][1]["Authorization"] == "Bearer secret"


def broken(*a):
    raise IOError("401 for secret")


for cfg, token, send, words in (({"url": "https://x/REST/Task/{id}"}, "t", None, "number filled in"), ({"url": "https://x/1"}, "", None, "token"), ({"url": "https://x/1"}, "secret", broken, "401 for ***")):
    try:
        clarity.launch(cfg, token, send)
        raise AssertionError(words)
    except standard.StandardError as e:
        assert words in "%s" % e and "secret" not in "%s" % e, "%s" % e

# 13. every button, with the windows answered: load, check, run with a tick, records, save, and the Clarity start
PANEL = os.path.join(PYREVIT, "Handover.extension", "BIMja.tab", "Project Standards.panel")
os.environ["APPDATA"] = os.path.join(folder, "appdata")
os.environ["HOME"] = os.environ["USERPROFILE"] = folder
win = more.Windows(app)


def press(name, doc, *answers):
    win.revit.doc, win.answers, win.said, win.tables = doc, list(answers), [], []
    with io.open(os.path.join(PANEL, *(name.split("/")[:-1] + [name.split("/")[-1] + ".pushbutton", "script.py"])), "rb") as f:
        exec(compile(f.read(), name, "exec"), {"__name__": "__main__"})
    assert not win.answers, (name, win.answers)
    return "\n".join(win.said)


doc = project(app)
assert u"Test é मानक" in press("Project standards.pulldown/Load", None, std.path) and records.settings()["standard"] == std.path
assert "To do by hand" in press("Check", doc) and not doc.p["undo"]
assert press("Run", doc, False) and not doc.p["undo"], "closing the window changes nothing"
press("Run", doc, "Only show")
assert not doc.p["undo"]
said = press("Run", doc, "Choose from", ["Sheet number A0101"])
assert "takes the whole run back" in said and len(doc.p["undo"]) == 1 and any("A0101" in n for n in win.selected[-1])
assert "A-0101" in [s.SheetNumber for s in more.els(doc, "ViewSheet")] and by_item(run.check(app, doc, std)[1]["open"])["Shared coordinates"]["how"] == "ask"
press("Project standards.pulldown/Records", doc, "Runs in")
press("Project standards.pulldown/Records", None, "Every file", records.default_folder())
assert len(win.tables[0]) == 1
mine = os.path.join(folder, "from a button.xml")
assert "is saved" in press("Project standards.pulldown/Save", doc, False, mine, "Mine", "P01", ["G-0000"], True, ["PCM"]) and standard.load(mine).name == "Mine"
assert "is saved" in press("Project standards.pulldown/Save", doc, True, mine, "Mine", "P02", [], False)
started = []
clarity.post, clarity.launch.__defaults__ = None, (lambda *a: started.append(a) or "accepted",)
assert "accepted" in press("All files", None, "http://clarity.example/REST/Task/12", "secret", True) and "secret" not in json.dumps(records.settings()) and "not encrypted" in "\n".join(win.said)
press("All files", None, False)
press("All files", None, "Use it", "secret", False)
assert len(started) == 1
print("%d kinds of finding" % len(how))
