using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    public sealed partial class Analysis
    {
        // ---- who calls whom ----

        long[] down, up; readonly object callsLock = new();
        /// <summary>The function an address belongs to, also from a part the compiler moved away. 0 when there is none.</summary>
        public long Home(long at)
        {
            var f = Function(at).start;
            return f == 0 ? 0 : Owner(f) is var o && o != 0 ? o : f;
        }
        /// <summary>Pairs of functions, sorted from both sides. A jump to the start of another function is a call too: compilers write the last call that way.</summary>
        void Index()
        {
            lock (callsLock)
            {
                if (down != null)
                    return;
                var d = new HashSet<long>();
                for (int i = 0; i < to.Length; i++)
                {
                    var k = (RefKind)kind[i];
                    if (k is not (RefKind.Call or RefKind.Jump))
                        continue;
                    int t = to[i];
                    bool import = Imports.ContainsKey(t);
                    if (!import && Array.BinarySearch(Starts, t) < 0)
                        continue;
                    long f = Home(Base + from[i]);
                    if (f == 0)
                        continue;
                    int s = (int)(f - Base);
                    if (k == RefKind.Jump && !import && s == t)
                        continue;
                    d.Add((long)s << 32 | (uint)t);
                }
                var a = d.ToArray();
                Array.Sort(a);
                var b = a.Select(x => x << 32 | (long)(ulong)x >> 32).ToArray();
                Array.Sort(b);
                up = b;
                down = a;
            }
        }
        List<long> Beside(bool callers, long at)
        {
            Index();
            var l = callers ? up : down;
            var o = new List<long>();
            if (!Holds(at))
                return o;
            long key = (at - Base) << 32;
            int i = Array.BinarySearch(l, key);
            if (i < 0)
                i = ~i;
            for (; i < l.Length && l[i] >> 32 == at - Base; i++)
                o.Add(Base + (uint)l[i]);
            return o;
        }
        /// <summary>The functions (and imports) a function calls by name. Calls through pointers can't be known without running it.</summary>
        public List<long> CallsFrom(long start) => Beside(false, start);
        public List<long> CallersOf(long start) => Beside(true, start);

        /// <summary>The shortest ways of calls from one function to another, as steps. Empty when there is none.</summary>
        public List<(long from, long to)> Ways(long a, long b, int most = 12)
        {
            var o = new HashSet<(long, long)>();
            if (a == b)
                return new();
            var far = new Dictionary<long, int> { [a] = 0 };
            var next = new List<long> { a };
            while (next.Count > 0 && !far.ContainsKey(b))
            {
                var l = new List<long>();
                foreach (var f in next)
                    foreach (var t in CallsFrom(f))
                        if (far.TryAdd(t, far[f] + 1))
                            l.Add(t);
                next = l;
            }
            if (!far.ContainsKey(b))
                return new();
            int found = 0;
            void Back(long t, List<(long, long)> way)
            {
                if (found >= most)
                    return;
                if (t == a)
                {
                    found++;
                    o.UnionWith(way);
                    return;
                }
                foreach (var f in CallersOf(t))
                    if (far.TryGetValue(f, out var n) && n == far[t] - 1)
                    {
                        way.Add((f, t));
                        Back(f, way);
                        way.RemoveAt(way.Count - 1);
                    }
            }
            Back(b, new());
            return o.OrderBy(x => far[x.Item1]).ThenBy(x => x.Item1).ToList();
        }

        public sealed class Circle
        {
            public List<long> Nodes = new(); public HashSet<(long from, long to)> Calls = new(); /// <summary>How many more a function has on each side than are shown.</summary>
            public Dictionary<(long at, bool callers), int> More = new();
        }
        /// <summary>A function with its callers and what it calls, so many steps deep. Of a function with very many, its own named ones come first and other libraries last.</summary>
        public Circle Around(long at, int callers, int calls, int each, bool imports, Func<long, bool> named, ICollection<(long, bool)> open = null)
        {
            var c = new Circle();
            var seen = new HashSet<long> { at };
            c.Nodes.Add(at);
            foreach (var (side, deep) in new[] { (true, callers), (false, calls) })
            {
                var next = new List<long> { at };
                for (int n = 0; n < deep; n++)
                {
                    var l = new List<long>();
                    foreach (var f in next)
                    {
                        var all = Beside(side, f).Where(x => imports || !Imports.ContainsKey((int)(x - Base)) && !IsLibrary(x)).ToList();
                        int most = open?.Contains((f, side)) == true ? 200 : each;
                        var some = all.Count <= most ? all : all.OrderBy(x => seen.Contains(x) ? 0 : Imports.ContainsKey((int)(x - Base)) || IsLibrary(x) ? 3 : named(x) ? 1 : 2).Take(most).ToList();
                        if (all.Count > some.Count)
                            c.More[(f, side)] = all.Count - some.Count;
                        foreach (var x in some)
                        {
                            c.Calls.Add(side ? (x, f) : (f, x));
                            if (seen.Add(x))
                            {
                                c.Nodes.Add(x);
                                l.Add(x);
                            }
                        }
                    }
                    next = l;
                }
            }
            return c;
        }
    }
}
