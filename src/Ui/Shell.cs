using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AvalonDock.Layout;

namespace PCEngine
{
    /// <summary>The sign of a panel, the same on its tab, in the bar on the left and in the menus: an icon, or two letters where letters say more.</summary>
    public sealed class PanelIcon : TextBlock
    {
        public static readonly DependencyProperty PanelProperty = DependencyProperty.Register(nameof(Panel), typeof(string), typeof(PanelIcon), new PropertyMetadata(null, (d, e) => ((PanelIcon)d).Draw()));
        public string Panel
        {
            get => (string)GetValue(PanelProperty); set => SetValue(PanelProperty, value);
        }
        public double Big { get; set; } = 15;
        public PanelIcon()
        {
            TextAlignment = TextAlignment.Center;
            IsHitTestVisible = false;
        }
        void Draw()
        {
            var g = MainWindow.Sign(Panel);
            bool letters = g.Length > 1 || g[0] < 0xE000;
            Text = g;
            MinWidth = Big + 3;
            if (g.Length > 2)
                Margin = new Thickness(Math.Max(0, Margin.Left - 2), Margin.Top, Math.Max(0, Margin.Right - 2), Margin.Bottom);
            if (letters)
            {
                FontFamily = new FontFamily("Cascadia Mono, Consolas");
                FontWeight = FontWeights.Bold;
                FontSize = Big - (g.Length > 1 ? 2.5 : 0);
            }
            else
            {
                FontFamily = (FontFamily)Application.Current.FindResource("Icons");
                FontWeight = FontWeights.Normal;
                FontSize = Big;
            }
        }
    }

    /// <summary>Tabs in a row. When they don't all fit, the last ones fold to their icon; the chosen one keeps its name.</summary>
    static class TabRow
    {
        const double Small = 42;
        static double[] Fit(Panel p, double wide)
        {
            var l = p.InternalChildren_().ToList();
            var w = l.Select(t => { t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return Math.Ceiling(t.DesiredSize.Width) + 1; /* rounding must not cost a letter */ }).ToArray();
            double all = w.Sum();
            for (int i = l.Count - 1; i >= 0 && all > wide; i--)
                if (l[i] is not TabItem { IsSelected: true } && w[i] > Small)
                {
                    all -= w[i] - Small;
                    w[i] = Small;
                }
            if (all > wide && l.FindIndex(t => t is TabItem { IsSelected: true }) is >= 0 and var on)
                w[on] = Math.Max(Small * 1.6, w[on] - (all - wide));
            return w;
        }
        static IEnumerable<UIElement> InternalChildren_(this Panel p) => p.Children.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed);
        public static Size Measure(Panel p, Size s, out double[] w)
        {
            w = Fit(p, s.Width);
            int i = 0;
            double high = 0;
            foreach (var c in p.InternalChildren_())
            {
                c.Measure(new Size(w[i++], s.Height));
                high = Math.Max(high, c.DesiredSize.Height);
            }
            return new Size(Math.Min(w.Sum(), s.Width), high);
        }
        public static Size Arrange(Panel p, Size s, double[] w)
        {
            double x = 0;
            int i = 0;
            foreach (var c in p.InternalChildren_().Take(w.Length))
            {
                c.Arrange(new Rect(x, 0, w[i], s.Height));
                x += w[i++];
            }
            return s;
        }
    }
    public sealed class ToolTabs : AvalonDock.Controls.AnchorablePaneTabPanel
    {
        double[] w = Array.Empty<double>(); protected override Size MeasureOverride(Size s) => TabRow.Measure(this, s, out w); protected override Size ArrangeOverride(Size s) => TabRow.Arrange(this, s, w);
    }
    public sealed class MiddleTabs : AvalonDock.Controls.DocumentPaneTabPanel
    {
        double[] w = Array.Empty<double>(); protected override Size MeasureOverride(Size s) => TabRow.Measure(this, s, out w); protected override Size ArrangeOverride(Size s) => TabRow.Arrange(this, s, w);
    }

    /// <summary>What the buttons on a group of panels do.</summary>
    public static class Panes
    {
        sealed class Act : ICommand
        {
            readonly Action<object> a; public Act(Action<object> a)
            {
                this.a = a;
            }
            public event EventHandler CanExecuteChanged { add { } remove { } }
            public bool CanExecute(object p) => true; public void Execute(object p) => a(p);
        }
        static MainWindow W => MainWindow.Now;
        public static readonly ICommand Hide = new Act(p => { if (p is LayoutAnchorable a) W.Shut(a); }), Pin = new Act(p => { if (p is LayoutAnchorable { IsAutoHidden: true } a) a.ToggleAutoHide(); }), Add = new Act(p => { if (Of(p) is { } g) Ui.Menu((FrameworkElement)p, W.PanelMenu(id => W.OpenIn(id, g))); }), More = new Act(p => { if (Of(p) is { } g && Picked(p) is { } c) Ui.Menu((FrameworkElement)p, W.PaneMenu(c, g)); });
        static ILayoutContainer Of(object p) => (p is AvalonDock.Controls.LayoutAnchorablePaneControl a ? a.Model : (p as AvalonDock.Controls.LayoutDocumentPaneControl)?.Model) as ILayoutContainer; static LayoutContent Picked(object p) => (p as TabControl)?.SelectedItem as LayoutContent;
    }

    /// <summary>The menus, the bar with every panel, and the groups panels sit in.</summary>
    public partial class MainWindow
    {
        public static string Sign(string id) => Kinds.FirstOrDefault(k => k.Id == id)?.Icon ?? "\uE8A5";
        static readonly string[] Usual = { "make", "search", "cheats", "values", "inspect", "hex", "classes", "code", "pseudo", "functions", "strings", "refs", "access", "hunt", "stops", "map", "script", "learn" };
        static readonly string[] Groups = { "Find and change", "Code", "Debug", "Game", "Write and learn" };

        // ---- the bar on the left ----

        readonly Dictionary<string, Button> rail = new();
        bool roomy = true; protected override void OnRenderSizeChanged(SizeChangedInfo i)
        {
            base.OnRenderSizeChanged(i);
            if (i.WidthChanged && roomy != (ActualWidth / Skin.Scale.ScaleX >= 1250))
                SetUpRail();
        }
        internal void SetUpRail()
        {
            RailRow.Children.Clear();
            rail.Clear();
            bool room = ActualWidth == 0 || ActualWidth / Skin.Scale.ScaleX >= 1250, wide = !Prefs.Now.RailSlim && room;
            roomy = room;
            RailWide.Visibility = room ? Visibility.Visible : Visibility.Collapsed; /* a narrow window needs the place for the panels */
            var ids = Prefs.Now.Rail ?? Usual.ToList();
            string last = null;
            Rail.Width = wide ? 146 : 46;
            foreach (var k in Kinds.Where(k => ids.Contains(k.Id)).OrderBy(k => Array.IndexOf(Groups, k.Group)))
            {
                if (k.Group != last)
                {
                    if (wide)
                    {
                        var h = new TextBlock { Text = k.Group, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(13, last == null ? 6 : 12, 0, 3) };
                        h.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
                        RailRow.Children.Add(h);
                    }
                    else if (last != null)
                        RailRow.Children.Add(new Border { Height = 1, Margin = new Thickness(9, 5, 9, 5), Background = Ui.Brush("Line") });
                }
                last = k.Group;
                var b = RailButton(k.Id, k.Title, wide);
                Keymap.Tip(b, k.Title + ". " + k.Hint, CommandOf(k.Id));
                b.Click += (s, e) => Flip(k.Id);
                b.MouseRightButtonUp += (s, e) => { Ui.Menu(b, new Control[] { Ui.Item("Open " + k.Title, () => Open(k.Id)), Ui.Item("Take off this bar", () => OnRail(k.Id, false)) }); e.Handled = true; };
                rail[k.Id] = b;
                RailRow.Children.Add(b);
            }
            RailMore.Content = Face("\uE71D", "All panels", wide);
            RailWide.Content = Face(wide ? "\uE76B" : "\uE76C", "Hide names", wide);
            ShowRail();
        }
        static UIElement Face(string glyph, string name, bool wide)
        {
            var i = new TextBlock { Text = glyph, FontFamily = (FontFamily)Bits.Res("Icons"), FontSize = 16, Width = 43, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var p = new StackPanel { Orientation = Orientation.Horizontal, Children = { i } };
            if (wide)
                p.Children.Add(new TextBlock { Text = name, FontFamily = (FontFamily)Bits.Res("UiFont"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
        static Button RailButton(string id, string name, bool wide)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new PanelIcon { Big = 17, Width = 43, Panel = id, VerticalAlignment = VerticalAlignment.Center });
            if (wide)
                p.Children.Add(new TextBlock { Text = name, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = (Style)Bits.Res("RailItem"), Content = p, Tag = "" };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            ToolTipService.SetInitialShowDelay(b, 150);
            ToolTipService.SetPlacement(b, System.Windows.Controls.Primitives.PlacementMode.Right);
            return b;
        }
        static string CommandOf(string id) => id is "refs" or "inspect" or "pseudo" ? id : "panel." + id;
        /// <summary>Which panels are on screen, which are behind another, and which are closed.</summary>
        void ShowRail()
        {
            var seen = OnScreen().ToHashSet();
            var here = Docked.Where(c => c is not LayoutAnchorable { IsHidden: true }).Select(c => c.ContentId).ToHashSet();
            foreach (var (id, b) in rail)
                b.Tag = seen.Contains(id) ? "seen" : here.Contains(id) ? "here" : "";
        }
        /// <summary>Shows a panel; the one that has the focus already is closed instead.</summary>
        void Flip(string id)
        {
            if (Docked.FirstOrDefault(c => c.ContentId == id) is LayoutAnchorable { IsActive: true, IsHidden: false } a && a.IsSelected && a.Parent is ILayoutContainer { ChildrenCount: > 1 })
                Shut(a);
            else
                Open(id);
        }
        void OnRail(string id, bool on)
        {
            var l = Prefs.Now.Rail ?? Usual.ToList();
            l.Remove(id);
            if (on)
                l.Add(id);
            Prefs.Now.Rail = l;
            Prefs.Now.Save();
            SetUpRail();
        }
        void RailMoreClick(object s, RoutedEventArgs e) => Ui.Menu(RailMore, PanelMenu(id => Open(id)).Append(new Separator()).Append(RailMenu()));
        void RailWideClick(object s, RoutedEventArgs e)
        {
            Prefs.Now.RailSlim = !Prefs.Now.RailSlim;
            Prefs.Now.Save();
            SetUpRail();
        }
        MenuItem RailMenu()
        {
            var m = new MenuItem { Header = "Show in this bar", Tag = "\uE718" };
            var on = Prefs.Now.Rail ?? Usual.ToList();
            foreach (var k in Kinds)
            {
                var i = Ui.Item(k.Title, () => OnRail(k.Id, !on.Contains(k.Id)));
                i.IsChecked = on.Contains(k.Id);
                m.Items.Add(i);
            }
            m.Items.Add(new Separator());
            m.Items.Add(Ui.Item("The usual ones", () => { Prefs.Now.Rail = null; Prefs.Now.Save(); SetUpRail(); }));
            return m;
        }

        // ---- lists of panels ----

        MenuItem PanelItem(PanelKind k, Action<string> open, HashSet<string> seen)
        {
            var m = Acts.Do(k.Title, "@" + CommandOf(k.Id), () => open(k.Id));
            m.Icon = new PanelIcon { Panel = k.Id };
            m.IsChecked = seen.Contains(k.Id);
            m.ToolTip = k.Hint;
            return m;
        }
        /// <summary>Every panel, by what it is for.</summary>
        internal IEnumerable<Control> PanelMenu(Action<string> open)
        {
            var seen = OnScreen().ToHashSet();
            foreach (var g in Groups)
            {
                var m = new MenuItem { Header = g, Tag = g == "Code" ? "\uE943" /* its own sign is letters, too wide for the glyphs' place */ : Sign(Kinds.First(k => k.Group == g).Id) };
                foreach (var k in Kinds.Where(k => k.Group == g))
                    m.Items.Add(PanelItem(k, open, seen));
                yield return m;
            }
        }

        internal void Shut(LayoutAnchorable a)
        {
            a.Hide();
            ShowRail();
        }
        internal void OpenIn(string id, ILayoutContainer pane)
        {
            var c = Docked.FirstOrDefault(c => c.ContentId == id) ?? Make(id);
            Put(c, pane);
            c.IsSelected = c.IsActive = true;
            Panel<PageBase>(id).Shown();
            ShowRail();
        }
        static void Put(LayoutContent c, ILayoutContainer pane)
        {
            if (c.Parent == pane)
                return;
            c.Parent?.RemoveChild(c);
            if (pane is LayoutAnchorablePane p)
                p.Children.Add((LayoutAnchorable)c);
            else if (pane is LayoutDocumentPane d)
                d.Children.Add(c);
            c.Root?.CollectGarbage();
        }
        IEnumerable<ILayoutContainer> AllPanes => Dock.Layout.RootPanel.Descendents().Where(x => x is LayoutAnchorablePane or LayoutDocumentPane).Cast<ILayoutContainer>().Where(p => p.ChildrenCount > 0);
        internal IEnumerable<Control> PaneMenu(LayoutContent c, ILayoutContainer pane)
        {
            MenuItem I(string t, string glyph, Action a, bool on = true, string key = "")
            {
                var m = Acts.Do(t, key, a, on);
                m.Tag = glyph;
                return m;
            }
            bool one = pane.ChildrenCount < 2;
            yield return I(whole == null ? "Enlarge " + c.Title : "Back to the layout", "\uE740", Enlarge, true, "@enlarge");
            yield return I("Move into its own window", "\uE8A7", () => c.Float());
            if (c is LayoutAnchorable a && pane is LayoutAnchorablePane)
                yield return I("Fold away to the edge", "\uE77A", () => a.ToggleAutoHide());
            yield return new Separator();
            yield return I("Split to the right", "\uE90D", () => SplitOff(c, pane, false), !one);
            yield return I("Split below", "\uE90E", () => SplitOff(c, pane, true), !one);
            var to = new MenuItem { Header = "Move beside", Tag = "\uE8DE" };
            foreach (var p in AllPanes.Where(p => p != pane))
                to.Items.Add(Ui.Item(string.Join(", ", p.Children.OfType<LayoutContent>().Take(3).Select(x => x.Title)), () => { Put(c, p); c.IsSelected = true; }));
            to.IsEnabled = to.Items.Count > 0;
            yield return to;
            yield return new Separator();
            yield return I("Close " + c.Title, "\uE8BB", () => { if (c is LayoutAnchorable x) Shut(x); });
            yield return I("Close the others here", "", () => { foreach (var x in pane.Children.OfType<LayoutAnchorable>().Where(x => x != c).ToList()) x.Hide(); ShowRail(); }, !one);
            yield return I("Reset this layout", "\uE72C", ResetLayout);
        }
        void SplitOff(LayoutContent c, ILayoutContainer pane, bool below)
        {
            if (pane.Parent is not LayoutPanel up || pane is not ILayoutPanelElement me)
                return;
            pane.RemoveChild(c);
            ILayoutPanelElement own = pane is LayoutDocumentPane ? new LayoutDocumentPane(c) : new LayoutAnchorablePane((LayoutAnchorable)c);
            var way = below ? Orientation.Vertical : Orientation.Horizontal;
            dynamic size = pane, half = own; /* both kinds of group have a size, in a type of their own */
            half.DockMinWidth = size.DockMinWidth;
            half.DockMinHeight = size.DockMinHeight;
            if (up.Orientation == way)
            {
                if (below)
                    half.DockHeight = size.DockHeight = Half(size.DockHeight);
                else
                    half.DockWidth = size.DockWidth = Half(size.DockWidth);
                up.Children.Insert(up.Children.IndexOf(me) + 1, own);
            }
            else
            {
                var both = new LayoutPanel { Orientation = way, DockWidth = size.DockWidth, DockHeight = size.DockHeight };
                up.ReplaceChild(me, both);
                size.DockWidth = size.DockHeight = half.DockWidth = half.DockHeight = new GridLength(1, GridUnitType.Star);
                both.Children.Add(me);
                both.Children.Add(own);
            }
            c.IsSelected = c.IsActive = true;
            static GridLength Half(GridLength g) => new(g.Value / 2, g.GridUnitType);
        }

        string whole; /* the layout behind an enlarged panel */
        /// <summary>One panel over the whole window, and back.</summary>
        public void Enlarge()
        {
            if (S.Game == null)
                return;
            if (whole != null)
            {
                var was = whole;
                whole = null;
                Toast.Visibility = Visibility.Collapsed;
                foreach (var c in Docked.ToList())
                    c.Content = null;
                using var r = new StringReader(was);
                Read(r);
                ShowRail();
                return;
            }
            var on = Docked.FirstOrDefault(c => c.IsActive) ?? Docked.FirstOrDefault(c => c.IsLastFocusedDocument) ?? Docked.FirstOrDefault(c => c.IsSelected && c.Parent is LayoutDocumentPane);
            if (on == null)
                return;
            var id = on.ContentId;
            var w = new StringWriter();
            new AvalonDock.Serializer.Xml.XmlLayoutSerializer(Dock).Serialize(w);
            foreach (var c in Docked.ToList())
                c.Content = null;
            Dock.Layout = new LayoutRoot { RootPanel = new LayoutPanel(Middle(1, 1, id)) };
            whole = w.ToString();
            Say($"{on.Title} has the whole window.", "Back", Enlarge);
            ShowRail();
        }

        // ---- the menu bar ----

        void SetUpMenus()
        {
            void M(string name, Func<IEnumerable<Control>> fill)
            {
                var m = new MenuItem { Header = name, Style = (Style)Bits.Res("BarItem") };
                m.Items.Add(new MenuItem());
                m.SubmenuOpened += (s, e) => { if (e.OriginalSource != m) return; m.Items.Clear(); foreach (var i in fill()) m.Items.Add(i); };
                Bar.Items.Add(m);
            }
            MenuItem C(string id, string glyph = null, string name = null)
            {
                var c = Keymap.All.First(c => c.Id == id);
                var m = Acts.Do(name ?? c.Name, "@" + id, () => c.Do(), c.Bare || S.Game != null);
                m.Tag = glyph;
                return m;
            }
            MenuItem A(string name, string glyph, Action a, bool on = true, string key = "")
            {
                var m = Acts.Do(name, key, a, on);
                m.Tag = glyph;
                return m;
            }
            Separator L() => new();
            bool G() => S.Game != null;
            MenuItem Sub(string name, string glyph, IEnumerable<Control> of, bool on = true)
            {
                var m = new MenuItem { Header = name, Tag = glyph, IsEnabled = on };
                foreach (var i in of)
                    m.Items.Add(i);
                return m;
            }

            M("_File", () => new Control[] { C("games", "\uE7FC", "Choose a game\u2026"), C("file", "\uE8E5", "Open a file without running it\u2026"), A("Save the changed file as\u2026", "\uE792", SaveFile, S.Game?.File_ != null), A("Open the practice game", "\uE7BE", () => OpenPractice()), L(), A("Open a table\u2026", "\uE838", () => { Open("values"); Panel<ValuesPanel>("values").OpenTable(); }, G()), A("Save the table\u2026", "\uE74E", () => { Open("values"); Panel<ValuesPanel>("values").SaveTable(); }, G()), L(), A("Let go of this game", "\uE8BB", () => S.Close(), G()), C("settings", "\uE713", "Options\u2026"), L(), A("Exit", "", Close, true, "Alt+F4") });
            M("_Edit", () => new Control[] { C("undo", "\uE7A7"), C("redo", "\uE7A6"), L(), C("name", "\uE8AC", "Name\u2026"), C("comment", "\uE90A", "Comment\u2026"), C("bookmark", "\uE718", S.Marked(S.Cursor) ? "Remove the bookmark" : "Bookmark"), L(), A("Change the instruction\u2026", "\uE70F", () => { Open("code"); Panel<CodePanel>("code").Edit(); }, G(), "@edit"), A("Turn the instruction off or on", "\uE7E8", () => { Open("code"); Panel<CodePanel>("code").Off(); }, G(), "@off"), C("hook", "\uE943"), A("Put all changed code back", "\uE72C", () => { foreach (var c in S.Changes.ToList()) S.PutBack(c); ShowChanges(); }, S.Changes.Count > 0), L(), C("copyat", "\uE8C8"), C("signature") });
            M("_Jump", () => new Control[] { C("go", "\uE751", "Go to\u2026"), C("back", "\uE72B"), C("forward", "\uE72A"), L(), C("fn.next", "\uE74B"), C("fn.prev", "\uE74A"), C("fn.start"), C("entry", "\uE768"), L(), C("refs", "\uE8AB"), C("bookmark.next", "\uE718") });
            M("_Search", () => new Control[] { C("panel.search", Sign("search"), "A value in memory"), C("panel.hunt", Sign("hunt"), "The code behind something you do"), L(), C("find.text", Sign("lookup"), "Lines of code\u2026"), C("find.number", null, "A number in the code\u2026"), C("find.bytes", null, "Bytes\u2026"), L(), C("panel.functions", Sign("functions"), "Functions"), C("panel.strings", Sign("strings"), "Strings"), C("panel.classes", Sign("classes"), "Classes"), C("panel.finds", Sign("finds"), "Known code"), C("panel.imports", Sign("imports"), "Imports, exports, sections"), L(), C("panel.camera", Sign("camera"), "The camera"), C("panel.paths", Sign("paths"), "Pointer paths") });
            M("_View", () => PanelMenu(id => Open(id)).Concat(new Control[] { L(), Sub("Layout", "\uE8A9", LayoutNames.Select(n => { var m = Acts.Do(n, "@layout." + n, () => SetLayout(n), G()); m.IsChecked = n == Mode; return (Control)m; }).Append(L()).Append(C("reset"))), C("enlarge", "\uE740"), C("graph.any", null, Made<CodePanel>("code")?.IsDrawn == true ? "Code as a list" : "Code as a graph"), L(), C("bigger", "\uE8E8"), C("smaller", "\uE8E7"), Sub("Theme", "\uE790", ThemeItems()) }));
            M("_Debug", () => new Control[] { C("run", "\uE768"), C("into"), C("over"), C("out"), C("runto"), L(), C("stop", "\uE91F"), C("panel.stops", Sign("stops"), "Breakpoints"), A("Leave the debugger", "\uE711", () => { S.StopDebug(); Redraw(); }, S.Debugger?.Attached == true), L(), C("writes"), C("access"), L(), C("freeze", "\uE769", S.Frozen ? "Let the game go on" : "Pause the game"), C("moment", "\uE893"), C("speed.up"), C("speed.down"), C("speed.normal") });
            M("_Tools", () => new Control[] { C("panel.make", Sign("make"), "Make a cheat"), C("panel.cheats", Sign("cheats"), "Cheats"), C("panel.script", Sign("script"), "Scripts"), C("panel.console", "\uE756", "The game's console"), L(), A("Submit my cheats to PMod\u2026", "\uE72D", () => Submit.Open(S, S.OwnCheats.ToList()), G() && S.OwnCheats.Any()), L(), C("palette", "\uE721", "Do anything by name\u2026"), C("again", "\uE72C"), L(), C("ai", "\uE99A", "Connect an AI\u2026") });
            M("_Options", () => new Control[] { A("Theme and colours\u2026", "\uE790", () => OpenSettings("Look")), A("Fonts and sizes\u2026", "\uE8D2", () => OpenSettings("Fonts")), A("Code view\u2026", "\uE943", () => OpenSettings("Code")), A("Keys\u2026", "\uE765", () => OpenSettings("Keys")), A("Games\u2026", "\uE7FC", () => OpenSettings("Games")), A("Updates\u2026", "\uE895", () => OpenSettings("Updates")), L(), Sub("Theme", "", ThemeItems()), Sub("Keys as in", "", Keymap.Sets.Keys.Select(k => { var m = Ui.Item(k, () => { Prefs.Now.KeySet = k; Prefs.Now.Save(); Keymap.Tell(); }); m.IsChecked = Prefs.Now.KeySet == k; return (Control)m; })), Check("Roomy rows", Prefs.Now.Roomy, () => { Prefs.Now.Roomy ^= true; Prefs.Now.Save(); Skin.Apply(); }), Check("Names in the panel bar", !Prefs.Now.RailSlim, () => RailWideClick(null, null)) });
            M("_Help", () => new Control[] { C("panel.learn", "\uE7BE", "Learn: how do I\u2026?"), A("Every key\u2026", "\uE765", () => OpenSettings("Keys")), A("What's on the page of releases", "\uE774", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/itay2405/PCEngine/releases") { UseShellExecute = true })), L(), A("About PCEngine", "\uE946", () => OpenSettings("About")) });
            static MenuItem Check(string t, bool on, Action a)
            {
                var m = Ui.Item(t, a);
                m.IsChecked = on;
                return m;
            }
        }
        static IEnumerable<Control> ThemeItems() => Skin.Themes.Select(t => { var m = Ui.Item(t.Name, () => { Prefs.Now.Theme = t.Name; Prefs.Now.Colours.Clear(); Prefs.Now.Save(); Skin.Apply(); }); m.IsChecked = Skin.Chosen == t; return (Control)m; });
        /// <summary>The code's letters one step bigger or smaller.</summary>
        void Letters(double by)
        {
            Prefs.Now.CodeSize = Math.Clamp(Prefs.Now.CodeSize + by, 9, 22);
            Prefs.Now.Save();
            Skin.Apply();
            Say($"Code is {Prefs.Now.CodeSize:0.#} points now.");
        }
        /// <summary>The start of the next or the previous function.</summary>
        void NextFunction(int way)
        {
            long at = S.Cursor;
            var a = S.Study(at);
            if (a == null || a.Starts.Length == 0)
                return;
            int i = Array.BinarySearch(a.Starts, (int)(at - a.Base));
            i = way == 0 ? i < 0 ? ~i - 1 : i : i < 0 ? way > 0 ? ~i : ~i - 1 : i + way;
            if (i >= 0 && i < a.Starts.Length)
                S.Go(a.Base + a.Starts[i]);
        }
        void Entry()
        {
            if (S.Game?.Main is { } m)
                S.Go(m.Base + S.Game.I32(m.Base + S.Game.I32(m.Base + 0x3C) + 40));
        }
    }
}
