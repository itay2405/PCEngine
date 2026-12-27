using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>The course: the list of its parts, and one lesson to read and do.</summary>
    public partial class LearnPage
    {
        const double Reading = 13; readonly HashSet<int> unfolded = new(); int hints; bool told; string sought = ""; bool marked; readonly Dictionary<Question, string> said = new(); Border task;

        // ---- small pieces ----
        TextBlock Words(string text, double size = Reading, string tone = "Text")
        {
            var t = Guides.Text(Course.Link.Replace(text, m => $"[{m.Groups[1].Value}|{(m.Groups[2].Value is var to && to.StartsWith("pce:") ? to[4..] : to.StartsWith("https:") ? "web:" + to : to)}]").Replace("**", "*"), Lead, size);
            t.LineHeight = size * 1.5;
            t.Foreground = Ui.Brush(tone);
            return t;
        }
        static TextBlock Icon(string glyph, string tone, double size = 13) => new() { Text = glyph, FontFamily = (FontFamily)Bits.Res("Icons"), FontSize = size, Foreground = Ui.Brush(tone), VerticalAlignment = VerticalAlignment.Center };
        static TextBlock Over(string text) => new() { Text = text, Style = (Style)Bits.Res("Section"), FontSize = 13, Foreground = Ui.Brush("Text"), Margin = new Thickness(0, 18, 0, 6) };
        static Border Card(UIElement child, bool loud = false) => new() { Child = child, Style = (Style)Bits.Res("Group"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 10), BorderBrush = Ui.Brush(loud ? "Accent" : "Line") };
        static ProgressLine Line(double part) => new(part) { Height = 4, Margin = new Thickness(0, 8, 0, 2) };
        /// <summary>A thin bar: how much of the course, or of a part, is done.</summary>
        sealed class ProgressLine : FrameworkElement
        {
            readonly double part;
            public ProgressLine(double part) => this.part = part;
            protected override void OnRender(DrawingContext d)
            {
                d.DrawRoundedRectangle(Ui.Brush("Line"), null, new Rect(0, 0, ActualWidth, ActualHeight), 2, 2);
                if (part > 0)
                    d.DrawRoundedRectangle(Ui.Brush("DReal"), null, new Rect(0, 0, Math.Max(4, ActualWidth * part), ActualHeight), 2, 2);
            }
        }
        IEnumerable<UIElement> Pieces(IEnumerable<Passage> all, bool numbered = true)
        {
            int n = 0;
            foreach (var b in all)
                switch (b.Kind)
                {
                    case Passage.Is.Step or Passage.Is.Point:
                        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
                        var no = new TextBlock { Text = b.Kind == Passage.Is.Point ? "\u2022" : (++n).ToString(), Width = 20, FontSize = Reading, LineHeight = Reading * 1.5, Foreground = Ui.Brush("Faint") };
                        row.Children.Add(no);
                        row.Children.Add(Words(b.Text));
                        yield return row;
                        break;
                    case Passage.Is.Note:
                        yield return new Border { BorderBrush = Ui.Brush("DPointer"), BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(11, 1, 0, 1), Margin = new Thickness(1, 6, 0, 10), Child = Words(b.Text, Reading, "Muted") };
                        break;
                    case Passage.Is.Code:
                        var code = new TextBox { Text = b.Text.Replace("\n", "\r\n"), IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.Brush("Text"), CaretBrush = Brushes.Transparent, FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12, Padding = new Thickness(0), TextWrapping = TextWrapping.Wrap };
                        AutomationProperties.SetName(code, "Lines to copy");
                        yield return new Border { Background = Ui.Brush("Surface2"), CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 8, 8, 8), Margin = new Thickness(0, 4, 0, 10), Child = code };
                        break;
                    case Passage.Is.Table:
                        yield return Table(b.Text);
                        break;
                    case Passage.Is.Picture:
                        yield return Drawn(new Picture(b.Tongue, b.Text));
                        break;
                    default:
                        var t = Words(b.Text);
                        t.Margin = new Thickness(0, 0, 0, 9);
                        yield return t;
                        break;
                }
        }
        /// <summary>A picture in a frame of its own. With several frames there is a way to go through them.</summary>
        static UIElement Drawn(Picture p)
        {
            var all = new StackPanel { Children = { p } };
            var says = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17, Foreground = Ui.Brush("Muted"), VerticalAlignment = VerticalAlignment.Center };
            if (p.Count > 1)
            {
                var count = new TextBlock { FontSize = 11.5, Foreground = Ui.Brush("Faint"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0), MinWidth = 32, TextAlignment = TextAlignment.Center };
                var back = Bits.Tool("\uE76B", "Back", () => p.Go(p.Now - 1));
                var on = Bits.Tool("\uE76C", "Next", () => p.Go(p.Now + 1 < p.Count ? p.Now + 1 : 0));
                void Tell()
                {
                    count.Text = $"{p.Now + 1} of {p.Count}";
                    back.IsEnabled = p.Now > 0;
                    says.Text = p.Says;
                }
                p.Moved += Tell;
                Tell();
                p.Cursor = Cursors.Hand;
                p.MouseLeftButtonUp += (s, e) => p.Go(p.Now + 1 < p.Count ? p.Now + 1 : 0);
                var row = new DockPanel { Margin = new Thickness(-6, 6, 0, 0) };
                row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { back, count, on } });
                row.Children.Add(new Border { Child = says, Margin = new Thickness(8, 0, 0, 0), MinHeight = 36 });
                all.Children.Add(row);
            }
            else if (p.Says != "")
            {
                says.Text = p.Says;
                says.Margin = new Thickness(0, 6, 0, 0);
                all.Children.Add(says);
            }
            return new Border { Child = all, Background = Ui.Brush("Sidebar"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 12, 12, 9), Margin = new Thickness(0, 4, 0, 13) };
        }

        // ---- the list ----
        IEnumerable<Lesson> Ready => Course.All;
        Lesson Next => (Course.Find(progress.Last ?? "") is { } last && !progress.Is(last) ? last : null) ?? Ready.FirstOrDefault(l => !progress.Is(l));
        void Fill()
        {
            Body.Children.Clear();
            task = null;
            if (shown != null)
            {
                Read(shown);
                return;
            }
            var all = Ready.ToList();
            int done = all.Count(progress.Is);
            if (Next is { } next)
            {
                var go = Bits.Prime(done == 0 && progress.Last == null ? "Start" : "Go on", "Open this lesson", () => Show(next));
                go.VerticalAlignment = VerticalAlignment.Center;
                go.Margin = new Thickness(12, 0, 0, 0);
                var what = new StackPanel { Children = { new TextBlock { Text = next.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("Text"), TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = $"Part {next.Part}: {Course.Parts.First(p => p.Number == next.Part).Name}", FontSize = 12, Foreground = Ui.Brush("Muted"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap } } };
                var top = new StackPanel { Children = { Bits.Dock((go, Dock.Right), (what, Dock.Left)), Line((double)done / all.Count), new TextBlock { Text = $"{done} of {all.Count} lessons done", FontSize = 11.5, Foreground = Ui.Brush("Faint"), Margin = new Thickness(0, 5, 0, 0) } } };
                Body.Children.Add(Card(top));
            }
            else
                Body.Children.Add(Card(Words("You did every lesson there is. Take a game nobody has written about, and write down what you find: that is how [known games](https://github.com/itay2405/PCEngine/blob/main/docs/known-games.md) are made.")));
            var box = new TextBox { Style = (Style)FindResource("Box"), Tag = "Search the course", Text = sought, Height = 30 };
            AutomationProperties.SetName(box, "Search in all lessons and your notes");
            var list = new StackPanel();
            var only = Bits.Switch("\uE8A4", "Only the lessons you marked", marked, on => { marked = on; Rows(); });
            Body.Children.Add(new Border { Margin = new Thickness(0, 0, 0, 10), Child = Bits.Dock((only, Dock.Right), (box, Dock.Left)) });
            Body.Children.Add(list);
            box.TextChanged += (s, e) => { sought = box.Text; Rows(); };
            void Rows()
            {
                list.Children.Clear();
                bool looks = sought.Trim().Length > 1 || marked;
                foreach (var p in Course.Parts)
                {
                    var mine = p.Lessons.Where(l => (!marked || progress[l].Marked) && (sought.Trim().Length < 2 || Has(l, sought.Trim()))).ToList();
                    if (looks && mine.Count == 0)
                        continue;
                    bool open = looks || unfolded.Contains(p.Number);
                    var head = new Button { Content = $"{p.Number}  {p.Name}", HorizontalContentAlignment = HorizontalAlignment.Left, FontWeight = FontWeights.SemiBold, Style = (Style)Bits.Res("AskHead"), Tag = open ? "open" : null };
                    int ok = p.Lessons.Count(progress.Is);
                    var how = p.Lessons.Count == 0 ? "being written" : $"{ok} of {p.Lessons.Count}";
                    AutomationProperties.SetName(head, $"Part {p.Number}, {p.Name}, {how}");
                    head.Click += (s, e) => { if (!unfolded.Remove(p.Number)) unfolded.Add(p.Number); Rows(); list.Children.OfType<Grid>().First(g => Equals(g.Tag, p.Number)).Children[0].Focus(); };
                    list.Children.Add(new Grid { Tag = p.Number, Margin = new Thickness(0, 4, 0, 2), Children = { head, new TextBlock { Text = how, FontSize = 11.5, Foreground = Ui.Brush(ok > 0 && ok == p.Lessons.Count ? "DReal" : "Faint"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false } } });
                    if (!open)
                        continue;
                    if (!looks)
                        list.Children.Add(new TextBlock { Text = p.Then, Style = (Style)FindResource("Sub"), Margin = new Thickness(26, 0, 10, 6) });
                    foreach (var l in mine)
                        list.Children.Add(Row(l));
                }
                if (list.Children.Count == 0)
                    list.Children.Add(new TextBlock { Text = marked ? "No lesson is marked. The flag at the top of a lesson marks it." : "No lesson has these words.", Style = (Style)FindResource("Sub"), Margin = new Thickness(2, 6, 0, 0) });
            }
            Rows();
        }
        bool Has(Lesson l, string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => l.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || l.Goal.Contains(w, StringComparison.OrdinalIgnoreCase) || progress[l].Note.Contains(w, StringComparison.OrdinalIgnoreCase) || l.Sections.Values.Any(s => s.Any(b => b.Text.Contains(w, StringComparison.OrdinalIgnoreCase))));
        UIElement Row(Lesson l)
        {
            var o = progress[l];
            bool done = progress.Is(l), half = !done && (o.Done || o.Answered);
            var state = new Grid { Width = 26 };
            if (done)
                state.Children.Add(Icon("\uEC61", o.Skipped && !o.Done ? "Faint" : "DReal", 14));
            else
                state.Children.Add(new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Stroke = Ui.Brush(half ? "DReal" : "Edge"), StrokeThickness = half ? 3 : 1.3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 0, 0, 0) });
            var side = new StackPanel { Orientation = Orientation.Horizontal };
            if (o.Marked)
                side.Children.Add(Icon("\uE7C1", "Warn", 12));
            side.Children.Add(new TextBlock { Text = l.Minutes + " min", FontSize = 11.5, Foreground = Ui.Brush("Faint"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            var b = new Button { Style = (Style)FindResource("Choice"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(16, 0, 0, 3), Content = Bits.Dock((state, Dock.Left), (side, Dock.Right), (new TextBlock { Text = l.Title, FontSize = 12.5, Foreground = Ui.Brush("Text"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }, Dock.Left)), ToolTip = l.Goal, Tag = l };
            AutomationProperties.SetName(b, $"{l.Title}, {l.Minutes} minutes{(done ? ", done" : half ? ", half done" : "")}");
            b.Click += (s, e) => Show(l);
            return b;
        }

        // ---- one lesson ----
        /// <summary>Opens a lesson, or the list.</summary>
        internal void Show(Lesson l)
        {
            if (l != shown)
                (hints, told) = (0, false);
            shown = l;
            if (l != null)
            {
                unfolded.Add(l.Part);
                progress.Last = l.Id;
                progress.Save();
            }
            chosen = true;
            Tab(false);
            Fill();
            Missions.ScrollToTop();
            Enter(l);
        }
        /// <summary>A lesson with everything in it open, for looking it through.</summary>
        internal void Whole(Lesson l)
        {
            Show(l);
            (hints, told) = (3, true);
            Fill();
        }
        static readonly Dictionary<string, string> games = new() { ["practice"] = "Practice game", ["workshop"] = "Workshop", ["assaultcube"] = "AssaultCube", ["daggerfall"] = "Daggerfall Unity", ["rpgdemo"] = "Godot's role-playing demo", ["thrive"] = "Thrive", ["snkrx"] = "SNKRX", ["adarkroom"] = "A Dark Room", ["any"] = "Any game", ["none"] = "No game needed" };
        void Read(Lesson l)
        {
            var o = progress[l];
            var part = Course.Parts.First(p => p.Number == l.Part);
            var back = Bits.Word("All lessons", "Back to the list", () => Show(null));
            back.HorizontalAlignment = HorizontalAlignment.Left;
            var flag = Bits.Switch("\uE7C1", "Mark this lesson, to find it again", o.Marked, on => { o.Marked = on; progress.Save(); });
            Body.Children.Add(Bits.Dock((flag, Dock.Right), (back, Dock.Left)));
            Body.Children.Add(new TextBlock { Text = $"Part {part.Number}, {part.Name}  \u00B7  {l.Minutes} min  \u00B7  {games.GetValueOrDefault(l.Game, l.Game)}", FontSize = 11.5, Foreground = Ui.Brush("Faint"), Margin = new Thickness(0, 14, 0, 4), TextWrapping = TextWrapping.Wrap });
            Body.Children.Add(new TextBlock { Text = l.Title, Style = (Style)FindResource("H1"), TextWrapping = TextWrapping.Wrap });
            var goal = Words(l.Goal, 13.5, "Muted");
            goal.Margin = new Thickness(0, 6, 0, 0);
            Body.Children.Add(goal);
            if (l.Needs.Select(Course.Find).Where(n => n != null && !progress.Is(n)).ToList() is { Count: > 0 } needs)
            {
                var t = Words("Easier after " + string.Join(", ", needs.Select(n => $"[{n.Title}](lesson:{n.Id})")), 12, "Faint");
                t.Margin = new Thickness(0, 6, 0, 0);
                Body.Children.Add(t);
            }
            Body.Children.Add(new Border { Height = 14 });
            foreach (var x in Pieces(l["Why"]))
                Body.Children.Add(x);
            Body.Children.Add(task = Card(null, !o.Done));
            task.Margin = new Thickness(0, 8, 0, 10);
            Task(l);
            Body.Children.Add(Over("What happened"));
            if (o.Done || told || o.Skipped)
                foreach (var x in Pieces(l["What happened"]))
                    Body.Children.Add(x);
            else
            {
                var later = Words("Opens when the task is done. ", 12.5, "Muted");
                later.Inlines.Add(Guides.Link("Read it now", () => { told = true; Fill(); }));
                Body.Children.Add(later);
            }
            if (l.Questions.Count > 0)
                Body.Children.Add(Over(l.Questions.Count == 1 ? "A question" : "Questions"));
            foreach (var q in l.Questions)
                Body.Children.Add(Asked(l, q));
            foreach (var s in new[] { "On your own", "More" }.Where(s => l[s].Count > 0))
            {
                Body.Children.Add(Over(s));
                foreach (var x in Pieces(l[s]))
                    Body.Children.Add(x);
            }
            Body.Children.Add(Over("Your notes"));
            var note = new TextBox { Style = (Style)FindResource("Box"), Text = o.Note, Tag = "What you want to remember", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, MinHeight = 34, Padding = new Thickness(0, 7, 0, 7) };
            AutomationProperties.SetName(note, "Your notes on this lesson");
            note.TextChanged += (s, e) => o.Note = note.Text;
            note.LostKeyboardFocus += (s, e) => progress.Save();
            Body.Children.Add(note);
            var flat = Ready.ToList();
            int at = flat.IndexOf(l);
            var ways = new DockPanel { Margin = new Thickness(0, 20, 0, 8), LastChildFill = false };
            if (at + 1 < flat.Count)
            {
                var n = flat[at + 1];
                var on = progress.Is(l) ? Bits.Prime("Next: " + n.Title, "Open the next lesson", () => Show(n)) : Bits.Word("Next: " + n.Title, "Open the next lesson", () => Show(n));
                DockPanel.SetDock(on, Dock.Right);
                ways.Children.Add(on);
            }
            if (!progress.Is(l) || o.Skipped)
            {
                var know = Bits.Word(o.Skipped ? "Not skipped after all" : "I know this already", o.Skipped ? "Counts it as open again" : "Counts it as done, without the task", () => { o.Skipped = !o.Skipped; progress.Save(); Fill(); });
                ways.Children.Add(know);
            }
            Body.Children.Add(ways);
        }
        /// <summary>The card with the task: its steps, the hints, and whether it was seen done.</summary>
        void Task(Lesson l)
        {
            var o = progress[l];
            var all = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            head.Children.Add(new TextBlock { Text = "Your task", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("Text") });
            if (o.Done)
                head.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { Icon("\uEC61", "DReal"), new TextBlock { Text = "Done", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("DReal"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } } });
            all.Children.Add(head);
            if (Missing(l) is { } way)
                all.Children.Add(way);
            foreach (var x in Pieces(l["Do"]))
                all.Children.Add(x);
            var h = new List<List<Passage>>(); // a hint is its line and whatever stands below it
            foreach (var b in l["Hints"])
                if (b.Kind == Passage.Is.Step)
                    h.Add(new() { b with { Kind = Passage.Is.Text } });
                else if (h.Count > 0)
                    h[^1].Add(b);
            for (int i = 0; i < Math.Min(hints, h.Count); i++)
            {
                var said = new StackPanel { Children = { new TextBlock { Text = i == 2 ? "The answer" : $"Hint {i + 1}", FontSize = 11.5, Foreground = Ui.Brush("Warn"), Margin = new Thickness(0, 0, 0, 1) } } };
                foreach (var x in Pieces(h[i]))
                    said.Children.Add(x);
                all.Children.Add(new Border { BorderBrush = Ui.Brush("Warn"), BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(11, 1, 0, 1), Margin = new Thickness(0, 7, 0, 3), Child = said });
            }
            var foot = new DockPanel { Margin = new Thickness(0, 9, 0, 0), LastChildFill = true };
            if (hints < h.Count && !o.Done)
            {
                var more = Bits.Word(hints == 0 ? "Give me a hint" : hints == 1 ? "Another hint" : "Show me the answer", "Hints get clearer one after the other", () => { hints++; Task(l); });
                DockPanel.SetDock(more, Dock.Left);
                more.Margin = new Thickness(0, 0, 12, 0);
                foot.Children.Add(more);
            }
            if (!o.Done)
                foot.Children.Add(tests.ContainsKey(l.Id) || Named.ContainsKey(l.Id) || l.Room != null
                    ? new TextBlock { Text = "PCEngine is watching the game, and ticks this off by itself.", FontSize = 11.5, Foreground = Ui.Brush("Faint"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }
                    : Left(Bits.Word("I did it", "This is something only you can see", () => Finish(l))));
            if (foot.Children.Count > 0)
                all.Children.Add(foot);
            task.Child = all;
            task.BorderBrush = Ui.Brush(o.Done ? "Line" : "Accent");
        }
        static UIElement Left(FrameworkElement x)
        {
            x.HorizontalAlignment = HorizontalAlignment.Left;
            return x;
        }
        /// <summary>The game a lesson is played in isn't open: a button that opens it, or a word that says so.</summary>
        UIElement Missing(Lesson l)
        {
            UIElement Open(string text, Action a)
            {
                var b = Bits.Prime(text, "Starts it and opens it in PCEngine", a);
                b.HorizontalAlignment = HorizontalAlignment.Left;
                b.Margin = new Thickness(0, 2, 0, 9);
                return b;
            }
            return l.Game switch
            {
                "practice" when !Practice => Open("Open the practice game", () => W.OpenPractice()),
                "workshop" when !Workshop => Open("Open the workshop", () => W.OpenPractice("Workshop64.exe")),
                "assaultcube" when !Arena.Runs(S.Game) => Words("This one is played in AssaultCube, against bots. [How to get and start it](lesson:play-against-bots)", 12.5, "Warn"),
                "daggerfall" when S.Game?.Name != "DaggerfallUnity" => Words(l.Id == "a-dungeon-of-your-own" ? "This one is played in Daggerfall Unity. The steps say how to get it." : "This one is played in Daggerfall Unity. [How to get and start it](lesson:a-dungeon-of-your-own)", 12.5, "Warn"),
                "rpgdemo" or "thrive" or "snkrx" or "adarkroom" when S.Game == null => Words($"This one is played in {games[l.Game]}. It costs nothing, and the steps say how to get it.", 12.5, "Warn"),
                "any" when S.Game == null => Words("Open a game first: [choose one](pce:games).", 12.5, "Warn"),
                _ => null
            };
        }
        UIElement Asked(Lesson l, Question q)
        {
            var all = new StackPanel();
            var card = Card(all);
            void Tell()
            {
                all.Children.Clear();
                var t = Words(q.Text);
                t.Margin = new Thickness(0, 0, 0, 7);
                all.Children.Add(t);
                said.TryGetValue(q, out var was);
                void Take(string x, bool right)
                {
                    said[q] = x;
                    if (right && l.Questions.All(o => said.TryGetValue(o, out var y) && (o.Typed.Count > 0 ? o.Right(y) : o.Choices.First(c => c.right).text == y)))
                    {
                        progress[l].Answered = true;
                        progress.Save();
                        if (progress.Is(l))
                        {
                            Fill();
                            return;
                        }
                    }
                    Tell();
                }
                UIElement Because(bool right, string why) => new DockPanel { Margin = new Thickness(2, 4, 0, 7), Children = { new Border { Child = Icon(right ? "\uE73E" : "\uE711", right ? "DReal" : "Bad", 12), Margin = new Thickness(0, 3, 8, 0), VerticalAlignment = VerticalAlignment.Top }, Words(why == "" ? right ? "Right." : "Not quite." : why, 12.5, "Muted") } };
                if (q.Typed.Count > 0)
                {
                    var box = new TextBox { Style = (Style)FindResource("Box"), Tag = "Your answer", Text = was ?? "", Height = 28, MinWidth = 140 };
                    AutomationProperties.SetName(box, "Your answer");
                    var ok = Bits.Word("Check", "Is it right?", () => { if (box.Text.Trim() != "") Take(box.Text, q.Right(box.Text)); });
                    ok.Margin = new Thickness(7, 0, 0, 0);
                    box.KeyDown += (s, e) => { if (e.Key == Key.Enter) ok.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); };
                    all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, ok } });
                    if (was != null)
                        all.Children.Add(q.Right(was) ? Because(true, q.Because) : Because(false, "Not that. Have another look."));
                    return;
                }
                foreach (var (text, right, because) in q.Choices)
                {
                    bool mine = was == text;
                    var words = Words(text, 12.5);
                    words.IsHitTestVisible = false;
                    var b = new Button { Style = (Style)FindResource("Choice"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(11, 6, 11, 6), Margin = new Thickness(0, 0, 0, 4), Content = words };
                    if (mine)
                        b.BorderBrush = Ui.Brush(right ? "DReal" : "Bad");
                    AutomationProperties.SetName(b, Regex.Replace(text, @"[*`]", ""));
                    b.Click += (s, e) => Take(text, right);
                    all.Children.Add(b);
                    if (mine)
                        all.Children.Add(Because(right, because));
                }
            }
            Tell();
            return card;
        }
        /// <summary>The task of a lesson was seen done.</summary>
        void Finish(Lesson l)
        {
            var o = progress[l];
            o.Done = true;
            progress.Save();
            if (shown == l)
            {
                double at = Missions.VerticalOffset;
                Fill();
                Missions.ScrollToVerticalOffset(at);
            }
            else if (shown == null)
                Fill();
        }

        internal IEnumerable<string> Links => Course.All.SelectMany(l => l.Links).Distinct().Where(x => x.StartsWith("pce:")).Select(x => x[4..]);
        /// <summary>A table: the first line is its heading.</summary>
        FrameworkElement Table(string text)
        {
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            var rows = text.Split('\n').Select(r => r.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray()).ToList();
            for (int c = 0; c < rows.Max(r => r.Length); c++)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int r = 0; r < rows.Count; r++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var line = new Border { BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 0, 0, r == rows.Count - 1 ? 0 : 1) };
                Grid.SetRow(line, r);
                Grid.SetColumnSpan(line, g.ColumnDefinitions.Count);
                g.Children.Add(line);
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var t = Words(rows[r][c]);
                    t.Margin = new Thickness(0, 4, 26, 4);
                    if (r == 0)
                        t.Foreground = Ui.Brush("Muted");
                    Grid.SetRow(t, r);
                    Grid.SetColumn(t, c);
                    g.Children.Add(t);
                }
            }
            var box = new Border { Background = Ui.Brush("Surface2"), CornerRadius = new CornerRadius(6), Padding = new Thickness(13, 5, 0, 5), Margin = new Thickness(0, 4, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, Child = g };
            var cells = g.Children.OfType<TextBlock>().ToList();
            var wants = new double[g.ColumnDefinitions.Count];
            foreach (var t in cells)
            {
                t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                wants[Grid.GetColumn(t)] = Math.Max(wants[Grid.GetColumn(t)], t.DesiredSize.Width);
            }
            var all = new Grid { Children = { box } };
            all.SizeChanged += (o, e) =>
            { // as wide as it wants to be; when there is less room, everyone gives in as far as their longest word
                bool tight = wants.Sum() + 13 > all.ActualWidth;
                box.HorizontalAlignment = tight ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
                for (int c = 0; c < wants.Length; c++)
                    g.ColumnDefinitions[c].Width = tight ? new GridLength(wants[c], GridUnitType.Star) : GridLength.Auto;
                foreach (var t in cells)
                    t.Margin = new Thickness(0, 4, tight ? 14 : 26, 4);
            };
            return all;
        }
        static Lesson Titled(string title) => Course.All.First(l => l.Title == title);
        /// <summary>The lines a lesson gives to copy.</summary>
        internal string Lines(string title) => string.Join("\r\n", Titled(title)["Do"].Where(b => b.Kind == Passage.Is.Code).Select(b => b.Text.Replace("\n", "\r\n")));
        internal bool Did(string title) => progress[Titled(title)].Done;
        public (int done, int all) Progress_ => (Course.All.Count(progress.Is), Course.All.Count());
    }
}
