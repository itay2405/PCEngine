using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCEngine
{
    public partial class MemoryPage : PageBase
    {
        static readonly (string use, string color, string what)[] Uses =
        {
            ("Heap", "DNumber", "Memory the game asked for while running: players, enemies, items, textures. Addresses here change on every start."), ("Static data", "DPointer", "Global variables at fixed places in a module. Paths to values start here."), ("Code", "DCode", "The game's instructions."),
            ("Generated code", "#D98FC4", "Code made while running, by C# for example. It moves between runs."), ("Constants", "DReal", "Text, tables and type information that never change."), ("Stack", "#E09A6C", "A thread's own notes: the functions it is inside and their local values. It changes all the time."), ("Shared", "DText", "Memory shared with other programs or the graphics driver."), ("Read only", "Faint", "Files and data the game only reads.") };
        bool busy; int beat;
        public MemoryPage()
        {
            InitializeComponent();
            Map.Over += r => Tip.Text = r == null ? "Point at a block to see what it is. Click to look at it." : $"{r.Base:X}   {Size(r.Size)}, {r.Rights}.   {r.Module?.Name}   {Uses.First(u => u.use == r.Use).what}";
        }
        static string Size(long n) => n >= 1 << 30 ? $"{n / 1073741824.0:0.0} GB" : n >= 1 << 20 ? $"{n / 1048576.0:0.#} MB" : $"{n / 1024:N0} KB";
        public static Color ColorOf(string use) => Uses.First(u => u.use == use).color is var c && c[0] == '#' ? (Color)ColorConverter.ConvertFromString(c) : Skin.Of(c);
        public override void Shown()
        {
            Map.Clear();
            beat = 0;
            Beat();
        }
        public override void Reset()
        {
            Flag.IsChecked = OnlyNew.IsChecked = false;
            OnlyNew.Visibility = Visibility.Collapsed;
            Flag.IsEnabled = S.Game != null;
            Map.Clear();
            Legend.Children.Clear();
            Lead.Text = S.Game == null ? "Choose a game first." : "";
            beat = 0;
        }
        public override async void Beat()
        {
            if (busy || S.Game == null || beat++ % 10 != 0)
                return;
            busy = true;
            var p = S.Game;
            bool heat = Heat.IsChecked == true, fresh = beat == 1 || beat % (Flag.IsChecked == true ? 40 : 100) == 1;
            try
            {
                if (fresh)
                {
                    var map = await Task.Run(p.Map);
                    if (S.Game != p)
                        return;
                    S.Measured(map);
                    if (Flag.IsChecked == true && S.MemoryMark == null)
                        S.MarkMemory(map);
                    var mark = S.MemoryMark;
                    var fresh_ = mark == null ? null : MapDiff.Beyond(map, mark);
                    var gone = mark == null ? null : MapDiff.Beyond(mark, map);
                    Map.New = fresh_;
                    Map.Show(OnlyNew.IsChecked == true && fresh_ != null ? fresh_ : map);
                    long total = map.Sum(r => r.Size);
                    Lead.Text = mark == null ? $"{Size(total)}, {map.Count:N0} regions" : $"Since the mark: {MapDiff.Size(fresh_.Sum(r => r.Size))} new, {MapDiff.Size(gone.Sum(r => r.Size))} given back";
                    Strip.InvalidateVisual();
                    Legend.Children.Clear();
                    Legend.ToolTip = string.Join("\n", map.GroupBy(r => r.Use).OrderByDescending(g => g.Sum(r => r.Size)).Select(g => $"{g.Key}: {Size(g.Sum(r => r.Size))}"));
                    foreach (var g in map.GroupBy(r => r.Use).OrderByDescending(g => g.Sum(r => r.Size)))
                    {
                        var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Height = 18, ToolTip = Uses.First(u => u.use == g.Key).what };
                        l.Children.Add(new Rectangle { Width = 9, Height = 9, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(ColorOf(g.Key)), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                        l.Children.Add(new TextBlock { Text = g.Key, FontSize = 11.5 });
                        l.Children.Add(new TextBlock { Text = Size(g.Sum(r => r.Size)), FontSize = 11.5, Foreground = Ui.Brush("Faint"), Margin = new Thickness(6, 0, 0, 0) });
                        Legend.Children.Add(l);
                    }
                }
                if (heat)
                {
                    var cells = Map.Cells;
                    await Task.Run(() => MemoryMap.Sample(p, cells));
                }
                else
                    foreach (var c in Map.Cells)
                        c.Heat = 0;
                Map.InvalidateVisual();
            }
            finally { busy = false; }
        }
        void FlagClick(object s, RoutedEventArgs e)
        {
            S.MarkMemory(null);
            bool on = Flag.IsChecked == true;
            OnlyNew.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on)
                OnlyNew.IsChecked = false;
            beat = 0;
            Beat();
        }
        void NewClick(object s, RoutedEventArgs e)
        {
            beat = 0;
            Beat();
        }
        void CellClick(object s, MouseButtonEventArgs e)
        {
            if (Map.At(e.GetPosition(Map)) is { } c)
                S.Go(c.At, this);
        }
    }

    /// <summary>All of a game's memory as blocks, in address order. Blocks light up when what they stand for changes.</summary>
    public class MemoryMap : FrameworkElement
    {
        public class Cell
        {
            public long At, Span; public Region R; public uint Hash; public bool Seen; public double Heat;
        }
        public List<Region> New; public List<Cell> Cells = new(); List<Region> map; int cols, rows; Cell over; const double Step = 13; public event Action<Region> Over;
        public void Clear()
        {
            Cells = new();
            map = null;
            InvalidateVisual();
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i)
        {
            base.OnRenderSizeChanged(i);
            if (map != null)
                Show(map);
        }
        public void Show(List<Region> m)
        {
            map = m;
            cols = (int)(ActualWidth / Step);
            rows = (int)(ActualHeight / Step);
            int n = cols * rows;
            if (n < 10)
                return;
            if (m.Count == 0)
            {
                Cells = new();
                InvalidateVisual();
                return;
            }
            // big regions get more blocks, small ones still get one: sizes run from 4 KB to gigabytes
            var weight = m.Select(r => Math.Pow(r.Size, 0.6)).ToArray();
            var old = Cells.GroupBy(c => c.At).ToDictionary(g => g.Key, g => g.First());
            var use = m.Zip(weight).OrderByDescending(x => x.Second).Take(n / 2).ToHashSet();
            double sum = use.Sum(x => x.Second);
            var l = new List<Cell>();
            int room = n - use.Count;
            foreach (var x in m.Zip(weight))
            {
                if (!use.Contains(x))
                    continue;
                int k = 1 + (int)(room * x.Second / sum);
                k = (int)Math.Min(k, Math.Max(1, x.First.Size >> 12));
                long span = x.First.Size / k & ~0xFFFL;
                for (int i = 0; i < k; i++)
                {
                    long at = x.First.Base + i * span;
                    l.Add(old.TryGetValue(at, out var o) && o.Span == span ? o : new Cell { At = at, Span = span, R = x.First });
                }
            }
            Cells = l;
            InvalidateVisual();
        }
        /// <summary>Reads one page from every block that can change, and warms the blocks whose page did.</summary>
        public static void Sample(Proc p, List<Cell> cells) => Parallel.ForEach(cells, new ParallelOptions { MaxDegreeOfParallelism = 4 }, () => new byte[0x1000], (c, _, b) =>
        {
            c.Heat *= 0.72;
            if (!c.R.Writable)
                return b;
            int n = p.ReadSome(c.At, b, 0x1000);
            if (n == 0)
                return b;
            var h = new HashCode();
            h.AddBytes(b.AsSpan(0, n));
            uint v = (uint)h.ToHashCode();
            if (c.Seen && v != c.Hash)
                c.Heat = 1;
            c.Hash = v;
            c.Seen = true;
            return b;
        }, _ => { });
        static readonly Dictionary<(string, int), Brush> brushes = new(); static MemoryMap() => Skin.Changed += brushes.Clear;
        static Brush Shade(string use, int level)
        {
            if (brushes.TryGetValue((use, level), out var b))
                return b;
            Color c = MemoryPage.ColorOf(use), g = Skin.Of("Bg");
            double k = 0.24 + 0.76 * level / 6;
            b = new SolidColorBrush(Color.FromRgb((byte)(g.R + (c.R - g.R) * k), (byte)(g.G + (c.G - g.G) * k), (byte)(g.B + (c.B - g.B) * k)));
            b.Freeze();
            return brushes[(use, level)] = b;
        }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (cols == 0)
                return;
            var ring = new Pen(Skin.Flat("AccentHover"), 1.4);
            ring.Freeze();
            int k = 0;
            for (int i = 0; i < Cells.Count; i++)
            {
                var c = Cells[i];
                bool fresh = false;
                if (New != null)
                {
                    while (k < New.Count && New[k].Base + New[k].Size <= c.At)
                        k++;
                    fresh = k < New.Count && New[k].Base < c.At + c.Span;
                }
                d.DrawRoundedRectangle(Shade(c.R.Use, (int)Math.Round(c.Heat * 6)), c == over ? new Pen(Skin.Flat("Text"), 1) : fresh ? ring : null, new Rect(i % cols * Step, i / cols * Step, Step - 2, Step - 2), 2, 2);
            }
        }
        public Cell At(Point q)
        {
            int x = (int)(q.X / Step), y = (int)(q.Y / Step), i = y * cols + x;
            return x >= 0 && x < cols && y >= 0 && i < Cells.Count ? Cells[i] : null;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var c = At(e.GetPosition(this));
            if (c == over)
                return;
            over = c;
            Cursor = c == null ? Cursors.Arrow : Cursors.Hand;
            Over?.Invoke(c?.R);
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            over = null;
            Over?.Invoke(null);
            InvalidateVisual();
        }
    }
}
