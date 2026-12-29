// Revit: files, links, commands, selection and the rest of the API.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host
    {
        /// <summary>Without this, Revit waits without end while a colleague holds the central file.</summary>
        sealed class NoWait : ICentralLockedCallback { public bool ShouldWaitForLockAvailability() => false; }
        /// <summary>The Label tool, which a person has to finish: the name is checked here when the add-in is built.</summary>
        internal const string LabelTool = nameof(PostableCommand.Label);
        static string Dir(Args a) { var f = a.Str("folder", Folders.Results); if (!Path.IsPathRooted(f)) throw new AgentException("\"folder\" should be a full path."); Directory.CreateDirectory(f); return f; }
        static string FreeName(string dir, string name, string ext) => Path.GetFileNameWithoutExtension(Folders.Free(dir, Folders.SafeName(name), ext));
        static List<View> ToPrint(Args a, RunState s)
        {
            if (a.Has("views")) return a.Strings("views").Select(ViewNamed).ToList(); var all = All<ViewSheet>().Where(x => !x.IsPlaceholder && !x.IsTemplate).OrderBy(x => x.SheetNumber).ToList(); if (a.Has("sheets")) return a.Strings("sheets").Select(n => (View)Named(all, n, "sheet number", x => x.SheetNumber)).ToList(); return all.Count > 0 ? all.Cast<View>().ToList() : throw new AgentException("This project has no sheets. Give \"views\".");
        }
        static bool Exported(string dir, DateTime since, string ext, out List<string> files) { files = new DirectoryInfo(dir).GetFiles("*" + ext).Where(f => f.LastWriteTimeUtc >= since.AddSeconds(-2)).Select(f => f.FullName).OrderBy(x => x).ToList(); return files.Count > 0; }

        object Files(string action, Args a, RunState s)
        {
            var doc = Doc; var now = DateTime.UtcNow; object Out(string dir, string ext, bool ok) => Exported(dir, now, ext, out var l) && ok ? D("folder", dir, "count", (long)l.Count, "files", l.Take(200).ToList()) : throw new AgentException("Revit wrote no file. It gives no reason; try the same export by hand to see its message.");
            switch (action)
            {
                case "selection.set": { var l = a.Obj("items").D.Count == 0 ? new List<Element>() : Items(a.Obj("items"), s); UiDoc.Selection.SetElementIds(Ids(l)); if (l.Count > 0 && a.Bool("show", true)) { if (new FilteredElementCollector(doc, doc.ActiveView.Id).Any(e => UiDoc.Selection.GetElementIds().Contains(e.Id))) UiDoc.ShowElements(Ids(l)); else s.Warn("They are selected, but the open view does not show them. Open another view with view.open."); } /* Revit would ask to search closed views, and wait */ Keep(s, l); return Count(l.Count, "elements selected"); }
                case "export.pdf": { var dir = Dir(a); var l = ToPrint(a, s); var one = a.Bool("one_file", true); var o = new PDFExportOptions { Combine = one, StopOnError = false }; if (one) o.FileName = FreeName(dir, a.Str("name") ?? doc.Title, ".pdf"); return Out(dir, ".pdf", doc.Export(dir, Ids(l), o)); }
                case "export.dwg": { var dir = Dir(a); var l = ToPrint(a, s); var names = BaseExportOptions.GetPredefinedSetupNames(doc); DWGExportOptions o; if (a.Has("setup")) o = names.Any(n => Same(n, a.Str("setup"))) ? DWGExportOptions.GetPredefinedOptions(doc, names.First(n => Same(n, a.Str("setup")))) : throw new AgentException($"There is no export setup \"{a.Str("setup")}\". There is: {(names.Count == 0 ? "none" : string.Join(", ", names))}."); else o = new DWGExportOptions(); return Out(dir, ".dwg", doc.Export(dir, Folders.SafeName(doc.Title), Ids(l), o)); }
                case "export.ifc":
                    {
                        var dir = Dir(a); var name = FreeName(dir, a.Str("name") ?? doc.Title, ".ifc"); var o = new IFCExportOptions { FileVersion = a.Str("version", "IFC4") == "IFC2x3" ? IFCVersion.IFC2x3CV2 : IFCVersion.IFC4 }; if (a.Has("view")) o.FilterViewId = ViewNamed(a.Str("view")).Id; bool ok; using (var t = new Transaction(doc, "BIMja: IFC")) { t.Start(); try { ok = doc.Export(dir, name, o); } finally { t.RollBack(); } } return Out(dir, ".ifc", ok); // the exporter needs a transaction; nothing in the project is to change
                    }
                case "export.nwc": { if (!OptionalFunctionalityUtils.IsNavisworksExporterAvailable()) throw new AgentException("Autodesk's Navisworks exporter for this Revit is not on this PC. It is a free download from Autodesk (NWC Export Utility)."); var dir = Dir(a); var o = new NavisworksExportOptions { ExportLinks = a.Bool("links"), Coordinates = NavisworksCoordinates.Shared, ExportScope = NavisworksExportScope.Model }; if (a.Has("view")) { var v = ViewNamed(a.Str("view")); if (!(v is View3D)) throw new AgentException("\"view\" should be a 3D view."); o.ExportScope = NavisworksExportScope.View; o.ViewId = v.Id; } doc.Export(dir, FreeName(dir, a.Str("name") ?? doc.Title, ".nwc"), o); return Out(dir, ".nwc", true); }
                case "export.schedule": { var dir = Dir(a); var v = Named(All<ViewSchedule>().Where(x => !x.IsTemplate), a.Need("schedule"), "schedule"); v.Export(dir, FreeName(dir, v.Name, ".csv") + ".csv", new ViewScheduleExportOptions { FieldDelimiter = ",", TextQualifier = ExportTextQualifier.DoubleQuote, Title = false }); return Out(dir, ".csv", true); }
                case "link.add": { var p = a.Need("path"); if (!Path.IsPathRooted(p) || !p.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase)) throw new AgentException("\"path\" should be the full path of an .rvt file."); if (!File.Exists(p)) throw new AgentException($"There is no file {p}."); return Tx(s, action, () => { var r = RevitLinkType.Create(doc, ModelPathUtils.ConvertUserVisiblePathToModelPath(p), new RevitLinkOptions(false)); if (r.ElementId == ElementId.InvalidElementId) throw new AgentException($"Revit could not link it: {r.LoadResult}."); return Made(s, RevitLinkInstance.Create(doc, r.ElementId)); }); }
                case "file.save": { if (!a.Has("path")) { if (string.IsNullOrEmpty(doc.PathName)) throw new AgentException("This project has no file yet. Give \"path\"."); if (s.Dry) return D("in_words", "saves the project"); doc.Save(); return D("file", doc.PathName); } var p = a.Str("path"); if (!Path.IsPathRooted(p) || !p.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase)) throw new AgentException("\"path\" should be a full path ending in .rvt."); if (File.Exists(p)) throw new AgentException($"There is a file {p} already. Choose another name."); if (s.Dry) return D("in_words", "saves under another name"); Directory.CreateDirectory(Path.GetDirectoryName(p)); doc.SaveAs(p, new SaveAsOptions { OverwriteExistingFile = false }); return D("file", p); }
                case "file.sync": { if (!doc.IsWorkshared) throw new AgentException("This project is not workshared, so there is no central file."); var o = new SynchronizeWithCentralOptions { Comment = a.Str("comment", ""), SaveLocalBefore = true, SaveLocalAfter = true }; o.SetRelinquishOptions(new RelinquishOptions(true)); var tc = new TransactWithCentralOptions(); tc.SetLockCallback(new NoWait()); try { doc.SynchronizeWithCentral(tc, o); } catch (Autodesk.Revit.Exceptions.CentralModelContentionException) { throw new AgentException("A colleague is using the central file right now. Nothing was synchronised; try again in a minute."); } return D("in_words", "Synchronised with the central file."); }
                case "app.command": { var n = a.Need("id"); var id = Enum.TryParse<PostableCommand>(n, true, out var pc) ? RevitCommandId.LookupPostableCommandId(pc) : RevitCommandId.LookupCommandId(n); if (id == null) throw new AgentException($"Revit has no command \"{n}\"."); if (System.Text.RegularExpressions.Regex.IsMatch(n, "Exit|Close|Macro|Script|ID_APP_EXIT|Recent", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) throw new AgentException($"\"{n}\" is not available here."); if (!Panel.App.CanPostCommand(id)) throw new AgentException($"Revit does not let add-ins open \"{n}\"."); Panel.App.PostCommand(id); return D("in_words", "Revit opens it when this task has ended. Then it waits for you."); }
                case "api.call":
                    {
                        var steps = (JsonArray)JsonNode.Parse(Json.Write(a.List("steps"))); var op = new JsonObject { ["steps"] = new JsonArray(steps.Select(x => Names(x?.DeepClone(), null)).ToArray()) }; var r = new JsonObject(); Element made; if (a.Has("stairs")) made = Bridge.Api.RunStairs(doc.Application, doc, op, (JsonObject)JsonNode.Parse(Json.Write(a.Obj("stairs").D)), s.Warnings, r); else made = Tx(s, action, () => Bridge.Api.Run(doc.Application, doc, op, s.Warnings, r)); if (made != null && made.IsValidObject) Keep(s, new[] { made }); return Json.Parse(r["value"]?.ToJsonString() ?? "[]");
                    }
                default: throw new AgentException($"\"{action}\" is not built into this add-in.");
            }
        }
        /// <summary>"@w" is the result of an earlier call (in a task, "$" means the result of an earlier step); BIMja's revit_api writes it as "$w" or {"ref": "w"}.</summary>
        static JsonNode Names(JsonNode n, string key)
        {
            if (n is JsonObject o) { var r = new JsonObject(); foreach (var x in o) r[x.Key] = Names(x.Value?.DeepClone(), x.Key); return r; } if (n is JsonArray l) return new JsonArray(l.Select(x => Names(x?.DeepClone(), key)).ToArray());
            if (n is JsonValue v && v.TryGetValue(out string s) && s.StartsWith("@") && s.Length > 1) return key == "on" ? s == "@doc" || s.StartsWith("@doc.") ? s.Substring(1) : new JsonObject { ["ref"] = s.Substring(1) } : (JsonNode)("$" + s.Substring(1)); return n;
        }
    }
}
