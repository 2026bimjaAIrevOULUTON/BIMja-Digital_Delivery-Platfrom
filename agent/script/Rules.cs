// What a script may use. Everything is refused unless it is on a list here: single types and members of .NET, the model side of the
// Revit API, and of that only names a person has looked at (revit-members.txt, made with "dotnet run -- names" in tests/script).
// The rules below decide by meaning (a file name, another document, an event), so a new overload of a known name is judged too.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace BIMja.Script
{
    internal sealed class Rules
    {
        // ---------- .NET ----------
        // "*" is the whole type. Constructors are ".ctor", operators by their metadata name.
        const string Net = @"
System.Object: .ctor ToString Equals GetHashCode GetType ReferenceEquals
System.String: * -Intern -IsInterned -GetPinnableReference
System.Char: *
System.Boolean: *
System.Byte: *
System.SByte: *
System.Int16: *
System.UInt16: *
System.Int32: *
System.UInt32: *
System.Int64: *
System.UInt64: *
System.Single: *
System.Double: *
System.Decimal: *
System.Void: *
System.Math: *
System.MathF: *
System.Guid: *
System.DateTime: *
System.DateTimeKind: *
System.DateTimeOffset: *
System.DateOnly: *
System.TimeOnly: *
System.TimeSpan: *
System.DayOfWeek: *
System.Version: *
System.Random: *
System.HashCode: *
System.Convert: *
System.Nullable: *
System.Nullable`1: *
System.Index: *
System.Range: *
System.StringComparison: *
System.StringComparer: *
System.StringSplitOptions: *
System.MidpointRounding: *
System.TypeCode: *
System.IFormatProvider: *
System.IFormattable: *
System.IComparable: *
System.IComparable`1: *
System.IEquatable`1: *
System.IConvertible: *
System.ValueType: ToString Equals GetHashCode
System.Enum: ToString Equals GetHashCode CompareTo HasFlag Parse TryParse GetName GetNames GetValues IsDefined
System.Array: Length LongLength Rank GetLength GetLowerBound GetUpperBound GetEnumerator GetValue Clone CopyTo Copy Clear Sort Reverse Resize IndexOf LastIndexOf Find FindAll FindIndex FindLast FindLastIndex Exists TrueForAll ForEach ConvertAll Empty Fill BinarySearch AsReadOnly
System.Reflection.MemberInfo: Name
System.Type: Name FullName Equals ToString GetHashCode IsInstanceOfType IsAssignableFrom op_Equality op_Inequality
System.Delegate: op_Equality op_Inequality
System.Tuple: *
System.IDisposable: *
System.Environment: NewLine
System.Diagnostics.Stopwatch: *
System.Text.StringBuilder: *
System.Text.StringBuilder+AppendInterpolatedStringHandler: *
System.Runtime.CompilerServices.DefaultInterpolatedStringHandler: *
System.Text.NormalizationForm: *
System.Globalization.CultureInfo: InvariantCulture CurrentCulture GetCultureInfo Name TextInfo NumberFormat -set
System.Globalization.TextInfo: ToTitleCase ToUpper ToLower
System.Globalization.NumberFormatInfo: InvariantInfo CurrentInfo NumberDecimalSeparator -set
System.Globalization.DateTimeFormatInfo: InvariantInfo
System.Globalization.NumberStyles: *
System.Globalization.DateTimeStyles: *
System.Text.RegularExpressions.Regex: .ctor IsMatch Match Matches Replace Split Escape Unescape Count ToString GetGroupNames GetGroupNumbers GroupNumberFromName GroupNameFromNumber
System.Text.RegularExpressions.RegexOptions: *
System.Text.RegularExpressions.Capture: *
System.Text.RegularExpressions.CaptureCollection: *
System.Text.RegularExpressions.Group: *
System.Text.RegularExpressions.GroupCollection: *
System.Text.RegularExpressions.Match: *
System.Text.RegularExpressions.MatchCollection: *
System.Text.RegularExpressions.MatchEvaluator: .ctor Invoke
System.Text.RegularExpressions.RegexMatchTimeoutException: .ctor Message
System.Linq.Enumerable: *
System.Linq.IGrouping`2: *
System.Linq.IOrderedEnumerable`1: *
System.Linq.ILookup`2: *
System.Linq.Lookup`2: *
System.Collections.IEnumerable: *
System.Collections.IEnumerator: *
System.Collections.ICollection: *
System.Collections.IList: *
System.Collections.IDictionary: *
System.Collections.IDictionaryEnumerator: *
System.Collections.IComparer: *
System.Collections.IEqualityComparer: *
System.Collections.DictionaryEntry: *
System.Collections.ObjectModel.ReadOnlyCollection`1: *
System.Collections.ObjectModel.ReadOnlyDictionary`2: *
System.Collections.ObjectModel.Collection`1: *";

        // What the compiler puts in by itself (text with {}, lists in [], switch, iterators). Never when the script writes the name.
        const string Compiler = @"
System.Runtime.CompilerServices.DefaultInterpolatedStringHandler: AppendFormatted
System.Runtime.CompilerServices.CompilerGeneratedAttribute: .ctor
System.Runtime.CompilerServices.CompilationRelaxationsAttribute: .ctor
System.Runtime.CompilerServices.RuntimeCompatibilityAttribute: .ctor
System.Runtime.CompilerServices.RefSafetyRulesAttribute: .ctor
System.Runtime.CompilerServices.NullableAttribute: .ctor
System.Runtime.CompilerServices.NullableContextAttribute: .ctor
System.Runtime.CompilerServices.NullablePublicOnlyAttribute: .ctor
System.Runtime.CompilerServices.IsReadOnlyAttribute: .ctor
System.Runtime.CompilerServices.IsByRefLikeAttribute: .ctor
System.Runtime.CompilerServices.ScopedRefAttribute: .ctor
System.Runtime.CompilerServices.TupleElementNamesAttribute: .ctor
System.Runtime.CompilerServices.IteratorStateMachineAttribute: .ctor
System.Runtime.CompilerServices.InlineArrayAttribute: .ctor
System.Runtime.CompilerServices.ExtensionAttribute: .ctor
System.Runtime.CompilerServices.SwitchExpressionException: .ctor
System.Runtime.CompilerServices.RuntimeHelpers: InitializeArray GetSubArray CreateSpan EnsureSufficientExecutionStack
System.Runtime.CompilerServices.Unsafe: As Add AsRef
System.Runtime.InteropServices.MemoryMarshal: CreateSpan CreateReadOnlySpan
System.Runtime.InteropServices.CollectionsMarshal: SetCount AsSpan
System.Runtime.InteropServices.InAttribute: .ctor
System.Diagnostics.DebuggableAttribute: .ctor
System.Diagnostics.DebuggableAttribute+DebuggingModes: *
System.Diagnostics.DebuggerHiddenAttribute: .ctor
System.Diagnostics.DebuggerDisplayAttribute: .ctor Type
System.Diagnostics.DebuggerBrowsableAttribute: .ctor
System.Diagnostics.DebuggerBrowsableState: *
System.Diagnostics.CodeAnalysis.UnscopedRefAttribute: .ctor
System.Attribute: .ctor
System.AttributeUsageAttribute: .ctor AllowMultiple Inherited
System.AttributeTargets: *
System.ParamArrayAttribute: .ctor
System.Type: GetTypeFromHandle
System.RuntimeTypeHandle: *
System.RuntimeFieldHandle: *
System.Environment: CurrentManagedThreadId
System.Delegate: Combine Remove
System.MulticastDelegate: .ctor
System.Span`1: *
System.ReadOnlySpan`1: *
System.String: op_Implicit Concat CopyTo Create
System.Text.StringBuilder: Append
System.Text.StringBuilder+AppendInterpolatedStringHandler: AppendFormatted
System.Collections.Generic.List`1: .ctor
Microsoft.CodeAnalysis.EmbeddedAttribute: .ctor";

        static readonly Dictionary<string, string> InsteadOf = new(StringComparer.Ordinal) {
            ["System.IO"] = "a script cannot read or write files. Return the data, or use a ready export or import action", ["System.Net"] = "a script cannot use the network",
            ["System.Diagnostics"] = "a script cannot start or look at programs", ["System.Reflection"] = "a script cannot look up code by name", ["System.Runtime"] = "this reaches below the safe part of C#",
            ["System.Threading"] = "Revit works on one thread: no threads, tasks, timers or waiting", ["System.Windows"] = "a script cannot open windows. Use log(\"...\") or return the result", ["System.Drawing"] = "a script cannot use pictures or System.Drawing",
            ["System.Linq"] = "only the ordinary LINQ methods on lists can be used", ["System.Console"] = "there is no console. Use log(\"...\")", ["System.Environment"] = "a script cannot see or change this PC's settings", ["System.Activator"] = "a script cannot create objects by type",
            ["System.AppDomain"] = "a script cannot look at the running program", ["System.AppContext"] = "a script cannot look at the running program", ["System.GC"] = "a script cannot steer memory", ["Microsoft"] = "a script cannot use dynamic or Windows parts", ["System.Text.Json"] = "return a dictionary or a list; BIMja writes the JSON",
            ["System.Delegate"] = "a script cannot look inside functions", ["System.Type"] = "of a type only the name and typeof(...) can be used", ["System.Attribute"] = "a script cannot use attributes",
        };
        static readonly HashSet<string> Delegates = new(StringComparer.Ordinal) { "Action", "Func", "Predicate", "Comparison", "Converter" };
        static readonly Dictionary<string, HashSet<string>> NetList = Table(Net), CompilerList = Table(Compiler);
        static Dictionary<string, HashSet<string>> Table(string s) => s.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(": ")).ToDictionary(p => p[0], p => new HashSet<string>(p[1].Split(' '), StringComparer.Ordinal), StringComparer.Ordinal);

        // ---------- Revit ----------
        static readonly string[] Spaces = { "Autodesk.Revit.DB", "Autodesk.Revit.DB.Architecture", "Autodesk.Revit.DB.Structure", "Autodesk.Revit.DB.Structure.StructuralSections", "Autodesk.Revit.DB.Mechanical", "Autodesk.Revit.DB.Plumbing", "Autodesk.Revit.DB.Electrical", "Autodesk.Revit.DB.Analysis", "Autodesk.Revit.Exceptions" };
        static readonly HashSet<string> CreationTypes = new(StringComparer.Ordinal) { "Document", "FamilyItemFactory", "ItemFactoryBase", "FamilyInstanceCreationData", "AreaCreationData" };
        static readonly (Regex Name, string Words)[] BadTypes = {
            (Rx(@"Transaction|TransactionGroup|SubTransaction|ITransactionFinalizer|TransactWithCentralOptions"), "BIMja opens the transaction and the undo step around the script. Leave transactions out"),
            (Rx(@"\w*EditScope|DataConversionMonitorScope"), "an edit scope cannot run inside BIMja's undo step"),
            (Rx(@"\w*Updater\w*|PerformanceAdviser\w*|IPerformance\w*|ExtElemChange\w*|\w*Registry|FailureDefinition|FailureDefinitionAccessor|CancellationListener|ITransient\w*"), "this stays active after the script ended"),
            (Rx(@"Failures(Accessor|Processor)|FailureHandlingOptions|IFailures\w*|FailuresPreprocessor"), "BIMja handles Revit's warnings and errors"),
            (Rx(@"ModelPath\w*|FilePath|ServerPath|TransmissionData|BasicFileInfo|External(File|Resource)\w*|IExternal\w*|\w*ServerInfo|\w*ServerIds|LinkOperations|\w*LinkOperations|\w*LinkOptions|LinkLoad\w*|LinkConversionData|IExtension"), "this reaches files or servers outside the model"),
            (Rx(@"Save\w*Options|WorksharingSaveAsOptions|OpenOptions|Relinquish\w*|SynchronizeWithCentralOptions|ReloadLatestOptions|DocumentSet\w*|\w*Callback\w*"), "a script cannot open, save, close or synchronize files"),
            (Rx(@"\w*(Export|Import)(Options|Context|Context2D|ContextBase)\w*|ImportOptions\w*|GenericImportOptions|I\w*Exporter|CustomExporter|ShapeImporter|Export(?!Utils$)\w+|ImportIFCOptions|I\w*RenderContext|I\w*ExportContext\w*|IFC\w*Template|IFCUserDefined\w*|IFCPropert\w*|IFCBuiltIn\w*|ParameterDownloadOptions|FamilySizeTableErrorInfo"), "a script cannot export or import. Use a ready export or import action"),
            (Rx(@"(I|InSession)?Print\w*|InSession\w*|ViewSheetSetting|PaperSize\w*|PaperSource\w*"), "a script cannot print. Use the ready print action"),
            (Rx(@"ImageTypeOptions|ImageBackgroundSettings|PointCloudType|TopographyLinkType|DefinitionFile|DefinitionGroups?|Definitions|ExternalDefinition(s|CreationOptions)|InCanvas\w*|ITemporary\w*|TemporaryGraphicsManager|\w*EntriesLoad\w*|KeyBasedTreeEntriesLoadContent|(Keynote|Classification)Entries|ReloadSwapOutInfo|ConfigurationReloadInfo"), "this reads or writes files outside the model"),
            (Rx(@"ColorOptions"), "this changes how Revit itself looks, not the model"),
            (Rx(@"Fabrication\w*"), "fabrication settings and jobs work with files outside the model"),
            (Rx(@"ViewSystemsAnalysisReport|SystemsAnalysisOptions|I\w+Server|I[A-Z]\w*Handler|IDataConversionMonitor|LoadedFamilyIntegrityCheck"), "this starts other programs or services"),
        };
        static Regex Rx(string s) => new("^(?:" + s + ")$", RegexOptions.CultureInvariant);

        // Refused by name, whatever the type and the overload.
        static readonly Dictionary<string, string> BadNames = new(StringComparer.Ordinal) {
            ["Document.PostFailure"] = "BIMja handles Revit's warnings and errors", ["Document.AcquireCoordinates"] = "this changes how this model and a linked file fit together; do it by hand", ["Document.PublishCoordinates"] = "this changes a linked file",
            ["Document.PrintManager"] = "a script cannot print. Use the ready print action", ["Document.Dispose"] = "a script cannot close or dispose the document", ["GeometryInstance.GetDocument"] = "a script stays in the open document",
            ["Element.SetEntity"] = "stored add-in data cannot be changed from a script", ["Document.MakeTransientElements"] = "this is not part of the model", ["Document.SetReferences"] = "this is not part of the model",
            ["RevitLinkType.RevertLocalUnloadStatus"] = "links are loaded and unloaded by hand or with a ready action", ["Document.EnableWorksharing"] = "worksharing is switched on by hand", ["TessellatedShapeBuilder.LogString"] = "use log(\"...\")", ["TessellatedShapeBuilder.LogInteger"] = "use log(\"...\")", ["ViewHVACLoadsReport.RunLoadsAnalysis"] = "this starts a calculation outside the undo step",
        };
        // Words of a name that say "outside the model": anywhere in it, or as its first word (Load is a verb there, and a weight or a current elsewhere).
        static readonly HashSet<string> Outside = new(StringComparer.Ordinal) {
            "Save", "Unload", "Reload", "Export", "Import", "Print", "Submit", "File", "Files", "Folder", "Directory", "Url", "Uri", "Urn", "Web", "Sync", "Synchronize", "Publish", "Download", "Upload", "Cloud", "Central", "Server", "Servers", "Unregister", "Registry",
            "Journal", "External", "Resource", "Resources", "Transmit", "Checkout", "Relinquish", "Transaction", "Updater", "Handler", "Callback", "Schema", "Entity", "Login", "Email",
        }, First = new(StringComparer.Ordinal) { "Load", "Link", "Open", "Close", "Run", "Execute", "Launch", "Register", "Process", "Post", "Send" };
        // Such a name that a person has looked at and that stays inside the model all the same.
        const string FineNames = @"
\*Load(Class|Case|Category|Nature|Name|Type|Set|Density|Summary|Unit)\w* \*Link(VisibilityType|ElementId|InstanceId|Index) \*(Open|Close)ConnectedFaceSet BooleanOperationsUtils\.\w+ \*\w*RevisionCloud\w* \*\w*LinkedFile(s|Status)\w* RevitLinkType\.Is\w+
\*\w*NumberingSchema\w* NumberingSchema\.\w+ NumberedReferenceInfo\.\w+ SpatialFieldManager\.\w+ ExportUtils\.\w+ EnergyDataSettings\.\w*Export\w* EnergyAnalysisDetailModel(Options)?\.\w+ OptionalFunctionalityUtils\.\w+
Document\.(IsReadOnlyFile|IsModelInCloud|HasAllChangesFromCentral|WorksharingCentralGUID) \*IsExternalFileReference \*\w*ExternalGeometry\w* \*ExternalId \*MinExternalAngleBetweenTriangles \*\w*ImportCategor\w* View3D\.(Can)?SaveOrientation\w* \*CanReload ImageType\.ExternalResourceType
WorksharingUtils\.GetCheckoutStatus BrowserOrganization\.GetFolderItems \*NewFootPrintRoof StructuralSection\w+\.\w+ DetailElementOrderUtils\.\w+ BalusterPlacement\.PostPattern Transform2D\.PostScale StairsType\.RunType RebarSpliceRules\.RunOutPosition CableTrayConduitBase\.RunId FunctionId\.File MechanicalSystem\.IsPressureDropServerMissing PipingSystem\.Is\w+ServerMissing";
        static readonly Regex Fine = Rx(string.Join("|", FineNames.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)));
        static readonly Regex Words = new(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+", RegexOptions.CultureInvariant), PathName = new(@"(?<!pro)file|(?<!\w)path|(?:file|folder|dir|image|link\w*|source|target|url)path|folder|directory|url|uri", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        readonly Dictionary<string, HashSet<string>> known; readonly bool all;
        readonly Dictionary<ISymbol, string> seen = new(SymbolEqualityComparer.Default);

        /// <summary>reviewed: the text of revit-members.txt; null: every name that passes the rules (only to make that file).</summary>
        public Rules(string reviewed) { all = reviewed == null; known = all ? null : Table(reviewed); }

        public static string Full(ITypeSymbol t)
        {
            if (t is IArrayTypeSymbol a) return Full(a.ElementType) + "[]"; var o = t.OriginalDefinition; if (o.ContainingType != null) return Full(o.ContainingType) + "+" + o.MetadataName;
            var ns = o.ContainingNamespace; return ns == null || ns.IsGlobalNamespace ? o.MetadataName : ns.ToDisplayString() + "." + o.MetadataName;
        }
        static INamedTypeSymbol Outer(INamedTypeSymbol t) { while (t.ContainingType != null) t = t.ContainingType; return t; }
        static bool Revit(ISymbol s) => s.ContainingAssembly?.Name.StartsWith("Revit", StringComparison.Ordinal) == true || (s.ContainingNamespace?.ToDisplayString() ?? "").StartsWith("Autodesk.", StringComparison.Ordinal);
        static bool Own(ISymbol s) => s.Locations.Any(l => l.IsInSource);

        // ---------- types ----------
        /// <summary>Why a type cannot be used; null when it can.</summary>
        public string Type(ITypeSymbol t)
        {
            switch (t)
            {
                case null: case IErrorTypeSymbol: case ITypeParameterSymbol: return null;
                case IDynamicTypeSymbol: return "\"dynamic\" cannot be checked. Use the real type";
                case IArrayTypeSymbol a: return Type(a.ElementType);
                case IPointerTypeSymbol: case IFunctionPointerTypeSymbol: return "pointers cannot be used";
                case INamedTypeSymbol n:
                    if (n.IsAnonymousType || n.IsTupleType) return n.IsTupleType ? n.TupleElements.Select(e => Type(e.Type)).FirstOrDefault(w => w != null) : null;
                    if (!seen.TryGetValue(n.OriginalDefinition, out var why)) seen[n.OriginalDefinition] = why = Named(n.OriginalDefinition);
                    return why ?? n.TypeArguments.Select(Type).FirstOrDefault(w => w != null);
                default: return "this kind of type cannot be used";
            }
        }
        string Named(INamedTypeSymbol t)
        {
            if (Own(t)) return null; if (Revit(t)) return RevitType(t);
            var full = Full(t); if (NetList.ContainsKey(full)) return null; var ns = t.ContainingNamespace.ToDisplayString();
            if (ns == "System" && t.ContainingType == null && (Delegates.Contains(t.Name) || t.Name == "Tuple" || t.Name == "ValueTuple")) return null;
            if (ns == "System.Collections.Generic") return null;
            if (ns == "System" && Exception(t)) return null;
            return Instead(full);
        }
        static bool Exception(ITypeSymbol t) { for (; t != null; t = t.BaseType) if (Full(t) == "System.Exception") return true; return false; }
        public static string Instead(string full)
        {
            for (var k = full.Split('`', '+')[0]; k.Length > 0; k = k.Contains('.') ? k.Substring(0, k.LastIndexOf('.')) : "") if (InsteadOf.TryGetValue(k, out var w)) return w;
            return "this part of .NET is not on the list for scripts";
        }
        string RevitType(INamedTypeSymbol t)
        {
            var o = Outer(t); var ns = o.ContainingNamespace.ToDisplayString();
            if (ns == "Autodesk.Revit.Creation" ? !CreationTypes.Contains(o.Name) : !Spaces.Contains(ns)) return ns switch { "Autodesk.Revit.ApplicationServices" or "Autodesk.Revit.Creation" => "a script works in the open document, not with the Revit program", "Autodesk.Revit.DB.ExtensibleStorage" => "stored add-in data cannot be used from a script", _ when ns.StartsWith("Autodesk.Revit.UI", StringComparison.Ordinal) => "a script cannot open windows, ask for a click or press Revit's buttons. The selection comes in through inputs", _ => "this part of the Revit API is not on the list for scripts" };
            if (t.TypeKind == TypeKind.Enum) return null;
            foreach (var b in BadTypes) if (b.Name.IsMatch(o.Name)) return b.Words;
            if (t.TypeKind == TypeKind.Delegate) return "Revit events and callbacks cannot be used";
            return all || Plain(t) || known.ContainsKey(Short(t)) ? null : "this type is new in this Revit and has not been looked at for scripts yet";
        }
        static string Short(INamedTypeSymbol t) => Full(t).Replace("Autodesk.Revit.", "");
        // Exceptions, and lists of ids (SpecTypeId, BuiltInFailures...), need no review name by name.
        static bool Plain(INamedTypeSymbol t) => Exception(t) || Outer(t).Name == "BuiltInFailures" || t.IsStatic && Ids(t) || t.ContainingType != null && Plain(t.ContainingType);
        static bool Ids(INamedTypeSymbol t) { var p = t.GetMembers().OfType<IPropertySymbol>().Where(m => m.DeclaredAccessibility == Accessibility.Public).ToList(); return p.Count > 0 && p.All(Id); }
        static bool Id(IPropertySymbol p) => p.IsStatic && p.SetMethod == null && p.Type.Name is "ForgeTypeId" or "FailureDefinitionId";

        // ---------- members ----------
        /// <summary>Why a member cannot be used; null when it can.</summary>
        public string Member(ISymbol s)
        {
            s = Base(s); if (s is null or ILocalSymbol or IParameterSymbol or IRangeVariableSymbol or INamespaceSymbol or ILabelSymbol or IDiscardSymbol or IPreprocessingSymbol) return null; if (s is ITypeSymbol t) return Type(t);
            if (seen.TryGetValue(s, out var why)) return why; return seen[s] = Decide(s);
        }
        /// <summary>The declared form: without type arguments, and the extension method as it is written.</summary>
        public static ISymbol Base(ISymbol s) { if (s is IMethodSymbol m) s = m.ReducedFrom ?? m; return s?.OriginalDefinition; }

        string Decide(ISymbol s)
        {
            if (Own(s)) return null; var t = s.ContainingType; if (t == null || t.TypeKind == TypeKind.Dynamic) return "this cannot be checked";
            if (t.IsAnonymousType) return null; if (s is IMethodSymbol { MethodKind: MethodKind.BuiltinOperator or MethodKind.LocalFunction or MethodKind.AnonymousFunction }) return null;
            var w = Type(t); if (w != null) return w; if (s is IEventSymbol or IMethodSymbol { MethodKind: MethodKind.EventAdd or MethodKind.EventRemove }) return "events stay active after the script ended";
            var setter = s is IMethodSymbol { MethodKind: MethodKind.PropertySet }; var of = (s as IMethodSymbol)?.AssociatedSymbol ?? s; var name = of.MetadataName; if (of is IPropertySymbol { IsIndexer: true }) name = "Item"; int dot = name.LastIndexOf('.'); if (dot > 0) name = name.Substring(dot + 1);
            return Revit(t) ? InRevit(s, of, t, name) : InNet(s, t, name, setter);
        }
        string InNet(ISymbol s, INamedTypeSymbol t, string name, bool setter)
        {
            var full = Full(t); if (t.TypeKind == TypeKind.Enum) return null; if (t.TypeKind == TypeKind.Delegate) return name is ".ctor" or "Invoke" ? null : InsteadOf["System.Delegate"];
            if (NetList.TryGetValue(full, out var set)) { if (set.Contains("-" + name) || !set.Contains("*") && !set.Contains(name) || setter && set.Contains("-set")) return Instead(full + "." + name); }
            else if (Exception(t)) { if (name is not (".ctor" or "Message" or "InnerException" or "StackTrace" or "ParamName" or "ToString" or "GetBaseException" or "Source")) return "of an error only its message can be used"; }
            var bad = Parts(s).Select(p => Type(p)).FirstOrDefault(x => x != null); return bad;
        }
        static bool Gone(ITypeSymbol t) => t is IErrorTypeSymbol || t is IArrayTypeSymbol a && Gone(a.ElementType) || t is INamedTypeSymbol n && n.TypeArguments.Any(Gone);
        static IEnumerable<ITypeSymbol> Parts(ISymbol s) => s switch { IMethodSymbol m => m.Parameters.Select(p => p.Type).Append(m.ReturnType), IPropertySymbol p => p.Parameters.Select(x => x.Type).Append(p.Type), IFieldSymbol f => new[] { f.Type }, _ => Enumerable.Empty<ITypeSymbol>() };
        string InRevit(ISymbol s, ISymbol of, INamedTypeSymbol t, string name)
        {
            if (t.TypeKind == TypeKind.Enum) return null; if (Plain(t)) return null; var own = t.Name + "." + name; if (BadNames.TryGetValue(own, out var w)) return w;
            if (t.Name == "WorksharingUtils" && name is not ("GetCheckoutStatus" or "GetWorksharingTooltipInfo")) return "borrowing, giving back and local files go through the central model; do that by hand";
            if (s is IMethodSymbol { MethodKind: MethodKind.PropertySet, IsStatic: true }) return "this is a setting of Revit itself and would stay after the script";
            // another document, the program, or a file name: by meaning, for every overload
            if (of is IPropertySymbol { IsStatic: true } id && Id(id)) return null;
            var back = s switch { IMethodSymbol m => m.ReturnType, IPropertySymbol p => p.Type, _ => null };
            if (back != null && Full(back) == "Autodesk.Revit.DB.Document" && !(own is "Element.Document" or "Subelement.Document" or "RevitLinkInstance.GetLinkDocument")) return "a script stays in the open document";
            var ps = (s as IMethodSymbol)?.Parameters ?? (s as IPropertySymbol)?.Parameters ?? default;
            if (!ps.IsDefault) foreach (var p in ps) if (p.Type.SpecialType == SpecialType.System_String && PathName.IsMatch(p.Name)) return $"it takes a file or folder (\"{p.Name}\"). " + Act(name);
            var part = Parts(s).Select(p => Gone(p) ? "it needs a part of .NET that scripts do not get" : Type(p)).FirstOrDefault(x => x != null); if (part != null) return part;
            if (Risky(name) && !Fine.IsMatch(own) && !Fine.IsMatch("*" + name)) return Act(name);
            return all || known.TryGetValue(Short(t), out var set) && set.Contains(name) ? null : "this is new in this Revit and has not been looked at for scripts yet";
        }
        public static bool Risky(string name) => Words.Matches(name).Select((m, i) => Outside.Contains(m.Value) || i == 0 && First.Contains(m.Value)).Any(x => x);
        static string Act(string name) =>
            Regex.IsMatch(name, "^(Export|Import|Print|Submit)") ? "a script cannot export, import or print. Use a ready action" : Regex.IsMatch(name, "^(Save|Close|Open|Synch|Reload(Latest)|Enable)") ? "a script cannot open, save, close or synchronize files" :
            Regex.IsMatch(name, "Load|Link") ? "families and links are loaded with a ready action or by hand" : "this reaches outside the open model";

        /// <summary>Put in by the compiler, not by the script: only asked about names the script did not write itself.</summary>
        public static bool ByCompiler(ISymbol s)
        {
            if (s is INamedTypeSymbol t) return CompilerList.ContainsKey(Full(t)); if (s?.ContainingType == null || !CompilerList.TryGetValue(Full(s.ContainingType), out var set)) return false;
            var of = (s as IMethodSymbol)?.AssociatedSymbol ?? s; return set.Contains("*") || set.Contains(of.MetadataName);
        }

        // ---------- lists for the person who reviews a Revit year ----------
        /// <summary>what: "names" for revit-members.txt, "looked" for the names that sound like outside but are allowed, "refused" for the rest of those.</summary>
        public string List(IAssemblySymbol revit, string what)
        {
            var o = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Space(INamespaceSymbol n) { foreach (var t in n.GetTypeMembers()) One(t); foreach (var x in n.GetNamespaceMembers()) Space(x); }
            void One(INamedTypeSymbol t)
            {
                if (t.DeclaredAccessibility != Accessibility.Public) return; foreach (var k in t.GetTypeMembers()) One(k); if (t.TypeKind == TypeKind.Enum || Plain(t)) return; var ok = Type(t) == null; if (what == "names") { if (!ok) return; o[Short(t)] = new SortedSet<string>(StringComparer.Ordinal) { "-" }; }
                foreach (var g in t.GetMembers().Where(m => m.DeclaredAccessibility == Accessibility.Public && m is not INamedTypeSymbol && !(m is IMethodSymbol { AssociatedSymbol: not null }) && !(m is IPropertySymbol p && Id(p))).GroupBy(m => m is IPropertySymbol { IsIndexer: true } ? "Item" : m.MetadataName))
                {
                    var any = g.Any(m => Member(m) == null); if (what == "names" ? any : what == "looked" ? any && Risky(g.Key) : !any && ok) { if (!o.TryGetValue(Short(t), out var set)) o[Short(t)] = set = new SortedSet<string>(StringComparer.Ordinal); set.Add(g.Key); }
                }
            }
            Space(revit.GlobalNamespace); return string.Join("\n", o.Select(p => p.Key + ": " + string.Join(" ", p.Value))) + "\n";
        }
    }
}
