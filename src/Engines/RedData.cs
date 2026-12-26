using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// The numbers the game is made of: every weapon, item, perk, enemy and vehicle is an entry in one large store of data (TweakDB). An entry only holds where its values are, and equal values are stored once for all entries that have
    /// them. So each entry somebody looks at gets a card in memory of PCEngine's own, with its values under their names, and what is written there becomes a value of that entry alone. All of it goes back when PCEngine lets go of the game.
    /// </summary>
    public sealed partial class RedView : IMirror
    {
        const uint DataHash = 3180664207; const long Entry = 2; /* a class's id with this on it: the cards of its entries */ const int Piece = 1 << 20;
        sealed class Line
        {
            public string Name, Shown; public Ty Type; /* where the entry says where the value is; where the card has it */ public int Pos, At; public string Of;
        }
        sealed class Plan
        {
            public List<Line> Lines = new(); public int Size;
        }
        sealed class Card
        {
            public long At, Record, Cls, Id; public Plan Plan; public byte[] Was; public long Seen;
        }
        readonly ConcurrentDictionary<long, Plan> plans = new(); readonly ConcurrentDictionary<long, Card> cards = new(), laid = new(); readonly List<long> pieces = new(); readonly object placing = new(); long room, roomEnd; [ThreadStatic] static bool own;
        long Data => places.TryGetValue(DataHash, out long d) && LuaMemory.Get(p, d, 8, out var b) ? Q(b, 0) : 0; Dictionary<long, long> entries;
        /// <summary>Every entry by the checksum of its name.</summary>
        Dictionary<long, long> Entries()
        {
            lock (placing)
            {
                if (entries != null)
                    return entries;
                var o = new Dictionary<long, long>();
                if (Data is var d and not 0)
                    foreach (var (k, at) in Big(d + 0x58))
                        o[k & 0xFFFFFFFFFF] = at;
                return entries = o;
            }
        }
        /// <summary>A map like the others, with a pointer for each key, too large to be read piece by piece.</summary>
        List<(long key, long value)> Big(long at)
        {
            var b = Get(at, 0x30);
            int chains = I(b, 0xC), many = I(b, 0x18), size = I(b, 0x1C);
            if (I(b, 8) == 0)
                return new();
            if (chains is < 1 or > 1 << 22 || many is < 1 or > 1 << 22 || size is < 24 or > 256)
                throw Different();
            var begins = p.Read(Q(b, 0), chains * 4);
            var e = p.Read(Q(b, 0x10), many * size);
            var o = new List<(long, long)>();
            for (int c = 0; c < chains; c++)
                for (int i = I(begins, c * 4), left = many; i >= 0 && i < many && left-- > 0; i = I(e, i * size))
                    o.Add((Q(e, i * size + 8), Q(e, i * size + 16)));
            return o;
        }
        bool IsEntry(long t) => Is(t, "gamedataTweakDBRecord");
        List<long> EntriesOf(HashSet<long> cls, int max)
        {
            var o = new List<long>();
            if (Data is not (var d and not 0))
                return o;
            foreach (var (t, at) in Map(d + 0x88))
                if (cls.Contains(t))
                {
                    var b = Get(at, 16);
                    int n = I(b, 12);
                    if (n is <= 0 or > 1 << 22)
                        continue;
                    var l = p.Read(Q(b, 0), n * 16);
                    for (int i = 0; i < n && o.Count < max; i++)
                        if (Q(l, i * 16) is var r and not 0)
                            o.Add(r);
                }
            return o;
        }
        static readonly uint[] table = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; return c; }).ToArray();
        static uint More(uint crc, ReadOnlySpan<byte> s)
        {
            crc = ~crc;
            foreach (byte x in s)
                crc = crc >> 8 ^ table[(byte)(crc ^ x)];
            return ~crc;
        }
        /// <summary>The checksum of "entry.value" follows from that of "entry", so the name of the entry isn't needed.</summary>
        static long Under(long id, string value)
        {
            var s = Encoding.UTF8.GetBytes("." + value);
            return More((uint)id, s) | (long)(byte)((id >> 32) + s.Length) << 32;
        }
        long Values_(long d) => Ptr(d + 0x148); static int Turn(long id) => (int)(id >> 56 & 0xFF | id >> 40 & 0xFF00 | id >> 24 & 0xFF0000); static long Back(long id, int off) => id & 0xFFFFFFFFFF | (long)(off & 0xFF) << 56 | (long)(off >> 8 & 0xFF) << 48 | (long)(off >> 16 & 0xFF) << 40;

        /// <summary>Which values the entries of a class have. Its functions carry their names (Price, Quality), and where each one is noted is seen in any one of the entries.</summary>
        Plan PlanOf(long t) => plans.GetOrAdd(t, _ =>
        {
            var o = new Plan();
            var some = EntriesOf(new() { t }, 1).FirstOrDefault();
            if (some == 0)
                some = EntriesOf(Below(new[] { t }), 1).FirstOrDefault();
            if (some == 0)
                return o;
            int size = Math.Clamp(Num(t + 0x68), 0x48, 0x4000);
            var b = Get(some, size);
            long id = Q(b, 0x40) & 0xFFFFFFFFFF;
            var where = new Dictionary<long, int>();
            for (int i = 0x48; i + 8 <= size; i += 4)
                where.TryAdd(Q(b, i) & 0xFFFFFFFFFF, i);
            var seen = new HashSet<string>();
            int at = 8;
            for (long k = t; k != 0; k = parents.GetValueOrDefault(k))
                foreach (long f in List(k + 0x48))
                {
                    var n = Named((ulong)Ptr(f + 0x10));
                    if (n.Length < 2 || n.EndsWith("Handle") || !seen.Add(n))
                        continue;
                    var name = char.ToLowerInvariant(n[0]) + n[1..];
                    if (!where.TryGetValue(Under(id, name), out int pos))
                        continue;
                    var ps = List(f + 0x28);
                    long r = Ptr(f + 0x18);
                    var y = r != 0 ? Type(Ptr(r)) : ps.Length == 1 ? Type(Ptr(ps[0])) : null;
                    if (y == null)
                        continue;
                    string leads = null;
                    if (y.Sort is Sort.Handle or Sort.Weak)
                    {
                        leads = y.Shown;
                        y = Known("TweakDBID");
                    }
                    else if (y.Sort == Sort.Array && Type(y.Of).Sort is Sort.Handle or Sort.Weak)
                    {
                        leads = y.Shown;
                        y = Known("array:TweakDBID");
                    }
                    if (y == null || y.Size is 0 or > 0x40)
                        continue;
                    o.Lines.Add(new Line { Name = name, Type = y, Pos = pos, At = at, Shown = leads ?? y.Shown, Of = leads != null && y.Sort != Sort.Array ? leads : null, });
                    at += y.Size + 7 & ~7;
                }
            o.Lines = o.Lines.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
            at = 8;
            foreach (var l in o.Lines)
            {
                l.At = at;
                at += l.Type.Size + 7 & ~7;
            }
            o.Size = at;
            return o;
        });
        Ty Known(string name)
        {
            lock (gate)
                return listed.FirstOrDefault(x => x.Value == Hash(name)).Key is var t and not 0 ? Type(t) : null;
        }
        List<Field> Lines(long t, string owner, bool card)
        {
            var o = new List<Field> { new() { Name = "id", Type = "TweakDBID", Kind = Kind.Int64, Names = Tweaks, Offset = 0, Owner = owner } };
            foreach (var l in PlanOf(t).Lines)
            {
                var f = Make(l.Name, l.Type, l.At, owner);
                f.Type = l.Shown;
                if (l.Of != null)
                {
                    f.Kind = Kind.Pointer;
                    f.Target = l.Of;
                    f.Names = 0;
                }
                o.Add(f);
            }
            if (!card)
                foreach (var f in o)
                {
                    f.Via = -1;
                    f.Where = Home;
                }
            return o;
        }

        // ---- cards ----

        public long Home(long at)
        {
            if (cards.TryGetValue(at, out var had))
                return had.At;
            return Real(at) is var t and not 0 && IsEntry(t) ? CardOf(at, t).At : at;
        }
        /// <summary>The card of the entry with that name ("Items.money"), 0 when there is none.</summary>
        public long EntryAt(string name) => (name.IndexOf('.') > 0 || name.StartsWith("<TDBID:")) && Entries().TryGetValue(Tweak(name) & 0xFFFFFFFFFF, out long r) ? Home(r) : 0;
        /// <summary>The entries whose names have all these words, or what the player reads for them, the shortest first, and what each one is.</summary>
        public List<(string name, string cls, string title)> EntriesNamed(string words, int max)
        {
            var w = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || Data == 0)
                return new();
            Tell();
            var all = Entries();
            var shown = titles;
            if (shown == null)
                try
                {
                    shown = Shown();
                }
                catch (Exception e) when (e is TimeoutException or NotSupportedException or InvalidOperationException or BadAddress) { Log.Write("what the player reads: " + e.Message); shown = new(); /* asked again next time */ }
            return tweaks.Select(x => (x.Key, x.Value, title: shown.GetValueOrDefault(x.Key))).Concat(shown.Where(x => !tweaks.ContainsKey(x.Key)).Select(x => (x.Key, Value: TweakName(x.Key), title: x.Value))).Where(x => w.All(k => x.Value.Contains(k, StringComparison.OrdinalIgnoreCase) || x.title?.Contains(k, StringComparison.OrdinalIgnoreCase) == true)).OrderBy(x => x.title == null ? 3 : words.Trim().Equals(x.title, StringComparison.OrdinalIgnoreCase) ? 0 : w.All(k => x.title.Contains(k, StringComparison.OrdinalIgnoreCase)) ? 1 : 2).ThenBy(x => x.Value[0] == '<').ThenBy(x => x.Value.Length).ThenBy(x => x.Value, StringComparer.Ordinal).Take(max).Select(x => (x.Value, NameAt(all[x.Key]), x.title)).ToList();
        }
        /// <summary>The entry a card stands for.</summary>
        long Behind(long at) => laid.TryGetValue(at, out var c) ? c.Record : at;
        Card CardOf(long record, long t) => cards.GetOrAdd(record, _ =>
        {
            var plan = PlanOf(t);
            var c = new Card { Record = record, Cls = t, Plan = plan, Id = Ptr(record + 0x40) & 0xFFFFFFFFFF };
            lock (placing)
            {
                int need = Math.Max(16, plan.Size) + 15 & ~15;
                if (room + need > roomEnd)
                {
                    room = p.Alloc(Piece, 0, true);
                    roomEnd = room + Piece;
                    pieces.Add(room);
                    if (p.Mirror == null)
                    {
                        p.Mirror = this;
                        p.OnRelease(Restore);
                    }
                }
                c.At = room;
                room += need;
            }
            laid[c.At] = c;
            return c;
        });
        Card Around(long at)
        {
            if (pieces.Count == 0)
                return null;
            long from = 0;
            lock (placing)
                foreach (long x in pieces)
                    if (at >= x && at < x + Piece)
                        from = x;
            if (from == 0)
                return null;
            for (long a = at & ~15L; a >= from; a -= 16)
                if (laid.TryGetValue(a, out var c))
                    return at < a + c.Plan.Size ? c : null;
            return null;
        }
        public void Touched(long at)
        {
            if (own || pieces.Count == 0 || Around(at) is not { } c || Environment.TickCount64 - c.Seen < 100)
                return;
            try
            {
                Fetch(c);
            }
            catch (BadAddress) { }
        }
        void Fetch(Card c)
        {
            lock (c)
            {
                bool before = own;
                own = true;
                try
                {
                    c.Seen = Environment.TickCount64;
                    long d = Data;
                    if (d == 0)
                        return;
                    long all = Values_(d);
                    var b = new byte[Math.Max(16, c.Plan.Size)];
                    BitConverter.GetBytes(c.Id).CopyTo(b, 0);
                    var r = p.Read(c.Record, Math.Clamp(Num(c.Cls + 0x68), 0x48, 0x4000));
                    foreach (var l in c.Plan.Lines)
                        if (p.TryRead(all + Turn(Q(r, l.Pos)), l.Type.Size, out var v))
                        {
                            if (l.Of != null)
                                v = BitConverter.GetBytes(Entries().GetValueOrDefault(Q(v, 0) & 0xFFFFFFFFFF));
                            v.CopyTo(b, l.At);
                        }
                    if (c.Was != null && c.Was.AsSpan().SequenceEqual(b))
                        return;
                    p.Write(c.At, b);
                    c.Was = b;
                }
                finally { own = before; }
            }
        }
        readonly Dictionary<long, long> changed = new(); /* places of the game's store that were changed, and what was there */ readonly Dictionary<(long record, int pos), long> mine = new(); long low; long[] flats;
        public void Wrote(long at, int length)
        {
            if (own || pieces.Count == 0 || Around(at) is not { } c)
                return;
            own = true;
            try
            {
                lock (c)
                {
                    var b = p.Read(c.At, c.Plan.Size);
                    foreach (var l in c.Plan.Lines)
                        if (c.At + l.At < at + length && c.At + l.At + l.Type.Size > at)
                            Put(c, l, b.AsSpan(l.At, l.Type.Size).ToArray());
                    c.Was = null;
                }
            }
            finally { own = false; }
        }
        /// <summary>Gives one entry a value of its own. It is laid at the far end of the room the store has, which the game fills from the other side.</summary>
        void Put(Card c, Line l, byte[] v)
        {
            if (l.Of != null)
            {
                long to = Behind(Q(v, 0));
                v = BitConverter.GetBytes(to == 0 ? 0 : Entries().FirstOrDefault(x => x.Value == to).Key is var id and not 0 ? id : throw new ArgumentException($"{l.Name} is another entry: a {l.Of}."));
            }
            lock (changed)
            {
                long d = Data, all = Values_(d), slot = c.Record + l.Pos, now = Ptr(slot);
                int size = l.Type.Size;
                if (!mine.TryGetValue((c.Record, l.Pos), out var m))
                {
                    if (flats == null)
                    {
                        var raw = p.Read(Ptr(d + 0x40), Num(d + 0x4C) * 8);
                        flats = new long[raw.Length / 8];
                        Buffer.BlockCopy(raw, 0, flats, 0, raw.Length);
                    }
                    int index = Array.FindIndex(flats, x => ((x ^ now) & 0xFFFFFFFFFF) == 0), off = index < 0 ? 8 : Turn(now) - Turn(flats[index]);
                    if (off is not (8 or 16))
                        throw Different(); // what kind of value it is stands before it; the store's own list leads there, the entry to the value
                    int need = off + size + 15 & ~15;
                    long end = Ptr(d + 0x158), top = low != 0 ? low : all + (uint)Num(d + 0x150) & ~15L;
                    if (top - need < end + 0x10000)
                        throw new InvalidOperationException("The game's store of data has no room left for more changes. Undo some first.");
                    low = top - need;
                    p.Write(low, p.Read(all + Turn(now) - off, off));
                    p.Write(low + off, v);
                    long next = Back(now, (int)(low + off - all));
                    if (index >= 0)
                    {
                        long place = Ptr(d + 0x40) + index * 8L;
                        changed.TryAdd(place, Ptr(place));
                        p.Write(place, Back(now, (int)(low - all)));
                    }
                    changed.TryAdd(slot, now);
                    p.Write(slot, next);
                    mine[(c.Record, l.Pos)] = low + off;
                }
                else
                    p.Write(m, v);
            }
        }
        void Restore()
        {
            own = true;
            try
            {
                lock (changed)
                {
                    foreach (var (at, was) in changed)
                        try
                        {
                            p.Write(at, was);
                        }
                        catch (BadAddress) { }
                    changed.Clear();
                }
            }
            finally { own = false; p.Mirror = null; }
        }

        // ---- names of entries ----

        bool told; readonly object telling = new();
        /// <summary>The store forgot the names of its entries. The game's scripts still carry those they use, and many more are made of names the engine knows. A guess counts when an entry has just that checksum and length.</summary>
        void Tell()
        {
            if (told)
                return;
            lock (telling)
            {
                if (told)
                    return;
                told = true;
                try
                {
                    var all = Entries();
                    var heads = new Dictionary<string, int>();
                    void Try(string s)
                    {
                        if (all.ContainsKey(Tweak_(s)))
                        {
                            tweaks.TryAdd(Tweak_(s), s);
                            var h = s[..(s.IndexOf('.') + 1)];
                            heads[h] = heads.GetValueOrDefault(h) + 1;
                        }
                    }
                    var dir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(p.PathOf(exe)), "..", "..", "r6", "cache"));
                    if (Directory.Exists(dir))
                        foreach (var f in Directory.GetFiles(dir, "*.redscripts"))
                        {
                            var b = File.ReadAllBytes(f);
                            int from = 0;
                            for (int i = 0; i < b.Length; i++)
                                if (b[i] == 0)
                                {
                                    if (i - from is > 3 and < 120 && b[from] is >= (byte)'A' and <= (byte)'Z' && b.AsSpan(from, i - from).IndexOf((byte)'.') > 0)
                                        Try(Encoding.ASCII.GetString(b, from, i - from));
                                    from = i + 1;
                                }
                                else if (b[i] is < 0x2D or > 0x7A)
                                    from = i + 1;
                        }
                    Name(1);
                    var l = new List<byte[]>();
                    LuaMemory.Together(() => { foreach (long x in buckets) for (long n = x, deep = 0; n > 0x10000 && deep < 64; deep++) { if (!LuaMemory.Get(p, n, 0x14, out var b) || !LuaMemory.Get(p, n + 0x14, b[0x10], out var s)) break; if (s.Length > 2) l.Add(s[^1] == 0 ? s[..^1] : s); n = Q(b, 8); } });
                    foreach (var s in l)
                        if (Array.IndexOf(s, (byte)'.') > 0)
                            Try(Encoding.UTF8.GetString(s)); // some are written out in full
                    var ways = heads.OrderByDescending(x => x.Value).Take(40).Select(x => (text: x.Key, crc: More(0, Encoding.ASCII.GetBytes(x.Key)))).Append(("", 0u)).ToArray();
                    Parallel.ForEach(l, s => { foreach (var (h, crc) in ways) if ((h.Length + s.Length) is var n && n < 256 && (More(crc, s) | (long)n << 32) is var id && all.ContainsKey(id)) tweaks.TryAdd(id, h + Encoding.UTF8.GetString(s)); }); // names come in rows (_Rare, _Epic, _Legendary): the endings seen most, tried on every beginning seen
                    for (int round = 0; round < 3; round++)
                    {
                        int had = tweaks.Count;
                        var ends = new Dictionary<string, int>();
                        var stems = new HashSet<string>();
                        foreach (var s in tweaks.Values)
                        {
                            stems.Add(s);
                            for (int i = s.IndexOf('_', s.IndexOf('.') + 1); i > 0; i = s.IndexOf('_', i + 1))
                            {
                                stems.Add(s[..i]);
                                ends[s[i..]] = ends.GetValueOrDefault(s[i..]) + 1;
                            }
                        }
                        var often = ends.Where(x => x.Value > 2).OrderByDescending(x => x.Value).Take(1500).Select(x => (text: x.Key, b: Encoding.UTF8.GetBytes(x.Key))).ToArray();
                        Parallel.ForEach(stems, s => { var b = Encoding.UTF8.GetBytes(s); uint crc = More(0, b); foreach (var (t, e) in often) if ((More(crc, e) | (long)(byte)(b.Length + e.Length) << 32) is var id && all.ContainsKey(id)) tweaks.TryAdd(id, s + t); });
                        if (tweaks.Count == had)
                            break;
                    }
                    int sure = tweaks.Count; // what was written inside another entry is named after it: Items.Sword_inline0, and that again: Items.Sword_inline0_inline1
                    var next = tweaks.ToList();
                    while (next.Count > 0)
                    {
                        var found = new ConcurrentBag<KeyValuePair<long, string>>();
                        Parallel.ForEach(next, x => { for (int i = 0, gone = 0; gone < 8 && i < 1000; i++, gone++) { var tail = Encoding.ASCII.GetBytes("_inline" + i); long id = More((uint)x.Key, tail) | (long)(byte)((x.Key >> 32) + tail.Length) << 32; if (all.ContainsKey(id) && tweaks.TryAdd(id, x.Value + "_inline" + i)) { gone = -1; found.Add(new(id, x.Value + "_inline" + i)); } } });
                        next = found.ToList();
                    }
                    Log.Write($"REDengine: {all.Count:N0} entries, {sure:N0} by name, {tweaks.Count - sure:N0} inside those");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadAddress or NotSupportedException) { Log.Write("names of entries: " + e.Message); }
            }
        }
        static long Tweak_(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            return More(0, b) | (long)(byte)b.Length << 32;
        }
    }
}
