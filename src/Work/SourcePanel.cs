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
            <SyntaxDefinition name="Script" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008"><Color name="C" foreground="@DEmpty"/><Color name="K" foreground="@DPointer"/><Color name="T" foreground="@DReal"/><Color name="N" foreground="@DNumber"/><Color name="F" foreground="@DCode"/><Color name="S" foreground="@DText"/>
            <RuleSet><Span color="C" begin="\#"/><Span color="S" begin="&quot;" end="&quot;"><RuleSet><Span begin="\\" end="."/></RuleSet></Span><Span color="S" begin="'" end="'"><RuleSet><Span begin="\\" end="."/></RuleSet></Span><Rule color="K">@\w+|\b(if|elif|else|for|while|break|continue|pass|return|match|when|as|assert|await|breakpoint|class|class_name|const|enum|extends|func|in|is|and|or|not|preload|self|signal|static|super|var|yield|onready|export|tool|setget|true|false|null|local|function|then|end|do|repeat|until|elseif|nil|goto)\b</Rule>
            <Rule color="T">\b(void|bool|int|float|[A-Z]\w*[a-z]\w*)\b</Rule><Rule color="N">\b(0x[0-9a-fA-F]+|\d[\d_]*(\.\d+)?|PI|TAU|INF|NAN)\b</Rule><Rule color="F">\b\w+(?=\()</Rule></RuleSet></SyntaxDefinition>
            """;
        static readonly Dictionary<string, IHighlightingDefinition> scripts = new();
        /// <summary>Colours an editor for the game's language.</summary>
        static Editors() => Skin.Changed += scripts.Clear;
        public static void Speak(TextEditor e, string tongue) { if (tongue == null) return; if (!scripts.TryGetValue(tongue, out var d)) { var text = tongue == "Lua" ? Script.Replace("<Span color=\"C\" begin=\"\\#\"/>", "<Span color=\"C\" multiline=\"true\" begin=\"--\\[\\[\" end=\"\\]\\]\"/><Span color=\"C\" begin=\"--\"/>") : Script; using var r = System.Xml.XmlReader.Create(new StringReader(Skin.Fill(text))); scripts[tongue] = d = HighlightingLoader.Load(r, HighlightingManager.Instance); } e.SyntaxHighlighting = d; }
        public static TextEditor Dress(TextEditor e, string name)
        {
            e.SetResourceReference(Control.FontFamilyProperty, "MonoFont"); e.SetResourceReference(Control.FontSizeProperty, "CodeSize"); e.Background = Brushes.Transparent; e.Foreground = Ui.Brush("Text"); e.LineNumbersForeground = Ui.Brush("DEmpty"); e.Padding = new Thickness(6, 4, 0, 0); var a = e.TextArea; a.SelectionBrush = Ui.Brush("AccentHover").CloneCurrentValue(); a.SelectionBrush.Opacity = 0.35; a.SelectionForeground = null; a.SelectionBorder = null; a.Caret.CaretBrush = Ui.Brush("Text"); e.Options.EnableHyperlinks = false; e.Resources[SystemColors.ControlBrushKey] = Brushes.Transparent; System.Windows.Automation.AutomationProperties.SetName(e, name); return e;
        }
        public static TextEditor ForScript(string name) { var e = Dress(new TextEditor(), name); e.Options.ConvertTabsToSpaces = false; e.Options.IndentationSize = 4; return e; }
        public static bool Expected(Exception e) => e is BadAddress or TimeoutException or NotSupportedException or FormatException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException;
    }

    /// <summary>The game's own scripts, as text, for games that carry theirs. Changing one changes the running game.</summary>
    public sealed class SourcePanel : PageBase
    {
        readonly TextEditor edit = Editors.ForScript("Script source"); readonly TextBlock name = Bits.Label("Text", 12), says = Bits.Label(), empty = Bits.Label("Muted", 12); readonly Button apply, back; readonly Dictionary<long, string> drafts = new(); long id; string real; bool filling, busy; int turn;
        public SourcePanel()
        {
            edit.ShowLineNumbers = true; apply = Bits.Word("Apply", "Run this version in the game", () => _ = Apply()); Keymap.Tip(apply, "Run this version in the game", "source.apply"); back = Bits.Word("Put back", "Return to the script the game came with", () => _ = PutBack()); empty.TextWrapping = TextWrapping.Wrap; empty.TextAlignment = TextAlignment.Center; empty.HorizontalAlignment = HorizontalAlignment.Center; empty.MaxWidth = 340;
            var tools = new StackPanel { Orientation = Orientation.Horizontal }; tools.Children.Add(back); tools.Children.Add(apply); var body = new Grid(); body.Children.Add(edit); body.Children.Add(empty);
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (name, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (body, Dock.Left));
            edit.TextChanged += (s, e) => { if (filling || id == 0) return; if (edit.Text.Replace("\r", "") == real) drafts.Remove(id); else drafts[id] = edit.Text; Buttons(); Say(drafts.ContainsKey(id) ? Keymap.Say("Not in the game yet. {source.apply} applies it.") : ""); };
            Clear();
        }
        IEngine E => S.Speaker; IEngine heard; /* the engine is known now, or another view of the same game was chosen */ public void Ready() { if (heard != E) Reset(); } public string Status => says.Text; public string Body { get => edit.Text; set => edit.Text = value; } public string Title => name.Text; public bool Busy => busy; public int Line => edit.TextArea.Caret.Line;
        void Say(string t, string tone = "Muted") { says.Foreground = Ui.Brush(tone); says.Text = t; says.ToolTip = t == "" ? null : t; }
        void Clear() { id = 0; real = null; filling = true; edit.Text = ""; filling = false; edit.Visibility = Visibility.Collapsed; empty.Visibility = Visibility.Visible; empty.Text = S.Game == null ? "Choose a game first." : E?.Tongue == null ? "This game doesn't carry its scripts as text. Its code is in Code and Pseudocode." : "Pick one of the game's scripts in Classes."; name.Text = ""; Say(""); Buttons(); }
        void Buttons() { apply.IsEnabled = !busy && id != 0 && drafts.ContainsKey(id); back.Visibility = id != 0 && changed ? Visibility.Visible : Visibility.Collapsed; back.IsEnabled = !busy; } bool changed;
        public override void Reset() { heard = E; Editors.Speak(edit, E?.Tongue); turn++; busy = false; drafts.Clear(); Clear(); }
        /// <summary>Shows a class's script, at one of its functions.</summary>
        public async Task Open(ClassInfo c, GameMethod function = null)
        {
            var e = E; if (e?.Tongue == null) return; if (c.Id != id)
            {
                int mine = ++turn; string t = null, why = null; bool was = false; try { (t, why, was) = await Task.Run(() => (e.Source(c.Id), e.SourceWhy, e.Original(c.Id) != null)); } catch (Exception x) when (Editors.Expected(x)) { why = x.Message; } if (mine != turn || E != e) return;
                if (t == null) { Clear(); empty.Text = why ?? c.Name + " belongs to the engine, so it has no script."; return; }
                id = c.Id; real = t; changed = was; filling = true; edit.Text = drafts.GetValueOrDefault(id) ?? t; filling = false; edit.Visibility = Visibility.Visible; empty.Visibility = Visibility.Collapsed; name.Text = c.Name; Say(drafts.ContainsKey(id) ? Keymap.Say("Not in the game yet. {source.apply} applies it.") : ""); Buttons();
            }
            if (function != null) { int line = e.LineOf(function); if (line > 0) Jump(line, function.Name); else Jump(c.Name, function.Name); }
        }
        void Jump(int line, string function)
        {
            if (line > edit.LineCount) return; var l = edit.Document.GetLineByNumber(line); int i = edit.Document.GetText(l).IndexOf(function, StringComparison.Ordinal); if (i >= 0) edit.Select(l.Offset + i, function.Length); else edit.CaretOffset = l.Offset; edit.UpdateLayout(); edit.ScrollToVerticalOffset(Math.Max(0, (line - 3) * edit.TextArea.TextView.DefaultLineHeight)); Say("");
        }
        void Jump(string cls, string function)
        {
            int from = 0; foreach (var part in cls.Split('.').Skip(1)) if (Regex.Match(edit.Text[from..], $@"(?m)^\s*class\s+{Regex.Escape(part)}\b") is { Success: true } i) from += i.Index;
            var m = Regex.Match(edit.Text[from..], $@"(?m)^\s*(?:\w+\s+)*func\s+({Regex.Escape(function)})\s*\("); if (!m.Success) { Say(function + " isn't written in this script. It comes from the one it is built on."); return; }
            edit.Select(from + m.Groups[1].Index, function.Length); int line = edit.Document.GetLineByOffset(from + m.Groups[1].Index).LineNumber; edit.UpdateLayout(); edit.ScrollToVerticalOffset(Math.Max(0, (line - 3) * edit.TextArea.TextView.DefaultLineHeight)); Say("");
        }
        public Task Apply() => id == 0 || !drafts.ContainsKey(id) ? Task.CompletedTask : Write(edit.Text.Replace("\r", ""), "The game runs your version now. It goes back when you close the game or PCEngine lets go of it.");
        public async Task PutBack() { var e = E; long at = id; if (at == 0) return; var t = await Task.Run(() => e.Original(at)); if (t == null || id != at) return; drafts.Remove(at); filling = true; edit.Text = t; filling = false; await Write(t, "The game runs its own version again."); }
        async Task Write(string text, string done)
        {
            var e = E; long at = id; if (busy || e == null) return; busy = true; Buttons(); Say("Compiling it in the game\u2026"); string why = null; bool was = false; try { (why, was) = await Task.Run(() => (e.Rewrite(at, text), e.Original(at) != null)); } catch (Exception x) when (Editors.Expected(x)) { why = x.Message; } if (E != e) return; busy = false;
            if (why == null) { if (drafts.GetValueOrDefault(at)?.Replace("\r", "") == text) drafts.Remove(at); if (id == at) { real = text; changed = was; } } if (id != at) { if (why != null) S.Say(why); Buttons(); return; }
            Buttons(); if (why == null) Say(done, "DReal"); else { Say(why, "Bad"); if (Regex.Match(why, @"^Line (\d+)") is { Success: true } m && int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= edit.LineCount) { edit.ScrollToLine(n); edit.TextArea.Caret.Line = n; } }
        }
    }

    /// <summary>Runs lines in the game's own script language and shows what they answer.</summary>
    public sealed class ConsolePanel : PageBase
    {
        readonly TextEditor line = Editors.ForScript("Line to run"); readonly StackPanel said = new(); readonly ScrollViewer scroll; readonly TextBlock hint = Bits.Label("Faint", 12, true), it = Bits.Label("Faint", 11.5); readonly List<string> past = new(); int at; bool busy;
        public ConsolePanel()
        {
            line.MaxHeight = 120; line.MinHeight = 26; line.VerticalScrollBarVisibility = line.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto; line.Padding = new Thickness(4, 4, 4, 4); hint.IsHitTestVisible = false; hint.Margin = new Thickness(6, 0, 0, 0); scroll = new ScrollViewer { Content = said, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 4, 8, 4) };
            var mark = Bits.Label("Accent", 13, true); mark.Text = ">"; mark.Margin = new Thickness(8, 0, 0, 0); it.Margin = new Thickness(6, 0, 8, 0); var body = new Grid(); body.Children.Add(line); body.Children.Add(hint);
            Content = Bits.Dock((new Border { Child = Bits.Dock((mark, Dock.Left), (it, Dock.Right), (body, Dock.Left)), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0) }, Dock.Bottom), (scroll, Dock.Left));
            line.TextChanged += (s, e) => hint.Visibility = line.Text == "" ? Visibility.Visible : Visibility.Collapsed; line.PreviewKeyDown += Keys; Reset();
        }
        void Keys(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { _ = Run(line.Text); e.Handled = true; }
            else if (e.Key is Key.Up or Key.Down && line.LineCount == 1 && past.Count > 0) { at = Math.Clamp(at + (e.Key == Key.Up ? -1 : 1), 0, past.Count); line.Text = at < past.Count ? past[at] : ""; line.CaretOffset = line.Text.Length; e.Handled = true; }
        }
        IEngine E => S.Speaker; IEngine heard; /* the engine is known now, or another view of the same game was chosen */ public void Ready() { if (heard != E) Reset(); } public string Last { get; private set; } long Here => W.Made<InspectPage>("inspect")?.At ?? 0;
        public override void Reset() { heard = E; var t = E?.Tongue; Editors.Speak(line, t); busy = false; line.IsEnabled = t != null; hint.Text = S.Game == null ? "Choose a game first" : t == null ? "This game has no script language to talk to" : $"{t}: it.health = 500      Shift+Enter: another line"; hint.ToolTip = null; said.Children.Clear(); shown = -1; Beat(); }
        long shown = -1; public override void Beat() { long h = Here; if (h == shown) return; shown = h; var n = h == 0 || E?.Tongue == null ? null : E.Get(E.ClassAt(h))?.Name; it.Text = n == null ? "" : "it = " + n; it.ToolTip = n == null ? null : "In the console, it is the object open in Object"; }
        /// <summary>Runs what was typed; the answer also stays in Last.</summary>
        public async Task Run(string code)
        {
            var e = E; if (code.Trim() == "" || e?.Tongue == null || busy) return; busy = true; Last = null; past.Remove(code); past.Add(code); at = past.Count; line.Text = ""; Add("> " + code.Replace("\n", "\n  "), "Muted"); long h = Here, o = 0; string a, tone = "Text";
            try { (a, o) = await Task.Run(() => { var r = e.Talk(code, h); return (r, e.Meant(r)); }); } catch (Exception x) when (Editors.Expected(x)) { a = x.Message; tone = "Bad"; } if (E != e) return; busy = false; Last = a; Add(a, tone, o);
        }
        void Add(string t, string tone, long o = 0)
        {
            var b = new TextBox { Text = t.Length > 20000 ? t[..20000] + "\u2026" : t, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.Brush(tone), FontFamily = (FontFamily)Bits.Res("MonoFont"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0), MinHeight = 0, Margin = new Thickness(0, 1, 0, 1) }; UIElement row = b;
            if (o != 0) { var open = Bits.Word("Open", "Open this object", () => W.Inspect(o)); row = Bits.Dock((open, Dock.Right), (b, Dock.Left)); } said.Children.Add(row); if (said.Children.Count > 400) said.Children.RemoveAt(0); scroll.ScrollToEnd();
        }
    }
}
