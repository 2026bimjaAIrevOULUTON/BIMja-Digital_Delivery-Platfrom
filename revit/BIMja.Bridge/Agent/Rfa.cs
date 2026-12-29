// Revit: an open family file (.rfa), title blocks first. What a chat has to know before it changes one, with a place and an id for everything drawn.
// Nothing here needs a project, and everything takes the document it works on: the title block of a sheet is read from a copy of its family.
// The tests run this file and RfaWork.cs on a make-believe family (tests/revit-family), so they use nothing of the rest of the add-in.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace BIMja.Agent.Revit
{
    internal static partial class Rfa
    {
        const double MM = 304.8; static double Ft(double mm) => mm / MM; static double Mm(double ft) => Math.Round(ft * MM, 2); static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static double[] P(XYZ p) => p == null ? null : Math.Abs(p.Z) < 1e-7 ? new[] { Mm(p.X), Mm(p.Y) } : new[] { Mm(p.X), Mm(p.Y), Mm(p.Z) }; static string Id(Element e) => e.Id.Value.ToString(CultureInfo.InvariantCulture);
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) if (kv[i + 1] != null) d[(string)kv[i]] = kv[i + 1]; return d; }
        /// <summary>A context is worth having without the one thing that Revit does not answer for: some of its properties are errors where they do not apply.</summary>
        static T Safe<T>(Func<T> of, T or = default) { try { return of(); } catch (Exception e) when (!(e is OutOfMemoryException) && !(e is AgentException)) { return or; } }
        static IEnumerable<T> All<T>(Document d) where T : Element => new FilteredElementCollector(d).OfClass(typeof(T)).Cast<T>();
        /// <summary>A document's title without .rfa or .rvt: Revit adds it or not, as Windows shows file endings.</summary>
        static string Bare(string title) => title.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase) || title.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? title.Substring(0, title.Length - 4) : title;
        static string Words(string s) => (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');

        /// <summary>Why an action does not fit what is open: a family has no rooms and sheets, and a project has no types of its own to fill in. null when it fits.</summary>
        public static string Refuses(Document d, ActionSpec x) => x.In == "both" || d.IsFamilyDocument == (x.In == "family") ? null
            : d.IsFamilyDocument ? $"\"{x.Name}\" works in a project, and the family \"{d.Title}\" is open. Go to the project's window and run it there."
            : $"\"{x.Name}\" works in a family file (.rfa), and the project \"{d.Title}\" is open. Open the family first; for a title block, select it on the sheet and press Edit Family.";

        // ------------------------------------------------------------------ what is drawn
        public static readonly string[] Kinds = { "line", "text", "label", "region", "image", "cad", "nested", "schedule", "dimension", "reference_plane", "form", "connector" };
        /// <summary>What an element is, in the words a chat uses; null for what a person does not see as something drawn (sketches, constraints, views).</summary>
        public static string Kind(Element e)
        {
            switch (e)
            {
                case TextNote _: return "text"; case TextElement _: return "label"; // a label has no class of its own before Revit 2027: it is the text element that is not a note
                case CurveElement _: return e.Category?.BuiltInCategory == BuiltInCategory.OST_SketchLines ? null : "line"; case FilledRegion _: return "region"; case ImageInstance _: return "image"; case ImportInstance _: return "cad"; case FamilyInstance _: return "nested";
                case ScheduleSheetInstance _: return "schedule"; case Dimension d: return d.View == null && LabelOf(d) == null ? null : "dimension"; case ReferencePlane _: return "reference_plane"; case GenericForm _: return "form"; case ConnectorElement _: return "connector"; default: return null;
            }
        }
        static FamilyParameter LabelOf(Dimension d) => Safe(() => d.FamilyLabel); // Revit refuses the question for a dimension that cannot have one
        static HashSet<string> KindsOf(IEnumerable<string> want)
        {
            var r = new HashSet<string>(); foreach (var w in want) { var k = w.Trim().ToLowerInvariant().Replace(' ', '_'); if (k == "all") { r.UnionWith(Kinds); continue; } if (!Kinds.Contains(k) && k.EndsWith("s")) k = k.Substring(0, k.Length - 1); if (!Kinds.Contains(k)) throw new AgentException($"\"{w}\" is no kind of thing in a family. There is: {string.Join(", ", Kinds)}, all."); r.Add(k); } return r;
        }
        public static IEnumerable<Element> Drawn(Document d) => new FilteredElementCollector(d).WhereElementIsNotElementType().Where(e => Kind(e) != null);
        /// <summary>The place an element takes, in mm: [left, bottom, right, top].</summary>
        public static double[] Box(Document d, Element e) => Safe(() => BoxOf(d, e));
        static double[] BoxOf(Document d, Element e)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue; void Add(XYZ p) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
            if (e is CurveElement c) { if (c.GeometryCurve is Arc a && !a.IsBound) { var r = new XYZ(a.Radius, a.Radius, 0); Add(a.Center - r); Add(a.Center + r); } else foreach (var p in c.GeometryCurve.Tessellate()) Add(p); }
            else { var b = e.get_BoundingBox(d.GetElement(e.OwnerViewId) as View) ?? e.get_BoundingBox(null); if (b == null) return null; Add(b.Min); Add(b.Max); }
            return x0 > x1 ? null : new[] { Mm(x0), Mm(y0), Mm(x1), Mm(y1) };
        }
        /// <summary>The left, bottom, right and top that two corners of a frame mean.</summary>
        static double[] Frame(List<double[]> c) => c.Count == 2 ? new[] { Math.Min(c[0][0], c[1][0]), Math.Min(c[0][1], c[1][1]), Math.Max(c[0][0], c[1][0]), Math.Max(c[0][1], c[1][1]) } : throw new AgentException("\"within\" should be two opposite corners: [[left, bottom], [right, top]].");
        public static readonly string[] Keys = { "kind", "text", "within", "style" };
        /// <summary>What the family part of "items" means: kind, text, within and style, all together.</summary>
        public static IEnumerable<Element> Pick(Document d, Args sel)
        {
            var kinds = sel.Has("kind") ? KindsOf(sel.Strings("kind")) : new HashSet<string>(Kinds); IEnumerable<Element> l = Drawn(d).Where(e => kinds.Contains(Kind(e)));
            if (sel.Has("text")) { var t = sel.Str("text"); l = l.Where(e => e is TextElement x && Words(x.Text).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0); }
            if (sel.Has("style")) { var t = sel.Str("style"); l = l.Where(e => e is CurveElement c && Same(c.LineStyle?.Name, t)); }
            if (sel.Has("within")) { var f = Frame(sel.Points("within")); l = l.Where(e => Box(d, e) is double[] b && b[0] >= f[0] - 0.5 && b[1] >= f[1] - 0.5 && b[2] <= f[2] + 0.5 && b[3] <= f[3] + 0.5); }
            return l.ToList();
        }

        /// <summary>The elements with these ids. When some are gone, all of them are named at once, with what to do; a step that deletes goes on with the rest (see Gone).</summary>
        public static List<Element> There(List<string> ids, Func<string, Element> find, RunState s)
        {
            var l = ids.Distinct().Select(i => (i, e: find(i))).ToList(); var gone = l.Where(x => x.e == null).Select(x => x.i).ToList(); if (gone.Count == 0) return l.Select(x => x.e).ToList(); var few = string.Join(", ", gone.Take(30)) + (gone.Count > 30 ? $" and {gone.Count - 30} more" : "");
            if (s.Deleting && gone.Count < l.Count) { s.Warn($"Gone already, so left out: {few}."); return l.Where(x => x.e != null).Select(x => x.e).ToList(); }
            throw new AgentException($"There is no element with the id{(gone.Count == 1 ? "" : "s")} {few}{(gone.Count < l.Count ? $" (the other {l.Count - gone.Count} are there)" : "")}. An earlier task or a person deleted {(gone.Count == 1 ? "it" : "them")}, or the ids are from another file. Take the ids from the newest context or result of this file, or say which things you mean by what they are (kind, text, style, within; category and where).");
        }
        /// <summary>A short mark of numbers in any order.</summary>
        public static string Mark(IEnumerable<long> n) { ulong x = 0; long c = 0; foreach (var i in n) { unchecked { var h = (ulong)i * 0x9E3779B97F4A7C15UL; h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; x += h ^ (h >> 29); } c++; } return $"{c}-{x:x16}"; }
        /// <summary>A mark of everything a chat is told about the family: what is drawn, where, its words, styles, parameters and types.</summary>
        public static string State(Document d) { long H(string t) { unchecked { long h = 1469598103934665603; foreach (var c in t) h = (h ^ c) * 1099511628211; return h; } } return Mark(Drawn(d).Select(e => H(Json.Write(Row(d, e)))).Append(H(Json.Write(Types(d)))).Append(H(Json.Write(Styles(d))))); }

        static double Turn(XYZ along) => Math.Round(Math.Atan2(along.Y, along.X) * 180 / Math.PI, 2);
        /// <summary>One thing that is drawn, with all a chat needs to move it, change it or draw the next one beside it.</summary>
        public static Dictionary<string, object> Row(Document d, Element e) { try { return RowOf(d, e); } catch (Exception x) when (!(x is OutOfMemoryException)) { return D("id", Id(e), "not_read", x.Message, "box", Box(d, e)); } }
        static Dictionary<string, object> RowOf(Document d, Element e)
        {
            var type = d.GetElement(e.GetTypeId())?.Name; var r = D("id", Id(e));
            switch (e)
            {
                case TextElement t:
                    {
                        var label = !(t is TextNote); r[label ? "sample" : "text"] = Words(t.Text); if (label && Shows(d, t) is List<object> shows) r["shows"] = shows; r["at"] = P(t.Coord); r["width_mm"] = Mm(t.Width); if (Box(d, t) is double[] b) r["box"] = b; r["align"] = t.HorizontalAlignment.ToString().ToLowerInvariant(); r["type"] = type; var turn = Turn(t.BaseDirection); if (turn != 0) r["rotation_deg"] = turn; break;
                    }
                case CurveElement c:
                    {
                        if (c.GeometryCurve is Arc a) { r["centre"] = P(a.Center); r["radius_mm"] = Mm(a.Radius); if (a.IsBound) { r["from"] = P(a.GetEndPoint(0)); r["through"] = P(a.Evaluate(0.5, true)); r["to"] = P(a.GetEndPoint(1)); } } else if (c.GeometryCurve is Line) { r["from"] = P(c.GeometryCurve.GetEndPoint(0)); r["to"] = P(c.GeometryCurve.GetEndPoint(1)); } else { r["shape"] = c.GeometryCurve.GetType().Name; r["box"] = Box(d, e); } r["style"] = c.LineStyle?.Name; break;
                    }
                case FilledRegion f:
                    {
                        r["type"] = type; if (f.IsMasking) r["masking"] = true; r["box"] = Box(d, e); var loops = f.GetBoundaries(); if (loops.Count == 1) { var cs = loops[0].ToList(); if (cs.Count <= 12 && cs.All(x => x is Line)) r["corners"] = cs.Select(x => P(x.GetEndPoint(0))).ToList(); } break;
                    }
                case ImageInstance i: { var it = d.GetElement(i.GetTypeId()) as ImageType; r["file"] = FileOf(it) ?? type; r["at"] = P(i.GetLocation(BoxPlacement.BottomLeft)); r["width_mm"] = Mm(i.Width); r["height_mm"] = Mm(i.Height); break; }
                case ImportInstance m: r["name"] = m.Category?.Name; r["linked"] = m.IsLinked; r["box"] = Box(d, e); break;
                case FamilyInstance n: r["family"] = n.Symbol?.FamilyName; r["type"] = n.Symbol?.Name; r["at"] = P((n.Location as LocationPoint)?.Point); r["box"] = Box(d, e); break;
                case ScheduleSheetInstance h: { var v = d.GetElement(h.ScheduleId) as ViewSchedule; r["name"] = v?.Name; if (h.IsTitleblockRevisionSchedule) r["revisions"] = true; r["at"] = P(h.Point); r["box"] = Box(d, e); if (v != null) r["columns"] = Columns(v); break; }
                case Dimension m: r["parameter"] = LabelOf(m)?.Definition.Name; r["value"] = Safe(() => m.ValueString); if (Safe(() => m.IsLocked)) r["locked"] = true; break;
                case ReferencePlane q: r["name"] = q.Name; r["from"] = P(q.BubbleEnd); r["to"] = P(q.FreeEnd); break;
                case GenericForm g: r["form"] = g.GetType().Name; r["solid"] = g.IsSolid; r["box"] = Box(d, e); { var z = e.get_BoundingBox(null); if (z != null) { r["bottom_mm"] = Mm(z.Min.Z); r["top_mm"] = Mm(z.Max.Z); } } break;
                case ConnectorElement k: r["domain"] = k.Domain.ToString(); r["at"] = P(k.Origin); break;
            }
            if (e.Pinned) r["pinned"] = true; if (d.IsFamilyDocument && e.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM) is Parameter seen) { if (d.FamilyManager.GetAssociatedFamilyParameter(seen) is FamilyParameter by) r["visible_when"] = by.Definition.Name; else if (seen.AsInteger() == 0) r["visible"] = false; }
            foreach (var k in r.Where(x => x.Value == null).Select(x => x.Key).ToList()) r.Remove(k); return r;
        }
        static string FileOf(ImageType t) { try { return string.IsNullOrEmpty(t?.Path) ? null : Path.GetFileName(t.Path.Replace('\\', '/')); } catch (Autodesk.Revit.Exceptions.ApplicationException) { return null; } } // the folder stays out
        static List<object> Columns(ViewSchedule v) { var f = v.Definition; return Enumerable.Range(0, f.GetFieldCount()).Select(i => f.GetField(i)).Where(x => !x.IsHidden).Select(x => (object)D("heading", x.ColumnHeading, "shows", x.GetName(), "width_mm", Mm(x.SheetColumnWidth))).ToList(); }

        /// <summary>The parameters a label shows, in order. Revit tells add-ins this from version 2027; null before that.</summary>
        static List<object> Shows(Document d, TextElement t)
        {
#if REVIT2027
            if (t is AnnotationLabel l) return l.GetParameterFormatting().Select(f => (object)D("parameter", f.GetParameterDefinition(d)?.Name, "sample", string.IsNullOrEmpty(f.SampleText) ? null : f.SampleText, "prefix", string.IsNullOrEmpty(f.Prefix) ? null : f.Prefix, "suffix", string.IsNullOrEmpty(f.Suffix) ? null : f.Suffix, "spaces", f.LeadingSpaces == 0 ? null : (object)(long)f.LeadingSpaces, "new_line", f.LeadingLineBreak ? (object)true : null)).ToList();
#endif
            return null;
        }
        public const string LabelsByHand = "What a label shows is changed by hand: select the label, press Edit Label on the Modify tab, choose the parameters and their sample value there. A new label: Create tab, Label, click the place. A task can move, copy, delete and align labels, and give them another label type; a copy shows the same parameter as the one it came from.";
#if REVIT2027
        public const string LabelsRead = "\"shows\" is what the label shows, in order; \"sample\" is what the family editor writes in its place.";
#else
        public const string LabelsRead = "This Revit does not tell add-ins which parameter a label shows (Revit 2027 is the first that does). \"sample\" is what the family editor writes in its place: usually the parameter's name, unless someone typed another sample. Ask the person when it matters.";
#endif

        // ------------------------------------------------------------------ the parts of a context
        static readonly (string Name, double W, double H)[] Papers = { ("A0", 1189, 841), ("A1", 841, 594), ("A2", 594, 420), ("A3", 420, 297), ("A4", 297, 210), ("ANSI A", 279.4, 215.9), ("ANSI B", 431.8, 279.4), ("ANSI C", 558.8, 431.8), ("ANSI D", 863.6, 558.8), ("ANSI E", 1117.6, 863.6), ("ARCH A", 304.8, 228.6), ("ARCH B", 457.2, 304.8), ("ARCH C", 609.6, 457.2), ("ARCH D", 914.4, 609.6), ("ARCH E1", 1066.8, 762), ("ARCH E", 1219.2, 914.4) };
        static string Paper(double w, double h) { foreach (var p in Papers) { if (Math.Abs(p.W - w) < 2 && Math.Abs(p.H - h) < 2) return p.Name; if (Math.Abs(p.W - h) < 2 && Math.Abs(p.H - w) < 2) return p.Name + " upright"; } return null; }
        static bool Tall(Document d) => d.OwnerFamily?.FamilyCategory?.BuiltInCategory == BuiltInCategory.OST_TitleBlocks;
        public static bool IsTitleBlock(Document d) => d != null && d.IsFamilyDocument && Tall(d);

        public static Dictionary<string, object> Summary(Document d)
        {
            var all = Drawn(d).ToList(); var boxes = all.Where(e => e is CurveElement).Select(e => Box(d, e)).Where(b => b != null).ToList(); double[] f = boxes.Count == 0 ? null : new[] { boxes.Min(b => b[0]), boxes.Min(b => b[1]), boxes.Max(b => b[2]), boxes.Max(b => b[3]) }; var o = d.OwnerFamily;
            var own = new Dictionary<string, object>(); foreach (Parameter p in o.Parameters) if (p.Definition != null && p.HasValue && !own.ContainsKey(p.Definition.Name)) { var v = Safe(() => p.StorageType == StorageType.String ? p.AsString() : p.AsValueString()); if (!string.IsNullOrEmpty(v)) own[p.Definition.Name] = v; }
            return D("family", d.Title, "category", o.FamilyCategory?.Name, "title_block", IsTitleBlock(d) ? (object)true : null, "lines_take_mm", f == null ? null : new[] { Math.Round(f[2] - f[0], 1), Math.Round(f[3] - f[1], 1) }, "paper", f == null || !IsTitleBlock(d) ? null : Paper(f[2] - f[0], f[3] - f[1]), "from_to", f, "has_a_file", !string.IsNullOrEmpty(d.PathName),
                "types", (long)d.FamilyManager.Types.Size, "parameters", (long)d.FamilyManager.GetParameters().Count, "drawn", all.GroupBy(Kind).OrderBy(g => Array.IndexOf(Kinds, g.Key)).ToDictionary(g => g.Key, g => (object)(long)g.Count()), "views", All<View>(d).Where(v => !v.IsTemplate && v.ViewType != ViewType.ProjectBrowser && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal).Select(v => (object)D("name", v.Name, "kind", v.ViewType.ToString())).ToList(), "open_view", d.ActiveView?.Name, "settings", own,
                "note", string.IsNullOrEmpty(d.PathName) ? "This family has no file of its own yet: it was opened from a project with Edit Family, or it is new. file.save with a path saves it, and rfa.to_project puts it back into the project." : null);
        }

        static string Label(Func<string> of, string or) { try { var s = of(); return string.IsNullOrEmpty(s) ? or : s; } catch (Exception e) when (!(e is OutOfMemoryException)) { return or; } }
        static string TypeName(FamilyType t) => string.IsNullOrWhiteSpace(t.Name) ? "(no name)" : t.Name;
        static List<FamilyType> TypesOf(FamilyManager m) => m.Types.Cast<FamilyType>().ToList();
        static object ValueOf(Document d, FamilyType t, FamilyParameter p)
        {
            if (t == null || !t.HasValue(p)) return null; var k = p.Definition.GetDataType();
            switch (p.StorageType)
            {
                case StorageType.String: return t.AsString(p); case StorageType.Integer: { var i = t.AsInteger(p); return i == null ? null : k == SpecTypeId.Boolean.YesNo ? i != 0 : (object)(long)i.Value; }
                case StorageType.Double: { var v = t.AsDouble(p); return v == null ? null : k == SpecTypeId.Length ? Mm(v.Value) : k == SpecTypeId.Angle ? Math.Round(v.Value * 180 / Math.PI, 4) : k == SpecTypeId.Number ? Math.Round(v.Value, 6) : (object)(t.AsValueString(p) ?? v.Value.ToString(CultureInfo.InvariantCulture)); }
                case StorageType.ElementId: { var i = t.AsElementId(p); return i == null || i == ElementId.InvalidElementId ? null : d.GetElement(i) is ImageType g ? FileOf(g) ?? g.Name : d.GetElement(i)?.Name; } default: return null;
            }
        }
        public static Dictionary<string, object> Types(Document d)
        {
            var m = d.FamilyManager; var types = TypesOf(m).OrderBy(t => t.Name).ToList(); var l = new List<object>();
            foreach (var p in m.GetParameters())
            {
                var f = p.Definition; var r = D("name", f.Name, "kind", Label(() => LabelUtils.GetLabelForSpec(f.GetDataType()), p.StorageType.ToString()), "of", p.IsInstance ? "instance" : "type", "group", Label(() => LabelUtils.GetLabelForGroup(f.GetGroupTypeId()), null), "shared", p.IsShared ? (object)true : null, "guid", p.IsShared ? p.GUID.ToString() : null, "formula", string.IsNullOrEmpty(p.Formula) ? null : p.Formula, "reporting", p.IsReporting ? (object)true : null);
                var v = types.Select(t => (t, v: Safe(() => ValueOf(d, t, p)))).Where(x => x.v != null).ToList(); if (v.Count > 0) { if (v.Count == types.Count && v.All(x => Equals(x.v, v[0].v))) r["value"] = v[0].v; else r["values"] = v.Take(60).ToDictionary(x => TypeName(x.t), x => x.v); } l.Add(r);
            }
            return D("types", types.Select(TypeName).ToList(), "open_type", m.CurrentType == null ? null : TypeName(m.CurrentType), "parameters", l, "note", types.Count == 0 ? "This family has no type of its own: Revit makes one with the family's name when it is loaded." : null);
        }

        static string Hex(Color c) => c == null || !c.IsValid ? null : $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        static string Hex(int c) => $"#{c & 255:X2}{c >> 8 & 255:X2}{c >> 16 & 255:X2}"; // Revit keeps the colour of a text type as blue, green, red
        /// <summary>The line styles a line here can have: what Revit offers for a line that is there, and the subcategories lines are drawn in.</summary>
        public static List<GraphicsStyle> LineStyles(Document d)
        {
            var r = new Dictionary<string, GraphicsStyle>(StringComparer.OrdinalIgnoreCase); void Add(GraphicsStyle g) { if (g != null && !string.IsNullOrEmpty(g.Name) && !r.ContainsKey(g.Name)) r[g.Name] = g; }
            if (All<CurveElement>(d).FirstOrDefault(e => Kind(e) == "line") is CurveElement one) foreach (var i in one.GetLineStyleIds()) Add(d.GetElement(i) as GraphicsStyle);
            var c = LinesIn(d); if (c != null) { if (d.IsFamilyDocument) Add(c.GetGraphicsStyle(GraphicsStyleType.Projection)); foreach (Category x in c.SubCategories) Add(x.GetGraphicsStyle(GraphicsStyleType.Projection)); } return r.Values.OrderBy(g => g.Name).ToList();
        }
        /// <summary>The category whose subcategories are the line styles: the family's own one, or Lines in a project.</summary>
        static Category LinesIn(Document d) => d.IsFamilyDocument ? d.OwnerFamily.FamilyCategory : Category.GetCategory(d, BuiltInCategory.OST_Lines);
        static object TextLook(Document d, ElementType t, long used)
        {
            double N(BuiltInParameter b) => t.get_Parameter(b)?.AsDouble() ?? 0; int I(BuiltInParameter b) => t.get_Parameter(b)?.AsInteger() ?? 0;
            return D("name", t.Name, "font", t.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString(), "size_mm", Mm(N(BuiltInParameter.TEXT_SIZE)), "bold", I(BuiltInParameter.TEXT_STYLE_BOLD) == 1 ? (object)true : null, "italic", I(BuiltInParameter.TEXT_STYLE_ITALIC) == 1 ? (object)true : null, "underline", I(BuiltInParameter.TEXT_STYLE_UNDERLINE) == 1 ? (object)true : null, "width_factor", Math.Round(N(BuiltInParameter.TEXT_WIDTH_SCALE), 3) is double w && w != 1 && w != 0 ? (object)w : null, "colour", I(BuiltInParameter.LINE_COLOR) == 0 ? null : Hex(I(BuiltInParameter.LINE_COLOR)), "used", used);
        }
        static List<ElementType> TextTypes(Document d, bool label) => label ? All<TextElement>(d).Where(e => !(e is TextNote)).SelectMany(e => e.GetValidTypes().Append(e.GetTypeId())).Distinct().Select(i => d.GetElement(i) as ElementType).Where(t => t != null && !(t is TextNoteType)).OrderBy(t => t.Name).ToList() : All<TextNoteType>(d).Cast<ElementType>().OrderBy(t => t.Name).ToList();
        public static Dictionary<string, object> Styles(Document d)
        {
            var lines = All<CurveElement>(d).Where(e => Kind(e) == "line").GroupBy(e => e.LineStyle?.Name ?? "").ToDictionary(g => g.Key, g => (long)g.Count()); var used = All<TextElement>(d).GroupBy(e => e.GetTypeId()).ToDictionary(g => g.Key, g => (long)g.Count()); long Used(ElementId i) => used.TryGetValue(i, out var n) ? n : 0;
            return D("line_styles", LineStyles(d).Select(g => { var c = g.GraphicsStyleCategory; var p = c?.GetLinePatternId(GraphicsStyleType.Projection); return (object)D("name", g.Name, "weight", c?.GetLineWeight(GraphicsStyleType.Projection) is int w ? (object)(long)w : null, "colour", Hex(c?.LineColor), "pattern", p == null || p == ElementId.InvalidElementId ? null : p == LinePatternElement.GetSolidPatternId() ? "Solid" : d.GetElement(p)?.Name, "used", lines.TryGetValue(g.Name, out var n) ? n : 0L); }).ToList(),
                "line_patterns", All<LinePatternElement>(d).Select(x => x.Name).OrderBy(x => x).ToList(), "text_types", TextTypes(d, false).Select(t => Safe(() => TextLook(d, t, Used(t.Id)), D("name", t.Name))).ToList(), "label_types", TextTypes(d, true).Select(t => Safe(() => TextLook(d, t, Used(t.Id)), D("name", t.Name))).ToList(), "region_types", All<FilledRegionType>(d).Select(t => t.Name).OrderBy(x => x).ToList(),
                "nested_families", All<Autodesk.Revit.DB.Family>(d).Where(f => !f.IsOwnerFamily && !string.IsNullOrEmpty(f.Name)).Select(f => (object)D("family", f.Name, "category", f.FamilyCategory?.Name, "types", f.GetFamilySymbolIds().Select(i => d.GetElement(i).Name).ToList())).ToList());
        }

        static readonly Dictionary<string, string> Many = new Dictionary<string, string> { ["line"] = "lines", ["text"] = "text_notes", ["label"] = "labels", ["region"] = "regions", ["image"] = "images", ["cad"] = "cad", ["nested"] = "nested", ["schedule"] = "schedules", ["dimension"] = "dimensions", ["reference_plane"] = "reference_planes", ["form"] = "forms", ["connector"] = "connectors" };
        /// <summary>What is drawn, by kind, each from the top left as a person reads it.</summary>
        public static Dictionary<string, object> List(Document d, IEnumerable<Element> these, int most)
        {
            var r = new Dictionary<string, object>(); foreach (var g in these.GroupBy(Kind).Where(g => g.Key != null).OrderBy(g => Array.IndexOf(Kinds, g.Key)))
            {
                var l = g.Select(e => (e, b: Box(d, e) ?? new double[4])).OrderByDescending(x => Math.Round(x.b[3])).ThenBy(x => x.b[0]).ThenBy(x => x.e.Id.Value).ToList(); r[Many[g.Key]] = l.Take(most).Select(x => (object)Row(d, x.e)).ToList(); if (l.Count > most) r[Many[g.Key] + "_note"] = $"Only the first {most} of {l.Count} are listed. rfa.drawn with \"within\" lists one part of the sheet.";
                if (g.Key == "label") { r["about_labels"] = LabelsRead; r["labels_by_hand"] = LabelsByHand; }
            }
            return r;
        }
        public static readonly string[] Parts = { "family", "types", "lines", "text", "pictures", "styles", "planes" };
        /// <summary>One part. When Revit refuses it, the others are still there and this one says why.</summary>
        public static object Part(Document d, string key, int most) { try { return PartOf(d, key, most); } catch (Autodesk.Revit.Exceptions.ApplicationException e) { return "Not read: " + e.Message; } }
        static object PartOf(Document d, string key, int most)
        {
            object L(string kinds) { var k = KindsOf(kinds.Split(' ')); var l = List(d, Drawn(d).Where(e => k.Contains(Kind(e))), most); return l.Count == 0 ? "None in this family." : (object)l; }
            return key switch { "family" => Summary(d), "types" => Types(d), "lines" => L("line"), "text" => L("text label"), "pictures" => L("region image cad nested schedule"), "styles" => Styles(d), "planes" => L("dimension reference_plane form connector"), _ => throw new AgentException($"There is no section \"{key}\". There is: {string.Join(", ", Parts)}.") };
        }

        // ------------------------------------------------------------------ from a project
        /// <summary>The title block of a sheet, or any loaded family by its name, read from a copy that is closed again without saving. The project is not changed.</summary>
        public static Dictionary<string, object> FromProject(Document p, Args a, int most)
        {
            Autodesk.Revit.DB.Family f; ViewSheet sheet = null; string placed = null;
            if (a.Has("family")) { var all = All<Autodesk.Revit.DB.Family>(p).ToList(); f = all.FirstOrDefault(x => Same(x.Name, a.Str("family"))) ?? throw new AgentException($"There is no family \"{a.Str("family")}\" in this project. Title blocks here: {string.Join(", ", all.Where(x => x.FamilyCategory?.BuiltInCategory == BuiltInCategory.OST_TitleBlocks).Select(x => x.Name).DefaultIfEmpty("none"))}."); }
            else
            {
                sheet = a.Has("sheet") ? All<ViewSheet>(p).FirstOrDefault(x => Same(x.SheetNumber, a.Str("sheet"))) ?? throw new AgentException($"There is no sheet {a.Str("sheet")}.") : p.ActiveView as ViewSheet ?? throw new AgentException("Open a sheet first, or say which with \"sheet\" (its number) or \"family\".");
                var i = new FilteredElementCollector(p, sheet.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType().OfType<FamilyInstance>().FirstOrDefault() ?? throw new AgentException($"Sheet {sheet.SheetNumber} has no title block."); f = i.Symbol.Family; placed = i.Symbol.Name;
            }
            if (!f.IsEditable) throw new AgentException($"Revit does not let \"{f.Name}\" be opened."); if (p.IsModifiable) throw new AgentException("Revit is in the middle of a change. Try again.");
            foreach (Document o in p.Application.Documents) if (o.IsFamilyDocument && Same(Bare(o.Title), f.Name)) throw new AgentException($"\"{f.Name}\" is open in the family editor already. Go to that window and read it there.");
            var d = p.EditFamily(f); try
            {
                var r = D("family_name", f.Name, "on_sheet", sheet == null ? null : $"{sheet.SheetNumber} {sheet.Name}", "type_on_sheet", placed, "how_to_change_it", $"Read from a copy; the project is as it was. A task for the family runs in the family: the person selects the title block on the sheet, presses Edit Family, then Task Run there. Name things in it by \"kind\", \"text\", \"style\" and \"within\", not by these ids, which are proven only for this copy. rfa.to_project puts it back into the project.");
                foreach (var k in a.Has("parts") ? a.Strings("parts") : Parts.Take(6).ToList()) r[k] = Part(d, k, most); return r;
            }
            finally { d.Close(false); }
        }
    }
}
