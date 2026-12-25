using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AvalonDock.Layout;
using AvalonDock.Serializer.Xml;
using AvalonDock.Themes;

namespace PCEngine
{
    /// <summary>AvalonDock's dark theme in the house colours: its brushes are replaced by what they are for.</summary>
    public sealed class HouseTheme : DictionaryTheme
    {
        public HouseTheme() : base(Colours()) { }
        static ResourceDictionary Colours()
        {
            var d = new ResourceDictionary(); d.MergedDictionaries.Add(new Vs2013DarkTheme().ThemeResourceDictionary); var own = new ResourceDictionary(); var keys = typeof(AvalonDock.Themes.VS2013.Themes.ResourceKeys);
            Brush C(string s) => Skin.Flat(s);
            foreach (var m in keys.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (f.Name, Key: f.GetValue(null))).Concat(keys.GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => (p.Name, Key: p.GetValue(null)))))
            {
                var n = m.Name; if (m.Key is not ComponentResourceKey || n.Contains("Height") || n.Contains("Width")) continue; if (n.EndsWith("ColorKey")) { own[m.Key] = Skin.Of("Accent"); continue; }
                bool active = n.Contains("Active") && !n.Contains("Inactive"), hover = n.Contains("Hovered") || n.Contains("Pressed"), selected = n.Contains("Selected") && !n.Contains("Unselected");
                own[m.Key] = n switch
                {
                    "ControlAccentBrushKey" => C("Accent"), "Background" or "TabBackground" => C("Sidebar"), "PanelBorderBrush" => C("Line"), _ when n.StartsWith("DockingButton") => C(n.Contains("Background") ? "Surface2" : n.Contains("Arrow") || n.Contains("Foreground") ? "Text" : "Accent"),
                    _ when n.Contains("Glyph") || n.EndsWith("Text") || n.EndsWith("Foreground") => C(active || selected || hover ? "Text" : "Muted"), _ when n.Contains("Grip") => Brushes.Transparent, _ when n.Contains("Button") && n.EndsWith("Background") => hover ? C("Selected") : Brushes.Transparent, _ when n.EndsWith("Border") => n.StartsWith("Floating") ? C("Edge") : n.StartsWith("AutoHide") && hover ? C("Accent") : Brushes.Transparent,
                    _ when n.Contains("Tab") && n.EndsWith("Background") => C(selected ? active ? "Selected" : "Surface2" : hover ? "Hover" : "Sidebar"), _ when n.StartsWith("ToolWindowCaption") => C(active ? "Surface2" : "Surface"), _ when n.StartsWith("Floating") => C("Surface"), _ when n.StartsWith("Navigator") => C(n.Contains("Selected") ? "Selected" : "Surface"), _ => C("Surface")
                };
            }
            d.MergedDictionaries.Add(own); return d;
        }
    }

    public partial class MainWindow
    {
        public sealed record PanelKind(string Id, string Title, string Hint, Func<PageBase> Make);
        static readonly PanelKind[] Kinds =
        {
            new("cheats", "Cheats", "Ready cheats for this game: switch them on", () => new CheatsPanel()), new("code", "Code", "The game's instructions", () => new CodePanel()), new("pseudo", "Pseudocode", "The function under the cursor, written the way a programmer would", () => new PseudoPanel()), new("hex", "Memory", "Raw bytes, live", () => new HexPanel()), new("inspect", "Object", "Fields around an address, and where they point", () => new InspectPage()), new("search", "Search", "Find a value you can see in the game", () => new SearchPage()), new("values", "Values", "What you keep: change it, hold it", () => new ValuesPanel()),
            new("functions", "Functions", "Every function in the game's code", () => new FunctionsPanel()), new("strings", "Strings", "Every text in the game's files", () => new StringsPanel()), new("refs", "References", "Who uses the address under the cursor", () => new RefsPanel()), new("classes", "Classes", "The game's own classes by name", () => new ExplorePage()), new("names", "Names", "What you named and commented", () => new NamesPanel()), new("modules", "Modules", "The exe and its libraries", () => new ModulesPanel()), new("map", "Memory map", "Everything the game has allocated, and where it is busy", () => new MemoryPage()),
            new("source", "Source", "The game's own scripts, for games that carry them", () => new SourcePanel()), new("console", "Console", "Run lines in the game's own script language", () => new ConsolePanel()), new("script", "Scripts", "Automate with Lua, or change the game's code with assembler", () => new ScriptPanel()), new("notes", "Notes", "A page to write on, kept for each game", () => new NotesPanel()), new("finds", "Known code", "Random generators, hashes, ciphers and leftovers of the developers", () => new FindsPanel()), new("camera", "Camera", "Finds the game's camera, and where on the screen a place in the world is", () => new CameraPanel()), new("time", "Timeline", "How your kept values change over time, side by side", () => new TimelinePanel()), new("hunt", "What ran", "Finds the code behind something you do in the game", () => new HuntPanel()), new("access", "Access", "Which code touches a value", () => new AccessPanel()), new("registers", "Registers", "The processor's registers while paused", () => new RegistersPanel()), new("callers", "Callers", "Who called this function", () => new CallersPanel()), new("stack", "Stack", "What the function keeps on the stack", () => new StackPanel_()), new("stops", "Breakpoints", "Where the game stops, and when", () => new StopsPanel()), new("trace", "Trace", "Every line that ran, and what it changed", () => new TracePanel()), new("threads", "Threads", "What the game does at the same time", () => new ThreadsPanel()), new("log", "Log", "What breakpoints wrote", () => new LogPanel()), new("paths", "Pointer paths", "Addresses that survive a restart", () => new PathsPage()), new("learn", "Learn", "Missions with a practice game", () => new LearnPage())
        };
        readonly Dictionary<string, PageBase> made = new(); IEnumerable<PageBase> Live => made.Values;
        /// <summary>A panel by its id, made the first time it is asked for.</summary>
        public T Panel<T>(string id) where T : PageBase { if (!made.TryGetValue(id, out var p)) { made[id] = p = Kinds.First(k => k.Id == id).Make(); if (S.Game != null) p.Reset(); if (S.Game != null && S.Cursor != 0) p.Follow(S.Cursor, true); } return p as T; }
        /// <summary>A panel only if it was already made.</summary>
        public T Made<T>(string id) where T : PageBase => made.GetValueOrDefault(id) as T;
        IEnumerable<LayoutContent> Docked => Dock.Layout.Descendents().OfType<LayoutContent>().Concat(Dock.Layout.FloatingWindows.SelectMany(w => w.Descendents().OfType<LayoutContent>())).Distinct();
        /// <summary>The panels the user can see right now.</summary>
        public IEnumerable<string> OnScreen() => made.Where(m => m.Value.IsVisible).Select(m => m.Key).ToList();

        // ---- layouts ----

        public static readonly string[] LayoutNames = { "Find", "Dissect", "Debug", "Script" }; public string Mode { get; private set; } string LayoutFile(string n) => Path.Combine(Log.Folder, "layouts2", n + ".xml");
        LayoutAnchorable Make(string id) { var k = Kinds.First(k => k.Id == id); return new LayoutAnchorable { ContentId = id, Title = k.Title, ToolTip = k.Hint, Content = Panel<PageBase>(id), CanClose = false, CanHide = true, CanDockAsTabbedDocument = true, FloatingWidth = 640, FloatingHeight = 480 }; }
        LayoutAnchorablePane Tools(double w, double h, params string[] ids) { var p = new LayoutAnchorablePane { DockWidth = new GridLength(w, w > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockHeight = new GridLength(h, h > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockMinWidth = 180, DockMinHeight = 90 }; foreach (var id in ids) p.Children.Add(Make(id)); p.SelectedContentIndex = 0; return p; }
        LayoutDocumentPane Middle(double w, double h, params string[] ids) { var p = new LayoutDocumentPane { DockWidth = new GridLength(w, GridUnitType.Star), DockHeight = new GridLength(h, GridUnitType.Star), DockMinWidth = 260, DockMinHeight = 120 }; foreach (var id in ids) p.Children.Add(Make(id)); p.SelectedContentIndex = 0; return p; }
        static LayoutPanel Split(bool rows, double w, double h, params ILayoutPanelElement[] parts) { var p = new LayoutPanel { Orientation = rows ? Orientation.Vertical : Orientation.Horizontal, DockWidth = new GridLength(w, w > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockHeight = new GridLength(h, h > 5 ? GridUnitType.Pixel : GridUnitType.Star) }; foreach (var x in parts) p.Children.Add(x); return p; }
        double X(double w) => Math.Round(w * Skin.Scale.ScaleX * Math.Clamp((ActualWidth > 0 ? ActualWidth : Width) / 1500, 0.62, 1.3)); double Y(double h) => Math.Round(h * Math.Clamp((ActualHeight > 0 ? ActualHeight : Height) / 900, 0.6, 1.5));
        LayoutPanel Fresh(string name) => name switch
        {
            "Dissect" => Split(false, 1, 1, Tools(X(340), 1, "functions", "strings", "classes", "names", "modules"), Split(true, 1, 1, Middle(1, 1, "code", "source", "map"), Tools(1, Y(230), "refs", "finds", "access", "hunt", "notes", "console")), Split(true, X(470), 1, Tools(1, 1.7, "pseudo"), Tools(1, 1, "inspect", "hex"))),
            "Debug" => Split(false, 1, 1, Split(true, 1, 1, Middle(1, 1, "code"), Tools(1, Y(260), "hex", "stops", "trace", "threads", "log", "inspect")), Split(true, X(390), 1, Tools(1, 1.7, "registers"), Tools(1, 1, "callers", "stack", "pseudo", "access", "values"))),
            "Script" => Split(false, 1, 1, Split(true, 1, 1, Middle(1, 1, "script")), Split(true, X(620), 1, Tools(1, 1.6, "code"), Tools(1, 1, "refs", "values", "hex"))),
            _ => Split(false, 1, 1, Tools(X(350), 1, "search", "cheats", "classes", "learn"), Split(true, 1, 1, Middle(1, 1, "inspect", "code", "map"), Tools(1, Y(300), "hex", "time", "access", "hunt", "paths")), Split(true, X(290), 1, Tools(1, 1, "values")))
        };
        void SetUpPanels() { foreach (var n in LayoutNames) { var b = new RadioButton { Content = n, Style = (Style)FindResource("Seg"), GroupName = "mode" }; Keymap.Tip(b, n switch { "Find" => "Search for values and look around them", "Dissect" => "Read the game's code", "Debug" => "Stop the game and step through it", _ => "Write changes to the game's code" }, "layout." + n); b.Click += (s, e) => SetLayout(n); ModeRow.Children.Add(b); } SetLayout(LayoutNames.Contains(Prefs.Now.LastLayout) ? Prefs.Now.LastLayout : "Find"); }

        /// <summary>Arranges the panels another way. The panels themselves stay as they are, so nothing is lost by switching.</summary>
        double sized = Skin.Scale.ScaleX;
        /// <summary>Bigger panels need wider columns: every layout keeps its proportions when the size changes.</summary>
        void Resize_()
        {
            double by = Skin.Scale.ScaleX / sized; sized = Skin.Scale.ScaleX; if (by == 1 || Mode == null) return; SaveLayout(); foreach (var n in LayoutNames) if (File.Exists(LayoutFile(n))) try { File.WriteAllText(LayoutFile(n), System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(LayoutFile(n)), "DockWidth=\"([0-9.]+)\"", m => $"DockWidth=\"{Math.Round(double.Parse(m.Groups[1].Value) * by)}\"")); } catch (IOException e) { Log.Write("layout size: " + e.Message); } Apply(true);
        }
        public void SetLayout(string name) { if (Mode == name) return; SaveLayout(); Mode = name; ((RadioButton)ModeRow.Children[Array.IndexOf(LayoutNames, name)]).IsChecked = true; Apply(true); }
        public void ResetLayout() => Apply(false);
        void Apply(bool saved)
        {
            foreach (var c in Docked.ToList()) c.Content = null; // a panel can only be in one place
            if (saved && File.Exists(LayoutFile(Mode))) try
            {
                var x = new XmlLayoutSerializer(Dock); x.LayoutSerializationCallback += (s, e) => { if (Kinds.Any(k => k.Id == e.Model.ContentId)) e.Content = Panel<PageBase>(e.Model.ContentId); else e.Cancel = true; }; using (var r = File.OpenRead(LayoutFile(Mode))) x.Deserialize(r); if (Docked.Any(c => c.Content != null)) { foreach (var c in Docked) if (Kinds.FirstOrDefault(k => k.Id == c.ContentId) is { } k) c.Title = k.Title; /* a layout saved before this panel was made */ if (Mode == "Find" && Docked.All(c => c.ContentId != "cheats") && Docked.FirstOrDefault(c => c.ContentId == "search")?.Parent is LayoutAnchorablePane by) by.Children.Insert(Math.Min(1, by.Children.Count), Make("cheats")); return; }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.Xml.XmlException or UnauthorizedAccessException) { Log.Write("layout unreadable: " + e.Message); }
            foreach (var w in Dock.FloatingWindows.ToList()) w.Close(); Dock.Layout = new LayoutRoot { RootPanel = Fresh(Mode) };
        }
        void SaveLayout()
        {
            if (Mode == null || S.Game == null) return; try { Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile(Mode))); using var w = File.Create(LayoutFile(Mode)); new XmlLayoutSerializer(Dock).Serialize(w); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Write("layout not saved: " + e.Message); }
        }

        /// <summary>Brings a panel to the front, adding it to this layout when it isn't there.</summary>
        public void Open(string id, bool focus = true)
        {
            var c = Docked.FirstOrDefault(c => c.ContentId == id); if (c is LayoutAnchorable { IsHidden: true } h) h.Show();
            if (c == null) { c = Make(id); var beside = Docked.OfType<LayoutAnchorable>().Where(x => x.Parent is LayoutAnchorablePane && !x.IsFloating).Select(x => (LayoutAnchorablePane)x.Parent).Distinct().OrderByDescending(p => p.Children.Any(x => x.ContentId is "refs" or "access" or "hex")).FirstOrDefault(); if (beside != null) beside.Children.Add((LayoutAnchorable)c); else if (Dock.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault() is { } mid) mid.Children.Add(c); else Dock.Layout.RootPanel.Children.Add(new LayoutAnchorablePane((LayoutAnchorable)c)); }
            c.IsSelected = true; if (focus) c.IsActive = true; Panel<PageBase>(id).Shown();
        }
        public void Go(string page) => Open(page switch { "Search" => "search", "Inspect" => "inspect", "Explore" => "classes", "Code" => "code", "Memory" => "map", _ => page.ToLowerInvariant() });
        void PanelsClick(object s, RoutedEventArgs e) { var seen = OnScreen().ToHashSet(); var o = Kinds.Select(k => { var m = Acts.Do(k.Title, k.Id switch { "refs" or "inspect" or "pseudo" => "@" + k.Id, var i => "@panel." + i }, () => Open(k.Id)); m.IsChecked = seen.Contains(k.Id); m.ToolTip = k.Hint; return (Control)m; }).ToList(); o.Add(new Separator()); o.Add(Ui.Item("Reset this layout", ResetLayout)); Ui.Menu(PanelsB, o); }
    }
}
