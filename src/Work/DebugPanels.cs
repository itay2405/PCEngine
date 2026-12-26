using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Everything the debugger stops at or watches, with its condition and what it writes to the log.</summary>
    public sealed class StopsPanel : PageBase
    {
        public sealed class R
        {
            public Debugger.Point P; public string What => (P.Off ? "off: " : "") + (P.Kind == Watch.Run ? P.Pause ? "stops at" : P.LogText != null ? "logs at" : "counts at" : P.Kind == Watch.Write ? "watches writes to" : "watches use of"); public string Where => S.InFunction(P.At) ?? S.Short(P.At); public string Only => P.If?.Text ?? ""; public string Line => P.LogText ?? ""; public string Times => P.Hits.ToString("N0") + (P.After > 0 ? $" of {P.After + 1}" : ""); public Brush Tone => Ui.Brush(P.Off ? "Faint" : "DCode");
        }
        readonly Table<R> t = new("breakpoints", "Filter", r => r.Where, new() { Head = "Kind", Path = "What", Width = 136, Tone = "Muted" }, new() { Head = "Place", Path = "Where", Mono = true, Tone = ".Tone", Width = 130 }, new() { Head = "Only when", Path = "Only", Mono = true, Tone = "DReal", Width = 220 }, new() { Head = "Writes", Path = "Line", Mono = true, Tone = "DText" }, new() { Head = "Hits", Path = "Times", Width = 52, Right = true, Tone = "Muted" }); long shown = -1;
        public StopsPanel()
        {
            t.Filter.Visibility = Visibility.Collapsed;
            t.Count.Visibility = Visibility.Collapsed;
            Content = t;
            Reset();
            t.Open += r => S.Go(r.P.At, this);
            t.Menu = Menu;
            t.List.KeyDown += (s, e) => { if (t.Selected is not { } r) return; if (e.Key == Key.Delete) Remove(r); else if (e.Key == Key.Space) Flip(r); else return; e.Handled = true; };
        }
        IEnumerable<Control> Menu(R r)
        {
            yield return Acts.Do("Go here", "Enter", () => S.Go(r.P.At));
            yield return Acts.Do(r.P.Off ? "Switch on" : "Switch off", "Space", () => Flip(r));
            yield return new Separator();
            yield return Acts.Do("Only when\u2026", "", () => W.Ask("Counts only when this holds. Example: " + (S.Game.Is64 ? "float[rcx+C] < 50.0 && hits > 3" : "float[ecx+8] < 50.0 && hits > 3") + ". Numbers are hex; #10 is ten.", r.P.If?.Text ?? "", t.List, t.RowRect(), x => Try(() => S.Debugger.SetCondition(r.P, x))));
            yield return Acts.Do("Write a line each time\u2026", "", () => W.Ask("Goes to the Log panel. Put values in braces: health is {float[" + (S.Game.Is64 ? "rcx" : "ecx") + "+C]}", r.P.LogText ?? "", t.List, t.RowRect(), x => Try(() => { S.Debugger.SetLog(r.P, x); if (x.Trim() != "") W.Open("log", false); })));
            if (r.P.Kind == Watch.Run)
            {
                yield return Acts.Do("Stop only after some hits\u2026", "", () => W.Ask("How many hits to let pass first", r.P.After.ToString(), t.List, t.RowRect(), x => int.TryParse(x, out var n) && n >= 0 ? Try(() => r.P.After = n) : "Type a number."));
                yield return Acts.Do(r.P.Pause ? "Don't stop, only count" : "Stop the game", "", () => { r.P.Pause = !r.P.Pause; Redraw(); });
            }
            yield return new Separator();
            yield return Acts.Do("Remove", "Del", () => Remove(r));
        }
        string Try(Action a)
        {
            try
            {
                a();
                Redraw();
                return null;
            }
            catch (Exception e) when (e is AsmError or InvalidOperationException) { return e.Message; }
        }
        void Flip(R r)
        {
            if (Try(() => S.Debugger?.Switch(r.P, r.P.Off)) is { } e)
                W.Say(e);
            W.Redraw();
        }
        void Remove(R r)
        {
            S.Debugger?.Remove(r.P);
            Redraw();
            W.Redraw();
        }
        void Redraw()
        {
            shown = -1;
            Beat();
        }
        public override void Reset()
        {
            shown = -1;
            t.Set(new());
            t.Empty = Keymap.Say("Press {stop} on a line of code to stop the game there, then right-click it here to add a condition or have it write to the log instead.");
        }
        public override void Beat()
        {
            var p = S.Debugger?.Points.ToList();
            long n = p == null ? 0 : p.Aggregate(17L, (a, x) => a * 31 + x.GetHashCode() + x.Hits + (x.Off ? 7 : 0) + (x.Pause ? 3 : 0) + x.After * 11L + (x.If?.Text ?? "").GetHashCode() + (x.LogText ?? "").GetHashCode());
            if (n == shown)
                return;
            shown = n;
            t.Set(p?.Select(x => new R { P = x }).ToList() ?? new());
        }
        public Table<R> Rows => t;
    }

    /// <summary>The registers. Double-click one to change it while the game is paused.</summary>
    public sealed class RegistersPanel : PageBase
    {
        public sealed class R
        {
            public string Name
            {
                get; set;
            }
            public long V; public int Index; public string Value
            {
                get; set;
            }
            public string Means
            {
                get; set;
            }
            public Brush Tone
            {
                get; set;
            }
        }
        readonly TextBlock head = Bits.Label(); Registers now, last; bool live; readonly Table<R> t = new("registers", "Filter", r => r.Name + r.Means, new() { Head = "Register", Path = "Name", Width = 62, Mono = true, Tone = "DReal" }, new() { Head = "Value", Path = "Value", Width = 134, Mono = true, Tone = ".Tone" }, new() { Head = "Means", Path = "Means", Tone = "Muted" });
        public RegistersPanel()
        {
            t.Filter.Visibility = Visibility.Collapsed;
            t.Count.Visibility = Visibility.Collapsed;
            Content = Bits.Dock((Bits.Strip(head, true), Dock.Top), (t, Dock.Left));
            t.Open += Change;
            t.Menu = r => new Control[] { Acts.Do("Change\u2026", "Enter", () => Change(r), live), new Separator(), Acts.Do("Go there", "", () => S.Go(r.V), r.V != 0), Acts.Do("Open as an object", "", () => W.Inspect(r.V), r.V != 0), Acts.Do("Copy", "", () => Clipboard.SetText(r.Value)) };
            S.Paused += () => { if (S.Debugger?.PausedAt is { } r) { live = true; Show(r, S.Debugger.Why ?? "Paused at " + (S.InFunction(r.Ip) ?? S.Short(r.Ip))); live = true; } else { live = false; head.Text = now == null ? "Shown when the game is paused" : "Running. These are from the last pause."; } };
            Reset();
        }
        void Change(R r)
        {
            if (!live)
            {
                W.Say("Registers can only be changed while the game is paused.");
                return;
            }
            W.Ask("New value for " + r.Name + (r.Index >= 100 ? "" : r.Index == 16 ? ": the next line to run" : ". Hex, a name, or a sum; #10 is ten"), r.Index >= 100 ? r.Value.Split(' ')[0].TrimEnd(',') : r.Index == 17 ? now.Flags.ToString("X") : r.V.ToString("X"), t.List, t.RowRect(), x =>
            {
                try
                {
                    if (r.Index >= 100)
                    {
                        if (!float.TryParse(x, System.Globalization.CultureInfo.InvariantCulture, out var f))
                            return "Type a decimal number.";
                        S.Debugger.SetXmm(r.Index - 100, f);
                    }
                    else
                        S.Debugger.SetRegister(r.Index, Expr.Parse(x, S.Game.Is64).Run(new Expr.At { R = now, P = S.Game, Names = S.Symbols }).L);
                }
                catch (Exception e) when (e is AsmError or InvalidOperationException or BadAddress) { return e.Message; }
                if (S.Debugger.PausedAt is { } n)
                {
                    Show(n, head.Text);
                    live = true;
                    W.Redraw();
                    if (r.Index == 16)
                        S.Go(n.Ip);
                }
                return null;
            });
        }
        public override void Reset()
        {
            now = last = null;
            live = false;
            head.Text = "Shown when the game is paused";
            t.Set(new());
            t.Empty = Keymap.Say("Put the cursor on a line of code and press {stop}. The game stops when it gets there.");
        }
        public void Show(Registers r, string title)
        {
            last = now;
            now = r;
            live = false;
            head.Text = title;
            var o = new List<R>();
            Brush Tone(bool changed) => Ui.Brush(changed ? "Warn" : "Text");
            string f = r.Is64 ? "X16" : "X8";
            for (int i = 0; i < r.Names.Length; i++)
                o.Add(new R { Name = r.Names[i], Index = i, V = r.R[i], Value = r.R[i].ToString(f), Means = Means(r.R[i]), Tone = Tone(last != null && last.R[i] != r.R[i]) });
            o.Add(new R { Name = r.Is64 ? "RIP" : "EIP", Index = 16, V = r.Ip, Value = r.Ip.ToString(f), Means = S.InFunction(r.Ip) ?? "", Tone = Tone(false) });
            o.Add(new R { Name = "Flags", Index = 17, Value = string.Join(" ", new[] { (0, "CF"), (2, "PF"), (6, "ZF"), (7, "SF"), (11, "OF") }.Where(x => (r.Flags >> x.Item1 & 1) != 0).Select(x => x.Item2)), Means = Compared(r.Flags), Tone = Tone(false) });
            for (int i = 0; i < (r.Is64 ? 16 : 8); i++)
            {
                var rest = r.XmmRest.AsSpan(i * 3, 3).ToArray();
                if (r.Xmm[i] == 0 && rest.All(x => x == 0))
                    continue;
                bool many = rest.Any(x => x != 0 && MathF.Abs(x) is > 1e-6f and < 1e9f);
                o.Add(new R { Name = "XMM" + i, Index = 100 + i, Value = Num(r.Xmm[i]) + (many ? ", " + string.Join(", ", rest.Select(Num)) : ""), Means = many ? "four decimals: often a position or a colour" : "decimal", Tone = Tone(last != null && last.Xmm[i] != r.Xmm[i]) });
            }
            t.Set(o);
        }
        /// <summary>Whole numbers with a sign use other flags than addresses and decimals (comiss), so the two can disagree.</summary>
        public static string Compared(uint f)
        {
            if ((f >> 6 & 1) != 0)
                return "last compare: equal";
            bool less = (f >> 7 & 1) != (f >> 11 & 1), below = (f & 1) != 0;
            return less == below ? "last compare: " + (less ? "less" : "greater") : below ? "last compare: less (decimals), greater (whole)" : "last compare: greater (decimals), less (whole)";
        }
        static string Num(float f) => Values.Show(Kind.Float, BitConverter.GetBytes(f));
        public static string Means(long v)
        {
            if (v == 0)
                return "";
            if (S.Shapes.Region(v) is not { } reg)
                return v is > -100000 and < 100000 ? v.ToString() : "";
            if (S.Shapes.ObjectName(v) is { } n)
                return n;
            if (S.InFunction(v) is { } f && reg.Code)
                return f;
            if (S.Study(v)?.StringAt(v) is { } s)
                return "\"" + s.Text + "\"";
            return S.ModuleAt(v) != null ? S.Short(v) : reg.Use;
        }
        public Table<R> Rows => t;
    }

    /// <summary>Who called whom, with the registers each function had.</summary>
    public sealed class CallersPanel : PageBase
    {
        public sealed class R
        {
            public Registers Regs; public long At; public string Name => S.InFunction(At) ?? S.Short(At); public string Sure
            {
                get; set;
            }
        }
        readonly Table<R> t = new("callers", "Filter", r => r.Name, new() { Head = "Function", Path = "Name", Mono = true, Tone = "DCode" }, new() { Head = "", Path = "Sure", Width = 60, Tone = "Faint" });
        public CallersPanel()
        {
            t.Filter.Visibility = Visibility.Collapsed;
            t.Count.Visibility = Visibility.Collapsed;
            Content = t;
            Reset();
            t.Open += r => { S.Go(r.At, this); if (r.Sure != "likely") W.Panel<RegistersPanel>("registers").Show(r.Regs, "In " + r.Name + ", as it made the call"); };
            t.Menu = r => Acts.Address(r.At, true).Prepend(Acts.Do("Run until it gets back here", "", () => S.Debugger?.RunTo(r.At), S.Debugger?.PausedAt != null));
            S.Studied += _ => t.List.Items.Refresh();
            S.Paused += () => { if (S.Debugger?.PausedAt is { } r) t.Set(Code.Frames(S.Game, r).Select((x, i) => new R { Regs = x.R, At = x.R.Ip, Sure = i == 0 ? "here" : x.Guess ? "likely" : "" }).ToList()); };
        }
        public override void Reset()
        {
            t.Set(new());
            t.Empty = "Who called this function, and who called them. Shown when the game is paused.";
        }
        public Table<R> Rows => t;
    }

    /// <summary>The stack itself: what the function keeps there and what it passed on.</summary>
    public sealed class StackPanel_ : PageBase
    {
        public sealed class R
        {
            public long At, V; public string Off
            {
                get; set;
            }
            public string Value
            {
                get; set;
            }
            public string Means
            {
                get; set;
            }
            public Brush Tone
            {
                get; set;
            }
        }
        readonly Table<R> t = new("stack", "Filter", r => r.Means, new() { Head = "At", Path = "Off", Width = 62, Mono = true, Tone = "Faint" }, new() { Head = "Value", Path = "Value", Width = 134, Mono = true }, new() { Head = "Means", Path = "Means", Tone = ".Tone" });
        public StackPanel_()
        {
            t.Filter.Visibility = Visibility.Collapsed;
            t.Count.Visibility = Visibility.Collapsed;
            Content = t;
            Reset();
            t.Open += r => { if (r.V != 0) S.Go(r.V, this); };
            t.Picked += r => S.Point(r.At, this);
            t.Menu = r => Acts.Address(r.V, S.Shapes.Region(r.V)?.Code == true);
            S.Paused += Fill;
        }
        void Fill()
        {
            if (S.Debugger?.PausedAt is not { } r)
                return;
            int n = S.Game.PtrSize;
            var b = new byte[128 * n];
            int got = S.Game.ReadSome(r.Sp, b, b.Length) / n;
            var calls = Code.Stack(S.Game, r).Skip(1).Where(x => !x.guess).Select(x => x.ip).ToHashSet();
            var o = new List<R>();
            for (int i = 0; i < got; i++)
            {
                long v = n == 8 ? BitConverter.ToInt64(b, i * 8) : BitConverter.ToUInt32(b, i * 4);
                bool back = calls.Contains(v);
                var m = RegistersPanel.Means(v);
                o.Add(new R { At = r.Sp + i * n, V = v, Off = (r.Is64 ? "rsp" : "esp") + (i == 0 ? "" : "+" + (i * n).ToString("X")), Value = v.ToString(n == 8 ? "X16" : "X8"), Means = back ? "returns to " + m : m, Tone = Ui.Brush(back ? "DCode" : "Muted") });
            }
            t.Set(o);
        }
        public override void Reset()
        {
            t.Set(new());
            t.Empty = "What is on the stack. Shown when the game is paused.";
        }
        public Table<R> Rows => t;
    }

    /// <summary>Every line that ran, one after another, with what each changed.</summary>
    public sealed class TracePanel : PageBase
    {
        public sealed class R
        {
            public int N
            {
                get; set;
            }
            public long At; public Registers Regs; public string Line
            {
                get; set;
            }
            public string Change
            {
                get; set;
            }
            public string Where
            {
                get; set;
            }
        }
        readonly Table<R> t = new("lines", "Filter the recording", r => r.Line + " " + r.Change + " " + r.Where, new() { Head = "#", Path = "N", Width = 48, Right = true, Tone = "Faint", Key = r => r.N }, new() { Head = "In", Path = "Where", Width = 130, Mono = true, Tone = "DCode" }, new() { Head = "Instruction", Path = "Line", Mono = true }, new() { Head = "Changed", Path = "Change", Width = 260, Mono = true, Tone = "Warn" }); readonly TextBlock head = Bits.Label(); IReadOnlyList<Debugger.Step> shown;
        public TracePanel()
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(Bits.Word("Record this function", "Runs line by line until this function returns", () => Go(1000000, true)));
            tools.Children.Add(Bits.Word("Record 10,000 lines", "Runs line by line from here on, past the end of the function too", () => Go(10000, false)));
            tools.Children.Add(Bits.Word("Stop", "Ends the recording", () => S.Debugger?.StopTrace()));
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (head, Dock.Left)), true), Dock.Top), (t, Dock.Left));
            Reset();
            t.Open += r => S.Go(r.At, this);
            t.Picked += r => { S.Point(r.At, this); W.Panel<RegistersPanel>("registers").Show(r.Regs, $"Before line {r.N} of the recording"); };
            t.Menu = r => Acts.Address(r.At, true);
            S.Paused += Fill;
        }
        void Go(int max, bool whole)
        {
            if (S.Debugger?.PausedAt == null)
            {
                W.Say(Keymap.Say("Stop the game first: press {stop} on the line where the recording should start."));
                return;
            }
            head.Text = "Recording\u2026";
            S.Debugger.Trace(max, whole);
        }
        void Fill()
        {
            var l = S.Debugger?.Steps;
            if (l == null || l.Count == 0 || l == shown || S.Debugger.PausedAt == null)
                return;
            shown = l;
            head.Text = $"{l.Count:N0} lines. {S.Debugger.TraceEnd}";
            var o = new List<R>(l.Count);
            var text = new Dictionary<long, (string, string)>();
            var end = S.Debugger.PausedAt;
            for (int i = 0; i < l.Count; i++)
            {
                var s = l[i];
                long at = s.R.Ip;
                if (!text.TryGetValue(at, out var w))
                    text[at] = w = (Code.Text(s.I, a => S.Label(a)), S.InFunction(at) ?? S.Short(at));
                var after = i + 1 < l.Count ? l[i + 1].R : end;
                var c = new List<string>();
                for (int k = 0; k < s.R.Names.Length; k++)
                    if (k != 4 && s.R.R[k] != after.R[k])
                        c.Add($"{s.R.Names[k].ToLowerInvariant()} = {after.R[k]:X}");
                for (int k = 0; k < 16; k++)
                    if (s.R.Xmm[k] != after.Xmm[k] && !(float.IsNaN(s.R.Xmm[k]) && float.IsNaN(after.Xmm[k])))
                        c.Add($"xmm{k} = {Values.Show(Kind.Float, BitConverter.GetBytes(after.Xmm[k]))}");
                if (s.Value != null)
                    c.Add($"[{S.Short(s.Wrote)}] = " + (s.I.MemorySize == Iced.Intel.MemorySize.Float32 ? Values.Show(Kind.Float, s.Value) : s.I.MemorySize == Iced.Intel.MemorySize.Float64 ? Values.Show(Kind.Double, s.Value) : Convert.ToHexString(s.Value.Reverse().ToArray()).TrimStart('0').PadLeft(1, '0')));
                o.Add(new R { N = i + 1, At = at, Regs = s.R, Line = w.Item1, Where = w.Item2, Change = string.Join(", ", c) });
            }
            t.Set(o);
        }
        public override void Reset()
        {
            shown = null;
            head.Text = "";
            t.Set(new());
            t.Empty = "Pause on a line, then record. You get every instruction the game ran, what it changed, and the registers at each one: the quickest way to see how a value is worked out.";
        }
        public Table<R> Rows => t;
    }

    public sealed class ThreadsPanel : PageBase
    {
        public sealed class R
        {
            public ThreadRow T; public double Busy; public string Id => T.Id.ToString(); public string Name => (T.Held ? "held: " : "") + (T.Name is { Length: > 0 } n ? n : "started in " + (S.InFunction(T.Start) ?? S.Short(T.Start))); public string At => S.InFunction(T.Ip) ?? S.Short(T.Ip); public string Load => Busy < 0.5 ? "" : Busy.ToString("0") + "%"; public Brush Tone => Ui.Brush(T.Held ? "Warn" : "Text");
        }
        readonly Table<R> t = new("threads", "Filter threads", r => r.Name + " " + r.At + " " + r.Id, new() { Head = "Number", Path = "Id", Width = 56, Mono = true, Tone = "Faint", Key = r => r.T.Id }, new() { Head = "Name", Path = "Name", Tone = ".Tone", Key = r => r.Name }, new() { Head = "Now in", Path = "At", Width = 170, Mono = true, Tone = "DCode", Key = r => r.At }, new() { Head = "Busy", Path = "Load", Width = 46, Right = true, Tone = "Muted", Key = r => r.Busy });
        int beat; bool busy; Dictionary<int, double> cpu = new(); long when;
        public ThreadsPanel()
        {
            Content = t;
            t.Open += r => S.Go(r.T.Ip, this);
            t.Menu = r => new Control[] { Acts.Do("Go to where it is", "Enter", () => S.Go(r.T.Ip)), Acts.Do("Go to where it started", "", () => S.Go(r.T.Start), r.T.Start != 0), Acts.Do("Show its stack", "", () => { S.Go(r.T.High - 0x100); W.Open("hex"); }, r.T.High != 0), new Separator(), Acts.Do(r.T.Held ? "Let it go" : "Hold it still", "", () => { S.Game.Hold(r.T.Id, !r.T.Held); beat = 0; Beat(); }) };
        }
        public override void Reset()
        {
            cpu.Clear();
            beat = 0;
            t.Set(new());
        }
        public override void Shown()
        {
            beat = 0;
            Beat();
        }
        public override async void Beat()
        {
            if (busy || S.Game == null || beat++ % 20 != 0)
                return;
            busy = true;
            var p = S.Game;
            try
            {
                var l = await System.Threading.Tasks.Task.Run(p.AllThreads);
                if (S.Game != p)
                    return;
                long now = Environment.TickCount64;
                double span = Math.Max(1, now - when);
                var rows = l.Select(x => new R { T = x, Busy = when != 0 && cpu.TryGetValue(x.Id, out var c) ? Math.Max(0, x.Cpu - c) * 100 / span : 0 }).ToList();
                cpu = l.ToDictionary(x => x.Id, x => x.Cpu);
                when = now;
                var sel = t.Selected?.T.Id;
                t.Set(rows);
                if (sel != null)
                    t.List.SelectedItem = rows.FirstOrDefault(r => r.T.Id == sel);
            }
            finally { busy = false; }
        }
        public Table<R> Rows => t;
    }

    /// <summary>What breakpoints wrote and what PCEngine said, kept to scroll back through.</summary>
    public sealed class LogPanel : PageBase
    {
        public sealed class R
        {
            public string When
            {
                get; set;
            }
            public string Text
            {
                get; set;
            }
            public Brush Tone
            {
                get; set;
            }
        }
        readonly List<R> all = new(); readonly Table<R> t = new("lines", "Filter the log", r => r.Text, new() { Head = "Time", Path = "When", Width = 84, Mono = true, Tone = "Faint" }, new() { Head = "Line", Path = "Text", Mono = true, Tone = ".Tone" });
        public LogPanel()
        {
            t.Empty = "Nothing yet. A breakpoint can write a line here each time instead of stopping: right-click it in Breakpoints.";
            t.Tools.Children.Add(Bits.Word("Copy", "Copy every line shown", () => Clipboard.SetText(string.Join("\r\n", t.List.Items.Cast<R>().Select(r => r.When + "  " + r.Text)))));
            t.Tools.Children.Add(Bits.Word("Clear", "Empty the log", () => { all.Clear(); t.Set(new()); }));
            Content = t;
        }
        public void Add(string text, bool said) => all.Add(new R { When = DateTime.Now.ToString("HH:mm:ss.f"), Text = text, Tone = Ui.Brush(said ? "Muted" : "Text") });
        /// <summary>Collects what came in since the last beat, whether or not the panel is on screen.</summary>
        public void Drain()
        {
            int n = all.Count;
            while (S.Debugger?.Lines.TryDequeue(out var l) == true)
                Add(l, false);
            if (all.Count > 50000)
                all.RemoveRange(0, all.Count - 40000);
            if (all.Count == n && t.All.Count == n)
                return;
            t.Set(all.ToList());
            if (t.List.Items.Count > 0)
                t.List.ScrollIntoView(t.List.Items[^1]);
        }
        public IReadOnlyList<R> Rows => all;
    }
}
