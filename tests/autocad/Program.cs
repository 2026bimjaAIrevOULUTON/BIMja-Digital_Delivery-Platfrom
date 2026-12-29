// An invented drawing with two layouts, a block and an xref, read through the shared context file and task runner by the add-in's own code.
// AutoCAD is make-believe here (AutoCAD.cs): this proves that every section can be read and that one which fails is named, not how a real AutoCAD answers.
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using BIMja.Agent;
using BIMja.Agent.AutoCAD;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

int bad = 0; void Is(string what, bool ok, object seen = null) { Console.WriteLine($"{(ok ? "ok  " : "BAD ")} {what}{(ok || seen == null ? "" : "   " + (seen as string ?? Json.Write(seen)))}"); if (!ok) bad++; }
var d = new Database(); ObjectId Table(SymbolTable t, params SymbolTableRecord[] rows) { var i = d.Put(t); foreach (var r in rows) t.Add(r); return i; } ObjectId Row(ObjectId table, string name) => ((SymbolTable)d.Get(table))[name];
d.LinetypeTableId = Table(new LinetypeTable(), new LinetypeTableRecord { Name = "Continuous" }); var line = Row(d.LinetypeTableId, "Continuous");
d.LayerTableId = Table(new LayerTable(), new LayerTableRecord { Name = "0", LinetypeObjectId = line }, new LayerTableRecord { Name = "A-WALL", LinetypeObjectId = line, LineWeight = LineWeight.LineWeight050 }); d.LayerZero = Row(d.LayerTableId, "0"); d.Clayer = Row(d.LayerTableId, "A-WALL");
d.TextStyleTableId = Table(new SymbolTable(), new TextStyleTableRecord { Name = "Standard" }); d.Textstyle = Row(d.TextStyleTableId, "Standard"); d.DimStyleTableId = Table(new SymbolTable(), new DimStyleTableRecord { Name = "ISO-25" }); d.Dimstyle = Row(d.DimStyleTableId, "ISO-25");
BlockTableRecord B(string n, bool layout) => new BlockTableRecord { Name = n, IsLayout = layout };
var model = B("*Model_Space", true); var a1 = B("*Paper_Space", true); var a3 = B("*Paper_Space0", true); var tag = B("DOOR-TAG", false); var xref = B("SITE", false); xref.IsFromExternalReference = true; xref.PathName = @"C:\Example\site.dwg";
d.BlockTableId = Table(new BlockTable(), model, a1, a3, tag, xref); d.Model = model.ObjectId; d.Xrefs.L.Add(new XrefGraphNode { Name = "SITE", BlockTableRecordId = xref.ObjectId, XrefStatus = XrefStatus.FileNotFound });
tag.AppendEntity(new AttributeDefinition { Tag = "NUMBER" }); model.AppendEntity(new Line { EndPoint = new Point3d(100, 0, 0) }); model.AppendEntity(new DBText { TextString = "Example" }); var ins = new BlockReference { BlockTableRecord = tag.ObjectId }; ins.AttributeCollection.L.Add(d.Put(new AttributeReference { Tag = "NUMBER", TextString = "D01" })); model.AppendEntity(ins);
a1.AppendEntity(new Viewport { Width = 841, Height = 594 }); a1.AppendEntity(new Viewport { Width = 600, Height = 400, CustomScale = 0.01, Locked = true }); a1.AppendEntity(new MText { Text = "Sheet note" }); a3.AppendEntity(new Viewport { Width = 420, Height = 297 });
var layouts = new DBDictionary(); d.LayoutDictionaryId = d.Put(layouts); foreach (var (n, b, i) in new[] { ("A3 details", a3, 2), ("A1 plan", a1, 1), ("Model", model, 0) }) layouts.L.Add(new DBDictionaryEntry { Key = n, Value = d.Put(new Layout { LayoutName = n, BlockTableRecordId = b.ObjectId, TabOrder = i, ModelType = i == 0 }) });
AcApp.DocumentManager.MdiActiveDocument = new Autodesk.AutoCAD.ApplicationServices.Document { Name = @"C:\Example\plan.dwg", Database = d };

var host = new Host { Ui = new BIMja.Agent.Ui.AgentUi() }; var cat = Catalogue.Load("autocad"); RunState New() => new RunState { StepId = "context" };
Dictionary<string, object> Read(params string[] sections) => (Dictionary<string, object>)((Dictionary<string, object>)Json.Parse(Json.Write(ContextFile.Build(host, cat, new Args(new Dictionary<string, object> { ["sections"] = sections.Cast<object>().ToList(), ["no_actions"] = true }), New()))))["contents"];
string Try(Func<object> f) { try { return Json.Write(f()); } catch (Exception e) { return "FAILED " + Runner.Plain(e); } }

// ---- every section of Task Context, one by one
foreach (var s in host.Sections) { var t = Try(() => Read(s.Key)[s.Key]); Is($"Task Context: {s.Words}", !t.StartsWith("FAILED") && !t.StartsWith("\"Not"), t); }
var sheets = Try(() => Read("layouts")["layouts"]); Is("the layouts are in tab order, with their viewports and without the sheet itself", sheets.IndexOf("\"Model\"") < sheets.IndexOf("A1 plan") && sheets.IndexOf("A1 plan") < sheets.IndexOf("A3 details") && sheets.Contains("\"scale\":0.01") && !sheets.Contains("841"), sheets);

// ---- the same list in Task Run: items on all layouts, and a layout that is not there
string Find(string with) { var r = Runner.Run(host, TaskFile.Read("{\"format\":\"bimjatask\",\"version\":1,\"app\":\"autocad\",\"title\":\"t\",\"steps\":[{\"id\":\"a\",\"do\":\"items.find\",\"with\":{\"items\":" + with + "}}]}", cat), false, null); return r.Steps[0].Error ?? Json.Write(r.Steps[0].Result); }
var all = Find("{\"all\":true}"); Is("Task Run: all items, in the model and on the layouts", all.StartsWith("{\"count\":5,") && all.Contains("Sheet note"), all);
var text = Find("{\"text\":\"sheet*\"}"); Is("Task Run: a text on a layout is found", text.StartsWith("{\"count\":1,"), text);
var none = Find("{\"space\":\"A0\"}"); Is("Task Run: a layout that is not there is answered with the ones that are", none.Contains("There is no layout \"A0\"") && none.Contains("A1 plan"), none);

// ---- one section that fails leaves the rest, and says which it is
d.Graph = () => throw new InvalidCastException(); var some = Try(() => Read("layers", "xrefs", "styles")); Is("a section that fails leaves the others and says why", some.Contains("A-WALL") && some.Contains("ISO-25") && some.Contains("\"xrefs\":\"Not read: ") && some.Contains("InvalidCastException"), some);
var said = ContextFile.NotRead(host, new Dictionary<string, object> { ["contents"] = new Dictionary<string, object> { ["layers"] = "x", ["xrefs"] = "Not read: y" } }); Is("the window names it in the words of its tick box", said.SequenceEqual(new[] { "Xrefs" }), said); d.Graph = null;
var stop = Try(() => ContextFile.Build(host, cat, new Args(null), new RunState { StepId = "context", Cancelled = () => true })); Is("Esc still stops the whole file", stop == "FAILED Stopped.", stop);

Console.WriteLine(bad == 0 ? "All good." : $"{bad} BAD"); return bad == 0 ? 0 : 1;
