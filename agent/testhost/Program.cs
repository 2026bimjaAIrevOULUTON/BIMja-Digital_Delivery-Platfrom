// The tests' make-believe app: rooms in a list, one thread that stands for the app's own, and the shared core on top.
//   check <vectors.json>   run the shared task vectors, print what the C# side says
//   self                   the core's own checks
//   serve <mode> [yes|no]  Agent Control on; the "person" answers every question with yes or no; ends when a line comes in
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace BIMja.Agent
{
    public sealed class Room { public string Name { get; set; } public double Area { get; set; } public Room() { } public Room(string name) { Name = name; } public void SaveFile() { } public void Out(string fileName) { } public void Clear() { } public Room Twice() => new Room(Name + Name) { Area = Area * 2 }; }

    sealed class TestApp : IHost
    {
        public List<Room> Rooms = new List<Room> { new Room("Lobby") { Area = 40 }, new Room("Data hall") { Area = 900 } }; public string Doc = "Invented building.test"; public bool Yes = true; public int Asked, Saved, Undos; public bool Back = true;
        readonly BlockingCollection<Action> _work = new BlockingCollection<Action>(); public int Thread_;
        public TestApp() { new Thread(() => { Thread_ = Thread.CurrentThread.ManagedThreadId; foreach (var w in _work.GetConsumingEnumerable()) w(); }) { IsBackground = true }.Start(); }
        public string App => "testapp"; public bool CanTakeBack => Back;
        public IList<ContextSection> Sections => new[] { new ContextSection("rooms", "Rooms") };
        public Dictionary<string, object> Hello() => new Dictionary<string, object> { ["version"] = "2027", ["document"] = Doc, ["document_id"] = Doc == null ? null : "doc-" + Doc.Length };
        public void Post(Action work) => _work.Add(work);
        public Dictionary<string, object> Context(Args o, RunState s) => new Dictionary<string, object> { ["rooms"] = Rooms.Select(r => r.Name).ToList() };
        sealed class G : IGroup { public TestApp A; public List<Room> Was; bool _kept; public void Commit() { _kept = true; A.Undos++; } public void Dispose() { if (!_kept) A.Rooms = Was; } }
        public IGroup Group(string title) => new G { A = this, Was = Rooms.Select(r => new Room(r.Name) { Area = r.Area }).ToList() };
        public bool Approve(TaskFile t, string from, IList<string> why) { Asked++; return Yes; } public Func<bool> Escape() => () => Esc; public bool Esc;
        public void Progress(string words, double part) { }
        public object Run(string action, Args a, RunState s)
        {
            switch (action)
            {
                case "rooms.list": s.Keep(new ArrayList(Rooms)); return new Dictionary<string, object> { ["count"] = Rooms.Count, ["names"] = Rooms.Select(r => r.Name).ToList(), ["size"] = new[] { 6000.0, 4000.5 }, ["found"] = Rooms.Select(r => new Dictionary<string, object> { ["name"] = r.Name, ["at"] = new[] { r.Area, 0.0 } }).ToArray(), ["items"] = Rooms.Select(r => (object)new Dictionary<string, object> { ["name"] = r.Name, ["area"] = r.Area }).ToList() };
                case "room.create": if (Rooms.Any(r => r.Name == a.Need("name"))) throw new AgentException($"There is a room \"{a.Need("name")}\" already."); Rooms.Add(new Room(a.Need("name")) { Area = a.Num("area", 10) }); return new Dictionary<string, object> { ["name"] = a.Need("name") };
                case "room.rename": { var l = s.From(a.Need("from")).Cast<Room>().ToList(); if (!s.Dry) foreach (var r in l) r.Name = a.Need("prefix") + r.Name; return new Dictionary<string, object> { ["count"] = (long)l.Count }; }
                case "room.delete": Rooms.Remove(Rooms.FirstOrDefault(r => r.Name == a.Need("name")) ?? throw new AgentException("There is no such room.")); return null;
                case "file.save": Saved++; return null;
                case "wait": Thread.Sleep((int)(a.Num("seconds") * 1000)); return null;
                case "api.call": { var c = new ApiCalls { Assemblies = { typeof(Room).Assembly }, Namespaces = { "BIMja.Agent" }, BlockedTypes = { "Folders" } }; c.Names["first"] = Rooms[0]; return c.Run(a.List("steps")); }
                default: throw new AgentException("no " + action);
            }
        }
    }

    static class Program
    {
        static int _bad; static void Ok(bool b, string what) { if (b) Console.WriteLine("  ok  " + what); else { _bad++; Console.WriteLine("  BAD " + what); } }
        static string Fails(Action a) { try { a(); return null; } catch (Exception e) { return e.Message; } }

        static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "check")
            {
                foreach (var v in (List<object>)Json.Parse(File.ReadAllText(args[1])))
                {
                    var a = Args.Of(v); List<string> p; try { p = TaskFile.Read(a.Str("text") ?? Json.Write(a["task"]), Catalogue.Load(a.Str("app"))).Problems; } catch (AgentException e) { p = new List<string> { e.Message }; }
                    Console.WriteLine(Json.Write(new Dictionary<string, object> { ["name"] = a.Str("name"), ["problems"] = p }));
                }
                return 0;
            }
            if (args.Length > 1 && args[0] == "serve") return Serve(args);
            return Self();
        }

        static int Serve(string[] args)
        {
            var app = new TestApp { Yes = args.Length < 3 || args[2] != "no" }; if (args.Contains("nodoc")) app.Doc = null;
            Folders.Remember(); using (var link = new AgentLink(app, Catalogue.Load("testapp"), args[1], app.Hello())) { Console.WriteLine("ready"); string l; while ((l = Console.ReadLine()) != null && l != "end") { if (l == "state") Console.WriteLine(Json.Write(new Dictionary<string, object> { ["rooms"] = app.Rooms.Select(r => r.Name).ToList(), ["asked"] = (long)app.Asked, ["saved"] = (long)app.Saved, ["undos"] = (long)app.Undos, ["clients"] = (long)link.Clients })); if (l == "files") Console.WriteLine(Json.Write(Folders.Tasks)); if (l == "esc") { app.Esc = true; Console.WriteLine("ok"); } if (l == "read") { link.Mode = "read"; Console.WriteLine("ok"); } if (l == "other") { app.Doc = "Another building.test"; Console.WriteLine("ok"); } } }
            return 0;
        }

        static TaskFile Task(string steps) { var t = TaskFile.Read("{\"format\":\"bimjatask\",\"version\":1,\"app\":\"testapp\",\"title\":\"T\",\"steps\":" + steps + "}", Catalogue.Load("testapp")); if (!t.Good) throw new Exception(string.Join(" ", t.Problems)); return t; }

        static int Self()
        {
            Console.WriteLine("json"); var x = Json.Parse("{\"a\":[1,2.5,\"\\u00e9\\n\",true,null],\"b\":{\"c\":-3}}"); Ok(Json.Write(x) == "{\"a\":[1,2.5,\"é\\n\",true,null],\"b\":{\"c\":-3}}", "reads and writes back the same"); Ok(Fails(() => Json.Parse("{\"a\":1,}")).Contains("line 1"), "names the place of a mistake"); Ok(Fails(() => Json.Parse("{\"a\":1,\"a\":2}")).Contains("twice"), "refuses a name twice"); Ok(Fails(() => Json.Parse(new string('[', 100))).Contains("levels"), "refuses endless nesting"); Ok(Fails(() => Json.Parse("{\"p\":\"C:\\Users\"}")).Contains("\\\\"), "explains a Windows path with single backslashes");
            foreach (var n in new[] { "navisworks", "revit", "autocad" }) { var c = Catalogue.Load(n); Ok(c.Actions.Count > 40 && c.Actions.Values.All(a => a.About.EndsWith(".")), $"{n}: {c.Actions.Count} actions read"); Ok(c.Actions.Values.SelectMany(a => a.Args).All(p => new[] { "string", "number", "int", "bool", "object", "list", "strings", "point", "points", "one", "any", "code" }.Contains(p.Type)), n + ": every argument has a known type"); }

            Console.WriteLine("run"); var app = new TestApp();
            var r = Runner.Run(app, Task("[{\"id\":\"all\",\"do\":\"rooms.list\"},{\"id\":\"copy\",\"do\":\"room.create\",\"each\":\"$all.items\",\"with\":{\"name\":\"Copy of ${item.name}\",\"area\":\"$item.area\"}},{\"id\":\"last\",\"do\":\"room.create\",\"with\":{\"name\":\"$copy.items.1.name\"},\"on_error\":\"continue\"},{\"id\":\"n\",\"do\":\"room.create\",\"with\":{\"name\":\"$$5 shop\"}}]"), false, null);
            Ok(app.Rooms.Count == 5 && app.Rooms[3].Name == "Copy of Data hall" && app.Rooms[3].Area == 900 && app.Rooms[4].Name == "$5 shop", "references, each, text with a value, $$"); Ok(r.Steps[2].State == "failed" && r.Steps[3].State == "done" && r.State == "failed", "on_error continue goes on and still says so"); Ok(app.Undos == 1 && r.Undo.Contains("One Undo"), "one undo step for the task");
            // an add-in answers with lists of texts, arrays of numbers and whole numbers of any size; a later step may use all of them
            app = new TestApp(); r = Runner.Run(app, Task("[{\"id\":\"all\",\"do\":\"rooms.list\"},{\"id\":\"one\",\"do\":\"room.create\",\"with\":{\"name\":\"By ${all.names.0}\",\"area\":\"$all.size.1\"}},{\"id\":\"each\",\"do\":\"room.create\",\"each\":\"$all.names\",\"with\":{\"name\":\"${item} 2\"}},{\"id\":\"found\",\"do\":\"room.create\",\"each\":\"$all.found\",\"with\":{\"name\":\"${item.name} 3\",\"area\":\"$item.at.0\"}},{\"id\":\"whole\",\"do\":\"room.create\",\"with\":{\"name\":\"$all.names.1\",\"area\":\"$all.count\"},\"on_error\":\"continue\"}]"), false, null);
            Ok(r.Steps.Take(4).All(x => x.State == "done") && r.Steps[4].Error.Contains("Data hall") && app.Rooms.Count == 7 && app.Rooms[2].Name == "By Lobby" && app.Rooms[2].Area == 4000.5 && app.Rooms[4].Name == "Data hall 2" && app.Rooms[6].Area == 900, "later steps can use lists of texts and numbers that an app gives");
            app = new TestApp(); r = Runner.Run(app, Task("[{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"room.create\",\"with\":{\"name\":\"B\"}}]"), false, null); Ok(app.Rooms.Count == 2 && r.TakenBack && r.Steps[2].State == "not_run" && r.Words().Contains("taken back"), "a failure takes the task back and stops");
            app = new TestApp { Back = false }; r = Runner.Run(app, Task("[{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}}]"), false, null); Ok(app.Rooms.Count == 3 && !r.TakenBack && r.Undo.Contains("One Undo"), "where the app cannot take back, it says to press Undo");
            app = new TestApp(); r = Runner.Run(app, Task("[{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"file.save\"},{\"do\":\"room.create\",\"with\":{\"name\":\"B\"}}]"), false, null); Ok(app.Undos == 2 && app.Saved == 1 && r.Undo.Contains("2 steps"), "a file step runs outside the undo step");
            app = new TestApp(); r = Runner.Run(app, Task("[{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"file.save\"},{\"do\":\"room.create\",\"with\":{\"name\":\"B\"}},{\"do\":\"room.create\",\"with\":{\"name\":\"B\"}}]"), false, null); Ok(app.Rooms.Count == 3 && r.TakenBack && r.Undo.Contains("since the last file"), "after a file step, a failure takes back what came after it");
            app = new TestApp { Back = false }; r = Runner.Run(app, Task("[{\"do\":\"room.delete\",\"with\":{\"name\":\"none\"}}]"), false, null); Ok(r.Undo.Contains("may have done part"), "a step that failed where nothing is taken back is not called harmless");
            app = new TestApp(); r = Runner.Run(app, Task("[{\"id\":\"all\",\"do\":\"rooms.list\"},{\"id\":\"ren\",\"do\":\"room.rename\",\"with\":{\"from\":\"all\",\"prefix\":\"X \"}},{\"id\":\"use\",\"do\":\"room.create\",\"with\":{\"name\":\"$ren.count\"}},{\"id\":\"bad\",\"do\":\"room.rename\",\"with\":{\"from\":\"nothing\",\"prefix\":\"X\"}}]"), true, null); Ok(app.Rooms[0].Name == "Lobby" && r.Dry && Json.Write(r.Steps[1].Result) == "{\"count\":2}" && r.Steps[2].State == "waits" && r.Steps[3].State == "failed" && r.State == "failed", "check only changes nothing and still finds the mistake");
            int calls = 0; app = new TestApp(); r = Runner.Run(app, Task("[{\"do\":\"room.create\",\"with\":{\"name\":\"A\"}},{\"do\":\"room.create\",\"with\":{\"name\":\"B\"}}]"), false, () => ++calls > 1); Ok(r.State == "cancelled" && app.Rooms.Count == 2, "stopping takes it back");

            Console.WriteLine("api.call"); app = new TestApp(); List<object> Api(string s) => (List<object>)app.Run("api.call", new Args(new Dictionary<string, object> { ["steps"] = Json.Parse(s) }), new RunState { StepId = "a" });
            Ok(Api("[{\"on\":\"@first\",\"call\":\"Twice\",\"as\":\"t\"},{\"on\":\"@t\",\"get\":\"Area\"},{\"on\":\"@first\",\"set\":\"Area\",\"value\":7},{\"new\":\"Room\",\"args\":[\"New\"],\"as\":\"n\"},{\"on\":\"@n\",\"get\":\"Name\"}]")[1].Equals(80.0) && app.Rooms[0].Area == 7, "calls, properties, constructors");
            foreach (var bad in new[] { "[{\"on\":\"@first\",\"call\":\"SaveFile\"}]", "[{\"call\":\"System.IO.File.Delete\",\"args\":[\"x\"]}]", "[{\"call\":\"File.ReadAllText\",\"args\":[\"x\"]}]", "[{\"on\":\"@first\",\"call\":\"Out\",\"args\":[\"x\"]}]", "[{\"on\":\"@first\",\"call\":\"GetType\"}]", "[{\"on\":\"@first\",\"get\":\"Name\",\"as\":\"s\"},{\"on\":\"@s\",\"call\":\"Trim\"}]", "[{\"call\":\"Folders.Made\",\"args\":[\"x\"]}]", "[{\"call\":\"System.Diagnostics.Process.Start\",\"args\":[\"calc\"]}]" }) Ok(Fails(() => Api(bad)) != null, "refuses " + bad);
            Console.WriteLine(_bad == 0 ? "agent core: OK" : $"agent core: {_bad} BAD"); return _bad == 0 ? 0 : 1;
        }
    }
}
