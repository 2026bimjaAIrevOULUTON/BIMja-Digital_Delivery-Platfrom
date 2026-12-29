// AutoCAD's side of a task: the open drawing, how items are found, colours and layers. The actions are in Read.cs, Draw.cs and Change.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace BIMja.Agent.AutoCAD
{
    internal sealed partial class Host : IHost
    {
        public Ui.AgentUi Ui; public string App => "autocad"; public bool CanTakeBack => false;
        static Document Doc => AcApp.DocumentManager.MdiActiveDocument ?? throw new AgentException("Open a drawing in AutoCAD first."); static Database Db => Doc.Database; static Editor Ed => Doc.Editor;
        public void Post(Action work) => Plugin.Add(work); public Func<bool> Escape() => Ui.Escape();
        public bool Approve(TaskFile task, string from, IList<string> why) => Ui.Approve(task, from, why);
        public void Progress(string words, double part) => Ui.Progress(words, part);

        public Dictionary<string, object> Hello()
        {
            var d = AcApp.DocumentManager.MdiActiveDocument;
            return new Dictionary<string, object> { ["version"] = AcApp.Version.Major == 24 ? "2024" : AcApp.Version.Major == 26 ? "2027" : AcApp.Version.Minor == 1 ? "2026" : "2025", ["document"] = d == null ? null : Path.GetFileName(d.Name), ["document_id"] = d == null ? null : Folders.Mark(d.Database.FingerprintGuid + "|" + d.Name), ["units"] = d == null ? null : d.Database.Insunits.ToString() };
        }
        public IList<ContextSection> Sections { get; } = new[] {
            new ContextSection("summary", "Units, size, and how many objects there are"), new ContextSection("layers", "Layers"), new ContextSection("blocks", "Blocks and their attributes"), new ContextSection("layouts", "Layouts and viewports"), new ContextSection("xrefs", "Xrefs"),
            new ContextSection("styles", "Text and dimension styles, linetypes"), new ContextSection("check", "Usual problems (layer 0, missing xrefs and so on)", false), new ContextSection("selection", "What is selected now", false) };
        public Dictionary<string, object> Context(Args o, RunState s)
        {
            var want = o.Has("sections") ? o.Strings("sections") : Sections.Where(x => x.On).Select(x => x.Key).ToList(); var r = new Dictionary<string, object>(); var none = new Args(null);
            foreach (var k in want)
            {
                if (s.Cancelled()) throw new AgentException("Stopped.");
                try { r[k] = Section(k); } catch (Exception e) when (!(e is AgentException || e is OutOfMemoryException)) { r[k] = "Not read: " + Runner.Plain(e); } // the rest of the drawing is still worth having
            }
            return r;

            object Section(string k)
            {
                switch (k)
                {
                    case "summary": return Run("drawing.summary", none, s); case "layers": return Run("layers.list", none, s); case "blocks": return Run("blocks.list", none, s); case "layouts": return Run("layouts.list", none, s);
                    case "xrefs": return Run("xrefs.list", none, s); case "styles": return Run("styles.list", none, s); case "check": return Run("drawing.check", none, s);
                    case "selection": return Run("items.find", new Args(new Dictionary<string, object> { ["items"] = new Dictionary<string, object> { ["selection"] = true } }), s);
                    default: throw new AgentException($"There is no section \"{k}\". There is: {string.Join(", ", Sections.Select(x => x.Key))}.");
                }
            }
        }

        /// <summary>Everything runs inside one AutoCAD command (the button's, or BIMJAAGENTWORK), so one Undo takes it all back.</summary>
        sealed class OneCommand : IGroup { public void Commit() { } public void Dispose() { } }
        public IGroup Group(string title) => new OneCommand();

        // ------------------------------------------------------------------ helpers
        static T In<T>(Func<Transaction, T> work) { using (var t = Db.TransactionManager.StartTransaction()) { var r = work(t); t.Commit(); return r; } }
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) if (kv[i + 1] != null) d[(string)kv[i]] = kv[i + 1]; return d; }
        static double R(double v) => Math.Round(v, 4);
        static object P(Point3d p) => p.Z == 0 ? new[] { R(p.X), R(p.Y) } : new[] { R(p.X), R(p.Y), R(p.Z) };
        static Point3d Pt(double[] p) => new Point3d(p[0], p[1], p[2]); static Vector3d Vec(double[] p) => new Vector3d(p[0], p[1], p[2]);
        static double Rad(double deg) => deg * Math.PI / 180;
        static Regex Like(string pattern) => new Regex("^(?:" + string.Join("|", pattern.Split(',').Select(x => Regex.Escape(x.Trim()).Replace("\\*", ".*").Replace("\\?", "."))) + ")$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        static string H(ObjectId id) => id.Handle.ToString();

        static string TypeOf(DBObject e)
        {
            switch (e)
            {
                case Line _: return "line"; case Polyline _: case Polyline2d _: case Polyline3d _: return "polyline"; case Circle _: return "circle"; case Arc _: return "arc"; case Ellipse _: return "ellipse"; case Spline _: return "spline";
                case AttributeDefinition _: return "attribute"; case DBText _: return "text"; case MText _: return "mtext"; case Table _: return "table"; case BlockReference _: return "block"; case Hatch _: return "hatch"; case Dimension _: return "dimension"; case MLeader _: case Leader _: return "leader";
                case Solid3d _: return "solid"; case DBPoint _: return "point"; case Viewport _: return "viewport"; case RasterImage _: return "image"; default: return e.GetRXClass().DxfName?.ToLowerInvariant() ?? e.GetType().Name.ToLowerInvariant();
            }
        }
        /// <summary>A dictionary's entries for LINQ. Cast&lt;DBDictionaryEntry&gt;() fails with "Specified cast is not valid": the untyped enumerator it uses gives System.Collections.DictionaryEntry, only the typed foreach gives DBDictionaryEntry.</summary>
        static List<DBDictionaryEntry> Entries(DBDictionary d) { var l = new List<DBDictionaryEntry>(); foreach (DBDictionaryEntry e in d) l.Add(e); return l; }
        static ObjectId Space(Transaction t, string name)
        {
            if (string.IsNullOrEmpty(name) || name.Equals("model", StringComparison.OrdinalIgnoreCase)) return SymbolUtilityServices.GetBlockModelSpaceId(Db);
            var ls = (DBDictionary)t.GetObject(Db.LayoutDictionaryId, OpenMode.ForRead); foreach (DBDictionaryEntry e in ls) if (e.Key.Equals(name, StringComparison.OrdinalIgnoreCase)) return ((Layout)t.GetObject(e.Value, OpenMode.ForRead)).BlockTableRecordId;
            throw new AgentException($"There is no layout \"{name}\". There is: {string.Join(", ", Entries(ls).Select(e => e.Key))}.");
        }
        static string BlockName(Transaction t, BlockReference b) => ((BlockTableRecord)t.GetObject(b.IsDynamicBlock ? b.DynamicBlockTableRecord : b.BlockTableRecord, OpenMode.ForRead)).Name;
        static string TextOf(DBObject e) => e is DBText d ? d.TextString : e is MText m ? m.Text : e is MLeader l && l.ContentType == ContentType.MTextContent ? l.MText?.Text : null;

        /// <summary>The objects a selector means; see "items" in agent/actions/autocad.json.</summary>
        List<ObjectId> Items(Transaction t, Args sel, RunState s, bool need = true)
        {
            if (sel == null) throw new AgentException("\"items\" is needed."); foreach (var k in sel.D.Keys) if (!new[] { "handles", "layer", "type", "block", "text", "window", "space", "from", "selection", "all" }.Contains(k)) throw new AgentException($"\"{k}\" is not known in items. It takes: handles, layer, type, block, text, window, space, from, selection, all.");
            IEnumerable<ObjectId> ids;
            if (sel.Has("handles")) ids = sel.Strings("handles").Select(h => { if (long.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n) && Db.TryGetObjectId(new Handle(n), out var id) && !id.IsErased) return id; throw new AgentException($"There is no object with the handle {h}."); }).ToList();
            else if (sel.Has("from")) ids = s.From(sel.Str("from")).Cast<ObjectId>().Where(i => i.IsValid && !i.IsErased).ToList();
            else if (sel.Bool("selection")) { var r = Ed.SelectImplied(); if (r.Status != PromptStatus.OK) { if (need) throw new AgentException("Nothing is selected in AutoCAD."); return new List<ObjectId>(); } ids = r.Value.GetObjectIds(); }
            else if (sel.Bool("all") || sel.Has("layer") || sel.Has("type") || sel.Has("block") || sel.Has("text") || sel.Has("window") || sel.Has("space")) { var spaces = sel.Has("space") ? new[] { Space(t, sel.Str("space")) } : new[] { Space(t, null) }.Concat(Entries((DBDictionary)t.GetObject(Db.LayoutDictionaryId, OpenMode.ForRead)).Where(e => e.Key != "Model").Select(e => ((Layout)t.GetObject(e.Value, OpenMode.ForRead)).BlockTableRecordId)).ToArray(); ids = spaces.SelectMany(b => ((BlockTableRecord)t.GetObject(b, OpenMode.ForRead)).Cast<ObjectId>()); }
            else throw new AgentException("\"items\" should say which: handles, layer, type, block, text, window, from, selection or all.");
            Regex layer = sel.Has("layer") ? Like(sel.Str("layer")) : null, block = sel.Has("block") ? Like(sel.Str("block")) : null, text = sel.Has("text") ? Like(sel.Str("text")) : null; var types = sel.Has("type") ? new HashSet<string>(sel.Str("type").Split(',').Select(x => x.Trim().ToLowerInvariant())) : null;
            Extents3d? win = null; if (sel.Has("window")) { var w = sel.Points("window"); var e = new Extents3d(); e.AddPoint(Pt(w[0])); e.AddPoint(Pt(w[1])); win = e; }
            var papers = Papers(t); var list = new List<ObjectId>(); int seen = 0;
            foreach (var id in ids)
            {
                if (papers.Contains(id)) continue;
                if ((++seen & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped.");
                if (layer != null || block != null || text != null || types != null || win != null)
                {
                    if (!(t.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    if (layer != null && !layer.IsMatch(e.Layer) || types != null && !types.Contains(TypeOf(e)) || block != null && !(e is BlockReference b && block.IsMatch(BlockName(t, b))) || text != null && !(TextOf(e) is string x && text.IsMatch(x))) continue;
                    if (win != null) { var b2 = e.Bounds; if (b2 == null || b2.Value.MinPoint.X < win.Value.MinPoint.X || b2.Value.MinPoint.Y < win.Value.MinPoint.Y || b2.Value.MaxPoint.X > win.Value.MaxPoint.X || b2.Value.MaxPoint.Y > win.Value.MaxPoint.Y) continue; }
                }
                list.Add(id);
            }
            if (need && list.Count == 0) throw new AgentException("Nothing in the drawing matches these items: " + Json.Write(sel.D)); return list;
        }
        /// <summary>The first viewport of each layout is the sheet itself. It is never an object to change, copy or delete.</summary>
        static HashSet<ObjectId> Papers(Transaction t)
        {
            var r = new HashSet<ObjectId>(); foreach (DBDictionaryEntry e in (DBDictionary)t.GetObject(Db.LayoutDictionaryId, OpenMode.ForRead)) { var l = (Layout)t.GetObject(e.Value, OpenMode.ForRead); if (l.ModelType) continue; foreach (ObjectId id in (BlockTableRecord)t.GetObject(l.BlockTableRecordId, OpenMode.ForRead)) if (t.GetObject(id, OpenMode.ForRead) is Viewport) { r.Add(id); break; } } return r;
        }
        /// <summary>Entities ready to change. Objects on locked layers are left out and said.</summary>
        List<Entity> ToChange(Transaction t, Args a, RunState s, string key = "items")
        {
            var l = new List<Entity>(); int locked = 0; var ids = Items(t, a.Obj(key), s); s.Keep(ids);
            foreach (var id in ids) { if (!(t.GetObject(id, OpenMode.ForRead) is Entity e)) continue; if (((LayerTableRecord)t.GetObject(e.LayerId, OpenMode.ForRead)).IsLocked) { locked++; continue; } if (!s.Dry) e.UpgradeOpen(); l.Add(e); }
            if (locked > 0) s.Warn($"{locked} objects are on locked layers and stay as they are."); return l;
        }

        static Color Colour(object v)
        {
            if (v is long n) { if (n < 0 || n > 256) throw new AgentException("A colour number is 1 to 255."); return Color.FromColorIndex(ColorMethod.ByAci, (short)n); }
            var s = (v as string ?? "").Trim().ToLowerInvariant(); if (s == "bylayer") return Color.FromColorIndex(ColorMethod.ByLayer, 256); if (s == "byblock") return Color.FromColorIndex(ColorMethod.ByBlock, 0);
            if (Regex.IsMatch(s, "^#[0-9a-f]{6}$")) return Color.FromRgb(Convert.ToByte(s.Substring(1, 2), 16), Convert.ToByte(s.Substring(3, 2), 16), Convert.ToByte(s.Substring(5, 2), 16));
            var i = Array.IndexOf(new[] { "", "red", "yellow", "green", "cyan", "blue", "magenta", "white" }, s); if (i > 0) return Color.FromColorIndex(ColorMethod.ByAci, (short)i); throw new AgentException($"\"{v}\" is not a colour: use 1 to 255, #RRGGBB or bylayer.");
        }
        static string ColourWords(Color c) => c.IsByLayer ? "bylayer" : c.IsByBlock ? "byblock" : c.IsByColor ? $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}" : c.ColorIndex.ToString(CultureInfo.InvariantCulture);
        static LineWeight Weight(double mm) { var n = (int)Math.Round(mm * 100); return Enum.GetValues(typeof(LineWeight)).Cast<LineWeight>().Where(w => (int)w >= 0).OrderBy(w => Math.Abs((int)w - n)).First(); }

        static ObjectId Layer(Transaction t, string name, bool make = true)
        {
            var lt = (LayerTable)t.GetObject(Db.LayerTableId, OpenMode.ForRead); if (lt.Has(name)) return lt[name]; if (!make) throw new AgentException($"There is no layer \"{name}\".");
            try { SymbolUtilityServices.ValidateSymbolName(name, false); } catch (System.Exception) { throw new AgentException($"\"{name}\" cannot be a layer name."); }
            lt.UpgradeOpen(); var l = new LayerTableRecord { Name = name }; var id = lt.Add(l); t.AddNewlyCreatedDBObject(l, true); return id;
        }
        static ObjectId Linetype(Transaction t, string name)
        {
            var lt = (LinetypeTable)t.GetObject(Db.LinetypeTableId, OpenMode.ForRead); if (lt.Has(name)) return lt[name];
            foreach (var f in new[] { "acad.lin", "acadiso.lin" }) try { Db.LoadLineTypeFile(name, f); if (lt.Has(name)) return lt[name]; } catch (Autodesk.AutoCAD.Runtime.Exception) { } throw new AgentException($"The linetype \"{name}\" is not in the drawing or in acad.lin.");
        }
        static ObjectId Style(Transaction t, ObjectId table, string name, string what) { var st = (SymbolTable)t.GetObject(table, OpenMode.ForRead); if (st.Has(name)) return st[name]; throw new AgentException($"There is no {what} \"{name}\". There is: {string.Join(", ", st.Cast<ObjectId>().Select(i => ((SymbolTableRecord)t.GetObject(i, OpenMode.ForRead)).Name).Take(30))}."); }

        /// <summary>Puts new objects into the drawing with the layer and colour of the step, and says their handles.</summary>
        object Add(Transaction t, Args a, RunState s, params Entity[] made)
        {
            var sp = (BlockTableRecord)t.GetObject(Space(t, a.Str("space")), OpenMode.ForWrite); var ids = new List<ObjectId>();
            foreach (var e in made) { if (e.Database == null && !(e is DBText || e is MText || e is Dimension || e is MLeader || e is Table)) e.SetDatabaseDefaults(Db); if (a.Has("layer")) e.LayerId = Layer(t, a.Str("layer")); if (a.Has("colour")) e.Color = Colour(a["colour"]); if (e.ObjectId.IsNull) { sp.AppendEntity(e); t.AddNewlyCreatedDBObject(e, true); } ids.Add(e.ObjectId); }
            s.Keep(ids); return D("handle", H(ids[0]), "handles", ids.Select(H).ToList(), "count", (long)ids.Count);
        }
        static object Count(int n, string words) => D("count", (long)n, "in_words", $"{n} {words}");

        public object Run(string action, Args a, RunState s)
        {
            switch (action.Substring(0, action.IndexOf('.') < 0 ? action.Length : action.IndexOf('.')))
            {
                case "drawing": case "layers": case "blocks": case "layouts": case "xrefs": case "styles": case "table": case "interference": return Reading(action, a, s);
                case "draw": return Drawing(action, a, s);
                case "items": return action == "items.find" || action == "items.properties" || action == "items.measure" ? Reading(action, a, s) : Changing(action, a, s);
                default: return Changing(action, a, s);
            }
        }
    }
}
