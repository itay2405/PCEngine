using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Something the user can do with a key. Panel: only while that panel has the keyboard. Typing: also while writing text. Bare: also with no game open.</summary>
    public sealed record Command(string Id, string Group, string Name, string Keys, Action Do, string Panel = null, bool Typing = false, bool Bare = false, bool Game = false);

    /// <summary>Which key does what: the defaults, a set that another tool's users know, and the user's own on top.</summary>
    public static class Keymap
    {
        /// <summary>Keys as in other tools, where they differ from PCEngine's own.</summary>
        public static readonly Dictionary<string, Dictionary<string, string>> Sets = new()
        {
            ["PCEngine"] = new(),
            ["IDA"] = new()
            {
                ["go"] = "G",
                ["run"] = "F9",
                ["out"] = "Ctrl+F7",
                ["layout.Debug"] = "Ctrl+3",
                ["panel.strings"] = "Shift+F12",
                ["panel.functions"] = "Shift+F3",
                ["panel.names"] = "Shift+F4",
                ["panel.stops"] = "Ctrl+Alt+B",
                ["stop"] = "Ctrl+F2",
                ["bookmark"] = "Alt+M",
                ["panel.notes"] = "Ctrl+Shift+N",
                ["find.text"] = "Alt+T",
                ["find.number"] = "Alt+I",
                ["find.bytes"] = "Alt+B",
                ["panel.calls"] = "Ctrl+F12"
            },
            ["x64dbg"] = new()
            {
                ["out"] = "Ctrl+F9",
                ["comment"] = ";",
                ["name"] = "N / Shift+;",
                ["go"] = "Ctrl+G",
                ["edit"] = "Space",
                ["graph"] = "G",
                ["panel.stops"] = "Alt+B",
                ["panel.log"] = "Alt+L",
                ["panel.modules"] = "Alt+E",
                ["panel.map"] = "Alt+M",
                ["panel.stack"] = "Alt+K",
                ["panel.threads"] = "Alt+T",
                ["panel.code"] = "Alt+C",
                ["bookmark"] = "Ctrl+D",
                ["panel.strings"] = "Shift+D",
                ["find.text"] = "Ctrl+F",
                ["find.bytes"] = "Ctrl+B",
                ["panel.search"] = ""
            },
            ["Cheat Engine"] = new()
            {
                ["stop"] = "F5",
                ["pseudo"] = "Ctrl+Shift+P",
                ["go"] = "Ctrl+G",
                ["edit"] = "Space",
                ["graph"] = "Ctrl+Shift+G",
                ["panel.script"] = "Ctrl+Alt+A",
                ["panel.hex"] = "Ctrl+M",
                ["bookmark"] = "Ctrl+B",
                ["panel.modules"] = "Ctrl+Alt+M",
                ["panel.strings"] = "Ctrl+Alt+S",
                ["group"] = "Ctrl+Alt+G"
            }
        };
        public static IReadOnlyList<Command> All = Array.Empty<Command>(); /// <summary>A key was changed: labels that name one are renewed.</summary>
        public static event Action Changed; public static void Tell() => Changed?.Invoke();
        static readonly Dictionary<Key, string> names = new() { [Key.OemSemicolon] = ";", [Key.OemComma] = ",", [Key.OemPeriod] = ".", [Key.OemPlus] = "=", [Key.OemMinus] = "-", [Key.OemOpenBrackets] = "[", [Key.Oem6] = "]", [Key.Oem5] = "\\", [Key.OemQuestion] = "/", [Key.Oem3] = "`", [Key.OemQuotes] = "'", [Key.Delete] = "Del", [Key.Escape] = "Esc", [Key.Back] = "Backspace", [Key.Return] = "Enter", [Key.Prior] = "PageUp", [Key.Next] = "PageDown", [Key.Insert] = "Ins", [Key.Snapshot] = "PrintScreen", [Key.Add] = "Num+", [Key.Subtract] = "Num-", [Key.Multiply] = "Num*", [Key.Divide] = "Num/", [Key.Decimal] = "Num." };
        static readonly HashSet<Key> silent = new() { Key.LeftCtrl, Key.RightCtrl, Key.LeftShift, Key.RightShift, Key.LeftAlt, Key.RightAlt, Key.LWin, Key.RWin, Key.System, Key.None, Key.ImeProcessed, Key.DeadCharProcessed, Key.CapsLock, Key.NumLock };

        /// <summary>A key with what is held down with it, as words; null for a key that can't be one by itself.</summary>
        public static string Text(ModifierKeys m, Key k)
        {
            if (silent.Contains(k))
                return null;
            var n = k is >= Key.D0 and <= Key.D9 ? ((char)('0' + (k - Key.D0))).ToString() : k is >= Key.NumPad0 and <= Key.NumPad9 ? "Num" + (k - Key.NumPad0) : names.GetValueOrDefault(k) ?? k.ToString();
            return (m.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (m.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + n;
        }
        /// <summary>The key's numbers for Windows, which is how a key is noticed while the game has the keyboard.</summary>
        public static List<int> Codes(string text)
        {
            var o = new List<int>();
            foreach (var (w, k) in new[] { ("Ctrl+", 0x11), ("Alt+", 0x12), ("Shift+", 0x10) })
                if (text.StartsWith(w))
                {
                    o.Add(k);
                    text = text[w.Length..];
                }
            var key = Enum.GetValues<Key>().Distinct().FirstOrDefault(k => Text(ModifierKeys.None, k) == text);
            if (key == Key.None)
                return new();
            o.Add(KeyInterop.VirtualKeyFromKey(key));
            return o;
        }
        public static string Standard(Command c) => Sets.GetValueOrDefault(Prefs.Now.KeySet)?.GetValueOrDefault(c.Id) ?? c.Keys;
        /// <summary>The keys of a command, "A / B" when it has two.</summary>
        public static string KeysOf(Command c) => Prefs.Now.Keys.TryGetValue(c.Id, out var k) ? k : Standard(c); public static string[] Split(string keys) => (keys ?? "").Split(" / ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        /// <summary>The first key of a command, for menus and hints.</summary>
        public static string Label(string id) => All.FirstOrDefault(c => c.Id == id) is { } c ? Split(KeysOf(c)).FirstOrDefault() ?? "" : "";
        public static void Set(Command c, string keys)
        {
            if (keys == Standard(c))
                Prefs.Now.Keys.Remove(c.Id);
            else
                Prefs.Now.Keys[c.Id] = keys;
            Prefs.Now.Save();
            Tell();
        }
        /// <summary>Other commands that a key would also mean, in the same place.</summary>
        public static IEnumerable<Command> Clash(Command c, string key) => All.Where(o => o != c && (o.Panel == null || c.Panel == null || o.Panel == c.Panel) && (o.Panel == c.Panel) && Split(KeysOf(o)).Contains(key));
        /// <summary>What a key does here: first what the panel means by it, then what it means everywhere.</summary>
        public static Command Find(string key, Func<string, bool> inside, bool typing, bool game) => key == null ? null : All.Where(c => (c.Panel == null || inside(c.Panel)) && (!typing || c.Typing) && (game || c.Bare) && Split(KeysOf(c)).Contains(key)).OrderBy(c => c.Panel == null).FirstOrDefault();
        /// <summary>A sentence with {commands} in it, as the keys they have now.</summary>
        public static string Say(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\\{([\\w.]+)\\}", m => Label(m.Groups[1].Value) is { Length: > 0 } k ? k : $"the key you choose for \"{All.FirstOrDefault(c => c.Id == m.Groups[1].Value)?.Name}\"");
        /// <summary>A hint that names the command's key, whatever it is now.</summary>
        public static T Tip<T>(T e, string text, string id) where T : FrameworkElement
        {
            void Put()
            {
                var k = Label(id);
                e.ToolTip = k == "" ? text : $"{text}  ({k})";
                System.Windows.Automation.AutomationProperties.SetName(e, text);
            }
            Put();
            Changed += Put;
            return e;
        }
    }

    public partial class MainWindow
    {
        bool Inside(string panel)
        {
            if (!made.TryGetValue(panel, out var p))
                return false;
            for (var d = Keyboard.FocusedElement as DependencyObject; d != null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d == p)
                    return true;
            return false;
        }
        void SetUpKeys()
        {
            var o = new List<Command>();
            void C(string id, string group, string name, string keys, Action a, string panel = null, bool typing = false, bool bare = false, bool game = false) => o.Add(new(id, group, name, keys, a, panel, typing, bare, game));
            C("palette", "Everywhere", "Go to or do anything", "Ctrl+P / Ctrl+G", OpenPalette, typing: true);
            C("go", "Everywhere", "Go to an address or name", "G", OpenPalette);
            C("back", "Everywhere", "Back to where you were", "Esc / Alt+Left", () => S.Back());
            C("forward", "Everywhere", "Forward again", "Alt+Right", () => S.Forward());
            C("settings", "Everywhere", "Settings", "Ctrl+,", () => OpenSettings(), typing: true, bare: true);
            C("games", "Everywhere", "Choose another game", "Ctrl+O", ShowHome, typing: true, bare: true);
            C("file", "Everywhere", "Open a file to read, without running it", "Ctrl+Shift+O", () => OpenFile(), typing: true, bare: true);
            C("fn.next", "Code", "Next function", "Ctrl+Down", () => NextFunction(1));
            C("fn.prev", "Code", "Previous function", "Ctrl+Up", () => NextFunction(-1));
            C("fn.start", "Code", "Start of this function", "", () => NextFunction(0));
            C("entry", "Code", "Where the program starts", "Ctrl+E", Entry);
            C("enlarge", "Layouts", "Enlarge this panel, or back", "F11", Enlarge, typing: true);
            C("bigger", "Everywhere", "Bigger code", "Ctrl+=", () => Letters(.5), typing: true, bare: true);
            C("smaller", "Everywhere", "Smaller code", "Ctrl+-", () => Letters(-.5), typing: true, bare: true);
            C("graph.any", "Code", "Show the code as a graph or as a list", "", () => { Open("code"); var c = Panel<CodePanel>("code"); c.Draw(!c.IsDrawn); });
            C("name", "Address", "Name this address", "N", () => { if (Inside("pseudo")) Panel<PseudoPanel>("pseudo").Rename(); else AskName(S.Cursor); });
            C("comment", "Address", "Comment on this address", ";", () => AskComment(S.Cursor));
            C("refs", "Address", "Show references", "X", () => Open("refs"));
            C("inspect", "Address", "Open as an object", "Ctrl+I", () => Inspect(S.Cursor), typing: true);
            C("writes", "Address", "What writes this address?", "Ctrl+W", () => Watch(S.Cursor, 4, PCEngine.Watch.Write));
            C("access", "Address", "What reads or writes this address?", "Ctrl+Shift+W", () => Watch(S.Cursor, 4, PCEngine.Watch.Access));
            C("copyat", "Address", "Copy the address", "Ctrl+Shift+C", () => { if (S.Cursor != 0) { Clipboard.SetText(S.Shapes.Place(S.Cursor) ?? S.Cursor.ToString("X")); Say("Address copied."); } });
            C("pseudo", "Code", "Switch between code and pseudocode", "F5", () => { bool back = Inside("pseudo"); Open(back ? "code" : "pseudo"); (back ? Panel<CodePanel>("code").Here : Panel<PseudoPanel>("pseudo").View).Focus(); });
            C("hook", "Code", "Write a script that hooks this line", "Ctrl+H", () => HookScript(S.Cursor));
            C("again", "Code", "Read this module's code again", "", () => S.StudyAgain(S.Cursor));
            C("signature", "Code", "Copy a pattern that finds this line", "Ctrl+Shift+S", () => CopyPattern(S.Cursor));
            C("graph", "Code", "Switch between list and graph", "Space", () => { var c = Panel<CodePanel>("code"); c.Draw(!c.IsDrawn); }, "code");
            C("edit", "Code", "Change the instruction", "E", () => Panel<CodePanel>("code").Edit(), "code");
            C("off", "Code", "Turn the instruction off or back on", "Del", () => Panel<CodePanel>("code").Off(), "code");
            C("type", "Code", "Say what a variable leads to", "Y", () => Panel<PseudoPanel>("pseudo").SayType(), "pseudo");
            C("script.flip", "Code", "Switch the script on or off", "Ctrl+Enter", () => Panel<ScriptPanel>("script").Flip(), "script", typing: true);
            C("source.apply", "Code", "Run my version of the source", "Ctrl+Enter", () => _ = Panel<SourcePanel>("source").Apply(), "source", typing: true);
            C("source.follow", "Code", "Open what this name in the source stands for", "F12", () => _ = Panel<SourcePanel>("source").Follow(), "source", typing: true);
            C("source.back", "Code", "Back to the script before", "Alt+Left", () => Panel<SourcePanel>("source").Before(), "source", typing: true);
            C("run", "Debugging", "Run", "F9", () => S.Debugger?.Run(), typing: true);
            C("into", "Debugging", "Step into", "F7", () => S.Debugger?.StepInto(), typing: true);
            C("over", "Debugging", "Step over calls", "F8", () => S.Debugger?.StepOver(), typing: true);
            C("out", "Debugging", "Run until this function returns", "Shift+F8", StepOut, typing: true);
            C("runto", "Debugging", "Run to this line", "F4", () => RunTo(S.Cursor), typing: true);
            C("stop", "Debugging", "Stop the game at this line", "F2", () => ToggleStop(S.Cursor), typing: true);
            const string play = "While playing, and here";
            C("freeze", play, "Pause the game or let it go on", "Ctrl+Alt+P", () => Tell(S.Freeze(!S.Frozen)), typing: true, game: true);
            C("moment", play, "Let a paused game run for one frame", "Ctrl+Alt+O", async () => Tell(await S.Moment()), typing: true, game: true);
            C("speed.up", play, "Game speed: faster", "Ctrl+Alt+Up", () => Tell(S.Faster(true)), typing: true, game: true);
            C("speed.down", play, "Game speed: slower", "Ctrl+Alt+Down", () => Tell(S.Faster(false)), typing: true, game: true);
            C("speed.normal", play, "Game speed: normal", "Ctrl+Alt+Home", () => Tell(S.SetSpeed(1)), typing: true, game: true);
            C("bookmark", "Address", "Bookmark this address, or take it off", "Ctrl+B", () => S.Mark(S.Cursor));
            C("bookmark.next", "Address", "Go to the next bookmark", "Ctrl+Shift+B", () => S.NextMark());
            C("undo", "Values", "Take back the last change", "Ctrl+Z", () => { Say(S.Undo()); ShowChanges(); });
            C("redo", "Values", "Make it again", "Ctrl+Y", () => { Say(S.Undo(true)); ShowChanges(); });
            C("keep.hit", "Values", "Keep the chosen result", "K", () => Panel<SearchPage>("search").Keep(), "search");
            C("values.add", "Values", "Add an address\u2026", "Ctrl+Shift+A", () => { Open("values"); Panel<ValuesPanel>("values").Add(); });
            C("keep.field", "Values", "Keep the chosen field", "K", () => Panel<InspectPage>("inspect").KeepClick(null, null), "inspect");
            C("group", "Values", "New heading", "Ctrl+G", () => Panel<ValuesPanel>("values").NewGroup(), "values");
            C("call", "Values", "Call the chosen function", "C", () => Panel<ExplorePage>("classes").CallPicked(), "classes");
            foreach (var l in LayoutNames)
                C("layout." + l, "Layouts", l + " layout", "Ctrl+" + (Array.IndexOf(LayoutNames, l) + 1), () => SetLayout(l), typing: true);
            C("reset", "Layouts", "Reset this layout", "", ResetLayout);
            var known = new Dictionary<string, string> { ["search"] = "Ctrl+F", ["make"] = "Ctrl+M", ["cheats"] = "Ctrl+T", ["script"] = "Ctrl+Alt+S" };
            C("find.text", "Code", "Find lines of code", "Ctrl+Shift+F", () => Lookup(Seek.Text), typing: true);
            C("find.number", "Code", "Find a number in the code", "Ctrl+Alt+F", () => Lookup(Seek.Number), typing: true);
            C("find.bytes", "Code", "Find bytes", "Ctrl+Alt+B", () => Lookup(Seek.Bytes), typing: true);
            foreach (var k in Kinds)
                C("panel." + k.Id, "Panels", "Open " + k.Title, known.GetValueOrDefault(k.Id, ""), () => Open(k.Id), typing: true);
            C("ai", "Everywhere", "Connect an AI", "", () => OpenSettings("AI"), bare: true);
            Keymap.All = o;
        }
        void Keys_(object s, KeyEventArgs e)
        {
            if (Welcome.Visibility == Visibility.Visible || e.Handled)
                return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Settings.Visibility == Visibility.Visible)
            {
                if (((SettingsView)Settings.Child).Caught(Keyboard.Modifiers, key))
                    e.Handled = true;
                else if (key == Key.Escape)
                {
                    CloseSettings();
                    e.Handled = true;
                }
                return;
            }
            if (Palette.Visibility == Visibility.Visible)
            {
                if (key == Key.Escape)
                {
                    ClosePalette();
                    e.Handled = true;
                }
                return;
            }
            bool typing = Keyboard.FocusedElement is TextBox { IsReadOnly: false } or ICSharpCode.AvalonEdit.Editing.TextArea;
            if (Keymap.Find(Keymap.Text(Keyboard.Modifiers, key), Inside, typing, S.Game != null) is { } c)
            {
                e.Handled = true;
                c.Do();
            }
        }
        internal bool Press(string key)
        {
            if (Keymap.Find(key, Inside, false, S.Game != null) is not { } c)
                return false;
            c.Do();
            return true;
        }
        public void OpenSettings(string section = null)
        {
            ClosePalette();
            if (Settings.Child == null)
                Settings.Child = new SettingsView();
            Settings.Visibility = Visibility.Visible;
            ((SettingsView)Settings.Child).Show(section);
        }
        public void CloseSettings()
        {
            Settings.Visibility = Visibility.Collapsed;
            Dock.Focus();
        }
        void SettingsClick(object s, RoutedEventArgs e) => OpenSettings();
    }
}
