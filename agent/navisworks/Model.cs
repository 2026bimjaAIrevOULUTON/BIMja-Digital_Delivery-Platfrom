// Navisworks: looking at the model, selecting, saved sets and tables.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Navisworks.Api;

namespace BIMja.Agent.Navisworks
{
    internal sealed partial class Host
    {
        object InModel(string action, Args a, RunState s)
        {
            var d = Doc; var mm = Mm(d);
            switch (action)
            {
                case "model.files":
                    {
                        var all = Files(d).Take(500).Select(f => { var b = Box(new[] { f }, mm); var kids = Files(d).Contains(f); return (object)D("file", f.DisplayName, "type", f.ClassDisplayName, "from_mm", b?.Take(3).Select(v => Math.Round(v)).ToArray(), "to_mm", b?.Skip(3).Select(v => Math.Round(v)).ToArray()); }).ToList(); List<object> loaded = null;
                        try { loaded = ((System.Collections.IEnumerable)d.Models).Cast<object>().Select(m => { dynamic x = m; return (object)D("file", Path.GetFileName((string)x.FileName), "made_from", Path.GetFileName((string)x.SourceFileName), "units", ((object)x.Units).ToString()); }).ToList(); } catch (Exception) { }
                        return D("units", d.Units.ToString(), "count", (long)all.Count, "items", all, "loaded", loaded);
                    }
                case "model.tree":
                    {
                        var lines = new List<string>(); int depth = Math.Max(1, a.Int("depth", 3)), most = Math.Max(1, a.Int("limit", 300)); void Go(ModelItem i, int at) { if (lines.Count >= most) return; var n = i.Children.Count(); lines.Add(new string(' ', at * 2) + Label(i) + (at + 1 >= depth && n > 0 ? $"  ({n} inside)" : "")); if (at + 1 < depth) foreach (ModelItem c in i.Children) Go(c, at + 1); }
                        foreach (var r in Roots(d)) Go(r, 0); return D("tree", string.Join("\n", lines), "note", lines.Count >= most ? $"Only the first {most} lines." : null);
                    }
                case "model.find": { var l = Items(d, a.Obj("items"), s, false); var list = l.ToList(); s.Keep(list); var most = Math.Max(0, a.Int("limit", 50)); var props = a.Has("properties") ? a.Strings("properties") : null; return D("count", (long)list.Count, "items", list.Take(most).Select(i => (object)Short(i, props)).ToList(), "note", list.Count > most ? $"Only the first {most} are listed; later steps use all {list.Count}." : null); }
                case "model.properties":
                    {
                        var l = Items(d, a.Obj("items"), s).ToList(); s.Keep(l); return D("count", (long)l.Count, "items", l.Take(Math.Max(1, a.Int("limit", 3))).Select(i => { var x = Short(i); var tabs = new Dictionary<string, object>(); foreach (PropertyCategory c in i.PropertyCategories) { var t = new Dictionary<string, object>(); foreach (DataProperty p in c.Properties) if (!string.IsNullOrEmpty(p.DisplayName)) try { t[p.DisplayName] = Val(p.Value); } catch (Exception) { } if (t.Count > 0) tabs[string.IsNullOrEmpty(c.DisplayName) ? "(no name)" : c.DisplayName] = t; } x["properties"] = tabs; return (object)x; }).ToList());
                    }
                case "model.count_by": return CountBy(a.Need("property"), a, s);
                case "model.box": { var l = Items(d, a.Obj("items"), s); var b = Box(l, mm) ?? throw new AgentException("These items have no geometry."); return D("count", (long)l.Count, "from", b.Take(3).Select(v => Math.Round(v, 1)).ToArray(), "to", b.Skip(3).Select(v => Math.Round(v, 1)).ToArray(), "size", Enumerable.Range(0, 3).Select(i => Math.Round(b[i + 3] - b[i], 1)).ToArray(), "centre", Enumerable.Range(0, 3).Select(i => Math.Round((b[i + 3] + b[i]) / 2, 1)).ToArray()); }
                case "selection.get": { var l = d.CurrentSelection.SelectedItems.ToList(); s.Keep(l); return D("count", (long)l.Count, "items", l.Take(Math.Max(0, a.Int("limit", 50))).Select(i => (object)Short(i)).ToList()); }
                case "selection.set": { if (a.Obj("items").Bool("none")) { d.CurrentSelection.Clear(); return Count(0, "items selected"); } var l = Items(d, a.Obj("items"), s); d.CurrentSelection.CopyFrom(l); s.Keep(l.ToList()); return Count(l.Count, "items selected"); }

                case "sets.list":
                    {
                        var count = a.Bool("count", true); var l = Walk(d.SelectionSets.RootItem).Where(x => x.item is SelectionSet).Select(x => { var set = (SelectionSet)x.item; long? n = null; if (count) { if (s.Cancelled()) throw new AgentException("Stopped."); try { n = set.GetSelectedItems(d).Count; } catch (Exception) { } } return (object)D("set", x.path, "kind", set.HasSearch ? "search" : "selection", "items", n); }).ToList(); return D("count", (long)l.Count, "items", l);
                    }
                case "sets.create_search":
                    {
                        if (!a.Has("where") && !a.Has("any")) throw new AgentException("\"where\" or \"any\" is needed."); var groups = a.Has("any") ? a.List("any").Select(Conds).ToList() : new List<List<Cond>> { Conds(a["where"]) }; if (a.Has("any") && a.Has("where")) { var both = Conds(a["where"]); groups = groups.Select(g => both.Concat(g).ToList()).ToList(); }
                        if (groups.SelectMany(g => g).Any(c => c.Test == "greater" || c.Test == "less")) throw new AgentException("Navisworks' API saves no greater or less in a search set. Use sets.create_selection with the same conditions: it saves the items as they are now.");
                        var q = NewSearch(null); try { ((dynamic)q).PruneBelowMatch = true; } catch (Exception) { } foreach (var c in groups[0].SelectMany(c => Natives(d, c, s))) q.SearchConditions.Add(c); if (groups.Count > 1) Or(q, groups.Skip(1).Select(g => g.SelectMany(c => Natives(d, c, s)).ToList()));
                        var n = q.FindAll(d, false).Count; if (n == 0) s.Warn("This search finds nothing now."); return Keep(d, new SelectionSet(q), a, s, n, true);
                    }
                case "sets.create_selection": { var l = Items(d, a.Obj("items"), s); return Keep(d, new SelectionSet(l), a, s, l.Count, false); }
                case "sets.create_by":
                    {
                        var (cat, prop) = Prop(a.Need("property")); var by = Values(d, cat, prop, a, s); int most = Math.Max(1, a.Int("limit", 60)), made = 0; var names = new List<object>(); if (by.Count == 0) throw new AgentException($"Nothing here has the property {cat}/{prop}."); if (by.Count > most) s.Warn($"{by.Count} different values; only the {most} with the most items get a set.");
                        foreach (var v in by.OrderByDescending(x => x.Value.Value).Take(most)) { var q = NewSearch(null); try { ((dynamic)q).PruneBelowMatch = true; } catch (Exception) { } q.SearchConditions.Add(SearchCondition.HasPropertyByDisplayName(cat, prop).EqualValue(v.Value.Key)); var x = new Args(D("name", a.Str("prefix", "") + (v.Key.Length == 0 ? "(empty)" : v.Key).Replace('/', '-'), "folder", a.Str("folder"), "replace", a.Bool("replace"))); Keep(d, new SelectionSet(q), x, s, v.Value.Value, true); names.Add(D("set", x.Str("name"), "items", v.Value.Value)); made++; }
                        return D("count", (long)made, "folder", a.Str("folder"), "items", names);
                    }
                case "sets.delete": { var h = Saved(d.SelectionSets.RootItem, a.Need("set"), x => true, "set or folder"); if (!s.Dry) d.SelectionSets.Remove(h.parent, h.item); return D(s.Dry ? "would_delete" : "deleted", h.path); }
                case "export.table":
                    {
                        var props = a.Strings("properties"); var parts = props.Select(Prop).ToList(); var l = Items(d, a.Obj("items"), s); var most = Math.Max(1, a.Int("limit", 50000)); var f = Folders.Free(Folders.Results, Folders.SafeName(a.Str("name"), "table"), ".csv"); long n = 0;
                        using (var w = new StreamWriter(f, false, new UTF8Encoding(true))) { w.WriteLine(string.Join(",", new[] { "Name", "Type" }.Concat(props).Select(Csv))); foreach (ModelItem i in l) { if (n >= most) { s.Warn($"Only the first {most} of {l.Count} rows."); break; } if ((++n & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped."); w.WriteLine(string.Join(",", new[] { Label(i), i.ClassDisplayName }.Concat(parts.Select(p => Text(ValUp(i, p.cat, p.prop)))).Select(Csv))); } } return D("file", f, "rows", n);
                    }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        /// <summary>A cell for Excel. A text that starts like a formula gets a ' in front, so that a name in a model never runs as one.</summary>
        internal static string Csv(string v) { v = v ?? ""; if (v.Length > 0 && "=+-@\t\r".IndexOf(v[0]) >= 0 && !double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)) v = "'" + v; return v.IndexOfAny(new[] { ',', '"', '\n', '\r', ';' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v; }

        static void Or(Search q, IEnumerable<List<SearchCondition>> more)
        {
            object all = q.SearchConditions; var add = all.GetType().GetMethods().FirstOrDefault(m => m.Name == "AddGroup" && m.GetParameters().Length == 1) ?? throw new AgentException("This Navisworks cannot save \"any\" in one search set. Make one set for each group.");
            foreach (var g in more) { var t = add.GetParameters()[0].ParameterType; add.Invoke(all, new object[] { t.IsArray ? (object)g.ToArray() : g }); }
        }
        object Keep(Document d, SelectionSet set, Args a, RunState s, long n, bool search)
        {
            var name = a.Need("name").Trim(); set.DisplayName = name; var root = d.SelectionSets.RootItem; var at = FolderIfThere(root, a.Str("folder")); var old = at?.Children.Cast<SavedItem>().Select((c, i) => (c, i)).FirstOrDefault(x => x.c is SelectionSet && x.c.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? default; if (old.c != null && !a.Bool("replace")) throw new AgentException($"There is a set \"{name}\" there already. Say \"replace\": true, or give another name.");
            var path = string.IsNullOrEmpty(a.Str("folder")) ? name : a.Str("folder").Trim('/') + "/" + name; if (s.Dry) return D("set", path, "items", n, "replaces", old.c != null ? (object)true : null);
            at = Folder(root, a.Str("folder"), d.SelectionSets.AddCopy); if (old.c != null) d.SelectionSets.ReplaceWithCopy(at, old.i, set); else d.SelectionSets.AddCopy(at, set); return D("set", path, "items", n, "kind", search ? "search" : "selection");
        }

        /// <summary>Each value of a property with one stored value for it and how many items have it.</summary>
        static Dictionary<string, KeyValuePair<VariantData, long>> Values(Document d, string cat, string prop, Args a, RunState s)
        {
            var q = NewSearch(a.Has("items") ? Items(d, a.Obj("items"), s) : null); q.SearchConditions.Add(SearchCondition.HasPropertyByDisplayName(cat, prop)); var by = new Dictionary<string, KeyValuePair<VariantData, long>>(StringComparer.Ordinal); int n = 0;
            foreach (ModelItem i in q.FindAll(d, false)) { if ((++n & 1023) == 0 && s.Cancelled()) throw new AgentException("Stopped."); var raw = Raw(i, cat, prop); var t = Text(Val(raw)); if (t == null) continue; by[t] = by.TryGetValue(t, out var had) ? new KeyValuePair<VariantData, long>(had.Key, had.Value + 1) : new KeyValuePair<VariantData, long>(raw, 1); } return by;
        }
        static readonly string[] Kinds = { "Element/Category", "Item/Type", "Item/Layer" };
        object CountBy(string property, Args a, RunState s)
        {
            var d = Doc; Dictionary<string, KeyValuePair<VariantData, long>> by = null; foreach (var p in property != null ? new[] { property } : Kinds) { var (c, q) = Prop(p); by = Values(d, c, q, a, s); property = p; if (by.Count > 0) break; }
            var most = Math.Max(1, a.Int("limit", 100)); return D("property", property, "different", (long)by.Count, "total", by.Values.Sum(x => x.Value), "items", by.OrderByDescending(x => x.Value.Value).Take(most).Select(x => (object)D("value", x.Key, "count", x.Value.Value)).ToList(), "note", by.Count == 0 ? "No item has this property. The names are as the Properties window shows them." : by.Count > most ? $"Only the {most} most used values." : null);
        }
        /// <summary>The property names in this model with an example, from items spread over the whole model: what a chat needs to write searches.</summary>
        static object PropertyNames(RunState s)
        {
            var d = Doc; var seen = new SortedDictionary<string, SortedDictionary<string, object>>(StringComparer.OrdinalIgnoreCase); int n = 0;
            foreach (var f in Files(d).ToList()) { int had = 0; foreach (ModelItem i in f.DescendantsAndSelf) { if (++had > 1500 || ++n > 30000) break; if ((n & 255) == 0 && s.Cancelled()) throw new AgentException("Stopped."); foreach (PropertyCategory c in i.PropertyCategories) { if (string.IsNullOrEmpty(c.DisplayName)) continue; if (!seen.TryGetValue(c.DisplayName, out var t)) { if (seen.Count >= 60) continue; seen[c.DisplayName] = t = new SortedDictionary<string, object>(StringComparer.OrdinalIgnoreCase); } if (t.Count >= 60) continue; foreach (DataProperty p in c.Properties) if (!string.IsNullOrEmpty(p.DisplayName) && !t.ContainsKey(p.DisplayName) && t.Count < 60) { object v = null; try { v = Val(p.Value); } catch (Exception) { } if (v is string x && x.Length > 60) v = x.Substring(0, 60) + "..."; if (v != null) t[p.DisplayName] = v; } } } }
            return D("read_as", "Tab in the Properties window, then its properties with one example each", "looked_at", (long)n, "tabs", seen.ToDictionary(x => x.Key, x => (object)x.Value.ToDictionary(y => y.Key, y => y.Value)));
        }
    }
}
