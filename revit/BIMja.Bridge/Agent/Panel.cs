// The four agent buttons on the BIMja tab in Revit, the same as in Navisworks and AutoCAD: Task Context, Task Run, Agent Control and
// MCP Control Centre. What they show is shared (agent/core/Ui). Agent work reaches Revit's own thread through an external event.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BIMja.Agent.Ui;

namespace BIMja.Agent.Revit
{
    public static class Panel
    {
        internal static AgentUi Ui; internal static UIApplication App; static ExternalEvent _event; static Worker _worker; static UIControlledApplication _starting; static bool _started;

        public static void Start(UIControlledApplication app)
        {
            _worker = new Worker(); _event = ExternalEvent.Create(_worker); var host = new Host(); Ui = new AgentUi(host, Catalogue.Load("revit"), () => app.MainWindowHandle); host.Ui = Ui; host.Later = w => { _worker.Work.Enqueue(w); _event.Raise(); };
            _starting = app; app.Idling += First;
        }
        /// <summary>The four buttons, on their panel of the BIMja tab (Ribbon.cs).</summary>
        public static void Fill(RibbonPanel panel)
        {
            var file = typeof(Panel).Assembly.Location; var commands = new[] { typeof(ContextCommand), typeof(RunCommand), typeof(ControlCommand), typeof(CentreCommand) };
            for (int i = 0; i < commands.Length; i++) { var kind = AgentUi.Buttons[i, 0]; panel.AddItem(new PushButtonData("bimjaAgent_" + kind, AgentUi.Buttons[i, 1], file, commands[i].FullName) { ToolTip = AgentUi.Buttons[i, 2], LargeImage = Picture(kind, 32), Image = Picture(kind, 16), AvailabilityClassName = kind == "centre" ? typeof(Always).FullName : null }); }
        }
        public static void Remove() { try { Ui?.Stop(); _event?.Dispose(); } catch (Exception) { /* Revit is closing */ } }
        /// <summary>Once Revit has started: remember the application and switch Agent Control on if the person chose that.</summary>
        static void First(object sender, Autodesk.Revit.UI.Events.IdlingEventArgs e) { if (_started) return; _started = true; App = sender as UIApplication ?? App; _starting.Idling -= First; Ui.Start(); }

        static BitmapImage Picture(string kind, int size) { using var b = Look.Icon(kind, size); var m = new MemoryStream(); b.Save(m, System.Drawing.Imaging.ImageFormat.Png); m.Position = 0; var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = m; i.EndInit(); i.Freeze(); return i; }
        internal static Result Press(ExternalCommandData d, string button) { App = d.Application; Ui.Press(button); return Result.Succeeded; }

        sealed class Worker : IExternalEventHandler { public readonly ConcurrentQueue<Action> Work = new ConcurrentQueue<Action>(); public string GetName() => "BIMja agent"; public void Execute(UIApplication app) { App = app; while (Work.TryDequeue(out var w)) w(); } }
    }
    public sealed class Always : IExternalCommandAvailability { public bool IsCommandAvailable(UIApplication app, CategorySet selected) => true; }
    [Transaction(TransactionMode.Manual)] public sealed class ContextCommand : IExternalCommand { public Result Execute(ExternalCommandData d, ref string message, ElementSet elements) => Panel.Press(d, "context"); }
    [Transaction(TransactionMode.Manual)] public sealed class RunCommand : IExternalCommand { public Result Execute(ExternalCommandData d, ref string message, ElementSet elements) => Panel.Press(d, "run"); }
    [Transaction(TransactionMode.Manual)] public sealed class ControlCommand : IExternalCommand { public Result Execute(ExternalCommandData d, ref string message, ElementSet elements) => Panel.Press(d, "agent"); }
    [Transaction(TransactionMode.Manual)] public sealed class CentreCommand : IExternalCommand { public Result Execute(ExternalCommandData d, ref string message, ElementSet elements) => Panel.Press(d, "centre"); }
}
