// A MAKE-BELIEVE NAVISWORKS, written by hand from Autodesk's public documentation. It has only the members BIMja uses, with a small
// memory behind them, so that anyone without Navisworks can compile the add-in and try its actions on an invented model
// (tests/agent/navisworks). It is never shipped and Navisworks never loads it: the real add-in is compiled against the Navisworks on the PC.
// If a real build fails where this one passes, this file is wrong, not Navisworks.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Autodesk.Navisworks.Api
{
    public enum Units { Meters, Centimeters, Millimeters, Feet, Inches }
    public static class UnitConversion { static readonly double[] M = { 1, 0.01, 0.001, 0.3048, 0.0254 }; public static double ScaleFactor(Units from, Units to) => from == to ? 1 : M[(int)from] / M[(int)to]; }
    public static class Application { public static Document ActiveDocument { get; set; } public static ApplicationParts.ApplicationPlugins Plugins { get; } = new ApplicationParts.ApplicationPlugins(); public static GuiHost Gui { get; } = new GuiHost(); }
    public sealed class GuiHost { public MainWindow MainWindow { get; } = new MainWindow(); } public sealed class MainWindow { public IntPtr Handle => IntPtr.Zero; }
    public sealed class Point3D { public double X { get; } public double Y { get; } public double Z { get; } public Point3D() { } public Point3D(double x, double y, double z) { X = x; Y = y; Z = z; } }
    public sealed class Vector3D { public double X { get; } public double Y { get; } public double Z { get; } public Vector3D(double x, double y, double z) { X = x; Y = y; Z = z; } }
    public sealed class BoundingBox3D { public Point3D Min { get; } public Point3D Max { get; } public bool IsEmpty { get; } public BoundingBox3D() { IsEmpty = true; Min = new Point3D(); Max = new Point3D(); } public BoundingBox3D(Point3D min, Point3D max) { Min = min; Max = max; } }
    public sealed class Color { public double R { get; } public double G { get; } public double B { get; } public Color(double r, double g, double b) { R = r; G = g; B = b; } }
    public enum VariantDataType { None, Double, Int32, Boolean, DisplayString, DateTime, DoubleLength, NamedConstant }
    public sealed class VariantData
    {
        internal object V; public VariantDataType DataType { get; internal set; }
        public static VariantData FromDisplayString(string s) => new VariantData { V = s, DataType = VariantDataType.DisplayString }; public static VariantData FromInt32(int v) => new VariantData { V = v, DataType = VariantDataType.Int32 }; public static VariantData FromDouble(double v) => new VariantData { V = v, DataType = VariantDataType.Double }; public static VariantData FromBoolean(bool v) => new VariantData { V = v, DataType = VariantDataType.Boolean };
        T As<T>(VariantDataType t) => DataType == t ? (T)V : throw new InvalidOperationException("not a " + t); public string ToDisplayString() => As<string>(VariantDataType.DisplayString); public int ToInt32() => As<int>(VariantDataType.Int32); public double ToDouble() => As<double>(VariantDataType.Double); public bool ToBoolean() => As<bool>(VariantDataType.Boolean); public override string ToString() => DataType + ":" + V;
    }
    public sealed class DataProperty { public string DisplayName { get; internal set; } public VariantData Value { get; internal set; } }
    public sealed class DataPropertyCollection : List<DataProperty> { } public sealed class PropertyCategory { public string DisplayName { get; internal set; } public DataPropertyCollection Properties { get; } = new DataPropertyCollection(); }
    public sealed class PropertyCategoryCollection : List<PropertyCategory> { public DataProperty FindPropertyByDisplayName(string c, string p) => this.Where(x => x.DisplayName == c).SelectMany(x => x.Properties).FirstOrDefault(x => x.DisplayName == p); }
    public sealed class ModelItemEnumerableCollection : IEnumerable<ModelItem> { readonly IEnumerable<ModelItem> _a; internal ModelItemEnumerableCollection(IEnumerable<ModelItem> a) { _a = a; } public IEnumerator<ModelItem> GetEnumerator() => _a.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator(); }
    public sealed class ModelItem
    {
        internal ModelItem Up; internal readonly List<ModelItem> Down = new List<ModelItem>(); internal double[] Size; public Color StubColour; public bool IsHidden { get; internal set; }
        public string DisplayName { get; internal set; } = ""; public string ClassDisplayName { get; internal set; } = ""; public Guid InstanceGuid { get; internal set; } public PropertyCategoryCollection PropertyCategories { get; } = new PropertyCategoryCollection();
        public ModelItemEnumerableCollection Children => new ModelItemEnumerableCollection(Down); public ModelItemEnumerableCollection DescendantsAndSelf => new ModelItemEnumerableCollection(All()); IEnumerable<ModelItem> All() { yield return this; foreach (var c in Down) foreach (var x in c.All()) yield return x; }
        public ModelItemEnumerableCollection AncestorsAndSelf => new ModelItemEnumerableCollection(Ups(this)); public ModelItemEnumerableCollection Ancestors => new ModelItemEnumerableCollection(Ups(Up)); static IEnumerable<ModelItem> Ups(ModelItem i) { for (; i != null; i = i.Up) yield return i; }
        public BoundingBox3D BoundingBox() { var all = All().Where(x => x.Size != null).Select(x => x.Size).ToList(); return all.Count == 0 ? new BoundingBox3D() : new BoundingBox3D(new Point3D(all.Min(b => b[0]), all.Min(b => b[1]), all.Min(b => b[2])), new Point3D(all.Max(b => b[3]), all.Max(b => b[4]), all.Max(b => b[5]))); }
        /// <summary>For tests: an item inside this one.</summary>
        public ModelItem StubAdd(string name, string type, double[] box = null, params (string cat, string prop, object value)[] props) { var i = new ModelItem { DisplayName = name, ClassDisplayName = type, Size = box, Up = this }; i.StubSet(props); Down.Add(i); return i; }
        public void StubSet(params (string cat, string prop, object value)[] props) { foreach (var p in props) { var c = PropertyCategories.FirstOrDefault(x => x.DisplayName == p.cat); if (c == null) PropertyCategories.Add(c = new PropertyCategory { DisplayName = p.cat }); c.Properties.Add(new DataProperty { DisplayName = p.prop, Value = p.value is int n ? VariantData.FromInt32(n) : p.value is double d ? VariantData.FromDouble(d) : p.value is bool b ? VariantData.FromBoolean(b) : VariantData.FromDisplayString((string)p.value) }); } }
        public static ModelItem StubFile(string name) => new ModelItem { DisplayName = name, ClassDisplayName = "File" };
    }
    public sealed class ModelItemCollection : IEnumerable<ModelItem> { readonly List<ModelItem> _l = new List<ModelItem>(); public int Count => _l.Count; public void Add(ModelItem i) => _l.Add(i); public void AddRange(IEnumerable<ModelItem> i) => _l.AddRange(i); public void Clear() => _l.Clear(); public IEnumerator<ModelItem> GetEnumerator() => _l.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator(); }
    public sealed class SelectionSource { internal SavedItem Item; } public sealed class SelectionSourceCollection : List<SelectionSource> { }
    public sealed class Selection
    {
        internal bool Everything; internal SelectionSourceCollection Sources; readonly ModelItemCollection _own = new ModelItemCollection(); public ModelItemCollection SelectedItems => _own; public void SelectAll() => Everything = true; public void Clear() { Everything = false; Sources = null; _own.Clear(); }
        public void CopyFrom(IEnumerable<ModelItem> i) { var l = i.ToList(); Clear(); _own.AddRange(l); } public void CopyFrom(SelectionSourceCollection s) { Clear(); Sources = s; } public void CopyFrom(Selection s) { var l = s._own.ToList(); Clear(); Everything = s.Everything; Sources = s.Sources; _own.AddRange(l); }
        internal IEnumerable<ModelItem> Now(Document d) => Everything ? d.Models.RootItems : Sources != null ? Sources.SelectMany(x => ((SelectionSet)d.SelectionSets.StubLive(x.Item)).GetSelectedItems(d)) : (IEnumerable<ModelItem>)_own;
    }
    public sealed class SearchCondition
    {
        string _c, _p, _has; VariantData _is; bool _not; SearchCondition Copy() => (SearchCondition)MemberwiseClone(); public static SearchCondition HasPropertyByDisplayName(string c, string p) => new SearchCondition { _c = c, _p = p };
        public SearchCondition EqualValue(VariantData v) { var x = Copy(); x._is = v; return x; } public SearchCondition DisplayStringContains(string s) { var x = Copy(); x._has = s; return x; } public SearchCondition Negate() { var x = Copy(); x._not = !_not; return x; }
        internal bool Holds(ModelItem i) { var v = i.PropertyCategories.FindPropertyByDisplayName(_c, _p)?.Value; var ok = v != null && (_is == null || _is.DataType == v.DataType && Equals(_is.V, v.V)) && (_has == null || v.DataType == VariantDataType.DisplayString && ((string)v.V).Contains(_has)); return _not ? !ok : ok; }
    }
    public enum SearchLocations { Self, Descendants, DescendantsAndSelf }
    public sealed class SearchConditionCollection { internal readonly List<List<SearchCondition>> G = new List<List<SearchCondition>> { new List<SearchCondition>() }; public void Add(SearchCondition c) => G[0].Add(c); public void AddGroup(IEnumerable<SearchCondition> c) => G.Add(c.ToList()); }
    public sealed class Search
    {
        public Selection Selection { get; } = new Selection(); public SearchLocations Locations { get; set; } public SearchConditionCollection SearchConditions { get; } = new SearchConditionCollection(); public bool PruneBelowMatch { get; set; }
        IEnumerable<ModelItem> Go(ModelItem i) { var hit = SearchConditions.G.Any(g => g.All(c => c.Holds(i))); if (hit) yield return i; if (hit && PruneBelowMatch) yield break; foreach (var c in i.Down) foreach (var x in Go(c)) yield return x; }
        public ModelItemCollection FindAll(Document d, bool progress) { var c = new ModelItemCollection(); c.AddRange(Selection.Now(d).SelectMany(Go).Distinct()); return c; } public ModelItem FindFirst(Document d, bool progress) => Selection.Now(d).SelectMany(Go).FirstOrDefault();
    }
    public enum CommentStatus { New, Active, Approved, Resolved } public sealed class Comment { public string Body { get; } public CommentStatus Status { get; } public string Author { get; } public Comment(string body, CommentStatus status, string author) { Body = body; Status = status; Author = author; } } public sealed class CommentCollection : List<Comment> { }
    public class SavedItem { public string DisplayName { get; set; } = ""; public Guid Guid { get; set; } public CommentCollection Comments { get; internal set; } = new CommentCollection(); public GroupItem Parent { get; internal set; } public SavedItem CreateCopy() => Clone(); internal virtual SavedItem Clone() { var c = (SavedItem)MemberwiseClone(); c.Guid = Guid.NewGuid(); return c; } }
    public sealed class SavedItemCollection : List<SavedItem> { }
    public class GroupItem : SavedItem { public SavedItemCollection Children { get; internal set; } = new SavedItemCollection(); public bool IsGroup => true; internal override SavedItem Clone() { var c = (GroupItem)base.Clone(); c.Children = new SavedItemCollection(); foreach (var x in Children) c.Children.Add(x.Clone()); return c; } }
    public sealed class FolderItem : GroupItem { }
    public sealed class SelectionSet : GroupItem { readonly Search _s; readonly ModelItemCollection _i; public SelectionSet() { } public SelectionSet(Search s) { _s = s; } public SelectionSet(ModelItemCollection i) { _i = i; } public bool HasSearch => _s != null; public ModelItemCollection GetSelectedItems(Document d) => _s != null ? _s.FindAll(d, false) : _i ?? new ModelItemCollection(); }
    public enum ViewpointProjection { Perspective, Orthographic } public sealed class Rotation3D { }
    public sealed class Viewpoint { public Point3D Position { get; set; } = new Point3D(); public Point3D StubTarget; public BoundingBox3D StubBox; public Viewpoint CreateCopy() => (Viewpoint)MemberwiseClone(); public void ZoomBox(BoundingBox3D b) => StubBox = b; public void PointAt(Point3D p) => StubTarget = p; public void AlignUp(Vector3D v) { } }
    public sealed class SavedViewpoint : SavedItem { public Viewpoint Viewpoint { get; } public SavedViewpoint(Viewpoint v) { Viewpoint = v; } } public sealed class SavedViewpointAnimation : GroupItem { }
    public enum ImageGenerationStyle { Scene, ScenePlusOverlay } public sealed class View { public string StubPlanes; public void SetClippingPlanes(string json) => StubPlanes = json; }
    public sealed class Transaction : IDisposable { public static int StubCommitted; public void Commit() => StubCommitted++; public void Dispose() { } }
    public sealed class Document
    {
        public string FileName { get; set; } = ""; public string Title { get; set; } = ""; public Units Units { get; set; } public DocumentParts.DocumentModels Models { get; } = new DocumentParts.DocumentModels(); public Selection CurrentSelection { get; } = new Selection(); public DocumentParts.DocumentSelectionSets SelectionSets { get; } = new DocumentParts.DocumentSelectionSets(); public DocumentParts.DocumentSavedViewpoints SavedViewpoints { get; } = new DocumentParts.DocumentSavedViewpoints(); public DocumentParts.DocumentCurrentViewpoint CurrentViewpoint { get; } = new DocumentParts.DocumentCurrentViewpoint();
        public DocumentParts.IDocumentClash Clash { get; } public DocumentParts.IDocumentTimeliner Timeliner { get; } = new Autodesk.Navisworks.Api.Timeliner.DocumentTimeliner(); public View ActiveView { get; } = new View(); public Document() { Clash = new Clash.DocumentClash(this); }
        public Transaction BeginTransaction(string name) => new Transaction(); public void AppendFile(string f) => Models.RootItems.Add(ModelItem.StubFile(System.IO.Path.GetFileName(f))); public void UpdateFiles() { } public void SaveFile(string f) => System.IO.File.WriteAllText(f, "make-believe"); public void OpenFile(string f) { }
    }
}
namespace Autodesk.Navisworks.Api.DocumentParts
{
    public interface IDocumentClash { } public interface IDocumentTimeliner { }
    public sealed class Model { public string FileName { get; internal set; } public string SourceFileName { get; internal set; } public Units Units { get; internal set; } public ModelItem RootItem { get; internal set; } }
    public sealed class DocumentModels : IEnumerable<Model>
    {
        public List<ModelItem> RootItems { get; } = new List<ModelItem>(); public IEnumerator<Model> GetEnumerator() => RootItems.Select(r => new Model { FileName = r.DisplayName, SourceFileName = r.DisplayName, RootItem = r }).GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void OverridePermanentColor(IEnumerable<ModelItem> i, Color c) { foreach (var x in i) x.StubColour = c; } public void OverridePermanentTransparency(IEnumerable<ModelItem> i, double t) { } public void ResetPermanentMaterials(IEnumerable<ModelItem> i) { foreach (var x in i) x.StubColour = null; } public void ResetAllPermanentMaterials() { foreach (var r in RootItems) foreach (var x in r.DescendantsAndSelf) x.StubColour = null; }
        public void SetHidden(IEnumerable<ModelItem> i, bool h) { foreach (var x in i) foreach (var y in x.DescendantsAndSelf) y.IsHidden = h; } public void ResetAllHidden() => SetHidden(RootItems, false);
    }
    public class DocumentSaved { public GroupItem RootItem { get; } = new GroupItem(); static SavedItem Put(GroupItem p, SavedItem i) { var c = i.Clone(); c.Parent = p; return c; } public void AddCopy(GroupItem p, SavedItem i) => p.Children.Add(Put(p, i)); public void AddCopy(SavedItem i) => AddCopy(RootItem, i); public void Remove(GroupItem p, SavedItem i) { if (!p.Children.Remove(i)) throw new ArgumentException("not there"); } public void ReplaceWithCopy(GroupItem p, int at, SavedItem i) { var g = p.Children[at].Guid; p.Children[at] = Put(p, i); p.Children[at].Guid = g; } }
    public sealed class DocumentSelectionSets : DocumentSaved { public SelectionSource CreateSelectionSource(SavedItem i) => new SelectionSource { Item = i }; internal SavedItem StubLive(SavedItem i) { SavedItem Go(GroupItem g) => g.Children.Select(c => c.Guid == i.Guid ? c : c is SelectionSet ? null : c is GroupItem k ? Go(k) : null).FirstOrDefault(x => x != null); return Go(RootItem) ?? i; } }
    public sealed class DocumentSavedViewpoints : DocumentSaved { public SavedItem CurrentSavedViewpoint { get; set; } } public sealed class DocumentCurrentViewpoint { public Viewpoint Value { get; private set; } = new Viewpoint(); public Viewpoint CreateCopy() => Value.CreateCopy(); public void CopyFrom(Viewpoint v) => Value = v.CreateCopy(); }
}
namespace Autodesk.Navisworks.Api.ApplicationParts { public sealed class ApplicationPlugins { public string StubRan; public object FindPlugin(string id) => id == "Known.TEST" ? new object() : null; public int ExecuteAddInPlugin(string id, params string[] a) { StubRan = id + " " + string.Join(" ", a); return 0; } } }
namespace Autodesk.Navisworks.Api.Interop { public static class LcUCIPExecutionContext { public enum LcUCIPExecutionContextEnum { eTOOLBAR } } public static class LcRmFrameworkInterface { public static string StubPressed; public static void ExecuteCommand(string id, LcUCIPExecutionContext.LcUCIPExecutionContextEnum c) => StubPressed = id; } }
namespace Autodesk.Navisworks.Api.Clash
{
    public enum ClashResultStatus { New, Active, Reviewed, Approved, Resolved } public enum ClashTestStatus { New, Old, Partial, Complete } public enum ClashTestType { Hard, HardConservative, Clearance, Duplicate, Custom }
    public sealed class Assignee { public string DisplayName { get; } public Assignee(string displayName) { DisplayName = displayName; } } public interface IClashResult { }
    public sealed class ClashResult : SavedItem, IClashResult { public ModelItem CompositeItem1 { get; internal set; } public ModelItem CompositeItem2 { get; internal set; } public ModelItem Item1 { get; internal set; } public ModelItem Item2 { get; internal set; } public Point3D Center { get; internal set; } public double Distance { get; internal set; } public ClashResultStatus Status { get; internal set; } public Assignee AssignedTo { get; internal set; } }
    public sealed class ClashResultGroup : GroupItem, IClashResult { } public sealed class ClashSelection { public Selection Selection { get; } = new Selection(); }
    public sealed class ClashTest : GroupItem { public bool MergeComposites { get; set; } public double Tolerance { get; set; } public ClashSelection SelectionA { get; } = new ClashSelection(); public ClashSelection SelectionB { get; } = new ClashSelection(); public ClashTestType TestType { get; set; } public ClashTestStatus Status { get; internal set; } public DateTime? LastRun { get; internal set; } }
    public sealed class DocumentClash : DocumentParts.IDocumentClash { public DocumentClashTests TestsData { get; } internal DocumentClash(Document d) { TestsData = new DocumentClashTests(d); } } public static class DocumentExtensions { public static DocumentClash GetClash(this Document d) => (DocumentClash)d.Clash; }
    public sealed class DocumentClashTests
    {
        readonly Document _d; internal DocumentClashTests(Document d) { _d = d; } public SavedItemCollection Tests { get; } = new SavedItemCollection();
        public void TestsAddCopy(ClashTest t) => Tests.Add(t.Clone()); public void TestsAddCopy(GroupItem p, SavedItem i) => p.Children.Add(i.Clone()); public void TestsRemoveAt(int i) => Tests.RemoveAt(i); public void TestsRemoveAt(GroupItem p, int i) { if (p.Children[i] is ClashResultGroup g && g.Children.Count > 0) throw new InvalidOperationException("a group with results in it was removed"); p.Children.RemoveAt(i); }
        public void TestsMove(GroupItem a, int i, GroupItem b, int j) { var x = a.Children[i]; a.Children.RemoveAt(i); b.Children.Insert(j, x); }
        public void TestsRunTest(ClashTest t)
        {
            t.Children.Clear(); int n = 0; var one = t.SelectionA.Selection.Now(_d).ToList(); var two = t.SelectionB.Selection.Now(_d).ToList(); foreach (var a in one) foreach (var b in two) { if (ReferenceEquals(a, b)) continue; BoundingBox3D x = a.BoundingBox(), y = b.BoundingBox(); if (x.IsEmpty || y.IsEmpty) continue; double Over(double p, double q, double r, double s) => Math.Min(q, s) - Math.Max(p, r); var o = new[] { Over(x.Min.X, x.Max.X, y.Min.X, y.Max.X), Over(x.Min.Y, x.Max.Y, y.Min.Y, y.Max.Y), Over(x.Min.Z, x.Max.Z, y.Min.Z, y.Max.Z) }.Min(); if (o <= t.Tolerance) continue;
                double Mid(double p, double q, double r, double s) => (Math.Min(q, s) + Math.Max(p, r)) / 2; t.Children.Add(new ClashResult { Guid = Guid.NewGuid(), DisplayName = "Clash" + ++n, CompositeItem1 = a, CompositeItem2 = b, Distance = -o, Center = new Point3D(Mid(x.Min.X, x.Max.X, y.Min.X, y.Max.X), Mid(x.Min.Y, x.Max.Y, y.Min.Y, y.Max.Y), Mid(x.Min.Z, x.Max.Z, y.Min.Z, y.Max.Z)) }); } t.Status = ClashTestStatus.Complete; t.LastRun = DateTime.Now;
        }
        public void TestsEditResultStatus(IClashResult r, ClashResultStatus s, Assignee who) => ((ClashResult)r).Status = s; public void TestsEditResultComments(IClashResult r, CommentCollection c) => ((SavedItem)r).Comments = c; public void TestsEditResultAssignedTo(IClashResult r, Assignee a, Assignee who) => ((ClashResult)r).AssignedTo = a;
    }
}
namespace Autodesk.Navisworks.Api.Timeliner
{
    public sealed class SimulationTaskType { public string DisplayName { get; set; } }
    public sealed class TimelinerTask : GroupItem { public DateTime? PlannedStartDate { get; set; } public DateTime? PlannedEndDate { get; set; } public DateTime? ActualStartDate { get; set; } public DateTime? ActualEndDate { get; set; } public string SimulationTaskTypeName { get; set; } = ""; public string SynchronizationId { get; set; } public Selection Selection { get; } = new Selection(); }
    public sealed class DocumentTimeliner : DocumentParts.IDocumentTimeliner { public GroupItem TasksRoot { get; } = new GroupItem(); public SavedItemCollection Tasks => TasksRoot.Children; public List<SimulationTaskType> SimulationTaskTypes { get; } = new List<SimulationTaskType> { new SimulationTaskType { DisplayName = "Construct" }, new SimulationTaskType { DisplayName = "Demolish" }, new SimulationTaskType { DisplayName = "Temporary" } }; public void TaskAddCopy(TimelinerTask t) => TasksRoot.Children.Add(t.Clone()); public void TaskRemoveAt(GroupItem p, int i) => p.Children.RemoveAt(i); public void TaskReplaceWithCopy(GroupItem p, int i, TimelinerTask t) { p.Children.RemoveAt(i); p.Children.Insert(i, t.Clone()); } }
}
namespace Autodesk.Navisworks.Api.Interop.ComApi
{
    public enum nwEObjectType { eObjectType_nwOaProperty, eObjectType_nwOaPropertyVec } public interface InwOaPath { } public interface InwOaProperty { string name { get; set; } string UserName { get; set; } object value { get; set; } } public interface InwOaPropertyColl : IEnumerable { void Add(object item); } public interface InwOaPropertyVec { InwOaPropertyColl Properties(); }
    public interface InwGUIAttribute2 { string ClassUserName { get; } bool UserDefined { get; } } public interface InwGUIAttributesColl : IEnumerable { } public interface InwGUIPropertyNode { } public interface InwGUIPropertyNode2 : InwGUIPropertyNode { InwGUIAttributesColl GUIAttributes(); void SetUserDefined(int ndx, string UserName, string InternalName, InwOaPropertyVec vec); }
    public interface InwOpState10 { InwGUIPropertyNode GetGUIPropertyNode(InwOaPath path, bool mode); object ObjectFactory(nwEObjectType type, object a, object b); }
}
namespace Autodesk.Navisworks.Api.ComApi { public static class ComApiBridge { public static Interop.ComApi.InwOaPath ToInwOaPath(ModelItem i) => null; public static Interop.ComApi.InwOpState10 State => null; } }
namespace Autodesk.Navisworks.Api.Plugins
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class PluginAttribute : Attribute { public PluginAttribute(string name, string developerId) { } public string DisplayName { get; set; } public string ToolTip { get; set; } }
    public enum AddInLocation { None, AddIn, Help, Export, Import } [AttributeUsage(AttributeTargets.Class)] public sealed class AddInPluginAttribute : Attribute { public AddInPluginAttribute(AddInLocation l) { } public bool LoadForCanExecute { get; set; } public CallCanExecute CallCanExecute { get; set; } } public enum CallCanExecute { Always, DocumentNotClear }
    public sealed class CommandState { public bool IsVisible { get; set; } public bool IsEnabled { get; set; } public bool IsChecked { get; set; } } public abstract class Plugin { }
    public abstract class EventWatcherPlugin : Plugin { public abstract void OnLoaded(); public abstract void OnUnloading(); } public abstract class AddInPlugin : Plugin { public abstract int Execute(params string[] parameters); public virtual CommandState CanExecute() => new CommandState(); }
    [AttributeUsage(AttributeTargets.Class)] public sealed class RibbonLayoutAttribute : Attribute { public RibbonLayoutAttribute(string f) { } } [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class RibbonTabAttribute : Attribute { public RibbonTabAttribute(string id) { } public string DisplayName { get; set; } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class CommandAttribute : Attribute { public CommandAttribute(string id) { } public string DisplayName { get; set; } public string Icon { get; set; } public string LargeIcon { get; set; } public string ToolTip { get; set; } }
    public abstract class CommandHandlerPlugin : Plugin { public abstract int ExecuteCommand(string commandId, params string[] parameters); public virtual CommandState CanExecuteCommand(string commandId) => new CommandState(); }
}
