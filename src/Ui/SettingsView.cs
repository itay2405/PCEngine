using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Everything the user can set, over the window. Colours and sizes change behind it while choosing.</summary>
    public sealed class SettingsView : Grid
    {
        static MainWindow W => MainWindow.Now; static Prefs P => Prefs.Now; readonly ListBox sections = new() { Width = 170, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 4, 0, 0) }; readonly ScrollViewer page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 18, 24, 18) }; (Command c, int which, TextBlock says)? catching; string find = "";
        public static readonly string[] Names = { "Look", "Fonts", "Code", "Keys", "Games", "Updates", "AI", "About" };
        public SettingsView()
        {
            SetResourceReference(BackgroundProperty, "Shade");
            MouseDown += (s, e) => { if (e.OriginalSource == this) W.CloseSettings(); };
            System.Windows.Automation.AutomationProperties.SetName(sections, "Settings");
            foreach (var n in Names)
                sections.Items.Add(new ListBoxItem { Content = n, Padding = new Thickness(12, 7, 12, 7) });
            sections.SelectionChanged += (s, e) => Fill();
            var title = Text("Settings", "Text", 17, true);
            title.Margin = new Thickness(12, 16, 0, 10);
            var left = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            left.Children.Add(title);
            left.Children.Add(sections);
            var side = new Border { Child = left, Padding = new Thickness(8, 0, 8, 8), BorderThickness = new Thickness(0, 0, 1, 0) };
            side.SetResourceReference(Border.BorderBrushProperty, "Line");
            side.SetResourceReference(Border.BackgroundProperty, "Sidebar");
            DockPanel.SetDock(side, Dock.Left);
            var close = new Button { Content = "\uE8BB", Style = (Style)Bits.Res("Tool"), ToolTip = "Close  (Esc)", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0) };
            System.Windows.Automation.AutomationProperties.SetName(close, "Close settings");
            close.Click += (s, e) => W.CloseSettings();
            var right = new Grid { Children = { page, close } };
            var all = new DockPanel { Children = { side, right } };
            var box = new Border { Child = all, Width = 880, Height = 620, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            box.SetResourceReference(Border.BackgroundProperty, "Surface");
            box.SetResourceReference(Border.BorderBrushProperty, "Edge");
            Children.Add(box);
            SizeChanged += (s, e) => { box.Width = Math.Min(880, Math.Max(300, ActualWidth - 40)); box.Height = Math.Min(620, Math.Max(200, ActualHeight - 40)); };
            Updater.Changed += () => Dispatcher.BeginInvoke(() => { if (IsVisible && Now == "Updates") Fill(); });
        }
        string Now => (sections.SelectedItem as ListBoxItem)?.Content as string; public void Show(string name)
        {
            int i = Array.IndexOf(Names, name);
            if (i >= 0)
                sections.SelectedIndex = i;
            else if (sections.SelectedIndex < 0)
                sections.SelectedIndex = 0;
            else
                Fill();
            (sections.SelectedItem as ListBoxItem)?.Focus();
        }
        static TextBlock Text(string t, string tone, double size = 12.5, bool bold = false)
        {
            var b = new TextBlock { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(TextBlock.ForegroundProperty, tone);
            return b;
        }
        static Border Group(params UIElement[] rows)
        {
            var p = new StackPanel();
            foreach (var r in rows)
            {
                if (p.Children.Count > 0)
                {
                    var l = new Border { Height = 1, Margin = new Thickness(14, 0, 14, 0) };
                    l.SetResourceReference(Border.BackgroundProperty, "Line");
                    p.Children.Add(l);
                }
                p.Children.Add(r);
            }
            return new Border { Child = p, Style = (Style)Bits.Res("Group") };
        }
        static FrameworkElement Row(string name, string hint, FrameworkElement what)
        {
            var d = new DockPanel { Margin = new Thickness(14, 9, 14, 9), MinHeight = 28 };
            DockPanel.SetDock(what, Dock.Right);
            what.VerticalAlignment = VerticalAlignment.Center;
            what.Margin = new Thickness(16, 0, 0, 0);
            System.Windows.Automation.AutomationProperties.SetName(what, name);
            d.Children.Add(what);
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Text(name, "Text"));
            if (hint != null)
                t.Children.Add(Text(hint, "Muted", 11.5));
            d.Children.Add(t);
            return d;
        }
        static TextBlock Head(string t)
        {
            var b = Text(t, "Muted", 12, true);
            b.Margin = new Thickness(2, 0, 0, 7);
            return b;
        }
        static CheckBox Switch(bool on, Action<bool> a)
        {
            var c = new CheckBox { IsChecked = on, Style = (Style)Bits.Res("Switch") };
            c.Click += (s, e) => { a(c.IsChecked == true); P.Save(); };
            return c;
        }
        static Button Do(string t, Action a)
        {
            var b = new Button { Content = t, Style = (Style)Bits.Res("Ghost"), Height = 28, Padding = new Thickness(12, 0, 12, 0) };
            b.Click += (s, e) => a();
            return b;
        }
        static ComboBox Pick(IEnumerable<string> from, string now, double wide, Action<string> a)
        {
            var c = new ComboBox { ItemsSource = from.ToList(), SelectedItem = now, Width = wide, Height = 28 };
            c.SelectionChanged += (s, e) => { if (c.SelectedItem is string t) a(t); };
            return c;
        }
        static void Repaint()
        {
            P.Save();
            Skin.Apply();
        }

        void Fill()
        {
            catching = null;
            var p = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            switch (Now)
            {
                case "Look":
                    Look(p);
                    break;
                case "Fonts":
                    FontsPage(p);
                    break;
                case "Code":
                    CodePage(p);
                    break;
                case "Keys":
                    Keys(p);
                    break;
                case "Games":
                    Games(p);
                    break;
                case "Updates":
                    Updates(p);
                    break;
                case "AI":
                    Ai(p);
                    break;
                default:
                    About(p);
                    break;
            }
            var top = page.VerticalOffset;
            bool same = (page.Tag as string) == Now;
            page.Tag = Now;
            page.Content = p;
            page.ScrollToVerticalOffset(same ? top : 0);
        }

        // ---- look ----

        void Look(StackPanel p)
        {
            p.Children.Add(Head("Theme"));
            var tiles = new WrapPanel { Margin = new Thickness(-4, 0, 0, 10) };
            foreach (var t in Skin.Themes)
            {
                var c = Skin.Mix(t, null);
                Brush B(string k)
                {
                    var b = new SolidColorBrush(c[k]);
                    b.Freeze();
                    return b;
                }
                var lines = new StackPanel { Margin = new Thickness(9, 8, 9, 8) };
                void Line(params (double w, string k)[] bits)
                {
                    var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
                    foreach (var (w, k) in bits)
                        l.Children.Add(new Border { Width = w, Height = 4, CornerRadius = new CornerRadius(2), Background = B(k), Margin = new Thickness(0, 0, 4, 0) });
                    lines.Children.Add(l);
                }
                Line((22, "DPointer"), (34, "Text"));
                Line((14, "DReal"), (18, "DNumber"), (26, "DText"));
                Line((40, "DCode"), (16, "Muted"));
                lines.Children.Add(new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = B("Accent"), Width = 30, HorizontalAlignment = HorizontalAlignment.Left });
                bool on = Skin.Chosen == t;
                var pic = new Border { Child = lines, Background = B("Bg"), CornerRadius = new CornerRadius(6), Height = 58 };
                var name = Text(t.Name, on ? "Text" : "Muted", 11.5, on);
                name.Margin = new Thickness(4, 5, 0, 1);
                var body = new StackPanel { Children = { pic, name } };
                var b2 = new Button { Content = body, Width = 118, Style = (Style)Bits.Res("Tile"), Margin = new Thickness(4, 0, 4, 8) };
                if (on)
                    b2.SetResourceReference(Control.BorderBrushProperty, "Accent");
                System.Windows.Automation.AutomationProperties.SetName(b2, t.Name + (on ? " theme, in use" : " theme"));
                b2.Click += (s, e) => { P.Theme = t.Name; P.Colours.Clear(); Repaint(); Fill(); };
                tiles.Children.Add(b2);
            }
            p.Children.Add(tiles);
            p.Children.Add(Head("Colours"));
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(6, 4, 6, 4) };
            foreach (var (key, name) in Skin.Seeds)
            {
                var spot = new Button { Width = 22, Height = 22, Style = (Style)Bits.Res("Swatch"), ToolTip = "Pick a colour" };
                spot.SetResourceReference(Control.BackgroundProperty, key);
                System.Windows.Automation.AutomationProperties.SetName(spot, "Pick: " + name);
                var box = new TextBox { Style = (Style)Bits.Res("Box"), Width = 82, Height = 26, MaxLength = 7, Text = P.Colours.GetValueOrDefault(key) ?? Skin.Chosen[key], FontFamily = (FontFamily)Bits.Res("MonoFont"), ToolTip = "A colour like #4C7DFF" };
                System.Windows.Automation.AutomationProperties.SetName(box, name);
                void Put()
                {
                    var c = Skin.Parse(box.Text);
                    if (c.A != 255)
                    {
                        box.Text = P.Colours.GetValueOrDefault(key) ?? Skin.Chosen[key];
                        return;
                    }
                    if (Skin.Hex(c) == Skin.Chosen[key].ToUpperInvariant())
                        P.Colours.Remove(key);
                    else
                        P.Colours[key] = Skin.Hex(c);
                    Repaint();
                }
                box.LostKeyboardFocus += (s, e) => Put();
                box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Put(); e.Handled = true; } };
                spot.Click += (s, e) => PickColour(spot, box, Put);
                var row = new DockPanel { Margin = new Thickness(8, 4, 12, 4) };
                DockPanel.SetDock(box, Dock.Right);
                DockPanel.SetDock(spot, Dock.Left);
                row.Children.Add(box);
                row.Children.Add(spot);
                var n = Text(name, "Text", 12);
                n.Margin = new Thickness(9, 0, 0, 0);
                row.Children.Add(n);
                grid.Children.Add(row);
            }
            var share = new WrapPanel { Margin = new Thickness(14, 8, 14, 10) };
            share.Children.Add(Do("Copy theme", () => { Clipboard.SetText(JsonSerializer.Serialize(new { theme = P.Theme, colours = P.Colours })); W.Say("Theme copied. Others can paste it here."); }));
            var paste = Do("Paste theme", Paste);
            paste.Margin = new Thickness(8, 0, 8, 0);
            share.Children.Add(paste);
            share.Children.Add(Do("Undo my colours", () => { P.Colours.Clear(); Repaint(); Fill(); }));
            p.Children.Add(Group(grid, share));
        }

        // ---- fonts and sizes ----

        /// <summary>A few lines as the code view draws them, so a font can be judged without closing the settings.</summary>
        sealed class Sample : Canvas2
        {
            static readonly (string t, string tone)[][] lines = { new[] { ("+20B0  ", "Faint"), ("movss    ", "Text"), ("xmm1", "DReal"), (", [", "Muted"), ("rcx", "DReal"), ("+", "Muted"), ("0xC", "DNumber"), ("]", "Muted") }, new[] { ("+20C1  ", "Faint"), ("call     ", "Bad"), ("HurtEntity", "DCode"), ("   \"1lI 0O {}\"", "DText") }, new[] { ("if", "DPointer"), (" (", "Muted"), ("health", "Text"), (" < ", "Muted"), ("0.0f", "DReal"), (")", "Muted") } };
            public Sample()
            {
                Focusable = false;
            }
            protected override Size MeasureOverride(Size s) => new(0, Glyphs.Row * lines.Length + 16);
            protected override void OnRender(DrawingContext d)
            {
                d.DrawRoundedRectangle(B("Bg"), null, new Rect(RenderSize), 6, 6);
                for (int i = 0; i < lines.Length; i++)
                {
                    double x = 12;
                    foreach (var (t, tone) in lines[i])
                        x = Glyphs.Draw(d, t, x, 8 + i * Glyphs.Row, B(tone), Dpi, false, ActualWidth - 8);
                }
            }
        }
        const string Usual = "Inter (comes with PCEngine)";
        void FontsPage(StackPanel p)
        {
            var words = Fonts.SystemFontFamilies.Where(Readable).Select(f => f.Source).OrderBy(f => f).Prepend(Usual).ToList();
            var sample = new Sample { Margin = new Thickness(14, 10, 14, 10) };
            p.Children.Add(Head("Fonts"));
            var mono = Fonts.SystemFontFamilies.Where(Fixed).Select(f => f.Source).OrderBy(f => f).ToList();
            var code = new Slider { Minimum = 9, Maximum = 22, Value = P.CodeSize, Width = 170, TickFrequency = .5, IsSnapToTickEnabled = true, ToolTip = P.CodeSize + " px" };
            code.ValueChanged += (s, e) => { P.CodeSize = code.Value; code.ToolTip = code.Value + " px"; Repaint(); };
            p.Children.Add(Group(Row("Code font", "For code, addresses and values. Only fonts whose letters are all as wide", Pick(mono, mono.Contains(P.Font) ? P.Font : mono.Contains("Cascadia Mono") ? "Cascadia Mono" : "Consolas", 230, f => { P.Font = f; Repaint(); sample.InvalidateMeasure(); })), Row("Code size", "Also Ctrl+= and Ctrl+-", code), sample, Row("Everything else", "Menus, lists and buttons", Pick(words, words.Contains(P.UiFont) ? P.UiFont : Usual, 230, f => { P.UiFont = f == Usual ? "" : f; Repaint(); }))));
            p.Children.Add(Head("Sizes"));
            p.Children.Add(Group(Row("Size of the whole window", "Everything but the code", Pick(new[] { "80 %", "90 %", "100 %", "110 %", "125 %", "150 %" }, Math.Round(P.Scale * 100) + " %", 100, t => { P.Scale = double.Parse(t[..^2]) / 100; Repaint(); })), Row("More room between rows", "Easier to hit, but less fits on screen", Switch(P.Roomy, on => { P.Roomy = on; Repaint(); sample.InvalidateMeasure(); }))));
            var back = Do("Back to how it came", () => { P.Font = P.UiFont = ""; P.CodeSize = 12.5; P.Scale = 1; P.Roomy = false; Repaint(); Fill(); });
            back.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(back);
            code.ValueChanged += (s, e) => sample.InvalidateMeasure();
        }
        static bool Readable(FontFamily f)
        {
            try
            {
                return new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var g) && !g.Symbol && "aZ0".All(c => g.CharacterToGlyphMap.ContainsKey(c));
            }
            catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException) { return false; }
        }

        // ---- code ----

        void CodePage(StackPanel p)
        {
            CheckBox S(bool on, Action<bool> a) => Switch(on, v => { a(v); Repaint(); });
            p.Children.Add(Head("Which view"));
            p.Children.Add(Group(Row("Start with the graph", "Blocks and arrows. The list is one click or key away", S(P.GraphFirst, v => P.GraphFirst = v)), Row("Small map beside a graph", "Shows the whole function when only a part fits", S(P.Overview, v => P.Overview = v)), Row("Strip of the whole program", "Where named code, unnamed code and data are. Click to go there", S(P.Band, v => P.Band = v))));
            p.Children.Add(Head("The list"));
            p.Children.Add(Group(Row("Jump arrows", "Lines from every jump to where it lands", S(P.Arrows, v => P.Arrows = v)), Row("Names where jumps land", "With where they come from", S(P.Labels, v => P.Labels = v)), Row("Addresses", null, S(P.Addresses, v => P.Addresses = v)), Row("Bytes", "What each instruction is made of", S(P.Bytes, v => P.Bytes = v))));
            p.Children.Add(Head("Pseudocode"));
            p.Children.Add(Group(Row("Say what a number is for", "sub(dwSize: 4096): the names Windows gives its functions' parameters", S(P.Hints, v => { P.Hints = v; MainWindow.Now.Panel<PseudoPanel>("pseudo").Again(); }))));
            p.Children.Add(Head("Everywhere"));
            p.Children.Add(Group(Row("Preview what the mouse rests on", "The first lines of a function, a text or a value, without going there", S(P.Peek, v => P.Peek = v))));
        }
        /// <summary>Hue, strength and brightness, seen at once in the whole window.</summary>
        static void PickColour(FrameworkElement by, TextBox box, Action put)
        {
            var c = Skin.Parse(box.Text);
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)), d = hi - lo, h = d == 0 ? 0 : hi == r ? ((g - b) / d + 6) % 6 * 60 : hi == g ? ((b - r) / d + 2) * 60 : ((r - g) / d + 4) * 60, s = hi == 0 ? 0 : d / hi, v = hi;
            Color Of(double h, double s, double v)
            {
                double F(double n)
                {
                    var k = (n + h / 60) % 6;
                    return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
                }
                return Color.FromRgb((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
            }
            var stack = new StackPanel { Width = 220 };
            var bars = new List<Border>();
            var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = by, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            void Paint()
            {
                for (int i = 0; i < 3; i++)
                {
                    var stops = new GradientStopCollection();
                    for (int k = 0; k <= 6; k++)
                        stops.Add(new GradientStop(i == 0 ? Of(k * 60 % 360, 1, 1) : i == 1 ? Of(h, k / 6.0, v) : Of(h, s, k / 6.0), k / 6.0));
                    bars[i].Background = new LinearGradientBrush(stops, 0);
                }
            }
            foreach (var (name, max, at, set) in new (string, double, double, Action<double>)[] { ("Hue", 359, h, x => h = x), ("Strength", 1, s, x => s = x), ("Brightness", 1, v, x => v = x) })
            {
                var bar = new Border { Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(7, 0, 7, 0) };
                bars.Add(bar);
                var slide = new Slider { Maximum = max, Value = at, SmallChange = max / 100, LargeChange = max / 10 };
                System.Windows.Automation.AutomationProperties.SetName(slide, name);
                slide.ValueChanged += (_, e) => { set(e.NewValue); box.Text = Skin.Hex(Of(h, s, v)); put(); Paint(); };
                stack.Children.Add(Text(name, "Muted", 11.5));
                stack.Children.Add(bar);
                stack.Children.Add(slide);
            }
            Paint();
            var shell = new Border { Child = stack, Padding = new Thickness(14, 10, 14, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            shell.SetResourceReference(Border.BackgroundProperty, "Raised");
            shell.SetResourceReference(Border.BorderBrushProperty, "Edge");
            pop.Child = shell;
            pop.IsOpen = true;
        }
        static readonly Dictionary<string, bool> even = new(); static bool Fixed(FontFamily f)
        {
            if (even.TryGetValue(f.Source, out var b))
                return b;
            try
            {
                b = new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var g) && !g.Symbol && g.CharacterToGlyphMap.TryGetValue('i', out var i) && g.CharacterToGlyphMap.TryGetValue('W', out var w) && g.CharacterToGlyphMap.ContainsKey('0') && Math.Abs(g.AdvanceWidths[i] - g.AdvanceWidths[w]) < 0.001;
            }
            catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException) { b = false; }
            return even[f.Source] = b;
        }
        void Paste()
        {
            try
            {
                using var d = JsonDocument.Parse(Clipboard.GetText());
                var name = d.RootElement.GetProperty("theme").GetString();
                if (Skin.Themes.All(t => t.Name != name))
                    throw new FormatException();
                var own = new Dictionary<string, string>();
                foreach (var c in d.RootElement.GetProperty("colours").EnumerateObject())
                    if (Skin.Seeds.Any(s => s.key == c.Name) && Skin.Parse(c.Value.GetString()).A == 255)
                        own[c.Name] = c.Value.GetString();
                P.Theme = name;
                P.Colours = own;
                Repaint();
                Fill();
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentNullException) { W.Say("The clipboard doesn't hold a PCEngine theme. Copy one with Copy theme first."); }
        }

        // ---- keys ----

        void Keys(StackPanel p)
        {
            var set = Pick(Keymap.Sets.Keys, P.KeySet, 140, k => { P.KeySet = k; P.Save(); Keymap.Tell(); Fill(); });
            p.Children.Add(Group(Row("Keys as in", "Start from the keys you know. Your own changes stay.", set)));
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var reset = Do("Undo all my keys", () => { var old = P.Keys; P.Keys = new(); P.Save(); Keymap.Tell(); Fill(); W.Say("All keys are back to normal.", "Undo", () => { P.Keys = old; P.Save(); Keymap.Tell(); Fill(); }); });
            reset.IsEnabled = P.Keys.Count > 0;
            DockPanel.SetDock(reset, Dock.Right);
            bar.Children.Add(reset);
            var q = new TextBox { Style = (Style)Bits.Res("FilterBox"), Tag = "Find a command or a key, like F5", Text = find, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
            System.Windows.Automation.AutomationProperties.SetName(q, "Find a command or a key");
            bar.Children.Add(q);
            p.Children.Add(bar);
            var list = new StackPanel();
            p.Children.Add(list);
            void List()
            {
                list.Children.Clear();
                foreach (var g in Keymap.All.Where(c => find == "" || c.Name.Contains(find, StringComparison.OrdinalIgnoreCase) || Keymap.Split(Keymap.KeysOf(c)).Any(k => k.Equals(find, StringComparison.OrdinalIgnoreCase) || k.EndsWith("+" + find, StringComparison.OrdinalIgnoreCase))).GroupBy(c => c.Group))
                {
                    list.Children.Add(Head(g.Key));
                    list.Children.Add(Group(g.Select(KeyRow).ToArray()));
                }
                if (list.Children.Count == 0)
                    list.Children.Add(Text("No command is called that, and none has that key.", "Muted"));
            }
            q.TextChanged += (s, e) => { find = q.Text.Trim(); List(); };
            List();
        }
        UIElement KeyRow(Command c)
        {
            var d = new DockPanel { Margin = new Thickness(14, 4, 10, 4), MinHeight = 26 };
            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(chips, Dock.Right);
            var keys = Keymap.Split(Keymap.KeysOf(c));
            bool mine = P.Keys.ContainsKey(c.Id);
            var says = Text("", "Warn", 11.5);
            says.Margin = new Thickness(0, 0, 10, 0);
            says.Tag = c.Id;
            DockPanel.SetDock(says, Dock.Right);
            for (int i = 0; i <= keys.Length && i < 2; i++)
            {
                int n = i;
                bool add = i == keys.Length;
                var b = Do(add ? keys.Length == 0 ? "Set a key" : "+" : keys[i], null_);
                b.Height = 24;
                b.Margin = new Thickness(4, 0, 0, 0);
                b.Padding = new Thickness(9, 0, 9, 0);
                b.ToolTip = add ? keys.Length == 0 ? "Choose a key" : "A second key" : "Click, then press the new key";
                System.Windows.Automation.AutomationProperties.SetName(b, add ? "Add a key for " + c.Name : c.Name + ": " + keys[i]);
                b.Click += (s, e) => { b.Content = "Press a key\u2026"; b.SetResourceReference(Control.ForegroundProperty, "AccentText"); catching = (c, n, says); says.Text = "Esc keeps it" + (add ? "" : ", Backspace clears it"); };
                if (add && keys.Length > 0)
                    b.Opacity = .7;
                chips.Children.Add(b);
            }
            if (mine)
            {
                var u = Bits.Tool("\uE7A7", "Back to " + (Keymap.Standard(c) is { Length: > 0 } k ? k : "no key"), () => { P.Keys.Remove(c.Id); P.Save(); Keymap.Tell(); Fill(); });
                chips.Children.Add(u);
            }
            d.Children.Add(chips);
            d.Children.Add(says);
            var clash = keys.SelectMany(k => Keymap.Clash(c, k)).FirstOrDefault();
            if (clash != null)
                says.Text = "Also: " + clash.Name;
            var t = Text(c.Name, "Text");
            d.Children.Add(t);
            return d;
        }
        static void null_()
        {
        }
        /// <summary>Takes the next key while one is being chosen. False when none is.</summary>
        public bool Caught(ModifierKeys m, Key k)
        {
            if (catching is not { } c)
                return false;
            var t = Keymap.Text(m, k);
            if (t == null)
                return true;
            if (t != "Esc")
            {
                var keys = Keymap.Split(Keymap.KeysOf(c.c)).ToList();
                if (t == "Backspace")
                {
                    if (c.which < keys.Count)
                        keys.RemoveAt(c.which);
                }
                else
                {
                    foreach (var o in Keymap.Clash(c.c, t).ToList())
                        Keymap.Set(o, string.Join(" / ", Keymap.Split(Keymap.KeysOf(o)).Where(x => x != t)));
                    if (Keymap.Clash(c.c, t).Any())
                        return true;
                    keys.RemoveAll(x => x == t);
                    if (c.which < keys.Count)
                        keys[c.which] = t;
                    else
                        keys.Add(t);
                }
                var before = new Dictionary<string, string>(P.Keys);
                Keymap.Set(c.c, string.Join(" / ", keys));
            }
            Fill();
            return true;
        }

        // ---- the rest ----

        void Games(StackPanel p)
        {
            p.Children.Add(Head("Games"));
            p.Children.Add(Group(Row("Open a game again when it restarts", "After a crash or an update, with your values and names", Switch(P.Reattach, on => P.Reattach = on)), Row("Forget recent games", P.Recent.Count == 0 ? "The list is empty." : "They are listed first: " + string.Join(", ", P.Recent.Take(4).Select(Path.GetFileNameWithoutExtension)), Do("Forget", () => { P.Recent.Clear(); P.Save(); Fill(); })), Row("Names, values and scripts", "One set of files for each game", Do("Open folder", () => Process.Start(new ProcessStartInfo(Log.Folder) { UseShellExecute = true })))));
        }
        void Updates(StackPanel p)
        {
            p.Children.Add(Head("Updates"));
            var b = Do(Updater.Button, () => { if (Updater.Now == Updater.Step.Ready) W.Renew(); else _ = Updater.Check(); });
            b.IsEnabled = !Updater.Working && Setup.Installed;
            p.Children.Add(Group(Row("PCEngine " + Updater.Mine, Setup.Installed ? Updater.Line : "This copy was built from its source, so it isn't updated by itself.", b), Row("Look for updates by itself", "Once a day. It asks GitHub for the newest version and sends nothing about you.", Switch(P.Updates, on => P.Updates = on))));
            p.Children.Add(Text("An update is only used when its checksum is right and it starts on this PC. Nothing is replaced until you restart.", "Muted", 11.5));
        }
        void Ai(StackPanel p)
        {
            var exe = Environment.ProcessPath;
            void Copy(string t, string then)
            {
                Clipboard.SetText(t);
                W.Say("Copied. " + then);
            }
            var json = JsonSerializer.Serialize(new
            {
                mcpServers = new
                {
                    pcengine = new
                    {
                        command = exe,
                        args = new[] { "--mcp" }
                    }
                }
            }, new JsonSerializerOptions(AiLink.Plain) { WriteIndented = true });
            p.Children.Add(Head("AI"));
            p.Children.Add(Text("An AI can use everything in PCEngine: search, read classes and code, change values, debug. It works in this window, and the Log panel lists every change it makes.", "Muted"));
            var state = Row(AiLink.Talking ? "An AI is connected now" : AiLink.Open ? "Ready. No AI is connected" : "Off: another PCEngine window is the one AIs talk to", null, new TextBlock());
            var g = Group(state, Row("Claude Code", "Run it once in a terminal, then start Claude Code again", Do("Copy command", () => Copy($"claude mcp add pcengine --scope user -- \"{exe}\" --mcp", "Run it once in a terminal, then start Claude Code again."))), Row("Codex", "Run it once in a terminal, then start Codex again", Do("Copy command", () => Copy($"codex mcp add pcengine -- \"{exe}\" --mcp", "Run it once in a terminal, then start Codex again."))), Row("Other AI programs", "Paste it into the program's MCP settings", Do("Copy settings", () => Copy(json, "Paste it into the program's MCP settings, then start it again."))));
            g.Margin = new Thickness(0, 12, 0, 14);
            p.Children.Add(g);
        }
        static void Licences()
        {
            try
            {
                var f = Path.Combine(Log.Folder, "licences.txt");
                Directory.CreateDirectory(Log.Folder);
                using (var from = typeof(SettingsView).Assembly.GetManifestResourceStream("notices"))
                using (var to = File.Create(f))
                    from.CopyTo(to);
                Process.Start(new ProcessStartInfo(f) { UseShellExecute = true });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { W.Say("The licences couldn't be opened: " + e.Message); }
        }
        void About(StackPanel p)
        {
            if (Setup.Installed)
            {
                UIElement Short(string name, string at) => Row(name, null, Switch(File.Exists(at), on => { try { Setup.Link(at, on); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { W.Say("The shortcut couldn't be changed: " + e.Message); } }));
                p.Children.Add(Head("Shortcuts"));
                p.Children.Add(Group(Short("On the desktop", Setup.Desktop), Short("In the Start menu", Setup.Shortcut)));
            }
            p.Children.Add(Head("About"));
            p.Children.Add(Group(Row("PCEngine " + Updater.Mine, "A laboratory for how games use memory", new TextBlock()), Row("Something wrong?", "The log says what happened", Do("Open log", () => { if (File.Exists(Log.File_)) Process.Start(new ProcessStartInfo(Log.File_) { UseShellExecute = true }); else W.Say("Nothing was written yet."); })), Row("Made with the work of others", "Iced, AvalonDock, AvalonEdit, MoonSharp, ClrMD, Inter", Do("Licences", Licences))));
            p.Children.Add(Text("For single-player games, games meant for this, and your own software. Online games and anti-cheats can ban you for using it.", "Warn", 12));
            var t = Text("Theme colours after Nord, Dracula, Gruvbox, Solarized, Catppuccin and One Dark.", "Muted", 11.5);
            t.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(t);
        }
    }
}
