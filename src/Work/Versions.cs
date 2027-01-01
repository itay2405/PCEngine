using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>Copies of a game's files that are kept to compare later versions with. Nothing is copied unless the user asks for it.</summary>
    public static class Versions
    {
        public sealed record Kept(string Path, string Name, string Build, DateTime When, long Size)
        {
            public string Say => $"{Name} of {When:d MMM yyyy}, {Math.Max(1, Size >> 20):N0} MB";
        }
        static string Folder => System.IO.Path.Combine(Log.Folder, "versions"); static readonly Regex told = new(@"^(.+)\.([0-9A-F]{8}-[0-9A-F]+)\.old$");
        /// <summary>What is kept of files with this name, the newest first.</summary>
        public static List<Kept> Of(string file) => !Directory.Exists(Folder) ? new() : new DirectoryInfo(Folder).GetFiles().Select(f => (f, m: told.Match(f.Name))).Where(x => x.m.Success && x.m.Groups[1].Value.Equals(file, StringComparison.OrdinalIgnoreCase)).Select(x => new Kept(x.f.FullName, x.m.Groups[1].Value, x.m.Groups[2].Value, x.f.LastWriteTime, x.f.Length)).OrderByDescending(k => k.When).ToList();
        public static Kept Keep(Proc p, Module m)
        {
            var from = p.PathOf(m) ?? throw new IOException("This file can't be found on the disk.");
            var build = Anchor.BuildOf(p, m) ?? throw new IOException("This file has no version.");
            if (Of(m.Name).FirstOrDefault(k => k.Build == build) is { } have)
                return have;
            Directory.CreateDirectory(Folder);
            var to = System.IO.Path.Combine(Folder, $"{m.Name}.{build}.old");
            File.Copy(from, to + ".new", true);
            File.Move(to + ".new", to);
            return Of(m.Name).First(k => k.Build == build);
        }
        /// <summary>Reads another version of a file and compares it with the one in the game.</summary>
        public static Twins Compare(string old, Analysis now, IProgress<string> progress, CancellationToken stop)
        {
            progress?.Report("Reading the older file");
            var s = new Still(old);
            return new Twins(Analysis.Run(s.Module, s.Image, s.Is64, progress, stop, Pdb.Read(old, s.Module)), now, true, progress, stop) { Past = new Proc(s) };
        }
        /// <summary>A function as pseudocode then and now. What is in both has the name it has now, so that only what really changed differs.</summary>
        public static (Pseudo then, Pseudo now) Told(Twins t, Twins.Pair p, Proc game, Session s)
        {
            string Label(long at) => t.Now.Name(at) ?? (at >= t.Now.Base && at < t.Now.Base + t.Now.Image.Length ? s.Label(at) : null);
            string Old(long at) => !t.Then.Holds(at) ? null : t.Then.IsCode((int)(at - t.Then.Base)) ? t.OfThen(at) is { Now: >= 0 } q ? Label(t.Now.Base + q.Now) : Name(t, at) : t.Where((int)(at - t.Then.Base), 0) is var to and > 0 ? Label(t.Now.Base + to) : t.Then.Name(at);
            Pseudo Of(Proc g, Analysis a, int at, Func<long, string> name) => at < 0 ? null : Pseudo.Of(g, a, a.Base + at, new Known { Name = name, Text = x => a.StringAt(x)?.Text, Hints = false });
            return (Of(t.Past, t.Then, p.Then, Old), Of(game, t.Now, p.Now, Label));
        }
        /// <summary>A place in the older version by name: what it is called there, or what its counterpart is called now.</summary>
        public static string Name(Twins t, long at)
        {
            var a = t.Then;
            if (!a.Holds(at))
                return null;
            if (a.Name(at) is { } n)
                return n;
            if (a.IsCode((int)(at - a.Base)) && t.OfThen(at) is { Now: >= 0, Sure: true } p && MainWindow.Now?.Session.Named(t.Now.Base + p.Now) is { } own)
                return own;
            bool start = a.Function(at).start == at;
            return (a.IsCode((int)(at - a.Base)) ? start ? "sub_" : "loc_" : "data_") + (at - a.Base).ToString("X");
        }
    }

    /// <summary>Two versions of a function next to each other. What changed is tinted: red was, green is.</summary>
    public sealed class SideView : Canvas2
    {
        /// <summary>A line of both versions, whatever it is written in.</summary>
        public sealed class Entry
        {
            public bool Old, New, Same; public long At; public string Was, Is; public Func<List<(string t, Brush b)>> Then, Now; internal List<(string t, Brush b)> L, N; public void Forget() => L = N = null; public List<(string t, Brush b)> Left => L ??= Then(); public List<(string t, Brush b)> Right => N ??= Now();
        }
        sealed class Line
        {
            public Entry R; public string Fold; /* below each other: only the old one, or only the new */ public bool Was, Is;
        }
        List<Entry> all = new(); readonly List<Line> lines = new(); int top, at = -1; bool whole, slim; /* too narrow for two sides: what was stands above what is */ public readonly ScrollBar Bar = new() { Orientation = Orientation.Vertical, Width = 10 }; public event Action<long> Go; public int Count => lines.Count; public string Empty = "";
        public SideView()
        {
            Skin.Changed += Renamed; /* the lines keep their colours */
            System.Windows.Automation.AutomationProperties.SetName(this, "The function then and now");
            Bar.ValueChanged += (s, e) => { top = (int)Bar.Value; InvalidateVisual(); };
            SizeChanged += (s, e) => { bool now = ActualWidth < 84 * Glyphs.Width; if (now != slim) { slim = now; Lay(); } else Fit(); };
            MouseWheel += (s, e) => { Bar.Value -= Math.Sign(e.Delta) * 3; e.Handled = true; };
        }
        public void Set(List<Entry> l, string empty)
        {
            Empty = empty;
            all = l ?? new();
            Lay();
            int first = lines.FindIndex(x => x.R is { Same: false });
            at = first;
            Bar.Value = Math.Max(0, first - 4);
            InvalidateVisual();
        }
        /// <summary>The instructions of a function in both versions.</summary>
        public static List<Entry> Code(Twins t, Twins.Pair p) => t.Side(p).Select(r => new Entry { Old = r.Old, New = r.New, Same = r.Same, At = r.New ? (long)r.Now.IP : 0, Was = r.Old ? ((long)r.Then.IP - t.Then.Base).ToString("X") : "", Is = r.New ? ((long)r.Now.IP - t.Now.Base).ToString("X") : "", Then = () => Words(r.Then, t.Then, a => Versions.Name(t, a)), Now = () => Words(r.Now, t.Now, a => S.Label(a)) }).ToList();
        /// <summary>The same as pseudocode.</summary>
        public static List<Entry> Told(Pseudo a, Pseudo b)
        {
            var x = a?.Lines ?? new();
            var y = b?.Lines ?? new();
            static List<(string, Brush)> Say(Pseudo.Line l) => l.T.Select(q => (q.T, PseudoView.Tone(q.C))).Prepend((new string(' ', l.In * 4), B("Text"))).ToList();
            return Twins.Side(x, y).Select(p => new Entry { Old = p.then >= 0, New = p.now >= 0, Same = p.same, At = p.now >= 0 ? y[p.now].At : 0, Was = p.then >= 0 ? (p.then + 1).ToString() : "", Is = p.now >= 0 ? (p.now + 1).ToString() : "", Then = () => Say(x[p.then]), Now = () => Say(y[p.now]) }).ToList();
        }
        /// <summary>All lines, or only those that changed with a few around them.</summary>
        public bool Whole
        {
            get => whole; set
            {
                whole = value;
                Lay();
            }
        }
        void Lay()
        {
            lines.Clear();
            var near = new bool[all.Count];
            if (!whole && all.Any(r => !r.Same))
            {
                for (int i = 0; i < all.Count; i++)
                    if (!all[i].Same)
                        for (int k = Math.Max(0, i - 4); k <= Math.Min(all.Count - 1, i + 4); k++)
                            near[k] = true;
            }
            else
                Array.Fill(near, true);
            for (int i = 0; i < all.Count; i++)
                if (near[i] && slim && !all[i].Same)
                {
                    int n = i;
                    while (i + 1 < all.Count && !all[i + 1].Same)
                        i++;
                    for (int k = n; k <= i; k++)
                        if (all[k].Old)
                            lines.Add(new()
                            {
                                R = all[k],
                                Was = true
                            });
                    for (int k = n; k <= i; k++)
                        if (all[k].New)
                            lines.Add(new()
                            {
                                R = all[k],
                                Is = true
                            });
                }
                else if (near[i])
                    lines.Add(new()
                    {
                        R = all[i],
                        Is = slim
                    });
                else
                {
                    int n = i;
                    while (i + 1 < all.Count && !near[i + 1])
                        i++;
                    lines.Add(new()
                    {
                        Fold = $"{i - n + 1:N0} line{(i == n ? "" : "s")} as before"
                    });
                }
            Fit();
            InvalidateVisual();
        }
        void Fit()
        {
            Bar.Maximum = Math.Max(0, lines.Count - Rows + 1);
            Bar.ViewportSize = Bar.LargeChange = Rows;
            Bar.SmallChange = 1;
            Bar.Visibility = Bar.Maximum > 0 ? Visibility.Visible : Visibility.Hidden;
        }
        static List<(string, Brush)> Words(Instruction i, Analysis x, Func<long, string> name)
        {
            var o = CodeView.Words(i, Array.Empty<byte>(), name);
            long to = i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : 0;
            if (to != 0 && x.StringAt(to) is { } s)
                o.Add(($"   \"{(s.Text.Length > 60 ? s.Text[..59] + "\u2026" : s.Text)}\"", B("DText")));
            else if (to != 0 && Twins.Constant(x, i, (int)(to - x.Base)) is { } v)
                o.Add(("   = " + v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture), B("DReal")));
            return o;
        }
        static Brush Tint(string key)
        {
            var c = ((SolidColorBrush)B(key)).Color;
            var b = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            double w = ActualWidth, half = Math.Floor(w / 2), h = Glyphs.Row, place = 9 * Glyphs.Width;
            if (lines.Count == 0)
            {
                var t = new FormattedText(Empty, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ui.Face, 12, B("Faint"), Dpi) { MaxTextWidth = Math.Max(40, w - 24) };
                d.DrawText(t, new Point(12, 10));
                return;
            }
            var was = Tint("Bad");
            var now = Tint("DReal");
            for (int r = 0; r <= Rows && top + r < lines.Count; r++)
            {
                var l = lines[top + r];
                double y = r * h;
                if (l.Fold != null)
                {
                    d.DrawRectangle(B("Surface"), null, new Rect(0, y, w, h));
                    Glyphs.Draw(d, l.Fold, 10, y, B("Faint"), Dpi, false, w);
                    continue;
                }
                if (!l.R.Same && slim)
                    d.DrawRectangle(l.Was ? was : now, null, new Rect(0, y, w, h));
                else if (!l.R.Same)
                {
                    if (l.R.Old)
                        d.DrawRectangle(was, null, new Rect(0, y, half, h));
                    if (l.R.New)
                        d.DrawRectangle(now, null, new Rect(half, y, w - half, h));
                }
                if (top + r == at && IsKeyboardFocused)
                    d.DrawRectangle(null, new Pen(PickLine, 1), new Rect(.5, y + .5, w - 1, h - 1));
                void Side(string mark, string sign, List<(string t, Brush b)> text, double from, double to)
                {
                    Glyphs.Draw(d, mark, from + 8, y, B("Faint"), Dpi, false, to);
                    Glyphs.Draw(d, sign, from + place - Glyphs.Width, y, sign == "-" ? B("Bad") : B("DReal"), Dpi, true, to);
                    double at = from + 8 + place;
                    foreach (var (t, b) in text)
                        at = Glyphs.Draw(d, t, at, y, b, Dpi, false, to - 6);
                }
                if (slim)
                {
                    if (l.Was)
                        Side(l.R.Was, "-", l.R.Left, 0, w);
                    else
                        Side(l.R.Is, l.R.Same ? "" : "+", l.R.Right, 0, w);
                    continue;
                }
                if (l.R.Old)
                    Side(l.R.Was, l.R.Same ? "" : "-", l.R.Left, 0, half);
                if (l.R.New)
                    Side(l.R.Is, l.R.Same ? "" : "+", l.R.Right, half, w);
            }
            if (!slim)
                d.DrawLine(new Pen(B("Line"), 1), new Point(half + .5, 0), new Point(half + .5, ActualHeight));
        }
        internal IEnumerable<Color> Tones => all.SelectMany(r => (r.L ?? new()).Concat(r.N ?? new())).Select(p => ((SolidColorBrush)p.b).Color); public void Renamed()
        {
            foreach (var l in all)
                l.Forget();
            InvalidateVisual();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus();
            int i = top + (int)(e.GetPosition(this).Y / Glyphs.Row);
            if (i < lines.Count)
            {
                if (lines[i].Fold != null)
                {
                    Whole = true;
                    Opened?.Invoke();
                }
                else
                {
                    at = i;
                    if (e.ClickCount == 2 && lines[i].R.New && !lines[i].Was)
                        Go?.Invoke(lines[i].R.At);
                }
            }
            InvalidateVisual();
            e.Handled = true;
        }
        public event Action Opened;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int go = e.Key switch
            {
                Key.Down => 1,
                Key.Up => -1,
                Key.PageDown => Rows - 1,
                Key.PageUp => 1 - Rows,
                Key.Home => -lines.Count,
                Key.End => lines.Count,
                _ => 0
            };
            if (e.Key is Key.F7 or Key.F8)
            {
                Next(e.Key == Key.F8 ? 1 : -1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && at >= 0 && at < lines.Count && lines[at].R is { New: true } r)
            {
                Go?.Invoke(r.At);
                e.Handled = true;
                return;
            }
            if (go == 0 || lines.Count == 0)
            {
                base.OnKeyDown(e);
                return;
            }
            e.Handled = true;
            Show(Math.Clamp(at + go, 0, lines.Count - 1));
        }
        void Show(int i)
        {
            at = i;
            if (at < top)
                Bar.Value = at;
            else if (at >= top + Rows)
                Bar.Value = at - Rows + 1;
            InvalidateVisual();
        }
        /// <summary>On to the next change, or back to the one before.</summary>
        public void Next(int way)
        {
            int i = at;
            while (i >= 0 && i < lines.Count && lines[i].R is { Same: false })
                i += way;
            while (i >= 0 && i < lines.Count && lines[i].R is not { Same: false })
                i += way;
            if (i >= 0 && i < lines.Count)
                Show(i);
        }
        /// <summary>The changed lines and those around them as text.</summary>
        internal string Said => string.Join("\n", lines.Take(400).SelectMany(l => { static string T(List<(string t, Brush b)> x) => string.Concat(x.Select(y => y.t)); if (l.Fold != null) return new[] { "  \u2026 " + l.Fold }; if (l.R.Same) return new[] { "  " + T(l.R.Right) }; var o = new List<string>(); if (l.R.Old && !l.Is) o.Add("- " + T(l.R.Left)); if (l.R.New && !l.Was) o.Add("+ " + T(l.R.Right)); return o.ToArray(); }));
    }

    /// <summary>What an update did to a game's code: which functions changed, came and went, and how.</summary>
    public sealed class ComparePanel : PageBase
    {
        public sealed class R
        {
            public Twins T; public Twins.Pair P; string what; public long At => P.Now >= 0 ? T.Now.Base + P.Now : 0; public string Name => P.Now >= 0 ? S.Label(At) : Versions.Name(T, T.Then.Base + P.Then); public string What => what ??= T.What(P); public string Alike => P.Is is Twins.State.Changed ? Math.Min(99, (int)(P.Alike * 100)) + " %" : ""; public string Lines => P.Lines > 0 ? P.Lines.ToString("N0") : ""; public string Was => P.Then < 0 ? "" : "+" + P.Then.ToString("X"); public string Sure => P.How == null || P.Is == Twins.State.New ? "" : (P.Sure ? "by " : "maybe, by ") + P.How;
        }
        readonly Table<R> t = new("functions", "Filter by name or change", r => r.Name + " " + r.What, new() { Head = "Function", Path = "Name", Mono = true, Width = 130, Tone = "DCode", Key = r => r.Name }, new() { Head = "What changed", Path = "What", Key = r => r.P.Lines }, new() { Head = "Lines", Path = "Lines", Extra = true, Width = 48, Tone = "Muted", Right = true, Key = r => r.P.Lines }, new() { Head = "Alike", Path = "Alike", Extra = true, Width = 50, Tone = "Muted", Right = true, Key = r => r.P.Alike }, new() { Head = "Was at", Path = "Was", Extra = true, Width = 78, Mono = true, Tone = "Faint", Key = r => r.P.Then }, new() { Head = "Paired by", Path = "Sure", Extra = true, Width = 150, Tone = "Faint", Key = r => r.Sure });
        readonly TextBlock says = Bits.Label(); readonly Dictionary<Twins.State, RadioButton> tabs = new(); readonly SideView side = new(); Action Fit; bool library, told; int turn; string names = ""; Twins twins; Twins.State which = Twins.State.Changed; CancellationTokenSource stop; Module of;
        const string Hint = "Click a function to see it then and now, next to each other."; const string About = "An update broke your cheat, or you wonder what a patch really did? Choose an older copy of the game's file: PCEngine finds every function again, and shows which ones changed and how. No older copy? Keep this version now, and you have one after the next update.";
        public Table<R> Rows => t; public SideView Side => side; public string Said => says.Text; public bool Busy => stop != null; public Twins Result => twins;

        public ComparePanel()
        {
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (s, name) in new[] { (Twins.State.Changed, "Changed"), (Twins.State.New, "New"), (Twins.State.Gone, "Gone"), (Twins.State.Same, "Same") })
            {
                var b = new RadioButton { Content = name, Style = (Style)Bits.Res("Seg"), Height = 20, FontSize = 11.5, IsChecked = s == which };
                b.Click += (o, e) => { which = s; Fill(); };
                tabs[s] = b;
                seg.Children.Add(b);
            }
            var ways = new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush("Surface2"), Height = 22, Padding = new Thickness(1), Margin = new Thickness(8, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = seg };
            Button pick = null;
            pick = Bits.Word("Compare with\u2026", "Choose the older version", () => Ui.Menu(pick, Choices()));
            var whole = Bits.Switch("\uE8A9", "Show all lines, not only those around changes", false, on => side.Whole = on);
            side.Opened += () => whole.IsChecked = true;
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { Bits.Switch("\uE8F1", "Show functions of the compiler's libraries too", false, on => { library = on; Fill(); }), Bits.Switch("\uE943", "As pseudocode instead of instructions", false, on => AsPseudo = on), Bits.Tool("\uE74A", "The change before  (F7)", () => side.Next(-1)), Bits.Tool("\uE74B", "The next change  (F8)", () => side.Next(1)), whole, Bits.Tool("\uE78C", "Keep this version of the game's file, to compare later ones with it", KeepNow) } };
            // the list above the code, or beside it where there is more room to the side
            var down = new Grid();
            var split = new GridSplitter { Background = Ui.Brush("Line"), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            var code = Bits.Dock((side.Bar, Dock.Right), (side, Dock.Left));
            down.Children.Add(t);
            down.Children.Add(split);
            down.Children.Add(code);
            bool? flat = null;
            void Lay()
            {
                bool now = down.ActualHeight < 330 && down.ActualWidth > 560;
                if (flat == now)
                    return;
                flat = now;
                down.RowDefinitions.Clear();
                down.ColumnDefinitions.Clear();
                if (now)
                {
                    down.ColumnDefinitions.Add(new()
                    {
                        Width = new GridLength(1, GridUnitType.Star),
                        MinWidth = 120
                    });
                    down.ColumnDefinitions.Add(new()
                    {
                        Width = new GridLength(4)
                    });
                    down.ColumnDefinitions.Add(new()
                    {
                        Width = new GridLength(1.5, GridUnitType.Star),
                        MinWidth = 160
                    });
                }
                else
                {
                    down.RowDefinitions.Add(new()
                    {
                        Height = new GridLength(1, GridUnitType.Star),
                        MinHeight = 60
                    });
                    down.RowDefinitions.Add(new()
                    {
                        Height = new GridLength(4)
                    });
                    down.RowDefinitions.Add(new()
                    {
                        Height = new GridLength(1.2, GridUnitType.Star),
                        MinHeight = 40
                    });
                }
                split.ResizeDirection = now ? GridResizeDirection.Columns : GridResizeDirection.Rows;
                Grid.SetColumn(split, now ? 1 : 0);
                Grid.SetRow(split, now ? 0 : 1);
                Grid.SetColumn(code, now ? 2 : 0);
                Grid.SetRow(code, now ? 0 : 2);
            }
            down.SizeChanged += (s, e) => Lay();
            Lay();
            Fit = () => { if (twins is not { } w) return; foreach (var (s, b) in tabs) { b.Content = $"{s}  {w.Count(s):N0}"; b.ToolTip = $"{w.Count(s):N0} functions"; b.Visibility = Visibility.Visible; } pick.Content = "Compare with\u2026"; bool Fits() { double wide = 90; foreach (var x in new FrameworkElement[] { seg, tools, pick }) { x.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); wide += x.DesiredSize.Width; } return ActualWidth <= 0 || wide <= ActualWidth; } if (!Fits()) foreach (var (s, b) in tabs) b.Content = s.ToString(); /* the numbers stand at the bottom too */ if (!Fits()) pick.Content = "With\u2026"; if (!Fits()) foreach (var (s, b) in tabs) if (w.Count(s) == 0 && s != which) b.Visibility = Visibility.Collapsed; };
            SizeChanged += (s, e) => { if (e.WidthChanged) Fit(); };
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (pick, Dock.Left), (ways, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (down, Dock.Left));
            t.Empty = About;
            side.Empty = Hint;
            t.List.SelectionChanged += (s, e) => { if (t.Selected is { } r) See(r); };
            t.Open += r => { if (r.At != 0) S.Go(r.At, this); };
            t.Picked += r => { if (r.At != 0) S.Point(r.At, this); };
            t.Menu = r => (r.At != 0 ? Acts.Address(r.At, true) : Enumerable.Empty<Control>()).Concat(new Control[] { new Separator(), Ui.Item("Copy what changed", () => { side.Set(SideView.Code(r.T, r.P), Hint); Clipboard.SetText(r.Name + ": " + r.What + "\r\n" + side.Said.Replace("\n", "\r\n")); }) });
            side.Go += at => S.Go(at, this);
            S.NamesChanged += () => { t.List.Items.Refresh(); side.Renamed(); };
        }
        async void See(R r)
        {
            int mine = ++turn;
            if (!told || S.Game is not { } g)
            {
                side.Set(SideView.Code(r.T, r.P), Hint);
                return;
            }
            var (a, b) = await Task.Run(() => Versions.Told(r.T, r.P, g, S));
            if (mine != turn || S.Game != g)
                return;
            var l = SideView.Told(a, b);
            side.Set(l, a?.Why ?? b?.Why ?? "");
            if (r.P.Is == Twins.State.Changed && l.All(x => x.Same))
                W.Say("As pseudocode both are the same. The instructions show the difference.");
        }
        /// <summary>As pseudocode, or as instructions.</summary>
        public bool AsPseudo
        {
            get => told; set
            {
                told = value;
                if (t.Selected is { } r)
                    See(r);
            }
        }
        IEnumerable<Control> Choices()
        {
            if (S.Game == null)
            {
                yield return Ui.Item("Open a game first", () => { }, false);
                yield break;
            }
            var m = S.Game.Main;
            var own = Anchor.BuildOf(S.Game, m);
            var kept = S.Game.Modules().SelectMany(x => Versions.Of(x.Name)).Where(k => k.Build != own).ToList();
            foreach (var k in kept)
                yield return Ui.Item(k.Say, () => _ = With(k.Path));
            if (kept.Count > 0)
                yield return new Separator();
            yield return Ui.Item("Choose a file\u2026", Browse);
            if (twins != null && S.OldNames(twins) is { Count: > 0 } names)
                yield return Ui.Item($"Take over {names.Count:N0} name{(names.Count == 1 ? "" : "s")} from the older version", () => { S.TakeNames(names); says.Text = $"{names.Count:N0} names taken over. They are yours now, and in the Names panel."; });
            if (stop != null)
                yield return Ui.Item("Stop", () => stop?.Cancel());
            if (kept.Count > 0)
                yield return Ui.Item("Show the kept files\u2026", () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{kept[0].Path}\""));
        }
        void Browse()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "An older version of this game's file. It is only read.", Filter = "Programs and libraries|*.exe;*.dll;*.old|All files|*.*" };
            if (d.ShowDialog(W) == true)
                _ = With(d.FileName);
        }
        async void KeepNow()
        {
            if (S.Game is not { } p)
            {
                W.Say("Open a game first.");
                return;
            }
            var m = Best(p);
            says.Text = $"Copying {m.Name}\u2026";
            try
            {
                var k = await Task.Run(() => Versions.Keep(p, m));
                says.Text = $"Kept: {k.Say}. After an update it is under \"Compare with\".";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { says.Text = "It couldn't be kept: " + e.Message; }
        }
        /// <summary>The file with the game's own code: Unity's lies beside the exe.</summary>
        static Module Best(Proc p) => p.Mod("GameAssembly.dll") ?? p.Main;
        /// <summary>Compares the game with an older file. The part of the game with the same name is taken, else the one with its code.</summary>
        public async Task With(string file)
        {
            if (S.Game is not { } p)
            {
                W.Say("Open a game first.");
                return;
            }
            stop?.Cancel();
            var mine = stop = new();
            var name = Path.GetFileName(file);
            var said = Regex.Match(name, @"^(.+?)\.[0-9A-F]{8}-[0-9A-F]+\.old$");
            if (said.Success)
                name = said.Groups[1].Value;
            var m = p.Mod(name) ?? Best(p);
            of = m;
            twins = null;
            t.Set(new());
            side.Set(null, Hint);
            t.Empty = "";
            names = name;
            var tell = new Progress<string>(s => { if (stop == mine) says.Text = s + "\u2026"; });
            says.Text = "Reading the game's code\u2026";
            try
            {
                S.Study(m.Base);
                for (int i = 0; S.Studies.All(a => a.Base != m.Base); i++)
                {
                    if (i > 40 && S.Studying == null)
                        throw new InvalidOperationException("The game's own code couldn't be read.");
                    await Task.Delay(100, mine.Token);
                }
                var now = S.Studies.First(a => a.Base == m.Base);
                var r = await Task.Run(() => Versions.Compare(file, now, tell, mine.Token), mine.Token);
                if (stop != mine || S.Game != p)
                    return;
                twins = r;
                names = Path.GetFileName(file);
                stop = null;
                int home = S.Rehome(r, m);
                Fill();
                if (home > 0)
                    says.Text = $"{home} of your names and values found again.  " + says.Text;
            }
            catch (OperationCanceledException) { if (stop == mine) { stop = null; says.Text = "Stopped."; t.Empty = About; } }
            catch (Exception e) when ((e is AggregateException g ? g.InnerException : e) is var x && x is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OperationCanceledException) { if (stop == mine) { stop = null; says.Text = x is OperationCanceledException ? "Stopped." : x.Message; t.Empty = About; } }
        }
        void Fill()
        {
            if (twins is not { } w)
                return;
            Fit?.Invoke();
            bool lib = library;
            bool Of(Twins.Pair p) => p.Now >= 0 ? w.Now.IsLibrary(w.Now.Base + p.Now) : w.Then.IsLibrary(w.Then.Base + p.Then);
            var l = w.All.Where(p => p.Is == which).ToList();
            var show = l.Where(p => lib || !Of(p)).Select(p => new R { T = w, P = p }).ToList();
            t.Set(show);
            side.Set(null, Hint);
            t.Empty = l.Count > 0 ? "Only library code." : which switch
            {
                Twins.State.Changed => "Nothing changed.",
                Twins.State.New => "Nothing is new.",
                Twins.State.Gone => "Nothing is gone.",
                _ => "Nothing stayed the same."
            };
            if (show.Count > 0)
                t.List.SelectedIndex = 0;
            says.Text = $"{w.Count(Twins.State.Same):N0} functions as before, {w.Count(Twins.State.Changed):N0} changed, {w.Count(Twins.State.New):N0} new, {w.Count(Twins.State.Gone):N0} gone" + (show.Count < l.Count ? $".  {l.Count - show.Count:N0} from the library aren't shown" : "") + $".  Compared with {names}" + (w.Took.TotalSeconds >= .1 ? $" in {w.Took.TotalSeconds:0.0} s" : "");
            says.ToolTip = says.Text;
        }
        public override void Reset()
        {
            stop?.Cancel();
            stop = null;
            twins = null;
            of = null;
            says.Text = names = "";
            t.Set(new());
            t.Empty = About;
            side.Set(null, Hint);
            foreach (var (s, b) in tabs)
                b.Content = s.ToString();
        }
    }

    public sealed partial class AiTools
    {
        Twins twins; string twinsOf; int home;
        /// <summary>compare: what an update did to the game's code.</summary>
        string Compare(Args a)
        {
            var p = G;
            Module Of(string n) => p.Mod(n) ?? p.Mod("GameAssembly.dll") ?? p.Main;
            if (a.Yes("keep"))
            {
                var k = Versions.Keep(p, a.Str("module") is { } n ? p.Mod(n) ?? throw new ArgumentException($"The game has no file {n}.") : Of(""));
                return $"Kept: {k.Say}\n{k.Path}";
            }
            var file = a.Str("file");
            if (file == null && twins == null || a.Str("find") == null && a.Str("at") == null && file == null && a.Str("of") == null && !a.Yes("names"))
            {
                var l = p.Modules().SelectMany(m => Versions.Of(m.Name).Select(k => k.Say + "\n  " + k.Path)).ToList();
                return l.Count == 0 ? "No older version is kept. Give file, the path of one, or keep=true to keep this one for later." : string.Join("\n", l);
            }
            if (file != null)
            {
                if (!Disk.Here(file))
                    throw new ArgumentException("Only files on this PC can be read.");
                if (!File.Exists(file))
                    throw new ArgumentException($"There is no file {file}.");
                var name = Regex.Replace(Path.GetFileName(file), @"\.[0-9A-F]{8}-[0-9A-F]+\.old$", "");
                var m = a.Str("module") is { } n ? p.Mod(n) ?? throw new ArgumentException($"The game has no file {n}.") : Of(name);
                var key = $"{Path.GetFullPath(file)}|{p.GetHashCode()}|{m.Base:X}";
                if (key != twinsOf || twins == null)
                {
                    On(() => S.Study(m.Base));
                    Analysis now = null;
                    for (int i = 0; i < 1200 && (now = On(() => S.Studies.FirstOrDefault(x => x.Base == m.Base))) == null; i++)
                        Thread.Sleep(50);
                    if (now == null)
                        throw new InvalidOperationException("The game's code is still being read. Ask again in a moment.");
                    try
                    {
                        twins = Versions.Compare(file, now, null, default);
                    }
                    catch (AggregateException e) when (e.InnerException is ArgumentException or IOException or InvalidOperationException) { throw e.InnerException; }
                    twinsOf = key;
                    home = On(() => S.Rehome(twins, m));
                }
            }
            var again = home == 0 ? "" : $"{home} of your names and values were lost with the update and are found again.\n";
            home = 0;
            var t = twins;
            string NameOf(Twins.Pair x) => x.Now >= 0 ? Where(t.Now.Base + x.Now) : "+" + x.Then.ToString("X") + " " + On(() => Versions.Name(t, t.Then.Base + x.Then));
            if (a.Yes("names"))
                return On(() => { var l = S.OldNames(t); S.TakeNames(l); return l.Count == 0 ? "The older version has no names this one lacks." : $"{l.Count} names taken over: " + string.Join(", ", l.Take(12).Select(x => x.name)) + (l.Count > 12 ? ", \u2026" : ""); });
            if (a.Str("at") is { } place)
            {
                Twins.Pair x = null;
                long at = 0;
                if (Regex.Match(place, @"^\+([0-9A-Fa-f]+)$") is { Success: true } old)
                {
                    long was = t.Then.Base + Convert.ToInt64(old.Groups[1].Value, 16);
                    at = t.Place(was);
                    var f = t.Then.Function(was).start;
                    x = f == 0 ? null : t.OfThen(f);
                    if (x == null)
                        return at == 0 ? "That place of the older version isn't known in this one." : "Now at " + Where(at);
                }
                else
                {
                    at = On(() => S.Find(place, out _));
                    if (at == 0)
                        throw new ArgumentException($"There is nothing at {place}.");
                    x = t.OfNow(t.Now.Function(at).start) ?? throw new ArgumentException("That address isn't in a function of the compared file.");
                }
                var head = $"{NameOf(x)}: {x.Is.ToString().ToLowerInvariant()}" + (x.Then >= 0 && x.Now >= 0 ? $", was at +{x.Then:X}, paired by {x.How}{(x.Sure ? "" : " (not sure)")}" : "") + (at != 0 && x.Now >= 0 && at != t.Now.Base + x.Now ? $"\nThat line is now at {Where(at)}" : "");
                if (x.Is != Twins.State.Changed)
                    return head;
                var o = new System.Text.StringBuilder(head + "\nWhat changed: " + t.What(x) + "\n- then, + now\n");
                string Line(Instruction i, bool then)
                {
                    var v = then ? t.Then : t.Now;
                    int held = i.IsIPRelativeMemoryOperand ? (int)((long)i.IPRelativeMemoryAddress - v.Base) : -1;
                    return $"{(long)i.IP - v.Base:X}  {Code.Text(i, n => then ? Versions.Name(t, n) : S.Label(n))}" + (held < 0 ? "" : v.StringAt(v.Base + held) is { } s ? $"   \"{(s.Text.Length > 60 ? s.Text[..59] + "\u2026" : s.Text)}\"" : Twins.Constant(v, i, held) is { } c ? "   = " + c.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : "");
                }
                bool all = a.Yes("whole");
                if (a.Yes("pseudo"))
                {
                    var (u, v) = Versions.Told(t, x, p, S);
                    if (u.Why != null || v.Why != null)
                        return head + "\n" + (u.Why ?? v.Why);
                    var l = Twins.Side(u.Lines, v.Lines);
                    if (l.All(q => q.same))
                        return head + "\nAs pseudocode both are the same: ask without pseudo.";
                    bool Near(int i) => all || Enumerable.Range(Math.Max(0, i - 3), Math.Min(l.Count, i + 4) - Math.Max(0, i - 3)).Any(k => !l[k].same);
                    for (int i = 0; i < l.Count; i++)
                        if (l[i].same)
                        {
                            if (Near(i))
                                o.Append("  " + v.Lines[l[i].now] + "\n");
                        }
                        else
                        {
                            int n = i;
                            while (i + 1 < l.Count && !l[i + 1].same)
                                i++;
                            for (int k = n; k <= i; k++)
                                if (l[k].then >= 0)
                                    o.Append("- " + u.Lines[l[k].then] + "\n");
                            for (int k = n; k <= i; k++)
                                if (l[k].now >= 0)
                                    o.Append("+ " + v.Lines[l[k].now] + "\n");
                        }
                    return o.ToString().TrimEnd();
                }
                return On(() => { var rows = t.Side(x); int skipped = 0; for (int i = 0; i < rows.Count; i++) { if (!all && !Enumerable.Range(Math.Max(0, i - 3), Math.Min(rows.Count, i + 4) - Math.Max(0, i - 3)).Any(k => !rows[k].Same)) { skipped++; continue; } if (skipped > 0) { o.Append($"  \u2026 {skipped} as before\n"); skipped = 0; } var r = rows[i]; if (r.Same) o.Append("  " + Line(r.Now, false) + "\n"); else { if (r.Old) o.Append("- " + Line(r.Then, true) + "\n"); if (r.New) o.Append("+ " + Line(r.Now, false) + "\n"); } } if (skipped > 0) o.Append($"  \u2026 {skipped} as before\n"); return o.ToString().TrimEnd(); });
            }
            var which = a.Str("of", "changed").ToLowerInvariant() switch
            {
                "changed" => Twins.State.Changed,
                "new" => Twins.State.New,
                "gone" => Twins.State.Gone,
                "same" => Twins.State.Same,
                _ => throw new ArgumentException("of: changed, new, gone or same.")
            };
            var find = a.Str("find");
            int max = a.Int("max", 60);
            bool Lib(Twins.Pair x) => x.Now >= 0 ? t.Now.IsLibrary(t.Now.Base + x.Now) : t.Then.IsLibrary(t.Then.Base + x.Then);
            int hidden = t.All.Count(x => x.Is == which && Lib(x));
            return again + $"{t.Count(Twins.State.Same):N0} functions as before, {t.Count(Twins.State.Changed):N0} changed, {t.Count(Twins.State.New):N0} new, {t.Count(Twins.State.Gone):N0} gone.{(hidden > 0 ? $" {hidden:N0} of those {which.ToString().ToLowerInvariant()} are library code and only listed with library=true." : "")}\n" + Lines(t.All.Where(x => x.Is == which && (a.Yes("library") || !Lib(x))).Select(x => NameOf(x) + (which == Twins.State.Changed ? "   " + t.What(x) : "")).Where(s => Has(s, find)), max, "None" + (find == null ? "." : " with that in its name or change."));
        }
    }
}
