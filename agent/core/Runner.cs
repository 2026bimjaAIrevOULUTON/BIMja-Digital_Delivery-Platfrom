// Runs a task on the app's own thread, step by step, and keeps what each step answered.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace BIMja.Agent
{
    /// <summary>What a run hands to the app's side: the earlier results and the real objects behind them.</summary>
    public sealed class RunState
    {
        /// <summary>Only say what would happen.</summary>
        public bool Dry;
        public string StepId; public List<string> Warnings = new List<string>();
        /// <summary>Objects an earlier step found (Navisworks items, Revit or AutoCAD ids), for { "from": "step id" }.</summary>
        public Dictionary<string, object> Kept = new Dictionary<string, object>(StringComparer.Ordinal);
        public Func<bool> Cancelled = () => false;
        public void Warn(string w) { if (Warnings.Count < 20 && !Warnings.Contains(w)) Warnings.Add(w); }
        public void Keep(IList items)
        {
            // a step with "each" keeps everything its rounds found
            if (Kept.TryGetValue(StepId, out var had) && had is ArrayList l) foreach (var x in items) l.Add(x); else Kept[StepId] = new ArrayList(items);
        }
        public ArrayList From(string id) => Kept.TryGetValue(id, out var v) ? (ArrayList)v : throw new AgentException($"The step \"{id}\" found no items to use, or it comes later.");
    }

    public sealed class ContextSection { public string Key, Words; public bool On; public ContextSection(string key, string words, bool on = true) { Key = key; Words = words; On = on; } }

    /// <summary>One undo step in the app around several actions.</summary>
    public interface IGroup : IDisposable { void Commit(); }

    /// <summary>The app's side. Everything except Post is called on the app's own thread.</summary>
    public interface IHost
    {
        string App { get; }
        /// <summary>Version, open document and its id, units. Must not fail when nothing is open.</summary>
        Dictionary<string, object> Hello();
        /// <summary>Run this on the app's thread as soon as the app is free. Returns at once.</summary>
        void Post(Action work);
        /// <summary>What a context file can hold for this app: key, words, and whether it is ticked to begin with.</summary>
        IList<ContextSection> Sections { get; }
        /// <summary>Sections of the open file, for a context file ("sections": the keys wanted; all the ticked ones when left out).</summary>
        Dictionary<string, object> Context(Args options, RunState s);
        object Run(string action, Args a, RunState s);
        /// <summary>Undo group; CanTakeBack: leaving it without Commit undoes what was done.</summary>
        IGroup Group(string title);
        bool CanTakeBack { get; }
        /// <summary>Ask the person (a window in the app). why: what makes the question needed.</summary>
        bool Approve(TaskFile task, string from, IList<string> why);
        void Progress(string words, double part);
        /// <summary>For one run: true once the person has held Esc.</summary>
        Func<bool> Escape();
    }

    /// <summary>For an app whose actions depend on the kind of file that is open (Revit: a project or a family).</summary>
    public interface IPicky
    {
        /// <summary>Why this action cannot run on what is open now; null when it can.</summary>
        string Refuses(ActionSpec action);
        /// <summary>Whether a context file with these contents should name the action.</summary>
        bool Lists(ActionSpec action, Dictionary<string, object> contents);
    }

    public sealed class StepResult
    {
        public string Id, Do, State = "not_run", Error; public object Result; public double Seconds; public List<string> Warnings;
        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object> { ["id"] = Id, ["do"] = Do, ["state"] = State };
            if (Error != null) d["error"] = Error; if (Result != null) d["result"] = Result; if (Warnings != null && Warnings.Count > 0) d["warnings"] = Warnings; if (Seconds >= 0.1) d["seconds"] = Math.Round(Seconds, 1);
            return d;
        }
    }

    public sealed class RunReport
    {
        public string Title, App, Document, State; public bool Dry, TakenBack; public List<StepResult> Steps = new List<StepResult>(); public DateTime Started, Ended; public string Undo;
        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["format"] = "bimjaresult", ["version"] = 1L, ["app"] = App, ["title"] = Title, ["document"] = Document, ["state"] = State, ["check_only"] = Dry, ["started"] = Started, ["ended"] = Ended, ["undo"] = Undo,
            ["steps"] = Steps.Select(s => s.ToJson()).ToList(),
        };
        public string Words()
        {
            var done = Steps.Count(s => s.State == "done"); var bad = Steps.FirstOrDefault(s => s.State == "failed");
            if (Dry) return bad == null ? "Checked: nothing was changed. Every step can run." : $"Checked: nothing was changed. {Steps.Count(s => s.State == "failed")} of {Steps.Count} steps need attention.";
            if (State == "cancelled") return $"Stopped after {done} of {Steps.Count} steps. {Undo}";
            return (State == "done" ? $"Done: {done} of {Steps.Count} steps." : $"{done} of {Steps.Count} steps ran. \"{bad?.Id}\" did not: {bad?.Error}") + " " + Undo;
        }
    }

    public static class Runner
    {
        /// <summary>Call on the app's thread.</summary>
        public static RunReport Run(IHost host, TaskFile task, bool dry, Func<bool> cancelled)
        {
            if (!task.Good) throw new AgentException("The task has problems: " + string.Join(" ", task.Problems));
            var hello = host.Hello(); var rep = new RunReport { Title = task.Title, App = task.App, Dry = dry, Document = hello.TryGetValue("document", out var dn) ? dn as string : null, Started = DateTime.Now };
            foreach (var s in task.Steps) rep.Steps.Add(new StepResult { Id = s.Id, Do = s.Do });
            var known = new Dictionary<string, object>(StringComparer.Ordinal); var state = new RunState { Dry = dry, Cancelled = cancelled ?? (() => false) }; var missing = new HashSet<string>();
            IGroup g = null; bool failed = false, stopped = false, outside = false, changed = false, perhaps = false; int groups = 0;
            // a step that can never run on this file is said before anything changes, not halfway
            if (!dry && host is IPicky picky) { for (int i = 0; i < task.Steps.Count; i++) if (!task.Steps[i].GoOn && picky.Refuses(task.Steps[i].Spec) is string no) { rep.Steps[i].State = "failed"; rep.Steps[i].Error = no; failed = true; } if (failed) { rep.State = "failed"; rep.Ended = DateTime.Now; rep.Undo = "Nothing was changed."; return rep; } }
            void Close(bool keep) { if (g == null) return; if (keep) g.Commit(); g.Dispose(); g = null; }
            try
            {
                for (int i = 0; i < task.Steps.Count; i++)
                {
                    var s = task.Steps[i]; var r = rep.Steps[i];
                    if (state.Cancelled()) { stopped = true; break; }
                    host.Progress($"{i + 1} of {task.Steps.Count}: {s.Note ?? s.Do}", i / (double)task.Steps.Count);
                    state.StepId = s.Id; state.Warnings = new List<string>(); var t = Stopwatch.StartNew();
                    try
                    {
                        if (dry && missing.Count > 0 && Uses(s, missing)) { r.State = "waits"; r.Result = "Uses the result of a step that only gives one when it really runs."; missing.Add(s.Id); continue; }
                        if (!dry && !s.Spec.Reads) { if (s.Outside) { Close(true); outside = true; } else if (g == null) { g = host.Group("BIMja: " + task.Title); groups++; } }
                        if (s.Each == null) r.Result = One(host, s, known, state, dry, missing);
                        else
                        {
                            if (!(TaskFile.Fill(s.Each, known) is List<object> all)) throw new AgentException("\"each\" is not a list.");
                            if (all.Count > TaskFile.MaxRepeats) throw new AgentException($"\"each\" has {all.Count} entries; the most is {TaskFile.MaxRepeats}.");
                            var outs = new List<object>();
                            for (int k = 0; k < all.Count; k++)
                            {
                                if (state.Cancelled()) { stopped = true; break; }
                                known["item"] = all[k]; known["index"] = (long)k;
                                try { outs.Add(One(host, s, known, state, dry, missing)); if (!s.Spec.Reads && !dry) changed = true; } catch (Exception e) when (!(e is OutOfMemoryException)) { throw new AgentException($"Entry {k + 1} of {all.Count}: {Plain(e)}"); }
                            }
                            known.Remove("item"); known.Remove("index");
                            r.Result = new Dictionary<string, object> { ["count"] = (long)outs.Count, ["items"] = outs };
                        }
                        known[s.Id] = r.Result = Json.Plain(r.Result); r.State = stopped ? "stopped" : "done"; if (!s.Spec.Reads && !dry) changed = true;
                    }
                    catch (Exception e) when (!(e is OutOfMemoryException))
                    {
                        known.Remove("item"); known.Remove("index"); r.State = "failed"; r.Error = Plain(e); if (!dry && !s.Spec.Reads && (!host.CanTakeBack || s.Outside)) perhaps = true;
                        if (dry) { missing.Add(s.Id); continue; }
                        failed = true; if (!s.GoOn) break;
                    }
                    finally { r.Seconds = t.Elapsed.TotalSeconds; r.Warnings = state.Warnings; }
                    if (stopped) break;
                }
                var stopEarly = stopped || failed && rep.Steps.Any(x => x.State == "failed" && !task.Steps[rep.Steps.IndexOf(x)].GoOn);
                if (stopEarly && g != null && host.CanTakeBack) { Close(false); rep.TakenBack = true; }
                else Close(true);
            }
            finally { try { Close(false); } catch (Exception) { } host.Progress(null, 1); }
            if (dry) failed = rep.Steps.Any(x => x.State == "failed");
            rep.State = stopped ? "cancelled" : failed ? "failed" : "done"; rep.Ended = DateTime.Now;
            rep.Undo = dry || !changed && !perhaps && !rep.TakenBack ? "Nothing was changed." : !changed && !rep.TakenBack ? $"The step that failed may have done part of its work; look at the file, and use Undo in {TaskFile.AppName(host.App)} if it did." : rep.TakenBack && outside ? "The changes since the last file or app step were taken back; what came before it stays." : rep.TakenBack ? "The changes were taken back, so the file is as it was." : groups > 1 || outside ? $"Undo in {TaskFile.AppName(host.App)} takes the changes back in {Math.Max(groups, 1)} step{(groups > 1 ? "s" : "")}; files that were written stay." : $"One Undo in {TaskFile.AppName(host.App)} takes the changes back.";
            return rep;
        }

        static object One(IHost host, TaskStep s, Dictionary<string, object> known, RunState state, bool dry, HashSet<string> missing)
        {
            var a = new Args((Dictionary<string, object>)TaskFile.Fill(s.With, known));
            foreach (var p in s.Spec.Args)
            {
                if (!a.Has(p.Name)) { if (p.Required) throw new AgentException($"\"{p.Name}\" is needed, and the step it comes from gave nothing."); continue; }
                var wrong = p.Wrong(a[p.Name]); if (wrong != null) throw new AgentException($"\"{p.Name}\" {wrong}.");
            }
            if ((host as IPicky)?.Refuses(s.Spec) is string no) throw new AgentException(no);
            if (dry && !s.Spec.Reads && !s.Spec.Preview) { missing.Add(s.Id); return "Can run. What it changes shows when it runs."; }
            if (dry && !s.Spec.Reads) missing.Add(s.Id);
            return host.Run(s.Do, a, state);
        }
        static bool Uses(TaskStep s, HashSet<string> ids) { var t = Json.Write(s.With) + Json.Write(s.Each); return ids.Any(x => System.Text.RegularExpressions.Regex.IsMatch(t, "\\$\\{?" + x + "\\b|\"from\":\"" + x + "\"")); }

        public static string Plain(Exception e)
        {
            while (e is System.Reflection.TargetInvocationException && e.InnerException != null) e = e.InnerException;
            return e is AgentException ? e.Message : $"{e.Message} ({e.GetType().Name})";
        }

        /// <summary>A task made from steps an agent sent, checked like a file.</summary>
        public static TaskFile FromSteps(string title, List<object> steps, Catalogue cat) => TaskFile.Read(new Dictionary<string, object> { ["format"] = "bimjatask", ["version"] = 1L, ["app"] = cat.App, ["title"] = string.IsNullOrWhiteSpace(title) ? "Request from the chat" : title, ["steps"] = steps }, cat);
    }
}
