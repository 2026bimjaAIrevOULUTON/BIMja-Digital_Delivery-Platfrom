// What Navisworks loads: the BIMja tab with the same four buttons as in Revit and AutoCAD, and the link for Agent Control.
//
// The tab: Navisworks makes one from BIMjaAgentRibbon.xaml and the attributes below. When BIMja's rendering and coordination add-in is
// installed too, there is a BIMja tab already; then the four buttons move onto it, so that there is one BIMja tab. If that does not work on
// a Navisworks, both tabs stay. The same buttons are registered as plain add-in buttons ("Tool add-ins" tab) for a Navisworks without them.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.Navisworks.Api.Plugins;
using BIMja.Agent.Ui;

namespace BIMja.Agent.Navisworks
{
    static class Addin
    {
        static Control _here; static Timer _timer; static IntPtr _main; static int _looks; static bool _busy; static readonly ConcurrentQueue<Action> Work = new ConcurrentQueue<Action>(); public static AgentUi Ui;
        static IntPtr Main() { if (_main == IntPtr.Zero) using (var p = Process.GetCurrentProcess()) _main = p.MainWindowHandle; return _main; }
        public static void Start()
        {
            if (Ui != null) return; _here = new Control(); var made = _here.Handle; // made now, on Navisworks' own thread, where its API has to be used
            var host = new Host(); Ui = new AgentUi(host, Catalogue.Load("navisworks"), Main); host.Ask = Ui.Approve; host.Say = Ui.Progress; host.Esc = Ui.Escape; host.OnMain = w => { Work.Enqueue(w); try { _here.BeginInvoke((Action)Drain); } catch (InvalidOperationException) { } };
            _timer = new Timer { Interval = 500 }; _timer.Tick += (o, e) => { if (!Work.IsEmpty) Drain(); if (_looks >= 0 && ++_looks <= 240) try { if (Tabs.Join()) _looks = -1; } catch (Exception) { _looks = -1; } }; _timer.Start(); Ui.Start();
        }
        public static void Stop() { try { _timer?.Dispose(); Ui?.Stop(); _here?.Dispose(); } catch (Exception) { } }
        /// <summary>Runs what the chat asked for, when no window of Navisworks is waiting for the person.</summary>
        static void Drain() { if (_busy || Native.Blocked(Main())) return; _busy = true; try { while (Work.TryDequeue(out var w)) w(); } finally { _busy = false; } }
        public static int Press(string button) { Start(); if (_busy) { Look.Say(Ui.Owner, "The chat is working in Navisworks. Hold Esc to stop it after this step."); return 0; } _busy = true; try { Ui.Press(button); } finally { _busy = false; } return 0; }
    }

    /// <summary>The ribbon, looked up by name (AdWindows.dll), so that nothing here depends on it when the add-in is compiled.</summary>
    static class Tabs
    {
        internal const string Own = "ID_BIMjaAgent_Tab", Other = "ID_BIMja_Tab"; static object Get(object o, string p) => o?.GetType().GetProperty(p)?.GetValue(o, null);
        static IList All() => Get(AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AdWindows")?.GetType("Autodesk.Windows.ComponentManager")?.GetProperty("Ribbon", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null), "Tabs") as IList;
        static object Tab(IList all, string id) => all?.Cast<object>().FirstOrDefault(t => (Get(t, "Id") as string ?? "").IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0);
        internal static bool Shown() { try { var l = All(); return Tab(l, Own) != null || _joined; } catch (Exception) { return false; } }
        static bool _joined; static int _alone;
        /// <summary>True when there is nothing more to do: the buttons are on the other BIMja tab, or there is no other one.</summary>
        internal static bool Join()
        {
            var all = All(); var mine = Tab(all, Own); if (mine == null) return false; var other = Tab(all, Other); if (other == null) return ++_alone > 40; // the other add-in may still be loading
            var from = (IList)Get(mine, "Panels"); var to = (IList)Get(other, "Panels"); foreach (var p in from.Cast<object>().ToList()) { from.Remove(p); to.Add(p); } mine.GetType().GetProperty("IsVisible")?.SetValue(mine, false, null); return _joined = true;
        }
#if BIMJA_HIDE
        internal static CommandState Fallback() { var no = !Shown(); return new CommandState { IsVisible = no, IsEnabled = no, IsChecked = false }; }
#endif
    }

    [Plugin("BIMjaAgentStart", "BMJR", DisplayName = "BIMja agent")]
    public sealed class StartPlugin : EventWatcherPlugin { public override void OnLoaded() { try { Addin.Start(); } catch (Exception) { /* a button tries again and says what is wrong */ } } public override void OnUnloading() => Addin.Stop(); }

#if BIMJA_RIBBON
    [Plugin("BIMjaAgentRibbon", "BMJR", DisplayName = "BIMja")]
    [RibbonLayout("BIMjaAgentRibbon.xaml")]
    [RibbonTab(Tabs.Own, DisplayName = "BIMja")]
    [Command("ID_BIMjaAgent_context", DisplayName = "Task Context", Icon = "BIMjaAgent_context_16.ico", LargeIcon = "BIMjaAgent_context_32.ico", ToolTip = "Save what is open as a context file, so a chat knows this model before it writes a task")]
    [Command("ID_BIMjaAgent_run", DisplayName = "Task Run", Icon = "BIMjaAgent_run_16.ico", LargeIcon = "BIMjaAgent_run_32.ico", ToolTip = "Open or paste a task a chat wrote, check it, and run it here")]
    [Command("ID_BIMjaAgent_agent", DisplayName = "Agent Control", Icon = "BIMjaAgent_agent_16.ico", LargeIcon = "BIMjaAgent_agent_32.ico", ToolTip = "Let the chat on this PC work in Navisworks directly. Off until you turn it on")]
    [Command("ID_BIMjaAgent_centre", DisplayName = "MCP Control Centre", Icon = "BIMjaAgent_centre_16.ico", LargeIcon = "BIMjaAgent_centre_32.ico", ToolTip = "Connections, servers and chat plugins of BIMja on this PC")]
    public sealed class RibbonPlugin : CommandHandlerPlugin
    {
        public override int ExecuteCommand(string commandId, params string[] parameters) => Addin.Press(commandId.Substring(commandId.LastIndexOf('_') + 1));
        public override CommandState CanExecuteCommand(string commandId) => new CommandState { IsVisible = true, IsEnabled = true, IsChecked = false };
    }
#endif

    public abstract class PlainButton : AddInPlugin
    {
        protected abstract string Button { get; } public override int Execute(params string[] parameters) => Addin.Press(Button);
#if BIMJA_HIDE
        public override CommandState CanExecute() => Tabs.Fallback();
#endif
    }
#if BIMJA_HIDE
    [Plugin("BIMjaAgentContext", "BMJR", DisplayName = "BIMja Task Context")] [AddInPlugin(AddInLocation.AddIn, LoadForCanExecute = true, CallCanExecute = CallCanExecute.Always)] public sealed class ContextButton : PlainButton { protected override string Button => "context"; }
    [Plugin("BIMjaAgentRun", "BMJR", DisplayName = "BIMja Task Run")] [AddInPlugin(AddInLocation.AddIn, LoadForCanExecute = true, CallCanExecute = CallCanExecute.Always)] public sealed class RunButton : PlainButton { protected override string Button => "run"; }
    [Plugin("BIMjaAgentControl", "BMJR", DisplayName = "BIMja Agent Control")] [AddInPlugin(AddInLocation.AddIn, LoadForCanExecute = true, CallCanExecute = CallCanExecute.Always)] public sealed class ControlButton : PlainButton { protected override string Button => "agent"; }
    [Plugin("BIMjaAgentCentre", "BMJR", DisplayName = "BIMja MCP Control Centre")] [AddInPlugin(AddInLocation.AddIn, LoadForCanExecute = true, CallCanExecute = CallCanExecute.Always)] public sealed class CentreButton : PlainButton { protected override string Button => "centre"; }
#else
    [Plugin("BIMjaAgentContext", "BMJR", DisplayName = "BIMja Task Context")] [AddInPlugin(AddInLocation.AddIn)] public sealed class ContextButton : PlainButton { protected override string Button => "context"; }
    [Plugin("BIMjaAgentRun", "BMJR", DisplayName = "BIMja Task Run")] [AddInPlugin(AddInLocation.AddIn)] public sealed class RunButton : PlainButton { protected override string Button => "run"; }
    [Plugin("BIMjaAgentControl", "BMJR", DisplayName = "BIMja Agent Control")] [AddInPlugin(AddInLocation.AddIn)] public sealed class ControlButton : PlainButton { protected override string Button => "agent"; }
    [Plugin("BIMjaAgentCentre", "BMJR", DisplayName = "BIMja MCP Control Centre")] [AddInPlugin(AddInLocation.AddIn)] public sealed class CentreButton : PlainButton { protected override string Button => "centre"; }
#endif
}
