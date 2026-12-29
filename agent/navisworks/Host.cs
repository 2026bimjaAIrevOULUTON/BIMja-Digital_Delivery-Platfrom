// Navisworks' side of a task: the open model, how items are found, saved sets and names. The actions are in Model.cs, Clash.cs and Work.cs.
//
// What every Navisworks since 2022 has is used directly. The rest (clash tests, TimeLiner, sectioning, pictures and so on) is called by
// name while it runs, so that this add-in compiles on every Navisworks, Simulate included, and a member that is missing or different in one
// release only stops the action that needs it, with a message that says so.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Navisworks.Api;
using NwApp = Autodesk.Navisworks.Api.Application;

namespace BIMja.Agent.Navisworks
{
    internal sealed partial class Host : IHost
    {
        public Func<TaskFile, string, IList<string>, bool> Ask = (t, f, w) => false; public Action<string, double> Say = (w, p) => { }; public Action<Action> OnMain = w => w(); public Func<Func<bool>> Esc = () => () => false; public Func<bool> Escape() => Esc();
        public string App => "navisworks"; public bool CanTakeBack => false; public void Post(Action work) => OnMain(work); public bool Approve(TaskFile task, string from, IList<string> why) => Ask(task, from, why); public void Progress(string words, double part) => Say(words, part);
        static Document Doc { get { var d = NwApp.ActiveDocument; return d != null && Roots(d).Any() ? d : throw new AgentException("Open a model in Navisworks first."); } }
        static IEnumerable<ModelItem> Roots(Document d) { foreach (ModelItem r in d.Models.RootItems) yield return r; }

        public Dictionary<string, object> Hello()
        {
            var d = NwApp.ActiveDocument; var open = d != null && Roots(d).Any(); var v = typeof(Document).Assembly.GetName().Version;
            return new Dictionary<string, object> { ["version"] = v.Major >= 19 && v.Major < 60 ? (v.Major + 2003).ToString(CultureInfo.InvariantCulture) : v.ToString(), ["document"] = open ? Name(d) : null, ["document_id"] = open ? Folders.Mark(d.FileName + "|" + Name(d)) : null, ["units"] = open ? d.Units.ToString() : null };
        }
        static string Name(Document d) => string.IsNullOrEmpty(d.FileName) ? string.IsNullOrEmpty(d.Title) ? "Unsaved" : d.Title : Path.GetFileName(d.FileName);
        public IList<ContextSection> Sections { get; } = new[] {
            new ContextSection("files", "Files, units and size"), new ContextSection("properties", "Property names with examples, for searches"), new ContextSection("categories", "What is in the model, by type"), new ContextSection("sets", "Selection and search sets"),
            new ContextSection("clashes", "Clash tests and how many results"), new ContextSection("viewpoints", "Saved viewpoints"), new ContextSection("timeliner", "TimeLiner tasks", false), new ContextSection("tree", "The top of the selection tree", false), new ContextSection("selection", "What is selected now", false) };
        public Dictionary<string, object> Context(Args o, RunState s)
        {
            var want = o.Has("sections") ? o.Strings("sections") : Sections.Where(x => x.On).Select(x => x.Key).ToList(); var r = new Dictionary<string, object>(); Args none = new Args(null), few = new Args(D("limit", 100L));
            foreach (var k in want)
            {
                if (s.Cancelled()) throw new AgentException("Stopped.");
                try
                {
                    switch (k)
                    {
                        case "files": r[k] = Run("model.files", none, s); break; case "properties": r[k] = PropertyNames(s); break; case "categories": r[k] = CountBy(null, new Args(D("limit", 60L)), s); break; case "sets": r[k] = Run("sets.list", new Args(D("count", false)), s); break; case "clashes": r[k] = Run("clash.list", none, s); break;
                        case "viewpoints": r[k] = Run("view.list", none, s); break; case "timeliner": r[k] = Run("timeliner.list", few, s); break; case "tree": r[k] = Run("model.tree", few, s); break; case "selection": r[k] = Run("selection.get", none, s); break;
                        default: throw new AgentException($"There is no section \"{k}\". There is: {string.Join(", ", Sections.Select(x => x.Key))}.");
                    }
                }
                catch (AgentException e) when (Sections.Any(x => x.Key == k)) { r[k] = "Not available: " + e.Message; } // Simulate has no Clash Detective, for example
            }
            return r;
        }

        /// <summary>One Undo step, through Document.BeginTransaction. What was done before a step failed stays in the model, and Undo takes it back.</summary>
        sealed class Step : IGroup
        {
            IDisposable _t; public Step(Document d, string title) { try { _t = d.GetType().GetMethod("BeginTransaction", new[] { typeof(string) })?.Invoke(d, new object[] { title }) as IDisposable; } catch (Exception) { } }
            public void Commit() { try { _t?.GetType().GetMethod("Commit", Type.EmptyTypes)?.Invoke(_t, null); } finally { var t = _t; _t = null; t?.Dispose(); } }
            public void Dispose() { if (_t != null) Commit(); }
        }
        public IGroup Group(string title) => new Step(Doc, title);

        public object Run(string action, Args a, RunState s)
        {
            try
            {
                switch (action.Split('.')[0])
                {
                    case "model": case "selection": case "sets": case "export": return InModel(action, a, s);
                    case "clash": return Clashes(action, a, s);
                    default: return Working(action, a, s);
                }
            }
            catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException e) { throw new AgentException($"This Navisworks does not offer what {action} needs: {e.Message}"); }
        }

        // ------------------------------------------------------------------ helpers
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) if (kv[i + 1] != null) d[(string)kv[i]] = kv[i + 1]; return d; }
        static object Count(long n, string words) => D("count", n, "in_words", $"{n} {words}");
        static double Mm(Document d) => UnitConversion.ScaleFactor(d.Units, Units.Millimeters);
        static double[] P(Point3D p, double k) => new[] { Math.Round(p.X * k, 1), Math.Round(p.Y * k, 1), Math.Round(p.Z * k, 1) }; static Point3D Pt(double[] p, double mm) => new Point3D(p[0] / mm, p[1] / mm, p[2] / mm);
        static List<string> NamesIn(IEnumerable all) => all.Cast<object>().Select(x => x.ToString()).Take(30).ToList();
        static string UserName => Environment.UserName;

        /// <summary>A type of the Navisworks API by its full name; its assembly is loaded from Navisworks' own folder when it is not yet.</summary>
        internal static Type T(string name, string dll = null, bool need = true)
        {
            Type Look() => AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("Autodesk.", StringComparison.OrdinalIgnoreCase) || a.GetName().Name.StartsWith("navisworks", StringComparison.OrdinalIgnoreCase)).Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null);
            var hit = Look(); if (hit != null) return hit; if (dll != null) { var f = Path.Combine(Path.GetDirectoryName(typeof(Document).Assembly.Location) ?? "", dll); if (File.Exists(f)) { Assembly.LoadFrom(f); hit = Look(); } }
            return hit ?? (need ? throw new AgentException($"This Navisworks does not have {name.Substring(name.LastIndexOf('.') + 1)}.") : (Type)null);
        }
        static dynamic New(string type, params object[] args) => Activator.CreateInstance(T(type), args);
        static object EnumOf(Type t, string name) { var hit = Enum.GetNames(t).FirstOrDefault(n => n.Equals(name.Replace("_", ""), StringComparison.OrdinalIgnoreCase)); return hit != null ? Enum.Parse(t, hit) : throw new AgentException($"\"{name}\" is not one of: {string.Join(", ", Enum.GetNames(t))}."); }
        /// <summary>Calls a method whose last arguments differ between releases: what is missing at the end is filled with the user's name or left empty.</summary>
        static object ByName(object on, string method, params object[] args)
        {
            foreach (var m in on.GetType().GetMethods().Where(x => x.Name == method && x.GetParameters().Length >= args.Length).OrderBy(x => x.GetParameters().Length))
            {
                var p = m.GetParameters(); if (Enumerable.Range(0, args.Length).Any(i => args[i] != null && !p[i].ParameterType.IsInstanceOfType(args[i]))) continue; var all = new object[p.Length]; Array.Copy(args, all, args.Length);
                for (int i = args.Length; i < p.Length; i++) all[i] = p[i].ParameterType == typeof(string) ? UserName : p[i].HasDefaultValue ? p[i].DefaultValue : p[i].ParameterType.GetConstructor(new[] { typeof(string) })?.Invoke(new object[] { UserName }) ?? (p[i].ParameterType.IsValueType ? Activator.CreateInstance(p[i].ParameterType) : null);
                return m.Invoke(on, all);
            }
            throw new AgentException($"This Navisworks has no {on.GetType().Name}.{method} for add-ins.");
        }

        // ------------------------------------------------------------------ property values
        static readonly Dictionary<string, MethodInfo> _to = new Dictionary<string, MethodInfo>();
        /// <summary>A property's value: a text, a number, true or false. Lengths, areas and volumes come as Navisworks stores them.</summary>
        internal static object Val(VariantData v)
        {
            if (v == null) return null; string kind; try { kind = ((object)((dynamic)v).DataType).ToString(); } catch (Exception) { return v.ToDisplayString(); } if (kind == "None") return null; if (kind == "DisplayString") return v.ToDisplayString();
            if (!_to.TryGetValue(kind, out var m)) _to[kind] = m = typeof(VariantData).GetMethod("To" + kind, Type.EmptyTypes); object x; try { x = m != null ? m.Invoke(v, null) : null; } catch (Exception) { x = null; }
            switch (x)
            {
                case null: { var t = v.ToString(); var i = t.IndexOf(':'); return i > 0 ? t.Substring(i + 1) : t; }
                case int n: return (long)n; case double d: return double.IsNaN(d) || double.IsInfinity(d) ? null : (object)Math.Round(d, 6); case bool _: case string _: return x; case DateTime t: return t.ToString("s"); default: return x.GetType().GetProperty("DisplayName")?.GetValue(x, null) as string ?? x.ToString();
            }
        }
        static string Text(object v) => v == null ? null : v is bool b ? b ? "Yes" : "No" : Convert.ToString(v, CultureInfo.InvariantCulture);
        static (string cat, string prop) Prop(string s) { var i = s.IndexOf('/'); if (i <= 0 || i == s.Length - 1) throw new AgentException($"\"{s}\" should be Category/Property, for example Element/Category, as the Properties window shows them."); return (s.Substring(0, i).Trim(), s.Substring(i + 1).Trim()); }
        static VariantData Raw(ModelItem i, string cat, string prop) { try { return i.PropertyCategories.FindPropertyByDisplayName(cat, prop)?.Value; } catch (Exception) { return null; } }
        /// <summary>The property of an item, or of the nearest item above it that has one: geometry inside a wall answers for the wall.</summary>
        static object ValUp(ModelItem i, string cat, string prop) { if (i == null) return null; foreach (ModelItem x in i.AncestorsAndSelf) { var v = Raw(x, cat, prop); if (v != null) return Val(v); } return null; }

        // ------------------------------------------------------------------ items
        static readonly string[] Tests = { "equals", "not_equals", "contains", "exists", "greater", "less" };
        sealed class Cond
        {
            public string Cat, Prop, Test; public object Value;
            /// <summary>Navisworks' own search can answer these; the others are checked item by item afterwards.</summary>
            public bool Native => Test == "equals" || Test == "contains" || Test == "exists";
            public bool Holds(ModelItem i) { var v = Val(Raw(i, Cat, Prop)); if (v == null) return false; if (Test == "exists") return true; if (Test == "greater" || Test == "less") return Args.IsNum(v) || double.TryParse(Text(v), NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? Test == "greater" ? Args.ToNum(v, Prop) > Args.ToNum(Value, "A value") : Args.ToNum(v, Prop) < Args.ToNum(Value, "A value") : false; var same = string.Equals(Text(v), Text(Value), StringComparison.OrdinalIgnoreCase); return Test == "equals" ? same : Test == "not_equals" ? !same : Text(v).IndexOf(Text(Value) ?? "", StringComparison.OrdinalIgnoreCase) >= 0; }
        }
        static List<Cond> Conds(object o)
        {
            if (!(o is List<object> l) || l.Count == 0) throw new AgentException("Conditions should be a list like [[\"Element\", \"Category\", \"equals\", \"Walls\"]]."); if (l[0] is string) l = new List<object> { l };
            return l.Select(x => { if (!(x is List<object> c) || c.Count < 3 || !(c[0] is string cat) || !(c[1] is string prop) || !(c[2] is string test)) throw new AgentException("A condition is [category, property, test, value], not " + Json.Write(x) + "."); if (!Tests.Contains(test)) throw new AgentException($"\"{test}\" is not a test. There is: {string.Join(", ", Tests)}."); if (test != "exists" && c.Count < 4) throw new AgentException("A condition is missing its value: " + Json.Write(x)); return new Cond { Cat = cat, Prop = prop, Test = test, Value = c.Count > 3 ? c[3] : null }; }).ToList();
        }
        static Search NewSearch(ModelItemCollection inside) { var q = new Search(); if (inside == null) q.Selection.SelectAll(); else q.Selection.CopyFrom(inside); q.Locations = SearchLocations.DescendantsAndSelf; return q; }
        /// <summary>The value as this model stores it: "3" can be a text or a whole number, and Navisworks' search needs the same kind.</summary>
        static VariantData AsStored(Document d, Cond c, RunState s)
        {
            if (c.Value is string t) { var q = NewSearch(null); q.SearchConditions.Add(SearchCondition.HasPropertyByDisplayName(c.Cat, c.Prop).EqualValue(VariantData.FromDisplayString(t))); if (Any(q, d)) return VariantData.FromDisplayString(t); }
            var h = NewSearch(null); h.SearchConditions.Add(SearchCondition.HasPropertyByDisplayName(c.Cat, c.Prop)); var seen = new List<string>(); int n = 0; var want = Text(c.Value);
            foreach (ModelItem i in h.FindAll(d, false)) { if ((++n & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped."); var raw = Raw(i, c.Cat, c.Prop); var x = Text(Val(raw)); if (x == null) continue; if (string.Equals(x, want, StringComparison.OrdinalIgnoreCase)) return raw; if (seen.Count < 12 && !seen.Contains(x)) seen.Add(x); }
            s.Warn(n == 0 ? $"Nothing in this model has the property {c.Cat}/{c.Prop}. The context file lists the names." : $"{c.Cat}/{c.Prop} is never \"{want}\" here. It is, for example: {string.Join(", ", seen)}."); return VariantData.FromDisplayString(want ?? "");
        }
        static bool Any(Search q, Document d) { try { return (object)((dynamic)q).FindFirst(d, false) != null; } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return q.FindAll(d, false).Count > 0; } }
        static SearchCondition Native(Document d, Cond c, RunState s) { var sc = SearchCondition.HasPropertyByDisplayName(c.Cat, c.Prop); return c.Test == "equals" ? sc.EqualValue(AsStored(d, c, s)) : c.Test == "contains" ? sc.DisplayStringContains(Text(c.Value)) : c.Test == "not_equals" ? (SearchCondition)((dynamic)sc.EqualValue(AsStored(d, c, s))).Negate() : sc; }
        /// <summary>"not_equals" alone would also match everything that has no such property.</summary>
        static IEnumerable<SearchCondition> Natives(Document d, Cond c, RunState s) { if (c.Test == "not_equals") yield return SearchCondition.HasPropertyByDisplayName(c.Cat, c.Prop); yield return Native(d, c, s); }
        static IEnumerable<ModelItem> Find(Document d, List<Cond> all, ModelItemCollection inside, RunState s)
        {
            var q = NewSearch(inside); foreach (var c in all) q.SearchConditions.Add(c.Native ? Native(d, c, s) : SearchCondition.HasPropertyByDisplayName(c.Cat, c.Prop)); var rest = all.Where(c => !c.Native).ToList(); int n = 0;
            foreach (ModelItem i in q.FindAll(d, false)) { if ((++n & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped."); if (rest.All(c => c.Holds(i))) yield return i; }
        }
        /// <summary>The items a selector means; see "items" in agent/actions/navisworks.json.</summary>
        static ModelItemCollection Items(Document d, Args sel, RunState s, bool need = true)
        {
            if (sel == null) throw new AgentException("\"items\" is needed."); var known = new[] { "set", "where", "any", "file", "from", "selection", "all", "inside" }; foreach (var k in sel.D.Keys) if (!known.Contains(k)) throw new AgentException($"\"{k}\" is not known in items. It takes: {string.Join(", ", known)}.");
            var inside = sel.Has("inside") ? Items(d, sel.Obj("inside") ?? throw new AgentException("\"inside\" should be items in { }."), s) : null; var c = new ModelItemCollection();
            if (sel.Has("where") || sel.Has("any"))
            {
                if (sel.Has("any")) { var had = new HashSet<ModelItem>(); foreach (var g in sel.List("any") ?? throw new AgentException("\"any\" should be a list of groups of conditions.")) foreach (var i in Find(d, (sel.Has("where") ? Conds(sel["where"]) : new List<Cond>()).Concat(Conds(g)).ToList(), inside, s)) if (had.Add(i)) c.Add(i); }
                else c.AddRange(Find(d, Conds(sel["where"]), inside, s));
            }
            else if (sel.Has("set")) c.AddRange(((SelectionSet)Set(d, sel.Str("set"))).GetSelectedItems(d));
            else if (sel.Has("file")) { var f = sel.Str("file"); var hit = Files(d).Where(x => Same(x.DisplayName, f)).ToList(); if (hit.Count == 0) throw new AgentException($"There is no file \"{f}\" in this model. There is: {string.Join(", ", Files(d).Select(x => x.DisplayName).Take(40))}."); c.AddRange(hit); }
            else if (sel.Has("from")) { var had = new HashSet<ModelItem>(); foreach (var o in s.From(sel.Str("from"))) foreach (var i in o is Hit h ? new[] { h.A, h.B } : new[] { o as ModelItem }) if (i != null && had.Add(i)) c.Add(i); }
            else if (sel.Bool("selection")) c.AddRange(d.CurrentSelection.SelectedItems);
            else if (sel.Bool("all")) c.AddRange(Roots(d));
            else throw new AgentException("\"items\" should say which: set, where, any, file, from, selection or all.");
            if (inside != null && !sel.Has("where") && !sel.Has("any")) { var within = new HashSet<ModelItem>(inside); var kept = new ModelItemCollection(); foreach (ModelItem i in c) if (i.AncestorsAndSelf.Any(within.Contains)) kept.Add(i); c = kept; }
            if (need && c.Count == 0) throw new AgentException("Nothing in the model matches these items: " + Json.Write(sel.D) + (s.Warnings.Count > 0 ? " " + s.Warnings[s.Warnings.Count - 1] : "")); return c;
        }
        static bool Same(string name, string want) => name != null && (name.Equals(want, StringComparison.OrdinalIgnoreCase) || Path.GetFileNameWithoutExtension(name).Equals(want, StringComparison.OrdinalIgnoreCase));
        /// <summary>The files in the model: the loaded ones, and the ones inside an NWD or NWF.</summary>
        static IEnumerable<ModelItem> Files(Document d) { foreach (var r in Roots(d)) foreach (var f in FilesIn(r, 0)) yield return f; }
        static IEnumerable<ModelItem> FilesIn(ModelItem i, int depth) { yield return i; if (depth > 4) yield break; foreach (ModelItem c in i.Children) if (System.Text.RegularExpressions.Regex.IsMatch(c.DisplayName ?? "", @"\.[A-Za-z0-9]{2,5}$") && (c.ClassDisplayName ?? "").IndexOf("file", StringComparison.OrdinalIgnoreCase) >= 0) foreach (var f in FilesIn(c, depth + 1)) yield return f; }
        static string Label(ModelItem i) { var n = i.DisplayName; return string.IsNullOrEmpty(n) ? i.ClassDisplayName : n; }
        static Dictionary<string, object> Short(ModelItem i, IList<string> props = null)
        {
            string up = null; foreach (ModelItem x in i.Ancestors) if (!string.IsNullOrEmpty(x.DisplayName)) { up = x.DisplayName; break; } string file = null; foreach (ModelItem x in i.AncestorsAndSelf) if (System.Text.RegularExpressions.Regex.IsMatch(x.DisplayName ?? "", @"\.(nwc|nwd|nwf|rvt|dwg|ifc|dgn|skp|step|stp|fbx)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) { file = x.DisplayName; break; }
            var d = D("name", Label(i), "type", i.ClassDisplayName, "in", up, "file", file == up ? null : file); if (props != null && props.Count > 0) d["properties"] = props.ToDictionary(p => p, p => { var (c, q) = Prop(p); return ValUp(i, c, q); }); return d;
        }
        static double[] Box(IEnumerable<ModelItem> items, double k) { double[] r = null; foreach (var i in items) { var b = i.BoundingBox(); if (b == null || b.IsEmpty) continue; var x = new[] { b.Min.X * k, b.Min.Y * k, b.Min.Z * k, b.Max.X * k, b.Max.Y * k, b.Max.Z * k }; if (r == null) r = x; else for (int j = 0; j < 3; j++) { r[j] = Math.Min(r[j], x[j]); r[j + 3] = Math.Max(r[j + 3], x[j + 3]); } } return r; }

        // ------------------------------------------------------------------ saved things: sets, viewpoints, tests, tasks
        static IEnumerable<(string path, SavedItem item, GroupItem parent, int index)> Walk(GroupItem g, string at = "") { for (int i = 0; i < g.Children.Count; i++) { var c = g.Children[i]; var p = at + c.DisplayName; yield return (p, c, g, i); if (c is GroupItem k && !(c is SelectionSet) && !(c is SavedViewpointAnimation) && c.GetType().Name != "ClashTest" && c.GetType().Name != "TimelinerTask") foreach (var x in Walk(k, p + "/")) yield return x; } }
        static (string path, SavedItem item, GroupItem parent, int index) Saved(GroupItem root, string want, Func<SavedItem, bool> kind, string what)
        {
            var all = Walk(root).Where(x => kind(x.item)).ToList(); var hit = all.Where(x => x.path.Equals(want, StringComparison.OrdinalIgnoreCase)).ToList(); if (hit.Count == 0) hit = all.Where(x => x.item.DisplayName.Equals(want, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hit.Count == 1) return hit[0]; throw new AgentException(hit.Count > 1 ? $"There are {hit.Count} {what}s \"{want}\". Give the folder too: {string.Join("; ", hit.Select(x => x.path).Take(10))}." : $"There is no {what} \"{want}\". There is: {(all.Count == 0 ? "none" : string.Join("; ", all.Select(x => x.path).Take(40)))}.");
        }
        static SavedItem Set(Document d, string name) => Saved(d.SelectionSets.RootItem, name, x => x is SelectionSet, "saved set").item;
        /// <summary>The folder with this path, made when it is missing. add: the document's own way to add a copy.</summary>
        static GroupItem Folder(GroupItem root, string path, Action<GroupItem, SavedItem> add)
        {
            var at = root; foreach (var n in (path ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim())) { GroupItem Hit() => at.Children.Cast<SavedItem>().OfType<FolderItem>().LastOrDefault(f => f.DisplayName.Equals(n, StringComparison.OrdinalIgnoreCase)); var f0 = Hit(); if (f0 == null) { add(at, new FolderItem { DisplayName = n }); f0 = Hit() ?? throw new AgentException($"Navisworks did not make the folder \"{n}\"."); } at = f0; } return at;
        }
        static GroupItem FolderIfThere(GroupItem root, string path) { var at = root; foreach (var n in (path ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) { at = at.Children.Cast<SavedItem>().OfType<FolderItem>().LastOrDefault(f => f.DisplayName.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase)); if (at == null) return null; } return at; }
    }
    /// <summary>A clash result a step found, kept by its GUID because Navisworks makes new objects when results move.</summary>
    internal sealed class Hit { public Guid Id; public ModelItem A, B; public string Name, Test; public double[] At; }
}
