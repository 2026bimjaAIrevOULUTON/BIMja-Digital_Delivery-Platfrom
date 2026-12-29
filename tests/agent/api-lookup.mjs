// The offline lookup of the Revit API: names that exist, names chat assistants invent, versions, search, and scripts read without compiling them.
//   node tests/agent/api-lookup.mjs
import { spawnSync } from "node:child_process"; import { mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs"; import { tmpdir } from "node:os"; import { join } from "node:path"; import { fileURLToPath } from "node:url";
const at = performance.now(), api = await import("../../agent/plugin/skills/revit/scripts/api.mjs"), loaded = performance.now() - at; const { BUILDS, EARLIER, INVENTED, TASKS, exact, find, names, type, versionsOf } = api;
let bad = 0; const is = (what, ok, seen) => { console.log(`  ${ok ? "ok " : "BAD"} ${what}${ok || seen === undefined ? "" : `\n      ${JSON.stringify(seen)?.slice(0, 1200)}`}`); if (!ok) bad++; };
const FILE = fileURLToPath(new URL("../../agent/plugin/skills/revit/knowledge/api.txt", import.meta.url)), TOOL = fileURLToPath(new URL("../../agent/plugin/skills/revit/scripts/api.mjs", import.meta.url)), text = readFileSync(FILE, "utf8");

console.log("the file");
is(`it is under 5 MB (${(statSync(FILE).size / 1e6).toFixed(2)} MB) and says what it is`, statSync(FILE).size < 5e6 && /reference assemblies/.test(text.slice(0, 600)), text.slice(0, 300));
is("it holds every update of three years", ["2025.0", "2025.1", "2025.2", "2025.3", "2025.4", "2026.0", "2026.1", "2026.2", "2026.3", "2026.4", "2027.0", "2027.1", "2027.2", "2027.3", "2027.4"].every((u) => BUILDS.some((b) => b.startsWith(`${u}.`))), BUILDS);
is(`it loads in under 0.3 s (${Math.round(loaded)} ms)`, loaded < 300);
is("no sentence of Autodesk's documentation came along", !/\bdeprecated\b|may be removed|Please use|This (method|property|class)/i.test(text.slice(text.indexOf("\n\n# "))));

console.log("exact names");
const state = (n, o) => exact(n, o).state, has = (n, o) => { const a = exact(n, o); return a.state === "FOUND" ? a : null; };
is("Wall.Create with all five overloads", has("Wall.Create")?.entries.length === 5 && has("Wall.Create").entries.every((e) => e.kind === "static method" && e.versions === ""), exact("Wall.Create"));
is("a full name, a type, an enum value", ["Autodesk.Revit.DB.Wall", "DB.Wall", "BuiltInParameter.SHEET_NUMBER", "Autodesk.Revit.DB.BuiltInCategory.OST_Walls", "SpecTypeId.String.Text", "UnitTypeId.Millimeters", "BuiltInFailures.OverlapFailures.WallsOverlap"].every(has));
is("the wrong letter size is put right", has("ViewSheet.create")?.name === "ViewSheet.Create" && /ViewSheet\.Create/.test(exact("ViewSheet.create").say), exact("ViewSheet.create"));
is("doc.Create.NewDetailCurve, declared at a base", has("doc.Create.NewDetailCurve")?.entries[0].of === "Creation.ItemFactoryBase" && /declared in Creation\.ItemFactoryBase/.test(exact("doc.Create.NewDetailCurve").say), exact("doc.Create.NewDetailCurve"));
is("inherited: Wall.Name and FamilyInstance.LookupParameter are Element's", has("Wall.Name")?.entries[0].of === "DB.Element" && has("FamilyInstance.LookupParameter")?.entries[0].of === "DB.Element");
is("a property with an index, as C# and as Python say it", has("Element.get_Parameter")?.entries.length === 3 && has("Element.Parameter")?.entries.length === 3 && /get_Parameter\(BuiltInParameter\)/.test(String(exact("Wall.Parameter"))) && has("Element.get_Geometry") && has("View.get_BoundingBox"), exact("Element.get_Parameter"));
is("the usual variables", has("uidoc.ActiveView")?.entries[0].of === "UI.UIDocument" && has("doc.FamilyManager.AddParameter") && has("app.VersionNumber") && has("uiapp.ActiveUIDocument.Document.Title") && has("commandData.Application.ActiveUIDocument"));
is("the user interface", has("UIDocument.ActiveView")?.entries[0].text.endsWith("get set") && ["PostableCommand.Door", "TaskDialog.Show", "UIApplication.PostCommand", "Selection.PickObject", "RibbonPanel.AddItem", "Application.DocumentOpened", "UIApplication.Idling"].every(has));
is("a generic method, an operator's type, an event, out and optional", /Get<FieldType>\(/.test(exact("Entity.Get").entries[0].text) && has("Application.DocumentChanged").entries[0].kind === "event" && /out ElementId/.test(exact("ElementId.TryParse").entries[0].text));
is("constructors", has("Transaction.new")?.entries.every((e) => e.kind === "constructor") && /No public constructor.*ViewSheet\.Create/.test(type("ViewSheet").note));
is("of .NET, pyRevit and Dynamo", ["System.Math", "List<ElementId>", "pyrevit.forms", "DocumentManager.Instance", "UnwrapElement", "Wall.GetType", "FilteredElementCollector.Where", "TransactionManager.Instance"].every((n) => state(n) === "OUTSIDE"), ["System.Math", "List<ElementId>", "pyrevit.forms", "DocumentManager.Instance", "UnwrapElement", "Wall.GetType", "FilteredElementCollector.Where", "TransactionManager.Instance"].map((n) => [n, state(n)]));
is("a member without its type is found with its types", has("NewDetailCurve")?.entries[0].name === "Creation.ItemFactoryBase.NewDetailCurve" && /Name the type/.test(exact("SHEET_NUMBER").say));

console.log("versions");
const v = (n) => exact(n).entries.map((e) => e.versions).join(" | ");
is("AnnotationLabel is there from 2027 on, and its Create is not public", v("AnnotationLabel") === "2027+" && state("AnnotationLabel.Create") === "NOT_IN_API", v("AnnotationLabel"));
is("ElementId.IntegerValue is obsolete and gone after 2025, with Value named", state("ElementId.IntegerValue") === "OBSOLETE" && /^to 2025/.test(v("ElementId.IntegerValue")) && exact("ElementId.IntegerValue").instead[0] === "ElementId.Value" && state("ElementId.IntegerValue", { version: 2026 }) === "OTHER_VERSION", exact("ElementId.IntegerValue"));
is("Wall.AddAttachment came with update 2025.2 and stayed", v("Wall.AddAttachment") === "2025.2+" && state("Wall.AddAttachment", { version: "2025.1" }) === "OTHER_VERSION" && state("Wall.AddAttachment", { version: "2025.2" }) === "FOUND" && /Not in every update of 2025/.test(exact("Wall.AddAttachment", { version: "2025" }).say), exact("Wall.AddAttachment", { version: "2025" }));
is("versionsOf says it by year", JSON.stringify(versionsOf(exact("Wall.AddAttachment").entries[0]).years) === '{"2025":"part","2026":"all","2027":"all"}' && versionsOf("Wall.Create").builds.length === BUILDS.length && versionsOf("p IntegerValue : int get @to 2025; obsolete -> ElementId.Value").years[2026] === "none", versionsOf(exact("Wall.AddAttachment").entries[0]));
is("a member of a type that came later came later too", versionsOf(exact("AnnotationLabel.UseNonBreakingSpaces").entries[0]).years[2026] === "none", versionsOf(exact("AnnotationLabel.UseNonBreakingSpaces").entries[0]));
is("ParameterType is gone since before 2025, and that is said", state("ParameterType") === "NOT_IN_API" && exact("ParameterType").near[0] === "SpecTypeId" && /before 2025/.test(exact("ParameterType").say) && ["DisplayUnitType", "UnitType", "BuiltInParameterGroup"].every((n) => state(n) === "NOT_IN_API"), exact("ParameterType"));
is("Curve.Intersect: the old overload goes after 2026, the new one is there from 2026 on", exact("Curve.Intersect").state === "FOUND" && exact("Curve.Intersect").entries.some((e) => e.versions.startsWith("to 2026; obsolete 2026")) && exact("Curve.Intersect").entries.some((e) => e.versions === "2026+"), exact("Curve.Intersect"));
is("a version that is not in the file is refused", (() => { try { exact("Wall", { version: 2023 }); } catch (e) { return /No Revit 2023/.test(e.message); } })());

console.log("invented names");
const MADE_UP = `ViewSheet.AddView ViewSheet.PlaceView ViewSheet.AddViewport ViewSheet.SetTitleBlock ViewSheet.New Document.CreateSheet Document.CreateWall Document.StartTransaction Document.GetElementById Document.GetElementsByCategory Document.ExportPDF Document.SetActiveView Document.PlaceFamilyInstance Document.GetAllSheets Document.Selection
Wall.SetHeight Wall.Height Wall.Length Wall.SetBaseOffset Wall.GetLayers Wall.Split Floor.SetThickness Floor.CreateFromRoom Room.Create Room.GetArea Room.GetDoors Door.Create Window.Create DoorInstance FamilyInstance.SetParameter FamilyInstance.Create FamilyInstance.PlaceOnHost FamilyInstance.SetHeight FamilySymbol.Load Family.GetSymbols Element.SetParameter Element.GetParameterValue Element.GetParameterByName Element.SetName Element.Move Element.Delete Element.Rotate
Parameter.SetValue Parameter.GetValue Parameter.Value View.SetScale View.HideElement View.SetElementColor View.SetCropBox View.AddTag View.ZoomToFit Viewport.Rotate Viewport.SetPosition ViewSchedule.Create ViewSchedule.AddField ViewSchedule.AddColumn ViewSchedule.SetTitle ViewPlan.CreateFloorPlan UIDocument.SetActiveView UIDocument.Refresh UIDocument.GetSelectedElements Selection.GetSelectedElements Selection.Clear FilteredElementCollector.OfFamily FilteredElementCollector.OfName FilteredElementCollector.ByCategory
Transaction.Execute Transaction.Cancel TextNote.SetText IndependentTag.CreateTag Dimension.CreateLinear Grid.SetName Level.SetElevation FamilyManager.SetParameterValue FamilyManager.AddLabel TextElement.SetLabelParameter AnnotationLabel.AddParameter UnitUtils.ConvertToFeet XYZ.Distance Line.Create Curve.GetStartPoint Material.SetColor TitleBlock.Create SheetFactory SheetManager WallBuilder ViewSheetCreator RevitApplication DB.Sheet BuiltInParameter.WALL_HEIGHT BuiltInParameter.SHEET_TITLE BuiltInParameter.DOOR_MARK BuiltInCategory.OST_Sheet BuiltInCategory.OST_Door SpecTypeId.Millimeters UnitTypeId.Foot`.split(/\s+/);
const found = MADE_UP.filter((n) => state(n) !== "NOT_IN_API"); is(`${MADE_UP.length} invented names are all answered NOT_IN_API`, MADE_UP.length >= 40 && !found.length, found.map((n) => String(exact(n))));
is("none of them stands in the file", MADE_UP.every((n) => { const [a, b] = n.replace(/^DB\./, "").split("."); const l = text.split(`.${a} `).slice(1).map((x) => x.slice(0, x.indexOf("\n# "))); return b ? !l.some((x) => new RegExp(`^(?:[cmspief]|sp) ${b}\\b|^v (?:.* )?${b}(?: |$)`, "m").test(x)) : !new RegExp(`^# (?:DB|UI)\\.${a}\\b`, "m").test(text); }));
is("a near name is called a different thing, and is real", MADE_UP.every((n) => { const a = exact(n); return !a.entries.length && a.near.every((x) => ["FOUND", "OBSOLETE"].includes(state(x))); }) && /each a different thing/.test(String(exact("ViewSheet.AddView"))), MADE_UP.map((n) => exact(n)).filter((a) => a.near.some((x) => !["FOUND", "OBSOLETE"].includes(state(x)))).map((a) => [a.name, a.near]));
is("ViewSheet.AddView leads to Viewport.Create, Wall.SetHeight to the height parameter", exact("ViewSheet.AddView").near[0] === "Viewport.Create" && exact("Wall.SetHeight").near[0] === "BuiltInParameter.WALL_USER_HEIGHT_PARAM");
const real = (n) => ["FOUND", "OBSOLETE"].includes(state(n)), wrongKey = Object.keys(INVENTED).filter((n) => state(n) !== "NOT_IN_API"), wrongWay = Object.entries(INVENTED).filter(([, n]) => !real(n));
is(`the table of invented names (${Object.keys(INVENTED).length}): none exists, each way does`, !wrongKey.length && !wrongWay.length, { wrongKey, wrongWay }); is(`the table of names gone before 2025 (${Object.keys(EARLIER).length}): none is there, each way is`, Object.entries(EARLIER).every(([a, b]) => state(a) === "NOT_IN_API" && real(b)), Object.entries(EARLIER).filter(([a, b]) => state(a) !== "NOT_IN_API" || !real(b))); is(`every name in the table of tasks (${TASKS.length}) exists`, TASKS.every((t) => t.names.every(real)), TASKS.flatMap((t) => t.names.filter((n) => !real(n))));

console.log("search");
const first = (q, n = 1, o) => find(q, { limit: n, ...o }).map((e) => e.name), ASK = { "create a sheet": "ViewSheet.Create", "rotate view on sheet": "Viewport.Rotation", "place a view on a sheet": "Viewport.Create", "place a door in a wall": "Creation.ItemFactoryBase.NewFamilyInstance", "change wall type": "Wall.WallType", "color elements in a view": "View.SetElementOverrides", "get the selected elements": "Selection.GetElementIds", "convert mm to feet": "UnitUtils.ConvertToInternalUnits", newdetailcurve: "Creation.ItemFactoryBase.NewDetailCurve", ViewSheet: "DB.ViewSheet", SHEET_NUMBER: "BuiltInParameter.SHEET_NUMBER", "crop box": "View.CropBox", "viewport label offset": "Viewport.LabelOffset", "wall attachment": "Wall.AddAttachment", "curtain grid line add": "CurtainGrid.AddGridLine", "stairs path create": "StairsPath.Create" };
for (const [q, n] of Object.entries(ASK)) is(`${q}: ${n}`, first(q, 3).includes(n), first(q, 5)); is("export pdf", first("export to pdf", 3).includes("Document.Export")); is("a version leaves out what it lacks", !first("AnnotationLabel", 5, { version: 2026 }).includes("DB.AnnotationLabel") && first("AnnotationLabel", 1)[0] === "DB.AnnotationLabel"); is("nothing for nonsense", find("qwxz").length === 0);
const t = type("ViewSheet"); is("a type, in groups, with what it inherits", t.groups["static method"].some((e) => e.name === "ViewSheet.Create") && t.from.View.includes("Scale") && t.from.Element.includes("LookupParameter") && String(t).length < 20000, t.groups); is("a long type is cut, and says so", /Not shown: \d+ more enum value/.test(type("BuiltInParameter").note), type("BuiltInParameter").note);

// ------------------------------------------------------------------ scripts
const GOOD = [
["a command that makes a sheet with a view", "cs", `using System; using System.Linq; using Autodesk.Revit.Attributes; using Autodesk.Revit.DB; using Autodesk.Revit.UI;
namespace Own { [Transaction(TransactionMode.Manual)] public class SheetCommand : IExternalCommand {
  public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) {
    UIDocument uidoc = commandData.Application.ActiveUIDocument; Document doc = uidoc.Document;
    var block = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType().Cast<FamilySymbol>().FirstOrDefault(x => x.FamilyName == "A1");
    if (block == null) { message = "No title block"; return Result.Failed; }
    using (var t = new Transaction(doc, "Sheet")) { t.Start(); if (!block.IsActive) block.Activate();
      ViewSheet sheet = ViewSheet.Create(doc, block.Id); sheet.SheetNumber = "A-101"; sheet.Name = "Plan";
      if (Viewport.CanAddViewToSheet(doc, sheet.Id, doc.ActiveView.Id)) { var port = Viewport.Create(doc, sheet.Id, doc.ActiveView.Id, new XYZ(1, 0.8, 0)); port.Rotation = ViewportRotation.Clockwise; var o = port.GetBoxOutline(); port.SetBoxCenter((o.MaximumPoint + o.MinimumPoint) / 2); }
      t.Commit(); }
    TaskDialog.Show("Done", $"Sheet {doc.Title}: {uidoc.Selection.GetElementIds().Count}"); return Result.Succeeded; } } }`],
["walls from lines", "cs", `Level level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).First();
double h = UnitUtils.ConvertToInternalUnits(3000, UnitTypeId.Millimeters); var pts = new List<XYZ> { XYZ.Zero, new XYZ(20, 0, 0), new XYZ(20, 10, 0) };
for (int i = 0; i + 1 < pts.Count; i++) { Wall w = Wall.Create(doc, Line.CreateBound(pts[i], pts[i + 1]), level.Id, false); w.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM).Set(h); var c = (w.Location as LocationCurve)?.Curve; double len = c!.Length; XYZ mid = c.Evaluate(0.5, true), n = w.Orientation.Normalize(); double d = mid.DistanceTo(pts[0]) + n.DotProduct(XYZ.BasisX); }`],
["doors through patterns, casts and a dictionary", "cs", `using System.Collections.Generic; using System.Linq; using Autodesk.Revit.DB;
class Doors { readonly Document _doc; public Doors(Document doc) { _doc = doc; }
  Dictionary<ElementId, List<FamilyInstance>> ByLevel() { var r = new Dictionary<ElementId, List<FamilyInstance>>();
    foreach (Element e in new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType()) { if (e is not FamilyInstance fi || fi.Host is not Wall wall) continue; if (!r.TryGetValue(fi.LevelId, out var list)) r[fi.LevelId] = list = new List<FamilyInstance>(); list.Add(fi); var width = wall.Width + fi.Symbol.Family.Name.Length; }
    foreach (var pair in r) { var level = (Level)_doc.GetElement(pair.Key); foreach (var door in pair.Value) door.LookupParameter("Mark")?.Set(level.Name + door.HandOrientation.X); } return r; } }`],
["geometry", "cs", `var opt = new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false }; double volume = 0;
foreach (GeometryObject g in element.get_Geometry(opt)) { switch (g) { case Solid s when s.Volume > 0: volume += s.Volume; foreach (Face f in s.Faces) if (f is PlanarFace p && p.FaceNormal.IsAlmostEqualTo(XYZ.BasisZ)) { var m = f.Triangulate(); for (int i = 0; i < m.NumTriangles; i++) { var t = m.get_Triangle(i); XYZ a = t.get_Vertex(0); } } break; case GeometryInstance gi: foreach (var x in gi.GetInstanceGeometry()) if (x is Solid q) volume += q.Volume; break; } }`],
["a schedule and a filter", "cs", `ViewSchedule vs = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Rooms)); ScheduleDefinition def = vs.Definition;
foreach (SchedulableField sf in def.GetSchedulableFields()) if (sf.GetName(doc) == "Number") { ScheduleField f = def.AddField(sf); def.AddSortGroupField(new ScheduleSortGroupField(f.FieldId)); f.ColumnHeading = "No."; }
var rule = ParameterFilterRuleFactory.CreateEqualsRule(new ElementId(BuiltInParameter.ALL_MODEL_MARK), "X"); var filter = ParameterFilterElement.Create(doc, "Marked", new List<ElementId> { new ElementId(BuiltInCategory.OST_Doors) }, new ElementParameterFilter(rule));
doc.ActiveView.AddFilter(filter.Id); var ogs = new OverrideGraphicSettings().SetProjectionLineColor(new Color(255, 0, 0)).SetHalftone(false); doc.ActiveView.SetFilterOverrides(filter.Id, ogs); var body = vs.GetTableData().GetSectionData(SectionType.Body); int rows = body.NumberOfRows;`],
["names Revit shares with windows", "cs", `using System.Windows.Forms; using System.Drawing; using Autodesk.Revit.DB; using Autodesk.Revit.UI; using RColor = Autodesk.Revit.DB.Color; using RView = Autodesk.Revit.DB.View;
public class Own : Form { readonly RView view; Button ok = new Button { Text = "OK", Width = 80 }; ComboBox box = new ComboBox(); public Own(RView v) { view = v; Controls.Add(ok); box.Items.Add("a"); box.DropDownStyle = ComboBoxStyle.DropDownList; BackColor = Color.FromArgb(1, 2, 3); var c = new RColor(1, 2, 3); int r = c.Red; view.Scale = 50; ok.Location = new Point(3, 4); } }`],
["an updater, events and an external event", "cs", `using Autodesk.Revit.ApplicationServices; using Autodesk.Revit.DB; using Autodesk.Revit.DB.Events; using Autodesk.Revit.UI; using Autodesk.Revit.UI.Events;
public class App : IExternalApplication, IExternalEventHandler { ExternalEvent ev; public Result OnStartup(UIControlledApplication a) { ev = ExternalEvent.Create(this); a.ControlledApplication.DocumentChanged += OnChanged; a.Idling += (s, e) => { if (s is UIApplication ui) ui.ActiveUIDocument?.RefreshActiveView(); e.SetRaiseWithoutDelay(); };
    RibbonPanel panel = a.CreateRibbonPanel("Own"); if (panel.AddItem(new PushButtonData("a", "A", GetType().Assembly.Location, "Own.Cmd")) is PushButton b) { b.ToolTip = "x"; b.LongDescription = "y"; } return Result.Succeeded; }
  void OnChanged(object sender, DocumentChangedEventArgs e) { foreach (var id in e.GetAddedElementIds()) { var name = e.GetDocument().GetElement(id)?.Name; } ev.Raise(); }
  public Result OnShutdown(UIControlledApplication a) => Result.Succeeded; public void Execute(UIApplication app) { var doc = app.ActiveUIDocument.Document; } public string GetName() => "Own"; }`],
["the family editor", "cs", `if (!doc.IsFamilyDocument) throw new InvalidOperationException("Open a family"); FamilyManager fm = doc.FamilyManager; FamilyParameter p = fm.get_Parameter("Width") ?? fm.AddParameter("Width", GroupTypeId.Geometry, SpecTypeId.Length, false);
foreach (FamilyType ft in fm.Types) { fm.CurrentType = ft; fm.Set(p, 2.5); } var plane = SketchPlane.Create(doc, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero)); var ca = new CurveArray(); ca.Append(Line.CreateBound(XYZ.Zero, XYZ.BasisX)); var caa = new CurveArrArray(); caa.Append(ca);
Extrusion e = doc.FamilyCreate.NewExtrusion(true, caa, plane, 1.0); e.EndOffset = 2; Dimension dim = doc.FamilyCreate.NewLinearDimension(doc.ActiveView, Line.CreateUnbound(XYZ.Zero, XYZ.BasisX), new ReferenceArray()); dim.FamilyLabel = p;`],
["pyRevit: number the doors", "py", `# -*- coding: utf-8 -*-
from pyrevit import revit, DB, UI, forms, script
from System.Collections.Generic import List
doc = revit.doc
uidoc = revit.uidoc
output = script.get_output()
doors = DB.FilteredElementCollector(doc).OfCategory(DB.BuiltInCategory.OST_Doors).WhereElementIsNotElementType().ToElements()
picked = [d for d in doors if d.FromRoom[doc.GetElement(d.CreatedPhaseId)] is None and d.Symbol.FamilyName != "X"]
with revit.Transaction("Number doors"):
    for i, door in enumerate(sorted(doors, key=lambda d: d.Location.Point.X)):
        p = door.get_Parameter(DB.BuiltInParameter.ALL_MODEL_MARK) or door.LookupParameter("Mark")
        if p and not p.IsReadOnly:
            p.Set("D{0:03}".format(i + 1))
        output.print_md("**{}**".format(output.linkify(door.Id)))
ids = List[DB.ElementId]([d.Id for d in picked])
uidoc.Selection.SetElementIds(ids)
forms.alert("Done", title=doc.Title)
`],
["pyRevit: things that change what they are", "py", `from Autodesk.Revit.DB import FilteredElementCollector, Wall, Floor, Element, BuiltInParameter, Transaction, ViewSheet, ElementId, WallType
from Autodesk.Revit.DB.Architecture import Room
doc = __revit__.ActiveUIDocument.Document
def first(cls):
    return FilteredElementCollector(doc).OfClass(cls).FirstElement()
thing = first(Wall)
if thing is None:
    thing = FilteredElementCollector(doc).OfClass(Floor).FirstElement()
else:
    thing = FilteredElementCollector(doc).OfClass(ViewSheet).FirstElement()
print(thing.SheetNumber if isinstance(thing, ViewSheet) else thing.GetSlabShapeEditor())
sheet = None
for s in FilteredElementCollector(doc).OfClass(ViewSheet):
    if s.SheetNumber == "A-1":
        sheet = s
if sheet:
    for vid in sheet.GetAllPlacedViews():
        v = doc.GetElement(vid)
        print(v.Scale, v.GenLevel)
for wt in FilteredElementCollector(doc).OfClass(WallType):
    print(Element.Name.GetValue(wt), wt.Kind.ToString(), wt.GetCompoundStructure().LayerCount)
t = Transaction(doc, "x"); t.Start()
for w in FilteredElementCollector(doc).OfClass(Wall).WhereElementIsNotElementType():
    curve = w.Location.Curve
    w.Parameter[BuiltInParameter.WALL_BASE_OFFSET].Set(curve.GetEndPoint(0).Z)
t.Commit()
`],
["Dynamo", "py", `import clr
clr.AddReference('ProtoGeometry')
from Autodesk.DesignScript.Geometry import *
clr.AddReference('RevitAPI')
from Autodesk.Revit.DB import *
import Autodesk
clr.AddReference('RevitServices')
from RevitServices.Persistence import DocumentManager
from RevitServices.Transactions import TransactionManager
clr.AddReference('RevitNodes')
import Revit
clr.ImportExtensions(Revit.Elements)
clr.ImportExtensions(Revit.GeometryConversion)
doc = DocumentManager.Instance.CurrentDBDocument
uidoc = DocumentManager.Instance.CurrentUIApplication.ActiveUIDocument
walls = [UnwrapElement(w) for w in IN[0]]
p = Point.ByCoordinates(1, 2, 3)
line = Line.ByStartPointEndPoint(p, Point.ByCoordinates(4, 5, 6))
TransactionManager.Instance.EnsureInTransaction(doc)
out = []
for w in walls:
    new = Wall.Create(doc, line.ToRevitType(), w.WallType.Id, w.LevelId, 10.0, 0.0, False, False)
    out.append(new.ToDSType(False))
view = ViewDrafting.Create(doc, next(v.Id for v in FilteredElementCollector(doc).OfClass(ViewFamilyType) if v.ViewFamily == ViewFamily.Drafting))
TransactionManager.Instance.TransactionTaskDone()
OUT = out, view.Name
`],
["Python with interfaces and .NET", "py", `import Autodesk.Revit.DB as DB
import Autodesk.Revit.UI.Selection as Sel
from Autodesk.Revit.Exceptions import OperationCanceledException
import System
class OnlyWalls(Sel.ISelectionFilter):
    def AllowElement(self, e):
        return isinstance(e, DB.Wall) and e.WallType.Kind == DB.WallKind.Basic
    def AllowReference(self, ref, pt):
        return False
try:
    refs = uidoc.Selection.PickObjects(Sel.ObjectType.Element, OnlyWalls(), "Pick walls")
    total = sum(DB.UnitUtils.ConvertFromInternalUnits(doc.GetElement(r).get_Parameter(DB.BuiltInParameter.HOST_AREA_COMPUTED).AsDouble(), DB.UnitTypeId.SquareMeters) for r in refs)
    print(System.Math.Round(total, 2), uidoc.ActiveView.Name)
except OperationCanceledException as ex:
    print(ex.Message)
opts = DB.PDFExportOptions()
opts.FileName = "set"; opts.Combine = True
doc.Export("C:/out", System.Collections.Generic.List[DB.ElementId]([doc.ActiveView.Id]), opts)
`],
["rooms with query syntax", "cs", `using System.Linq; using Autodesk.Revit.DB; using Autodesk.Revit.DB.Architecture;
static class Rooms { public static double Total(this Document d) { var l = from r in new FilteredElementCollector(d).OfClass(typeof(SpatialElement)).OfType<Room>() where r.Area > 0 orderby r.Number select new { r.Number, r.Area }; return l.Sum(x => x.Area); }
  public static void Tell(Document d, StringBuilder b) { foreach (Room r in new FilteredElementCollector(d).OfCategory(BuiltInCategory.OST_Rooms).Cast<Room>()) { var loops = r.GetBoundarySegments(new SpatialElementBoundaryOptions()); foreach (var loop in loops) foreach (var seg in loop) b.Append(seg.GetCurve().Length).Append(seg.ElementId.Value); var at = (LocationPoint)r.Location; b.AppendLine(at.Point.ToString() + d.Total()); } } }`],
["links, families and options of one's own", "cs", `class LoadOpts : IFamilyLoadOptions { public bool OnFamilyFound(bool inUse, out bool over) { over = true; return true; } public bool OnSharedFamilyFound(Family f, bool inUse, out FamilySource source, out bool over) { source = FamilySource.Family; over = true; return true; } }
Family fam = null; if (doc.LoadFamily(path, new LoadOpts(), out fam)) foreach (ElementId id in fam.GetFamilySymbolIds()) { var fs = doc.GetElement(id) as FamilySymbol; string n = fs?.Name ?? "?"; }
foreach (RevitLinkInstance li in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance))) { Document ld = li.GetLinkDocument(); if (ld is null) continue; Transform tr = li.GetTotalTransform(); var ids = new FilteredElementCollector(ld).WhereElementIsNotElementType().ToElementIds(); XYZ o = tr.OfPoint(XYZ.Zero); var bb = li.get_BoundingBox(null); double w = (bb.Max - bb.Min).GetLength() + bb.Max.X; }`],
["MEP and several things at once", "cs", `using Autodesk.Revit.DB; using Autodesk.Revit.DB.Mechanical; using Autodesk.Revit.DB.Plumbing; using System.Linq; using System.Collections.Generic;
class Mep { static IEnumerable<Connector> Open(MEPCurve c) { foreach (Connector k in c.ConnectorManager.Connectors) if (!k.IsConnected && k.ConnectorType == ConnectorType.End) yield return k; }
 void Run(Document doc, ElementId sys, ElementId type, Level l) { Duct a = Duct.Create(doc, sys, type, l.Id, XYZ.Zero, new XYZ(10, 0, 9)); a.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM).Set(1.0); var b = Pipe.Create(doc, sys, type, l.Id, XYZ.Zero, XYZ.BasisY); b.PipeType = doc.GetElement(type) as PipeType; var c = Open(a).First(); var o = c.Origin; var cs = c.CoordinateSystem.BasisZ; doc.Create.NewElbowFitting(c, Open(b).Last()); (double, XYZ) t = (a.Diameter, o); int n = t.Item1 > 1 ? a.LevelOffset > 0 ? 1 : 2 : 3; } }`],
["a script in 2027", "cs", `foreach (AnnotationLabel l in new FilteredElementCollector(doc).OfClass(typeof(AnnotationLabel))) { var list = l.GetParameterFormatting(); double w = l.Width; bool b = l.UseNonBreakingSpaces; long id = l.Id.Value; }`, "2027"],
];
let checked = 0, unchecked = 0, alarms = 0;
console.log(`${GOOD.length} good scripts`); for (const [n, language, code, version] of GOOD) { const r = names(code, { language, version }), l = [...r.wrong, ...r.obsolete, ...r.calls, ...r.unknown]; checked += r.checked; unchecked += r.unchecked; alarms += l.length; is(`${n} (${r.checked} checked, ${r.unchecked} not)`, !l.length && r.checked >= (n === "names Revit shares with windows" ? 3 : 8), l.map((x) => x.say)); }

const PLANTED = [
["sheets", "cs", `var sheet = ViewSheet.Create(doc, tb.Id);\nsheet.AddView(view.Id, XYZ.Zero);\nsheet.SheetNumber = "A1";\nvar port = Viewport.Create(doc, sheet.Id, view.Id, XYZ.Zero);\nport.Rotate(ViewportRotation.Clockwise);`, ["ViewSheet.AddView", "Viewport.Rotate"]],
["walls", "cs", `Wall w = Wall.Create(doc, line, level.Id, false);\nw.SetHeight(10);\nvar p = w.get_Parameter(BuiltInParameter.WALL_HEIGHT);\nvar l = w.GetLayers();`, ["Wall.SetHeight", "BuiltInParameter.WALL_HEIGHT", "Wall.GetLayers"]],
["documents", "cs", `using Autodesk.Revit.DB; using Autodesk.Revit.UI; class A { void B(UIApplication uiapp) { var d = uiapp.ActiveUIDocument.Document;\n var s = d.CreateSheet("A1");\n var e = d.GetElementById(3);\n uiapp.ActiveUIDocument.SetActiveView(null); } }`, ["Document.CreateSheet", "Document.GetElementById", "UIDocument.SetActiveView"]],
["a loop over what a collector gives", "cs", `foreach (var s in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(x => x.IsPlaceholderSheet)) { s.Rename("x"); var n = s.GetAllPlacedViews().Count; }`, ["ViewSheet.IsPlaceholderSheet", "ViewSheet.Rename"]],
["a member of a more special type", "cs", `Element e = doc.GetElement(id);\nstring n = e.SheetNumber;\nXYZ a = e.Location.Point;`, ["Element.SheetNumber", "Location.Point"]],
["the index property in C#", "cs", `Element e = doc.GetElement(id); double v = e.Parameter[BuiltInParameter.WALL_BASE_OFFSET].AsDouble();`, ["Element.Parameter"]],
["no constructor", "cs", `using (var t = new Transaction(doc, "x")) { t.Start(); var s = new ViewSheet(doc); var w = new Wall(); t.Commit(); }`, ["new ViewSheet", "new Wall"]],
["old units", "cs", `using Autodesk.Revit.DB; class U { double F(double v) => UnitUtils.ConvertToInternalUnits(v, DisplayUnitType.DUT_MILLIMETERS); void G(Definition d) { var t = d.ParameterType; var g = d.ParameterGroup; } }`, ["DisplayUnitType", "Definition.ParameterType", "Definition.ParameterGroup"]],
["object initialisers and enums", "cs", `var o = new PDFExportOptions { FileName = "a", MergeFiles = true, PaperFormat = ExportPaperFormat.ISO_A17 }; var c = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Door).ToElements();`, ["PDFExportOptions.MergeFiles", "ExportPaperFormat.ISO_A17", "BuiltInCategory.OST_Door"]],
["full names and text with code in it", "cs", `var v = Autodesk.Revit.DB.ViewSheetFactory.Make(doc); string s = $"{doc.Name}"; var id = new ElementId(5L).AsInteger();`, ["DB.ViewSheetFactory", "Document.Name", "ElementId.AsInteger"]],
["a field, a method's result and a lambda", "cs", `class T { ViewSchedule Make() { var s = ViewSchedule.CreateSchedule(_doc, id); return s; } void Run() { var x = Make(); x.AddField("Mark"); _fm.SetParameterValue(p, 3); Action a = () => _doc.CommitAll(); } Document _doc; FamilyManager _fm; }`, ["ViewSchedule.AddField", "FamilyManager.SetParameterValue", "Document.CommitAll"]],
["pyRevit", "py", `from pyrevit import revit, DB\ndoc = revit.doc\nfor s in DB.FilteredElementCollector(doc).OfClass(DB.ViewSheet):\n    s.SetNumber("A1")\n    print(s.SheetNumber)\nw = DB.Wall.Create(doc, line, lvl.Id, False)\nw.SetParameter("Mark", "1")\nx = DB.BuiltInParameter.DOOR_MARK\ny = DB.WallBuilder(doc)\n`, ["ViewSheet.SetNumber", "Wall.SetParameter", "BuiltInParameter.DOOR_MARK", "DB.WallBuilder"]],
["Python imports", "py", `from Autodesk.Revit.DB import Wall, SheetView, Transaction, Room\nfrom Autodesk.Revit.DB import *\ncol = FilteredElementCollector(doc).OfType(Wall)\nt = Transaction(doc, "x")\nt.Begin()\nt.Commit()\n`, ["DB.SheetView", "DB.Room", "FilteredElementCollector.OfType", "Transaction.Begin"]],
["Dynamo", "py", `import clr\nclr.AddReference('RevitAPI')\nfrom Autodesk.Revit.DB import *\nfrom RevitServices.Persistence import DocumentManager\ndoc = DocumentManager.Instance.CurrentDBDocument\nview = doc.ActiveView\nview.SetElementColor(IN[0], Color(255, 0, 0))\nlevels = [l for l in FilteredElementCollector(doc).OfClass(Level) if l.Height > 0]\nlevels[0].SetElevation(3)\nOUT = doc.GetAllSheets()\n`, ["View.SetElementColor", "Level.Height", "Level.SetElevation", "Document.GetAllSheets"]],
["Python: a function and a comprehension", "py", `import Autodesk.Revit.DB as DB\ndef tag(doc, view, door):\n    return DB.IndependentTag.CreateTag(doc, view.Id, door)\nnames = [v.GetViewName() for v in DB.FilteredElementCollector(doc).OfClass(DB.ViewPlan)]\nm = DB.FilteredElementCollector(doc).OfClass(DB.Material).FirstElement()\nm.SetColor(DB.Color(1, 2, 3))\nr = uidoc.Selection.GetSelectedElements()\n`, ["IndependentTag.CreateTag", "ViewPlan.GetViewName", "Material.SetColor", "Selection.GetSelectedElements"]],
["a version", "cs", `int i = new ElementId(5L).IntegerValue;\nforeach (AnnotationLabel l in new FilteredElementCollector(doc).OfClass(typeof(AnnotationLabel))) { }\nvar r = curve.Length;`, ["ElementId.IntegerValue", "AnnotationLabel"], "2026"],
];
let planted = 0, caught = 0, extra = 0; console.log(`${PLANTED.length} scripts with wrong names planted`);
for (const [n, language, code, want, version] of PLANTED) { const r = names(code, { language, version }), seen = [...new Set(r.wrong.map((x) => x.name))], hit = want.filter((x) => seen.includes(x)), more = seen.filter((x) => !want.includes(x)); planted += want.length; caught += hit.length; extra += more.length; is(`${n}: ${want.join(", ")}`, hit.length === want.length && !more.length, { seen, missed: want.filter((x) => !seen.includes(x)) }); }
{ const r = names(PLANTED[0][2]); is("the line is given, and a real name to go on with", r.wrong[0].line === 2 && r.wrong[0].near[0] === "Viewport.Create" && r.wrong[1].line === 5 && r.wrong[1].near[0] === "Viewport.Rotation", r.wrong); }
{ const c = "int a = e.Id.IntegerValue;", r = names(`Element e = doc.GetElement(id);\n${c}`), s = names(`Element e = doc.GetElement(id);\n${c}`, { version: "2025" }); is("obsolete names are said apart, with what comes instead", r.obsolete[0]?.name === "ElementId.IntegerValue" && r.obsolete[0].line === 2 && r.obsolete[0].near[0] === "ElementId.Value" && !r.wrong.length && s.obsolete.length === 1, r); }
{ const r = names("var w = Wall.Create(doc, line);\nvar n = w.Width();\nvar q = w.AddAttachment;\nw.AddAttachment(a, AttachmentLocation.Top);"); is("too few arguments and brackets on a property", r.calls.map((x) => x.why).join() === "ARGUMENTS,NOT_A_METHOD" && !r.wrong.length, r.calls); is("an update that a member needs is noted", r.notes.some((x) => x.name === "Wall.AddAttachment" && /2025\.2\+/.test(x.say)), r.notes); }
{ const r = names("var x = Something(doc); x.CreateSheet(); x.Foo.Bar(); y.SetHeight(3);"); is("what is not known is counted, not called wrong", !r.wrong.length && r.unchecked >= 3, r); const u = names("var x = new ViewSheetCreator(doc); x.Go();"); is("a type that reads like Revit's and is defined nowhere is asked about", u.unknown[0]?.name === "ViewSheetCreator" && !u.wrong.length && !names("var x = new ViewSheetCreator(doc);", { defined: ["ViewSheetCreator"] }).unknown.length, u); }

console.log("by hand"); const dir = mkdtempSync(join(tmpdir(), "bimja-api-"));
try { const run = (...a) => spawnSync(process.execPath, [TOOL, ...a], { encoding: "utf8" }); let r = run("find", "sheet", "create"); is("find", r.status === 0 && r.stdout.startsWith("ViewSheet.Create("), r.stdout); r = run("exact", "ViewSheet.AddView"); is("exact", /^NOT_IN_API/.test(r.stdout), r.stdout); r = run("type", "Viewport"); is("type", /SetBoxCenter/.test(r.stdout) && /from Element/.test(r.stdout), r.stdout);
  const f = join(dir, "code.cs"); writeFileSync(f, "Wall w = null;\nw.SetHeight(3);\nint i = w.Id.IntegerValue;"); r = run("names", f, "--version", "2026"); is("names", r.status === 1 && /WRONG {2}line 2: Wall\.SetHeight/.test(r.stdout) && /WRONG {2}line 3: ElementId\.IntegerValue is not in Revit 2026/.test(r.stdout), r.stdout); is("without a question it says how to ask", run().status === 2); } finally { rmSync(dir, { recursive: true, force: true }); }
console.log(`  --  good scripts: ${checked} names checked, ${unchecked} not checked, ${alarms} false alarms; planted: ${caught} of ${planted} found, ${extra} false`);
console.log(bad ? `agent api-lookup: ${bad} BAD` : "agent api-lookup OK"); process.exit(bad ? 1 : 0);
