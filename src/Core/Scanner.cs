using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace PCEngine
{
    public enum Match
    {
        Exact, Bigger, Smaller, Between, Unknown, Changed, Unchanged, Increased, Decreased, IncreasedBy, DecreasedBy, /* a number the game stores scrambled, found by how it moves */ Hidden, /* several values close together */ Group
    }

    public struct Hit
    {
        public long At; public Kind Kind; public byte[] Before;
    }

    /// <summary>
    /// Finds values in a game's memory and narrows them down. A result set is a list of blocks: sparse blocks keep offsets
    /// and values; blocks where nearly everything still matches keep a bit per slot and leave the values in a temp file,
    /// so an "unknown value" search of a game that uses many gigabytes doesn't need as much memory again.
    /// </summary>
    public sealed class Scanner : IDisposable
    {
        const int Chunk = 1 << 20, Tail = 64;
        static readonly Kind[] AutoKinds = { Kind.Int32, Kind.Float, Kind.Double };

        sealed class Block
        {
            public long Base; public int Len; public Kind Kind; public long Count; public int[] Off; public byte[] Val; public ulong[] Bits; public long Pos = -1;
        }
        sealed class Set : IDisposable
        {
            public Block[] Blocks; public long Count; public SafeFileHandle File; long end; public Match Mode; public double Said; public string Typed; /* 1 when the number typed is higher than the one before, -1 when lower: what was counted in fractions has to have moved that way too */ public int Moved; ILookup<long, Block> by; public ILookup<long, Block> By => by ??= Blocks.ToLookup(b => b.Base);
            public bool Dense => File != null;
            public long Put(ReadOnlySpan<byte> b)
            {
                lock (this)
                    File ??= System.IO.File.OpenHandle(Path.Combine(Path.GetTempPath(), "pcengine-" + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose);
                var at = Interlocked.Add(ref end, b.Length) - b.Length;
                RandomAccess.Write(File, b, at);
                return at;
            }
            public void Dispose() => File?.Dispose();
        }

        readonly Proc p; readonly Stack<Set> undo = new Stack<Set>(); Set now, first; readonly Dictionary<string, Set> saved = new();
        void Drop(Set s)
        {
            if (s != null && s != now && s != first && !undo.Contains(s) && !saved.ContainsValue(s))
                s.Dispose();
        }
        /// <summary>What the last search was, so the next one can go on the same way.</summary>
        public Match Mode => now?.Mode ?? Match.Exact;
        /// <summary>The number that was looked for last, as it was typed.</summary>
        public string Typed => now?.Typed; /* two different numbers were typed, so what is left has changed as the game's number did */ public bool Followed => now?.Moved is 1 or -1;
        /// <summary>Which search "went up" and the like compare with: null the last one, "" the first one, or the name of a saved one.</summary>
        public string Versus; public IEnumerable<string> Saved => saved.Keys;
        /// <summary>Keeps the results as they are now under a name, to compare with later.</summary>
        public void Save(string name)
        {
            if (now == null)
                return;
            saved.TryGetValue(name, out var old);
            saved[name] = now;
            Drop(old);
        }
        /// <summary>Which memory to look in; null is all of it.</summary>
        public Func<Region, bool> Where;
        public Scanner(Proc p)
        {
            this.p = p;
        }

        public bool Started => now != null;
        public long Count => now?.Count ?? 0;
        public bool CanUndo => undo.Count > 0;
        public Kind Kind
        {
            get; private set;
        }
        /// <summary>Look only where a game can write: values that change live there. Off also searches code and constants.</summary>
        public bool WritableOnly = true;
        /// <summary>Numbers sit at multiples of their size (up to 4). Off finds the rare packed ones, several times slower.</summary>
        public bool Aligned = true;

        public void Reset()
        {
            var all = undo.Append(now).Append(first).ToList();
            now = first = null;
            undo.Clear();
            if (Versus == "")
                Versus = null;
            foreach (var s in all.Distinct())
                Drop(s);
        }
        public void Undo()
        {
            if (undo.Count == 0)
                return;
            var was = now;
            now = undo.Pop();
            Drop(was);
        }
        public void Dispose()
        {
            var l = saved.Values.ToList();
            saved.Clear();
            Reset();
            foreach (var s in l)
                s.Dispose();
        }

        // ---- searching ----

        public void First(Kind kind, Match match, string a, string b, IProgress<double> progress, CancellationToken stop)
        {
            if (match >= Match.Changed && match < Match.Hidden)
                throw new ArgumentException("A first search has nothing to compare with yet.");
            double said = 0;
            if (match == Match.Hidden)
            {
                said = Limits(Kind.Int64, Match.Between, a, a).lo;
                kind = Kind.Int32;
            }
            var wants = match == Match.Group ? Wants(a) : null;
            int window = wants == null ? 0 : Window(b);
            if (wants != null)
                kind = Kind.Auto;
            Reset();
            Kind = kind;
            bool all = match is Match.Unknown or Match.Hidden;
            /* no game keeps a number in Windows' own files, and changing one there does harm */
            var theirs = WritableOnly ? p.OfWindows() : new();
            var regions = p.Map().Where(r => (!WritableOnly || r.Writable) && (r.Module == null || !theirs.Contains(r.Module.Base)) && (Where == null || Where(r))).ToList();
            var jobs = new List<(long at, int len)>();
            foreach (var r in regions)
                for (long o = 0; o < r.Size; o += Chunk)
                    jobs.Add((r.Base + o, (int)Math.Min(Chunk, r.Size - o)));
            var found = new List<Block>[jobs.Count];
            var set = new Set { Mode = match, Said = said, Typed = match == Match.Exact ? a : null };
            int done = 0;
            byte[] pattern = null;
            bool[] mask = null;
            if (kind == Kind.Bytes)
                (pattern, mask) = Sig.Parse(a);
            byte[] wide = null;
            if (kind == Kind.Text)
            {
                pattern = System.Text.Encoding.UTF8.GetBytes(a);
                wide = System.Text.Encoding.Unicode.GetBytes(a);
            }
            if (pattern != null && (pattern.Length == 0 || pattern.Length > 4096))
                throw new ArgumentException("Type what to look for.");
            var tests = pattern != null || all || wants != null ? null : (kind == Kind.Auto ? AutoKinds : new[] { kind }).Select(k => (k, Limits(k, match, a, b))).ToArray();
            int tail = Math.Max(Math.Max(Tail, window + 8), (wide ?? pattern)?.Length ?? 0);
            try
            {
                Parallel.For(0, jobs.Count, new ParallelOptions { CancellationToken = stop }, () => new byte[Chunk + tail], (i, _, buf) =>
                {
                    var (at, len) = jobs[i];
                    int got = ReadSome(at, buf, len + tail);
                    if (got > 0)
                    {
                        var l = new List<Block>();
                        var data = buf.AsSpan(0, got);
                        int limit = Math.Min(len, got);
                        if (wants != null)
                            Near(l, at, data, limit, wants, window, null);
                        else if (all && pattern == null)
                            l.Add(new Block { Base = at, Len = limit, Kind = kind, Count = limit / Step(kind), Pos = set.Put(data.Slice(0, limit)) });
                        else if (pattern != null)
                        {
                            Find(l, at, data, limit, kind, pattern, mask);
                            if (wide != null && wide.Length > 0)
                                Find(l, at, data, limit, kind, wide, null);
                        }
                        else
                            foreach (var (k, lim) in tests)
                                Range(l, set, at, data, limit, k, lim);
                        found[i] = l;
                    }
                    int d = Interlocked.Increment(ref done);
                    if ((d & 63) == 0)
                        progress?.Report((double)d / jobs.Count);
                    return buf;
                }, _ => { });
            }
            catch { set.Dispose(); throw; }
            set.Blocks = found.Where(l => l != null).SelectMany(l => l).ToArray();
            set.Count = set.Blocks.Sum(x => x.Count);
            now = first = set;
        }

        public void Next(Match match, string a, string b, IProgress<double> progress, CancellationToken stop)
        {
            if (now == null)
                throw new InvalidOperationException("Search once first.");
            if (match == Match.Unknown)
                return;
            if (match == Match.Group)
            {
                Again(a, b, progress, stop);
                return;
            }
            bool compares = match >= Match.Changed;
            Set versus = !compares || match == Match.Hidden || Versus == null ? null : Versus == "" ? first : saved.GetValueOrDefault(Versus);
            if (versus == now)
                versus = null;
            var from = now;
            var found = new List<Block>[from.Blocks.Length];
            var set = new Set { Mode = match == Match.Hidden || from.Mode == Match.Hidden ? Match.Hidden : match, Said = from.Said, Typed = match == Match.Exact ? a : null };
            if (set.Typed != null && Num(set.Typed) is { } said && Num(from.Typed) is { } before)
                set.Moved = said.CompareTo(before);
            static double? Num(string t) => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
            int done = 0;
            if (match == Match.Hidden)
            {
                if (from.Mode != Match.Hidden)
                    throw new ArgumentException("Start a new search for a hidden number: this one didn't write down what the game showed.");
                set.Said = Limits(Kind.Int64, Match.Between, a, a).lo;
            }
            var limits = new Dictionary<Kind, Lim>();
            bool bytes = Kind is Kind.Text or Kind.Bytes;
            byte[] want = null;
            if (bytes)
            {
                if (match is not (Match.Exact or Match.Changed or Match.Unchanged))
                    throw new ArgumentException("Text and bytes can be compared as same, changed or unchanged.");
                if (match == Match.Exact)
                    want = Values.Parse(Kind, a) ?? throw new ArgumentException("Type what to look for.");
            }
            else
                foreach (var k in (Kind == Kind.Auto ? AutoKinds : new[] { Kind }).Union(from.Blocks.Select(x => x.Kind).Where(k => k != Kind.Auto)).ToList())
                {
                    bool by = match is Match.IncreasedBy or Match.DecreasedBy;
                    limits[k] = match == Match.Hidden ? (from.Said, set.Said) : match < Match.Unknown || by ? Limits(k, by ? Match.Exact : match, a, b) : (Lim)default((double, double));
                }
            try
            {
                Parallel.For(0, from.Blocks.Length, new ParallelOptions { CancellationToken = stop }, () => (new byte[Chunk + Tail], new byte[Chunk + Tail]), (i, _, bufs) =>
                {
                    var x = from.Blocks[i];
                    var l = new List<Block>(1);
                    int need = Math.Min(Chunk + Tail, x.Len + 8), got = bytes ? 0 : ReadSome(x.Base, bufs.Item1, need);
                    if (bytes)
                        SameBytes(l, x, match, want);
                    else if (got > 0)
                    {
                        ReadOnlySpan<byte> old = default;
                        if (x.Pos >= 0)
                        {
                            int r = RandomAccess.Read(from.File, bufs.Item2.AsSpan(0, x.Len), x.Pos);
                            old = bufs.Item2.AsSpan(0, r);
                        }
                        if (versus == null)
                            foreach (var k in x.Kind == Kind.Auto ? AutoKinds : new[] { x.Kind })
                                Narrow(l, set, x, bufs.Item1.AsSpan(0, got), old, k, match, limits[k], x.Kind == Kind.Auto);
                        else
                            foreach (var (y, was) in Older(x, versus))
                                foreach (var k in y.Kind == Kind.Auto ? AutoKinds : new[] { y.Kind })
                                    Narrow(l, set, y, bufs.Item1.AsSpan(0, got), was, k, match, limits[k], y.Kind == Kind.Auto);
                    }
                    found[i] = l;
                    int d = Interlocked.Increment(ref done);
                    if ((d & 63) == 0)
                        progress?.Report((double)d / from.Blocks.Length);
                    return bufs;
                }, _ => { });
            }
            catch { set.Dispose(); throw; }
            set.Blocks = found.SelectMany(l => l).ToArray();
            set.Count = set.Blocks.Sum(z => z.Count);
            undo.Push(now);
            now = set;
            Trim();
        }

        /// <summary>Keeps ten steps back, but only the newest two that need a big file.</summary>
        void Trim()
        {
            var all = undo.ToList();
            int dense = 0, keep = 0;
            while (keep < all.Count && keep < 10 && !(all[keep].Dense && ++dense > 2))
                keep++;
            undo.Clear();
            foreach (var s in all.Take(keep).Reverse())
                undo.Push(s);
            foreach (var s in all.Skip(keep))
                Drop(s);
        }

        /// <summary>The same places with the values another search saw. Places it didn't see are left out.</summary>
        // shortcut: matches blocks by where they start, so a saved search only lines up while the game's memory regions stay the same; look up single addresses if that is missed
        List<(Block, byte[])> Older(Block x, Set versus)
        {
            var o1 = new List<(Block, byte[])>();
            var y = versus.By[x.Base].FirstOrDefault(b => b.Kind == x.Kind || b.Kind == Kind.Auto);
            bool whole = x.Bits == null && x.Off == null;
            byte[] was = null;
            if (whole && (y == null || y.Off != null))
            {
                foreach (var q in versus.By[x.Base])
                    if (q.Off != null && (x.Kind == q.Kind || x.Kind == Kind.Auto && AutoKinds.Contains(q.Kind)))
                        o1.Add((q, null));
                return o1;
            }
            if (y == null)
                return o1; // everything against a list: the list says where
            if (y.Pos >= 0)
            {
                was = new byte[y.Len];
                RandomAccess.Read(versus.File, was, y.Pos);
                if (x.Off == null)
                {
                    o1.Add((x, was));
                    return o1;
                }
            }
            int size = Values.Size(x.Kind), step = Step(x.Kind);
            var off = new List<int>();
            var val = new List<byte>();
            void One(int o)
            {
                if (was != null)
                {
                    if (o + size > was.Length)
                        return;
                    off.Add(o);
                    val.AddRange(was.AsSpan(o, size).ToArray());
                }
                else
                {
                    int i = Array.BinarySearch(y.Off, o);
                    if (i < 0)
                        return;
                    off.Add(o);
                    val.AddRange(y.Val.AsSpan(i * size, size).ToArray());
                }
            }
            if (x.Off != null)
                foreach (var o in x.Off)
                    One(o);
            else
                for (int w = 0; w < x.Bits.Length; w++)
                    for (var bits = x.Bits[w]; bits != 0; bits &= bits - 1)
                        One((w * 64 + BitOperations.TrailingZeroCount(bits)) * step);
            o1.Add((new Block { Base = x.Base, Len = x.Len, Kind = x.Kind, Count = off.Count, Off = off.ToArray(), Val = val.ToArray() }, null));
            return o1;
        }

        /// <summary>How the game hides the number at a hit, worked out from the last two searches; null while that isn't known.</summary>
        public Coder How(Hit h)
        {
            if (now?.Mode != Match.Hidden || undo.Count == 0 || h.Before?.Length != 4)
                return null;
            foreach (var g in undo)
            {
                if (g.Mode != Match.Hidden || g.Said == now.Said)
                    continue;
                foreach (var y in g.By.Where(q => h.At >= q.Key && h.At < q.Key + Chunk).SelectMany(q => q))
                {
                    var was = new byte[4];
                    if (y.Pos >= 0)
                    {
                        if (h.At - y.Base + 4 > y.Len)
                            continue;
                        RandomAccess.Read(g.File, was, y.Pos + (h.At - y.Base));
                    }
                    else
                    {
                        int i = Array.BinarySearch(y.Off, (int)(h.At - y.Base));
                        if (i < 0)
                            continue;
                        was = y.Val.AsSpan(i * 4, 4).ToArray();
                    }
                    return Coder.Of(BitConverter.ToInt32(was), g.Said, BitConverter.ToInt32(h.Before), now.Said);
                }
            }
            return null;
        }

        // ---- several values close together ----

        struct Want
        {
            public Kind[] Kinds; public Lim[] R; public int Times; public string Text;
        }
        /// <summary>"100 250 f:3.5": numbers, each with an optional type in front (1: 2: 4: 8: bytes, f: float, d: double).</summary>
        static Want[] Wants(string s)
        {
            var o = new List<Want>();
            foreach (var g in (s ?? "").Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).GroupBy(t => t.ToLowerInvariant()))
            {
                var t = g.Key;
                Kind? k = null;
                int c = t.IndexOf(':');
                if (c > 0)
                {
                    k = t[..c] switch
                    {
                        "1" => Kind.Byte,
                        "2" => Kind.Int16,
                        "4" => Kind.Int32,
                        "8" => Kind.Int64,
                        "f" => Kind.Float,
                        "d" => Kind.Double,
                        _ => throw new ArgumentException($"{t[..c]}: isn't a type. Use 1: 2: 4: 8: for bytes, f: for a float, d: for a double.")
                    };
                    t = t[(c + 1)..];
                }
                var kinds = k != null ? new[] { k.Value } : t.Contains('.') ? new[] { Kind.Float, Kind.Double } : new[] { Kind.Int32, Kind.Float };
                o.Add(new Want { Kinds = kinds, R = kinds.Select(q => Limits(q, Match.Exact, t, null)).ToArray(), Times = g.Count(), Text = t });
            }
            if (o.Sum(w => w.Times) < 2)
                throw new ArgumentException("Type two or more values with spaces between them: 100 250 3.5");
            return o.ToArray();
        }
        static int Window(string s) => string.IsNullOrWhiteSpace(s) ? 256 : int.TryParse(s, out var n) && n is >= 8 and <= 16384 ? n : throw new ArgumentException("How many bytes apart they may be: 8 to 16384.");
        void Near(List<Block> l, long at, ReadOnlySpan<byte> d, int limit, Want[] wants, int window, HashSet<int> near)
        {
            var seen = new List<(int off, int want, Kind kind)>();
            int step = Aligned ? wants.Any(w => w.Kinds.Contains(Kind.Byte)) ? 1 : wants.Any(w => w.Kinds.Contains(Kind.Int16)) ? 2 : 4 : 1;
            for (int off = 0; off + 4 <= d.Length; off += step)
                for (int w = 0; w < wants.Length; w++)
                    for (int q = 0; q < wants[w].Kinds.Length; q++)
                    {
                        var k = wants[w].Kinds[q];
                        int size = Values.Size(k);
                        if (off % Step(k) != 0 || off + size > d.Length)
                            continue;
                        double v = k switch
                        {
                            Kind.Int32 => MemoryMarshal.Read<int>(d[off..]),
                            Kind.Float => MemoryMarshal.Read<float>(d[off..]),
                            Kind.Double => MemoryMarshal.Read<double>(d[off..]),
                            Kind.Int64 => MemoryMarshal.Read<long>(d[off..]),
                            Kind.Int16 => MemoryMarshal.Read<short>(d[off..]),
                            _ => d[off]
                        };
                        if (k == Kind.Int64 ? wants[w].R[q].Has(MemoryMarshal.Read<long>(d[off..])) : wants[w].R[q].Has(v))
                        {
                            seen.Add((off, w, k));
                            break;
                        }
                    }
            var have = new int[wants.Length];
            int left = 0, full = 0;
            var keep = new HashSet<(int, Kind)>();
            for (int right = 0; right < seen.Count; right++)
            {
                if (++have[seen[right].want] == wants[seen[right].want].Times)
                    full++;
                while (seen[right].off - seen[left].off >= window)
                    Leave(); // too far apart
                while (full == wants.Length)
                {
                    if (seen[left].off < limit && (near == null || near.Any(o => o >= seen[left].off - window && o <= seen[left].off + window)))
                        for (int i = left; i <= right; i++)
                            keep.Add((seen[i].off, seen[i].kind));
                    Leave();
                }
            }
            void Leave()
            {
                if (have[seen[left].want]-- == wants[seen[left].want].Times)
                    full--;
                left++;
            }
            foreach (var g in keep.Where(x => x.Item1 < limit).GroupBy(x => x.Item2))
            {
                int size = Values.Size(g.Key);
                var off = g.Select(x => x.Item1).OrderBy(x => x).ToArray();
                var val = new byte[off.Length * size];
                for (int i = 0; i < off.Length; i++)
                    d.Slice(off[i], size).CopyTo(val.AsSpan(i * size));
                l.Add(new Block { Base = at, Len = limit, Kind = g.Key, Count = off.Length, Off = off, Val = val });
            }
        }
        /// <summary>The same places with new values: groups that hold them now and stood there before.</summary>
        void Again(string a, string b, IProgress<double> progress, CancellationToken stop)
        {
            if (now.Mode != Match.Group)
                throw new ArgumentException("Start a new search to look for several values.");
            var wants = Wants(a);
            int window = Window(b);
            var jobs = now.By.ToList();
            var found = new List<Block>[jobs.Count];
            int done = 0;
            Parallel.For(0, jobs.Count, new ParallelOptions { CancellationToken = stop }, () => new byte[Chunk + window + 8], (i, _, buf) => { var l = new List<Block>(); int len = jobs[i].First().Len, got = ReadSome(jobs[i].Key, buf, len + window + 8); if (got > 0) Near(l, jobs[i].Key, buf.AsSpan(0, got), Math.Min(len, got), wants, window, jobs[i].Where(x => x.Off != null).SelectMany(x => x.Off).ToHashSet()); found[i] = l; progress?.Report((double)Interlocked.Increment(ref done) / jobs.Count); return buf; }, _ => { });
            var set = new Set { Mode = Match.Group, Blocks = found.SelectMany(l => l).ToArray() };
            set.Count = set.Blocks.Sum(x => x.Count);
            undo.Push(now);
            now = set;
            Trim();
        }

        /// <summary>The results from skip on, in address order within each block.</summary>
        public List<Hit> Take(int count, long skip = 0)
        {
            var o = new List<Hit>();
            if (now == null)
                return o;
            foreach (var x in now.Blocks)
            {
                if (skip >= x.Count)
                {
                    skip -= x.Count;
                    continue;
                }
                if (x.Kind == Kind.Auto || x.Pos >= 0 && x.Bits == null)
                    return o; // a snapshot is not a list yet
                int size = SizeOf(x);
                if (x.Off != null)
                    for (int i = (int)skip; i < x.Off.Length && o.Count < count; i++)
                        o.Add(new Hit { At = x.Base + x.Off[i], Kind = x.Kind, Before = x.Val.AsSpan(i * size, size).ToArray() });
                else
                {
                    var old = new byte[x.Len];
                    RandomAccess.Read(now.File, old, x.Pos);
                    int step = Step(x.Kind);
                    long s = skip;
                    for (int w = 0; w < x.Bits.Length && o.Count < count; w++)
                        for (var bits = x.Bits[w]; bits != 0 && o.Count < count; bits &= bits - 1)
                        {
                            if (s-- > 0)
                                continue;
                            int off = (w * 64 + BitOperations.TrailingZeroCount(bits)) * step;
                            o.Add(new Hit { At = x.Base + off, Kind = x.Kind, Before = Pad(old, off, size) });
                        }
                }
                skip = 0;
                if (o.Count >= count)
                    break;
            }
            return o;
        }
        static byte[] Pad(byte[] b, int off, int n)
        {
            var o = new byte[n];
            Array.Copy(b, off, o, 0, Math.Min(n, b.Length - off));
            return o;
        }
        static int SizeOf(Block x) => x.Val != null && x.Off.Length > 0 ? x.Val.Length / x.Off.Length : Values.Size(x.Kind);

        // ---- the work on one block ----

        int Step(Kind k) => !Aligned ? 1 : k switch { Kind.Byte => 1, Kind.Int16 => 2, _ => 4 };

        unsafe int ReadSome(long at, byte[] buf, int len) => p.ReadSome(at, buf, len);

        /// <summary>From where to where a value may be. An 8-byte number is kept as it is too: past 2^53 a double skips numbers.</summary>
        readonly struct Lim
        {
            public readonly double lo, hi; public readonly long from, to;
            Lim(double lo, double hi, long from, long to)
            {
                this.lo = lo;
                this.hi = hi;
                this.from = from;
                this.to = to;
            }
            public static implicit operator Lim((double lo, double hi) r) => new(r.lo, r.hi, long.CreateSaturating(Math.Ceiling(r.lo)), Math.Ceiling(r.lo) > Math.Floor(r.hi) ? long.MinValue : long.CreateSaturating(Math.Floor(r.hi)));
            public static Lim Whole(Int128 a, Int128 b) => new((double)a, (double)b, long.CreateSaturating(a), long.CreateSaturating(b));
            public bool Has(double v) => v >= lo && v <= hi; public bool Has(long v) => v >= from && v <= to;
        }
        static Lim Limits(Kind k, Match m, string a, string b)
        {
            const NumberStyles hex = NumberStyles.HexNumber;
            var c = CultureInfo.InvariantCulture;
            bool real = k is Kind.Float or Kind.Double;
            bool Hex(string s) => s?.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true;
            Int128? Int(string s) => Hex(s) ? ulong.TryParse(s.Trim()[2..], hex, c, out var u) ? u : null : Int128.TryParse(s, NumberStyles.Integer, c, out var n) && n >= long.MinValue && n <= ulong.MaxValue ? n : null;
            double Num(string s) => Hex(s) && Int(s) is { } h ? (double)h : !string.IsNullOrWhiteSpace(s) && double.TryParse(s.Trim(), NumberStyles.Float, c, out var v) && double.IsFinite(v) ? v : throw new ArgumentException("Type a number, like 100, 0.5 or 0x1F.");
            if (!real && Int(a) is { } x1)
            {   // the same bytes, whether the game reads them with a sign or without
                int bits = k switch
                {
                    Kind.Int16 => 16,
                    Kind.Int32 => 32,
                    Kind.Int64 => 64,
                    _ => 0
                };
                if (m == Match.Exact)
                {
                    if (bits > 0 && x1 >= Int128.One << bits - 1 && x1 < Int128.One << bits)
                        x1 -= Int128.One << bits;
                    return Lim.Whole(x1, x1);
                }
                if (k == Kind.Int64 && m == Match.Bigger)
                    return Lim.Whole(x1 + 1, long.MaxValue);
                if (k == Kind.Int64 && m == Match.Smaller)
                    return Lim.Whole(long.MinValue, x1 - 1);
                if (k == Kind.Int64 && m == Match.Between && Int(b) is { } y1)
                    return Lim.Whole(Int128.Min(x1, y1), Int128.Max(x1, y1));
            }
            var x = Num(a);
            switch (m)
            {
                case Match.Exact:
                    return real && !Hex(a) ? Values.Around(a.Trim()) : (x, x);
                case Match.Bigger:
                    return (real ? Math.BitIncrement(x) : Math.Floor(x) + 1, double.PositiveInfinity);
                case Match.Smaller:
                    return (double.NegativeInfinity, real ? Math.BitDecrement(x) : Math.Ceiling(x) - 1);
                default:
                    var y = Num(b);
                    return (Math.Min(x, y), Math.Max(x, y));
            }
        }

        void Range(List<Block> l, Set set, long at, ReadOnlySpan<byte> d, int limit, Kind k, Lim r)
        {
            switch (k)
            {
                case Kind.Byte:
                    Range<byte>(l, set, at, d, limit, k, r, 0, 255);
                    break;
                case Kind.Int16:
                    Range<short>(l, set, at, d, limit, k, r, short.MinValue, short.MaxValue);
                    break;
                case Kind.Int32:
                    Range<int>(l, set, at, d, limit, k, r, int.MinValue, int.MaxValue);
                    break;
                case Kind.Int64:
                    Range<long>(l, set, at, d, limit, k, r, long.MinValue, long.MaxValue);
                    break;
                case Kind.Float:
                    Range<float>(l, set, at, d, limit, k, r, float.MinValue, float.MaxValue);
                    break;
                case Kind.Double:
                    Range<double>(l, set, at, d, limit, k, r, double.MinValue, double.MaxValue);
                    break;
            }
        }

        /// <summary>Every slot holding lo..hi, many at a time with the CPU's vector instructions.</summary>
        void Range<T>(List<Block> l, Set set, long at, ReadOnlySpan<byte> d, int limit, Kind k, Lim r, T min, T max) where T : unmanaged, INumber<T>
        {
            bool real = k is Kind.Float or Kind.Double;
            if (r.hi < double.CreateChecked(min) || r.lo > double.CreateChecked(max) || !real && Math.Ceiling(r.lo) > Math.Floor(r.hi))
                return;
            bool big = k == Kind.Int64;
            T lo = big ? T.CreateTruncating(r.from) : T.CreateSaturating(real ? r.lo : Math.Ceiling(r.lo)), hi = big ? T.CreateTruncating(r.to) : T.CreateSaturating(real ? r.hi : Math.Floor(r.hi));
            int size = Unsafe.SizeOf<T>(), step = Step(k);
            var c = new Collector(this, set, at, d, limit, k, size, step);
            var vlo = new Vector<T>(lo);
            var vhi = new Vector<T>(hi);
            int width = Vector<T>.Count;
            for (int phase = 0; phase < size; phase += step)
            {
                if (phase >= d.Length)
                    break;
                var s = MemoryMarshal.Cast<byte, T>(d.Slice(phase));
                int end = Math.Min(s.Length, (limit - phase + size - 1) / size), i = 0;
                for (; i + width <= end; i += width)
                {
                    var v = new Vector<T>(s.Slice(i, width));
                    var m = Vector.GreaterThanOrEqual(v, vlo) & Vector.LessThanOrEqual(v, vhi);
                    if (m == Vector<T>.Zero)
                        continue;
                    for (int j = 0; j < width; j++)
                    {
                        var q = s[i + j];
                        if (q >= lo && q <= hi)
                            c.Add(phase + (i + j) * size);
                    }
                }
                for (; i < end; i++)
                {
                    var q = s[i];
                    if (q >= lo && q <= hi)
                        c.Add(phase + i * size);
                }
            }
            c.Done(l);
        }

        void Narrow(List<Block> l, Set set, Block x, ReadOnlySpan<byte> cur, ReadOnlySpan<byte> old, Kind k, Match m, Lim r, bool auto)
        {
            switch (k)
            {
                case Kind.Byte:
                    Narrow<byte>(l, set, x, cur, old, k, m, r, auto);
                    break;
                case Kind.Int16:
                    Narrow<short>(l, set, x, cur, old, k, m, r, auto);
                    break;
                case Kind.Int32:
                    Narrow<int>(l, set, x, cur, old, k, m, r, auto);
                    break;
                case Kind.Int64:
                    Narrow<long>(l, set, x, cur, old, k, m, r, auto);
                    break;
                case Kind.Float:
                    Narrow<float>(l, set, x, cur, old, k, m, r, auto);
                    break;
                case Kind.Double:
                    Narrow<double>(l, set, x, cur, old, k, m, r, auto);
                    break;
            }
        }

        void Narrow<T>(List<Block> l, Set set, Block x, ReadOnlySpan<byte> cur, ReadOnlySpan<byte> old, Kind k, Match m, Lim r, bool auto) where T : unmanaged, INumber<T>
        {
            bool big = k == Kind.Int64;
            int size = Unsafe.SizeOf<T>(), step = Step(k);
            var c = new Collector(this, set, x.Base, cur, Math.Min(x.Len, cur.Length), k, size, step);
            void Test(ref Collector c, int off, T was, ReadOnlySpan<byte> cur)
            {
                if (off + size > cur.Length)
                    return;
                T v = MemoryMarshal.Read<T>(cur.Slice(off));
                bool ok = m switch
                {
                    Match.Changed => v != was,
                    Match.Unchanged => v == was,
                    Match.Increased => v > was,
                    Match.Decreased => v < was,
                    Match.IncreasedBy => big ? r.Has(unchecked(long.CreateTruncating(v) - long.CreateTruncating(was))) : r.Has(double.CreateTruncating(v) - double.CreateTruncating(was)),
                    Match.DecreasedBy => big ? r.Has(unchecked(long.CreateTruncating(was) - long.CreateTruncating(v))) : r.Has(double.CreateTruncating(was) - double.CreateTruncating(v)),
                    Match.Hidden => Coder.Of(int.CreateTruncating(was), r.lo, int.CreateTruncating(v), r.hi) != null,
                    _ => big ? r.Has(long.CreateTruncating(v)) : r.Has(double.CreateTruncating(v)) && (set.Moved == 0 || k is not (Kind.Float or Kind.Double) || Math.Sign(v.CompareTo(was)) == set.Moved)
                };
                if (ok && (!auto || Sensible(k, double.CreateTruncating(v), double.CreateTruncating(was))))
                    c.Add(off);
            }
            if (x.Off != null)
                for (int i = 0; i < x.Off.Length; i++)
                    Test(ref c, x.Off[i], MemoryMarshal.Read<T>(x.Val.AsSpan(i * size)), cur);
            else if (x.Bits == null)
                for (int off = 0; off + size <= old.Length; off += step)
                    Test(ref c, off, MemoryMarshal.Read<T>(old.Slice(off)), cur);
            else
                for (int w = 0; w < x.Bits.Length; w++)
                    for (var bits = x.Bits[w]; bits != 0; bits &= bits - 1)
                    {
                        int off = (w * 64 + BitOperations.TrailingZeroCount(bits)) * step;
                        if (off + size <= old.Length)
                            Test(ref c, off, MemoryMarshal.Read<T>(old.Slice(off)), cur);
                    }
            c.Done(l);
        }

        /// <summary>From "any number" on an unknown value: the same bytes read as each kind, kept only where the reading makes sense.</summary>
        static bool Sensible(Kind k, double v, double was)
        {
            static bool Real(double x) => x == 0 || Math.Abs(x) is > 1e-4 and < 1e9;
            return k == Kind.Int32 ? Math.Abs(v) < 1 << 27 && Math.Abs(was) < 1 << 27 : Real(v) && Real(was) && (v != 0 || was != 0);
        }

        /// <summary>Gathers a block's matches and picks the smaller way to keep them.</summary>
        ref struct Collector
        {
            readonly Scanner s; readonly Set set; readonly long at; readonly ReadOnlySpan<byte> d; readonly int limit, size, step; readonly Kind k; int[] off; int n;
            public Collector(Scanner s, Set set, long at, ReadOnlySpan<byte> d, int limit, Kind k, int size, int step)
            {
                this.s = s;
                this.set = set;
                this.at = at;
                this.d = d;
                this.limit = limit;
                this.k = k;
                this.size = size;
                this.step = step;
                off = Array.Empty<int>();
                n = 0;
            }
            public void Add(int o)
            {
                if (o >= limit || o + size > d.Length)
                    return;
                if (n == off.Length)
                    Array.Resize(ref off, Math.Max(16, n * 2));
                off[n++] = o;
            }
            public void Done(List<Block> l)
            {
                if (n == 0)
                    return;
                var b = new Block { Base = at, Len = limit, Kind = k, Count = n };
                if ((long)n * (4 + size) > limit / 4)
                {
                    b.Bits = new ulong[(limit / step + 63) / 64 + 1];
                    for (int i = 0; i < n; i++)
                    {
                        int j = off[i] / step;
                        b.Bits[j >> 6] |= 1UL << j;
                    }
                    b.Pos = set.Put(d.Slice(0, limit));
                }
                else
                {
                    Array.Resize(ref off, n);
                    if (step < size)
                        Array.Sort(off);
                    b.Off = off;
                    b.Val = new byte[n * size];
                    for (int i = 0; i < n; i++)
                        d.Slice(off[i], size).CopyTo(b.Val.AsSpan(i * size));
                }
                l.Add(b);
            }
        }

        static void Find(List<Block> l, long at, ReadOnlySpan<byte> d, int limit, Kind k, byte[] pat, bool[] mask)
        {
            var off = new List<int>();
            int anchor = mask == null ? 0 : Array.IndexOf(mask, true);
            if (anchor < 0)
                throw new ArgumentException("At least one byte must be known.");
            int run = 1;
            if (mask == null)
                run = pat.Length;
            else
                while (anchor + run < pat.Length && mask[anchor + run])
                    run++;
            var key = pat.AsSpan(anchor, run);
            for (int i = 0; ;)
            {
                int j = i + anchor < d.Length ? d.Slice(i + anchor).IndexOf(key) : -1;
                if (j < 0)
                    break;
                i += j;
                if (i >= limit || i + pat.Length > d.Length)
                    break;
                bool ok = true;
                if (mask != null)
                    for (int q = 0; q < pat.Length && ok; q++)
                        ok = !mask[q] || d[i + q] == pat[q];
                if (ok)
                    off.Add(i);
                i++;
            }
            if (off.Count == 0)
                return;
            var val = new byte[off.Count * pat.Length];
            for (int i = 0; i < off.Count; i++)
                d.Slice(off[i], pat.Length).CopyTo(val.AsSpan(i * pat.Length));
            l.Add(new Block { Base = at, Len = limit, Kind = k, Count = off.Count, Off = off.ToArray(), Val = val });
        }

        void SameBytes(List<Block> l, Block x, Match m, byte[] want)
        {
            int size = SizeOf(x);
            var off = new List<int>();
            var val = new List<byte>();
            for (int i = 0; i < x.Off.Length; i++)
            {
                var was = x.Val.AsSpan(i * size, size);
                int n = want?.Length ?? size;
                if (!p.TryRead(x.Base + x.Off[i], Math.Max(n, size), out var v))
                    continue;
                if (m == Match.Exact ? v.AsSpan(0, n).SequenceEqual(want) : v.AsSpan(0, size).SequenceEqual(was) == (m == Match.Unchanged))
                {
                    off.Add(x.Off[i]);
                    val.AddRange(v.AsSpan(0, size).ToArray());
                }
            }
            if (off.Count > 0)
                l.Add(new Block { Base = x.Base, Len = x.Len, Kind = x.Kind, Count = off.Count, Off = off.ToArray(), Val = val.ToArray() });
        }
    }
}
