using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>How a kept value went over time. A track holds only its changes: between two of them the value stayed. NaN is a value that was gone.</summary>
    public static class Track
    {
        /// <summary>The last change at or before a moment; -1 before the first.</summary>
        public static int Index(List<(double t, double v)> l, double t)
        {
            int a = 0, b = l.Count;
            while (a < b)
            {
                int m = (a + b) / 2;
                if (l[m].t <= t)
                    a = m + 1;
                else
                    b = m;
            }
            return a - 1;
        }
        public static double At(List<(double t, double v)> l, double t) => Index(l, t) is var i and >= 0 ? l[i].v : double.NaN;
        /// <summary>Lowest and highest while the time went from one moment to another.</summary>
        public static (double lo, double hi) Range(List<(double t, double v)> l, double from, double to)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            for (int i = Math.Max(0, Index(l, from)); i < l.Count && l[i].t <= to; i++)
                if (!double.IsNaN(l[i].v))
                {
                    lo = Math.Min(lo, l[i].v);
                    hi = Math.Max(hi, l[i].v);
                }
            return (lo, hi);
        }
        public static string Say(double v) => double.IsNaN(v) ? "\u2013" : Math.Abs(v) is >= 1e15 or (> 0 and < 1e-3) ? v.ToString("0.###E+0", CultureInfo.InvariantCulture) : v.ToString("0.###", CultureInfo.InvariantCulture);
        /// <summary>One row for each change, oldest first.</summary>
        public static string Csv(IEnumerable<Kept> kept)
        {
            var all = kept.SelectMany(k => k.Track.Select(p => (p.t, p.v, k.Name))).OrderBy(x => x.t).ToList();
            var o = new StringBuilder("seconds,name,value\r\n");
            foreach (var (t, v, n) in all)
                o.Append((t - all[0].t).ToString("0.000", CultureInfo.InvariantCulture)).Append(",\"").Append(n.Replace("\"", "\"\"")).Append("\",").Append(double.IsNaN(v) ? "" : v.ToString("R", CultureInfo.InvariantCulture)).Append("\r\n");
            return o.ToString();
        }
    }

    /// <summary>A lane for every kept number, all on one time axis. Each lane has its own scale, so health and gold can be compared by when they change.</summary>
    public sealed class TimelineView : Canvas2
    {
        const double Gutter = 168, Top = 22, Low = 46; double end = double.NaN, grab = double.NaN, grabEnd; bool moved; double mouse = double.NaN; public double Span { get; private set; } = 30; public event Action Changed;
        /// <summary>Follows the present; off, it stays at the moment it shows while recording goes on.</summary>
        public bool Live
        {
            get => double.IsNaN(end); set
            {
                end = value ? double.NaN : End;
                Redo();
            }
        }
        double End => double.IsNaN(end) ? Session.Clock : end; double Wide => Math.Max(1, ActualWidth - Gutter - 10); double X(double t) => Gutter + (t - (End - Span)) / Span * Wide; double T(double x) => End - Span + (x - Gutter) / Wide * Span;
        public static List<Kept> Lanes => S.Kept.Where(k => k.Kind is not (Kind.Text or Kind.Bytes) && k.Track.Count > 0).ToList();
        void Redo()
        {
            InvalidateVisual();
            Changed?.Invoke();
        }
        public void Zoom(double span, double at = double.NaN)
        {
            span = Math.Clamp(span, 1, 7200);
            if (!Live && !double.IsNaN(at))
                end = at + (End - at) * span / Span;
            Span = span;
            Redo();
        }
        public void Fit()
        {
            var l = Lanes;
            if (l.Count > 0)
                Zoom(End - l.Min(k => k.Track[0].t) + .5);
        }
        protected override Size MeasureOverride(Size s) => new(0, S.Kept.Count == 0 ? 0 : Top + Lanes.Count * Low);
        static double Nice(double x)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(x)));
            return x / p < 1.5 ? p : x / p < 3.5 ? 2 * p : x / p < 7.5 ? 5 * p : 10 * p;
        }
        static string Ago(double s) => s < .05 ? "now" : s < 60 ? "-" + s.ToString("0.#", CultureInfo.InvariantCulture) + " s" : $"-{(int)s / 60}:{(int)s % 60:00}";
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            var lanes = Lanes;
            if (lanes.Count == 0 || ActualWidth < Gutter + 40)
                return;
            double now = Session.Clock, from = End - Span, tall = Math.Max(Low, (ActualHeight - Top) / lanes.Count);
            tall = Math.Min(tall, 150);
            var grid = new Pen(B("Line"), 1);
            grid.Freeze();
            double bottom = Top + tall * lanes.Count, step = Nice(Span / Math.Max(2, Wide / 90));
            for (double a = Math.Ceiling((now - End) / step) * step; a <= now - from; a += step)
            {
                double x = Math.Round(X(now - a)) + .5;
                if (x < Gutter)
                    continue;
                d.DrawLine(grid, new Point(x, Top), new Point(x, bottom));
                var s = Ago(a);
                double w = s.Length * Glyphs.Width;
                if (x - w / 2 > Gutter - 4)
                    Glyphs.Draw(d, s, Math.Min(x - w / 2, ActualWidth - w - 2), 1, B("Faint"), Dpi);
            }
            bool over = mouse >= Gutter && mouse <= Gutter + Wide;
            double read = over ? T(mouse) : End;
            for (int i = 0; i < lanes.Count; i++)
            {
                var k = lanes[i];
                double y = Top + i * tall;
                d.DrawLine(grid, new Point(0, Math.Round(y + tall) + .5), new Point(ActualWidth, Math.Round(y + tall) + .5));
                if (k.At != 0 && k.At == S.Cursor)
                    d.DrawRectangle(B("Selected"), null, new Rect(0, y + 1, Gutter - 6, tall - 1));
                var (lo, hi) = Track.Range(k.Track, from, End);
                Glyphs.Draw(d, k.Name, 8, y + 4, B("Muted"), Dpi, false, Gutter - 12);
                Glyphs.Draw(d, Track.Say(Track.At(k.Track, read)), 8, y + 4 + Glyphs.Row, B("Text"), Dpi, true, Gutter - 12);
                if (tall > 4 + Glyphs.Row * 3 && hi > lo)
                    Glyphs.Draw(d, $"{Track.Say(lo)} to {Track.Say(hi)}", 8, y + 4 + Glyphs.Row * 2, B("Faint"), Dpi, false, Gutter - 12);
                if (lo > hi)
                    continue;
                double low = y + tall - 7, high = y + 7;
                if (hi == lo)
                {
                    lo -= 1;
                    hi += 1;
                }
                double Y(double v) => low - (v - lo) / (hi - lo) * (low - high);
                var pen = new Pen(B(k.Kind is Kind.Float or Kind.Double ? "DReal" : "DNumber"), 1.6) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                d.PushClip(new RectangleGeometry(new Rect(Gutter, y, Wide, tall)));
                d.DrawGeometry(null, pen, Line(k.Track, from, Math.Min(End, now), X, Y));
                d.Pop();
                if (over && Track.At(k.Track, read) is var v && !double.IsNaN(v) && read <= now)
                {
                    d.DrawEllipse(pen.Brush, new Pen(B("Bg"), 2), new Point(mouse, Y(v)), 4, 4);
                }
            }
            if (over)
            {
                var hair = new Pen(B("Muted"), 1);
                d.DrawLine(hair, new Point(Math.Round(mouse) + .5, Top), new Point(Math.Round(mouse) + .5, bottom));
                var s = Ago(Math.Max(0, now - read));
                double w = s.Length * Glyphs.Width + 10, x = Math.Clamp(mouse - w / 2, Gutter, Math.Max(Gutter, ActualWidth - w));
                d.DrawRectangle(B("Raised"), null, new Rect(x, 0, w, Glyphs.Row));
                Glyphs.Draw(d, s, x + 5, 0, B("Text"), Dpi);
            }
        }
        /// <summary>The steps of a track. Changes that fall on one pixel become one upright stroke, so an hour draws as fast as a second.</summary>
        static StreamGeometry Line(List<(double t, double v)> l, double from, double to, Func<double, double> X, Func<double, double> Y)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                int i = Math.Max(0, Track.Index(l, from));
                bool pen = false;
                double last = 0;
                while (i < l.Count && l[i].t <= to)
                {
                    double x = Math.Round(X(Math.Max(from, l[i].t))), lo = double.PositiveInfinity, hi = double.NegativeInfinity, v = l[i].v, first = v;
                    for (; i < l.Count && l[i].t <= to && Math.Round(X(Math.Max(from, l[i].t))) == x; i++)
                    {
                        v = l[i].v;
                        if (!double.IsNaN(v))
                        {
                            lo = Math.Min(lo, v);
                            hi = Math.Max(hi, v);
                        }
                    }
                    if (pen)
                        c.LineTo(new Point(x, last), true, true);
                    if (lo <= hi)
                    {
                        if (!pen)
                            c.BeginFigure(new Point(x, Y(double.IsNaN(first) ? lo : first)), false, false);
                        if (hi > lo)
                        {
                            c.LineTo(new Point(x, Y(lo)), true, true);
                            c.LineTo(new Point(x, Y(hi)), true, true);
                        }
                    }
                    pen = !double.IsNaN(v);
                    if (pen)
                    {
                        last = Y(v);
                        c.LineTo(new Point(x, last), true, true);
                    }
                }
                if (pen)
                    c.LineTo(new Point(X(to), last), true, true);
            }
            g.Freeze();
            return g;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.GetPosition(this).X;
            if (!double.IsNaN(grab) && Math.Abs(mouse - grab) > 3 | moved)
            {
                moved = true;
                end = Math.Min(Session.Clock, grabEnd - (mouse - grab) / Wide * Span);
                Changed?.Invoke();
            }
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            mouse = double.NaN;
            InvalidateVisual();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            grab = e.GetPosition(this).X;
            grabEnd = End;
            moved = false;
            CaptureMouse();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool click = !moved;
            grab = double.NaN;
            moved = false;
            ReleaseMouseCapture();
            var l = Lanes;
            if (!click || l.Count == 0)
                return;
            double tall = Math.Min(150, Math.Max(Low, (ActualHeight - Top) / l.Count));
            int i = (int)((e.GetPosition(this).Y - Top) / tall);
            if (e.GetPosition(this).Y > Top && i < l.Count && l[i].At != 0)
                S.Point(l[i].At, Screen.Up<PageBase>(this));
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift)
                return;
            Zoom(Span * Math.Pow(1.25, -e.Delta / 120.0), T(e.GetPosition(this).X));
            e.Handled = true;
        }
        /// <summary>The reading moves with the arrow keys too.</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None)
                return;
            mouse = Math.Clamp((double.IsNaN(mouse) ? Gutter + Wide : mouse) + (e.Key == Key.Left ? -8 : 8), Gutter, Gutter + Wide);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public sealed class TimelinePanel : PageBase
    {
        readonly List<RadioButton> ranges = new(); bool whole; readonly TimelineView view = new(); readonly ToggleButton pause; readonly TextBlock span = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) }, empty = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), MaxWidth = 420, Text = "Keep a value, and how it changes appears here. Keep two or more to see what changes together." }; int beat, lanes = -1;
        public TimelinePanel()
        {
            T Tool<T>(string icon, string name, string tip, Action a) where T : ButtonBase, new()
            {
                var b = new T { Content = icon, ToolTip = tip, Style = (Style)Bits.Res(typeof(T) == typeof(Button) ? "Tool" : "ToolSwitch") };
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                b.Click += (s, e) => a();
                return b;
            }
            RadioButton Range(string t, string tip, double span)
            {
                var b = new RadioButton { Content = t, ToolTip = tip, Style = (Style)Bits.Res("Seg"), Height = 20, Tag = span };
                b.Click += (s, e) =>
                {
                    view.Live = true;
                    if (double.IsNaN(span))
                        view.Fit();
                    else
                        view.Zoom(span);
                    whole = double.IsNaN(span);
                    Tell();
                };
                ranges.Add(b);
                return b;
            }
            pause = Tool<ToggleButton>("\uE769", "Hold still", "Hold the picture still. Recording goes on.", () => view.Live = pause.IsChecked != true);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(pause);
            foreach (var (t, s) in new[] { ("10 s", 10.0), ("30 s", 30), ("2 min", 120), ("10 min", 600) })
                row.Children.Add(Range(t, "Show the last " + t, s));
            row.Children.Add(Range("All", "Show everything recorded", double.NaN));
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(Tool<Button>("\uE74E", "Save as CSV", "Save every change as a table (CSV)", Save));
            right.Children.Add(Tool<Button>("\uE74D", "Start over", "Forget what was recorded so far", () => { foreach (var k in S.Kept) k.Track.Clear(); view.InvalidateVisual(); }));
            span.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var bar = new Border { Height = 28, Padding = new Thickness(6, 0, 4, 0), BorderThickness = new Thickness(0, 0, 0, 1), Child = Bits.Dock((right, System.Windows.Controls.Dock.Right), (row, System.Windows.Controls.Dock.Left), (span, System.Windows.Controls.Dock.Left)) };
            bar.SetResourceReference(Border.BorderBrushProperty, "Line");
            view.ToolTip = null;
            view.Changed += () =>
            {
                whole = false;
                Tell();
            };
            Content = Bits.Dock((bar, System.Windows.Controls.Dock.Top), (new Grid { Children = { new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = view, Focusable = false }, empty } }, System.Windows.Controls.Dock.Left));
            Tell();
        }
        void Tell()
        {
            pause.IsChecked = !view.Live;
            foreach (var r in ranges)
                r.IsChecked = view.Live && (r.Tag is double.NaN ? whole : !whole && (double)r.Tag == view.Span);
            span.Text = (view.Span < 60 ? view.Span.ToString("0.#") + " s" : (view.Span / 60).ToString("0.#") + " min") + " shown. Wheel zooms, dragging moves.";
            span.ToolTip = span.Text;
        }
        void Save()
        {
            var l = TimelineView.Lanes;
            if (l.Count == 0)
            {
                W.Say("Nothing is recorded yet.");
                return;
            }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Table (*.csv)|*.csv", FileName = S.Title + " values.csv" };
            if (d.ShowDialog(W) != true)
                return;
            try
            {
                File.WriteAllText(d.FileName, Track.Csv(l), new UTF8Encoding(true));
                W.Say("Saved " + Path.GetFileName(d.FileName) + ".");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { W.Say("Not saved: " + e.Message); }
        }
        public override void Reset()
        {
            view.Live = true;
            view.InvalidateVisual();
        }
        public override void Shown() => lanes = -1; public override void Follow(long at, bool jump) => view.InvalidateVisual();
        public override void Beat()
        {
            int n = TimelineView.Lanes.Count;
            if (n != lanes)
            {
                lanes = n;
                empty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
                view.InvalidateMeasure();
                view.InvalidateVisual();
            }
            if (n > 0 && view.Live && beat++ % 2 == 0)
            {
                if (whole)
                {
                    view.Fit();
                    whole = true;
                    Tell();
                }
                view.InvalidateVisual();
            }
        }
    }

    public sealed partial class AiTools
    {
        string Timeline(Args a)
        {
            _ = G;
            double back = Math.Clamp(a.Int("seconds", 30), 1, 7200);
            int max = a.Int("max", 20);
            var name = a.Str("name");
            return On(() =>
            {
                double now = Session.Clock;
                var l = S.Kept.Where(k => k.Track.Count > 0 && (name == null || k.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList();
                if (l.Count == 0)
                    return name == null ? "Nothing is recorded: keep a value first (values do=keep)." : $"No kept value is called {name}.";
                var o = new StringBuilder($"The last {back:0} s. Seconds ago: value");
                foreach (var k in l)
                {
                    var (lo, hi) = Track.Range(k.Track, now - back, now);
                    var p = k.Track.Where(x => x.t > now - back).ToList();
                    o.Append($"\n{k.Name}: {Track.Say(Track.At(k.Track, now))} now, {(lo > hi ? "gone all the time" : $"{Track.Say(lo)} to {Track.Say(hi)}")}, {p.Count} changes");
                    if (p.Count > 0)
                        o.Append((p.Count > max ? $"; the last {max}: " : ": ") + string.Join(", ", p.TakeLast(max).Select(x => $"{(now - x.t).ToString("0.0", CultureInfo.InvariantCulture)}: {(double.IsNaN(x.v) ? "gone" : Track.Say(x.v))}")));
                }
                return o.ToString();
            });
        }
    }
}
