// Where BIMja keeps its files, the person's choices, and the list of what ran.
//   Documents\BIMja\Tasks, Context, Results       files the person sees and gives to a chat
//   %LOCALAPPDATA%\BIMja\agent                    settings.json, activity.log, files.txt, links\ (one file for each app under Agent Control)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BIMja.Agent
{
    public static class Folders
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? null : v; }
        public static string Data => Env("BIMJA_AGENT_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BIMja", "agent");
        public static string Files => Env("BIMJA_AGENT_FILES") ?? Settings.Read().Str("files") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BIMja");
        /// <summary>Tells the chat's server where these files are: Windows can keep Documents in OneDrive or on a network folder, and only .NET says where. Called when an app starts.</summary>
        public static void Remember()
        {
            try { var f = Path.Combine(Made(Data), "files.txt"); var now = Files; if (!File.Exists(f) || File.ReadAllText(f, Encoding.UTF8) != now) File.WriteAllText(f, now, new UTF8Encoding(false)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static string Tasks => Made(Path.Combine(Files, "Tasks"));
        public static string Context => Made(Path.Combine(Files, "Context"));
        public static string Results => Made(Path.Combine(Files, "Results"));
        public static string Links => Made(Path.Combine(Data, "links"));
        /// <summary>A short mark for a file, to tell whether the same one is still open, without its folder.</summary>
        public static string Mark(string s) { using (var h = System.Security.Cryptography.SHA256.Create()) return string.Concat(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s ?? "")).Take(6).Select(b => b.ToString("x2"))); }
        public static string Made(string d) { Directory.CreateDirectory(d); return d; }
        public static string SafeName(string s, string or = "BIMja")
        {
            var b = new StringBuilder(); foreach (var c in (s ?? "").Trim()) b.Append(c < ' ' || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '-' : c);
            var t = b.ToString().Trim(' ', '.'); return t.Length == 0 ? or : t.Length > 80 ? t.Substring(0, 80).Trim() : t;
        }
        /// <summary>A name that is not taken yet: "a.bimjatask.json", "a (2).bimjatask.json".</summary>
        public static string Free(string dir, string name, string ext) { var f = Path.Combine(dir, name + ext); for (int i = 2; File.Exists(f); i++) f = Path.Combine(dir, $"{name} ({i}){ext}"); return f; }
        /// <summary>Task files the person can open: our own two endings and what a chat saves instead of them.</summary>
        public static bool IsTaskName(string f) => f.EndsWith(".bimjatask", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        public static List<FileInfo> TaskList() => new DirectoryInfo(Tasks).GetFiles().Where(f => IsTaskName(f.Name) && f.Length < TaskFile.MaxText).OrderByDescending(f => f.LastWriteTimeUtc).Take(100).ToList();
    }

    public static class Settings
    {
        static string FileName => Path.Combine(Folders.Data, "settings.json");
        public static Args Read() { try { return new Args(Json.ParseObject(File.ReadAllText(FileName), "Settings")); } catch (Exception) { return new Args(null); } }
        public static void Set(string key, object value)
        {
            var d = Read().D; if (value == null) d.Remove(key); else d[key] = value;
            Directory.CreateDirectory(Folders.Data); var tmp = FileName + ".new"; File.WriteAllText(tmp, Json.Write(d, true));
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
        }
        /// <summary>Whether tasks may bring a script (code.run in Revit). A person switches it off with "scripts": false in settings.json; a company for everyone on a PC with the same line in %ProgramData%\BIMja\policy.json, which no person's setting undoes.</summary>
        public static bool Scripts
        {
            get
            {
                try { var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BIMja", "policy.json"); if (File.Exists(f) && !new Args(Json.ParseObject(File.ReadAllText(f), "The policy")).Bool("scripts", true)) return false; }
                catch (Exception e) when (!(e is OutOfMemoryException)) { return false; } // a policy that cannot be read is taken at its strictest
                return Read().Bool("scripts", true);
            }
        }
        /// <summary>off, read, ask or auto: how Agent Control starts with this app. Off unless the person chose otherwise.</summary>
        public static string ModeAtStart(string app) { var m = Read().Obj("mode_at_start")?.Str(app); return AgentLink.Modes.Contains(m) ? m : "off"; }
        public static void SetModeAtStart(string app, string mode) { var d = Read().Obj("mode_at_start")?.D ?? new Dictionary<string, object>(); d[app] = mode; Set("mode_at_start", d); }
    }

    /// <summary>What ran, from a file or from an agent: one line each, on this PC only.</summary>
    public static class Activity
    {
        static readonly object Lock = new object(); static string FileName => Path.Combine(Folders.Data, "activity.log");
        public static void Add(string app, string from, string title, string state, int steps)
        {
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Folders.Data); if (File.Exists(FileName) && new FileInfo(FileName).Length > 1024 * 1024) { File.Copy(FileName, FileName + ".old", true); File.Delete(FileName); }
                    File.AppendAllText(FileName, Json.Write(new Dictionary<string, object> { ["at"] = DateTime.Now, ["app"] = app, ["from"] = from, ["title"] = title, ["state"] = state, ["steps"] = (long)steps }) + "\n");
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static List<Args> Last(int n)
        {
            try { return Enumerable.Reverse(File.ReadAllLines(FileName)).Take(n).Select(l => { try { return new Args(Json.ParseObject(l, "A line")); } catch (AgentException) { return null; } }).Where(a => a != null).ToList(); }
            catch (IOException) { return new List<Args>(); }
        }
    }

    /// <summary>The context file: what is open, in words and numbers a chat can use. The folder of the file is left out.</summary>
    public static class ContextFile
    {
        /// <summary>The sections that could not be read, in the words of their tick boxes; an app's side puts "Not read: why" in the place of such a section.</summary>
        public static List<string> NotRead(IHost host, Dictionary<string, object> c) => c["contents"] is Dictionary<string, object> d ? d.Where(x => x.Value is string t && t.StartsWith("Not read: ", StringComparison.Ordinal)).Select(x => host.Sections.FirstOrDefault(y => y.Key == x.Key)?.Words ?? x.Key).ToList() : new List<string>();
        public static Dictionary<string, object> Build(IHost host, Catalogue cat, Args options, RunState s)
        {
            var h = host.Hello(); if (!(h.TryGetValue("document", out var doc) && doc is string)) throw new AgentException($"Open a file in {TaskFile.AppName(host.App)} first.");
            var c = new Dictionary<string, object>
            {
                ["format"] = "bimjacontext", ["version"] = 1L, ["app"] = host.App, ["app_version"] = h.TryGetValue("version", out var v) ? v : null, ["made"] = DateTime.Now, ["document"] = doc, ["document_id"] = h.TryGetValue("document_id", out var id) ? id : null, ["units"] = cat.Units,
            };
            if (!options.Bool("no_actions")) c["how_to_use"] = $"Write a task for this file: JSON with format \"bimjatask\", version 1, app \"{host.App}\", title and steps, named <title>.bimjatask.json. Each step is {{\"id\", \"do\": action, \"with\": {{arguments}}}}; \"$id\" in an argument is the result of an earlier step. Use only the actions listed under actions, with names exactly as they are here. The person opens it with Task Run on the BIMja tab.";
            if (Runner.StateOf(host) is string state) c["file_state"] = state;
            var contents = host.Context(options, s); c["contents"] = contents; if (options.Bool("no_actions")) return c;
            c["items_argument"] = cat.Items; c["actions"] = cat.Actions.Values.Where(x => !(host is IPicky p) || p.Lists(x, contents)).ToDictionary(x => x.Name, x => (object)(options.Bool("short_actions") ? x.About : x.About + (x.In == "family" ? " In a family file (.rfa) only." : "") + (x.Args.Count == 0 ? "" : " Takes: " + string.Join("; ", x.Args.Select(p => p.Name + (p.Required ? " (needed)" : "") + (p.Choices != null ? " [" + string.Join("|", p.Choices) + "]" : "") + (p.About.Length > 0 ? ": " + p.About : ""))))));
            c["not_possible"] = cat.Gaps; return c;
        }
    }
}
