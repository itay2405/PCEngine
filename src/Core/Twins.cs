using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    /// <summary>
    /// Which function in one version of a program is which in another. What is unmistakable is paired first (code that is the same, texts only one function uses);
    /// from there it spreads: to what paired functions call and are called by, and to what lies between them, because compilers keep the order.
    /// </summary>
    public sealed class Twins
    {
        public enum State
        {
            Same, Changed, New, Gone
        }
        public sealed class Pair
        {
            public int Then = -1, Now = -1; public State Is; /* 0 to 1 */ public double Alike; /* how many lines differ */ public int Lines; public string How; /* false for code that others look just like, or that is too short to be told apart */ public bool Sure = true;
        }
        /// <summary>What is remembered of a function: its code without the addresses in it, how its lines are built, what it calls, touches and says.</summary>
        sealed class Print
        {
            public int At, Size, Lines, Known; public ulong Exact, Shape, Says, Holds; public int[] Calls, Data; public uint[] Bag;
        }

        public readonly List<Pair> All = new(); public TimeSpan Took; public readonly Analysis Then, Now; readonly Dictionary<int, Pair> then = new(), now = new();
        public Pair OfThen(long at) => then.GetValueOrDefault((int)(at - Then.Base)); public Pair OfNow(long at) => now.GetValueOrDefault((int)(at - Now.Base)); public int Count(State s) => All.Count(p => p.Is == s);

        readonly Print[] a, b; readonly Dictionary<int, int> ia, ib; readonly int[] ma, mb; readonly string[] how; readonly bool[] vague; readonly List<int>[] ca, cb; readonly Queue<int> fresh = new(); /* where variables went, and how often that was seen */ readonly Dictionary<int, Dictionary<int, int>> went = new(); readonly Dictionary<int, int> moved = new(); int[] marks = Array.Empty<int>();

        /// <param name="names">Whether names both files give their functions count: tests leave them out to see how good the rest is.</param>
        public Twins(Analysis then_, Analysis now_, bool names = true, IProgress<string> progress = null, CancellationToken stop = default)
        {
            if (then_.Is64 != now_.Is64)
                throw new ArgumentException("One of the files is 64-bit and the other 32-bit: no code of one can be found in the other.");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Then = then_;
            Now = now_;
            progress?.Report("Reading the functions of both");
            a = Read(Then, stop);
            b = Read(Now, stop);
            ia = Index(a);
            ib = Index(b);
            ma = Enumerable.Repeat(-1, a.Length).ToArray();
            mb = Enumerable.Repeat(-1, b.Length).ToArray();
            how = new string[a.Length];
            vague = new bool[a.Length];
            ca = Callers(a, ia);
            cb = Callers(b, ib);
            progress?.Report("Pairing what is unmistakable");
            if (names)
                Unique(i => NameIn(Then, a[i].At), i => NameIn(Now, b[i].At), Named);
            Unique(i => a[i].Known >= 24 ? (a[i].Exact, a[i].Says) : null, i => b[i].Known >= 24 ? (b[i].Exact, b[i].Says) : null, "the same code");
            Spread(stop);
            Unique(i => a[i].Says != 0 ? (a[i].Says, 0) : null, i => b[i].Says != 0 ? (b[i].Says, 0) : null, "the texts it uses", 0.3);
            Spread(stop);
            Unique(i => a[i].Lines >= 12 ? (a[i].Shape, 0) : null, i => b[i].Lines >= 12 ? (b[i].Shape, 0) : null, "lines built alike");
            Spread(stop);
            progress?.Report("Pairing what lies between");
            for (int round = 0; round < 6; round++)
            {
                stop.ThrowIfCancellationRequested();
                int before = paired;
                Between(stop);
                Spread(stop);
                Told(stop);
                Nearest(stop);
                if (paired - before < 1 + a.Length / 5000)
                    break;
            }
            Told(stop);
            Unique(i => a[i].Known >= 6 ? (a[i].Exact, 0) : null, i => b[i].Known >= 6 ? (b[i].Exact, 0) : null, "the same code");
            Spread(stop);
            Rest();
            Took = clock.Elapsed;
        }
        static (ulong, ulong)? NameIn(Analysis x, int at) => (x.Exports.GetValueOrDefault(at) ?? x.Debug.GetValueOrDefault(at)) is { } n ? (Of(n), 1) : null;
        static Dictionary<int, int> Index(Print[] p)
        {
            var o = new Dictionary<int, int>(p.Length);
            for (int i = 0; i < p.Length; i++)
                o[p[i].At] = i;
            return o;
        }
        static List<int>[] Callers(Print[] p, Dictionary<int, int> at)
        {
            var o = new List<int>[p.Length];
            for (int i = 0; i < p.Length; i++)
                foreach (var c in p[i].Calls.Distinct())
                    if (at.TryGetValue(c, out var k) && k != i)
                        (o[k] ??= new()).Add(i);
            return o;
        }

        static ulong Mix(ulong h, ulong v) => (h ^ v) * 1099511628211; static ulong Of(string s)
        {
            ulong h = 14695981039346656037;
            foreach (var c in s)
                h = Mix(h, c);
            return h;
        }
        static Print[] Read(Analysis x, CancellationToken stop)
        {
            var o = new Print[x.Starts.Length];
            var img = x.Image;
            long lo = x.Base, hi = x.Base + img.Length;
            Parallel.ForEach(Partitioner.Create(0, Math.Max(1, o.Length)), new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, range =>
            {
                var calls = new List<int>();
                var data = new List<int>();
                var says = new HashSet<ulong>();
                var bag = new List<uint>();
                for (int n = range.Item1; n < Math.Min(range.Item2, o.Length); n++)
                {
                    int at = x.Starts[n], size = Math.Min(x.Ends[n] - at, 0x40000);
                    calls.Clear();
                    data.Clear();
                    says.Clear();
                    bag.Clear();
                    ulong exact = 14695981039346656037, shape = exact, holds = exact;
                    uint last = 0;
                    int lines = 0, known = 0;
                    var d = Decoder.Create(x.Is64 ? 64 : 32, new ByteArrayCodeReader(img, at, Math.Max(0, Math.Min(size, img.Length - at))));
                    d.IP = (ulong)(lo + at);
                    ulong end = d.IP + (ulong)size;
                    bool based = false;
                    while (d.IP < end)
                    {
                        int from = (int)((long)d.IP - lo);
                        d.Decode(out var i);
                        if (i.IsInvalid)
                            break;
                        if (i.Mnemonic is Mnemonic.Int3 or Mnemonic.Nop)
                            continue;
                        lines++;
                        var k = d.GetConstantOffsets(i);
                        int h1 = -1, h2 = -1;
                        long to = 0;
                        bool near = i.IsCallNear || i.IsJmpShortOrNear || i.IsJccShortOrNear;
                        if (near)
                        {
                            to = (long)i.NearBranchTarget;
                            if (k.HasImmediate)
                                h1 = k.ImmediateOffset;
                            if ((i.IsCallNear || i.IsJmpNear && (to < lo + at || to >= lo + at + size)) && to >= lo && to < hi)
                                calls.Add((int)(to - lo));
                        }
                        else
                        {
                            if (k.HasDisplacement && k.DisplacementSize == 4)
                            {
                                long v = Led(x, i, ref based);
                                if (v != 0)
                                {
                                    h1 = k.DisplacementOffset;
                                    to = v;
                                    if (Switched(x, i, v, lo + at, (long)end))
                                        end = (ulong)v;
                                }
                            }
                            if (k.HasImmediate && k.ImmediateSize >= 4)
                            {
                                long v = k.ImmediateSize == 8 ? (long)i.Immediate64 : i.Immediate32;
                                if (v >= lo && v < hi && (!x.Is64 || k.ImmediateSize == 8))
                                {
                                    h2 = k.ImmediateOffset;
                                    to = v;
                                }
                            }
                            if (to != 0)
                            {
                                int r = (int)(to - lo);
                                if (!x.IsCode(r))
                                    data.Add(r);
                                if (Constant(x, i, r) is { } held)
                                    holds = Mix(holds, (ulong)BitConverter.DoubleToInt64Bits(held));
                                if (x.Imports.TryGetValue(r, out var import))
                                    says.Add(Of(import));
                                else if (x.StringAt(to) is { } s && s.Text.Length > 3)
                                    says.Add(Of(s.Text));
                            }
                        }
                        int e1 = h1 < 0 ? -1 : h1 + (near ? i.Length - h1 : 4), e2 = h2 < 0 ? -1 : h2 + k.ImmediateSize;
                        for (int q = 0; q < i.Length; q++)
                        {
                            bool hole = q >= h1 && q < e1 || q >= h2 && q < e2;
                            exact = Mix(exact, hole ? 0x1EEul : img[from + q]);
                            if (!hole)
                                known++;
                        }
                        uint line = (uint)i.Mnemonic;
                        for (int q = 0; q < i.OpCount; q++)
                            line = line * 31 + (uint)i.GetOpKind(q) + 1;
                        if (i.IsJccShortOrNear || i.IsJmpShortOrNear)
                            line = (uint)i.Mnemonic;
                        shape = Mix(shape, line);
                        bag.Add(last * 0x9E3779B1 ^ line);
                        last = line; // short and near jumps are the same jump
                    }
                    bag.Sort();
                    ulong all = 0;
                    if (says.Count > 0)
                    {
                        all = 1469598103934665603;
                        foreach (var s in says.OrderBy(s => s))
                            all = Mix(all, s);
                    }
                    o[n] = new()
                    {
                        At = at,
                        Size = size,
                        Lines = lines,
                        Known = known,
                        Exact = exact,
                        Shape = shape,
                        Says = all,
                        Holds = holds,
                        Calls = calls.ToArray(),
                        Data = data.ToArray(),
                        Bag = bag.ToArray()
                    };
                }
            });
            return o;
        }

        /// <summary>The address in the program a line's memory operand names. 64-bit programs often count from the start of the file, once a line has fetched that.</summary>
        static long Led(Analysis x, in Instruction i, ref bool based)
        {
            long lo = x.Base, hi = lo + x.Image.Length, v = i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : (long)i.MemoryDisplacement64;
            if (i.IsIPRelativeMemoryOperand)
            {
                if (v == lo)
                    based = true;
                return v >= lo && v < hi ? v : 0;
            }
            if (!x.Is64)
                return v >= lo && v < hi ? v : 0;
            return based && v >= 0x1000 && v < x.Image.Length && i.MemoryIndex != Register.None ? lo + v : 0;
        }
        /// <summary>The places a switch jumps to are kept behind the function's code: numbers, not lines.</summary>
        static bool Switched(Analysis x, in Instruction i, long v, long from, long end) => v > (long)i.NextIP && v > from && v < end && i.Mnemonic is Mnemonic.Mov or Mnemonic.Movzx or Mnemonic.Movsxd or Mnemonic.Jmp or Mnemonic.Add && i.MemoryIndex != Register.None;

        /// <summary>How much of two functions is alike, by pairs of lines that follow each other.</summary>
        static double Alike(Print x, Print y)
        {
            if (x.Exact == y.Exact)
                return 1;
            int n = x.Bag.Length + y.Bag.Length;
            if (n == 0)
                return 0;
            int i = 0, k = 0, same = 0;
            while (i < x.Bag.Length && k < y.Bag.Length)
                if (x.Bag[i] == y.Bag[k])
                {
                    same++;
                    i++;
                    k++;
                }
                else if (x.Bag[i] < y.Bag[k])
                    i++;
                else
                    k++;
            return Math.Min(0.999, 2.0 * same / n);
        }

        int paired; /* the shortest functions look like many others */ bool Short(int i) => a[i].Lines <= 7; void Match(int i, int k, string why)
        {
            vague[i] = why == Twin || Short(i) && why != Named && why != Touches && why != Table && !tight;
            ma[i] = k;
            mb[k] = i;
            how[i] = why;
            paired++;
            fresh.Enqueue(i);
        }
        /// <summary>Pairs what only one function on each side has.</summary>
        void Unique(Func<int, (ulong, ulong)?> ka, Func<int, (ulong, ulong)?> kb, string why, double least = 0)
        {
            static Dictionary<(ulong, ulong), int> Once(int[] m, Func<int, (ulong, ulong)?> f)
            {
                var o = new Dictionary<(ulong, ulong), int>();
                for (int i = 0; i < m.Length; i++)
                    if (m[i] < 0 && f(i) is { } key)
                        o[key] = o.ContainsKey(key) ? -1 : i;
                return o;
            }
            var l = Once(ma, ka);
            foreach (var (key, k) in Once(mb, kb))
                if (k >= 0 && l.TryGetValue(key, out var i) && i >= 0 && (least == 0 || Alike(a[i], b[k]) >= least))
                    Match(i, k, why);
        }

        /// <summary>From each new pair to what both call and what calls both.</summary>
        void Spread(CancellationToken stop)
        {
            while (fresh.Count > 0)
            {
                stop.ThrowIfCancellationRequested();
                int i = fresh.Dequeue(), k = ma[i];
                Along(a[i].Calls.Select(c => ia.GetValueOrDefault(c, -1)).Where(x => x >= 0).ToArray(), b[k].Calls.Select(c => ib.GetValueOrDefault(c, -1)).Where(x => x >= 0).ToArray(), "what calls it", 0.55);
                if (ca[i] is { Count: < 200 } l && cb[k] is { Count: < 200 } r)
                {
                    var open = l.Where(x => ma[x] < 0).ToList();
                    var free = r.Where(x => mb[x] < 0).ToList();
                    if (open.Count == 1 && free.Count == 1)
                    {
                        if (Alike(a[open[0]], b[free[0]]) >= 0.6)
                            Match(open[0], free[0], "what it calls");
                    }
                    else if (open.Count > 0 && free.Count > 0)
                        Along(open.ToArray(), free.ToArray(), "what it calls", 0.8);
                }
            }
        }
        /// <summary>Lays two lists of functions side by side, so that as much as possible fits in order, and pairs what stands next to each other.</summary>
        void Along(int[] x, int[] y, string why, double least)
        {
            int s = 0;
            while (s < x.Length && s < y.Length && ma[x[s]] == y[s])
                s++;
            int ex = x.Length, ey = y.Length;
            while (ex > s && ey > s && ma[x[ex - 1]] == y[ey - 1])
            {
                ex--;
                ey--;
            }
            int n = ex - s, m = ey - s;
            if (n == 0 || m == 0 || (long)n * m > 40000)
                return;
            var best = new double[n + 1, m + 1];
            var fit = new double[n, m];
            for (int i = n - 1; i >= 0; i--)
                for (int k = m - 1; k >= 0; k--)
                {
                    int p = x[s + i], q = y[s + k];
                    double f = ma[p] >= 0 || mb[q] >= 0 ? ma[p] == q ? 2 : -1 : Fit(p, q);
                    if (f >= 0 && f < least)
                        f = -1;
                    fit[i, k] = f;
                    best[i, k] = Math.Max(Math.Max(best[i + 1, k], best[i, k + 1]), f < 0 ? 0 : f + best[i + 1, k + 1]);
                }
            for (int i = 0, k = 0; i < n && k < m;)
                if (fit[i, k] >= 0 && best[i, k] == fit[i, k] + best[i + 1, k + 1])
                {
                    int p = x[s + i], q = y[s + k];
                    if (ma[p] < 0 && mb[q] < 0)
                        Match(p, q, why);
                    i++;
                    k++;
                }
                else if (best[i, k] == best[i + 1, k])
                    i++;
                else
                    k++;
        }
        /// <summary>How well two functions fit, their sizes looked at first: most don't.</summary>
        double Fit(int i, int k)
        {
            var x = a[i];
            var y = b[k];
            if (x.Exact == y.Exact)
                return 1;
            int lo = Math.Min(x.Lines, y.Lines), hi = Math.Max(x.Lines, y.Lines);
            if (hi > 8 && lo * 2.2 < hi)
                return 0;
            if (hi <= 4)
                return x.Shape == y.Shape ? 0.9 : 0;
            return Alike(x, y);
        }

        /// <summary>What lies between two pairs that stand in the same order on both sides belongs together too.</summary>
        void Between(CancellationToken stop)
        {
            int i = 0;
            while (i < a.Length)
            {
                if (ma[i] >= 0)
                {
                    i++;
                    continue;
                }
                stop.ThrowIfCancellationRequested();
                int from = i;
                while (i < a.Length && ma[i] < 0)
                    i++;
                int lo = from > 0 ? ma[from - 1] : -1, hi = i < a.Length ? ma[i] : b.Length;
                if (hi <= lo + 1)
                { // the code around moved apart: what follows the one before it, and what comes before the one after it, still fit
                    for (int s = from, k = lo + 1; lo >= 0 && s < i && k < b.Length && mb[k] < 0 && Fit(s, k) >= 0.75; s++, k++)
                        Match(s, k, "what lies around it");
                    for (int s = i - 1, k = hi - 1; hi < b.Length && s >= from && k >= 0 && ma[s] < 0 && mb[k] < 0 && Fit(s, k) >= 0.75; s--, k--)
                        Match(s, k, "what lies around it");
                    continue;
                }
                if (hi - lo - 1 > 4000 || i - from > 4000)
                    continue;
                var y = Enumerable.Range(lo + 1, hi - lo - 1).Where(k => mb[k] < 0).ToArray();
                if (y.Length > 0)
                {
                    tight = i - from == hi - lo - 1 && i - from <= 3 && from > 0 && i < a.Length && !vague[from - 1] && !vague[i];
                    Along(Enumerable.Range(from, i - from).ToArray(), y, "what lies around it", 0.6);
                    tight = false;
                }
            }
        }
        /// <summary>
        /// Paired functions touch the same variables in the same order, which tells where each variable is now. That tells functions apart that differ in nothing else,
        /// and leads to those that are only called through a table.
        /// </summary>
        void Told(CancellationToken stop)
        {
            for (int round = 0; round < 4; round++)
            {
                int before = paired;
                went.Clear();
                moved.Clear();
                for (int i = 0; i < a.Length; i++)
                    if (ma[i] >= 0 && how[i] != Twin && b[ma[i]] is var y && a[i].Data is { Length: > 0 } da && da.Length == y.Data.Length && (a[i].Shape == y.Shape || a[i].Lines > 8 && Alike(a[i], y) > 0.9))
                        for (int k = 0; k < da.Length; k++)
                        {
                            if (!went.TryGetValue(da[k], out var v))
                                went[da[k]] = v = new();
                            v[y.Data[k]] = v.GetValueOrDefault(y.Data[k]) + 1;
                        }
                foreach (var (from, v) in went)
                {
                    var best = v.MaxBy(x => x.Value);
                    if (best.Value * 2 > v.Values.Sum())
                        moved[from] = best.Key;
                }
                marks = moved.Keys.OrderBy(x => x).ToArray();
                stop.ThrowIfCancellationRequested();
                (ulong, ulong)? Key(Print x, bool old)
                {
                    if (x.Data.Length == 0 || x.Known < 4)
                        return null;
                    ulong h = 7;
                    foreach (var d in x.Data)
                        if (!old)
                            h = Mix(h, (ulong)d);
                        else if (moved.TryGetValue(d, out var to))
                            h = Mix(h, (ulong)to);
                        else
                            return null;
                    return (x.Exact, h);
                }
                Unique(i => Key(a[i], true), i => Key(b[i], false), Touches);
                for (int i = 0; i < a.Length; i++)
                    if (ma[i] < 0)
                        foreach (var (at, kind) in Then.RefsTo(Then.Base + a[i].At))
                            if (kind == RefKind.Data && Where((int)(at - Then.Base), 0x600) is var to and > 0 && to + (Now.Is64 ? 8 : 4) <= Now.Image.Length && ib.TryGetValue((int)((Now.Is64 ? BitConverter.ToInt64(Now.Image, to) : BitConverter.ToUInt32(Now.Image, to)) - Now.Base), out var k) && mb[k] < 0 && Fit(i, k) >= 0.6)
                            {
                                Match(i, k, Table);
                                break;
                            }
                Spread(stop);
                if (paired == before)
                    break;
            }
        }
        /// <summary>Where a variable is now: known itself, or by the one before it if that is near.</summary>
        internal int Where(int at, int near)
        {
            int i = Array.BinarySearch(marks, at);
            if (i >= 0)
                return moved[marks[i]];
            i = ~i - 1;
            return i >= 0 && at - marks[i] <= near ? moved[marks[i]] + at - marks[i] : -1;
        }
        /// <summary>Among what is left, the one that is most alike by far. Rare pairs of lines lead to the few worth a look.</summary>
        void Nearest(CancellationToken stop)
        {
            var rare = new Dictionary<uint, List<int>>();
            for (int k = 0; k < b.Length; k++)
                if (mb[k] < 0 && b[k].Lines >= 16)
                    foreach (var g in b[k].Bag.Distinct())
                    {
                        if (!rare.TryGetValue(g, out var l))
                            rare[g] = l = new();
                        if (l.Count <= 40)
                            l.Add(k);
                    }
            var found = new (int k, double alike)[a.Length];
            Parallel.For(0, a.Length, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, i =>
            {
                found[i].k = -1;
                if (ma[i] >= 0 || a[i].Lines < 16)
                    return;
                var votes = new Dictionary<int, int>();
                foreach (var g in a[i].Bag.Distinct())
                    if (rare.TryGetValue(g, out var l) && l.Count <= 40)
                        foreach (var k in l)
                            votes[k] = votes.GetValueOrDefault(k) + 1;
                double first = 0, second = 0;
                int at = -1;
                foreach (var k in votes.OrderByDescending(v => v.Value).Take(12).Select(v => v.Key))
                {
                    double f = Fit(i, k) + (a[i].Says != 0 && a[i].Says == b[k].Says ? 0.2 : 0);
                    if (f > first)
                    {
                        second = first;
                        first = f;
                        at = k;
                    }
                    else if (f > second)
                        second = f;
                }
                if (first >= 0.55 && first - second >= 0.12)
                    found[i] = (at, first);
            });
            foreach (var g in Enumerable.Range(0, a.Length).Where(i => found[i].k >= 0).GroupBy(i => found[i].k))
            {
                var l = g.OrderByDescending(i => found[i].alike).Take(2).ToList();
                if (mb[g.Key] < 0 && (l.Count == 1 || found[l[0]].alike - found[l[1]].alike >= 0.1))
                    Match(l[0], g.Key, "nothing else is as much alike");
            }
            Spread(stop);
        }
        const string Twin = "one of several alike", Named = "its name", Touches = "the variables it uses", Table = "the table it is in"; bool tight;
        /// <summary>Copies of the same code can't be told apart, and needn't be: they are given to each other in order. What is left is new or gone.</summary>
        void Rest()
        {
            var left = new Dictionary<ulong, Queue<int>>();
            for (int k = 0; k < b.Length; k++)
                if (mb[k] < 0)
                {
                    if (!left.TryGetValue(b[k].Exact, out var q))
                        left[b[k].Exact] = q = new();
                    q.Enqueue(k);
                }
            for (int i = 0; i < a.Length; i++)
                if (ma[i] < 0 && left.TryGetValue(a[i].Exact, out var q) && q.TryDequeue(out var k))
                    Match(i, k, Twin);
            fresh.Clear();
            for (int i = 0; i < a.Length; i++)
            {
                var p = new Pair { Then = a[i].At, Now = ma[i] < 0 ? -1 : b[ma[i]].At, How = how[i], Sure = !vague[i] };
                if (ma[i] < 0)
                    p.Is = State.Gone;
                else
                {
                    p.Alike = Alike(a[i], b[ma[i]]);
                    if (p.Alike == 1 && (a[i].Says != b[ma[i]].Says || a[i].Holds != b[ma[i]].Holds))
                        p.Alike = 0.999;
                    p.Is = p.Alike == 1 ? State.Same : State.Changed;
                    now[p.Now] = p;
                }
                then[p.Then] = p;
                All.Add(p);
            }
            for (int k = 0; k < b.Length; k++)
                if (mb[k] < 0)
                {
                    var p = new Pair { Now = b[k].At, Is = State.New };
                    now[p.Now] = p;
                    All.Add(p);
                }
            // code that only stands elsewhere, with longer or shorter jumps, didn't change
            Parallel.ForEach(All.Where(p => p.Is == State.Changed), p => { if (Math.Max(a[ia[p.Then]].Lines, b[ib[p.Now]].Lines) > 6000) { p.Lines = -1; return; } p.Lines = Side(p).Count(l => !l.Same); if (p.Lines == 0) { p.Is = State.Same; p.Alike = 1; } });
        }

        // ---- line by line ----

        /// <summary>One line of a function then and now; a side is missing where a line came or went.</summary>
        public sealed class Row
        {
            public Instruction Then, Now; public bool Old, New, Same;
        }
        static List<Instruction> Decode(Analysis x, int at)
        {
            var o = new List<Instruction>();
            var (from, end) = x.Function(x.Base + at);
            if (from == 0)
                return o;
            int size = (int)Math.Min(end - from, 0x40000);
            var d = Decoder.Create(x.Is64 ? 64 : 32, new ByteArrayCodeReader(x.Image, at, size));
            d.IP = (ulong)from;
            bool based = false;
            while (d.IP < (ulong)end)
            {
                d.Decode(out var i);
                if (i.IsInvalid)
                    break;
                if (Led(x, i, ref based) is var v && v != 0 && Switched(x, i, v, from, end))
                    end = v;
                if (i.Mnemonic is not (Mnemonic.Int3 or Mnemonic.Nop))
                    o.Add(i);
            }
            return o;
        }
        /// <summary>A place the running game may have written to: what is there says nothing about the version.</summary>
        static bool Written(Analysis x, int r)
        {
            foreach (var s in x.Sections)
                if (r >= s.at && r < s.at + s.size)
                    return s.write;
            return false;
        }
        /// <summary>A decimal number kept beside the code, which a line loads or counts with.</summary>
        internal static double? Constant(Analysis x, in Instruction i, int r)
        {
            if (i.MemorySize is not (MemorySize.Float32 or MemorySize.Float64) || r < 0 || r + 8 > x.Image.Length)
                return null;
            if (Written(x, r))
                return null;
            return i.MemorySize == MemorySize.Float32 ? BitConverter.ToSingle(x.Image, r) : BitConverter.ToDouble(x.Image, r);
        }
        /// <summary>What a line does, whatever addresses are in it: the same for both versions when nothing changed.</summary>
        ulong Meaning(Analysis x, in Instruction i, bool old, long from, long end, ref bool based)
        {
            ulong h = Mix(14695981039346656037, (ulong)i.Mnemonic);
            long lo = x.Base, hi = x.Base + x.Image.Length;
            if (i.IsCallNear || i.IsJmpShortOrNear || i.IsJccShortOrNear)
            {
                long to = (long)i.NearBranchTarget;
                return to >= from && to < end ? Mix(h, 1) : Mix(h, !old ? to >= lo && to < hi && mb.Length > 0 && ib.TryGetValue((int)(to - lo), out var k) && mb[k] >= 0 ? (ulong)k + 10 : 2 : to >= lo && to < hi && ia.TryGetValue((int)(to - lo), out var j) && ma[j] >= 0 ? (ulong)ma[j] + 10 : 2);
            }
            ulong Address(long v, in Instruction l)
            {
                int r = (int)(v - lo);
                if (Constant(x, l, r) is { } c)
                    return (ulong)BitConverter.DoubleToInt64Bits(c);
                if (x.Imports.TryGetValue(r, out var import))
                    return Of(import);
                if (!Written(x, r) && x.StringAt(v) is { } s)
                    return Of(s.Text);
                if (x.IsCode(r))
                    return 3;
                return old ? moved.TryGetValue(r, out var to) ? (ulong)to : 4 : arrived.Contains(r) ? (ulong)r : 4;
            }
            for (int q = 0; q < i.OpCount; q++)
            {
                var kind = i.GetOpKind(q);
                if (kind == OpKind.Register)
                    h = Mix(h, (ulong)i.GetOpRegister(q) + 100);
                else if (kind == OpKind.Memory)
                {
                    h = Mix(Mix(Mix(h, (ulong)i.MemoryBase), (ulong)i.MemoryIndex + 1000), (ulong)i.MemoryIndexScale);
                    long v = Led(x, i, ref based);
                    h = Mix(h, v > lo + 0x1000 ? Address(v, i) : v != 0 || i.IsIPRelativeMemoryOperand ? 5 : i.MemoryDisplacement64);
                }
                else if (!Fixed(kind))
                    h = Mix(h, (ulong)kind);
                else
                {
                    long v = (long)i.GetImmediate(q);
                    h = Mix(h, v < lo || v >= hi || kind is not (OpKind.Immediate32 or OpKind.Immediate64) ? (ulong)v : v < lo + 0x1000 ? 5 : Address(v, i));
                }
            }
            return h;
        }
        /// <summary>A line that hands on the name of a source file.</summary>
        static bool Names(Analysis x, in Instruction i)
        {
            long at = i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : i.OpCount > 0 && i.GetOpKind(i.OpCount - 1) is OpKind.Immediate32 or OpKind.Immediate64 ? (long)i.GetImmediate(i.OpCount - 1) : 0;
            return at != 0 && x.StringAt(at)?.Text is { } s && (s.EndsWith(".c") || s.EndsWith(".cpp") || s.EndsWith(".h") || s.EndsWith(".cc") || s.EndsWith(".inl") || s.EndsWith(".hpp"));
        }
        /// <summary>A line that names data by its distance from the start of the file, fetched somewhere else: it stayed when only that distance is another.</summary>
        bool Led(Row r)
        {
            long a = (long)r.Then.MemoryDisplacement64, b = (long)r.Now.MemoryDisplacement64;
            return Then.Is64 && r.Then.Mnemonic == r.Now.Mnemonic && !r.Then.IsIPRelativeMemoryOperand && !r.Now.IsIPRelativeMemoryOperand && a >= 0x10000 && b >= 0x10000 && a < Then.Image.Length && b < Now.Image.Length && r.Then.MemoryBase == r.Now.MemoryBase && r.Then.MemoryIndex == r.Now.MemoryIndex && r.Then.Op0Kind == r.Now.Op0Kind && r.Then.Op0Register == r.Now.Op0Register && !Then.IsCode((int)a) && (!moved.TryGetValue((int)a, out var to) || to == b);
        }
        static bool Fixed(OpKind k) => k is >= OpKind.Immediate8 and <= OpKind.Immediate32to64;
        HashSet<int> arrived_; HashSet<int> arrived
        {
            get
            {
                lock (moved)
                    return arrived_ ??= moved.Values.ToHashSet();
            }
        }

        /// <summary>Which line of one stands beside which of the other; -1 where a line came or went. Lines that stayed are found first, those of a kind between them are the same line with something else in it.</summary>
        internal static List<(int, int)> Align(ulong[] tx, ulong[] ty, Func<int, int, bool> kind)
        {
            int s = 0, ex = tx.Length, ey = ty.Length;
            var o = new List<(int, int)>(Math.Max(ex, ey));
            while (s < ex && s < ey && tx[s] == ty[s])
            {
                o.Add((s, s));
                s++;
            }
            int tail = 0;
            while (ex > s && ey > s && tx[ex - 1] == ty[ey - 1])
            {
                ex--;
                ey--;
                tail++;
            }
            int n = ex - s, m = ey - s;
            void Gap(int i, int i2, int k, int k2)
            {
                if (i2 - i == k2 - k)
                {
                    while (i < i2)
                        o.Add((i++, k++));
                    return;
                } while (i < i2 || k < k2)
                {
                    if (i < i2 && k < k2 && kind(i, k))
                        o.Add((i++, k++));
                    else if (i < i2 && (k >= k2 || i2 - i >= k2 - k))
                        o.Add((i++, -1));
                    else
                        o.Add((-1, k++));
                }
            }
            if ((long)n * m > 9_000_000)
                Gap(s, ex, s, ey); // shortcut: two very long stretches that differ are laid side by side without looking for what stayed in between
            else if (n > 0 || m > 0)
            {
                var best = new int[(n + 1) * (m + 1)];
                int w = m + 1;
                for (int i = n - 1; i >= 0; i--)
                    for (int k = m - 1; k >= 0; k--)
                        best[i * w + k] = tx[s + i] == ty[s + k] ? best[(i + 1) * w + k + 1] + 1 : Math.Max(best[(i + 1) * w + k], best[i * w + k + 1]);
                int gi = 0, gk = 0, a = 0, b = 0;
                while (a < n && b < m)
                    if (tx[s + a] == ty[s + b] && best[a * w + b] == best[(a + 1) * w + b + 1] + 1)
                    {
                        Gap(s + gi, s + a, s + gk, s + b);
                        o.Add((s + a, s + b));
                        a++;
                        b++;
                        gi = a;
                        gk = b;
                    }
                    else if (best[(a + 1) * w + b] >= best[a * w + b + 1])
                        a++;
                    else
                        b++;
                Gap(s + gi, ex, s + gk, ey);
            }
            for (int i = 0; i < tail; i++)
                o.Add((ex + i, ey + i));
            return o;
        }
        /// <summary>The older file itself, for reading its functions as pseudocode.</summary>
        public Proc Past; /// <summary>Two texts of a function's pseudocode, line beside line. Variables may have other numbers: they alone make no difference.</summary>
        public static List<(int then, int now, bool same)> Side(List<Pseudo.Line> a, List<Pseudo.Line> b)
        {
            static ulong Key(Pseudo.Line l) => Of(System.Text.RegularExpressions.Regex.Replace(l.ToString(), @"\b(local_[0-9A-F]+|v\d+|loc_[0-9A-F]+)\b", "v"));
            static string First(Pseudo.Line l) => l.T.Count == 0 ? "" : l.T[0].T;
            var x = a.Select(Key).ToArray();
            var y = b.Select(Key).ToArray();
            return Align(x, y, (i, k) => First(a[i]) == First(b[k])).Select(p => (p.Item1, p.Item2, p.Item1 >= 0 && p.Item2 >= 0 && x[p.Item1] == y[p.Item2])).ToList();
        }
        /// <summary>Both versions of a function next to each other, line by line.</summary>
        public List<Row> Side(Pair p)
        {
            var x = p.Then < 0 ? new() : Decode(Then, p.Then);
            var y = p.Now < 0 ? new() : Decode(Now, p.Now);
            var (xf, xe) = p.Then < 0 ? (0, 0) : Then.Function(Then.Base + p.Then);
            var (yf, ye) = p.Now < 0 ? (0, 0) : Now.Function(Now.Base + p.Now);
            bool bx = false, by = false;
            var tx = x.Select(i => Meaning(Then, i, true, xf, xe, ref bx)).ToArray();
            var ty = y.Select(i => Meaning(Now, i, false, yf, ye, ref by)).ToArray();
            var o = new List<Row>(Math.Max(x.Count, y.Count));
            foreach (var (i, k) in Align(tx, ty, (i, k) => x[i].Mnemonic == y[k].Mnemonic))
                o.Add(i < 0 ? new()
                {
                    Now = y[k],
                    New = true
                } : k < 0 ? new()
                {
                    Then = x[i],
                    Old = true
                } : new()
                {
                    Then = x[i],
                    Now = y[k],
                    Old = true,
                    New = true,
                    Same = tx[i] == ty[k]
                });
            // a check that fails tells the file and line of the source: when only the line's number is another, nothing changed
            for (int i = 0; i < o.Count; i++)
                if (!o[i].Same && o[i].Old && o[i].New)
                    if (Led(o[i]))
                        o[i].Same = true;
                    else if (o[i].Then.Mnemonic == Mnemonic.Mov && o[i].Then.OpCount == 2 && Fixed(o[i].Then.Op1Kind) && Fixed(o[i].Now.Op1Kind) && o[i].Then.Op0Kind == o[i].Now.Op0Kind && Math.Abs((long)o[i].Then.GetImmediate(1)) < 100000 && Enumerable.Range(Math.Max(0, i - 7), Math.Min(o.Count, i + 8) - Math.Max(0, i - 7)).Any(k => o[k].Old && Names(Then, o[k].Then)))
                        o[i].Same = true;
            return o;
        }
        /// <summary>What changed, in a few words: numbers that became others say the most.</summary>
        public string What(Pair p)
        {
            if (p.Is == State.New)
                return "wasn't there";
            if (p.Is == State.Gone)
                return "isn't there any more";
            if (p.Is == State.Same)
                return "";
            if (p.Lines < 0)
                return "too long to go through";
            var l = Side(p);
            bool framed = !Then.Is64 || l.Any(r => r.Old && r.Then.OpCount == 2 && r.Then.Op0Kind == OpKind.Register && r.Then.Op0Register == Register.RBP && (r.Then.MemoryBase == Register.RSP || r.Then.Op1Kind == OpKind.Register && r.Then.Op1Register == Register.RSP));
            l.RemoveAll(r => r.Same);
            var o = new List<string>();
            foreach (var r in l.Where(r => r.Old && r.New))
                if (Numbers(r, l.Count < 7, framed) is { } n && !o.Contains(n))
                    o.Add(n);
            int came = l.Count(r => !r.Old), went = l.Count(r => !r.New), other = l.Count - came - went;
            var s = string.Join(", ", new[] { came > 0 ? $"{came} line{(came == 1 ? "" : "s")} more" : null, went > 0 ? $"{went} fewer" : null, other > 0 && o.Count == 0 ? other == 1 ? "1 line differs" : $"{other} lines differ" : null }.Where(t => t != null));
            return string.Join(", ", o.Take(4)) + (o.Count > 4 ? ", \u2026" : "") + (o.Count > 0 && s != "" ? "; " : "") + s;
        }
        string Numbers(Row r, bool words, bool framed)
        {
            static string Say(double v) => v.ToString(Math.Abs(v) is > 0 and < 0.001 or >= 1e7 ? "0.###e0" : "0.####", System.Globalization.CultureInfo.InvariantCulture);
            double? Held(Analysis x, Instruction i) => i.IsIPRelativeMemoryOperand || !x.Is64 && i.MemoryDisplacement64 != 0 ? Constant(x, i, (int)((long)(i.IsIPRelativeMemoryOperand ? i.IPRelativeMemoryAddress : i.MemoryDisplacement64) - x.Base)) : null;
            if (Held(Then, r.Then) is { } u && Held(Now, r.Now) is { } v && u != v)
                return $"{Say(u)} \u2192 {Say(v)}";
            if (r.Then.IsCallNear && r.Now.IsCallNear)
                return words ? "calls another function" : null;
            if (r.Then.Mnemonic != r.Now.Mnemonic)
            {
                if (!words)
                    return null;
                static string Do(Instruction i)
                {
                    var n = i.Mnemonic.ToString().ToLowerInvariant();
                    for (int q = 0; q < i.OpCount; q++)
                        if (Fixed(i.GetOpKind(q)))
                            return $"{n} {(long)i.GetImmediate(q)}";
                    return n;
                }
                return $"{Do(r.Then)} \u2192 {Do(r.Now)}";
            }
            if (r.Then.OpCount != r.Now.OpCount || r.Then.IsCallNear || r.Then.IsJccShortOrNear || r.Then.IsJmpShortOrNear)
                return null;
            static string Hex(long n) => n is > -10 and < 10 ? n.ToString() : n < 0 ? "-0x" + (-n).ToString("X") : "0x" + n.ToString("X");
            for (int q = 0; q < r.Then.OpCount; q++)
                if (r.Then.GetOpKind(q) == r.Now.GetOpKind(q))
                    switch (r.Then.GetOpKind(q))
                    {
                        case OpKind.Register:
                            break;
                        case OpKind.Memory:
                            if (!r.Then.IsIPRelativeMemoryOperand && r.Then.MemoryBase is not (Register.RSP or Register.ESP or Register.None) && !(framed && r.Then.MemoryBase is Register.RBP or Register.EBP) && r.Then.MemoryDisplacement64 != r.Now.MemoryDisplacement64)
                                return $"field +{r.Then.MemoryDisplacement64:X} \u2192 +{r.Now.MemoryDisplacement64:X}";
                            break;
                        default:
                            if (!Fixed(r.Then.GetOpKind(q)))
                                break;
                            long a = (long)r.Then.GetImmediate(q), b = (long)r.Now.GetImmediate(q);
                            if (a != b && !(r.Then.Op0Kind == OpKind.Register && r.Then.Op0Register is Register.RSP or Register.ESP))
                            {
                                float fa = BitConverter.Int32BitsToSingle((int)a), fb = BitConverter.Int32BitsToSingle((int)b);
                                return Real(a, fa) && Real(b, fb) ? $"{Say(fa)} \u2192 {Say(fb)}" : Math.Abs(a) < 100000 && Math.Abs(b) < 100000 ? $"{a} \u2192 {b}" : $"{Hex(a)} \u2192 {Hex(b)}";
                            }
                            break;
                    }
            return null;
            static bool Real(long v, float f) => v is > 0x3000_0000 and < 0x4F00_0000 && Math.Abs(f) is > 0.0001f and < 1e6f && f.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture).Length < 7;
        }
        /// <summary>Where something of the old version is now: a function, a line in one, or a variable. 0 when that isn't known.</summary>
        public long Place(long at)
        {
            int r = (int)(at - Then.Base);
            if (!Then.IsCode(r))
                return Where(r, 0) is var d and > 0 ? Now.Base + d : 0;
            var (f, _) = Then.Function(at);
            if (f == 0 || OfThen(f) is not { Now: >= 0, Sure: true } p)
                return 0;
            if (f == at)
                return Now.Base + p.Now;
            foreach (var l in Side(p))
                if (l.Old && (long)l.Then.IP == at)
                    return l.New ? (long)l.Now.IP : 0;
            return 0;
        }
    }
}
