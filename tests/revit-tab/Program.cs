// What pyRevit does to the ribbon is acted out here as its source shows it (4.8 to 7.2): it tags its tabs, up to version 5 it gives up on a tab
// that is there without its tag, and up to 7.2 its Reload hides and switches off what it did not make itself. Not the real pyRevit or Revit.
using System;
using System.Linq;
using Autodesk.Revit.UI;
using Autodesk.Windows;
using BIMja.Bridge;
using RibbonPanel = Autodesk.Revit.UI.RibbonPanel;

int bad = 0; void Is(string what, bool ok, string seen = "") { Console.WriteLine($"{(ok ? "ok  " : "BAD ")} {what}{(ok ? "" : "   " + seen)}"); if (!ok) bad++; }
string[] ours = { "Bridge", "Agent" }, theirs = { "Project Standards", "Revit handover" };
RibbonTab Tab() => ComponentManager.Ribbon.Tabs.Single(t => t.Title == "BIMja");
string Seen() => string.Join(" | ", ComponentManager.Ribbon.Tabs.Where(t => t.IsVisible).Select(t => $"{t.Title}: {string.Join(", ", t.Panels.Where(p => p.IsVisible && p.IsEnabled && p.Source.Items.All(i => i.IsVisible && i.IsEnabled)).Select(p => p.Source.Title))}"));

void PyRevit(int version, bool reload)
{
    var ui = new UIApplication(null); var tab = ComponentManager.Ribbon.Tabs.FirstOrDefault(t => t.Title == "BIMja"); var known = tab?.Tag as string == "pyrevit_tab";
    if (tab != null && !known && version <= 5) return;
    if (tab == null) { ui.CreateRibbonTab("BIMja"); tab = Tab(); }
    tab.Tag = "pyrevit_tab"; foreach (var n in theirs) if (!ui.GetRibbonPanels("BIMja").Any(p => p.Name == n)) ui.CreateRibbonPanel("BIMja", n).AddItem("Check");
    if (reload && known) foreach (var p in tab.Panels.Where(p => !theirs.Contains(p.Source.Title))) { p.IsVisible = p.IsEnabled = false; if (version <= 5) foreach (var i in p.Source.Items) i.IsVisible = i.IsEnabled = false; }
}
void Fill(RibbonPanel p) { p.AddItem("One"); p.AddItem("Two"); }
UIControlledApplication Start(int pyrevit, bool first)
{
    UIApplication.Restart(); var app = new UIControlledApplication(); if (pyrevit > 0 && first) PyRevit(pyrevit, false);
    Ribbon.Start(app, ("Bridge", Fill), ("Agent", Fill)); if (pyrevit > 0 && !first) PyRevit(pyrevit, false); app.ControlledApplication.Initialized(); app.Idle(); return app;
}

var all = "BIMja: Bridge, Agent, Project Standards, Revit handover";
foreach (var version in new[] { 5, 7 }) foreach (var first in new[] { true, false })
{
    var how = $"pyRevit {version}, loaded {(first ? "before" : "after")} the add-in"; var app = Start(version, first); Is($"{how}: one tab, all four panels", Seen() == all, Seen());
    PyRevit(version, true); Is($"{how}: its Reload hides ours", Seen() == "BIMja: Project Standards, Revit handover", Seen()); app.Idle(); Is($"{how}: and they are back", Seen() == all, Seen());
    PyRevit(version, true); app.Idle(); Is($"{how}: a second Reload too", Seen() == all, Seen()); Ribbon.Stop();
}
{ var app = Start(0, false); Is("no pyRevit: the add-in's own two panels", Seen() == "BIMja: Bridge, Agent", Seen()); Tab().Panels[0].Source.Items[1].IsEnabled = false; app.Idle(); Is("a button Revit made grey stays grey", !Tab().Panels[0].Source.Items[1].IsEnabled); Ribbon.Stop(); }
{ UIApplication.Restart(); PyRevit(7, false); Is("Revit 2022 to 2024, only pyRevit: one tab with its two panels", Seen() == "BIMja: Project Standards, Revit handover", Seen()); }
{ UIApplication.Restart(); var app = new UIControlledApplication(); Ribbon.Start(app, ("Bridge", _ => throw new Exception("no")), ("Agent", Fill)); app.Idle(); Is("without the start event, and with a panel that fails: the other one is there", Tab().Panels.Count == 2 && Seen().EndsWith("Agent"), Seen()); Ribbon.Stop(); }
Console.WriteLine(bad == 0 ? "revit tab OK" : $"{bad} BAD"); return bad == 0 ? 0 : 1;
