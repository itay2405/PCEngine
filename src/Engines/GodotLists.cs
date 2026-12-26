using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>What Godot's arrays and dictionaries hold. Many games keep everything in them: stats["hp"].</summary>
    public sealed partial class GodotView
    {
        const int One = 24, Listing = 1, Mapping = 2, Packing = 3, Several = 4, MostEntries = 20000;
        int listAt = -1, dictAt = -1;
        int DictType => Array.IndexOf(Types, "Dictionary");
        /// <summary>How a value of this kind is read: 0 for a plain one.</summary>
        int PropOf(int type) => type < 0 || type >= Types.Length ? 0 : Types[type] switch
        {
            "Array" => Listing,
            "Dictionary" => Mapping,
            "PackedByteArray" or "PackedInt32Array" or "PackedInt64Array" or "PackedFloat32Array" or "PackedFloat64Array" => Packing,
            _ => 0
        };
        static (Kind kind, int size) Packed(string type) => type switch
        {
            "PackedByteArray" => (Kind.Byte, 1),
            "PackedInt32Array" => (Kind.Int32, 4),
            "PackedInt64Array" => (Kind.Int64, 8),
            "PackedFloat32Array" => (Kind.Float, 4),
            _ => (Kind.Double, 8)
        };
        long Long(long at) => p.TryRead(at, 8, out var b) ? BitConverter.ToInt64(b) : 0;
        static bool Far(long at) => at > 0x10000 && at < 1L << 47 && (at & 7) == 0;
        /// <summary>How many things stand in a row. The number is before them: in four bytes after how often they are used, later in eight, and in the newest versions between the room there is and eight unused bytes.</summary>
        long Many(long row)
        {
            if (!Far(row) || !p.TryRead(row - 32, 32, out var b))
                return 0;
            long L(int i) => BitConverter.ToInt64(b, i);
            if (L(0) is > 0 and < 1 << 20 && L(16) is > 0 and < 1L << 31 && L(8) >= L(16) && L(8) <= 4 * L(16) + 64)
                return L(16);
            return L(24) >> 32 != 0 ? L(24) >> 32 : L(24);
        }
        bool Variants(long at, long n) => n > 0 && n <= 1 << 24 && p.TryRead(at, (int)Math.Min(n, 40) * One, out var b) && Enumerable.Range(0, b.Length / One).All(i => BitConverter.ToInt32(b, i * One) is var t && t >= 0 && t < Types.Length);

        public Held Holds(long at, Field f)
        {
            if (f == null || f.Prop is not (Listing or Mapping or Packing))
                return null;
            // a variable without a declared type may hold something else by now
            int type = p.TryRead(at - 8, 4, out var tag) ? BitConverter.ToInt32(tag) : 0;
            int prop = PropOf(type);
            long box = p.I64(at);
            var none = new Held { Parts = new() { new Field { Name = "", Kind = Kind.Auto } } };
            if (prop == 0 || !Far(box))
                return none;
            if (prop == Packing)
            {
                var (kind, size) = Packed(Types[type]);
                long data = Long(box + 24), n = Many(data);
                return n is <= 0 or > 1 << 28 ? none : new Held { First = data, Count = n, Size = size, Parts = new() { new Field { Name = "", Type = kind.ToString(), Kind = kind } } };
            }
            if (prop == Listing)
            {
                if (listAt < 0)
                    listAt = new[] { 16, 8, 24, 32 }.FirstOrDefault(i => Long(box + i) is var q && Variants(q, Many(q)), -1);
                long row = listAt < 0 ? 0 : Long(box + listAt), n = Many(row);
                return !Variants(row, n) ? none : new Held { First = row, Count = n, Size = One, Each = Entry, Parts = new() { Entry(row) } };
            }
            if (dictAt < 0)
                dictAt = (three ? new[] { 8, 16 } : Enumerable.Range(1, 9).Select(i => i * 8)).FirstOrDefault(i => Chained(box + i, 0) != null, -1);
            if (dictAt < 0 || Chained(box + dictAt, MostEntries) is not { Count: > 0 } l)
                return none;
            var words = l.Select((x, i) => Key(x.key) ?? "#" + i).ToArray();
            return new Held { First = l[0].value, Count = l.Count, Size = One, Spots = l.Select(x => x.value).ToArray(), Key = i => words[i], Each = Entry, Parts = new() { Entry(l[0].value) } };
        }
        /// <summary>The entries of a dictionary in the order they were made. Each lies by itself and leads to the next; null when this isn't one. most 0: only looks whether it is.</summary>
        List<(long key, long value)> Chained(long at, int most)
        {
            var o = new List<(long, long)>();
            long first, last;
            int count;
            if (three)
            {
                // {first, last, how many}, and each {where its key is, value, next, before}
                if (Long(at) is not (var list and > 0x10000) || !p.TryRead(list, 24, out var h))
                    return null;
                (first, last, count) = (BitConverter.ToInt64(h, 0), BitConverter.ToInt64(h, 8), BitConverter.ToInt32(h, 16));
            }
            else
            {
                // first, last, how much room, how many; and each {next, before, key, value}
                if (!p.TryRead(at, 24, out var h))
                    return null;
                (first, last, count) = (BitConverter.ToInt64(h, 0), BitConverter.ToInt64(h, 8), BitConverter.ToInt32(h, 20));
            }
            if (count is < 1 or > 1 << 24 || !Far(first) || !Far(last))
                return null;
            long e = first, before = 0;
            for (int i = 0; e != 0; i++)
            {
                if (i >= count || !p.TryRead(e, 16 + 2 * One, out var b))
                    return null;
                long next = BitConverter.ToInt64(b, three ? 32 : 0), key = three ? BitConverter.ToInt64(b, 0) : e + 16, value = three ? e + 8 : e + 16 + One;
                if (BitConverter.ToInt64(b, three ? 40 : 8) != before || BitConverter.ToInt32(b, three ? 8 : 16 + One) is var t && (t < 0 || t >= Types.Length) || next == 0 && e != last)
                    return null;
                o.Add((key, value));
                if (most == 0 && i == 40 || most > 0 && o.Count == most)
                    break;
                before = e;
                e = next;
            }
            return o;
        }
        /// <summary>One value of a list, wherever it stands: what kind it is comes first.</summary>
        Field Entry(long at)
        {
            if (!p.TryRead(at, One, out var b) || BitConverter.ToInt32(b) is var type && (type < 0 || type >= Types.Length))
                return new Field { Name = "", Kind = Kind.Auto };
            int prop = PropOf(type), late = type == Obj && !(three && BitConverter.ToInt64(b, 8) != 0) ? 16 : 8;
            if (Types[type] is "String" or "StringName")
                return new Field { Name = "", Type = Types[type], Kind = Kind.Bytes, Length = 8, Offset = 8, Prop = Several };
            if (Parts.TryGetValue(Types[type], out var some))
                return new Field { Name = "", Type = Types[type], Kind = Kind.Bytes, Length = some.parts.Length * 4, Offset = 8, Prop = Several };
            return new Field { Name = "", Type = Types[type], Kind = KindOf(type), Offset = late, Prop = prop, Length = prop != 0 ? 16 : 0 };
        }
        public string Said(long at, Field f)
        {
            if (f.Prop == Several && f.Type is "String" or "StringName")
                return Key(at - 8) is { } words ? "\"" + words + "\"" : null;
            if (f.Prop != Several || !Parts.TryGetValue(f.Type, out var some) || !p.TryRead(at, some.parts.Length * 4, out var b))
                return null;
            return "(" + string.Join(", ", some.parts.Select((_, i) => some.real ? BitConverter.ToSingle(b, i * 4).ToString("0.###", CultureInfo.InvariantCulture) : BitConverter.ToInt32(b, i * 4).ToString())) + ")";
        }
        /// <summary>What an entry is called: its key as it is written in a script, without the quotes.</summary>
        string Key(long at)
        {
            if (!p.TryRead(at, One, out var b) || BitConverter.ToInt32(b) is var type && (type < 0 || type >= Types.Length))
                return null;
            long to = BitConverter.ToInt64(b, 8);
            switch (Types[type])
            {
                case "bool":
                    return b[8] != 0 ? "true" : "false";
                case "int":
                    return to.ToString();
                case "float":
                    return BitConverter.ToDouble(b, 8).ToString("R", CultureInfo.InvariantCulture);
                case "String":
                    return Chars(to);
                case "StringName":
                    for (int i = 8; i <= 24; i += 8)
                        if (Long(to + i) is var q && q > 0x10000 && (Chars(q) ?? Plain8(q)) is { Length: > 0 } s)
                            return s;
                    return null;
            }
            return null;
        }
        string Chars(long at)
        {
            if (at == 0)
                return "";
            var b = new byte[256];
            int n = at < 0x10000 ? 0 : p.ReadSome(at, b, b.Length), wide = three ? 2 : 4;
            var s = new StringBuilder();
            for (int i = 0; i + wide <= n; i += wide)
            {
                int c = wide == 2 ? BitConverter.ToUInt16(b, i) : BitConverter.ToInt32(b, i);
                if (c == 0)
                    return s.ToString();
                if (c < 32 || c > 0x10FFFF || c is >= 0xD800 and < 0xE000 && wide == 4)
                    return null;
                s.Append(wide == 2 ? ((char)c).ToString() : char.ConvertFromUtf32(c));
            }
            return null;
        }
        string Plain8(long at)
        {
            var b = new byte[128];
            int n = p.ReadSome(at, b, b.Length), end = Array.IndexOf(b, (byte)0, 0, n);
            return end > 0 && b.Take(end).All(c => c is >= 32 and < 127) ? Encoding.ASCII.GetString(b, 0, end) : null;
        }

        // ---- whose an entry is ----
        /// <summary>An entry of a list: the variables it hangs from, their class, and the way from there: .team[0][hp].</summary>
        internal sealed record Spot(long O, long K, string Tail, string Name, string Var, Field F);
        long[] spots = Array.Empty<long>(); Spot[] spotted = Array.Empty<Spot>(); DateTime walked;
        internal Spot Inside(long at)
        {
            lock (gate)
            {
                if (DateTime.UtcNow - walked > TimeSpan.FromSeconds(3))
                {
                    Look();
                    Walk();
                    walked = DateTime.UtcNow;
                }
                int i = Array.BinarySearch(spots, at);
                i = i < 0 ? ~i - 1 : i;
                if (i < 0 || spotted[i] is not { F: { Prop: 0 or Several } f } x)
                    return null;
                long off = at - spots[i] - f.Offset; /* what lies behind a short value is left over from something else */
                return off >= 0 && off < (f.Length > 0 ? f.Length : Values.Size(f.Kind, 8)) ? x : null;
            }
        }
        public bool Interprets => true;
        /// <summary>The same number of everyone else: variables and entries of the same name in other places, of the same kind.</summary>
        public List<long> Same(long at)
        {
            lock (gate)
            {
                Look();
                string name;
                var mine = Inside(at);
                if (mine != null)
                    name = mine.Name;
                else if (Around(at) is var (o, k) && k != 0)
                    name = Chain(ById(k))[(int)((at - o) / One)].v.name;
                else
                    return null;
                long spot = mine != null ? spots[Array.BinarySearch(spots, at) is var n && n >= 0 ? n : ~n - 1] : at - (at - Around(at).o) % One, into = at - spot;
                if (!p.TryRead(spot, 4, out var kind))
                    return null;
                var l = new List<long>();
                foreach (var b in blocks.Values)
                    if (Chain(b.Of) is var vars && vars.FindIndex(v => v.v.name == name) is >= 0 and var i)
                        l.Add(b.Block + i * One);
                for (int i = 0; i < spots.Length; i++)
                    if (spotted[i].Name == name)
                        l.Add(spots[i]);
                return l.Where(x => x != spot && p.TryRead(x, 4, out var t) && t.AsSpan().SequenceEqual(kind)).Select(x => x + into).ToList();
            }
        }
        void Walk()
        {
            var o = new Dictionary<long, Spot>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var seen = new HashSet<long>();
            // shortcut: what lies deeper than four lists, or behind the first 200,000 entries, stays without a name
            void Into(long at, Field f, long b, long k, string tail, string name, string var, int deep)
            {
                if (deep > 4 || o.Count > 200000 || clock.ElapsedMilliseconds > 2000 || !p.TryRead(at, 8, out var q) || !seen.Add(BitConverter.ToInt64(q)) || Holds(at, f) is not { Each: not null } h)
                    return;
                for (long i = 0; i < Math.Min(h.Count, MostEntries); i++)
                {
                    long spot = h.At(i);
                    var x = h.Each(spot);
                    var nth = h.Name(i);
                    bool good = nth is { Length: > 0 and < 60 } && nth.IndexOfAny(new[] { '[', ']', '"', '.' }) < 0;
                    var way = good && tail != null ? $"{tail}[{nth}]" : null;
                    var called = h.Key != null && good && !char.IsDigit(nth[0]) ? nth : $"{name}[{nth}]";
                    o[spot] = new(b, k, way, called, var, x);
                    if (x.Prop is Listing or Mapping)
                        Into(spot + x.Offset, x, b, k, way, called, var, deep + 1);
                }
            }
            foreach (var l in blocks.Values.ToList())
            {
                var vars = Chain(l.Of);
                if (!p.TryRead(l.Block, vars.Count * One, out var b))
                    continue;
                for (int i = 0; i < vars.Count; i++)
                    if (PropOf(BitConverter.ToInt32(b, i * One)) is var prop && prop is (Listing or Mapping))
                        Into(l.Block + i * One + 8, new Field { Prop = prop }, l.Block, Tag + l.Of.Index, "." + vars[i].v.name, vars[i].v.name, vars[i].v.name, 1);
            }
            spots = o.Keys.OrderBy(x => x).ToArray();
            spotted = spots.Select(x => o[x]).ToArray();
            Log.Write($"lists of the game: {spots.Length} entries in {clock.ElapsedMilliseconds} ms");
        }
    }
}
