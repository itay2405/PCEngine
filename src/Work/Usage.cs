using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>How a game's memory grows and shrinks: a running total, and what came and went since a moment the user marked.</summary>
    public static class MapDiff
    {
        /// <summary>The parts of one map that another doesn't have. Regions grow, split and join, so places are compared, not regions.</summary>
        public static List<Region> Beyond(List<Region> now, List<Region> then)
        {
            var o = new List<Region>();
            var t = then.OrderBy(r => r.Base).ToList();
            int j = 0;
            foreach (var r in now.OrderBy(r => r.Base))
            {
                long a = r.Base, end = r.Base + r.Size;
                while (j < t.Count && t[j].Base + t[j].Size <= a)
                    j++;
                for (int k = j; a < end; k++)
                {
                    long from = k < t.Count ? Math.Min(end, t[k].Base) : end;
                    if (from > a)
                        o.Add(new Region { Base = a, Size = from - a, AllocBase = r.AllocBase, Protect = r.Protect, Type = r.Type, Module = r.Module, Thread = r.Thread });
                    if (k >= t.Count || t[k].Base >= end)
                        break;
                    a = Math.Max(a, t[k].Base + t[k].Size);
                }
            }
            return o;
        }
        public static string Size(long n) => n >= 1L << 30 ? (n / 1073741824.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB" : n >= 1 << 20 ? (n / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB" : (n / 1024).ToString("N0", CultureInfo.InvariantCulture) + " KB";
    }

    public partial class Session
    {
        /// <summary>Bytes the game asked for while running, every five seconds, and as often as the map is read.</summary>
        public List<(double t, double v)> Heap { get; } = new(); double measured = double.NegativeInfinity; bool measuring; public List<Region> MemoryMark
        {
            get; private set;
        }
        public double MarkedAt
        {
            get; private set;
        }
        void Measure()
        {
            if (measuring || Game == null || Clock - measured < 5)
                return;
            measuring = true;
            measured = Clock;
            var p = Game;
            Task.Run(p.Map).ContinueWith(t => ui.BeginInvoke(() => { measuring = false; if (Game == p && t.IsCompletedSuccessfully) Measured(t.Result); }));
        }
        /// <summary>A map someone read anyway counts as a measurement.</summary>
        public void Measured(List<Region> map)
        {
            measured = Clock;
            Heap.Add((Clock, map.Where(r => r.Use == "Heap").Sum(r => r.Size)));
            if (Heap.Count > 3600)
                Heap.RemoveAt(0);
        }
        public void MarkMemory(List<Region> map)
        {
            MemoryMark = map;
            MarkedAt = Clock;
        }
        void ForgetUsage()
        {
            Heap.Clear();
            measured = double.NegativeInfinity;
            MemoryMark = null;
        }
    }

    /// <summary>The heap's size over time, in one low strip under the map.</summary>
    public sealed class UsageStrip : Canvas2
    {
        double mouse = double.NaN; public UsageStrip()
        {
            Height = 58;
            Focusable = false;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.GetPosition(this).X;
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            mouse = double.NaN;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            var l = S.Heap;
            if (l.Count == 0 || ActualWidth < 80)
                return;
            double from = l[0].t, to = Math.Max(Session.Clock, from + 30), top = 20, low = ActualHeight - 5, w = ActualWidth - 16;
            var (lo, hi) = Track.Range(l, from, to);
            double room = Math.Max(hi * .02, 1);
            lo -= room;
            hi += room;
            double X(double t) => 8 + (t - from) / (to - from) * w;
            double Y(double v) => low - (v - lo) / (hi - lo) * (low - top);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(X(l[0].t), Y(l[0].v)), false, false);
                foreach (var (t, v) in l.Skip(1))
                    c.LineTo(new Point(X(t), Y(v)), true, true);
                c.LineTo(new Point(X(to), Y(l[^1].v)), true, true);
            }
            g.Freeze();
            var pen = new Pen(B("DNumber"), 1.6) { LineJoin = PenLineJoin.Round };
            d.DrawGeometry(null, pen, g);
            if (S.MemoryMark != null && S.MarkedAt >= from)
            {
                double x = Math.Round(X(S.MarkedAt)) + .5;
                d.DrawLine(new Pen(B("Accent"), 1) { DashStyle = DashStyles.Dash }, new Point(x, top - 2), new Point(x, low));
            }
            bool over = mouse >= 8 && mouse <= 8 + w;
            double at = over ? from + (mouse - 8) / w * (to - from) : to;
            double now = Track.At(l, at), ago = Session.Clock - at;
            if (over)
            {
                d.DrawLine(new Pen(B("Muted"), 1), new Point(Math.Round(mouse) + .5, top), new Point(Math.Round(mouse) + .5, low));
                d.DrawEllipse(pen.Brush, new Pen(B("Bg"), 2), new Point(mouse, Y(now)), 4, 4);
            }
            double e = Glyphs.Draw(d, MapDiff.Size((long)now), 8, 0, B("Text"), Dpi, true);
            Glyphs.Draw(d, over ? $" of heap, {(ago < 60 ? $"{ago:0} s" : $"{ago / 60:0.#} min")} ago" : " of heap now", e, 0, B("Muted"), Dpi, false, ActualWidth - 4);
        }
    }
}
