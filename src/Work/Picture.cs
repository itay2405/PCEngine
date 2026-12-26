using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PCEngine
{
    /// <summary>
    /// A drawing in a lesson, written as text (course/README.md has the words). Several frames, separated by ---, make it move.
    /// bytes: groups of bytes with what they mean. object: boxes with fields, and arrows between them. chain: from one place to the next.
    /// plot: numbers over time. draw: points, lines and angles.
    /// </summary>
    sealed class Picture : FrameworkElement
    {
        public static bool Draws(string kind) => kind is "bytes" or "object" or "chain" or "plot" or "draw";
        sealed record Frame(string[] Lines, string Says);
        readonly string kind; readonly List<Frame> frames; int now; double from = 1; /* how much of the way from the last frame is done */ static readonly DependencyProperty WayProperty = DependencyProperty.Register("Way", typeof(double), typeof(Picture), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender)); int before;
        public int Count => frames.Count; public int Now => now; public string Says => frames[now].Says; public event Action Moved;

        public Picture(string kind, string text)
        {
            this.kind = kind;
            frames = Read(text);
            SnapsToDevicePixels = true;
            Loaded += (s, e) => { Skin.Changed -= InvalidateVisual; Skin.Changed += InvalidateVisual; };
            Unloaded += (s, e) => Skin.Changed -= InvalidateVisual;
            Tell();
        }
        static List<Frame> Read(string text) => Regex.Split(text, @"^---$", RegexOptions.Multiline).Select(f =>
        {
            var lines = f.Split('\n').Select(x => x.TrimEnd()).Where(x => x.Trim() != "").ToArray();
            return new Frame(lines.Where(x => !x.StartsWith("= ")).ToArray(), string.Join(" ", lines.Where(x => x.StartsWith("= ")).Select(x => x[2..])));
        }).ToList();
        void Tell() => AutomationProperties.SetName(this, "Picture: " + string.Join("; ", frames[now].Lines.Select(x => x.Trim())) + (Says == "" ? "" : ". " + Says));
        public void Go(int frame)
        {
            frame = Math.Clamp(frame, 0, frames.Count - 1);
            if (frame == now)
                return;
            (before, now) = (now, frame);
            Tell();
            BeginAnimation(WayProperty, SystemParameters.ClientAreaAnimation ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } } : null);
            InvalidateMeasure();
            InvalidateVisual();
            Moved?.Invoke();
        }

        // ---- what can be wrong with one, for the test ----
        public static string Slip(string kind, string text)
        {
            foreach (var f in Read(text))
            {
                if (f.Lines.Length == 0)
                    return $"an empty {kind} picture";
                foreach (var x in f.Lines)
                    if (kind == "bytes" && Row(x).Any(g => g.bytes.Length == 0))
                        return $"no bytes in \"{x}\"";
                    else if (kind == "draw" && Shape(x) == null)
                        return $"can't draw \"{x}\"";
                    else if (kind == "plot" && !Regex.IsMatch(x, @"^[^:]+: *(-?[\d.]+!? *)+$"))
                        return $"no numbers in \"{x}\"";
            }
            if (kind == "object")
                foreach (var f in Read(text))
                {
                    var boxes = Boxes(f.Lines);
                    foreach (var to in boxes.SelectMany(b => b.Rows).Where(r => r.To != null).Select(r => r.To))
                        if (boxes.All(b => b.Name != to))
                            return $"an arrow to {to}, which isn't drawn";
                }
            return null;
        }

        // ---- drawing ----
        const double Row_ = 20, Gap = 10; static Brush B(string k) => Skin.Brush(k); double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText T(string s, double size, string tone, bool bold = false, bool mono = false) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono ? Ui.Mono : bold ? Ui.Bold : Ui.Face, size, B(tone), Dpi);
        static readonly string[] Tones = { "DNumber", "DReal", "DText", "DPointer", "DCode", "Warn" };
        double tall, wide;
        protected override Size MeasureOverride(Size room)
        {
            wide = double.IsInfinity(room.Width) ? 560 : room.Width;
            tall = 0;
            // the picture keeps the height of its tallest frame, so that nothing below it jumps
            for (int i = 0; i < frames.Count; i++)
                tall = Math.Max(tall, Draw(null, frames[i], frames[i]));
            return new Size(wide, tall);
        }
        protected override void OnRender(DrawingContext d)
        {
            from = (double)GetValue(WayProperty);
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Draw(d, frames[now], frames[Math.Min(before, frames.Count - 1)]);
        }
        double Draw(DrawingContext d, Frame f, Frame last) => kind switch { "bytes" => Bytes(d, f, last), "object" => Objects(d, f, last), "chain" => Chain(d, f), "plot" => Plot(d, f), _ => Shapes(d, f, last) };
        static SolidColorBrush Pale(Brush b, double a)
        {
            var c = ((SolidColorBrush)b).Color;
            var o = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B));
            o.Freeze();
            return o;
        }

        // bytes: "64 00 00 00 : Health = 100", several with "|" between them. "!" in front of a byte or a group points at it
        static (string[] bytes, string name, string value, bool loud)[] Row(string x) => x.Split('|').Select(g =>
        {
            var p = g.Split(':', 2);
            var name = p.Length > 1 ? p[1].Trim() : "";
            var v = name.Split(" = ", 2);
            return (p[0].Split(' ', StringSplitOptions.RemoveEmptyEntries), v[0], v.Length > 1 ? v[1] : "", name.StartsWith('!'));
        }).ToArray();
        double Bytes(DrawingContext d, Frame f, Frame last)
        {
            const double cell = 25;
            double y = 2;
            int tone = 0;
            for (int r = 0; r < f.Lines.Length; r++)
            {
                double x = 1;
                var old = r < last.Lines.Length ? Row(last.Lines[r]).SelectMany(g => g.bytes).ToArray() : Array.Empty<string>();
                int at = 0;
                foreach (var (bytes, name, value, loud) in Row(f.Lines[r]))
                {
                    var color = name == "" ? "Faint" : Tones[tone++ % Tones.Length];
                    var n = T(name.TrimStart('!'), 11.5, "Muted", loud);
                    var v = T(value, 12.5, color, true, true);
                    double w = Math.Max(bytes.Length * cell, Math.Max(n.Width, v.Width) + 8);
                    if (x > 1 && x + w > wide)
                    {
                        x = 1;
                        y += 62;
                    }
                    for (int i = 0; i < bytes.Length; i++, at++)
                    {
                        var b = bytes[i];
                        bool hot = b.StartsWith('!'), changed = at < old.Length && old[at].TrimStart('!') != b.TrimStart('!');
                        var box = new Rect(x + i * cell + .5, y + .5, cell - 3, 23);
                        d?.DrawRoundedRectangle(Pale(B(color), hot || loud ? .32 : .12), new Pen(Pale(B(color), changed ? 1 : hot || loud ? .8 : .28), 1), box, 4, 4);
                        if (d != null)
                        {
                            var t = T(b.TrimStart('!'), 12, "Text", false, true);
                            d.PushOpacity(changed ? from : 1);
                            d.DrawText(t, new(box.X + (box.Width - t.Width) / 2, box.Y + (box.Height - t.Height) / 2));
                            d.Pop();
                        }
                    }
                    d?.DrawText(n, new(x + 1, y + 26));
                    if (value != "")
                        d?.DrawText(v, new(x + 1, y + 41));
                    x += w + 8;
                }
                y += f.Lines[r].Contains(':') ? f.Lines[r].Contains(" = ") ? 64 : 47 : 30;
            }
            return y;
        }

        // object: a name, then "at | name | value", "-> Name" as a value draws an arrow, "<" at the end of a line marks a place. A box ends where the next name begins
        sealed class Box
        {
            public string Name; public List<(string At, string Name, string Value, string To, bool Loud, string Mark)> Rows = new(); public Rect In;
        }
        static List<Box> Boxes(string[] lines)
        {
            var o = new List<Box>();
            foreach (var x in lines)
                if (!x.Contains('|'))
                    o.Add(new()
                    {
                        Name = x.Trim()
                    });
                else
                {
                    var f = x.Split('|').Select(y => y.Trim()).ToArray();
                    var v = f.Length > 2 ? f[2] : "";
                    if (o.Count == 0)
                        o.Add(new()
                        {
                            Name = ""
                        });
                    o[^1].Rows.Add((f[0].TrimStart('!'), f[1], v.StartsWith("->") ? "" : v, v.StartsWith("->") ? v[2..].Trim() : null, f[0].StartsWith('!'), f.Length > 3 ? f[3] : null));
                }
            return o;
        }
        double Objects(DrawingContext d, Frame f, Frame last)
        {
            var all = Boxes(f.Lines);
            var old = Boxes(last.Lines);
            double x = 1, y = 1, line = 0, end = 0;
            foreach (var b in all)
            {
                double a = b.Rows.Select(r => T(r.At, 11.5, "Text", false, true).Width).DefaultIfEmpty(0).Max(), n = b.Rows.Select(r => T(r.Name, 12, "Text", true).Width).DefaultIfEmpty(0).Max(), v = b.Rows.Select(r => T(r.Value, 12, "Text", false, true).Width + (r.To != null ? 16 : 0)).DefaultIfEmpty(0).Max(), m = b.Rows.Select(r => r.Mark == null ? 0 : T(r.Mark, 11.5, "Text", true).Width + 26).DefaultIfEmpty(0).Max();
                double w = Math.Max(a + n + v + 38, T(b.Name, 12.5, "Text", true).Width + 20), h = 26 + b.Rows.Count * Row_ + 4;
                if (x > 1 && x + w + m > wide)
                {
                    x = 1;
                    y += line + 24;
                    line = 0;
                }
                b.In = new Rect(x + .5, y + .5, w, h);
                line = Math.Max(line, h);
                end = Math.Max(end, y + h);
                x += w + m + 44;
                if (d == null)
                    continue;
                var was = old.FirstOrDefault(o => o.Name == b.Name);
                d.DrawRoundedRectangle(B("Surface2"), new Pen(B("Edge"), 1), b.In, 7, 7);
                d.DrawText(T(b.Name, 12.5, "Text", true), new(b.In.X + 9, b.In.Y + 5));
                d.DrawLine(new Pen(B("Line"), 1), new(b.In.X, Math.Round(b.In.Y + 25) + .5), new(b.In.Right, Math.Round(b.In.Y + 25) + .5));
                for (int i = 0; i < b.Rows.Count; i++)
                {
                    var r = b.Rows[i];
                    double ty = b.In.Y + 27 + i * Row_;
                    bool changed = was != null && i < was.Rows.Count && (was.Rows[i].Value != r.Value || was.Rows[i].To != r.To) || was != null && i >= was.Rows.Count;
                    if (r.Loud || changed)
                        d.DrawRectangle(Pale(B("Accent"), r.Loud ? .22 : .3 * (1 - from) + .1), null, new Rect(b.In.X + 1, ty, b.In.Width - 2, Row_));
                    d.DrawText(T(r.At, 11.5, "Faint", false, true), new(b.In.X + 9, ty + 3));
                    d.DrawText(T(r.Name, 12, r.Loud ? "Text" : "Muted", r.Loud), new(b.In.X + 19 + a, ty + 2));
                    d.PushOpacity(changed ? from : 1);
                    if (r.To == null)
                        d.DrawText(T(r.Value, 12, Tone(r.Value), false, true), new(b.In.X + 29 + a + n, ty + 2));
                    else
                        d.DrawEllipse(B("DPointer"), null, new(b.In.Right - 10, ty + Row_ / 2), 3.5, 3.5);
                    d.Pop();
                    if (r.Mark != null)
                    {
                        Arrow(d, B("AccentText"), new(b.In.Right + 22, ty + Row_ / 2), new(b.In.Right + 3, ty + Row_ / 2));
                        d.DrawText(T(r.Mark, 11.5, "AccentText", true), new(b.In.Right + 26, ty + 3));
                    }
                }
            }
            if (d != null)
                foreach (var b in all)
                    for (int i = 0; i < b.Rows.Count; i++)
                        if (b.Rows[i].To is { } to && all.FirstOrDefault(o => o.Name == to) is { } goal)
                        {
                            var s = new Point(b.In.Right - 6, b.In.Y + 27 + i * Row_ + Row_ / 2);
                            // to the side when it stands to the right in the same row, else from above
                            bool side = goal.In.X > b.In.Right;
                            var e = side ? new Point(goal.In.X - 2, goal.In.Y + 13) : new Point(goal.In.X + Math.Min(30, goal.In.Width / 2), goal == b ? goal.In.Y : goal.In.Y - 2);
                            var g = new StreamGeometry();
                            using (var c = g.Open())
                            {
                                c.BeginFigure(s, false, false);
                                if (side)
                                    c.BezierTo(new(s.X + 26, s.Y), new(e.X - 26, e.Y), new(e.X - 5, e.Y), true, false);
                                else
                                    c.BezierTo(new(s.X + 34, s.Y), new(e.X, e.Y - 30), new(e.X, e.Y - 5), true, false);
                            }
                            d.DrawGeometry(null, new Pen(B("DPointer"), 1.5), g);
                            Head(d, B("DPointer"), side ? new(1, 0) : new(0, 1), e);
                        }
            return end + 2;
        }
        static string Tone(string v) => v == "" ? "Muted" : v.StartsWith('"') ? "DText" : Regex.IsMatch(v, @"^-?\d+\.\d+$") ? "DReal" : Regex.IsMatch(v, @"^-?\d+$") ? "DNumber" : v is "yes" or "no" or "true" or "false" ? "DNumber" : "Text";
        static void Head(DrawingContext d, Brush b, Vector way, Point at)
        {
            way.Normalize();
            var over = new Vector(-way.Y, way.X);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(at, true, true);
                c.LineTo(at - way * 7 + over * 3.5, true, false);
                c.LineTo(at - way * 7 - over * 3.5, true, false);
            }
            d.DrawGeometry(b, null, g);
        }
        static void Arrow(DrawingContext d, Brush b, Point s, Point e, bool dashed = false)
        {
            var way = e - s;
            if (way.Length < 1)
                return;
            way.Normalize();
            d.DrawLine(new Pen(b, 1.5) { DashStyle = dashed ? DashStyles.Dash : DashStyles.Solid }, s, e - way * 5);
            Head(d, b, way, e);
        }

        // chain: "game.exe+18AC00 > Player > Health = 100", one line for each chain. "!" points at a place
        double Chain(DrawingContext d, Frame f)
        {
            double y = 1;
            foreach (var l in f.Lines)
            {
                double x = 1;
                var parts = l.Split(" > ");
                for (int i = 0; i < parts.Length; i++)
                {
                    bool loud = parts[i].Trim().StartsWith('!');
                    var p = parts[i].Trim().TrimStart('!').Split(" = ", 2);
                    var n = T(p[0], 12, "Text", loud);
                    var v = p.Length > 1 ? T(p[1], 12, Tone(p[1]), true, true) : null;
                    double w = n.Width + (v?.Width + 8 ?? 0) + 20;
                    if (x > 1 && x + w > wide)
                    {
                        x = 20;
                        y += 38;
                    }
                    if (d != null)
                    {
                        var box = new Rect(x + .5, y + .5, w, 26);
                        d.DrawRoundedRectangle(loud ? Pale(B("Accent"), .22) : B("Surface2"), new Pen(B(loud ? "Accent" : "Edge"), 1), box, 7, 7);
                        d.DrawText(n, new(x + 10, y + 13 - n.Height / 2));
                        if (v != null)
                            d.DrawText(v, new(x + 18 + n.Width, y + 13 - v.Height / 2));
                    }
                    x += w;
                    if (i + 1 < parts.Length)
                    {
                        if (d != null)
                            Arrow(d, B("DPointer"), new(x + 5, y + 13), new(x + 25, y + 13));
                        x += 31;
                    }
                }
                y += 38;
            }
            return y - 8;
        }

        // plot: "Health: 100 100 90 90 70!"; every line of numbers a row of its own, "!" marks a moment
        double Plot(DrawingContext d, Frame f)
        {
            double y = 1;
            foreach (var l in f.Lines)
            {
                var p = l.Split(':', 2);
                var v = p[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (n: double.Parse(x.TrimEnd('!'), CultureInfo.InvariantCulture), loud: x.EndsWith('!'))).ToArray();
                double left = 96, w = Math.Min((wide - left - 34) / Math.Max(1, v.Length), 46), top = v.Max(x => x.n), low = v.Min(x => x.n);
                double Y(double n) => y + 18 + (top == low ? 0 : (top - n) / (top - low)) * 30;
                if (d != null)
                {
                    d.DrawText(T(p[0], 12, "Text", true), new(1, y + 22));
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new(left, Y(v[0].n)), false, false);
                        for (int i = 0; i < v.Length; i++)
                        {
                            c.LineTo(new(left + i * w, Y(v[i].n)), true, false);
                            c.LineTo(new(left + (i + 1) * w, Y(v[i].n)), true, false);
                        }
                    }
                    d.DrawGeometry(null, new Pen(B("DReal"), 2), g);
                    for (int i = 0; i < v.Length; i++)
                    {
                        if (v[i].loud)
                            d.DrawRoundedRectangle(Pale(B("Accent"), .25), null, new Rect(left + i * w + 1, y, w - 2, 52), 4, 4);
                        if (i == 0 || v[i].n != v[i - 1].n)
                            d.DrawText(T(v[i].n.ToString(CultureInfo.InvariantCulture), 11, "Muted", false, true), new(left + i * w + 3, Y(v[i].n) - 16));
                    }
                }
                y += 58;
            }
            return y;
        }

        // draw: on a sheet 100 wide. dot x y name | arrow x y x y name | line x y x y | arc x y r from to name | box x y w h name | text x y words. Its height is what is used of it
        sealed record Mark(string Word, double[] N, string Name, bool Loud);
        static Mark Shape(string line)
        {
            var x = line.Trim();
            bool loud = x.StartsWith('!');
            x = x.TrimStart('!');
            var m = Regex.Match(x, @"^(dot|arrow|dash|line|arc|box|text) ((?:-?[\d.]+ ?)+)(.*)$");
            if (!m.Success)
                return null;
            var n = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            int need = m.Groups[1].Value switch
            {
                "dot" or "text" => 2,
                "arc" => 5,
                _ => 4
            };
            return n.Length != need ? null : new(m.Groups[1].Value, n, m.Groups[3].Value.Trim(), loud);
        }
        double Shapes(DrawingContext d, Frame f, Frame last)
        {
            double k = Math.Min(wide, 520) / 100, end = 0;
            Point P(double x, double y) => new(x * k + 1, y * k + 1);
            for (int i = 0; i < f.Lines.Length; i++)
            {
                var s = Shape(f.Lines[i]);
                var old = i < last.Lines.Length ? Shape(last.Lines[i]) : null;
                // the same thing in the frame before: it moves from there to here
                var n = old != null && old.Word == s.Word && from < 1 ? s.N.Zip(old.N, (a, b) => b + (a - b) * from).ToArray() : s.N;
                var tone = s.Loud ? "AccentText" : s.Word switch
                {
                    "dot" => "DReal",
                    "arrow" or "dash" => "DPointer",
                    "arc" => "Warn",
                    _ => "Muted"
                };
                var t = T(s.Name, 12, s.Word == "text" && !s.Loud ? "Muted" : "Text", s.Loud);
                double bottom = s.Word switch
                {
                    "dot" or "text" => s.N[1] * k + 20,
                    "arc" => (s.N[1] + s.N[2]) * k + 6,
                    "box" => (s.N[1] + s.N[3]) * k + 4,
                    _ => Math.Max(s.N[1], s.N[3]) * k + 18
                };
                end = Math.Max(end, bottom);
                if (d == null)
                    continue;
                var a = P(n[0], n[1]);
                switch (s.Word)
                {
                    case "dot":
                        d.DrawEllipse(B(tone), null, a, s.Loud ? 6.5 : 5, s.Loud ? 6.5 : 5);
                        d.DrawText(t, new(a.X + 9, a.Y - t.Height / 2));
                        break;
                    case "text":
                        d.DrawText(t, a);
                        break;
                    case "line":
                        d.DrawLine(new Pen(B(s.Loud ? "AccentText" : "Edge"), 1.5), a, P(n[2], n[3]));
                        d.DrawText(t, a + (P(n[2], n[3]) - a) / 2 + new Vector(5, 3));
                        break;
                    case "arrow" or "dash":
                        Arrow(d, B(tone), a, P(n[2], n[3]), s.Word == "dash");
                        var way = P(n[2], n[3]) - a;
                        var beside = new Vector(way.Y, -way.X) * (way.Length > 0 ? 1 / way.Length : 0); // the name stands beside the line, never on it
                        if (beside.X < 0 || beside.X == 0 && beside.Y > 0)
                            beside = -beside;
                        d.DrawText(t, a + way / 2 + new Vector(beside.X * 9, beside.Y * 9 - t.Height / 2));
                        break;
                    case "box":
                        var r = new Rect(a, P(n[0] + n[2], n[1] + n[3]));
                        d.DrawRoundedRectangle(Pale(B(s.Loud ? "Accent" : "Muted"), .12), new Pen(B(s.Loud ? "Accent" : "Edge"), 1), r, 5, 5);
                        d.DrawText(t, new(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
                        break;
                    case "arc":
                        Point On(double g) => new(a.X + Math.Cos(g * Math.PI / 180) * n[2] * k, a.Y - Math.Sin(g * Math.PI / 180) * n[2] * k);
                        var path = new StreamGeometry();
                        using (var c = path.Open())
                        {
                            c.BeginFigure(On(n[3]), false, false);
                            c.ArcTo(On(n[4]), new(n[2] * k, n[2] * k), 0, Math.Abs(n[4] - n[3]) > 180, n[4] > n[3] ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
                        }
                        d.DrawGeometry(null, new Pen(B(tone), 1.5), path);
                        var mid = On((n[3] + n[4]) / 2);
                        d.DrawText(t, mid + (mid - a) * .12 + new Vector(-2, -t.Height / 2));
                        break;
                }
            }
            return end + 2;
        }
    }
}
