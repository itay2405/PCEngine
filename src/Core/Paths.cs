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
        struct Node { public long At; public int Next, Offset; }

        public static List<Address> Find(Proc p, long target, int depth = 5, int reach = 0x800, int max = 2000, IProgress<string> progress = null, CancellationToken stop = default)
        {
            var map = p.Map().Where(r => r.Writable).ToList(); int ptr = p.PtrSize; const int Chunk = 1 << 20;
            var nodes = new List<Node> { new Node { At = target, Next = -1 } }; var seen = new HashSet<long> { target }; var found = new List<Address>();
            var own = p.Address(target); if (own != null) found.Add(own);
            var jobs = new List<(long at, int len, Module m)>(); foreach (var r in map) for (long o = 0; o < r.Size; o += Chunk) jobs.Add((r.Base + o, (int)Math.Min(Chunk, r.Size - o), r.Module));
            int from = 0;
            for (int level = 1; level <= depth && from < nodes.Count && found.Count < max; level++)
            {
                progress?.Report($"Step {level} of {depth}: {found.Count:N0} paths so far");
                var front = Enumerable.Range(from, nodes.Count - from).OrderBy(i => nodes[i].At).ToArray(); var at = front.Select(i => nodes[i].At).ToArray(); from = nodes.Count;
                var pages = new ulong[1 << 18]; // 16M bits: does any wanted range touch this page?
                foreach (var a in at) for (long q = (a - reach) >> 12; q <= a >> 12; q++) pages[(q & 0xFFFFFF) >> 6] |= 1UL << (int)(q & 63);
                var hits = new List<(long at, int node, int off, Module m)>(); long lo = at[0] - reach, hi = at[^1];
                Parallel.ForEach(jobs, new ParallelOptions { CancellationToken = stop }, () => (new byte[Chunk], new List<(long, int, int, Module)>()), (j, _, s) =>
                {
                    int n = p.ReadSome(j.at, s.Item1, j.len);
                    void Try(long v, int i)
                    {
                        if (v < lo || v > hi || (pages[(v >> 12 & 0xFFFFFF) >> 6] >> (int)(v >> 12 & 63) & 1) == 0) return;
                        int k = Array.BinarySearch(at, v); if (k < 0) k = ~k;
                        if (k < at.Length && at[k] - v <= reach) s.Item2.Add((j.at + i, front[k], (int)(at[k] - v), j.m));
                    }
                    if (ptr == 8) { var d = MemoryMarshal.Cast<byte, long>(s.Item1.AsSpan(0, n)); for (int i = 0; i < d.Length; i++) Try(d[i], i * 8); }
                    else { var d = MemoryMarshal.Cast<byte, uint>(s.Item1.AsSpan(0, n)); for (int i = 0; i < d.Length; i++) Try(d[i], i * 4); }
                    return s;
                }, s => { lock (hits) hits.AddRange(s.Item2); });
                foreach (var h in hits.OrderBy(h => h.off).ThenBy(h => h.at))
                {
                    // static pointers count on every level: neighbours in memory make short cuts that hide the real, longer path
                    if (h.m != null) { if (found.Count < max) found.Add(Path(p, nodes, h.at, h.node, h.off, h.m)); continue; }
                    if (!seen.Add(h.at)) continue;
                    if (nodes.Count < 400_000) nodes.Add(new Node { At = h.at, Next = h.node, Offset = h.off });
                }
            }
            // few, small steps from the game's own module are what a programmer would have written
            var main = p.Main?.Name; return found.OrderBy(a => a.Steps.Length * 0x30 + a.Steps.Sum(x => (long)x) + (a.Module == main ? 0 : 0x400)).ToList();
        }

        static Address Address(this Proc p, long at) { var a = PCEngine.Address.Of(p, at); return a.Stable ? a : null; }

        static Address Path(Proc p, List<Node> nodes, long at, int node, int off, Module m)
        {
            var s = new List<int> { off }; for (int n = node; nodes[n].Next >= 0; n = nodes[n].Next) s.Add(nodes[n].Offset);
            return new Address { Module = m.Name, Offset = at - m.Base, Steps = s.ToArray() };
        }

        /// <summary>The paths that lead to the right place in this run too.</summary>
        public static List<Address> Keep(Proc p, IEnumerable<Address> paths, long target) => paths.Where(a => a.Resolve(p) == target).ToList();
    }
}
