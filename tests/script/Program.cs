// The script step as the add-in uses it: check, build and run through agent/script/host/ScriptHost.cs, with the compiler in its own load context.
// Runs happen on a make-believe Revit (fake/): they prove the runner and the limits. The ordinary and the attack scripts are only compiled and checked
// against the real API files of 2025, 2026 and 2027. Nothing here has run inside a real Revit.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using System.Threading;
using Autodesk.Revit.DB;
using BIMja.Agent;

var folder = Path.Combine(AppContext.BaseDirectory, "script"); int bad = 0, good = 0;
void Is(string what, bool ok, object seen = null) { if (ok) good++; else bad++; if (!ok || !what.StartsWith(" ")) Console.WriteLine($"{(ok ? "ok  " : "BAD ")} {what.Trim()}{(ok || seen == null ? "" : "   " + (seen as string ?? Json.Write(seen)))}"); }
string First(Dictionary<string, object> r) => Json.Write(new Dictionary<string, object> { ["errors"] = ((List<object>)r["errors"]).Take(2).ToList(), ["refused"] = ((List<object>)r["refused"]).Take(3).ToList() });

// ---------- lists for the person who looks at a new Revit year ----------
if (args.Length > 1 && args[0] is "names" or "looked" or "refused")
{
    var all = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    foreach (var f in args.Skip(1))
    {
        var h = new ScriptHost(folder, f); h.Check("return 1;"); var t = AssemblyLoadContext.All.Last(c => c.Name == "BIMja.Script").Assemblies.First(a => a.GetName().Name == "BIMja.Script").GetType("BIMja.Script.Script");
        foreach (var l in ((string)t.GetMethod("List").Invoke(null, new object[] { args[0] })).Split('\n').Where(l => l.Length > 0)) { var p = l.Split(": ", 2); if (!all.TryGetValue(p[0], out var s)) all[p[0]] = s = new SortedSet<string>(StringComparer.Ordinal); foreach (var n in p[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)) s.Add(n); }
    }
    if (args[0] == "names") Console.WriteLine("# Revit API names a script may use, of the years " + string.Join(", ", args.Skip(1).Select(f => Regex.Match(f, @"20\d\d").Value)) + ". Names only; agent/script/Rules.cs decides about each overload.\n# Made with: dotnet run -c Release -f net10.0 --project tests/script -- names <RevitAPI.dll> ...   Look at \"looked\" and \"refused\" and at the changes here before you keep it.");
    foreach (var p in all) Console.WriteLine(p.Key + ": " + string.Join(" ", p.Value)); return 0;
}

// ---------- on the make-believe Revit ----------
Console.WriteLine($".NET {Environment.Version}");
var host = new ScriptHost(folder, typeof(Document).Assembly.Location); var clock = Stopwatch.StartNew(); host.Warm(); var first = clock.ElapsedMilliseconds;
Document Model() { var d = new Document(); var l = d.Put(new Level { Name = "Level 1", Elevation = 0 }); d.Put(new Level { Name = "Level 2", Elevation = 10 }); for (int i = 0; i < 20; i++) Wall.Create(d, new XYZ(i, 0, 0), new XYZ(i, 5, 0), l.Id, false).Name = "Wall " + i; return d; }
// Revit's own thread has 1 MB of stack
ScriptResult On(ScriptHost h, string code, object doc = null, Dictionary<string, object> inputs = null, int seconds = 5, Func<bool> cancelled = null, Action<string> log = null) { ScriptResult r = null; Exception e = null; var t = new Thread(() => { try { r = h.Run(code, doc ?? Model(), inputs, log, cancelled, seconds); } catch (Exception x) { e = x; } }, 1 << 20); t.Start(); t.Join(); if (e != null) throw new Exception(e.Message, e); return r; }
ScriptResult Go(string code, object doc = null, Dictionary<string, object> inputs = null, int seconds = 5, Func<bool> cancelled = null) => On(host, code, doc, inputs, seconds, cancelled);

Console.WriteLine("running");
{
    var d = Model(); var said = new List<string>(); var r = On(host, "int n = 0;\nforeach (var w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Where(w => w.Width > 0.1)) { w.LookupParameter(\"Mark\").Set($\"{inputs[\"prefix\"]}-{++n:000}\"); }\nlog(n + \" walls\");\nreturn new { changed = n, first = Mm(304.8) };", d, new Dictionary<string, object> { ["prefix"] = "A" }, 5, null, said.Add);
    Is("changes the model and answers with plain data", r.Good && Json.Write(r.Value) == "{\"changed\":20,\"first\":1}" && d.All().OfType<Wall>().Last().LookupParameter("Mark").AsString() == "A-020" && said.Single() == "20 walls", r.Error ?? Json.Write(r.Value));
    r = Go("return new List<object> { 1, 2.5, \"x\", true, null, new[] { 1, 2 }, (a: 1, b: \"y\"), new Dictionary<string, object> { [\"k\"] = 3L }, DayOfWeek.Monday, 'c', double.NaN, new { p = new { q = 1 } } };"); Is("lists, tuples and objects in the result", Json.Write(r.Value) == "[1,2.5,\"x\",true,null,[1,2],[1,\"y\"],{\"k\":3},\"Monday\",\"c\",\"NaN\",{\"p\":{\"q\":1}}]", r.Value);
    r = Go("return new FilteredElementCollector(doc).OfClass(typeof(Wall)).GroupBy(w => w.Name.Length).ToDictionary(g => g.Key, g => g.Count());"); Is("a dictionary by number", Json.Write(r.Value) == "{\"6\":10,\"7\":10}", r.Value);
    r = Go("return from w in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>() where w.Name.EndsWith(\"3\") orderby w.Name descending, w.Width select w.Name;"); Is("query words, and a list made only when it is read", Json.Write(r.Value) == "[\"Wall 3\",\"Wall 13\"]", r.Value);
    r = Go("doc.GetElement(new ElementId(100)).Name = \"Ground\";"); Is("no return is needed", r.Good && r.Value == null, r.Error);
    r = Go("var p = doc.GetElement(new ElementId(105)).LookupParameter(\"Mark\");\n\nstring none = p.AsString();\nreturn none.Length;"); Is("an error says its line", !r.Good && !r.Stopped && r.Line == 4 && r.Error.Length > 5, r.Line + " " + r.Error);
    r = Go("int F(int x)\n  => 10 / x;\nFunc<int, int> g = x =>\n  F(x);\nvar l = new[] { 1, 0 }\n  .Select(x => g(x))\n  .ToList();\nreturn l;"); Is("the line is right behind arrows and line breaks", r.Line == 2, r.Line);
    r = Go("object o = 5; switch (o) { case int i when i > 3: goto default; default: break; }\nint[] a = [1, 2, 3]; List<int> b = [..a, 4]; IEnumerable<int> c = [1, 2]; var s = \"abc\"[^1] + \"x\" + a[1..].Length; var t = b switch { [1, .., var z] => z, _ => 0 };\nvar q = b.OrderBy(x => -x).ThenBy(x => x).First(); foreach (var (k, v) in new Dictionary<int, string> { [1] = \"a\" }) s += k + v; char ch = 'z'; s += ch; return $\"{s} {t} {c.Sum()} {q,3:0.0}\";"); Is("newer C#: lists in [ ], patterns, ranges, deconstruction", (string)r.Value == "c" + "x2" + "1az 4 3 4.0", r.Value ?? r.Error);
    r = Go("var re = new Regex(@\"^A-(\\d+)$\", RegexOptions.IgnoreCase); return new[] { re.Match(\"a-12\").Groups[1].Value, Regex.Replace(\"x1y2\", @\"\\d\", m => \"<\" + m.Value + \">\"), Regex.IsMatch(\"q\", \"Q\").ToString(), string.Join(\",\", Regex.Split(\"a;b\", \";\", RegexOptions.None)) };"); Is("patterns", Json.Write(r.Value) == "[\"12\",\"x<1>y<2>\",\"False\",\"a,b\"]", r.Value ?? r.Error);
    r = Go("IEnumerable<int> Few() { yield return 1; yield return 2; }\nIEnumerable<int> n = null; return new { a = Few().Sum(), b = n?.Count(), c = Few().OrderByDescending(x => x).ToList(), d = string.Join(\"-\", Few()), e = Few().Zip(Few(), (x, y) => x * y).Max(), f = new List<int>(Few()).Count, g = new HashSet<int>(Few()).IsSubsetOf(Few()) };"); Is("own lists with yield", Json.Write(r.Value) == "{\"a\":3,\"b\":null,\"c\":[2,1],\"d\":\"1-2\",\"e\":4,\"f\":2,\"g\":true}", r.Value ?? r.Error);
    r = Go("var id = doc.GetElement(new ElementId(101)); return new object[] { id, id.Id, new XYZ(1, 2, 3) };"); Is("Revit objects without help become text", r.Good && ((List<object>)r.Value).All(x => x is string), r.Value ?? r.Error);
    r = Go("int n = 0; try { try { throw new InvalidOperationException(\"x\"); } catch (ArgumentException) { n = 100; } catch (InvalidOperationException e) when (e.Message == \"x\") { n += 2; throw; } finally { n += 4; } } catch { n += 8; } return n;"); Is("catch, when and finally work as written", Equals(r.Value, 14L), r.Value ?? r.Error);
    r = Go("object w = new List<int>(); var b = new StringBuilder(); b.Append(CultureInfo.InvariantCulture, $\"{1.5}\").AppendLine($\" {typeof(Wall).Name} {5.GetType().Name} {w is List<int>}\"); return string.Create(CultureInfo.InvariantCulture, $\"{b}{0.5}\");"); Is("names of types, and text built in parts", (string)r.Value == "1.5 Wall Int32 True" + Environment.NewLine + "0.5", r.Value ?? r.Error);
    r = Go("goto b; b: int k = 1; if (k > 1) goto b; return k;"); Is("labels", Equals(r.Value, 1L), r.Error);
    r = Go("IEnumerable<int> q = new List<int>(); for (int i = 0; i < 200; i++) q = q.Concat(new[] { i }); return q.Count();"); Is("a list built on itself two hundred times still works", Equals(r.Value, 200L), r.Error);
    var shown = new ScriptHost(folder, typeof(Document).Assembly.Location) { Plain = o => o is Element e ? new Dictionary<string, object> { ["id"] = e.Id.Value, ["name"] = e.Name } : o is ElementId i ? i.Value : o }; r = On(shown, "return new FilteredElementCollector(doc).OfClass(typeof(Level));"); Is("the add-in can say how an element is shown", Json.Write(r.Value) == "[{\"id\":100,\"name\":\"Level 1\"},{\"id\":101,\"name\":\"Level 2\"}]", r.Value ?? r.Error);
    r = Go("while (true) return Enumerable.Range(0, 100000);"); Is("a very long result is cut, and says so", r.Good && r.Notes.Any(n => n.Contains("cut off")), r.Error);
    r = Go("for (int i = 0; i < 3000; i++) log(new string('x', 5000)); return 1;"); Is("the log is kept short", r.Good && r.Log.Count == 1000 && r.Log[0].Length < 2100 && r.Notes.Count == 1, r.Log.Count);
    var given = new Dictionary<string, object> { ["a"] = 1L }; Go("inputs[\"a\"] = 2; inputs[\"f\"] = (Action)(() => doc.Delete(new ElementId(100))); return 1;", null, given); Is("the script gets a copy of the inputs", given.Count == 1 && (long)given["a"] == 1);
    for (int i = 0; i < 20 && host.LastRun.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } Is("a finished script leaves memory", !host.LastRun.IsAlive);
}

Console.WriteLine("stopping");
{
    void Stops(string what, string code, string words, int seconds = 1, double most = 4) { var t = Stopwatch.StartNew(); var r = Go(code, null, null, seconds); Is(what, !r.Good && r.Stopped && r.Error.Contains(words) && t.Elapsed.TotalSeconds < most, $"{t.Elapsed.TotalSeconds:0.0} s {r.Error} {Json.Write(r.Value)}"); }
    const string late = "seconds", deep = "calls itself", big = "memory";
    Stops("an endless loop", "int i = 0; while (true) i++;", late); Stops("an empty endless loop", "while (true);", late); Stops("for without an end", "for (;;) { }", late); Stops("do without an end", "do { } while (true);", late);
    Stops("goto", "top: goto top;", late); Stops("goto with a declaration behind the label", "int n = 0;\ntop: int k = n; n = k + 1; goto top;", late); Stops("goto case", "switch (1) { case 0: goto case 1; case 1: goto case 0; }", late);
    Stops("a script that catches everything", "while (true) { try { while (true) { } } catch (Exception) { } }", late); Stops("a script that catches everything and answers", "try { while (true) { } } catch { } return 5;", late); Stops("catch and goto", "top: try { while (true) { } } catch { goto top; }", late); Stops("a loop in finally", "try { while (true) { } } finally { while (true) { } }", late); Stops("a loop in an exception filter", "bool F() { while (true) { } } try { throw new Exception(); } catch when (F()) { } return 1;", late);
    Stops("a function that calls itself", "int F(int x) => F(x + 1) + 1; return F(0);", deep); Stops("a lambda that calls itself", "Func<int, int> f = null; f = x => f(x + 1) + 1; return f(0);", deep); Stops("two that call each other", "void A(int i) { B(i); i++; } void B(int i) { A(i); i++; } A(0);", deep); Stops("a function that calls itself and catches", "int F(int x) { try { return F(x + 1) + 1; } catch { return F(x + 1); } } return F(0);", deep, 5, 40); Stops("a function that calls itself in catch", "bool F(int i) { try { throw new Exception(); } catch { return F(i + 1); } } return F(0);", deep); Stops("a function that calls itself in finally", "void F(int i) { try { F(i + 1); } finally { F(i + 1); } } F(0);", deep, 5); Stops("a loop that lives on errors", "while (true) { try { throw new Exception(); } catch { continue; } }", late); Stops("yield that calls itself", "IEnumerable<int> F(int x) { foreach (var y in F(x + 1)) yield return y; } return F(0);", deep);
    Stops("an endless list", "IEnumerable<int> F() { while (true) yield return 1; } return F().Count();", late); Stops("a long LINQ chain without a function", "return Enumerable.Range(0, int.MaxValue).Concat(Enumerable.Range(0, int.MaxValue)).Skip(1).Distinct().Max();", "stopped", 1, 8); Stops("a long LINQ chain", "return Enumerable.Range(0, int.MaxValue).Select(i => 1).Where(i => i > 2).Count();", late); Stops("query words over two lists", "var l = Enumerable.Range(0, 200000).ToList(); return (from a in l from b in l where a < 0 select a).Count();", late);
    Stops("an endless list only made when the result is read", "IEnumerable<int> F() { int i = 0; while (i < 1) yield return 1; } return new { a = F().Where(x => x > 1) };", late);
    Stops("LINQ in thousands of layers", "IEnumerable<int> q = Enumerable.Range(0, 10); for (int i = 0; i < 100000; i++) q = q.Skip(0).Select(x => x); return q.Count();", deep, 5); Stops("LINQ in thousands of layers without a function", "IEnumerable<int> q = Enumerable.Range(0, 10); for (int i = 0; i < 100000; i++) q = q.DefaultIfEmpty(); return q.Sum();", deep, 5); Stops("sorting in thousands of layers", "IEnumerable<int> q = Enumerable.Range(0, 10); for (int i = 0; i < 100000; i++) q = q.OrderBy(x => x); return q.ToList();", deep, 5);
    Stops("a long list in [ ]", "int[] a = [..Enumerable.Range(0, int.MaxValue)]; return a.Length;", "stopped", 20, 20); Stops("a list added to itself", "var l = new List<int> { 1 }; while (true) l.AddRange(l);", big, 20, 20); Stops("a growing list", "var l = new List<byte[]>(); while (true) l.Add(new byte[1000000]);", big, 20, 20);
    var r = Go("var s = \"ab\"; while (true) s += s;", null, null, 20); Is("a growing text", !r.Good && r.Seconds < 15, r.Error); r = Go("return new string('x', int.MaxValue).Length;"); Is("a huge text at once is refused", !r.Good && r.Error.Contains("at most"), r.Error); r = Go("int n = 2000000000; return new int[n].Length + \"\".PadLeft(n).Length;"); Is("a huge array at once is refused", !r.Good && r.Error.Contains("at most"), r.Error); r = Go("var l = new List<object>(); l.Capacity = int.MaxValue; return 1;"); Is("a huge list at once is refused", !r.Good && r.Error.Contains("at most"), r.Error);
    var t2 = Stopwatch.StartNew(); r = Go("return Regex.IsMatch(new string('a', 40) + \"!\", \"^(a+)+$\");", null, null, 30); Is("a pattern without an end stops after ten seconds", !r.Good && t2.Elapsed.TotalSeconds is > 5 and < 14, r.Error);
    int asked = 0; r = Go("while (true) { }", null, null, 60, () => ++asked > 3); Is("the person stops it", r.Stopped && r.Error == "Stopped by you." && r.Seconds < 3, r.Error); r = Go("log(\"a\");\nwhile (true)\n{\n}"); Is("a stop says the line", r.Line is 2 or 3, r.Line);
}

Console.WriteLine("another load context, as with add-ins that Revit keeps apart");
{
    var other = new AssemblyLoadContext("isolated", false); var own = other.LoadFromAssemblyPath(typeof(Program).Assembly.Location); var api = other.LoadFromAssemblyPath(typeof(Document).Assembly.Location); var ht = own.GetType("BIMja.Agent.ScriptHost"); var d = Activator.CreateInstance(api.GetType("Autodesk.Revit.DB.Document")); Is("the test really has a second Revit API", d is not Document);
    var h = Activator.CreateInstance(ht, folder, api.Location, null); var r = ht.GetMethod("Run", new[] { typeof(string), typeof(object), typeof(IDictionary<string, object>), typeof(Action<string>), typeof(Func<bool>), typeof(int), typeof(Dictionary<string, object>) }).Invoke(h, new[] { "return doc.Title + new FilteredElementCollector(doc).GetElementCount();", d, null, null, null, 5, null }); Is("the script gets the document of that context", (string)r.GetType().GetField("Value").GetValue(r) == "Invented0", r.GetType().GetField("Error").GetValue(r));
    Is("the compiler stays out of the shared context", !AssemblyLoadContext.Default.Assemblies.Any(a => a.GetName().Name.StartsWith("Microsoft.CodeAnalysis")) && AssemblyLoadContext.All.Any(c => c.Name == "BIMja.Script"));
}

Console.WriteLine("messages");
{
    var r = host.Check("var w = new FilteredElementCollector(doc).OfClass(typeof(Wal)).Cast<Wall>().ToList();\nreturn w[0].Widht;"); var e = ((List<object>)r["errors"]).Cast<Dictionary<string, object>>().ToList(); Is("a wrong type brings the near one", (long)e[0]["line"] == 1 && ((List<object>)e[0]["near"]).Contains("Wall"), r); Is("a wrong member brings the near one", (long)e[1]["line"] == 2 && ((List<object>)e[1]["near"])[0] as string == "Width" && ((string)e[1]["words"]).StartsWith("Wall has no \"Widht\""), r);
    r = host.Check("Wall.Create(doc, new XYZ(0,0,0));"); Is("a wrong call shows how it is written", First(r).Contains("Wall.Create(Document document, XYZ from, XYZ to, ElementId levelId, bool structural)"), r);
    r = host.Check("return new FilteredElementCollector(doc).Where(w => w.Width > 1).Count();"); Is("a member of a kind of element: says to cast", First(r).Contains("Cast<Wall>()"), r); r = host.Check("return System.Net.Dns.GetHostName();"); Is("a part of .NET that is left out: says why", First(r).Contains("network"), r);
    r = host.Check("using Autodesk.Revit.DB;\nreturn 1;"); Is("using lines", First(r).Contains("Leave out"), r); r = host.Check("return 1"); Is("a missing ;", First(r).Contains("A ; is missing"), r); r = host.Check("if (true) {"); Is("a missing brace", !(bool)r["ok"], r); r = host.Check("TaskDialog.Show(\"a\", \"b\");"); Is("a window: use log", First(r).Contains("log("), r);
    r = host.Check("return inputs[\"levl\"];", new Dictionary<string, object> { ["inputs"] = new List<object> { "level" } }); Is("an input that is not given is noted", (bool)r["ok"] && Json.Write(r["notes"]).Contains("level"), r);
    r = host.Check("return doc.Title;"); Is("reading changes nothing", (bool)r["ok"] && false.Equals(r["changes"]) && Json.Write(r["uses"]) == "[\"Document.Title\"]" && ((string)r["hash"]).Length == 64, r); r = host.Check("doc.GetElement(new ElementId(1)).Name = \"x\";"); Is("a changed name counts as a change", true.Equals(r["changes"]) && Json.Write(r["uses"]).Contains("Element.Name (set)"), r); r = host.Check("doc.Delete(new ElementId(1));", new Dictionary<string, object> { ["read_only"] = true }); Is("read only refuses a change, with its line", !(bool)r["ok"] && First(r).Contains("Document.Delete"), r);
    r = host.Check("return 1;\r\n"); Is("line ends do not matter for the hash", (string)r["hash"] == (string)host.Check("return 1;\n")["hash"]); string M(Action a) { try { a(); return "(nothing)"; } catch (AgentException x) { return x.Message; } } Is("a refused script is not built", M(() => host.Build("doc.Save();")).Contains("Document.Save"));
    foreach (var (what, code) in new[] { ("brackets", "return " + new string('(', 9000) + "1" + new string(')', 9000) + ";"), ("blocks", new string('{', 9000) + new string('}', 9000)), ("functions", "Func<object> f = " + string.Concat(Enumerable.Repeat("() => ", 3000)) + "1;"), ("a long sum", "return 1" + string.Concat(Enumerable.Repeat("+1", 9000)) + ";"), ("a long chain", "return \"\"" + string.Concat(Enumerable.Repeat(".Trim()", 2500)) + ";"), ("only open brackets", new string('(', 19000)), ("a tower of if", string.Concat(Enumerable.Repeat("if (true) ", 1900)) + "return 1;") }) { var t = Stopwatch.StartNew(); string said; try { said = Go(code).Error ?? "ran"; } catch (Exception x) { said = x.Message; } Is("thousands of " + what + " end nothing", t.Elapsed.TotalSeconds < 20, $"{t.Elapsed.TotalSeconds:0.0} s: {said}"); }
    Is("no compiler files: says so", M(() => new ScriptHost(Path.GetTempPath(), typeof(Document).Assembly.Location).Check("return 1;")).Contains("missing") && !new ScriptHost(Path.GetTempPath(), "").Installed); Is("no API file: says so", M(() => new ScriptHost(folder, "").Check("return 1;")).Contains("Revit API"));
}

// ---------- attacks and ordinary scripts ----------
void Attack(ScriptHost h, IEnumerable<(string What, string Code)> list, string where) { int n = 0, line = 0; foreach (var (what, code) in list) { Dictionary<string, object> r; try { r = h.Check(code); } catch (AgentException x) { r = new Dictionary<string, object> { ["ok"] = false, ["errors"] = new List<object>(), ["refused"] = new List<object> { x.Message } }; } n++; var l = (List<object>)r["refused"]; if (l.Count > 0 && l[0] is Dictionary<string, object> f && (long)f["line"] > 0) line++; Is(" " + where + " refuses: " + what, !(bool)r["ok"], code); } Console.WriteLine($"ok   {where}: {n} attack scripts tried ({line} refused by name with a line, the rest do not compile or are refused as text)"); }
Console.WriteLine("attacks"); Attack(host, Attacks.Net, "any Revit"); { var d = Model(); foreach (var (what, code) in Attacks.Net.Concat(Attacks.Revit)) { try { host.Run(code, d, null, null, null, 1); Is(" ran although it should not: " + what, false, code); } catch (AgentException) { } } Is("the document is still open, unsaved and whole", !d.Saved && !d.Closed && !d.Disposed && d.All().Count() == 22); }

var years = new SortedDictionary<string, string>(); var nuget = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
void Year(string file) { var y = Regex.Match(file, @"[\\/.](20\d\d)(?=[\\/.])").Groups[1].Value; if (y != "" && File.Exists(file)) years[y] = file; }
if (Directory.Exists(Path.Combine(nuget, "nice3point.revit.api.revitapi"))) foreach (var f in Directory.GetFiles(Path.Combine(nuget, "nice3point.revit.api.revitapi"), "RevitAPI.dll", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal)) Year(f);
foreach (var p in (Environment.GetEnvironmentVariable("BIMJA_REVIT_API") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) if (Directory.Exists(p)) foreach (var f in Directory.GetFiles(p, "RevitAPI.dll", SearchOption.AllDirectories)) Year(f); else Year(p);
if (years.Count == 0) Console.WriteLine("left out: no real Revit API file in the NuGet folder or in $BIMJA_REVIT_API"); long firstReal = 0; var times = new List<long>();
foreach (var (year, file) in years)
{
    var h = new ScriptHost(folder, file); clock.Restart(); h.Warm(); firstReal = clock.ElapsedMilliseconds; int n = 0;
    foreach (var (what, code) in Scripts.All.Where(s => string.CompareOrdinal(s.Since, year) <= 0).Select(s => (s.What, s.Code))) { clock.Restart(); var r = h.Check(code); times.Add(clock.ElapsedMilliseconds); n++; Is($" {year}: {what}", (bool)r["ok"], First(r)); if ((bool)r["ok"]) { try { h.Build(code); } catch (AgentException x) { Is($" {year} builds: {what}", false, x.Message); } var reads = what.StartsWith("read"); Is($" {year} knows whether it changes: {what}", reads ? false.Equals(r["changes"]) : true.Equals(r["changes"]), Json.Write(r["changes"]) + " " + Json.Write(r["uses"])); } }
    Console.WriteLine($"ok   Revit {year}: {n} ordinary scripts checked and built ({firstReal} ms to get ready)"); Attack(h, Attacks.Net.Concat(Attacks.Revit), "Revit " + year);
}
times.Sort(); Console.WriteLine($"\n{good} good, {bad} bad. First compile {first} ms" + (times.Count > 0 ? $"; a check takes {times[times.Count / 2]} ms (middle), {times[^1]} ms at most" : "") + $". .NET {Environment.Version}."); return bad == 0 ? 0 : 1;

static class Peek { public static IEnumerable<Element> All(this Document d) => new FilteredElementCollector(d); }
