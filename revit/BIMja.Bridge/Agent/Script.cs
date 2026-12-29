// Revit: code.run, a short C# script for what no action does, and pictures of the result.
// The script is checked and run by agent/script (BIMja.Script.dll with Microsoft's compiler, in a folder of its own beside the add-ins).
// The person has read it before it comes here (Ui/Windows.cs): there is no other way in.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace BIMja.Agent.Revit
{
    internal sealed partial class Host
    {
        static ScriptHost _scripts;
        /// <summary>The compiler's folder: beside the add-in when somebody put it there, otherwise where the installer puts BIMja.</summary>
        static ScriptHost Scripts { get { if (_scripts == null) { var beside = Path.Combine(Path.GetDirectoryName(typeof(Host).Assembly.Location) ?? "", "script"); _scripts = new ScriptHost(Directory.Exists(beside) ? beside : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "BIMja", "agent", "tools", "script"), typeof(Element).Assembly.Location) { Plain = Plainly }; } return _scripts; } }
        /// <summary>Loads the compiler while the person reads the task, so that the check does not make them wait.</summary>
        public void GetReady() { if (Settings.Scripts && Scripts.Installed) System.Threading.Tasks.Task.Run(() => Scripts.Warm()); }
        static object Plainly(object v)
        {
            switch (v)
            {
                case Element e: { string n = null; try { n = e.Name; } catch (Exception) { } return D("id", Id(e), "class", e.GetType().Name, "category", e.Category?.Name, "name", n); }
                case ElementId i: return i.Value.ToString(System.Globalization.CultureInfo.InvariantCulture); case Parameter p: return D("name", p.Definition?.Name, "value", Value(p)); case Category c: return c.Name; case Definition f: return f.Name; case ForgeTypeId t: return t.TypeId;
                default: return v; // points stay as the script gave them (feet): it has ToMm for what a person reads
            }
        }
        static object ScriptWords(Dictionary<string, object> c)
        {
            var o = Args.Of(c); string L(Args x) => x.Has("line") && x.Num("line", 0) > 0 ? $"line {x.Num("line", 0)}: " : ""; var wrong = (o.List("errors") ?? new List<object>()).Concat(o.List("refused") ?? new List<object>()).Select(Args.Of).Select(x => L(x) + (x.Str("words") ?? x.Str("name")) + (x.List("near") is List<object> n && n.Count > 0 ? $" (there is: {string.Join(", ", n.Take(5))})" : "")).ToList();
            if (!o.Bool("ok")) throw new AgentException($"The script does not pass the check, so it did not run. {string.Join(" | ", wrong.Take(12))}{(wrong.Count > 12 ? $" | and {wrong.Count - 12} more" : "")}"); var uses = o.List("uses") ?? new List<object>();
            return D("in_words", $"The script compiles in this Revit and passes the check: {o.Num("lines", 0)} lines{(o["changes"] is bool b ? b ? ", changes the model" : ", only reads" : "")}", "uses", uses.Take(80).ToList(), "notes", o.List("notes") is List<object> m && m.Count > 0 ? m : null);
        }
        static object Script(Args a, RunState s)
        {
            if (!Settings.Scripts) throw new AgentException("Scripts are switched off for BIMja on this PC."); var code = a.Need("code"); var inputs = a.Obj("inputs")?.D ?? new Dictionary<string, object>(); var how = new Dictionary<string, object> { ["inputs"] = inputs.Keys.Cast<object>().ToList() }; if (a.Bool("read_only")) how["read_only"] = true;
            var check = ScriptWords(Scripts.Check(code, how)); if (s.Dry) return check; var built = Scripts.Build(code, how); var seconds = a.Int("seconds", ScriptHost.DefaultSeconds);
            ScriptResult Go() { var x = Scripts.Run(built, Doc, inputs, null, s.Cancelled, seconds); foreach (var n in x.Notes) s.Warn(n); if (!x.Good) throw new AgentException($"The script {(x.Stopped ? "was stopped" : "failed")}{(x.Line > 0 ? $" at line {x.Line}" : "")}: {x.Error}{(x.Log.Count > 0 ? " Log: " + string.Join(" / ", x.Log.Skip(Math.Max(0, x.Log.Count - 5))) : "")}"); return x; }
            var last = new[] { Top() }; var r = Tx(s, "script", Go); var made = new FilteredElementCollector(Doc).WhereElementIsNotElementType().ToElementIds().Where(i => i.Value > last[0]).Take(2000).ToList(); s.Keep(made);
            return D("result", r.Value, "log", r.Log.Count > 0 ? r.Log : null, "made", made.Count > 0 ? D("count", (long)made.Count, "ids", made.Take(200).Select(i => i.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()) : null, "seconds", r.Seconds);
        }
        /// <summary>The highest element id: Revit never gives a lower one to something new.</summary>
        static long Top() => new FilteredElementCollector(Doc).WhereElementIsNotElementType().ToElementIds().Select(i => i.Value).DefaultIfEmpty(0).Max();

        /// <summary>A PNG of one view. Revit adds its own words to the file's name, so the file is found by looking for what is new.</summary>
        static object Photo(Args a, RunState s)
        {
            var name = a.Str("view"); var v = name == null || Same(name, "active") ? ViewNamed(null) : All<ViewSheet>().FirstOrDefault(x => Same(x.SheetNumber, name)) ?? ViewNamed(name); var px = a.Int("width_px", 2400); if (px < 600 || px > 8000) throw new AgentException("\"width_px\" should be from 600 to 8000."); if (!v.CanBePrinted && !Doc.IsFamilyDocument) throw new AgentException($"Revit makes no picture of \"{v.Name}\" ({v.ViewType}). schedule.read gives a schedule as text.");
            var dir = Path.Combine(Folders.Results, "picture-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(dir); try
            {
                var o = new ImageExportOptions { ExportRange = ExportRange.SetOfViews, FilePath = Path.Combine(dir, "p"), HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG, ImageResolution = ImageResolution.DPI_150, ZoomType = ZoomFitType.FitToPage, FitDirection = FitDirectionType.Horizontal, PixelSize = px }; o.SetViewsAndSheets(new List<ElementId> { v.Id }); Doc.ExportImage(o);
                var f = Directory.GetFiles(dir).OrderByDescending(x => new FileInfo(x).Length).FirstOrDefault() ?? throw new AgentException("Revit made no picture and gave no reason. Open the view and try again."); var to = Folders.Free(Folders.Results, Folders.SafeName((a.Str("name") ?? $"{Path.GetFileNameWithoutExtension(Doc.Title)} {v.Name}") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm")).Replace(' ', '-'), ".png"); File.Move(f, to);
                return D("file", to, "view", v.Name, "in_words", (s.Try ? "Shows what the task would leave. " : "") + "The person uploads this picture to the chat: only then can the chat see it.");
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}
