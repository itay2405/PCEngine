using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>Rest the mouse on a name in the code and see what is there without going: the first lines of a function, a text, or a value. The wheel shows more.</summary>
    public sealed class Peek
    {
        sealed class Page : Canvas2
        {
            public List<List<(string t, Brush b)>> Lines = new(); protected override Size MeasureOverride(Size s) => new(Math.Min(620, Lines.Select(l => l.Sum(x => x.t.Length)).DefaultIfEmpty(0).Max() * Glyphs.Width + 2), Lines.Count * Glyphs.Row);
            protected override void OnRender(DrawingContext d)
            {
                for (int i = 0; i < Lines.Count; i++)
                {
                    double x = 0;
                    foreach (var (t, b) in Lines[i])
                        x = Glyphs.Draw(d, t, x, i * Glyphs.Row, b, Dpi, false, ActualWidth);
                }
            }
        }
        static Session S => MainWindow.Now.Session; static Brush B(string k) => Skin.Flat(k);
        readonly FrameworkElement on; readonly Page page = new(); readonly TextBlock head = Bits.Label("Text", 12), more = Bits.Label("Faint", 11); readonly Popup pop; readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(380) }; long at; int lines; Rect by; readonly Border inside;
        public bool Open => inside != null ? inside.Visibility == Visibility.Visible : pop.IsOpen; internal long Of => at; internal string Said => head.Text + " " + string.Join("\n", page.Lines.Select(l => string.Concat(l.Select(x => x.t))));
        public Peek(FrameworkElement on, Border inside = null) // inside: shown in this frame, and only when told, not beside the mouse
        {
            this.on = on;
            this.inside = inside;
            head.FontWeight = FontWeights.SemiBold;
            head.Margin = new Thickness(0, 0, 0, 4);
            more.Margin = new Thickness(0, 4, 0, 0);
            page.Focusable = false;
            if (inside != null)
            {
                inside.Child = new StackPanel { Children = { head, page, more } };
                Close();
                return;
            }
            var box = new Border { Child = new StackPanel { Children = { head, page, more } }, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 8, 11, 8), Background = Ui.Brush("Raised"), BorderBrush = Ui.Brush("Edge") };
            pop = new Popup { Child = box, PlacementTarget = on, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = true, Focusable = false, IsHitTestVisible = false };
            wait.Tick += (s, e) => { wait.Stop(); Show(); };
            on.MouseLeave += (s, e) => Close();
            on.PreviewMouseDown += (s, e) => Close();
            on.PreviewKeyDown += (s, e) => Close();
            on.IsVisibleChanged += (s, e) => Close();
        }
        /// <summary>The mouse is on something that leads to an address, or on nothing (0).</summary>
        public void Over(long to, Rect place)
        {
            if (to == at && to != 0)
                return;
            Close();
            if (to == 0 || !Prefs.Now.Peek)
                return;
            at = to;
            by = place;
            lines = 12;
            wait.Start();
        }
        public void Close()
        {
            wait.Stop();
            at = 0;
            if (inside != null)
                inside.Visibility = Visibility.Collapsed;
            else
                pop.IsOpen = false;
        }
        /// <summary>For one inside a frame: so many lines of what is at an address, or nothing for 0.</summary>
        public void Put(long to, int n)
        {
            at = to;
            lines = n;
            if (to == 0 || S.Game == null || !Fill())
                Close();
            else
                inside.Visibility = Visibility.Visible;
        }
        /// <summary>Shows more or fewer lines. False when there is nothing to show more of.</summary>
        public bool Wheel(int delta)
        {
            if (!pop.IsOpen || page.Lines.Count < 2)
                return false;
            lines = Math.Clamp(lines + (delta < 0 ? 4 : -4), 4, 44);
            Fill();
            return true;
        }
        internal void Now(long to, Rect place)
        {
            Over(to, place);
            wait.Stop();
            Show();
        }
        void Show()
        {
            if (S.Game == null || at == 0 || !Fill())
            {
                Close();
                return;
            }
            pop.PlacementRectangle = new Rect(by.X, by.Y, Math.Max(1, by.Width), by.Height + 4);
            pop.IsOpen = true;
        }
        bool Fill()
        {
            var a = S.Study(at);
            var l = new List<List<(string, Brush)>>();
            string name = S.InFunction(at) ?? S.Short(at), tail = "";
            if (a?.StringAt(at) is { } s)
            {
                name = s.Wide ? "Text, two bytes a letter" : "Text";
                foreach (var part in s.Text.Replace("\r", "").Split('\n').SelectMany(t => t.Length == 0 ? new[] { "" } : t.Chunk(80).Select(c => new string(c))).Take(lines))
                    l.Add(new() { (part, B("DText")) });
            }
            else if (S.Shapes.Region(at)?.Code == true)
            {
                var f = a?.Function(at) ?? default;
                long end = f.start != 0 ? f.end : long.MaxValue;
                foreach (var i in Code.Decode(S.Game, at, lines))
                {
                    if ((long)i.IP >= end)
                        break;
                    if (!S.Game.TryRead((long)i.IP, i.Length, out var raw))
                        break;
                    var row = CodeView.Words(i, raw);
                    if (CodeView.Remark(i, (long)i.IP) is (string note, var tone))
                    {
                        row = row.ToList();
                        row.Add(("   " + (note.Length > 48 ? note[..47] + "\u2026" : note), tone));
                    }
                    l.Add(row);
                }
                int uses = S.Studies.Sum(x => x.CountTo(at));
                tail = (f.start == at ? $"{f.end - f.start:N0} bytes, " : "") + (uses == 1 ? "used once" : $"used {uses:N0} times") + (end - at > 0 && l.Count == lines && inside == null ? ".  Wheel for more, double-click to go there" : "");
            }
            else
            {
                if (!S.Game.TryRead(at, 16, out var b))
                    return false;
                if (S.Shapes.ObjectName(at) is { } o)
                    name += "   " + o;
                l.Add(new() { (string.Join(" ", b.Select(x => x.ToString("X2"))), B("Muted")) });
                void V(string t, Kind k, string tone) => l.Add(new() { ((t + "              ")[..14], B("Faint")), (Values.Show(k, b), B(tone)) });
                V("whole number", Kind.Int32, "DNumber");
                V("float", Kind.Float, "DReal");
                V("double", Kind.Double, "DReal");
                long to = S.Game.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
                if (S.Shapes.Region(to) != null)
                    l.Add(new() { ("points to      "[..14], B("Faint")), (S.Shapes.ObjectName(to) ?? S.InFunction(to) ?? S.Short(to), B("DPointer")) });
            }
            if (l.Count == 0)
                return false;
            head.Text = name;
            more.Text = tail;
            more.Visibility = tail == "" ? Visibility.Collapsed : Visibility.Visible;
            page.Lines = l;
            page.InvalidateMeasure();
            page.InvalidateVisual();
            return true;
        }
    }

    /// <summary>The whole module as one strip: where named functions, unnamed ones, and data are, and where you are. Click to go there.</summary>
    public sealed class Band : Canvas2
    {
        Analysis of; int[] kinds; int width, stamp = -1; double mouse = -1; static int version; static readonly string[] Tones = { "Bg", "Edge", "DNumber", "DCode", "Accent", "DText", "Faint" }; public static readonly (string tone, string name)[] Legend = { ("Accent", "named by you"), ("DCode", "named by the game"), ("DNumber", "functions without a name"), ("Edge", "library code"), ("DText", "texts"), ("Faint", "data") };
        public Band()
        {
            Height = 15;
            Focusable = false;
            Cursor = Cursors.Hand;
            System.Windows.Automation.AutomationProperties.SetName(this, "The whole program");
            S.NamesChanged += () => { version++; InvalidateVisual(); };
            S.Studied += a => { version++; InvalidateVisual(); };
            MouseLeave += (s, e) => { mouse = -1; InvalidateVisual(); ToolTip = null; };
        }
        /// <summary>The module the cursor is in.</summary>
        public void Show(long at)
        {
            var a = S.Study(at);
            if (a != null && a != of)
            {
                of = a;
                stamp = -1;
            }
            InvalidateVisual();
        }
        public void Clear()
        {
            of = null;
            kinds = null;
            InvalidateVisual();
        }
        internal IEnumerable<int> Kinds => kinds ?? Array.Empty<int>();
        long At(double x) => of.Base + (long)(Math.Clamp(x / Math.Max(1, ActualWidth), 0, .9999) * of.Image.Length); double X(long at) => (at - of.Base) / (double)of.Image.Length * ActualWidth;
        void Read()
        {
            int w = (int)ActualWidth;
            kinds = new int[w];
            width = w;
            stamp = version;
            double per = of.Image.Length / (double)w;
            foreach (var s in of.Sections)
                for (int x = (int)(s.at / per); x <= (s.at + s.size - 1) / per && x < w; x++)
                    kinds[x] = s.code ? 1 : 6;
            foreach (var t in of.Strings)
                kinds[Math.Min(w - 1, (int)(t.At / per))] = 5;
            for (int i = 0; i < of.Starts.Length; i++)
            {
                long at = of.Base + of.Starts[i];
                int k = S.NamedByYou(at) ? 4 : of.IsLibrary(at) ? 1 : S.Named(at) != null ? 3 : 2;
                for (int x = (int)(of.Starts[i] / per), e = Math.Min(w - 1, (int)((of.Ends[i] - 1) / per)); x <= e; x++)
                    if (kinds[x] < k || kinds[x] > 4)
                        kinds[x] = k;
            }
        }
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            if (S.Game == null || of == null || ActualWidth < 20)
                return;
            if (stamp != version || width != (int)ActualWidth)
                Read();
            for (int x = 0; x < width;)
            {
                int e = x;
                while (e < width && kinds[e] == kinds[x])
                    e++;
                if (kinds[x] > 0)
                {
                    d.PushOpacity(kinds[x] == 4 ? 1 : .62);
                    d.DrawRectangle(B(Tones[kinds[x]]), null, new Rect(x, 3, e - x, ActualHeight - 6));
                    d.Pop();
                }
                x = e;
            }
            if (S.Debugger?.Points is { } stops)
                foreach (var p in stops.Where(p => of.Holds(p.At)))
                    d.DrawEllipse(B("Accent"), null, new Point(X(p.At), ActualHeight / 2), 2.5, 2.5);
            if (of.Holds(S.Cursor))
            {
                double x = Math.Round(X(S.Cursor));
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x - 4, 0), true, true);
                    c.LineTo(new Point(x + 4, 0), false, false);
                    c.LineTo(new Point(x, 5), false, false);
                }
                d.DrawGeometry(B("Text"), null, g);
                d.DrawRectangle(B("Text"), null, new Rect(x - .5, 3, 1, ActualHeight - 3));
            }
            if (mouse >= 0)
                d.DrawRectangle(B("Muted"), null, new Rect(mouse, 0, 1, ActualHeight));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (of == null)
                return;
            mouse = e.GetPosition(this).X;
            long at = At(mouse);
            ToolTip = (S.InFunction(at) ?? (of.StringAt(at)?.Text is { } t ? "\"" + t + "\"" : of.Sections.FirstOrDefault(s => at - of.Base >= s.at && at - of.Base < s.at + s.size).name ?? "between sections")) + "\n\n" + string.Join(", ", Legend.Select(l => l.name)) + " each have a colour of their own here.";
            if (e.LeftButton == MouseButtonState.Pressed)
                Jump(at);
            InvalidateVisual();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (of != null && e.ChangedButton == MouseButton.Left)
                Jump(At(e.GetPosition(this).X));
            e.Handled = true;
        }
        void Jump(long at)
        {
            var f = of.Function(at);
            S.Go(f.start != 0 ? f.start : at);
        }
    }
}
