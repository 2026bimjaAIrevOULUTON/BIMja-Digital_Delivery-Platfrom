// A task: named steps for one app, as JSON. Written by a chat (or by hand), opened with Task Run or sent by an agent.
//   { "format": "bimjatask", "version": 1, "app": "navisworks", "title": "Search sets and clashes for level 2",
//     "steps": [ { "id": "ducts", "do": "sets.create_search", "with": { "name": "Ducts", "where": [["Item", "Layer", "contains", "Duct"]] } } ] }
// "$id" or "$id.name.0" in an argument is the result of an earlier step; "${id.name}" does the same inside a text; "$$" is a plain $.
// "each": a list (or a reference to one) repeats the step, with "$item" and "$index".
// A task holds only actions from the catalogue. One of them, code.run in Revit, takes a short script: the person reads it before it runs, and
// agent/script checks it against a list of what a script may use. "$" in a script is left alone. The chat plugin checks tasks with the same rules
// (agent/server/tasks.mjs); tests/agent/vectors.json is run through both.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace BIMja.Agent
{
    public sealed class TaskStep
    {
        public string Id, Do, Note; public Dictionary<string, object> With; public object Each; public bool GoOn; public ActionSpec Spec;
        /// <summary>What a check found this step would do, for the person who approves it.</summary>
        public string Sees;
        /// <summary>The level of the action, except where an argument makes it more: a block taken from another file opens that file.</summary>
        public string Level => Do == "block.insert" && With != null && With.ContainsKey("file") ? "file" : Spec.Level;
        /// <summary>Runs outside BIMja's undo step: files, and Revit's stairs, which refuse one around them.</summary>
        public bool Outside => Spec.Outside || Do == "api.call" && With != null && With.ContainsKey("stairs");
    }

    public sealed class TaskFile
    {
        public const int Version = 1, MaxSteps = 500, MaxRepeats = 2000, MaxText = 5 * 1024 * 1024;
        public string App, Title, About, ForDocument, ForState; public List<TaskStep> Steps = new List<TaskStep>(); public List<string> Problems = new List<string>();
        public bool Good => Problems.Count == 0;
        static readonly Regex IdRule = new Regex("^[A-Za-z][A-Za-z0-9_]{0,40}$");
        static readonly Regex RefRule = new Regex(@"^\$([A-Za-z][A-Za-z0-9_]*)((?:\.[A-Za-z0-9_ \-]+)*)$"), Inside = new Regex(@"\$\{([A-Za-z][A-Za-z0-9_]*)((?:\.[A-Za-z0-9_ \-]+)*)\}");

        public static TaskFile Read(string text, Catalogue cat)
        {
            if (text != null && text.Length > MaxText) throw new AgentException("This task is larger than 5 MB.");
            // a chat often puts the file in a code block: take what is between the fences
            var t = (text ?? "").Trim(); if (t.StartsWith("```")) { var a = t.IndexOf('\n'); var b = t.LastIndexOf("```", StringComparison.Ordinal); if (a > 0 && b > a) t = t.Substring(a + 1, b - a - 1); }
            return Read(Json.ParseObject(t, "A task"), cat);
        }

        public static TaskFile Read(Dictionary<string, object> d, Catalogue cat)
        {
            var a = new Args(d); var r = new TaskFile(); void Bad(string m) { if (r.Problems.Count < 50) r.Problems.Add(m); }
            if (a["format"] as string != "bimjatask") { Bad(a["format"] as string == "bimjacontext" ? "This is a context file (what is open), not a task. Give it to the chat and ask for a task." : "\"format\" should be \"bimjatask\"."); return r; }
            if (!(a["version"] is long v) || v != Version) { Bad(a["version"] is long w && w > Version ? $"This task needs a newer BIMja (task version {w}, this add-in reads {Version})." : "\"version\" should be 1."); return r; }
            r.App = a["app"] as string; r.Title = a["title"] as string; r.About = a["about"] as string; r.ForDocument = a["for_document"] as string; r.ForState = a["for_state"] as string;
            if (r.App != cat.App) { Bad($"This task is for {AppName(r.App)}, not for {AppName(cat.App)}."); return r; }
            if (string.IsNullOrWhiteSpace(r.Title)) Bad("\"title\" is needed.");
            foreach (var k in d.Keys) if (!new[] { "format", "version", "app", "title", "about", "for_document", "for_state", "steps", "made_by" }.Contains(k)) Bad($"\"{k}\" is not part of a task.");
            var steps = a.List("steps"); if (steps == null || steps.Count == 0) { Bad("\"steps\" should be a list with one or more steps."); return r; }
            if (steps.Count > MaxSteps) { Bad($"A task has at most {MaxSteps} steps; this one has {steps.Count}."); return r; }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < steps.Count; i++)
            {
                var at = $"Step {i + 1}"; if (!(steps[i] is Dictionary<string, object> sd)) { Bad($"{at} should be an object in {{ }}."); continue; }
                var s = new Args(sd); var st = new TaskStep { Id = s["id"] as string ?? "step" + (i + 1), Do = s["do"] as string, Note = s["note"] as string, With = sd.ContainsKey("with") ? s["with"] as Dictionary<string, object> : new Dictionary<string, object>(), Each = s["each"] };
                foreach (var k in sd.Keys) if (!new[] { "id", "do", "with", "each", "note", "on_error" }.Contains(k)) Bad($"{at}: \"{k}\" is not part of a step.");
                if (!IdRule.IsMatch(st.Id) || st.Id == "item" || st.Id == "index") Bad($"{at}: \"id\" should be letters, digits and _, starting with a letter, and not item or index.");
                else if (!ids.Add(st.Id)) Bad($"{at}: the id \"{st.Id}\" is used twice.");
                if (sd.ContainsKey("on_error")) { var oe = s["on_error"] as string; if (oe != "stop" && oe != "continue") Bad($"{at}: \"on_error\" should be stop or continue."); st.GoOn = oe == "continue"; }
                st.Spec = cat.Find(st.Do);
                if (st.Spec == null) { Bad(st.Do == null ? $"{at}: \"do\" is needed." : $"{at}: there is no action \"{st.Do}\" in {AppName(cat.App)}. Close to it: {string.Join(", ", cat.Near(st.Do))}."); continue; }
                if (st.With == null) { Bad($"{at}: \"with\" should be an object in {{ }}."); st.With = new Dictionary<string, object>(); continue; }
                at += $" ({st.Do})";
                foreach (var k in st.With.Keys) if (!st.Spec.Args.Any(x => x.Name == k)) Bad($"{at}: \"{k}\" is not known. It takes: {(st.Spec.Args.Count == 0 ? "nothing" : string.Join(", ", st.Spec.Args.Select(x => x.Name)))}.");
                foreach (var p in st.Spec.Args)
                {
                    if (!st.With.TryGetValue(p.Name, out var val) || val == null) { if (p.Required) Bad($"{at}: \"{p.Name}\" is needed."); continue; }
                    if (val is string q && RefRule.IsMatch(q)) continue; // comes from an earlier step
                    var wrong = p.Wrong(val); if (wrong != null) Bad($"{at}: \"{p.Name}\" {wrong}.");
                }
                var known = new HashSet<string>(ids, StringComparer.Ordinal); known.Remove(st.Id); var inEach = new HashSet<string>(known, StringComparer.Ordinal) { "item", "index" };
                if (sd.ContainsKey("each"))
                {
                    if (!(st.Each is List<object>) && !(st.Each is string e && RefRule.IsMatch(e))) Bad($"{at}: \"each\" should be a list, or a reference to a list such as \"$rooms.items\".");
                    else if (st.Each is List<object> el && el.Count > MaxRepeats) Bad($"{at}: \"each\" has more than {MaxRepeats} entries.");
                    foreach (var n in Names(st.Each)) if (!known.Contains(n)) Bad($"{at}: \"each\" uses ${n}, but no earlier step has that id.");
                }
                foreach (var n in Names(NoCode(st)).Distinct()) if (!(sd.ContainsKey("each") ? inEach : known).Contains(n)) Bad(n == "item" || n == "index" ? $"{at}: ${n} works only in a step with \"each\"." : $"{at}: ${n} is used, but no earlier step has that id.");
                r.Steps.Add(st);
            }
            return r;
        }

        public static string AppName(string app) => app == "navisworks" ? "Navisworks" : app == "revit" ? "Revit" : app == "autocad" ? "AutoCAD" : string.IsNullOrEmpty(app) ? "no app" : app;

        /// <summary>The ids that references in this value name.</summary>
        static IEnumerable<string> Names(object v)
        {
            if (v is string s)
            {
                if (s.StartsWith("$$")) yield break;
                var m = RefRule.Match(s); if (m.Success) { yield return m.Groups[1].Value; yield break; }
                foreach (Match x in Inside.Matches(s)) yield return x.Groups[1].Value;
            }
            else if (v is Dictionary<string, object> d) { foreach (var x in d.Values) foreach (var n in Names(x)) yield return n; }
            else if (v is List<object> l) foreach (var x in l) foreach (var n in Names(x)) yield return n;
        }

        /// <summary>The arguments that references are looked for in: all but a script, where "$" is the language's own.</summary>
        static Dictionary<string, object> NoCode(TaskStep s) { var c = s.Spec.Args.Where(x => x.Type == "code").Select(x => x.Name).ToList(); return c.Count == 0 ? s.With : s.With.Where(x => !c.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value); }
        public static Dictionary<string, object> Arguments(TaskStep s, IDictionary<string, object> known) { var r = (Dictionary<string, object>)Fill(NoCode(s), known); foreach (var p in s.Spec.Args) if (p.Type == "code" && s.With.TryGetValue(p.Name, out var v)) r[p.Name] = v is List<object> l ? string.Join("\n", l) : v; return r; }
        /// <summary>The script of a step, as text; null when it has none.</summary>
        public static string Code(TaskStep s) { var p = s.Spec?.Args.FirstOrDefault(x => x.Type == "code"); return p != null && s.With != null && s.With.TryGetValue(p.Name, out var v) ? v is List<object> l ? string.Join("\n", l) : v as string : null; }

        /// <summary>The script step of a task by itself, for the check before a person reads it: the values it gets are not known yet, only their names.</summary>
        public static TaskFile Only(TaskFile t, TaskStep s)
        {
            var w = new Dictionary<string, object>(s.With); if (w.TryGetValue("inputs", out var i)) w["inputs"] = i is Dictionary<string, object> d ? d.ToDictionary(x => x.Key, x => (object)"") : new Dictionary<string, object>();
            return new TaskFile { App = t.App, Title = t.Title, Steps = { new TaskStep { Id = s.Id, Do = s.Do, Spec = s.Spec, With = w } } };
        }

        /// <summary>The value with its references filled in from the results so far.</summary>
        public static object Fill(object v, IDictionary<string, object> known)
        {
            if (v is string s)
            {
                if (s.StartsWith("$$")) return s.Substring(1);
                var m = RefRule.Match(s); if (m.Success) return Look(m, known);
                return Inside.Replace(s, x => { var f = Look(x, known); return f == null ? "" : f is string t ? t : f is Dictionary<string, object> || f is List<object> ? Json.Write(f) : Convert.ToString(f, CultureInfo.InvariantCulture); });
            }
            if (v is Dictionary<string, object> d) return d.ToDictionary(kv => kv.Key, kv => Fill(kv.Value, known));
            if (v is List<object> l) return l.Select(x => Fill(x, known)).ToList();
            return v;
        }
        static object Look(Match m, IDictionary<string, object> known)
        {
            var name = m.Groups[1].Value; if (!known.TryGetValue(name, out var at)) throw new AgentException($"${name} has no result to use.");
            var path = m.Groups[2].Value; if (path.Length == 0) return at; var so = "$" + name;
            foreach (var part in path.Substring(1).Split('.'))
            {
                if (at is Dictionary<string, object> d && d.TryGetValue(part, out var x)) at = x;
                else if (at is List<object> l && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var i)) at = i < l.Count ? l[i] : throw new AgentException($"{so} has only {l.Count} entries, so .{part} is not there.");
                else throw new AgentException($"{so} has no \"{part}\"." + (at is Dictionary<string, object> h ? $" It has: {string.Join(", ", h.Keys.Take(20))}." : ""));
                so += "." + part;
            }
            return at;
        }
    }
}
