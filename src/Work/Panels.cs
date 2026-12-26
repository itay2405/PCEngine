using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Iced.Intel;

namespace PCEngine
{
    static class Bits
    {
        public static object Res(string k) => Application.Current.FindResource(k);
        public static Button Tool(string glyph, string tip, Action a)
        {
            var b = new Button { Content = glyph, ToolTip = tip, Style = (Style)Res("Tool") };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (s, e) => a();
            return b;
        }
        public static Button Word(string text, string tip, Action a)
        {
            var b = new Button { Content = text, ToolTip = tip, Style = (Style)Res("ToolText") };
            b.Click += (s, e) => a();
            return b;
        }
        /// <summary>The one thing people come to a panel for.</summary>
        public static Button Prime(string text, string tip, Action a)
        {
            var b = Word(text, tip, a);
            b.Style = (Style)Res("ToolMain");
            return b;
        }
        /// <summary>A small line drawing in the colour of the button that holds it.</summary>
        public static System.Windows.Shapes.Path Shape(string data, Control on)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), StrokeThickness = 1.2, Width = 16, Height = 15 };
            p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = on });
            return p;
        }
        public static ToggleButton Switch(string glyph, string tip, bool on, Action<bool> a)
        {
            var b = new ToggleButton { Content = glyph, ToolTip = tip, IsChecked = on, Style = (Style)Res("ToolSwitch") };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (s, e) => a(b.IsChecked == true);
            return b;
        }
        public static TextBlock Label(string tone = "Muted", double size = 11.5, bool mono = false)
        {
            var t = new TextBlock { Foreground = Ui.Brush(tone), FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (mono)
                t.FontFamily = (FontFamily)Res("MonoFont");
            return t;
        }
        public static DockPanel Dock(params (UIElement e, Dock d)[] parts)
        {
            var p = new DockPanel();
            foreach (var (e, d) in parts)
            {
                DockPanel.SetDock(e, d);
                p.Children.Add(e);
            }
            return p;
        }
        public static Border Strip(UIElement c, bool top) => new() { Child = c, Height = 35, BorderBrush = Ui.Brush("Line"), BorderThickness = top ? new Thickness(0, 0, 0, 1) : new Thickness(0, 1, 0, 0), Padding = new Thickness(6, 0, 4, 0) };
    }

    /// <summary>The code view with where it is, what the marked line does in words, and everything that can be done with it.</summary>
    public sealed class CodePanel : PageBase
    {
        public readonly CodeView View = new(); public readonly GraphView Graph; public readonly Band Band = new(); public readonly ToggleButton Drawn; readonly ToggleButton asList; readonly TextBlock where = Bits.Label("Muted", 12, true), says = Bits.Label(), size = Bits.Label("Muted", 11.5); readonly StackPanel zoom = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed }; readonly ToggleButton link; bool wish = Prefs.Now.GraphFirst, first = Prefs.Now.GraphFirst;
        public CodePanel()
        {
            Graph = new GraphView(View) { Visibility = Visibility.Collapsed };
            ToggleButton Way(string t, bool on)
            {
                var b = new RadioButton { Content = t, Style = (Style)Bits.Res("Seg"), Height = 20, FontSize = 11.5, IsChecked = !on };
                Keymap.Tip(b, on ? "Draw the function as blocks and arrows" : "Every line in order, with jump arrows beside them", "graph");
                b.Click += (s, e) => Draw(on);
                return b;
            }
            asList = Way("List", false);
            Drawn = Way("Graph", true);
            var ways = new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush("Surface2"), Height = 22, Padding = new Thickness(1), Margin = new Thickness(0, 0, 4, 0), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { asList, Drawn } } };
            zoom.Children.Add(Bits.Tool("\uE738", "Smaller  (Ctrl+wheel)", () => Graph.Closer(false)));
            size.MinWidth = 34;
            size.TextAlignment = TextAlignment.Center;
            zoom.Children.Add(size);
            zoom.Children.Add(Bits.Tool("\uE710", "Bigger  (Ctrl+wheel)", () => Graph.Closer(true)));
            zoom.Children.Add(Bits.Tool("\uE9A6", "Fit the whole function  (0)", Graph.Fit));
            Graph.Zoomed += () => size.Text = $"{Graph.Size * 100:0}%";
            link = Bits.Switch("\uE71B", "Follow the shared cursor", true, on => Linked = on);
            var show = Bits.Tool("\uE7B3", "What the code view shows", () => { });
            show.Click += (s, e) => Ui.Menu(show, Shown_());
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { zoom, ways, show, link } };
            var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0) };
            nav.Children.Add(Keymap.Tip(Bits.Tool("\uE72B", "Back", () => S.Back()), "Back", "back"));
            nav.Children.Add(Keymap.Tip(Bits.Tool("\uE72A", "Forward", () => S.Forward()), "Forward", "forward"));
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (nav, Dock.Left), (where, Dock.Left)), true), Dock.Top), (Band, Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (View.Bar, Dock.Right), (new Grid { Children = { View, Graph } }, Dock.Left));
            View.Changed += Tell;
            foreach (var v in new FrameworkElement[] { View, Graph })
            {
                v.MouseRightButtonUp += (s, e) => { Ui.Menu(v, Menu()); e.Handled = true; };
                v.KeyDown += Keys_;
            }
            IsVisibleChanged += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(() => { if (S.Game != null && IsVisible) Fresh(); }, System.Windows.Threading.DispatcherPriority.Loaded); }; // a layout shows its panels after the cursor has moved
            Skin.Changed += () => { if (S.Game == null || !IsVisible) return; if (first != Prefs.Now.GraphFirst) { first = wish = Prefs.Now.GraphFirst; Turn(wish); } Fresh(); };
            S.Studied += a => Fresh();
            S.NamesChanged += Fresh;
            S.Changes.CollectionChanged += (s, e) => { Fresh(); Tell(); };
            S.Paused += () => { if (Linked && S.Debugger?.PausedAt is { } r) { View.Show(r.Ip); if (IsDrawn) Graph.Show(r.Ip); } else Here.InvalidateVisual(); Tell(); };
        }
        public bool IsDrawn => Graph.Visibility == Visibility.Visible; public FrameworkElement Here => IsDrawn ? Graph : View;
        /// <summary>Swaps between the list and the graph. Both have the same line marked.</summary>
        public void Draw(bool on)
        {
            wish = on;
            Turn(on);
            if (on && Graph.Flow == null)
                W.Say("This line isn't in a function, so it stays a list.");
            Here.Focus();
        }
        void Turn(bool on)
        {
            if (on)
            {
                Graph.Visibility = Visibility.Visible;
                View.Visibility = Visibility.Hidden;
                UpdateLayout();
                Graph.Show(View.From != 0 ? View.From : View.Top);
                on = Graph.Flow != null;
            }
            bool was = View.IsVisible;
            Drawn.IsChecked = on;
            asList.IsChecked = !on;
            Graph.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            View.Visibility = on ? Visibility.Hidden : Visibility.Visible;
            View.Bar.MaxWidth = on ? 0 : 10;
            View.Bar.MinWidth = 0;
            zoom.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            size.Text = $"{Graph.Size * 100:0}%";
            if (!on && !was && View.From != 0)
                View.Show(View.From);
        }
        IEnumerable<Control> Shown_()
        {
            MenuItem I(string t, bool on, Action a)
            {
                var m = Ui.Item(t, () => { a(); Prefs.Now.Save(); Skin.Apply(); });
                m.IsChecked = on;
                return m;
            }
            var p = Prefs.Now;
            return new Control[] { I("Addresses", p.Addresses, () => p.Addresses ^= true), I("Bytes of each instruction", p.Bytes, () => p.Bytes ^= true), I("Jump arrows", p.Arrows, () => p.Arrows ^= true), I("Names where jumps land", p.Labels, () => p.Labels ^= true), I("Strip of the whole program", p.Band, () => p.Band ^= true), new Separator(), I("Small map beside a graph", p.Overview, () => p.Overview ^= true), I("Start with the graph", p.GraphFirst, () => p.GraphFirst ^= true), I("Preview what the mouse rests on", p.Peek, () => p.Peek ^= true), new Separator(), Acts.Do("Font\u2026", "", () => W.OpenSettings("Fonts")), Acts.Do("All of these, explained\u2026", "", () => W.OpenSettings("Code")) };
        }
        void Fresh()
        {
            Band.Visibility = Prefs.Now.Band ? Visibility.Visible : Visibility.Collapsed;
            Band.Show(View.From != 0 ? View.From : View.Top);
            View.Refresh();
            if (wish && !IsDrawn && IsVisible && View.From != 0)
                Turn(true);
            else if (IsDrawn)
                Graph.Show(View.From, true);
        }
        public override void Reset()
        {
            View.Clear();
            Band.Clear();
            CodeView.Lit = null;
            if (S.Game != null && S.Game.Main is { } m)
                View.Show(m.Base + S.Game.I32(m.Base + S.Game.I32(m.Base + 0x3C) + 40));
            Tell();
        }
        public override bool Shows(long at) => S.Shapes?.Region(at)?.Code == true; public override void Follow(long at, bool jump)
        {
            if (!Shows(at))
            {
                Band.InvalidateVisual();
                return;
            }
            View.Show(at);
            Band.Show(at);
            if (wish && IsVisible)
            {
                if (IsDrawn)
                {
                    Graph.Show(at);
                    if (Graph.Flow == null)
                        Turn(false);
                }
                else
                    Turn(true);
            }
        }
        public override void Shown() => Fresh();
        void Tell()
        {
            if (S.Game == null || View.From == 0)
            {
                where.Text = "";
                says.Text = "";
                return;
            }
            var m = S.ModuleAt(View.From);
            where.Text = (S.InFunction(View.From) ?? S.Short(View.From)) + (m == null ? "" : "   " + m.Name);
            where.ToolTip = where.Text;
            int n = View.Marked().Count;
            var i = View.Current;
            if (n > 1)
            {
                var a = Math.Min(View.From, View.To);
                says.Text = $"{n} instructions, {(long)View.Marked()[^1].NextIP - a} bytes";
                return;
            }
            var t = S.Study(View.From)?.TableAt(View.From) is { size: > 0 } tb ? tb.size == 4 ? S.Study(View.From).Picks(View.From) ? "One of the places a switch jumps to. Enter goes there." : "An address in a list. Enter goes there." : "For each number of the switch, which place in the table above it takes." : i.Length == 0 || i.IsInvalid ? "Not an instruction." : Explain.Of(i);
            if (S.Debugger?.PausedAt is { } r && r.Ip == View.From)
                for (int k = 0; k < i.OpCount; k++)
                    if (i.GetOpKind(k) == OpKind.Memory && i.Mnemonic != Mnemonic.Lea)
                    {
                        long at = Code.Address(i, r);
                        t += $"   Here: {at:X}" + (S.Game.TryRead(at, 4, out var b) ? $" holds {Values.Show(i.MemorySize == MemorySize.Float32 ? Kind.Float : Kind.Int32, b)}" : "");
                    }
            says.Text = t + (S.Changes.FirstOrDefault(c => c.At == View.From) is { } mine ? "   You changed it, it was: " + mine.Name.Split("  \u2192")[0] : "");
        }
        void Keys_(object s, KeyEventArgs e)
        {
            if (e.Handled || S.Game == null || View.From == 0)
                return;
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
            {
                CopyText();
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Apps)
                Ui.Menu(Here, Menu());
            else
                return;
            e.Handled = true;
        }
        IEnumerable<Control> Menu()
        {
            if (S.Game == null || View.From == 0)
                return Array.Empty<Control>();
            var i = View.Current;
            long t = Code.Target(i);
            bool off = S.Changes.Any(c => c.At == View.From);
            var o = new List<Control>();
            if (t != 0)
            {
                o.Add(Acts.Do("Follow " + S.Short(t), "Enter", View.Follow));
                if (S.ModuleAt(t) != null && !Shows(t))
                    o.Add(Acts.Do("Name " + S.Short(t) + "\u2026", "", () => W.AskName(t)));
            }
            o.Add(Acts.Do(IsDrawn ? "Show as a list" : "Draw as a graph", "@graph", () => Draw(!IsDrawn)));
            if (IsDrawn)
                o.Add(Acts.Do("Fit the whole function", "0", Graph.Fit));
            o.Add(Acts.Do("Show references", "@refs", () => W.Open("refs")));
            o.Add(Acts.Do("Show in the call graph", "@panel.calls", () => W.Open("calls")));
            if (S.Studies.Any(a => a.Holds(View.From)))
            {
                var here = Code.Decode(S.Game, View.From, 1).FirstOrDefault();
                if (here.MemoryBase is not (Register.None or Register.RIP or Register.RSP or Register.ESP) && here.MemoryDisplacement64 is > 0 and < 0x100000 and var field)
                    o.Add(Acts.Do($"Find other code with the field +0x{field:X}", "", () => W.Lookup(Seek.Text, $"[*+0x{field:X}]")));
                o.Add(Acts.Do("Find lines like this", "@find.text", () => W.Lookup(Seek.Text, CodeSearch.Like(here))));
            }
            o.Add(Acts.Do("Name this line\u2026", "@name", () => W.AskName(View.From)));
            var f = S.Study(View.From)?.Function(View.From) ?? default;
            if (f.start != 0 && f.start != View.From)
                o.Add(Acts.Do("Name the function\u2026", "", () => W.AskName(f.start)));
            o.Add(Acts.Do("Comment\u2026", "@comment", () => W.AskComment(View.From)));
            o.Add(new Separator());
            o.Add(Acts.Do("Change the instruction\u2026", "@edit", Edit));
            bool jumps = i.IsJccShortOrNear;
            if (jumps && !off)
                o.Add(Acts.Do("Always take this jump", "", Always));
            o.Add(Acts.Do(off ? "Put back" : jumps ? "Never take this jump" : "Turn off", "@off", Off));
            if (S.Changes.FirstOrDefault(c => c.At == View.From && c.Method == null) is { } mine)
                o.Add(Acts.Do("Make a cheat of it\u2026", "", () => W.MakeCheat(mine, Here)));
            o.Add(Acts.Do("Write a script that hooks this", "@hook", () => W.HookScript(View.From)));
            if (f.start != 0)
            {
                var whole = new MenuItem { Header = "The whole function" };
                foreach (var x in Acts.Whole(f.start))
                    whole.Items.Add(x);
                o.Add(whole);
            }
            o.Add(new Separator());
            o.Add(Acts.Do(S.Debugger?.Points.Any(q => q.Kind == Watch.Run && q.At == View.From) == true ? "Don't stop here" : "Stop the game here", "@stop", () => W.ToggleStop(View.From)));
            o.Add(Acts.Do("Run to here", "@runto", () => W.RunTo(View.From)));
            if (Enumerable.Range(0, i.OpCount).Any(k => i.GetOpKind(k) == OpKind.Memory) && i.Mnemonic != Mnemonic.Lea)
                o.Add(Acts.Do("Which addresses does this use?", "", () => W.WatchLine(View.From)));
            o.Add(new Separator());
            o.Add(Acts.Do(S.Marked(View.From) ? "Remove the bookmark" : "Bookmark", "@bookmark", () => S.Mark(View.From)));
            o.Add(new Separator());
            o.Add(Acts.Do("Copy lines", "Ctrl+C", CopyText));
            o.Add(Acts.Bytes(() => View.Marked() is { Count: > 0 } l ? S.Game.Read((long)l[0].IP, (int)((long)l[^1].NextIP - (long)l[0].IP)) : Array.Empty<byte>()));
            o.Add(Acts.Do("Copy address", "", () => Clipboard.SetText(S.Shapes.Place(View.From) ?? View.From.ToString("X"))));
            o.Add(Acts.Do("Copy a pattern that finds it", "", () => W.CopyPattern(View.From)));
            return o;
        }
        void CopyText() => Clipboard.SetText(string.Join("\r\n", View.Marked().Select(i => $"{S.Shapes.Place((long)i.IP) ?? i.IP.ToString("X"),-28} {BitConverter.ToString(S.Game.Read((long)i.IP, i.Length)).Replace('-', ' '),-32} {Code.Text(i, a => S.Label(a))}")));
        /// <summary>A jump that asks first becomes one that doesn't.</summary>
        public void Always()
        {
            var i = View.Current;
            if (!i.IsJccShortOrNear)
                return;
            long at = View.From;
            try
            {
                var b = S.Game.Read(at, i.Length);
                if (i.IsJccShort)
                    b[^2] = 0xEB;
                else
                    (b[^6], b[^5]) = (0x90, 0xE9);
                S.Replace(at, b, Code.Text(i, x => S.Label(x)) + "  \u2192  always");
                W.ShowChanges();
            }
            catch (Exception e) when (e is BadAddress or InvalidOperationException) { W.Say(e.Message); }
        }
        public void Off()
        {
            var l = View.Marked();
            if (l.Count == 0)
                return;
            if (S.Changes.FirstOrDefault(c => c.At == View.From) is { } c)
            {
                S.PutBack(c);
                W.ShowChanges();
                return;
            }
            long a = (long)l[0].IP;
            try
            {
                S.TurnOff(a, (int)((long)l[^1].NextIP - a), l.Count == 1 ? Code.Text(l[0], x => S.Label(x)) : $"{l.Count} instructions in {S.InFunction(a) ?? "the code"}");
                W.ShowChanges();
            }
            catch (Exception e) when (e is BadAddress or InvalidOperationException) { W.Say(e.Message); }
        }
        public void Edit()
        {
            var i = View.Current;
            if (i.Length == 0)
                return;
            long at = View.From;
            W.Ask("Change the instruction", Code.Text(i, x => S.Label(x)), Here, IsDrawn ? Graph.RowRect(at) : View.RowRect(at), text =>
            {
                byte[] b;
                try
                {
                    b = Assembler.Line(text, at, S.Game.Is64, S.Symbols);
                }
                catch (AsmError e) { return e.Message; }
                if (b.Length > i.Length)
                    return $"This needs {b.Length} bytes and there are {i.Length}. " + Keymap.Say("Press {hook} for a script that makes room.");
                if (b.Length == 0)
                    return "Type an instruction.";
                try
                {
                    S.Replace(at, b.Concat(Enumerable.Repeat((byte)0x90, i.Length - b.Length)).ToArray(), Code.Text(i, x => S.Label(x)) + "  \u2192  " + text);
                    W.ShowChanges();
                    return null;
                }
                catch (BadAddress e) { return e.Message; }
            });
        }
    }

    /// <summary>Raw memory, and what the bytes under the cursor mean in every type.</summary>
    public sealed class HexPanel : PageBase
    {
        public sealed class Reading : Row
        {
            readonly Kind kind; string value = ""; public Reading(Kind k)
            {
                kind = k;
            }
            public string Name => kind switch { Kind.Byte => "Byte", Kind.Int16 => "2 bytes", Kind.Int32 => "4 bytes", Kind.Int64 => "8 bytes", Kind.Pointer => "Points to", _ => Values.Name(kind) }; public Kind Kind => kind; public Brush Tone => Ui.Brush(kind is Kind.Float or Kind.Double ? "DReal" : kind == Kind.Pointer ? "DPointer" : "DNumber"); public long At; public string Value
            {
                get => value; set
                {
                    if (kind == Kind.Pointer || !S.Write(At, kind, value, Values.Size(kind), out _))
                        Tell(nameof(Value));
                }
            }
            public void Put(string v) => Set(ref value, v, nameof(Value));
        }
        public readonly HexView View = new(); readonly TextBlock where = Bits.Label("Muted", 12, true); readonly Reading[] reads = new[] { Kind.Byte, Kind.Int16, Kind.Int32, Kind.Int64, Kind.Float, Kind.Double, Kind.Pointer }.Select(k => new Reading(k)).ToArray();
        public HexPanel()
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(Bits.Switch("\uE71B", "Follow the shared cursor", true, on => Linked = on));
            var facts = new UniformGrid { Columns = 3, Margin = new Thickness(6, 4, 6, 4) };
            foreach (var r in reads)
            {
                var g = new DockPanel { DataContext = r, Margin = new Thickness(0, 0, 8, 0), Height = 21 };
                var n = Bits.Label("Faint", 11);
                n.Text = r.Name;
                n.Width = 54;
                DockPanel.SetDock(n, Dock.Left);
                g.Children.Add(n);
                var b = new LiveBox { Style = (Style)Bits.Res("Inline"), FontSize = 12, IsReadOnly = r.Kind == Kind.Pointer };
                b.SetBinding(LiveBox.LiveProperty, "Value");
                b.SetBinding(ForegroundProperty, "Tone");
                System.Windows.Automation.AutomationProperties.SetName(b, r.Name);
                g.Children.Add(b);
                facts.Children.Add(g);
            }
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (where, Dock.Left)), true), Dock.Top), (new Border { Child = facts, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0) }, Dock.Bottom), (View.Bar, Dock.Right), (View, Dock.Left));
            SizeChanged += (s, e) => { bool side = ActualWidth > 820; int cols = side ? 1 : ActualWidth > 580 ? 3 : ActualWidth > 380 ? 2 : 1; if (cols == facts.Columns) return; facts.Columns = cols; var box = (Border)facts.Parent; DockPanel.SetDock(box, side ? Dock.Right : Dock.Bottom); box.Width = side ? 232 : double.NaN; box.BorderThickness = side ? new Thickness(1, 0, 0, 0) : new Thickness(0, 1, 0, 0); facts.VerticalAlignment = side ? VerticalAlignment.Top : VerticalAlignment.Stretch; };
            View.Changed += Tell;
            View.MouseRightButtonUp += (s, e) => { if (View.At != 0) Ui.Menu(View, Menu()); e.Handled = true; };
        }
        IEnumerable<Control> Menu()
        {
            var o = new List<Control> { Acts.Do("Follow the pointer", "Enter", () => View.FollowPointer(View.At)), Acts.Do("Open as an object", "@inspect", () => W.Inspect(View.At)) };
            o.AddRange(Acts.Address(View.At, false).Skip(1));
            o.Add(new Separator());
            o.Add(Acts.Do("Copy bytes", "Ctrl+C", View.Copy));
            o.Add(Acts.Bytes(View.Marked));
            o.Add(Acts.Do("Paste bytes", "Ctrl+V", View.Paste));
            return o;
        }
        public override void Reset()
        {
            View.Clear();
            if (S.Game?.Main is { } m)
            {
                var d = S.Shapes.Map.FirstOrDefault(r => r.Module?.Base == m.Base && r.Writable) ?? S.Shapes.Map.FirstOrDefault(r => r.Module?.Base == m.Base);
                if (d != null)
                    View.Show(d.Base);
            }
            Tell();
        }
        public override bool Shows(long at) => S.Shapes?.Region(at) != null; public override void Follow(long at, bool jump)
        {
            if (Shows(at))
                View.Show(at);
        }
        public override void Beat()
        {
            View.Refresh(true);
            Tell();
        }
        public override void Shown() => View.Refresh();
        void Tell()
        {
            if (S.Game == null || View.At == 0)
            {
                where.Text = "";
                foreach (var r in reads)
                    r.Put("");
                return;
            }
            var g = S.Game;
            int n = (int)Math.Abs(View.Until - View.At) + 1;
            var region = S.Shapes.Region(View.At);
            where.Text = S.Short(View.At) + "   " + (region == null ? "" : S.Shapes.Use(View.At)) + (n > 1 ? $"   {n} bytes marked" : "");
            foreach (var r in reads)
            {
                r.At = View.At;
                r.Put(!g.TryRead(View.At, Values.Size(r.Kind, g.PtrSize), out var b) ? "" : r.Kind != Kind.Pointer ? Values.Show(r.Kind, b) : (g.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0)) is var v && S.Shapes.Region(v) == null ? "nothing" : S.Shapes.ObjectName(v) ?? S.Short(v));
            }
        }
    }

    // ---- the debugger's panels ----

    /// <summary>The code that touched a watched address, or the addresses a line touched.</summary>
    public sealed class AccessPanel : PageBase
    {
        public sealed class R : Row
        {
            public Touch T; public Debugger.Point P; int n; public int Times
            {
                get => n; set => Set(ref n, value);
            }
            public string Line
            {
                get; set;
            }
            public string Where
            {
                get; set;
            }
            public long At;
        }
        readonly Table<R> t = new("lines", "Filter", r => r.Line + r.Where, new() { Head = "Times", Path = "Times", Width = 52, Right = true, Tone = "Muted", Key = r => r.Times }, new() { Head = "Instruction", Path = "Line", Mono = true, Key = r => r.Line }, new() { Head = "In", Path = "Where", Mono = true, Width = 150, Tone = "DCode", Key = r => r.At }); readonly TextBlock head = Bits.Label("Muted", 11.5); readonly Dictionary<(Debugger.Point, long), R> seen = new(); string title;
        public AccessPanel()
        {
            var stop = Bits.Word("Stop", "Stop watching", () => { foreach (var p in Watches.ToList()) S.Debugger.Remove(p); title = null; Beat(); });
            head.Margin = new Thickness(4, 0, 0, 0);
            Content = Bits.Dock((Bits.Strip(Bits.Dock((stop, Dock.Right), (head, Dock.Left)), true), Dock.Top), (t, Dock.Left));
            t.Empty = "Right-click a value and choose \"What writes this?\". Then make it change in the game: the code that did it appears here.";
            t.Open += r => S.Go(r.At, this);
            t.Picked += r => S.Point(r.At, this);
            t.Menu = r => Acts.Address(r.At, true).Prepend(new Separator()).Prepend(Acts.Do("Registers when it happened", "", () => { W.Open("registers"); W.Panel<RegistersPanel>("registers").Show(r.T.Last, "When this ran last"); }));
        }
        IEnumerable<Debugger.Point> Watches => S.Debugger?.Points.Where(p => !p.Pause) ?? Enumerable.Empty<Debugger.Point>();
        public override void Reset()
        {
            seen.Clear();
            t.Set(new());
            title = null;
            head.Text = "Not watching anything";
        }
        public void Start(string what)
        {
            title = what;
            seen.Clear();
            t.Set(new());
            Beat();
        }
        public IReadOnlyList<R> Found => t.All;
        public override void Beat()
        {
            head.Text = title == null || !Watches.Any() ? "Not watching anything" : title + (seen.Count == 0 ? ". Nothing yet." : "");
            bool more = false;
            foreach (var p in Watches)
                foreach (var x in p.Touches.Values)
                {
                    if (seen.TryGetValue((p, x.Ip), out var r))
                    {
                        r.Times = x.Count;
                        continue;
                    }
                    bool line = p.Kind == Watch.Run;
                    var i = line ? Code.Decode(S.Game, x.Ip, 1).FirstOrDefault() : Code.Before(S.Game, x.Ip, x.Last, p.At);
                    if (i.Length == 0)
                        continue;
                    long at = (long)i.IP;
                    seen[(p, x.Ip)] = new R { T = x, P = p, At = at, Times = x.Count, Line = Code.Text(i, a => S.Label(a)), Where = S.InFunction(at) ?? S.Short(at) };
                    more = true;
                }
            if (more)
                t.Set(seen.Values.OrderByDescending(r => r.Times).ToList());
        }
    }
}
