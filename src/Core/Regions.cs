using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace PCEngine
{
    /// <summary>A run of memory pages with the same rights.</summary>
    public class Region
    {
        public long Base, Size, AllocBase; public uint Protect, Type; public Module Module; /// <summary>The thread whose stack this is, or 0.</summary>
        public int Thread;
        public bool Writable => (Protect & 0xCC) != 0;
        public bool Code => (Protect & 0xF0) != 0;
        /// <summary>What a game uses the region for, as far as its rights and owner tell.</summary>
        public string Use => Module != null ? (Code ? "Code" : Writable ? "Static data" : "Constants") : Code ? "Generated code" : Thread != 0 ? "Stack" : Type == 0x40000 ? "Shared" : Writable ? "Heap" : "Read only";
        public string Rights => (Writable ? "read, write" : "read") + (Code ? ", run" : "");
    }

    public static class RegionMap
    {
        /// <summary>Every committed region that can be read. Guard pages and uncached graphics memory are left out.</summary>
        public static List<Region> Map(this Proc p)
        {
            var mods = p.Modules().OrderBy(m => m.Base).ToArray();
            var starts = mods.Select(m => m.Base).ToArray();
            var list = new List<Region>();
            long a = 0x10000;
            while (p.Query(a, out var m))
            {
                long b = (long)m.Base, n = (long)m.RegionSize;
                if (n <= 0)
                    break;
                if (m.State == 0x1000 && (m.Protect & 0x701) == 0)
                {
                    int i = Array.BinarySearch(starts, b);
                    if (i < 0)
                        i = ~i - 1;
                    list.Add(new Region { Base = b, Size = n, AllocBase = (long)m.AllocBase, Protect = m.Protect, Type = m.Type, Module = i >= 0 && b < mods[i].Base + mods[i].Size ? mods[i] : null });
                }
                a = b + n;
                if (!p.Is64 && a > 0xFFFFFFFFL)
                    break;
            }
            foreach (var (tid, low, high) in p.Stacks())
                foreach (var r in list)
                    if (r.Base < high && r.Base + r.Size > low)
                        r.Thread = tid;
            return list;
        }

        [DllImport("ntdll")] static extern int NtQueryInformationThread(IntPtr h, int what, long[] data, int size, IntPtr got);
        [DllImport("kernel32")] static extern IntPtr OpenThread(int rights, bool inherit, int id); [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        /// <summary>Where each thread's stack is, from its thread block.</summary>
        public static List<(int tid, long low, long high)> Stacks(this Proc p)
        {
            var o = new List<(int, long, long)>();
            if (p.File_ != null)
                return o;
            System.Diagnostics.ProcessThreadCollection all;
            try
            {
                p.Process.Refresh();
                all = p.Process.Threads;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return o; }
            foreach (System.Diagnostics.ProcessThread t in all)
            {
                var h = OpenThread(0x40, false, t.Id);
                if (h == IntPtr.Zero)
                    continue;
                var d = new long[6];
                int bad = NtQueryInformationThread(h, 0, d, 48, IntPtr.Zero);
                CloseHandle(h);
                if (bad != 0 || d[1] == 0)
                    continue;
                // a 32-bit thread's own block is two pages after the 64-bit one
                if (p.Is64)
                {
                    if (p.TryRead(d[1] + 8, 16, out var b))
                        o.Add((t.Id, BitConverter.ToInt64(b, 8), BitConverter.ToInt64(b, 0)));
                }
                else if (p.TryRead(d[1] + 0x2004, 8, out var c))
                    o.Add((t.Id, BitConverter.ToUInt32(c, 4), BitConverter.ToUInt32(c, 0)));
            }
            return o;
        }

        public static Region At(this List<Region> map, long a)
        {
            int lo = 0, hi = map.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                var r = map[mid];
                if (a < r.Base)
                    hi = mid - 1;
                else if (a >= r.Base + r.Size)
                    lo = mid + 1;
                else
                    return r;
            }
            return null;
        }
    }
}
