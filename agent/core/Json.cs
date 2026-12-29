// Small JSON reader and writer, so the same source runs in Navisworks (.NET Framework 4.8), Revit and AutoCAD (.NET 8 and 10)
// without a library next to the add-in. Objects are Dictionary<string, object>, lists are List<object>, whole numbers are
// long, other numbers double.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BIMja.Agent
{
    /// <summary>Something the person or the agent can put right; the message is shown as it is.</summary>
    public class AgentException : Exception { public AgentException(string message) : base(message) { } }

    public static class Json
    {
        public const int MaxDepth = 64;

        public static object Parse(string text)
        {
            if (text == null) throw new AgentException("There is no text to read.");
            var p = new Reader { S = text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text };
            p.Space(); var v = p.Value(0); p.Space();
            if (p.I < p.S.Length) throw p.Bad("text after the end");
            return v;
        }
        public static Dictionary<string, object> ParseObject(string text, string what) => Parse(text) as Dictionary<string, object> ?? throw new AgentException(what + " should be a JSON object in { }.");

        sealed class Reader
        {
            public string S; public int I;
            public AgentException Bad(string why)
            {
                int line = 1, col = 1; for (int k = 0; k < I && k < S.Length; k++) if (S[k] == '\n') { line++; col = 1; } else col++;
                return new AgentException($"This is not valid JSON: {why} at line {line}, column {col}.");
            }
            public void Space() { while (I < S.Length && (S[I] == ' ' || S[I] == '\t' || S[I] == '\n' || S[I] == '\r')) I++; }
            public object Value(int depth)
            {
                if (depth > MaxDepth) throw Bad("too many levels");
                if (I >= S.Length) throw Bad("it ends too early");
                switch (S[I])
                {
                    case '{':
                        {
                            I++; var d = new Dictionary<string, object>(); Space();
                            if (I < S.Length && S[I] == '}') { I++; return d; }
                            while (true)
                            {
                                Space(); if (I >= S.Length || S[I] != '"') throw Bad("a name in quotes is expected");
                                var k = Text(); Space(); if (I >= S.Length || S[I] != ':') throw Bad("a : is expected"); I++; Space();
                                if (d.ContainsKey(k)) throw Bad($"\"{k}\" is there twice");
                                d[k] = Value(depth + 1); Space();
                                if (I < S.Length && S[I] == ',') { I++; continue; }
                                if (I < S.Length && S[I] == '}') { I++; return d; }
                                throw Bad("a , or } is expected");
                            }
                        }
                    case '[':
                        {
                            I++; var l = new List<object>(); Space();
                            if (I < S.Length && S[I] == ']') { I++; return l; }
                            while (true)
                            {
                                Space(); l.Add(Value(depth + 1)); Space();
                                if (I < S.Length && S[I] == ',') { I++; continue; }
                                if (I < S.Length && S[I] == ']') { I++; return l; }
                                throw Bad("a , or ] is expected");
                            }
                        }
                    case '"': return Text();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                    default: return Number();
                }
            }
            void Word(string w) { if (string.CompareOrdinal(S, I, w, 0, w.Length) != 0) throw Bad("an unknown word"); I += w.Length; }
            object Number()
            {
                int a = I; while (I < S.Length && "+-0123456789.eE".IndexOf(S[I]) >= 0) I++;
                var t = S.Substring(a, I - a); if (t.Length == 0) throw Bad($"\"{S[I]}\" is not expected");
                if (t.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) return n;
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && !double.IsInfinity(f) && !double.IsNaN(f)) return f;
                I = a; throw Bad($"\"{t}\" is not a number");
            }
            string Text()
            {
                var b = new StringBuilder(); I++;
                while (true)
                {
                    if (I >= S.Length) throw Bad("a text is not closed with a quote");
                    var c = S[I++];
                    if (c == '"') return b.ToString();
                    if (c < ' ') { I--; throw Bad("a line break or tab inside a text"); }
                    if (c != '\\') { b.Append(c); continue; }
                    if (I >= S.Length) throw Bad("a text is not closed with a quote");
                    c = S[I++];
                    switch (c)
                    {
                        case '"': case '\\': case '/': b.Append(c); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break;
                        case 'r': b.Append('\r'); break;
                        case 't': b.Append('\t'); break;
                        case 'u':
                            if (I + 4 > S.Length || !int.TryParse(S.Substring(I, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u)) throw Bad("a wrong \\u code");
                            b.Append((char)u); I += 4; break;
                        default: throw Bad($"\\{c} is not known (a Windows path needs \\\\ for each \\)");
                    }
                }
            }
        }

        /// <summary>What an app answered, in the kinds of value a file has (texts, long, double, List, Dictionary), so that a later step can use every part of it.</summary>
        public static object Plain(object v) => v == null || v is string || v is bool || v is long ? v : Parse(Write(v));
        public static string Write(object v, bool indent = false) { var b = new StringBuilder(); Put(b, v, indent, 0); return b.ToString(); }

        static void Put(StringBuilder b, object v, bool ind, int depth)
        {
            if (depth > MaxDepth) { b.Append("null"); return; }
            void Line(int d) { if (ind) { b.Append('\n'); b.Append(' ', d); } }
            switch (v)
            {
                case null: b.Append("null"); return;
                case string s: Quote(b, s); return;
                case bool t: b.Append(t ? "true" : "false"); return;
                case char c: Quote(b, c.ToString()); return;
                case double d: b.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture)); return;
                case float f: Put(b, (double)f, ind, depth); return;
                case decimal m: b.Append(m.ToString(CultureInfo.InvariantCulture)); return;
                case DateTime t: Quote(b, t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)); return;
                case Enum e: Quote(b, e.ToString()); return;
                case IDictionary d:
                    {
                        b.Append('{'); var first = true;
                        foreach (DictionaryEntry e in d) { if (!first) b.Append(','); first = false; Line(depth + 1); Quote(b, Convert.ToString(e.Key, CultureInfo.InvariantCulture)); b.Append(ind ? ": " : ":"); Put(b, e.Value, ind, depth + 1); }
                        if (!first) Line(depth); b.Append('}'); return;
                    }
                case IEnumerable l:
                    {
                        // a short list of plain values stays on one line: points and pairs read better that way
                        var items = new List<object>(); foreach (var x in l) items.Add(x);
                        var flat = ind && items.Count <= 6 && items.TrueForAll(x => x == null || x is string || x.GetType().IsPrimitive);
                        b.Append('[');
                        for (int i = 0; i < items.Count; i++) { if (i > 0) b.Append(flat ? ", " : ","); if (!flat) Line(depth + 1); Put(b, items[i], ind && !flat, depth + 1); }
                        if (items.Count > 0 && !flat) Line(depth); b.Append(']'); return;
                    }
                default:
                    if (v is IFormattable n && v.GetType().IsPrimitive) b.Append(n.ToString(null, CultureInfo.InvariantCulture)); else Quote(b, Convert.ToString(v, CultureInfo.InvariantCulture));
                    return;
            }
        }
        static void Quote(StringBuilder b, string s)
        {
            b.Append('"');
            foreach (var c in s)
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default: if (c < ' ' || c == '\u2028' || c == '\u2029') b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break;
                }
            b.Append('"');
        }
    }

    /// <summary>The arguments of a step (or any JSON object), read with a plain message when something is missing.</summary>
    public sealed class Args
    {
        public readonly Dictionary<string, object> D;
        public Args(Dictionary<string, object> d) { D = d ?? new Dictionary<string, object>(); }
        public static Args Of(object o) => new Args(o as Dictionary<string, object>);
        public bool Has(string k) => D.TryGetValue(k, out var v) && v != null;
        public object this[string k] => D.TryGetValue(k, out var v) ? v : null;
        public string Str(string k, string or = null) => D.TryGetValue(k, out var v) && v != null ? v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture) : or;
        public string Need(string k) { var s = Str(k); if (string.IsNullOrWhiteSpace(s)) throw new AgentException($"\"{k}\" is needed."); return s; }
        public static bool IsNum(object v) => v is long || v is double || v is int;
        public static double ToNum(object v, string what) => IsNum(v) ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw new AgentException($"{what} should be a number.");
        public double Num(string k, double or) => Has(k) ? ToNum(D[k], $"\"{k}\"") : or;
        public double Num(string k) => Has(k) ? ToNum(D[k], $"\"{k}\"") : throw new AgentException($"\"{k}\" is needed.");
        public int Int(string k, int or) => (int)Math.Round(Num(k, or));
        public bool Bool(string k, bool or = false) => D.TryGetValue(k, out var v) && v is bool b ? b : or;
        public List<object> List(string k) => D.TryGetValue(k, out var v) ? v as List<object> : null;
        public Args Obj(string k) => D.TryGetValue(k, out var v) && v is Dictionary<string, object> d ? new Args(d) : null;
        public List<string> Strings(string k)
        {
            var r = new List<string>(); if (!Has(k)) return r;
            if (D[k] is List<object> l) { foreach (var x in l) if (x != null) r.Add(Convert.ToString(x, CultureInfo.InvariantCulture)); } else r.Add(Str(k));
            return r;
        }
        public double[] Point(string k, bool need = true)
        {
            if (!Has(k)) { if (need) throw new AgentException($"\"{k}\" is needed: a point [x, y] or [x, y, z]."); return null; }
            return ToPoint(D[k], $"\"{k}\"");
        }
        public static double[] ToPoint(object v, string what)
        {
            if (!(v is List<object> l) || l.Count < 2 || l.Count > 3) throw new AgentException($"{what} should be a point [x, y] or [x, y, z].");
            return new[] { ToNum(l[0], what), ToNum(l[1], what), l.Count > 2 ? ToNum(l[2], what) : 0 };
        }
        public List<double[]> Points(string k, int least = 2)
        {
            var l = List(k); if (l == null || l.Count < least) throw new AgentException($"\"{k}\" should be a list of {least} or more points.");
            var r = new List<double[]>(); foreach (var p in l) r.Add(ToPoint(p, $"each point in \"{k}\"")); return r;
        }
    }
}
