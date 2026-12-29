// AutoCAD: the actions that only look.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace BIMja.Agent.AutoCAD
{
    internal sealed partial class Host
    {
        object Reading(string action, Args a, RunState s) => In<object>(t =>
        {
            switch (action)
            {
                case "drawing.summary":
                    {
                        var types = new Dictionary<string, long>(); var layers = new Dictionary<string, long>(); long n = 0;
                        foreach (ObjectId id in (BlockTableRecord)t.GetObject(Space(t, null), OpenMode.ForRead)) { if (!(t.GetObject(id, OpenMode.ForRead) is Entity e)) continue; n++; Up(types, TypeOf(e)); Up(layers, e.Layer); if ((n & 4095) == 0 && s.Cancelled()) throw new AgentException("Stopped."); }
                        Db.UpdateExt(true); var empty = n == 0;
                        return D("units", Db.Insunits.ToString(), "objects_in_model", n, "by_type", Top(types, 40), "by_layer", Top(layers, 60), "from", empty ? null : P(Db.Extmin), "to", empty ? null : P(Db.Extmax), "linetype_scale", Db.Ltscale, "annotation_scale", Db.Cannoscale?.Name, "current_layer", ((LayerTableRecord)t.GetObject(Db.Clayer, OpenMode.ForRead)).Name);
                    }
                case "drawing.check": return CheckDrawing(t, a.Int("limit", 20), s);
                case "layers.list":
                    {
                        var used = new Dictionary<ObjectId, long>(); foreach (var b in All<BlockTableRecord>(t, Db.BlockTableId)) if (!b.IsFromExternalReference && !b.IsDependent) foreach (ObjectId id in b) if (t.GetObject(id, OpenMode.ForRead) is Entity e) { used.TryGetValue(e.LayerId, out var k); used[e.LayerId] = k + 1; }
                        var l = All<LayerTableRecord>(t, Db.LayerTableId).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(x => (object)D("name", x.Name, "colour", ColourWords(x.Color), "linetype", ((LinetypeTableRecord)t.GetObject(x.LinetypeObjectId, OpenMode.ForRead)).Name, "lineweight_mm", (int)x.LineWeight < 0 ? null : (object)((int)x.LineWeight / 100.0), "off", x.IsOff ? (object)true : null, "frozen", x.IsFrozen ? (object)true : null, "locked", x.IsLocked ? (object)true : null, "no_plot", x.IsPlottable ? null : (object)true, "objects", used.TryGetValue(x.ObjectId, out var n) ? n : 0L, "description", string.IsNullOrEmpty(x.Description) ? null : x.Description)).ToList();
                        return D("count", (long)l.Count, "items", l);
                    }
                case "blocks.list":
                    {
                        var l = All<BlockTableRecord>(t, Db.BlockTableId).Where(b => !b.IsLayout && !b.IsAnonymous && !b.IsFromExternalReference && !b.IsDependent).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Select(b =>
                        {
                            var refs = b.GetBlockReferenceIds(true, false).Count + (b.IsDynamicBlock ? b.GetAnonymousBlockIds().Cast<ObjectId>().Sum(i => ((BlockTableRecord)t.GetObject(i, OpenMode.ForRead)).GetBlockReferenceIds(true, false).Count) : 0);
                            var tags = b.HasAttributeDefinitions ? b.Cast<ObjectId>().Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<AttributeDefinition>().Where(x => !x.Constant).Select(x => x.Tag).ToList() : null; return (object)D("name", b.Name, "inserted", (long)refs, "attributes", tags, "dynamic", b.IsDynamicBlock ? (object)true : null, "description", string.IsNullOrEmpty(b.Comments) ? null : b.Comments);
                        }).ToList();
                        return D("count", (long)l.Count, "items", l);
                    }
                case "layouts.list":
                    {
                        var l = Layouts(t).Select(x =>
                        {
                            var vps = ((BlockTableRecord)t.GetObject(x.BlockTableRecordId, OpenMode.ForRead)).Cast<ObjectId>().Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<Viewport>().Skip(1).Select(v => (object)D("handle", H(v.ObjectId), "centre", P(v.CenterPoint), "width", R(v.Width), "height", R(v.Height), "scale", R(v.CustomScale), "looks_at", new[] { R(v.ViewCenter.X), R(v.ViewCenter.Y) }, "locked", v.Locked)).ToList();
                            return (object)D("name", x.LayoutName, "device", x.PlotConfigurationName, "paper", x.CanonicalMediaName, "plot_style", x.CurrentStyleSheet, "viewports", x.ModelType ? null : vps);
                        }).ToList(); return D("count", (long)l.Count, "items", l);
                    }
                case "xrefs.list":
                    {
                        var l = new List<object>(); using (var g = Db.GetHostDwgXrefGraph(true)) for (int i = 1; i < g.NumNodes; i++) { var n = g.GetXrefNode(i); if (n.BlockTableRecordId.IsNull) continue; var b = (BlockTableRecord)t.GetObject(n.BlockTableRecordId, OpenMode.ForRead); l.Add(D("name", n.Name, "file", Path.GetFileName(b.PathName), "state", n.XrefStatus.ToString(), "overlay", b.IsFromOverlayReference, "nested", n.IsNested)); }
                        return D("count", (long)l.Count, "items", l);
                    }
                case "styles.list":
                    return D("text", All<TextStyleTableRecord>(t, Db.TextStyleTableId).Where(x => !x.IsShapeFile).Select(x => (object)D("name", x.Name, "font", string.IsNullOrEmpty(x.Font.TypeFace) ? x.FileName : x.Font.TypeFace, "height", x.TextSize)).ToList(), "dimension", All<DimStyleTableRecord>(t, Db.DimStyleTableId).Select(x => (object)D("name", x.Name, "text_height", x.Dimtxt, "scale", x.Dimscale, "decimals", (long)x.Dimdec)).ToList(), "linetypes", All<LinetypeTableRecord>(t, Db.LinetypeTableId).Select(x => x.Name).ToList(), "current_text", ((TextStyleTableRecord)t.GetObject(Db.Textstyle, OpenMode.ForRead)).Name, "current_dimension", ((DimStyleTableRecord)t.GetObject(Db.Dimstyle, OpenMode.ForRead)).Name);
                case "items.find":
                    {
                        var ids = Items(t, a.Obj("items"), s, false); s.Keep(ids); var most = Math.Max(0, a.Int("limit", 100)); return D("count", (long)ids.Count, "items", ids.Take(most).Select(i => (object)Short(t, t.GetObject(i, OpenMode.ForRead))).ToList(), "note", ids.Count > most ? $"Only the first {most} are listed; later steps use all {ids.Count}." : null);
                    }
                case "items.properties": { var ids = Items(t, a.Obj("items"), s); s.Keep(ids); return D("count", (long)ids.Count, "items", ids.Take(Math.Max(1, a.Int("limit", 10))).Select(i => (object)Long(t, t.GetObject(i, OpenMode.ForRead))).ToList()); }
                case "items.measure":
                    {
                        var by = a.Str("by", "layer"); var sums = new SortedDictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); int none = 0; var ids = Items(t, a.Obj("items"), s); s.Keep(ids);
                        foreach (var id in ids)
                        {
                            if (!(t.GetObject(id, OpenMode.ForRead) is Entity e)) continue; double len = 0, area = 0; var some = false;
                            try { if (e is Curve c) { len = c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam); some = true; if (c.Closed) area = c.Area; } else if (e is Hatch h) { area = h.Area; some = true; } else if (e is Autodesk.AutoCAD.DatabaseServices.Region g) { area = g.Area; some = true; } } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                            if (!some) { none++; continue; } var k = by == "layer" ? e.Layer : by == "type" ? TypeOf(e) : "all"; if (!sums.TryGetValue(k, out var x)) sums[k] = x = new double[3]; x[0]++; x[1] += len; x[2] += area;
                        }
                        if (none > 0) s.Warn($"{none} objects have no length or area."); return D("units", Db.Insunits.ToString(), "items", sums.Select(x => (object)D(by == "none" ? "group" : by, x.Key, "count", (long)x.Value[0], "length", R(x.Value[1]), "area", R(x.Value[2]))).ToList(), "length", R(sums.Values.Sum(x => x[1])), "area", R(sums.Values.Sum(x => x[2])));
                    }
                case "table.read":
                    {
                        var tb = Items(t, a.Obj("items"), s).Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<Table>().FirstOrDefault() ?? throw new AgentException("There is no table in these items."); return D("handle", H(tb.ObjectId), "rows", Enumerable.Range(0, tb.Rows.Count).Select(r => (object)Enumerable.Range(0, tb.Columns.Count).Select(c => (object)tb.Cells[r, c].GetTextString(FormatOption.IgnoreMtextFormat)).ToList()).ToList());
                    }
                case "interference.check": return Interference(t, a, s);
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        });

        static void Up(Dictionary<string, long> d, string k) { d.TryGetValue(k, out var n); d[k] = n + 1; }
        static Dictionary<string, object> Top(Dictionary<string, long> d, int most) { var r = d.OrderByDescending(x => x.Value).Take(most).ToDictionary(x => x.Key, x => (object)x.Value); if (d.Count > most) r["(others)"] = d.OrderByDescending(x => x.Value).Skip(most).Sum(x => x.Value); return r; }
        static IEnumerable<T> All<T>(Transaction t, ObjectId table) where T : DBObject => ((SymbolTable)t.GetObject(table, OpenMode.ForRead)).Cast<ObjectId>().Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<T>();
        static List<Layout> Layouts(Transaction t) => Entries((DBDictionary)t.GetObject(Db.LayoutDictionaryId, OpenMode.ForRead)).Select(e => (Layout)t.GetObject(e.Value, OpenMode.ForRead)).OrderBy(l => l.TabOrder).ToList();

        static Dictionary<string, object> Attributes(Transaction t, BlockReference b) => b.AttributeCollection.Cast<ObjectId>().Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<AttributeReference>().GroupBy(x => x.Tag).ToDictionary(g => g.Key, g => (object)(g.First().IsMTextAttribute ? g.First().MTextAttribute.Text : g.First().TextString));
        static Dictionary<string, object> Short(Transaction t, DBObject o)
        {
            var d = D("handle", H(o.ObjectId), "type", TypeOf(o)); if (!(o is Entity e)) return d; d["layer"] = e.Layer; var text = TextOf(e);
            if (e is BlockReference b) { d["block"] = BlockName(t, b); d["at"] = P(b.Position); if (b.AttributeCollection.Count > 0) d["attributes"] = Attributes(t, b); } else if (text != null) d["text"] = text.Length > 200 ? text.Substring(0, 200) + "..." : text; else if (e is Line l) { d["from"] = P(l.StartPoint); d["to"] = P(l.EndPoint); } else if (e is Circle c) { d["centre"] = P(c.Center); d["radius"] = R(c.Radius); }
            if (!d.ContainsKey("at") && !d.ContainsKey("from") && !d.ContainsKey("centre")) { var x = e.Bounds; if (x != null) { d["from"] = P(x.Value.MinPoint); d["to"] = P(x.Value.MaxPoint); } } return d;
        }
        static Dictionary<string, object> Long(Transaction t, DBObject o)
        {
            var d = Short(t, o); if (o is Entity e) { d["colour"] = ColourWords(e.Color); d["linetype"] = e.Linetype; d["linetype_scale"] = e.LinetypeScale; d["lineweight"] = e.LineWeight.ToString(); }
            if (o is Polyline p) { d["points"] = Enumerable.Range(0, Math.Min(500, p.NumberOfVertices)).Select(i => P(p.GetPoint3dAt(i))).ToList(); d["closed"] = p.Closed; }
            foreach (var x in o.GetType().GetProperties().Where(x => x.GetIndexParameters().Length == 0 && (x.PropertyType == typeof(double) || x.PropertyType == typeof(string) || x.PropertyType == typeof(bool) || x.PropertyType == typeof(int) || x.PropertyType.IsEnum || x.PropertyType == typeof(Point3d))))
                try { var v = x.GetValue(o, null); var k = x.Name; if (v == null || d.ContainsKey(k) || k.StartsWith("Is") && v is bool f && !f) continue; d[k] = v is Point3d q ? P(q) : v is double n ? R(n) : v is Enum ? v.ToString() : v is int i ? (long)i : v; } catch (Exception) { /* does not apply to this object */ }
            return d;
        }

        object CheckDrawing(Transaction t, int most, RunState s)
        {
            var found = new Dictionary<string, List<ObjectId>>(); void Say(string what, ObjectId id) { if (!found.TryGetValue(what, out var l)) found[what] = l = new List<ObjectId>(); l.Add(id); } var zero = Db.LayerZero;
            foreach (var l in Layouts(t)) foreach (ObjectId id in (BlockTableRecord)t.GetObject(l.BlockTableRecordId, OpenMode.ForRead))
            {
                if (!(t.GetObject(id, OpenMode.ForRead) is Entity e) || e is Viewport) continue;
                if (e.LayerId == zero) Say("On layer 0", id); if (!e.Color.IsByLayer) Say("Colour set on the object, not by layer", id); if (e is ProxyEntity) Say("Proxy object from a program that is not here", id); if (e.Layer.Equals("DEFPOINTS", StringComparison.OrdinalIgnoreCase) && !(e is DBPoint)) Say("On Defpoints, so it does not print", id);
                if (e is Line x && x.Length < 1e-9) Say("Line with no length", id); if (TextOf(e) is string w && w.Trim().Length == 0) Say("Empty text", id); if (e is BlockReference b && (Math.Abs(Math.Abs(b.ScaleFactors.X) - Math.Abs(b.ScaleFactors.Y)) > 1e-6)) Say("Block with different scales in x and y", id); if (e is Dimension m && !string.IsNullOrEmpty(m.DimensionText) && !m.DimensionText.Contains("<>")) Say("Dimension with typed-over text", id);
            }
            var xr = new List<object>(); using (var g = Db.GetHostDwgXrefGraph(true)) for (int i = 1; i < g.NumNodes; i++) { var n = g.GetXrefNode(i); if (n.XrefStatus != XrefStatus.Resolved) xr.Add($"{n.Name}: {n.XrefStatus}"); }
            s.Keep(found.Values.SelectMany(x => x).Distinct().ToList()); return D("problems", found.OrderByDescending(x => x.Value.Count).Select(x => (object)D("problem", x.Key, "count", (long)x.Value.Count, "handles", x.Value.Take(most).Select(H).ToList())).ToList(), "xrefs_not_loaded", xr, "in_words", found.Count + xr.Count == 0 ? "None of the usual problems were found." : null);
        }

        object Interference(Transaction t, Args a, RunState s)
        {
            List<Solid3d> Solids(string k) => Items(t, a.Obj(k), s).Select(i => t.GetObject(i, OpenMode.ForRead)).OfType<Solid3d>().ToList(); var one = Solids("a"); var same = !a.Has("b"); var two = same ? one : Solids("b"); if (one.Count == 0 || two.Count == 0) throw new AgentException("There are no 3D solids in these items."); var most = a.Int("limit", 200);
            var hits = new List<object>(); var ids = new List<ObjectId>(); long n = 0; var boxes = two.Select(x => x.Bounds).ToList();
            for (int i = 0; i < one.Count; i++)
            {
                if (s.Cancelled()) throw new AgentException("Stopped."); var bi = one[i].Bounds; if (bi == null) continue;
                for (int j = same ? i + 1 : 0; j < two.Count; j++)
                {
                    if (boxes[j] == null || one[i].ObjectId == two[j].ObjectId || !Touch(bi.Value, boxes[j].Value) || !one[i].CheckInterference(two[j])) continue;
                    n++; ids.Add(one[i].ObjectId); ids.Add(two[j].ObjectId); if (hits.Count < most) hits.Add(D("a", Short(t, one[i]), "b", Short(t, two[j]), "volume", Shared(one[i], two[j])));
                }
            }
            s.Keep(ids.Distinct().ToList()); return D("count", n, "items", hits, "compared", (long)one.Count * two.Count);
        }
        static bool Touch(Extents3d a, Extents3d b) => a.MinPoint.X <= b.MaxPoint.X && b.MinPoint.X <= a.MaxPoint.X && a.MinPoint.Y <= b.MaxPoint.Y && b.MinPoint.Y <= a.MaxPoint.Y && a.MinPoint.Z <= b.MaxPoint.Z && b.MinPoint.Z <= a.MaxPoint.Z;
        static object Shared(Solid3d a, Solid3d b) { try { using (var x = (Solid3d)a.Clone()) using (var y = (Solid3d)b.Clone()) { x.BooleanOperation(BooleanOperationType.BoolIntersect, y); return R(x.MassProperties.Volume); } } catch (Exception) { return null; } }
    }
}
