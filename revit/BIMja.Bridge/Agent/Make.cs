// Revit: new building elements. Points are millimetres in the project's internal coordinates.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using BIMja.Bridge;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host
    {
        static CurveLoop Loop(List<double[]> pts, double z)
        {
            var p = pts.Select(x => new XYZ(Ft(x[0]), Ft(x[1]), z)).ToList(); if (p.Count > 1 && p[0].IsAlmostEqualTo(p[p.Count - 1])) p.RemoveAt(p.Count - 1); if (p.Count < 3) throw new AgentException("An outline needs at least three corners."); var l = new CurveLoop(); for (int i = 0; i < p.Count; i++) { var q = p[(i + 1) % p.Count]; if (p[i].DistanceTo(q) < Doc.Application.ShortCurveTolerance) throw new AgentException($"Corners {i + 1} and {(i + 1) % p.Count + 1} are too close together for Revit."); l.Append(Line.CreateBound(p[i], q)); } return l;
        }
        static void Offset(Element e, BuiltInParameter p, double mm) { var x = e.get_Parameter(p); if (x != null && !x.IsReadOnly) x.Set(Ft(mm)); }
        static void NoName(IEnumerable<Element> all, string name, string what) { if (all.Any(x => Same(x.Name, name))) throw new AgentException($"There is a {what} \"{name}\" already."); }

        object Making(string action, Args a, RunState s)
        {
            var doc = Doc;
            switch (action)
            {
                case "level.create":
                    {
                        NoName(All<Level>(), a.Need("name"), "level"); var l = Level.Create(doc, Ft(a.Num("elevation_mm"))); l.Name = a.Str("name"); View v = null; if (a.Bool("plan", true)) { v = ViewPlan.Create(doc, ViewKind(ViewFamily.FloorPlan), l.Id); if (!Views.Any(x => x.Id != v.Id && x.Name == l.Name && x.ViewType == ViewType.FloorPlan)) try { v.Name = l.Name; } catch (Autodesk.Revit.Exceptions.ArgumentException) { } } var r = (Dictionary<string, object>)Made(s, l); if (v != null) r["plan"] = v.Name; return r;
                    }
                case "grid.create": { NoName(All<Grid>(), a.Need("name"), "grid"); var g = Grid.Create(doc, Line.CreateBound(Pt(Flat(a.Point("from"))), Pt(Flat(a.Point("to"))))); g.Name = a.Str("name"); return Made(s, g); }
                case "wall.create":
                    {
                        var l = LevelNamed(a.Str("level")); var t = TypeFor<WallType>(a.Str("type"), "wall type", ElementTypeGroup.WallType, x => a.Has("type") || x.Kind == WallKind.Basic); var p = a.Points("points"); if (a.Bool("closed") && p.Count > 2 && !p[0].SequenceEqual(p[p.Count - 1])) p.Add(p[0]); var h = a.Num("height_mm", 3000); if (h <= 0) throw new AgentException("The height should be more than 0."); var made = new List<Element>();
                        for (int i = 0; i + 1 < p.Count; i++) { XYZ x = new XYZ(Ft(p[i][0]), Ft(p[i][1]), l.Elevation), y = new XYZ(Ft(p[i + 1][0]), Ft(p[i + 1][1]), l.Elevation); if (x.DistanceTo(y) < doc.Application.ShortCurveTolerance) throw new AgentException($"Points {i + 1} and {i + 2} are too close together for a wall."); made.Add(Wall.Create(doc, Line.CreateBound(x, y), t.Id, l.Id, Ft(h), Ft(a.Num("offset_mm", 0)), false, a.Bool("structural"))); } return Made(s, made.ToArray());
                    }
                case "floor.create": { var l = LevelNamed(a.Str("level")); var f = Floor.Create(doc, new List<CurveLoop> { Loop(a.Points("boundary", 3), l.Elevation) }, TypeFor<FloorType>(a.Str("type"), "floor type", ElementTypeGroup.FloorType).Id, l.Id); Offset(f, BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM, a.Num("offset_mm", 0)); return Made(s, f); }
                case "ceiling.create": { var l = LevelNamed(a.Str("level")); var c = Ceiling.Create(doc, new List<CurveLoop> { Loop(a.Points("boundary", 3), l.Elevation) }, TypeFor<CeilingType>(a.Str("type"), "ceiling type", ElementTypeGroup.CeilingType).Id, l.Id); Offset(c, BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM, a.Num("offset_mm", 2700)); return Made(s, c); }
                case "roof.create": { var l = LevelNamed(a.Str("level")); var loop = Loop(a.Points("boundary", 3), l.Elevation); var o = Ft(a.Num("overhang_mm", 0)); if (o != 0) loop = CurveLoop.CreateViaOffset(loop, loop.IsCounterclockwise(XYZ.BasisZ) ? o : -o, XYZ.BasisZ); var ca = new CurveArray(); foreach (var c in loop) ca.Append(c); return Made(s, doc.Create.NewFootPrintRoof(ca, l, TypeFor<RoofType>(a.Str("type"), "roof type", ElementTypeGroup.RoofType), out _)); }
                case "room.create":
                    {
                        var l = LevelNamed(a.Str("level")); var at = a.Point("at"); var uv = new UV(Ft(at[0]), Ft(at[1])); SpatialElement r = a.Str("kind", "room") == "space" ? doc.Create.NewSpace(l, uv) : doc.Create.NewRoom(l, uv); if (r == null) throw new AgentException("Revit could not place it here."); if (a.Has("name")) r.get_Parameter(BuiltInParameter.ROOM_NAME)?.Set(a.Str("name")); if (a.Has("number")) r.Number = a.Str("number"); doc.Regenerate(); if (r.Area <= 0) s.Warn("The place is not enclosed by walls, so it has no area yet."); var d = (Dictionary<string, object>)Made(s, r); d["area_m2"] = Math.Round(UnitUtils.ConvertFromInternalUnits(r.Area, UnitTypeId.SquareMeters), 2); return d;
                    }
                case "family.place": return Place(a, s);
                case "family.load": { var p = a.Need("path"); if (!Path.IsPathRooted(p) || !p.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase)) throw new AgentException("\"path\" should be the full path of an .rfa file."); if (!File.Exists(p)) throw new AgentException($"There is no file {p}."); var had = All<Autodesk.Revit.DB.Family>().FirstOrDefault(f => Same(f.Name, Path.GetFileNameWithoutExtension(p))); if (!doc.LoadFamily(p, out var fam)) { if (had == null) throw new AgentException("Revit could not load this family."); s.Warn("This family was in the project already and stays as it is."); fam = had; } return D("family", fam.Name, "types", fam.GetFamilySymbolIds().Select(i => doc.GetElement(i).Name).ToList()); }
                case "mep.run": return MepRun(a, s);
                case "type.duplicate":
                    {
                        var c = Cat(a.Need("category")); var from = AnyType(c, a.Str("family"), a.Need("type")); if (new FilteredElementCollector(doc).WhereElementIsElementType().OfCategoryId(c.Id).Cast<ElementType>().Any(t => Same(t.FamilyName, from.FamilyName) && Same(t.Name, a.Need("name")))) throw new AgentException($"There is a type \"{a.Str("name")}\" already."); var made = from.Duplicate(a.Str("name")); if (a.Has("values")) foreach (var v in a.Obj("values").D) Put(Find(made, v.Key) ?? throw new AgentException($"This type has no parameter \"{v.Key}\"."), v.Value); return Made(s, made);
                    }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        static double[] Flat(double[] p) => new[] { p[0], p[1], 0.0 };
        static ElementId ViewKind(ViewFamily f) => (All<ViewFamilyType>().FirstOrDefault(v => v.ViewFamily == f) ?? throw new AgentException($"The project has no view type for {f}.")).Id;

        object Place(Args a, RunState s)
        {
            var doc = Doc; var c = Cat(a.Need("category")); var t = AnyType(c, a.Str("family"), a.Str("type")) as FamilySymbol ?? throw new AgentException($"{c.Name} are not placed as a family."); if (!t.IsActive) { t.Activate(); doc.Regenerate(); }
            var b = c.BuiltInCategory; var host = a.Has("host") ? ById(a.Str("host")) : null; var how = a.Str("as") ?? (b == BuiltInCategory.OST_StructuralFraming ? "beam" : b == BuiltInCategory.OST_StructuralColumns ? "structural_column" : host is Wall && (b == BuiltInCategory.OST_Doors || b == BuiltInCategory.OST_Windows) ? "in_wall" : host != null ? "on_face" : "normal"); FamilyInstance f;
            if ((b == BuiltInCategory.OST_Doors || b == BuiltInCategory.OST_Windows) && how != "in_wall") throw new AgentException("A door or window needs \"host\": the id of its wall.");
            if (how == "beam") { if (!a.Has("from") || !a.Has("to")) throw new AgentException("A beam needs \"from\" and \"to\"."); f = doc.Create.NewFamilyInstance(Line.CreateBound(Pt(a.Point("from")), Pt(a.Point("to"))), t, LevelNamed(a.Str("level")), StructuralType.Beam); return Made(s, f); }
            var at = a.Point("at"); var level = a.Has("level") ? LevelNamed(a.Str("level")) : host != null ? LevelOf(host) : null; if (level == null && how != "on_face") throw new AgentException("\"level\" is needed."); var p = Pt(at, how == "on_face" ? 0 : level.Elevation);
            if (how == "in_wall") { if (!(host is Wall w)) throw new AgentException("\"host\" should be the id of a wall."); f = doc.Create.NewFamilyInstance(p, t, w, level, StructuralType.NonStructural); if (a.Has("sill_mm")) Offset(f, BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM, a.Num("sill_mm")); }
            else if (how == "on_face") { var face = Geometry.NearestFace(host ?? throw new AgentException("\"host\" is needed."), p) ?? throw new AgentException("That element has no flat face near this point."); var n = face.FaceNormal; var side = Math.Abs(n.Z) < 0.9 ? XYZ.BasisZ : XYZ.BasisX; f = doc.Create.NewFamilyInstance(face, face.Project(p)?.XYZPoint ?? p, side - n * side.DotProduct(n), t); }
            else { f = doc.Create.NewFamilyInstance(p, t, level, how == "structural_column" ? StructuralType.Column : StructuralType.NonStructural); doc.Regenerate(); if (f.Location is LocationPoint lp && lp.Point.DistanceTo(p) > 1e-6) try { lp.Point = p; } catch (Autodesk.Revit.Exceptions.ApplicationException) { s.Warn("Revit placed it at its own height; check the elevation."); } } // some families count the height from the level
            if (a.Has("rotation_deg") && how != "in_wall") ElementTransformUtils.RotateElement(doc, f.Id, how == "on_face" ? Line.CreateUnbound(p, f.GetTotalTransform().BasisZ) : Line.CreateUnbound(p, XYZ.BasisZ), Rad(a.Num("rotation_deg"))); return Made(s, f);
        }

        object MepRun(Args a, RunState s)
        {
            var doc = Doc; var kind = a.Str("kind"); var l = LevelNamed(a.Str("level")); var p = a.Points("points").Select(x => Pt(x)).ToList(); var type = a.Str("type"); var system = a.Str("system"); ElementId Sys<T>(string what) where T : ElementType { var all = All<T>().ToList(); if (system != null) return Named(all, system, what).Id; return all.FirstOrDefault()?.Id ?? throw new AgentException($"The project has no {what}."); }
            Func<XYZ, XYZ, MEPCurve> make; switch (kind)
            {
                case "duct": { var t = TypeFor<DuctType>(type, "duct type", ElementTypeGroup.DuctType).Id; var y = Sys<MechanicalSystemType>("duct system type"); make = (u, v) => Duct.Create(doc, y, t, l.Id, u, v); break; }
                case "pipe": { var t = TypeFor<PipeType>(type, "pipe type", ElementTypeGroup.PipeType).Id; var y = Sys<PipingSystemType>("pipe system type"); make = (u, v) => Pipe.Create(doc, y, t, l.Id, u, v); break; }
                case "cable_tray": { var t = TypeFor<CableTrayType>(type, "cable tray type", ElementTypeGroup.CableTrayType).Id; make = (u, v) => CableTray.Create(doc, t, u, v, l.Id); break; }
                default: { var t = TypeFor<ConduitType>(type, "conduit type", ElementTypeGroup.ConduitType).Id; make = (u, v) => Conduit.Create(doc, t, u, v, l.Id); break; }
            }
            var runs = new List<MEPCurve>(); for (int i = 0; i + 1 < p.Count; i++) { if (p[i].DistanceTo(p[i + 1]) < Ft(5)) throw new AgentException($"Points {i + 1} and {i + 2} are too close together."); var c = make(p[i], p[i + 1]); void Size(string k, BuiltInParameter b) { if (!a.Has(k)) return; var x = c.get_Parameter(b); if (x == null || x.IsReadOnly) s.Warn($"This {kind.Replace('_', ' ')} takes no {k.Replace("_mm", "")}."); else x.Set(Ft(a.Num(k))); } Size("width_mm", kind == "cable_tray" ? BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM : BuiltInParameter.RBS_CURVE_WIDTH_PARAM); Size("height_mm", kind == "cable_tray" ? BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM : BuiltInParameter.RBS_CURVE_HEIGHT_PARAM); Size("diameter_mm", kind == "pipe" ? BuiltInParameter.RBS_PIPE_DIAMETER_PARAM : kind == "conduit" ? BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM : BuiltInParameter.RBS_CURVE_DIAMETER_PARAM); runs.Add(c); }
            doc.Regenerate(); Connector End(MEPCurve c, XYZ q) => c.ConnectorManager.Connectors.Cast<Connector>().Where(k => k.ConnectorType == ConnectorType.End).OrderBy(k => k.Origin.DistanceTo(q)).First(); int elbows = 0;
            for (int i = 0; i + 1 < runs.Count; i++) { using var t = new SubTransaction(doc); t.Start(); try { doc.Create.NewElbowFitting(End(runs[i], p[i + 1]), End(runs[i + 1], p[i + 1])); t.Commit(); elbows++; } catch (Autodesk.Revit.Exceptions.ApplicationException e) { t.RollBack(); s.Warn($"No elbow at point {i + 2}: {e.Message} Check the routing preferences of the type."); } }
            void Join(string k, MEPCurve c, XYZ q) { if (!a.Has(k)) return; var e = ById(a.Str(k)); var mine = End(c, q); var theirs = (e as FamilyInstance)?.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>().Where(x => !x.IsConnected && x.Domain == mine.Domain).OrderBy(x => x.Origin.DistanceTo(q)).FirstOrDefault(); if (theirs == null) { s.Warn($"{Id(e)} has no free connector of this kind."); return; } try { mine.ConnectTo(theirs); } catch (Autodesk.Revit.Exceptions.ApplicationException x) { s.Warn($"It is not connected to {Id(e)}: {x.Message}"); } } Join("from_equipment", runs[0], p[0]); Join("to_equipment", runs[runs.Count - 1], p[p.Count - 1]);
            var r = (Dictionary<string, object>)Made(s, runs.ToArray()); r["length_mm"] = Math.Round(Enumerable.Range(0, p.Count - 1).Sum(i => p[i].DistanceTo(p[i + 1])) * MM); r["elbows"] = (long)elbows; return r;
        }
    }
}
