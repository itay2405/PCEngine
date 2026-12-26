using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>What a Lua value is, whatever the version.</summary>
    public enum LuaKind
    {
        Nil, Bool, Light, Number, Text, Table, Function, Native, User, Thread, Other
    }

    /// <summary>
    /// How one version of Lua lays out its memory. Lua is open source, so all of this is known; only which version a game has must be found out.
    /// A cell is a value with its kind; a node is a key with its value; a table has a list part and a node part.
    /// </summary>
    public sealed class LuaShape
    {
        public string Name; public bool Is64; /* 51, 52, 53, 54, 55; LuaJIT is 51 with Jit 32 or 64: how long its pointers are */ public int Version, Jit; /* 32-bit 5.2 hides kinds inside numbers that can't exist */ public bool Hidden;
        public int Ptr, Cell, Node, KeyAt, KeyKind, Head; /* a text's length and its letters */ public int LenAt, ShortLen = -1, TextAt; public int Lists, Nodes, Meta, Size, Bits;
        public int Upvalues, Body, CountAt; /* of a function */ public int UpValue; /* of a script function's description */ public int Source, First, Last, Params, Locals, LocalCount, UpNames, UpNameSize;
        public static readonly LuaShape[] All = Make().ToArray();

        static IEnumerable<LuaShape> Make()
        {
            foreach (bool x in new[] { true, false })
            {
                int P = x ? 8 : 4;
                LuaShape S(int v, string n) => new()
                {
                    Name = n,
                    Version = v,
                    Is64 = x,
                    Ptr = P,
                    Head = P,
                    Cell = 16
                };
                var a = S(51, "Lua 5.1");
                a.Node = x ? 40 : 32;
                a.KeyAt = 16;
                a.KeyKind = 24;
                a.LenAt = x ? 16 : 12;
                a.TextAt = x ? 24 : 16;
                a.Bits = P + 3;
                a.Meta = x ? 16 : 8;
                a.Lists = x ? 24 : 12;
                a.Nodes = x ? 32 : 16;
                a.Size = x ? 56 : 28;
                a.CountAt = P + 3;
                a.Body = x ? 32 : 16;
                a.Upvalues = x ? 40 : 20;
                a.UpValue = x ? 16 : 8;
                a.UpNames = x ? 56 : 28;
                a.UpNameSize = P;
                a.Source = x ? 64 : 32;
                a.LocalCount = x ? 92 : 56;
                a.First = x ? 96 : 60;
                a.Last = x ? 100 : 64;
                a.Params = x ? 113 : 73;
                a.Locals = x ? 48 : 24;
                yield return a;
                var b = S(52, "Lua 5.2");
                b.Node = x ? 40 : 24;
                b.KeyAt = x ? 16 : 8;
                b.KeyKind = x ? 24 : 12;
                if (!x)
                {
                    b.Hidden = true;
                    b.Cell = 8;
                }
                b.LenAt = x ? 16 : 12;
                b.TextAt = x ? 24 : 16;
                b.Bits = P + 3;
                b.Size = x ? 12 : 8;
                b.Lists = x ? 16 : 12;
                b.Nodes = x ? 24 : 16;
                b.Meta = x ? 40 : 24;
                b.CountAt = P + 2;
                b.Body = x ? 24 : 12;
                b.Upvalues = x ? 32 : 16;
                b.UpValue = x ? 16 : 8;
                b.UpNames = x ? 56 : 28;
                b.UpNameSize = 2 * P;
                b.Source = x ? 72 : 36;
                b.LocalCount = x ? 100 : 60;
                b.First = x ? 104 : 64;
                b.Last = x ? 108 : 68;
                b.Params = x ? 120 : 76;
                b.Locals = x ? 48 : 24;
                yield return b;
                if (!x)
                {
                    var bb = b.Copy();
                    bb.Hidden = false;
                    bb.Cell = 16;
                    bb.Node = 32;
                    bb.KeyAt = 16;
                    bb.KeyKind = 24;
                    yield return bb;
                }
                var c = S(53, "Lua 5.3");
                c.Node = 32;
                c.KeyAt = 16;
                c.KeyKind = 24;
                c.LenAt = x ? 16 : 12;
                c.ShortLen = P + 3;
                c.TextAt = x ? 24 : 16;
                c.Bits = P + 3;
                c.Size = x ? 12 : 8;
                c.Lists = x ? 16 : 12;
                c.Nodes = x ? 24 : 16;
                c.Meta = x ? 40 : 24;
                c.CountAt = P + 2;
                c.Body = x ? 24 : 12;
                c.Upvalues = x ? 32 : 16;
                c.UpValue = 0;
                c.UpNames = x ? 88 : 64;
                c.UpNameSize = 2 * P;
                c.Source = x ? 104 : 72;
                c.LocalCount = x ? 36 : 32;
                c.First = x ? 40 : 36;
                c.Last = x ? 44 : 40;
                c.Params = P + 2;
                c.Locals = x ? 80 : 60;
                yield return c;
                var c0 = c.Copy();
                c0.ShortLen = -1;
                yield return c0; // 5.3.0 kept one kind of length
                var d = c.Copy();
                d.Version = 54;
                d.Name = "Lua 5.4";
                d.Node = 24;
                d.KeyAt = 16;
                d.KeyKind = 9;
                d.UpValue = x ? 16 : 8;
                d.UpNames = x ? 80 : 60;
                d.Source = x ? 112 : 76;
                d.First = x ? 44 : 40;
                d.Last = x ? 48 : 44;
                d.Locals = x ? 104 : 72;
                yield return d;
                var e = d.Copy();
                e.Version = 55;
                e.Name = "Lua 5.5";
                e.Meta = x ? 32 : 20;
                yield return e;
                // LuaJIT: 32-bit pointers even in 64-bit games, until 2.1's newer builds
                foreach (int text in new[] { 20, 16 })
                {
                    var j = new LuaShape { Name = "LuaJIT", Version = 51, Jit = 32, Is64 = x, Ptr = 4, Head = 5, Cell = 8, Node = 24, KeyAt = 8, KeyKind = 12, TextAt = text, LenAt = text - 4, Lists = 8, Meta = 16, Nodes = 20, Size = 24, Bits = 28, CountAt = 7, Upvalues = 20, Body = x ? 24 : 20, UpValue = 16, Params = 6, Source = 40, First = 44, Last = 48, UpNames = 56, Locals = 60 };
                    yield return j;
                }
                if (x)
                    foreach (int len in new[] { 20, 16 })
                        yield return new LuaShape { Name = "LuaJIT", Version = 51, Jit = 64, Is64 = true, Ptr = 8, Head = 9, Cell = 8, Node = 24, KeyAt = 8, KeyKind = 12, TextAt = 24, LenAt = len, Lists = 16, Meta = 32, Nodes = 40, Size = 48, Bits = 52, CountAt = 11, Upvalues = 40, Body = 40, UpValue = 32, Params = 10, Source = 64, First = 72, Last = 76, UpNames = 88, Locals = 96 };
            }
        }
        LuaShape Copy() => (LuaShape)MemberwiseClone();
        /// <summary>The byte that says what an object is, as it stands in its head.</summary>
        public bool IsHead(byte b, LuaKind k) => Jit != 0 ? b == k switch { LuaKind.Text => 4, LuaKind.Thread => 6, LuaKind.Function => 8, LuaKind.Table => 11, LuaKind.User => 12, _ => 255 } : (b & 15) == k switch { LuaKind.Text => 4, LuaKind.Table => 5, LuaKind.Function => 6, LuaKind.User => 7, LuaKind.Thread => 8, _ => 255 } && b < 0x40;
    }

    /// <summary>A Lua value as read from the game.</summary>
    public struct LuaValue
    {
        public LuaKind Kind; public long To; public double Number; public bool Whole, Yes;
    }

    /// <summary>Reads a game's Lua from outside: every table, text and function, with their addresses. Nothing runs in the game.</summary>
    public sealed class LuaMemory
    {
        public readonly Proc P; public readonly LuaShape Shape; public readonly long Globals; public long Registry
        {
            get; private set;
        } /* some games build Lua with short numbers */
        public readonly bool Short;
        public readonly struct Pair
        {
            public readonly LuaValue Key, Value; public readonly int At; public Pair(LuaValue k, LuaValue v, int at)
            {
                Key = k;
                Value = v;
                At = at;
            }
        }
        public sealed class Table
        {
            public long At, Nodes, List, Meta; public int NodeCount, ListCount; public byte[] Raw, ListRaw;
        }
        LuaMemory(Proc p, LuaShape s, long g)
        {
            P = p;
            Shape = s;
            Globals = g;
            if (s.Jit == 0)
                Short = Field(Read(Field(Read(g), "math").To), "pi") is { Kind: LuaKind.Number } pi && Math.Abs(pi.Number - Math.PI) > 1e-3;
        }

        /// <summary>Whether Lua is in the game at all: its version is written in the exe or one of its libraries.</summary>
        public static bool Likely(Proc p)
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var m in p.Modules().Take(200))
            {
                if (m.Size > 1 << 29 || m.Name.StartsWith("nv") || m.Name.StartsWith("ati"))
                    continue;
                string f = null;
                if (m != p.Main)
                {
                    try
                    {
                        f = p.PathOf(m);
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    if (f == null || f.StartsWith(win, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                var b = new byte[(1 << 20) + 32];
                for (long a = 0; a < m.Size; a += 1 << 20)
                {
                    int n = p.ReadSome(m.Base + a, b, (int)Math.Min(b.Length, m.Size - a));
                    var s = b.AsSpan(0, n);
                    if (s.IndexOf("_VERSION\0"u8) >= 0 || s.IndexOf("LuaJIT 2."u8) >= 0)
                        return true;
                }
            }
            return false;
        }
        /// <summary>The game's Lua: its table of globals is the one whose _VERSION says "Lua 5.something". With several, the one with the most in it.</summary>
        public static LuaMemory For(Proc p)
        {
            var words = Words(p, "_VERSION");
            if (words.Count == 0)
                return null;
            var texts = new List<(long at, LuaShape s)>();
            var wanted = new HashSet<long>();
            foreach (var w in words)
                foreach (var s in LuaShape.All)
                    if (s.Is64 == p.Is64 && p.TryRead(w - s.TextAt, s.TextAt, out var h) && s.IsHead(h[s.Head], LuaKind.Text) && Length(s, h) == 8)
                    {
                        long t = w - s.TextAt;
                        texts.Add((t, s));
                        wanted.Add(t);
                        if (s.Jit == 64)
                            wanted.Add(t | ~4L << 47);
                    }
            var found = new List<LuaMemory>();
            var hits = new List<(long at, long value)>();
            if (texts.Any(t => t.s.Jit != 32 || !p.Is64))
                hits = Engines.Holding(p, wanted, 4000);
            if (p.Is64 && texts.Any(t => t.s.Jit == 32))
                hits.AddRange(Holding32(p, texts.Where(t => t.s.Jit == 32).Select(t => (uint)t.at).ToHashSet()));
            foreach (var (at, value) in hits)
                foreach (var (t, s) in texts)
                {
                    if ((s.Jit == 64 ? value & Mask : value) != t)
                        continue;
                    long node = at - s.KeyAt;
                    if (!p.TryRead(node, s.Node, out var n) || Decode(s, n, s.KeyAt, s.KeyKind, false) is not { Kind: LuaKind.Text } || Decode(s, n, 0, -1, false) is not { Kind: LuaKind.Text } v || TextOf(p, s, v.To) is not { } said || !said.StartsWith("Lua 5.") || s.Jit == 0 && said != "Lua 5." + s.Version % 10)
                        continue;
                    long loose = 0, g = Holder(p, s, node, x => { var y = new LuaMemory(p, s, x); var t0 = y.Read(x); if (y.Text(y.Field(t0, "_VERSION").To) != said) return false; if (y.Field(t0, "_G").To == x) return true; if (loose == 0 && y.Sound(t0)) loose = x; return false; });
                    if (g == 0)
                        g = loose;
                    if (g != 0 && found.All(f => f.Globals != g))
                        found.Add(new LuaMemory(p, s, g));
                }
            var best = found.OrderByDescending(f => f.Field(f.Read(f.Globals), "_G").To == f.Globals).ThenByDescending(f => f.Read(f.Globals)?.NodeCount ?? 0).ThenByDescending(f => f.Entries(f.Read(f.Globals)).Count()).FirstOrDefault();
            best?.FindRegistry();
            return best;
        }
        void FindRegistry()
        {
            var l = Field(Read(Field(Read(Globals), "package").To), "loaded");
            if (l.Kind != LuaKind.Table)
                return;
            foreach (var (at, _) in Pointing(l.To))
                if (P.TryRead(at, Shape.Node, out var n) && Decode(Shape, n, Shape.KeyAt, Shape.KeyKind, Short) is { Kind: LuaKind.Text } k && TextOf(P, Shape, k.To) == "_LOADED")
                {
                    Registry = Holder(P, Shape, at, x => Read(x) is var t && Field(t, "_LOADED").To == l.To && Sound(t));
                    if (Registry != 0)
                        return;
                }
        }
        /// <summary>Every place that holds an object, however this Lua writes its pointers.</summary>
        public List<(long at, long value)> Pointing(long to) => Shape.Jit == 32 && P.Is64 ? Holding32(P, new() { (uint)to }) : Engines.Holding(P, Shape.Jit == 64 ? new() { to, to | ~11L << 47, to | ~4L << 47, to | ~8L << 47 } : new() { to }, 4000);

        const long Mask = (1L << 47) - 1;
        static int Length(LuaShape s, byte[] h)
        {
            if (s.ShortLen >= 0)
            {
                sbyte n = (sbyte)h[s.ShortLen];
                if ((h[s.Head] >> 4 & 3) == 0)
                    return n & 0xFF;
            }
            return BitConverter.ToInt32(h, s.LenAt);
        }
        static List<long> Words(Proc p, string word)
        {
            var want = Encoding.ASCII.GetBytes(word + "\0");
            var o = new List<long>();
            Parallel.ForEach(Jobs(p, want.Length), () => new byte[(1 << 20) + 16], (j, st, b) => { int n = p.ReadSome(j.at, b, j.size); for (int i = 0; i < n;) { int k = b.AsSpan(i, n - i).IndexOf(want); if (k < 0) break; lock (o) o.Add(j.at + i + k); i += k + 1; } return b; }, _ => { });
            return o.Distinct().ToList();
        }
        static List<(long at, int size)> Jobs(Proc p, int over)
        {
            var o = new List<(long, int)>();
            foreach (var r in p.Map().Where(r => r.Writable && r.Module == null))
                for (long a = 0; a < r.Size; a += 1 << 20)
                    o.Add((r.Base + a, (int)Math.Min((1 << 20) + over, r.Size - a)));
            return o;
        }
        /// <summary>LuaJIT keeps 32-bit pointers in 64-bit games, at every fourth byte.</summary>
        static List<(long at, long value)> Holding32(Proc p, HashSet<uint> wanted)
        {
            var o = new List<(long, long)>();
            uint one = wanted.Count == 1 ? wanted.First() : 0;
            Parallel.ForEach(Jobs(p, 0).Where(j => j.at < 1L << 32), () => new byte[1 << 20], (j, st, b) => { int n = p.ReadSome(j.at, b, j.size); for (int i = 0; i + 4 <= n; i += 4) { uint v = BitConverter.ToUInt32(b, i); if (one != 0 ? v == one : v > 0x10000 && wanted.Contains(v)) lock (o) o.Add((j.at + i, v)); } return b; }, _ => { });
            o.Sort();
            return o;
        }
        /// <summary>The table a node lies in: some table's list of nodes starts a whole number of nodes before it.</summary>
        static long Holder(Proc p, LuaShape s, long node, Func<long, bool> right)
        {
            for (int span = 4096; span <= 1 << 18; span <<= 6)
            {
                var starts = new HashSet<long>();
                for (int k = 0; k < span; k++)
                    starts.Add(node - (long)k * s.Node);
                var l = s.Jit == 32 && p.Is64 ? Holding32(p, starts.Where(x => x > 0).Select(x => (uint)x).ToHashSet()) : Engines.Holding(p, starts, 100000);
                foreach (var (at, value) in l)
                {
                    long t = at - s.Nodes;
                    if (p.TryRead(t, 64, out var h) && s.IsHead(h[s.Head], LuaKind.Table) && Count(s, h) is var c && c <= 1 << 22 && node < value + (long)c * s.Node && right(t))
                        return t;
                }
            }
            return 0;
        }
        static int Count(LuaShape s, byte[] h) => s.Jit != 0 ? BitConverter.ToInt32(h, s.Bits) + 1 : h[s.Bits] < 26 ? 1 << h[s.Bits] : 1 << 30;

        static LuaValue Decode(LuaShape s, byte[] b, int at, int kindAt, bool shorts)
        {
            if (s.Jit != 0)
            {
                long v = BitConverter.ToInt64(b, at);
                uint hi = (uint)(v >> 32);
                uint tag = s.Jit == 64 ? (uint)(v >> 47) : hi;
                if (tag <= 0xFFFFFFF2 && (s.Jit == 64 || hi < 0xFFFF0000))
                    return new()
                    {
                        Kind = LuaKind.Number,
                        Number = BitConverter.Int64BitsToDouble(v)
                    };
                long to = s.Jit == 64 ? v & Mask : (uint)v;
                uint k = ~tag;
                if (k == 13)
                    return new()
                    {
                        Kind = LuaKind.Number,
                        Whole = true,
                        Number = (int)v
                    };
                return k switch
                {
                    0 => default,
                    1 => new() { Kind = LuaKind.Bool },
                    2 => new() { Kind = LuaKind.Bool, Yes = true },
                    3 => new() { Kind = LuaKind.Light, To = to },
                    4 => new() { Kind = LuaKind.Text, To = to },
                    6 => new() { Kind = LuaKind.Thread, To = to },
                    8 => new() { Kind = LuaKind.Function, To = to },
                    11 => new() { Kind = LuaKind.Table, To = to },
                    12 => new() { Kind = LuaKind.User, To = to },
                    _ => new() { Kind = LuaKind.Other, To = to }
                };
            }
            int t;
            if (s.Hidden)
            {
                uint hi = BitConverter.ToUInt32(b, at + 4);
                if ((hi & 0xFFFFFF00) != 0x7FF7A500)
                    return new()
                    {
                        Kind = LuaKind.Number,
                        Number = BitConverter.ToDouble(b, at)
                    };
                t = (int)(hi & 0xFF);
            }
            else
                t = b[kindAt < 0 ? at + 8 : kindAt];
            long p = s.Is64 ? BitConverter.ToInt64(b, at) : BitConverter.ToUInt32(b, at);
            int form = t >> 4 & 3;
            switch (t & 15)
            {
                case 1:
                    return new()
                    {
                        Kind = LuaKind.Bool,
                        Yes = s.Version >= 54 ? form == 1 : (int)p != 0
                    };
                case 2:
                    return new()
                    {
                        Kind = LuaKind.Light,
                        To = p
                    };
                case 4:
                    return new()
                    {
                        Kind = LuaKind.Text,
                        To = p
                    };
                case 5:
                    return new()
                    {
                        Kind = LuaKind.Table,
                        To = p
                    };
                case 6:
                    return new()
                    {
                        Kind = form == 1 ? LuaKind.Native : LuaKind.Function,
                        To = p
                    };
                case 7:
                    return new()
                    {
                        Kind = LuaKind.User,
                        To = p
                    };
                case 8:
                    return new()
                    {
                        Kind = LuaKind.Thread,
                        To = p
                    };
                case 0:
                    return default;
                case 3:
                    bool whole = s.Version == 53 && form == 1 || s.Version >= 54 && form == 0;
                    return new()
                    {
                        Kind = LuaKind.Number,
                        Whole = whole,
                        Number = whole ? BitConverter.ToInt64(b, at) : shorts ? BitConverter.ToSingle(b, at) : BitConverter.ToDouble(b, at)
                    };
                default:
                    return new()
                    {
                        Kind = LuaKind.Other,
                        To = p
                    };
            }
        }
        /// <summary>While everything is gone through, memory is read in large pieces and kept: a game has tens of thousands of small tables next to each other.</summary>
        [ThreadStatic] static Dictionary<long, byte[]> pieces; const int Piece = 1 << 16;
        public static void Together(Action work)
        {
            if (pieces != null)
            {
                work();
                return;
            }
            pieces = new();
            try
            {
                work();
            }
            finally { pieces = null; }
        }
        internal static bool Get(Proc p, long at, int n, out byte[] b)
        {
            if (pieces == null || n > Piece || at < 0x10000)
                return p.TryRead(at, n, out b);
            long from = at & ~(Piece - 1L);
            int off = (int)(at - from);
            if (off + n > Piece)
                return p.TryRead(at, n, out b);
            if (!pieces.TryGetValue(from, out var x))
            {
                if (pieces.Count > 4096)
                    pieces.Clear();
                pieces[from] = x = p.TryRead(from, Piece, out var y) ? y : null;
            }
            if (x == null)
                return p.TryRead(at, n, out b);
            b = x.AsSpan(off, n).ToArray();
            return true;
        }
        static string TextOf(Proc p, LuaShape s, long at)
        {
            var h = new byte[s.TextAt + 256];
            int n = Get(p, at, h.Length, out var all) ? h.Length : p.ReadSome(at, h, h.Length);
            if (n == h.Length && all != null && all.Length == n)
                h = all;
            if (n < s.TextAt + 1 || !s.IsHead(h[s.Head], LuaKind.Text))
                return null;
            int len = Length(s, h);
            if (len is < 0 or > 1 << 24)
                return null;
            long from = at + s.TextAt;
            if (s.Version == 55 && (h[s.Head] >> 4 & 3) != 0)
                from = s.Is64 ? BitConverter.ToInt64(h, s.TextAt) : BitConverter.ToUInt32(h, s.TextAt);
            else if (len <= n - s.TextAt)
                return Encoding.UTF8.GetString(h, s.TextAt, len);
            return Get(p, from, len, out var b) ? Encoding.UTF8.GetString(b) : null;
        }
        public string Text(long at) => TextOf(P, Shape, at); public LuaValue Value(byte[] b, int at) => Decode(Shape, b, at, -1, Short);
        long Link(byte[] b, int at) => Shape.Ptr == 8 ? BitConverter.ToInt64(b, at) : BitConverter.ToUInt32(b, at);
        /// <summary>Where the kind of a value is written, from its start; -1 when it is inside the value.</summary>
        public int KindAt => Shape.Jit != 0 || Shape.Hidden ? 4 : 8;

        public Table Read(long at)
        {
            if (at < 0x10000 || (at & 3) != 0 || !Get(P, at, 64, out var h) || !Shape.IsHead(h[Shape.Head], LuaKind.Table))
                return null;
            int c = Count(Shape, h), n = BitConverter.ToInt32(h, Shape.Size);
            if (c > 1 << 22 || n is < 0 or > 1 << 24)
                return null;
            if (Shape.Version == 54 && (h[Shape.Ptr + 2] & 0x80) != 0 && n > 0)
            {
                uint r = (uint)n - 1;
                r |= r >> 1;
                r |= r >> 2;
                r |= r >> 4;
                r |= r >> 8;
                r |= r >> 16;
                n = (int)r + 1;
            }
            var t = new Table { At = at, Nodes = Link(h, Shape.Nodes), List = Link(h, Shape.Lists), Meta = Link(h, Shape.Meta), NodeCount = c, ListCount = n };
            if (!Get(P, t.Nodes, c * Shape.Node, out t.Raw))
                return null;
            if (n > 0)
            {
                if (Shape.Version == 55)
                {
                    if (!Get(P, t.List - 8L * n, 8 * n + 4 + n, out t.ListRaw))
                        return null;
                }
                else if (!Get(P, t.List, n * Shape.Cell, out t.ListRaw))
                    return null;
            }
            return t;
        }
        /// <summary>Keys and values, with where each value is: its distance from the nodes.</summary>
        public IEnumerable<Pair> Entries(Table t)
        {
            if (t == null)
                yield break;
            for (int i = 0; i < t.NodeCount; i++)
            {
                var v = Decode(Shape, t.Raw, i * Shape.Node, -1, Short);
                if (v.Kind == LuaKind.Nil)
                    continue;
                var k = Decode(Shape, t.Raw, i * Shape.Node + Shape.KeyAt, i * Shape.Node + Shape.KeyKind, Short);
                if (k.Kind != LuaKind.Nil)
                    yield return new Pair(k, v, i * Shape.Node);
            }
        }
        /// <summary>Whether this is a table and not leftovers that look like one and happen to lie over the real entries: its keys can be read, but for one that was thrown away just now.</summary>
        bool Sound(Table t)
        {
            int all = 0, bad = 0;
            foreach (var e in Entries(t))
            {
                all++;
                if (e.Key.Kind == LuaKind.Other && Shape.Jit == 0 || e.Key.Kind == LuaKind.Text && Text(e.Key.To) == null)
                    bad++;
            }
            return bad * 16 <= all;
        }
        /// <summary>The list part: [1], [2]… with the address of each value.</summary>
        public IEnumerable<(int number, LuaValue value, long at, long kind)> List(Table t)
        {
            if (t == null)
                yield break;
            for (int i = 0; i < t.ListCount; i++)
            {
                if (Shape.Version == 55)
                {
                    int o = 8 * (t.ListCount - 1 - i), k = 8 * t.ListCount + 4 + i;
                    var v = Decode(Shape, t.ListRaw, o, k, Short);
                    if (v.Kind != LuaKind.Nil)
                        yield return (i + 1, v, t.List - 8L * (i + 1), t.List + 4 + i);
                }
                else
                {
                    var v = Decode(Shape, t.ListRaw, i * Shape.Cell, -1, Short);
                    if (v.Kind != LuaKind.Nil)
                        yield return (Shape.Jit != 0 ? i : i + 1, v, t.List + i * (long)Shape.Cell, t.List + i * (long)Shape.Cell + KindAt);
                }
            }
        }
        public LuaValue Field(Table t, string name) => Entries(t).FirstOrDefault(e => e.Key.Kind == LuaKind.Text && Text(e.Key.To) == name).Value;

        /// <summary>A function: a script's, with where it was written and the variables it shares with others; or one of the game's own code.</summary>
        public sealed class Function
        {
            public long At, Native; public string Source; public int First, Last; public List<string> Takes = new(); public List<(string name, long at, LuaValue value, long shared)> Shared = new(); public bool Script => Native == 0;
        }
        readonly Dictionary<long, (string source, int first, int last, List<string> takes, List<string> ups, (long, int, int, long, byte) same)> bodies = new();
        public Function Read(long at, LuaKind kind)
        {
            if (kind == LuaKind.Native)
                return new Function { At = at, Native = at };
            var s = Shape;
            if (!Get(P, at, 48, out var h) || !s.IsHead(h[s.Head], LuaKind.Function))
                return null;
            var f = new Function { At = at };
            int n = h[s.CountAt];
            long body;
            if (s.Jit != 0)
            {
                if (h[s.Ptr + 2] != 0)
                {
                    f.Native = s.Is64 ? BitConverter.ToInt64(h, s.Body) : BitConverter.ToUInt32(h, s.Body);
                    return h[s.Ptr + 2] == 1 ? f : new Function { At = at, Native = -1 };
                }
                body = Link(h, s.Ptr == 8 ? 32 : 16) - (s.Jit == 64 ? 104 : 64);
            }
            else
            {
                if (s.Version == 51 ? h[s.Ptr + 2] != 0 : (h[s.Head] >> 4 & 3) == 2)
                {
                    f.Native = Link(h, s.Body);
                    return f;
                }
                body = Link(h, s.Body);
            }
            // Lua gives the place of a function it threw away to the next one, so what was read there counts only as long as the same one is there
            if (!Get(P, body, 128, out var b))
                return null;
            var same = (Link(b, s.Source), BitConverter.ToInt32(b, s.First), BitConverter.ToInt32(b, s.Last), Link(b, s.UpNames), b[s.Params]);
            if (!bodies.TryGetValue(body, out var d) || d.same != same)
            {
                d = default;
                d.same = same;
                d.takes = new();
                d.ups = new();
                d.source = Text(Link(b, s.Source));
                d.first = BitConverter.ToInt32(b, s.First);
                d.last = BitConverter.ToInt32(b, s.Last);
                if (d.source == null)
                    return null;
                int takes = b[s.Params];
                if (s.Jit != 0)
                {
                    d.last += d.first;
                    var names = new byte[4096];
                    int got = P.ReadSome(Link(b, s.UpNames), names, names.Length), i = 0;
                    if (Link(b, s.UpNames) != 0)
                        for (int k = 0; k < n && i < got; k++)
                        {
                            int e = Array.IndexOf(names, (byte)0, i);
                            if (e < 0)
                                break;
                            d.ups.Add(Encoding.UTF8.GetString(names, i, e - i));
                            i = e + 1;
                        }
                    if (Link(b, s.Locals) != 0)
                    {
                        got = P.ReadSome(Link(b, s.Locals), names, names.Length);
                        i = 0;
                        for (int k = 0; k < takes && i < got && names[i] >= 7; k++)
                        {
                            int e = Array.IndexOf(names, (byte)0, i);
                            if (e < 0)
                                break;
                            d.takes.Add(Encoding.UTF8.GetString(names, i, e - i));
                            i = e + 1;
                            for (int z = 0; z < 2; z++)
                                while (i < got && names[i++] >= 0x80)
                                {
                                }
                        }
                    }
                }
                else
                {
                    long ls = Link(b, s.Locals), us = Link(b, s.UpNames);
                    int ln = BitConverter.ToInt32(b, s.LocalCount);
                    if (ls != 0 && Get(P, ls, Math.Min(takes, Math.Max(0, ln)) * (s.Ptr + 8), out var lb))
                        for (int k = 0; k < Math.Min(takes, ln); k++)
                            d.takes.Add(Text(Link(lb, k * (s.Ptr + 8))));
                    if (us != 0 && Get(P, us, n * s.UpNameSize, out var ub))
                        for (int k = 0; k < n; k++)
                            d.ups.Add(Link(ub, k * s.UpNameSize) is var u && u != 0 ? Text(u) : null);
                }
                while (d.takes.Count < takes)
                    d.takes.Add("a" + (d.takes.Count + 1));
                bodies[body] = d;
            }
            f.Source = d.source;
            f.First = d.first;
            f.Last = d.last;
            f.Takes = d.takes;
            if (n > 0 && Get(P, at + s.Upvalues, n * s.Ptr, out var l))
                for (int i = 0; i < n; i++)
                {
                    long u = Link(l, i * s.Ptr);
                    if (!Get(P, u + s.UpValue, s.Ptr, out var vb))
                        continue;
                    long v = Link(vb, 0);
                    if (Get(P, v, s.Cell, out var cell))
                        f.Shared.Add((i < d.ups.Count ? d.ups[i] : null, v, Value(cell, 0), u));
                }
            return f;
        }
        /// <summary>Anything hung on an object: a table's metatable is read with it, the game's own objects keep theirs here.</summary>
        public long MetaOf(LuaValue v)
        {
            if (v.Kind == LuaKind.Table)
                return Read(v.To)?.Meta ?? 0;
            if (v.Kind != LuaKind.User)
                return 0;
            int at = Shape.Jit == 64 ? 32 : Shape.Jit == 32 ? 16 : Shape.Version >= 53 ? Shape.Is64 ? Shape.Version == 53 ? 16 : 24 : Shape.Version == 53 ? 8 : 12 : Shape.Is64 ? 16 : 8;
            return Get(P, v.To + at, Shape.Ptr, out var b) ? Link(b, 0) : 0;
        }
    }
}
