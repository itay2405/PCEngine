using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// Many places in the code that are noticed the first time they run, each once: a one-byte breakpoint that takes itself away.
    /// Cheap enough for every function of a big game. Readers of the game's memory keep seeing the real bytes.
    /// </summary>
    public sealed class Traps
    {
        readonly long[] at; readonly byte[] real; readonly bool[] set, ran; public int Count => at.Length; int hits; public int Hits => hits;
        public Traps(IEnumerable<long> places)
        {
            at = places.Distinct().OrderBy(x => x).ToArray();
            real = new byte[at.Length];
            set = new bool[at.Length];
            ran = new bool[at.Length];
        }
        int From(long a)
        {
            int i = Array.BinarySearch(at, a);
            return i < 0 ? ~i : i;
        }
        public IEnumerable<long> Ran
        {
            get
            {
                for (int i = 0; i < at.Length; i++)
                    if (ran[i])
                        yield return at[i];
            }
        }
        /// <summary>What a reader or writer of memory must know: the byte under a trap.</summary>
        internal void Cover(long a, byte[] b, int n)
        {
            for (int i = From(a); i < at.Length && at[i] < a + n; i++)
                if (set[i])
                    b[at[i] - a] = real[i];
        }
        internal byte[] Under(long a, byte[] b)
        {
            byte[] o = null;
            for (int i = From(a); i < at.Length && at[i] < a + b.Length; i++)
                if (set[i])
                {
                    o ??= (byte[])b.Clone();
                    real[i] = b[at[i] - a];
                    o[at[i] - a] = 0xCC;
                }
            return o ?? b;
        }
        /// <summary>Sets them all, a page at a time. A place that can't be read, or already holds a breakpoint, is left out.</summary>
        internal void Set(Proc p, Func<long, bool> taken) => Pages(p, (i, b, k) => { if (set[i] || b[k] == 0xCC || taken(at[i])) return false; real[i] = b[k]; b[k] = 0xCC; return set[i] = true; });
        internal void Clear(Proc p) => Pages(p, (i, b, k) => { if (!set[i]) return false; b[k] = real[i]; set[i] = false; return true; });
        void Pages(Proc p, Func<int, byte[], int, bool> change)
        {
            for (int i = 0; i < at.Length;)
            {
                long page = at[i] & ~0xFFFL;
                int j = i;
                while (j < at.Length && at[j] < page + 0x1000)
                    j++;
                var b = new byte[0x1000];
                if (p.Bare(page, b))
                {
                    bool any = false;
                    for (int k = i; k < j; k++)
                        any |= change(k, b, (int)(at[k] - page));
                    if (any)
                        try
                        {
                            p.Raw(page, b);
                        }
                        catch (BadAddress) { for (int k = i; k < j; k++) set[k] = false; }
                }
                i = j;
            }
        }
        /// <summary>A breakpoint was reached: true when it is one of these. The real byte is back before the thread goes on.</summary>
        internal bool Took(Proc p, long a)
        {
            int i = Array.BinarySearch(at, a);
            if (i < 0)
                return false;
            if (set[i])
            {
                p.Raw(a, new[] { real[i] });
                set[i] = false;
            }
            if (!ran[i])
            {
                ran[i] = true;
                hits++;
            }
            return true;
        }
    }

    public sealed unsafe partial class Debugger
    {
        Traps traps; readonly List<Traps> spent = new();
        /// <summary>Notices the first run of each of these places from now on; what was watched before is let go.</summary>
        public Traps Trap(IEnumerable<long> places) => Ask(() =>
        {
            if (places != null)
                AllHeard();
            var held = new List<IntPtr>();
            foreach (var h in threads.Values)
                if (N.SuspendThread(h) != uint.MaxValue)
                    held.Add(h);
            try
            {
                if (traps != null)
                {
                    traps.Clear(p);
                    spent.Add(traps);
                    p.Traps = null;
                    traps = null;
                }
                if (places == null)
                    return null;
                var t = new Traps(places);
                t.Set(p, a => { lock (soft) return soft.ContainsKey(a); });
                p.Traps = t;
                return traps = t;
            }
            finally { foreach (var h in held) N.ResumeThread(h); }
        });
        /// <summary>Also for one that was let go while its breakpoint was on the way.</summary>
        bool Trapped(int tid, long at)
        {
            if (traps?.Took(p, at) != true && !spent.Any(t => t.Took(p, at)))
                return false;
            if (!threads.TryGetValue(tid, out var h))
            {
                Join(tid);
                if (!threads.TryGetValue(tid, out h))
                    return true;
            }
            var c = Ctx(h, p.Is64 ? 0x1Fu : 0x3Fu);
            if (p.Is64)
                *(long*)(c + 0xF8) = at;
            else
                *(uint*)(c + 0xB8) = (uint)at;
            Put(h, c);
            return true;
        }
    }
}
