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
        sealed class Line { public long At; public List<(string t, Brush b)> Text; public string Note; public Brush Tone; }
        readonly CodeView list; Flow flow; Flow.Paper paper; List<Line>[] lines; double zoom = 1, ox, oy; Point grab; bool moving, moved; HashSet<long> ran = new(); object ranOf; string says;
        public GraphView(CodeView list) { this.list = list; }
        public Flow Flow => flow; public Flow.Paper Paper => paper; const double Pad = 8, Most = 92;

        /// <summary>Draws the function around an address, unless it is drawn already, and brings the line into view.</summary>
        public void Show(long at, bool again = false)
        {
            if (S.Game == null || at == 0) { flow = null; InvalidateVisual(); return; }
            if (again || flow == null || !flow.Blocks.Any(b => at >= b.At && at < b.End))
            {
                bool same = again && flow != null && flow.Blocks.Any(b => at >= b.At && at < b.End); says = null; flow = Flow.Of(S.Game, S.Study(at), at); if (flow == null) says = "This line isn't in a function PCEngine knows. Press Space for the list."; else if (flow.Cut || flow.Blocks.Count > 2500) { says = $"This function has {flow.Blocks.Count:N0} blocks, too many to draw. Press Space for the list."; flow = null; }
                if (flow == null) { InvalidateVisual(); return; }
                lines = flow.Blocks.Select(b => b.Lines.Select(i => { var raw = S.Game.TryRead((long)i.IP, i.Length, out var r) ? r : new byte[i.Length]; var (n, tone) = CodeView.Remark(i, (long)i.IP); return new Line { At = (long)i.IP, Text = CodeView.Words(i, raw), Note = n, Tone = tone }; }).ToList()).ToArray();
                paper = flow.Lay(b => (Math.Min(Most, Math.Max(24, lines[b.Index].Max(Wide))) * Glyphs.Width + Pad * 2, (b.Lines.Count + 1) * Glyphs.Row + Pad)); if (!same) { zoom = paper.Width + 40 < ActualWidth ? 1 : Math.Clamp(ActualWidth / (paper.Width + 40), 0.6, 1); oy = 16; var top = paper.Box[0]; ox = ActualWidth / 2 - (top.x + top.w / 2) * zoom; }
            }
            See(at); InvalidateVisual();
        }
        static int Wide(Line l) => l.Text.Sum(t => t.t.Length) + (l.Note == null ? 0 : l.Note.Length + 3);
        public Rect RowRect(long at) { if (flow != null) foreach (var b in flow.Blocks) { int k = b.Lines.FindIndex(i => (long)i.IP == at); if (k < 0) continue; var x = paper.Box[b.Index]; return new Rect(x.x * zoom + ox, (x.y + (k + 1) * Glyphs.Row) * zoom + oy, x.w * zoom, Glyphs.Row * zoom); } return new Rect(40, 40, 200, 20); }
        void See(long at) { if (ActualWidth < 10) return; var r = RowRect(at); if (r.Top < 10 || r.Bottom > ActualHeight - 20) oy += ActualHeight * 0.3 - r.Top; if (r.Left < 6 || r.Right > ActualWidth - 6) ox += r.Width > ActualWidth - 20 ? 10 - r.Left : (ActualWidth - r.Width) / 2 - r.Left; }

        protected override void OnRender(DrawingContext d)
        {
            Back(d); if (S.Game == null) return; if (flow == null) { if (says != null) Glyphs.Draw(d, says, 16, 16, B("Muted"), Dpi); return; }
            if (S.Debugger?.Steps is { } st && !ReferenceEquals(st, ranOf)) { ranOf = st; ran = st.Select(x => x.R.Ip).ToHashSet(); }
            d.PushTransform(new TranslateTransform(Math.Round(ox), Math.Round(oy))); d.PushTransform(new ScaleTransform(zoom, zoom)); var view = new Rect(-ox / zoom, -oy / zoom, ActualWidth / zoom, ActualHeight / zoom); float dpi = Dpi; long mark = list.From, ip = S.Debugger?.PausedAt?.Ip ?? 0; int here = flow.Blocks.FindIndex(b => mark >= b.At && mark < b.End); var stops = S.Debugger?.Points.Where(p => p.Kind == Watch.Run).ToList();
            foreach (var (e, l) in paper.Lines.OrderBy(l => l.edge.From == here || l.edge.To == here))
            {
                bool lit = e.From == here || e.To == here; var pen = new Pen(B(e.Way switch { Way.Yes => "DReal", Way.No => "Bad", Way.Switch => "DText", _ => "DNumber" }), (lit ? 1.8 : 1) / Math.Min(1, Math.Max(zoom, 0.08) * 1.6)) { LineJoin = PenLineJoin.Round }; if (!lit) { var c = pen.Brush.CloneCurrentValue(); c.Opacity = 0.55; pen.Brush = c; } pen.Freeze();
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(P(l[0]), false, false); foreach (var q in l.Skip(1)) c.LineTo(P(q), true, true); var t = P(l[^1]); c.BeginFigure(new Point(t.X - 4, t.Y - 6), true, true); c.LineTo(new Point(t.X + 4, t.Y - 6), true, false); c.LineTo(t, true, false); } g.Freeze(); d.DrawGeometry(pen.Brush, pen, g);
            }
            var edge = new Pen(B("Edge"), 1); var lit2 = new Pen(B("Accent"), 1.4);
            for (int k = 0; k < flow.Blocks.Count; k++)
            {
                var (x, y, w, h) = paper.Box[k]; if (!view.IntersectsWith(new Rect(x, y, w, h))) continue; var b = flow.Blocks[k]; bool did = ran.Count > 0 && ran.Contains(b.At); d.DrawRoundedRectangle(B(zoom > 0.35 ? "Surface" : "Surface2"), k == here ? lit2 : edge, new Rect(x, y, w, h), 5, 5);
                d.PushClip(new RectangleGeometry(new Rect(x, y, w, h))); Glyphs.Draw(d, b.At == flow.Start ? S.Label(b.At) : S.Named(b.At) ?? "loc_" + (b.At - (S.ModuleAt(b.At)?.Base ?? 0)).ToString("X"), x + Pad, y + 2, B(b.At == flow.Start ? "DCode" : "Faint"), dpi, b.At == flow.Start, x + w - 40); if (did) Glyphs.Draw(d, "ran", x + w - Glyphs.Width * 4, y + 2, B("Good"), dpi);
                if (zoom <= 0.35) for (int i = 0; i < lines[k].Count; i++) { var r = lines[k][i]; var tone = r.At == ip ? B("Warn") : r.Text.Count > 0 && r.Text[0].b != B("Text") ? r.Text[0].b : B("Faint"); d.DrawRectangle(tone, null, new Rect(x + Pad, y + (i + 1) * Glyphs.Row + 4, Math.Min(w - Pad * 2, r.Text.Sum(t => t.t.Length) * Glyphs.Width), Glyphs.Row - 9)); }
                else for (int i = 0; i < lines[k].Count; i++)
                {
                    var r = lines[k][i]; double ly = y + (i + 1) * Glyphs.Row; if (ly > view.Bottom) break; if (ly + Glyphs.Row < view.Top) continue; if (r.At == ip) d.DrawRectangle(B("Mark"), null, new Rect(x, ly, w, Glyphs.Row)); else if (r.At >= Math.Min(list.From, list.To) && r.At <= Math.Max(list.From, list.To)) d.DrawRectangle(IsKeyboardFocused ? Pick : PickLine, null, new Rect(x, ly, w, Glyphs.Row));
                    if (S.Changes.Any(c => r.At >= c.At && r.At < c.At + c.Length)) d.DrawRectangle(B("Bad"), null, new Rect(x, ly + 2, 2, Glyphs.Row - 4)); if (stops?.FirstOrDefault(s => s.At == r.At) is { } s) d.DrawEllipse(s.Off ? null : B(s.Pause ? "Accent" : "DText"), s.Off ? lit2 : null, new Point(x + 1, ly + Glyphs.Row / 2), 4, 4);
                    double tx = x + Pad; foreach (var (t, c) in r.Text) tx = Glyphs.Draw(d, t, tx, ly, c, dpi, false, x + w - 4); if (r.Note != null) Glyphs.Draw(d, r.Note, tx + Glyphs.Width * 3, ly, r.Tone, dpi, false, x + w - 4);
                }
                d.Pop();
            }
            d.Pop(); d.Pop();
        }
        static Point P((double x, double y) q) => new(Math.Round(q.x) + .5, Math.Round(q.y) + .5);

        (Flow.Block b, long at) Hit(Point p) { if (flow == null) return (null, 0); double x = (p.X - ox) / zoom, y = (p.Y - oy) / zoom; for (int k = 0; k < flow.Blocks.Count; k++) { var q = paper.Box[k]; if (x < q.x || x > q.x + q.w || y < q.y || y > q.y + q.h) continue; var b = flow.Blocks[k]; int i = (int)((y - q.y) / Glyphs.Row) - 1; return (b, (long)b.Lines[Math.Clamp(i, 0, b.Lines.Count - 1)].IP); } return (null, 0); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control) Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15, e.GetPosition(this)); else if (Keyboard.Modifiers == ModifierKeys.Shift) ox += e.Delta * 0.6; else oy += e.Delta * 0.6; e.Handled = true; InvalidateVisual();
        }
        void Zoom(double by, Point at) { double z = Math.Clamp(zoom * by, 0.04, 2); ox = at.X - (at.X - ox) * z / zoom; oy = at.Y - (at.Y - oy) * z / zoom; zoom = z; InvalidateVisual(); }
        /// <summary>The whole function in the window.</summary>
        public void Fit() { if (paper == null || ActualWidth < 10) return; zoom = Math.Clamp(Math.Min((ActualWidth - 30) / Math.Max(1, paper.Width), (ActualHeight - 30) / Math.Max(1, paper.Height)), 0.04, 1); ox = (ActualWidth - paper.Width * zoom) / 2; oy = 15; InvalidateVisual(); }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e); Focus(); if (e.ChangedButton == MouseButton.XButton1) { S.Back(); return; } if (e.ChangedButton == MouseButton.XButton2) { S.Forward(); return; } var (b, at) = Hit(e.GetPosition(this));
            if (b != null && e.ChangedButton != MouseButton.Middle) { if (e.ClickCount == 2 && e.ChangedButton == MouseButton.Left) { list.Follow(); return; } if (e.ChangedButton == MouseButton.Right && at >= Math.Min(list.From, list.To) && at <= Math.Max(list.From, list.To)) return; Mark(at, Keyboard.Modifiers == ModifierKeys.Shift); return; }
            if (e.ChangedButton is MouseButton.Left or MouseButton.Middle) { moving = true; moved = false; grab = e.GetPosition(this); CaptureMouse(); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (!moving) return; var p = e.GetPosition(this); if (!moved && (p - grab).Length < 3) return; moved = true; Cursor = Cursors.SizeAll; ox += p.X - grab.X; oy += p.Y - grab.Y; grab = p; InvalidateVisual(); }
        protected override void OnMouseUp(MouseButtonEventArgs e) { if (moving) { moving = false; Cursor = null; ReleaseMouseCapture(); } base.OnMouseUp(e); }
        void Mark(long at, bool more = false) { list.Mark(at, more); InvalidateVisual(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (flow == null || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return; int k = flow.Blocks.FindIndex(b => b.Lines.Any(i => (long)i.IP == list.To)); if (k < 0) k = 0; var l = flow.Blocks[k].Lines; int n = l.FindIndex(i => (long)i.IP == list.To); long to = 0;
            switch (e.Key)
            {
                case Key.Down: to = n + 1 < l.Count ? (long)l[n + 1].IP : flow.Edges.Where(x => x.From == k).OrderBy(x => x.Way != Way.No).Select(x => flow.Blocks[x.To].At).FirstOrDefault(); break; case Key.Up: to = n > 0 ? (long)l[n - 1].IP : flow.Edges.Where(x => x.To == k).Select(x => (long)flow.Blocks[x.From].Lines[^1].IP).FirstOrDefault(); break;
                case Key.Left: case Key.Right: { var o = flow.Edges.Where(x => x.From == k).OrderBy(x => paper.Box[x.To].x).ToList(); if (o.Count > 0) to = flow.Blocks[(e.Key == Key.Left ? o[0] : o[^1]).To].At; break; }
                case Key.Home: to = flow.Start; break; case Key.Enter: list.Follow(); e.Handled = true; return; case Key.OemPlus: case Key.Add: Zoom(1.15, new Point(ActualWidth / 2, ActualHeight / 2)); e.Handled = true; return; case Key.OemMinus: case Key.Subtract: Zoom(1 / 1.15, new Point(ActualWidth / 2, ActualHeight / 2)); e.Handled = true; return; case Key.D0: Fit(); e.Handled = true; return; default: return;
            }
            e.Handled = true; if (to == 0) return; Mark(to, Keyboard.Modifiers == ModifierKeys.Shift); See(to); InvalidateVisual();
        }
    }
}
