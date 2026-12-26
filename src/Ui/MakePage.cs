using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>
    /// From "I see a number in my game" to a cheat with a switch, on one page and in any game: find the number, say what should happen to it,
    /// let it change once. Nothing here needs to know the game, its engine or what an address is.
    /// </summary>
    public sealed class MakePage : PageBase
    {
        readonly record struct Wish(string Name, string Says, string Glyph, string Title, double Lose, double Gain);
        static readonly Wish[] Wishes =
        {
            new("Never goes down", "Health, ammo, money you spend. It can still rise.", "\uEA18", "never goes down", 0, 1),
            new("Never changes", "Stays exactly as it is now, like a timer.", "\uE72E", "never changes", 0, 0),
            new("Goes down half as fast", "Easier, but not a walk in the park.", "\uE74B", "falls half as fast", .5, 1),
            new("Rises 5\u00D7 as fast", "Experience, money, whatever you collect.", "\uE74A", "rises 5\u00D7 as fast", 1, 5),
            new("My own numbers", "Say how much of each loss and gain counts.", "\uE9E9", "counts my way", 1, 1),
        };
        static readonly string[] Usual = { "Health", "Money", "Ammo", "Experience", "Stamina" };

        readonly StackPanel one = new(), two = new(), three = new(); readonly Border[] cards = new Border[3]; readonly TextBlock[] marks = new TextBlock[3], heads = new TextBlock[3]; readonly Border[] rounds = new Border[3];
        SearchPage find; bool bar, others, everyone, told, asking; /* asked again what should happen, with the code already caught or the cheat on */ int wish; string loses = "1", gains = "2"; Kept k; (HitItem hit, byte[] was, string put)? trying; readonly HashSet<long> no = new(); List<(HitItem hit, byte[] was, byte[] put)> half; string shows; long before; int at; string said, typed = "", moved, born, nowhere;
        Debugger.Point point; bool had; long pointAt; readonly Dictionary<long, AiTools.Writer> writers = new(); int looking; string trouble; SavedScript made; CancellationTokenSource way; (int, bool, bool, string, string) chosen; string lasts; int beat; Action live;

        public MakePage()
        {
            var all = new StackPanel { Margin = new Thickness(22, 18, 22, 24), MaxWidth = 780, HorizontalAlignment = HorizontalAlignment.Stretch };
            var again = Ghost("Start over", "Forget this one and make another", Again);
            again.VerticalAlignment = VerticalAlignment.Top;
            all.Children.Add(Bits.Dock((again, Dock.Right), (new StackPanel { Children = { Text("Make a cheat", "H1"), Text("Any number in any game, in three steps.", "Sub") } }, Dock.Left)));
            all.Children.Add(new Border { Height = 14 });
            foreach (var (i, name, body) in new[] { (0, "Find the number", one), (1, "What should happen to it?", two), (2, "Let it change once, and switch the cheat on", three) })
                all.Children.Add(Card(i, name, body));
            Content = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            S.Switched += x => { if (x == made) { if (x.Problem != null) trouble = x.Problem; Draw(); } };
            S.Kept.CollectionChanged += (s, e) => { if (k != null && !S.Kept.Contains(k)) Again(); else if (k == null && IsVisible) Draw(); };
        }

        // ---- the pieces it is drawn from ----

        static TextBlock Text(string s, string style, double size = 0)
        {
            var t = new TextBlock { Text = s, Style = (Style)Bits.Res(style), TextWrapping = TextWrapping.Wrap };
            if (size > 0)
                t.FontSize = size;
            return t;
        }
        static Button Press(string text, string style, string tip, Action a)
        {
            var b = new Button { Content = text, Style = (Style)Bits.Res(style), ToolTip = tip, Height = 32, Padding = new Thickness(16, 0, 16, 0), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            b.Click += (s, e) => a();
            return b;
        }
        static Button Ghost(string text, string tip, Action a) => Press(text, "Ghost", tip, a); static Button Prime(string text, string tip, Action a) => Press(text, "Primary", tip, a);
        static TextBlock Icon(string glyph, double size, string tone)
        {
            var t = new TextBlock { Text = glyph, FontFamily = (FontFamily)Bits.Res("Icons"), FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, tone);
            return t;
        }
        static WrapPanel Row(params UIElement[] l)
        {
            var p = new WrapPanel();
            foreach (var e in l)
            {
                if (e is FrameworkElement f && f.Margin == default)
                    f.Margin = new Thickness(0, 0, 8, 8);
                p.Children.Add(e);
            }
            return p;
        }
        static T Gap<T>(T e, double top) where T : FrameworkElement
        {
            e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom);
            return e;
        }
        TextBox Box(string hint, string name, double width, string text, Action<string> changed, Action enter)
        {
            var b = new TextBox { Style = (Style)Bits.Res("Box"), Tag = hint, Width = width, Height = 34, FontSize = 15, Text = text, FontFamily = (FontFamily)Bits.Res("MonoFont"), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(b, name);
            b.TextChanged += (s, e) => changed(b.Text);
            b.KeyDown += (s, e) => { if (e.Key == Key.Enter) { enter(); e.Handled = true; } };
            return b;
        }
        static RadioButton Pick(string name, string says, string glyph, bool on, string group, Action a)
        {
            var t = new StackPanel { Children = { new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, Text(says, "Desc") } };
            var b = new RadioButton { Style = (Style)Bits.Res("PickCard"), GroupName = group, IsChecked = on, Content = glyph == null ? t : Bits.Dock((Side(Icon(glyph, 18, "AccentText")), Dock.Left), (t, Dock.Left)) };
            AutomationProperties.SetName(b, name);
            b.Click += (s, e) => a();
            return b;
            static TextBlock Side(TextBlock i)
            {
                i.Width = 32;
                i.VerticalAlignment = VerticalAlignment.Top;
                i.Margin = new Thickness(0, 1, 0, 0);
                return i;
            }
        }
        /// <summary>As many next to each other as fit; the last one fills what is left of its row.</summary>
        static Grid Grid_(params UIElement[] l)
        {
            var g = new Grid { Margin = new Thickness(-4, 0, -4, 0), VerticalAlignment = VerticalAlignment.Top };
            foreach (var e in l)
                g.Children.Add(e);
            int had = 0;
            void Fit(int n)
            {
                if (n == had)
                    return;
                had = n;
                g.ColumnDefinitions.Clear();
                g.RowDefinitions.Clear();
                for (int i = 0; i < n; i++)
                    g.ColumnDefinitions.Add(new());
                for (int i = 0; i < l.Length; i += n)
                    g.RowDefinitions.Add(new()
                    {
                        Height = GridLength.Auto
                    });
                for (int i = 0; i < l.Length; i++)
                {
                    Grid.SetColumn(l[i], i % n);
                    Grid.SetRow(l[i], i / n);
                    Grid.SetColumnSpan(l[i], i == l.Length - 1 ? n - i % n : 1);
                }
            }
            Fit(Math.Min(l.Length, 3));
            g.SizeChanged += (s, e) => { if (e.WidthChanged) Fit(Math.Clamp((int)(g.ActualWidth / 215), 1, Math.Min(l.Length, 3))); };
            return g;
        }
        Border Card(int i, string name, StackPanel body)
        {
            marks[i] = new TextBlock { FontSize = 13, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            rounds[i] = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = marks[i], Margin = new Thickness(0, 0, 12, 0) };
            heads[i] = new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var head = Bits.Dock((rounds[i], Dock.Left), (heads[i], Dock.Left));
            body.Margin = new Thickness(40, 10, 0, 0);
            return cards[i] = new Border { Style = (Style)Bits.Res("Group"), Padding = new Thickness(16, 14, 16, 14), Child = new StackPanel { Children = { head, body } } };
        }
        void Mark(int i, bool done, bool now)
        {
            marks[i].Text = done ? "\uE73E" : (i + 1).ToString();
            if (done)
                marks[i].FontFamily = (FontFamily)Bits.Res("Icons");
            else
                marks[i].ClearValue(TextBlock.FontFamilyProperty);
            marks[i].SetResourceReference(TextBlock.ForegroundProperty, done || now ? "OnAccent" : "Muted");
            rounds[i].SetResourceReference(Border.BackgroundProperty, done || now ? "Accent" : "Surface2");
            cards[i].SetResourceReference(Border.BorderBrushProperty, now ? "AccentEdge" : "Line");
            heads[i].SetResourceReference(TextBlock.ForegroundProperty, done || now ? "Text" : "Muted");
        }

        // ---- drawing ----

        void Draw()
        {
            if (S.Game == null)
                return;
            Hook();
            live = null;
            bool have = k != null, done = made != null;
            if ((done || point != null) && !asking)
                told = true;
            int step = !have ? 0 : told ? 2 : 1;
            for (int i = 0; i < 3; i++)
                Mark(i, i < step || done && made.On, i == step);
            one.Children.Clear();
            two.Children.Clear();
            three.Children.Clear();
            two.Visibility = have ? Visibility.Visible : Visibility.Collapsed;
            three.Visibility = have && told ? Visibility.Visible : Visibility.Collapsed;
            if (!have)
            {
                Finding();
                return;
            }
            Named();
            if (told)
            {
                Told();
                if (moved != null)
                    three.Children.Add(Says(moved));
                Going();
            }
            else
                Wanted();
            if (step != at)
            {
                at = step;
                Dispatcher.BeginInvoke(() => cards[step].BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
        void Hook()
        {
            if (find != null)
                return;
            find = W.Panel<SearchPage>("search");
            find.Searched += () => { if (k == null) Draw(); };
            S.TimeChanged += () => { if (k == null && S.Scanner != null) Draw(); };
        }
        UIElement Says(string text, double top = 0, string tone = null)
        {
            var t = Text(text, "Sub", 13);
            t.LineHeight = 19;
            t.Margin = new Thickness(0, top, 0, 10);
            if (tone != null)
                t.SetResourceReference(TextBlock.ForegroundProperty, tone);
            return t;
        }

        void Finding()
        {
            var sc = S.Scanner;
            if (find.Busy)
            {
                one.Children.Add(Says("Looking through the game's memory\u2026"));
                one.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 4 });
                return;
            }
            if (said != null)
                one.Children.Add(Says(said, 0, "AccentText"));
            if (nowhere != null)
            {
                Nowhere(sc.Started ? "Nothing fits any more" : $"{nowhere} stands nowhere in the game", nowhere);
                return;
            }
            if (!sc.Started)
            {
                one.Children.Add(Grid_(Pick("I can see the number", "Health 100, gold 250, ammo 30", "\uE8EF", !bar, "make.kind", () => { bar = false; Draw(); }), Pick("There is only a bar", "A health bar, a timer, how high you are", "\uE9D9", bar, "make.kind", () => { bar = true; Draw(); })));
                if (bar)
                {
                    one.Children.Add(Says("PCEngine remembers the game's whole memory. After that you say whether the bar went up or down, until only one place is left.", 10));
                    one.Children.Add(Row(Prime("Remember everything now", "Takes a few seconds in a big game", () => _ = Look(Match.Unknown, ""))));
                }
                else
                {
                    one.Children.Add(Says("Type it exactly as the game shows it right now.", 10));
                    TextBox b = null;
                    b = Box("100", "The number the game shows now", 150, typed, t => typed = t, Go);
                    one.Children.Add(Row(b, Prime("Find it", "Looks for this number in the whole game", Go), Hold()));
                    one.Children.Add(Moves());
                    void Go()
                    {
                        if (Number(b))
                            _ = Look(Match.Exact, b.Text);
                    }
                    Focus_(b);
                }
                var had = S.Kept.Where(x => x.Kind is not (Kind.Text or Kind.Bytes or Kind.Pointer) && !x.Lost).Take(8).ToList();
                if (had.Count > 0)
                {
                    one.Children.Add(Gap(Text("Or take one you found before", "Section"), 8));
                    one.Children.Add(Row(had.Select(x => Ghost(x.Name + "  " + x.Shown, "Make a cheat of this one", () => Take(x))).ToArray()));
                }
                if (S.Shapes?.Engine is not (null or CppView))
                {
                    one.Children.Add(Gap(Text("This game keeps its names, so some cheats are ready made", "Section"), 8));
                    one.Children.Add(Row(Ghost("Look at the ready cheats", "Found by the names of the game's own classes", () => W.Open("cheats"))));
                }
                return;
            }
            foreach (var h in find.Found.Where(Junk))
                no.Add(h.Hit.At);
            var l = find.Found.Where(h => !no.Contains(h.Hit.At)).ToList();
            bool whole = find.Found.Count(h => h.Own?.Code == null) == sc.Count;
            long n = whole ? l.Count : sc.Count;
            bool few = n > 0 && n <= 8 && l.Count > 0, exact = sc.Mode != Match.Unknown && !bar, deep = sc.Mode == Match.Hidden;
            if (half != null)
            {
                Halved();
                return;
            }
            if (few || trying != null)
            {
                Few(l);
                return;
            }
            if (n <= 8 && !bar && !deep)
            {
                Nowhere(l.Count == 0 && find.Found.Count > 0 ? "It was none of these" : "Nothing fits any more", typed);
                return;
            }
            if (n == 0 || n <= 8)
                one.Children.Add(Says(n == 0 ? "Nothing fits any more. The number may be kept another way: go back a step, or start again as a bar, which also finds numbers that are stored differently." : "It was none of these. Go back a step, or start again as a bar.", 0, "AccentText"));
            else
            {
                // the names of the game often tell at once: then nothing has to be narrowed down
                if (Likely(l))
                    one.Children.Add(Gap(Text("Otherwise narrow it down", "Section"), 8));
                one.Children.Add(new TextBlock { Text = n >= 1000000 ? $"{n / 1e6:0.#} million places could be it" : $"{n:N0} places could be it", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
                one.Children.Add(Says(deep ? "Everything is remembered. Now make the number change in the game and type what it shows. PCEngine keeps what moved along with it, however it is stored." : exact ? "Now make it change in the game: get hurt, spend a little, shoot once. Then type what the game shows." : "Now make it change in the game, then say what happened. While nothing happens, \u201CIt stayed the same\u201D helps too."));
                if (exact && n >= 1000000 && !sc.CanUndo && typed is "0" or "1")
                    one.Children.Add(Says($"{typed} stands nearly everywhere in memory. If you can, get some more in the game first and start again with that number: it is found much sooner."));
                if (exact)
                {
                    TextBox b = null;
                    b = Box("new number", "The number the game shows after it changed", 150, "", t => { }, Go);
                    one.Children.Add(Row(b, Prime("Narrow down", "Keeps only the places that show this now", Go), Hold()));
                    one.Children.Add(Moves());
                    void Go()
                    {
                        if (Number(b))
                        {
                            typed = b.Text;
                            _ = Look(deep ? Match.Hidden : Match.Exact, b.Text);
                        }
                    }
                    Focus_(b);
                }
                else
                    one.Children.Add(Row(Prime("It went down", "Keeps the places that are smaller than before", () => _ = Look(Match.Decreased, "")), Prime("It went up", "Keeps the places that are bigger than before", () => _ = Look(Match.Increased, "")), Ghost("It stayed the same", "Keeps the places that didn't change", () => _ = Look(Match.Unchanged, ""))));
            }
            // copies that always change together: typing more numbers never tells them apart
            if (whole && n is > 8 and <= 300)
            {
                bool stuck = n * 4 > before * 3 || n <= 40;
                if (stuck)
                {
                    one.Children.Add(Says("They may all be copies that change together. Then test them in halves: PCEngine changes half of them a little, and you say whether the game shows it.", 6));
                    one.Children.Add(Row(Ghost("Test half of them", "Changes half of the places a little and puts them back after your answer", () => Halve(l))));
                }
            }
            one.Children.Add(Gap(Back(n == 0 || n <= 8), 4));
        }
        WrapPanel Back(bool asBar)
        {
            var p = Row(Ghost("Go back a step", "The results from before the last search", () => { Undo(); no.Clear(); find.Back(); }), Ghost("Start again", "Forgets this search", () => { bar = false; Again(); }));
            if (asBar)
                p.Children.Add(Ghost("Start again as a bar", "Without the number: only up and down", () => { Again(); bar = true; Draw(); }));
            ((Button)p.Children[0]).IsEnabled = S.Scanner.CanUndo;
            return p;
        }

        /// <summary>What belongs to the player going by its name, when there is something like that.</summary>
        bool Likely(List<HitItem> l)
        {
            var likely = l.Where(h => h.Own?.Score >= 4.5 || h.Own?.Code != null).ToList();
            likely = likely.Where(h => h.Own.Score == likely.Max(x => x.Own.Score)).Take(4).ToList();
            if (likely.Count == 0)
                return false;
            one.Children.Add(new TextBlock { Text = likely.Count == 1 ? "This is most likely it" : "Most likely it is one of these", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            one.Children.Add(Says((S.Scanner.Followed ? "It has a name in the game and changed just as the number did" : "Going by the names, this belongs to the player") + (likely[0].Code is { How: Coder.Way.Times, Key: var k } ? $". The game counts it in {(k == 1000 ? "thousandths" : k == 100 ? "hundredths" : "tenths")}, PCEngine shows it as you see it" : "") + ". Try it: PCEngine changes it a little, and you look whether the game shows that."));
            Rows(likely);
            return true;
        }
        /// <summary>The number isn't kept the way it is shown. Nobody has to know why: the next thing to try is right there.</summary>
        void Nowhere(string title, string v)
        {
            var sc = S.Scanner;
            if (trying != null)
            {
                Few(find.Found.Where(h => !no.Contains(h.Hit.At)).ToList());
                return;
            }
            if (Likely(find.Found.Where(h => !no.Contains(h.Hit.At)).ToList()))
                title = "Otherwise it may be hidden";
            one.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
            one.Children.Add(Says("Some games hide their numbers: they scramble them, or count in thousandths. PCEngine finds those too: it remembers the whole memory while the game shows this number. Then you make it change and type what the game shows, two or three times."));
            TextBox b = null;
            void Go()
            {
                if (!Number(b))
                    return;
                var n = b.Text;
                find.NewClick(null, null);
                typed = n;
                _ = Look(Match.Hidden, n);
            }
            b = Box("100", "The number the game shows now", 150, v, x => { }, Go);
            one.Children.Add(Row(b, Prime("Look for it hidden", "Takes a few seconds in a big game", Go), Hold()));
            var other = new List<UIElement> { Ghost("Try it as a bar", "Says only up or down, for numbers that are stored in another way", () => { Again(); bar = true; Draw(); }) };
            if (sc.Started && sc.CanUndo)
                other.Add(Ghost("Go back a step", "The results from before the last search", () => { nowhere = null; Undo(); no.Clear(); find.Back(); }));
            other.Add(Ghost("Type another number", "If there was a slip", () => { bar = false; Again(); }));
            one.Children.Add(Gap(Row(other.ToArray()), 6));
        }
        /// <summary>A handful is left. Which one the game listens to shows by changing it.</summary>
        void Few(List<HitItem> l)
        {
            if (trying is { } t0)
            {
                one.Children.Add(new TextBlock { Text = $"Does the game show {t0.put} now?", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
                one.Children.Add(Says($"PCEngine changed {(l.Count == 1 ? "the last place that is left" : l.Count > 8 ? "one of the places" : $"one of the {l.Count} places")}. Look at the game. Some games only show it after the next change." + (bar ? " If it was a bar, see whether it jumped." : "")));
                one.Children.Add(Row(Prime("Yes", "This is the number", () => Answer(true)), Prime("No", "Put it back and try the next one", () => Answer(false))));
                return;
            }
            /* a thread's own scratch place is hardly ever the one */
            var stacks = S.Game.Map().Where(r => r.Thread != 0).ToList();
            l = l.OrderBy(h => stacks.Any(r => h.Hit.At >= r.Base && h.Hit.At < r.Base + r.Size)).ToList();
            one.Children.Add(new TextBlock { Text = l.Count == 1 ? "Found it, most likely" : $"{l.Count} places are left", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            one.Children.Add(Says(l.Count == 1 ? "Try it: PCEngine changes it a little, and you look whether the game shows that." : "Games keep copies of a number, for example to draw it. Try them: PCEngine changes one, and you look whether the game shows it."));
            Rows(l);
            one.Children.Add(Gap(Back(false), 6));
        }
        /// <summary>Places to choose from, each with its number as it is now.</summary>
        void Rows(List<HitItem> l)
        {
            var values = new List<(HitItem h, TextBlock t)>();
            foreach (var h in l)
            {
                var v = new TextBlock { FontFamily = (FontFamily)Bits.Res("MonoFont"), FontSize = 16, Width = 130, VerticalAlignment = VerticalAlignment.Center, Text = h.Value, TextTrimming = TextTrimming.CharacterEllipsis };
                v.SetResourceReference(TextBlock.ForegroundProperty, "DNumber");
                values.Add((h, v));
                var buttons = new StackPanel { Orientation = Orientation.Horizontal };
                var t = h == l[0] ? Prime("Try it", "Changes it a little, so that you can look at the game", () => Try(h)) : Ghost("Try it", "Changes it a little, so that you can look at the game", () => Try(h));
                buttons.Children.Add(t);
                buttons.Children.Add(Gap2(Ghost("Take it", "I know that this is the one", () => { Undo(); Keep(h); })));
                var says = Text("", "Desc");
                if (h.Own is { Field: { } field } own)
                {
                    var name = new System.Windows.Documents.Run(Cheats.Nice(field)) { FontWeight = FontWeights.SemiBold };
                    name.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
                    says.Inlines.Add(name);
                    says.Inlines.Add(new System.Windows.Documents.Run("   " + own.Name));
                }
                else
                    says.Text = h.Own?.Name ?? h.KindName;
                says.TextWrapping = TextWrapping.NoWrap;
                says.TextTrimming = TextTrimming.CharacterEllipsis;
                says.Margin = new Thickness(0, 0, 10, 0);
                says.VerticalAlignment = VerticalAlignment.Center;
                says.ToolTip = h.Where;
                var row = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), Child = Bits.Dock((v, Dock.Left), (buttons, Dock.Right), (says, Dock.Left)) };
                row.SetResourceReference(Border.BackgroundProperty, "Surface2");
                row.SetResourceReference(Border.BorderBrushProperty, "Line");
                one.Children.Add(row);
            }
            live = () => { foreach (var (h, t) in values) t.Text = h.Value; };
            static Button Gap2(Button b)
            {
                b.Margin = new Thickness(6, 0, 0, 0);
                return b;
            }
        }
        /// <summary>The same with half of many at once: each answer leaves half as many.</summary>
        async void Halve(List<HitItem> l)
        {
            var g = S.Game;
            Pledge();
            half = new();
            shows = null;
            foreach (var h in l.Take((l.Count + 1) / 2))
            {
                if (!g.TryRead(h.Hit.At, h.Hit.Before.Length, out var was))
                {
                    no.Add(h.Hit.At);
                    continue;
                }
                h.Value = Other(h, was);
                if (g.TryRead(h.Hit.At, was.Length, out var put))
                {
                    half.Add((h, was, put));
                    shows ??= h.Value;
                }
            }
            said = null;
            if (half.Count == 0)
            {
                half = null;
                Draw();
                return;
            }
            var mine = half;
            Draw();
            await Task.Delay(400);
            if (half != mine || S.Game != g)
                return;
            var back = half.Where(x => g.TryRead(x.hit.Hit.At, x.was.Length, out var now) && now.AsSpan().SequenceEqual(x.was)).ToList();
            if (back.Count == 0)
                return;
            foreach (var x in back)
            {
                no.Add(x.hit.Hit.At);
                half.Remove(x);
            }
            if (half.Count > 0)
                return;
            half = null;
            said = $"The game put {(back.Count == 1 ? "that one" : $"those {back.Count}")} back at once, so they are only copies.";
            Draw();
        }
        void Halved()
        {
            bool same = !bar && half.Select(x => x.hit.Value).Distinct().Count() == 1;
            one.Children.Add(new TextBlock { Text = same ? $"Does the game show {shows} now?" : "Did it change in the game?", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            one.Children.Add(Says($"PCEngine changed {(half.Count == 1 ? "one place" : $"{half.Count} places")} a little. Look at the game, then answer: everything is put back right after."));
            one.Children.Add(Row(Prime("Yes", "It is one of these", () => Judge(true)), Prime("No", "It is one of the others", () => Judge(false))));
        }
        void Judge(bool yes)
        {
            if (half == null)
                return;
            var on = half.Select(x => x.hit.Hit.At).ToHashSet();
            Undo();
            foreach (var h in find.Found)
                if (on.Contains(h.Hit.At) != yes)
                    no.Add(h.Hit.At);
            said = null;
            before = long.MaxValue;
            Draw();
        }
        /// <summary>A number near the one that is there, but one that can be told from it.</summary>
        static string Other(HitItem h, byte[] was)
        {
            double v = h.Code?.Decode(BitConverter.ToInt32(was)) ?? Values.Number(h.Hit.Kind, was);
            bool whole = h.Hit.Kind is not (Kind.Float or Kind.Double);
            double to = whole || v >= 5 ? v >= 20 ? Math.Floor(v * .8) : Math.Floor(v) + 5 : v * .5;
            if (h.Hit.Kind == Kind.Byte && to > 255)
                to = 200;
            return to.ToString("0.###", CultureInfo.InvariantCulture);
        }
        /// <summary>The game has used this memory for something else since it was found: what stands there now can't be the number that was typed.</summary>
        bool Junk(HitItem h)
        {
            if (bar || h.Hit.Kind is Kind.Text or Kind.Bytes || trying?.hit == h || S.Game is not { } g)
                return false;
            if (!g.TryRead(h.Hit.At, h.Hit.Before.Length, out var b))
                return true;
            double Of(byte[] x) => h.Code?.Decode(BitConverter.ToInt32(x)) ?? Values.Number(h.Hit.Kind, x);
            double now = Of(b), then = Of(h.Hit.Before);
            return !double.IsFinite(now) || Math.Abs(now) > 1000 * Math.Max(Math.Abs(then), 1000) || now < 0 && then > 0 && now < -10 * then;
        }
        async void Try(HitItem h)
        {
            var g = S.Game;
            if (Junk(h) || !g.TryRead(h.Hit.At, h.Hit.Before.Length, out var was))
            {
                no.Add(h.Hit.At);
                Draw();
                return;
            }
            var put = Other(h, was);
            Runs();
            Pledge();
            h.Value = put;
            trying = (h, was, put);
            said = null;
            Draw();
            await Task.Delay(400);
            if (trying?.hit != h || S.Game != g)
                return;
            // the game writes a copy anew all the time
            if (g.TryRead(h.Hit.At, was.Length, out var now) && now.AsSpan().SequenceEqual(was) && was.Any(b => b != 0))
            {
                trying = null;
                no.Add(h.Hit.At);
                said = "The game put that one back at once, so it is only a copy. Try the next one.";
                Draw();
            }
        }
        /// <summary>A number that is only being tried goes back when the game is let go in the middle of it, too.</summary>
        void Pledge()
        {
            if (!S.Leaving.Contains(Undo))
                S.Leaving.Add(Undo);
        }
        void Undo()
        {
            if (half is { } l)
            {
                half = null;
                foreach (var (h, was, put) in l)
                    try
                    {
                        if (S.Game?.TryRead(h.Hit.At, put.Length, out var now) == true && now.AsSpan().SequenceEqual(put))
                            S.Game.Write(h.Hit.At, was);
                    }
                    catch (BadAddress) { }
            } /* what the game changed meanwhile is the game's */
            if (trying is not { } t)
                return;
            trying = null;
            try
            {
                if (S.Game?.TryRead(t.hit.Hit.At, 1, out _) == true)
                    S.Game.Write(t.hit.Hit.At, t.was);
            }
            catch (BadAddress) { }
        }
        void Answer(bool yes)
        {
            if (trying is not { } t)
                return;
            Undo();
            said = null;
            if (yes)
                Keep(t.hit);
            else
            {
                no.Add(t.hit.Hit.At);
                Draw();
            }
        }
        void Keep(HitItem h)
        {
            int many = S.Kept.Count;
            var x = find.KeepOne(h);
            if (S.Kept.Count > many && h.Own?.Field is { } f && x.Name == h.Own.Name)
                x.Name = Cheats.Nice(f);
            if (S.Kept.Any(o => o != x && o.Name == x.Name))
                x.Name = Free(x.Name);
            Take(x);
            born = S.Kept.Count > many ? x.Name : null;
        }
        /// <summary>What was chosen is only shown: the number it is worked out from takes its place, with everything that was decided already.</summary>
        void Instead(HitItem h)
        {
            var old = k;
            End();
            string name = old.Name, own = h.Own?.Name ?? "another place";
            bool fresh = born != null, named = name != born;
            Keep(h);
            if (fresh && k != old)
            {
                S.Drop(old); /* only now: without its number the page starts over */
                if (named)
                    k.Name = Free(name);
                else if (h.Own?.Field is { } f)
                    born = k.Name = Free(Cheats.Nice(f));
            }
            told = true;
            moved = $"What you chose is only a copy{(find.Found.FirstOrDefault(x => x.Hit.At == old.At)?.Own is { Field: not null } o ? $" ({o.Name})" : "")}: the game works it out anew from {own} each time, and a cheat there wouldn't last. PCEngine took the real one instead. Let it change once more.";
            Begin();
        }
        /// <summary>Begins at the second step, with a number that is known already.</summary>
        public void Take(Kept x)
        {
            Undo();
            End();
            way?.Cancel();
            k = x;
            made = null;
            told = asking = false;
            trouble = null;
            lasts = null;
            moved = null;
            born = null;
            writers.Clear();
            said = null;
            if (x.Code is { Even: false } && wish > 1)
                wish = 0;
            Draw();
        }
        string Free(string name)
        {
            var n = name;
            for (int i = 2; S.Kept.Any(o => o != k && o.Name == n); i++)
                n = $"{name} {i}";
            return n;
        }

        void Named()
        {
            var v = new TextBlock { FontFamily = (FontFamily)Bits.Res("MonoFont"), FontSize = 18, VerticalAlignment = VerticalAlignment.Center, MinWidth = 90 };
            v.SetResourceReference(TextBlock.ForegroundProperty, "DNumber");
            live = () => v.Text = k.Shown;
            live();
            var b = Box("Name", "What to call it", 190, k.Name, t => { }, () => { });
            b.FontFamily = (FontFamily)Bits.Res("UiFont");
            b.IsReadOnly = made != null;
            void Call()
            {
                if (made != null || b.Text.Trim() == "" || b.Text.Trim() == k.Name)
                    return;
                k.Name = Free(b.Text.Trim());
                b.Text = k.Name;
            }
            b.LostKeyboardFocus += (s, e) => Call();
            b.KeyDown += (s, e) => { if (e.Key == Key.Enter) Call(); };
            var other = Ghost("Another number", "Go back to finding", () => { var keep = S.Scanner.Started; k = null; End(); made = null; told = asking = false; way?.Cancel(); Draw(); });
            one.Children.Add(Row(b, v, other));
            if (!told)
                one.Children.Add(Row(Usual.Select(n => { var c = Ghost(n, "Call it " + n, () => { k.Name = Free(n); b.Text = k.Name; Draw(); }); c.Height = 26; c.FontSize = 12; c.Padding = new Thickness(10, 0, 10, 0); return (UIElement)c; }).ToArray()));
        }

        void Wanted()
        {
            bool hidden = k.Code is { Even: false };
            if (trouble != null)
                two.Children.Add(Says(trouble, 0, "Bad"));
            void On()
            {
                if (hidden || Share() != null)
                {
                    asking = false;
                    if (made != null)
                    {
                        Otherwise();
                        return;
                    }
                    told = true;
                }
                Draw();
            }
            two.Children.Add(Grid_(Wishes.Select((w, i) => (w, i)).Where(x => !hidden || x.i < 2).Select(x => (UIElement)Pick(x.w.Name, x.w.Says, x.w.Glyph, wish == x.i, "make.wish", () => { wish = x.i; Draw(); })).ToArray()));
            if (hidden)
            {
                two.Children.Add(Says("This game stores the number scrambled, so it can only be held in place.", 8));
                two.Children.Add(Row(Prime("Next", "To the switch", On)));
                return;
            }
            if (wish == 4)
            {
                two.Children.Add(Says("How much of each change counts: 0 is nothing, 1 as the game has it, 3 three times as much.", 10));
                var a = Box("1", "Of each loss", 80, loses, t => loses = t, () => { });
                var c = Box("1", "Of each gain", 80, gains, t => gains = t, () => { });
                two.Children.Add(Row(Lab("Of each loss"), a, Lab("Of each gain"), c));
            }
            two.Children.Add(Gap(Text("Everyone else", "Section"), 10));
            if (S.Shapes?.Engine is { Interprets: true } e && e.Same(k.At) == null)
            {
                others = everyone = false;
                two.Children.Add(Says("Everyone else stays as they are. This game writes all its numbers with the same code, so PCEngine can't tell which are theirs.", 8));
            }
            else
                two.Children.Add(Grid_(Pick("Stays as it is", "Only you are different", null, !others && !everyone, "make.others", () => { others = everyone = false; Draw(); }), Pick("Loses 10\u00D7 as much", "Enemies fall after a hit or two", null, others, "make.others", () => { others = true; everyone = false; Draw(); }), Pick("The same as me", "Also when PCEngine can't tell who you are", null, everyone, "make.others", () => { everyone = true; others = false; Draw(); })));
            two.Children.Add(Gap(made == null ? Row(Prime("Next", "The last step: let it change once", On)) : Row(Prime("Change it", "The same code, with the new choice", On), Ghost("Leave it as it is", "Back to the cheat", () => { asking = false; (wish, others, everyone, loses, gains) = chosen; trouble = null; Draw(); })), 12));
            static TextBlock Lab(string t)
            {
                var l = Text(t, "Desc", 13);
                l.VerticalAlignment = VerticalAlignment.Center;
                l.Margin = new Thickness(0, 0, 8, 8);
                return l;
            }
        }
        /// <summary>The second step once it is answered: one line, and a way back.</summary>
        void Told()
        {
            var t = Text(Wishes[wish].Name + (wish == 4 ? $": {loses} of each loss, {gains} of each gain" : "") + (k.Code is { Even: false } ? "" : others ? ". Everyone else loses 10\u00D7 as much." : everyone ? ", for everyone." : ". Everyone else stays as they are."), "Sub", 13);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(0, 0, 12, 0);
            t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            two.Children.Add(Bits.Dock((Ghost("Change", "Choose again what should happen", () => { asking = made != null || point != null; chosen = (wish, others, everyone, loses, gains); told = false; trouble = null; Draw(); }), Dock.Right), (t, Dock.Left)));
        }
        AiTools.Share? Share()
        {
            var w = Wishes[wish];
            double l = w.Lose, g = w.Gain;
            if (wish == 4 && (!Of(loses, out l) || !Of(gains, out g)))
            {
                trouble = "How much counts has to be a number, like 0, 0.5 or 3.";
                return null;
            }
            if (l == 1 && g == 1 && !others)
            {
                trouble = "Nothing would be different like this. Choose something else.";
                return null;
            }
            return new(l, g, others ? 10 : 1, 1, everyone);
            static bool Of(string t, out double v) => double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && v is >= 0 and <= 1e6;
        }

        void Going()
        {
            if (trouble != null)
                three.Children.Add(Says(trouble, 0, "Bad"));
            if (k.Lost)
                three.Children.Add(Says("The number is gone from its place: the game moved it, or a level is loading. Find it again if it doesn't come back.", 0, "Bad"));
            if (k.Code is { Even: false })
            {
                var h = new CheckBox { Style = (Style)Bits.Res("Switch"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(h, "The cheat");
                h.IsChecked = k.Held;
                h.Click += (s, e) => { k.Slack = wish == 0 ? 1 : 0; k.Held = h.IsChecked == true; Draw(); };
                three.Children.Add(Row(h, Text($"{k.Name} {Wishes[wish].Title}", "H1", 15)));
                return;
            }
            if (made != null)
            {
                Done();
                return;
            }
            if (point == null)
            {
                three.Children.Add(Says("PCEngine finds the code in the game that changes the number, and puts the cheat right there. Press the button, go to the game and make the number change."));
                three.Children.Add(Row(Prime("Watch it change", "Attaches a debugger to the game while it watches", Begin), Ghost("Do without the code", "Looks at the number 20 times a second instead. Good for most games, but it can't tell you from others, and a blow that takes everything at once may still count.", () => Finish(true))));
                three.Children.Add(Gap(Text("In online games this can get you banned, like every change to a game.", "Desc"), 0));
                return;
            }
            var good = writers.Values.Count(w => w.Problem == null);
            three.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { Pulse(), new TextBlock { Text = good == 0 ? "Watching. Make the number change in the game now." : "Caught. Let it change in other ways too, or switch the cheat on.", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap } } });
            var counts = new List<(AiTools.Writer w, TextBlock t)>();
            foreach (var w in writers.Values)
            {
                var c = Text("", "Desc");
                c.Margin = new Thickness(10, 0, 0, 0);
                c.VerticalAlignment = VerticalAlignment.Center;
                counts.Add((w, c));
                var name = new Button { Style = (Style)Bits.Res("Link"), Content = w.Where, FontSize = 13, Padding = new Thickness(0), ToolTip = "Show this code" };
                name.Click += (s, e) => { W.Open("code"); S.Go(w.Line.At); };
                three.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { Tick_(w.Problem == null), name, c } });
                if (w.Problem != null)
                    three.Children.Add(new Border { Margin = new Thickness(24, 0, 0, 6), Child = Text("Not used: " + w.Problem, "Desc") });
            }
            var was = live;
            live = () => { was?.Invoke(); foreach (var (w, t) in counts) t.Text = w.Count == 1 ? "changed it once" : $"changed it {w.Count:N0} times"; };
            live();
            var on = Prime("Switch the cheat on", "Puts it into the code that was caught", () => Finish(false));
            on.IsEnabled = good > 0;
            three.Children.Add(Gap(Row(on, Ghost("Do without the code", "Looks at the number 20 times a second instead", () => Finish(true)), Ghost("Stop watching", "Changes nothing", () => { End(); Draw(); })), 6));
            static TextBlock Tick_(bool ok)
            {
                var i = Icon(ok ? "\uE73E" : "\uE711", 14, ok ? "AccentText" : "Muted");
                i.Width = 24;
                return i;
            }
            static FrameworkElement Pulse()
            {
                var d = new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center };
                d.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
                d.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, .25, TimeSpan.FromSeconds(.7)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
                return d;
            }
        }
        static string Times(int n) => n == 1 ? "once" : $"{n:N0} times";
        void Done()
        {
            var sw = new CheckBox { Style = (Style)Bits.Res("Switch"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), IsChecked = made.On, LayoutTransform = new ScaleTransform(1.35, 1.35) };
            AutomationProperties.SetName(sw, made.Name);
            sw.Click += (s, e) => { trouble = null; made.On = sw.IsChecked == true; Draw(); };
            var n = Text(made.Name, "H1", 17);
            n.VerticalAlignment = VerticalAlignment.Center;
            var key = Ghost(made.Keys.Count > 0 ? "Key: " + made.KeyText : "Give it a key", "Switches it on and off while the game is in front", () => { });
            key.Click += (s, e) => W.Ask("Press the keys, then Enter. They switch the cheat on and off while the game is in front.", "", key, new Rect(key.RenderSize), t => { if (Shortcut.Parse(t) is not { } q) return "Press a key, alone or with Ctrl, Shift or Alt."; made.Keys.Clear(); made.Keys.Add(new Shortcut { Keys = q, Do = PCEngine.Press.Toggle }); made.Keyed(); Draw(); return null; }, true);
            var tell = (TextBlock)Says("", 10);
            var last = (TextBlock)Says(lasts ?? "", 0);
            three.Children.Add(Bits.Dock((key, Dock.Right), (sw, Dock.Left), (n, Dock.Left)));
            var rest = new StackPanel { Visibility = Visibility.Collapsed, Children = { Says("So far only your own number came through this code. If the others don't lose more, this game keeps their numbers somewhere else."), Row(Ghost("Show cheats for enemies", "What PCEngine found for them by itself", () => { W.Open("cheats"); W.Panel<CheatsPanel>("cheats").Look("enemies"); })) } };
            three.Children.Add(tell);
            three.Children.Add(rest);
            three.Children.Add(last);
            bool code = made.Text.Contains("at={");
            var was = live;
            live = () =>
            {
                was?.Invoke();
                var x = S.Steering.FirstOrDefault(s => s.Place == k.Name);
                var (mine, theirs, _) = x?.At?.Seen ?? default;
                rest.Visibility = made.On && mine > 1 && theirs == 0 && made.Text.Contains("others_lose") ? Visibility.Visible : Visibility.Collapsed;
                last.Text = lasts ?? "";
                last.Visibility = string.IsNullOrEmpty(lasts) ? Visibility.Collapsed : Visibility.Visible;
                tell.Text = !made.On ? "It is off, and the game is as it was." : x == null ? "Switching on\u2026" : code ? (mine + theirs == 0 ? "It is in place. Nothing has changed the number since." : $"Since it is on, your number was about to change {Times(mine)}" + (theirs > 0 ? $", and others' {Times(theirs)}" : "") + ".") + (x.Missed > 0 ? $" Other code changed it {Times(x.Missed)}, which was put right afterwards. \u201CWatch for more\u201D adds that code too." : "") + (x.Note == null ? "" : " " + x.Note) : x.Missed == 0 ? "It is on. The number hasn't changed since." : $"It is on, and has put the number right {Times(x.Missed)}.";
            };
            live();
            three.Children.Add(Row(Prime("Make another", "Start with the next number", Again), Ghost("Watch for more", "Also catch other code that changes this number", More), Ghost("All cheats", "The list with every cheat of this game", () => W.Open("cheats")), Ghost("Submit to PMod", "Opens PMod's page with this cheat filled in. Nothing is sent until you press Create there", () => Submit.Open(S, new[] { made })), Ghost("Delete it", "Takes the cheat away again", Delete)));
        }

        // ---- what the buttons do ----

        static bool Number(TextBox b)
        {
            if (double.TryParse(b.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                b.Text = b.Text.Trim().Replace(',', '.');
                return true;
            }
            W.Say("Type the number the game shows, for example 100.");
            b.Focus();
            return false;
        }
        void Focus_(TextBox b)
        {
            if (IsKeyboardFocusWithin || IsActive_)
                Dispatcher.BeginInvoke(() => { if (b.IsVisible) { b.Focus(); b.SelectAll(); } }, System.Windows.Threading.DispatcherPriority.Input);
        }
        bool IsActive_;
        async Task Look(Match m, string v)
        {
            Undo();
            before = S.Scanner.Started ? S.Scanner.Count : long.MaxValue;
            said = null;
            nowhere = null;
            no.Clear();
            IsActive_ = true;
            try
            {
                await find.Ask(m, v);
                if (m == Match.Exact && S.Game != null && (!S.Scanner.Started || S.Scanner.Count == 0))
                {
                    nowhere = v;
                    Draw();
                }
            }
            finally { IsActive_ = false; Runs(); }
        }
        void Runs()
        {
            if (S.Frozen)
                S.Freeze(false);
        }
        /// <summary>Health that comes back has moved on by the time it is typed, so the game can wait for that long.</summary>
        Button Hold() => S.Frozen ? Ghost("Let the game go on", "It also goes on by itself after the search", () => { Runs(); Draw(); }) : Ghost("Hold the game still", Keymap.Say("Stops the game until you have typed what it shows. While playing, press {freeze}."), () => { said = S.Freeze(true); Draw(); });
        UIElement Moves() => Says(S.Frozen ? "The game stands still. It goes on by itself after the search." : "Does it move by itself, like health that comes back? Hold the game still while you type.", 8);
        void Again()
        {
            Undo();
            End();
            way?.Cancel();
            k = null;
            made = null;
            trouble = null;
            lasts = null;
            said = null;
            nowhere = null;
            typed = "";
            no.Clear();
            writers.Clear();
            wish = 0;
            others = everyone = told = asking = false;
            if (S.Scanner?.Started == true)
                find?.NewClick(null, null);
            Draw();
        }
        void Begin()
        {
            trouble = null;
            Runs();
            try
            {
                had = S.Debugger?.Attached == true;
                var d = S.Debug();
                point = d.Add(k.At, k.Length, Watch.Write);
                pointAt = k.At;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress or NotSupportedException or ArgumentException) { point = null; trouble = $"The game can't be watched: {e.Message} You can still do without the code."; }
            Draw();
        }
        void End()
        {
            if (point == null)
                return;
            var p = point;
            point = null;
            looking++;
            try
            {
                if (S.Debugger?.Attached == true)
                {
                    S.Debugger.Remove(p);
                    if (!had)
                        S.StopDebug();
                }
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { Log.Write("make: " + e.Message); }
        }
        void More()
        {
            if (made == null)
                return;
            made.On = false;
            S.DropCheat(made.Text.Trim());
            made = null;
            Begin();
        }
        /// <summary>The cheat that is there does something else from now on. Its code was caught already, so nothing has to change in the game again.</summary>
        void Otherwise()
        {
            var keys = made.Keys.ToList();
            bool without = !made.Text.Contains("at={");
            if (without && others)
            {
                trouble = "This cheat works without the code, so PCEngine can't tell you from others. Leave it as it is, then press \u201CWatch for more\u201D: that catches the code.";
                asking = true;
                Draw();
                return;
            }
            made.On = false;
            S.DropCheat(made.Text.Trim());
            made = null;
            Finish(without);
            if (made == null || keys.Count == 0)
                return;
            foreach (var x in keys)
                made.Keys.Add(x);
            made.Keyed();
            Draw();
        }
        void Delete()
        {
            if (made == null)
                return;
            made.On = false;
            S.DropCheat(made.Text.Trim());
            made = null;
            writers.Clear();
            Draw();
        }
        /// <summary>New code that wrote the number is looked at aside, because its function has to be read.</summary>
        void Caught()
        {
            if (S.Debugger?.Attached != true)
            {
                point = null;
                trouble = "The watching ended, because the debugger let go of the game.";
                Draw();
                return;
            }
            if (k.At != 0 && k.At != pointAt)
            {
                var old = point;
                S.Debugger.Remove(old);
                point = S.Debugger.Add(k.At, k.Length, Watch.Write);
                pointAt = k.At;
            }
            foreach (var t in point.Touches.Values)
            {
                if (writers.TryGetValue(t.Ip, out var w))
                {
                    if (w != null)
                        w.Count = Math.Max(w.Count, t.Count);
                    continue;
                }
                int me = looking;
                var (at, kind) = (pointAt, k.Kind);
                var g = S.Game;
                if (writers.Values.Any(x => x.Count == 0))
                    continue;
                var same = find?.Found.Select(h => h.Hit.At).ToHashSet();
                var wait = writers[t.Ip] = new()
                {
                    Where = t.Ip.ToString("X"),
                    Problem = "Being looked at\u2026",
                    Line = new(t.Ip, 0)
                };
                Task.Run(() => S.Tools.WriterOf(t, at, kind, same)).ContinueWith(r => Dispatcher.BeginInvoke(() => { if (S.Game != g || !writers.ContainsKey(t.Ip)) return; if (r.IsFaulted) Log.Write("make: " + r.Exception); writers[t.Ip] = r.IsFaulted ? new() { Where = wait.Where, Line = wait.Line, Problem = r.Exception.InnerException.Message } : r.Result; writers[t.Ip].Count = t.Count; if (me != looking) return; if (writers[t.Ip].Source is var real and not 0 && find.Found.FirstOrDefault(h => h.Hit.At == real) is { } better) Instead(better); else Draw(); }));
            }
        }
        void Finish(bool without)
        {
            moved = null;
            trouble = null;
            if (Share() is not { } share)
            {
                told = false;
                Draw();
                return;
            }
            if (without && share is { OthersLose: not 1, Everyone: false })
            {
                trouble = "Without the code PCEngine can't tell you from others. Choose \u201CStays as it is\u201D for everyone else, or watch it change.";
                Draw();
                return;
            }
            End();
            foreach (var x in S.OwnCheats.Where(x => x.On && x.Text.StartsWith($"steer{{{AiTools.Share.Q(k.Name)},")).ToList())
            {
                x.On = false; /* only one can decide about a number */
                moved = $"\u201C{x.Name}\u201D is off now: it was about the same number, and only one cheat can decide about it.";
            }
            var at = without ? null : writers.Values.Where(w => w.Problem == null).Select(w => w.Spelled).Distinct();
            made = S.Keep($"{k.Name} {Wishes[wish].Title}", share.Line(k.Name, at));
            made.Problem = null;
            made.On = true;
            Draw();
            Last();
        }
        /// <summary>A way to the number that still leads there after a restart, looked for once the cheat is on.</summary>
        async void Last()
        {
            if (k.Stable)
            {
                lasts = "Works after a restart of the game too.";
                return;
            }
            way?.Cancel();
            var stop = way = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var (x, g) = (k, S.Game);
            lasts = "Looking for a way to this number that survives a restart\u2026";
            try
            {
                await Task.Delay(2500, stop.Token);
                if (!x.Stable)
                {
                    long to = x.At;
                    var l = await Task.Run(() => Paths.Find(g, to, 4, stop: stop.Token));
                    if (S.Game != g || k != x)
                        return;
                    if (!x.Stable && x.At == to && l.Where(p => p.Resolve(g) == to).OrderBy(p => p.Steps.Length).FirstOrDefault() is { } p)
                        x.MoveTo(p);
                }
                if (k == x)
                    lasts = x.Stable ? "Works after a restart of the game too: PCEngine found a way that leads there again." : Lost();
            }
            catch (OperationCanceledException) { if (k == x && way == stop) lasts = Lost(); }
            catch (Exception e) when (AiTools.Known(e)) { Log.Write("make: " + e.Message); if (k == x) lasts = Lost(); }
            string Lost() => made?.Text.Contains("everyone=true") == true ? "After a restart the code is found again by itself." : "After a restart, find the number again and give it the same name. The cheat then works as before.";
        }

        public override void Beat()
        {
            if (S.Game == null || ++beat % 4 != 0)
                return;
            if (point != null && k != null)
                Caught();
            live?.Invoke();
        }
        public override void Reset()
        {
            trying = null;
            half = null;
            point = null;
            way?.Cancel();
            k = null;
            made = null;
            told = asking = false;
            trouble = null;
            said = null;
            nowhere = null;
            no.Clear();
            writers.Clear();
            if (S.Game != null)
                Draw();
        }
        public override void Shown()
        {
            if (S.Game != null)
                Draw();
        }
    }
}
