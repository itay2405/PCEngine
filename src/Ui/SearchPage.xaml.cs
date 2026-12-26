using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    public class HitItem : Row
    {
        readonly Session s; string value = ""; public readonly Hit Hit; public readonly Coder Code; public readonly Owned Own;
        public HitItem(Session s, Hit h, Owned own = null)
        {
            this.s = s;
            Hit = h;
            Own = own;
            Code = own?.Code ?? s.Scanner.How(h);
            if (Code is { How: Coder.Way.Plus, Key: 0 })
                Code = null;
            var p = s.Shapes.Place(h.At);
            Place = own?.Name ?? p ?? h.At.ToString("X");
            PlaceTone = Ui.Brush(own is { Way: not null } ? "Accent" : own != null || p != null ? "Text" : "Muted");
            Where = h.At.ToString("X") + (own == null ? "" : $"\nIn a {own.Class ?? "block of memory"}" + (own.Way != null ? $", which belongs to you. Survives a restart:\n{own.Way}" : "."));
        }
        public string Place
        {
            get;
        } /* the field first: in a narrow list the ends are cut off, and "PlayerModel.cur\u2026" twice says nothing */
        int Cut => Own != null && Place.EndsWith(']') == false ? Place.LastIndexOf('.') : -1; public string Part => Place[(Cut + 1)..]; public string Whole => Cut > 0 ? "  " + Place[..Cut] : ""; public string Where
        {
            get;
        }
        public Brush PlaceTone
        {
            get;
        }
        string Show(byte[] b) => Code != null ? Code.Show(BitConverter.ToInt32(b)) : Values.Show(Hit.Kind, b); public string Before => Show(Hit.Before);
        public string KindName => Code != null ? Code.ToString() : Values.Short(Hit.Kind);
        public Brush Tone => Ui.Brush(Hit.Kind is Kind.Float or Kind.Double ? "DReal" : Hit.Kind is Kind.Text or Kind.Bytes ? "DText" : "DNumber");
        public string Value
        {
            get => value; set
            {
                if (Code != null ? double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var d) && s.Put(Hit.At, Code.Encode(d)) : s.Write(Hit.At, Hit.Kind, value, Hit.Before.Length, out _))
                    Tick();
                else
                    Tell(nameof(Value));
            }
        }
        public void Tick()
        {
            if (s.Game != null)
                Set(ref value, s.Game.TryRead(Hit.At, Hit.Before.Length, out var b) ? Show(b) : "gone", nameof(Value));
        }
    }

    public partial class SearchPage : PageBase
    {
        class Choice<T>
        {
            public T V; public string Text; public override string ToString() => Text;
        }
        class Recipe
        {
            public string Name, Steps; public Kind Kind; public Match Match;
        }
        static readonly Recipe[] All =
        {
            new() { Name = "A number I can see", Kind = Kind.Auto, Match = Match.Exact, Steps = "Type the number exactly as the game shows it: health, gold, ammo. Search, change it in the game, then type the new number." },
            new() { Name = "A bar without a number", Kind = Kind.Auto, Match = Match.Unknown, Steps = "Start with an unknown value. Lose a little, then choose Went down. Gain some, then Went up. Between changes, use Didn't change." },
            new() { Name = "Position or height", Kind = Kind.Float, Match = Match.Unknown, Steps = "Positions are nearly always floats. Climb something, then Went up. Step down, then Went down. Stand still, then Didn't change." },
            new() { Name = "A timer", Kind = Kind.Auto, Match = Match.Unknown, Steps = "Start with an unknown value while the timer runs. Then use Went down (or Went up) a few times: only things that keep moving that way stay." },
            new() { Name = "Several numbers of one thing", Kind = Kind.Auto, Match = Match.Group, Steps = "Type numbers that belong together, like 82 100 30 for health, most health and ammo. Only places that hold all of them close together are found, often at the first try. Put f: d: 1: 2: 4: or 8: in front to set a type." },
            new() { Name = "A number the game hides", Kind = Kind.Int32, Match = Match.Hidden, Steps = "For numbers a normal search never finds. Type what the game shows now. Change it, type the new number, and repeat: PCEngine keeps what moves the same way, and works out how it is scrambled." },
            new() { Name = "Text", Kind = Kind.Text, Match = Match.Exact, Steps = "Type part of a name or message. Both ways games store text are searched. Capitals count." },
            new() { Name = "Bytes", Kind = Kind.Bytes, Match = Match.Exact, Steps = "Type bytes as hex, with ?? where any byte will do: 48 8B ?? 05." },
        };
        readonly ObservableCollection<HitItem> hits = new(); CancellationTokenSource stop; bool filling; int beat;

        public SearchPage()
        {
            InitializeComponent();
            Hits.ItemsSource = hits;
            foreach (var k in new[] { Kind.Auto, Kind.Int32, Kind.Float, Kind.Double, Kind.Int64, Kind.Int16, Kind.Byte, Kind.Text, Kind.Bytes })
                KindBox.Items.Add(new Choice<Kind> { V = k, Text = Values.Name(k) });
            foreach (var r in All)
            {
                var b = new Button { Style = (Style)FindResource("ToolText"), Content = r.Name, Height = 28, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4), ToolTip = r.Steps };
                b.Click += (s, e) => Use(r);
                RecipeRow.Children.Add(b);
            }
            var cam = new Button { Style = (Style)FindResource("ToolText"), Content = "The camera", Height = 28, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4), ToolTip = "Where the player looks, and where on the screen things are" };
            cam.Click += (s, e) => W.Open("camera");
            RecipeRow.Children.Add(cam);
            KindBox.SelectedIndex = 0;
            Refresh();
        }
        /// <summary>Nothing was searched for or typed yet.</summary>
        internal bool Untouched => Sc?.Started != true && A.Text == "" && !IsKeyboardFocusWithin;
        internal void Use(string recipe)
        {
            if (Sc?.Started == true)
                NewClick(null, null);
            Use(All.First(r => r.Name == recipe));
        }
        void Use(Recipe r)
        {
            KindBox.SelectedIndex = Enumerable.Range(0, KindBox.Items.Count).First(i => ((Choice<Kind>)KindBox.Items[i]).V == r.Kind);
            Fill(r.Match);
            Lead.Text = r.Steps;
            if (Inputs.IsVisible)
                A.Focus();
        }

        Kind Kind => (KindBox.SelectedItem as Choice<Kind>)?.V ?? Kind.Auto;
        Match Match => (MatchBox.SelectedItem as Choice<Match>)?.V ?? Match.Exact;
        Scanner Sc => S.Scanner;

        void Fill(Match want)
        {
            filling = true;
            bool bytes = Kind is Kind.Text or Kind.Bytes, next = Sc?.Started == true;
            MatchBox.Items.Clear();
            void Add(Match m, string t) => MatchBox.Items.Add(new Choice<Match> { V = m, Text = t });
            Add(Match.Exact, bytes ? "Is" : "Is exactly");
            if (!bytes)
            {
                Add(Match.Bigger, "Is bigger than");
                Add(Match.Smaller, "Is smaller than");
                Add(Match.Between, "Is between");
            }
            if (!next && !bytes)
                Add(Match.Unknown, "Unknown value");
            if (!bytes && (!next || Sc.Mode == Match.Group))
                Add(Match.Group, "Several values");
            if (!bytes && (!next || Sc.Mode == Match.Hidden))
                Add(Match.Hidden, next ? "Shows now" : "Hidden, shows");
            if (next)
            {
                if (!bytes)
                {
                    Add(Match.Decreased, "Went down");
                    Add(Match.Increased, "Went up");
                }
                Add(Match.Changed, "Changed");
                Add(Match.Unchanged, "Didn't change");
                if (!bytes)
                {
                    Add(Match.DecreasedBy, "Went down by");
                    Add(Match.IncreasedBy, "Went up by");
                }
            }
            int i = Enumerable.Range(0, MatchBox.Items.Count).FirstOrDefault(j => ((Choice<Match>)MatchBox.Items[j]).V == want);
            filling = false;
            MatchBox.SelectedIndex = i;
            MatchChanged(null, null);
        }
        void KindChanged(object s, SelectionChangedEventArgs e) => Fill(Match);
        void MatchChanged(object s, SelectionChangedEventArgs e)
        {
            if (filling)
                return;
            bool none = Match is Match.Unknown or Match.Changed or Match.Unchanged or Match.Increased or Match.Decreased;
            Inputs.Visibility = none ? Visibility.Hidden : Visibility.Visible;
            ToCol.Width = Match is Match.Between or Match.Group ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            A.Tag = Kind switch
            {
                Kind.Text => "Text to find",
                Kind.Bytes => "48 8B ?? 05",
                _ => Match switch { Match.Between => "from", Match.Group => "82 100 30", _ => "Value" }
            };
            B.Tag = Match == Match.Group ? "within 256 bytes" : "and";
        }

        public override void Reset()
        {
            none = false;
            stop?.Cancel();
            hits.Clear();
            Refresh();
        }
        public override void Shown()
        {
            if (S.Game != null && A.IsVisible)
                A.Focus();
        }

        /// <summary>For the page that makes cheats: what was found, whether it is still looking, and a word when either changes.</summary>
        internal IReadOnlyList<HitItem> Found => hits; internal bool Busy => stop != null; internal event Action Searched;
        internal async Task Ask(Match m, string value)
        {
            if (Busy || S.Game == null)
                return;
            if (Sc?.Started != true)
                KindBox.SelectedIndex = 0;
            Fill(m);
            A.Text = value;
            await Run();
        }
        internal void Back()
        {
            if (Sc?.CanUndo == true)
                UndoClick(null, null);
        }

        bool none; /* the search before found nothing, and says so until the next */ void Refresh()
        {
            bool on = S.Game != null, started = Sc?.Started == true, busy = stop != null;
            Go.Content = busy ? "Stop" : started ? "Narrow" : "Search";
            Go.IsEnabled = on;
            KindBox.IsEnabled = !started && !busy;
            UndoB.IsEnabled = !busy && Sc?.CanUndo == true;
            NewB.IsEnabled = !busy && started;
            Recipes.Visibility = started ? Visibility.Collapsed : Visibility.Visible;
            Bar.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
            Next.Visibility = Cols.Visibility = hits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!started && !none)
            {
                Count.Text = "";
                if (string.IsNullOrEmpty(Lead.Text) || !on || All.All(r => r.Steps != Lead.Text))
                    Lead.Text = on ? "Pick what you're after, or set the search yourself." : "Choose a game first.";
            }
            Searched?.Invoke();
        }

        void ValueKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                GoClick(null, null);
                e.Handled = true;
            }
        }
        async void GoClick(object s, RoutedEventArgs e)
        {
            if (stop != null)
            {
                stop.Cancel();
                return;
            }
            if (S.Game == null)
                return;
            await Run();
        }

        public async Task Run()
        {
            if (Kind == Kind.Auto && Sc.Started != true && Match == Match.Exact && A.Text.Any(char.IsLetter) && !A.Text.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase) && !double.TryParse(A.Text, System.Globalization.CultureInfo.InvariantCulture, out _))
                KindBox.SelectedIndex = Enumerable.Range(0, KindBox.Items.Count).First(i => ((Choice<Kind>)KindBox.Items[i]).V == Kind.Text); // a word can only be meant as text
            var sc = Sc;
            var game = S.Game;
            var (k, m, a, b) = (Kind, Match, A.Text, B.Text);
            long before = sc.Count;
            bool first = !sc.Started;
            none = false;
            stop = new CancellationTokenSource();
            var token = stop.Token;
            Bar.Value = 0;
            Refresh();
            var prog = new Progress<double>(v => Bar.Value = v);
            var t = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await Task.Run(() => { if (first) sc.First(k, m, a, b, prog, token); else sc.Next(m, a, b, prog, token); });
                if (S.Game != game)
                    return;
                var looks = S.Shapes;
                var turn = System.Diagnostics.Stopwatch.StartNew();
                var l = await Task.Run(() => Owners.Sort(looks, game, sc, 300));
                Log.Write($"search: {sc.Count} places in {t.ElapsedMilliseconds - turn.ElapsedMilliseconds} ms, whose they are in {turn.ElapsedMilliseconds}");
                if (S.Game != game)
                    return;
                nameless = S.Frozen;
                List(l);
                Explain(m, before, first, t.Elapsed);
                Fill(first && m == Match.Unknown ? Match.Decreased : m);
                if (m == Match.Hidden && hits.Count == 1 && hits[0].Code is { } c)
                    Lead.Text = $"Found, and here is how it is hidden: {c}. Type a new value over it like any other, or keep it.";
            }
            catch (OperationCanceledException) { S.Say("Stopped. The results from before are still here."); }
            catch (ArgumentException x) { S.Say(x.Message); }
            catch (System.IO.IOException x) { S.Say("The search needs more room on your disk for its temporary file: " + x.Message); }
            finally { stop = null; Refresh(); }
            if (A.IsVisible)
            {
                A.Focus();
                A.SelectAll();
            }
        }

        bool nameless;
        /// <summary>What was found while the game stood still gets its names as soon as it goes on.</summary>
        async void NameLater()
        {
            if (!nameless || S.Frozen || stop != null || Sc?.Started != true)
                return;
            nameless = false;
            var (sc, game, looks) = (Sc, S.Game, S.Shapes);
            var l = await Task.Run(() => Owners.Sort(looks, game, sc, 300));
            if (S.Game == game && stop == null && sc.Started && l.Count == hits.Count)
            {
                List(l);
                Refresh();
            }
        }
        void List(List<(Hit hit, Owned own)> l = null)
        {
            hits.Clear();
            l ??= Sc.Take(300).Select(h => (h, (Owned)null)).ToList();
            foreach (var (h, own) in Sc.Mode == Match.Group ? l.OrderBy(x => x.hit.At) : l.AsEnumerable())
            {
                var i = new HitItem(S, h, own);
                i.Tick();
                hits.Add(i);
            }
        }

        /// <summary>What just happened and what to do next, in words.</summary>
        void Explain(Match m, long before, bool first, TimeSpan t)
        {
            long n = Sc.Count;
            bool snap = first && (m is Match.Unknown or Match.Hidden);
            Count.Text = snap ? "Everything is remembered" : n == 0 ? "Nothing matches" : n == 1 ? "1 place" : $"{n:N0} places" + (n > hits.Count && hits.Count > 0 ? $", the first {hits.Count} shown" : "");
            int mine = hits.TakeWhile(h => h.Own is { } o && (o.Way != null || o.Score >= 4.5)).Count();
            Lead.Text = snap ? $"PCEngine took a picture of the game's memory in {t.TotalSeconds:0.0} s. " + (m == Match.Hidden ? "Now make the number change in the game and type what it shows then." : "Now make the value change in the game, and say which way it went.")
                : n == 0 ? (first ? "Nothing matches. The game may store it differently: try Any number, or an unknown value. Bars often count to 1.0 instead of 100." : "It was ruled out along the way, or it moved. Use Step back and try again.")
                : n > 1 && mine > 0 ? (mine == 1 ? "The first one lies in an object that belongs to you: most likely that is it. Type over it to see." : $"The first {mine} lie in objects that belong to you. Type over one to see if it is the real value.")
                : n > 20 ? (first ? "Many places hold this by chance. Change the value in the game and search for the new number: only the real ones follow." : $"Down from {before:N0}. Change it in the game again and narrow once more.")
                : n > 1 ? "A few left. Games keep copies: one is the real value, others only draw it on screen. Change one by typing over it, and see which one the game listens to."
                : "Found. Double-click to see what's around it, or right-click to keep it.";
            if (n == 0 && hits.FirstOrDefault(h => h.Own?.Code != null) is { } parts)
                Lead.Text = $"Nothing holds just this number, but {parts.Own.Name} of yours fits: the game counts it in {(parts.Code.Key == 1000 ? "thousandths" : parts.Code.Key == 100 ? "hundredths" : "tenths")}. Type over it to see.";
            if (none = n == 0 && first)
            {
                Sc.Reset();
                Count.Text = "";
            } // nothing to narrow: the next one starts anew, of any type
            if (n == 0)
            {
                Lead.Inlines.Add("  ");
                Lead.Inlines.Add(Guides.Way("Other ways to find it", "Find a number when"));
            }
        }

        void UndoClick(object s, RoutedEventArgs e)
        {
            Sc.Undo();
            List();
            Count.Text = $"{Sc.Count:N0} places";
            Lead.Text = "Back one step. Values are compared with that search now.";
            Fill(Match);
            Refresh();
        }
        public void NewClick(object s, RoutedEventArgs e)
        {
            none = false;
            Sc.Reset();
            hits.Clear();
            Lead.Text = "";
            if (Kind == Kind.Text)
                KindBox.SelectedIndex = 0; // the next number would be looked for as text; a word finds its way by itself
            Fill(Match.Exact);
            Refresh();
            A.Focus();
        }
        void MoreClick(object s, RoutedEventArgs e)
        {
            if (Sc == null)
                return;
            var a = new MenuItem { Header = "Also search code, constants and Windows' own files", IsCheckable = true, IsChecked = !Sc.WritableOnly };
            a.Click += (x, y) => Sc.WritableOnly = !a.IsChecked;
            var b = new MenuItem { Header = "Also search unaligned addresses (slower)", IsCheckable = true, IsChecked = !Sc.Aligned, IsEnabled = !Sc.Started };
            b.Click += (x, y) => Sc.Aligned = !b.IsChecked;
            var vs = new MenuItem { Header = "Went up, changed and the like compare with" };
            void Than(string t, string key)
            {
                var i = Ui.Item(t, () => Sc.Versus = key);
                i.IsCheckable = true;
                i.IsChecked = Sc.Versus == key;
                vs.Items.Add(i);
            }
            Than("The last search", null);
            Than("The first search", "");
            foreach (var n in Sc.Saved)
                Than(n, n);
            var where = new MenuItem { Header = "Look only in", IsEnabled = !Sc.Started };
            void In(string t, Func<Region, bool> f)
            {
                var i = Ui.Item(t, () => { Sc.Where = f; only = t; });
                i.IsCheckable = true;
                i.IsChecked = only == t;
                where.Items.Add(i);
            }
            In("All memory", null);
            var main = S.Game.Main;
            In("The game's own file", r => r.Module != null && main != null && r.Module.Base == main.Base);
            In("The heap, where objects live", r => r.Module == null && r.Thread == 0);
            Ui.Menu(More, new Control[] { vs, Ui.Item("Remember these results as\u2026", () => W.Ask("A name, to compare with later", "before", More, new Rect(More.RenderSize), t => { if (t.Trim() == "") return "Type a name."; Sc.Save(t.Trim()); return null; }), Sc.Started), new Separator(), where, a, b });
        }
        string only = "All memory";

        public override void Beat()
        {
            if (++beat % 4 == 0)
                foreach (var h in hits)
                    h.Tick();
        }
        void HitPicked(object s, SelectionChangedEventArgs e)
        {
            if (Hits.SelectedItems.Count == 1 && Hits.SelectedItem is HitItem h)
                S.Point(h.Hit.At, this);
        }
        void HitOpen(object s, MouseButtonEventArgs e)
        {
            if (!InBox(e.OriginalSource) && Under<HitItem>(e.OriginalSource) is { } h)
                W.Inspect(h.Hit.At);
        }
        void HitKey(object s, KeyEventArgs e)
        {
            if (InBox(e.OriginalSource) || Hits.SelectedItem is not HitItem h)
                return;
            if (e.Key == Key.Enter)
                W.Inspect(h.Hit.At);
            else if (e.Key == Key.Apps)
                Menu(h);
        }
        void HitMenu(object s, MouseButtonEventArgs e)
        {
            if (Under<HitItem>(e.OriginalSource) is { } h)
            {
                if (!Hits.SelectedItems.Contains(h))
                    Hits.SelectedItem = h;
                Menu(h);
            }
        }
        /// <summary>The buttons below the results are about the chosen one, or about the only one.</summary>
        bool Chosen()
        {
            if (Hits.SelectedItem == null && hits.Count == 1)
                Hits.SelectedIndex = 0;
            if (Hits.SelectedItem != null)
                return true;
            S.Say("Choose one of the results first.");
            return false;
        }
        void MakeClick(object s, RoutedEventArgs e)
        {
            if (Chosen())
                W.MakeOf(KeepOne((HitItem)Hits.SelectedItem));
        }
        void KeepClick(object s, RoutedEventArgs e)
        {
            if (Chosen())
                Keep();
        }
        void WritesClick(object s, RoutedEventArgs e)
        {
            if (Chosen() && Hits.SelectedItem is HitItem h)
                W.Watch(h.Hit.At, h.Hit.Before.Length, Watch.Write);
        }
        public void Keep()
        {
            foreach (var h in Hits.SelectedItems.Cast<HitItem>().ToList())
                KeepOne(h);
        }
        internal Kept KeepOne(HitItem h)
        { /* the way was found when the search ended: the game may have moved on */
            var way = h.Own?.Way is { } w && w.Resolve(S.Game) == h.Hit.At ? w : null;
            if (way == null && h.Own?.Way != null)
                Log.Write($"a way led elsewhere: {h.Own.Way} for {h.Hit.At:X}");
            var k = S.Keep(h.Hit.At, h.Hit.Kind, h.Hit.Before.Length, h.Own?.Field != null ? h.Own.Name : null, way);
            if (h.Code != null)
            {
                k.Code = h.Code;
                k.Tick(S.Game);
            }
            return k;
        }
        void Menu(HitItem h) => Ui.Menu(Hits, new Control[] { Ui.Item("Make a cheat of it", () => W.MakeOf(KeepOne(h))), Ui.Item(Hits.SelectedItems.Count > 1 ? $"Keep these {Hits.SelectedItems.Count}" : "Keep this value", Keep), Ui.Item("Open as an object", () => W.Inspect(h.Hit.At)), Acts.Memory(h.Hit.At), new Separator(), Ui.Item("What writes this?", () => W.Watch(h.Hit.At, h.Hit.Before.Length, Watch.Write)), Ui.Item("What reads or writes this?", () => W.Watch(h.Hit.At, h.Hit.Before.Length, Watch.Access)), new Separator(), Ui.Item("Copy address", () => Clipboard.SetText(h.Hit.At.ToString("X"))) });
    }
}
