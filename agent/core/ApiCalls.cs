// api.call: a chain of calls to the app's own .NET API, for what has no action of its own. Only types of the API namespaces the
// app's side allows, never files, plug-ins, processes or other .NET types. (Revit has its own version: revit/BIMja.Bridge/Api.cs.)
//   { "call": "Point3d.Origin" | "on": "@doc" , "get" | "set" | "call" | "new": ..., "args": [...], "value": ..., "as": "name" }
// ("@" and not "$", which means the result of an earlier step of the task.)
// Arguments: numbers, texts, true/false, "@name" (an earlier result or a root), [x, y, z] where a point or vector is expected,
// "Enum name" where an enum is expected, {"new": "Type", "args": [...]}, {"enum": "Type.Name"}, {"get": ..., "on": ...}, {"list": [...]}.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace BIMja.Agent
{
    public sealed class ApiCalls
    {
        /// <summary>Namespaces that may be used ("Autodesk.AutoCAD.Geometry"), the assemblies they are in, and names that are refused.</summary>
        public List<Assembly> Assemblies = new List<Assembly>(); public List<string> Namespaces = new List<string>(); public List<string> BlockedTypes = new List<string>();
/// <summary>Words that a method's name may not have: files, other programs, plug-ins, and BIMja's own undo step.</summary>
        static readonly HashSet<string> BlockedWords = new HashSet<string>(StringComparer.Ordinal) { "Save", "Open", "Close", "Dispose", "Export", "Import", "Publish", "Load", "Unload", "Append", "Merge", "Execute", "Invoke", "Run", "Process", "Plugin", "Plugins", "Script", "Lisp", "Quit", "Exit", "Write", "Read", "Plot", "Command", "Send", "Attach", "Detach", "Bind", "File", "Files", "Path", "Dwg", "Dxf", "Stream", "Http", "Url", "Uri", "Transaction", "Commit", "Abort", "Wblock", "Database", "Undo" };
        /// <summary>An argument with such a name takes a file, whatever the method is called (Solid3d.StlOut, FillPattern.ExportToPAT).</summary>
        public static bool TakesFile(MethodBase m) => m.GetParameters().Any(p => (p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType) == typeof(string) && System.Text.RegularExpressions.Regex.IsMatch(p.Name ?? "", "(?<!pro)file|path|folder|directory|url|uri", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        static readonly HashSet<string> BlockedToSet = new HashSet<string>(StringComparer.Ordinal) { "File", "Files", "Path", "Url", "Uri", "Plugin", "Script" };
        static IEnumerable<string> Words(string name) => System.Text.RegularExpressions.Regex.Matches(name, "[A-Z]+(?![a-z])|[A-Z][a-z]*|[a-z]+").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value);
        public Dictionary<string, object> Names = new Dictionary<string, object>(StringComparer.Ordinal);
        /// <summary>The app's way to turn JSON into one of its types (points, colours, ids). Returns null when it does not know.</summary>
        public Func<object, Type, object> Special = (v, t) => null; public Func<object, object> Show = v => null;
        /// <summary>Methods that are fine on this app although a word in them is blocked.</summary>
        public HashSet<string> Fine = new HashSet<string>(StringComparer.Ordinal);

        public List<object> Run(List<object> steps)
        {
            if (steps == null || steps.Count == 0) throw new AgentException("\"steps\" is needed."); if (steps.Count > 200) throw new AgentException("At most 200 calls in one step.");
            var outs = new List<object>();
            for (int i = 0; i < steps.Count; i++)
            {
                var s = Args.Of(steps[i]);
                try { var r = Step(s); var name = s.Str("as"); if (name != null) Names[name] = r; outs.Add(Out(r, 0)); }
                catch (Exception e) when (!(e is OutOfMemoryException)) { throw new AgentException($"Call {i + 1}: {Runner.Plain(e)}"); }
            }
            return outs;
        }

        object Step(Args s)
        {
            var args = s.List("args") ?? new List<object>();
            if (s.Has("new")) { var t = Find(s.Str("new")); Allowed(t, null, null); return Call(t.GetConstructors().Cast<MethodBase>(), null, args, "new " + t.Name); }
            var verb = s.Has("call") ? "call" : s.Has("get") ? "get" : s.Has("set") ? "set" : throw new AgentException("A call needs \"call\", \"get\", \"set\" or \"new\"."); var member = s.Str(verb);
            object target = null; Type type; BindingFlags how;
            if (s.Has("on")) { target = s["on"] is string n && n.StartsWith("@") ? Named(n) : Value(s["on"], typeof(object)); if (target == null) throw new AgentException("\"on\" is empty."); type = target.GetType(); how = BindingFlags.Public | BindingFlags.Instance; }
            else { var dot = member.LastIndexOf('.'); if (dot <= 0) throw new AgentException($"\"{member}\" should be Type.Member, or give \"on\"."); type = Find(member.Substring(0, dot)); member = member.Substring(dot + 1); how = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy; }
            Allowed(type, member, verb);
            if (verb == "call") return Call(type.GetMethods(how).Where(m => m.Name == member && !m.IsGenericMethodDefinition), target, args, type.Name + "." + member);
            var p = type.GetProperties(how).FirstOrDefault(x => x.Name == member && x.GetIndexParameters().Length == args.Count);
            if (p != null)
            {
                var ix = args.Select((a, i) => Value(a, p.GetIndexParameters()[i].ParameterType)).ToArray(); if (verb == "get") return p.GetValue(target, ix);
                if (!p.CanWrite || p.GetSetMethod() == null) throw new AgentException($"{type.Name}.{member} can only be read."); p.SetValue(target, Value(s["value"], p.PropertyType), ix); return target;
            }
            var f = type.GetField(member, how); if (f != null && verb == "get") return f.GetValue(target);
            throw new AgentException($"{type.Name} has no property \"{member}\". It has: {string.Join(", ", type.GetProperties(how).Select(x => x.Name).Distinct().OrderBy(x => x, StringComparer.Ordinal).Take(40))}.");
        }

        object Named(string n) => Names.TryGetValue(n.Substring(1), out var v) ? v : throw new AgentException($"{n} is not known. There is: {string.Join(", ", Names.Keys.Select(k => "@" + k))}.");

        Type Find(string name)
        {
            foreach (var a in Assemblies) foreach (var ns in new[] { "" }.Concat(Namespaces.Select(x => x + "."))) { var t = a.GetType(ns + name.Replace('/', '+'), false); if (t != null) return t; }
            var near = Assemblies.SelectMany(Exported).Where(t => Inside(t) && t.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.Name).Distinct().Take(8).ToList();
            throw new AgentException($"There is no type \"{name}\"." + (near.Count > 0 ? " Close to it: " + string.Join(", ", near) + "." : ""));
        }
        static IEnumerable<Type> Exported(Assembly a) { try { return a.GetExportedTypes(); } catch (Exception) { return new Type[0]; } }
        bool Inside(Type t) => t.Namespace != null && Namespaces.Contains(t.Namespace) && !BlockedTypes.Contains(t.Name);

        void Allowed(Type t, string member, string verb)
        {
            // a base type of the API counts, so a list of API objects can be read; plain .NET types cannot be reached as a target
            var plain = t.Namespace != null && t.Namespace.StartsWith("System.Collections", StringComparison.Ordinal) && (member == "Count" || member == "Item");
            if (!Inside(t) && !plain) throw new AgentException($"{t.Name} is not part of the API BIMja opens here.");
            if (t.Name == "Document" && member == "Clear") throw new AgentException("Document.Clear empties the open file and is not open here."); if (member == null || Fine.Contains(member) || verb == "get" && member != "GetType") return;
            if (member == "GetType" || Words(member).Any((verb == "call" ? BlockedWords : BlockedToSet).Contains)) throw new AgentException($"{t.Name}.{member} is not open here: it can reach files, other programs or BIMja's own undo step. Use the actions for files.");
        }

        object Call(IEnumerable<MethodBase> all, object target, List<object> args, string label)
        {
            var list = all.ToList(); if (list.Count == 0) throw new AgentException($"{label} does not exist."); list = list.Where(m => !TakesFile(m)).ToList(); if (list.Count == 0) throw new AgentException($"{label} reads or writes a file and is not open here. Use the actions for files."); var why = new List<string>();
            foreach (var m in list)
            {
                var ps = m.GetParameters(); var inputs = ps.Where(p => !p.IsOut).ToList(); var need = inputs.Count(p => !p.IsOptional); if (args.Count < need || args.Count > inputs.Count) continue;
                var v = new object[ps.Length]; int a = 0; bool fits = true;
                for (int i = 0; i < ps.Length && fits; i++)
                {
                    if (ps[i].IsOut) continue; if (a >= args.Count) { v[i] = ps[i].DefaultValue; continue; }
                    var t = ps[i].ParameterType.IsByRef ? ps[i].ParameterType.GetElementType() : ps[i].ParameterType;
                    try { v[i] = Value(args[a++], t); } catch (AgentException e) { why.Add($"{ps[i].Name}: {e.Message}"); fits = false; }
                }
                if (!fits) continue;
                var r = m is ConstructorInfo c ? c.Invoke(v) : m.Invoke(target, v);
                for (int i = 0; i < ps.Length; i++) if (ps[i].ParameterType.IsByRef) Names["out_" + ps[i].Name] = v[i];
                return r;
            }
            throw new AgentException(why.Count > 0 ? $"{label}: no version of it fits. {string.Join(" ", why.Distinct().Take(3))}" : $"{label} takes {string.Join(" or ", list.Select(m => "(" + string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)) + ")").Distinct().Take(6))}.");
        }

        object Value(object v, Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            if (v == null) return t.IsValueType ? throw new AgentException($"a {t.Name} is needed") : (object)null;
            if (v is string s && s.StartsWith("@")) { if (s.StartsWith("@@")) v = s.Substring(1); else return Fit(Named(s), t); }
            if (v is Dictionary<string, object> d)
            {
                if (d.ContainsKey("new") || d.ContainsKey("call") || d.ContainsKey("get")) return Fit(Step(new Args(d)), t);
                if (d.TryGetValue("enum", out var en) && en is string es) { var dot = es.LastIndexOf('.'); var et = Find(es.Substring(0, Math.Max(0, dot))); Allowed(et, null, null); return Fit(Enum.Parse(et, es.Substring(dot + 1)), t); }
                if (d.TryGetValue("list", out var li) && li is List<object> l1) v = l1;
            }
            var own = Special(v, t); if (own != null) return Fit(own, t);
            if (t == typeof(object) && !(v is Dictionary<string, object>) && !(v is List<object>)) return v;
            if (t == typeof(string)) return v is string str ? str : throw new AgentException("a text is needed");
            if (t == typeof(bool)) return v is bool b ? b : throw new AgentException("true or false is needed");
            if (t.IsEnum) { if (v is string e) try { return Enum.Parse(t, e.Substring(e.LastIndexOf('.') + 1), true); } catch (ArgumentException) { } throw new AgentException($"one of {string.Join(", ", Enum.GetNames(t).Take(12))} is needed"); }
            if (t.IsPrimitive || t == typeof(decimal)) { if (!Args.IsNum(v)) throw new AgentException("a number is needed"); try { return Convert.ChangeType(v, t, CultureInfo.InvariantCulture); } catch (OverflowException) { throw new AgentException($"the number is too large for {t.Name}"); } }
            if (v is List<object> l)
            {
                var et = t.IsArray ? t.GetElementType() : t.IsGenericType ? t.GetGenericArguments()[0] : typeof(object); var items = l.Select(x => Value(x, et)).ToList();
                if (t.IsArray || t.IsAssignableFrom(et.MakeArrayType())) { var arr = Array.CreateInstance(et, items.Count); for (int i = 0; i < items.Count; i++) arr.SetValue(items[i], i); return arr; }
                if (!t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null) { var o = Activator.CreateInstance(t); foreach (var x in items) { var add = t.GetMethods().FirstOrDefault(m => m.Name == "Add" && m.GetParameters().Length == 1 && (x == null || m.GetParameters()[0].ParameterType.IsInstanceOfType(x))) ?? throw new AgentException($"a {t.Name} does not take these"); add.Invoke(o, new[] { x }); } return o; }
            }
            return Fit(v, t);
        }
        static object Fit(object x, Type t)
        {
            if (x == null) return t.IsValueType ? throw new AgentException($"a {t.Name} is needed, and the result is empty") : (object)null;
            if (t.IsInstanceOfType(x)) return x;
            if (x is IConvertible && (t.IsPrimitive || t == typeof(string))) return Convert.ChangeType(x, t, CultureInfo.InvariantCulture);
            throw new AgentException($"a {t.Name} is needed, not a {x.GetType().Name}");
        }

        public object Out(object x, int depth)
        {
            if (x == null || x is string || x is bool || x is Enum) return x is Enum ? x.ToString() : x; if (x.GetType().IsPrimitive || x is decimal) return Convert.ToDouble(x, CultureInfo.InvariantCulture); if (x is DateTime) return x;
            var own = Show(x); if (own != null) return own;
            if (x is IEnumerable e && depth < 2) { var l = new List<object>(); foreach (var i in e) { if (l.Count == 200) { l.Add("... more"); break; } l.Add(Out(i, depth + 1)); } return l; }
            return x.GetType().Name + ": " + x;
        }
    }
}
