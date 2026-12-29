// Ordinary work an architect or BIM manager asks for, as a chat would write it. Each has to pass the check on the real Revit API.
// "read ..." only looks; the others change the model. All names in them are invented. They are compiled here, not run.
using System.Collections.Generic;

static class Scripts
{
    public static readonly (string What, string Since, string Code)[] All = {
        ("number the sheets of a series", "2025", @"
var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsPlaceholder && s.SheetNumber.StartsWith(""A"")).OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase).ToList();
// two rounds, so a new number never meets an old one
for (int i = 0; i < sheets.Count; i++) sheets[i].SheetNumber = $""~{i}"";
for (int i = 0; i < sheets.Count; i++) sheets[i].SheetNumber = $""A-{101 + i}"";
log($""{sheets.Count} sheets numbered"");
return sheets.Select(s => new { s.SheetNumber, s.Name }).ToList();"),
        ("make sheets from a list", "2025", @"
var tb = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType().Cast<FamilySymbol>().First();
if (!tb.IsActive) tb.Activate();
var names = new (string Number, string Name)[] { (""A-201"", ""North elevation""), (""A-202"", ""South elevation"") };
foreach (var (number, name) in names) { var s = ViewSheet.Create(doc, tb.Id); s.SheetNumber = number; s.Name = name; }"),
        ("place views on sheets", "2025", @"
var sheet = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().First(s => s.SheetNumber == ""A-101"");
var plans = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan);
double x = Mm(200); int n = 0;
foreach (var v in plans) if (Viewport.CanAddViewToSheet(doc, sheet.Id, v.Id)) { var vp = Viewport.Create(doc, sheet.Id, v.Id, new XYZ(x, Mm(300), 0)); x += vp.GetBoxOutline().MaximumPoint.X - vp.GetBoxOutline().MinimumPoint.X + Mm(20); n++; }
return n;"),
        ("line up viewports", "2025", @"
var vps = new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().GroupBy(v => v.SheetId);
foreach (var g in vps) { var first = g.First().GetBoxCenter(); foreach (var v in g.Skip(1)) v.SetBoxCenter(new XYZ(v.GetBoxCenter().X, first.Y, 0)); }"),
        ("read which views are on no sheet", "2025", @"
var placed = new HashSet<ElementId>(new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId));
return new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => !v.IsTemplate && v.CanBePrinted && !(v is ViewSheet) && !placed.Contains(v.Id)).Select(v => new Dictionary<string, object> { [""id""] = v.Id.Value, [""name""] = v.Name, [""type""] = v.ViewType.ToString() }).ToList();"),
        ("delete views that are on no sheet", "2025", @"
var placed = new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId).ToHashSet();
var gone = new FilteredElementCollector(doc).OfClass(typeof(ViewSection)).Cast<View>().Where(v => !v.IsTemplate && !placed.Contains(v.Id) && v.Name.StartsWith(""Working"")).Select(v => v.Id).ToList();
if (gone.Count > 0) doc.Delete(gone);
return gone.Count;"),
        ("duplicate plans with detailing", "2025", @"
foreach (var v in new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan).ToList())
{ if (!v.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing)) continue; var c = (View)doc.GetElement(v.Duplicate(ViewDuplicateOption.WithDetailing)); c.Name = v.Name + "" - Fire""; c.Scale = 200; }"),
        ("make a plan for each level", "2025", @"
var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.FloorPlan);
var have = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => v.GenLevel != null).Select(v => v.GenLevel.Id).ToHashSet();
foreach (Level l in new FilteredElementCollector(doc).OfClass(typeof(Level))) if (!have.Contains(l.Id)) ViewPlan.Create(doc, type.Id, l.Id).Name = l.Name + "" plan"";"),
        ("make a section along a wall", "2025", @"
var wall = (Wall)doc.GetElement(new ElementId(Convert.ToInt64(inputs[""wall""]))); var line = (Line)((LocationCurve)wall.Location).Curve;
var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.Section);
var t2 = Transform.Identity; t2.Origin = line.Evaluate(0.5, true); t2.BasisX = line.Direction; t2.BasisY = XYZ.BasisZ; t2.BasisZ = line.Direction.CrossProduct(XYZ.BasisZ);
var box = new BoundingBoxXYZ { Transform = t2, Min = new XYZ(-line.Length / 2 - Mm(500), -Mm(500), 0), Max = new XYZ(line.Length / 2 + Mm(500), Mm(4000), Mm(2000)) };
return ViewSection.CreateSection(doc, type.Id, box).Id.Value;"),
        ("a 3D view with a section box on a room", "2025", @"
var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional);
var room = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).Cast<Room>().First(r => r.Area > 0); var b = room.get_BoundingBox(null); var v = View3D.CreateIsometric(doc, type.Id);
v.SetSectionBox(new BoundingBoxXYZ { Min = b.Min - new XYZ(1, 1, 1), Max = b.Max + new XYZ(1, 1, 1) }); v.Name = ""Room "" + room.Number; v.DetailLevel = ViewDetailLevel.Fine;"),
        ("give views a template", "2025", @"
var t = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().FirstOrDefault(v => v.IsTemplate && v.Name == (string)inputs[""template""]); if (t == null) throw new InvalidOperationException(""There is no such view template."");
int n = 0; foreach (var v in new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<View>().Where(v => !v.IsTemplate && v.IsValidViewTemplate(t.Id))) { v.ViewTemplateId = t.Id; n++; } return n;"),
        ("a filter that colours fire walls", "2025", @"
var cats = new List<ElementId> { new ElementId(BuiltInCategory.OST_Walls) }; var param = new ElementId(BuiltInParameter.FIRE_RATING);
var rule = ParameterFilterRuleFactory.CreateContainsRule(param, ""EI""); var filter = ParameterFilterElement.Create(doc, ""Fire walls"", cats, new ElementParameterFilter(rule));
var solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().First(p => p.GetFillPattern().IsSolidFill);
var look = new OverrideGraphicSettings().SetSurfaceForegroundPatternId(solid.Id).SetSurfaceForegroundPatternColor(new Color(220, 60, 40)).SetProjectionLineWeight(6);
var v = doc.ActiveView; v.AddFilter(filter.Id); v.SetFilterOverrides(filter.Id, look); v.SetFilterVisibility(filter.Id, true);"),
        ("hide categories in all plans", "2025", @"
var cats = new[] { BuiltInCategory.OST_Furniture, BuiltInCategory.OST_Planting }.Select(c => Category.GetCategory(doc, c)).Where(c => c != null).ToList();
foreach (var v in new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()) foreach (var c in cats) if (v.CanCategoryBeHidden(c.Id)) v.SetCategoryHidden(c.Id, true);"),
        ("a door schedule", "2025", @"
var s = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Doors)); s.Name = ""Door list""; var d = s.Definition;
var want = new[] { ""Mark"", ""Type"", ""Width"", ""Height"", ""Level"" }; var fields = new Dictionary<string, ScheduleField>();
foreach (var f in d.GetSchedulableFields()) { var n = f.GetName(doc); if (want.Contains(n) && !fields.ContainsKey(n)) fields[n] = d.AddField(f); }
if (fields.TryGetValue(""Level"", out var level)) d.AddSortGroupField(new ScheduleSortGroupField(level.FieldId) { ShowHeader = true });
if (fields.TryGetValue(""Mark"", out var mark)) { mark.ColumnHeading = ""No.""; d.AddFilter(new ScheduleFilter(mark.FieldId, ScheduleFilterType.HasParameter)); } d.IsItemized = true;"),
        ("read a schedule as rows", "2025", @"
var s = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>().First(v => v.Name == (string)inputs[""schedule""]); var body = s.GetTableData().GetSectionData(SectionType.Body); var rows = new List<List<string>>();
for (int r = 0; r < body.NumberOfRows; r++) { var row = new List<string>(); for (int c = 0; c < body.NumberOfColumns; c++) row.Add(s.GetCellText(SectionType.Body, r, c)); rows.Add(row); } return rows;"),
        ("fill a parameter from the room of a door", "2025", @"
var phase = doc.Phases.get_Item(doc.Phases.Size - 1); var miss = new List<long>();
foreach (var d in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType().Cast<FamilyInstance>())
{ var room = d.get_ToRoom(phase) ?? d.get_FromRoom(phase); var p = d.LookupParameter(""Comments""); if (room == null || p == null || p.IsReadOnly) { miss.Add(d.Id.Value); continue; } p.Set(room.Number); }
return new { miss };"),
        ("number doors by room", "2025", @"
foreach (var g in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType().Cast<FamilyInstance>().Where(d => d.ToRoom != null).GroupBy(d => d.ToRoom.Number))
{ char c = 'a'; foreach (var d in g.OrderBy(x => ((LocationPoint)x.Location).Point.X).ThenBy(x => ((LocationPoint)x.Location).Point.Y)) d.get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set(g.Key + c++); }"),
        ("read empty marks", "2025", @"
return new FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows })).Where(e => string.IsNullOrWhiteSpace(e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString())).Select(e => e.Id.Value).ToList();"),
        ("read all parameters of an element", "2025", @"
var e = doc.GetElement(new ElementId(Convert.ToInt64(inputs[""id""]))); var o = new SortedDictionary<string, object>();
foreach (Parameter p in e.Parameters) o[p.Definition.Name] = p.StorageType switch { StorageType.Double => p.AsValueString(), StorageType.Integer => p.AsInteger(), StorageType.String => p.AsString(), StorageType.ElementId => p.AsElementId().Value, _ => null };
return o;"),
        ("search and replace in type names", "2025", @"
int n = 0; foreach (var t in new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().ToList()) { var name = Regex.Replace(t.Name, @""\s+"", "" "").Trim().Replace(""Extern"", ""External""); if (name != t.Name) { try { t.Name = name; n++; } catch (Autodesk.Revit.Exceptions.ArgumentException e) { log(t.Name + "": "" + e.Message); } } } return n;"),
        ("walls round a rectangle", "2025", @"
var l = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(x => x.Elevation).First(); var type = doc.GetDefaultElementTypeId(ElementTypeGroup.WallType);
XYZ P(double x, double y) => new XYZ(Mm(x), Mm(y), l.Elevation); var p = new[] { P(0, 0), P(8000, 0), P(8000, 5000), P(0, 5000) };
for (int i = 0; i < 4; i++) { var w = Wall.Create(doc, Line.CreateBound(p[i], p[(i + 1) % 4]), type, l.Id, Mm(3000), 0, false, false); w.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM).Set((int)WallLocationLine.FinishFaceExterior); }"),
        ("top of walls to the level above", "2025", @"
var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(x => x.Elevation).ToList();
foreach (Wall w in new FilteredElementCollector(doc).OfClass(typeof(Wall))) { var i = levels.FindIndex(x => x.Id == w.LevelId); if (i < 0 || i + 1 >= levels.Count) continue; w.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE)?.Set(levels[i + 1].Id); w.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET)?.Set(0.0); }"),
        ("join walls and floors", "2025", @"
int n = 0; foreach (var f in new FilteredElementCollector(doc).OfClass(typeof(Floor)).Cast<Floor>()) { var b = f.get_BoundingBox(null); if (b == null) continue; foreach (var w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).WherePasses(new BoundingBoxIntersectsFilter(new Outline(b.Min, b.Max)))) if (!JoinGeometryUtils.AreElementsJoined(doc, f, w)) { try { JoinGeometryUtils.JoinGeometry(doc, f, w); n++; } catch (Exception) { } } } return n;"),
        ("read wall areas by type", "2025", @"
return new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().GroupBy(w => w.WallType.Name).Select(g => new { type = g.Key, count = g.Count(), m2 = Math.Round(g.Sum(w => UnitUtils.ConvertFromInternalUnits(w.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)?.AsDouble() ?? 0, UnitTypeId.SquareMeters)), 2) }).OrderByDescending(x => x.m2).ToList();"),
        ("read the layers of a wall type", "2025", @"
return new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().Where(t => t.Kind == WallKind.Basic).ToDictionary(t => t.Name, t => t.GetCompoundStructure().GetLayers().Select(l => $""{l.Function} {ToMm(l.Width):0.#} mm {(doc.GetElement(l.MaterialId) as Material)?.Name ?? ""none""}"").ToList());"),
        ("a wall type with new layers", "2025", @"
var from = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().First(t => t.Kind == WallKind.Basic); var t2 = (WallType)from.Duplicate(""Example 200""); var none = ElementId.InvalidElementId;
var cs = CompoundStructure.CreateSimpleCompoundStructure(new List<CompoundStructureLayer> { new(Mm(15), MaterialFunctionAssignment.Finish1, none), new(Mm(170), MaterialFunctionAssignment.Structure, none), new(Mm(15), MaterialFunctionAssignment.Finish2, none) });
cs.SetNumberOfShellLayers(ShellLayerType.Exterior, 1); cs.SetNumberOfShellLayers(ShellLayerType.Interior, 1); t2.SetCompoundStructure(cs);"),
        ("place rooms in every closed area", "2025", @"
int n = 0; foreach (Level l in new FilteredElementCollector(doc).OfClass(typeof(Level))) foreach (PlanCircuit c in doc.get_PlanTopology(l).Circuits) if (!c.IsRoomLocated) { var r = doc.Create.NewRoom(null, c); r.Name = ""Room""; r.Number = $""{++n:000}""; } return n;"),
        ("read rooms that are not closed", "2025", @"
return new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Cast<Room>().Where(r => r.Location != null && r.Area == 0).Select(r => r.Number + "" "" + r.Name).ToList();"),
        ("floors in rooms", "2025", @"
var type = doc.GetDefaultElementTypeId(ElementTypeGroup.FloorType); var opt = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };
foreach (var r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Cast<Room>().Where(r => r.Area > 0).ToList())
{ var loops = r.GetBoundarySegments(opt).Select(s => CurveLoop.Create(s.Select(x => x.GetCurve()).ToList())).ToList(); var f = Floor.Create(doc, loops, type, r.LevelId); f.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM).Set(Mm(15)); }"),
        ("room names in capitals", "2025", @"
foreach (Room r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType()) { var p = r.get_Parameter(BuiltInParameter.ROOM_NAME); p.Set(CultureInfo.InvariantCulture.TextInfo.ToUpper(p.AsString() ?? """")); }"),
        ("tag all rooms in a view", "2025", @"
var v = doc.ActiveView; var had = new FilteredElementCollector(doc, v.Id).OfCategory(BuiltInCategory.OST_RoomTags).Cast<RoomTag>().Select(t => t.Room?.Id).ToHashSet();
foreach (var r in new FilteredElementCollector(doc, v.Id).OfCategory(BuiltInCategory.OST_Rooms).Cast<Room>()) { if (r.Location is not LocationPoint at || had.Contains(r.Id)) continue; doc.Create.NewRoomTag(new LinkElementId(r.Id), new UV(at.Point.X, at.Point.Y), v.Id); }"),
        ("tag the doors", "2025", @"
var v = doc.ActiveView; foreach (FamilyInstance d in new FilteredElementCollector(doc, v.Id).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType()) { var p = ((LocationPoint)d.Location).Point; IndependentTag.Create(doc, v.Id, new Reference(d), false, TagMode.TM_ADDBY_CATEGORY, TagOrientation.Horizontal, p + new XYZ(0, Mm(600), 0)); }"),
        ("move tags off their elements", "2025", @"
foreach (IndependentTag t in new FilteredElementCollector(doc, doc.ActiveView.Id).OfClass(typeof(IndependentTag))) { if (t.IsOrphaned) { log(""lost its element: "" + t.Id); continue; } t.TagHeadPosition += new XYZ(Mm(300), Mm(300), 0); t.HasLeader = true; }"),
        ("a dimension along the grids", "2025", @"
var v = doc.ActiveView; var grids = new FilteredElementCollector(doc, v.Id).OfClass(typeof(Grid)).Cast<Grid>().Where(g => g.Curve is Line l && Math.Abs(l.Direction.X) < 0.01).OrderBy(g => g.Curve.GetEndPoint(0).X).ToList(); if (grids.Count < 2) return ""fewer than two grids"";
var refs = new ReferenceArray(); foreach (var g in grids) refs.Append(new Reference(g)); double y = grids.Max(g => Math.Max(g.Curve.GetEndPoint(0).Y, g.Curve.GetEndPoint(1).Y)) + Mm(1000);
var d = doc.Create.NewDimension(v, Line.CreateBound(new XYZ(grids[0].Curve.GetEndPoint(0).X, y, 0), new XYZ(grids[^1].Curve.GetEndPoint(0).X, y, 0)), refs); return d.Segments.Size;"),
        ("grids and levels", "2025", @"
for (int i = 0; i < 5; i++) { var g = Grid.Create(doc, Line.CreateBound(new XYZ(Mm(6000 * i), 0, 0), new XYZ(Mm(6000 * i), Mm(20000), 0))); g.Name = (i + 1).ToString(); } foreach (var h in new[] { 3500, 7000 }) Level.Create(doc, Mm(h)).Name = ""+"" + h / 1000.0;"),
        ("place chairs along a line", "2025", @"
var s = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_Furniture).Cast<FamilySymbol>().First(x => x.FamilyName.Contains(""Chair"")); if (!s.IsActive) { s.Activate(); doc.Regenerate(); } var l = doc.ActiveView.GenLevel;
for (int i = 0; i < 10; i++) { var c = doc.Create.NewFamilyInstance(new XYZ(Mm(700 * i), 0, 0), s, l, StructuralType.NonStructural); ElementTransformUtils.RotateElement(doc, c.Id, Line.CreateUnbound(((LocationPoint)c.Location).Point, XYZ.BasisZ), Math.PI / 2); }"),
        ("lines of a title block family", "2025", @"
if (!doc.IsFamilyDocument) throw new InvalidOperationException(""Open the title block family first.""); var v = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<View>().First(); var cat = doc.OwnerFamily.FamilyCategory;
var wide = cat.SubCategories.Cast<Category>().FirstOrDefault(c => c.Name == ""Wide Lines"") ?? doc.Settings.Categories.NewSubcategory(cat, ""Wide Lines""); wide.SetLineWeight(5, GraphicsStyleType.Projection);
void L(double x1, double y1, double x2, double y2) { var c = doc.FamilyCreate.NewDetailCurve(v, Line.CreateBound(new XYZ(Mm(x1), Mm(y1), 0), new XYZ(Mm(x2), Mm(y2), 0))); c.LineStyle = wide.GetGraphicsStyle(GraphicsStyleType.Projection); }
L(10, 10, 831, 10); L(831, 10, 831, 584); L(831, 584, 10, 584); L(10, 584, 10, 10);"),
        ("move the labels of a title block", "2025", @"
var v = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<View>().First(); int n = 0;
foreach (var t in new FilteredElementCollector(doc, v.Id).OfClass(typeof(TextElement)).Cast<TextElement>().Where(t => t is not TextNote)) { log($""{t.Text}: {ToMm(t.Coord.X):0.0}, {ToMm(t.Coord.Y):0.0}""); if (t.Text == ""Sheet Name"") { t.Coord = new XYZ(Mm(670), Mm(100), 0); n++; } }
return n;"),
        ("text of a title block", "2025", @"
var v = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<View>().First(); var type = (TextNoteType)new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).First(); var t2 = (TextNoteType)type.Duplicate(""Arial 2.0""); t2.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(Mm(2)); t2.get_Parameter(BuiltInParameter.TEXT_FONT).Set(""Arial"");
var n = TextNote.Create(doc, v.Id, new XYZ(Mm(670), Mm(550), 0), ""EXAMPLE STUDIO"", new TextNoteOptions(t2.Id) { HorizontalAlignment = HorizontalTextAlignment.Left }); var f = n.GetFormattedText(); f.SetBoldStatus(new TextRange(0, 7), true); n.SetFormattedText(f);"),
        ("a family parameter with a formula", "2025", @"
var m = doc.FamilyManager; var w = m.get_Parameter(""Width"") ?? m.AddParameter(""Width"", GroupTypeId.Geometry, SpecTypeId.Length, false); var h = m.AddParameter(""Half width"", GroupTypeId.Geometry, SpecTypeId.Length, false); m.SetFormula(h, ""Width / 2"");
foreach (var size in new[] { 600, 900 }) { m.NewType(size + "" mm""); m.Set(w, Mm(size)); }"),
        ("a solid in a family", "2025", @"
var plane = SketchPlane.Create(doc, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero)); var a = new CurveArray(); var p = new[] { new XYZ(0, 0, 0), new XYZ(Mm(600), 0, 0), new XYZ(Mm(600), Mm(400), 0), new XYZ(0, Mm(400), 0) }; for (int i = 0; i < 4; i++) a.Append(Line.CreateBound(p[i], p[(i + 1) % 4])); var loops = new CurveArrArray(); loops.Append(a);
var e = doc.FamilyCreate.NewExtrusion(true, loops, plane, Mm(750)); e.Subcategory = doc.Settings.Categories.NewSubcategory(doc.OwnerFamily.FamilyCategory, ""Body"");"),
        ("a pipe with an elbow", "2025", @"
var sys = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).FirstElementId(); var type = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).FirstElementId(); var l = new FilteredElementCollector(doc).OfClass(typeof(Level)).FirstElementId(); XYZ a = new(0, 0, 9), b = new(10, 0, 9), c = new(10, 10, 9);
var p1 = Pipe.Create(doc, sys, type, l, a, b); var p2 = Pipe.Create(doc, sys, type, l, b, c); foreach (var p in new[] { p1, p2 }) p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(Mm(50));
Connector At(MEPCurve m, XYZ x) => m.ConnectorManager.Connectors.Cast<Connector>().OrderBy(k => k.Origin.DistanceTo(x)).First(); return doc.Create.NewElbowFitting(At(p1, b), At(p2, b)).Id.Value;"),
        ("read ducts by size and length", "2025", @"
return new FilteredElementCollector(doc).OfClass(typeof(Duct)).Cast<Duct>().GroupBy(d => (System: d.MEPSystem?.Name ?? ""none"", Size: d.get_Parameter(BuiltInParameter.RBS_CALCULATED_SIZE)?.AsString())).Select(g => new { g.Key.System, g.Key.Size, metres = Math.Round(g.Sum(d => ToMm(((LocationCurve)d.Location).Curve.Length)) / 1000, 1) }).ToList();"),
        ("read open ends of ducts and pipes", "2025", @"
var open = new List<object>(); foreach (var c in new FilteredElementCollector(doc).OfClass(typeof(MEPCurve)).Cast<MEPCurve>()) foreach (Connector k in c.ConnectorManager.Connectors) if (k.ConnectorType == ConnectorType.End && !k.IsConnected) open.Add(new { id = c.Id.Value, x = ToMm(k.Origin.X), y = ToMm(k.Origin.Y), z = ToMm(k.Origin.Z) }); return open;"),
        ("rename circuits", "2025", @"
foreach (ElectricalSystem s in new FilteredElementCollector(doc).OfClass(typeof(ElectricalSystem))) { if (s.BaseEquipment == null) { log(""no panel: "" + s.Name); continue; } s.LoadName = $""{s.PanelName} {s.CircuitNumber} {s.LoadClassifications}"".Trim(); }"),
        ("a duct with insulation", "2025", @"
var sys = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>().First(t => t.SystemClassification == MEPSystemClassification.SupplyAir); var type = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).FirstElementId(); var ins = new FilteredElementCollector(doc).OfClass(typeof(DuctInsulationType)).FirstElementId();
var d = Duct.Create(doc, sys.Id, type, doc.ActiveView.GenLevel.Id, new XYZ(0, 0, 10), new XYZ(20, 0, 10)); d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.Set(Mm(400)); DuctInsulation.Create(doc, d.Id, ins, Mm(25));"),
        ("read the model's warnings", "2025", @"
return doc.GetWarnings().GroupBy(w => w.GetDescriptionText()).OrderByDescending(g => g.Count()).Select(g => new { text = g.Key, count = g.Count(), ids = g.SelectMany(w => w.GetFailingElements()).Take(20).Select(i => i.Value).ToArray(), severity = g.First().GetSeverity().ToString() }).ToList();"),
        ("read rooms of the linked models", "2025", @"
var all = new List<object>(); foreach (var l in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()) { var d = l.GetLinkDocument(); if (d == null) { log(l.Name + "" is not loaded""); continue; } var t = l.GetTotalTransform(); foreach (var r in new FilteredElementCollector(d).OfCategory(BuiltInCategory.OST_Rooms).Cast<Room>().Where(r => r.Location is LocationPoint)) { var p = t.OfPoint(((LocationPoint)r.Location).Point); all.Add(new { link = d.Title, r.Number, x = ToMm(p.X), y = ToMm(p.Y) }); } } return all;"),
        ("read clashes of pipes and walls", "2025", @"
var hits = new List<(long, long)>(); foreach (var p in new FilteredElementCollector(doc).OfClass(typeof(Pipe))) foreach (var w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).WherePasses(new ElementIntersectsElementFilter(p))) hits.Add((p.Id.Value, w.Id.Value)); return hits;"),
        ("read the volume of solids", "2025", @"
double Volume(GeometryElement g) { double v = 0; foreach (var o in g) v += o switch { Solid s when s.Volume > 1e-9 => s.Volume, GeometryInstance i => Volume(i.GetInstanceGeometry()), _ => 0 }; return v; }
using (var opt = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = false }) return new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType().Select(e => new { e.Id.Value, m3 = UnitUtils.ConvertFromInternalUnits(Volume(e.get_Geometry(opt)), UnitTypeId.CubicMeters) }).ToList();"),
        ("read who has an element", "2025", @"
return new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Select(s => new { s.Name, by = WorksharingUtils.GetWorksharingTooltipInfo(doc, s.Id).Owner, state = WorksharingUtils.GetCheckoutStatus(doc, s.Id).ToString() }).ToList();"),
        ("copy grids from a link", "2025", @"
var l = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>().First(); var d = l.GetLinkDocument(); var ids = new FilteredElementCollector(d).OfClass(typeof(Grid)).ToElementIds(); return ElementTransformUtils.CopyElements(d, ids, doc, l.GetTotalTransform(), new CopyPasteOptions()).Count;"),
        ("units and a view range", "2025", @"
var u = doc.GetUnits(); var f = u.GetFormatOptions(SpecTypeId.Length); f.SetUnitTypeId(UnitTypeId.Millimeters); f.Accuracy = 1; u.SetFormatOptions(SpecTypeId.Length, f); doc.SetUnits(u); var v = (ViewPlan)doc.ActiveView; var r = v.GetViewRange(); r.SetOffset(PlanViewPlane.CutPlane, Mm(1200)); v.SetViewRange(r);"),
        ("read which parameters are bound to which categories", "2025", @"
var it = doc.ParameterBindings.ForwardIterator(); var l = new List<object>(); while (it.MoveNext()) l.Add(new { it.Key.Name, cats = (it.Current as ElementBinding).Categories.Cast<Category>().Select(c => c.Name).ToList(), instance = it.Current is InstanceBinding }); return l;"),
        ("elements into worksets", "2025", @"
if (!doc.IsWorkshared) return ""not workshared""; var ws = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).FirstOrDefault(w => w.Name == ""Facade"") ?? Workset.Create(doc, ""Facade"");
int n = 0; foreach (var e in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_CurtainWallPanels).WhereElementIsNotElementType()) { var p = e.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM); if (p != null && !p.IsReadOnly && p.AsInteger() != ws.Id.IntegerValue) { p.Set(ws.Id.IntegerValue); n++; } } return n;"),
        ("a revision on all sheets", "2025", @"
var r = Revision.Create(doc); r.Description = ""Issued for tender""; r.RevisionDate = DateTime.Now.ToString(""yyyy-MM-dd""); foreach (ViewSheet s in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet))) { var ids = s.GetAdditionalRevisionIds(); ids.Add(r.Id); s.SetAdditionalRevisionIds(ids); }"),
        ("colour elements by a value", "2025", @"
var v = doc.ActiveView; var by = new FilteredElementCollector(doc, v.Id).OfClass(typeof(Wall)).GroupBy(w => w.LookupParameter(""Comments"")?.AsString() ?? """").ToList(); var rnd = new Random(1);
foreach (var g in by) { var c = new Color((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256)); var o = new OverrideGraphicSettings(); o.SetProjectionLineColor(c); foreach (var w in g) v.SetElementOverrides(w.Id, o); }"),
        ("a detail region and lines", "2025", @"
var v = doc.ActiveView; var type = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).FirstElementId(); var loop = new CurveLoop(); var p = new List<XYZ> { new(0, 0, 0), new(3, 0, 0), new(3, 2, 0), new(0, 2, 0) }; for (int i = 0; i < p.Count; i++) loop.Append(Line.CreateBound(p[i], p[(i + 1) % p.Count])); FilledRegion.Create(doc, type, v.Id, new List<CurveLoop> { loop }); doc.Create.NewDetailCurve(v, Arc.Create(new XYZ(1, 1, 0), 0.5, 0, Math.PI, XYZ.BasisX, XYZ.BasisY));"),
        ("a direct shape", "2025", @"
var b = new List<Curve> { Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), Line.CreateBound(new XYZ(5, 0, 0), new XYZ(5, 5, 0)), Line.CreateBound(new XYZ(5, 5, 0), XYZ.Zero) }; var s = GeometryCreationUtilities.CreateExtrusionGeometry(new[] { CurveLoop.Create(b) }, XYZ.BasisZ, 10);
var d = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel)); d.SetShape(new GeometryObject[] { s }); d.Name = ""Zone"";"),
        ("copy a parameter between elements by name", "2025", @"
int n = 0; void Copy(Element e, string from, string to) { var a = e.LookupParameter(from); var b = e.LookupParameter(to); if (a is { HasValue: true } && b is { IsReadOnly: false } && a.StorageType == b.StorageType) { switch (a.StorageType) { case StorageType.String: b.Set(a.AsString()); break; case StorageType.Double: b.Set(a.AsDouble()); break; case StorageType.Integer: b.Set(a.AsInteger()); break; case StorageType.ElementId: b.Set(a.AsElementId()); break; } n++; } }
foreach (var e in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Windows).WhereElementIsNotElementType()) Copy(e, (string)inputs[""from""], (string)inputs[""to""]); return n;"),
        ("a report with StringBuilder and query words", "2025", @"
var q = from w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>() let t = w.WallType where t.Function == WallFunction.Exterior group w by t.Name into g orderby g.Count() descending select new { g.Key, n = g.Count() };
var s = new StringBuilder(); foreach (var x in q) s.Append(x.Key.PadRight(30)).Append(' ').AppendLine($""{x.n,5}""); doc.ProjectInformation.LookupParameter(""Comments"")?.Set(s.ToString()); return s.ToString();"),
        ("project information and global parameters", "2025", @"
doc.ProjectInformation.Name = ""Example Tower""; doc.ProjectInformation.Number = ""X-100""; if (GlobalParametersManager.AreGlobalParametersAllowed(doc) && GlobalParametersManager.IsUniqueName(doc, ""Parapet"")) { var g = GlobalParameter.Create(doc, ""Parapet"", SpecTypeId.Length); g.SetValue(new DoubleParameterValue(Mm(1100))); }"),
        ("materials by name", "2025", @"
foreach (Material m in new FilteredElementCollector(doc).OfClass(typeof(Material))) if (m.Name.StartsWith(""Concrete"", StringComparison.OrdinalIgnoreCase)) { m.Color = new Color(180, 180, 180); m.Transparency = 0; m.MaterialClass = ""Concrete""; }"),
        ("curtain panels by size", "2025", @"
var sizes = new Dictionary<string, int>(); foreach (var w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Where(w => w.CurtainGrid != null)) foreach (var id in w.CurtainGrid.GetPanelIds()) if (doc.GetElement(id) is Panel p) { var k = $""{ToMm(p.get_Parameter(BuiltInParameter.CURTAIN_WALL_PANELS_WIDTH)?.AsDouble() ?? 0):0} x {ToMm(p.get_Parameter(BuiltInParameter.CURTAIN_WALL_PANELS_HEIGHT)?.AsDouble() ?? 0):0}""; sizes[k] = sizes.GetValueOrDefault(k) + 1; p.LookupParameter(""Mark"")?.Set(k); } return sizes.OrderByDescending(x => x.Value).ToList();"),
        ("columns at grid crossings", "2025", @"
var s = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_StructuralColumns).Cast<FamilySymbol>().First(); if (!s.IsActive) s.Activate(); var g = new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>().ToList(); var l = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().First(); int n = 0;
for (int i = 0; i < g.Count; i++) for (int j = i + 1; j < g.Count; j++) if (g[i].Curve is Line a && g[j].Curve is Line b) { var d = a.Direction; var e = b.Direction; var c = d.X * e.Y - d.Y * e.X; if (Math.Abs(c) < 1e-6) continue; var o = b.GetEndPoint(0) - a.GetEndPoint(0); var t = (o.X * e.Y - o.Y * e.X) / c; doc.Create.NewFamilyInstance(a.GetEndPoint(0) + d * t, s, l, StructuralType.Column); n++; } return n;"),
        ("a sheet collection", "2025", @"
var c = SheetCollection.Create(doc, ""Tender""); foreach (var s in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => s.SheetNumber.StartsWith(""T""))) s.SheetCollectionId = c.Id;"),
        ("which parameter a label shows", "2027", @"
int n = 0; foreach (AnnotationLabel l in new FilteredElementCollector(doc).OfClass(typeof(AnnotationLabel))) { log(l.Text); n++; } doc.Regenerate(); return n;"),
    };
}
