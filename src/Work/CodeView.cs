using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>Machine code as a list without an end: names instead of numbers, who refers to what, where jumps go, and what the operands hold.</summary>
    public sealed class CodeView : Canvas2
    {
        enum What
        {
            Code, Head, Label, Space, Padding, Unreadable
        }
        sealed class Row
        {
            public What Kind; public long At; public Instruction I; public long Goes; public byte[] Raw; public List<(string t, Brush b)> Text; public string Note; public Brush NoteTone;
        }
        sealed class Tokens : FormatterOutput
        {
            public List<(string, FormatterTextKind)> L = new(); public override void Write(string t, FormatterTextKind k) => L.Add((t, k));
        }
        sealed class Names : ISymbolResolver
        {
            public Session S; public Func<long, string> Other; public bool TryGetSymbol(in Instruction i, int op, int iop, ulong a, int size, out SymbolResult r)
            {
                var n = a > 0x10000 ? Other != null ? Other((long)a) : S.Label((long)a) : null;
                r = n == null ? default : new SymbolResult(a, n);
                return n != null;
            }
        }
        static readonly Names names = new(); static readonly IntelFormatter format = New();
        static IntelFormatter New()
        {
            var f = new IntelFormatter(names);
            var o = f.Options;
            o.HexSuffix = "";
            o.HexPrefix = "0x";
            o.SpaceAfterOperandSeparator = true;
            o.SmallHexNumbersInDecimal = true;
            o.MemorySizeOptions = MemorySizeOptions.Minimal;
            o.UppercaseHex = true;
            o.RipRelativeAddresses = false;
            o.BranchLeadingZeros = false;
            o.ShowBranchSize = false;
            return f;
        }

        /// <summary>First line on screen, and the marked range (both ends are starts of lines).</summary>
        public long Top
        {
            get; private set;
        }
        public long From
        {
            get; private set;
        }
        public long To
        {
            get; private set;
        }
        public bool ShowBytes
        {
            get => Prefs.Now.Bytes; set
            {
                Prefs.Now.Bytes = value;
                Prefs.Now.Save();
                Refresh();
            }
        }
        bool bytes => Prefs.Now.Bytes; double place = 8;
        /// <summary>The word that was clicked. Everything that means the same is lit, in the list and in the graph.</summary>
        public static string Lit
        {
            get; set;
        }
        readonly Peek peek; internal Peek Peek => peek;
        /// <summary>What a word is compared by: parts of one register count as that register.</summary>
        public static string Same(string t)
        {
            if (string.IsNullOrWhiteSpace(t) || t.Length < 2 && !char.IsLetterOrDigit(t[0]) || t is "ptr" or "byte" or "word" or "dword" or "qword")
                return null;
            return Enum.TryParse<Register>(t, true, out var r) && r != Register.None && !char.IsDigit(t[0]) ? r.GetFullRegister().ToString() : t;
        }
        public readonly ScrollBar Bar = new() { Orientation = Orientation.Vertical, Width = 10 }; public event Action Changed;
        List<Row> rows = new(); bool moving; int hover = -1;

        public CodeView()
        {
            names.S ??= S;
            peek = new Peek(this);
            Skin.Changed += () => { if (S.Game != null) Refresh(); };
            Bar.Scroll += (s, e) => { if (moving) return; Top = Align(bar0 + (long)e.NewValue); Refresh(); };
            SizeChanged += (s, e) => Refresh();
            MouseLeave += (s, e) => { hover = -1; overX = -1; overAt = 0; InvalidateVisual(); };
        }

        // ---- where things are ----

        public void Show(long at, bool mark = true)
        {
            if (S.Game == null)
                return;
            if (mark)
                From = To = at;
            int i = rows.FindIndex(r => r.At == at && r.Kind == What.Code);
            if (i >= 0 && i < Rows - 2)
            {
                InvalidateVisual();
                Changed?.Invoke();
                return;
            }
            Top = at;
            for (int k = 0; k < Math.Min(8, Rows / 4); k++)
                Top = Before(Top);
            Refresh();
            Changed?.Invoke();
        }
        public void Clear()
        {
            rows.Clear();
            Top = From = To = 0;
            InvalidateVisual();
        }

        /// <summary>The start of the instruction that holds this address.</summary>
        /// <summary>Between the lines of a switch stands its table: one line for each place, or for sixteen bytes.</summary>
        static long InTable(long at) => S.Study(at)?.TableAt(at) is { size: > 0 } t ? at - (at - t.start) % (t.size == 4 ? 4 : 16) : 0;
        long Align(long at)
        {
            if (InTable(at) is var line and not 0)
                return line;
            var f = S.Study(at)?.Function(at) ?? default;
            if (f.start == 0)
                f = Code.Function(S.Game, at);
            if (f.start == 0 || f.start == at)
                return at;
            foreach (var i in Code.Decode(S.Game, f.start, 200000, (int)Math.Min(at - f.start + 16, 1 << 20)))
                if ((long)i.NextIP > at)
                    return (long)i.IP;
            return at;
        }

        /// <summary>What stands on screen, as text.</summary>
        internal List<string> Lines() => rows.Select(r => (r.Text == null ? "" : string.Concat(r.Text.Select(t => t.t))) + (r.Note == null ? "" : "   " + r.Note)).ToList();
        /// <summary>The instruction before this one.</summary>
        long Before(long at)
        {
            if (InTable(at - 1) is var line and not 0)
                return line;
            var a = S.Study(at - 1);
            var f = a?.Function(at - 1) ?? default;
            if (f.start == 0 && a == null)
                f = Code.Function(S.Game, at - 1);
            if (f.start != 0)
            {
                long last = 0;
                for (long q = at - 1; a != null && q > f.start && q > at - 64; q--)
                    if (a.TableAt(q).size > 0)
                    {
                        f.start = q + 1;
                        break;
                    }
                foreach (var i in Code.Decode(S.Game, f.start, 200000, (int)Math.Min(at - f.start, 1 << 20)))
                    if ((long)i.IP < at)
                        last = (long)i.IP;
                if (last != 0)
                    return last;
            }
            // between functions: padding counts as one line
            var b = new byte[64];
            int n = S.Game.ReadSome(at - 64, b, 64);
            if (n < 64)
                return at - 1;
            int k = 63;
            if (b[k] == 0xCC)
            {
                while (k > 0 && b[k - 1] == 0xCC)
                    k--;
                return at - 64 + k;
            }
            for (int back = 48; back > 0; back--)
            {
                long p = at - back;
                bool good = true;
                while (p < at)
                {
                    var i = Code.Decode(S.Game, p, 1).FirstOrDefault();
                    if (i.Length == 0 || i.IsInvalid)
                    {
                        good = false;
                        break;
                    }
                    if (p + i.Length == at)
                        return p;
                    p += i.Length;
                }
                if (!good)
                    continue;
            }
            return at - 1;
        }

        long bar0;
        void MoveBar()
        {
            var a = S.Study(Top);
            long lo, hi;
            var sec = a?.Sections.FirstOrDefault(s => Top >= a.Base + s.at && Top < a.Base + s.at + s.size) ?? default;
            if (sec.size > 0)
            {
                lo = a.Base + sec.at;
                hi = lo + sec.size;
            }
            else
            {
                var r = S.Shapes?.Region(Top);
                if (r == null)
                {
                    Bar.Visibility = Visibility.Hidden;
                    return;
                }
                lo = r.Base;
                hi = lo + r.Size;
            }
            moving = true;
            Bar.Visibility = Visibility.Visible;
            bar0 = lo;
            Bar.Minimum = 0;
            Bar.Maximum = Math.Max(1, hi - lo - Rows * 4);
            Bar.ViewportSize = Rows * 4;
            Bar.LargeChange = Rows * 4;
            Bar.SmallChange = 4;
            Bar.Value = Math.Clamp(Top - lo, 0, Bar.Maximum);
            moving = false;
        }

        // ---- reading ----

        public void Refresh()
        {
            if (S.Game == null)
            {
                rows.Clear();
                InvalidateVisual();
                return;
            }
            if (Top != 0)
            {
                Read();
                MoveBar();
            }
            InvalidateVisual();
        }

        void Read()
        {
            rows = new();
            int want = Rows + 1;
            long at = Top;
            var g = S.Game;
            var a = S.Study(at);
            var buf = new byte[want * 15 + 64];
            int n = g.ReadSome(at, buf, buf.Length);
            var d = Iced.Intel.Decoder.Create(g.Is64 ? 64 : 32, new ByteArrayCodeReader(buf, 0, n), (ulong)at);
            while (rows.Count < want)
            {
                int o = (int)(at - Top);
                if (o >= n)
                {
                    rows.Add(new Row { Kind = What.Unreadable, At = at });
                    if (n == 0)
                        break;
                    if (rows.Count > 0)
                        break;
                }
                if (a != null && a.Function(at).start == at)
                {
                    if (rows.Count > 0)
                        rows.Add(new Row { Kind = What.Space, At = at });
                    int uses = S.Studies.Sum(x => x.CountTo(at));
                    rows.Add(new Row { Kind = What.Head, At = at, Note = (a.Owner(at) is var own && own != 0 ? "part of " + S.Label(own) : S.Named(at) ?? S.Label(at)) + "|" + (uses == 0 ? "no references found" : uses == 1 ? "1 reference" : uses.ToString("N0") + " references") });
                }
                else if (a != null && Prefs.Now.Labels && a.CountTo(at) > 0 && a.RefsTo(at).Where(x => x.kind == RefKind.Jump).Select(x => x.from).Distinct().ToList() is { Count: > 0 } jumps)
                    rows.Add(new Row { Kind = What.Label, At = at, Note = S.Label(at) + "|" + (jumps.Any(j => j >= at) ? "loop, " : "") + "from " + string.Join(", ", jumps.Take(3).Select(Place)) + (jumps.Count > 3 ? $" and {jumps.Count - 3} more" : "") });
                if (a == null && S.MadeAt(at))
                {
                    if (rows.Count > 0)
                        rows.Add(new Row { Kind = What.Space, At = at });
                    rows.Add(new Row { Kind = What.Head, At = at, Note = (S.Named(at) ?? S.FunctionMade(at)?.name ?? at.ToString("X")) + "|made while the game runs" });
                }
                if (buf[o] == 0xCC && o + 1 < n && buf[o + 1] == 0xCC)
                {
                    int e = o;
                    while (e < n && buf[e] == 0xCC)
                        e++;
                    rows.Add(new Row { Kind = What.Padding, At = at, Note = $"{e - o} bytes of padding" });
                    at = Top + e;
                    d = Iced.Intel.Decoder.Create(g.Is64 ? 64 : 32, new ByteArrayCodeReader(buf, e, n - e), (ulong)at);
                    continue;
                }
                if (a?.TableAt(at) is { size: > 0 } tb)
                {
                    int m = (int)Math.Min(Math.Min(tb.end - at, tb.size == 4 ? 4 : 16), n - o);
                    bool first = at == tb.start;
                    var line = new Row { At = at, Raw = buf.AsSpan(o, m).ToArray(), NoteTone = B("Faint") };
                    if (tb.size == 4)
                    {
                        line.Goes = a.Goes(at);
                        bool pick = a.Picks(at);
                        line.Text = new() { (pick ? "goes to  " : "address  ", B("Muted")), (S.Label(line.Goes) ?? line.Goes.ToString("X"), B("DCode")) };
                        if (pick)
                            line.Note = a.Case(at) + (first ? $"   the table of a switch: {(tb.end - tb.start) / 4} places" : "");
                        else if (first)
                            line.Note = $"a list of {(tb.end - tb.start) / 4} addresses";
                    }
                    else
                    {
                        line.Text = new() { (string.Join(" ", line.Raw.Select(x => x.ToString())), B("DNumber")) };
                        if (first)
                            line.Note = "which of these places each number takes";
                    }
                    rows.Add(line);
                    at += m;
                    if (at - Top < n)
                        d = Iced.Intel.Decoder.Create(g.Is64 ? 64 : 32, new ByteArrayCodeReader(buf, (int)(at - Top), n - (int)(at - Top)), (ulong)at);
                    continue;
                }
                d.Decode(out var i);
                int len = Math.Max(1, i.Length);
                if (i.IsInvalid && d.LastError == DecoderError.NoMoreBytes)
                    break;
                // what lies between functions isn't always code: never read across the start of the next one
                for (int k = 1; a == null && k < len; k++)
                    if (S.MadeAt(at + k))
                    {
                        i = default;
                        len = k;
                        d = Iced.Intel.Decoder.Create(g.Is64 ? 64 : 32, new ByteArrayCodeReader(buf, o + k, n - o - k), (ulong)(at + k));
                    }
                var r = new Row { At = at, I = i, Raw = buf.AsSpan(o, Math.Min(len, n - o)).ToArray() };
                r.Text = Words(i, r.Raw);
                (r.Note, r.NoteTone) = Remark(i, at);
                rows.Add(r);
                at += len;
            }
            place = Prefs.Now.Addresses ? rows.Select(r => Place(r.At).Length).DefaultIfEmpty(6).Max() + 2 : 0;
        }

        /// <summary>The words of a line of another file, whose places have names of their own.</summary>
        public static List<(string t, Brush b)> Words(Instruction i, byte[] raw, Func<long, string> name)
        {
            names.Other = name;
            try
            {
                return Words(i, raw);
            }
            finally { names.Other = null; }
        }
        public static List<(string t, Brush b)> Words(Instruction i, byte[] raw)
        {
            if (i.IsInvalid)
                return new() { ("db " + string.Join(" ", raw.Select(b => b.ToString("X2"))), B("Faint")) };
            var t = new Tokens();
            format.Format(i, t);
            bool jump = i.FlowControl is FlowControl.ConditionalBranch or FlowControl.UnconditionalBranch or FlowControl.IndirectBranch, call = i.FlowControl is FlowControl.Call or FlowControl.IndirectCall, end = i.FlowControl is FlowControl.Return;
            int first = t.L.FindIndex(x => x.Item2 == FormatterTextKind.Text && x.Item1 == " "), used = t.L.Take(first + 1).Sum(x => x.Item1.Length);
            bool common = Code.Target(i) is var goal && goal != 0 && S.Common(goal);
            if (first > 0 && first + 1 < t.L.Count && used < 8 && t.L[first - 1].Item2 == FormatterTextKind.Mnemonic)
                t.L[first] = (new string(' ', 9 - used), FormatterTextKind.Text); // operands stand in a column
            return t.L.Select(x => (x.Item1, x.Item2 switch
            {
                FormatterTextKind.Mnemonic or FormatterTextKind.Prefix => jump ? B("Warn") : call || end ? B("DPointer") : B("Text"),
                FormatterTextKind.Register => B("DReal"),
                FormatterTextKind.Number => B("DNumber"),
                FormatterTextKind.FunctionAddress or FormatterTextKind.LabelAddress or FormatterTextKind.Function or FormatterTextKind.Label or FormatterTextKind.Data or FormatterTextKind.SelectorValue => common ? B("Muted") : B("DCode"),
                FormatterTextKind.Punctuation or FormatterTextKind.Operator or FormatterTextKind.Text => B("Muted"),
                _ => B("Faint")
            })).ToList();
        }

        /// <summary>The words after the instruction: the user's comment, or the text or value it points at.</summary>
        public static (string, Brush) Remark(Instruction i, long at)
        {
            if (S.Comment(at) is { } c)
                return (c, B("Text"));
            if (i.IsInvalid)
                return (null, null);
            var g = S.Game;
            long t = Code.Target(i);
            if (i.FlowControl is FlowControl.Call or FlowControl.IndirectCall && S.Study(at)?.Never(i) == true)
                return ("never comes back", B("Faint"));
            if (t == 0 && !g.Is64)
            {
                for (int k = 0; k < i.OpCount; k++)
                {
                    if (i.GetOpKind(k) == OpKind.Immediate32 && S.ModuleAt(i.Immediate32) != null)
                        t = i.Immediate32;
                    if (i.GetOpKind(k) == OpKind.Memory && i.MemoryBase == Register.None && i.MemoryIndex == Register.None)
                        t = (long)i.MemoryDisplacement64;
                }
            }
            if (S.Study(at)?.Hashed?.Name(i) is { } named && (t == 0 || S.ModuleAt(t) == null))
                return ($"{named.way}(\"{Clean(named.text)}\")", B("DText"));
            if (t == 0)
                return (null, null);
            var a = S.Study(t);
            if (a?.StringAt(t) is { } s)
                return ("\"" + Clean(s.Text) + "\"", B("DText"));
            if (i.IsCallNear || i.IsJmpNear)
            {
                var j = Code.Decode(g, t, 1).FirstOrDefault();
                if (j.FlowControl == FlowControl.IndirectBranch && j.IsIPRelativeMemoryOperand && S.Named((long)j.IPRelativeMemoryAddress) is { } far)
                    return (far, B("DCode"));
                return (null, null);
            } // a stub that jumps to another module
            if (a == null || a.IsCode((int)(t - a.Base)) || i.Mnemonic == Mnemonic.Lea)
                return (null, null);
            if (S.Named(t) != null && a.Imports.ContainsKey((int)(t - a.Base)))
                return (null, null);
            var size = i.MemorySize;
            if (size.GetSize() is not (1 or 2 or 4 or 8) || !g.TryRead(t, size.GetSize(), out var b))
                return (null, null);
            if (size is MemorySize.Float32)
                return ("= " + Values.Show(Kind.Float, b), B("DReal"));
            if (size is MemorySize.Float64)
                return ("= " + Values.Show(Kind.Double, b), B("DReal"));
            long v = b.Length switch
            {
                1 => b[0],
                2 => BitConverter.ToInt16(b, 0),
                4 => BitConverter.ToInt32(b, 0),
                _ => BitConverter.ToInt64(b, 0)
            };
            if (b.Length == g.PtrSize && S.Shapes.ObjectName(g.Is64 ? v : (uint)v) is { } obj)
                return ("= " + obj, B("DPointer"));
            if (b.Length == 4 && BitConverter.ToSingle(b, 0) is var f && MathF.Abs(f) is > 1e-4f and < 1e7f)
                return ("= " + Values.Show(Kind.Float, b), B("DReal"));
            return ("= " + (Math.Abs(v) < 1 << 24 ? v.ToString() : "0x" + (b.Length == 8 ? v : (uint)v).ToString("X")), B("DNumber"));
        }
        static string Clean(string s)
        {
            s = s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
            return s.Length > 80 ? s[..79] + "\u2026" : s;
        }

        // ---- drawing ----

        double Gutter => Prefs.Now.Arrows ? 74 : 34; double AddressAt => Gutter; double CodeAt => AddressAt + Glyphs.Width * place; double TextAt => CodeAt + (bytes ? Glyphs.Width * 25 : 0);
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            var g = S.Game;
            if (g == null)
                return;
            float dpi = Dpi;
            double w = ActualWidth;
            var ip = S.Debugger?.PausedAt?.Ip ?? 0;
            var stops = S.Debugger?.Points;
            bool here = IsKeyboardFocused;
            var pen = new Pen(B("Line"), 1);
            pen.Freeze();
            for (int k = 0; k < rows.Count; k++)
            {
                var r = rows[k];
                double y = k * Glyphs.Row;
                if (y > ActualHeight)
                    break;
                if (r.Kind == What.Space)
                    continue;
                if (r.Kind == What.Head)
                {
                    var p = r.Note.Split('|');
                    d.DrawLine(pen, new Point(Gutter, y + 1.5), new Point(w, y + 1.5));
                    double e = Glyphs.Draw(d, p[0], AddressAt, y, B("DCode"), dpi, true, w - 180);
                    Glyphs.Draw(d, p[1], e + 14, y, B("Faint"), dpi, false, w);
                    continue;
                }
                if (r.Kind == What.Label)
                {
                    var p = r.Note.Split('|');
                    double e = Glyphs.Draw(d, p[0] + ":", CodeAt - Glyphs.Width * Math.Min(2, place), y, B("DCode"), dpi, false, w - 40);
                    Glyphs.Draw(d, p[1], Math.Max(e + 14, TextAt + Glyphs.Width * 9), y, B("Faint"), dpi, false, w - 6);
                    continue;
                }
                if (r.Kind == What.Code && r.At >= Math.Min(From, To) && r.At <= Math.Max(From, To))
                    d.DrawRectangle(here ? Pick : PickLine, null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                else if (k == hover)
                    d.DrawRectangle(HoverRow, null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                if (r.At == ip && r.Kind == What.Code)
                {
                    d.DrawRectangle(B("Mark"), null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                }
                if (place > 0)
                    Glyphs.Draw(d, Place(r.At), AddressAt, y, B(S.Changes.Any(c => r.At >= c.At && r.At < c.At + c.Length) ? "Bad" : "Faint"), dpi);
                if (r.Kind == What.Unreadable)
                {
                    Glyphs.Draw(d, "This memory can't be read.", CodeAt, y, B("Faint"), dpi);
                    continue;
                }
                if (r.Kind == What.Padding)
                {
                    Glyphs.Draw(d, r.Note, CodeAt, y, B("DEmpty"), dpi);
                    continue;
                }
                if (bytes)
                    Glyphs.Draw(d, string.Join(" ", r.Raw.Take(8).Select(b => b.ToString("X2"))) + (r.Raw.Length > 8 ? "\u2026" : ""), CodeAt, y, B("DEmpty"), dpi);
                double x = TextAt;
                foreach (var (t, b) in r.Text)
                {
                    if (Lit != null && Same(t) == Lit && x < w)
                        d.DrawRoundedRectangle(B("Same"), null, new Rect(x - 1, y + 2, Math.Min(w - x, t.Length * Glyphs.Width + 2), Glyphs.Row - 4), 2, 2);
                    if (r.At == overAt && x == overX)
                        d.DrawRectangle(b, null, new Rect(x, y + Glyphs.Row - 3, Math.Min(w - x, t.Length * Glyphs.Width), 1));
                    x = Glyphs.Draw(d, t, x, y, b, dpi, false, w - 4);
                }
                if (r.Note != null)
                    Glyphs.Draw(d, r.Note, Math.Max(x + Glyphs.Width * 3, TextAt + Glyphs.Width * 46), y, r.NoteTone, dpi, false, w - 6);
                if (stops != null && stops.Any(s => s.Kind == Watch.Run && s.At == r.At))
                    d.DrawEllipse(stops.First(s => s.Kind == Watch.Run && s.At == r.At) is var pt && pt.Off ? null : B(pt.Pause ? "Accent" : "DText"), pt.Off ? new Pen(B("Accent"), 1.2) : null, new Point(9, y + Glyphs.Row / 2), 4.5, 4.5);
                if (r.At == ip)
                {
                    var tri = new StreamGeometry();
                    using (var c = tri.Open())
                    {
                        c.BeginFigure(new Point(5, y + 5), true, true);
                        c.LineTo(new Point(13, y + Glyphs.Row / 2), false, false);
                        c.LineTo(new Point(5, y + Glyphs.Row - 5), false, false);
                    }
                    d.DrawGeometry(B("Warn"), null, tri);
                }
                if (r.Kind == What.Code && S.Marked(r.At))
                {
                    var flag = new StreamGeometry();
                    using (var c = flag.Open())
                    {
                        c.BeginFigure(new Point(17, y + 4), true, true);
                        foreach (var q in new[] { new Point(23, y + 4), new Point(23, y + Glyphs.Row - 4), new Point(20, y + Glyphs.Row - 7), new Point(17, y + Glyphs.Row - 4) })
                            c.LineTo(q, false, false);
                    }
                    d.DrawGeometry(B("AccentText"), null, flag);
                }
            }
            if (Prefs.Now.Arrows)
                Arrows(d);
        }
        long overAt; double overX = -1;
        /// <summary>The word at a point, where it stands, and where it leads.</summary>
        (string t, Rect at, long to) WordAt(Point p)
        {
            var r = RowAt(p);
            if (r?.Kind != What.Code)
                return default;
            double x = TextAt, y = (int)(p.Y / Glyphs.Row) * Glyphs.Row;
            foreach (var (t, b) in r.Text)
            {
                double e = x + t.Length * Glyphs.Width;
                if (p.X >= x && p.X < e)
                    return (t, new Rect(x, y, e - x, Glyphs.Row), ReferenceEquals(b, B("DCode")) || ReferenceEquals(b, B("Muted")) && t.Length > 2 ? r.Goes != 0 ? r.Goes : Code.Target(r.I) : 0);
                x = e;
            }
            return default;
        }
        string Place(long at)
        {
            var m = S.ModuleAt(at);
            return m == null ? at.ToString("X") : m.Base == S.Game.Main.Base ? "+" + (at - m.Base).ToString("X") : (m.Name.Length > 8 ? m.Name[..7] + "\u2026" : m.Name) + "+" + (at - m.Base).ToString("X");
        }

        void Arrows(DrawingContext d)
        {
            var at = new Dictionary<long, int>();
            for (int k = 0; k < rows.Count; k++)
                if (rows[k].Kind == What.Code)
                    at[rows[k].At] = k;
            const int most = 7;
            var lanes = new List<(int a, int b)>[most];
            for (int i = 0; i < most; i++)
                lanes[i] = new();
            var late = new List<Action>();
            foreach (var (row, to, k, up) in rows.Select((r, k) => (r, r.Kind == What.Code && (r.I.IsJmpShortOrNear || r.I.IsJccShortOrNear) ? (long)r.I.NearBranchTarget : 0, k, false)).Where(x => x.Item2 != 0).Select(x => (x.r, x.Item2, x.k, x.Item2 <= x.r.At)).OrderBy(x => Math.Abs(x.Item2 - x.r.At)).ToList())
            {
                bool seen = at.TryGetValue(to, out var j);
                if (!seen && S.Study(to)?.Function(to).start != S.Study(row.At)?.Function(row.At).start)
                    continue;
                int end = seen ? j : up ? -1 : rows.Count;
                int a = Math.Min(k, end), b = Math.Max(k, end);
                int lane = Array.FindIndex(lanes, l => l.All(q => b < q.a || a > q.b));
                if (lane < 0)
                    lane = most - 1;
                lanes[lane].Add((a, b));
                bool mine = row.At == From || to == From;
                bool maybe = row.I.IsJccShortOrNear;
                var tone = B(mine ? "Warn" : maybe ? "DReal" : "DNumber");
                var pen = new Pen(tone, mine ? 2.2 : 1.4); /* colours as in the graph */
                if (maybe)
                    pen.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                pen.Freeze();
                double x = Math.Round(Gutter - 15 - lane * 7) + .5, y1 = Math.Round(k * Glyphs.Row + Glyphs.Row / 2) + .5, y2 = Math.Round(end * Glyphs.Row + Glyphs.Row / 2) + .5, x0 = Gutter - 7;
                void Draw()
                {
                    d.DrawLine(pen, new Point(x0, y1), new Point(x, y1));
                    d.DrawLine(pen, new Point(x, y1), new Point(x, Math.Clamp(y2, 0, ActualHeight)));
                    if (!seen)
                        return;
                    d.DrawLine(pen, new Point(x, y2), new Point(x0 - 5, y2));
                    var head = new StreamGeometry();
                    using (var c = head.Open())
                    {
                        c.BeginFigure(new Point(x0, y2), true, true);
                        c.LineTo(new Point(x0 - 6, y2 - 3.5), false, false);
                        c.LineTo(new Point(x0 - 6, y2 + 3.5), false, false);
                    }
                    d.DrawGeometry(tone, null, head);
                }
                if (mine)
                    late.Add(Draw);
                else
                    Draw();
            }
            foreach (var x in late)
                x();
        }

        // ---- hands ----

        /// <summary>Marks a line, or everything from the marked line to this one.</summary>
        public void Mark(long at, bool more = false)
        {
            To = at;
            if (!more)
                From = at;
            S.Point(at, this);
            InvalidateVisual();
            Changed?.Invoke();
        }
        Row RowAt(Point p)
        {
            int k = (int)(p.Y / Glyphs.Row);
            return k >= 0 && k < rows.Count ? rows[k] : null;
        }
        public Rect RowRect(long at)
        {
            int k = rows.FindIndex(r => r.At == at && r.Kind == What.Code);
            return new Rect(TextAt - 6, Math.Max(0, k) * Glyphs.Row, Math.Max(100, ActualWidth - TextAt), Glyphs.Row);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (peek.Wheel(e.Delta))
                return;
            peek.Close();
            Scroll(-e.Delta / 40);
            e.Handled = true;
        }
        public void Scroll(int lines)
        {
            if (S.Game == null || Top == 0)
                return;
            if (lines < 0)
                for (int i = 0; i < -lines; i++)
                    Top = Before(Top);
            else
            {
                var r = rows.Where(r => r.Kind is What.Code or What.Padding).ToList();
                if (r.Count > 1)
                    Top = r[Math.Min(lines, r.Count - 1)].At;
            }
            Refresh();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var r = RowAt(e.GetPosition(this));
            if (r == null || r.Kind is What.Space or What.Unreadable)
                return;
            long at = r.At;
            if (e.ChangedButton == MouseButton.XButton1)
            {
                S.Back();
                return;
            }
            if (e.ChangedButton == MouseButton.XButton2)
            {
                S.Forward();
                return;
            }
            if (e.ChangedButton == MouseButton.Left && e.GetPosition(this).X < 18)
            {
                MainWindow.Now.ToggleStop(at);
                return;
            }
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
            {
                Follow();
                return;
            }
            if (e.ChangedButton == MouseButton.Right && at >= Math.Min(From, To) && at <= Math.Max(From, To))
                return;
            if (e.ChangedButton == MouseButton.Left)
                Lit = Same(WordAt(e.GetPosition(this)).t);
            if (Keyboard.Modifiers == ModifierKeys.Shift)
                To = at;
            else
            {
                From = To = at;
                if (e.ChangedButton == MouseButton.Left)
                    CaptureMouse();
            }
            S.Point(at, this);
            InvalidateVisual();
            Changed?.Invoke();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var (_, place_, to_) = WordAt(e.GetPosition(this));
            double was = overX;
            overX = to_ == 0 ? -1 : place_.X;
            overAt = to_ == 0 ? 0 : RowAt(e.GetPosition(this)).At;
            if (was != overX)
                InvalidateVisual();
            if (e.LeftButton == MouseButtonState.Released)
                peek.Over(to_, place_);
            int k = (int)(e.GetPosition(this).Y / Glyphs.Row);
            if (IsMouseCaptured)
            {
                var r = RowAt(e.GetPosition(this));
                if (r?.Kind == What.Code && To != r.At)
                {
                    To = r.At;
                    InvalidateVisual();
                    Changed?.Invoke();
                }
            }
            if (k != hover)
            {
                hover = k;
                InvalidateVisual();
            }
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            base.OnMouseUp(e);
        }

        /// <summary>The marked instructions.</summary>
        public List<Instruction> Marked()
        {
            long a = Math.Min(From, To), b = Math.Max(From, To);
            return S.Game == null || a == 0 || InTable(a) != 0 ? new() : Code.Decode(S.Game, a, 5000, (int)Math.Min(b - a + 15, 60000)).TakeWhile(i => (long)i.IP <= b).ToList();
        }
        public Instruction Current => S.Game == null || From == 0 || InTable(From) != 0 ? default : Code.Decode(S.Game, From, 1).FirstOrDefault();
        /// <summary>Goes where the marked instruction points: its jump, call, or the memory it uses.</summary>
        public void Follow()
        {
            if (S.Study(From) is { } st && st.TableAt(From).size == 4)
            {
                S.Go(st.Goes(From));
                return;
            }
            var i = Current;
            if (i.Length == 0)
                return;
            long t = Code.Target(i);
            if (t == 0 && !S.Game.Is64)
                for (int k = 0; k < i.OpCount; k++)
                {
                    if (i.GetOpKind(k) == OpKind.Immediate32 && S.ModuleAt(i.Immediate32) != null)
                        t = i.Immediate32;
                    if (i.GetOpKind(k) == OpKind.Memory && i.MemoryBase == Register.None)
                        t = (long)i.MemoryDisplacement64;
                }
            if (i.FlowControl is FlowControl.IndirectCall or FlowControl.IndirectBranch && t != 0 && S.Game.TryRead(t, S.Game.PtrSize, out var b))
                t = S.Game.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
            if (t == 0 && S.Debugger?.PausedAt is { } r && r.Ip == From)
                t = Code.Address(i, r);
            if (t != 0)
                S.Go(t);
            else
                MainWindow.Now.Say("Where this goes depends on a register. Pause on it, then follow it.");
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            bool shift = Keyboard.Modifiers == ModifierKeys.Shift;
            if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
                return;
            long next = 0;
            switch (e.Key)
            {
                case Key.Down:
                    {
                        var i = Code.Decode(S.Game, To, 1).FirstOrDefault();
                        next = S.Study(To)?.TableAt(To) is { size: > 0 } tb ? Math.Min(tb.end, To + (tb.size == 4 ? 4 : 16)) : i.Length > 0 ? (long)i.NextIP : 0;
                        while (next != 0 && S.Game.TryRead(next, 2, out var c) && c[0] == 0xCC && c[1] == 0xCC)
                            next++;
                        if (next != 0 && S.Game.TryRead(next, 1, out var c1) && c1[0] == 0xCC)
                            next++;
                        break;
                    }
                case Key.Up:
                    next = Before(To);
                    while (S.Game.TryRead(next, 1, out var c2) && c2[0] == 0xCC && next > 0x10000)
                        next = Before(next);
                    break;
                case Key.PageDown:
                    Scroll(Rows - 3);
                    e.Handled = true;
                    return;
                case Key.PageUp:
                    Scroll(-(Rows - 3));
                    e.Handled = true;
                    return;
                case Key.Home:
                    {
                        var f = S.Study(From)?.Function(From) ?? default;
                        if (f.start != 0)
                            next = f.start;
                        break;
                    }
                case Key.Enter:
                    Follow();
                    e.Handled = true;
                    return;
                default:
                    return;
            }
            if (next == 0)
                return;
            e.Handled = true;
            To = next;
            if (!shift)
            {
                From = next;
                S.Point(next, this);
            }
            int k = rows.FindIndex(r => r.At == next && r.Kind == What.Code);
            if (k < 0 || k >= Rows - 1)
                Scroll(e.Key == Key.Up ? -3 : 3);
            if (rows.All(r => r.At != next))
                Show(next, !shift);
            InvalidateVisual();
            Changed?.Invoke();
        }
    }
}
