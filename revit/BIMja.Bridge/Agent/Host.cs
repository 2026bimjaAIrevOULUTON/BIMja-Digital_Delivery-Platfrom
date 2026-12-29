// Revit's side of a task: the open project or family, how elements are found, parameters and names. The actions are in Read.cs, Make.cs, Change.cs,
// Sheets.cs and Files.cs, and those for family files (.rfa) and for what is drawn in Rfa.cs and RfaWork.cs. Each action says in the list where it works. A task is one transaction group, so one Undo takes all of it back, and a step that fails takes everything back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BIMja.Bridge;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host : IHost, IPicky, ITry
    {
        public Ui.AgentUi Ui; public Action<Action> Later = w => w(); public string App => "revit"; public bool CanTakeBack => true;
        static UIDocument UiDoc => Panel.App?.ActiveUIDocument ?? throw new AgentException("Open a project or a family in Revit first.");
        static Document Doc => UiDoc.Document; static bool InFamily { get { try { return Panel.App?.ActiveUIDocument?.Document?.IsFamilyDocument == true; } catch (Exception) { return false; } } }
        public string Refuses(ActionSpec x) => Panel.App?.ActiveUIDocument?.Document is Document d ? Rfa.Refuses(d, x) : null;
        public bool Lists(ActionSpec x, Dictionary<string, object> contents) => Refuses(x) == null || x.In == "family" && contents.ContainsKey("titleblock");
        public void Post(Action work) => Later(work); public Func<bool> Escape() => Ui.Escape(); public bool Approve(TaskFile task, string from, IList<string> why) => Ui.Approve(task, from, why); public void Progress(string words, double part) => Ui.Progress(words, part);

        public Dictionary<string, object> Hello()
        {
            Document d = null; try { d = Panel.App?.ActiveUIDocument?.Document; } catch (Exception) { }
            return new Dictionary<string, object> { ["version"] = Panel.App?.Application.VersionNumber, ["document"] = d?.Title, ["document_id"] = d == null ? null : Folders.Mark(d.PathName + "|" + d.Title), ["units"] = "millimetres", ["kind"] = d == null ? null : d.IsFamilyDocument ? "family" : "project" };
        }
        public IList<ContextSection> Sections => InFamily ? OfFamily : OfProject;
        static IList<ContextSection> OfFamily => new[] { new ContextSection("family", "The family: size, category, what is drawn, views"), new ContextSection("types", "Its types and parameters, with values and formulas"), new ContextSection("lines", "Lines, with style and place"), new ContextSection("text", "Notes and labels, with type and place"), new ContextSection("pictures", "Filled regions, pictures, imported CAD, nested families, revision table"), new ContextSection("styles", "Line styles, text types, region types, loaded families"), new ContextSection("planes", "Reference planes, dimensions, solids, connectors", !Rfa.IsTitleBlock(Doc)), new ContextSection("warnings", "Warnings", false), new ContextSection("selection", "What is selected now", false) };
        static IList<ContextSection> OfProject => new[] {
            new ContextSection("summary", "Elements by category, phases, worksets"), new ContextSection("levels", "Levels and grids"), new ContextSection("types", "Loaded types of walls, floors, doors and other common categories"), new ContextSection("rooms", "Rooms"),
            new ContextSection("views", "Views, templates and schedules"), new ContextSection("sheets", "Sheets"), new ContextSection("titleblock", "The title block of the open sheet, read from a copy of its family", OpenSheet), new ContextSection("parameters", "Parameter names of the common categories, with examples"), new ContextSection("links", "Links and imports", false), new ContextSection("warnings", "Warnings", false), new ContextSection("selection", "What is selected now", false) };
        static bool OpenSheet { get { try { return Panel.App?.ActiveUIDocument?.Document?.ActiveView is ViewSheet; } catch (Exception) { return false; } } }
        /// <summary>One part of the context: when Revit does not open the family, the rest of the project is still worth having.</summary>
        object TitleBlock(RunState s) { try { return Run("titleblock.read", new Args(null), s); } catch (AgentException e) { return "Not read: " + e.Message; } catch (Autodesk.Revit.Exceptions.ApplicationException e) { return "Not read: " + e.Message; } }
        public Dictionary<string, object> Context(Args o, RunState s)
        {
            var family = Doc.IsFamilyDocument; var want = o.Has("sections") ? o.Strings("sections") : Sections.Where(x => x.On).Select(x => x.Key).ToList(); var r = new Dictionary<string, object>(); var none = new Args(null);
            foreach (var k in want)
            {
                if (s.Cancelled()) throw new AgentException("Stopped.");
                if (family && Rfa.Parts.Contains(k)) { r[k] = Rfa.Part(Doc, k, 600); continue; }
                r[k] = k switch
                {
                    "titleblock" when !family => Doc.ActiveView is ViewSheet ? TitleBlock(s) : "No sheet is open. Open the sheet with this title block and make the context again.",
                    "summary" when !family => Run("model.summary", none, s), "levels" => Run("levels.list", none, s), "rooms" when !family => Run("rooms.list", none, s), "views" => Run("views.list", none, s), "sheets" when !family => Run("sheets.list", none, s), "links" when !family => Run("links.list", none, s), "warnings" => Run("warnings.list", none, s),
                    "types" => CommonTypes(), "parameters" when !family => CommonParameters(), "selection" => UiDoc.Selection.GetElementIds().Count == 0 ? "Nothing is selected." : Run("items.find", new Args(D("items", D("selection", true))), s),
                    _ => throw new AgentException($"There is no section \"{k}\". There is: {string.Join(", ", Sections.Select(x => x.Key))}."),
                };
            }
            return r;
        }

        sealed class Together : IGroup { readonly TransactionGroup _g; public Together(Document d, string t) { _g = new TransactionGroup(d, t); _g.Start(); } public void Commit() => _g.Assimilate(); public void Dispose() { if (_g.HasStarted() && !_g.HasEnded()) _g.RollBack(); _g.Dispose(); } }
        public IGroup Group(string title) => new Together(Doc, title);
        /// <summary>One change. Revit's warnings are noted; an error takes the change back and says why.</summary>
        static T Tx<T>(RunState s, string name, Func<T> work)
        {
            var said = new List<string>(); using var t = new Transaction(Doc, "BIMja: " + name); var o = t.GetFailureHandlingOptions(); o.SetFailuresPreprocessor(new Failures(said)); o.SetClearAfterRollback(true); t.SetFailureHandlingOptions(o); t.Start();
            T r; try { r = work(); } catch (Exception) { if (t.HasStarted() && !t.HasEnded()) t.RollBack(); throw; }
            if (t.Commit() != TransactionStatus.Committed) throw new AgentException("Revit refused this: " + (said.Count > 0 ? string.Join(" ", said.Distinct().Take(3)) : "it gave no reason.")); foreach (var w in said.Distinct().Take(5)) s.Warn(w); return r;
        }

        // ------------------------------------------------------------------ trying a task and taking it back
        public string CannotTry() { var d = Doc; return d.IsReadOnly ? "This file can only be read, so nothing can be tried in it." : d.IsWorkshared && !d.IsDetached ? "This is a file of a workshared project: trying would borrow elements from colleagues, and Revit does not give those back by itself. Try it in a detached copy." : null; }
        public string State() { var d = Doc; return d.IsFamilyDocument ? Rfa.State(d) : Rfa.Mark(new FilteredElementCollector(d).WhereElementIsNotElementType().ToElementIds().Concat(new FilteredElementCollector(d).WhereElementIsElementType().ToElementIds()).Select(i => i.Value)); }
        /// <summary>A family is small: what is in it now goes into the result, so that the next task starts from there and not from an old context.</summary>
        public Dictionary<string, object> After(RunState s) => Doc.IsFamilyDocument ? Rfa.Parts.Where(k => k != "planes" || !Rfa.IsTitleBlock(Doc)).ToDictionary(k => k, k => Rfa.Part(Doc, k, 600)) : null;

        public object Run(string action, Args a, RunState s)
        {
            try
            {
                var spec = Panel.Ui.Cat.Find(action); if (spec != null && Refuses(spec) is string no) throw new AgentException(no); if (spec != null && spec.Reads) return Reading(action, a, s);
                if (action == "code.run") return Script(a, s);
                if (action == "rfa.to_project") return Rfa.ToProject(Doc, a, s); if (Doc.IsFamilyDocument && action == "file.save") return Rfa.Save(Doc, a, s);
                if (action.StartsWith("rfa.") || Drawing.Contains(action) || Doc.IsFamilyDocument && (action == "items.copy" || action == "family.place")) return s.Dry ? Drafting(action, a, s) : Tx(s, action, () => Drafting(action, a, s));
                switch (action.Split('.')[0])
                {
                    case "level": case "grid": case "wall": case "floor": case "ceiling": case "roof": case "room": case "family": case "mep": case "type": return Tx(s, action, () => Making(action, a, s));
                    case "items": case "parameter": case "project": case "purge": return s.Dry ? Changing(action, a, s) : Tx(s, action, () => Changing(action, a, s));
                    case "view": case "schedule": case "sheet": case "tag": case "dimension": case "text": case "detail": case "revision": return action == "view.open" ? Open(a) : Tx(s, action, () => Papers(action, a, s));
                    default: return Files(action, a, s);
                }
            }
            catch (BridgeException e) { throw new AgentException(e.Message); }
        }
        static readonly string[] Drawing = { "detail.line", "detail.style", "detail.region", "text.create", "text.set", "style.line", "style.text", "image.place" };
        static object Drafting(string action, Args a, RunState s) => Rfa.Work(action, Doc, a, s, (key, move) => { var l = Free(Items(a.Obj(key), s), s, move); Keep(s, l); return l; });

        // ------------------------------------------------------------------ helpers
        const double MM = 304.8; static double Ft(double mm) => mm / MM; static double Mm(double ft) => Math.Round(ft * MM, 1); static double Rad(double deg) => deg * Math.PI / 180;
        static XYZ Pt(double[] p, double z = 0) => new XYZ(Ft(p[0]), Ft(p[1]), Ft(p[2]) + z); static object P(XYZ p) => p == null ? null : new[] { Mm(p.X), Mm(p.Y), Mm(p.Z) }; static string Id(Element e) => e.Id.Value.ToString(CultureInfo.InvariantCulture);
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) if (kv[i + 1] != null) d[(string)kv[i]] = kv[i + 1]; return d; }
        static object Count(long n, string words) => D("count", n, "in_words", $"{n} {words}");
        static IEnumerable<T> All<T>() where T : Element => new FilteredElementCollector(Doc).OfClass(typeof(T)).Cast<T>();
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static T Named<T>(IEnumerable<T> all, string name, string what, Func<T, string> of = null) where T : Element { of ??= x => x.Name; var l = all.ToList(); return l.FirstOrDefault(x => of(x) == name) ?? l.FirstOrDefault(x => Same(of(x), name)) ?? throw new AgentException($"There is no {what} \"{name}\". There is: {(l.Count == 0 ? "none" : string.Join(", ", l.Select(of).Distinct().OrderBy(x => x).Take(40)))}."); }
        static Level LevelNamed(string n) => Named(All<Level>(), n ?? throw new AgentException("\"level\" is needed."), "level");
        static Element ById0(string id) => long.TryParse(id, out var n) ? Doc.GetElement(new ElementId(n)) : Doc.GetElement(id);
        static Element ById(string id) => (long.TryParse(id, out var n) ? Doc.GetElement(new ElementId(n)) : Doc.GetElement(id)) ?? throw new AgentException($"There is no element with the id {id}.");
        static IEnumerable<View> Views => All<View>().Where(v => !v.IsTemplate && v.ViewType != ViewType.ProjectBrowser && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal);
        static View ViewNamed(string n) { if (n == null || Same(n, "active")) return Doc.ActiveView ?? throw new AgentException("No view is open."); return Named(Views, n, "view"); }
        static View TemplateNamed(string n) => Named(All<View>().Where(v => v.IsTemplate), n, "view template");

        static Category Cat(string n)
        {
            if (string.IsNullOrWhiteSpace(n)) throw new AgentException("\"category\" is needed."); if (n.StartsWith("OST_", StringComparison.Ordinal) && Enum.TryParse<BuiltInCategory>(n, out var b) && Category.GetCategory(Doc, b) is Category c) return c;
            var all = Doc.Settings.Categories.Cast<Category>().ToList(); return all.FirstOrDefault(x => Same(x.Name, n)) ?? all.FirstOrDefault(x => Same(x.Name, n + "s")) ?? throw new AgentException($"There is no category \"{n}\". Close to it: {string.Join(", ", all.Where(x => x.Name.IndexOf(n.TrimEnd('s'), StringComparison.OrdinalIgnoreCase) >= 0).Select(x => x.Name).DefaultIfEmpty("Walls, Doors, Rooms, Structural Columns").Take(10))}.");
        }
        static string Family(Element e) => e is ElementType t ? t.FamilyName : (Doc.GetElement(e.GetTypeId()) as ElementType)?.FamilyName; static string TypeName(Element e) => e is ElementType t ? t.Name : Doc.GetElement(e.GetTypeId())?.Name;
        static readonly BuiltInParameter[] LevelAt = { BuiltInParameter.WALL_BASE_CONSTRAINT, BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM, BuiltInParameter.RBS_START_LEVEL_PARAM, BuiltInParameter.LEVEL_PARAM, BuiltInParameter.ROOF_BASE_LEVEL_PARAM, BuiltInParameter.SCHEDULE_LEVEL_PARAM };
        static Level LevelOf(Element e) { if (e.LevelId != ElementId.InvalidElementId && Doc.GetElement(e.LevelId) is Level l) return l; foreach (var b in LevelAt) if (e.get_Parameter(b)?.AsElementId() is ElementId i && Doc.GetElement(i) is Level m) return m; return null; }
        static XYZ Place(Element e) { if (e.Location is LocationPoint p) return p.Point; if (e.Location is LocationCurve c && c.Curve.IsBound) return c.Curve.Evaluate(0.5, true); var b = e.get_BoundingBox(null); return b == null ? null : (b.Min + b.Max) / 2; }

        // ------------------------------------------------------------------ parameters: mm, m2, m3 and degrees; everything else in the project's units
        static Parameter Find(Element e, string name) => name == "Mark" ? e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) ?? e.LookupParameter(name) : e.LookupParameter(name) ?? e.Parameters.Cast<Parameter>().FirstOrDefault(p => Same(p.Definition?.Name, name));
        static object Value(Parameter p)
        {
            if (p == null || !p.HasValue) return null; switch (p.StorageType)
            {
                case StorageType.String: return p.AsString(); case StorageType.Integer: return p.Definition.GetDataType() == SpecTypeId.Boolean.YesNo ? p.AsInteger() == 1 : p.Definition.GetDataType() == SpecTypeId.Int.Integer ? (long)p.AsInteger() : (object)(p.AsValueString() ?? p.AsInteger().ToString(CultureInfo.InvariantCulture));
                case StorageType.Double: { var t = p.Definition.GetDataType(); var v = p.AsDouble(); return t == SpecTypeId.Length ? Mm(v) : t == SpecTypeId.Area ? Math.Round(UnitUtils.ConvertFromInternalUnits(v, UnitTypeId.SquareMeters), 3) : t == SpecTypeId.Volume ? Math.Round(UnitUtils.ConvertFromInternalUnits(v, UnitTypeId.CubicMeters), 4) : t == SpecTypeId.Angle ? Math.Round(v * 180 / Math.PI, 4) : UnitUtils.IsMeasurableSpec(t) ? Math.Round(UnitUtils.ConvertFromInternalUnits(v, p.GetUnitTypeId()), 6) : Math.Round(v, 6); }
                case StorageType.ElementId: { var i = p.AsElementId(); return i == ElementId.InvalidElementId ? null : Doc.GetElement(i)?.Name ?? p.AsValueString(); } default: return null;
            }
        }
        static object Read(Element e, string name)
        {
            switch (name.ToLowerInvariant()) { case "category": return e.Category?.Name; case "family": return Family(e); case "type": return TypeName(e); case "level": return LevelOf(e)?.Name; case "id": return Id(e); case "name": return e.Name; }
            return Value(Find(e, name)) ?? Value(Find(Doc.GetElement(e.GetTypeId()) ?? e, name));
        }
        static string Text(object v) => v == null ? "" : v is bool b ? b ? "Yes" : "No" : Convert.ToString(v, CultureInfo.InvariantCulture);
        static void Put(Parameter p, object v)
        {
            if (p.IsReadOnly) throw new AgentException($"Revit works out \"{p.Definition.Name}\" itself, so it cannot be filled in."); double N() => Args.ToNum(v is bool q ? (q ? 1L : 0L) : v, $"\"{p.Definition.Name}\""); var t = p.Definition.GetDataType(); bool ok;
            switch (p.StorageType)
            {
                case StorageType.String: ok = p.Set(v == null ? "" : v is string s ? s : v is bool ? Text(v) : Json.Write(v)); break;
                case StorageType.Integer: ok = v is string w && t == SpecTypeId.Boolean.YesNo ? p.Set(Same(w, "yes") || Same(w, "true") ? 1 : 0) : v is string x && !double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? p.SetValueString(x) : p.Set((int)Math.Round(N())); break;
                case StorageType.Double: { var d = N(); ok = p.Set(t == SpecTypeId.Length ? Ft(d) : t == SpecTypeId.Area ? UnitUtils.ConvertToInternalUnits(d, UnitTypeId.SquareMeters) : t == SpecTypeId.Volume ? UnitUtils.ConvertToInternalUnits(d, UnitTypeId.CubicMeters) : t == SpecTypeId.Angle ? Rad(d) : UnitUtils.IsMeasurableSpec(t) ? UnitUtils.ConvertToInternalUnits(d, p.GetUnitTypeId()) : d); break; }
                case StorageType.ElementId:
                    {
                        if (v == null || Text(v).Length == 0 || Same(Text(v), "none")) { ok = p.Set(ElementId.InvalidElementId); break; } var name = Text(v); var now = Doc.GetElement(p.AsElementId()); var kind = t == SpecTypeId.Reference.Material ? typeof(Material) : now is Level || LevelAt.Any(b => (long)b == p.Id.Value) ? typeof(Level) : now is Phase ? typeof(Phase) : now?.GetType();
                        var to = kind == null ? null : new FilteredElementCollector(Doc).OfClass(kind).FirstOrDefault(x => Same(x.Name, name)); if (to == null && long.TryParse(name, out var n)) to = Doc.GetElement(new ElementId(n)); ok = p.Set((to ?? throw new AgentException($"\"{p.Definition.Name}\" points to another element, and none is called \"{name}\".")).Id); break;
                    }
                default: throw new AgentException($"\"{p.Definition.Name}\" cannot be filled in.");
            }
            if (!ok) throw new AgentException($"Revit did not take {Json.Write(v)} for \"{p.Definition.Name}\".");
        }

        // ------------------------------------------------------------------ elements
        static readonly string[] Tests = { "equals", "not_equals", "contains", "empty", "not_empty", "greater", "less" };
        static bool Holds(Element e, List<object> c)
        {
            var v = Read(e, (string)c[0]); var t = Text(v); var want = c.Count > 2 ? c[2] : null;
            switch ((string)c[1])
            {
                case "empty": return t.Length == 0; case "not_empty": return t.Length > 0; case "contains": return t.IndexOf(Text(want), StringComparison.OrdinalIgnoreCase) >= 0;
                case "greater": return Args.IsNum(v) && Convert.ToDouble(v, CultureInfo.InvariantCulture) > Args.ToNum(want, "A value"); case "less": return Args.IsNum(v) && Convert.ToDouble(v, CultureInfo.InvariantCulture) < Args.ToNum(want, "A value");
                default: { var same = Args.IsNum(v) && (Args.IsNum(want) || double.TryParse(Text(want), NumberStyles.Float, CultureInfo.InvariantCulture, out _)) ? Math.Abs(Convert.ToDouble(v, CultureInfo.InvariantCulture) - Args.ToNum(want, "A value")) < 0.05 : Same(t, Text(want)); return (string)c[1] == "equals" ? same : !same; }
            }
        }
        /// <summary>The elements a selector means; see "items" in agent/actions/revit.json.</summary>
        static List<Element> Items(Args sel, RunState s, bool need = true)
        {
            if (sel == null) throw new AgentException("\"items\" is needed."); var known = new[] { "ids", "category", "family", "type", "level", "where", "view", "from", "selection", "kind", "text", "within", "style" }; var drawn = Rfa.Keys.Any(sel.Has); if (drawn && !Doc.IsFamilyDocument) throw new AgentException("kind, text, within and style in \"items\" are for a family file. In a project say ids, category, view, from or selection."); if (drawn && new[] { "ids", "from", "selection", "view" }.Any(sel.Has)) throw new AgentException("kind, text, within and style say which things in the family by themselves: leave out ids, from, selection and view."); foreach (var k in sel.D.Keys) if (!known.Contains(k)) throw new AgentException($"\"{k}\" is not known in items. It takes: {string.Join(", ", known)}."); IEnumerable<Element> l;
            if (drawn) { l = Rfa.Pick(Doc, sel); if (sel.Has("category")) { var cs = sel.Strings("category").Select(x => Cat(x).Id).ToList(); l = l.Where(e => e.Category != null && cs.Contains(e.Category.Id)); } }
            else if (sel.Has("ids")) l = Rfa.There(sel.Strings("ids"), ById0, s); else if (sel.Has("from")) l = s.From(sel.Str("from")).OfType<ElementId>().Select(i => Doc.GetElement(i)).Where(e => e != null).ToList(); else if (sel.Bool("selection")) l = UiDoc.Selection.GetElementIds().Select(i => Doc.GetElement(i)).ToList();
            else if (sel.Has("category") || sel.Has("view")) { var c = sel.Has("view") ? new FilteredElementCollector(Doc, ViewNamed(sel.Str("view")).Id) : new FilteredElementCollector(Doc); l = c.WhereElementIsNotElementType(); if (sel.Has("category")) l = c.WherePasses(new ElementMulticategoryFilter(sel.Strings("category").Select(x => Cat(x).Id).ToList())); else if (Doc.IsFamilyDocument) l = l.Where(e => Rfa.Kind(e) != null); else l = l.Where(e => e.Category != null && e.Category.CategoryType == CategoryType.Model && !(e is View)); }
            else throw new AgentException("\"items\" should say which: ids, category, view, from or selection" + (Doc.IsFamilyDocument ? ", or kind, text, within and style" : "") + ".");
            if (sel.Has("family")) l = l.Where(e => Same(Family(e), sel.Str("family"))); if (sel.Has("type")) l = l.Where(e => Same(TypeName(e), sel.Str("type"))); if (sel.Has("level")) { var lv = LevelNamed(sel.Str("level")).Id; l = l.Where(e => LevelOf(e)?.Id == lv); }
            if (sel.Has("where")) { var w = sel.List("where"); if (w != null && w.Count > 0 && w[0] is string) w = new List<object> { w }; var cs = (w ?? throw new AgentException("\"where\" should be a list of conditions.")).Select(x => x is List<object> c && c.Count >= 2 && c[0] is string && c[1] is string t && Tests.Contains(t) && (c.Count > 2 || t.EndsWith("empty")) ? c : throw new AgentException($"A condition is [parameter, test, value], with a test like {string.Join(", ", Tests)}; not {Json.Write(x)}.")).ToList(); l = l.Where(e => cs.All(c => Holds(e, c))); }
            var r = new List<Element>(); int n = 0; foreach (var e in l) { if ((++n & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped."); r.Add(e); } if (need && r.Count == 0) throw new AgentException("No element fits these items: " + Json.Write(sel.D)); return r;
        }
        static void Keep(RunState s, IEnumerable<Element> l) => s.Keep(l.Select(e => e.Id).ToList()); static List<ElementId> Ids(IEnumerable<Element> l) => l.Select(e => e.Id).ToList();
        static object Made(RunState s, params Element[] l) { var x = l.Where(e => e != null).ToList(); Keep(s, x); return D("id", x.Count > 0 ? Id(x[0]) : null, "ids", x.Count > 1 ? x.Select(Id).ToList() : null, "name", x.Count == 1 ? x[0].Name : null, "count", x.Count > 1 ? (object)(long)x.Count : null); }
        static Dictionary<string, object> Short(Element e, IList<string> props = null) { var d = D("id", Id(e), "category", e.Category?.Name, "family", Family(e), "type", TypeName(e), "name", e.Name == TypeName(e) ? null : e.Name, "level", LevelOf(e)?.Name, "at", P(Place(e))); if (props != null && props.Count > 0) d["parameters"] = props.ToDictionary(p => p, p => Read(e, p)); return d; }

        /// <summary>A type by its name (and family), or the project's usual one. A name that is not there is refused, never made up.</summary>
        static T TypeFor<T>(string name, string what, ElementTypeGroup usual, Func<T, bool> fits = null) where T : ElementType { var l = All<T>().Where(x => fits == null || fits(x)); if (name != null) return Named(l, name, what); return Doc.GetElement(Doc.GetDefaultElementTypeId(usual)) as T is T t && (fits == null || fits(t)) ? t : l.FirstOrDefault() ?? throw new AgentException($"The project has no {what}."); }
        static ElementType AnyType(Category c, string family, string type) { var l = new FilteredElementCollector(Doc).WhereElementIsElementType().OfCategoryId(c.Id).Cast<ElementType>().Where(t => family == null || Same(t.FamilyName, family)).ToList(); if (l.Count == 0) throw new AgentException(family == null ? $"The project has no types of {c.Name}." : $"There is no family \"{family}\" in {c.Name}. There is: {string.Join(", ", new FilteredElementCollector(Doc).WhereElementIsElementType().OfCategoryId(c.Id).Cast<ElementType>().Select(t => t.FamilyName).Distinct().Take(30))}."); if (type == null) return l[0]; return l.FirstOrDefault(t => Same(t.Name, type)) ?? throw new AgentException($"There is no type \"{type}\"{(family == null ? "" : " in " + family)}. There is: {string.Join(", ", l.Select(t => t.FamilyName + ": " + t.Name).Take(40))}."); }
    }
}
