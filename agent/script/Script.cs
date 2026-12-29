// Checks and compiles the short C# scripts a chat writes for work that has no ready action. The script is the body of
//   object Run(Document doc, IDictionary<string, object> inputs, Action<string> log)
// Check says what is wrong, what is refused and what the script would touch; Build gives the same script with the stop-guard in it.
// This is not a sandbox: .NET has none. It refuses what is not on the list, on the text (for the line) and again on the compiled file (so no trick of the text gets past).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BIMja.Agent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace BIMja.Script
{
    /// <summary>Only text, bytes and lists of text go in and out, so another load context can call it by name.</summary>
    public static class Script
    {
        public const int MaxText = 20000, MaxFound = 40;
        const string ClassName = "BimjaScript";
        static readonly object gate = new(); static MetadataReference[] refs; static Rules rules; static CSharpCompilation empty; static readonly Dictionary<string, Checked> had = new(StringComparer.Ordinal);
        static readonly CSharpParseOptions Parse = new(LanguageVersion.CSharp12, DocumentationMode.None);
        static readonly CSharpCompilationOptions Compile = new(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, allowUnsafe: false, checkOverflow: false, concurrentBuild: true, metadataImportOptions: MetadataImportOptions.Public);

        /// <summary>The runtime's own files and RevitAPI.dll, as paths. revitAllowText: the names looked at by a person; empty for the list built into this file.</summary>
        public static void Use(string[] referenceFiles, string revitAllowText)
        {
            lock (gate)
            {
                refs = referenceFiles.Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToArray(); had.Clear();
                if (string.IsNullOrEmpty(revitAllowText)) using (var r = new StreamReader(typeof(Script).Assembly.GetManifestResourceStream("revit-members.txt"))) revitAllowText = r.ReadToEnd();
                rules = new Rules(revitAllowText); empty = CSharpCompilation.Create("bimja_script", null, refs, Compile);
                if (empty.GetTypeByMetadataName("Autodesk.Revit.DB.Document") == null) throw new AgentException("The Revit API file was not among the references, so scripts cannot be checked.");
            }
        }

        /// <summary>Lists for the person who looks at a new Revit year: "names", "looked" or "refused" (Rules.List).</summary>
        public static string List(string what) { lock (gate) { var doc = empty.GetTypeByMetadataName("Autodesk.Revit.DB.Document"); return new Rules(null).List(doc.ContainingAssembly, what); } }

        // optionsJson: { "read_only": true } refuses what changes the model; { "inputs": ["name"] } tells which inputs there are.
        /// <summary>{ ok, errors: [{ line, column, code, words, near }], refused: [{ line, name, words }], notes: [{ line, words }], uses, changes: true | false | "unknown", lines, hash }</summary>
        public static string Check(string code, string optionsJson) => Json.Write(Deep(() => { lock (gate) return Get(code, optionsJson).Said; }));

        /// <summary>The compiled script with the stop-guard. Class BimjaScript, method Run; set __bimja_guard.Hook first, or it will not run.</summary>
        public static byte[] Build(string code, string optionsJson) => Deep(() => { lock (gate) { var c = Get(code, optionsJson); if (!c.Good) throw new AgentException("This script did not pass the check. " + c.First()); return c.File ??= Guarded(c); } });

        sealed class Checked { public string Code; public Dictionary<string, object> Said; public SyntaxTree Tree; public CSharpCompilation C; public byte[] File; public bool Good => true.Equals(Said["ok"]); public string First() => new[] { "errors", "refused" }.SelectMany(k => ((List<object>)Said[k]).Cast<Dictionary<string, object>>()).Select(e => $"Line {e["line"]}: {(e.TryGetValue("name", out var n) ? n + ": " : "")}{e["words"]}").FirstOrDefault() ?? ""; }

        // The compiler calls itself for every nested bracket; Revit's own thread has little room for that.
        // The odd text can keep it busy for ever, so it gets a minute.
        [ThreadStatic] static CancellationToken late;
        static T Deep<T>(Func<T> f)
        {
            T r = default; Exception bad = null; var t = new Thread(() => { try { using var c = new CancellationTokenSource(60000); late = c.Token; r = f(); } catch (Exception e) { bad = e; } }, 32 << 20) { IsBackground = true, Name = "BIMja script check" }; t.Start(); t.Join();
            if (bad is OperationCanceledException) throw new AgentException("Checking this script took more than a minute, so it was stopped. Write it in a simpler way."); if (bad is InsufficientExecutionStackException) throw new AgentException("This script is nested too deeply. Split it into smaller steps."); if (bad is AgentException) throw bad; if (bad != null) throw new AgentException("The script could not be checked: " + bad.Message); return r;
        }

        static Checked Get(string code, string optionsJson)
        {
            if (rules == null) throw new AgentException("The script check has not been set up."); code = (code ?? "").Replace("\r\n", "\n").Replace('\r', '\n'); var key = optionsJson + "\n" + code; if (had.TryGetValue(key, out var c)) return c;
            var o = string.IsNullOrWhiteSpace(optionsJson) ? new Dictionary<string, object>() : Json.ParseObject(optionsJson, "The options"); if (had.Count > 30) had.Clear(); return had[key] = Look(code, o);
        }

        // ---------- the frame ----------
        static readonly string[] Usings = { "Autodesk.Revit.DB", "Autodesk.Revit.DB.Architecture", "Autodesk.Revit.DB.Structure", "Autodesk.Revit.DB.Mechanical", "Autodesk.Revit.DB.Plumbing", "Autodesk.Revit.DB.Electrical" };
        static bool Has(string ns) { INamespaceSymbol n = empty.GlobalNamespace; foreach (var p in ns.Split('.')) if ((n = n.GetNamespaceMembers().FirstOrDefault(x => x.Name == p)) == null) return false; return true; }
        // Aliases, because Revit has a Group of its own.
        static string Head() => "using System; using System.Collections.Generic; using System.Linq; using System.Text; " + string.Concat(Usings.Where(Has).Select(u => $"using {u}; ")) + "using Regex = System.Text.RegularExpressions.Regex; using RegexOptions = System.Text.RegularExpressions.RegexOptions; using Match = System.Text.RegularExpressions.Match; using CultureInfo = System.Globalization.CultureInfo; using NumberStyles = System.Globalization.NumberStyles;\n"
            + $"public static class {ClassName} {{ static double Mm(double mm) {{ return mm / 304.8; }} static double ToMm(double feet) {{ return feet * 304.8; }} public static object Run(Document doc, IDictionary<string, object> inputs, Action<string> log) {{\n#line 1 \"script\"\n";
        const string Tail = "\nreturn null;\n#line default\n}}\n"; // a script that only changes things need not return anything

        sealed class Found
        {
            public readonly List<object> Errors = new(), Refused = new(), Notes = new(); readonly HashSet<string> had = new();
            public void Error(int line, int column, string code, string words, List<object> near = null) { if (Errors.Count < MaxFound && had.Add($"e{line}/{column}/{code}/{words}")) { var d = new Dictionary<string, object> { ["line"] = (long)line, ["column"] = (long)column, ["code"] = code, ["words"] = words }; if (near is { Count: > 0 }) d["near"] = near; Errors.Add(d); } }
            public void Refuse(int line, string name, string words) { if (Refused.Count < MaxFound && had.Add($"r{line}/{name}/{words}")) Refused.Add(new Dictionary<string, object> { ["line"] = (long)line, ["name"] = name, ["words"] = words }); }
            public void Note(int line, string words) { if (Notes.Count < MaxFound && had.Add($"n{line}/{words}")) Notes.Add(new Dictionary<string, object> { ["line"] = (long)line, ["words"] = words }); }
        }

        static Checked Look(string code, Dictionary<string, object> options)
        {
            var f = new Found(); var uses = new Uses(); var c = new Checked { Code = code }; var lines = code.Length == 0 ? 0 : code.TrimEnd('\n').Split('\n').Length;
            if (string.IsNullOrWhiteSpace(code)) f.Error(1, 1, "", "The script is empty."); else if (code.Length > MaxText) f.Error(1, 1, "", $"The script has {code.Length} characters; at most {MaxText} are allowed. Split the work into several steps."); else if (Letters(code, f)) Whole(c, f, uses);
            if (options.TryGetValue("read_only", out var ro) && true.Equals(ro) && f.Errors.Count == 0) foreach (var (name, line) in uses.Changing) f.Refuse(line, name, "this step may only read the model");
            if (options.TryGetValue("inputs", out var given) && given is List<object> names && c.Tree != null) Inputs(c.Tree, names, f);
            c.Said = new Dictionary<string, object> { ["ok"] = f.Errors.Count == 0 && f.Refused.Count == 0, ["errors"] = f.Errors, ["refused"] = f.Refused, ["notes"] = f.Notes, ["uses"] = uses.Names.Cast<object>().ToList(), ["changes"] = uses.Changes, ["lines"] = (long)lines, ["hash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant() };
            return c;
        }

        // What a person sees must be what runs: no invisible, reversing or line-breaking characters, no # lines.
        static bool Letters(string code, Found f)
        {
            int line = 1, start = 0; for (int i = 0; i < code.Length; i++)
            {
                var ch = code[i]; if (ch == '\n') { line++; start = i + 1; continue; } if (ch == '\t') continue; var k = char.GetUnicodeCategory(ch);
                if (char.IsControl(ch) || k is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.PrivateUse || ch is '\u3164' or '\u115F' or '\u1160' or '\uFFA0' or '\u2800') f.Error(line, i - start + 1, "", $"There is an invisible character here (U+{(int)ch:X4}). Remove it; in a text write \\u{(int)ch:x4}.");
            }
            return f.Errors.Count == 0;
        }

        static void Whole(Checked c, Found f, Uses uses)
        {
            if (!Few(c.Code, f)) return;
            var head = Head(); var tree = CSharpSyntaxTree.ParseText(head + c.Code + Tail, Parse, "", Encoding.UTF8); var root = (CompilationUnitSyntax)tree.GetRoot(); c.Tree = tree; int from = head.Length, to = from + c.Code.Length;
            if (!Shallow(root, f)) return; Syntax(root, from, to, f); var comp = CSharpCompilation.Create("bimja_script_" + Guid.NewGuid().ToString("N"), new[] { tree }, refs, Compile); c.C = comp; if (f.Errors.Count > 0) return;
            // the frame has to be exactly as we wrote it: one class, three methods, and the script's end where the text ends
            var broken = tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);
            if (!broken && !(root.Members.Count == 1 && root.Members[0] is ClassDeclarationSyntax { Members.Count: 3 } k && k.Members[2] is MethodDeclarationSyntax { Body: { } b } && b.OpenBraceToken.SpanStart < from && b.CloseBraceToken.SpanStart > to && b.Statements.Count > 0 && b.Statements.Last().SpanStart >= to)) { f.Error(1, 1, "", "The script closes the method it runs in. Check the braces, and leave out classes: a script is only the lines inside one method."); return; }
            var m = comp.GetSemanticModel(tree); new Walk(m, f, uses, from, to).Go(root); late.ThrowIfCancellationRequested();
            var file = new MemoryStream(); var r = comp.Emit(file, cancellationToken: late);
            foreach (var d in r.Diagnostics.OrderBy(d => d.Location.SourceSpan.Start)) Says(d, m, root, from, to, f);
            // what the text already showed is not said again; anything it did not show is the reason for this second look
            if (f.Errors.Count == 0 && f.Refused.Count == 0 && r.Success) Compiled.Look(file.ToArray(), comp, rules, f.Refuse, uses);
        }

        // Before anything is parsed: for every open bracket the compiler looks ahead through all that follow, which takes ages for thousands of them.
        static bool Few(string code, Found f)
        {
            int deep = 0; foreach (var t in SyntaxFactory.ParseTokens(code, options: Parse)) switch (t.Kind())
            {
                case SyntaxKind.OpenParenToken: case SyntaxKind.OpenBraceToken: case SyntaxKind.OpenBracketToken: if (++deep > 400) { f.Error(code.AsSpan(0, Math.Min(t.SpanStart, code.Length)).Count('\n') + 1, 1, "", "This is nested too deeply. Split it into smaller parts with names."); return false; } break;
                case SyntaxKind.CloseParenToken: case SyntaxKind.CloseBraceToken: case SyntaxKind.CloseBracketToken: if (deep > 0) deep--; break;
            }
            return true;
        }

        // The compiler goes into itself for every level, and tries functions inside functions again and again: past these it would crash or never end.
        static bool Shallow(CompilationUnitSyntax root, Found f)
        {
            var todo = new Stack<(SyntaxNode N, int Deep, int Inner)>(); todo.Push((root, 0, 0));
            while (todo.Count > 0) { var (n, deep, inner) = todo.Pop(); if (n is AnonymousFunctionExpressionSyntax) inner++; if (deep > 400 || inner > 7) { f.Error(Line(n), 1, "", deep > 400 ? "This is nested too deeply. Split it into smaller parts with names." : "There are too many functions inside functions here. Give the inner ones names."); return false; } foreach (var c in n.ChildNodes()) todo.Push((c, deep + 1, inner)); }
            return true;
        }

        static int Line(SyntaxNodeOrToken n) => n.GetLocation().GetMappedLineSpan().StartLinePosition.Line + 1;
        static readonly Dictionary<SyntaxKind, string> Never = new() {
            [SyntaxKind.AttributeList] = "Attributes in [ ] cannot be used.", [SyntaxKind.UnsafeStatement] = "\"unsafe\" cannot be used.", [SyntaxKind.FixedStatement] = "\"fixed\" cannot be used.", [SyntaxKind.LockStatement] = "\"lock\" cannot be used: a script runs on one thread.",
            [SyntaxKind.AwaitExpression] = "\"await\" cannot be used: a script runs on Revit's thread.", [SyntaxKind.StackAllocArrayCreationExpression] = "\"stackalloc\" cannot be used. Use new.", [SyntaxKind.ImplicitStackAllocArrayCreationExpression] = "\"stackalloc\" cannot be used. Use new.",
            [SyntaxKind.MakeRefExpression] = "\"__makeref\" cannot be used.", [SyntaxKind.RefTypeExpression] = "\"__reftype\" cannot be used.", [SyntaxKind.RefValueExpression] = "\"__refvalue\" cannot be used.", [SyntaxKind.ArgListExpression] = "\"__arglist\" cannot be used.",
            [SyntaxKind.PointerType] = "Pointers cannot be used.", [SyntaxKind.FunctionPointerType] = "Function pointers cannot be used.", [SyntaxKind.AddressOfExpression] = "\"&\" for an address cannot be used.", [SyntaxKind.PointerIndirectionExpression] = "Pointers cannot be used.", [SyntaxKind.PointerMemberAccessExpression] = "Pointers cannot be used.",
        };
        static void Syntax(CompilationUnitSyntax root, int from, int to, Found f)
        {
            var span = TextSpan.FromBounds(from, to);
            foreach (var n in root.DescendantNodes(span)) if (n.SpanStart >= from && Never.TryGetValue(n.Kind(), out var w)) At(f, n, w);
            foreach (var t in root.DescendantTokens(span))
            {
                if (t.SpanStart < from || t.SpanStart >= to) continue;
                if (t.Kind() is SyntaxKind.ExternKeyword or SyntaxKind.UnsafeKeyword or SyntaxKind.AsyncKeyword or SyntaxKind.StackAllocKeyword) At(f, t, $"\"{t.Text}\" cannot be used in a script.");
                if (t.Kind() is SyntaxKind.ClassKeyword or SyntaxKind.StructKeyword or SyntaxKind.InterfaceKeyword or SyntaxKind.EnumKeyword or SyntaxKind.NamespaceKeyword && t.Parent is not ClassOrStructConstraintSyntax) At(f, t, $"A script cannot hold a {t.Text}. Use local functions, tuples or new {{ }}.");
                if (t.IsKind(SyntaxKind.IdentifierToken)) { if (t.Text.Contains('\\') || t.Text.Any(ch => ch > 126)) At(f, t, $"The name \"{t.ValueText}\" has letters outside a-z. Use plain letters for names; texts in quotes can have any."); if (t.ValueText.Contains("__bimja") || t.ValueText == ClassName) At(f, t, $"The name \"{t.ValueText}\" belongs to BIMja."); }
            }
            foreach (var d in root.DescendantTrivia(span, descendIntoTrivia: false)) if (d.SpanStart >= from && d.SpanStart < to && (d.IsDirective || d.IsKind(SyntaxKind.DisabledTextTrivia))) f.Error(d.GetLocation().GetMappedLineSpan().StartLinePosition.Line + 1, 1, "", "Lines that start with # cannot be used.");
            var text = root.SyntaxTree.GetText(); foreach (var l in text.Lines) if (l.Start >= from && l.Start < to && Regex.IsMatch(l.ToString(), @"^\s*using\s+(static\s+)?[A-Za-z_][\w.]*(\s*=\s*[\w.]+)?\s*;")) f.Error(text.Lines.IndexOf(l.Start) - text.Lines.IndexOf(from) + 1, 1, "", "Leave out the \"using ...;\" line at the top: System, System.Linq, System.Text, System.Collections.Generic and Autodesk.Revit.DB with Architecture, Structure, Mechanical, Plumbing and Electrical are there already.");
        }
        static void At(Found f, SyntaxNodeOrToken n, string words) { var p = n.GetLocation().GetMappedLineSpan().StartLinePosition; f.Error(p.Line + 1, p.Character + 1, "", words); }

        // ---------- the compiler's messages in plain words ----------
        static readonly Dictionary<string, string> Plain = new(StringComparer.Ordinal) {
            ["CS1002"] = "A ; is missing here.", ["CS1513"] = "A } is missing.", ["CS1514"] = "A { is missing.", ["CS1026"] = "A ) is missing.", ["CS1003"] = null, ["CS1010"] = "A text in quotes is not closed.", ["CS1035"] = "A comment that starts with /* is not closed.", ["CS0126"] = "Write \"return null;\" instead of \"return;\".",
            ["CS0136"] = null, ["CS1525"] = null, ["CS0165"] = null, ["CS1106"] = "A script cannot add its own classes or extension methods. Use a local function.", ["CS8803"] = "A script cannot hold classes. Use local functions.", ["CS1022"] = "There is a } too many.",
            ["CS1040"] = "Lines that start with # cannot be used.", ["CS0656"] = "This needs a part of C# that scripts do not have (often \"dynamic\").", ["CS1969"] = "\"dynamic\" cannot be used. Use the real type.", ["CS0012"] = "This uses a type from a file that scripts do not get.",
        };
        static readonly Dictionary<string, string> Known = new(StringComparer.Ordinal) {
            ["Console"] = "there is no console. Use log(\"...\")", ["AsParallel"] = "Revit works on one thread. Leave it out", ["AsQueryable"] = "only the ordinary LINQ methods on lists can be used", ["TaskDialog"] = "a script cannot open windows. Use log(\"...\") or return the result", ["MessageBox"] = "a script cannot open windows. Use log(\"...\") or return the result", ["UIDocument"] = "a script has no UI. The selection comes in through inputs", ["UIApplication"] = "a script has no UI", ["uidoc"] = "a script has no UI. The selection comes in through inputs", ["uiapp"] = "a script has no UI", ["commandData"] = "a script has no UI. Use doc", ["app"] = "a script has only doc, inputs and log", ["__revit__"] = "that is pyRevit. Use doc",
            ["Selection"] = "a script has no UI. The selection comes in through inputs", ["HttpClient"] = "a script cannot use the network", ["WebClient"] = "a script cannot use the network", ["Process"] = "a script cannot start programs", ["File"] = "a script cannot read or write files. Return the data", ["Path"] = "a script cannot work with files", ["Directory"] = "a script cannot work with folders", ["JsonSerializer"] = "return a dictionary or a list; BIMja writes the JSON", ["JsonConvert"] = "return a dictionary or a list; BIMja writes the JSON", ["Task"] = "Revit works on one thread: no tasks", ["Thread"] = "Revit works on one thread: no threads", ["DisplayUnitType"] = "gone since Revit 2022. Use UnitTypeId", ["Marshal"] = "this reaches below the safe part of C#", ["Registry"] = "a script cannot see this PC's settings",
        };
        static void Says(Diagnostic d, SemanticModel m, CompilationUnitSyntax root, int from, int to, Found f)
        {
            var at = d.Location.SourceSpan.Start; var pos = d.Location.GetMappedLineSpan().StartLinePosition; int line = pos.Line + 1, column = pos.Character + 1; var words = d.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
            if (at < from) { line = 1; column = 1; } else if (at > to) { var l = root.SyntaxTree.GetText().Lines; line = l.IndexOf(to) - l.IndexOf(from) + 1; column = 1; }
            if (d.Id is "CS0612" or "CS0618") { f.Note(line, "Old: " + words.Replace(" is obsolete", " is on its way out")); return; } if (d.Severity != DiagnosticSeverity.Error) return;
            if (Plain.TryGetValue(d.Id, out var own) && own != null) words = own; var node = at >= from && at < to ? root.FindToken(at).Parent : null; List<object> near = null;
            // System.Net.Http.HttpClient and the like: not given to the compiler at all, so say why instead of "not found"
            if (d.Id is "CS1069" or "CS0234") { var whole = node?.AncestorsAndSelf().TakeWhile(x => x is NameSyntax or MemberAccessExpressionSyntax).LastOrDefault()?.ToString().Split('(', '<')[0]; if (whole != null && Regex.IsMatch(whole, @"^(global::)?(System|Microsoft)\.")) { whole = whole.Replace("global::", ""); var why = Rules.Instead(whole); f.Refuse(line, whole, why); f.Error(line, column, d.Id, $"\"{whole}\": {why}."); return; } }
            if (d.Id == "CS1061" && node?.AncestorsAndSelf().OfType<SimpleNameSyntax>().FirstOrDefault()?.Identifier.ValueText is string call0 && Known.TryGetValue(call0, out var no)) { f.Refuse(line, call0, no); f.Error(line, column, d.Id, $"\"{call0}\": {no}."); return; }
            if (node != null) switch (d.Id)
                {
                    case "CS1061": case "CS0117": { var n = node.AncestorsAndSelf().OfType<SimpleNameSyntax>().FirstOrDefault(); var t = Owner(n, m); if (n != null && t != null) { near = Near.Members(rules, t, n.Identifier.ValueText); words = $"{Near.Say(t)} has no \"{n.Identifier.ValueText}\"" + (Near.Below(empty, rules, t, n.Identifier.ValueText) is { Count: > 0 } below ? $", but {string.Join(", ", below)} {(below.Count == 1 ? "has" : "have")}. Add .Cast<{below[0]}>() behind the collector, or ({below[0]}) in front." : near.Count > 0 ? $". Close to it: {string.Join(", ", near.Take(4))}." : "."); } break; }
                    case "CS0246": case "CS0103": case "CS0234":
                        { var n = node.AncestorsAndSelf().OfType<SimpleNameSyntax>().FirstOrDefault(); var name = n?.Identifier.ValueText; if (name == null) break; if (Known.TryGetValue(name, out var k)) { f.Refuse(line, name, k); words = $"\"{name}\": {k}."; break; } near = Near.Types(empty, rules, name); if (d.Id == "CS0103") near.InsertRange(0, m.LookupSymbols(at).Where(s => s is ILocalSymbol or IParameterSymbol or IMethodSymbol && s.DeclaringSyntaxReferences.Length > 0 && Near.Far(s.Name, name) <= 2).Select(s => (object)s.Name)); words = $"There is no \"{name}\"" + (d.Id == "CS0234" ? " there" : " known here") + (near.Count > 0 ? $". Close to it: {string.Join(", ", near.Take(4))}." : "."); break; }
                    case "CS1501": case "CS1503": case "CS1502": case "CS7036": case "CS1729": case "CS1739": case "CS0411": case "CS0121":
                        { var call = node.AncestorsAndSelf().FirstOrDefault(x => x is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax); if (call != null) { near = Near.Forms(rules, m, call); if (near.Count > 0) words = words.TrimEnd('.') + ". It is written: " + string.Join("  or  ", near.Take(3)); } break; }
                }
            f.Error(line, column, d.Id, words, near);
        }
        static ITypeSymbol Owner(SimpleNameSyntax n, SemanticModel m) => n?.Parent switch { MemberAccessExpressionSyntax a when a.Name == n => m.GetTypeInfo(a.Expression).Type ?? m.GetSymbolInfo(a.Expression).Symbol as ITypeSymbol, MemberBindingExpressionSyntax b => b.Ancestors().OfType<ConditionalAccessExpressionSyntax>().Select(x => m.GetTypeInfo(x.Expression).Type).FirstOrDefault(), AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { Parent: ExpressionSyntax o } } => m.GetTypeInfo(o).Type, _ => null };

        static void Inputs(SyntaxTree tree, List<object> names, Found f)
        {
            foreach (var e in tree.GetRoot().DescendantNodes().OfType<ElementAccessExpressionSyntax>()) if (e.Expression is IdentifierNameSyntax { Identifier.ValueText: "inputs" } && e.ArgumentList.Arguments.Count == 1 && e.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax { Token.Value: string s } && !names.Contains(s) && !(e.Parent is AssignmentExpressionSyntax a && a.Left == e)) f.Note(Line(e), $"There is no input \"{s}\". The task gives: {(names.Count == 0 ? "none" : string.Join(", ", names))}.");
        }

        // ---------- the file that runs ----------
        // Not optimized: an error then names the right line, and the time goes into Revit anyway.
        static byte[] Guarded(Checked c)
        {
            var root = new Guard(c.C.GetSemanticModel(c.Tree)).Visit(c.Tree.GetRoot()); var tree = CSharpSyntaxTree.Create((CSharpSyntaxNode)root, Parse, "", Encoding.UTF8);
            var comp = CSharpCompilation.Create("bimja_script_" + Guid.NewGuid().ToString("N"), new[] { tree, CSharpSyntaxTree.ParseText(Guard.Source, Parse, "", Encoding.UTF8) }, refs, Compile.WithOptimizationLevel(OptimizationLevel.Debug)); var file = new MemoryStream(); var r = comp.Emit(file, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded), cancellationToken: late);
            if (!r.Success) throw new AgentException("The script is fine, but it could not be prepared for running: " + r.Diagnostics.First(d => d.Severity == DiagnosticSeverity.Error).GetMessage(System.Globalization.CultureInfo.InvariantCulture) + " Write that part in a simpler way.");
            // the guard changes the text, so what runs is looked at once more
            var bad = new List<string>(); Compiled.Look(file.ToArray(), comp, rules, (l, n, w) => bad.Add(n + ": " + w), new Uses()); if (bad.Count > 0) throw new AgentException("The script was refused after it was prepared for running. " + bad[0]); return file.ToArray();
        }

        // ---------- reading the text ----------
        /// <summary>Goes through the names in the script. Gives the line of what the compiled file will refuse anyway, and stops the few things that file cannot show.</summary>
        sealed class Walk
        {
            readonly SemanticModel m; readonly Found f; readonly Uses uses; readonly int from, to;
            public Walk(SemanticModel model, Found found, Uses u, int a, int b) { m = model; f = found; uses = u; from = a; to = b; }
            public void Go(SyntaxNode root)
            {
                int heavy = 0;
                foreach (var n in root.DescendantNodes(TextSpan.FromBounds(from, to)))
                {
                    if (n.SpanStart < from || n.SpanStart >= to) continue; var line = Line(n);
                    switch (n)
                    {
                        case SimpleNameSyntax s: Name(s, line); break;
                        case BaseObjectCreationExpressionSyntax o: Use(m.GetSymbolInfo(o).Symbol, line, true); if (m.GetTypeInfo(o).Type is ITypeParameterSymbol) f.Refuse(line, "new T()", "a script cannot create objects by type"); break;
                        case ElementAccessExpressionSyntax or ElementBindingExpressionSyntax: Use(m.GetSymbolInfo(n).Symbol, line, true, Written((ExpressionSyntax)n)); break;
                        case BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or AssignmentExpressionSyntax: Use(m.GetSymbolInfo(n).Symbol, line, false); break;
                        case CastExpressionSyntax x: Use(m.GetConversion(x.Expression).MethodSymbol, line, false); break;
                        case InitializerExpressionSyntax i when i.IsKind(SyntaxKind.CollectionInitializerExpression): foreach (var e in i.Expressions) Use(m.GetCollectionInitializerSymbolInfo(e).Symbol, line, false); break;
                        case ForEachStatementSyntax l: var fe = m.GetForEachStatementInfo(l); Use(fe.GetEnumeratorMethod, line, false); Use(fe.CurrentProperty, line, false); break;
                        case UsingStatementSyntax u: if (u.Expression != null) Disposes(u.Expression, line); else foreach (var v in u.Declaration.Variables) Disposes(v.Initializer?.Value, line); break;
                        case LocalDeclarationStatementSyntax d when d.UsingKeyword.IsKind(SyntaxKind.UsingKeyword): foreach (var v in d.Declaration.Variables) Disposes(v.Initializer?.Value, line); break;
                    }
                    if (n is ExpressionSyntax ex and not SimpleNameSyntax || n is VariableDeclaratorSyntax or SingleVariableDesignationSyntax or ForEachStatementSyntax)
                    {
                        var t = n is ExpressionSyntax ? m.GetTypeInfo(n).Type : (m.GetDeclaredSymbol(n) as ILocalSymbol)?.Type; if (t == null) continue; if (t.TypeKind == TypeKind.Dynamic) f.Refuse(line, "dynamic", rules.Type(t));
                        // a value made of values made of values is copied whole, and can be larger than the room Revit's thread has
                        var w = Weight(t, 0); if (w > 4) heavy += w; if (w > 64 || heavy > 4000) { f.Refuse(line, "( , )", "values inside values inside values take too much room. Use a list or new { }"); heavy = 0; }
                    }
                    if (n is InvocationExpressionSyntax c && m.GetSymbolInfo(c).Symbol is IMethodSymbol s2)
                    {
                        if (s2.Name.StartsWith("ThenBy", StringComparison.Ordinal) && s2.ContainingType?.Name == "Enumerable" && !(c.Expression is MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax b } && m.GetSymbolInfo(b).Symbol?.Name is "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or "Order" or "OrderDescending")) f.Refuse(line, s2.Name, "write ThenBy directly behind OrderBy: list.OrderBy(...).ThenBy(...)");
                        // a generic function that calls itself with a bigger type each time never ends for the runtime
                        if (s2.MethodKind == MethodKind.LocalFunction && s2.TypeArguments.Any(a => a is not ITypeParameterSymbol && Holds(a))) f.Refuse(line, s2.Name + "<>", "a generic function cannot call itself with a type made of its own type");
                    }
                }
            }
            static bool Holds(ITypeSymbol t) => t is ITypeParameterSymbol || t is IArrayTypeSymbol a && Holds(a.ElementType) || t is INamedTypeSymbol n && (n.TypeArguments.Any(Holds) || n.IsAnonymousType && n.GetMembers().OfType<IPropertySymbol>().Any(p => Holds(p.Type)));
            static int Weight(ITypeSymbol t, int deep) => deep > 12 ? 999 : t is INamedTypeSymbol { IsValueType: true } n && n.TypeArguments.Length > 0 ? n.TypeArguments.Sum(a => Weight(a, deep + 1)) : 1;

            void Name(SimpleNameSyntax s, int line)
            {
                var i = m.GetSymbolInfo(s); var y = i.Symbol ?? (i.CandidateSymbols.Length > 0 ? i.CandidateSymbols[0] : null); if (y == null) return; if (s.IsVar && s.Identifier.ValueText == "var") return; if (y is IDynamicTypeSymbol) { f.Refuse(line, "dynamic", rules.Type(y as ITypeSymbol)); return; }
                if (y is INamespaceSymbol) return; if (y is IMethodSymbol { MethodKind: MethodKind.Constructor }) y = y.ContainingType; Use(y, line, true, Written(s));
            }
            // = += ++ on a property, also inside new X { P = ... }, and out/ref
            static bool Written(ExpressionSyntax e) { while (e.Parent is MemberAccessExpressionSyntax a && a.Name == e || e.Parent is MemberBindingExpressionSyntax or ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent; return e.Parent is AssignmentExpressionSyntax x && x.Left == e || e.Parent is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } || e.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } || e.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax { Parent: AssignmentExpressionSyntax } }; }

            void Use(ISymbol s, int line, bool named, bool written = false)
            {
                if (s == null) return; if (written && s is IPropertySymbol { SetMethod: { } set }) s = set; s = Rules.Base(s); var why = rules.Member(s);
                // Dispose through the interface: the thing behind it could be the document
                if (why == null && s is IMethodSymbol { Name: "Dispose", ContainingType.Name: "IDisposable" } && named) why = "a script cannot dispose something it does not know. Use using (var x = new ...)";
                if (why != null) { if (!named && Rules.ByCompiler(s)) return; f.Refuse(line, Uses.Say(s), why); } else uses.Add(s, line);
            }
            /// <summary>"using" is an ordinary interface call in the compiled file, so what it closes has to be judged here.</summary>
            void Disposes(ExpressionSyntax e, int line)
            {
                var t = e == null ? null : m.GetTypeInfo(e).Type; if (t == null || t.TypeKind == TypeKind.Error) return; while (e is ParenthesizedExpressionSyntax p) e = p.Expression; if (e is BaseObjectCreationExpressionSyntax) return;
                if (t.TypeKind is not (TypeKind.Class or TypeKind.Struct) || t.SpecialType == SpecialType.System_Object || t.Name == "Document") f.Refuse(line, "using", "\"using\" closes what it holds at the end, and that could be the document. Use it only with new ...");
            }
        }
    }
}
