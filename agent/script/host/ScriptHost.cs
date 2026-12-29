// Runs a checked script inside the app. Compiled into the add-in; it never mentions the compiler, which lives in a load context of its own
// ("BIMja.Script") so it cannot meet the copy another add-in brings. Only text, bytes and framework types cross over.
// Prepare (check and compile) belongs on a background thread; Run belongs on the app's own thread, inside the task's undo step.
// A script is not in a sandbox. The person who read it and pressed Run is the real check; what is here stops mistakes and known dangers.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace BIMja.Agent
{
    public sealed class ScriptResult
    {
        public bool Good, Stopped; public double Seconds; public List<string> Log = new List<string>(), Notes = new List<string>();
        /// <summary>Text, numbers, lists and dictionaries only.</summary>
        public object Value;
        /// <summary>What went wrong, and the line of the script it came from (0 when not known).</summary>
        public string Error; public int Line;
    }

    public sealed class ScriptHost
    {
        public const int DefaultSeconds = 60, MaxSeconds = 600; const int MaxLog = 1000, MaxLine = 2000, MaxItems = 20000;
        static readonly string[] Files = { "BIMja.Script.dll", "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" };
        readonly string folder, api, allow; readonly object gate = new object(); MethodInfo check, build, use;

        /// <summary>How the app shows its own objects in a result (a Revit element as id and name); null for "as it is".</summary>
        public Func<object, object> Plain;

        /// <summary>folder: where the three compiler files are. revitApi: typeof(Element).Assembly.Location. allowText: an allowed list to use in place of the built-in one.</summary>
        public ScriptHost(string folder, string revitApi, string allowText = null) { this.folder = folder; api = revitApi; allow = allowText; }

        public bool Installed => Files.All(f => File.Exists(Path.Combine(folder, f)));

        sealed class Own : AssemblyLoadContext
        {
            readonly string folder; public Own(string f) : base("BIMja.Script", false) { folder = f; }
            protected override Assembly Load(AssemblyName n) { var f = Path.Combine(folder, n.Name + ".dll"); return (n.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) || n.Name == "BIMja.Script") && File.Exists(f) ? LoadFromAssemblyPath(f) : null; }
        }

        void Start()
        {
            lock (gate)
            {
                if (use != null) return; var gone = Files.Where(f => !File.Exists(Path.Combine(folder, f))).ToList();
                if (gone.Count > 0) throw new AgentException($"Scripts are not available: {string.Join(" and ", gone)} {(gone.Count == 1 ? "is" : "are")} missing from {folder}. Run the BIMja installer again.");
                if (string.IsNullOrEmpty(api) || !File.Exists(api)) throw new AgentException("Scripts are not available: the file of the Revit API was not found.");
                MethodInfo M(Type t, string n) => t.GetMethod(n, BindingFlags.Public | BindingFlags.Static) ?? throw new AgentException("Scripts are not available: BIMja.Script.dll does not belong to this version. Run the BIMja installer again.");
                try { var t = new Own(folder).LoadFromAssemblyPath(Path.Combine(Path.GetFullPath(folder), Files[0])).GetType("BIMja.Script.Script", true); check = M(t, "Check"); build = M(t, "Build"); var u = M(t, "Use"); Call(u, References(api), allow); use = u; }
                catch (Exception e) when (e is IOException || e is BadImageFormatException || e is TypeLoadException) { throw new AgentException("Scripts are not available: the compiler could not be loaded (" + e.Message + ")"); }
            }
        }
        // an AgentException of the other context is a stranger here: carry its words over
        static object Call(MethodInfo m, params object[] a) { try { return m.Invoke(null, BindingFlags.DoNotWrapExceptions, null, a, null); } catch (Exception e) when (e.GetType().FullName == typeof(AgentException).FullName && !(e is AgentException)) { throw new AgentException(e.Message); } }

        // Small on purpose: what is not given to the compiler does not exist for a script.
        static readonly HashSet<string> Wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "System.Private.CoreLib", "System.Runtime", "System.Runtime.Extensions", "System.Collections", "System.Linq", "System.Text.RegularExpressions", "System.ObjectModel", "System.Memory", "System.Private.Uri", "System.Drawing.Primitives", "System.Drawing.Common", "netstandard", "mscorlib" };
        public static string[] References(string revitApi)
        {
            var all = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string; var own = Path.GetDirectoryName(typeof(object).Assembly.Location); // Revit starts .NET itself; the list is there too, and the folder is the way out if not
            var files = !string.IsNullOrEmpty(all) ? all.Split(Path.PathSeparator) : Directory.GetFiles(own, "*.dll"); return files.Where(f => Wanted.Contains(Path.GetFileNameWithoutExtension(f)) && File.Exists(f)).GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Append(revitApi).ToArray();
        }

        /// <summary>Loads the compiler and compiles a line, so the first real check is quick. On a background thread; says nothing when it fails.</summary>
        public void Warm() { try { Build("return new FilteredElementCollector(doc).OfClass(typeof(Element)).Where(e => e.Name != \"\").Count();"); } catch (Exception) { } }

        /// <summary>{ ok, errors, refused, notes, uses, changes, lines, hash }. options: read_only (true refuses changes), inputs (list of names).</summary>
        public Dictionary<string, object> Check(string code, Dictionary<string, object> options = null) { Start(); return Json.ParseObject((string)Call(check, code, options == null ? null : Json.Write(options)), "The check"); }
        /// <summary>The compiled script, for Run. Throws with the first problem when the script does not pass.</summary>
        public byte[] Build(string code, Dictionary<string, object> options = null) { Start(); return (byte[])Call(build, code, options == null ? null : Json.Write(options)); }

        public ScriptResult Run(string code, object doc, IDictionary<string, object> inputs = null, Action<string> log = null, Func<bool> cancelled = null, int seconds = DefaultSeconds, Dictionary<string, object> options = null) => Run(Build(code, options), doc, inputs, log, cancelled, seconds);

        /// <summary>Runs a built script on the calling thread. Never throws for what the script does: see ScriptResult.</summary>
        public ScriptResult Run(byte[] built, object doc, IDictionary<string, object> inputs = null, Action<string> log = null, Func<bool> cancelled = null, int seconds = DefaultSeconds)
        {
            var r = new ScriptResult(); var w = Go(built, doc, inputs, log, cancelled, Math.Min(Math.Max(seconds, 1), MaxSeconds), r);
            LastRun = w; return r;
        }
        /// <summary>For tests: whether the last script has left memory.</summary>
        public WeakReference LastRun { get; private set; }

        // The script asks for "RevitAPI": answer with the very one the document comes from, wherever that was loaded.
        sealed class Once : AssemblyLoadContext { readonly Assembly api; public Once(Assembly a) : base("BIMja script run", true) { api = a; } protected override Assembly Load(AssemblyName n) => api != null && n.Name == api.GetName().Name ? api : null; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Go(byte[] built, object doc, IDictionary<string, object> inputs, Action<string> log, Func<bool> cancelled, int seconds, ScriptResult r)
        {
            var c = new Once(doc?.GetType().Assembly); var watch = new Watch(cancelled, seconds); var time = Stopwatch.StartNew(); int lost = 0;
            void Log(string s) { watch.Tick(); s = s ?? ""; if (s.Length > MaxLine) s = s.Substring(0, MaxLine) + "..."; if (r.Log.Count >= MaxLog) { lost++; return; } r.Log.Add(s); log?.Invoke(s); }
            try
            {
                var a = c.LoadFromStream(new MemoryStream(built)); var g = a.GetType("__bimja_guard", true); g.GetField("Hook").SetValue(null, (Action)watch.Tick); g.GetField("Live").SetValue(null, (Func<bool>)watch.Live); var run = a.GetType("BimjaScript", true).GetMethod("Run");
                try
                {
                    // the result is read while the guard still watches: a list may only be made when somebody goes through it
                    var given = inputs == null ? new Dictionary<string, object>() : new Dictionary<string, object>(inputs); var v = run.Invoke(null, BindingFlags.DoNotWrapExceptions, null, new object[] { doc, given, (Action<string>)Log }, null); var left = MaxItems; r.Value = Flat(v, a, 0, ref left, r.Notes); watch.Check(); r.Good = true;
                }
                catch (Exception e) when (!(e is ScriptHost.Stop)) { if (watch.Why == null) { r.Error = Runner.Plain(e); if (r.Error.Length > 2000) r.Error = r.Error.Substring(0, 2000) + "..."; r.Line = Where(e); } }
                catch (Stop) { }
                if (watch.Why != null) { r.Good = false; r.Stopped = true; r.Value = null; r.Error = watch.Why; r.Line = watch.At; if (watch.Times > 1) r.Notes.Add("The script went on after it was told to stop, and was stopped again."); }
                if (lost > 0) r.Notes.Add($"{lost} more log lines were left out.");
            }
            finally { watch.End(); r.Seconds = Math.Round(time.Elapsed.TotalSeconds, 3); c.Unload(); }
            return new WeakReference(c);
        }

        static int Where(Exception e) { for (; e != null; e = e.InnerException) { var f = new StackTrace(e, true).GetFrames()?.FirstOrDefault(x => x.GetFileName() == "script"); if (f != null) return f.GetFileLineNumber(); } return 0; }

        internal sealed class Stop : Exception { public Stop(string m) : base(m) { } }

        /// <summary>What the guard inside the script asks at every turn. Once it has said stop it says so every time, also to a script that catches errors.</summary>
        sealed class Watch
        {
            const long Room = 256 * 1024, Most = 2L << 30; readonly long top = Here(), end, bytes = GC.GetAllocatedBytesForCurrentThread(); readonly int seconds; readonly Func<bool> cancelled; long asked; bool over; public string Why; public int Times, At;
            public Watch(Func<bool> c, int s) { cancelled = c; seconds = s; end = Environment.TickCount64 + s * 1000L; }
            [MethodImpl(MethodImplOptions.NoInlining)] static long Here() { byte b = 0; return (long)Unsafe.ByteOffset(ref Unsafe.NullRef<byte>(), ref b); }
            public void Tick()
            {
                if (Why != null || over) Say(null); var now = Environment.TickCount64;
                if (now > end) Say($"The script was stopped after {seconds} seconds. Do less in one step, or give it a longer limit.");
                if (Math.Abs(top - Here()) > Room) Say("The script was stopped: a function calls itself without an end, or a list is built on top of itself too many times. Use a List<> and add to it.");
                if (GC.GetAllocatedBytesForCurrentThread() - bytes > Most) Say("The script was stopped: it used more than 2 GB of memory. Go through the elements in smaller parts.");
                if (cancelled != null && now - asked > 100) { asked = now; if (cancelled()) Say("Stopped by you."); }
            }
            public bool Live() => Why == null && !over;
            public void Check() { if (Why != null) throw new Stop(Why); }
            void Say(string why) { Times++; if (over) throw new Stop("The script has ended."); if (Why == null) { Why = why; At = new StackTrace(true).GetFrames().FirstOrDefault(f => f.GetFileName() == "script")?.GetFileLineNumber() ?? 0; } throw new Stop(Why); }
            /// <summary>Whatever the script left behind somewhere can never do anything again.</summary>
            public void End() { over = true; }
        }

        // ---------- the result as plain data ----------
        object Flat(object v, Assembly script, int deep, ref int left, List<string> notes)
        {
            if (v == null || v is string || v is bool) return v is string s && s.Length > 200000 ? s.Substring(0, 200000) + "..." : v; if (deep > 12) return "..."; if (left-- <= 0) { if (left == -1) notes.Add($"The result was cut off after {MaxItems} values."); return "..."; }
            switch (v)
            {
                case double d: return double.IsFinite(d) ? d : (object)d.ToString(System.Globalization.CultureInfo.InvariantCulture); case float f: return Flat((double)f, script, deep, ref left, notes); case decimal m: return (double)m;
                case sbyte or byte or short or ushort or int or uint or long: return Convert.ToInt64(v); case ulong or char or Guid or Enum or TimeSpan or Version or DateOnly or TimeOnly: return v.ToString(); case DateTime t: return t.ToString("yyyy-MM-ddTHH:mm:ss"); case DateTimeOffset o: return o.ToString("yyyy-MM-ddTHH:mm:sszzz"); case Delegate: return "(a function)"; case Type y: return y.Name;
                case IDictionary d: { var r = new Dictionary<string, object>(); foreach (DictionaryEntry e in d) { r[Key(e.Key, script, deep, ref left, notes)] = Flat(e.Value, script, deep + 1, ref left, notes); if (left < 0) break; } return r; }
                case ITuple t: { var r = new List<object>(); for (int i = 0; i < t.Length; i++) r.Add(Flat(t[i], script, deep + 1, ref left, notes)); return r; }
            }
            var own = v.GetType(); if (own.Assembly == script && own.Name.Contains("AnonymousType")) { var r = new Dictionary<string, object>(); foreach (var p in own.GetProperties()) r[p.Name] = Flat(p.GetValue(v), script, deep + 1, ref left, notes); return r; }
            if (own.IsGenericType && own.GetGenericTypeDefinition() == typeof(KeyValuePair<,>)) return new Dictionary<string, object> { ["key"] = Flat(own.GetProperty("Key").GetValue(v), script, deep + 1, ref left, notes), ["value"] = Flat(own.GetProperty("Value").GetValue(v), script, deep + 1, ref left, notes) };
            if (Plain != null) { var p = Plain(v); if (!ReferenceEquals(p, v)) return p is IEnumerable && !(p is string) || p == null ? Same(p) : Flat(p, script, deep + 1, ref left, notes); }
            if (v is IEnumerable l) { var r = new List<object>(); var key = own.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IGrouping<,>)); foreach (var x in l) { r.Add(Flat(x, script, deep + 1, ref left, notes)); if (left < 0) break; } return key == null ? (object)r : new Dictionary<string, object> { ["key"] = Flat(key.GetProperty("Key").GetValue(v), script, deep + 1, ref left, notes), ["items"] = r }; }
            return v.ToString();
        }
        static object Same(object p) => p;
        string Key(object k, Assembly script, int deep, ref int left, List<string> notes) { var f = Flat(k, script, deep + 1, ref left, notes); return f as string ?? (f is IEnumerable || f == null ? Json.Write(f) : Convert.ToString(f, System.Globalization.CultureInfo.InvariantCulture)); }
    }
}
