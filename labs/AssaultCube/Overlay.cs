using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PCEngine;

namespace ACLab
{
    /// <summary>A see-through window that sits on the game and lets every click through. Draws the wallhack and the radar.</summary>
    public class Overlay : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        struct R
        {
            public int L, T, Rr, B;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Pt
        {
            public int X, Y;
        }
        [DllImport("user32")] static extern bool GetClientRect(IntPtr h, out R r); [DllImport("user32")] static extern bool ClientToScreen(IntPtr h, ref Pt p); [DllImport("user32")] static extern IntPtr GetForegroundWindow(); [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
        readonly Cheats cheats; readonly Scene scene; IntPtr me;
        public Overlay(Cheats c)
        {
            cheats = c;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            Width = Height = 10;
            Left = Top = -20000;
            Title = "AssaultCube lab overlay";
            Content = scene = new Scene(c);
            SourceInitialized += (s, e) => { me = new WindowInteropHelper(this).Handle; SetWindowLong(me, -20, GetWindowLong(me, -20) | 0x20 | 0x80 | 0x08000000); }; // clicks go through, not in Alt+Tab, never takes focus
            CompositionTarget.Rendering += Frame;
            Closed += (s, e) => CompositionTarget.Rendering -= Frame;
        }
        void Frame(object s, EventArgs e)
        {
            var m = cheats.Match;
            bool on = cheats.Status == null && m != null && (cheats["Wallhack"].On || cheats["Radar"].On);
            IntPtr game = IntPtr.Zero;
            try
            {
                if (on)
                    game = m.P.Process.MainWindowHandle;
            }
            catch (InvalidOperationException) { }
            var front = GetForegroundWindow();
            on &= game != IntPtr.Zero && !IsIconic(game) && (front == game || front == new WindowInteropHelper(Application.Current.MainWindow).Handle);
            if (!on)
            {
                if (scene.Shown)
                {
                    scene.Shown = false;
                    scene.InvalidateVisual();
                }
                return;
            }
            GetClientRect(game, out var r);
            var p = new Pt();
            ClientToScreen(game, ref p);
            SetWindowPos(me, new IntPtr(-1), p.X, p.Y, r.Rr, r.B, 0x10);
            scene.Shown = true;
            scene.InvalidateVisual();
        }
    }

    /// <summary>The drawing itself, apart from the window so tests can draw it onto a picture of the game.</summary>
    public class Scene : FrameworkElement
    {
        readonly Cheats c; public bool Shown; static readonly Typeface face = new("Segoe UI Semibold"); static readonly Brush seen = B("#F2C14E"), hidden = B("#E8627A"), back = B("#A0100A0C"), ink = B("#F4EEF0"), good = B("#7CCFC0");
        static readonly Pen seenPen = P(seen, 1.6), hiddenPen = P(hidden, 1.6), ring = P(B("#60F4EEF0"), 1), shade = P(B("#B0000000"), 3.4);
        static Brush B(string s)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(s);
            b.Freeze();
            return b;
        }
        static Pen P(Brush b, double w)
        {
            var p = new Pen(b, w);
            p.Freeze();
            return p;
        }
        public Scene(Cheats c) => this.c = c;
        protected override void OnRender(DrawingContext d)
        {
            var m = c.Match;
            if (!Shown || m == null)
                return;
            double w = ActualWidth, h = ActualHeight;
            try
            {
                var me = m.Self;
                if (me == null)
                    return;
                var bots = m.Bots().Where(b => b.Alive).OrderByDescending(b => (b.O - me.O).Length).ToList();
                d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                if (c["Wallhack"].On && m.View() is { } v)
                    foreach (var b in bots)
                        Box(d, m, v, me, b, w, h);
                if (c["Radar"].On)
                    Radar(d, m, me, bots, h);
                d.Pop();
            }
            catch (BadAddress) { }
        }
        void Box(DrawingContext d, Match m, float[] v, Body me, Body b, double w, double h)
        {
            var top = Match.OnScreen(v, b.O with
            {
                Z = b.O.Z + 0.8f
            }, w, h);
            var feet = Match.OnScreen(v, b.O with
            {
                Z = b.O.Z - b.EyeHeight
            }, w, h);
            if (top is not { } t || feet is not { } f)
                return;
            double tall = f.Y - t.Y;
            if (tall < 3)
                return;
            double wide = tall * 0.46;
            var r = new Rect((t.X + f.X) / 2 - wide / 2, t.Y, wide, tall);
            if (r.Right < 0 || r.Left > w || r.Bottom < 0 || r.Top > h)
                return;
            bool see = m.Sees(me.O, b.O);
            d.DrawRectangle(null, shade, r);
            d.DrawRectangle(null, see ? seenPen : hiddenPen, r);
            double part = Math.Clamp(b.HealthNow / 100.0, 0, 1);
            d.DrawRectangle(back, null, new Rect(r.Left - 7, r.Top, 4, r.Height));
            d.DrawRectangle(part > .5 ? good : part > .25 ? seen : hidden, null, new Rect(r.Left - 7, r.Bottom - r.Height * part, 4, r.Height * part));
            var s = Text($"{b.Name}  {(b.O - me.O).Length / 4:0} m", 12, ink);
            d.DrawRoundedRectangle(back, null, new Rect((r.Left + r.Right - s.Width) / 2 - 5, r.Top - s.Height - 5, s.Width + 10, s.Height + 2), 3, 3);
            d.DrawText(s, new Point((r.Left + r.Right - s.Width) / 2, r.Top - s.Height - 4)); // 4 cubes to a metre
        }
        void Radar(DrawingContext d, Match m, Body me, System.Collections.Generic.List<Body> bots, double h)
        {
            const double size = 84, reach = 90;
            var c = new Point(size + 22, h * 0.42);
            d.DrawEllipse(back, ring, c, size, size);
            d.DrawEllipse(null, ring, c, size / 2, size / 2);
            double a = -me.YawNow * Math.PI / 180;
            foreach (var b in bots)
            {
                var q = b.O - me.O;
                double x = (q.X * Math.Cos(a) - q.Y * Math.Sin(a)) / reach * size, y = (q.X * Math.Sin(a) + q.Y * Math.Cos(a)) / reach * size, far = Math.Sqrt(x * x + y * y);
                if (far > size - 6)
                {
                    x *= (size - 6) / far;
                    y *= (size - 6) / far;
                }
                d.DrawEllipse(m.Sees(me.O, b.O) ? seen : hidden, null, new Point(c.X + x, c.Y + y), 4, 4);
            }
            var arrow = new StreamGeometry();
            using (var g = arrow.Open())
            {
                g.BeginFigure(new Point(c.X, c.Y - 7), true, true);
                g.LineTo(new Point(c.X + 5, c.Y + 5), true, false);
                g.LineTo(new Point(c.X, c.Y + 2), true, false);
                g.LineTo(new Point(c.X - 5, c.Y + 5), true, false);
            }
            d.DrawGeometry(ink, null, arrow);
        }
        FormattedText Text(string s, double size, Brush b) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
