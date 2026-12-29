using System.Reflection;
using System.Collections.Immutable;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Scan every public type in Autodesk.Revit.DB* of each Revit version's reference assembly: static and instance methods,
// constructors and properties (get/set), with parameter names and types. Members are merged across versions with the
// list of versions that have them.
// `--full <out file> [packages folder]` is another job: see Full, at the end of this file.
if (args.Length > 0 && (args[0] == "--full" || args[0] == "--help")) { Environment.ExitCode = Full.Run(args); return; }
var output = args.Length > 0 ? args[0] : "api-catalogue.json";
var nuget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "nice3point.revit.api.revitapi");
var dotnetRoot = Path.GetDirectoryName(Path.GetDirectoryName(typeof(object).Assembly.Location)); // .../shared/Microsoft.NETCore.App
var types = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
var versionsSeen = new List<int>();

foreach (var dir in Directory.GetDirectories(nuget).OrderBy(d => d))
{
    var dll = Directory.GetFiles(dir, "RevitAPI.dll", SearchOption.AllDirectories).FirstOrDefault(); if (dll == null) continue;
    int ver = int.Parse(Path.GetFileName(dir).Split('.')[0]); versionsSeen.Add(ver);
    var tfm = Path.GetFileName(Path.GetDirectoryName(dll)); // net8.0-windows7.0 / net10.0-windows7.0
    var major = tfm.StartsWith("net10") ? "10." : "8.";
    var fw = Directory.GetDirectories(dotnetRoot).Where(d => Path.GetFileName(d).StartsWith(major)).OrderBy(d => d).LastOrDefault()
             ?? Path.GetDirectoryName(typeof(object).Assembly.Location);
    var paths = Directory.GetFiles(fw, "*.dll").Append(dll).ToList();
    using var mlc = new MetadataLoadContext(new PathAssemblyResolver(paths));
    var asm = mlc.LoadFromAssemblyPath(dll);
    Type[] all; try { all = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types.Where(t => t != null).ToArray(); }
    int n = 0;
    foreach (var t in all)
    {
        if (!t.IsPublic && !t.IsNestedPublic) continue;
        if (t.Namespace == null || !t.Namespace.StartsWith("Autodesk.Revit.DB") && !t.Namespace.StartsWith("Autodesk.Revit.Creation")) continue;
        var key = Short(t);
        if (!types.TryGetValue(key, out var to))
        {
            to = new JsonObject { ["ns"] = t.Namespace.Replace("Autodesk.Revit.", ""), ["kind"] = t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : "class", ["members"] = new JsonObject() };
            try { if (t.BaseType != null && t.BaseType.Namespace?.StartsWith("Autodesk") == true) to["base"] = Short(t.BaseType); } catch { }
            types[key] = to;
        }
        var members = (JsonObject)to["members"];
        void Add(string sig, Func<JsonObject> make)
        {
            if (members[sig] is JsonObject m) { ((JsonArray)m["v"]).Add(ver); return; }
            var o = make(); o["v"] = new JsonArray(ver); members[sig] = o; n++;
        }
        if (t.IsEnum)
        {
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Static)) Add(f.Name, () => new JsonObject { ["k"] = "value" });
            continue;
        }
        const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var c in Safe(() => t.GetConstructors(BindingFlags.Public | BindingFlags.Instance)))
        {
            var ps = Params(() => c.GetParameters()); if (ps == null) continue;
            Add($"ctor({string.Join(",", ps.Select(p => p[1]))})", () => new JsonObject { ["k"] = "ctor", ["p"] = Json(ps) });
        }
        foreach (var m in Safe(() => t.GetMethods(F)))
        {
            if (m.IsSpecialName || m.IsGenericMethodDefinition) continue;
            if (IsObsolete(m)) continue;
            var ps = Params(() => m.GetParameters()); if (ps == null) continue;
            string ret; try { ret = Name(m.ReturnType); } catch { ret = "?"; }
            Add($"{m.Name}({string.Join(",", ps.Select(p => p[1]))})", () => new JsonObject { ["k"] = m.IsStatic ? "static" : "method", ["m"] = m.Name, ["p"] = Json(ps), ["r"] = ret });
        }
        foreach (var p in Safe(() => t.GetProperties(F)))
        {
            try { if (p.GetIndexParameters().Length > 0 || IsObsolete(p)) continue; } catch { continue; }
            string pt; try { pt = Name(p.PropertyType); } catch { pt = "?"; }
            var get = p.GetMethod?.IsPublic == true; var set = p.SetMethod?.IsPublic == true;
            bool st; try { st = (p.GetMethod ?? p.SetMethod).IsStatic; } catch { continue; }
            Add(p.Name, () => new JsonObject { ["k"] = "prop", ["m"] = p.Name, ["r"] = pt, ["get"] = get, ["set"] = set, ["static"] = st });
        }
    }
    Console.Error.WriteLine($"Revit {ver}: {all.Length} types, {n} new members");
}

// collapse "all versions" to nothing to keep the file small
foreach (var to in types.Values) foreach (var kv in (JsonObject)to["members"]) { var v = (JsonArray)kv.Value["v"]; if (v.Count == versionsSeen.Count) ((JsonObject)kv.Value).Remove("v"); }
var root = new JsonObject { ["versions"] = new JsonArray(versionsSeen.Select(v => (JsonNode)v).ToArray()), ["generated_by"] = "revit/BIMja.ApiScan from RevitAPI.dll reference assemblies", ["types"] = new JsonObject() };
foreach (var kv in types) if (((JsonObject)kv.Value["members"]).Count > 0) ((JsonObject)root["types"])[kv.Key] = kv.Value;
var json = root.ToJsonString();
// a .js output is an ES module so browsers (lazy chunk) and Node load it the same way
File.WriteAllText(output, output.EndsWith(".js") ? "// Generated by revit/BIMja.ApiScan from Revit's API reference assemblies. Do not edit.\nexport default " + json + ";\n" : json);
var count = ((JsonObject)root["types"]).Sum(kv => ((JsonObject)kv.Value["members"]).Count);
Console.Error.WriteLine($"wrote {output}: {((JsonObject)root["types"]).Count} types, {count} members, {new FileInfo(output).Length / 1024} KB");

static string Short(Type t) { var ns = t.Namespace ?? ""; var pre = ns == "Autodesk.Revit.DB" ? "" : ns.Replace("Autodesk.Revit.DB.", "").Replace("Autodesk.Revit.", "") + "."; return pre + (t.IsNested ? Short(t.DeclaringType).Split('.').Last() + "+" : "") + t.Name; }
static string Name(Type t)
{
    if (t.IsByRef) return Name(t.GetElementType()) + "&";
    if (t.IsArray) return Name(t.GetElementType()) + "[]";
    if (t.IsGenericType) return t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Name)) + ">";
    if (t.Namespace != null && t.Namespace.StartsWith("Autodesk.Revit")) return Short(t);
    return t.Name switch { "Double" => "double", "Int32" => "int", "Int64" => "long", "Boolean" => "bool", "String" => "string", "Void" => "void", _ => t.Name };
}
static List<string[]> Params(Func<ParameterInfo[]> get) { try { return get().Select(p => new[] { p.Name, Name(p.ParameterType) + (p.IsOut ? "!out" : "") }).ToList(); } catch { return null; } }
static JsonArray Json(List<string[]> ps) => new JsonArray(ps.Select(p => (JsonNode)new JsonArray(p[0], p[1])).ToArray());
static bool IsObsolete(MemberInfo m) { try { return m.GetCustomAttributesData().Any(a => a.AttributeType.Name == "ObsoleteAttribute"); } catch { return false; } }
static T[] Safe<T>(Func<T[]> f) { try { return f(); } catch { return Array.Empty<T>(); } }

/// <summary>
/// The whole public API as text, one line per member, read from every stable update of Revit 2025, 2026 and 2027. It reads the assemblies'
/// metadata tables only (System.Reflection.Metadata), so nothing has to be resolved: WPF types in RevitAPIUI keep their names on any system.
/// Autodesk's XML documentation is never opened.
/// </summary>
static class Full
{
    const string Usage = """
        dotnet run --project revit/BIMja.ApiScan -c Release -- src/revit/api-catalogue.js
            the route catalogue of the add-in (RevitAPI.dll of the versions in the usual NuGet folder)
        dotnet run --project revit/BIMja.ApiScan -c Release -- --full agent/plugin/skills/revit/knowledge/api.txt [packages folder]
            the whole public API of RevitAPI.dll and RevitAPIUI.dll, with the update each member came or went

        --full needs each stable update of 2025, 2026 and 2027 side by side. What the packages folder lacks is downloaded from nuget.org into it
        (Nice3point.Revit.Api.RevitAPI and .RevitAPIUI, about 800 MB on disk; only the two DLLs of each build are kept). Without a folder it uses
        bimja-revit-refs in the temporary folder. Do not point it at ~/.nuget/packages: the first command reads every version it finds there.
        Own layout: <folder>/<package id in lower case>/<version>/.../RevitAPI.dll
        """;
    static readonly string[] Packages = { "nice3point.revit.api.revitapi", "nice3point.revit.api.revitapiui" };
    static readonly string[] Dlls = { "RevitAPI.dll", "RevitAPIUI.dll" };

    sealed class Entry { public string Text; public uint In, Old; public int Order; public SortedSet<string> Hints = new(StringComparer.Ordinal); }
    sealed class TypeEntry { public string Name, Head; public uint In, Old; public SortedSet<string> Hints = new(StringComparer.Ordinal); public Dictionary<string, Entry> Heads = new(), Members = new(); }

    public static int Run(string[] args)
    {
        if (args[0] == "--help" || args.Length < 2) { Console.Error.WriteLine(Usage); return args[0] == "--help" ? 0 : 1; }
        var folder = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "bimja-revit-refs");
        var builds = Fetch(folder).GetAwaiter().GetResult();
        if (builds.Count > 32) throw new InvalidOperationException("more than 32 builds: widen the masks");
        var read = new List<Dictionary<string, Raw>>[builds.Count];
        Parallel.For(0, builds.Count, i => read[i] = Packages.Select((p, k) => Read(Dll(folder, p, builds[i], Dlls[k]))).ToList());

        var types = new SortedDictionary<string, TypeEntry>(StringComparer.Ordinal);
        for (int i = 0; i < builds.Count; i++)
            foreach (var (name, raw) in read[i].SelectMany(d => d))
            {
                uint bit = 1u << i;
                if (!types.TryGetValue(name, out var t)) types[name] = t = new TypeEntry { Name = name };
                t.In |= bit; t.Head = raw.Head; if (raw.Old != null) { t.Old |= bit; t.Hints.UnionWith(Names(raw.Old)); }
                foreach (var m in raw.Members)
                {
                    if (!t.Members.TryGetValue(m.Key, out var e)) t.Members[m.Key] = e = new Entry { Order = t.Members.Count };
                    e.Text = m.Text; e.In |= bit; if (m.Old != null) { e.Old |= bit; e.Hints.UnionWith(Names(m.Old)); }
                }
            }

        // what a hint may name: types, and members of any type with those of its bases
        var known = types.Keys.Select(Last_).ToHashSet(StringComparer.Ordinal); var own = types.Values.GroupBy(t => Last_(t.Name)).ToDictionary(g => g.Key, g => g.SelectMany(t => t.Members.Values).Select(m => MemberName(m.Text)).ToHashSet(StringComparer.Ordinal));
        var bases = types.Values.GroupBy(t => Last_(t.Name)).ToDictionary(g => g.Key, g => { var h = g.First().Head; return h.StartsWith(" : ") ? Last_(h[3..].Split("  ")[0].Split(", ")[0]) : ""; });
        string Declares(string type, string member) { for (int n = 0; n < 20 && own.TryGetValue(type, out var m); n++, type = bases[type]) if (m.Contains(member)) return type; return null; }
        uint all = builds.Count == 32 ? uint.MaxValue : (1u << builds.Count) - 1;
        string Tail(uint has, uint old, uint whole, IEnumerable<string> hints, string self, string type)
        {
            var s = ""; if (has != whole) s += " @" + Ranges(has, builds);
            if (old != 0) { s += (s == "" ? " @" : "; ") + "obsolete" + (old == has ? "" : " " + Ranges(old, builds)); var to = Keep(hints, self, type, known, Declares); if (to.Count > 0) s += " -> " + string.Join(", ", to); }
            return s;
        }

        var o = new StringBuilder(); int members = 0;
        o.Append($"""
            Revit API, all public types and members of Autodesk.Revit.* in RevitAPI.dll and RevitAPIUI.dll, as names and signatures.
            Made by revit/BIMja.ApiScan --full from the public metadata of the reference assemblies. No text of Autodesk's documentation is in here. Do not edit.
            Versions read: {string.Join(", ", builds)}. A name that is not in this file is not public in any of them.
            Names: "Autodesk.Revit." is left out in front of types, and in signatures "Autodesk.Revit.DB." too: Wall is Autodesk.Revit.DB.Wall, Creation.Document is Autodesk.Revit.Creation.Document.
            # type : base, interfaces  kind     c constructor   m method   s static method   p property   sp static property   i property with an index   e event   f field   o operator   v enum values
            @ at the end: @2026+ there from 2026.0 on; @2025.2+ from update 2025.2 on and in all later ones; @2025.4.41+ from that build of 2025.4 on; @to 2025 gone after 2025; no @ there in every version read.
            @obsolete 2026+ -> X: marked obsolete from 2026 on, and the marking names X. Members that a type inherits stand at its base.
            Properties with an index: Parameter[...] in Python; in C# write what stands after "C#".


            """.Replace("\r", ""));
        foreach (var t in types.Values)
        {
            o.Append("# ").Append(t.Name).Append(t.Head).Append(Tail(t.In, t.Old, all, t.Hints, Last_(t.Name), "")).Append('\n');
            var short_ = Last_(t.Name);
            if (t.Members.Values.Any(m => m.Text.StartsWith("v ")))
                foreach (var g in t.Members.Values.Where(m => m.Text.StartsWith("v ")).GroupBy(m => Tail(m.In, m.Old, t.In, m.Hints, m.Text[2..], short_)).OrderBy(g => g.Key != ""))
                    foreach (var row in g.OrderBy(m => m.Text, StringComparer.Ordinal).Chunk(12)) { o.Append("v ").Append(string.Join(' ', row.Select(m => m.Text[2..]))).Append(g.Key).Append('\n'); members += row.Length; }
            foreach (var m in t.Members.Values.Where(m => !m.Text.StartsWith("v ")).OrderBy(m => Rank(m.Text)).ThenBy(m => MemberName(m.Text) ?? "", StringComparer.Ordinal).ThenBy(m => m.Text.Length).ThenBy(m => m.Text, StringComparer.Ordinal))
            { o.Append(m.Text).Append(Tail(m.In, m.Old, t.In, m.Hints, MemberName(m.Text), short_)).Append('\n'); members++; }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))); File.WriteAllText(args[1], o.ToString(), new UTF8Encoding(false));
        Console.Error.WriteLine($"wrote {args[1]}: {types.Count} types, {members} members, {new FileInfo(args[1]).Length / 1024} KB, from {builds.Count} builds");
        return 0;
    }

    static int Rank(string s) => "c s m p sp i e f o".Split(' ').ToList().IndexOf(s.Split(' ')[0]);
    static string MemberName(string s) { var k = s.IndexOf(' '); if (k < 0) return null; var r = s[(k + 1)..]; var e = r.IndexOfAny(new[] { '(', '[', '<', ' ' }); return e < 0 ? r : r[..e]; }
    static string Dll(string folder, string package, string version, string dll) { var d = Path.Combine(folder, package, version); return Directory.Exists(d) ? Directory.GetFiles(d, dll, SearchOption.AllDirectories).FirstOrDefault() : null; }

    static async Task<List<string>> Fetch(string folder)
    {
        using var http = new HttpClient(); var lists = new List<string[]>();
        foreach (var p in Packages)
        {
            string[] versions;
            try { versions = JsonNode.Parse(await http.GetStringAsync($"https://api.nuget.org/v3-flatcontainer/{p}/index.json"))["versions"].AsArray().Select(v => (string)v).ToArray(); }
            catch (HttpRequestException e) { Console.Error.WriteLine($"nuget.org was not reached ({e.Message}): only what is in {folder} is read"); versions = Directory.GetDirectories(Path.Combine(folder, p)).Select(Path.GetFileName).ToArray(); }
            lists.Add(versions);
        }
        var want = lists[0].Intersect(lists[1]).Where(v => !v.Contains('-') && v.Split('.')[0] is ("2025" or "2026" or "2027")).OrderBy(v => Version.Parse(v)).ToList();
        await Parallel.ForEachAsync(want.SelectMany(v => Packages.Select((p, k) => (v, p, dll: Dlls[k]))), new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (x, stop) =>
        {
            if (Dll(folder, x.p, x.v, x.dll) != null) return;
            Console.Error.WriteLine($"downloading {x.p} {x.v}");
            using var zip = new ZipArchive(new MemoryStream(await http.GetByteArrayAsync($"https://api.nuget.org/v3-flatcontainer/{x.p}/{x.v}/{x.p}.{x.v}.nupkg", stop)));
            var e = zip.Entries.First(e => e.Name == x.dll); var dir = Path.Combine(folder, x.p, x.v); Directory.CreateDirectory(dir); e.ExtractToFile(Path.Combine(dir, x.dll), true);
        });
        return want;
    }

    static string Last_(string n) => n[(n.LastIndexOf('.') + 1)..];

    /// <summary>`2026+`, `2025.2+`, `2025.4.41+`, `to 2025`, `2025.2 to 2026.3`: a year stands for its first build at a start and its last at an end, an update (2025.4) likewise.</summary>
    static string Ranges(uint has, List<string> builds)
    {
        string Year(int i) => i < 0 || i >= builds.Count ? "" : builds[i][..4]; string Update(int i) => i < 0 || i >= builds.Count ? "" : string.Join('.', builds[i].Split('.').Take(2));
        var parts = new List<string>();
        for (int i = 0; i < builds.Count; i++)
        {
            if ((has >> i & 1) == 0) continue; int a = i; while (i + 1 < builds.Count && (has >> (i + 1) & 1) == 1) i++;
            string from = Year(a - 1) != Year(a) ? Year(a) : Update(a - 1) != Update(a) ? Update(a) : builds[a], to = Year(i + 1) != Year(i) ? Year(i) : Update(i + 1) != Update(i) ? Update(i) : builds[i];
            // "2025.2 to 2025" would read as its end being before its start
            if (from != to && from.StartsWith(to)) to = Update(i); if (from != to && to.StartsWith(from) && a != i) from = Update(a);
            if (i == builds.Count - 1) parts.Add(from + "+"); else if (a == 0) parts.Add("to " + to); else if (from == to || from.StartsWith(to) || to.StartsWith(from)) parts.Add(a == i ? builds[a] : from.Length < to.Length ? to : from); else parts.Add($"{from} to {to}");
        }
        return string.Join(", ", parts);
    }

    // ---- a replacement hint: only the names of the API in the message of [Obsolete], never its words
    static string Swap(string s, string pattern, string with) => System.Text.RegularExpressions.Regex.Replace(s, pattern, with);
    static IEnumerable<string> Names(string message)
    {
        var s = Swap(Swap(message.Replace("::", "."), "<[^>]*>", " "), @"\b([Dd]eprecated|obsolete)\b", "");
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(overload|constructor|signature|taking Int64)\b")) yield return "(overload)";
        var at = System.Text.RegularExpressions.Regex.Match(s, @"\b(converted to|[Rr]eplaced (by|with)|moved in)\b"); if (!at.Success) at = System.Text.RegularExpressions.Regex.Match(s, @"\b([Uu]se|[Uu]sing|[Pp]refer|[Ss]uggest|[Rr]ecommended|[Oo]verride|set with|see)\b"); if (!at.Success) yield break;
        s = System.Text.RegularExpressions.Regex.Split(s[(at.Index + at.Length)..], @"\b(in place of|instead of)\b")[0];
        s = Swap(s, @"(?<=\w)\((?:[^()]|\([^()]*\))*\)", "()"); // arguments say nothing here
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"['""`]?([A-Za-z_]\w*(?:(?:\(\))?\.[A-Za-z_]\w*)*)(\(\)|['""`]|\s+(?:property|method|elements?|objects?|constructor|function)\b)?"))
        {
            var n = m.Groups[1].Value.Replace("()", ""); var one = Last_(n);
            if (m.Groups[2].Length > 0 || n.Contains('.') || one.Skip(1).Any(char.IsUpper)) yield return string.Join('.', n.Split('.').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
        }
    }
    static List<string> Keep(IEnumerable<string> hints, string self, string type, HashSet<string> types, Func<string, string, string> declares)
    {
        var r = new List<string>(); void Add(string x) { if (!r.Contains(x)) r.Add(x); } bool overload = false;
        foreach (var h in hints)
        {
            if (h == "(overload)") { overload = true; continue; }
            var p = h.Split('.'); string got = null;
            for (int i = p.Length - 1; i > 0 && got == null; i--) if (types.Contains(p[i - 1]) && declares(p[i - 1], p[i]) != null) got = p[i - 1] + "." + p[i];
            if (got == null && p.Length == 1 && type != "" && p[0] != self && declares(type, p[0]) is string at) got = at + "." + p[0];
            if (got == null && types.Contains(p[^1]) && p[^1] != type && p[^1] != self) got = p[^1];
            if (got == type + "." + self) overload = true; else if (got != null) Add(got);
        }
        r = r.Where(x => !r.Any(y => y.StartsWith(x + "."))).ToList(); if (overload && r.Count == 0) r.Add("another overload"); return r;
    }

    // ---- one assembly
    sealed record RawMember(string Key, string Text, string Old);
    sealed class Raw { public string Head, Old; public List<RawMember> Members = new(); }

    static Dictionary<string, Raw> Read(string dll)
    {
        using var pe = new PEReader(File.OpenRead(dll)); var r = pe.GetMetadataReader(); var names = new Names_(r); var result = new Dictionary<string, Raw>();
        foreach (var h in r.TypeDefinitions)
        {
            var t = r.GetTypeDefinition(h); if (!Public(r, t)) continue;
            var full = names.Full(h); if (!full.StartsWith("Autodesk.Revit.")) continue;
            var gen = t.GetGenericParameters().Select(g => r.GetString(r.GetGenericParameter(g).Name)).ToImmutableArray(); var ctx = new Ctx(gen, ImmutableArray<string>.Empty);
            var baseName = t.BaseType.IsNil ? "" : names.Of(t.BaseType, ctx); var a = t.Attributes;
            bool isEnum = baseName == "System.Enum", isStruct = baseName == "System.ValueType", isInterface = a.HasFlag(TypeAttributes.Interface), isDelegate = baseName is "System.MulticastDelegate" or "MulticastDelegate";
            var kind = isEnum ? "enum" : isInterface ? "interface" : isStruct ? "struct" : isDelegate ? "delegate" : a.HasFlag(TypeAttributes.Abstract) && a.HasFlag(TypeAttributes.Sealed) ? "static class" : a.HasFlag(TypeAttributes.Abstract) ? "abstract class" : "class";
            var ups = new List<string>(); if (!isEnum && !isStruct && !isDelegate && baseName is not ("" or "object" or "Object")) ups.Add(baseName);
            if (!isEnum) foreach (var i in t.GetInterfaceImplementations()) { var n = names.Of(r.GetInterfaceImplementation(i).Interface, ctx); if (!ups.Contains(n)) ups.Add(n); }
            var raw = new Raw { Old = Obsolete(r, t.GetCustomAttributes()), Head = (gen.Length > 0 ? "<" + string.Join(", ", gen) + ">" : "") + (ups.Count > 0 ? " : " + string.Join(", ", ups) : "") + "  " + kind + (isEnum && HasAttribute(r, t.GetCustomAttributes(), "FlagsAttribute") ? " flags" : "") };
            result[full["Autodesk.Revit.".Length..]] = raw; void Add(string key, string text, string old) => raw.Members.Add(new RawMember(key, text, old));

            foreach (var fh in t.GetFields())
            {
                var f = r.GetFieldDefinition(fh); if ((f.Attributes & FieldAttributes.FieldAccessMask) != FieldAttributes.Public) continue; var n = r.GetString(f.Name); var old = Obsolete(r, f.GetCustomAttributes());
                if (isEnum) { if (f.Attributes.HasFlag(FieldAttributes.Static)) Add("v " + n, "v " + n, old); continue; }
                var text = $"f {n} : {f.DecodeSignature(names, ctx)}{(f.Attributes.HasFlag(FieldAttributes.Literal) ? " = " + Constant(r, f.GetDefaultValue()) : f.Attributes.HasFlag(FieldAttributes.Static) ? " static" : "")}"; Add(text, text, old);
            }
            if (isEnum) continue;
            var accessors = new HashSet<MethodDefinitionHandle>(); string byDefault = DefaultMember(r, t);
            foreach (var ph in t.GetProperties())
            {
                var p = r.GetPropertyDefinition(ph); var acc = p.GetAccessors(); foreach (var x in new[] { acc.Getter, acc.Setter }) if (!x.IsNil) accessors.Add(x);
                bool Open(MethodDefinitionHandle m) => !m.IsNil && (r.GetMethodDefinition(m).Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public; bool get = Open(acc.Getter), set = Open(acc.Setter); if (!get && !set) continue;
                var n = r.GetString(p.Name); if (n.Contains('.')) continue; // an interface's member, implemented explicitly
                var one = r.GetMethodDefinition(get ? acc.Getter : acc.Setter); bool st = one.Attributes.HasFlag(MethodAttributes.Static);
                var sig = p.DecodeSignature(names, ctx); var how = (get ? " get" : "") + (set ? " set" : ""); var old = Obsolete(r, p.GetCustomAttributes()) ?? Obsolete(r, one.GetCustomAttributes());
                if (sig.ParameterTypes.Length == 0) { var text = $"{(st ? "sp" : "p")} {n} : {sig.ReturnType}{how}"; Add(text, text, old); continue; }
                var ps = Parameters(r, one, sig.ParameterTypes); var types = string.Join(", ", sig.ParameterTypes);
                var cs = n == byDefault ? $"x[{types}]" : (get ? $"get_{n}({types})" : "") + (get && set ? ", " : "") + (set ? $"set_{n}({types}, {sig.ReturnType})" : "");
                Add($"i {n}[{types}]{sig.ReturnType}{how}", $"i {n}[{ps}] : {sig.ReturnType}{how}  C# {cs}", old);
            }
            foreach (var eh in t.GetEvents())
            {
                var e = r.GetEventDefinition(eh); var acc = e.GetAccessors(); foreach (var x in new[] { acc.Adder, acc.Remover, acc.Raiser }) if (!x.IsNil) accessors.Add(x);
                if (acc.Adder.IsNil || (r.GetMethodDefinition(acc.Adder).Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public) continue;
                var text = $"e {r.GetString(e.Name)} : {names.Of(e.Type, ctx)}"; Add(text, text, Obsolete(r, e.GetCustomAttributes()));
            }
            foreach (var mh in t.GetMethods())
            {
                if (accessors.Contains(mh)) continue; var m = r.GetMethodDefinition(mh); if ((m.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public) continue;
                var n = r.GetString(m.Name); if (n == ".cctor" || n.Contains('.') && n != ".ctor" || n.Contains('<') || n.Contains('$')) continue; if (isDelegate && n is (".ctor" or "BeginInvoke" or "EndInvoke")) continue;
                var mg = m.GetGenericParameters().Select(g => r.GetString(r.GetGenericParameter(g).Name)).ToImmutableArray(); var sig = m.DecodeSignature(names, new Ctx(gen, mg)); var ps = Parameters(r, m, sig.ParameterTypes); var types = string.Join(", ", sig.ParameterTypes); var old = Obsolete(r, m.GetCustomAttributes());
                if (n == ".ctor") { Add($"c({types})", $"c new({ps})", old); continue; }
                bool st = m.Attributes.HasFlag(MethodAttributes.Static); if (n.StartsWith("op_")) { Add($"o {n}({types}){sig.ReturnType}", $"o {Operator(n)}({types}) : {sig.ReturnType}", old); continue; }
                var g_ = mg.Length > 0 ? "<" + string.Join(", ", mg) + ">" : ""; Add($"{(st ? "s" : "m")} {n}{g_}({types}){sig.ReturnType}", $"{(st ? "s" : "m")} {n}{g_}({ps}) : {sig.ReturnType}", old);
            }
        }
        return result;
    }

    static bool Public(MetadataReader r, TypeDefinition t) { var v = t.Attributes & TypeAttributes.VisibilityMask; return v == TypeAttributes.Public || v == TypeAttributes.NestedPublic && Public(r, r.GetTypeDefinition(t.GetDeclaringType())); }
    static string Operator(string n) => n switch { "op_Addition" => "+", "op_Subtraction" => "-", "op_UnaryNegation" => "-", "op_Multiply" => "*", "op_Division" => "/", "op_Equality" => "==", "op_Inequality" => "!=", "op_LessThan" => "<", "op_GreaterThan" => ">", "op_LessThanOrEqual" => "<=", "op_GreaterThanOrEqual" => ">=", "op_Implicit" => "implicit", "op_Explicit" => "explicit", _ => n };

    static string Parameters(MetadataReader r, MethodDefinition m, ImmutableArray<string> types)
    {
        var s = types.Select((t, i) => (Name: "arg" + i, Type: t, Tail: "")).ToArray();
        foreach (var h in m.GetParameters())
        {
            var p = r.GetParameter(h); int i = p.SequenceNumber - 1; if (i < 0 || i >= s.Length) continue; var type = types[i];
            if (type.StartsWith("ref ") && p.Attributes.HasFlag(ParameterAttributes.Out) && !p.Attributes.HasFlag(ParameterAttributes.In)) type = "out " + type[4..];
            if (HasAttribute(r, p.GetCustomAttributes(), "ParamArrayAttribute")) type = "params " + type;
            var name = r.GetString(p.Name); s[i] = (name.StartsWith("A_") ? s[i].Name : name, type, p.Attributes.HasFlag(ParameterAttributes.Optional) ? " = " + (p.GetDefaultValue().IsNil ? "default" : Constant(r, p.GetDefaultValue())) : "");
        }
        return string.Join(", ", s.Select(p => $"{p.Name}: {p.Type}{p.Tail}"));
    }
    static string Constant(MetadataReader r, ConstantHandle h)
    {
        if (h.IsNil) return "default"; var c = r.GetConstant(h); var v = r.GetBlobReader(c.Value).ReadConstant(c.TypeCode);
        return v switch { null => "null", bool b => b ? "true" : "false", string s => JsonSerializer.Serialize(s), IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString() };
    }
    static string AttributeName(MetadataReader r, CustomAttribute a)
    {
        var type = a.Constructor.Kind == HandleKind.MemberReference ? r.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent : (EntityHandle)r.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType();
        return type.Kind == HandleKind.TypeReference ? r.GetString(r.GetTypeReference((TypeReferenceHandle)type).Name) : type.Kind == HandleKind.TypeDefinition ? r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)type).Name) : "";
    }
    static bool HasAttribute(MetadataReader r, CustomAttributeHandleCollection all, string name) => all.Any(h => AttributeName(r, r.GetCustomAttribute(h)) == name);
    /// <summary>The first text argument of an attribute; null when it is not there, "" when it has none.</summary>
    static string FirstText(MetadataReader r, CustomAttributeHandleCollection all, string name)
    {
        foreach (var h in all) { var a = r.GetCustomAttribute(h); if (AttributeName(r, a) != name) continue; var b = r.GetBlobReader(a.Value); if (b.Length <= 4) return ""; b.ReadUInt16(); return b.ReadSerializedString() ?? ""; }
        return null;
    }
    static string Obsolete(MetadataReader r, CustomAttributeHandleCollection all) => FirstText(r, all, "ObsoleteAttribute");
    static string DefaultMember(MetadataReader r, TypeDefinition t) => FirstText(r, t.GetCustomAttributes(), "DefaultMemberAttribute");

    sealed record Ctx(ImmutableArray<string> Type, ImmutableArray<string> Method);
    /// <summary>Types as short names: C# words, no "Autodesk.Revit.DB.", no namespace outside Revit.</summary>
    sealed class Names_ : ISignatureTypeProvider<string, Ctx>
    {
        readonly MetadataReader r; public Names_(MetadataReader reader) { r = reader; }
        static string Bare(string n) { var i = n.IndexOf('`'); return i < 0 ? n : n[..i]; }
        public string Full(TypeDefinitionHandle h) { var t = r.GetTypeDefinition(h); var n = Bare(r.GetString(t.Name)); return t.GetDeclaringType().IsNil ? r.GetString(t.Namespace) + "." + n : Full(t.GetDeclaringType()) + "." + n; }
        string Full(TypeReferenceHandle h) { var t = r.GetTypeReference(h); var n = Bare(r.GetString(t.Name)); return t.ResolutionScope.Kind == HandleKind.TypeReference ? Full((TypeReferenceHandle)t.ResolutionScope) + "." + n : r.GetString(t.Namespace) + "." + n; }
        static string Cut(string n) => n.StartsWith("Autodesk.Revit.DB.") ? n[18..] : n.StartsWith("Autodesk.Revit.") ? n[15..] : n is "System.Enum" or "System.ValueType" or "System.MulticastDelegate" ? n : n switch { "System.Object" => "object", "System.String" => "string", "System.Decimal" => "decimal", _ => n[(n.LastIndexOf('.') + 1)..] };
        public string Of(EntityHandle h, Ctx c) => h.Kind switch { HandleKind.TypeDefinition => Cut(Full((TypeDefinitionHandle)h)), HandleKind.TypeReference => Cut(Full((TypeReferenceHandle)h)), _ => r.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(this, c) };
        public string GetPrimitiveType(PrimitiveTypeCode t) => t switch { PrimitiveTypeCode.Boolean => "bool", PrimitiveTypeCode.Double => "double", PrimitiveTypeCode.Single => "float", PrimitiveTypeCode.Int32 => "int", PrimitiveTypeCode.UInt32 => "uint", PrimitiveTypeCode.Int64 => "long", PrimitiveTypeCode.UInt64 => "ulong", PrimitiveTypeCode.Int16 => "short", PrimitiveTypeCode.UInt16 => "ushort", PrimitiveTypeCode.Byte => "byte", PrimitiveTypeCode.SByte => "sbyte", PrimitiveTypeCode.Char => "char", PrimitiveTypeCode.String => "string", PrimitiveTypeCode.Object => "object", PrimitiveTypeCode.Void => "void", _ => t.ToString() };
        public string GetTypeFromDefinition(MetadataReader _, TypeDefinitionHandle h, byte k) => Cut(Full(h));
        public string GetTypeFromReference(MetadataReader _, TypeReferenceHandle h, byte k) => Cut(Full(h));
        public string GetTypeFromSpecification(MetadataReader _, Ctx c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
        public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g == "Nullable" ? a[0] + "?" : g + "<" + string.Join(", ", a) + ">";
        public string GetGenericTypeParameter(Ctx c, int i) => i < c.Type.Length ? c.Type[i] : "T" + i;
        public string GetGenericMethodParameter(Ctx c, int i) => i < c.Method.Length ? c.Method[i] : "TM" + i;
        public string GetSZArrayType(string e) => e + "[]"; public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
        public string GetByReferenceType(string e) => "ref " + e; public string GetPointerType(string e) => e + "*"; public string GetPinnedType(string e) => e;
        public string GetModifiedType(string m, string t, bool required) => t; public string GetFunctionPointerType(MethodSignature<string> s) => "delegate*";
    }
}
