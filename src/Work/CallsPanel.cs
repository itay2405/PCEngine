using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Functions as boxes, callers on the left and what is called on the right. Drag to move, wheel to scroll, Ctrl+wheel to zoom.</summary>
    public sealed class CallView : Canvas2
    {
        Flow.Paper paper; List<(long at, bool? more, string text)> nodes = new(); double zoom = 1, ox, oy; Point grab; bool moving, moved, own; /* moved or zoomed by hand */ long goal; int near = -1; readonly Peek peek; public long Middle
        {
            get; private set;
        }
        public string Empty = ""; Analysis of;
        public event Action<long> Enter; public event Action<(long, bool)> Open; public Func<long, IEnumerable<Control>> Menu; public IEnumerable<string> Names => nodes.Select(n => n.text); public int Count => nodes.Count;
        public CallView()
        {
            peek = new Peek(this);
            MouseLeave += (s, e) => { near = -1; InvalidateVisual(); };
        }

        public void Put(Analysis a, long middle, Analysis.Circle c, long to = 0)
        {
            of = a;
            bool same = Middle == middle && goal == to && paper != null;
            goal = to;
            Middle = middle;
            near = -1;
            nodes = c.Nodes.Select(x => (x, (bool?)null, S.Label(x))).ToList();
            var index = c.Nodes.Select((x, i) => (x, i)).ToDictionary(x => x.x, x => x.i);
            var f = new Flow { Edges = c.Calls.Where(e => e.from != e.to).Select(e => new Flow.Edge(index[e.from], index[e.to], Way.Always)).ToList() };
            foreach (var ((at, callers), n) in c.More)
            {
                nodes.Add((at, callers, $"{n:N0} more"));
                f.Edges.Add(callers ? new(nodes.Count - 1, index[at], Way.Always) : new(index[at], nodes.Count - 1, Way.Always));
            }
            f.Blocks = nodes.Select((n, i) => new Flow.Block { At = n.at, Index = i }).ToList();
            double High = Glyphs.Row + 8;
            var p = f.Lay(b => (High, Wide(b.Index)), 10, 3); /* laid out from top to bottom, then turned on its side: names are wide, so columns of them stay readable */
            paper = new Flow.Paper { Width = p.Height, Height = p.Width, Box = p.Box.Select(b => (b.y, b.x, b.h, b.w)).ToArray(), Lines = p.Lines.Select(l => (l.edge, l.line.Select(q => (q.y, q.x)).ToList())).ToList() };
            for (int i = 0; i < nodes.Count; i++)
                paper.Box[i].w = Wide(i);
            if (!same)
                Home();
            InvalidateVisual();
        }
        public void Clear(string why)
        {
            paper = null;
            nodes.Clear();
            Middle = 0;
            Empty = why;
            InvalidateVisual();
        }
        double Wide(int i) => Math.Min(46, nodes[i].text.Length) * Glyphs.Width + 20; void Home()
        {
            own = false;
            if (ActualWidth < 10)
                return;
            zoom = Math.Clamp(Math.Min((ActualWidth - 30) / paper.Width, (ActualHeight - 30) / paper.Height), .75, 1);
            var m = paper.Box[0];
            ox = paper.Width * zoom < ActualWidth ? (ActualWidth - paper.Width * zoom) / 2 : ActualWidth / 2 - (m.x + m.w / 2) * zoom;
            oy = paper.Height * zoom < ActualHeight ? (ActualHeight - paper.Height * zoom) / 2 : ActualHeight / 2 - (m.y + m.h / 2) * zoom;
        }
        public void Fit()
        {
            if (paper == null)
                return;
            zoom = Math.Clamp(Math.Min((ActualWidth - 30) / paper.Width, (ActualHeight - 30) / paper.Height), .05, 1);
            ox = (ActualWidth - paper.Width * zoom) / 2;
            oy = (ActualHeight - paper.Height * zoom) / 2;
            InvalidateVisual();
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i)
        {
            base.OnRenderSizeChanged(i);
            if (paper != null && !own)
                Home();
        }

        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            if (paper == null)
            {
                var t = Ui.Words(this, Empty, 12.5, B("Faint"), null, Math.Max(60, ActualWidth - 40));
                d.DrawText(t, new Point(20, 16));
                return;
            }
            var view = new Rect(-ox / zoom, -oy / zoom, ActualWidth / zoom, ActualHeight / zoom);
            d.PushTransform(new TranslateTransform(Math.Round(ox), Math.Round(oy)));
            d.PushTransform(new ScaleTransform(zoom, zoom));
            int mark = nodes.FindIndex(n => n.more == null && n.at == (of.Home(S.Cursor) is var h && h != 0 ? h : S.Cursor)), lit = near >= 0 ? near : mark;
            foreach (var (e, l) in paper.Lines.OrderBy(l => l.edge.From == lit || l.edge.To == lit))
            {
                bool on = e.From == lit || e.To == lit;
                var tone = B(!on ? "Faint" : e.To == lit ? "DText" : "DReal");
                var pen = new Pen(tone, on ? 2 : 1.1) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                var from = paper.Box[e.From];
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    var end = paper.Box[e.To];
                    double x0 = from.x + from.w, y0 = from.y + from.h / 2;
                    var t = (x: end.x, y: end.y + end.h / 2);
                    c.BeginFigure(new Point(x0, y0), false, false);
                    if (l.Count <= 4 && t.x > x0)
                    {
                        double bend = Math.Min(60, (t.x - x0) * .6);
                        c.BezierTo(new Point(x0 + bend, y0), new Point(t.x - bend, t.y), new Point(t.x - 5, t.y), true, true);
                    }
                    else
                    {
                        foreach (var q in l.Skip(1).SkipLast(1))
                            c.LineTo(new Point(q.x, q.y == l[0].y ? y0 : q.y == l[^1].y ? t.y : q.y), true, true);
                        c.LineTo(new Point(t.x - 5, t.y), true, true);
                    }
                    c.BeginFigure(new Point(t.x - 6, t.y - 4), true, true);
                    c.LineTo(new Point(t.x - 6, t.y + 4), true, false);
                    c.LineTo(new Point(t.x, t.y), true, false);
                }
                g.Freeze();
                d.DrawGeometry(tone, pen, g);
            }
            var edge = new Pen(B("Edge"), 1);
            var strong = new Pen(B("Accent"), 1.5);
            for (int i = 0; i < nodes.Count; i++)
            {
                var (x, y, w, h) = paper.Box[i];
                var r = new Rect(x, y, w, h);
                if (!view.IntersectsWith(r))
                    continue;
                var n = nodes[i];
                bool lib = n.more == null && S.Common(n.at);
                d.DrawRoundedRectangle(B(i == 0 ? "AccentSoft" : i == near ? "Raised" : n.more != null ? "Bg" : "Surface"), i == mark || i == 0 ? strong : edge, r, 5, 5);
                if (zoom > .3)
                    Glyphs.Draw(d, n.text, x + 10, y + 4, B(n.more != null ? "Faint" : lib ? "Muted" : "DCode"), Dpi, i == 0, x + w - 6);
            }
            d.Pop();
            d.Pop();
        }

        int Hit(Point p)
        {
            if (paper == null)
                return -1;
            double x = (p.X - ox) / zoom, y = (p.Y - oy) / zoom;
            return Array.FindIndex(paper.Box, b => x >= b.x && x < b.x + b.w && y >= b.y && y < b.y + b.h);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (peek.Wheel(e.Delta))
                return;
            peek.Close();
            if (paper == null)
                return;
            own = true;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                var at = e.GetPosition(this);
                double z = Math.Clamp(zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), .05, 2.5);
                ox = at.X - (at.X - ox) * z / zoom;
                oy = at.Y - (at.Y - oy) * z / zoom;
                zoom = z;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Shift)
                ox += e.Delta * .5;
            else
                oy += e.Delta * .5;
            InvalidateVisual();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.ChangedButton == MouseButton.XButton1)
            {
                S.Back();
                return;
            }
            if (e.ChangedButton == MouseButton.XButton2)
            {
                S.Forward();
                return;
            }
            var p = e.GetPosition(this);
            int i = Hit(p);
            if (i < 0 || e.ChangedButton == MouseButton.Middle)
            {
                moving = true;
                moved = false;
                grab = p;
                CaptureMouse();
                return;
            }
            var n = nodes[i];
            if (n.more is { } side)
            {
                if (e.ChangedButton == MouseButton.Left)
                    Open?.Invoke((n.at, side));
                return;
            }
            S.Point(n.at, this);
            InvalidateVisual();
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
                Enter?.Invoke(n.at);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (moving)
            {
                if (!moved && (p - grab).Length < 3)
                    return;
                moved = own = true;
                Cursor = Cursors.SizeAll;
                ox += p.X - grab.X;
                oy += p.Y - grab.Y;
                grab = p;
                InvalidateVisual();
                return;
            }
            int i = Hit(p);
            if (i != near)
            {
                near = i;
                Cursor = i >= 0 ? Cursors.Hand : null;
                InvalidateVisual();
            }
            if (i >= 0 && nodes[i].more == null && !of.Imports.ContainsKey((int)(nodes[i].at - of.Base)))
            {
                var b = paper.Box[i];
                peek.Over(nodes[i].at, new Rect(b.x * zoom + ox, b.y * zoom + oy, b.w * zoom, b.h * zoom));
            }
            else
                peek.Over(0, default);
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (moving)
            {
                moving = false;
                Cursor = null;
                ReleaseMouseCapture();
            }
            else if (e.ChangedButton == MouseButton.Right && Hit(e.GetPosition(this)) is >= 0 and var i && nodes[i].more == null)
            {
                Ui.Menu(this, Menu(nodes[i].at));
                e.Handled = true;
            }
            base.OnMouseUp(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (paper == null || Keyboard.Modifiers != ModifierKeys.None)
                return;
            int i = Math.Max(0, nodes.FindIndex(n => n.more == null && n.at == S.Cursor));
            if (e.Key == Key.Enter)
            {
                Enter?.Invoke(nodes[i].at);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.D0)
            {
                Fit();
                e.Handled = true;
                return;
            }
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down))
                return;
            var a = paper.Box[i];
            double Off((double x, double y, double w, double h) b) => e.Key switch
            {
                Key.Left => a.x - b.x > 20 ? a.x - b.x + 3 * Math.Abs(b.y - a.y) : 1e9,
                Key.Right => b.x - a.x > 20 ? b.x - a.x + 3 * Math.Abs(b.y - a.y) : 1e9,
                Key.Up => b.y < a.y - 2 ? a.y - b.y + 3 * Math.Abs(b.x - a.x) : 1e9,
                _ => b.y > a.y + 2 ? b.y - a.y + 3 * Math.Abs(b.x - a.x) : 1e9
            };
            int best = Enumerable.Range(0, nodes.Count).Where(k => nodes[k].more == null).MinBy(k => Off(paper.Box[k]));
            if (Off(paper.Box[best]) < 1e9)
            {
                S.Point(nodes[best].at, this);
                InvalidateVisual();
            }
            e.Handled = true;
        }
    }

    /// <summary>Who calls a function and what it calls, as a picture; or the ways from it to another function.</summary>
    public sealed class CallsPanel : PageBase
    {
        public readonly CallView View = new(); readonly TextBox to = new() { Style = (Style)Bits.Res("FilterBox"), Tag = "Way to: name or address", Width = 190 }; readonly TextBlock where = Bits.Label("DCode", 12, true), says = Bits.Label(); int deep = 1, turn; long shown, goal; bool imports = true; readonly HashSet<(long, bool)> open = new();
        public string Said => says.Text;
        public CallsPanel()
        {
            var depth = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var n in new[] { 1, 2, 3 })
            {
                var b = new RadioButton { Content = n.ToString(), Style = (Style)Bits.Res("Seg"), Height = 20, FontSize = 11.5, IsChecked = n == 1, ToolTip = n == 1 ? "Direct callers and calls" : $"{n} steps to each side" };
                b.Click += (s, e) => { deep = n; open.Clear(); Draw(); };
                depth.Children.Add(b);
            }
            var ways = new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush("Surface2"), Height = 22, Padding = new Thickness(1), Margin = new Thickness(6, 0, 4, 0), Child = depth };
            var link = Bits.Switch("\uE71B", "Follow the shared cursor", true, on => Linked = on);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { to, ways, Bits.Switch("\uE8F1", "Show functions of Windows and other libraries", true, on => { imports = on; Draw(); }), Bits.Tool("\uE9A6", "Fit everything  (0)", View.Fit), link } };
            System.Windows.Automation.AutomationProperties.SetName(to, "Show the way to another function");
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (where, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (View, Dock.Left));
            View.Enter += at => S.Go(at);
            View.Open += k => { open.Add(k); Draw(); };
            View.Menu = at => new Control[] { Acts.Do("Put this in the middle", "", () => Middle(at)), Acts.Do("The way there from " + S.Short(shown), "", () => { goal = at; Draw(); }), new Separator() }.Concat(Acts.Address(at, true));
            to.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Aim(to.Text); } else if (e.Key == Key.Escape) { to.Text = ""; Aim(""); View.Focus(); e.Handled = true; } };
            to.TextChanged += (s, e) => { if (to.Text == "" && goal != 0) Aim(""); };
            S.Studied += a => { if (IsVisible) Follow(S.Cursor, true); };
            S.NamesChanged += () => { if (IsVisible) Draw(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(() => { if (IsVisible && S.Game != null) Follow(S.Cursor, true); }, System.Windows.Threading.DispatcherPriority.Loaded); };
        }
        /// <summary>Shows the ways from the function in the middle to another; "" goes back to its surroundings.</summary>
        public void Aim(string text)
        {
            goal = 0;
            if (text.Trim() != "")
            {
                long at = S.Find(text, out var why);
                var h = at == 0 ? 0 : S.Study(at)?.Home(at) ?? 0;
                if (h == 0)
                {
                    says.Text = why ?? "That address isn't in a function.";
                    return;
                }
                goal = h;
            }
            Draw();
        }
        public void Middle(long at)
        {
            shown = at;
            goal = 0;
            to.Text = "";
            open.Clear();
            Draw();
        }
        public override void Reset()
        {
            shown = goal = 0;
            to.Text = "";
            open.Clear();
            where.Text = says.Text = "";
            View.Clear(S.Game == null ? "" : "Click a function to see who calls it and what it calls.");
        }
        public override void Follow(long at, bool jump)
        {
            if (!IsVisible || goal != 0)
            {
                View.InvalidateVisual();
                return;
            }
            var a = S.Study(at);
            long h = a?.Home(at) ?? 0;
            if (h == 0 && a?.Imports.ContainsKey((int)(at - a.Base)) == true)
                h = at;
            if (h == 0 || h == shown)
            {
                View.InvalidateVisual();
                return;
            }
            Middle(h);
        }
        async void Draw()
        {
            int mine = ++turn;
            if (S.Game == null || shown == 0 || S.Study(shown) is not { } a)
                return;
            long from = shown, end = goal;
            int n = deep;
            bool lib = imports;
            where.Text = S.Label(from);
            var opened = open.ToHashSet();
            var named = S.Notes.Select(x => x.at).ToHashSet();
            if (View.Count == 0)
                says.Text = "Reading the calls\u2026";
            var (c, back) = await Task.Run(() =>
            {
                if (end == 0)
                    return (a.Around(from, n, n, 14, lib, x => named.Contains(x) || a.Name(x) != null, opened), false);
                if (!a.Holds(end))
                    return (new Analysis.Circle(), false);
                var w = a.Ways(from, end);
                bool turned = w.Count == 0 && from != end;
                if (turned)
                    w = a.Ways(end, from);
                var o = new Analysis.Circle { Calls = w.ToHashSet() };
                if (w.Count > 0)
                    o.Nodes = new[] { from }.Concat(w.SelectMany(x => new[] { x.from, x.to })).Distinct().ToList();
                return (o, turned);
            });
            if (mine != turn || S.Game == null)
                return;
            if (end != 0)
            {
                if (c.Nodes.Count == 0)
                {
                    View.Clear($"No calls lead from {S.Label(from)} to {S.Label(end)}, or back. Games often call through a pointer: then only a breakpoint there and the Callers panel show the way.");
                    says.Text = "No way found";
                    return;
                }
                int Steps(long x)
                {
                    int k = 0;
                    var at = new HashSet<long> { x };
                    long last = back ? from : end;
                    while (!at.Contains(last))
                    {
                        at = c.Calls.Where(q => at.Contains(q.from)).Select(q => q.to).ToHashSet();
                        k++;
                        if (at.Count == 0)
                            break;
                    }
                    return k;
                }
                View.Put(a, from, c, end);
                int far = Steps(back ? end : from);
                says.Text = (back ? $"The other way round: {S.Label(end)} reaches {S.Label(from)}" : $"{S.Label(from)} reaches {S.Label(end)}") + $" in {far} call{(far == 1 ? "" : "s")}";
                return;
            }
            View.Put(a, from, c);
            int up = a.CallersOf(from).Count, down = a.CallsFrom(from).Count;
            says.Text = $"{up:N0} caller{(up == 1 ? "" : "s")}, calls {down:N0}" + (up == 0 ? ".  Nobody calls it by name: it may be reached through a pointer" : "");
        }
    }
}
