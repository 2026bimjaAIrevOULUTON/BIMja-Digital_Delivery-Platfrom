// The second look, at the compiled file. Everything the script's own code touches stands in its reference tables, however the text was written
// (method groups, implicit conversions, patterns, casts). What is not on the list there is refused.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace BIMja.Script
{
    /// <summary>What of the Revit API a script uses, and whether it changes the model.</summary>
    internal sealed class Uses
    {
        public readonly List<string> Names = new(); public readonly List<(string Name, int Line)> Changing = new(); bool unsure;
        public object Changes => Changing.Count > 0 ? true : unsure ? "unknown" : false;
        public static string Say(ISymbol s)
        {
            if (s is ITypeSymbol t) return t.Name; var m = s as IMethodSymbol; var of = m?.AssociatedSymbol ?? s; if (m?.MethodKind == MethodKind.Constructor) return "new " + s.ContainingType.Name;
            return $"{s.ContainingType?.Name}.{(of is IPropertySymbol { IsIndexer: true } ? "[]" : m is { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } ? "operator" : of.Name)}{(m?.MethodKind == MethodKind.PropertySet && !of.Name.StartsWith("this", StringComparison.Ordinal) ? " (set)" : "")}";
        }
        static readonly Regex Reads = new("^(get_|Get|LookupParameter$|Is|Has|Can|As|To|Find|Compute|Calculate|Evaluate|Contains|Convert|Of|Where|Not|Intersect|Union|Except|Exclude|First|Try|Are|Do|Distance|Angle|Cross|Dot|Normalize|Negate|Add$|Subtract|Multiply|Divide|Project|Tessellate|Clone|Equal|Equals|Parse|Format|Close$|Contain|Triangulate|Reverse|Move(Next)|Reset|Next|Passes|Supports|Uses|Allows|Needs|Matches|Compare|Refers|Extract|Dispose|Validate)");
        static readonly HashSet<string> Value = new(StringComparer.Ordinal) { "GeometryCreationUtilities", "BooleanOperationsUtils", "SolidUtils", "UnitUtils", "UnitFormatUtils", "ParameterFilterRuleFactory", "Transform", "ExportUtils", "LabelUtils", "Plane", "Frame", "FacetingUtils", "GeometryElement", "CurveUV", "BoundingBoxUV" };
        static bool Is(ITypeSymbol t, string name) { for (; t != null; t = t.BaseType) if (t.Name == name) return true; return false; }

        public void Add(ISymbol s, int line)
        {
            if (s is ITypeSymbol || s?.ContainingType == null || !Rules.Full(s.ContainingType).StartsWith("Autodesk.", StringComparison.Ordinal) || s.ContainingType.TypeKind == TypeKind.Enum) return; var name = Say(s); if (!Names.Contains(name)) Names.Add(name);
            var t = s.ContainingType; var m = s as IMethodSymbol; if (m == null || m.MethodKind is MethodKind.Constructor or MethodKind.PropertyGet or MethodKind.UserDefinedOperator or MethodKind.Conversion) return;
            // geometry, options and filters live in the script until they are handed to the model
            var own = Is(t, "GeometryObject") || Is(t, "Surface") || Is(t, "ElementFilter") || Is(t, "FilterRule") || Is(t, "FilteredElementCollector") || Value.Contains(t.Name) || !Is(t, "Element") && t.Name != "Document" && t.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public); var bare = m.Name.StartsWith("set_", StringComparison.Ordinal) ? "Set" : m.Name;
            var withDoc = m.IsStatic && m.Parameters.Any(p => p.Type.Name == "Document" || Is(p.Type, "Element")); if (own && !withDoc || Reads.IsMatch(bare) && !(bare is "Add" && t.ContainingNamespace.Name == "Creation")) return;
            if (Regex.IsMatch(bare, "^(Set|Create|New|Copy|Move|Rotate|Mirror|Delete|Add|Remove|Insert|Change|Rename|Clear|Join|Unjoin|Switch|Flip|Place|Apply|Duplicate|Convert|Hide|Unhide|Attach|Detach|Connect|Disconnect|Regenerate|Activate|Make|Merge|Split|Group|Ungroup|Pin|Reset|Enable|Disable|Associate|Dissociate|Update|Transfer|Array|Lock|Unlock|Cut|Swap|Edit|Break|Combine|Sort|Reorder|Override|Isolate|Hide)") || m.ReturnsVoid) { if (!Changing.Any(c => c.Name == name)) Changing.Add((name, line)); } else unsure = true;
        }
    }

    internal static class Compiled
    {
        public static void Look(byte[] file, Compilation comp, Rules rules, Action<int, string, string> refuse, Uses uses)
        {
            using var pe = new PEReader(new MemoryStream(file)); var m = pe.GetMetadataReader(); var own = comp.Assembly;
            void No(string name, string words) => refuse(0, name, words);
            foreach (var h in m.TypeReferences) { var full = Name(m, h); var t = Type(comp, full, Scope(m, h)); if (t == null) { No(full, "it could not be looked up"); continue; } Judge(t); }
            foreach (var h in m.MemberReferences)
            {
                var r = m.GetMemberReference(h); var name = m.GetString(r.Name); INamedTypeSymbol t = null; var p = r.Parent; if (p.Kind == HandleKind.TypeSpecification) { var b = m.GetBlobReader(m.GetTypeSpecification((TypeSpecificationHandle)p).Signature); var k = b.ReadSignatureTypeCode(); if (k is SignatureTypeCode.Array or SignatureTypeCode.SZArray) continue; if (k != SignatureTypeCode.GenericTypeInstance) { No(name, "it could not be looked up"); continue; } b.ReadByte(); p = b.ReadTypeHandle(); }
                if (p.Kind is HandleKind.TypeDefinition or HandleKind.MethodDefinition) continue; if (p.Kind == HandleKind.TypeReference) t = Type(comp, Name(m, (TypeReferenceHandle)p), Scope(m, (TypeReferenceHandle)p)); if (t == null) { No(name, "it could not be looked up"); continue; }
                var all = Members(t, name).ToList(); ISymbol hit = null;
                if (r.GetKind() == MemberReferenceKind.Field) hit = all.OfType<IFieldSymbol>().FirstOrDefault(); else { var sig = r.DecodeMethodSignature(new Words(m), null); var want = sig.GenericParameterCount + "(" + string.Join(",", sig.ParameterTypes) + ")" + (name is "op_Implicit" or "op_Explicit" ? sig.ReturnType : ""); hit = all.OfType<IMethodSymbol>().FirstOrDefault(x => x.Arity + "(" + string.Join(",", x.Parameters.Select(q => Sig(q.Type) + (q.RefKind == RefKind.None ? "" : "&"))) + ")" + (name is "op_Implicit" or "op_Explicit" ? Sig(x.ReturnType) : "") == want); }
                if (hit == null) { No(t.Name + "." + name, "it could not be looked up"); continue; } Judge(hit);
            }
            // nothing but managed code of our own frame: no calls into Windows, no other files, nothing that runs at load or at clean-up
            if (m.GetTableRowCount(TableIndex.ModuleRef) > 0 || m.GetTableRowCount(TableIndex.ImplMap) > 0 || m.GetTableRowCount(TableIndex.File) > 0 || m.GetTableRowCount(TableIndex.ManifestResource) > 0 || m.GetTableRowCount(TableIndex.FieldLayout) > 0) No("native code", "a script cannot call Windows or other files");
            foreach (var h in m.MethodDefinitions) { var d = m.GetMethodDefinition(h); var n = m.GetString(d.Name); if (n == "Finalize" || n == ".cctor" && m.GetString(m.GetTypeDefinition(d.GetDeclaringType()).Name) == "<Module>") No(n, "code cannot run at load or at clean-up"); }

            void Judge(ISymbol s)
            {
                if (SymbolEqualityComparer.Default.Equals(s.ContainingAssembly, own)) return; s = Rules.Base(s); var why = rules.Member(s);
                if (why == null) { uses.Add(s, 0); return; } if (Rules.ByCompiler(s)) return; No(Uses.Say(s), why);
            }
        }
        static IEnumerable<ISymbol> Members(INamedTypeSymbol t, string name) { for (var b = t; b != null; b = b.BaseType) foreach (var x in b.GetMembers(name)) yield return x.OriginalDefinition; if (t.TypeKind == TypeKind.Interface) foreach (var i in t.AllInterfaces) foreach (var x in i.GetMembers(name)) yield return x.OriginalDefinition; }

        static string Name(MetadataReader m, TypeReferenceHandle h) { var r = m.GetTypeReference(h); if (r.ResolutionScope.Kind == HandleKind.TypeReference) return Name(m, (TypeReferenceHandle)r.ResolutionScope) + "+" + m.GetString(r.Name); var ns = m.GetString(r.Namespace); return ns == "" ? m.GetString(r.Name) : ns + "." + m.GetString(r.Name); }
        static string Scope(MetadataReader m, TypeReferenceHandle h) { var r = m.GetTypeReference(h); return r.ResolutionScope.Kind == HandleKind.TypeReference ? Scope(m, (TypeReferenceHandle)r.ResolutionScope) : r.ResolutionScope.Kind == HandleKind.AssemblyReference ? m.GetString(m.GetAssemblyReference((AssemblyReferenceHandle)r.ResolutionScope).Name) : ""; }
        static INamedTypeSymbol Type(Compilation c, string full, string assembly) { var l = c.GetTypesByMetadataName(full); return l.FirstOrDefault(t => t.ContainingAssembly.Name == assembly) ?? (l.Length == 1 ? l[0] : null); }

        // ---------- one way to write a signature, from the compiled file and from the compiler ----------
        static string Sig(ITypeSymbol t)
        {
            switch (t)
            {
                case IArrayTypeSymbol a: return Sig(a.ElementType) + (a.Rank == 1 ? "[]" : "[" + a.Rank + "]"); case ITypeParameterSymbol p: return (p.TypeParameterKind == TypeParameterKind.Method ? "!!" : "!") + Place(p); case IPointerTypeSymbol x: return Sig(x.PointedAtType) + "*"; case IDynamicTypeSymbol: return "System.Object";
                case INamedTypeSymbol n: if (n.IsTupleType) n = n.TupleUnderlyingType ?? n; var args = new List<ITypeSymbol>(); for (var o = n; o != null; o = o.ContainingType) args.InsertRange(0, o.TypeArguments); return Rules.Full(n) + (args.Count == 0 ? "" : "<" + string.Join(",", args.Select(Sig)) + ">"); default: return "?";
            }
        }
        static int Place(ITypeParameterSymbol p) { int n = p.Ordinal; if (p.TypeParameterKind == TypeParameterKind.Type) for (var o = p.ContainingType?.ContainingType; o != null; o = o.ContainingType) n += o.TypeParameters.Length; return n; }
        sealed class Words : ISignatureTypeProvider<string, object>
        {
            readonly MetadataReader m; public Words(MetadataReader r) { m = r; }
            public string GetPrimitiveType(PrimitiveTypeCode c) => "System." + c; public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => Name(r, h); public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => "own"; public string GetTypeFromSpecification(MetadataReader r, object g, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, g);
            public string GetSZArrayType(string e) => e + "[]"; public string GetArrayType(string e, ArrayShape s) => e + "[" + s.Rank + "]"; public string GetByReferenceType(string e) => e + "&"; public string GetPointerType(string e) => e + "*"; public string GetPinnedType(string e) => e; public string GetModifiedType(string mod, string t, bool req) => t; public string GetFunctionPointerType(MethodSignature<string> s) => "fn";
            public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">"; public string GetGenericMethodParameter(object g, int i) => "!!" + i; public string GetGenericTypeParameter(object g, int i) => "!" + i;
        }
    }

    /// <summary>The real names closest to a wrong one, from the API that is really there.</summary>
    internal static class Near
    {
        static readonly SymbolDisplayFormat Form = new(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes, genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters, memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeContainingType, parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeOptionalBrackets, miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);
        public static string Say(ITypeSymbol t) => t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        public static int Far(string a, string b)
        {
            a = a.ToLowerInvariant(); b = b.ToLowerInvariant(); var d = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++) { int up = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { int keep = d[j]; d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), up + (a[i - 1] == b[j - 1] ? 0 : 1)); up = keep; } }
            return d[b.Length];
        }
        // shared words of a name count more than letters: "GetLevel" is close to "LevelId"
        static readonly Regex Parts = new(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+");
        static double Score(string have, string want) { var a = Parts.Matches(have).Select(x => x.Value.ToLowerInvariant()).Where(x => x is not ("get" or "set" or "is")).ToHashSet(); var b = Parts.Matches(want).Select(x => x.Value.ToLowerInvariant()).Where(x => x is not ("get" or "set" or "is")).ToHashSet(); double both = a.Count(x => b.Contains(x) || b.Any(y => x.Length > 3 && y.Length > 3 && (x.StartsWith(y) || y.StartsWith(x)))); return both / Math.Max(1, a.Union(b).Count()) + 1 - (double)Far(have, want) / Math.Max(have.Length, want.Length); }
        static List<object> Best(IEnumerable<string> names, string want, int n) => names.Distinct().Select(x => (x, s: Score(x, want))).Where(x => x.s > 0.55).OrderByDescending(x => x.s).ThenBy(x => x.x, StringComparer.Ordinal).Take(n).Select(x => (object)x.x).ToList();

        public static List<object> Members(Rules rules, ITypeSymbol t, string want)
        {
            var all = new List<ISymbol>(); for (var b = t; b != null; b = b.BaseType) all.AddRange(b.GetMembers()); if (t.TypeKind == TypeKind.Interface) foreach (var i in t.AllInterfaces) all.AddRange(i.GetMembers());
            return Best(all.Where(m => m.DeclaredAccessibility == Accessibility.Public && m.CanBeReferencedByName && rules.Member(m) == null).Select(m => m.Name), want, 6);
        }
        static List<(string Name, INamedTypeSymbol T)> types; static Compilation of;
        /// <summary>A collector gives plain elements: the kinds below them that do have the member.</summary>
        public static List<string> Below(Compilation c, Rules rules, ITypeSymbol t, string name)
        {
            if (Rules.Full(t) is not ("Autodesk.Revit.DB.Element" or "Autodesk.Revit.DB.ElementType" or "Autodesk.Revit.DB.HostObject" or "Autodesk.Revit.DB.View" or "Autodesk.Revit.DB.GeometryObject" or "Autodesk.Revit.DB.Curve" or "Autodesk.Revit.DB.Location" or "Autodesk.Revit.DB.SpatialElement")) return null;
            All(c, rules); return types.Where(x => { for (var b = x.T.BaseType; b != null; b = b.BaseType) if (Rules.Full(b) == Rules.Full(t)) return x.T.GetMembers(name).Any(m => m.DeclaredAccessibility == Accessibility.Public && rules.Member(m) == null); return false; }).Select(x => x.Name).Take(4).ToList();
        }
        public static List<object> Types(Compilation c, Rules rules, string want) { All(c, rules); return Best(types.Select(t => t.Name), want, 5); }
        static void All(Compilation c, Rules rules)
        {
            if (of != c) { var l = new List<(string, INamedTypeSymbol)>(); void Space(INamespaceSymbol n) { foreach (var t in n.GetTypeMembers()) if (t.DeclaredAccessibility == Accessibility.Public && rules.Type(t) == null) l.Add((t.Name, t)); foreach (var x in n.GetNamespaceMembers()) Space(x); } Space(c.GetTypeByMetadataName("Autodesk.Revit.DB.Document").ContainingAssembly.GlobalNamespace); types = l; of = c; }
        }
        /// <summary>How a call is written: its real forms, the ones with a near number of arguments first.</summary>
        public static List<object> Forms(Rules rules, SemanticModel m, SyntaxNode call)
        {
            var i = m.GetSymbolInfo(call); var l = i.Symbol != null ? new[] { i.Symbol }.ToList() : i.CandidateSymbols.ToList(); if (l.Count == 0 && call is Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax v) l = m.GetMemberGroup(v.Expression).ToList(); if (l.Count == 0 && call is Microsoft.CodeAnalysis.CSharp.Syntax.BaseObjectCreationExpressionSyntax o && m.GetTypeInfo(o).Type is INamedTypeSymbol t) l = t.InstanceConstructors.Cast<ISymbol>().ToList(); if (l.Count > 0 && l[0] is IMethodSymbol { MethodKind: MethodKind.Ordinary } first && first.ContainingType != null && first.ReducedFrom == null) l = first.ContainingType.GetMembers(first.Name).ToList();
            var n = call.ChildNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentListSyntax>().FirstOrDefault()?.Arguments.Count ?? 0; return l.OfType<IMethodSymbol>().Where(x => x.DeclaredAccessibility == Accessibility.Public && rules.Member(x) == null).OrderBy(x => Math.Abs(x.Parameters.Length - n)).Take(4).Select(x => (object)x.ToDisplayString(Form)).ToList();
        }
    }
}
