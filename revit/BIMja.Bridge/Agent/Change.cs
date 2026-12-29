// Revit: changes to elements and parameters.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;
using BIMja.Bridge;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host
    {
        /// <summary>Elements to change: pinned ones stay where they are, and what someone else has checked out is said.</summary>
        static List<Element> Free(List<Element> l, RunState s, bool move = false)
        {
            if (Doc.IsWorkshared) { var others = l.Where(e => WorksharingUtils.GetCheckoutStatus(Doc, e.Id) == CheckoutStatus.OwnedByOtherUser).ToList(); if (others.Count > 0) { s.Warn($"{others.Count} elements are checked out by someone else and stay as they are."); l = l.Except(others).ToList(); } }
            if (move) { var pinned = l.Where(e => e.Pinned).ToList(); if (pinned.Count > 0) { s.Warn($"{pinned.Count} elements are pinned and stay where they are."); l = l.Where(e => !e.Pinned).ToList(); } } if (l.Count == 0) throw new AgentException("None of these elements can be changed now."); return l;
        }

        object Changing(string action, Args a, RunState s)
        {
            var doc = Doc; List<Element> Those(bool move = false) { var l = Free(Items(a.Obj("items"), s), s, move); Keep(s, l); return l; }
            switch (action)
            {
                case "items.move": { var l = Those(true); if (!s.Dry) ElementTransformUtils.MoveElements(doc, Ids(l), Pt(a.Point("by"))); return Count(l.Count, s.Dry ? "elements to move" : "elements moved"); }
                case "items.copy":
                    {
                        var l = Items(a.Obj("items"), s); if (a.Has("to_levels") == a.Has("by")) throw new AgentException("Give \"by\", or \"to_levels\"."); var made = new List<ElementId>();
                        if (a.Has("by")) { var n = Math.Max(1, a.Int("count", 1)); if ((long)n * l.Count > 20000) throw new AgentException("That would make more than 20,000 elements."); if (s.Dry) return Count((long)n * l.Count, "copies"); var v = Pt(a.Point("by")); for (int i = 1; i <= n; i++) made.AddRange(ElementTransformUtils.CopyElements(doc, Ids(l), v * i)); }
                        else
                        {
                            var to = a.Strings("to_levels").Select(LevelNamed).ToList(); if (s.Dry) return Count((long)to.Count * l.Count, "copies"); foreach (var g in l.GroupBy(e => LevelOf(e)?.Id)) { var from = g.Key == null ? null : doc.GetElement(g.Key) as Level; if (from == null) { s.Warn($"{g.Count()} elements have no level and were not copied."); continue; } foreach (var lv in to.Where(x => x.Id != from.Id)) {
                                // together, so that a wall and its doors stay together; then each copy is matched to the one it came from
                                var up = new XYZ(0, 0, lv.Elevation - from.Elevation); var ids = ElementTransformUtils.CopyElements(doc, Ids(g.ToList()), up); made.AddRange(ids); var was = g.Concat(g.OfType<HostObject>().SelectMany(h => h.FindInserts(true, false, false, false)).Select(i => doc.GetElement(i)).Where(x => x != null)).ToList();
                                foreach (var x in ids.Select(i => doc.GetElement(i)).Where(x => x != null)) { var at = Place(x); var e = at == null ? null : was.FirstOrDefault(y => y.GetTypeId() == x.GetTypeId() && y.Category?.Id == x.Category?.Id && Place(y) is XYZ q && (q + up).DistanceTo(at) < 0.01); if (e != null) OnLevel(e, x, lv); }
                            } }
                        }
                        var all = made.Select(i => doc.GetElement(i)).Where(e => e != null).ToList(); Keep(s, all); return D("count", (long)all.Count, "ids", all.Take(200).Select(Id).ToList(), "in_words", $"{all.Count} copies made");
                    }
                case "items.rotate": { var l = Those(true); if (s.Dry) return Count(l.Count, "elements to rotate"); var p = a.Has("about_point") ? Pt(a.Point("about_point")) : Place(l[0]) ?? throw new AgentException("\"about_point\" is needed: the first element has no place of its own."); ElementTransformUtils.RotateElements(doc, Ids(l), Line.CreateUnbound(p, XYZ.BasisZ), Rad(a.Num("angle_deg"))); return Count(l.Count, "elements rotated"); }
                case "items.mirror": { var l = Items(a.Obj("items"), s); XYZ p = Pt(Flat(a.Point("from"))), q = Pt(Flat(a.Point("to"))); if (p.IsAlmostEqualTo(q)) throw new AgentException("The mirror line needs two different points."); if (!ElementTransformUtils.CanMirrorElements(doc, Ids(l))) throw new AgentException("Revit cannot mirror one of these elements."); if (s.Dry) return Count(l.Count, "elements to mirror"); var made = ElementTransformUtils.MirrorElements(doc, Ids(l), Plane.CreateByNormalAndOrigin((q - p).CrossProduct(XYZ.BasisZ).Normalize(), p), true).Select(i => doc.GetElement(i)).Where(e => e != null).ToList(); Keep(s, made); return Count(made.Count, "mirrored copies made"); }
                case "items.join": { var one = Items(a.Obj("a"), s); var two = Ids(Items(a.Obj("b"), s)); int n = 0, no = 0; foreach (var e in one) foreach (var o in new FilteredElementCollector(doc, two).Excluding(new[] { e.Id }).WherePasses(new BoundingBoxIntersectsFilter(Near(e))).ToList()) { if (JoinGeometryUtils.AreElementsJoined(doc, e, o)) continue; try { JoinGeometryUtils.JoinGeometry(doc, e, o); n++; } catch (Autodesk.Revit.Exceptions.ApplicationException) { no++; } } if (no > 0) s.Warn($"{no} pairs do not touch or cannot be joined."); return Count(n, "pairs joined"); }
                case "items.type":
                    {
                        var l = Those(); var by = l.GroupBy(e => e.Category.Id).ToList(); int n = 0; foreach (var g in by) { var t = AnyType(g.First().Category, a.Str("family") ?? (g.Select(Family).Distinct().Count() == 1 && new FilteredElementCollector(doc).WhereElementIsElementType().OfCategoryId(g.Key).Cast<ElementType>().Any(x => Same(x.FamilyName, Family(g.First())) && Same(x.Name, a.Str("type"))) ? Family(g.First()) : null), a.Need("type")); foreach (var e in g) { if (!e.IsValidType(t.Id)) { s.Warn($"{Short(e)["category"]} {Id(e)} cannot be a {t.Name}."); continue; } n++; if (!s.Dry) e.ChangeTypeId(t.Id); } } return Count(n, s.Dry ? "elements to change" : "elements changed");
                    }
                case "items.pin": { var l = Those(); var pin = a.Bool("pinned", true); if (!s.Dry) foreach (var e in l) if (e.Pinned != pin) e.Pinned = pin; return Count(l.Count, pin ? "elements pinned" : "elements unpinned"); }
                case "items.workset":
                    {
                        if (!doc.IsWorkshared) throw new AgentException("This project is not workshared, so it has no worksets."); var l = Those(); if (s.Dry) return Count(l.Count, "elements to put on it"); var name = a.Need("workset"); var w = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).FirstOrDefault(x => Same(x.Name, name)) ?? Workset.Create(doc, name); int n = 0; foreach (var e in l) { var p = e.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM); if (p == null || p.IsReadOnly) continue; p.Set(w.Id.IntegerValue); n++; } if (n < l.Count) s.Warn($"{l.Count - n} elements follow another one and keep its workset."); return Count(n, $"elements on {w.Name}");
                    }
                case "items.phase":
                    {
                        var l = Those(); if (!a.Has("created") && !a.Has("demolished")) throw new AgentException("Give \"created\" or \"demolished\"."); Phase Ph(string n) => doc.Phases.Cast<Phase>().FirstOrDefault(p => Same(p.Name, n)) ?? throw new AgentException($"There is no phase \"{n}\". There is: {string.Join(", ", doc.Phases.Cast<Phase>().Select(p => p.Name))}."); var c = a.Has("created") ? Ph(a.Str("created")).Id : null; var d = !a.Has("demolished") ? null : Same(a.Str("demolished"), "none") ? ElementId.InvalidElementId : Ph(a.Str("demolished")).Id; if (s.Dry) return Count(l.Count, "elements to change"); int no = 0; foreach (var e in l) { bool Set(BuiltInParameter b, ElementId i) { if (i == null) return true; var p = e.get_Parameter(b); return p != null && !p.IsReadOnly && p.Set(i); } if (!(Set(BuiltInParameter.PHASE_CREATED, c) & Set(BuiltInParameter.PHASE_DEMOLISHED, d))) no++; } if (no > 0) s.Warn($"{no} elements have no phase of their own."); return Count(l.Count - no, "elements changed");
                    }
                case "items.delete":
                    {
                        var l = Those(true); if (s.Dry) return Count(l.Count, "elements to delete, with what depends on them"); s.Kept.Remove(s.StepId); var view = doc.ActiveView?.Id; if (l.Any(e => e.Id == view)) throw new AgentException("The open view cannot be deleted."); var gone = doc.Delete(Ids(l)); return D("count", (long)l.Count, "with_what_depends_on_them", (long)gone.Count, "in_words", $"{l.Count} elements deleted" + (gone.Count > l.Count ? $", and {gone.Count - l.Count} that depended on them" : ""));
                    }
                case "parameter.set":
                    {
                        var l = Those(); var v = a.Obj("values").D; if (v.Count == 0) throw new AgentException("\"values\" is empty."); var type = a.Str("of", "element") == "type"; var on = type ? l.Select(e => e is ElementType ? e : doc.GetElement(e.GetTypeId())).Where(e => e != null).GroupBy(e => e.Id).Select(g => g.First()).ToList() : l; int n = 0; var missing = new Dictionary<string, int>();
                        foreach (var e in on) foreach (var x in v) { var p = Find(e, x.Key); if (p == null) { missing.TryGetValue(x.Key, out var m); missing[x.Key] = m + 1; continue; } if (s.Dry) { if (p.IsReadOnly) throw new AgentException($"Revit works out \"{x.Key}\" itself, so it cannot be filled in."); } else Put(p, x.Value); n++; }
                        foreach (var m in missing) if (m.Value == on.Count) throw new AgentException($"None of these {(type ? "types" : "elements")} has a parameter \"{m.Key}\"." + (type ? "" : " It may belong to the type: say \"of\": \"type\".")); else s.Warn($"{m.Value} have no parameter \"{m.Key}\"."); return Count(n, $"values {(s.Dry ? "to fill in" : "filled in")} on {on.Count} {(type ? "types" : "elements")}");
                    }
                case "parameter.number":
                    {
                        var l = Those(); var order = a.Str("order", "left_to_right"); if (order != "as_found") { double X(Element e) => Place(e)?.X ?? 0; double Y(Element e) => -(Place(e)?.Y ?? 0); var band = Ft(500); l = (order == "left_to_right" ? l.OrderBy(e => LevelOf(e)?.Elevation ?? 0).ThenBy(e => Math.Round(X(e) / band)).ThenBy(Y) : l.OrderBy(e => LevelOf(e)?.Elevation ?? 0).ThenBy(e => Math.Round(Y(e) / band)).ThenBy(X)).ToList(); }
                        var name = a.Str("parameter", "Mark"); long no = a.Int("start", 1); var digits = Math.Max(1, Math.Min(10, a.Int("digits", 3))); string N(long i) => a.Str("prefix", "") + i.ToString("D" + digits, CultureInfo.InvariantCulture); foreach (var e in l) { var p = Find(e, name) ?? throw new AgentException($"{Id(e)} has no parameter \"{name}\"."); if (p.IsReadOnly) throw new AgentException($"\"{name}\" cannot be filled in."); if (!s.Dry) Put(p, p.StorageType == StorageType.String ? N(no) : (object)no); no++; } return D("count", (long)l.Count, "first", N(a.Int("start", 1)), "last", N(no - 1));
                    }
                case "parameter.create":
                    {
                        var g = a.Str("group", "data"); var made = Params.Apply(doc.Application, doc, new JsonObject { ["scope"] = "shared", ["name"] = a.Need("name"), ["spec"] = a.Str("kind", "text"), ["binding"] = a.Str("of", "element") == "type" ? "type" : "instance", ["group"] = g == "ifc" ? "IFC" : g == "identity_data" ? "Identity Data" : "Data", ["categories"] = new JsonArray(a.Strings("categories").Select(c => (JsonNode)Cat(c).BuiltInCategory.ToString()).ToArray()) }, s.Warnings); return D("parameter", a.Str("name"), "id", made == null ? null : Id(made), "categories", a.Strings("categories"));
                    }
                case "project.info": { var v = a.Obj("values").D; foreach (var x in v) Put(Find(doc.ProjectInformation, x.Key) ?? throw new AgentException($"Project Information has no \"{x.Key}\". It has: {string.Join(", ", doc.ProjectInformation.Parameters.Cast<Parameter>().Where(p => !p.IsReadOnly).Select(p => p.Definition.Name).OrderBy(n => n))}."), x.Value); return Count(v.Count, "values filled in"); }
                case "purge": { var l = doc.GetUnusedElements(new HashSet<ElementId>()); if (s.Dry) return Count(l.Count, "unused things to remove, perhaps more after them"); int n = 0; for (int round = 0; round < 5 && l.Count > 0; round++) { int was = n; foreach (var i in l) if (doc.GetElement(i) != null) { using var t = new SubTransaction(doc); t.Start(); try { doc.Delete(i); t.Commit(); n++; } catch (Autodesk.Revit.Exceptions.ApplicationException) { t.RollBack(); } } if (n == was) break; l = doc.GetUnusedElements(new HashSet<ElementId>()); } return Count(n, "unused things removed"); }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        static Outline Near(Element e) { var b = e.get_BoundingBox(null) ?? throw new AgentException($"{Id(e)} has no geometry to join."); var d = new XYZ(0.02, 0.02, 0.02); return new Outline(b.Min - d, b.Max + d); }
        /// <summary>A copy on another level belongs to that level, with the same offsets as the first one.</summary>
        static void OnLevel(Element from, Element copy, Level to)
        {
            var offsets = new[] { BuiltInParameter.WALL_BASE_OFFSET, BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM, BuiltInParameter.INSTANCE_ELEVATION_PARAM, BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM, BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM, BuiltInParameter.ROOF_LEVEL_OFFSET_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM };
            foreach (var b in LevelAt) { var p = copy.get_Parameter(b); if (p == null || p.IsReadOnly || p.StorageType != StorageType.ElementId || p.AsElementId() == to.Id) continue; try { p.Set(to.Id); } catch (Autodesk.Revit.Exceptions.ApplicationException) { } } foreach (var b in offsets) { var p = copy.get_Parameter(b); var q = from.get_Parameter(b); if (p != null && q != null && !p.IsReadOnly && p.StorageType == StorageType.Double) try { p.Set(q.AsDouble()); } catch (Autodesk.Revit.Exceptions.ApplicationException) { } }
        }
    }
}
