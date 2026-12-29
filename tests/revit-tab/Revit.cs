// The little of Revit's ribbon that Ribbon.cs uses, make-believe. Revit's own rules that matter here: a tab name can be made once, a panel name
// once in a tab, and a panel made through the API is the same object as the one on the ribbon (AdWindows), so hiding one hides the other.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Autodesk.Windows
{
    public static class ComponentManager { public static RibbonControl Ribbon { get; set; } = new RibbonControl(); }
    public class RibbonControl { public ObservableCollection<RibbonTab> Tabs { get; } = new ObservableCollection<RibbonTab>(); }
    public class RibbonTab { public string Id { get; set; } public string Title { get; set; } public object Tag { get; set; } public bool IsVisible { get; set; } = true; public bool IsEnabled { get; set; } = true; public ObservableCollection<RibbonPanel> Panels { get; } = new ObservableCollection<RibbonPanel>(); }
    public class RibbonPanel { public RibbonPanelSource Source { get; } = new RibbonPanelSource(); public bool IsVisible { get; set; } = true; public bool IsEnabled { get; set; } = true; }
    public class RibbonPanelSource { public string Id { get; set; } public string Title { get; set; } public ObservableCollection<RibbonItem> Items { get; } = new ObservableCollection<RibbonItem>(); }
    public class RibbonItem { public string Id { get; set; } public bool IsVisible { get; set; } = true; public bool IsEnabled { get; set; } = true; }
}

namespace Autodesk.Revit.ApplicationServices
{
    public class Application { }
    public class ControlledApplication { public event EventHandler<EventArgs> ApplicationInitialized; public void Initialized() => ApplicationInitialized?.Invoke(new Application(), EventArgs.Empty); }
}

namespace Autodesk.Revit.UI
{
    using Adw = Autodesk.Windows;

    public class RibbonItem { internal Adw.RibbonItem On; public string Name; public bool Visible { get => On.IsVisible; set => On.IsVisible = value; } public bool Enabled { get => On.IsEnabled; set => On.IsEnabled = value; } }
    public class RibbonPanel
    {
        internal Adw.RibbonPanel On; internal string TabName; readonly List<RibbonItem> _items = new List<RibbonItem>(); public string Name { get; internal set; }
        public bool Visible { get => On.IsVisible; set => On.IsVisible = value; } public bool Enabled { get => On.IsEnabled; set => On.IsEnabled = value; }
        public IList<RibbonItem> GetItems() => _items;
        public void AddItem(string name) { var i = new RibbonItem { Name = name, On = new Adw.RibbonItem { Id = $"CustomCtrl_%CustomCtrl_%{TabName}%{Name}%{name}" } }; On.Source.Items.Add(i.On); _items.Add(i); }
    }
    public class UIApplication
    {
        static readonly Dictionary<string, List<RibbonPanel>> Made = new Dictionary<string, List<RibbonPanel>>(); public static void Restart() { Made.Clear(); Adw.ComponentManager.Ribbon = new Adw.RibbonControl(); }
        public UIApplication(ApplicationServices.Application app) { }
        public void CreateRibbonTab(string name) { if (!Made.TryAdd(name, new List<RibbonPanel>())) throw new ArgumentException("The tab is there already"); Adw.ComponentManager.Ribbon.Tabs.Add(new Adw.RibbonTab { Id = name, Title = name }); }
        public RibbonPanel CreateRibbonPanel(string tab, string name)
        {
            if (Made[tab].Any(p => p.Name == name)) throw new ArgumentException("The panel is there already");
            var r = new RibbonPanel { Name = name, TabName = tab, On = new Adw.RibbonPanel() }; r.On.Source.Id = $"CustomCtrl_%{tab}%{name}"; r.On.Source.Title = name; Adw.ComponentManager.Ribbon.Tabs.Single(t => t.Id == tab).Panels.Add(r.On); Made[tab].Add(r); return r;
        }
        public List<RibbonPanel> GetRibbonPanels(string tab) => Made[tab].ToList();
    }
    public class UIControlledApplication
    {
        public ApplicationServices.ControlledApplication ControlledApplication { get; } = new ApplicationServices.ControlledApplication(); public event EventHandler<EventArgs> Idling; public void Idle() => Idling?.Invoke(new UIApplication(null), EventArgs.Empty);
    }
}
