using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>One structure on screen: the object itself, or one opened under a field that leads to it. Others: the same place in the objects it is compared with.</summary>
    public sealed class Block
    {
        public long At; public int Length; public SlotItem Owner; public long[] Others = Array.Empty<long>(); public List<SlotItem> Rows = new(); public int Level => Owner == null ? 0 : Owner.Block.Level + 1;
    }

    public class SlotItem : Row
    {
        public sealed class Cell
        {
            public string Text
            {
                get; set;
            }
            public Brush Back
            {
                get; set;
            }
        }
        readonly Session s; Slot x; string value; DateTime changed; bool open; IReadOnlyList<Cell> cells = Array.Empty<Cell>();
        static Brush Hot => Skin.Flat("Hot"); static Brush Warm => Skin.Flat("Warm"); static Brush Other => Skin.Flat("Mark");
        public SlotItem(Session s, Block b, Slot x)
        {
            this.s = s;
            Block = b;
            this.x = x;
            value = x.Value;
        }
        public readonly Block Block; public Block Child; public Slot Slot => x; public long At => Block.At + x.Offset;
        public string Off => x.Offset.ToString("X"); public Thickness Indent => new(Block.Level * 14, 0, 0, 0);
        /// <summary>The game's own names stay; everything else can be named.</summary>
        public bool Nameable => x.Look != Look.Class && (x.Type == null || x.Yours); public bool NameFixed => !Nameable;
        public string Name
        {
            get => x.Name ?? ""; set
            {
                if (value.Trim() == Name || !Nameable)
                    return;
                bool gone = value.Trim() == "" && x.Of == null;
                Describe(gone ? null : new Named { Name = value.Trim(), Kind = x.Kind, Length = x.Kind is Kind.Text or Kind.Bytes ? x.Size : 0, Target = x.Of });
                x.Name = value.Trim() == "" ? null : value.Trim();
                x.Yours = !gone;
                Tell(nameof(Name));
            }
        }
        public string TypeName => x.Of ?? x.Type ?? (x.Look == Look.Empty ? "" : x.Look == Look.Object ? "Object" : x.Look == Look.Class ? "Class" : x.Look == Look.Code ? "Function" : x.Kind == Kind.Int32 ? "Whole number" : Values.Name(x.Kind));
        /// <summary>Saves what this field is, for every object of its kind.</summary>
        public void Describe(Named n)
        {
            var had = s.Shapes.ObjectName(Block.At);
            var cls = s.NameField(Block.At, x.Offset, n);
            if (had == null && cls != null && Block.Owner is { Nameable: true, Slot.Kind: Kind.Pointer } o)
                o.Describe(new Named { Name = o.Name, Kind = Kind.Pointer, Target = cls }); // so it is found again through the pointer
        }
        public Brush Tone => Ui.Of(x.Look); public bool Fixed => x.Look is Look.Class or Look.Object or Look.Code or Look.Pointer || x.Look == Look.Text && x.Kind == Kind.Pointer;
        public bool CanOpen => x.Target != 0 && x.Look is Look.Object or Look.Pointer; public Visibility Opens => CanOpen ? Visibility.Visible : Visibility.Hidden; public bool IsOpen
        {
            get => open; set
            {
                open = value;
                Tell(nameof(IsOpen));
            }
        }
        public Brush Glow
        {
            get
            {
                var t = (DateTime.UtcNow - changed).TotalSeconds;
                return t < 0.6 ? Hot : t < 2.5 ? Warm : Brushes.Transparent;
            }
        }
        public string Value
        {
            get => value; set
            {
                if (x.Field != null)
                {
                    if (s.Spell(At, x.Field, Bare(value)) is { } bad)
                    {
                        s.Say(bad);
                        Tell(nameof(Value));
                    }
                    return;
                }
                var v = x.Kind == Kind.Text ? value.Trim('"') : s.Shapes.Typed(x.Names, value, x.Size);
                if (!s.Write(At, x.Kind, v, x.Size, out _))
                    Tell(nameof(Value));
            }
        }
        internal static string Bare(string t) => t.Length > 1 && t[0] == '"' && t[^1] == '"' ? t[1..^1] : t;
        public IReadOnlyList<Cell> Cells
        {
            get => cells; private set => Set(ref cells, value);
        }
        public bool Differs
        {
            get; private set;
        } /// <summary>The others agree with each other, and this one stands alone.</summary>
        public bool Alone
        {
            get; private set;
        }
        public void Update(Slot n)
        {
            if (n.Value != value)
                changed = DateTime.UtcNow;
            bool shape = n.Look != x.Look || n.Target != x.Target || n.Name != x.Name || n.Of != x.Of;
            x = n;
            Set(ref value, n.Value, nameof(Value));
            if (shape)
                foreach (var k in new[] { "Name", "NameFixed", "TypeName", "Tone", "Fixed", "Opens" })
                    Tell(k);
            Tell(nameof(Glow));
        }
        /// <summary>What the compared objects hold here. Pointers count as the same when both lead to the same kind of thing.</summary>
        public void Against(byte[][] raw, long[] at)
        {
            if (raw.Length == 0)
            {
                if (cells.Count > 0)
                    Cells = Array.Empty<Cell>();
                Differs = Alone = false;
                return;
            }
            var o = new List<Cell>(raw.Length);
            bool any = false, all = true;
            string first = null;
            bool agree = true;
            for (int i = 0; i < raw.Length; i++)
            {
                var b = raw[i];
                string t = "gone";
                if (b != null && x.Field != null)
                    t = s.Shapes.Said(at[i] + x.Offset, x.Field) ?? "?";
                else if (b != null && x.Offset + x.Size <= b.Length)
                {
                    var p = b.AsSpan(x.Offset, x.Size);
                    t = x.Inside ? "" : x.Kind == Kind.Pointer ? Lead(p.Length == 8 ? BitConverter.ToInt64(p) : BitConverter.ToUInt32(p)) : x.Kind == Kind.Text ? "\"" + Values.Show(Kind.Text, p) + "\"" : Values.Show(x.Kind, p);
                }
                string mine = x.Inside ? "" : x.Kind == Kind.Pointer ? Lead(x.Raw.Length == 8 ? BitConverter.ToInt64(x.Raw, 0) : BitConverter.ToUInt32(x.Raw, 0)) : value;
                bool d = t != mine;
                any |= d;
                all &= d;
                if (first == null)
                    first = t;
                else
                    agree &= t == first;
                o.Add(new Cell { Text = t, Back = d ? Other : Brushes.Transparent });
            }
            Differs = any;
            Alone = all && agree;
            if (cells.Count != o.Count || !cells.Zip(o).All(q => q.First.Text == q.Second.Text && q.First.Back == q.Second.Back))
                Cells = o;
        }
        string Lead(long v) => v == 0 ? "null" : s.Shapes.Rtti(v) ?? s.Shapes.ObjectName(v) ?? s.Shapes.Place(v) ?? v.ToString("X");
    }

    public partial class InspectPage : PageBase
    {
        readonly ObservableCollection<SlotItem> rows = new(); readonly Stack<long> back = new(); readonly List<long> others = new(); Block root; int beat, length = 0x200; Func<SlotItem, bool> only; string onlyText;
        public InspectPage()
        {
            InitializeComponent();
            SizeChanged += (s, e) => { WhyText.Visibility = ActualWidth > 480 ? Visibility.Visible : Visibility.Collapsed; Where.Visibility = ActualWidth > 420 ? Visibility.Visible : Visibility.Collapsed; };
            Slots.ItemsSource = rows;
            Map.Picked += a => Open(a);
        }
        public long At => root?.At ?? 0; bool following; void LinkClick(object s, RoutedEventArgs e) => Linked = Link.IsChecked == true;
        public override bool Shows(long a) => S.Shapes?.Region(a) is { Code: false };
        /// <summary>The object around the cursor: selects the field when it's already open, opens it otherwise.</summary>
        public override void Follow(long a, bool jump)
        {
            if (!Shows(a))
                return;
            following = true;
            try
            {
                if (Word.Text != "" && a >= At && a < At + root.Length)
                    Word.Text = "";
                if (rows.LastOrDefault(r => a >= r.At && a < r.At + r.Slot.Size) is { } r)
                {
                    if (Slots.SelectedItem != r)
                    {
                        Slots.SelectedItem = r;
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (Slots.SelectedItem == r) Slots.ScrollIntoView(r); }); // after what opening the object still has to scroll
                    }
                }
                else
                    OpenAround(a);
            }
            finally { following = false; }
        }

        public void Open(long a, bool remember = true)
        {
            if (S.Game == null)
                return;
            if (S.Shapes.Region(a) == null)
            {
                S.Say($"There's no readable memory at {a:X}.");
                return;
            }
            if (remember && At != 0 && At != a)
                back.Push(At);
            if (At != a)
            {
                others.Clear();
                only = null;
                Word.Text = "";
            }
            root = new Block { At = a };
            Load();
            Slots.SelectedIndex = -1;
            if (rows.Count > 0)
                Slots.ScrollIntoView(rows[0]);
        }
        /// <summary>Opens the object a value sits in, when that can be told, and selects the value.</summary>
        public void OpenAround(long a)
        {
            if (S.Shapes.Engine is { } en)
                a = en.Home(a);
            long start = a;
            int step = S.Game.PtrSize;
            for (long q = a & ~(step - 1L); q > a - 0x1000; q -= step)
                if (S.Shapes.ObjectName(q) != null)
                {
                    if (S.Shapes.SizeOf(q) is var z && (z == 0 || z > a - q))
                        start = q;
                    break;
                }
            if (start == a && S.Shapes.ObjectName(a) == null)
                start = a & ~0xFL;
            length = Math.Max(0x200, (int)(a - start) + 0x80);
            Open(start);
            var row = rows.LastOrDefault(r => r.At <= a);
            if (row != null)
            {
                Slots.SelectedItem = row;
                Slots.UpdateLayout();
                Slots.ScrollIntoView(row);
            }
        }

        void Load()
        {
            root.Length = S.Shapes.SizeOf(At) is var z and not 0 ? z : length;
            Fill(root);
            Flat();
            Heads();
            Empty.Visibility = Visibility.Collapsed;
            Cols.Visibility = Visibility.Visible;
            Word.Visibility = root.Rows.Count(r => r.Name != "") > 12 ? Visibility.Visible : Visibility.Collapsed;
            ViewChanged(null, null);
            Buttons();
            Read();
        }
        /// <summary>Shows only fields with this in their name or type; what was opened below them stays.</summary>
        void WordChanged(object s, TextChangedEventArgs e)
        {
            if (root == null)
                return;
            Flat();
            Read();
            if (Slots.SelectedItem != null)
                Slots.ScrollIntoView(Slots.SelectedItem);
        }
        void Heads()
        {
            Title.Text = S.Shapes.ObjectName(At) ?? "Memory";
            kind = S.Shapes.Engine?.ClassAt(At) ?? 0;
            Lost(false);
            Where.Text = $"{At:X}   {S.Shapes.Place(At) ?? S.Shapes.Use(At)}{(onlyText != null && only != null ? "   " + onlyText : "")}";
            Where.ToolTip = Where.Text;
            Others.ItemsSource = others.Select(a => a.ToString("X")).ToList();
            Tail();
        }
        long tail; /* .NET moves its objects when it tidies up: a fixed place that always holds where this one is, 0 when nothing moves here */
        async void Tail()
        {
            tail = 0;
            if (S.Shapes.Engine is not NetView e || kind == 0)
                return;
            long at = At;
            long slot = await System.Threading.Tasks.Task.Run(() => { try { return e.Follow(at); } catch (Exception x) when (x is BadAddress or InvalidOperationException or TimeoutException or System.IO.IOException) { return 0; } });
            if (At == at && S.Shapes?.Engine == e)
                tail = slot;
        }
        /// <summary>Goes along when the object was moved; what is open, marked and filtered stays.</summary>
        void Along()
        {
            if (tail == 0 || !S.Game.TryRead(tail, S.Game.PtrSize, out var b))
                return;
            long now = S.Game.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
            if (now <= 0x10000 || now == At)
                return;
            int? off = Sel?.Block == root ? Sel.Slot.Offset : null;
            root.At = now;
            Load();
            if (off != null)
                Slots.SelectedItem = rows.FirstOrDefault(r => r.Block == root && r.Slot.Offset == off);
        }
        /// <summary>Reads a block's fields anew, keeping open what was open.</summary>
        void Fill(Block b)
        {
            var was = b.Rows.Where(r => r.Child != null).ToDictionary(r => r.Slot.Offset, r => r.Child);
            b.Rows = S.Shapes.Read(b.At, b.Length).Select(x => new SlotItem(S, b, x)).ToList();
            foreach (var r in b.Rows)
                if (was.TryGetValue(r.Slot.Offset, out var c) && r.CanOpen)
                    Grow(r);
        }
        void Grow(SlotItem r)
        {
            long a = r.Slot.Inside ? r.Slot.Target : S.Shapes.Engine?.Home(r.Slot.Target) ?? r.Slot.Target;
            r.Child = new Block { At = a, Owner = r, Length = r.Slot.Inside ? r.Slot.Size : S.Shapes.SizeOf(a) is var z and not 0 ? z : 0x100 };
            Fill(r.Child);
            r.IsOpen = true;
        }
        void Flat()
        {
            var sel = Sel;
            var o = new List<SlotItem>();
            var word = Word.Text.Trim();
            bool Fits(SlotItem r) => word == "" || r.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || r.Slot.Type?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
            void Add(Block b)
            {
                foreach (var r in b.Rows)
                {
                    if (r.Child != null || (only == null || only(r)) && Fits(r))
                        o.Add(r);
                    if (r.Child != null)
                        Add(r.Child);
                }
            }
            if (root != null)
                Add(root);
            if (!o.SequenceEqual(rows))
            {
                rows.Clear();
                foreach (var r in o)
                    rows.Add(r);
            }
            if (sel != null)
            {
                following = true;
                Slots.SelectedItem = rows.FirstOrDefault(r => r == sel) ?? rows.FirstOrDefault(r => r.At == sel.At && r.Block.Level == sel.Block.Level);
                following = false;
            }
        }
        /// <summary>Opens or closes the structure a field leads to, in place.</summary>
        public void Toggle(SlotItem r)
        {
            if (r.Child != null)
            {
                int i = rows.IndexOf(r) + 1;
                while (i > 0 && i < rows.Count && rows[i].Block.Level > r.Block.Level)
                    rows.RemoveAt(i);
                r.Child = null;
                r.IsOpen = false;
                return;
            }
            if (!r.CanOpen)
                return;
            if (S.Shapes.Region(r.Slot.Target) == null)
            {
                S.Say("Nothing readable is there any more.");
                return;
            }
            Grow(r);
            if (r.Child.Rows.Count == 0)
            {
                r.Child = null;
                r.IsOpen = false;
                return;
            }
            int at = rows.IndexOf(r) + 1;
            foreach (var c in r.Child.Rows)
                rows.Insert(at++, c);
            Read();
        }
        void CanClick(object s, RoutedEventArgs e) => Functions(At);
        /// <summary>The class of an object in Classes, with this object marked there.</summary>
        void Functions(long at)
        {
            long k = S.Shapes.Engine?.ClassAt(at) ?? 0;
            if (k == 0)
                return;
            W.Open("classes");
            W.Panel<ExplorePage>("classes").Living(k, at);
        }
        void Buttons()
        {
            BackB.IsEnabled = back.Count > 0;
            Cmp.IsEnabled = At != 0;
            Can.Visibility = kind != 0 ? Visibility.Visible : Visibility.Collapsed;
            Cmp.Content = others.Count == 0 ? "Compare" : "Comparing " + (others.Count + 1);
        }
        public override void Reset()
        {
            back.Clear();
            others.Clear();
            only = null;
            root = null;
            rows.Clear();
            Title.Text = "";
            Where.Text = "";
            Lost(false);
            Others.ItemsSource = null;
            Empty.Visibility = Visibility.Visible;
            Cols.Visibility = Why.Visibility = Visibility.Collapsed;
            Map.Clear();
            Buttons();
        }

        public override void Beat()
        {
            if (root == null || ++beat % 4 != 0)
                return;
            if (AsMap.IsChecked == true)
            {
                if (beat % 40 == 0)
                    Map.Show(S, At);
                return;
            }
            Along();
            if (beat % 12 == 0)
                Check();
            Read();
        }
        long kind; bool lost, checking; /* its class when it was opened */
        void Lost(bool now)
        {
            lost = now;
            Gone.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
            Slots.Opacity = now ? .45 : 1;
        }
        /// <summary>A new level throws objects away, and what lies at their place then is something else. Its engine may ask the game, so aside.</summary>
        async void Check()
        {
            var e = S.Shapes?.Engine;
            var p = S.Game;
            long at = At, k = kind;
            if (checking || lost || k == 0 || e == null)
                return;
            checking = true;
            bool dead = await Task.Run(() => { try { return e.ClassAt(at) != k || !Ways.Lives(e, p, at); } catch (Exception x) when (x is BadAddress or InvalidOperationException) { return false; } });
            checking = false;
            if (!dead || At != at || S.Shapes?.Engine != e)
                return;
            GoneText.Text = $"This {Title.Text} is gone. The game threw it away, for a new level or a new life.";
            Lost(true);
        }
        async void AnewClick(object s, RoutedEventArgs x)
        {
            var e = S.Shapes?.Engine;
            var p = S.Game;
            long at = At, k = kind;
            int? off = Sel?.Block == root ? Sel.Slot.Offset : null;
            if (e == null || k == 0)
                return;
            var name = Title.Text;
            AnewB.IsEnabled = false;
            List<long> l = new();
            try
            {
                l = await Task.Run(() => e.Instances(k, 50).Where(o => o != at && e.ClassAt(o) == k && Ways.Lives(e, p, o)).ToList());
            }
            catch (Exception why) when (why is BadAddress or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception) { S.Say(why.Message); }
            AnewB.IsEnabled = true;
            if (At != at || S.Shapes?.Engine != e)
                return;
            if (l.Count == 0)
            {
                GoneText.Text = $"There is no other {name} right now. Try again once you are back in the game.";
                return;
            }
            if (l.Count > 1)
            {
                W.Open("classes");
                W.Panel<ExplorePage>("classes").Living(k);
                S.Say($"There are {(l.Count == 50 ? "50 or more" : l.Count)} now. Double-click one under Classes.");
                return;
            }
            Open(l[0]);
            if (off is { } o2 && rows.FirstOrDefault(r => r.Block == root && r.Slot.Offset == o2) is { } same)
            {
                Slots.SelectedItem = same;
                Slots.ScrollIntoView(same);
            }
        }
        void Read()
        {
            root.Others = others.ToArray();
            Read(root);
        }
        void Read(Block b)
        {
            if (b.Owner is { } o)
            {
                if (o.Slot.Target == 0)
                    return;
                if (o.Slot.Target != b.At)
                {
                    b.At = o.Slot.Target;
                    foreach (var r in b.Rows)
                        r.Child = null;
                    Fill(b);
                    Flat();
                }
                b.Others = o.Block.Others.Select(a => a == 0 ? 0 : o.Slot.Inside ? a + o.Slot.Offset : S.Game.TryRead(a + o.Slot.Offset, S.Game.PtrSize, out var q) ? q.Length == 8 ? BitConverter.ToInt64(q, 0) : BitConverter.ToUInt32(q, 0) : 0).ToArray();
            }
            if (b.Rows.Count == 0)
                return;
            int size = b.Rows[^1].Slot.Offset + b.Rows[^1].Slot.Size;
            var now = S.Shapes.Read(b.At, size).ToDictionary(x => x.Key); // a slot whose reading changes size keeps its old shape until reopened,
            // except that numbers become a pointer when one is put there
            var born = now.Values.Where(n => n.Target != 0 && b.Rows.Any(r => r.Slot.Offset == n.Offset && r.Slot.Size < n.Size && !r.Slot.Yours)).ToList();
            foreach (var n in born)
            {
                int i = b.Rows.FindIndex(r => r.Slot.Offset == n.Offset);
                b.Rows.RemoveAll(r => r.Slot.Offset >= n.Offset && r.Slot.Offset < n.Offset + n.Size);
                b.Rows.Insert(i, new SlotItem(S, b, n));
            }
            if (born.Count > 0)
                Flat();
            var raw = b.Others.Select(a => { var t = new byte[size]; int n = a == 0 ? 0 : S.Game.ReadSome(a, t, size); return n == 0 ? null : t.AsSpan(0, n).ToArray(); }).ToArray();
            foreach (var r in b.Rows.ToList())
            {
                var x = r.Slot;
                if (now.TryGetValue(x.Key, out var n) && n.Size == x.Size)
                    r.Update(n);
                else if (S.Game.TryRead(r.At, x.Size, out var bytes))
                    r.Update(new Slot { Offset = x.Offset, Size = x.Size, Kind = x.Kind, Look = x.Look, Name = x.Name, Type = x.Type, Why = x.Why, Target = x.Target, Of = x.Of, Inside = x.Inside, Yours = x.Yours, Field = x.Field, Raw = bytes, Value = x.Field != null ? x.Value : x.Kind == Kind.Text ? "\"" + Values.Show(Kind.Text, bytes) + "\"" : r.Fixed ? x.Value : Values.Show(x.Kind, bytes) });
                r.Against(raw, b.Others);
                if (r.Child != null)
                    Read(r.Child);
            }
        }

        void ViewChanged(object s, RoutedEventArgs e)
        {
            if (Map == null)
                return;
            bool m = AsMap.IsChecked == true && At != 0;
            Map.Visibility = m ? Visibility.Visible : Visibility.Collapsed;
            Slots.Visibility = m ? Visibility.Collapsed : Visibility.Visible;
            Cols.Visibility = m || At == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (m)
            {
                Why.Visibility = Visibility.Collapsed;
                Map.Show(S, At);
            }
        }
        void BackClick(object s, RoutedEventArgs e)
        {
            if (back.Count > 0)
                Open(back.Pop(), false);
        }
        SlotItem Sel => Slots.SelectedItem as SlotItem;
        void SlotPicked(object s, SelectionChangedEventArgs e)
        {
            if (Sel != null && !following)
                S.Point(Sel.At, this);
            Why.Visibility = Sel == null ? Visibility.Collapsed : Visibility.Visible;
            if (Sel != null)
                WhyText.Text = Sel.Slot.Why ?? "";
        }
        void SlotOpen(object s, MouseButtonEventArgs e)
        {
            if (!InBox(e.OriginalSource) && Under<SlotItem>(e.OriginalSource) is { Slot.Target: not 0 } r)
                Follow(r);
        }
        void SlotButton(object s, RoutedEventArgs e)
        {
            if (e.OriginalSource is Button { Tag: SlotItem r })
                Toggle(r);
        }
        void Follow(SlotItem r)
        {
            if (r.Slot.Look == Look.Code && S.Shapes.Region(r.Slot.Target)?.Code == true)
                W.ShowCode(r.Slot.Target);
            else
                Open(S.Shapes.Engine?.Home(r.Slot.Target) ?? r.Slot.Target);
        }
        void SlotKey(object s, KeyEventArgs e)
        {
            if (InBox(e.OriginalSource) || Sel is not { } r)
                return;
            if (e.Key == Key.Enter && r.Slot.Target != 0)
                Follow(r);
            else if (e.Key == Key.Back)
                BackClick(null, null);
            else if (e.Key == Key.Apps)
                Menu();
            else if (e.Key == Key.Right && r.Child == null && r.CanOpen)
                Toggle(r);
            else if (e.Key == Key.Left && r.Child != null)
                Toggle(r);
            else if (e.Key == Key.Left && r.Block.Owner != null)
                Slots.SelectedItem = r.Block.Owner;
            else
                return;
            e.Handled = true;
        }
        void SlotMenu(object s, MouseButtonEventArgs e)
        {
            if (Under<SlotItem>(e.OriginalSource) is { } r)
            {
                Slots.SelectedItem = r;
                Menu();
            }
        }
        Rect RowAt(SlotItem r) => Slots.ItemContainerGenerator.ContainerFromItem(r) is FrameworkElement f ? new Rect(f.TranslatePoint(new Point(40, 0), Slots), new Size(100, f.ActualHeight)) : new Rect(40, 20, 100, 20);
        void Menu()
        {
            var r = Sel;
            if (r == null)
                return;
            bool mine = r.Nameable;
            var type = new MenuItem { Header = "Read as", IsEnabled = mine };
            foreach (var k in new[] { Kind.Int32, Kind.Float, Kind.Double, Kind.Int64, Kind.Int16, Kind.Byte, Kind.Pointer })
                type.Items.Add(Ui.Item(Values.Name(k), () => As(r, k)));
            type.Items.Add(Ui.Item("Text\u2026", () => W.Ask("How many letters the text has room for", "16", Slots, RowAt(r), t => int.TryParse(t, out var n) && n is > 0 and <= 4096 ? As(r, Kind.Text, n) : "Type a number up to 4096.")));
            type.Items.Add(new Separator());
            type.Items.Add(Ui.Item("What it looks like", () => { r.Describe(null); Again(r.Block); }, r.Slot.Yours));
            var to = new MenuItem { Header = "Points to a", IsEnabled = mine && S.Shapes.Region(r.Slot.Target) is { Code: false } && !r.Slot.Inside };
            foreach (var n in S.Own.Known().Take(30))
                to.Items.Add(Ui.Item(n, () => As(r, Kind.Pointer, 0, n)));
            to.Items.Add(Ui.Item("New structure\u2026", () => W.Ask("Name of the structure it points to", S.Own.Fresh(), Slots, RowAt(r), t => Plain(t) ? As(r, Kind.Pointer, 0, t.Trim()) : "Letters, numbers and _ only.")));
            Ui.Menu(Slots, new Control[] { Acts.Do("Make a cheat of it", "", () => MakeClick(null, null)), Acts.Do("Keep this value", "@keep.field", () => KeepClick(null, null)), Acts.Do("Open what it points to", "Enter", () => Follow(r), r.Slot.Target != 0), Acts.Do("Its functions", "", () => Functions(r.Slot.Target), r.Slot.Target != 0 && S.Shapes.Engine?.ClassAt(r.Slot.Target) is not (null or 0)), Acts.Do(r.Child == null ? "Show it here" : "Fold", r.Child == null ? "\u2192" : "\u2190", () => Toggle(r), r.CanOpen), Acts.Memory(r.At), new Separator(), type, to, Acts.Do("A structure sits here\u2026", "", () => W.Ask("Its name and its size in hex", S.Own.Fresh() + " 20", Slots, RowAt(r), t => Inside(r, t)), mine && r.Slot.Offset + r.Block.At != 0), new Separator(), Acts.Do("What writes this?", "", () => W.Watch(r.At, r.Slot.Size, Watch.Write)), Acts.Do("What reads or writes this?", "", () => W.Watch(r.At, r.Slot.Size, Watch.Access)), new Separator(), Acts.Do("Copy address", "", () => Clipboard.SetText(r.At.ToString("X"))), Acts.Do("Copy as C++ struct", "", () => { Clipboard.SetText(Struct(r.Block)); S.Say("Copied."); }) });
        }
        static bool Plain(string t) => t.Trim() is { Length: > 0 and < 60 } w && w.All(c => char.IsLetterOrDigit(c) || c is '_' or ':');
        void Again(Block b)
        {
            if (b.Owner == null)
                Load();
            else
            {
                Fill(b);
                Flat();
                Heads();
                Read();
            }
        }
        /// <summary>Sets how a field is read, for every object of its kind.</summary>
        public string As(SlotItem r, Kind k, int size = 0, string target = null)
        {
            r.Describe(new Named { Name = r.Name, Kind = k, Length = size, Target = target });
            Again(r.Block);
            return null;
        }
        public string Inside(SlotItem r, string t)
        {
            var w = t.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length != 2 || !Plain(w[0]) || !int.TryParse(w[1], System.Globalization.NumberStyles.HexNumber, null, out var n) || n is < 1 or > 0x4000)
                return "A name, a space, and the size in hex. Example: Stats 20";
            return As(r, Kind.Bytes, n, w[0]);
        }

        /// <summary>The title: name the structure, or say which known one this is.</summary>
        void TitleClick(object s, MouseButtonEventArgs e)
        {
            if (root == null)
                return;
            var name = S.Shapes.ObjectName(At);
            bool own = name != null && S.Own.Given.TryGetValue(At, out var g) && g == name;
            var items = new List<Control>();
            if (name == null || own)
                items.Add(Ui.Item(own ? "Rename this structure\u2026" : "Name this structure\u2026", () => W.Ask("Name of this structure", name ?? S.Own.Fresh(), Title, new Rect(Title.RenderSize), CallIt)));
            if (name == null || own)
                foreach (var k in S.Own.Known().Where(k => k != name).Take(30))
                    items.Add(Ui.Item("This is a " + k, () => { S.Own.Given[At] = k; Load(); }));
            items.Add(Ui.Item("Show 200 more bytes", () => { length = Math.Min(0x4000, root.Length + 0x200); root.Length = length; Fill(root); Flat(); Read(); }));
            items.Add(Ui.Item("Copy as C++ struct", () => { Clipboard.SetText(Struct()); S.Say("Copied."); }));
            Ui.Menu(Title, items);
        }
        public string CallIt(string t)
        {
            t = t.Trim();
            if (!Plain(t))
                return "Letters, numbers and _ only.";
            var was = S.Shapes.ObjectName(At);
            if (was != null)
                S.Own.Rename(was, t);
            S.Own.Given[At] = t;
            S.SaveNames();
            Load();
            return null;
        }

        /// <summary>The way to a field from the address the object was opened by, when that one lasts.</summary>
        Address Route(SlotItem r)
        {
            if (r.Block.Owner == null)
                return W.PathOf(At) is { Steps.Length: > 0 } f ? new Address { Module = f.Module, Offset = f.Offset, Steps = f.Steps.Take(f.Steps.Length - 1).Append(f.Steps[^1] + r.Slot.Offset).ToArray() } : S.Shapes.Place(At) != null && Address.Of(S.Game, r.At) is { Stable: true } a ? a : null;
            if (Route(r.Block.Owner) is not { } up)
                return null;
            if (!r.Block.Owner.Slot.Inside)
                return new Address { Module = up.Module, Offset = up.Offset, Steps = up.Steps.Append(r.Slot.Offset).ToArray() };
            return up.Steps.Length == 0 ? new Address { Module = up.Module, Offset = up.Offset + r.Slot.Offset } : new Address { Module = up.Module, Offset = up.Offset, Steps = up.Steps.Take(up.Steps.Length - 1).Append(up.Steps[^1] + r.Slot.Offset).ToArray() };
        }
        public void MakeClick(object s, RoutedEventArgs e)
        {
            if (KeepSel() is { } k)
                W.MakeOf(k);
        }
        public void KeepClick(object s, RoutedEventArgs e) => KeepSel();
        Kept KeepSel()
        {
            if (Sel is not { } r)
                return null;
            var name = r.Name == "" ? null : S.Shapes.ObjectName(r.Block.At) is { } o ? o.Split('.').Last() + " " + r.Name : r.Name;
            return S.Keep(r.At, r.Slot.Kind, r.Slot.Size, name, Route(r));
        }
        void WritesClick(object s, RoutedEventArgs e)
        {
            if (Sel != null)
                W.Watch(Sel.At, Sel.Slot.Size, Watch.Write);
        }

        void CompareClick(object s, RoutedEventArgs e)
        {
            var name = S.Shapes.ObjectName(At);
            var items = new List<Control>();
            if (others.Count > 0)
            {
                void Show(string t, string head, Func<SlotItem, bool> f)
                {
                    var m = Ui.Item(t, () => { only = f; onlyText = head; Flat(); Heads(); });
                    m.IsCheckable = true;
                    m.IsChecked = f == null ? only == null : onlyText == head && only != null;
                    items.Add(m);
                }
                Show("Show every field", null, null);
                Show("Only fields that differ", "only what differs", r => r.Differs);
                Show("Only fields that are the same", "only what is the same", r => !r.Differs);
                if (others.Count > 1)
                    Show("Only where this one stands alone", "only where this one stands alone", r => r.Alone);
                items.Add(new Separator());
                items.Add(Ui.Item("Stop comparing", () => { others.Clear(); only = null; Flat(); Heads(); Buttons(); Read(); }));
                items.Add(new Separator());
            }
            List<long> same;
            long mark = 0;
            S.Game.TryRead(At, S.Game.PtrSize, out var b);
            if (b != null)
                mark = S.Game.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
            same = S.Shapes.Engine?.ClassAt(At) is long c && c != 0 ? S.Shapes.Engine.Instances(c, 12) : name != null && S.Shapes.Rtti(mark) != null ? Engines.Holding(S.Game, new HashSet<long> { mark }, 12).Select(x => x.at).ToList() : S.Own.Given.Where(g => g.Value == name).Select(g => g.Key).ToList();
            same.Remove(At);
            same.RemoveAll(others.Contains);
            if (others.Count < Most)
            {
                items.AddRange(same.Select(a => (Control)Ui.Item($"{name}  {a:X}", () => With(a))));
                foreach (var a in back.Distinct().Where(a => a != At && !others.Contains(a) && !same.Contains(a)).Take(6))
                    items.Add(Ui.Item($"{S.Shapes.ObjectName(a) ?? "Memory"}, open before  {a:X}", () => With(a)));
                items.Add(Ui.Item("Another address\u2026", () => W.Ask("Compare with the object at", "", Cmp, new Rect(Cmp.RenderSize), t => { long a = S.Find(t, out var why); if (a == 0) return why ?? "That isn't an address."; With(a); return null; })));
            }
            Ui.Menu(Cmp, items);
        }
        const int Most = 6;
        /// <summary>Puts another object's values next to this one's.</summary>
        public void With(long a)
        {
            if (others.Count >= Most || a == At || others.Contains(a))
                return;
            others.Add(a);
            Heads();
            Buttons();
            Read();
            if (only != null)
                Flat();
        }

        /// <summary>The structure as C++ code: the fields as read here, with gaps as padding.</summary>
        public string Struct(Block b = null)
        {
            b ??= root;
            string Word(string t) => new(t.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            var o = new StringBuilder($"struct {Word(S.Shapes.ObjectName(b.At) ?? "Unknown")}\n{{\n");
            int pad = -1, end = 0;
            void Gap(int to)
            {
                if (pad >= 0)
                    o.Append($"    char pad_{pad:X}[0x{to - pad:X}];\n");
                pad = -1;
            }
            foreach (var r in b.Rows)
            {
                var x = r.Slot;
                if (x.Look == Look.Empty && x.Name == null)
                {
                    if (pad < 0)
                        pad = x.Offset;
                    end = x.Offset + x.Size;
                    continue;
                }
                Gap(x.Offset);
                end = x.Offset + x.Size;
                var n = x.Name == null ? "field_" + x.Offset.ToString("X") : Word(x.Name);
                var t = x.Inside ? Word(x.Of) : x.Look == Look.Object ? Word(x.Of ?? x.Value) + "*" : x.Kind switch
                {
                    Kind.Float => "float",
                    Kind.Double => "double",
                    Kind.Int64 => "int64_t",
                    Kind.Int16 => "int16_t",
                    Kind.Byte => "uint8_t",
                    Kind.Pointer => "void*",
                    Kind.Text => "char",
                    _ => "int32_t"
                };
                o.Append($"    {t} {n}{(x.Kind == Kind.Text ? $"[{x.Size}]" : "")}; // 0x{x.Offset:X}{(x.Look == Look.Class ? " " + x.Value : "")}\n");
            }
            Gap(end);
            return o.Append("};\n").ToString();
        }
    }

    /// <summary>An object and what it points to, two steps out. Click a node to go there.</summary>
    public class PointerMap : FrameworkElement
    {
        class Node
        {
            public long At; public string Name, Sub; public Rect Box; public Node From; public string Via; public bool More;
        }
        List<Node> nodes = new(); Node over; Session s; long at; public event Action<long> Picked;
        public PointerMap()
        {
            Cursor = Cursors.Arrow;
            ClipToBounds = true;
        }
        public void Clear()
        {
            nodes.Clear();
            InvalidateVisual();
        }
        public void Show(Session s, long at)
        {
            this.s = s;
            this.at = at;
            Lay();
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i)
        {
            base.OnRenderSizeChanged(i);
            if (s?.Game != null && at != 0)
                Lay();
        }

        List<Slot> Links(long a, int max)
        {
            int size = s.Shapes.SizeOf(a);
            if (size == 0)
                size = 0x200;
            // named objects say the most, then text, then bare pointers
            return s.Shapes.Read(a, size).Where(x => x.Target != 0 && x.Look is Look.Object or Look.Pointer or Look.Text && x.Target != a).GroupBy(x => x.Target).Select(g => g.First()).OrderBy(x => x.Look == Look.Object ? 0 : x.Look == Look.Text ? 1 : 2).Take(max + 1).ToList();
        }
        void Lay()
        {
            nodes = new();
            double w = ActualWidth, h = ActualHeight;
            if (w < 100 || h < 60)
                return;
            double bw = Math.Min(230, (w - 120) / 3), bh = 44;
            double x1 = (w - bw) / 2, x2 = w - bw - 2;
            var root = new Node { At = at, Name = s.Shapes.ObjectName(at) ?? "Memory", Sub = at.ToString("X"), Box = new Rect(2, h / 2 - bh / 2, bw, bh) };
            nodes.Add(root);
            int fit = (int)Math.Clamp(h / (bh + 14), 1, 10);
            var kids = Links(at, fit);
            bool more = kids.Count > fit;
            kids = kids.Take(fit).ToList();
            var seen = new HashSet<long> { at };
            foreach (var k in kids)
                seen.Add(k.Target);
            double gap = h / Math.Max(1, kids.Count);
            var second = new List<Node>();
            for (int i = 0; i < kids.Count; i++)
            {
                var k = kids[i];
                var n = Make(k, root, new Rect(x1, gap * (i + .5) - bh / 2, bw, bh));
                nodes.Add(n);
                if (k.Look == Look.Text)
                    continue;
                foreach (var g in Links(k.Target, 2).Take(2))
                    if (seen.Add(g.Target))
                        second.Add(Make(g, n, default));
            }
            int room = (int)Math.Clamp(h / (bh + 10), 1, 14);
            second = second.Take(room).ToList();
            double gap2 = h / Math.Max(1, second.Count);
            for (int i = 0; i < second.Count; i++)
            {
                second[i].Box = new Rect(x2, gap2 * (i + .5) - bh / 2, bw, bh);
                nodes.Add(second[i]);
            }
            root.More = more;
            InvalidateVisual();
        }
        static Node Make(Slot k, Node from, Rect box) => new() { At = k.Target, Name = k.Look == Look.Pointer ? "Memory" : k.Value, Sub = k.Target.ToString("X"), From = from, Via = k.Name ?? "+" + k.Offset.ToString("X"), Box = box };

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            var line = Ui.Brush("Line");
            var muted = Ui.Brush("Muted");
            foreach (var n in nodes.Where(n => n.From != null))
            {
                var a = new Point(n.From.Box.Right, n.From.Box.Top + n.From.Box.Height / 2);
                var b = new Point(n.Box.Left, n.Box.Top + n.Box.Height / 2);
                double m = (b.X - a.X) * .5;
                bool lit = over != null && (n == over || n.From == over);
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(a, false, false);
                    c.BezierTo(new Point(a.X + m, a.Y), new Point(b.X - m, b.Y), b, true, false);
                }
                g.Freeze();
                d.DrawGeometry(null, new Pen(lit ? Ui.Brush("DPointer") : new SolidColorBrush(Color.FromRgb(0x45, 0x30, 0x3A)), lit ? 1.8 : 1.2), g);
            }
            foreach (var n in nodes)
            {
                bool root = n.From == null;
                d.DrawRoundedRectangle(Ui.Brush(root ? "AccentSoft" : "Surface2"), new Pen(n == over ? Ui.Brush("DPointer") : root ? Ui.Brush("Accent") : Ui.Brush("Edge"), 1), n.Box, 7, 7);
                d.DrawText(Ui.Words(this, n.Name, 12.5, n.Name.StartsWith("\"") ? Ui.Brush("DText") : Ui.Brush("Text"), Ui.Bold, n.Box.Width - 20), new Point(n.Box.X + 10, n.Box.Y + 6));
                d.DrawText(Ui.Words(this, n.Via == null ? n.Sub : n.Via, 11, muted, n.Via == null ? Ui.Mono : Ui.Face, n.Box.Width - 20), new Point(n.Box.X + 10, n.Box.Y + 24));
            }
            if (nodes.Count == 1)
                d.DrawText(Ui.Words(this, "This one doesn't point to anything.", 12.5, muted), new Point(nodes[0].Box.Right + 24, nodes[0].Box.Y + 13));
            else if (nodes.Count > 0 && nodes[0].More)
                d.DrawText(Ui.Words(this, "More in Fields", 11, muted), new Point(12, nodes[0].Box.Bottom + 8));
        }
        Node Hit(Point q) => nodes.LastOrDefault(n => n.Box.Contains(q));
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var n = Hit(e.GetPosition(this));
            if (n == over)
                return;
            over = n;
            Cursor = n?.From != null ? Cursors.Hand : Cursors.Arrow;
            ToolTip = n == null ? null : $"{n.Name}\n{n.Sub}";
            InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            over = null;
            InvalidateVisual();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            var n = Hit(e.GetPosition(this));
            if (n?.From != null)
                Picked?.Invoke(n.At);
        }
    }
}
