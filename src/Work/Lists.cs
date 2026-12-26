using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Every function of the analysed modules.</summary>
    public sealed class FunctionsPanel : PageBase
    {
        public sealed class F
        {
            public long At; public Analysis A; public int Bytes, Used; string name; public string Name => name ??= S.Label(At); public string Place => "+" + (At - A.Base).ToString("X"); public string Size => Bytes.ToString("N0"); public string Uses => Used == 0 ? "" : Used.ToString("N0"); public bool Common => S.Common(At); public Brush Tone => Ui.Brush(Common ? "Faint" : "DCode"); public string Home => A.Module.Name; public void Renamed() => name = null;
        }
        readonly Table<F> t = new("functions", "Filter functions", f => f.Name + " " + f.Place, new() { Head = "Name", Path = "Name", Mono = true, Tone = ".Tone", Key = f => f.Name }, new() { Head = "Address", Path = "Place", Width = 80, Mono = true, Tone = "Faint", Key = f => f.At }, new() { Head = "Bytes", Path = "Size", Width = 54, Tone = "Muted", Right = true, Key = f => f.Bytes }, new() { Head = "Uses", Path = "Uses", Width = 48, Tone = "Muted", Right = true, Key = f => f.Used });
        bool all = true; public FunctionsPanel()
        {
            t.Tools.Children.Add(Bits.Switch("\uE8F1", "Show functions of the compiler's libraries too", true, on => { all = on; Reset(); }));
            Content = t;
            t.Empty = "Reading the game's code\u2026";
            t.Open += f => S.Go(f.At, this);
            t.Menu = f => Acts.Address(f.At, true).Append(new Separator()).Concat(Acts.Whole(f.At));
            S.Studied += a => Reset();
            S.NamesChanged += () => { foreach (var f in t.All) f.Renamed(); t.List.Items.Refresh(); };
        }
        public override void Reset()
        {
            var rows = new List<F>();
            foreach (var a in S.Studies.OrderBy(a => a.Module.Name != S.Game?.Main?.Name))
                for (int i = 0; i < a.Starts.Length; i++)
                    if (all || !S.Common(a.Base + a.Starts[i]))
                        rows.Add(new F { A = a, At = a.Base + a.Starts[i], Bytes = a.Ends[i] - a.Starts[i], Used = a.CountTo(a.Base + a.Starts[i]) });
            t.Set(rows);
            t.Empty = S.Game == null ? "" : S.Studying != null ? "Reading the game's code\u2026" : "No code could be read in this game.";
        }
        public Table<F> Rows => t;
    }

    public sealed class StringsPanel : PageBase
    {
        public sealed class R
        {
            public long At; public Analysis A; public Analysis.Str Str; public string Text => Str.Text.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t"); public string Place => "+" + Str.At.ToString("X"); public string Uses => Str.Uses == 0 ? "" : Str.Uses.ToString("N0");
        }
        readonly Table<R> t = new("strings", "Filter text", r => r.Str.Text, new() { Head = "Text", Path = "Text", Tone = "DText", Key = r => r.Str.Text }, new() { Head = "Address", Path = "Place", Width = 80, Mono = true, Tone = "Faint", Key = r => r.At }, new() { Head = "Uses", Path = "Uses", Width = 48, Tone = "Muted", Right = true, Key = r => r.Str.Uses });
        public StringsPanel()
        {
            Content = t;
            t.Open += r => { var u = S.RefsTo(r.At); var code = u.Where(x => x.kind != RefKind.Data).ToList(); if (code.Count == 1) S.Go(code[0].from, this); else { S.Go(r.At, this); W.Open("refs"); } };
            t.Menu = r => Acts.Address(r.At, false);
            S.Studied += a => Reset();
        }
        public override void Reset()
        {
            t.Set(S.Studies.SelectMany(a => a.Strings.Select(s => new R { A = a, Str = s, At = a.Base + s.At })).ToList());
            t.Empty = S.Game == null ? "" : S.Studying != null ? "Reading the game's code\u2026" : "No text found.";
        }
        public Table<R> Rows => t;
    }

    /// <summary>Who refers to the address under the cursor (or to the function around it).</summary>
    public sealed class RefsPanel : PageBase
    {
        public sealed class R
        {
            public long At; public RefKind Kind; string text; public string From => S.InFunction(At) ?? S.Short(At); public string What => Kind switch { RefKind.Call => "calls", RefKind.Jump => "jumps to", RefKind.Read => "reads", RefKind.Write => "writes", RefKind.Address => "takes address", RefKind.Name => "as a number", _ => "stored in data" }; public string Line => text ??= Kind == RefKind.Data ? "" : S.Study(At)?.TableAt(At).size > 0 ? "a switch goes here" : Code.Text(Code.Decode(S.Game, At, 1).FirstOrDefault(), a => S.Label(a)); public Brush Tone => Ui.Brush(Kind == RefKind.Write ? "DPointer" : Kind == RefKind.Call ? "DCode" : "Muted");
        }
        readonly Table<R> t = new("references", "Filter references", r => r.From + " " + r.What + " " + r.Line, new() { Head = "From", Path = "From", Mono = true, Width = 170, Tone = "DCode", Key = r => r.At }, new() { Head = "How", Path = "What", Width = 92, Tone = ".Tone", Key = r => (int)r.Kind }, new() { Head = "Line", Path = "Line", Mono = true, Key = r => r.Line });
        readonly TextBlock head = new() { FontSize = 11.5, Margin = new Thickness(9, 6, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis }; long target;
        public RefsPanel()
        {
            var d = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            head.Foreground = Ui.Brush("Muted");
            d.Children.Add(head);
            d.Children.Add(t);
            Content = d;
            t.Open += r => S.Go(r.At, this);
            t.Picked += r => { bool was = Linked; Linked = false; S.Point(r.At, this); Linked = was; };
            t.Menu = r => Acts.Address(r.At, r.Kind != RefKind.Data);
            S.Studied += a => { if (target != 0) Show(target); };
        }
        public override void Reset()
        {
            target = 0;
            head.Text = "Click an address to see who uses it.";
            t.Set(new());
            t.Empty = "";
        }
        public override void Follow(long at, bool jump)
        {
            var a = S.Study(at);
            if (a == null)
            {
                if (S.ModuleAt(at) != null || target == 0)
                    Show(at);
                return;
            }
            if (a.CountTo(at) == 0 && a.Function(at) is { start: not 0 } f)
                at = f.start;
            Show(at);
        }
        public override bool Shows(long at) => true;
        void Show(long at)
        {
            target = at;
            var r = S.RefsTo(at);
            head.Text = "References to " + S.Short(at);
            t.Set(r.Select(x => new R { At = x.from, Kind = x.kind }).ToList());
            t.Empty = S.ModuleAt(at) == null ? "This address was handed out while running, so code reaches it through pointers. Use \"What writes this?\" to see the code that does." : S.Studying != null ? "Reading the game's code\u2026" : "Nothing in the code names this address. It may be reached through a pointer.";
        }
        public Table<R> Rows => t;
    }

    public sealed class ModulesPanel : PageBase
    {
        public sealed class R
        {
            public Module M; public string Name => M.Name; public string At => M.Base.ToString("X"); public string Size => (M.Size >> 10).ToString("N0") + " KB"; public string State => S.Studies.FirstOrDefault(a => a.Base == M.Base) is { } a ? $"{a.Starts.Length:N0} functions" : "";
        }
        readonly Table<R> t = new("modules", "Filter modules", r => r.Name, new() { Head = "Name", Path = "Name", Key = r => r.Name }, new() { Head = "Base", Path = "At", Width = 104, Mono = true, Tone = "Faint", Key = r => r.M.Base }, new() { Head = "Size", Path = "Size", Width = 78, Tone = "Muted", Right = true, Key = r => r.M.Size }, new() { Head = "Read", Path = "State", Width = 120, Tone = "Muted" });
        public ModulesPanel()
        {
            Content = t;
            t.Open += r => { S.Study(r.M.Base); S.Go(r.M.Base + 0x1000, this); };
            t.Menu = r => new Control[] { Ui.Item("Read its code", () => S.Study(r.M.Base)), Ui.Item("Read it again", () => S.StudyAgain(r.M.Base)), new Separator(), Ui.Item("Copy base address", () => Clipboard.SetText(r.At)) };
            S.Studied += a => t.List.Items.Refresh();
        }
        public override void Reset() => t.Set(S.Game?.Modules().Select(m => new R { M = m }).ToList() ?? new());
        public override void Shown() => Reset();
    }

    /// <summary>What the user named or wrote about.</summary>
    public sealed class NamesPanel : PageBase
    {
        public sealed class R
        {
            public long At; public Session.Note N; public string Mark => N.Mark ? "\uE735" : ""; public string Name => N.Name ?? S.Label(At) ?? ""; public string Comment => N.Comment ?? ""; public string Place => S.ModuleAt(At) is { } m ? (m.Base == S.Game.Main.Base ? "" : m.Name) + "+" + (At - m.Base).ToString("X") : At.ToString("X");
        }
        readonly Table<R> t = new("names", "Filter your names and comments", r => r.Name + " " + r.Comment + (r.N.Mark ? " bookmark" : ""), new() { Head = "", Path = "Mark", Width = 26, Tone = "Accent", Icon = true, Key = r => r.N.Mark ? 0 : 1 }, new() { Head = "Name", Path = "Name", Mono = true, Width = 150, Tone = "DCode", Key = r => r.Name }, new() { Head = "Comment", Path = "Comment", Key = r => r.Comment }, new() { Head = "Address", Path = "Place", Width = 150, Mono = true, Tone = "Faint", Key = r => r.At, Extra = true });
        public NamesPanel()
        {
            Content = t;
            t.Empty = Keymap.Say("Name anything with {name}, comment with {comment}, bookmark with {bookmark}.") + " It all collects here and is there the next time you open this game.";
            t.Open += r => S.Go(r.At, this);
            t.Menu = r => Acts.Address(r.At, false);
            S.NamesChanged += Reset;
        }
        public override void Reset() => t.Set(S.Notes.Select(n => new R { At = n.at, N = n.note }).ToList());
    }

    /// <summary>What can be done with an address, the same everywhere it appears.</summary>
    public static class Acts
    {
        static MainWindow W => MainWindow.Now; static Session S => W.Session;
        public static MenuItem Do(string t, string key, Action a, bool on = true)
        {
            var m = Ui.Item(t, a, on);
            m.InputGestureText = key.StartsWith('@') ? Keymap.Label(key[1..]) : key;
            return m;
        }
        /// <summary>Bytes the way another program or language wants them.</summary>
        public static readonly (string name, Func<byte[], string> make)[] Spellings =
        {
            ("Hex", b => BitConverter.ToString(b).Replace('-', ' ')), ("Hex without spaces", Convert.ToHexString), ("C++ array", b => $"unsigned char data[{b.Length}] = {{ {Each(b)} }};"), ("C# array", b => $"byte[] data = {{ {Each(b)} }};"),
            ("Python bytes", b => $"data = bytes.fromhex(\"{Convert.ToHexString(b)}\")"), ("Whole numbers", b => Numbers(b, i => BitConverter.ToInt32(b, i).ToString())), ("Decimal numbers", b => Numbers(b, i => BitConverter.ToSingle(b, i).ToString(System.Globalization.CultureInfo.InvariantCulture)))
        };
        static string Each(byte[] b) => string.Join(", ", b.Select(x => "0x" + x.ToString("X2"))); static string Numbers(byte[] b, Func<int, string> one) => string.Join(", ", Enumerable.Range(0, b.Length / 4).Select(i => one(i * 4)));
        /// <summary>The menu that copies marked bytes in any of those ways, or saves them.</summary>
        public static MenuItem Bytes(Func<byte[]> get)
        {
            var m = new MenuItem { Header = "Copy bytes as" };
            int n = get().Length;
            foreach (var (name, make) in Spellings)
                m.Items.Add(Ui.Item(name, () => Clipboard.SetText(make(get())), n >= (name.EndsWith("numbers") ? 4 : 1)));
            m.Items.Add(new Separator());
            m.Items.Add(Ui.Item("A file\u2026", () => { var d = new Microsoft.Win32.SaveFileDialog { FileName = S.Game.Name + " bytes.bin", Filter = "Bytes|*.bin|Every file|*.*" }; if (d.ShowDialog(W) != true) return; try { System.IO.File.WriteAllBytes(d.FileName, get()); W.Say("Saved."); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { W.Say("It couldn't be saved: " + e.Message); } }));
            return m;
        }
        /// <summary>What can be done with a whole function, whoever made the game.</summary>
        public static IEnumerable<Control> Whole(long at)
        {
            yield return Do("Call it\u2026", "", () => Call(at));
            yield return Do("Always answer\u2026", "", () => W.Ask($"What should {S.Short(at)} always answer? yes, no, 5, or 5.0 as a decimal number", "yes", W.Toast, new Rect(), v => S.Always(at, v) is { } why ? why : Done(at, " always answers " + v.Trim() + " now.")));
            yield return Do("Make it do nothing", "", () => { if (S.Always(at, null) is { } why) S.Say(why); else Done(at, " does nothing now."); });
        }
        static string Done(long at, string what)
        {
            W.ShowChanges();
            W.Say(S.Short(at) + what);
            return null;
        }
        static async void Call(long at)
        {
            var (g, a, name) = (S.Game, S.Study(at), S.Short(at));
            var known = S.Known(at);
            var shape = await System.Threading.Tasks.Task.Run(() => Session.ShapeOf(g, a, at, known));
            if (S.Game != g)
                return;
            async void Now(string[] with)
            {
                try
                {
                    var said = await System.Threading.Tasks.Task.Run(() => NativeCall.Run(g, at, shape, with, t => S.Symbols?.Value(t)));
                    W.Say($"{name}: {said}");
                }
                catch (Exception e) when (AiTools.Known(e)) { S.Say(e.Message); }
            }
            if (shape.Takes?.Count == 0)
                Now(Array.Empty<string>());
            else
                W.Ask(shape.Takes == null ? $"What {name} takes, with spaces between" : $"{shape.Head}   its values, with spaces between", "", W.Toast, new Rect(), t =>
                {
                    var with = System.Text.RegularExpressions.Regex.Matches(t, "\"[^\"]*\"|\\S+").Select(m => m.Value).ToArray();
                    if (shape.Takes != null && with.Length != shape.Takes.Count)
                        return $"It takes {shape.Takes.Count}.";
                    Now(with);
                    return null;
                });
        }
        /// <summary>Shows the bytes that stand there.</summary>
        public static MenuItem Memory(long at) => Do("Show in Memory", "", () => { W.Open("hex"); S.Go(at); }, at != 0);
        public static List<Control> Address(long at, bool code)
        {
            var o = new List<Control> { Do("Go here", "Enter", () => S.Go(at)), Do("Show references", "@refs", () => { W.Open("refs"); S.Go(at); }), Do(S.Named(at) == null ? "Name\u2026" : "Rename\u2026", "@name", () => W.AskName(at)), Do("Comment\u2026", "@comment", () => W.AskComment(at)), Do(S.Marked(at) ? "Remove the bookmark" : "Bookmark", "@bookmark", () => S.Mark(at)), new Separator() };
            if (code)
                o.Add(Do("Stop the game here", "@stop", () => W.ToggleStop(at)));
            else
            {
                o.Add(Do("What writes this?", "", () => W.Watch(at, 4, PCEngine.Watch.Write)));
                o.Add(Do("What reads or writes this?", "", () => W.Watch(at, 4, PCEngine.Watch.Access)));
                o.Add(Do("Keep this value", "", () => S.Keep(at, Kind.Int32)));
            }
            o.Add(Memory(at));
            o.Add(new Separator());
            o.Add(Do("Copy address", "", () => Clipboard.SetText(at.ToString("X"))));
            if (S.ModuleAt(at) != null)
                o.Add(Do("Copy as module and offset", "", () => Clipboard.SetText(S.Shapes.Place(at))));
            if (code)
                o.Add(Do("Copy a pattern that finds it", "", () => W.CopyPattern(at)));
            return o;
        }
    }
}
