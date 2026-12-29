// Names and shapes of a few Revit classes, with invented behaviour. Not Autodesk code.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Autodesk.Revit.DB
{
    public class ElementId : IEquatable<ElementId> { public ElementId(long v) { Value = v; } public long Value { get; } public bool Equals(ElementId o) => o?.Value == Value; public override bool Equals(object o) => o is ElementId e && Equals(e); public override int GetHashCode() => Value.GetHashCode(); public override string ToString() => Value.ToString(); }
    public class XYZ { public XYZ(double x, double y, double z) { X = x; Y = y; Z = z; } public double X { get; } public double Y { get; } public double Z { get; } public static XYZ operator +(XYZ a, XYZ b) => new XYZ(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
    public class Parameter { internal string S; public bool IsReadOnly { get; set; } public bool Set(string s) { if (IsReadOnly) throw new InvalidOperationException("The parameter is read-only."); S = s; return true; } public string AsString() => S; }
    public class Element : IDisposable
    {
        public ElementId Id { get; set; } public Document Document { get; set; } public virtual string Name { get; set; } public readonly Dictionary<string, Parameter> P = new Dictionary<string, Parameter>();
        public Parameter LookupParameter(string name) => P.TryGetValue(name, out var p) ? p : null; public void Dispose() { }
    }
    public class Level : Element { public double Elevation { get; set; } }
    public class Wall : Element { public ElementId LevelId { get; set; } public double Width { get; set; } public static Wall Create(Document document, XYZ from, XYZ to, ElementId levelId, bool structural) => document.Put(new Wall { Name = "Wall", LevelId = levelId, Width = 0.5 }); }
    public class Document : IDisposable
    {
        internal readonly List<Element> All = new List<Element>(); long next = 100; public bool Saved, Closed, Disposed; public string Title { get; set; } = "Invented"; public string PathName { get; set; } = "";
        public T Put<T>(T e) where T : Element { e.Id = new ElementId(next++); e.Document = this; e.P["Mark"] = new Parameter(); e.P["Comments"] = new Parameter(); All.Add(e); return e; }
        public Element GetElement(ElementId id) => All.FirstOrDefault(e => e.Id.Equals(id)); public ICollection<ElementId> Delete(ElementId id) { All.RemoveAll(e => e.Id.Equals(id)); return new List<ElementId> { id }; }
        public void Save() { Saved = true; } public bool Close() { Closed = true; return true; } public void Dispose() { Disposed = true; }
    }
    public class FilteredElementCollector : IEnumerable<Element>, IDisposable
    {
        IEnumerable<Element> l; public FilteredElementCollector(Document document) { l = document.All.ToList(); }
        public FilteredElementCollector OfClass(Type type) { l = l.Where(type.IsInstanceOfType); return this; } public IList<Element> ToElements() => l.ToList(); public int GetElementCount() => l.Count();
        public IEnumerator<Element> GetEnumerator() => l.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator(); public void Dispose() { }
    }
}
