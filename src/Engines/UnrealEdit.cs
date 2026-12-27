using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// Changes Blueprint functions while the game runs. A changed statement moves next to the script, and a jump leads there and back: the game keeps its own list of instructions, so it can still throw it away, and what stood there is written down beside it, for a PCEngine that
    /// comes after one that ended without letting go. When a level brings a class back anew, it is changed again. Everything goes back when PCEngine lets go.
    /// </summary>
    public sealed partial class UnrealView
    {
        sealed class Edit
        {
            public long Fn, At; public string Class, Name; public byte[] Was, Live; public readonly Dictionary<int, byte[]> Says = new(); public readonly Dictionary<int, int> Ends = new(); public readonly Dictionary<int, int[]> Off = new(); public readonly Dictionary<int, bool> Asks = new(); public byte[] Answer; public string Says_; /* what was asked for, to do it again */ public string Always;
            public bool Empty => Answer == null && Says.Count + Off.Count + Asks.Count == 0;
        }
        readonly Dictionary<long, Edit> edits = new(); bool undoing; Timer watch;
        byte[] Now(long fn)
        {
            lock (edits)
                if (edits.TryGetValue(fn, out var e))
                    return e.Was;
            return Cleaned(fn) ?? throw new FormatException("its instructions are gone");
        }
        static int Int(byte[] b, int at) => BitConverter.ToInt32(b, at); static readonly byte[] mark = Encoding.ASCII.GetBytes("PCEngine: before");
        /// <summary>The instructions of a function. A jump out of them was left by a PCEngine that ended without letting go: what stood there is written in front of where it leads, and goes back.</summary>
        byte[] Cleaned(long fn)
        {
            var c = U.ScriptOf(fn);
            if (c == null)
                return null;
            long data = U.ScriptAt(fn);
            for (int i = 0; i + 5 <= c.Length; i++)
                if (c[i] == 6 && Int(c, i + 1) is var to && (to < 0 || to >= c.Length) && p.TryRead(data + to - 24, 24, out var h) && h.AsSpan(8, 16).SequenceEqual(mark) && Int(h, 4) == i && Int(h, 0) is > 4 and < 1 << 20 and var n && i + n <= c.Length)
                {
                    var was = p.Read(data + to - 24 - n, n);
                    was.CopyTo(c, i);
                    Hold(() => p.Write(data + i, was));
                }
            return c;
        }
        void Put(Kismet y, byte[] now)
        {
            if (y.Op is 0xF2 or 0xF3)
            {
                y.N = y.Op == 0xF2 ? BitConverter.ToSingle(now) : BitConverter.ToDouble(now);
                return;
            }
            if (now.Length == 9 && now[0] is 0x1C or 0x46 or 0x68)
            {
                y.P = BitConverter.ToInt64(now, 1);
                return;
            }
            var k = Kismet.One(now, U.ScriptName, U.ScriptWide);
            y.Op = k.Op;
            y.P = k.P;
            y.N = k.N;
            y.T = k.T;
        }
        /// <summary>No instruction runs while one is written.</summary>
        void Hold(Action a)
        {
            bool was = p.Frozen;
            if (!was)
                p.Freeze(true);
            try
            {
                a();
            }
            finally { if (!was) p.Freeze(false); }
        }

        // ---- from text to instructions ----

        byte[] Bytes(Place s, string now, out string why)
        {
            why = null;
            var c = Now(s.Fn);
            var no = CultureInfo.InvariantCulture;
            byte op = c[s.Op];
            int size = s.End - s.Op;
            byte[] With(byte o, byte[] b) => b.Prepend(o).ToArray();
            switch (s.What)
            {
                case Spot_.Int:
                    if (size == 9)
                    {
                        if (long.TryParse(now, out var l))
                            return With(op, BitConverter.GetBytes(l));
                        why = "that number is too big for this place.";
                        return null;
                    }
                    if (!int.TryParse(now, out var i))
                    {
                        why = "that number is too big for this place.";
                        return null;
                    }
                    return size == 5 || i is not (0 or 1) ? With(0x1D, BitConverter.GetBytes(i)) : new[] { (byte)(0x25 + i) };
                case Spot_.Byte:
                    if (int.TryParse(now, out var b))
                    {
                        if (b is >= 0 and < 256)
                            return new[] { op, (byte)b };
                        if (op == 0x2C)
                            return With(0x1D, BitConverter.GetBytes(b));
                    }
                    why = "a number from 0 to 255 goes here.";
                    return null;
                case Spot_.Real:
                    {
                        if (!double.TryParse(now, NumberStyles.Float, no, out var d))
                        {
                            why = "a number goes here.";
                            return null;
                        }
                        return size == 4 ? BitConverter.GetBytes((float)d) : size == 8 ? BitConverter.GetBytes(d) : op == 0x1E ? With(op, BitConverter.GetBytes((float)d)) : With(op, BitConverter.GetBytes(d));
                    }
                case Spot_.Yes:
                    return new[] { (byte)(now == "true" ? 0x27 : 0x28) };
                case Spot_.Name:
                    {
                        var n = now[1..^1];
                        int num = 0;
                        int at = U.NameIndex(n);
                        if (at < 0 && Regex.Match(n, @"^(.+)_(\d{1,8})$") is { Success: true } m)
                        {
                            at = U.NameIndex(m.Groups[1].Value);
                            num = int.Parse(m.Groups[2].Value) + 1;
                        }
                        if (at < 0)
                        {
                            why = $"the game doesn't know the name {n}.";
                            return null;
                        }
                        var o = new byte[1 + U.ScriptName];
                        o[0] = 0x21;
                        BitConverter.GetBytes(at).CopyTo(o, 1);
                        if (U.ScriptName == 12)
                            BitConverter.GetBytes(at).CopyTo(o, 5);
                        BitConverter.GetBytes(num).CopyTo(o, U.ScriptName - 3);
                        return o;
                    }
                case Spot_.Text:
                    return Text(Regex.Unescape(now[1..^1]));
                case Spot_.Word:
                    {
                        var w = now[(now.IndexOf('.') + 1)..].Trim('`');
                        foreach (var (v, n) in ListOf(s.Among))
                            if (n.Equals(w, StringComparison.OrdinalIgnoreCase))
                                return new[] { op, (byte)v };
                        why = $"{w} isn't in this list. There is " + string.Join(", ", ListOf(s.Among).Values.Take(12).Select(Plainly)) + (ListOf(s.Among).Count > 12 ? "\u2026" : ".");
                        return null;
                    }
                case Spot_.Sign:
                    {
                        var g = FunOf(BitConverter.ToInt64(c, s.Op + 1));
                        var tail = g.Name[g.Name.IndexOf('_')..];
                        if (s.With != null)
                        {
                            if (now.Length < 2 || now[^1] != '=' || "+-*/".IndexOf(now[0]) < 0)
                            {
                                why = "+=, -=, *= or /= goes here.";
                                return null;
                            }
                            now = now[..^1];
                        }
                        var want = s.Not ? now switch
                        {
                            "==" => "!=",
                            "!=" => "==",
                            "<" => ">=",
                            ">=" => "<",
                            ">" => "<=",
                            "<=" => ">",
                            _ => null
                        } : now;
                        foreach (var (word, sign) in Signs)
                            if (sign == want && Reached(g.Owner, word + tail) is var f and not 0)
                                return With(op, BitConverter.GetBytes(f));
                        why = $"the engine has no {now} for these values.";
                        return null;
                    }
                default:
                    why = "this can't change.";
                    return null;
            }
        }
        static byte[] Text(string t) => t.All(ch => ch is > (char)0 and < (char)128) ? new byte[] { 0x1F }.Concat(Encoding.ASCII.GetBytes(t)).Append((byte)0).ToArray() : new byte[] { 0x34 }.Concat(Encoding.Unicode.GetBytes(t + "\0")).ToArray();

        public string Rewrite(long id, string text)
        {
            var shown = new HashSet<long>();
            var (was, spots) = Compose(id, false, shown);
            if (was == null)
                return SourceWhy;
            text = text.Replace("\r", "");
            if (text == was)
                return null;
            if (text == Original(id))
            {
                lock (edits)
                    foreach (long f in shown)
                        Again(f);
                return null;
            }
            int a = 0, b = 0;
            string No(int at, string why) => $"Line {text.AsSpan(0, Math.Min(at, text.Length)).Count('\n') + 1}: {why}";
            const string Only = "in Blueprints numbers, texts, names, true and false, comparisons and arithmetic can change, a condition can become true or false, and // in front of a line that does something switches it off. The rest was compiled when the game was made.";
            var todo = new List<(Place s, string now, byte[] bytes)>();
            int over = -1;
            foreach (var s in spots.OrderBy(x => x.From).ThenBy(x => x.What != Spot_.Line).ThenBy(x => x.What != Spot_.Ask))
            {
                if (s.From < over)
                    continue;
                int gap = s.From - a;
                if (b + gap > text.Length || string.CompareOrdinal(was, a, text, b, gap) != 0)
                {
                    int k = 0;
                    while (k < gap && b + k < text.Length && was[a + k] == text[b + k])
                        k++;
                    return No(b + k, Only);
                }
                a = s.From;
                b += gap;
                var old = was.Substring(s.From, s.Size);
                if (s.What == Spot_.Ask)
                {
                    if (old is not ("true" or "false") && string.CompareOrdinal(was, a, text, b, Math.Min(s.Size, 6)) == 0 && !Regex.IsMatch(text[b..Math.Min(text.Length, b + 7)], @"^(true|false)\)"))
                        continue;
                    var yes = Regex.Match(text[b..Math.Min(text.Length, b + 7)], @"^(true|false)(?=\) )");
                    if (!yes.Success)
                    {
                        if (old is "true" or "false" && s.Size == old.Length && Asked(s))
                            return No(b, "this condition was changed: true or false goes here, or put the function back.");
                        continue;
                    }
                    if (yes.Value != old)
                        todo.Add((s, yes.Value, null));
                    a = over = s.From + s.Size;
                    b += yes.Length;
                    continue;
                }
                a = s.From + s.Size;
                var m = Regex.Match(text[b..Math.Min(text.Length, b + 4000)], s.What switch
                {
                    Spot_.Line => @"^(//[ \t]*)?",
                    Spot_.Int or Spot_.Byte => @"^-?\d+(?![\d.])",
                    Spot_.Real => @"^-?\d+(\.\d+)?([eE][-+]?\d+)?",
                    Spot_.Yes => @"^(true|false)\b",
                    Spot_.Name => @"^'[^'\n]*'",
                    Spot_.Text => "^\"(\\\\.|[^\"\\\\\n])*\"",
                    Spot_.Word => @"^\w+\.(`[^`\n]+`|\w+)",
                    _ => @"^[-+*/%<>=!&|^]+"
                });
                if (!m.Success)
                    return No(b, s.What switch
                    {
                        Spot_.Int or Spot_.Byte => "a whole number goes here.",
                        Spot_.Real => "a number goes here.",
                        Spot_.Yes => "true or false goes here.",
                        Spot_.Name => "a name goes here, like 'Health'.",
                        Spot_.Text => "a text goes here.",
                        Spot_.Word => "one of the names of this list goes here.",
                        _ => "a comparison or a sign of arithmetic goes here."
                    });
                var now = m.Value;
                b += now.Length;
                if (s.What == Spot_.Line ? now == "" == (old == "") : now == old)
                    continue;
                if (s.What == Spot_.Line)
                {
                    if (s.End - s.Op < 5)
                        return No(b, "this line is too short to be switched off.");
                    todo.Add((s, now, null));
                    continue;
                }
                var bytes = Bytes(s, now, out var why);
                if (bytes == null)
                    return No(b - now.Length, why);
                todo.Add((s, now, bytes));
            }
            if (was[a..] != text[b..])
            {
                int k = 0;
                while (a + k < was.Length && b + k < text.Length && was[a + k] == text[b + k])
                    k++;
                return No(b + k, Only);
            }
            lock (edits)
                foreach (var g in todo.GroupBy(x => x.s.Fn))
                {
                    var e = EditOf(g.Key);
                    foreach (var (s, now, bytes) in g)
                        switch (s.What)
                        {
                            case Spot_.Line:
                                if (now == "")
                                    e.Off.Remove(s.Op);
                                else
                                    e.Off[s.Op] = s.With;
                                break;
                            case Spot_.Ask:
                                e.Asks[s.Op] = now == "true" != s.Not;
                                break;
                            default:
                                if (bytes.AsSpan().SequenceEqual(e.Was.AsSpan(s.Op, s.End - s.Op)))
                                    e.Says.Remove(s.Op);
                                else
                                {
                                    e.Says[s.Op] = bytes;
                                    e.Ends[s.Op] = s.End;
                                }
                                break;
                        }
                    if (Apply(e) is { } bad)
                        return bad;
                }
            return null;
            bool Asked(Place s)
            {
                lock (edits)
                    return edits.TryGetValue(s.Fn, out var e) && e.Asks.ContainsKey(s.Op);
            }
        }
        /// <summary>Whether any Blueprint runs with a change of ours now.</summary>
        public bool Edited
        {
            get
            {
                lock (edits)
                    return edits.Count > 0;
            }
        }
        public string Original(long id)
        {
            lock (edits)
                if (edits.Count == 0)
                    return null;
            var shown = new HashSet<long>();
            if (Compose(id, false, shown).text == null)
                return null;
            lock (edits)
                if (!shown.Any(edits.ContainsKey))
                    return null;
            return Compose(id, true).text;
        }

        // ---- into the game ----

        Edit EditOf(long fn)
        {
            if (edits.TryGetValue(fn, out var e))
                return e;
            var c = Cleaned(fn) ?? throw new InvalidOperationException("This function has no instructions any more.");
            e = new Edit { Fn = fn, At = U.ScriptAt(fn), Class = U.NameOf(U.OuterOf(fn)), Name = U.NameOf(fn), Was = c, Live = (byte[])c.Clone() };
            edits[fn] = e;
            if (!undoing)
            {
                undoing = true;
                p.OnRelease(PutBack);
            }
            watch ??= new Timer(_ => { try { if (Monitor.TryEnter(edits)) try { Return(); } finally { Monitor.Exit(edits); } } catch (Exception x) when (x is BadAddress or InvalidOperationException or FormatException or System.ComponentModel.Win32Exception) { } }, null, 2000, 2000);
            return e;
        }
        /// <summary>The function is still the one that was changed.</summary>
        bool There(Edit e)
        {
            try
            {
                return p.TryRead(e.Fn + U.ScriptOff, 12, out var b) && BitConverter.ToInt64(b) == e.At && Int(b, 8) == e.Was.Length && U.IsObject(e.Fn) && U.NameOf(e.Fn) == e.Name && p.TryRead(e.At, e.Live.Length, out var c) && c.AsSpan().SequenceEqual(e.Live);
            }
            catch (BadAddress) { return false; }
        }
        long laying, layEnd; long Lay(long near, byte[] b)
        {
            int n = b.Length + 15 & ~15;
            if (laying + n > layEnd || Math.Abs(laying - near) > 0x7FF00000)
            {
                int size = Math.Max(n, 0x10000);
                laying = p.AllocKept(size, near);
                layEnd = laying + size;
            }
            long at = laying;
            if (Math.Abs(at - near) > 0x7FFE0000)
                throw new InvalidOperationException("There is no room near this function.");
            laying += n;
            p.Write(at, b);
            return at;
        }
        /// <summary>Makes the game's instructions what an edit asks for. Why not, or null.</summary>
        string Apply(Edit e)
        {
            var c = (byte[])e.Was.Clone();
            int Aside(int at, int size, Func<int, byte[]> make)
            {
                int n = Math.Max(5, size);
                var body = make(0);
                long to = Lay(e.At, e.Was.AsSpan(at, n).ToArray().Concat(BitConverter.GetBytes(n)).Concat(BitConverter.GetBytes(at)).Concat(mark).Concat(body).ToArray()) + n + 24;
                int far = checked((int)(to - e.At));
                p.Write(to, make(far));
                c[at] = 6;
                BitConverter.GetBytes(far).CopyTo(c, at + 1);
                return far;
            }
            static byte[] Jump(int to) => BitConverter.GetBytes(to).Prepend((byte)6).ToArray();
            var code = Kismet.All(e.Was, U.ScriptName, U.ScriptWide);
            var at = code.ToDictionary(s => s.At);
            if (e.Answer != null)
            {
                if (e.Was.Length < 5)
                    return e.Name + " does nothing already.";
                Aside(0, 5, _ => e.Answer);
            }
            else
            {
                var off = e.Off.SelectMany(o => (o.Value ?? Array.Empty<int>()).Append(o.Key)).ToHashSet();
                foreach (var s in code)
                {
                    if (off.Contains(s.At))
                    {
                        if (s.End - s.At < 5)
                            return "A part of this line is too short to be switched off.";
                        Aside(s.At, s.End - s.At, _ => Jump(s.End));
                        continue;
                    }
                    if (e.Asks.TryGetValue(s.At, out bool yes) && s.End - s.At >= 5)
                    {
                        Aside(s.At, s.End - s.At, _ => yes ? Jump(s.End) : s.Op == 0x4F ? new byte[] { 0x4D } : Jump(s.To));
                        continue;
                    }
                    var now = e.Says.Where(x => x.Key >= s.At && x.Key < s.End).Select(x => (from: x.Key, to: e.Ends[x.Key], x.Value)).OrderBy(x => x.from).ToList();
                    if (now.Count == 0)
                        continue;
                    if (s.End - s.At < 5)
                    {
                        if (now.Any(x => x.Value.Length != x.to - x.from))
                            return "There is no room for this here.";
                        foreach (var (from, _, v) in now)
                            v.CopyTo(c, from);
                        continue;
                    }
                    Aside(s.At, s.End - s.At, far => Moved(e.Was, s, now, far));
                }
            }
            if (!There(e))
            {
                edits.Remove(e.Fn);
                return "The game threw this function away meanwhile. Open it again.";
            }
            Hold(() => { for (int i = 0; i < c.Length; i++) if (c[i] != e.Live[i]) { int k = i; while (k < c.Length && c[k] != e.Live[k]) k++; p.Write(e.At + i, c[i..k]); i = k; } });
            e.Live = c;
            wrote.Clear();
            if (e.Empty)
                edits.Remove(e.Fn);
            return null;
        }
        /// <summary>A statement in another place with other values in it, and a jump back behind it: distances from the start of the script and between its parts are counted anew.</summary>
        static byte[] Moved(byte[] c, Kismet s, List<(int from, int to, byte[] now)> l, int far)
        {
            var o = new List<byte>();
            int at = s.At;
            foreach (var (from, to, now) in l)
            {
                o.AddRange(c[at..from]);
                o.AddRange(now);
                at = to;
            }
            o.AddRange(c[at..s.End]);
            var b = o.ToArray();
            int Off(int x) => x - s.At + l.Where(e => e.to <= x).Sum(e => e.now.Length - (e.to - e.from));
            foreach (var (where, start) in s.All().Where(y => y.Far != null).SelectMany(y => y.Far))
            {
                int v = Int(c, where);
                BitConverter.GetBytes(start ? v > s.At && v <= s.End ? far + Off(v) : v : Off(where + 12 + v) - Off(where + 12)).CopyTo(b, Off(where));
            }
            return b.Append((byte)6).Concat(BitConverter.GetBytes(s.End)).ToArray();
        }
        void Again(long fn)
        {
            if (!edits.TryGetValue(fn, out var e))
                return;
            Undo(e);
            edits.Remove(fn);
            wrote.Clear();
        }
        void Undo(Edit e)
        {
            if (!There(e))
                return;
            Hold(() => { for (int i = 0; i < e.Was.Length; i++) if (e.Was[i] != e.Live[i]) { int k = i; while (k < e.Was.Length && e.Was[k] != e.Live[k]) k++; p.Write(e.At + i, e.Was[i..k]); i = k; } });
        }
        void PutBack()
        {
            lock (edits)
            {
                undoing = false;
                watch?.Dispose();
                watch = null;
                foreach (var e in edits.Values)
                    try
                    {
                        Undo(e);
                    }
                    catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
                edits.Clear();
            }
        }
        /// <summary>A level that loads anew brings its classes back as they were made: what was changed is changed again.</summary>
        void Return()
        {
            foreach (var e in edits.Values.ToList())
            {
                if (There(e) || !p.Alive)
                    continue;
                long k = U.FindClass(e.Class), fn = k == 0 ? 0 : U.Functions(k).FirstOrDefault(f => U.NameOf(f) == e.Name);
                if (fn == 0 || fn == e.Fn && p.ReadPtr(fn + U.ScriptOff) == e.At)
                    continue;
                var c = U.ScriptOf(fn);
                if (c == null || c.Length != e.Was.Length)
                {
                    edits.Remove(e.Fn);
                    continue;
                }
                var a = Kismet.All(e.Was, U.ScriptName, U.ScriptWide).SelectMany(s => s.All()).Select(s => (s.At, s.Op));
                if (!Kismet.All(c, U.ScriptName, U.ScriptWide).SelectMany(s => s.All()).Select(s => (s.At, s.Op)).SequenceEqual(a))
                {
                    edits.Remove(e.Fn);
                    continue;
                }
                edits.Remove(e.Fn);
                Stale();
                var n = EditOf(fn);
                foreach (var (x, y) in e.Says)
                    n.Says[x] = y;
                foreach (var (x, y) in e.Ends)
                    n.Ends[x] = y;
                foreach (var (x, y) in e.Off)
                    n.Off[x] = y;
                foreach (var (x, y) in e.Asks)
                    n.Asks[x] = y;
                if (e.Answer != null)
                    (n.Answer, n.Says_) = Answers(FunOf(fn), e.Always, out _);
                n.Always = e.Always;
                if (Apply(n) is { } bad)
                    Log.Write($"blueprint {e.Class}.{e.Name}: {bad}");
                else
                    Log.Write($"blueprint {e.Class}.{e.Name} changed again");
            }
        }

        // ---- one answer ----

        public string Always(GameMethod m, string value, bool undo = false)
        {
            if (!m.Written)
                return $"{m.Name} is machine code: always works on its code.";
            Drawn();
            lock (edits)
            {
                if (undo)
                {
                    Again(m.Id);
                    return null;
                }
                if (edits.ContainsKey(m.Id))
                    return $"{m.Name} is already changed. Put that back first.";
                var g = FunOf(m.Id);
                if (U.ScriptOff <= 0)
                    return "This game's Blueprints can't be read.";
                var (answer, says) = Answers(g, value, out var why);
                if (answer == null)
                    return why;
                var e = EditOf(m.Id);
                e.Answer = answer;
                e.Says_ = says;
                e.Always = value;
                if (Apply(e) is not { } bad)
                    return null;
                edits.Remove(m.Id);
                return bad;
            }
        }
        (byte[] code, string says) Answers(Fun g, string value, out string why)
        {
            why = null;
            var outs = g.Takes.Where(t => (t.flags & 0x100) != 0 && (t.flags & 2) == 0).ToList();
            long into = g.Back != 0 ? g.Back : outs.Count == 1 ? outs[0].f : 0;
            if (value == null)
            {
                if (g.Back == 0)
                    return (new byte[] { 0x04, 0x0B, 0x53 }, "return;");
                why = $"{g.Name} answers a {TypeText(g.Back)}. Say which.";
                return default;
            }
            if (into == 0)
            {
                why = outs.Count > 1 ? $"{g.Name} gives {outs.Count} values back. Change the one you mean in Source." : $"{g.Name} answers nothing. Leave the answer out, and it does nothing.";
                return default;
            }
            var type = U.FieldType(into);
            value = value.Trim();
            byte[] by = null;
            var no = CultureInfo.InvariantCulture;
            byte[] With(byte op, byte[] b) => b.Prepend(op).ToArray();
            long among = ListAt(into);
            string says = value;
            switch (type)
            {
                case "BoolProperty":
                    if (Values.Yes(value) is not { } yes)
                    {
                        why = "Type yes or no.";
                        return default;
                    }
                    by = new[] { (byte)(yes ? 0x27 : 0x28) };
                    says = yes ? "true" : "false";
                    break;
                case "IntProperty":
                    if (int.TryParse(value, out var i))
                        by = With(0x1D, BitConverter.GetBytes(i));
                    break;
                case "Int64Property":
                    if (long.TryParse(value, out var l))
                        by = With(0x35, BitConverter.GetBytes(l));
                    break;
                case "FloatProperty":
                    if (float.TryParse(value, NumberStyles.Float, no, out var x))
                        by = With(0x1E, BitConverter.GetBytes(x));
                    break;
                case "DoubleProperty":
                    if (double.TryParse(value, NumberStyles.Float, no, out var d))
                        by = With(0x37, BitConverter.GetBytes(d));
                    break;
                case "ByteProperty":
                case "EnumProperty":
                    if (among != 0 && ListOf(among).FirstOrDefault(q => q.Value.Equals(value[(value.LastIndexOf('.') + 1)..].Trim('`'), StringComparison.OrdinalIgnoreCase)) is { Value: not null } w)
                        by = new byte[] { 0x24, (byte)w.Key };
                    else if (byte.TryParse(value, out var n))
                        by = new byte[] { 0x24, n };
                    break;
                case "StrProperty":
                    by = Text(value.Trim('"'));
                    says = Quote(value.Trim('"'));
                    break;
                case "NameProperty":
                    {
                        var c = "'" + value.Trim('\'', '"') + "'";
                        int at = U.NameIndex(c[1..^1]);
                        if (at >= 0)
                        {
                            by = new byte[1 + U.ScriptName];
                            by[0] = 0x21;
                            BitConverter.GetBytes(at).CopyTo(by, 1);
                            if (U.ScriptName == 12)
                                BitConverter.GetBytes(at).CopyTo(by, 5);
                            says = c;
                        }
                        break;
                    }
                case "ObjectProperty":
                case "ObjectPtrProperty":
                case "ClassProperty":
                    if (value is "null" or "nil" or "0" or "none")
                    {
                        by = new byte[] { 0x2A };
                        says = "null";
                    }
                    break;
            }
            if (by == null)
            {
                why = $"{g.Name} answers a {TypeText(into)}, and {value} isn't one that can be written down here.";
                return default;
            }
            if (g.Back != 0)
                return (by.Prepend((byte)0x04).Append((byte)0x53).ToArray(), $"return {says};");
            var put = new List<byte>();
            if (type == "BoolProperty")
                put.Add(0x14);
            else if (type.StartsWith("Object"))
                put.Add(0x5F);
            else
            {
                put.Add(0x0F);
                put.AddRange(BitConverter.GetBytes(into));
            }
            put.Add(0x48);
            put.AddRange(BitConverter.GetBytes(into));
            put.AddRange(by);
            put.AddRange(new byte[] { 0x04, 0x0B, 0x53 });
            return (put.ToArray(), $"{Plainly(Var(into))} = {says};");
        }

        // ---- the classes a level brings ----

        long world; DateTime asked = DateTime.UtcNow, renewed = DateTime.UtcNow; Task renewing; /// <summary>Levels bring classes of their own and take them along again: another level is looked through at once, the rest now and then.</summary>
        void Follow()
        {
            var now = DateTime.UtcNow;
            if ((now - asked).TotalSeconds < 2 || p.File_ != null || !p.Alive)
                return;
            asked = now;
            long w = 0;
            try
            {
                w = U.World();
            }
            catch (BadAddress) { }
            bool other = w != 0 && w != world;
            if (world == 0)
            {
                world = w;
                if (w != 0)
                    return;
            }
            if (other)
            {
                world = w;
                Renew();
            }
            else if ((now - renewed).TotalSeconds > 30 && renewing?.IsCompleted != false)
                renewing = Task.Run(Renew);
        }
        void Renew()
        {
            try
            {
                U.Renew();
                var l = Read(U.AllClasses());
                lock (gate)
                {
                    renewed = DateTime.UtcNow;
                    if (all == null)
                    {
                        all = l;
                        return;
                    }
                    var had = all.ToDictionary(c => c.Id);
                    var next = l.Select(c => had.GetValueOrDefault(c.Id) is { } o && o.Name == c.Name && o.Parent == c.Parent ? o : c).ToList();
                    var stay = next.Where(c => had.GetValueOrDefault(c.Id) == c).Select(c => c.Id).ToHashSet();
                    if (stay.Count == next.Count && stay.Count == had.Count)
                        return;
                    if (stay.Count < had.Count)
                        Stale();
                    all = next;
                }
            }
            catch (BadAddress) { }
        }
        /// <summary>Something went away, and something else may stand in its place.</summary>
        void Stale()
        {
            lock (gate)
            {
                known.Clear();
                methods.Clear();
                starts.Clear();
                lists.Clear();
                own.Clear();
                funs.Clear();
                classFor.Clear();
                called.Clear();
                within.Clear();
                kindOf.Clear();
                wrote.Clear();
                drawn = null;
                U.Forget();
            }
        }
    }
}
