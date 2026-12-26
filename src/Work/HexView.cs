using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Raw memory, live: 16 bytes a row with their text (8 when it is narrow), bytes that change light up, and typing writes to the game.</summary>
    public sealed class HexView : Canvas2
    {
        public long Top
        {
            get; private set;
        }
        public long At
        {
            get; private set;
        }
        public long Until
        {
            get; private set;
        }
        public event Action Changed;
        public readonly ScrollBar Bar = new() { Orientation = Orientation.Vertical, Width = 10 }; byte[] now = Array.Empty<byte>(); bool[] good = Array.Empty<bool>(); long[] when = Array.Empty<long>(); long readAt; bool low, moving, text; long bar0;
        static Brush[] heat; static HexView()
        {
            void Mix()
            {
                var c = Skin.Of("Accent");
                heat = Enumerable.Range(0, 9).Select(i => { var b = new SolidColorBrush(Color.FromArgb((byte)(i * 14), c.R, c.G, c.B)); b.Freeze(); return (Brush)b; }).ToArray();
            }
            Mix();
            Skin.Changed += Mix;
        }
        public HexView()
        {
            Bar.Scroll += (s, e) => { if (!moving) { Top = bar0 + ((long)e.NewValue & ~(Per - 1L)); Refresh(); } };
            SizeChanged += (s, e) => Fit();
            Skin.Changed += Fit;
        }
        void Fit()
        {
            int per = Per;
            Per = ActualWidth > 0 && ActualWidth < HexAt + Glyphs.Width * 66.5 ? 8 : 16;
            if (per != Per && Top != 0)
            {
                Top &= ~(Per - 1L);
                if (At >= Top + (Rows - 1) * Per)
                    Top = (At & ~(Per - 1L)) - Math.Min(4, Rows / 3) * Per;
            }
            Refresh();
        }

        public void Show(long at)
        {
            At = Until = at;
            low = false;
            if (at < Top || at >= Top + (Rows - 1) * Per)
                Top = (at & ~(Per - 1L)) - Math.Min(4, Rows / 3) * Per;
            Refresh();
            Changed?.Invoke();
        }
        public void Clear()
        {
            Top = At = Until = 0;
            now = Array.Empty<byte>();
            InvalidateVisual();
        }

        /// <summary>Reads again; draws only when something moved or is still fading.</summary>
        public void Refresh(bool quiet = false)
        {
            if (S.Game == null || Top == 0)
            {
                InvalidateVisual();
                return;
            }
            int n = (Rows + 1) * Per;
            var b = new byte[n];
            var g = new bool[n];
            long t = Environment.TickCount64;
            for (int o = 0; o < n;)
            {
                int page = (int)Math.Min(n - o, 0x1000 - (Top + o & 0xFFF));
                var part = new byte[page];
                int got = S.Game.ReadSome(Top + o, part, page);
                Buffer.BlockCopy(part, 0, b, o, got);
                for (int i = 0; i < got; i++)
                    g[o + i] = true;
                o += page;
            }
            bool same = readAt == Top && now.Length == n, moved = false;
            if (!same)
                when = new long[n];
            else
                for (int i = 0; i < n; i++)
                    if (b[i] != now[i])
                    {
                        when[i] = t;
                        moved = true;
                    }
            now = b;
            good = g;
            readAt = Top;
            if (!quiet || moved || when.Any(w => w != 0 && t - w < 1300))
                InvalidateVisual();
            if (!quiet)
                MoveBar();
        }
        void MoveBar()
        {
            var r = S.Shapes?.Region(Top) ?? S.Shapes?.Region(At);
            if (r == null)
            {
                Bar.Visibility = Visibility.Hidden;
                return;
            }
            moving = true;
            Bar.Visibility = Visibility.Visible;
            bar0 = r.Base & ~(Per - 1L);
            Bar.Maximum = Math.Max(1, r.Size - Rows * Per);
            Bar.ViewportSize = Rows * Per;
            Bar.LargeChange = Rows * Per;
            Bar.SmallChange = Per;
            Bar.Value = Math.Clamp(Top - bar0, 0, Bar.Maximum);
            moving = false;
        }

        double HexAt => Glyphs.Width * 14 + 10; double CharAt => HexAt + Glyphs.Width * (Per * 3 + 2.5 - (Per == 8 ? 1 : 0)); int Per = 16;
        double ByteX(int c) => HexAt + (c * 3 + (c >= 8 ? 1 : 0)) * Glyphs.Width;
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            if (S.Game == null || Top == 0 || now.Length == 0)
                return;
            float dpi = Dpi;
            long t = Environment.TickCount64, a = Math.Min(At, Until), z = Math.Max(At, Until);
            var faint = B("Faint");
            var pen = new Pen(B("Text"), 1);
            pen.Freeze();
            for (int r = 0; r * Per + Per <= now.Length; r++)
            {
                double y = r * Glyphs.Row;
                if (y > ActualHeight)
                    break;
                long row = Top + r * Per;
                Glyphs.Draw(d, row.ToString("X12").TrimStart('0').PadLeft(12), 6, y, row <= At && At < row + Per ? B("Text") : faint, dpi);
                var line = new StringBuilder();
                for (int c = 0; c < Per; c++)
                {
                    int i = r * Per + c;
                    double x = ByteX(c);
                    long at = row + c;
                    if (when[i] != 0 && t - when[i] < 1300)
                    {
                        int h = (int)(8 - (t - when[i]) * 8 / 1300);
                        d.DrawRectangle(heat[h], null, new Rect(x - 3, y, Glyphs.Width * 2 + 6, Glyphs.Row));
                    }
                    if (at >= a && at <= z)
                    {
                        d.DrawRectangle(Pick, null, new Rect(x - 3, y, Glyphs.Width * 2 + 6 + (at < z && c < Per - 1 ? Glyphs.Width - 5 : 0), Glyphs.Row));
                        d.DrawRectangle(Pick, null, new Rect(CharAt + c * Glyphs.Width, y, Glyphs.Width, Glyphs.Row));
                    }
                    var v = now[i];
                    Glyphs.Draw(d, good[i] ? v.ToString("X2") : "??", x, y, !good[i] || v == 0 ? B("DEmpty") : v is >= 0x20 and < 0x7F ? B("DText") : v == 0xFF ? B("Faint") : B("DNumber"), dpi);
                    if (at == At && IsKeyboardFocused)
                    {
                        double cx = text ? CharAt + c * Glyphs.Width : x + (low ? Glyphs.Width : 0);
                        d.DrawLine(pen, new Point(cx, y + Glyphs.Row - 2.5), new Point(cx + Glyphs.Width, y + Glyphs.Row - 2.5));
                    }
                    line.Append(!good[i] ? ' ' : v is >= 0x20 and < 0x7F ? (char)v : '\u00B7');
                }
                Glyphs.Draw(d, line.ToString(), CharAt, y, B("Muted"), dpi, false, ActualWidth);
            }
        }

        long HitTest(Point p, out bool chars)
        {
            int r = Math.Max(0, (int)(p.Y / Glyphs.Row));
            chars = p.X >= CharAt - 4;
            int c = chars ? (int)((p.X - CharAt) / Glyphs.Width) : Enumerable.Range(0, Per).Reverse().FirstOrDefault(k => p.X >= ByteX(k) - Glyphs.Width / 2);
            return Top + r * Per + Math.Clamp(c, 0, Per - 1);
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (S.Game == null || Top == 0)
                return;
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
            long at = HitTest(e.GetPosition(this), out text);
            if (e.ChangedButton == MouseButton.Right && at >= Math.Min(At, Until) && at <= Math.Max(At, Until))
                return;
            if (e.ClickCount == 2)
            {
                FollowPointer(at);
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Shift)
                Until = at;
            else
            {
                At = Until = at;
                if (e.ChangedButton == MouseButton.Left)
                    CaptureMouse();
            }
            low = false;
            S.Point(At, this);
            InvalidateVisual();
            Changed?.Invoke();
        }
        public void FollowPointer(long at)
        {
            at &= -S.Game.PtrSize;
            try
            {
                long v = S.Game.ReadPtr(at);
                if (S.Shapes.Region(v) != null)
                    S.Go(v);
                else
                    MainWindow.Now.Say("There's no pointer here.");
            }
            catch (BadAddress) { }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured)
                return;
            long at = HitTest(e.GetPosition(this), out _);
            if (at != Until)
            {
                Until = at;
                InvalidateVisual();
                Changed?.Invoke();
            }
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            Scroll(-e.Delta / 40);
            e.Handled = true;
        }
        public void Scroll(int rows)
        {
            if (Top == 0)
                return;
            Top = Math.Max(0, Top + rows * (long)Per);
            Refresh();
        }

        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (S.Game == null || At == 0 || e.Text.Length != 1 || e.Text[0] < ' ')
                return;
            char c = e.Text[0];
            try
            {
                if (text)
                {
                    S.Put(At, Encoding.Latin1.GetBytes(e.Text));
                    Step(1);
                }
                else if (Uri.IsHexDigit(c))
                {
                    int n = Convert.ToInt32(e.Text, 16);
                    byte v = S.Game.U8(At);
                    S.Put(At, new[] { (byte)(low ? v & 0xF0 | n : v & 0x0F | n << 4) });
                    if (low)
                        Step(1);
                    else
                    {
                        low = true;
                        Refresh();
                    }
                }
                else
                    return;
            }
            catch (BadAddress x) { MainWindow.Now.Say(x.Message); }
            e.Handled = true;
        }
        void Step(long by)
        {
            At = Until = Math.Max(0, At + by);
            low = false;
            if (At < Top)
                Top -= ((Top - At + Per - 1) / Per) * Per;
            if (At >= Top + (Rows - 1) * Per)
                Top += ((At - Top) / Per - Rows + 2) * Per;
            S.Point(At, this);
            Refresh();
            Changed?.Invoke();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (S.Game == null || At == 0)
                return;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.C)
                {
                    Copy();
                    e.Handled = true;
                }
                else if (e.Key == Key.V)
                {
                    Paste();
                    e.Handled = true;
                }
                return;
            }
            bool shift = Keyboard.Modifiers == ModifierKeys.Shift;
            int by = e.Key switch
            {
                Key.Left => -1,
                Key.Right => 1,
                Key.Up => -Per,
                Key.Down => Per,
                Key.PageUp => -(Rows - 2) * Per,
                Key.PageDown => (Rows - 2) * Per,
                _ => 0
            };
            if (by != 0)
            {
                if (shift)
                {
                    Until += by;
                    InvalidateVisual();
                    Changed?.Invoke();
                }
                else
                    Step(by);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                FollowPointer(At);
                e.Handled = true;
            }
        }
        public byte[] Marked()
        {
            long a = Math.Min(At, Until);
            int n = (int)Math.Min(Math.Abs(Until - At) + 1, 1 << 20);
            var b = new byte[n];
            int got = S.Game.ReadSome(a, b, n);
            return b[..got];
        }
        public void Copy() => Clipboard.SetText(string.Join(" ", Marked().Select(b => b.ToString("X2"))));
        public void Paste()
        {
            var b = Values.Parse(Kind.Bytes, Clipboard.GetText());
            if (b == null || b.Length == 0)
            {
                MainWindow.Now.Say("The clipboard doesn't hold bytes like 90 90 C3.");
                return;
            }
            try
            {
                S.Put(Math.Min(At, Until), b);
                Refresh();
            }
            catch (BadAddress e) { MainWindow.Now.Say(e.Message); }
        }
    }
}
