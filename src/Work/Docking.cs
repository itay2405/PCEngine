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
            var d = new ResourceDictionary();
            d.MergedDictionaries.Add(new Vs2013DarkTheme().ThemeResourceDictionary);
            var own = new ResourceDictionary();
            var keys = typeof(AvalonDock.Themes.VS2013.Themes.ResourceKeys);
            Brush C(string s) => Skin.Flat(s);
            foreach (var m in keys.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (f.Name, Key: f.GetValue(null))).Concat(keys.GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => (p.Name, Key: p.GetValue(null)))))
            {
                var n = m.Name;
                if (m.Key is not ComponentResourceKey || n.Contains("Height") || n.Contains("Width"))
                    continue;
                if (n.EndsWith("ColorKey"))
                {
                    own[m.Key] = Skin.Of("Accent");
                    continue;
                }
                bool active = n.Contains("Active") && !n.Contains("Inactive"), hover = n.Contains("Hovered") || n.Contains("Pressed"), selected = n.Contains("Selected") && !n.Contains("Unselected");
                own[m.Key] = n switch
                {
                    "ControlAccentBrushKey" => C("Accent"),
                    "Background" or "TabBackground" => C("Sidebar"),
                    "PanelBorderBrush" => C("Line"),
                    _ when n.StartsWith("DockingButton") => C(n.Contains("Background") ? "Surface2" : n.Contains("Arrow") || n.Contains("Foreground") ? "Text" : "Accent"),
                    _ when n.Contains("Glyph") || n.EndsWith("Text") || n.EndsWith("Foreground") => C(active || selected || hover ? "Text" : "Muted"),
                    _ when n.Contains("Grip") => Brushes.Transparent,
                    _ when n.Contains("Button") && n.EndsWith("Background") => hover ? C("Selected") : Brushes.Transparent,
                    _ when n.EndsWith("Border") => n.StartsWith("Floating") ? C("Edge") : n.StartsWith("AutoHide") && hover ? C("Accent") : Brushes.Transparent,
                    _ when n.Contains("Tab") && n.EndsWith("Background") => C(selected ? active ? "Selected" : "Surface2" : hover ? "Hover" : "Sidebar"),
                    _ when n.StartsWith("ToolWindowCaption") => C(active ? "Surface2" : "Surface"),
                    _ when n.StartsWith("Floating") => C("Surface"),
                    _ when n.StartsWith("Navigator") => C(n.Contains("Selected") ? "Selected" : "Surface"),
                    _ => C("Surface")
                };
            }
            d.MergedDictionaries.Add(own);
            d.MergedDictionaries.Add(MainWindow.Chrome);
            return d;
        }
    }

    public partial class MainWindow
    {
        public sealed record PanelKind(string Id, string Title, string Hint, Func<PageBase> Make, string Icon, string Group);
        static readonly PanelKind[] Kinds =
        {
            new("make", "Make a cheat", "Any number in any game, in three steps", () => new MakePage(), "\uE90F", "Find and change"),
            new("search", "Search", "Find a value you can see in the game", () => new SearchPage(), "\uE721", "Find and change"),
            new("cheats", "Cheats", "Ready cheats for this game: switch them on", () => new CheatsPanel(), "\uE7FC", "Find and change"),
            new("values", "Values", "What you keep: change it, hold it", () => new ValuesPanel(), "\uE9E9", "Find and change"),
            new("inspect", "Object", "Fields around an address, and where they point", () => new InspectPage(), "\uE7B8", "Find and change"),
            new("hex", "Memory", "Raw bytes, live", () => new HexPanel(), "01", "Find and change"),
            new("classes", "Classes", "The game's own classes by name", () => new ExplorePage(), "\uE8F1", "Find and change"),
            new("time", "Timeline", "How your kept values change over time, side by side", () => new TimelinePanel(), "\uE9D9", "Find and change"),
            new("paths", "Pointer paths", "Addresses that survive a restart", () => new PathsPage(), "\uE816", "Find and change"),
            new("code", "Code", "The game's instructions, as a list or as a graph", () => new CodePanel(), "</>", "Code"),
            new("pseudo", "Pseudocode", "The function under the cursor, written the way a programmer would", () => new PseudoPanel(), "\uE943", "Code"),
            new("functions", "Functions", "Every function in the game's code", () => new FunctionsPanel(), "\u0192", "Code"),
            new("strings", "Strings", "Every text in the game's files", () => new StringsPanel(), "\uE8D2", "Code"),
            new("refs", "References", "Who uses the address under the cursor", () => new RefsPanel(), "\uE8AB", "Code"),
            new("lookup", "Find in code", "Lines of code by how they read, a number in them, or their bytes", () => new LookupPanel(), "\uE773", "Code"),
            new("imports", "Imports", "What the program takes from Windows and other files, what it offers, and its sections", () => new ImportsPanel(), "\uE8B5", "Code"),
            new("calls", "Call graph", "Who calls a function, what it calls, and the way from one to another", () => new CallsPanel(), "\uF003", "Code"),
            new("compare", "Compare versions", "What an update changed: which functions, and how", () => new ComparePanel(), "\uE8C8", "Code"),
            new("names", "Names", "What you named and commented", () => new NamesPanel(), "\uE8EC", "Code"),
            new("finds", "Known code", "Random generators, hashes, ciphers and leftovers of the developers", () => new FindsPanel(), "\uE82D", "Code"),
            new("source", "Source", "The game's own scripts, for games that carry them", () => new SourcePanel(), "\uE8A5", "Code"),
            new("access", "Access", "Which code touches a value", () => new AccessPanel(), "\uE7B3", "Debug"),
            new("hunt", "What ran", "Finds the code behind something you do in the game", () => new HuntPanel(), "\uE945", "Debug"),
            new("stops", "Breakpoints", "Where the game stops, and when", () => new StopsPanel(), "\uE91F", "Debug"),
            new("registers", "Registers", "The processor's registers while paused", () => new RegistersPanel(), "\uE950", "Debug"),
            new("stack", "Stack", "What the function keeps on the stack", () => new StackPanel_(), "\uE8FD", "Debug"),
            new("callers", "Callers", "Who called this function", () => new CallersPanel(), "\uE97A", "Debug"),
            new("trace", "Trace", "Every line that ran, and what it changed", () => new TracePanel(), "\uE81C", "Debug"),
            new("threads", "Threads", "What the game does at the same time", () => new ThreadsPanel(), "\uE9F5", "Debug"),
            new("log", "Log", "What breakpoints wrote", () => new LogPanel(), "\uE9F9", "Debug"),
            new("map", "Memory map", "Everything the game has allocated, and where it is busy", () => new MemoryPage(), "\uE81E", "Game"),
            new("modules", "Modules", "The exe and its libraries", () => new ModulesPanel(), "\uE74C", "Game"),
            new("camera", "Camera", "Finds the game's camera, and where on the screen a place in the world is", () => new CameraPanel(), "\uE722", "Game"),
            new("script", "Scripts", "Automate with Lua, or change the game's code with assembler", () => new ScriptPanel(), "\uE70F", "Write and learn"),
            new("console", "Console", "Run lines in the game's own script language", () => new ConsolePanel(), "\uE756", "Write and learn"),
            new("notes", "Notes", "A page to write on, kept for each game", () => new NotesPanel(), "\uE70B", "Write and learn"),
            new("learn", "Learn", "How do I\u2026? And the course, from zero to hero", () => new LearnPage(), "\uE7BE", "Write and learn"),
        };
        readonly Dictionary<string, PageBase> made = new(); IEnumerable<PageBase> Live => made.Values;
        /// <summary>A panel by its id, made the first time it is asked for.</summary>
        public T Panel<T>(string id) where T : PageBase
        {
            if (!made.TryGetValue(id, out var p))
            {
                made[id] = p = Kinds.First(k => k.Id == id).Make();
                if (S.Game != null)
                    p.Reset();
                if (S.Game != null && S.Cursor != 0)
                    p.Follow(S.Cursor, true);
            }
            return p as T;
        }
        /// <summary>A panel only if it was already made.</summary>
        public T Made<T>(string id) where T : PageBase => made.GetValueOrDefault(id) as T;
        IEnumerable<LayoutContent> Docked => Dock.Layout.Descendents().OfType<LayoutContent>().Concat(Dock.Layout.FloatingWindows.SelectMany(w => w.Descendents().OfType<LayoutContent>())).Distinct();
        /// <summary>The panels the user can see right now.</summary>
        public IEnumerable<string> OnScreen() => made.Where(m => m.Value.IsVisible).Select(m => m.Key).ToList();

        internal static bool Has(string panel) => Kinds.Any(k => k.Id == panel);

        // ---- layouts ----

        public static readonly string[] LayoutNames = { "Find", "Dissect", "Debug", "Script", "Learn" }; public string Mode
        {
            get; private set;
        } /* games whose rules are scripts are read in Source: their Dissect is another one */
        bool talks; string LayoutFile(string n) => Path.Combine(Log.Folder, "layouts4", n + (talks && n == "Dissect" ? "-scripts" : "") + ".xml"); void Suit()
        {
            bool now = S.Shapes?.Engine?.Tongue is not (null or "Blueprint");
            if (now == talks)
                return;
            if (Mode != "Dissect")
            {
                talks = now;
                return;
            }
            SaveLayout();
            talks = now;
            Apply(true);
        }
        LayoutAnchorable Make(string id)
        {
            var k = Kinds.First(k => k.Id == id);
            return new LayoutAnchorable { ContentId = id, Title = k.Title, ToolTip = k.Hint, Content = Panel<PageBase>(id), CanClose = false, CanHide = true, CanDockAsTabbedDocument = true, FloatingWidth = 640, FloatingHeight = 480 };
        }
        LayoutAnchorablePane Tools(double w, double h, params string[] ids)
        {
            var p = new LayoutAnchorablePane { DockWidth = new GridLength(w, w > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockHeight = new GridLength(h, h > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockMinWidth = 180, DockMinHeight = 90 };
            foreach (var id in ids)
                p.Children.Add(Make(id));
            p.SelectedContentIndex = 0;
            return p;
        }
        LayoutDocumentPane Middle(double w, double h, params string[] ids)
        {
            var p = new LayoutDocumentPane { DockWidth = new GridLength(w, GridUnitType.Star), DockHeight = new GridLength(h, GridUnitType.Star), DockMinWidth = 260, DockMinHeight = 120 };
            foreach (var id in ids)
                p.Children.Add(Make(id));
            p.SelectedContentIndex = 0;
            return p;
        }
        static LayoutPanel Split(bool rows, double w, double h, params ILayoutPanelElement[] parts)
        {
            var p = new LayoutPanel { Orientation = rows ? Orientation.Vertical : Orientation.Horizontal, DockWidth = new GridLength(w, w > 5 ? GridUnitType.Pixel : GridUnitType.Star), DockHeight = new GridLength(h, h > 5 ? GridUnitType.Pixel : GridUnitType.Star) };
            foreach (var x in parts)
                p.Children.Add(x);
            return p;
        }
        double X(double w) => Math.Round(w * Skin.Scale.ScaleX * Math.Clamp((ActualWidth > 0 ? ActualWidth : Width) / 1500, 0.62, 1.3)); double Y(double h) => Math.Round(h * Math.Clamp((ActualHeight > 0 ? ActualHeight : Height) / 900, 0.6, 1.5));
        LayoutPanel Fresh(string name) => name switch
        {
            "Dissect" when talks => Split(false, 1, 1, Tools(X(330), 1, "classes", "functions", "names", "imports"), Split(true, 1, 1, Middle(1, 1, "source", "code", "pseudo", "map"), Split(false, 1, Y(250), Tools(1, 1, "console", "refs", "calls", "lookup", "strings", "finds", "access", "hunt"), Tools(1, 1, "inspect", "cheats", "hex", "notes")))),
            "Dissect" => Split(false, 1, 1, Tools(X(320), 1, "functions", "classes", "names", "imports"), Split(true, 1, 1, Split(false, 1, 1, Middle(1, 1, "code", "source", "map"), Tools(X(350), 1, "pseudo")), Split(false, 1, Y(230), Tools(1.25, 1, "refs", "calls", "strings", "lookup", "access", "hunt"), Tools(1, 1, "inspect", "hex", "notes")))),
            "Debug" => Split(false, 1, 1, Split(true, 1, 1, Middle(1, 1, "code"), Tools(1, Y(260), "hex", "stops", "trace", "threads", "log", "inspect")), Split(true, X(390), 1, Tools(1, 1.7, "registers"), Tools(1, 1, "callers", "stack", "pseudo", "access", "values"))),
            "Script" => Split(false, 1, 1, Split(true, 1, 1, Middle(1, 1, "script")), Split(true, X(620), 1, Tools(1, 1.6, "code"), Tools(1, 1, "refs", "values", "hex"))),
            "Learn" => Split(false, 1, 1, Middle(1, 1, "learn"), Split(true, X(600), 1, Tools(1, 1, "search", "make", "cheats", "classes", "code"), Tools(1, 1, "values", "inspect", "hex", "access", "time"))),
            _ => Split(false, 1, 1, Tools(X(340), 1, "search", "cheats"), Split(true, 1, 1, Middle(1, 1, "make", "classes", "code", "map"), Tools(1, Y(250), "inspect", "hex", "access", "time", "hunt")), Split(true, X(290), 1, Tools(1, 1, "values")))
        };
        static ResourceDictionary chrome; /* made late: the AI host uses this class without an app */ internal static ResourceDictionary Chrome => chrome ??= new() { Source = new Uri("pack://application:,,,/PCEngine;component/Ui/Chrome.xaml") }; long railAt;
        public void TearOff(string id, double w, double h)
        {
            Open(id);
            var c = Docked.First(x => x.ContentId == id);
            c.FloatingWidth = w;
            c.FloatingHeight = h;
            c.Float();
        }
        /// <summary>Opens the finder for code, ready to type.</summary>
        public void Lookup(Seek how, string text = null)
        {
            Open("lookup");
            var p = Panel<LookupPanel>("lookup");
            p.Choose(how, text);
            Dispatcher.BeginInvoke(() => { p.Box.Focus(); p.Box.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
        }
        void SetUpPanels()
        {
            Dock.AnchorablePaneControlStyle = (Style)Chrome["ToolPane"];
            Dock.DocumentPaneControlStyle = (Style)Chrome["MiddlePane"];
            Dock.LayoutUpdated += (s, e) => { if (Environment.TickCount64 - railAt < 120) return; railAt = Environment.TickCount64; ShowRail(); };
            foreach (var n in LayoutNames)
            {
                var b = new RadioButton { Content = n, Style = (Style)FindResource("Seg"), GroupName = "mode" };
                Keymap.Tip(b, n switch
                {
                    "Find" => "Search for values and look around them",
                    "Dissect" => "Read the game's code",
                    "Debug" => "Stop the game and step through it",
                    "Learn" => "The course, with everything its lessons need beside it",
                    _ => "Write changes to the game's code"
                }, "layout." + n);
                b.Click += (s, e) => SetLayout(n);
                ModeRow.Children.Add(b);
            }
            SetLayout(LayoutNames.Contains(Prefs.Now.LastLayout) ? Prefs.Now.LastLayout : "Find");
        }

        /// <summary>Arranges the panels another way. The panels themselves stay as they are, so nothing is lost by switching.</summary>
        double sized = Skin.Scale.ScaleX;
        /// <summary>Bigger panels need wider columns: every layout keeps its proportions when the size changes.</summary>
        void Resize_()
        {
            double by = Skin.Scale.ScaleX / sized;
            sized = Skin.Scale.ScaleX;
            if (by == 1 || Mode == null)
                return;
            SaveLayout();
            var kept = Path.GetDirectoryName(LayoutFile(Mode));
            if (Directory.Exists(kept))
                foreach (var f in Directory.GetFiles(kept, "*.xml"))
                    try
                    {
                        File.WriteAllText(f, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(f), "DockWidth=\"([0-9.]+)\"", m => $"DockWidth=\"{Math.Round(double.Parse(m.Groups[1].Value) * by)}\""));
                    }
                    catch (IOException e) { Log.Write("layout size: " + e.Message); }
            Apply(true);
        }
        public void SetLayout(string name)
        {
            if (Mode == name)
                return;
            SaveLayout();
            Mode = name;
            ((RadioButton)ModeRow.Children[Array.IndexOf(LayoutNames, name)]).IsChecked = true;
            Apply(true);
            Steps();
        }
        public void ResetLayout() => Apply(false);
        void Apply(bool saved)
        {
            whole = null;
            foreach (var c in Docked.ToList())
                c.Content = null; // a panel can only be in one place
            if (saved && File.Exists(LayoutFile(Mode)))
                try
                {
                    using var r = File.OpenText(LayoutFile(Mode));
                    if (Read(r))
                    {
                        ShowRail();
                        return;
                    }
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or System.Xml.XmlException or UnauthorizedAccessException) { Log.Write("layout unreadable: " + e.Message); }
            foreach (var w in Dock.FloatingWindows.ToList())
                w.Close();
            Dock.Layout = new LayoutRoot { RootPanel = Fresh(Mode) };
            ShowRail();
        }
        bool Read(TextReader r)
        {
            var x = new XmlLayoutSerializer(Dock);
            x.LayoutSerializationCallback += (s, e) => { if (Kinds.Any(k => k.Id == e.Model.ContentId)) e.Content = Panel<PageBase>(e.Model.ContentId); else e.Cancel = true; };
            x.Deserialize(r);
            foreach (var c in Docked)
                if (Kinds.FirstOrDefault(k => k.Id == c.ContentId) is { } k)
                {
                    c.Title = k.Title;
                    if (c is LayoutAnchorable a)
                        a.ToolTip = k.Hint;
                }
            return Docked.Any(c => c.Content != null);
        }
        void SaveLayout()
        {
            if (Mode == null || S.Game == null || whole != null)
                return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile(Mode)));
                using var w = File.Create(LayoutFile(Mode));
                new XmlLayoutSerializer(Dock).Serialize(w);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Write("layout not saved: " + e.Message); }
        }

        /// <summary>Brings a panel to the front, adding it to this layout when it isn't there.</summary>
        public void Open(string id, bool focus = true)
        {
            var c = Docked.FirstOrDefault(c => c.ContentId == id);
            if (c is LayoutAnchorable { IsHidden: true } h)
                h.Show();
            if (c == null && id == "learn" && Dock.Layout.RootPanel.Children.LastOrDefault() is LayoutPanel { Orientation: Orientation.Vertical } side && side.Children.All(x => x is LayoutAnchorablePane))
            {
                var pane = Tools(1, side.Children.Count == 1 ? 2 : 1);
                c = Make(id);
                pane.Children.Add((LayoutAnchorable)c);
                side.Children.Add(pane);
            } /* it is read while the other panels are used: a tall place of its own */
            if (c == null)
            {
                c = Make(id);
                var kin = Kinds.First(k => k.Id == id).Group;
                var beside = Docked.OfType<LayoutAnchorable>().Where(x => x.Parent is LayoutAnchorablePane && !x.IsFloating).Select(x => (LayoutAnchorablePane)x.Parent).Distinct().OrderByDescending(p => p.Children.Count(x => Kinds.FirstOrDefault(k => k.Id == x.ContentId)?.Group == kin) + (p.Children.Any(x => x.ContentId is "refs" or "access" or "hex") ? 1.5 : 0) + (id == "learn" && p.Children.Any(x => x.ContentId == "pseudo") ? 9 : 0)).FirstOrDefault();
                if (beside != null)
                    beside.Children.Add((LayoutAnchorable)c);
                else if (Dock.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault() is { } mid)
                    mid.Children.Add(c);
                else
                    Dock.Layout.RootPanel.Children.Add(new LayoutAnchorablePane((LayoutAnchorable)c));
            }
            c.IsSelected = true;
            if (focus)
                c.IsActive = true;
            Panel<PageBase>(id).Shown();
            ShowRail();
        }
        public void Go(string page) => Open(page switch { "Search" => "search", "Inspect" => "inspect", "Explore" => "classes", "Code" => "code", "Memory" => "map", _ => page.ToLowerInvariant() });
    }
}
