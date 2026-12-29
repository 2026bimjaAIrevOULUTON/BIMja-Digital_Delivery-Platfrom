// The catalogue: what each app can be asked to do. One file per app in agent/actions, read by the add-ins (built into the DLL)
// and by the chat plugin's server, so a task is checked against the same list on both sides.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace BIMja.Agent
{
    public sealed class ArgSpec
    {
        public string Name, Type, About; public bool Required; public string[] Choices;
        /// <summary>"string! The name", "number Height in mm", "one(hard|clearance) Kind of test": type, ! when needed, words.</summary>
        public static ArgSpec Read(string name, string text)
        {
            var sp = text.IndexOf(' '); var t = sp < 0 ? text : text.Substring(0, sp); var a = new ArgSpec { Name = name, About = sp < 0 ? "" : text.Substring(sp + 1) };
            if (t.EndsWith("!")) { a.Required = true; t = t.Substring(0, t.Length - 1); }
            if (t.StartsWith("one(") && t.EndsWith(")")) { a.Choices = t.Substring(4, t.Length - 5).Split('|'); t = "one"; }
            a.Type = t; return a;
        }
        /// <summary>null when the value fits, otherwise what is wrong.</summary>
        public string Wrong(object v)
        {
            switch (Type)
            {
                case "string": return v is string ? null : "should be a text";
                case "code": return v is string || v is List<object> c && c.Count > 0 && c.All(x => x is string) ? null : "should be a text, or a list of its lines";
                case "number": return Args.IsNum(v) ? null : "should be a number";
                case "int": return v is long ? null : "should be a whole number";
                case "bool": return v is bool ? null : "should be true or false";
                case "object": return v is Dictionary<string, object> ? null : "should be an object in { }";
                case "list": return v is List<object> ? null : "should be a list in [ ]";
                case "strings": return v is string || v is List<object> l && l.All(x => x is string) ? null : "should be a text or a list of texts";
                case "point": return Point(v) ? null : "should be a point [x, y] or [x, y, z]";
                case "points": return v is List<object> p && p.Count > 0 && p.All(Point) ? null : "should be a list of points";
                case "one": return v is string s && Choices.Contains(s) ? null : "should be one of: " + string.Join(", ", Choices);
                default: return null; // any
            }
        }
        static bool Point(object v) => v is string s && s.StartsWith("$") || v is List<object> l && (l.Count == 2 || l.Count == 3) && l.All(x => Args.IsNum(x) || x is string t && t.StartsWith("$"));
    }

    public sealed class ActionSpec
    {
        public string Name, About, Level, Route, Fallback, Note; public List<ArgSpec> Args = new List<ArgSpec>(); public bool Outside, Preview; /// <summary>Revit can take it back, so a trial really does it.</summary>
        public bool Try; /// <summary>Revit: where it works, "project" (when nothing is said), "family" or "both".</summary>
        public string In;
        public bool Reads => Level == "read";
        /// <summary>What the level means, for the person who approves it.</summary>
        public static string LevelWords(string level) => level == "read" ? "reads" : level == "write" ? "changes the file" : level == "delete" ? "deletes" : level == "file" ? "opens or writes a file" : level == "code" ? "runs a script" : "runs an app command";
    }

    public sealed class Catalogue
    {
        public static readonly string[] Levels = { "read", "write", "delete", "file", "command", "code" };
        public string App, Units, Items; public Dictionary<string, ActionSpec> Actions = new Dictionary<string, ActionSpec>(StringComparer.Ordinal); public List<object> Gaps = new List<object>();

        public static Catalogue Read(string json)
        {
            var a = new Args(Json.ParseObject(json, "The catalogue")); var c = new Catalogue { App = a.Need("app"), Units = a.Str("units"), Items = a.Str("items"), Gaps = a.List("gaps") ?? new List<object>() };
            foreach (var kv in (Dictionary<string, object>)a["actions"])
            {
                var x = Agent.Args.Of(kv.Value);
                var s = new ActionSpec { Name = kv.Key, About = x.Need("about"), Level = x.Need("level"), Route = x.Str("route"), Fallback = x.Str("fallback"), Note = x.Str("note"), Preview = x.Bool("preview"), In = x.Str("in", "project") };
                if (!Levels.Contains(s.Level)) throw new AgentException($"{kv.Key}: unknown level {s.Level}");
                s.Outside = x.Bool("outside", s.Level == "file"); s.Try = x.Bool("try", !s.Outside && s.Level != "file" && s.Level != "command");
                if (x["args"] is Dictionary<string, object> d) foreach (var p in d) s.Args.Add(ArgSpec.Read(p.Key, (string)p.Value));
                c.Actions[s.Name] = s;
            }
            return c;
        }
        public static Catalogue Load(string app)
        {
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("actions." + app + ".json") ?? throw new AgentException($"This add-in was built without its list of actions ({app})."))
            using (var r = new StreamReader(st, Encoding.UTF8)) return Read(r.ReadToEnd());
        }
        public ActionSpec Find(string name) => name != null && Actions.TryGetValue(name, out var a) ? a : null;

        /// <summary>The closest names, for a name that does not exist.</summary>
        public List<string> Near(string name) => Actions.Keys.Select(k => new { k, d = Distance(k, name ?? "") }).OrderBy(x => x.d).ThenBy(x => x.k, StringComparer.Ordinal).Take(3).Select(x => x.k).ToList();
        internal static int Distance(string a, string b)
        {
            var p = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++) { var q = new int[b.Length + 1]; q[0] = i; for (int j = 1; j <= b.Length; j++) q[j] = Math.Min(Math.Min(q[j - 1], p[j]) + 1, p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); p = q; }
            return p[b.Length];
        }
    }
}
