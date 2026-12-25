using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    public enum RefKind : byte { Call, Jump, Read, Write, Address, Data }

    /// <summary>Everything that can be read out of one module without running it: functions, who refers to what, strings, imports and exports. Offsets are from the module's start.</summary>
    public sealed partial class Analysis
    {
        public readonly Module Module; public readonly bool Is64; public readonly long Base; readonly byte[] img; readonly int ptr; /// <summary>The module as it was when it was read. Not to be written to.</summary>
        public byte[] Image => img;
        /// <summary>Sections with their offset, size and what they allow.</summary>
        public readonly List<(string name, int at, int size, bool code, bool write)> Sections = new();
        /// <summary>Function starts, in order, and where each ends.</summary>
        public int[] Starts = Array.Empty<int>(), Ends = Array.Empty<int>();
        // references sorted by target; three arrays because a big game has millions
        int[] to = Array.Empty<int>(), from = Array.Empty<int>(); byte[] kind = Array.Empty<byte>();
        public sealed class Str { public int At; public string Text { get; set; } public bool Wide; public int Uses { get; set; } }
        public List<Str> Strings = new();
        /// <summary>Import slots (offset to "dll!name") and exports (offset to name).</summary>
        public readonly Dictionary<int, string> Imports = new(), Exports = new();
        /// <summary>Names from a .pdb file next to the program (offset to name).</summary>
        public readonly Dictionary<int, string> Debug = new();
        /// <summary>Names of the compiler's own library functions, and the starts of all that are certainly from it.</summary>
        public Dictionary<int, string> Library = new(); HashSet<int> common = new(); public int CommonCount => common.Count; public bool IsLibrary(long at) => common.Contains((int)(at - Base)) && Holds(at);
        public TimeSpan Took; public int RefCount => to.Length;

        Analysis(Module m, byte[] image, bool is64) { Module = m; Base = m.Base; img = image; Is64 = is64; ptr = is64 ? 8 : 4; }

        public static Analysis Run(Proc p, Module m, IProgress<string> progress = null, CancellationToken stop = default) => Run(m, p.Copy(m), p.Is64, progress, stop, Pdb.Read(p.PathOf(m), m));
        public static Analysis Run(Module m, byte[] image, bool is64, IProgress<string> progress = null, CancellationToken stop = default, List<(int at, string name, bool code)> known = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); var a = new Analysis(m, image, is64);
            progress?.Report("Reading sections"); a.Headers(); if (known != null) foreach (var (at, name, code) in known) { a.Debug.TryAdd(at, name); if (code && a.IsCode(at)) a.seeds.Add(at); } stop.ThrowIfCancellationRequested();
            progress?.Report("Reading code"); a.Sweep(stop); stop.ThrowIfCancellationRequested();
            progress?.Report("Reading strings"); a.Texts(stop); progress?.Report("Recognising library code"); (a.Library, a.common) = PCEngine.Library.In(a, stop); a.Took = clock.Elapsed; return a;
        }

        int I32(int at) => at >= 0 && at + 4 <= img.Length ? BitConverter.ToInt32(img, at) : 0; int U16(int at) => at >= 0 && at + 2 <= img.Length ? BitConverter.ToUInt16(img, at) : 0;
        long Ptr(int at) => Is64 ? at >= 0 && at + 8 <= img.Length ? BitConverter.ToInt64(img, at) : 0 : (uint)I32(at);
        string Ascii(int at) { int e = at; while (e >= 0 && e < img.Length && img[e] != 0 && e - at < 512) e++; return at > 0 && e > at ? Encoding.UTF8.GetString(img, at, e - at) : ""; }

        // ---- headers ----

        readonly SortedSet<int> seeds = new(); readonly List<(int start, int end)> listed = new();
        void Headers()
        {
            int pe = I32(0x3C); if (I32(pe) != 0x4550) throw new InvalidOperationException($"{Module.Name} doesn't have a readable header."); int opt = pe + 24, dirs = opt + (Is64 ? 112 : 96), n = U16(pe + 6), s = opt + U16(pe + 20);
            for (int i = 0; i < n; i++, s += 40)
            {
                int size = Math.Max(I32(s + 8), I32(s + 16)), at = I32(s + 12); uint flags = (uint)I32(s + 36); if (at <= 0 || at >= img.Length) continue;
                Sections.Add((Encoding.ASCII.GetString(img, s, 8).TrimEnd('\0'), at, Math.Min(size, img.Length - at), (flags & 0x20000000) != 0, (flags & 0x80000000) != 0));
            }
            if (I32(opt + 16) is var entry and > 0) seeds.Add(entry);
            int e = I32(dirs); if (e > 0) { int count = I32(e + 24), names = I32(e + 32), ord = I32(e + 36), fns = I32(e + 28), end = e + I32(dirs + 4); for (int i = 0; i < count && i < 200000; i++) { int f = I32(fns + 4 * U16(ord + 2 * i)); if (f <= 0 || f >= img.Length || f >= e && f < end) continue; Exports.TryAdd(f, Ascii(I32(names + 4 * i))); if (IsCode(f)) seeds.Add(f); } }
            for (int d = I32(dirs + 8), k = 0; d > 0 && k < 4096 && I32(d + 12) != 0; d += 20, k++)
            {
                var dll = Ascii(I32(d + 12)); if (dll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) dll = dll[..^4]; int look = I32(d) != 0 ? I32(d) : I32(d + 16), slot = I32(d + 16);
                for (int i = 0; i < 65536; i++) { long v = Ptr(look + i * ptr); if (v == 0) break; bool number = Is64 ? v < 0 : (v & 0x80000000) != 0; Imports[slot + i * ptr] = dll + "!" + (number ? "#" + (v & 0xFFFF) : Ascii((int)v + 2)); }
            }
            if (!Is64) return;
            int x = I32(dirs + 24), xs = I32(dirs + 28); if (x <= 0) return;
            for (int i = 0; i + 12 <= xs; i += 12)
            {
                int start = I32(x + i), end = I32(x + i + 4), info = I32(x + i + 8); if (start <= 0 || end <= start || end > img.Length) continue;
                if (info > 0 && info < img.Length && (img[info] >> 3 & 4) != 0) {
                    // a further part of another function: follow the chain to the first one
                    int root = start; for (int k = 0, at = info; k < 32 && at > 0 && at + 4 < img.Length && (img[at] >> 3 & 4) != 0; k++) { int next = at + 4 + ((img[at + 2] + 1) & ~1) * 2; if (next + 12 > img.Length) break; root = I32(next); at = I32(next + 8); }
                    listed.Add((start, end)); parts.Add((start, end, root)); continue;
                }
                listed.Add((start, end)); seeds.Add(start);
            }
        }
        readonly List<(int start, int end, int root)> parts = new(); (int start, int end, int root)[] far = Array.Empty<(int, int, int)>();
        /// <summary>The function a far part belongs to: compilers move rarely used code away from the rest. 0 when the address isn't in one.</summary>
        public long Owner(long at) { int i = Far((int)(at - Base)); return i < 0 ? 0 : Base + far[i].root; }
        public IEnumerable<(long start, long end)> FarParts => far.Select(f => (Base + f.start, Base + f.end));
        int Far(int at) { int l = 0, h = far.Length - 1; while (l <= h) { int m = (l + h) / 2; if (at < far[m].start) h = m - 1; else if (at >= far[m].end) l = m + 1; else return m; } return -1; }
        public bool IsCode(int at) { foreach (var s in Sections) if (s.code && at >= s.at && at < s.at + s.size) return true; return false; }

        // ---- code ----

        void Sweep(CancellationToken stop)
        {
            // pieces that start where an instruction surely starts, so they can be read side by side
            var pieces = new List<(int, int)>();
            foreach (var s in Sections.Where(s => s.code))
            {
                var cuts = new List<int> { s.at }; int end = s.at + s.size; const int piece = 1 << 18;
                if (seeds.Count > 1000) { int last = s.at; foreach (var f in seeds.GetViewBetween(s.at, end)) if (f - last >= piece) { cuts.Add(f); last = f; } }
                else for (int at = s.at + piece; at < end; at += piece) { int c = at; while (c + 1 < end && !(img[c - 1] == 0xCC && img[c - 2] == 0xCC && img[c] != 0xCC)) c++; if (c + 1 < end && c > cuts[^1]) { cuts.Add(c); at = c; } else break; }
                cuts.Add(end); for (int i = 1; i < cuts.Count; i++) if (cuts[i] > cuts[i - 1]) pieces.Add((cuts[i - 1], cuts[i]));
            }
            var bag = new ConcurrentBag<List<(int to, int from, byte kind)>>(); int size = img.Length; long lo = Base, hi = Base + size; var sure = seeds.ToArray(); // data between functions puts a reader out of step; at each of these it is right again
            List<(int to, int from, byte kind)> Pass(int a, int b)
            {
                var o = new List<(int, int, byte)>((b - a) / 24 + 16); var info = new InstructionInfoFactory(); var reader = new ByteArrayCodeReader(img, a, b - a); var d = Decoder.Create(Is64 ? 64 : 32, reader); d.IP = (ulong)(Base + a); int step = Array.BinarySearch(sure, a + 1); if (step < 0) step = ~step;
                while (reader.CanReadByte)
                {
                    int at = (int)((long)d.IP - Base); if (img[at] == 0xCC) { reader.Position++; d.IP++; continue; } // padding
                    d.Decode(out var i); while (step < sure.Length && sure[step] <= at) step++; if (step < sure.Length && sure[step] < at + i.Length && sure[step] < b) { reader.Position = sure[step] - a; d.IP = (ulong)(Base + sure[step]); continue; } if (i.IsInvalid) { reader.Position = at - a + 1; d.IP = (ulong)(Base + at + 1); continue; }
                    if (i.IsCallNear || i.IsJmpShortOrNear || i.IsJccShortOrNear) { long t = (long)i.NearBranchTarget; if (t >= lo && t < hi) o.Add(((int)(t - lo), at, (byte)(i.IsCallNear ? RefKind.Call : RefKind.Jump))); continue; }
                    for (int k = 0; k < i.OpCount; k++)
                    {
                        var ok = i.GetOpKind(k); long t;
                        if (ok == OpKind.Memory) t = i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : Is64 ? 0 : (long)i.MemoryDisplacement64;
                        else if (ok == OpKind.Immediate32 && !Is64) t = i.Immediate32; else if (ok == OpKind.Immediate64) t = (long)i.Immediate64; else continue;
                        if (t < lo || t >= hi) continue; var rk = RefKind.Address;
                        if (ok == OpKind.Memory && i.Mnemonic != Mnemonic.Lea) rk = i.FlowControl is FlowControl.IndirectCall ? RefKind.Call : i.FlowControl is FlowControl.IndirectBranch ? RefKind.Jump : info.GetInfo(i).GetOpAccess(k) is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite ? RefKind.Write : RefKind.Read;
                        o.Add(((int)(t - lo), at, (byte)rk));
                    }
                }
                return o;
            }
            Parallel.ForEach(pieces, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, pc => bag.Add(Pass(pc.Item1, pc.Item2)));
            // pointers stored in data: tables of functions, lists of names
            var data = new List<(int, int, byte)>(); foreach (var s in Sections.Where(s => !s.code && s.name is not (".pdata" or ".rsrc" or ".reloc"))) for (int at = (s.at + ptr - 1) & -ptr; at + ptr <= s.at + s.size; at += ptr) { long v = Ptr(at); if (v >= lo + 0x1000 && v < hi) data.Add(((int)(v - lo), at, (byte)RefKind.Data)); }
            bag.Add(data); stop.ThrowIfCancellationRequested();

            int total = bag.Sum(x => x.Count); var key = new long[total]; var ks = new byte[total]; int n = 0; foreach (var part in bag) foreach (var (t, f, k) in part) { key[n] = (long)t << 32 | (uint)f; ks[n++] = k; }
            Array.Sort(key, ks); to = new int[total]; from = new int[total]; kind = ks; for (int i = 0; i < total; i++) { to[i] = (int)(key[i] >> 32); from[i] = (int)key[i]; }

            // functions: what the program lists, what is called, and what tables point at when it looks like a start
            var starts = new SortedSet<int>(seeds.Where(IsCode)); var inside = listed.OrderBy(x => x.start).ToArray();
            bool Inside(int at) { int l = 0, h = inside.Length - 1; while (l <= h) { int m = (l + h) / 2; if (at < inside[m].start) h = m - 1; else if (at >= inside[m].end) l = m + 1; else return at != inside[m].start; } return false; }
            for (int i = 0; i < total; i++) { if (i > 0 && to[i] == to[i - 1] && kind[i] == kind[i - 1] || kind[i] is not ((byte)RefKind.Call or (byte)RefKind.Data or (byte)RefKind.Address)) continue; int t = to[i]; if (!IsCode(t) || Inside(t) || kind[i] != (byte)RefKind.Call && !(t > 0 && (img[t - 1] is 0xCC or 0xC3 or 0x90 || t > 2 && img[t - 3] == 0xC2)) || img[t] == 0xCC) continue; starts.Add(t); }
            // a listed function that ends by jumping to code nobody lists: a small function without a record of its own
            for (int i = 0; i < total; i++) if (kind[i] == (byte)RefKind.Jump && to[i] is var t && t % 16 == 0 && t > 0 && img[t - 1] == 0xCC && img[t] != 0xCC && IsCode(t) && !Inside(t) && (Inside(from[i]) || seeds.Contains(from[i]))) starts.Add(t);
            Starts = starts.ToArray(); Ends = new int[Starts.Length]; var ends = listed.Where(x => seeds.Contains(x.start)).GroupBy(x => x.start).ToDictionary(g => g.Key, g => g.First().end);
            var next = parts.GroupBy(x => x.start).ToDictionary(g => g.Key, g => g.First()); var near = new HashSet<int>();
            for (int i = 0; i < Starts.Length; i++)
            {
                if (ends.TryGetValue(Starts[i], out var e)) { while (next.TryGetValue(e, out var more) && more.root == Starts[i]) { near.Add(e); e = more.end; } Ends[i] = e; continue; } var sec = Sections.First(s => s.code && Starts[i] >= s.at && Starts[i] < s.at + s.size); int limit = i + 1 < Starts.Length ? Math.Min(Starts[i + 1], sec.at + sec.size) : sec.at + sec.size; e = limit;
                while (e > Starts[i] + 1 && img[e - 1] is 0xCC or 0x90) e--; int zeros = 0; while (e - zeros > Starts[i] + 1 && img[e - 1 - zeros] == 0) zeros++; if (zeros > 11) e -= zeros; // fewer can be the end of an instruction
                Decoder d = null; for (int q = Starts[i] + 1; q + 1 < e; q++) if (img[q] == 0xCC && img[q + 1] == 0xCC)
                    { d ??= Decoder.Create(Is64 ? 64 : 32, new ByteArrayCodeReader(img, Starts[i], e - Starts[i]), (ulong)Starts[i]); while ((int)d.IP < q) { d.Decode(out var step); if (step.Length == 0) break; } if ((int)d.IP <= q) { e = q; break; } q = (int)d.IP - 1; } // inside an instruction it is part of a number: dividing by ten has 0xCCCCCCCD in it
                Ends[i] = Math.Max(e, Starts[i] + 1);
            }
            far = parts.Where(x => !near.Contains(x.start)).OrderBy(x => x.start).ToArray();
            // a function only found now, right behind data: its first lines were read out of step
            var missed = new List<(int to, int from, byte kind)>(); for (int i = 0; i < Starts.Length; i++) if (Starts[i] is var s0 && s0 > 0 && img[s0 - 1] is not (0xCC or 0x90 or 0xC3) && !seeds.Contains(s0)) missed.AddRange(Pass(s0, Ends[i]).Where(r => Array.BinarySearch(key, (long)r.to << 32 | (uint)r.from) < 0));
            if (missed.Count > 0) { key = key.Concat(missed.Select(r => (long)r.to << 32 | (uint)r.from)).ToArray(); kind = kind.Concat(missed.Select(r => r.kind)).ToArray(); Array.Sort(key, kind); to = key.Select(k => (int)(k >> 32)).ToArray(); from = key.Select(k => (int)k).ToArray(); }
        }

        // ---- strings ----

        void Texts(CancellationToken stop)
        {
            foreach (var s in Sections.Where(s => !s.code && s.name is not (".pdata" or ".rsrc" or ".reloc")))
            {
                int end = s.at + s.size;
                for (int i = s.at; i < end;)
                {
                    int e = i; while (e < end && Shown(img[e])) e++;
                    if (e - i >= 4 && e < end && img[e] == 0) { Add(i, Encoding.UTF8.GetString(img, i, Math.Min(e - i, 1000)), false); i = e + 1; continue; }
                    int w = i; while (w + 1 < end && Shown(img[w]) && img[w + 1] == 0) w += 2;
                    if (w - i >= 8 && w + 1 < end && img[w] == 0 && img[w + 1] == 0) { Add(i, Encoding.Unicode.GetString(img, i, Math.Min(w - i, 2000)), true); i = w + 2; continue; }
                    i = Math.Max(e, i) + 1;
                }
                stop.ThrowIfCancellationRequested();
            }
            void Add(int at, string t, bool wide) { int uses = Range(at).n; if (uses == 0 && t.Length < 6) return; Strings.Add(new Str { At = at, Text = t, Wide = wide, Uses = uses }); }
        }
        static bool Shown(byte b) => b is >= 0x20 and < 0x7F or 9 or 10 or 13;

        // ---- questions ----

        (int first, int n) Range(int target)
        {
            int l = 0, h = to.Length; while (l < h) { int m = (l + h) / 2; if (to[m] < target) l = m + 1; else h = m; } int e = l; while (e < to.Length && to[e] == target) e++; return (l, e - l);
        }
        /// <summary>Who refers to this address.</summary>
        public List<(long from, RefKind kind)> RefsTo(long at) { var o = new List<(long, RefKind)>(); if (at < Base || at >= Base + img.Length) return o; var (f, n) = Range((int)(at - Base)); for (int i = f; i < f + n; i++) o.Add((Base + (uint)from[i], (RefKind)kind[i])); return o; }
        public int CountTo(long at) => at < Base || at >= Base + img.Length ? 0 : Range((int)(at - Base)).n;
        /// <summary>Every stretch of code that belongs to a function, moved parts too, in order and without overlaps.</summary>
        public List<(int start, int end)> Parts() { var o = new List<(int start, int end)>(); foreach (var (s, e) in Starts.Select((s, i) => (s, Ends[i])).Concat(far.Select(x => (x.start, x.end))).OrderBy(x => x.Item1)) { int from = o.Count > 0 ? Math.Max(s, o[^1].end) : s; if (e > from) o.Add((from, e)); } return o; }
        /// <summary>The function around an address, or (0, 0).</summary>
        public (long start, long end) Function(long at)
        {
            if (at < Base || at >= Base + img.Length) return (0, 0); int i = Array.BinarySearch(Starts, (int)(at - Base)); if (i < 0) i = ~i - 1; if (Far((int)(at - Base)) is var q && q >= 0) return (Base + far[q].start, Base + far[q].end); return i < 0 || at - Base >= Ends[i] ? (0, 0) : (Base + Starts[i], Base + Ends[i]);
        }
        /// <summary>The name the program itself gives an address: an export, or an import slot.</summary>
        public string Name(long at) { if (at < Base || at >= Base + img.Length) return null; int r = (int)(at - Base); return Exports.TryGetValue(r, out var n) || Imports.TryGetValue(r, out n) || Debug.TryGetValue(r, out n) || Library.TryGetValue(r, out n) ? n : null; }
        public bool Holds(long at) => at >= Base && at < Base + img.Length;
        public Str StringAt(long at) { int r = (int)(at - Base), l = 0, h = Strings.Count - 1; while (l <= h) { int m = (l + h) / 2; if (Strings[m].At < r) l = m + 1; else if (Strings[m].At > r) h = m - 1; else return Strings[m]; } return null; }
    }
}
