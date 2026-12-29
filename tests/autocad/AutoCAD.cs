// The little of AutoCAD's API that Host.cs and Read.cs use, make-believe. What matters here is how its collections hand out their entries:
// a plain foreach over a DBDictionary gets DBDictionaryEntry from the typed enumerator (as in Autodesk's reference for DbDictionaryEnumerator.Current),
// while the untyped one, which LINQ's Cast uses, gives System.Collections.DictionaryEntry. Not the real AutoCAD: how a real drawing answers is seen only there.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Autodesk.AutoCAD.Runtime { public class Exception : System.Exception { public Exception(string m) : base(m) { } } public class RXClass { public string DxfName; } }
namespace Autodesk.AutoCAD.Colors
{
    public enum ColorMethod { ByAci, ByLayer, ByBlock }
    public class Color
    {
        public bool IsByLayer, IsByBlock, IsByColor; public byte Red, Green, Blue; public short ColorIndex;
        public static Color FromRgb(byte r, byte g, byte b) => new Color { IsByColor = true, Red = r, Green = g, Blue = b }; public static Color FromColorIndex(ColorMethod m, short i) => new Color { ColorIndex = i, IsByLayer = i == 256, IsByBlock = i == 0 };
    }
}
namespace Autodesk.AutoCAD.Geometry
{
    public struct Point3d { public double X, Y, Z; public Point3d(double x, double y, double z) { X = x; Y = y; Z = z; } }
    public struct Vector3d { public double X, Y, Z; public Vector3d(double x, double y, double z) { X = x; Y = y; Z = z; } }
    public struct Point2d { public double X, Y; public Point2d(double x, double y) { X = x; Y = y; } }
}
namespace Autodesk.AutoCAD.EditorInput
{
    public enum PromptStatus { OK, Error } public class SelectionSet { public ObjectId[] Ids; public ObjectId[] GetObjectIds() => Ids; } public class PromptSelectionResult { public PromptStatus Status; public SelectionSet Value; }
    public class Editor { public ObjectId[] Picked = new ObjectId[0]; public PromptSelectionResult SelectImplied() => new PromptSelectionResult { Status = Picked.Length > 0 ? PromptStatus.OK : PromptStatus.Error, Value = new SelectionSet { Ids = Picked } }; }
}
namespace Autodesk.AutoCAD.ApplicationServices
{
    public class Document { public string Name; public Database Database; public EditorInput.Editor Editor = new EditorInput.Editor(); } public class DocumentCollection { public Document MdiActiveDocument; }
    public static class Application { public static DocumentCollection DocumentManager = new DocumentCollection(); public static Version Version = new Version(25, 0); }
}
namespace Autodesk.AutoCAD.DatabaseServices
{
    public enum OpenMode { ForRead, ForWrite } public enum UnitsValue { Millimeters } public enum LineWeight { ByLayer = -1, LineWeight025 = 25, LineWeight050 = 50 } public enum ContentType { MTextContent, BlockContent } public enum FormatOption { IgnoreMtextFormat }
    public enum XrefStatus { Resolved, FileNotFound } public enum BooleanOperationType { BoolIntersect }
    public struct Handle { readonly long _v; public Handle(long v) { _v = v; } public override string ToString() => _v.ToString("X"); public long Value => _v; }
    public struct ObjectId
    {
        internal long N; public static ObjectId Null => default; public bool IsNull => N == 0; public bool IsValid => N != 0; public bool IsErased => false; public Handle Handle => new Handle(N);
        public static bool operator ==(ObjectId a, ObjectId b) => a.N == b.N; public static bool operator !=(ObjectId a, ObjectId b) => a.N != b.N; public override bool Equals(object o) => o is ObjectId i && i.N == N; public override int GetHashCode() => N.GetHashCode();
    }
    public class ObjectIdCollection : List<ObjectId> { }
    public struct Extents3d { public Point3d MinPoint, MaxPoint; bool _any; public void AddPoint(Point3d p) { MinPoint = _any ? new Point3d(Math.Min(p.X, MinPoint.X), Math.Min(p.Y, MinPoint.Y), Math.Min(p.Z, MinPoint.Z)) : p; MaxPoint = _any ? new Point3d(Math.Max(p.X, MaxPoint.X), Math.Max(p.Y, MaxPoint.Y), Math.Max(p.Z, MaxPoint.Z)) : p; _any = true; } }

    public abstract class DBObject { public ObjectId ObjectId; public Database Database; public Runtime.RXClass GetRXClass() => new Runtime.RXClass { DxfName = GetType().Name.ToUpperInvariant() }; public void UpgradeOpen() { } public object Clone() => MemberwiseClone(); }

    // ---- collections: two enumerators each, as in AutoCAD
    public sealed class IdEnumerator : IEnumerator { readonly List<ObjectId> _l; int _i = -1; public IdEnumerator(List<ObjectId> l) { _l = l; } public ObjectId Current => _l[_i]; object IEnumerator.Current => Current; public bool MoveNext() => ++_i < _l.Count; public void Reset() => _i = -1; }
    public struct DBDictionaryEntry { public string Key; public ObjectId Value; }
    public sealed class DbDictionaryEnumerator : IDictionaryEnumerator
    {
        readonly List<DBDictionaryEntry> _l; int _i = -1; public DbDictionaryEnumerator(List<DBDictionaryEntry> l) { _l = l; } public DBDictionaryEntry Current => _l[_i]; public bool MoveNext() => ++_i < _l.Count; public void Reset() => _i = -1;
        public DictionaryEntry Entry => new DictionaryEntry(Current.Key, Current.Value); public object Key => Current.Key; public object Value => Current.Value; object IEnumerator.Current => Entry;
    }
    public class DBDictionary : DBObject, IEnumerable { public List<DBDictionaryEntry> L = new List<DBDictionaryEntry>(); public DbDictionaryEnumerator GetEnumerator() => new DbDictionaryEnumerator(L); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator(); public int Count => L.Count; }
    public class SymbolTable : DBObject, IEnumerable
    {
        public List<ObjectId> L = new List<ObjectId>(); public IdEnumerator GetEnumerator() => new IdEnumerator(L); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        ObjectId At(string n) => L.FirstOrDefault(i => ((SymbolTableRecord)Database.Get(i)).Name.Equals(n, StringComparison.OrdinalIgnoreCase)); public bool Has(string n) => !At(n).IsNull; public ObjectId this[string n] => At(n); public ObjectId Add(SymbolTableRecord r) { var i = Database.Put(r); L.Add(i); return i; }
    }
    public class LayerTable : SymbolTable { } public class LinetypeTable : SymbolTable { } public class BlockTable : SymbolTable { }
    public abstract class SymbolTableRecord : DBObject { public string Name; public bool IsDependent; }
    public class LayerTableRecord : SymbolTableRecord { public Color Color = Color.FromColorIndex(ColorMethod.ByAci, 7); public ObjectId LinetypeObjectId; public LineWeight LineWeight = LineWeight.ByLayer; public bool IsOff, IsFrozen, IsLocked, IsPlottable = true; public string Description = ""; }
    public class LinetypeTableRecord : SymbolTableRecord { } public class FontDescriptor { public string TypeFace = "Arial"; }
    public class TextStyleTableRecord : SymbolTableRecord { public bool IsShapeFile; public FontDescriptor Font = new FontDescriptor(); public string FileName = ""; public double TextSize; } public class DimStyleTableRecord : SymbolTableRecord { public double Dimtxt = 2.5, Dimscale = 1; public int Dimdec = 2; }
    public class BlockTableRecord : SymbolTableRecord, IEnumerable
    {
        public List<ObjectId> L = new List<ObjectId>(); public IdEnumerator GetEnumerator() => new IdEnumerator(L); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool IsFromExternalReference, IsFromOverlayReference, IsLayout, IsAnonymous, IsDynamicBlock; public string Comments = "", PathName = ""; public bool HasAttributeDefinitions => L.Any(i => Database.Get(i) is AttributeDefinition);
        public ObjectIdCollection GetBlockReferenceIds(bool direct, bool force) { var c = new ObjectIdCollection(); c.AddRange(Database.All.Where(o => o is BlockReference b && b.BlockTableRecord == ObjectId).Select(o => o.ObjectId)); return c; } public ObjectIdCollection GetAnonymousBlockIds() => new ObjectIdCollection();
        public ObjectId AppendEntity(Entity e) { var i = Database.Put(e); L.Add(i); e.LayerId = e.LayerId.IsNull ? Database.Clayer : e.LayerId; return i; }
    }
    public class Layout : DBObject { public string LayoutName, PlotConfigurationName = "None", CanonicalMediaName = "A1", CurrentStyleSheet = ""; public int TabOrder; public ObjectId BlockTableRecordId; public bool ModelType; }

    // ---- what is drawn
    public abstract class Entity : DBObject
    {
        public ObjectId LayerId; public string Layer => ((LayerTableRecord)Database.Get(LayerId)).Name; public Color Color = Color.FromColorIndex(ColorMethod.ByAci, 256); public string Linetype = "ByLayer"; public double LinetypeScale = 1; public LineWeight LineWeight = LineWeight.ByLayer; public Extents3d? Bounds { get; set; }
        public void SetDatabaseDefaults(Database d) { }
    }
    public abstract class Curve : Entity { public double StartParam => 0; public virtual double EndParam => 1; public virtual double GetDistanceAtParameter(double p) => 0; public bool Closed; public double Area; }
    public class Line : Curve { public Point3d StartPoint, EndPoint; public double Length => Math.Sqrt(Math.Pow(StartPoint.X - EndPoint.X, 2) + Math.Pow(StartPoint.Y - EndPoint.Y, 2)); public override double GetDistanceAtParameter(double p) => Length * p; }
    public class Circle : Curve { public Point3d Center; public double Radius; } public class Arc : Curve { } public class Ellipse : Curve { } public class Spline : Curve { } public class Polyline2d : Curve { } public class Polyline3d : Curve { } public class Leader : Curve { }
    public class Polyline : Curve { public int NumberOfVertices => 0; public Point3d GetPoint3dAt(int i) => default; }
    public class DBText : Entity { public string TextString = ""; } public class MText : Entity { public string Text = ""; } public class AttributeDefinition : DBText { public bool Constant; public string Tag; } public class AttributeReference : DBText { public string Tag; public bool IsMTextAttribute; public MText MTextAttribute; }
    public class AttributeCollection : IEnumerable { public List<ObjectId> L = new List<ObjectId>(); public int Count => L.Count; public IEnumerator GetEnumerator() => new IdEnumerator(L); }
    public struct Scale3d { public double X, Y, Z; } public class BlockReference : Entity { public ObjectId BlockTableRecord, DynamicBlockTableRecord; public bool IsDynamicBlock; public Point3d Position; public Scale3d ScaleFactors = new Scale3d { X = 1, Y = 1, Z = 1 }; public AttributeCollection AttributeCollection = new AttributeCollection(); }
    public class Cell { public string GetTextString(FormatOption f) => ""; } public class Cells { public Cell this[int r, int c] => new Cell(); } public class Table : BlockReference { public List<object> Rows = new List<object>(), Columns = new List<object>(); public Cells Cells = new Cells(); }
    public class Hatch : Entity { public double Area; } public class Region : Entity { public double Area; } public class Dimension : Entity { public string DimensionText = ""; } public class MLeader : Entity { public ContentType ContentType; public MText MText; } public class DBPoint : Entity { } public class RasterImage : Entity { } public class ProxyEntity : Entity { }
    public struct MassProps { public double Volume; } public class Solid3d : Entity, IDisposable { public MassProps MassProperties; public bool CheckInterference(Solid3d o) => false; public void BooleanOperation(BooleanOperationType t, Solid3d o) { } public void Dispose() { } }
    public class Viewport : Entity { public Point3d CenterPoint; public Point2d ViewCenter; public double Width, Height, CustomScale = 1; public bool Locked; }

    // ---- the drawing
    public class XrefGraphNode { public ObjectId BlockTableRecordId; public string Name; public XrefStatus XrefStatus; public bool IsNested; } public class XrefGraph : IDisposable { public List<XrefGraphNode> L = new List<XrefGraphNode> { new XrefGraphNode { Name = "host" } }; public int NumNodes => L.Count; public XrefGraphNode GetXrefNode(int i) => L[i]; public void Dispose() { } }
    public class AnnotationScale { public string Name = "1:1"; }
    public class Transaction : IDisposable { public Database D; public DBObject GetObject(ObjectId i, OpenMode m) => D.Get(i); public DBObject GetObject(ObjectId i, OpenMode m, bool erased, bool locked) => D.Get(i); public void AddNewlyCreatedDBObject(DBObject o, bool add) { } public void Commit() { } public void Dispose() { } }
    public class TransactionManager { public Database D; public Transaction StartTransaction() => new Transaction { D = D }; }
    public static class SymbolUtilityServices { public static ObjectId GetBlockModelSpaceId(Database d) => d.Model; public static void ValidateSymbolName(string n, bool v) { } }
    public class Database
    {
        readonly Dictionary<long, DBObject> _o = new Dictionary<long, DBObject>(); public IEnumerable<DBObject> All => _o.Values; public DBObject Get(ObjectId i) => _o.TryGetValue(i.N, out var o) ? o : throw new Runtime.Exception("eNullObjectId");
        public ObjectId Put(DBObject o) { o.Database = this; o.ObjectId = new ObjectId { N = 0x100 + _o.Count }; _o[o.ObjectId.N] = o; return o.ObjectId; }
        public ObjectId Model, LayoutDictionaryId, BlockTableId, LayerTableId, LinetypeTableId, TextStyleTableId, DimStyleTableId, Clayer, LayerZero, Textstyle, Dimstyle; public string FingerprintGuid = "{1}"; public UnitsValue Insunits => UnitsValue.Millimeters; public Point3d Extmin, Extmax = new Point3d(100, 50, 0); public double Ltscale = 1; public AnnotationScale Cannoscale = new AnnotationScale();
        public TransactionManager TransactionManager => new TransactionManager { D = this }; public XrefGraph Xrefs = new XrefGraph(); public Func<XrefGraph> Graph; public XrefGraph GetHostDwgXrefGraph(bool ghosts) => Graph == null ? Xrefs : Graph(); public void UpdateExt(bool best) { } public void LoadLineTypeFile(string n, string f) { }
        public bool TryGetObjectId(Handle h, out ObjectId i) { i = new ObjectId { N = h.Value }; return _o.ContainsKey(h.Value); }
    }
}

// ---- what stands beside Host.cs and Read.cs in the add-in: its windows, its queue, and the actions that change something
namespace BIMja.Agent.Ui { public sealed class AgentUi { public Func<bool> Escape() => () => false; public bool Approve(TaskFile t, string f, IList<string> w) => true; public void Progress(string w, double p) { } } }
namespace BIMja.Agent.AutoCAD
{
    static class Plugin { public static void Add(Action w) => w(); }
    internal sealed partial class Host { object Changing(string action, Args a, RunState s) => throw new AgentException("Not in this test."); object Drawing(string action, Args a, RunState s) => throw new AgentException("Not in this test."); }
}
