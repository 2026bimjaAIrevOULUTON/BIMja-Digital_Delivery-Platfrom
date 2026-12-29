// Navisworks: colours, visibility, viewpoints, TimeLiner, own properties, files, commands and the open API.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Navisworks.Api;

namespace BIMja.Agent.Navisworks
{
    internal sealed partial class Host
    {
        static Color Hex(string s) { if (s == null || !System.Text.RegularExpressions.Regex.IsMatch(s, "^#?[0-9A-Fa-f]{6}$")) throw new AgentException($"\"{s}\" is not a colour: use #RRGGBB."); s = s.TrimStart('#'); double B(int i) => Convert.ToInt32(s.Substring(i, 2), 16) / 255.0; return new Color(B(0), B(2), B(4)); }
        /// <summary>Colours that are easy to tell apart, also for many values: around the colour circle by the golden angle.</summary>
        internal static string Shade(int i) { double h = i * 137.508 % 360 / 60, v = i % 3 == 0 ? 0.85 : i % 3 == 1 ? 0.65 : 0.95, c = v * (i % 2 == 0 ? 0.75 : 0.55), x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c; var (r, g, b) = h < 1 ? (c, x, 0d) : h < 2 ? (x, c, 0d) : h < 3 ? (0d, c, x) : h < 4 ? (0d, x, c) : h < 5 ? (x, 0d, c) : (c, 0d, x); int N(double q) => (int)Math.Round((q + m) * 255); return $"#{N(r):X2}{N(g):X2}{N(b):X2}"; }

        object Working(string action, Args a, RunState s)
        {
            if (action == "file.append" && NwApp0() is Document empty && !Roots(empty).Any()) return Append(empty, a); var d = Doc; var mm = Mm(d); dynamic models = d.Models; dynamic doc = d;
            switch (action)
            {
                case "appearance.colour":
                    {
                        if (!a.Has("colour") && !a.Has("transparency")) throw new AgentException("\"colour\" or \"transparency\" is needed."); var c = a.Has("colour") ? Hex(a.Str("colour")) : null; var t = a.Num("transparency", 0); if (t < 0 || t > 1) throw new AgentException("\"transparency\" is 0 to 1."); var l = Items(d, a.Obj("items"), s); if (s.Dry) return Count(l.Count, "items to colour"); if (c != null) d.Models.OverridePermanentColor(l, c); if (a.Has("transparency")) d.Models.OverridePermanentTransparency(l, t); s.Keep(l.ToList()); return Count(l.Count, "items coloured");
                    }
                case "appearance.colour_by":
                    {
                        var (cat, prop) = Prop(a.Need("property")); var q = NewSearch(a.Has("items") ? Items(d, a.Obj("items"), s) : null); q.SearchConditions.Add(SearchCondition.HasPropertyByDisplayName(cat, prop)); var by = new Dictionary<string, ModelItemCollection>(); foreach (ModelItem i in q.FindAll(d, false)) { var v = Text(Val(Raw(i, cat, prop))); if (v == null) continue; if (!by.TryGetValue(v, out var l)) by[v] = l = new ModelItemCollection(); l.Add(i); }
                        if (by.Count == 0) throw new AgentException($"Nothing here has the property {cat}/{prop}."); var most = Math.Max(1, a.Int("limit", 24)); if (by.Count > most) s.Warn($"{by.Count} different values; only the {most} with the most items are coloured."); int k = 0; var key = new List<object>(); foreach (var x in by.OrderByDescending(x => x.Value.Count).Take(most)) { var h = Shade(k++); if (!s.Dry) d.Models.OverridePermanentColor(x.Value, Hex(h)); key.Add(D("value", x.Key, "colour", h, "items", (long)x.Value.Count)); } return D("property", cat + "/" + prop, "colours", key);
                    }
                case "appearance.reset": if (a.Has("items")) { var l = Items(d, a.Obj("items"), s); d.Models.ResetPermanentMaterials(l); return Count(l.Count, "items back to their own colours"); } d.Models.ResetAllPermanentMaterials(); return D("in_words", "Everything is back to its own colours.");
                case "visibility.hide": { var l = Items(d, a.Obj("items"), s); if (!s.Dry) models.SetHidden(l, true); return Count(l.Count, "items " + (s.Dry ? "to hide" : "hidden")); }
                case "visibility.isolate":
                    {
                        var l = Items(d, a.Obj("items"), s); if (s.Dry) return Count(l.Count, "items to keep in view"); var keep = new HashSet<ModelItem>(l); var up = new HashSet<ModelItem>(); foreach (ModelItem i in l) foreach (ModelItem x in i.Ancestors) up.Add(x); var off = new ModelItemCollection(); void Look(IEnumerable<ModelItem> all) { foreach (var i in all) if (keep.Contains(i)) continue; else if (up.Contains(i)) Look(i.Children); else off.Add(i); } Look(Roots(d)); models.ResetAllHidden(); if (off.Count > 0) models.SetHidden(off, true); return Count(l.Count, "items in view, everything else is hidden");
                    }
                case "visibility.show_all": models.ResetAllHidden(); return D("in_words", "Everything shows again.");

                case "view.list": { var l = Walk(d.SavedViewpoints.RootItem).Where(x => !(x.item is FolderItem)).Select(x => (object)D("viewpoint", x.path, "kind", x.item is SavedViewpointAnimation ? "animation" : null, "comments", x.item.Comments.Count > 0 ? (object)(long)x.item.Comments.Count : null)).ToList(); return D("count", (long)l.Count, "items", l); }
                case "view.go":
                    {
                        if (a.Has("viewpoint")) { var v = Saved(d.SavedViewpoints.RootItem, a.Str("viewpoint"), x => x is SavedViewpoint, "viewpoint"); d.SavedViewpoints.CurrentSavedViewpoint = v.item; return D("viewpoint", v.path); }
                        var c = d.CurrentViewpoint.CreateCopy(); if (a.Has("items")) { var b = Box(Items(d, a.Obj("items"), s), 1) ?? throw new AgentException("These items have no geometry."); ((dynamic)c).ZoomBox(new BoundingBox3D(new Point3D(b[0], b[1], b[2]), new Point3D(b[3], b[4], b[5]))); }
                        else if (a.Has("from_point")) { if (!a.Has("to_point")) throw new AgentException("\"to_point\" is needed with \"from_point\"."); c.Position = Pt(a.Point("from_point"), mm); ((dynamic)c).PointAt(Pt(a.Point("to_point"), mm)); try { dynamic up = New("Autodesk.Navisworks.Api.Vector3D", 0.0, 0.0, 1.0); ((dynamic)c).AlignUp(up); } catch (Exception) { } }
                        else throw new AgentException("Say where: \"viewpoint\", \"items\", or \"from_point\" and \"to_point\"."); d.CurrentViewpoint.CopyFrom(c); return D("in_words", "The view has moved.");
                    }
                case "view.save": return SaveView(d, a.Need("name"), a.Str("folder"), a.Bool("replace"));
                case "view.save_each":
                    {
                        var l = s.From(a.Str("from")).OfType<Hit>().ToList(); if (l.Count == 0) throw new AgentException($"The step \"{a.Str("from")}\" has no clash results."); var most = Math.Max(1, a.Int("limit", 50)); var was = d.CurrentViewpoint.CreateCopy(); int n = 0; try { foreach (var h in l.Take(most)) { if (s.Cancelled()) throw new AgentException("Stopped."); LookAt(d, h, mm); SaveView(d, (h.Test + " " + h.Name).Replace('/', '-'), a.Str("folder", "BIMja clashes"), true); n++; } } finally { d.CurrentViewpoint.CopyFrom(was); } if (l.Count > most) s.Warn($"{l.Count} results; only the first {most} got a viewpoint."); return Count(n, "viewpoints saved");
                    }
                case "view.section_box":
                    {
                        dynamic view = doc.ActiveView; if (a.Bool("off")) { view.SetClippingPlanes("{\"Type\":\"ClipPlaneSet\",\"Version\":1,\"Planes\":[],\"Linked\":false,\"Enabled\":false}"); return D("in_words", "Sectioning is off."); }
                        double[] b; if (a.Has("items")) { b = Box(Items(d, a.Obj("items"), s), 1) ?? throw new AgentException("These items have no geometry."); var m = a.Num("margin_mm", 500) / mm; for (int i = 0; i < 3; i++) { b[i] -= m; b[i + 3] += m; } } else if (a.Has("min") && a.Has("max")) b = a.Point("min").Concat(a.Point("max")).Select(v => v / mm).ToArray(); else throw new AgentException("Say where: \"items\", \"min\" and \"max\", or \"off\": true."); if (Enumerable.Range(0, 3).Any(i => b[i] >= b[i + 3])) throw new AgentException("\"min\" should be lower than \"max\" in each direction.");
                        view.SetClippingPlanes(Json.Write(D("Type", "ClipPlaneSet", "Version", 1L, "OrientedBox", D("Type", "OrientedBox3D", "Version", 1L, "Box", new List<object> { b.Take(3).ToArray(), b.Skip(3).ToArray() }, "Rotation", new[] { 0.0, 0.0, 0.0 }), "Enabled", true))); return D("in_words", "The view is cut to a box.", "from", b.Take(3).Select(v => Math.Round(v * mm)).ToArray(), "to", b.Skip(3).Select(v => Math.Round(v * mm)).ToArray());
                    }
                case "view.image": { int w = a.Int("width", 1920), h = a.Int("height", 1080); if (w < 16 || h < 16 || w > 8192 || h > 8192) throw new AgentException("A picture is 16 to 8192 pixels each way."); var f = Folders.Free(Folders.Results, Folders.SafeName(a.Str("name"), "view"), ".png"); Picture(d, f, w, h); return D("file", f); }
                case "view.delete": { var v = Saved(d.SavedViewpoints.RootItem, a.Need("viewpoint"), x => true, "viewpoint or folder"); d.SavedViewpoints.Remove(v.parent, v.item); return D("deleted", v.path); }

                case "timeliner.list":
                    {
                        var all = Tasks(TimeLiner(d)).ToList(); var most = Math.Max(1, a.Int("limit", 200)); string Day(object v) => (v as DateTime?)?.ToString("yyyy-MM-dd"); return D("count", (long)all.Count, "items", all.Take(most).Select(x => { dynamic t = x.item; return (object)D("task", x.path, "start", Day((object)t.PlannedStartDate), "end", Day((object)t.PlannedEndDate), "actual_start", Day((object)t.ActualStartDate), "actual_end", Day((object)t.ActualEndDate), "type", (string)t.SimulationTaskTypeName); }).ToList(), "note", all.Count > most ? $"Only the first {most}." : null);
                    }
                case "timeliner.add": return AddTasks(d, a, s);
                case "timeliner.delete":
                    {
                        dynamic tl = TimeLiner(d); if (!a.Bool("all") && !a.Has("names")) throw new AgentException("\"names\" or \"all\": true is needed."); var names = a.Has("names") ? new HashSet<string>(a.Strings("names"), StringComparer.OrdinalIgnoreCase) : null; int n = 0; if (names != null) foreach (var twice in ((IEnumerable<(string path, SavedItem item, GroupItem parent, int index)>)Tasks(tl)).Where(x => names.Contains(x.item.DisplayName) && !names.Contains(x.path)).GroupBy(x => x.item.DisplayName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) throw new AgentException($"{twice.Count()} TimeLiner tasks are called \"{twice.Key}\". Give their paths: {string.Join(", ", twice.Take(10).Select(x => x.path))}."); bool again = true; while (again) { again = false; foreach (var x in ((IEnumerable<(string path, SavedItem item, GroupItem parent, int index)>)Tasks(tl)).Reverse().ToList()) if (names == null || names.Contains(x.item.DisplayName) || names.Contains(x.path)) { tl.TaskRemoveAt((dynamic)x.parent, x.index); n++; again = true; break; } } if (n == 0) throw new AgentException("No TimeLiner task has this name."); return Count(n, "TimeLiner tasks deleted");
                    }

                case "properties.set":
                    {
                        var l = Items(d, a.Obj("items"), s).ToList(); var most = Math.Max(1, a.Int("limit", 5000)); if (l.Count > most) throw new AgentException($"That is {l.Count} items, more than the limit of {most}. Narrow it, or raise \"limit\"."); var v = a.Obj("values").D; if (v.Count == 0) throw new AgentException("\"values\" is empty."); if (s.Dry) return Count(l.Count, "items to write on");
#if BIMJA_COM
                        int n = 0; foreach (var i in l) { if ((++n & 63) == 0 && s.Cancelled()) throw new AgentException($"Stopped after {n} items."); Own.Set(i, a.Need("tab"), v); } s.Keep(l); s.Warn("Undo in Navisworks may not take own properties back; writing the tab again replaces them."); return Count(l.Count, "items written on");
#else
                        throw new AgentException("This add-in was installed without the part that writes properties, because it did not compile on this Navisworks.");
#endif
                    }

                case "file.append": return Append(d, a);
                case "file.refresh": doc.UpdateFiles(); return D("in_words", "The source files were read again.");
                case "file.save":
                    {
                        var p = a.Str("path"); if (p == null) { p = d.FileName; if (string.IsNullOrEmpty(p) || !Path.IsPathRooted(p)) throw new AgentException("This model has no file yet. Give \"path\"."); if (!new[] { ".nwf", ".nwd" }.Contains(Path.GetExtension(p).ToLowerInvariant())) throw new AgentException("The open file is not an NWF or NWD. Give \"path\"."); } else { if (!Path.IsPathRooted(p) || !new[] { ".nwf", ".nwd" }.Contains(Path.GetExtension(p).ToLowerInvariant())) throw new AgentException("\"path\" should be a full path ending in .nwf or .nwd."); if (File.Exists(p) && !p.Equals(d.FileName, StringComparison.OrdinalIgnoreCase)) throw new AgentException($"There is a file {p} already. Choose another name."); Directory.CreateDirectory(Path.GetDirectoryName(p)); } doc.SaveFile(p); return D("file", p);
                    }
                case "app.command":
                    {
                        var id = a.Need("id"); if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_]{3,120}$")) throw new AgentException("A command id has only letters, digits and _."); if (System.Text.RegularExpressions.Regex.IsMatch(id, "EXIT|QUIT|CLOSE|PLUGIN|SCRIPT|MACRO", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) throw new AgentException($"\"{id}\" is not available here."); var f = AppDomain.CurrentDomain.GetAssemblies().Select(x => x.GetType("Autodesk.Navisworks.Api.Interop.LcRmFrameworkInterface", false)).FirstOrDefault(x => x != null) ?? T("Autodesk.Navisworks.Api.Interop.LcRmFrameworkInterface", "navisworks.gui.roamer.dll");
                        var m = f.GetMethods().FirstOrDefault(x => x.Name == "ExecuteCommand" && x.GetParameters().Length == 2 && x.GetParameters()[1].ParameterType.IsEnum) ?? throw new AgentException("This Navisworks has no way to press a command by its id."); m.Invoke(null, new[] { id, EnumOf(m.GetParameters()[1].ParameterType, "eTOOLBAR") }); return D("in_words", "Navisworks was asked to press it. It does not say whether that worked: look at the app.");
                    }
                case "app.plugin":
                    {
                        var id = a.Need("id"); dynamic all = T("Autodesk.Navisworks.Api.Application").GetProperty("Plugins")?.GetValue(null, null) ?? throw new AgentException("This Navisworks lists no plug-ins."); object rec = all.FindPlugin(id); if (rec == null) throw new AgentException($"There is no plug-in \"{id}\". The id is its name and its developer's id with a dot between."); if (id.StartsWith("BIMjaAgent", StringComparison.OrdinalIgnoreCase)) throw new AgentException("BIMja's own agent buttons cannot be pressed from a task."); all.ExecuteAddInPlugin(id, a.Has("args") ? a.Strings("args").ToArray() : new string[0]); return D("in_words", $"{id} ran.");
                    }
                case "api.call": return Calls(d, mm, s).Run(a.List("steps"));
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        static Document NwApp0() => Autodesk.Navisworks.Api.Application.ActiveDocument;

        static object SaveView(Document d, string name, string folder, bool replace)
        {
            var root = d.SavedViewpoints.RootItem; var at = Folder(root, folder, d.SavedViewpoints.AddCopy); var old = at.Children.Cast<SavedItem>().Select((c, i) => (c, i)).FirstOrDefault(x => x.c is SavedViewpoint && x.c.DisplayName == name); if (old.c != null && !replace) throw new AgentException($"There is a viewpoint \"{name}\" there already. Say \"replace\": true, or give another name.");
            var v = new SavedViewpoint(d.CurrentViewpoint.CreateCopy()) { DisplayName = name }; if (old.c != null) d.SavedViewpoints.ReplaceWithCopy(at, old.i, v); else d.SavedViewpoints.AddCopy(at, v); return D("viewpoint", string.IsNullOrEmpty(folder) ? name : folder.Trim('/') + "/" + name);
        }
        static object Append(Document d, Args a)
        {
            var l = a.Strings("paths"); foreach (var p in l) { if (!Path.IsPathRooted(p)) throw new AgentException($"\"{p}\" should be a full path."); if (!File.Exists(p)) throw new AgentException($"There is no file {p}."); } foreach (var p in l) ((dynamic)d).AppendFile(p); return Count(l.Count, "files appended");
        }

        // ------------------------------------------------------------------ TimeLiner
        const string TL = "Autodesk.Navisworks.Api.Timeliner.";
        static object TimeLiner(Document d) { T(TL + "TimelinerTask", "Autodesk.Navisworks.Timeliner.dll", false); object t = null; try { t = ((dynamic)d).Timeliner; } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { } return t ?? throw new AgentException("TimeLiner is not there in this Navisworks."); }
        static IEnumerable<(string path, SavedItem item, GroupItem parent, int index)> Tasks(object tl) { var root = (GroupItem)((dynamic)tl).TasksRoot; IEnumerable<(string, SavedItem, GroupItem, int)> Go(GroupItem g, string at) { for (int i = 0; i < g.Children.Count; i++) { var c = g.Children[i]; yield return (at + c.DisplayName, c, g, i); if (c is GroupItem k) foreach (var x in Go(k, at + c.DisplayName + "/")) yield return x; } } return Go(root, ""); }
        object AddTasks(Document d, Args a, RunState s)
        {
            dynamic tl = TimeLiner(d); var l = a.List("tasks"); var out1 = new List<object>(); if (l.Count > 5000) throw new AgentException("At most 5,000 tasks at once."); var types = new List<string>(); try { foreach (object x in (IEnumerable)tl.SimulationTaskTypes) types.Add((string)((dynamic)x).DisplayName); } catch (Exception) { }
            DateTime? Day(Args x, string k) => !x.Has(k) ? (DateTime?)null : DateTime.TryParse(x.Str(k), CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v : throw new AgentException($"\"{x.Str(k)}\" is not a date like 2027-01-15.");
            foreach (var o in l)
            {
                if (s.Cancelled()) throw new AgentException("Stopped."); var x = Args.Of(o); var name = x.Need("name"); DateTime? from = Day(x, "start"), to = Day(x, "end"); if (from != null && to != null && to < from) throw new AgentException($"The task \"{name}\" ends before it starts."); var type = x.Str("type"); if (type != null && types.Count > 0) type = types.FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)) ?? throw new AgentException($"There is no task type \"{type}\". There is: {string.Join(", ", types)}.");
                var items = x.Has("items") ? Items(d, x.Obj("items"), s) : null; var same = Tasks((object)tl).Where(t => t.item.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList(); var old = same.FirstOrDefault(); if (same.Count > 1) throw new AgentException($"{same.Count} TimeLiner tasks are called \"{name}\", so it is not clear which one to replace."); if (old.item != null && !a.Bool("replace")) throw new AgentException($"There is a task \"{name}\" already. Say \"replace\": true, or give another name."); out1.Add(D("task", name, "items", items == null ? null : (object)(long)items.Count, "replaces", old.item != null ? (object)true : null)); if (s.Dry) continue;
                dynamic n = old.item != null ? ((dynamic)old.item).CreateCopy() : New(TL + "TimelinerTask"); /* a task that is there keeps its place, the tasks under it and everything not given */ n.DisplayName = name; if (from != null) n.PlannedStartDate = from.Value; if (to != null) n.PlannedEndDate = to.Value; if (type != null) n.SimulationTaskTypeName = type; if (x.Has("id")) n.SynchronizationId = x.Str("id"); if (items != null) Fill(d, (object)n.Selection, x.Obj("items"), s); if (old.item != null) tl.TaskReplaceWithCopy((dynamic)old.parent, old.index, n); else tl.TaskAddCopy(n);
            }
            return D("count", (long)out1.Count, "items", out1);
        }

        // ------------------------------------------------------------------ the rest of the API
        static ApiCalls Calls(Document d, double mm, RunState s)
        {
            var c = new ApiCalls { Assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(x => new[] { "Autodesk.Navisworks.Api", "Autodesk.Navisworks.Clash", "Autodesk.Navisworks.Timeliner" }.Contains(x.GetName().Name)).ToList(), Namespaces = { "Autodesk.Navisworks.Api", "Autodesk.Navisworks.Api.DocumentParts", "Autodesk.Navisworks.Api.Clash", "Autodesk.Navisworks.Api.Timeliner" }, BlockedTypes = { "Application", "ApplicationParts", "Automation", "NavisworksApplication", "DocumentDatabase", "NavisworksConnection", "NavisworksCommand", "Transaction" } };
            if (!c.Assemblies.Contains(typeof(Document).Assembly)) c.Assemblies.Add(typeof(Document).Assembly); c.Names["doc"] = d; c.Names["models"] = d.Models; c.Names["selection"] = d.CurrentSelection.SelectedItems;
            c.Special = (v, t) => t == typeof(Point3D) && v is List<object> ? Pt(Args.ToPoint(v, "A point"), mm) : t == typeof(Color) && v is string h ? Hex(h) : typeof(IEnumerable<ModelItem>).IsAssignableFrom(t) && v is Dictionary<string, object> q && !q.ContainsKey("new") && !q.ContainsKey("get") && !q.ContainsKey("list") ? (object)Items(d, new Args(q), s) : null;
            c.Show = v => v is Point3D p ? P(p, mm) : v is ModelItem i ? Short(i) : v is ModelItemCollection l ? D("items", (long)l.Count) : v is VariantData x ? Val(x) : v is SavedItem g ? D("name", g.DisplayName, "type", g.GetType().Name) : null; return c;
        }
    }
}
