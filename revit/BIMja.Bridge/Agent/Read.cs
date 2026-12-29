// Revit: the actions that only look.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host
    {
        static readonly string[] Common = { "OST_Walls", "OST_Floors", "OST_Ceilings", "OST_Roofs", "OST_Doors", "OST_Windows", "OST_StructuralColumns", "OST_StructuralFraming", "OST_Columns", "OST_Furniture", "OST_DuctCurves", "OST_PipeCurves", "OST_CableTray", "OST_MechanicalEquipment", "OST_GenericModel", "OST_TitleBlocks" };
        static object CommonTypes() => Common.Select(Cat).ToDictionary(c => c.Name, c => (object)new FilteredElementCollector(Doc).WhereElementIsElementType().OfCategoryId(c.Id).Cast<ElementType>().Select(t => t.FamilyName + ": " + t.Name).Distinct().OrderBy(x => x).Take(40).ToList()).Where(x => ((List<string>)x.Value).Count > 0).ToDictionary(x => x.Key, x => x.Value);
        static object CommonParameters() { var r = new Dictionary<string, object>(); foreach (var c in Common.Concat(new[] { "OST_Rooms" }).Select(Cat)) { var e = new FilteredElementCollector(Doc).WhereElementIsNotElementType().OfCategoryId(c.Id).FirstElement(); if (e == null) continue; r[c.Name] = e.Parameters.Cast<Parameter>().Where(p => p.Definition != null).GroupBy(p => p.Definition.Name).OrderBy(g => g.Key).Take(60).ToDictionary(g => g.Key + (g.First().IsReadOnly ? " (worked out by Revit)" : ""), g => Value(g.First())); } return r; }

        object Reading(string action, Args a, RunState s)
        {
            var doc = Doc; List<object> L<T>(IEnumerable<T> all, Func<T, object> f) => all.Select(f).ToList(); object Listed(List<object> l, int most = int.MaxValue) => D("count", (long)l.Count, "items", l.Take(most).ToList(), "note", l.Count > most ? $"Only the first {most} are listed." : null);
            switch (action)
            {
                case "model.summary":
                    {
                        var by = new Dictionary<string, long>(); int n = 0; foreach (var e in new FilteredElementCollector(doc).WhereElementIsNotElementType()) { if ((++n & 4095) == 0 && s.Cancelled()) throw new AgentException("Stopped."); if (e.Category == null || e.Category.CategoryType != CategoryType.Model || e.ViewSpecific) continue; by.TryGetValue(e.Category.Name, out var k); by[e.Category.Name] = k + 1; } var info = doc.ProjectInformation; var base0 = BasePoint.GetProjectBasePoint(doc);
                        return D("title", doc.Title, "project", info?.Name, "number", info?.Number, "by_category", by.OrderByDescending(x => x.Value).Take(60).ToDictionary(x => x.Key, x => (object)x.Value), "phases", doc.Phases.Cast<Phase>().Select(p => p.Name).ToList(), "workshared", doc.IsWorkshared, "worksets", doc.IsWorkshared ? new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).Select(w => w.Name).ToList() : null, "project_base_point", P(base0?.Position), "shared_position_of_base_point", P(base0?.SharedPosition), "length_unit", doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId().TypeId, "warnings", (long)doc.GetWarnings().Count, "active_view", doc.ActiveView?.Name);
                    }
                case "items.find": { var l = Items(a.Obj("items"), s, false); Keep(s, l); var props = a.Has("parameters") ? a.Strings("parameters") : null; var most = Math.Max(0, a.Int("limit", 100)); return D("count", (long)l.Count, "items", l.Take(most).Select(e => (object)Short(e, props)).ToList(), "note", l.Count > most ? $"Only the first {most} are listed; later steps use all {l.Count}." : null); }
                case "items.parameters": { var l = Items(a.Obj("items"), s); Keep(s, l); Dictionary<string, object> Ps(Element e) => e.Parameters.Cast<Parameter>().Where(p => p.Definition != null).GroupBy(p => p.Definition.Name).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Value(g.First())); return D("count", (long)l.Count, "items", l.Take(Math.Max(1, a.Int("limit", 5))).Select(e => { var d = Short(e); d["parameters"] = Ps(e); if (doc.GetElement(e.GetTypeId()) is Element t) d["type_parameters"] = Ps(t); return (object)d; }).ToList()); }
                case "items.count_by":
                    {
                        var p = a.Need("parameter"); var sum = a.Str("sum"); var l = Items(a.Obj("items"), s); Keep(s, l); var by = l.GroupBy(e => Text(Read(e, p))).Select(g => (g.Key, n: (long)g.Count(), sum: sum == null ? 0 : g.Sum(e => Read(e, sum) is object v && Args.IsNum(v) ? Convert.ToDouble(v) : 0))).OrderByDescending(x => x.n).ToList(); var most = Math.Max(1, a.Int("limit", 100));
                        return D("parameter", p, "different", (long)by.Count, "total", (long)l.Count, "items", by.Take(most).Select(x => (object)D("value", x.Key.Length == 0 ? "(empty)" : x.Key, "count", x.n, "sum", sum == null ? null : (object)Math.Round(x.sum, 3))).ToList(), "sum", sum == null ? null : (object)Math.Round(by.Sum(x => x.sum), 3));
                    }
                case "types.list": { var c = Cat(a.Need("category")); var used = new FilteredElementCollector(doc).WhereElementIsNotElementType().OfCategoryId(c.Id).GroupBy(e => e.GetTypeId()).ToDictionary(g => g.Key, g => (long)g.Count()); return Listed(L(new FilteredElementCollector(doc).WhereElementIsElementType().OfCategoryId(c.Id).Cast<ElementType>().OrderBy(t => t.FamilyName).ThenBy(t => t.Name), t => D("id", Id(t), "family", t.FamilyName, "type", t.Name, "placed", used.TryGetValue(t.Id, out var n) ? n : 0L)), Math.Max(1, a.Int("limit", 200))); }
                case "levels.list": return D("levels", L(All<Level>().OrderBy(l => l.Elevation), l => D("id", Id(l), "name", l.Name, "elevation_mm", Mm(l.Elevation))), "grids", L(All<Grid>().OrderBy(g => g.Name), g => D("id", Id(g), "name", g.Name, "from", g.Curve.IsBound ? P(g.Curve.GetEndPoint(0)) : null, "to", g.Curve.IsBound ? P(g.Curve.GetEndPoint(1)) : null)));
                case "rooms.list":
                    {
                        IEnumerable<Room> l = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Cast<Room>(); if (a.Has("level")) { var lv = LevelNamed(a.Str("level")).Id; l = l.Where(r => r.LevelId == lv); } var all = l.OrderBy(r => r.Level?.Elevation ?? 0).ThenBy(r => r.Number).ToList(); Keep(s, all);
                        return Listed(L(all, r => D("id", Id(r), "number", r.Number, "name", r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString(), "level", r.Level?.Name, "area_m2", Math.Round(UnitUtils.ConvertFromInternalUnits(r.Area, UnitTypeId.SquareMeters), 2), "at", P((r.Location as LocationPoint)?.Point), "state", r.Location == null ? "not placed" : r.Area <= 0 ? "not enclosed, or the same space twice" : null)), Math.Max(1, a.Int("limit", 500)));
                    }
                case "views.list": { var all = All<View>().Where(v => v.ViewType != ViewType.ProjectBrowser && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal && !(v is ViewSheet) && !(v is ViewSchedule q && q.IsTitleblockRevisionSchedule)); if (a.Has("kind")) all = all.Where(v => Same(v.ViewType.ToString(), a.Str("kind"))); return Listed(L(all.OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name), v => D("id", Id(v), "name", v.Name, "kind", v.ViewType.ToString(), "template", v.IsTemplate ? (object)true : null, "level", v.GenLevel?.Name, "scale", v.ViewType == ViewType.Schedule || v.Scale == 0 ? null : (object)(long)v.Scale, "uses_template", v.ViewTemplateId == ElementId.InvalidElementId ? null : doc.GetElement(v.ViewTemplateId)?.Name)), Math.Max(1, a.Int("limit", 300))); }
                case "sheets.list": return Listed(L(All<ViewSheet>().Where(x => !x.IsTemplate).OrderBy(x => x.SheetNumber), x => D("id", Id(x), "number", x.SheetNumber, "name", x.Name, "views", x.GetAllPlacedViews().Select(i => doc.GetElement(i).Name).ToList(), "revision", x.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION)?.AsString(), "placeholder", x.IsPlaceholder ? (object)true : null)));
                case "links.list": return D("links", L(All<RevitLinkInstance>(), i => { var t = doc.GetElement(i.GetTypeId()) as RevitLinkType; return D("id", Id(i), "name", t?.Name ?? i.Name, "loaded", t != null && RevitLinkType.IsLoaded(doc, t.Id), "pinned", i.Pinned); }), "cad", L(All<ImportInstance>(), i => D("id", Id(i), "name", i.Category?.Name, "linked", i.IsLinked, "view", i.ViewSpecific ? doc.GetElement(i.OwnerViewId)?.Name : null)));
                case "warnings.list": { var by = doc.GetWarnings().GroupBy(w => w.GetDescriptionText()).OrderByDescending(g => g.Count()).ToList(); return D("count", (long)by.Sum(g => g.Count()), "items", by.Take(Math.Max(1, a.Int("limit", 50))).Select(g => (object)D("warning", g.Key, "count", (long)g.Count(), "elements", g.SelectMany(w => w.GetFailingElements()).Distinct().Take(20).Select(i => i.Value.ToString()).ToList())).ToList()); }
                case "schedule.read":
                    {
                        var v = Named(All<ViewSchedule>().Where(x => !x.IsTemplate), a.Need("schedule"), "schedule"); var t = v.GetTableData().GetSectionData(SectionType.Body); var most = Math.Max(1, a.Int("limit", 300)); var rows = new List<object>(); for (int r = 0; r < t.NumberOfRows && rows.Count < most; r++) rows.Add(Enumerable.Range(0, t.NumberOfColumns).Select(c => (object)v.GetCellText(SectionType.Body, r, c)).ToList()); return D("schedule", v.Name, "count", (long)t.NumberOfRows, "rows", rows, "note", t.NumberOfRows > most ? $"Only the first {most} rows." : null);
                    }
                case "interference.check":
                    {
                        var one = Items(a.Obj("a"), s); var two = Ids(Items(a.Obj("b"), s)); var most = Math.Max(1, a.Int("limit", 300)); var hits = new List<object>(); var seen = new HashSet<(ElementId, ElementId)>(); long n = 0; int no = 0;
                        foreach (var e in one) { if (s.Cancelled()) throw new AgentException("Stopped."); FilteredElementCollector c; try { c = new FilteredElementCollector(doc, two).Excluding(new[] { e.Id }).WherePasses(new ElementIntersectsElementFilter(e)); } catch (Autodesk.Revit.Exceptions.ArgumentException) { no++; continue; } foreach (var o in c) { if (!seen.Add(e.Id.Value < o.Id.Value ? (e.Id, o.Id) : (o.Id, e.Id))) continue; n++; if (hits.Count < most) hits.Add(D("a", Short(e), "b", Short(o))); } }
                        if (no > 0) s.Warn($"{no} elements have no solid to check."); Keep(s, seen.SelectMany(x => new[] { x.Item1, x.Item2 }).Distinct().Select(i => doc.GetElement(i))); return D("count", n, "items", hits, "note", n > most ? $"Only the first {most} are listed." : null);
                    }
                case "rfa.summary": return Rfa.Summary(doc); case "rfa.types": return Rfa.Types(doc); case "rfa.styles": return Rfa.Styles(doc);
                case "rfa.drawn": { var l = Rfa.Pick(doc, a).ToList(); Keep(s, l); var r = D("count", (long)l.Count); foreach (var x in Rfa.List(doc, l, Math.Max(1, a.Int("limit", 300)))) r[x.Key] = x.Value; return r; }
                case "view.picture": return Photo(a, s);
                case "titleblock.read": return Rfa.FromProject(doc, a, Math.Max(1, a.Int("limit", 600)));
                case "api.find": return ApiFind(a.Need("search"), Math.Max(1, a.Int("limit", 40)));
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }

        static object ApiFind(string search, int most)
        {
            var part = search.Split('.'); var member = part.Length > 1 ? part[part.Length - 1] : null; var type = part.Length > 1 ? part[part.Length - 2] : search; bool In(string x, string y) => x.IndexOf(y, StringComparison.OrdinalIgnoreCase) >= 0; string Sig(MethodInfo m) => $"{(m.IsStatic ? "" : "(on it) ")}{m.DeclaringType.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))}) gives {m.ReturnType.Name}"; var r = new List<string>(); const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var t in typeof(Element).Assembly.GetExportedTypes().Where(t => (t.Namespace ?? "").StartsWith("Autodesk.Revit.DB") || (t.Namespace ?? "").StartsWith("Autodesk.Revit.Creation")).OrderBy(t => !Same(t.Name, type)).ThenBy(t => t.Name.Length))
            {
                if (r.Count >= most) break; var hit = In(t.Name, type); if (hit && member == null) { r.Add("type " + t.FullName + (t.IsEnum ? ": " + string.Join(", ", Enum.GetNames(t).Take(25)) : "")); if (Same(t.Name, type) && !t.IsEnum) { r.AddRange(t.GetMethods(F).Where(m => !m.IsSpecialName).Select(Sig)); r.AddRange(t.GetProperties(F).Select(p => $"{t.Name}.{p.Name}: {p.PropertyType.Name}{(p.CanWrite ? "" : ", read only")}")); } }
                else if (hit) { r.AddRange(t.GetMethods(F).Where(m => !m.IsSpecialName && In(m.Name, member)).Select(Sig)); r.AddRange(t.GetProperties(F).Where(p => In(p.Name, member)).Select(p => $"{t.Name}.{p.Name}: {p.PropertyType.Name}{(p.CanWrite ? "" : ", read only")}")); }
                else if (member == null) r.AddRange(t.GetMethods(F).Where(m => !m.IsSpecialName && Same(m.Name, search)).Select(Sig));
            }
            return D("count", (long)r.Count, "items", r.Distinct().Take(most).ToList());
        }
    }
}
