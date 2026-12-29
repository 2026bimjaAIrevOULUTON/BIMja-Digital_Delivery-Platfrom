// Revit: changes to an open family file (.rfa), title blocks first; what is drawn (lines, notes, regions, pictures, styles) works on a project's
// views too. A check ("s.Dry") goes through the same tests and changes nothing; a style that an earlier step would make counts as there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace BIMja.Agent.Revit
{
    internal static partial class Rfa
    {
        static readonly ConditionalWeakTable<RunState, HashSet<string>> Plan = new ConditionalWeakTable<RunState, HashSet<string>>();
        static void Will(RunState s, string what, string name) => Plan.GetOrCreateValue(s).Add(what + ":" + name.ToLowerInvariant()); static bool Planned(RunState s, string what, string name) => s.Dry && Plan.TryGetValue(s, out var l) && l.Contains(what + ":" + name.ToLowerInvariant());
        static XYZ Pt(double[] p) => new XYZ(Ft(p[0]), Ft(p[1]), Ft(p[2]));
        static object Count(long n, string words) => D("count", n, "in_words", $"{n} {words}");
        static object Made(RunState s, params Element[] l) { s.Keep(l.Select(e => e.Id).ToList()); return D("id", Id(l[0]), "ids", l.Length > 1 ? l.Select(Id).ToList() : null, "count", (long)l.Length); }
        static string Some(IEnumerable<string> l) { var x = l.Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(40).ToList(); return x.Count == 0 ? "none" : string.Join(", ", x); }
        static FamilyManager Manager(Document d) => d.IsFamilyDocument ? d.FamilyManager : throw new AgentException("This works in a family file.");

        static View ViewFor(Document d, Args a)
        {
            var all = All<View>(d).Where(v => !v.IsTemplate && v.ViewType != ViewType.ProjectBrowser && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal).ToList(); var n = a.Str("view");
            return n == null || Same(n, "active") ? d.ActiveView ?? (d.IsFamilyDocument ? all.FirstOrDefault() : null) ?? throw new AgentException("No view is open.") : all.FirstOrDefault(v => v.Name == n) ?? all.FirstOrDefault(v => Same(v.Name, n)) ?? throw new AgentException($"There is no view \"{n}\". There is: {Some(all.Select(v => v.Name))}.");
        }
        static GraphicsStyle LineStyle(Document d, string name, RunState s) { var all = LineStyles(d); return all.FirstOrDefault(g => Same(g.Name, name)) ?? (Planned(s, "line", name) ? null : throw new AgentException($"There is no line style \"{name}\". There is: {Some(all.Select(g => g.Name))}. style.line makes one.")); }
        static ElementType TextType(Document d, string name, bool label, RunState s)
        {
            var all = TextTypes(d, label); if (name == null) return d.GetElement(d.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as ElementType ?? all.FirstOrDefault() ?? throw new AgentException("There is no text type here. style.text needs one to start from.");
            return all.FirstOrDefault(t => t.Name == name) ?? all.FirstOrDefault(t => Same(t.Name, name)) ?? (Planned(s, label ? "label" : "text", name) ? null : throw new AgentException($"There is no {(label ? "label" : "text")} type \"{name}\". There is: {Some(all.Select(t => t.Name))}. style.text makes one."));
        }
        static HorizontalTextAlignment Side(string a) => a == "center" ? HorizontalTextAlignment.Center : a == "right" ? HorizontalTextAlignment.Right : HorizontalTextAlignment.Left;
        static List<XYZ> Way(Args a, string key, int least, bool closed)
        {
            var p = a.Points(key, least).Select(Pt).ToList(); if (closed && p.Count > 2 && p[0].DistanceTo(p[p.Count - 1]) < Ft(0.01)) p.RemoveAt(p.Count - 1); if (closed && p.Count < 3) throw new AgentException("A closed outline needs at least three corners.");
            for (int i = 0; i + (closed ? 0 : 1) < p.Count; i++) if (p[i].DistanceTo(p[(i + 1) % p.Count]) < Ft(0.8)) throw new AgentException($"Points {i + 1} and {(i + 1) % p.Count + 1} are closer than 0.8 mm: Revit draws no line that short."); return p;
        }
        /// <summary>A line on a view. Title blocks, annotations and detail items take detail lines; a family with a shape of its own takes symbolic lines.</summary>
        static CurveElement Draw(Document d, View v, Curve c)
        {
            if (!d.IsFamilyDocument) return d.Create.NewDetailCurve(v, c); try { return d.FamilyCreate.NewDetailCurve(v, c); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { return d.FamilyCreate.NewSymbolicCurve(c, SketchPlane.Create(d, Plane.CreateByNormalAndOrigin(v.ViewDirection, c.GetEndPoint(0)))); }
        }
        static double Wide(Document d, ElementId type, double mm) { double lo = TextElement.GetMinimumAllowedWidth(d, type), hi = TextElement.GetMaximumAllowedWidth(d, type), w = Ft(mm); return w >= lo && w <= hi ? w : throw new AgentException($"This text type takes a width from {Math.Ceiling(lo * MM)} to {Math.Floor(hi * MM)} mm."); }
        static string Picture(Args a) { var p = a.Need("path"); if (!Path.IsPathRooted(p)) throw new AgentException("\"path\" should be the full path of the picture."); if (!File.Exists(p)) throw new AgentException($"There is no file {p}."); return new[] { ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff" }.Contains(Path.GetExtension(p).ToLowerInvariant()) ? p : throw new AgentException("Revit takes PNG, JPG, BMP and TIF pictures here."); }
        static BoxPlacement Corner(string s) => s == "center" ? BoxPlacement.Center : s == "top_left" ? BoxPlacement.TopLeft : s == "top_right" ? BoxPlacement.TopRight : s == "bottom_right" ? BoxPlacement.BottomRight : BoxPlacement.BottomLeft;

        /// <summary>Everything here runs inside a transaction of its own, except a check, which changes nothing. `items`: the elements an argument means.</summary>
        public static object Work(string action, Document d, Args a, RunState s, Func<string, bool, List<Element>> items)
        {
            switch (action)
            {
                case "detail.line":
                    {
                        var v = ViewFor(d, a); var closed = a.Bool("closed"); var p = Way(a, "points", 2, closed); var n = closed ? p.Count : p.Count - 1; var g = a.Has("style") ? LineStyle(d, a.Str("style"), s) : null; if (s.Dry) return Count(n, "lines to draw"); var made = new List<Element>();
                        for (int i = 0; i < n; i++) { var c = Draw(d, v, Line.CreateBound(p[i], p[(i + 1) % p.Count])); if (g != null) c.LineStyle = g; made.Add(c); } return Made(s, made.ToArray());
                    }
                case "detail.style":
                    {
                        var g = LineStyle(d, a.Need("style"), s); var l = items("items", false); var can = l.Where(e => e is CurveElement || e is FilledRegion).ToList(); if (can.Count < l.Count) s.Warn($"{l.Count - can.Count} are no lines or regions and stay as they are."); if (can.Count == 0) throw new AgentException("None of these is a line or a region."); if (s.Dry) return Count(can.Count, "to change"); int n = 0;
                        foreach (var e in can) { if (e is CurveElement c) { if (!c.GetLineStyleIds().Contains(g.Id)) { s.Warn($"Line {Id(e)} cannot have the style \"{g.Name}\"."); continue; } c.LineStyle = g; } else { if (!FilledRegion.IsValidLineStyleIdForFilledRegion(d, g.Id)) { s.Warn($"Region {Id(e)} cannot have the style \"{g.Name}\"."); continue; } ((FilledRegion)e).SetLineStyleId(g.Id); } n++; } return Count(n, "changed");
                    }
                case "detail.region":
                    {
                        var v = ViewFor(d, a); var p = Way(a, "boundary", 3, true); var g = a.Has("style") ? LineStyle(d, a.Str("style"), s) : null; var mask = a.Bool("masking"); var types = All<FilledRegionType>(d).ToList(); var t = mask ? null : a.Has("type") ? types.FirstOrDefault(x => Same(x.Name, a.Str("type"))) ?? throw new AgentException($"There is no region type \"{a.Str("type")}\". There is: {Some(types.Select(x => x.Name))}.") : types.FirstOrDefault() ?? throw new AgentException("There is no region type here. Say \"masking\": true for a white one."); if (s.Dry) return Count(1, "region to make");
                        var loop = new CurveLoop(); for (int i = 0; i < p.Count; i++) loop.Append(Line.CreateBound(p[i], p[(i + 1) % p.Count])); var loops = new List<CurveLoop> { loop }; var r = mask ? FilledRegion.CreateMaskingRegion(d, v.Id, loops) : FilledRegion.Create(d, t.Id, v.Id, loops); if (g != null) r.SetLineStyleId(g.Id); return Made(s, r);
                    }
                case "text.create":
                    {
                        var v = ViewFor(d, a); var t = TextType(d, a.Str("type"), false, s); var words = a.Need("text"); var at = Pt(a.Point("at")); double? wide = a.Has("width_mm") && t != null ? Wide(d, t.Id, a.Num("width_mm")) : (double?)null; if (s.Dry) return Count(1, "note to write");
                        var o = new TextNoteOptions(t.Id) { HorizontalAlignment = Side(a.Str("align")) }; return Made(s, wide is double w ? TextNote.Create(d, v.Id, at, w, words, o) : TextNote.Create(d, v.Id, at, words, o));
                    }
                case "text.set":
                    {
                        var l = items("items", false).OfType<TextElement>().ToList(); if (l.Count == 0) throw new AgentException("None of these is a note or a label."); if (!new[] { "text", "find", "type", "width_mm", "align", "at" }.Any(a.Has)) throw new AgentException("Say what to change: text, find with replace, type, width_mm, align or at."); if (a.Has("text") && a.Has("find")) throw new AgentException("Give \"text\", or \"find\" with \"replace\"."); if (a.Has("find") && !a.Has("replace")) throw new AgentException("\"find\" needs \"replace\".");
                        var words = a.Has("text") || a.Has("find"); if (words && l.FirstOrDefault(e => !(e is TextNote)) is TextElement lab) throw new AgentException($"{Id(lab)} (\"{Words(lab.Text)}\") is a label, not a note: Revit does not let add-ins change what a label shows. By hand: select it, press Edit Label, choose the parameters."); if (a.Has("at") && l.Count > 1) throw new AgentException("\"at\" is for one text. items.move moves several."); int n = 0;
                        var types = a.Has("type") ? l.Select(e => !(e is TextNote)).Distinct().ToDictionary(k => k, k => TextType(d, a.Str("type"), k, s)) : null;
                        foreach (var e in l)
                        {
                            string now = null; if (words) { var was = Words(e.Text); now = a.Has("text") ? a.Str("text") : Replaced(was, a.Str("find"), a.Str("replace")); if (now == was) now = null; if (now != null && now.Trim().Length == 0) throw new AgentException("A note cannot be empty. items.delete takes it out."); if (now == null && !a.Has("type") && !a.Has("width_mm") && !a.Has("align")) continue; }
                            n++; if (s.Dry) continue; if (types != null) e.ChangeTypeId(types[!(e is TextNote)].Id); if (now != null) { var f = ((TextNote)e).GetFormattedText(); if (f.GetBoldStatus() == FormatStatus.Mixed || f.GetItalicStatus() == FormatStatus.Mixed || f.GetUnderlineStatus() == FormatStatus.Mixed) s.Warn($"Note {Id(e)} had some words in bold, italic or underlined; it is plain now."); e.Text = now; }
                            if (a.Has("align"))  e.HorizontalAlignment = Side(a.Str("align")); if (a.Has("width_mm")) e.Width = Wide(d, e.GetTypeId(), a.Num("width_mm")); if (a.Has("at")) e.Coord = Pt(a.Point("at"));
                        }
                        if (n == 0) throw new AgentException($"None of these notes has \"{a.Str("find") ?? a.Str("text")}\" to change."); s.Keep(l.Select(e => e.Id).ToList()); return Count(n, s.Dry ? "texts to change" : "texts changed");
                    }
                case "style.line": return StyleLine(d, a, s); case "style.text": return StyleText(d, a, s);
                case "image.place":
                    {
                        var path = Picture(a); var old = a.Has("instead_of") ? items("instead_of", false) : null; if (old != null && (old.Count != 1 || !(old[0] is ImageInstance))) throw new AgentException($"\"instead_of\" should mean one picture; it means {old.Count} thing{(old.Count == 1 ? "" : "s")}{(old.Count == 1 ? " that is no picture" : "")}."); if (old == null && !a.Has("at")) throw new AgentException("\"at\" is needed, or \"instead_of\"."); if (a.Has("width_mm") && a.Has("height_mm")) throw new AgentException("Give \"width_mm\" or \"height_mm\": the picture keeps its proportions."); if (a.Num("width_mm", 1) <= 0 || a.Num("height_mm", 1) <= 0) throw new AgentException("The size should be more than 0.");
                        var v = old != null && d.GetElement(old[0].OwnerViewId) is View hers ? hers : ViewFor(d, a); if (!ImageInstance.IsValidView(v)) throw new AgentException($"The view \"{v.Name}\" takes no pictures."); if (s.Dry) return Count(1, old == null ? "picture to place" : "picture to change for another one"); var was = old?[0] as ImageInstance; var how = was != null && !a.Has("at") ? BoxPlacement.Center : Corner(a.Str("corner")); var at = a.Has("at") ? Pt(a.Point("at")) : was.GetLocation(BoxPlacement.Center); double? w = a.Has("width_mm") ? Ft(a.Num("width_mm")) : was != null && !a.Has("height_mm") ? was.Width : (double?)null;
                        var i = ImageInstance.Create(d, v, ImageType.Create(d, new ImageTypeOptions(path, false, ImageTypeSource.Import)).Id, new ImagePlacementOptions(at, how)); i.LockProportions = true; if (w is double x) i.Width = x; else if (a.Has("height_mm")) i.Height = Ft(a.Num("height_mm")); d.Regenerate(); i.SetLocation(at, how); if (was != null) { if (d.IsFamilyDocument && was.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM) is Parameter vis && d.FamilyManager.GetAssociatedFamilyParameter(vis) is FamilyParameter by && i.get_Parameter(BuiltInParameter.IS_VISIBLE_PARAM) is Parameter mine) d.FamilyManager.AssociateElementParameterToFamilyParameter(mine, by); d.Delete(was.Id); }
                        var r = (Dictionary<string, object>)Made(s, i); r["width_mm"] = Mm(i.Width); r["height_mm"] = Mm(i.Height); return r;
                    }
                case "items.copy": return Copy(d, a, s, items("items", false));
                case "family.place": return Nest(d, a, s);
                case "rfa.parameter": return Param(d, a, s); case "rfa.parameter_delete": return ParamGone(d, a, s);
                case "rfa.type": return TypeSet(d, a, s);
                case "rfa.type_delete":
                    {
                        var m = Manager(d); var all = TypesOf(m); var t = TypeNamed(m, a.Need("type")); if (all.Count == 1) throw new AgentException("This is the family's only type."); if (s.Dry) return Count(1, "type to delete"); var now = m.CurrentType; m.CurrentType = t; m.DeleteCurrentType(); if (now != null && now.Name != t.Name && TypesOf(m).FirstOrDefault(x => x.Name == now.Name) is FamilyType back) m.CurrentType = back; return Count(1, "type deleted");
                    }
                case "rfa.link":
                    {
                        var m = Manager(d); var name = a.Need("parameter"); var none = Same(a.Need("to"), "none"); var to = none ? null : ParamNamed(m, a.Str("to"), s); var l = items("items", false); int n = 0;
                        foreach (var e in l) { var p = e.LookupParameter(name) ?? throw new AgentException($"{Id(e)} has no parameter \"{name}\"."); if (!m.CanElementParameterBeAssociated(p)) throw new AgentException($"Revit does not let \"{name}\" of {Id(e)} follow a parameter of the family."); if (to != null && to.StorageType != p.StorageType) throw new AgentException($"\"{to.Definition.Name}\" is another kind of value than \"{name}\"."); n++; if (!s.Dry) m.AssociateElementParameterToFamilyParameter(p, to); } return Count(n, s.Dry ? "to link" : none ? "no longer follow a parameter" : $"follow \"{a.Str("to")}\" now");
                    }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        static string Replaced(string text, string find, string by) { if (find.Length == 0) throw new AgentException("\"find\" is empty."); var b = new System.Text.StringBuilder(); int at = 0; while (true) { var i = text.IndexOf(find, at, StringComparison.OrdinalIgnoreCase); if (i < 0) return b.Append(text, at, text.Length - at).ToString(); b.Append(text, at, i - at).Append(by); at = i + find.Length; } }

        // ------------------------------------------------------------------ styles
        static object StyleLine(Document d, Args a, RunState s)
        {
            var name = a.Need("name"); var parent = LinesIn(d) ?? throw new AgentException("There is no category for lines here."); var c = parent.SubCategories.Cast<Category>().FirstOrDefault(x => Same(x.Name, name)) ?? (d.IsFamilyDocument && Same(parent.Name, name) ? parent : null); var there = c != null;
            var w = a.Int("weight", 0); if (a.Has("weight") && (w < 1 || w > 16)) throw new AgentException("\"weight\" should be a line weight from 1 to 16."); var colour = a.Has("colour") ? Colour(a.Str("colour")) : null; ElementId pattern = null; if (a.Has("pattern")) pattern = Same(a.Str("pattern"), "solid") ? LinePatternElement.GetSolidPatternId() : (All<LinePatternElement>(d).FirstOrDefault(x => Same(x.Name, a.Str("pattern"))) ?? throw new AgentException($"There is no line pattern \"{a.Str("pattern")}\". There is: {Some(All<LinePatternElement>(d).Select(x => x.Name).Prepend("Solid"))}.")).Id;
            if (there && !a.Has("weight") && colour == null && pattern == null) throw new AgentException($"The line style \"{name}\" is there already. Say what to change: weight, colour or pattern."); var used = there ? All<CurveElement>(d).Count(e => Kind(e) == "line" && Same(e.LineStyle?.Name, name)) : 0; Will(s, "line", name); if (s.Dry) return D("count", (long)used, "in_words", there ? $"line style to change; {used} lines have it" : "line style to make");
            c ??= d.Settings.Categories.NewSubcategory(parent, name); if (w > 0) c.SetLineWeight(w, GraphicsStyleType.Projection); if (colour != null) c.LineColor = colour; if (pattern != null) c.SetLinePatternId(pattern, GraphicsStyleType.Projection); d.Regenerate(); return D("name", name, "count", (long)used, "in_words", there ? $"line style changed; {used} lines have it" : "line style made");
        }
        static Color Colour(string s) { if (!System.Text.RegularExpressions.Regex.IsMatch(s, "^#?[0-9A-Fa-f]{6}$")) throw new AgentException($"\"{s}\" is not a colour: use #RRGGBB."); s = s.TrimStart('#'); byte B(int i) => Convert.ToByte(s.Substring(i, 2), 16); return new Color(B(0), B(2), B(4)); }
        static object StyleText(Document d, Args a, RunState s)
        {
            var name = a.Need("name"); var label = a.Str("of", "note") == "label"; var what = label ? "label" : "text"; var all = TextTypes(d, label); var t = all.FirstOrDefault(x => Same(x.Name, name)); var there = t != null; var looks = new[] { "font", "size_mm", "bold", "italic", "underline", "width_factor", "colour" }; if (there && a.Has("from")) throw new AgentException($"There is a {what} type \"{name}\" already. Leave \"from\" out to change it."); if (there && !looks.Any(a.Has)) throw new AgentException($"The {what} type \"{name}\" is there already. Say what to change: {string.Join(", ", looks)}.");
            if (a.Has("size_mm") && a.Num("size_mm") <= 0) throw new AgentException("\"size_mm\" should be more than 0."); var colour = a.Has("colour") ? Colour(a.Str("colour")) : null; var from = there ? null : a.Has("from") ? TextType(d, a.Str("from"), label, s) : all.FirstOrDefault() ?? throw new AgentException(label ? "There is no label here to take a type from." : "There is no text type here to start from."); var used = there ? All<TextElement>(d).Count(e => e.GetTypeId() == t.Id) : 0; Will(s, what, name); if (s.Dry) return D("count", (long)used, "in_words", there ? $"{what} type to change; {used} texts have it" : $"{what} type to make");
            t ??= from.Duplicate(name); void Set(BuiltInParameter b, Func<Parameter, bool> w) { var p = t.get_Parameter(b); if (p == null || p.IsReadOnly || !w(p)) throw new AgentException($"Revit did not take the {p?.Definition.Name ?? b.ToString()} of this type."); }
            if (a.Has("font")) Set(BuiltInParameter.TEXT_FONT, p => p.Set(a.Str("font"))); if (a.Has("size_mm")) Set(BuiltInParameter.TEXT_SIZE, p => p.Set(Ft(a.Num("size_mm")))); if (a.Has("bold")) Set(BuiltInParameter.TEXT_STYLE_BOLD, p => p.Set(a.Bool("bold") ? 1 : 0)); if (a.Has("italic")) Set(BuiltInParameter.TEXT_STYLE_ITALIC, p => p.Set(a.Bool("italic") ? 1 : 0)); if (a.Has("underline")) Set(BuiltInParameter.TEXT_STYLE_UNDERLINE, p => p.Set(a.Bool("underline") ? 1 : 0)); if (a.Has("width_factor")) Set(BuiltInParameter.TEXT_WIDTH_SCALE, p => p.Set(a.Num("width_factor"))); if (colour != null) Set(BuiltInParameter.LINE_COLOR, p => p.Set(colour.Red | colour.Green << 8 | colour.Blue << 16));
            return D("name", t.Name, "id", Id(t), "count", (long)used, "in_words", there ? $"{what} type changed; {used} texts have it" : $"{what} type made");
        }

        // ------------------------------------------------------------------ copies and nested families
        static object Copy(Document d, Args a, RunState s, List<Element> l)
        {
            if (!a.Has("by")) throw new AgentException("In a family, copies need \"by\": the distance to the first one."); var n = Math.Max(1, a.Int("count", 1)); if ((long)n * l.Count > 5000) throw new AgentException("That would make more than 5,000 copies."); if (l.Any(e => Kind(e) == "label")) s.Warn("A copied label shows the same parameter as the one it came from. Which parameter it shows is changed by hand: select it, Edit Label."); if (s.Dry) return Count((long)n * l.Count, "copies"); var by = Pt(a.Point("by")); var made = new List<ElementId>();
            // what belongs to a view is copied within that view, as Revit's API asks for
            foreach (var g in l.GroupBy(e => e.OwnerViewId)) { var ids = g.Select(e => e.Id).ToList(); for (int i = 1; i <= n; i++) made.AddRange(d.GetElement(g.Key) is View v ? ElementTransformUtils.CopyElements(v, ids, v, Transform.CreateTranslation(by * i), new CopyPasteOptions()) : ElementTransformUtils.CopyElements(d, ids, by * i)); }
            var all = made.Select(i => d.GetElement(i)).Where(e => e != null).ToList(); s.Keep(all.Select(e => e.Id).ToList()); return D("count", (long)all.Count, "ids", all.Take(200).Select(Id).ToList(), "in_words", $"{all.Count} copies made");
        }
        static object Nest(Document d, Args a, RunState s)
        {
            foreach (var k in new[] { "level", "host", "from", "to", "sill_mm", "as" }) if (a.Has(k)) throw new AgentException($"\"{k}\" is for a project. In a family, a nested family takes a place: \"at\"."); var all = All<FamilySymbol>(d).Where(x => x.Family != null && !x.Family.IsOwnerFamily).ToList(); if (a.Has("family")) all = all.Where(x => Same(x.FamilyName, a.Str("family"))).ToList(); if (a.Has("type")) all = all.Where(x => Same(x.Name, a.Str("type"))).ToList(); var cat = a.Str("category"); all = all.Where(x => x.Category != null && (Same(x.Category.Name, cat) || Same(x.Category.Name, cat + "s") || Same(x.Category.BuiltInCategory.ToString(), cat))).ToList();
            var t = all.FirstOrDefault() ?? throw new AgentException($"No such family is loaded in this one. There is: {Some(All<FamilySymbol>(d).Where(x => x.Family != null && !x.Family.IsOwnerFamily).Select(x => $"{x.Category?.Name}: {x.FamilyName}: {x.Name}"))}. family.load loads one."); var at = Pt(a.Point("at")); var flat = t.Category.CategoryType == CategoryType.Annotation || t.Category.BuiltInCategory == BuiltInCategory.OST_DetailComponents; var v = flat ? ViewFor(d, a) : null; if (!t.IsActive) { t.Activate(); d.Regenerate(); }
            var f = flat ? d.FamilyCreate.NewFamilyInstance(at, t, v) : d.FamilyCreate.NewFamilyInstance(at, t, Autodesk.Revit.DB.Structure.StructuralType.NonStructural); if (a.Has("rotation_deg")) ElementTransformUtils.RotateElement(d, f.Id, Line.CreateUnbound(at, v?.ViewDirection ?? XYZ.BasisZ), a.Num("rotation_deg") * Math.PI / 180); return Made(s, f);
        }

        // ------------------------------------------------------------------ parameters and types of the family
        static FamilyParameter ParamNamed(FamilyManager m, string name, RunState s) => m.GetParameters().FirstOrDefault(p => p.Definition.Name == name) ?? m.GetParameters().FirstOrDefault(p => Same(p.Definition.Name, name)) ?? (Planned(s, "parameter", name) ? null : throw new AgentException($"This family has no parameter \"{name}\". It has: {Some(m.GetParameters().Select(p => p.Definition.Name))}."));
        static FamilyType TypeNamed(FamilyManager m, string name) { var all = TypesOf(m); return all.FirstOrDefault(t => TypeName(t) == name) ?? all.FirstOrDefault(t => Same(TypeName(t), name)) ?? throw new AgentException($"This family has no type \"{name}\". It has: {Some(all.Select(TypeName))}."); }
        static ForgeTypeId Spec(string k) => k switch { "text" => SpecTypeId.String.Text, "multiline" => SpecTypeId.String.MultilineText, "url" => SpecTypeId.String.Url, "integer" => SpecTypeId.Int.Integer, "number" => SpecTypeId.Number, "length" => SpecTypeId.Length, "angle" => SpecTypeId.Angle, "area" => SpecTypeId.Area, "yesno" => SpecTypeId.Boolean.YesNo, "material" => SpecTypeId.Reference.Material, _ => SpecTypeId.Reference.Image };
        static ForgeTypeId GroupOf(string k) => k switch { "text" => GroupTypeId.Text, "graphics" => GroupTypeId.Graphics, "visibility" => GroupTypeId.Visibility, "geometry" => GroupTypeId.Geometry, "title" => GroupTypeId.Title, "data" => GroupTypeId.Data, "other" => new ForgeTypeId(string.Empty), _ => GroupTypeId.IdentityData };
        static string Short(object v) => v is string t ? $"\"{t}\"" : Json.Write(v);
        static void Fits(Document d, FamilyParameter p, object v)
        {
            var n = p.Definition.Name; if (p.IsDeterminedByFormula) throw new AgentException($"\"{n}\" is worked out by its formula ({p.Formula}). Change the formula with rfa.parameter."); if (p.IsReadOnly || p.IsReporting) throw new AgentException($"\"{n}\" cannot be filled in: Revit works it out."); var yes = p.Definition.GetDataType() == SpecTypeId.Boolean.YesNo;
            if (yes && !(v is bool)) throw new AgentException($"\"{n}\" should be true or false."); if (!yes && (p.StorageType == StorageType.Integer || p.StorageType == StorageType.Double) && !Args.IsNum(v) && !(p.StorageType == StorageType.Double && v is string)) throw new AgentException($"\"{n}\" should be a number."); if (p.StorageType == StorageType.ElementId) Points(d, p, v);
        }
        static ElementId Points(Document d, FamilyParameter p, object v)
        {
            var name = v as string; if (v == null || Same(name, "none") || name == "") return ElementId.InvalidElementId; var k = p.Definition.GetDataType(); IEnumerable<Element> all = k == SpecTypeId.Reference.Image ? All<ImageType>(d) : k == SpecTypeId.Reference.Material ? All<Material>(d) : (IEnumerable<Element>)All<FamilySymbol>(d).Where(x => x.Family != null && !x.Family.IsOwnerFamily); return (all.FirstOrDefault(x => Same(x.Name, name) || x is FamilySymbol f && Same(f.FamilyName + ": " + f.Name, name)) ?? throw new AgentException($"\"{p.Definition.Name}\" points to something in the family, and none is called {Short(v)}. There is: {Some(all.Select(x => x is FamilySymbol f ? f.FamilyName + ": " + f.Name : x.Name))}.")).Id;
        }
        static void Fill(Document d, FamilyManager m, FamilyParameter p, object v)
        {
            Fits(d, p, v); var k = p.Definition.GetDataType(); switch (p.StorageType)
            {
                case StorageType.String: m.Set(p, v as string ?? (v == null ? "" : Json.Write(v))); break; case StorageType.Integer: m.Set(p, v is bool b ? b ? 1 : 0 : (int)Math.Round(Convert.ToDouble(v))); break; case StorageType.ElementId: m.Set(p, Points(d, p, v)); break;
                case StorageType.Double: if (v is string t) m.SetValueString(p, t); else { var n = Convert.ToDouble(v); m.Set(p, k == SpecTypeId.Length ? Ft(n) : k == SpecTypeId.Angle ? n * Math.PI / 180 : UnitUtils.IsMeasurableSpec(k) ? UnitUtils.ConvertToInternalUnits(n, k == SpecTypeId.Area ? UnitTypeId.SquareMeters : p.GetUnitTypeId()) : n); } break; default: throw new AgentException($"\"{p.Definition.Name}\" cannot be filled in.");
            }
        }
        /// <summary>A family can be without a type; a value needs one. Revit gives such a family one type with its own name when it is loaded, so this makes the same.</summary>
        static void Typed(Document d, FamilyManager m, RunState s) { if (m.CurrentType != null) return; if (m.Types.Size > 0) { m.CurrentType = TypesOf(m)[0]; return; } var n = Bare(d.Title); m.CurrentType = m.NewType(n); s.Warn($"The family had no type, so it has one now, called \"{n}\"."); }

        static object Param(Document d, Args a, RunState s)
        {
            var m = Manager(d); var name = a.Need("name"); var p = m.GetParameters().FirstOrDefault(x => x.Definition.Name == name) ?? m.GetParameters().FirstOrDefault(x => Same(x.Definition.Name, name)); var there = p != null; var inst = a.Has("of") ? a.Str("of") == "instance" : p?.IsInstance ?? false; if (a.Has("formula") && a.Has("value")) throw new AgentException("Give \"formula\" or \"value\".");
            if (there && a.Has("kind") && p.Definition.GetDataType() != Spec(a.Str("kind"))) throw new AgentException($"\"{name}\" is there already as another kind of value. Revit does not change that; make one with another name."); if (there && a.Bool("shared") && !p.IsShared) throw new AgentException($"\"{name}\" is there already and is not shared. A label on sheets needs a shared one: rename this one first, then make it."); if (a.Has("rename") && !there) throw new AgentException($"This family has no parameter \"{name}\" to rename."); if (a.Has("rename") && p.IsShared) throw new AgentException($"\"{name}\" is a shared parameter: its name comes from the shared parameter file and stays."); if (a.Has("rename") && m.GetParameters().Any(x => Same(x.Definition.Name, a.Str("rename")))) throw new AgentException($"There is a parameter \"{a.Str("rename")}\" already.");
            ExternalDefinition ext = null; if (!there && a.Bool("shared")) { var f = d.Application.OpenSharedParameterFile() ?? throw new AgentException("Revit has no shared parameter file open. The person chooses it on the Manage tab, Shared Parameters."); var all = f.Groups.Cast<DefinitionGroup>().SelectMany(g => g.Definitions.Cast<Definition>()).OfType<ExternalDefinition>().ToList(); ext = all.FirstOrDefault(x => Same(x.Name, name)) ?? throw new AgentException($"The shared parameter file that is open has no \"{name}\". It has: {Some(all.Select(x => x.Name))}. A new one is made by the person, so that it is the same one in the project and in the title block."); if (a.Has("kind") && ext.GetDataType() != Spec(a.Str("kind"))) throw new AgentException($"\"{name}\" is another kind of value in the shared parameter file."); }
            if (there && !new[] { "of", "formula", "value", "rename", "tooltip" }.Any(a.Has)) throw new AgentException($"\"{name}\" is there already. Say what to change: of, formula, value, rename or tooltip."); if (there && a.Has("value") && p.IsDeterminedByFormula) Fits(d, p, a["value"]); if (there && a.Has("formula") && !p.CanAssignFormula) throw new AgentException($"\"{name}\" cannot have a formula."); Will(s, "parameter", a.Str("rename") ?? name); if (s.Dry) return D("count", 1L, "in_words", there ? "parameter to change" : "parameter to add");
            p ??= ext != null ? m.AddParameter(ext, GroupOf(a.Str("group", "identity_data")), inst) : m.AddParameter(name, GroupOf(a.Str("group", "identity_data")), Spec(a.Str("kind", "text")), inst); if (there && a.Has("of") && inst != p.IsInstance) { if (inst) m.MakeInstance(p); else m.MakeType(p); } if (a.Has("tooltip") && !p.IsShared) m.SetDescription(p, a.Str("tooltip"));
            if (a.Has("formula") || a.Has("value")) Typed(d, m, s); if (a.Has("formula")) m.SetFormula(p, Same(a.Str("formula"), "none") || a.Str("formula") == "" ? null : a.Str("formula")); if (a.Has("value")) Each(m, () => Fill(d, m, p, a["value"])); if (a.Has("rename")) m.RenameParameter(p, a.Str("rename")); return D("parameter", a.Str("rename") ?? name, "of", inst ? "instance" : "type", "shared", p.IsShared ? (object)true : null, "in_words", there ? "parameter changed" : "parameter added");
        }
        /// <summary>The same in every type, and the open type open again afterwards.</summary>
        static void Each(FamilyManager m, Action w) { var now = m.CurrentType; foreach (var t in TypesOf(m)) { m.CurrentType = t; w(); } if (now != null) m.CurrentType = now; }
        static object ParamGone(Document d, Args a, RunState s)
        {
            var m = Manager(d); var p = ParamNamed(m, a.Need("name"), s); if (p == null) return Count(1, "parameter to delete"); var n = p.Definition.Name; if (p.Definition is InternalDefinition i && i.BuiltInParameter != BuiltInParameter.INVALID) throw new AgentException($"\"{n}\" is Revit's own parameter and stays."); var by = m.GetParameters().Where(x => x.Formula != null && System.Text.RegularExpressions.Regex.IsMatch(x.Formula, $@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(n)}(?!\w)")).Select(x => x.Definition.Name).ToList(); if (by.Count > 0) throw new AgentException($"\"{n}\" is used in the formula of {string.Join(", ", by)}. Change that first."); if (p.AssociatedParameters.Size > 0) s.Warn($"{p.AssociatedParameters.Size} things in the family followed \"{n}\"; they keep the value they have now.");
            if (s.Dry) return Count(1, "parameter to delete"); m.RemoveParameter(p); return Count(1, "parameter deleted");
        }
        static object TypeSet(Document d, Args a, RunState s)
        {
            var m = Manager(d); var name = a.Need("type"); var all = TypesOf(m); var t = all.FirstOrDefault(x => TypeName(x) == name) ?? all.FirstOrDefault(x => Same(TypeName(x), name)); var there = t != null; var from = a.Has("from") ? TypeNamed(m, a.Str("from")) : null; if (there && from != null) throw new AgentException($"There is a type \"{name}\" already. Leave \"from\" out to change it."); if (a.Has("rename") && !there) throw new AgentException($"This family has no type \"{name}\" to rename."); if (a.Has("rename") && all.Any(x => Same(TypeName(x), a.Str("rename")))) throw new AgentException($"There is a type \"{a.Str("rename")}\" already.");
            var v = a.Obj("values")?.D ?? new Dictionary<string, object>(); if (there && v.Count == 0 && !a.Has("rename") && !a.Bool("open")) throw new AgentException($"The type \"{name}\" is there already. Say what to change: values or rename."); var ps = v.Select(x => (p: ParamNamed(m, x.Key, s), x.Value)).ToList(); foreach (var x in ps) if (x.p != null) Fits(d, x.p, x.Value); if (s.Dry) return D("count", (long)v.Count, "in_words", (there ? "type to change" : "type to make") + (v.Count > 0 ? $", with {v.Count} values" : ""));
            var now = m.CurrentType; if (there) m.CurrentType = t; else { if (from != null) m.CurrentType = from; m.CurrentType = m.NewType(name); } foreach (var x in ps) Fill(d, m, x.p, x.Value); if (a.Has("rename")) m.RenameCurrentType(a.Str("rename")); var made = m.CurrentType.Name; if (!a.Bool("open") && now != null) m.CurrentType = TypesOf(m).FirstOrDefault(x => x.Name == now.Name) ?? m.CurrentType; return D("type", made, "values", (long)v.Count, "in_words", there ? "type changed" : "type made");
        }

        // ------------------------------------------------------------------ files: outside BIMja's undo step
        /// <summary>Saves the family. Another name is never one that is taken, and the open file itself is written over only when the task says so in words.</summary>
        public static object Save(Document d, Args a, RunState s)
        {
            if (!a.Has("path"))
            {
                if (string.IsNullOrEmpty(d.PathName)) throw new AgentException("This family has no file yet (it was opened from a project, or it is new). Give \"path\", or use rfa.to_project."); if (!a.Bool("over_itself")) throw new AgentException($"This would write over {Path.GetFileName(d.PathName)}. Give \"path\" to save under another name, or say \"over_itself\": true.");
                if (d.IsReadOnlyFile) throw new AgentException($"{Path.GetFileName(d.PathName)} is read-only. Give \"path\" to save under another name."); if (s.Dry) return D("in_words", $"writes over {Path.GetFileName(d.PathName)}"); d.Save(); return D("file", d.PathName, "in_words", "saved over the open file; Revit keeps the version before it beside it, unless backups are switched off");
            }
            var p = a.Str("path"); if (!Path.IsPathRooted(p) || !p.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase)) throw new AgentException("\"path\" should be a full path ending in .rfa."); if (File.Exists(p)) throw new AgentException($"There is a file {p} already. Choose another name."); if (s.Dry) return D("in_words", "saves under another name"); Directory.CreateDirectory(Path.GetDirectoryName(p)); d.SaveAs(p, new SaveAsOptions { OverwriteExistingFile = false }); return D("file", p, "in_words", "saved under another name; that file is the open one now, and the one before it is as it was");
        }
        sealed class Back : IFamilyLoadOptions
        {
            readonly bool _values; public Back(bool values) { _values = values; } public bool OnFamilyFound(bool inUse, out bool overwrite) { overwrite = _values; return true; }
            public bool OnSharedFamilyFound(Autodesk.Revit.DB.Family shared, bool inUse, out FamilySource source, out bool overwrite) { source = FamilySource.Project; overwrite = false; return true; } // a shared family inside it: the project's own version stays
        }
        /// <summary>Loads the open family into a project that is open too. One that is there is replaced only when the task says so.</summary>
        public static object ToProject(Document d, Args a, RunState s)
        {
            Manager(d); var open = d.Application.Documents.Cast<Document>().Where(x => !x.IsFamilyDocument && !x.IsLinked).ToList(); if (open.Count == 0) throw new AgentException("No project is open to load it into."); var want = a.Str("project"); if (want == null && open.Count > 1) throw new AgentException($"Say which with \"project\": {Some(open.Select(x => x.Title))}."); var p = want == null ? open[0] : open.FirstOrDefault(x => Same(x.Title, want) || Same(Bare(x.Title), Bare(want))) ?? throw new AgentException($"The project \"{want}\" is not open. Open is: {Some(open.Select(x => x.Title))}."); if (p.IsReadOnly) throw new AgentException($"{p.Title} is open for reading only.");
            var name = Bare(d.Title); var had = All<Autodesk.Revit.DB.Family>(p).FirstOrDefault(f => Same(f.Name, name)); var placed = had == null ? 0 : All<FamilyInstance>(p).Count(i => i.Symbol?.Family?.Id == had.Id); if (had != null && !a.Bool("replace")) throw new AgentException($"\"{name}\" is in {p.Title} already, placed {placed} times. Say \"replace\": true to change it there, or save this family under another name first."); if (s.Dry) return D("count", (long)placed, "in_words", had == null ? $"loads \"{name}\" into {p.Title}" : $"changes \"{name}\" in {p.Title}, where it is placed {placed} times");
            var r = d.LoadFamily(p, new Back(a.Bool("replace_values"))) ?? throw new AgentException("Revit did not load the family."); return D("family", r.Name, "project", p.Title, "placed", (long)placed, "in_words", (had == null ? $"loaded into {p.Title}" : $"changed in {p.Title}, where it is placed {placed} times") + "; Undo in the project's window takes it back");
        }
    }
}
