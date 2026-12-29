// BIMja in AutoCAD: the BIMja tab with the same four buttons as in Navisworks and Revit, and the commands behind them.
//   BIMJATASKCONTEXT, BIMJATASKRUN, BIMJAAGENTCONTROL, BIMJAMCPCENTRE   the buttons
//   BIMJATAB          put the tab back after a change of workspace
//   BIMJAAGENTWORK    runs what an agent asked for, as an AutoCAD command, so that one Undo takes it back
using System;
using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Windows;
using BIMja.Agent.Ui;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(BIMja.Agent.AutoCAD.Plugin))]
[assembly: CommandClass(typeof(BIMja.Agent.AutoCAD.Commands))]

namespace BIMja.Agent.AutoCAD
{
    public sealed class Plugin : IExtensionApplication
    {
        internal static AgentUi Ui; internal static readonly ConcurrentQueue<Action> Work = new ConcurrentQueue<Action>(); static DateTime _sent;
        const string TabId = "ID_BIMja_Tab", PanelId = "ID_BIMja_Agent_Panel";

        public void Initialize()
        {
            var host = new Host(); Ui = new AgentUi(host, Catalogue.Load("autocad"), () => AcApp.MainWindow?.Handle ?? IntPtr.Zero); host.Ui = Ui;
            AcApp.Idle += Idle; AcApp.SystemVariableChanged += (o, e) => { if (e.Name == "WSCURRENT") _tab = false; };
        }
        public void Terminate() { try { Ui?.Stop(); } catch (System.Exception) { } }

        static bool _tab, _started;
        /// <summary>Called whenever AutoCAD has nothing to do: puts the tab up once the ribbon exists, and starts waiting agent work.</summary>
        static void Idle(object sender, EventArgs e)
        {
            try { if (!_tab && ComponentManager.Ribbon != null) { _tab = true; Tab(); } } catch (System.Exception) { /* the commands still work */ }
            if (!_started) { _started = true; _window = AcApp.MainWindow?.Handle ?? IntPtr.Zero; Ui.Start(); }
            if (Work.IsEmpty) return; var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) { if (Work.TryDequeue(out var w)) w(); return; } // only the status can be asked then
            if (!AcApp.IsQuiescent || Native.Blocked(AcApp.MainWindow.Handle) || (DateTime.UtcNow - _sent).TotalSeconds < 2) return;
            _sent = DateTime.UtcNow; doc.SendStringToExecute("_.BIMJAAGENTWORK ", true, false, false);
        }
        /// <summary>One request, one command: so one Undo takes back exactly one request.</summary>
        internal static void Drain() { try { if (Work.TryDequeue(out var w)) w(); } finally { _sent = DateTime.MinValue; Wake(); } }
        internal static void Add(Action w) { Work.Enqueue(w); Wake(); }
        /// <summary>AutoCAD says it is idle only after a message, and none comes while the person is in the chat's window.</summary>
        static void Wake() { if (_window != IntPtr.Zero) PostMessage(_window, 0, IntPtr.Zero, IntPtr.Zero); }
        static IntPtr _window; [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);

        internal static void Tab()
        {
            var ribbon = ComponentManager.Ribbon ?? throw new AgentException("The ribbon is switched off. Type RIBBON to switch it on.");
            var tab = ribbon.Tabs.FirstOrDefault(t => t.Id == TabId) ?? ribbon.Tabs.FirstOrDefault(t => t.Title == "BIMja"); if (tab == null) { tab = new RibbonTab { Id = TabId, Title = "BIMja" }; ribbon.Tabs.Add(tab); }
            if (tab.Panels.Any(p => p.Source?.Id == PanelId)) return;
            var source = new RibbonPanelSource { Id = PanelId, Title = "Agent" };
            for (int i = 0; i < AgentUi.Buttons.GetLength(0); i++)
            {
                var kind = AgentUi.Buttons[i, 0];
                source.Items.Add(new RibbonButton { Id = "ID_BIMja_" + kind, Text = AgentUi.Buttons[i, 1], ShowText = true, ShowImage = true, Size = RibbonItemSize.Large, Orientation = System.Windows.Controls.Orientation.Vertical, LargeImage = Picture(kind, 32), Image = Picture(kind, 16), ToolTip = AgentUi.Buttons[i, 2], CommandHandler = new Press(), CommandParameter = Commands.For(kind) });
            }
            tab.Panels.Add(new RibbonPanel { Source = source });
        }
        static BitmapImage Picture(string kind, int size)
        {
            using (var b = Look.Icon(kind, size)) using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); m.Position = 0; var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = m; i.EndInit(); i.Freeze(); return i; }
        }
        sealed class Press : System.Windows.Input.ICommand
        {
            public event EventHandler CanExecuteChanged { add { } remove { } } public bool CanExecute(object p) => true;
            public void Execute(object p)
            {
                var c = (p as RibbonButton)?.CommandParameter as string; var doc = AcApp.DocumentManager.MdiActiveDocument; if (c == null) return;
                if (doc != null) doc.SendStringToExecute("\x1B\x1B_." + c + " ", true, false, true); else if (c == "BIMJAMCPCENTRE") Ui.Press("centre"); else Look.Say(null, "Open a drawing first.");
            }
        }
    }

    public static class Commands
    {
        internal static string For(string kind) => kind == "context" ? "BIMJATASKCONTEXT" : kind == "run" ? "BIMJATASKRUN" : kind == "agent" ? "BIMJAAGENTCONTROL" : "BIMJAMCPCENTRE";
        [CommandMethod("BIMJA", "BIMJATASKCONTEXT", CommandFlags.Modal | CommandFlags.UsePickSet)] public static void Context() => Plugin.Ui.Press("context");
        [CommandMethod("BIMJA", "BIMJATASKRUN", CommandFlags.Modal | CommandFlags.UsePickSet)] public static void Run() => Plugin.Ui.Press("run");
        [CommandMethod("BIMJA", "BIMJAAGENTCONTROL", CommandFlags.Modal | CommandFlags.NoUndoMarker)] public static void Agent() => Plugin.Ui.Press("agent");
        [CommandMethod("BIMJA", "BIMJAMCPCENTRE", CommandFlags.Modal | CommandFlags.NoUndoMarker)] public static void Centre() => Plugin.Ui.Press("centre");
        [CommandMethod("BIMJA", "BIMJATAB", CommandFlags.Modal | CommandFlags.NoUndoMarker)] public static void Tab() => Look.Try(Plugin.Ui.Owner, Plugin.Tab);
        [CommandMethod("BIMJA", "BIMJAAGENTWORK", CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.NoHistory)] public static void Work() => Plugin.Drain();
    }
}
