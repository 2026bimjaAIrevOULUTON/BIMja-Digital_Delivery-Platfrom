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
        /// <summary>The step is carried out for real, and the whole task is taken back at the end.</summary>
        public bool Try;
        /// <summary>The step deletes: what is gone already is no reason to fail.</summary>
        public bool Deleting;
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

    /// <summary>For an app that can carry a task out and take it back (Revit): the check that shows what really happens, step after step.</summary>
    public interface ITry
    {
        /// <summary>Called when a task with a script is opened: what takes time to load can start now.</summary>
        void GetReady();
        /// <summary>Why this file cannot be tried on; null when it can.</summary>
        string CannotTry();
        /// <summary>A short mark of what is in the file, to see that a trial left nothing behind and that a task was made for the file as it is.</summary>
        string State();
        /// <summary>What is there after the task, in the form of a context file's contents; null when it would be too much.</summary>
        Dictionary<string, object> After(RunState s);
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
        public string Title, App, Document, State, NotTried, Before, Now; public bool Dry, Tried, TakenBack; public List<string> Notes = new List<string>(); public Dictionary<string, object> After; public List<StepResult> Steps = new List<StepResult>(); public DateTime Started, Ended; public string Undo;
        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object> { ["format"] = "bimjaresult", ["version"] = 1L, ["app"] = App, ["title"] = Title, ["document"] = Document, ["state"] = State, ["check_only"] = Dry };
            if (Dry) d["how"] = Tried ? "Tried: every step that can be taken back was carried out in Revit, read, and taken back. The file is as it was. Ids of things made here are gone again: do not use them." : "Looked only: no step was carried out, so later steps saw the file as it is now." + (NotTried == null ? "" : " " + NotTried);
            if (Notes.Count > 0) d["notes"] = Notes; if (Before != null) d["file_state_before"] = Before; if (Now != null) d["file_state"] = Now;
            d["started"] = Started; d["ended"] = Ended; d["undo"] = Undo; d["steps"] = Steps.Select(s => s.ToJson()).ToList(); if (After != null) d[Tried ? "after_if_run" : "after"] = After; return d;
        }
        public string Words()
        {
            var done = Steps.Count(s => s.State == "done"); var bad = Steps.FirstOrDefault(s => s.State == "failed");
            if (Dry && Tried) return (bad == null ? $"Tried and taken back: {(done == Steps.Count ? "every step" : $"{done} of {Steps.Count} steps")} worked. The file is as it was." : $"Tried and taken back. {Steps.Count(s => s.State == "failed")} of {Steps.Count} steps need attention; the first is \"{bad.Id}\": {bad.Error}") + (Notes.Count > 0 ? " " + string.Join(" ", Notes) : "");
            if (Dry) return (NotTried == null ? "" : NotTried + " ") + (bad == null ? "Checked: nothing was changed. Every step can run." : $"Checked: nothing was changed. {Steps.Count(s => s.State == "failed")} of {Steps.Count} steps need attention.");
            if (State == "cancelled") return $"Stopped after {done} of {Steps.Count} steps. {Undo}";
            return (State == "done" ? $"Done: {done} of {Steps.Count} steps." : $"{done} of {Steps.Count} steps ran. \"{bad?.Id}\" did not: {bad?.Error}") + " " + Undo;
        }
    }

    public static class Runner
    {
        /// <summary>Call on the app's thread.</summary>
        public static RunReport Run(IHost host, TaskFile task, bool dry, Func<bool> cancelled) => Run(host, task, dry, false, cancelled);
        /// <summary>attempt, with dry: carry the steps out, read what came of it, and take all of it back. What cannot be taken back (files, app commands) is only looked at.</summary>
        public static RunReport Run(IHost host, TaskFile task, bool dry, bool attempt, Func<bool> cancelled)
        {
            if (!task.Good) throw new AgentException("The task has problems: " + string.Join(" ", task.Problems));
            var hello = host.Hello(); var rep = new RunReport { Title = task.Title, App = task.App, Dry = dry, Document = hello.TryGetValue("document", out var dn) ? dn as string : null, Started = DateTime.Now };
            foreach (var s in task.Steps) rep.Steps.Add(new StepResult { Id = s.Id, Do = s.Do });
            var trial = host as ITry; if (dry && attempt) { rep.NotTried = trial == null || !host.CanTakeBack ? $"{TaskFile.AppName(host.App)} cannot try a task and take it back." : trial.CannotTry(); attempt = rep.NotTried == null; } else attempt = false; rep.Tried = attempt;
            if (trial != null) { rep.Before = StateOf(trial); if (task.ForState != null && rep.Before != null && task.ForState != rep.Before) rep.Notes.Add("The file has changed since the context this task was made from. Ids in the task may be gone or mean something else; places may have moved."); }
            var known = new Dictionary<string, object>(StringComparer.Ordinal); var state = new RunState { Dry = dry, Try = attempt, Cancelled = cancelled ?? (() => false) }; var missing = new HashSet<string>();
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
                    state.StepId = s.Id; state.Deleting = s.Spec.Level == "delete"; state.Warnings = new List<string>(); var t = Stopwatch.StartNew();
                    try
                    {
                        if (dry && missing.Count > 0 && Uses(s, missing)) { r.State = "waits"; r.Result = "Uses the result of a step that only gives one when it really runs."; missing.Add(s.Id); continue; }
                        var real = attempt && !s.Outside && (s.Spec.Reads || s.Spec.Try); state.Dry = dry && !real; // a trial really does what it can take back
                        if (real && !s.Spec.Reads && g == null) g = host.Group("BIMja, tried: " + task.Title);
                        if (!dry && !s.Spec.Reads) { if (s.Outside) { Close(true); outside = true; } else if (g == null) { g = host.Group("BIMja: " + task.Title); groups++; } }
                        if (s.Each == null) r.Result = One(host, s, known, state, state.Dry, missing);
                        else
                        {
                            if (!(TaskFile.Fill(s.Each, known) is List<object> all)) throw new AgentException("\"each\" is not a list.");
                            if (all.Count > TaskFile.MaxRepeats) throw new AgentException($"\"each\" has {all.Count} entries; the most is {TaskFile.MaxRepeats}.");
                            var outs = new List<object>();
                            for (int k = 0; k < all.Count; k++)
                            {
                                if (state.Cancelled()) { stopped = true; break; }
                                known["item"] = all[k]; known["index"] = (long)k;
                                try { outs.Add(One(host, s, known, state, state.Dry, missing)); if (!s.Spec.Reads && !dry) changed = true; } catch (Exception e) when (!(e is OutOfMemoryException)) { throw new AgentException($"Entry {k + 1} of {all.Count}: {Plain(e)}"); }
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
                if (attempt || !dry && !stopEarly) { state.Dry = false; state.Warnings = new List<string>(); state.StepId = "after"; if (trial != null && (attempt ? g != null : changed)) try { rep.After = trial.After(state); } catch (Exception e) when (!(e is OutOfMemoryException)) { rep.Notes.Add("What is there now could not be read: " + Plain(e)); } }
                if (attempt) Close(false); else if (stopEarly && g != null && host.CanTakeBack) { Close(false); rep.TakenBack = true; }
                else Close(true);
            }
            finally { try { Close(false); } catch (Exception) { } host.Progress(null, 1); }
            if (dry) failed = rep.Steps.Any(x => x.State == "failed");
            if (trial != null) { rep.Now = StateOf(trial); if ((attempt || rep.TakenBack && !outside) && rep.Before != rep.Now) rep.Notes.Add("Revit did not take everything back: the file is not quite as it was. Look at it, use Undo if something is there, or close it without saving."); }
            rep.State = stopped ? "cancelled" : failed ? "failed" : "done"; rep.Ended = DateTime.Now;
            rep.Undo = dry || !changed && !perhaps && !rep.TakenBack ? "Nothing was changed." : !changed && !rep.TakenBack ? $"The step that failed may have done part of its work; look at the file, and use Undo in {TaskFile.AppName(host.App)} if it did." : rep.TakenBack && outside ? "The changes since the last file or app step were taken back; what came before it stays." : rep.TakenBack ? "The changes were taken back, so the file is as it was." : groups > 1 || outside ? $"Undo in {TaskFile.AppName(host.App)} takes the changes back in {Math.Max(groups, 1)} step{(groups > 1 ? "s" : "")}; files that were written stay." : $"One Undo in {TaskFile.AppName(host.App)} takes the changes back.";
            return rep;
        }

        /// <summary>The mark of the open file; null when the app does not answer, since a mark is never worth failing a task for.</summary>
        public static string StateOf(object host) { try { return (host as ITry)?.State(); } catch (Exception e) when (!(e is OutOfMemoryException)) { return null; } }
        static object One(IHost host, TaskStep s, Dictionary<string, object> known, RunState state, bool dry, HashSet<string> missing)
        {
            var a = new Args(TaskFile.Arguments(s, known));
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
