using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCEngine
{
    /// <summary>Bookmarks, and a page to write on for every game.</summary>
    public partial class Session
    {
        public bool Marked(long at) => notes.TryGetValue(at, out var n) && n.Mark; public void Mark(long at)
        {
            if (Game == null || at == 0)
                return;
            var n = NoteAt(at);
            n.Mark = !n.Mark;
            Tidy(at);
            Say(n.Mark ? $"{Label(at) ?? Short(at)} is bookmarked. Names lists it." : "The bookmark is gone.");
        }
        /// <summary>The bookmark after the cursor, and from the last one back to the first.</summary>
        public void NextMark()
        {
            var l = notes.Where(n => n.Value.Mark).Select(n => n.Key).OrderBy(x => x).ToList();
            if (l.Count == 0)
                Say(Keymap.Say("No bookmarks yet. Press {bookmark} to set one."));
            else
                Go(l.Any(x => x > Cursor) ? l.First(x => x > Cursor) : l[0]);
        }
        string page = ""; bool pageNew; DateTime paged; string PageFile => Path.Combine(Folder, Game.Name + ".notes.txt"); public event Action PageRead;
        /// <summary>What the user wrote about this game.</summary>
        public string Page
        {
            get => page; set
            {
                if (value == page || Game == null)
                    return;
                page = value;
                pageNew = true;
                paged = DateTime.UtcNow;
            }
        }
        void LoadPage()
        {
            page = "";
            pageNew = false;
            try
            {
                if (File.Exists(PageFile))
                    page = File.ReadAllText(PageFile);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Your notes couldn't be read: " + e.Message); }
            PageRead?.Invoke();
        }
        /// <summary>Saves the page half a second after the last key, and at once when the game is let go.</summary>
        void SavePage(bool now)
        {
            if (!pageNew || Game == null || !now && (DateTime.UtcNow - paged).TotalSeconds < .5)
                return;
            pageNew = false;
            try
            {
                Disk.Save(PageFile, page);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { pageNew = true; paged = DateTime.UtcNow.AddSeconds(5); Say("Your notes couldn't be saved: " + e.Message); }
        }
        public void AddToPage(string text)
        {
            Page = page + (page == "" || page.EndsWith('\n') ? "" : "\n") + text;
            PageRead?.Invoke();
        }
    }

    public sealed class NotesPanel : PageBase
    {
        readonly TextBox box = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 8), MaxLength = 1 << 20 }; readonly TextBlock hint = new() { Text = "Write down what you find out about this game. Hold Ctrl and click a name or an address to go there.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 10, 14, 0), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top }; bool mine;
        public NotesPanel()
        {
            box.Background = System.Windows.Media.Brushes.Transparent;
            box.SetResourceReference(ForegroundProperty, "Text");
            box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Text");
            box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "Accent");
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
            System.Windows.Automation.AutomationProperties.SetName(box, "Notes about this game");
            Content = new Grid { Children = { box, hint } };
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; if (!mine) S.Page = box.Text; };
            S.PageRead += Reset;
            box.PreviewMouseLeftButtonUp += (s, e) => { if (Keyboard.Modifiers != ModifierKeys.Control) return; int i = box.GetCharacterIndexFromPoint(e.GetPosition(box), false); if (i >= 0 && Word(box.Text, i) is { } w && S.Game != null) { long at = S.Find(w, out var no); if (at != 0) S.Go(at, this); else W.Say(no); } };
        }
        /// <summary>The name or address around a letter: "game.exe+1A20", "Player::Hurt", "7FF6A0".</summary>
        public static string Word(string t, int i)
        {
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(t, @"[\w.:$?@!~+<>]+"))
                if (i >= m.Index && i < m.Index + m.Length)
                    return m.Value.TrimEnd('.', ':', '?', '!');
            return null;
        }
        public override void Reset()
        {
            mine = true;
            box.IsEnabled = S.Game != null;
            box.Text = S.Game == null ? "" : S.Page;
            mine = false;
        }
    }

    /// <summary>What PCEngine recognises in the game's files: random generators, hashes, ciphers, and what the developers left in.</summary>
    public sealed class FindsPanel : PageBase
    {
        public sealed class R
        {
            public Finds.Find F; public Analysis A; public string Sort => F.Sort; public string What => F.What.Replace("\n", " ").Replace("\r", ""); public string Why => F.Why; public string Place => S.Shapes?.Place(F.At) ?? F.At.ToString("X"); public int Uses_ => A.CountTo(F.At); public string Uses => Uses_ == 0 ? "" : Uses_.ToString("N0");
        }
        readonly Table<R> t = new("finds", "Filter what was recognised", r => r.Sort + " " + r.What, new() { Head = "Kind", Path = "Sort", Width = 84, Tone = "Muted", Key = r => r.Sort }, new() { Head = "What", Path = "What", Key = r => r.What }, new() { Head = "Address", Path = "Place", Width = 170, Mono = true, Tone = "Faint", Key = r => r.F.At }, new() { Head = "Uses", Path = "Uses", Width = 48, Tone = "Muted", Right = true, Key = r => r.Uses_ });
        readonly TextBlock why = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 6, 10, 8), FontSize = 11.5, MinHeight = 32 }; bool stale = true, busy;
        public FindsPanel()
        {
            why.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Content = Bits.Dock((why, System.Windows.Controls.Dock.Bottom), (t, System.Windows.Controls.Dock.Left));
            t.Picked += r => { why.Text = r.Why; S.Point(r.F.At, this); };
            t.Open += r => { var u = S.RefsTo(r.F.At).Where(x => x.kind != RefKind.Data).ToList(); if (!r.A.IsCode((int)(r.F.At - r.A.Base)) && u.Count == 1) S.Go(u[0].from, this); else { S.Go(r.F.At, this); if (u.Count > 0) W.Open("refs"); } };
            t.Menu = r => Acts.Address(r.F.At, r.A.IsCode((int)(r.F.At - r.A.Base)));
            S.Studied += a => { stale = true; if (IsVisible) Look(); };
            Reset();
        }
        public override void Reset()
        {
            stale = true;
            why.Text = "";
            t.Set(new());
            t.Empty = S.Game == null ? "" : "Reading the game's code\u2026";
            if (IsVisible)
                Look();
        }
        public override void Shown() => Look();
        async void Look()
        {
            if (busy || !stale || S.Game is not { } p)
                return;
            busy = true;
            try
            {
                while (stale && S.Game == p)
                {
                    stale = false;
                    var l = S.Studies.ToList();
                    var o = await Task.Run(() => l.SelectMany(a => Finds.Of(a).Select(f => new R { F = f, A = a })).ToList());
                    if (S.Game != p)
                        break;
                    t.Set(o.OrderBy(r => r.Sort == "Left in" ? 1 : 0).ThenBy(r => r.Sort).ToList());
                    t.Empty = S.Studying != null || l.Count == 0 ? "Reading the game's code\u2026" : "Nothing well-known was recognised in this game's files.";
                }
            }
            finally { busy = false; }
            if (stale && S.Game != null && S.Game != p)
                Look();
        }
    }

    public sealed partial class AiTools
    {
        string KnownCode(Args a)
        {
            _ = G;
            var l = On(() => S.Studies.ToList());
            if (l.Count == 0)
                return "The game's code is still being read. Ask again in a moment.";
            var find = a.Str("find");
            int max = a.Int("max", 80);
            var all = l.SelectMany(x => Finds.Of(x).Select(f => (x, f))).Where(x => find == null || (x.f.Sort + " " + x.f.What).Contains(find, StringComparison.OrdinalIgnoreCase)).ToList();
            if (all.Count == 0)
                return "Nothing well-known was recognised.";
            var o = new StringBuilder($"{all.Count} recognised{(all.Count > max ? $", the first {max}" : "")}.");
            foreach (var g in all.Take(max).GroupBy(x => (x.f.Sort, x.f.Why)))
            {
                o.Append($"\n{g.Key.Sort}: {g.Key.Why}");
                foreach (var (x, f) in g)
                    o.Append($"\n  {f.What}  {On(() => S.Shapes.Place(f.At))}, {x.CountTo(f.At)} uses");
            }
            return o.ToString();
        }
        string PageOf(Args a)
        {
            _ = G;
            if (a.Str("add") is { } t)
            {
                On(() => S.AddToPage(t));
                return "Written down.";
            }
            return On(() => S.Page) is { Length: > 0 } p ? p : "The page is empty.";
        }
    }
}
