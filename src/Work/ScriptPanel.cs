using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace PCEngine
{
    /// <summary>A script the user keeps for a game.</summary>
    public class SavedScript : Row
    {
        readonly Session s; string name, text; Script live; public SavedScript(Session s, string name, string text)
        {
            this.s = s;
            this.name = name;
            this.text = text;
        }
        string group = ""; int level; public string Group
        {
            get => group; set
            {
                group = value ?? "";
                s.Regroup();
            }
        }
        public List<Shortcut> Keys = new(); public int Level
        {
            get => level; set
            {
                level = value;
                Tell(nameof(Indent));
            }
        }
        public Thickness Indent => new(level * 12, 0, 0, 0); public string KeyText => string.Join(", ", Keys.Select(k => k.Text)); public void Keyed()
        {
            Tell(nameof(KeyText));
            s.SaveScripts();
        }
        public string Name
        {
            get => name; set
            {
                Set(ref name, string.IsNullOrWhiteSpace(value) ? "Untitled" : value.Trim());
                s.SaveScripts();
            }
        }
        public string Text
        {
            get => text; set
            {
                if (text == value)
                    return;
                text = value;
                s.SaveScripts();
            }
        }
        public Script Live => live;
        /// <summary>Written in Lua: it runs beside the game instead of changing its code, and is on until it ends.</summary>
        public bool Lua
        {
            get; init;
        }
        CancellationTokenSource run; /* its cheats have been looked for and done once */ public volatile bool Ready; /* what it was seen doing, also after it was switched off */ public Proof Proof
        {
            get; private set;
        }
        public string Printed { get; private set; } = ""; readonly StringBuilder fresh = new(); public event Action Prints;
        /// <summary>Done once a Lua script that was switched off has put back what it changed.</summary>
        public Task Ended { get; private set; } = Task.CompletedTask;
        void Start()
        {
            var mine = run = new();
            var ui = Dispatcher.CurrentDispatcher;
            var tools = s.Tools;
            var code = text;
            Ready = false;
            Printed = "";
            lock (fresh)
                fresh.Clear();
            Prints?.Invoke();
            void Show()
            {
                string t;
                lock (fresh)
                {
                    t = fresh.ToString();
                    fresh.Clear();
                }
                if (t == "" || run != mine && run != null)
                    return;
                Printed = (Printed + t) is { Length: > 60000 } l ? l[^40000..] : Printed + t;
                Prints?.Invoke();
            }
            var going = Task.Factory.StartNew(() => tools.Lua(code, t => { bool first; lock (fresh) { if (fresh.Length > 200000) return; first = fresh.Length == 0; fresh.Append(t).Append('\n'); } if (first) ui.BeginInvoke(DispatcherPriority.Background, Show); }, mine.Token, () => Ready = true, p => Proof = p), TaskCreationOptions.LongRunning);
            Ended = going;
            going.ContinueWith(t => ui.BeginInvoke(() =>
            {
                Show();
                var bad = t.IsFaulted ? t.Exception.InnerException.Message : t.Result;
                if (t.IsFaulted)
                    Log.Write("lua: " + t.Exception);
                if (bad != null && (run == mine || run == null))
                {
                    Problem = bad;
                    s.Say(name + ": " + bad);
                }
                if (run != mine)
                {
                    if (bad != null)
                        s.ScriptSwitched(this);
                    return;
                }
                run = null;
                Tell(nameof(On));
                s.ScriptSwitched(this);
            }));
        }
        public bool On
        {
            get => Lua ? run != null : live?.On == true; set
            {
                if (value == On)
                    return;
                if (Lua)
                {
                    if (value)
                    {
                        Problem = null;
                        if (s.Game != null)
                            Start();
                    }
                    else
                    {
                        run.Cancel();
                        run = null;
                    }
                    Tell(nameof(On));
                    s.ScriptSwitched(this);
                    return;
                }
                try
                {
                    if (value)
                    {
                        live = new Script(s.Game, s.Symbols, text);
                        live.Enable();
                        Note();
                        if (live.Notes.Count > 0)
                            s.Say(live.Notes[0]);
                    }
                    else
                        live.Disable();
                }
                catch (Exception e) when (e is ScriptError or AsmError or BadAddress or InvalidOperationException or System.ComponentModel.Win32Exception) { Problem = e.Message; s.Say(name + ": " + e.Message); }
                Tell(nameof(On));
                s.ScriptSwitched(this);
            }
        }
        public string Problem;
        /// <summary>The engine's functions this script changed, and where they were then.</summary>
        public List<(GameMethod m, long at)> Through = new();
        void Note()
        {
            Through.Clear();
            if (s.Shapes?.Engine is { Moves: true } e)
                foreach (var (at, _, _) in live.Written)
                    if (s.FunctionMade(at, true) is { } f && Through.All(t => t.at != f.start) && e.MethodAt(f.start) is { } m)
                        Through.Add((m, f.start));
        }
    }

    public partial class Session
    {
        public ObservableCollection<SavedScript> Scripts { get; } = new(); bool reading; public event Action<SavedScript> Switched; internal void ScriptSwitched(SavedScript s) => Switched?.Invoke(s);
        string ScriptsFile => Path.Combine(Folder, Game.Name + ".scripts.json"); sealed class Stored
        {
            public string Name
            {
                get; set;
            }
            public string Text
            {
                get; set;
            }
            public string Group
            {
                get; set;
            }
            public List<Shortcut> Keys
            {
                get; set;
            }
            public bool Lua
            {
                get; set;
            }
        }
        public void LoadScripts()
        {
            reading = true;
            foreach (var x in Scripts)
                if (x.Lua)
                    x.On = false;
            Scripts.Clear();
            try
            {
                if (Game != null && File.Exists(ScriptsFile))
                    foreach (var x in JsonSerializer.Deserialize<List<Stored>>(File.ReadAllText(ScriptsFile)))
                        Scripts.Add(new SavedScript(this, x.Name ?? "Untitled", x.Text ?? "") { Lua = x.Lua, Group = x.Group, Keys = x.Keys ?? new() });
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("scripts unreadable: " + e.Message); try { File.Copy(ScriptsFile, ScriptsFile + ".bad", true); } catch (IOException) { } Say("Your scripts for this game couldn't be read. The file was kept as .bad."); }
            reading = false;
        }
        public void SaveScripts()
        {
            if (reading || Game == null)
                return;
            try
            {
                Disk.Save(ScriptsFile, JsonSerializer.Serialize(Scripts.Select(x => new Stored { Name = x.Name, Text = x.Text, Group = x.Group, Keys = x.Keys.Count > 0 ? x.Keys : null, Lua = x.Lua }), new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("scripts not saved: " + e.Message); Say("Your scripts couldn't be saved: " + e.Message); }
        }

        /// <summary>A script that runs code of the user's before the instruction at an address, ready to fill in.</summary>
        public string HookText(long at)
        {
            var m = ModuleAt(at);
            var lines = new List<Iced.Intel.Instruction>();
            int len = 0;
            foreach (var i in Code.Decode(Game, at, 12))
            {
                if (len >= 5)
                    break;
                lines.Add(i);
                len += i.Length;
            }
            var bytes = string.Join(" ", Game.Read(at, len).Select(b => b.ToString("X2")));
            var sig = m == null ? null : Code.Signature(Game, m, at);
            var f = m != null && Study(at) is { } st ? st.Function(at).start : FunctionMade(at)?.start ?? 0;
            var lasting = f == 0 ? null : LastingName(f);
            if (lasting != null)
                sig = null;
            string where = lasting != null ? lasting + (at == f ? "" : "+" + (at - f).ToString("X")) : Shapes.Place(at) ?? at.ToString("X"), nl = "\r\n";
            // the replaced instructions, written so they mean the same from their new place
            var body = string.Join(nl, lines.Select(i => "  " + Code.Text(i).Replace(" short ", " "))); // from there a short jump wouldn't reach
            var into = m != null && Study(at) is { } inner ? Enumerable.Range(1, len - 1).Count(k => inner.CountTo(at + k) > 0) : 0;
            var care = into == 0 ? "" : $"// Careful: other code jumps into the lines this replaces, and would land in the middle of the new jump. Hook a few lines earlier or later.{nl}";
            int bar = sig?.IndexOf('|') ?? -1;
            string near = bar < 0 ? "HOOK" : "BLOCK", head = "HOOK";
            if (bar > 0)
            {
                head = $"BLOCK+{Sig.Parse(sig[..bar]).Item1.Length:X}:{nl}HOOK";
                sig = sig.Replace("| ", "");
            } /* Cheat Engine knows no | */
            return $"// {InFunction(at) ?? where}{nl}// Your code runs each time the game gets here, before the line it replaces.{nl}{care}{nl}[ENABLE]{nl}" + (sig != null ? $"aobscanmodule({near},{m.Name},{sig}){nl}" + (bar > 0 ? $"label(HOOK){nl}" : "") : $"define(HOOK,{where}){nl}assert(HOOK,{bytes}){nl}") + $"alloc(newmem,1000,{near}){nl}label(back){nl}{nl}newmem:{nl}  // your code here{nl}{nl}{body}{nl}  jmp back{nl}{nl}{head}:{nl}  jmp newmem{nl}" + (len > 5 ? $"  nop {len - 5:X}{nl}" : "") + $"back:{nl}registersymbol(HOOK){nl}{nl}[DISABLE]{nl}HOOK:{nl}  db {bytes}{nl}unregistersymbol(HOOK){nl}";
        }
    }

    /// <summary>The script editor: a list of the game's scripts, mistakes shown while typing, one switch.</summary>
    public sealed class ScriptPanel : PageBase
    {
        readonly TextEditor edit = new(); readonly ListBox list = new() { Width = 162 }; readonly TextBlock says = Bits.Label(); readonly CheckBox on = new(); readonly TextBlock runs = new() { Text = "Run it", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) }; readonly TextBox prints = new() { IsReadOnly = true, Style = (Style)Bits.Res("Inline"), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, MaxHeight = 160, MinHeight = 60, FontFamily = (FontFamily)Bits.Res("MonoFont"), Padding = new Thickness(8, 4, 8, 4) }; readonly Border printed; readonly ScrollViewer begin = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; SavedScript heard; IHighlightingDefinition assembler; readonly DispatcherTimer check = new() { Interval = TimeSpan.FromMilliseconds(450) }; bool filling;
        const string Colours = """
            <SyntaxDefinition name="Asm" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008"><Color name="C" foreground="@DEmpty"/><Color name="K" foreground="@DPointer"/><Color name="R" foreground="@DReal"/><Color name="N" foreground="@DNumber"/><Color name="L" foreground="@DCode"/><Color name="S" foreground="@DText"/>
            <RuleSet ignoreCase="true"><Span color="C" begin="//"/><Span color="C" multiline="true" begin="\{" end="\}"/><Span color="C" multiline="true" begin="/\*" end="\*/"/><Span color="S" begin="'" end="'"/><Rule color="K">\[(ENABLE|DISABLE)\]|\b(alloc|globalalloc|dealloc|label|define|assert|aobscanmodule|aobscanregion|aobscan|registersymbol|unregistersymbol|createthread|createthreadandwait|readmem|reassemble|fullaccess)(?=\s*\()</Rule><Rule color="L">^\s*[\w.!@+]+:</Rule>
            <Rule color="R">\b([re]?(ax|bx|cx|dx|si|di|bp|sp|ip)|[abcd][lh]|[sd]il|[sb]pl|r(8|9|1[0-5])[dwb]?|[xyz]mm\d+)\b</Rule><Rule color="N">\#\d+|\(float\)-?[\d.]+|\(double\)-?[\d.]+|\b(0x)?[0-9A-F]*\d[0-9A-F]*\b|\?\?</Rule></RuleSet></SyntaxDefinition>
            """;
        public ScriptPanel()
        {
            Editors.Dress(edit, "Script");
            edit.ShowLineNumbers = true;
            edit.Options.ConvertTabsToSpaces = true;
            edit.Options.IndentationSize = 2;
            void Colour()
            {
                using var r = System.Xml.XmlReader.Create(new StringReader(Skin.Fill(Colours)));
                assembler = HighlightingLoader.Load(r, HighlightingManager.Instance);
                Speak();
            }
            Colour();
            Skin.Changed += Colour;
            on.Style = (Style)Bits.Res("Switch");
            Keymap.Tip(on, "Switch the script on in the game", "script.flip");
            on.VerticalAlignment = VerticalAlignment.Center;
            on.Margin = new Thickness(4, 0, 6, 0);
            on.Click += (s, e) => Flip();
            System.Windows.Automation.AutomationProperties.SetName(on, "Script on");
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(Bits.Word("New script", "Start a script", NewMenu));
            tools.Children.Add(Bits.Tool("\uE8AC", "Rename", () => { if (Now is { } x) W.Ask("Rename the script", x.Name, list, new Rect(6, 6, 240, 20), t => { x.Name = t; list.Items.Refresh(); return null; }); }));
            tools.Children.Add(Bits.Tool("\uE74D", "Delete", () => { if (Now is { } x) { x.On = false; S.Scripts.Remove(x); S.SaveScripts(); W.Say($"{x.Name} deleted.", "Undo", () => { S.Scripts.Add(x); S.SaveScripts(); list.SelectedItem = x; }); } }));
            var f = new FrameworkElementFactory(typeof(TextBlock));
            f.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
            f.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            f.SetValue(TextBlock.FontSizeProperty, 12.0);
            list.ItemTemplate = new DataTemplate { VisualTree = f };
            list.ItemsSource = S.Scripts;
            list.BorderThickness = new Thickness(0, 0, 1, 0);
            list.BorderBrush = Ui.Brush("Line");
            System.Windows.Automation.AutomationProperties.SetName(list, "Scripts");
            var left = Bits.Dock((Bits.Strip(tools, true), Dock.Top), (list, Dock.Left));
            says.Margin = new Thickness(6, 0, 0, 0);
            Content = Bits.Dock((new Border { Child = left, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 0, 1, 0) }, Dock.Left), (Bits.Strip(Bits.Dock((on, Dock.Right), (runs, Dock.Right), (says, Dock.Left)), false), Dock.Bottom), (begin, Dock.Top), (printed = new Border { Child = prints, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed }, Dock.Bottom), (edit, Dock.Left));
            list.SelectionChanged += (s, e) => Load();
            edit.TextChanged += (s, e) => { if (filling || Now == null) return; if (Now.On) { says.Text = "The game still runs the version from before. Switch it off and on to use your changes."; } check.Stop(); check.Start(); };
            check.Tick += (s, e) => { check.Stop(); if (Now == null) return; Now.Text = edit.Text; Check(); };
            S.Switched += x => { if (x == Now) { on.IsChecked = x.On; if (x.Problem != null) Bad(x.Problem); else Check(); x.Problem = null; } };
            Load();
        }
        void NewMenu() => Ui.Menu(list, Starters.All.Select(x => (Control)Ui.Item(x.Name, () => Begin(x))).Append(new Separator()).Append(Ui.Item("Empty, in Lua: automate, watch, react", () => Add("New automation", BlankLua, true))).Append(Ui.Item("Empty, in assembler: change the game's code", () => Add("New script", Blank))));
        void Begin(Starters.Starter x) => Add(x.Name, x.Text(x.Name.StartsWith("A key") ? Starters.About(S, "gold", "money", "coin", "ammo", "score") : Starters.About(S, "health", "hp", "life", "ammo")).Replace("\r", "").Replace("\n", "\r\n") + "\r\n", true);
        /// <summary>What is here while no script is open: ways to begin.</summary>
        void Beginning()
        {
            var o = new StackPanel { Margin = new Thickness(16, 14, 16, 14), MaxWidth = 520 };
            o.Children.Add(new TextBlock { Text = "Start a script", Style = (Style)Bits.Res("Section"), Margin = new Thickness(6, 0, 0, 6) });
            void Way(string name, string says, Action act)
            {
                var b = new Button { Style = (Style)Bits.Res("ToolText"), Height = double.NaN, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Content = new StackPanel { Margin = new Thickness(2, 6, 2, 7), Children = { new TextBlock { Text = name, FontSize = 12.5, FontWeight = FontWeights.Medium, Foreground = Ui.Brush("Text"), TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = says, Style = (Style)Bits.Res("Desc") } } } };
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                b.Click += (s, e) => act();
                o.Children.Add(b);
            }
            foreach (var x in Starters.All)
                Way(x.Name, x.Says, () => Begin(x));
            o.Children.Add(new TextBlock { Text = "From nothing", Style = (Style)Bits.Res("Section"), Margin = new Thickness(6, 14, 0, 6) });
            Way("Run your own code at a line of the game", Keymap.Say("Put the cursor on the line in Code first, then press this or {hook}."), () => W.HookScript(S.Cursor));
            Way("Empty script in Lua", "Runs beside the game: automate, watch, react.", () => Add("New automation", BlankLua, true));
            Way("Empty script in assembler", "Changes the game's code while it is on. Cheat Engine's scripts work here too.", () => Add("New script", Blank));
            begin.Content = o;
        }
        void Speak()
        {
            if (Now?.Lua == true)
                Editors.Speak(edit, "Lua");
            else
                edit.SyntaxHighlighting = assembler;
        }
        void Printed()
        {
            prints.Text = heard?.Printed ?? "";
            prints.ScrollToEnd();
            printed.Visibility = prints.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        public string Output => prints.Text;
        const string BlankLua = """
            -- Runs beside the game until it ends or is switched off.
            -- read("Health")   write("Health", 100)   read(0x1F00A0, "float")
            -- for _, e in ipairs(objects("Enemy")) do e.health = 1 end
            -- every(100, function() ... end)   key("F5")   sleep(500)   say("Hello")
            -- pc.search{value=100}   and every other tool, listed by print(pc.help)
            -- function off() ... end   runs when it is switched off

            print("Hello from " .. pc.status{})

            """;
        const string Blank = "[ENABLE]\r\n\r\n\r\n[DISABLE]\r\n"; SavedScript Now => list.SelectedItem as SavedScript;
        public void Pick(SavedScript x) => list.SelectedItem = x;
        public override void Reset()
        {
            if (S.Scripts.Count > 0)
                list.SelectedIndex = 0;
            Load();
        }
        public void Add(string name, string text, bool lua = false)
        {
            var x = S.Scripts.FirstOrDefault(s => s.Text == text && s.Name.StartsWith(name));
            if (x == null) // asked for twice, it is the same one; two of one name can't be told apart
            {
                var free = name;
                for (int i = 2; S.Scripts.Any(s => s.Name == free); i++)
                    free = $"{name} {i}";
                x = new SavedScript(S, free, text) { Lua = lua };
                S.Scripts.Add(x);
                S.SaveScripts();
            }
            list.SelectedItem = x;
            int at = text.IndexOf("// your code here");
            if (at >= 0)
            {
                edit.Focus();
                edit.Select(at, 17);
            }
        }
        void Load()
        {
            if (heard != null)
                heard.Prints -= Printed;
            heard = Now;
            if (heard != null)
                heard.Prints += Printed;
            Printed();
            Speak();
            filling = true;
            edit.Text = Now?.Text ?? "";
            edit.IsEnabled = on.IsEnabled = Now != null;
            edit.Visibility = on.Visibility = runs.Visibility = Now != null ? Visibility.Visible : Visibility.Collapsed;
            begin.Visibility = Now == null ? Visibility.Visible : Visibility.Collapsed;
            if (Now == null)
                Beginning();
            on.IsChecked = Now?.On == true;
            filling = false;
            if (Now == null)
            {
                says.Foreground = Ui.Brush("Muted");
                says.Text = S.Game == null ? "Open a game first." : "Scripts are kept for each game.";
                says.ToolTip = null;
            }
            else
                Check();
        }
        public void Flip()
        {
            if (Now == null)
                return;
            Now.Text = edit.Text;
            Now.On = !Now.On;
            on.IsChecked = Now.On;
        }
        void Check()
        {
            if (S.Game == null || Now == null)
                return;
            if (Now.Lua)
            {
                var wrong = AiTools.LuaCheck(Now.Text);
                if (wrong != null && !Now.On)
                {
                    Bad(wrong);
                    return;
                }
                says.ToolTip = null;
                says.Foreground = Ui.Brush(Now.On ? "DReal" : "Muted");
                says.Text = Now.On ? "Running." : Keymap.Say("No mistakes. {script.flip} runs it.");
                return;
            }
            if (Now.On)
            {
                says.Foreground = Ui.Brush("DReal");
                says.Text = "On. " + string.Join(", ", Now.Live.Written.Select(w => $"{w.now.Length} bytes at {S.Short(w.at)}"));
                return;
            }
            if (Now.Text.Trim() == "" || Now.Text == Blank)
            {
                says.Foreground = Ui.Brush("Muted");
                says.Text = "Write under [ENABLE]. Switching off puts the game's code back by itself.";
                return;
            }
            var e = Script.Check(S.Game, S.Symbols, Now.Text);
            if (e != null)
                Bad(e);
            else
            {
                says.Foreground = Ui.Brush("Muted");
                says.Text = Keymap.Say("No mistakes. {script.flip} switches it on.");
            }
        }
        void Bad(string e)
        {
            says.Foreground = Ui.Brush("Bad");
            says.Text = e;
            says.ToolTip = e;
        }
        public string Status => says.Text; public string Body
        {
            get => edit.Text; set => edit.Text = value;
        }
    }
}
