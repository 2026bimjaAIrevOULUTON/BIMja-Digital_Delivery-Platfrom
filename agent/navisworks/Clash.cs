// Navisworks: Clash Detective (Navisworks Manage). Results themselves (GUID, status, comments) stay as they are when they are grouped.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Autodesk.Navisworks.Api;

namespace BIMja.Agent.Navisworks
{
    internal sealed partial class Host
    {
        const string C = "Autodesk.Navisworks.Api.Clash.";
        static dynamic ClashData(Document d)
        {
            T(C + "ClashTest", "Autodesk.Navisworks.Clash.dll", false); object clash = null; var ext = T(C + "DocumentExtensions", null, false); if (ext != null) clash = ext.GetMethod("GetClash")?.Invoke(null, new object[] { d });
            if (clash == null) try { clash = ((dynamic)d).Clash; } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { } object data = null; try { data = clash == null ? null : (object)((dynamic)clash).TestsData; } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { } return data ?? throw new AgentException("Clash Detective is not there. It comes with Navisworks Manage, not with Simulate or Freedom.");
        }
        static bool Is(object o, string type) => o != null && o.GetType().Name == type;
        static List<GroupItem> ClashTests(Document d) { var l = new List<GroupItem>(); void Go(IEnumerable all) { foreach (SavedItem i in all) if (Is(i, "ClashTest")) l.Add((GroupItem)i); else if (i is GroupItem g) Go(g.Children); } Go((IEnumerable)ClashData(d).Tests); return l; }
        static List<GroupItem> TestsNamed(Document d, Args a, bool all = true)
        {
            var l = ClashTests(d); if (!a.Has("test")) return all ? l.Count > 0 ? l : throw new AgentException("There are no clash tests yet. clash.create or clash.matrix makes them.") : throw new AgentException("\"test\" is needed.");
            return a.Strings("test").SelectMany(n => { var h = l.Where(t => t.DisplayName.Equals(n, StringComparison.OrdinalIgnoreCase)).ToList(); return h.Count > 0 ? h : throw new AgentException($"There is no clash test \"{n}\". There is: {(l.Count == 0 ? "none" : string.Join(", ", l.Select(t => t.DisplayName).Take(40)))}."); }).ToList();
        }
        static GroupItem Test(Document d, Guid id) => ClashTests(d).FirstOrDefault(t => t.Guid == id) ?? throw new AgentException("A clash test disappeared while this ran.");
        static IEnumerable<SavedItem> Results(GroupItem g) { foreach (SavedItem i in g.Children) if (Is(i, "ClashResult")) yield return i; else if (i is GroupItem k) foreach (var x in Results(k)) yield return x; }
        static string StatusOf(object r) => ((object)((dynamic)r).Status).ToString();
        static readonly string[] Open = { "New", "Active", "Reviewed" };
        static ModelItem Side(object r, bool a) { dynamic x = r; return a ? (ModelItem)x.CompositeItem1 ?? (ModelItem)x.Item1 : (ModelItem)x.CompositeItem2 ?? (ModelItem)x.Item2; }
        static string AssignedTo(object r) { try { var v = r.GetType().GetProperty("AssignedTo")?.GetValue(r, null); return v as string ?? v?.GetType().GetProperty("DisplayName")?.GetValue(v, null) as string; } catch (Exception) { return null; } }
        Hit HitOf(SavedItem r, GroupItem t, double mm) => new Hit { Id = r.Guid, A = Side(r, true), B = Side(r, false), Name = r.DisplayName, Test = t.DisplayName, At = P((Point3D)((dynamic)r).Center, mm) };

        object Clashes(string action, Args a, RunState s)
        {
            var d = Doc; var mm = Mm(d); dynamic data = ClashData(d);
            switch (action)
            {
                case "clash.list": { var l = ClashTests(d).Select(t => { dynamic x = t; var st = Results(t).GroupBy(StatusOf).ToDictionary(g => g.Key, g => (object)(long)g.Count()); return (object)D("test", t.DisplayName, "type", ((object)x.TestType).ToString(), "tolerance_mm", Math.Round((double)x.Tolerance * mm, 2), "state", ((object)x.Status).ToString(), "last_run", ((object)x.LastRun as DateTime?)?.ToString("s"), "results", st, "groups", (long)t.Children.Cast<SavedItem>().Count(i => Is(i, "ClashResultGroup"))); }).ToList(); return D("count", (long)l.Count, "items", l); }
                case "clash.results":
                    {
                        var want = new HashSet<string>(a.Has("status") ? a.Strings("status") : Open.ToList(), StringComparer.OrdinalIgnoreCase); var props = a.Has("properties") ? a.Strings("properties") : null; var most = Math.Max(0, a.Int("limit", 100)); var hits = new List<Hit>(); var l = new List<object>(); int n = 0;
                        foreach (var t in TestsNamed(d, a)) foreach (var r in Results(t)) { if ((++n & 255) == 0 && s.Cancelled()) throw new AgentException("Stopped."); if (!want.Contains(StatusOf(r))) continue; var h = HitOf(r, t, mm); hits.Add(h); if (l.Count < most) l.Add(D("name", h.Name, "test", h.Test, "status", StatusOf(r), "distance_mm", Math.Round((double)((dynamic)r).Distance * mm, 1), "at", h.At, "assigned_to", AssignedTo(r), "a", h.A == null ? null : Short(h.A, props), "b", h.B == null ? null : Short(h.B, props))); }
                        s.Keep(hits); return D("count", (long)hits.Count, "items", l, "note", hits.Count > most ? $"Only the first {most} are listed; later steps use all {hits.Count}." : null);
                    }
                case "clash.create": return Create(d, a, s, a.Need("name"), a.Obj("a"), a.Obj("b"), mm);
                case "clash.matrix":
                    {
                        var sets = a.Strings("sets"); if (sets.Count < 2 && !a.Bool("same")) throw new AgentException("At least two sets are needed."); var made = new List<object>(); foreach (var n in sets) Set(d, n); if (sets.Count > 40) throw new AgentException("At most 40 sets in one matrix.");
                        for (int i = 0; i < sets.Count; i++) for (int j = a.Bool("same") ? i : i + 1; j < sets.Count; j++) { if (s.Cancelled()) throw new AgentException("Stopped."); string x = sets[i].Split('/').Last(), y = sets[j].Split('/').Last(); made.Add(Create(d, a, s, x + " x " + y, new Args(D("set", sets[i])), new Args(D("set", sets[j])), mm)); } return D("count", (long)made.Count, "items", made);
                    }
                case "clash.run":
                    {
                        var l = new List<object>(); foreach (var t in TestsNamed(d, a).Select(x => (x.Guid, x.DisplayName)).ToList()) { if (s.Cancelled()) throw new AgentException("Stopped."); Say("Clash test: " + t.DisplayName, 0.5); data.TestsRunTest((dynamic)Test(d, t.Guid)); l.Add(D("test", t.DisplayName, "results", Results(Test(d, t.Guid)).GroupBy(StatusOf).ToDictionary(g => g.Key, g => (object)(long)g.Count()))); } return D("count", (long)l.Count, "items", l);
                    }
                case "clash.group": return Grouping(d, a, s, data, mm);
                case "clash.ungroup": { long n = 0, g = 0; var pre = a.Need("prefix"); foreach (var id in TestsNamed(d, a).Select(t => t.Guid).ToList()) { (long x, long y) = ((long, long))Apart(d, data, id, pre); n += x; g += y; } return D("groups_taken_apart", g, "results", n); }
                case "clash.status":
                    {
                        var l = Chosen(d, a, s); if (s.Dry) return Count(l.Count, "results to change"); var to = EnumOf(T(C + "ClashResultStatus"), a.Str("status")); foreach (var r in l) { if (a.Has("comment")) { var all = new CommentCollection(); foreach (Comment c in r.Comments) all.Add(c); all.Add(new Comment(a.Str("comment"), a.Str("status") == "Resolved" ? CommentStatus.Resolved : CommentStatus.Active, UserName)); ByName((object)data, "TestsEditResultComments", r, all); } ByName((object)data, "TestsEditResultStatus", r, to); } return Count(l.Count, $"results set to {a.Str("status")}");
                    }
                case "clash.assign":
                    {
                        var l = Chosen(d, a, s); if (s.Dry) return Count(l.Count, "results to assign"); var m = ((object)data).GetType().GetMethods().FirstOrDefault(x => x.Name == "TestsEditResultAssignedTo" && x.GetParameters().Length >= 2) ?? throw new AgentException("This Navisworks has no way for add-ins to assign a clash."); var t = m.GetParameters()[1].ParameterType; var who = t == typeof(string) ? a.Str("to") : t.GetConstructor(new[] { typeof(string) })?.Invoke(new object[] { a.Str("to") }) ?? throw new AgentException("This Navisworks has no way for add-ins to assign a clash."); foreach (var r in l) ByName((object)data, "TestsEditResultAssignedTo", r, who); return Count(l.Count, $"results assigned to {a.Str("to")}");
                    }
                case "clash.delete":
                    {
                        var l = TestsNamed(d, a, false); var results = l.Sum(t => (long)Results(t).Count()); if (!s.Dry) foreach (var id in l.Select(t => t.Guid).ToList()) Remove(data, id);
                        return D("tests", (long)l.Count, "results", results, "in_words", $"{l.Count} tests with {results} results " + (s.Dry ? "to delete" : "deleted"));
                    }
                case "clash.report": return Report(d, a, s, mm);
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }

        /// <summary>Takes a test out, wherever its folder is.</summary>
        static void Remove(dynamic data, Guid id)
        {
            GroupItem parent = null; int at = -1; bool Look(IEnumerable all, GroupItem p) { int i = 0; foreach (SavedItem x in all) { if (x.Guid == id) { parent = p; at = i; return true; } if (x is GroupItem g && !Is(x, "ClashTest") && Look(g.Children, g)) return true; i++; } return false; }
            if (!Look((IEnumerable)data.Tests, null)) return; if (parent != null) data.TestsRemoveAt((dynamic)parent, at); else data.TestsRemoveAt(at);
        }
        Dictionary<string, object> Create(Document d, Args a, RunState s, string name, Args first, Args second, double mm)
        {
            dynamic data = ClashData(d); var old = ClashTests(d).FirstOrDefault(t => t.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)); if (old != null && !a.Bool("replace")) throw new AgentException($"There is a clash test \"{name}\" already. Say \"replace\": true, or give another name.");
            var tol = a.Num("tolerance_mm", 10); if (tol < 0) throw new AgentException("The tolerance cannot be less than 0."); if (s.Dry) { return D("test", name, "a", (long)Items(d, first, s).Count, "b", (long)Items(d, second, s).Count, "replaces", old != null ? (object)true : null); }
            dynamic t = New(C + "ClashTest"); t.DisplayName = name; ((object)t).GetType().GetProperty("TestType").SetValue((object)t, EnumOf(T(C + "ClashTestType"), a.Str("type", "hard")), null); t.Tolerance = tol / mm; t.MergeComposites = true;
            Fill(d, (object)t.SelectionA.Selection, first, s); Fill(d, (object)t.SelectionB.Selection, second, s); if (old != null) Remove(data, old.Guid); data.TestsAddCopy(t);
            var made = ClashTests(d).LastOrDefault(x => x.DisplayName == name) ?? throw new AgentException("Navisworks did not keep the test."); if (!a.Bool("run")) return D("test", name); var id = made.Guid; data.TestsRunTest((dynamic)made); return D("test", name, "results", (long)Results(Test(d, id)).Count());
        }
        /// <summary>A saved set goes in as the set itself, so that the test follows it; anything else as the items found now.</summary>
        static void Fill(Document d, object selection, Args sel, RunState s)
        {
            if (sel != null && sel.Has("set") && sel.D.Count == 1) try { var src = (object)((dynamic)d.SelectionSets).CreateSelectionSource((dynamic)Set(d, sel.Str("set"))); dynamic all = New("Autodesk.Navisworks.Api.SelectionSourceCollection"); all.Add((dynamic)src); ((dynamic)selection).CopyFrom(all); return; } catch (Exception e) when (!(e is AgentException)) { s.Warn("The set could not be linked to the test, so the test holds the items it has now."); }
            ((dynamic)selection).CopyFrom(Items(d, sel, s));
        }

        /// <summary>The results an action means: from an earlier step, by name, or all of some tests.</summary>
        List<SavedItem> Chosen(Document d, Args a, RunState s)
        {
            if (!a.Has("from") && !a.Has("test") && !a.Has("name")) throw new AgentException("Say which results: \"from\" a clash.results step, \"test\" or \"name\"."); var l = (a.Has("test") ? TestsNamed(d, a) : ClashTests(d)).SelectMany(t => a.Has("name") ? t.Children.Cast<SavedItem>().SelectMany(x => x.DisplayName == a.Str("name") ? x is GroupItem g && !Is(x, "ClashResult") ? Results(g) : new[] { x } : x is GroupItem k && !Is(x, "ClashResult") ? Results(k).Where(y => y.DisplayName == a.Str("name")) : new SavedItem[0]) : Results(t)).ToList();
            if (a.Has("from")) { var ids = new HashSet<Guid>(s.From(a.Str("from")).OfType<Hit>().Select(h => h.Id)); if (ids.Count == 0) throw new AgentException($"The step \"{a.Str("from")}\" has no clash results."); l = l.Where(r => ids.Contains(r.Guid)).ToList(); } return l.Count > 0 ? l : throw new AgentException("No clash result fits this.");
        }

        // ------------------------------------------------------------------ groups
        static (long results, long groups) Apart(Document d, dynamic data, Guid id, string prefix)
        {
            long n = 0, gs = 0; for (int g = Test(d, id).Children.Count - 1; g >= 0; g--) { var t = Test(d, id); if (!Is(t.Children[g], "ClashResultGroup") || t.Children[g].DisplayName == null || !t.Children[g].DisplayName.StartsWith(prefix, StringComparison.Ordinal)) continue; var old = (GroupItem)t.Children[g]; for (int k = old.Children.Count - 1; k >= 0; k--) { data.TestsMove((dynamic)old, k, (dynamic)t, t.Children.Count); n++; } data.TestsRemoveAt((dynamic)t, g); gs++; } return (n, gs);
        }
        object Grouping(Document d, Args a, RunState s, dynamic data, double mm)
        {
            var by = a.Str("by"); var prefix = a.Str("prefix", "BIMja: "); if (prefix.Length == 0) throw new AgentException("The prefix is needed, so that these groups can be told from yours."); var (cat, prop) = by == "property" ? Prop(a.Need("property")) : (null, null); int least = Math.Max(1, a.Int("least", 2)); var sum = new List<object>(); long moved = 0;
            foreach (var id in TestsNamed(d, a).Select(t => t.Guid).ToList())
            {
                if (s.Cancelled()) throw new AgentException("Stopped."); if (!s.Dry) Apart(d, data, id, prefix); var t = Test(d, id); var loose = Enumerable.Range(0, t.Children.Count).Where(i => Is(t.Children[i], "ClashResult")).ToList(); if (s.Dry) sum.Add(null); var name = new Dictionary<int, string>();
                if (by == "near") { var pts = loose.Select(i => P((Point3D)((dynamic)t.Children[i]).Center, mm)).ToList(); var g = Near(pts, a.Num("near_mm", 1000)); for (int i = 0; i < loose.Count; i++) name[loose[i]] = "Area " + (g[i] + 1).ToString("D3"); }
                else foreach (var i in loose) { var side = Side(t.Children[i], by == "item_a" || by == "property" && a.Str("side", "a") == "a"); name[i] = by == "property" ? Text(ValUp(side, cat, prop)) ?? "(no value)" : side == null ? "(no item)" : Element(side); }
                var counts = name.Values.GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count()); foreach (var i in name.Keys.ToList()) if (counts[name[i]] < least) name.Remove(i); var names = name.Values.Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(); if (s.Dry) sum.RemoveAt(sum.Count - 1);
                sum.Add(D("test", t.DisplayName, "groups", (long)names.Count, "results", (long)name.Count, "left_alone", (long)(loose.Count - name.Count), "largest", names.OrderByDescending(x => counts[x]).Take(10).Select(x => (object)D("group", prefix + x, "results", (long)counts[x])).ToList())); moved += name.Count; if (s.Dry || names.Count == 0) continue;
                // The new groups go behind the results, so a result keeps its place until it is moved itself; moving from the last to the first.
                foreach (var n in names) { dynamic g = New(C + "ClashResultGroup"); g.DisplayName = prefix + n; data.TestsAddCopy((dynamic)Test(d, id), g); }
                int count = 0; foreach (var i in name.Keys.OrderByDescending(x => x)) { t = Test(d, id); var at = t.Children.Count - names.Count + names.IndexOf(name[i]); if (!Is(t.Children[at], "ClashResultGroup") || t.Children[at].DisplayName != prefix + name[i]) throw new AgentException("Navisworks ordered the new groups differently than expected. Press Undo in Navisworks to take the change back."); data.TestsMove((dynamic)t, i, (dynamic)t.Children[at], 0); if ((++count & 63) == 0 && s.Cancelled()) throw new AgentException("Stopped while grouping. Run it again to finish: it starts from the beginning."); }
            }
            return D("results", moved, "tests", sum);
        }
        /// <summary>The element a clash is about, by a name that also tells two of the same type apart.</summary>
        static string Element(ModelItem i) { var id = Text(ValUp(i, "Element ID", "Value")) ?? Text(ValUp(i, "Element", "Id")) ?? Text(ValUp(i, "Item", "GUID")) ?? (i.InstanceGuid == Guid.Empty ? null : i.InstanceGuid.ToString("D").Substring(0, 8)); var n = Label(i); return id == null || n.Contains(id) ? n : $"{n} [{id}]"; }
        /// <summary>Which points belong together: every point within this distance of another one of the same group (through a grid, so that thousands are quick).</summary>
        internal static int[] Near(List<double[]> p, double dist)
        {
            if (!(dist > 0)) throw new AgentException("\"near_mm\" should be more than 0."); var up = Enumerable.Range(0, p.Count).ToArray(); int Top(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; } var cells = new Dictionary<(long, long, long), List<int>>();
            for (int i = 0; i < p.Count; i++) { long x = (long)Math.Floor(p[i][0] / dist), y = (long)Math.Floor(p[i][1] / dist), z = (long)Math.Floor(p[i][2] / dist); for (long u = x - 1; u <= x + 1; u++) for (long v = y - 1; v <= y + 1; v++) for (long w = z - 1; w <= z + 1; w++) if (cells.TryGetValue((u, v, w), out var l)) foreach (var j in l) { double a = p[i][0] - p[j][0], b = p[i][1] - p[j][1], c = p[i][2] - p[j][2]; if (a * a + b * b + c * c <= dist * dist) up[Top(i)] = Top(j); } if (!cells.TryGetValue((x, y, z), out var own)) cells[(x, y, z)] = own = new List<int>(); own.Add(i); }
            var no = new Dictionary<int, int>(); return Enumerable.Range(0, p.Count).Select(i => { var t = Top(i); if (!no.TryGetValue(t, out var k)) no[t] = k = no.Count; return k; }).ToArray();
        }

        // ------------------------------------------------------------------ report
        object Report(Document d, Args a, RunState s, double mm)
        {
            var want = new HashSet<string>(a.Has("status") ? a.Strings("status") : Open.ToList(), StringComparer.OrdinalIgnoreCase); var pics = Math.Max(0, Math.Min(500, a.Int("pictures", 0))); var name = Folders.SafeName(a.Str("name"), "Clash report " + Name(d)); var html = Folders.Free(Folders.Results, name, ".html"); var csv = Path.ChangeExtension(html, ".csv"); if (File.Exists(csv)) csv = Folders.Free(Folders.Results, Path.GetFileNameWithoutExtension(html), ".csv"); var dir = Path.Combine(Folders.Results, Path.GetFileNameWithoutExtension(html) + " pictures"); int n = 0, took = 0; string H(object x) => WebUtility.HtmlEncode(Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture));
            var b = new StringBuilder($"<!doctype html><meta charset=utf-8><title>{H(name)}</title><style>body{{font:14px/1.5 Segoe UI,Arial,sans-serif;margin:32px;color:#1c2430}}h1{{font-size:22px}}h2{{font-size:17px;margin-top:32px}}table{{border-collapse:collapse;width:100%}}td,th{{border-bottom:1px solid #d8dde4;padding:6px 8px;text-align:left;vertical-align:top}}th{{background:#f3f5f8}}img{{width:240px}}small{{color:#5b6675}}</style><h1>{H(name)}</h1><p><small>{H(Name(d))}, {DateTime.Now:yyyy-MM-dd HH:mm}. Statuses: {H(string.Join(", ", want))}. Made by BIMja.</small></p>");
            var view = pics > 0 ? d.CurrentViewpoint.CreateCopy() : null;
            try
            {
                using (var w = new StreamWriter(csv, false, new UTF8Encoding(true)))
                {
                    w.WriteLine("Test,Group,Clash,Status,Distance mm,X mm,Y mm,Z mm,Item A,File A,Item B,File B,Assigned to,Comments");
                    foreach (var t in TestsNamed(d, a))
                    {
                        var rows = t.Children.Cast<SavedItem>().SelectMany(x => Is(x, "ClashResult") ? new[] { (g: "", r: x) } : x is GroupItem k ? Results(k).Select(r => (g: k.DisplayName, r)) : new (string g, SavedItem r)[0]).Where(x => want.Contains(StatusOf(x.r))).ToList(); b.Append($"<h2>{H(t.DisplayName)}: {rows.Count}</h2>"); if (rows.Count == 0) continue; b.Append("<table><tr><th>Clash<th>Status<th>Distance<th>Place, mm<th>Item A<th>Item B" + (pics > 0 ? "<th>Picture" : ""));
                        foreach (var (g, r) in rows)
                        {
                            if ((++n & 63) == 0 && s.Cancelled()) throw new AgentException("Stopped."); var h = HitOf(r, t, mm); var dist = Math.Round((double)((dynamic)r).Distance * mm, 1); Dictionary<string, object> x = h.A == null ? D() : Short(h.A), y = h.B == null ? D() : Short(h.B); object V(Dictionary<string, object> q, string k) => q.TryGetValue(k, out var v) ? v : null; string file(Dictionary<string, object> q) => (V(q, "file") ?? V(q, "in")) as string; var notes = string.Join(" | ", r.Comments.Cast<Comment>().Select(c => c.Body));
                            w.WriteLine(string.Join(",", new[] { t.DisplayName, g, h.Name, StatusOf(r), Text(dist), Text(h.At[0]), Text(h.At[1]), Text(h.At[2]), V(x, "name") as string, file(x), V(y, "name") as string, file(y), AssignedTo(r), notes }.Select(Csv)));
                            b.Append($"<tr><td>{H(h.Name)}<br><small>{H(g)}</small><td>{H(StatusOf(r))}<td>{H(dist)} mm<td>{H(string.Join(", ", h.At.Select(v => Math.Round(v))))}<td>{H(V(x, "name"))}<br><small>{H(file(x))}</small><td>{H(V(y, "name"))}<br><small>{H(file(y))}</small>"); if (pics == 0) continue; b.Append("<td>"); if (took >= pics) continue;
                            try { Directory.CreateDirectory(dir); LookAt(d, h, mm); var f = Path.Combine(dir, $"{took + 1:D4}.png"); Picture(d, f, 960, 640); took++; b.Append($"<img src=\"{Uri.EscapeDataString(Path.GetFileName(dir))}/{Path.GetFileName(f)}\" alt=\"\">"); } catch (Exception e) when (!(e is OutOfMemoryException)) { s.Warn("Pictures could not be made: " + Runner.Plain(e)); took = pics; }
                        }
                        b.Append("</table>");
                    }
                }
            }
            finally { if (view != null) d.CurrentViewpoint.CopyFrom(view); }
            File.WriteAllText(html, b.ToString(), new UTF8Encoding(false)); return D("file", html, "table", csv, "results", (long)n);
        }
        /// <summary>The camera on a clash: the size of the clash with room around it.</summary>
        static void LookAt(Document d, Hit h, double mm) { double r = 1500; var v = d.CurrentViewpoint.CreateCopy(); ((dynamic)v).ZoomBox(new BoundingBox3D(Pt(new[] { h.At[0] - r, h.At[1] - r, h.At[2] - r }, mm), Pt(new[] { h.At[0] + r, h.At[1] + r, h.At[2] + r }, mm))); d.CurrentViewpoint.CopyFrom(v); }
        static void Picture(Document d, string file, int w, int h) { var view = (object)((dynamic)d).ActiveView; var style = T("Autodesk.Navisworks.Api.ImageGenerationStyle"); using (var i = (System.Drawing.Image)ByName(view, "GenerateImage", EnumOf(style, Enum.GetNames(style).Contains("ScenePlusOverlay") ? "ScenePlusOverlay" : "Scene"), w, h)) i.Save(file, ImageFormat.Png); }
    }
}
