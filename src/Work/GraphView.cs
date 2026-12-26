using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>A function drawn as boxes and arrows. Drag to move, wheel to scroll, Ctrl+wheel to zoom. The marked line is the code list's own.</summary>
    public sealed class GraphView : Canvas2
    {
        sealed class Line
        {
            public long At; public List<(string t, Brush b)> Text; public string Note; public Brush Tone;
        }
        readonly CodeView list; Flow flow; Flow.Paper paper; List<Line>[] lines; double zoom = 1, ox, oy; Point grab; bool moving, moved; HashSet<long> ran = new(); object ranOf; string says;
        readonly Peek peek; int near = -1; /* the way under the mouse */ bool steering; StreamGeometry map; Flow.Paper mapOf; public event Action Zoomed; public double Size => zoom;
        public GraphView(CodeView list)
        {
            this.list = list;
            peek = new Peek(this);
            MouseLeave += (s, e) => { near = -1; InvalidateVisual(); };
        }
        public Flow Flow => flow; public Flow.Paper Paper => paper; const double Pad = 8, Most = 92, Top = 3;

        /// <summary>Draws the function around an address, unless it is drawn already, and brings the line into view.</summary>
        public void Show(long at, bool again = false)
        {
            if (S.Game == null || at == 0)
            {
                flow = null;
                InvalidateVisual();
                return;
            }
            if (again || flow == null || !flow.Blocks.Any(b => at >= b.At && at < b.End))
            {
                bool same = again && flow != null && flow.Blocks.Any(b => at >= b.At && at < b.End);
                says = null;
                flow = Flow.Of(S.Game, S.Study(at), at);
                if (flow == null)
                    says = "This line isn't in a function PCEngine knows, so there is nothing to draw.";
                else if (flow.Cut || flow.Blocks.Count > 2500)
                {
                    says = $"This function has {flow.Blocks.Count:N0} blocks, too many to draw. Press Space for the list.";
                    flow = null;
                }
                if (flow == null)
                {
                    InvalidateVisual();
                    return;
                }
                lines = flow.Blocks.Select(b => b.Lines.Select(i => { var raw = S.Game.TryRead((long)i.IP, i.Length, out var r) ? r : new byte[i.Length]; var (n, tone) = CodeView.Remark(i, (long)i.IP); return new Line { At = (long)i.IP, Text = CodeView.Words(i, raw), Note = n, Tone = tone }; }).ToList()).ToArray();
                paper = flow.Lay(b => (Math.Min(Most, Math.Max(24, lines[b.Index].Max(Wide))) * Glyphs.Width + Pad * 2, (b.Lines.Count + 1) * Glyphs.Row + Pad + Top));
                if (!same)
                {
                    zoom = paper.Width + 40 < ActualWidth ? 1 : Math.Clamp(ActualWidth / (paper.Width + 40), 0.6, 1);
                    oy = 16;
                    var top = paper.Box[0];
                    ox = ActualWidth / 2 - (top.x + top.w / 2) * zoom;
                    Zoomed?.Invoke();
                }
            }
            See(at);
            InvalidateVisual();
        }
        static int Wide(Line l) => l.Text.Sum(t => t.t.Length) + (l.Note == null ? 0 : l.Note.Length + 3);
        public Rect RowRect(long at)
        {
            if (flow != null)
                foreach (var b in flow.Blocks)
                {
                    int k = b.Lines.FindIndex(i => (long)i.IP == at);
                    if (k < 0)
                        continue;
                    var x = paper.Box[b.Index];
                    return new Rect(x.x * zoom + ox, (x.y + Top + (k + 1) * Glyphs.Row) * zoom + oy, x.w * zoom, Glyphs.Row * zoom);
                }
            return new Rect(40, 40, 200, 20);
        }
        void See(long at)
        {
            if (ActualWidth < 10)
                return;
            var r = RowRect(at);
            if (r.Top < 10 || r.Bottom > ActualHeight - 20)
                oy += ActualHeight * 0.3 - r.Top;
            if (r.Left < 6 || r.Right > ActualWidth - 6)
                ox += r.Width > ActualWidth - 20 ? 10 - r.Left : (ActualWidth - r.Width) / 2 - r.Left;
        }

        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            if (S.Game == null)
                return;
            if (flow == null)
            {
                if (says != null)
                    Glyphs.Draw(d, says, 16, 16, B("Muted"), Dpi);
                return;
            }
            if (S.Debugger?.Steps is { } st && !ReferenceEquals(st, ranOf))
            {
                ranOf = st;
                ran = st.Select(x => x.R.Ip).ToHashSet();
            }
            d.PushTransform(new TranslateTransform(Math.Round(ox), Math.Round(oy)));
            d.PushTransform(new ScaleTransform(zoom, zoom));
            var view = new Rect(-ox / zoom, -oy / zoom, ActualWidth / zoom, ActualHeight / zoom);
            float dpi = Dpi;
            long mark = list.From, ip = S.Debugger?.PausedAt?.Ip ?? 0;
            int here = flow.Blocks.FindIndex(b => mark >= b.At && mark < b.End);
            var stops = S.Debugger?.Points.Where(p => p.Kind == Watch.Run).ToList();
            int nth = -1;
            foreach (var (e, l, order) in paper.Lines.Select((l, i) => (l.edge, l.line, i)).OrderBy(l => l.i == near).ThenBy(l => l.edge.From == here || l.edge.To == here))
            {
                nth = order;
                bool lit = e.From == here || e.To == here || nth == near;
                var pen = new Pen(B(e.Way switch { Way.Yes => "DReal", Way.No => "Bad", Way.Switch => "DText", _ => "DNumber" }), (nth == near ? 3 : lit ? 2.2 : 1.3) / Math.Min(1, Math.Max(zoom, 0.08) * 1.6)) { LineJoin = PenLineJoin.Round };
                if (!lit)
                {
                    var c = pen.Brush.CloneCurrentValue();
                    c.Opacity = 0.7;
                    pen.Brush = c;
                }
                pen.Freeze();
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(P(l[0]), false, false);
                    foreach (var q in l.Skip(1))
                        c.LineTo(P(q), true, true);
                    var t = P(l[^1]);
                    c.BeginFigure(new Point(t.X - 4, t.Y - 6), true, true);
                    c.LineTo(new Point(t.X + 4, t.Y - 6), true, false);
                    c.LineTo(t, true, false);
                }
                g.Freeze();
                d.DrawGeometry(pen.Brush, pen, g);
            }
            var edge = new Pen(B("Edge"), 1);
            var lit2 = new Pen(B("Accent"), 1.4);
            for (int k = 0; k < flow.Blocks.Count; k++)
            {
                var (x, y, w, h) = paper.Box[k];
                if (!view.IntersectsWith(new Rect(x, y, w, h)))
                    continue;
                var b = flow.Blocks[k];
                bool did = ran.Count > 0 && ran.Contains(b.At);
                d.DrawRoundedRectangle(B(zoom > 0.35 ? "Surface" : "Surface2"), k == here ? lit2 : edge, new Rect(x, y, w, h), 5, 5);
                d.PushClip(new RectangleGeometry(new Rect(x + .7, y + .7, w - 1.4, h - 1.4), 4.5, 4.5));
                d.DrawRectangle(B(k == here ? "AccentSoft" : "Surface2"), null, new Rect(x, y, w, Glyphs.Row + 1));
                d.DrawRectangle(B("Line"), null, new Rect(x, y + Glyphs.Row + .5, w, 1));
                Glyphs.Draw(d, b.At == flow.Start ? S.Label(b.At) : S.Named(b.At) ?? "loc_" + (b.At - (S.ModuleAt(b.At)?.Base ?? 0)).ToString("X"), x + Pad, y + 2, B(b.At == flow.Start ? "DCode" : "Muted"), dpi, b.At == flow.Start, x + w - 40);
                if (did)
                    Glyphs.Draw(d, "ran", x + w - Glyphs.Width * 4, y + 2, B("Good"), dpi);
                if (zoom <= 0.35)
                    for (int i = 0; i < lines[k].Count; i++)
                    {
                        var r = lines[k][i];
                        var tone = r.At == ip ? B("Warn") : r.Text.Count > 0 && r.Text[0].b != B("Text") ? r.Text[0].b : B("Faint");
                        d.DrawRectangle(tone, null, new Rect(x + Pad, y + Top + (i + 1) * Glyphs.Row + 4, Math.Min(w - Pad * 2, r.Text.Sum(t => t.t.Length) * Glyphs.Width), Glyphs.Row - 9));
                    }
                else
                    for (int i = 0; i < lines[k].Count; i++)
                    {
                        var r = lines[k][i];
                        double ly = y + Top + (i + 1) * Glyphs.Row;
                        if (ly > view.Bottom)
                            break;
                        if (ly + Glyphs.Row < view.Top)
                            continue;
                        if (r.At == ip)
                            d.DrawRectangle(B("Mark"), null, new Rect(x, ly, w, Glyphs.Row));
                        else if (r.At >= Math.Min(list.From, list.To) && r.At <= Math.Max(list.From, list.To))
                            d.DrawRectangle(IsKeyboardFocused ? Pick : PickLine, null, new Rect(x, ly, w, Glyphs.Row));
                        if (S.Changes.Any(c => r.At >= c.At && r.At < c.At + c.Length))
                            d.DrawRectangle(B("Bad"), null, new Rect(x, ly + 2, 2, Glyphs.Row - 4));
                        if (stops?.FirstOrDefault(s => s.At == r.At) is { } s)
                            d.DrawEllipse(s.Off ? null : B(s.Pause ? "Accent" : "DText"), s.Off ? lit2 : null, new Point(x + 1, ly + Glyphs.Row / 2), 4, 4);
                        double tx = x + Pad;
                        foreach (var (t, c) in r.Text)
                        {
                            if (CodeView.Lit != null && CodeView.Same(t) == CodeView.Lit)
                                d.DrawRoundedRectangle(B("Same"), null, new Rect(tx - 1, ly + 2, t.Length * Glyphs.Width + 2, Glyphs.Row - 4), 2, 2);
                            tx = Glyphs.Draw(d, t, tx, ly, c, dpi, false, x + w - 4);
                        }
                        if (r.Note != null)
                            Glyphs.Draw(d, r.Note, tx + Glyphs.Width * 3, ly, r.Tone, dpi, false, x + w - 4);
                    }
                d.Pop();
            }
            d.Pop();
            d.Pop();
            Corner(d, here, dpi);
            if (ActualHeight > 160 && ActualWidth > 380)
            {
                double x = 12, y = ActualHeight - Glyphs.Row - 4;
                d.DrawRectangle(B("Bg"), null, new Rect(0, y - 3, Math.Min(ActualWidth, Glyphs.Width * 35 + 132), Glyphs.Row + 7));
                foreach (var (t, c) in new[] { ("jump taken", "DReal"), ("not taken", "Bad"), ("always", "DNumber"), ("switch", "DText") })
                {
                    d.DrawRectangle(B(c), null, new Rect(x, y + Glyphs.Row / 2 - 1, 14, 2));
                    x = Glyphs.Draw(d, t, x + 20, y, B("Faint"), dpi) + 18;
                    if (x > ActualWidth - 260)
                        break;
                }
            }
        }
        // ---- the whole function in the corner ----

        /// <summary>Where the small map lies, or nothing when the function is all in sight.</summary>
        Rect Small => flow == null || !Prefs.Now.Overview || ActualWidth < 360 || ActualHeight < 240 || ox >= -1 && oy >= -1 && ox + paper.Width * zoom <= ActualWidth + 1 && oy + paper.Height * zoom <= ActualHeight + 1 ? Rect.Empty : new Rect(ActualWidth - 206, ActualHeight - 166, 196, 156); (double z, double x, double y) Fitted(Rect r)
        {
            double z = Math.Min((r.Width - 12) / Math.Max(1, paper.Width), (r.Height - 12) / Math.Max(1, paper.Height));
            return (z, r.X + (r.Width - paper.Width * z) / 2, r.Y + (r.Height - paper.Height * z) / 2);
        }
        void Corner(DrawingContext d, int here, float dpi)
        {
            var r = Small;
            if (r.IsEmpty)
                return;
            var (z, x, y) = Fitted(r);
            if (mapOf != paper)
            {
                mapOf = paper;
                map = new StreamGeometry();
                using (var c = map.Open())
                    foreach (var (_, l) in paper.Lines)
                    {
                        c.BeginFigure(new Point(l[0].x, l[0].y), false, false);
                        foreach (var q in l.Skip(1))
                            c.LineTo(new Point(q.x, q.y), true, false);
                    }
                map.Freeze();
            }
            d.PushOpacity(.94);
            d.DrawRoundedRectangle(B("Raised"), new Pen(B("Edge"), 1), r, 6, 6);
            d.Pop();
            d.PushClip(new RectangleGeometry(r));
            d.PushTransform(new TranslateTransform(x, y));
            d.PushTransform(new ScaleTransform(z, z));
            d.DrawGeometry(null, new Pen(B("Faint"), .8 / z), map);
            for (int k = 0; k < paper.Box.Length; k++)
            {
                var q = paper.Box[k];
                d.DrawRectangle(B(k == here ? "Accent" : ran.Count > 0 && ran.Contains(flow.Blocks[k].At) ? "DReal" : "Muted"), null, new Rect(q.x, q.y, Math.Max(q.w, 2 / z), Math.Max(q.h, 2 / z)));
            }
            d.Pop();
            d.Pop();
            d.DrawRectangle(B("RowHover"), new Pen(B("Text"), 1), new Rect(x - ox / zoom * z, y - oy / zoom * z, ActualWidth / zoom * z, ActualHeight / zoom * z));
            d.Pop();
        }
        void Steer(Point p)
        {
            var r = Small;
            if (r.IsEmpty)
                return;
            var (z, x, y) = Fitted(r);
            ox = ActualWidth / 2 - (p.X - x) / z * zoom;
            oy = ActualHeight / 2 - (p.Y - y) / z * zoom;
            InvalidateVisual();
        }
        /// <summary>The way whose line passes under a point, or -1.</summary>
        int Way_(Point p)
        {
            if (flow == null)
                return -1;
            double x = (p.X - ox) / zoom, y = (p.Y - oy) / zoom, far = 5 / zoom;
            for (int i = 0; i < paper.Lines.Count; i++)
            {
                var l = paper.Lines[i].line;
                for (int k = 1; k < l.Count; k++)
                    if (x >= Math.Min(l[k - 1].x, l[k].x) - far && x <= Math.Max(l[k - 1].x, l[k].x) + far && y >= Math.Min(l[k - 1].y, l[k].y) - far && y <= Math.Max(l[k - 1].y, l[k].y) + far)
                        return i;
            }
            return -1;
        }
        (string t, Rect at, long to) WordAt(Point p)
        {
            var (b, at) = Hit(p);
            if (b == null || zoom <= .35)
                return default;
            int k = b.Index, i = b.Lines.FindIndex(l => (long)l.IP == at);
            var q = paper.Box[k];
            double y = q.y + Top + (i + 1) * Glyphs.Row, py = (p.Y - oy) / zoom, x = q.x + Pad, px = (p.X - ox) / zoom;
            if (py < y || py > y + Glyphs.Row)
                return default;
            foreach (var (t, c) in lines[k][i].Text)
            {
                double e = x + t.Length * Glyphs.Width;
                if (px >= x && px < e)
                    return (t, new Rect(x * zoom + ox, y * zoom + oy, (e - x) * zoom, Glyphs.Row * zoom), ReferenceEquals(c, B("DCode")) ? Code.Target(b.Lines[i]) : 0);
                x = e;
            }
            return default;
        }
        static Point P((double x, double y) q) => new(Math.Round(q.x) + .5, Math.Round(q.y) + .5);

        (Flow.Block b, long at) Hit(Point p)
        {
            if (flow == null)
                return (null, 0);
            double x = (p.X - ox) / zoom, y = (p.Y - oy) / zoom;
            for (int k = 0; k < flow.Blocks.Count; k++)
            {
                var q = paper.Box[k];
                if (x < q.x || x > q.x + q.w || y < q.y || y > q.y + q.h)
                    continue;
                var b = flow.Blocks[k];
                int i = (int)((y - q.y - Top) / Glyphs.Row) - 1;
                return (b, (long)b.Lines[Math.Clamp(i, 0, b.Lines.Count - 1)].IP);
            }
            return (null, 0);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (peek.Wheel(e.Delta))
                return;
            peek.Close();
            if (Keyboard.Modifiers == ModifierKeys.Control)
                Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15, e.GetPosition(this));
            else if (Keyboard.Modifiers == ModifierKeys.Shift)
                ox += e.Delta * 0.6;
            else
                oy += e.Delta * 0.6;
            e.Handled = true;
            InvalidateVisual();
        }
        void Zoom(double by, Point at)
        {
            double z = Math.Clamp(zoom * by, 0.04, 2);
            ox = at.X - (at.X - ox) * z / zoom;
            oy = at.Y - (at.Y - oy) * z / zoom;
            zoom = z;
            InvalidateVisual();
            Zoomed?.Invoke();
        }
        public void Closer(bool yes) => Zoom(yes ? 1.2 : 1 / 1.2, new Point(ActualWidth / 2, ActualHeight / 2));
        /// <summary>The whole function in the window.</summary>
        public void Fit()
        {
            if (paper == null || ActualWidth < 10)
                return;
            zoom = Math.Clamp(Math.Min((ActualWidth - 30) / Math.Max(1, paper.Width), (ActualHeight - 30) / Math.Max(1, paper.Height)), 0.04, 1);
            ox = (ActualWidth - paper.Width * zoom) / 2;
            oy = 15;
            InvalidateVisual();
            Zoomed?.Invoke();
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
            if (e.ChangedButton == MouseButton.Left && Small is { IsEmpty: false } r && r.Contains(e.GetPosition(this)))
            {
                steering = true;
                CaptureMouse();
                Steer(e.GetPosition(this));
                return;
            }
            var (b, at) = Hit(e.GetPosition(this));
            if (b != null && e.ChangedButton == MouseButton.Left)
                CodeView.Lit = CodeView.Same(WordAt(e.GetPosition(this)).t);
            if (b == null && e.ClickCount == 2 && e.ChangedButton == MouseButton.Left && Way_(e.GetPosition(this)) is >= 0 and var way)
            {
                var w = paper.Lines[way].edge;
                long to = flow.Blocks[flow.Blocks.FindIndex(q => list.From >= q.At && list.From < q.End) == w.To ? w.From : w.To].At;
                Mark(to);
                See(to);
                InvalidateVisual();
                return;
            }
            if (b != null && e.ChangedButton != MouseButton.Middle)
            {
                if (e.ClickCount == 2 && e.ChangedButton == MouseButton.Left)
                {
                    list.Follow();
                    return;
                }
                if (e.ChangedButton == MouseButton.Right && at >= Math.Min(list.From, list.To) && at <= Math.Max(list.From, list.To))
                    return;
                Mark(at, Keyboard.Modifiers == ModifierKeys.Shift);
                return;
            }
            if (e.ChangedButton is MouseButton.Left or MouseButton.Middle)
            {
                moving = true;
                moved = false;
                grab = e.GetPosition(this);
                CaptureMouse();
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (steering)
            {
                Steer(p);
                return;
            }
            if (!moving)
            {
                bool map = Small is { IsEmpty: false } r && r.Contains(p);
                var (_, at, to) = map ? default : WordAt(p);
                peek.Over(to, at);
                int n = map || Hit(p).b != null ? -1 : Way_(p);
                if (n != near)
                {
                    near = n;
                    Cursor = n >= 0 ? Cursors.Hand : null;
                    InvalidateVisual();
                }
                return;
            }
            if (!moved && (p - grab).Length < 3)
                return;
            moved = true;
            Cursor = Cursors.SizeAll;
            ox += p.X - grab.X;
            oy += p.Y - grab.Y;
            grab = p;
            InvalidateVisual();
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (steering)
            {
                steering = false;
                ReleaseMouseCapture();
            }
            if (moving)
            {
                moving = false;
                Cursor = null;
                ReleaseMouseCapture();
            }
            base.OnMouseUp(e);
        }
        void Mark(long at, bool more = false)
        {
            list.Mark(at, more);
            InvalidateVisual();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (flow == null || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
                return;
            int k = flow.Blocks.FindIndex(b => b.Lines.Any(i => (long)i.IP == list.To));
            if (k < 0)
                k = 0;
            var l = flow.Blocks[k].Lines;
            int n = l.FindIndex(i => (long)i.IP == list.To);
            long to = 0;
            switch (e.Key)
            {
                case Key.Down:
                    to = n + 1 < l.Count ? (long)l[n + 1].IP : flow.Edges.Where(x => x.From == k).OrderBy(x => x.Way != Way.No).Select(x => flow.Blocks[x.To].At).FirstOrDefault();
                    break;
                case Key.Up:
                    to = n > 0 ? (long)l[n - 1].IP : flow.Edges.Where(x => x.To == k).Select(x => (long)flow.Blocks[x.From].Lines[^1].IP).FirstOrDefault();
                    break;
                case Key.Left:
                case Key.Right:
                    {
                        var o = flow.Edges.Where(x => x.From == k).OrderBy(x => paper.Box[x.To].x).ToList();
                        if (o.Count > 0)
                            to = flow.Blocks[(e.Key == Key.Left ? o[0] : o[^1]).To].At;
                        break;
                    }
                case Key.Home:
                    to = flow.Start;
                    break;
                case Key.Enter:
                    list.Follow();
                    e.Handled = true;
                    return;
                case Key.OemPlus:
                case Key.Add:
                    Zoom(1.15, new Point(ActualWidth / 2, ActualHeight / 2));
                    e.Handled = true;
                    return;
                case Key.OemMinus:
                case Key.Subtract:
                    Zoom(1 / 1.15, new Point(ActualWidth / 2, ActualHeight / 2));
                    e.Handled = true;
                    return;
                case Key.D0:
                    Fit();
                    e.Handled = true;
                    return;
                default:
                    return;
            }
            e.Handled = true;
            if (to == 0)
                return;
            Mark(to, Keyboard.Modifiers == ModifierKeys.Shift);
            See(to);
            InvalidateVisual();
        }
    }
}
