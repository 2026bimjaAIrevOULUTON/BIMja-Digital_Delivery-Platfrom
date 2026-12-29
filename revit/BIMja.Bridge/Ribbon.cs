// The one BIMja tab in Revit. It holds the panels of this add-in (Bridge, Agent) and, where pyRevit is installed, the panels of the
// extension in revit/pyrevit (Project Standards, Revit handover): pyRevit adds them to the tab named after its folder BIMja.tab.
// Two things about pyRevit decide how this is done (read in its source, versions 4.8 to 7.2, December 2026):
//   - Up to version 5 it cannot add to a tab that another add-in made first. So the panels are made when Revit has finished starting,
//     after every add-in: then pyRevit's tab is there already, whatever the load order.
//   - Up to version 7.2 its Reload hides every panel on its tabs that it did not make. So a panel or button of this add-in that is
//     hidden is shown again.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.UI;

namespace BIMja.Bridge
{
    internal static class Ribbon
    {
        /// <summary>The same as the folder name revit/pyrevit/Handover.extension/BIMja.tab, or there are two tabs (checked in tests/revit-standards.mjs).</summary>
        internal const string Tab = "BIMja";
        static UIControlledApplication _app; static List<(string Name, Action<RibbonPanel> Fill)> _wanted;
        static readonly List<RibbonPanel> _own = new List<RibbonPanel>();

        /// <summary>Makes these panels, in this order, once Revit has started.</summary>
        internal static void Start(UIControlledApplication app, params (string Name, Action<RibbonPanel> Fill)[] panels)
        {
            _app = app; _wanted = panels.ToList(); _own.Clear();
            app.ControlledApplication.ApplicationInitialized += OnInitialized; app.Idling += OnIdling;
        }
        internal static void Stop() { if (_app == null) return; _app.ControlledApplication.ApplicationInitialized -= OnInitialized; _app.Idling -= OnIdling; _app = null; }

        static void OnInitialized(object sender, EventArgs e) { if (sender is Application a) Build(new UIApplication(a)); }
        static void OnIdling(object sender, EventArgs e)
        {
            if (_wanted != null && sender is UIApplication ui) Build(ui); // the first event did not come
            try { ShowAgain(); } catch (Exception x) { Trace.WriteLine("BIMja panels: " + x); _own.Clear(); } // never twice: Revit calls this all the time
        }

        static void Build(UIApplication ui)
        {
            var wanted = _wanted; _wanted = null; if (wanted == null) return;
            try { ui.CreateRibbonTab(Tab); } catch (Exception) { /* pyRevit made it */ }
            foreach (var (name, fill) in wanted)
                try { var p = ui.CreateRibbonPanel(Tab, name); _own.Add(p); fill(p); } catch (Exception e) { Trace.WriteLine($"BIMja panel {name}: {e}"); } // the others work without it
            try { ToFront(); } catch (Exception e) { Trace.WriteLine("BIMja panel order: " + e); }
        }

        /// <summary>This add-in's panels first, then pyRevit's: the four agent buttons stay where they are in every Revit.</summary>
        static void ToFront()
        {
            var tab = Autodesk.Windows.ComponentManager.Ribbon?.Tabs.FirstOrDefault(t => t.Id == Tab || t.Title == Tab); if (tab == null) return;
            for (int to = 0; to < _own.Count; to++)
            {
                var id = "%" + _own[to].Name; var from = tab.Panels.ToList().FindIndex(p => p.Source?.Id?.EndsWith(id, StringComparison.Ordinal) == true);
                if (from > to) tab.Panels.Move(from, to);
            }
        }

        /// <summary>pyRevit hides and switches off in one go. A button that is only grey is left alone: Revit does that when no project is open.</summary>
        static void ShowAgain()
        {
            foreach (var p in _own)
            {
                if (!p.Visible) { p.Visible = true; p.Enabled = true; }
                foreach (var i in p.GetItems()) if (!i.Visible) { i.Visible = true; i.Enabled = true; }
            }
        }
    }
}
