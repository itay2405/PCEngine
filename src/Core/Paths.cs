using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// Finds paths that lead from a game's static data to an address. Works backwards: one pass over memory per step finds
    /// every pointer aimed at (or a little before) something already reached, so it needs no map of all pointers.
    /// </summary>
    public static class Paths
    {
        struct Node
        {
            public long At; public int First; public Module Static;
        }
        struct Edge
        {
            public int Next, Off, More;
        }

        public static List<Address> Find(Proc p, long target, int depth = 5, int reach = 0x800, int max = 5000, IProgress<string> progress = null, CancellationToken stop = default)
        {
            var map = p.Map().Where(r => r.Writable).ToList();
            int ptr = p.PtrSize;
            const int Chunk = 1 << 20, Near = 4;
            // every place that holds a pointer is one node, with all the ways that lead on from it: neighbours in memory make short cuts that must not hide the real, longer path
            var nodes = new List<Node> { new Node { At = target, First = -1 } };
            var edges = new List<Edge>();
            var known = new Dictionary<long, int> { [target] = 0 };
            var roots = new List<int>();
            var jobs = new List<(long at, int len, Module m)>();
            foreach (var r in map)
                for (long o = 0; o < r.Size; o += Chunk)
                    jobs.Add((r.Base + o, (int)Math.Min(Chunk, r.Size - o), r.Module));
            var next = new List<int> { 0 };
            for (int level = 1; level <= depth && next.Count > 0; level++)
            {
                progress?.Report($"Step {level} of {depth}: {roots.Count:N0} places in the game's files lead there so far");
                var front = next.OrderBy(i => nodes[i].At).ToArray();
                var at = front.Select(i => nodes[i].At).ToArray();
                next = new();
                bool last = level == depth;
                var pages = new ulong[1 << 18]; // 16M bits: does any wanted range touch this page?
                foreach (var a in at)
                    for (long q = (a - reach) >> 12; q <= a >> 12; q++)
                        pages[(q & 0xFFFFFF) >> 6] |= 1UL << (int)(q & 63);
                var hits = new List<(long at, int node, int off, Module m)>();
                long lo = at[0] - reach, hi = at[^1];
                Parallel.ForEach(jobs, new ParallelOptions { CancellationToken = stop }, () => (new byte[Chunk], new List<(long, int, int, Module)>()), (j, _, s) =>
                {
                    int n = p.ReadSome(j.at, s.Item1, j.len);
                    void Try(long v, int i)
                    {
                        if (v < lo || v > hi || (pages[(v >> 12 & 0xFFFFFF) >> 6] >> (int)(v >> 12 & 63) & 1) == 0)
                            return;
                        int k = Array.BinarySearch(at, v);
                        if (k < 0)
                            k = ~k;
                        if (last && j.m == null && !known.ContainsKey(j.at + i))
                            return; // nothing is looked for behind it any more
                        for (int e = k + Near; k < e && k < at.Length && at[k] - v <= reach; k++)
                            s.Item2.Add((j.at + i, front[k], (int)(at[k] - v), j.m));
                    }
                    if (ptr == 8)
                    {
                        var d = MemoryMarshal.Cast<byte, long>(s.Item1.AsSpan(0, n));
                        for (int i = 0; i < d.Length; i++)
                            Try(d[i], i * 8);
                    }
                    else
                    {
                        var d = MemoryMarshal.Cast<byte, uint>(s.Item1.AsSpan(0, n));
                        for (int i = 0; i < d.Length; i++)
                            Try(d[i], i * 4);
                    }
                    return s;
                }, s => { lock (hits) hits.AddRange(s.Item2); });
                foreach (var h in hits.OrderBy(h => h.off).ThenBy(h => h.at))
                {
                    if (!known.TryGetValue(h.at, out int id))
                    {
                        if (nodes.Count >= 400_000 && h.m == null)
                            continue;
                        known[h.at] = id = nodes.Count;
                        nodes.Add(new Node { At = h.at, First = -1, Static = h.m });
                        if (h.m != null)
                            roots.Add(id);
                        else
                            next.Add(id);
                    }
                    if (id == 0)
                        continue;
                    var n = nodes[id];
                    edges.Add(new Edge { Next = h.node, Off = h.off, More = n.First });
                    n.First = edges.Count - 1;
                    nodes[id] = n;
                }
            }
            progress?.Report($"Sorting the ways from {roots.Count:N0} places");
            return Best(p, nodes, edges, roots, depth, max, stop);
        }

        /// <summary>The best paths of all there are, best first. Few, small steps from the game's own module are what a programmer would have written.</summary>
        static List<Address> Best(Proc p, List<Node> nodes, List<Edge> edges, List<int> roots, int depth, int max, CancellationToken stop)
        {
            const int Step = 0x30;
            const long Never = long.MaxValue / 4;
            var main = p.Main?.Name;
            var found = new List<Address>();
            if (p.Address(nodes[0].At) is { } own)
                found.Add(own);
            // what the rest costs at least, from each node with so many steps left: with that known, the search below never walks into a dead end
            var rest = new long[depth + 1][];
            for (int k = 0; k <= depth; k++)
            {
                rest[k] = new long[nodes.Count];
                Array.Fill(rest[k], Never);
                rest[k][0] = 0;
                if (k > 0)
                    for (int i = 1; i < nodes.Count; i++)
                        for (int e = nodes[i].First; e >= 0; e = edges[e].More)
                            rest[k][i] = Math.Min(rest[k][i], Step + edges[e].Off + rest[k - 1][edges[e].Next]);
            }
            var open = new PriorityQueue<(int node, long cost, int[] ids, int[] steps), long>();
            foreach (var r in roots)
                if (rest[depth][r] < Never)
                {
                    long c = nodes[r].Static.Name == main ? 0 : 0x400;
                    open.Enqueue((r, c, new[] { r }, Array.Empty<int>()), c + rest[depth][r]);
                }
            var each = new Dictionary<int, int>(); /* paths from one place: a few of its best leave room for others */
            while (found.Count < max && open.TryDequeue(out var o, out _))
            {
                stop.ThrowIfCancellationRequested();
                if (each.GetValueOrDefault(o.ids[0]) >= 8)
                    continue;
                if (o.node == 0)
                {
                    each[o.ids[0]] = each.GetValueOrDefault(o.ids[0]) + 1;
                    var r = nodes[o.ids[0]];
                    found.Add(new Address { Module = r.Static.Name, Offset = r.At - r.Static.Base, Steps = o.steps });
                    continue;
                }
                int left = depth - o.steps.Length - 1;
                if (left < 0)
                    continue;
                for (int e = nodes[o.node].First; e >= 0; e = edges[e].More)
                {
                    var d = edges[e];
                    if (rest[left][d.Next] >= Never || o.ids.Contains(d.Next))
                        continue;
                    long c = o.cost + Step + d.Off;
                    open.Enqueue((d.Next, c, o.ids.Append(d.Next).ToArray(), o.steps.Append(d.Off).ToArray()), c + rest[left][d.Next]);
                }
            }
            return found;
        }

        static Address Address(this Proc p, long at)
        {
            var a = PCEngine.Address.Of(p, at);
            return a.Stable ? a : null;
        }

        /// <summary>The paths that lead to the right place in this run too.</summary>
        public static List<Address> Keep(Proc p, IEnumerable<Address> paths, long target) => paths.Where(a => a.Resolve(p) == target).ToList();
    }
}
