using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace PCEngine
{
    /// <summary>What every text editor in the app shares.</summary>
    static class Editors
    {
        const string Script = """
            <SyntaxDefinition name="Script" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008"><Color name="C" foreground="@Faint"/><Color name="K" foreground="@DPointer"/><Color name="T" foreground="@DReal"/><Color name="N" foreground="@DNumber"/><Color name="F" foreground="@DCode"/><Color name="S" foreground="@DText"/>
            <RuleSet><Span color="C" begin="\#"/><Span color="S" begin="&quot;" end="&quot;"><RuleSet><Span begin="\\" end="."/></RuleSet></Span><Span color="S" begin="'" end="'"><RuleSet><Span begin="\\" end="."/></RuleSet></Span><Rule color="K">@\w+|\b(if|elif|else|for|while|break|continue|pass|return|match|when|as|assert|await|breakpoint|class|class_name|const|enum|extends|func|in|is|and|or|not|preload|self|signal|static|super|var|yield|onready|export|tool|setget|true|false|null|local|function|then|end|do|repeat|until|elseif|nil|goto)\b</Rule>
            <Rule color="T">\b(void|bool|int|float|[A-Z]\w*[a-z]\w*)\b</Rule><Rule color="N">\b(0x[0-9a-fA-F]+|\d[\d_]*(\.\d+)?|PI|TAU|INF|NAN)\b</Rule><Rule color="F">\b\w+(?=\()</Rule></RuleSet></SyntaxDefinition>
            """;
        static readonly Dictionary<string, IHighlightingDefinition> scripts = new();
        /// <summary>Colours an editor for the game's language.</summary>
        static Editors() => Skin.Changed += scripts.Clear;
        public static void Speak(TextEditor e, string tongue)
        {
            if (tongue == null)
                return;
            if (!scripts.TryGetValue(tongue, out var d))
            {
                var text = tongue == "Osiris" ? Script.Replace("<Rule color=\"K\">", "<Rule color=\"T\">\\b\\w*[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\\b</Rule><Rule color=\"F\">\\b\\w+(?=\\()</Rule><Rule color=\"K\">").Replace("begin=\"\\#\"", "begin=\"//\"").Replace("\\b(if|", "\\b(IF|THEN|AND|NOT|PROC|QRY|GoalCompleted|if|").Replace("@\\w+|", "") : tongue is "REDscript" or "Blueprint" ? Script.Replace("begin=\"\\#\"", "begin=\"//\"").Replace("\\b(if|", "\\b(let|switch|case|default|foreach|event|ref|wait|after|new|this|public|private|protected|final|native|opt|out|cb|exec|quest|if|") : tongue == "Lua" ? Script.Replace("<Span color=\"C\" begin=\"\\#\"/>", "<Span color=\"C\" multiline=\"true\" begin=\"--\\[\\[\" end=\"\\]\\]\"/><Span color=\"C\" begin=\"--\"/>") : Script;
                using var r = System.Xml.XmlReader.Create(new StringReader(Skin.Fill(text)));
                scripts[tongue] = d = HighlightingLoader.Load(r, HighlightingManager.Instance);
            }
            e.SyntaxHighlighting = d;
        }
        public static TextEditor Dress(TextEditor e, string name)
        {
            e.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
            e.SetResourceReference(Control.FontSizeProperty, "CodeSize");
            e.Background = Brushes.Transparent;
            e.Foreground = Ui.Brush("Text");
            e.LineNumbersForeground = Ui.Brush("DEmpty");
            e.Padding = new Thickness(6, 4, 0, 0);
            var a = e.TextArea;
            a.SelectionBrush = Ui.Brush("AccentHover").CloneCurrentValue();
            a.SelectionBrush.Opacity = 0.35;
            a.SelectionForeground = null;
            a.SelectionBorder = null;
            a.Caret.CaretBrush = Ui.Brush("Text");
            e.Options.EnableHyperlinks = false;
            e.Resources[SystemColors.ControlBrushKey] = Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(e, name);
            return e;
        }
        public static TextEditor ForScript(string name)
        {
            var e = Dress(new TextEditor(), name);
            e.Options.ConvertTabsToSpaces = false;
            e.Options.IndentationSize = 4;
            return e;
        }
        public static bool Expected(Exception e) => e is BadAddress or TimeoutException or NotSupportedException or FormatException or ArgumentException and not ArgumentNullException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException;
    }

    /// <summary>The game's own scripts, as text, for games that carry theirs. Changing one changes the running game.</summary>
    public sealed class SourcePanel : PageBase
    {
        readonly TextEditor edit = Editors.ForScript("Script source"); readonly TextBlock name = Bits.Label("Text", 12), says = Bits.Label(), empty = Bits.Label("Muted", 12); readonly Button apply, back, before, cheat; readonly TextBox all = new() { Style = (Style)Bits.Res("Box"), Width = 190, Height = 22, FontSize = 11.5, Tag = "Search every script", Margin = new Thickness(0, 0, 6, 0) }; readonly Stack<(ClassInfo c, int at)> past = new(); ClassInfo open; readonly Dictionary<long, string> drafts = new(); long id; string real; bool filling, busy; int turn;
        public SourcePanel()
        {
            edit.ShowLineNumbers = true;
            apply = Bits.Word("Apply", "Run this version in the game", () => _ = Apply());
            Keymap.Tip(apply, "Run this version in the game", "source.apply");
            back = Bits.Word("Put back", "Return to the script the game came with", () => _ = PutBack());
            cheat = Bits.Word("Make a cheat of it", "Keep this change in Cheats, to switch on and off", Cheat);
            cheat.Visibility = Visibility.Collapsed;
            empty.TextWrapping = TextWrapping.Wrap;
            empty.TextAlignment = TextAlignment.Center;
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.MaxWidth = 340;
            before = Bits.Tool("\uE72B", "What was open before", Before);
            Keymap.Tip(before, "What was open before", "source.back");
            before.Visibility = all.Visibility = Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(all, "Search every script");
            all.KeyDown += (s, e) => { if (e.Key == Key.Enter && all.Text.Trim() != "") { _ = Search(all.Text); e.Handled = true; } };
            edit.PreviewMouseLeftButtonUp += (s, e) => { if (Keyboard.Modifiers == ModifierKeys.Control && edit.SelectionLength == 0) _ = Follow(); };
            edit.PreviewMouseRightButtonDown += (s, e) => { if (edit.GetPositionFromPoint(e.GetPosition(edit)) is { } at && edit.SelectionLength == 0) edit.TextArea.Caret.Position = at; };
            edit.MouseRightButtonUp += (s, e) => { if (id == 0) return; Ui.Menu(edit, Menu()); e.Handled = true; };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(all);
            tools.Children.Add(cheat);
            tools.Children.Add(back);
            tools.Children.Add(apply);
            var body = new Grid();
            body.Children.Add(edit);
            body.Children.Add(empty);
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (before, Dock.Left), (name, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (body, Dock.Left));
            edit.TextChanged += (s, e) => { if (filling || id == 0) return; if (edit.Text.Replace("\r", "") == real) drafts.Remove(id); else drafts[id] = edit.Text; Buttons(); Say(drafts.ContainsKey(id) ? Keymap.Say("Not in the game yet. {source.apply} applies it.") : ""); };
            Clear();
        }
        IEngine E => S.Speaker; IEngine heard; /* the engine is known now, or another view of the same game was chosen */ public void Ready()
        {
            if (heard != E)
                Reset();
        }
        public string Status => says.Text; public string Body
        {
            get => edit.Text; set => edit.Text = value;
        }
        public string Title => name.Text; public bool Busy => busy; public int Line => edit.TextArea.Caret.Line;
        void Say(string t, string tone = "Muted")
        {
            says.Foreground = Ui.Brush(tone);
            says.Text = t;
            says.ToolTip = t == "" ? null : t;
        }
        void Clear()
        {
            id = 0;
            open = null;
            all.Visibility = E?.Searches == true ? Visibility.Visible : Visibility.Collapsed;
            real = null;
            filling = true;
            edit.Text = "";
            filling = false;
            edit.Visibility = Visibility.Collapsed;
            empty.Visibility = Visibility.Visible;
            empty.Text = S.Game == null ? "Choose a game first." : E?.Tongue == null ? "This game doesn't carry its scripts as text. Its code is in Code and Pseudocode." : "Pick one of the game's scripts in Classes.";
            name.Text = "";
            Say("");
            Buttons();
        }
        void Buttons()
        {
            apply.IsEnabled = !busy && id != 0 && drafts.ContainsKey(id);
            back.Visibility = id != 0 && changed ? Visibility.Visible : Visibility.Collapsed;
            back.IsEnabled = cheat.IsEnabled = !busy;
            cheat.Visibility = back.Visibility;
        }
        bool changed;
        public override void Reset()
        {
            heard = E;
            Editors.Speak(edit, E?.Tongue);
            turn++;
            busy = false;
            drafts.Clear();
            past.Clear();
            before.Visibility = Visibility.Collapsed;
            Clear();
        }
        /// <summary>Shows a class's script, at one of its functions.</summary>
        public Task Open(ClassInfo c, GameMethod function = null) => Open(c, function, true);
        /// <summary>The name under the cursor.</summary>
        string Here
        {
            get
            {
                if (edit.SelectionLength is > 0 and < 200)
                    return edit.SelectedText.Trim();
                var t = edit.Text;
                int a = edit.CaretOffset, b = a;
                bool In(int i) => i >= 0 && i < t.Length && (char.IsLetterOrDigit(t[i]) || t[i] is '_' or '-' && E is OsirisView);
                while (In(a - 1))
                    a--;
                while (In(b))
                    b++;
                return t[a..b];
            }
        }
        static ClassInfo Find(IEngine e, string name) => name.Length < 2 || char.IsDigit(name[0]) ? null : e.Script(name) ?? e.Classes().FirstOrDefault(c => c.Name == name);
        /// <summary>Opens what a name in the script stands for.</summary>
        public async Task Follow()
        {
            var e = E;
            var n = Here;
            if (e == null || id == 0 || n == "")
                return;
            var c = await Task.Run(() => Find(e, n));
            if (E != e)
                return;
            if (c == null)
                Say($"{n} isn't the name of a script here.");
            else if (c.Id != id)
                await Open(c);
        }
        internal void Point(string name)
        {
            if (edit.Text.IndexOf(name, StringComparison.Ordinal) is >= 0 and var i)
                edit.Select(i + 1, 0);
        }
        public async Task Search(string words)
        {
            var e = E;
            if (e?.Searches != true)
                return;
            Say("Searching\u2026");
            var c = await Task.Run(() => e.Script("?" + words));
            if (E == e)
                await Open(c);
            if (E == e && edit.Text.IndexOf(words.Trim(), edit.Document.GetLineByNumber(1).EndOffset, StringComparison.OrdinalIgnoreCase) is > 0 and var i)
                edit.Select(i, words.Trim().Length);
        }
        public async void Before()
        {
            if (!past.TryPop(out var p))
                return;
            before.Visibility = past.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            await Open(p.c, null, false);
            if (id == p.c.Id && p.at < edit.Text.Length)
            {
                edit.CaretOffset = p.at;
                edit.UpdateLayout();
                edit.ScrollToLine(edit.TextArea.Caret.Line);
            }
        }
        IEnumerable<Control> Menu()
        {
            var n = Here;
            bool any = n.Length > 1;
            yield return Acts.Do(any ? "Open " + (n.Length > 40 ? n[..40] + "\u2026" : n) : "Open this name", "@source.follow", () => _ = Follow(), any);
            if (E?.Searches == true)
                yield return Acts.Do("Search every script for it", "", () => { all.Text = n; _ = Search(n); }, any);
            yield return new Separator();
            yield return Acts.Do("Copy", "Ctrl+C", edit.Copy, edit.SelectionLength > 0);
            yield return Acts.Do("Select all", "Ctrl+A", edit.SelectAll);
        }
        async Task Open(ClassInfo c, GameMethod function, bool keep)
        {
            var e = E;
            if (e?.Tongue == null)
                return;
            if (c.Id != id)
            {
                int mine = ++turn;
                string t = null, why = null;
                bool was = false;
                try
                {
                    (t, why, was) = await Task.Run(() => (e.Source(c.Id), e.SourceWhy, e.Original(c.Id) != null));
                }
                catch (Exception x) when (Editors.Expected(x)) { why = x.Message; }
                if (mine != turn || E != e)
                    return;
                if (t == null)
                {
                    Clear();
                    empty.Text = why ?? c.Name + " belongs to the engine, so it has no script.";
                    return;
                }
                if (keep && open != null)
                {
                    past.Push((open, edit.CaretOffset));
                    before.Visibility = Visibility.Visible;
                }
                open = c;
                id = c.Id;
                real = t;
                changed = was;
                filling = true;
                edit.Text = drafts.GetValueOrDefault(id) ?? t;
                filling = false;
                edit.CaretOffset = 0;
                edit.ScrollToHome();
                edit.Visibility = Visibility.Visible;
                empty.Visibility = Visibility.Collapsed;
                name.Text = c.Name;
                Say(drafts.ContainsKey(id) ? Keymap.Say("Not in the game yet. {source.apply} applies it.") : "");
                Buttons();
            }
            if (function != null)
            {
                int line = e.LineOf(function);
                if (line > 0)
                    Jump(line, function.Name);
                else
                    Jump(c.Name, function.Name);
            }
        }
        void Jump(int line, string function)
        {
            if (line > edit.LineCount)
                return;
            var l = edit.Document.GetLineByNumber(line);
            int i = edit.Document.GetText(l).IndexOf(function, StringComparison.Ordinal);
            if (i >= 0)
                edit.Select(l.Offset + i, function.Length);
            else
                edit.CaretOffset = l.Offset;
            edit.UpdateLayout();
            edit.ScrollToVerticalOffset(Math.Max(0, (line - 3) * edit.TextArea.TextView.DefaultLineHeight));
            Say("");
        }
        void Jump(string cls, string function)
        {
            int from = 0;
            foreach (var part in cls.Split('.').Skip(1))
                if (Regex.Match(edit.Text[from..], $@"(?m)^\s*class\s+{Regex.Escape(part)}\b") is { Success: true } i)
                    from += i.Index;
            var m = Regex.Match(edit.Text[from..], $@"(?m)^\s*(?:\w+\s+)*func\s+({Regex.Escape(function)})\s*\(");
            if (!m.Success)
            {
                Say(function + " isn't written in this script. It comes from the one it is built on.");
                return;
            }
            edit.Select(from + m.Groups[1].Index, function.Length);
            int line = edit.Document.GetLineByOffset(from + m.Groups[1].Index).LineNumber;
            edit.UpdateLayout();
            edit.ScrollToVerticalOffset(Math.Max(0, (line - 3) * edit.TextArea.TextView.DefaultLineHeight));
            Say("");
        }
        /// <summary>Turns what was changed here into a line that does it again, and hands it over to Cheats.</summary>
        async void Cheat()
        {
            var e = E;
            long at = id;
            if (busy || at == 0 || open is not { } c)
                return;
            try
            {
                var line = await Task.Run(() => Changed(e, c));
                if (E != e || id != at)
                    return;
                W.Ask("What does it do?", "", cheat, new Rect(0, 0, 0, 0), t =>
                {
                    if (string.IsNullOrWhiteSpace(t))
                        return "Give it a name, such as No recoil.";
                    t = t.Trim();
                    if (S.Scripts.Any(x => x.Name.Equals(t, StringComparison.OrdinalIgnoreCase)))
                        return $"There is already a script named {t}.";
                    if (line == null)
                        return "This change can't be told apart from the rest of the script.";
                    _ = Hand(t, line);
                    return null;
                });
            }
            catch (Exception x) when (Editors.Expected(x)) { Say(x.Message, "Bad"); }
        }
        /// <summary>The game's own version comes back, and the cheat makes the change from then on.</summary>
        async Task Hand(string title, string line)
        {
            await PutBack();
            if (changed)
                return;
            var it = new SavedScript(S, title, line) { Lua = true, Group = "Cheats" };
            S.Scripts.Add(it);
            S.SaveScripts();
            it.On = true;
            S.Say(title + " is in Cheats now, switched on.");
            for (int i = 0; i < 50 && it.On && it.Problem == null && id != 0; i++)
            {
                await Task.Delay(100);
                if (await Again())
                    break;
            }
        }
        /// <summary>Reads the open script anew; true when it is another than before.</summary>
        internal async Task<bool> Again()
        {
            var e = E;
            long at = id;
            if (at == 0 || busy || drafts.ContainsKey(at))
                return false;
            var (t, was) = await Task.Run(() => (e.Source(at), e.Original(at) != null));
            if (E != e || id != at || t == null || t == real)
                return false;
            real = t;
            changed = was;
            int caret = edit.CaretOffset;
            double top = edit.VerticalOffset;
            filling = true;
            edit.Text = t;
            filling = false;
            edit.CaretOffset = Math.Min(caret, t.Length);
            edit.ScrollToVerticalOffset(top);
            Buttons();
            return true;
        }
        /// <summary>The changes of a script as lines for a cheat: the old text, as much of it as makes it the only one, and the new. Null when it can't be told.</summary>
        internal static string Changed(IEngine e, ClassInfo c)
        {
            string now = e.Source(c.Id), was = e.Original(c.Id);
            if (now == null || was == null)
                return null;
            string[] a = was.Split('\n'), b = now.Split('\n');
            var parts = new List<(int a0, int a1, int b0, int b1)>();
            if (a.Length == b.Length)
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] == b[i])
                        continue;
                    int j = i;
                    while (j < a.Length && a[j] != b[j])
                        j++;
                    parts.Add((i, j, i, j));
                    i = j;
                }
            else
            {
                int s = 0;
                while (s < a.Length && s < b.Length && a[s] == b[s])
                    s++;
                int t = 0;
                while (t < a.Length - s && t < b.Length - s && a[^(t + 1)] == b[^(t + 1)])
                    t++;
                parts.Add((s, a.Length - t, s, b.Length - t));
            }
            var o = new List<string>();
            var so = new Dictionary<string, string>(); /* what each script says after the lines so far */
            foreach (var (a0, a1, b0, b1) in parts)
            {
                var name = e.Within(c.Id, b0 + 1);
                var small = name == null ? null : e.Script(name);
                bool done = false;
                string Out(string s) => string.Join("\n", s.Split('\n').Select(l => l.StartsWith("  ") ? l[2..] : l)); // a function by itself stands two spaces further out
                foreach (var (into, own) in small == null ? new[] { (c.Name, false) } : new[] { (name, true), (c.Name, false) })
                    if (!done && (so.GetValueOrDefault(into) ?? (own ? e.Original(small.Id) : was)) is { } first)
                        for (int more = 0; more < 12 && !done; more++)
                        {
                            if (a0 - more < 0 || a1 + more > a.Length || b1 + more > b.Length)
                                break;
                            string x = string.Join("\n", a[(a0 - more)..(a1 + more)]), y = string.Join("\n", b[(b0 - more)..(b1 + more)]);
                            if (more == 0)
                            {
                                var cut = x.Length - x.TrimStart().Length;
                                if (x[..cut] == y[..Math.Min(cut, y.Length)])
                                {
                                    x = x[cut..];
                                    y = y[cut..];
                                }
                            }
                            if (x.Trim() == "" || y.Trim() == "")
                                continue;
                            if (own && !first.Contains(x))
                                (x, y) = (Out(x), Out(y));
                            if (first.Split(x).Length != 2)
                                continue;
                            so[into] = first.Replace(x, y);
                            o.Add(!x.Contains('\n') && new[] { "// ", "-- ", "# " }.Any(k => y == k + x) ? $"skip({AiTools.Quoted(into)}, {AiTools.Quoted(x)})" : $"rewrite({AiTools.Quoted(into)}, {AiTools.Quoted(x)}, {AiTools.Quoted(y)})");
                            done = true;
                        }
                if (!done)
                    return null;
            }
            return o.Count == 0 ? null : string.Join("; ", o);
        }
        public Task Apply() => id == 0 || !drafts.ContainsKey(id) ? Task.CompletedTask : Write(edit.Text.Replace("\r", ""), "The game runs your version now. It goes back when you close the game or PCEngine lets go of it.");
        public async Task PutBack()
        {
            var e = E;
            long at = id;
            if (at == 0)
                return;
            var t = await Task.Run(() => e.Original(at));
            if (t == null || id != at)
                return;
            drafts.Remove(at);
            filling = true;
            edit.Text = t;
            filling = false;
            await Write(t, "The game runs its own version again.");
        }
        async Task Write(string text, string done)
        {
            var e = E;
            long at = id;
            if (busy || e == null)
                return;
            busy = true;
            Buttons();
            Say("Compiling it in the game\u2026");
            string why = null;
            bool was = false;
            string more = null;
            try
            {
                (why, more, was) = await Task.Run(() => { var bad = e.Rewrite(at, text); var note = e is OsirisView ? e.SourceWhy : null; return (bad, note, e.Original(at) != null); });
            }
            catch (Exception x) when (Editors.Expected(x)) { why = x.Message; }
            if (E != e)
                return;
            busy = false;
            if (why == null)
            {
                if (drafts.GetValueOrDefault(at)?.Replace("\r", "") == text)
                    drafts.Remove(at);
                if (id == at)
                {
                    real = text;
                    changed = was;
                }
            }
            if (id != at)
            {
                if (why != null)
                    S.Say(why);
                Buttons();
                return;
            }
            if (why == null)
                await Again(); /* the game may write a number another way than it was typed */
            Buttons();
            if (why == null)
                Say(more == null ? done : more + " " + done, "DReal");
            else
            {
                Say(why, "Bad");
                if (Regex.Match(why, @"^Line (\d+)") is { Success: true } m && int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= edit.LineCount)
                {
                    edit.ScrollToLine(n);
                    edit.TextArea.Caret.Line = n;
                }
            }
        }
    }

    /// <summary>Runs lines in the game's own script language and shows what they answer.</summary>
    public sealed class ConsolePanel : PageBase
    {
        readonly TextEditor line = Editors.ForScript("Line to run"); readonly StackPanel said = new(); readonly ScrollViewer scroll; readonly TextBlock hint = Bits.Label("Faint", 12, true), it = Bits.Label("Faint", 11.5); readonly List<string> past = new(); int at; bool busy;
        public ConsolePanel()
        {
            line.MaxHeight = 120;
            line.MinHeight = 26;
            line.VerticalScrollBarVisibility = line.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            line.Padding = new Thickness(4, 4, 4, 4);
            hint.IsHitTestVisible = false;
            hint.Margin = new Thickness(6, 0, 0, 0);
            scroll = new ScrollViewer { Content = said, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 4, 8, 4) };
            var mark = Bits.Label("Accent", 13, true);
            mark.Text = ">";
            mark.Margin = new Thickness(8, 0, 0, 0);
            it.Margin = new Thickness(6, 0, 8, 0);
            var body = new Grid();
            body.Children.Add(line);
            body.Children.Add(hint);
            Content = Bits.Dock((new Border { Child = Bits.Dock((mark, Dock.Left), (it, Dock.Right), (body, Dock.Left)), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0) }, Dock.Bottom), (scroll, Dock.Left));
            line.TextChanged += (s, e) => hint.Visibility = line.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            line.PreviewKeyDown += Keys;
            Reset();
        }
        void Keys(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                _ = Run(line.Text);
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down && line.LineCount == 1 && past.Count > 0)
            {
                at = Math.Clamp(at + (e.Key == Key.Up ? -1 : 1), 0, past.Count);
                line.Text = at < past.Count ? past[at] : "";
                line.CaretOffset = line.Text.Length;
                e.Handled = true;
            }
        }
        IEngine E => S.Speaker; IEngine heard; /* the engine is known now, or another view of the same game was chosen */ public void Ready()
        {
            if (heard != E)
                Reset();
        }
        public string Last
        {
            get; private set;
        }
        long Here => W.Made<InspectPage>("inspect")?.At ?? 0;
        public override void Reset()
        {
            heard = E;
            var t = E?.Tongue;
            Editors.Speak(line, t);
            busy = false;
            line.IsEnabled = t != null;
            hint.Text = S.Game == null ? "Choose a game first" : t == null ? "This game has no script language to talk to" : t == "Osiris" ? "Osiris: DB_Players(_)      Shift+Enter: another line" : t == "Blueprint" ? "Unreal: me.K2_GetActorLocation(), it.Health = 500, or a console command: t.MaxFPS 60      Shift+Enter: another line" : t == "REDscript" ? "REDscript: you.GetWorldPosition()      Shift+Enter: another line" : $"{t}: it.health = 500      Shift+Enter: another line";
            hint.ToolTip = null;
            said.Children.Clear();
            shown = -1;
            Beat();
        }
        long shown = -1; public override void Beat()
        {
            long h = Here;
            if (h == shown)
                return;
            shown = h;
            var n = h == 0 || E?.Tongue == null ? null : E.Get(E.ClassAt(h))?.Name;
            it.Text = n == null ? "" : "it = " + n;
            it.ToolTip = n == null ? null : "In the console, it is the object open in Object";
        }
        /// <summary>Runs what was typed; the answer also stays in Last.</summary>
        public async Task Run(string code)
        {
            var e = E;
            if (code.Trim() == "" || e?.Tongue == null || busy)
                return;
            busy = true;
            Last = null;
            past.Remove(code);
            past.Add(code);
            at = past.Count;
            line.Text = "";
            Add("> " + code.Replace("\n", "\n  "), "Muted");
            long h = Here, o = 0;
            string a, tone = "Text";
            try
            {
                (a, o) = await Task.Run(() => { var r = e.Talk(code, h); return (r, e.Meant(r)); });
            }
            catch (Exception x) when (Editors.Expected(x)) { a = x.Message; tone = "Bad"; }
            if (E != e)
                return;
            busy = false;
            Last = a;
            Add(a, tone, o);
        }
        void Add(string t, string tone, long o = 0)
        {
            var b = new TextBox { Text = t.Length > 20000 ? t[..20000] + "\u2026" : t, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.Brush(tone), FontFamily = (FontFamily)Bits.Res("MonoFont"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0), MinHeight = 0, Margin = new Thickness(0, 1, 0, 1) };
            UIElement row = b;
            if (o != 0)
            {
                var open = Bits.Word("Open", "Open this object", () => W.Inspect(o));
                row = Bits.Dock((open, Dock.Right), (b, Dock.Left));
            }
            said.Children.Add(row);
            if (said.Children.Count > 400)
                said.Children.RemoveAt(0);
            scroll.ScrollToEnd();
        }
    }
}
