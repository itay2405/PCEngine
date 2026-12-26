using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    /// <summary>
    /// Knows the functions that Microsoft's compiler puts into every program (memcpy, malloc, sqrt, std::...), so they don't look like the game's own.
    /// A function is remembered as a hash of its instructions without the addresses in them, which differ in every program, and by what it calls.
    /// </summary>
    public sealed class Library
    {
        public const int Head = 12, Enough = 20; /* bytes that pick a function out quickly, and bytes that must be alike for a match to count by itself */
        public readonly record struct Ref(int At, byte After, bool Direct, int Add, int Name);
        public sealed class Entry
        {
            public int Length, Known; public int[] Names; public Ref[] Refs;
        }
        public readonly List<string> Names = new(); public readonly Dictionary<ulong, Entry> Whole = new(); /// <summary>How a function begins, and how long the longest that begins so is.</summary>
        public readonly Dictionary<ulong, int> Begins = new();

        /// <summary>Goes through instructions and tells after each one: how many bytes so far, their hash, how many of them were not addresses. Ends when told to, or at something that isn't code.</summary>
        public static void Hash(byte[] code, int at, int max, bool x64, Func<int, bool> isAddress, Func<int, ulong, int, bool> step)
        {
            var d = Decoder.Create(x64 ? 64 : 32, new ByteArrayCodeReader(code, at, Math.Min(max, code.Length - at)), 0ul);
            ulong h = 14695981039346656037;
            int known = 0;
            while ((int)d.IP < max)
            {
                int from = (int)d.IP;
                d.Decode(out var i);
                if (i.IsInvalid)
                    return;
                var k = d.GetConstantOffsets(i);
                int a = -1, b = -1, a2 = -1;
                if (k.HasDisplacement && k.DisplacementSize == 4 && (x64 ? i.IsIPRelativeMemoryOperand || (uint)Math.Abs((long)(int)i.MemoryDisplacement32) >= 0x1000 : isAddress(at + from + k.DisplacementOffset)))
                    a = from + k.DisplacementOffset;
                if (k.HasImmediate && k.ImmediateSize == 4 && (i.Op0Kind is OpKind.NearBranch32 or OpKind.NearBranch64 || !x64 && isAddress(at + from + k.ImmediateOffset)))
                    a2 = from + k.ImmediateOffset;
                b = from + i.Length;
                for (int q = from; q < b; q++)
                {
                    bool hole = a >= 0 && q >= a && q < a + 4 || a2 >= 0 && q >= a2 && q < a2 + 4;
                    h = (h ^ (hole ? (byte)0xEE : code[at + q])) * 1099511628211;
                    if (!hole)
                        known++;
                }
                if (!step(b, h, known))
                    return;
            }
        }

        // ---- what is known, from the file inside PCEngine ----

        static readonly Lazy<Library> x86 = new(() => Load(false)), x64 = new(() => Load(true));
        public static Library For(bool is64) => (is64 ? x64 : x86).Value;
        static Library Load(bool is64)
        {
            var l = new Library();
            using var f = typeof(Library).Assembly.GetManifestResourceStream(is64 ? "library64" : "library32");
            if (f == null)
                return l;
            using var r = new BinaryReader(new BrotliStream(f, CompressionMode.Decompress), Encoding.UTF8);
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
                l.Names.Add(r.ReadString());
            n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                ulong h = r.ReadUInt64();
                var e = new Entry { Length = r.Read7BitEncodedInt(), Known = r.Read7BitEncodedInt(), Names = new int[r.Read7BitEncodedInt()] };
                for (int k = 0; k < e.Names.Length; k++)
                    e.Names[k] = r.Read7BitEncodedInt();
                e.Refs = new Ref[r.Read7BitEncodedInt()];
                int at = 0;
                for (int k = 0; k < e.Refs.Length; k++)
                {
                    at += r.Read7BitEncodedInt();
                    byte b = r.ReadByte();
                    e.Refs[k] = new(at, (byte)(b & 15), (b & 16) != 0, (b & 32) != 0 ? r.Read7BitEncodedInt() : 0, r.Read7BitEncodedInt());
                }
                l.Whole[h] = e;
            }
            n = r.ReadInt32();
            for (int i = 0; i < n; i++)
                l.Begins[r.ReadUInt64()] = r.Read7BitEncodedInt();
            return l;
        }
        public void Save(string file)
        {
            using var f = File.Create(file);
            using var w = new BinaryWriter(new BrotliStream(f, CompressionLevel.SmallestSize), Encoding.UTF8);
            w.Write(Names.Count);
            foreach (var n in Names)
                w.Write(n);
            w.Write(Whole.Count);
            foreach (var (h, e) in Whole.OrderBy(x => x.Key))
            {
                w.Write(h);
                w.Write7BitEncodedInt(e.Length);
                w.Write7BitEncodedInt(e.Known);
                w.Write7BitEncodedInt(e.Names.Length);
                foreach (var n in e.Names)
                    w.Write7BitEncodedInt(n);
                w.Write7BitEncodedInt(e.Refs.Length);
                int at = 0;
                foreach (var r in e.Refs)
                {
                    w.Write7BitEncodedInt(r.At - at);
                    at = r.At;
                    w.Write((byte)(r.After | (r.Direct ? 16 : 0) | (r.Add != 0 ? 32 : 0)));
                    if (r.Add != 0)
                        w.Write7BitEncodedInt(r.Add);
                    w.Write7BitEncodedInt(r.Name);
                }
            }
            w.Write(Begins.Count);
            foreach (var (h, n) in Begins.OrderBy(x => x.Key))
            {
                w.Write(h);
                w.Write7BitEncodedInt(n);
            }
        }

        // ---- in a program ----

        /// <summary>The library functions and variables of a program by offset, and the starts of those that are certainly a library's but could be one of several.</summary>
        public static (Dictionary<int, string> named, HashSet<int> known) In(Analysis a, CancellationToken stop)
        {
            var lib = For(a.Is64);
            var img = a.Image;
            var named = new Dictionary<int, string>();
            var known = new HashSet<int>();
            if (lib.Whole.Count == 0)
                return (named, known);
            long lo = a.Base, hi = a.Base + img.Length;
            bool Address(int at)
            {
                long v = BitConverter.ToUInt32(img, at);
                return v >= lo && v < hi;
            }
            Entry At(int start)
            {
                int most = int.MaxValue;
                Entry best = null;
                Hash(img, start, Math.Min(img.Length - start - 8, 1 << 16), a.Is64, Address, (n, h, sure) => { if (n >= Head && most == int.MaxValue && !lib.Begins.TryGetValue(h, out most)) { most = int.MaxValue; return false; } if (n >= Head || most != int.MaxValue) { if (lib.Whole.TryGetValue(h, out var e) && e.Length == n) best = e; } return n < most; });
                return best;
            }
            int Target(int start, Ref r)
            {
                int at = start + r.At;
                if (at + 4 > img.Length)
                    return -1;
                long v = r.Direct ? BitConverter.ToUInt32(img, at) - a.Base - r.Add : at + 4 + r.After + (long)BitConverter.ToInt32(img, at) - r.Add;
                return v >= 0 && v < img.Length ? (int)v : -1;
            }
            bool Fits(int start, Entry e)
            {
                foreach (var r in e.Refs)
                {
                    var n = lib.Names[r.Name];
                    if (!n.StartsWith("__imp_"))
                        continue;
                    int t = Target(start, r);
                    if (t < 0 || !a.Imports.TryGetValue(t, out var has) || has[(has.IndexOf('!') + 1)..] != n[6..])
                        return false;
                }
                return true;
            }
            var found = new ConcurrentDictionary<int, Entry>();
            Parallel.ForEach(a.Starts, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, s => { if (At(s) is { } e && Fits(s, e)) found[s] = e; });
            foreach (var g in found.Where(x => x.Value.Known >= Enough).GroupBy(x => x.Value).Where(g => g.Count() > 1).ToList())
                foreach (var (s, _) in g)
                    found.TryRemove(s, out _); // a linker puts a library function in once: these only look like it
            // functions that are sure by themselves name what they call; those then name what they call
            var votes = new Dictionary<int, HashSet<string>>();
            var todo = new Queue<int>();
            var done = new HashSet<int>();
            foreach (var (s, e) in found.OrderBy(x => x.Key))
                if (e.Known >= Enough)
                {
                    known.Add(s);
                    if (e.Names.Length == 1)
                    {
                        named[s] = lib.Names[e.Names[0]];
                        todo.Enqueue(s);
                    }
                }
            while (todo.Count > 0)
            {
                int s = todo.Dequeue();
                if (!done.Add(s) || !found.TryGetValue(s, out var e))
                    continue;
                foreach (var r in e.Refs)
                {
                    var n = lib.Names[r.Name];
                    if (n.StartsWith("__imp_"))
                        continue;
                    int t = Target(s, r);
                    if (t < 0 || a.Imports.ContainsKey(t))
                        continue;
                    if (a.IsCode(t) && Array.BinarySearch(a.Starts, t) < 0)
                        continue;
                    if (!votes.TryGetValue(t, out var v))
                        votes[t] = v = new();
                    v.Add(n);
                    if (named.ContainsKey(t))
                        continue;
                    if (found.TryGetValue(t, out var te) && te.Known >= Enough && !te.Names.Any(x => lib.Names[x] == n))
                        continue;
                    named[t] = n;
                    if (a.IsCode(t))
                        known.Add(t);
                    todo.Enqueue(t);
                }
            }
            foreach (var (t, v) in votes)
                if (v.Count > 1 && !(found.TryGetValue(t, out var e) && e.Known >= Enough && e.Names.Length == 1))
                    named.Remove(t);
            return (named, known);
        }

        // ---- making the file: PCEngine.exe --library OUT.bin LIB... ----

        /// <summary>Reads .lib files of Microsoft's compiler. They are installed with Visual Studio and are not part of PCEngine: only names, hashes and lengths are kept.</summary>
        public static Library Read(IEnumerable<string> files, bool is64, Func<string, string> plain)
        {
            var l = new Library();
            var ids = new Dictionary<string, int>();
            int Id(string n)
            {
                if (!ids.TryGetValue(n, out var i))
                {
                    ids[n] = i = l.Names.Count;
                    l.Names.Add(n);
                }
                return i;
            }
            string Nice(string n)
            {
                if (n.StartsWith("__imp_"))
                {
                    var m = n[6..];
                    if (!is64 && m.StartsWith('_'))
                        m = m[1..];
                    int cut = m.IndexOf('@');
                    return "__imp_" + (!is64 && cut > 0 ? m[..cut] : m);
                }
                if (n.StartsWith('?'))
                    return Short(plain(n));
                if (!is64 && n.StartsWith('_'))
                    n = n[1..];
                int c = n.LastIndexOf('@');
                return !is64 && c > 0 ? n[..c].TrimStart('@') : n;
            }
            foreach (var file in files)
            {
                var f = File.ReadAllBytes(file);
                for (int p = 8; p + 60 <= f.Length;)
                {
                    var name = Encoding.ASCII.GetString(f, p, 16).Trim();
                    int size = int.Parse(Encoding.ASCII.GetString(f, p + 48, 10).Trim());
                    p += 60;
                    if (name is not ("/" or "//") && !name.StartsWith("/<"))
                        One(f, p, size);
                    p += size + (size & 1);
                }
            }
            return l;
            static string Short(string n)
            {
                n = System.Text.RegularExpressions.Regex.Replace(n, "<lambda_[0-9a-f]+>", "<lambda>").Replace(" __ptr64", "").Replace("`anonymous namespace'::", "");
                for (int k = 0; n.Length > 70 && k < 9; k++)
                {
                    var m = System.Text.RegularExpressions.Regex.Replace(n, "(?<=\\w)<(?!\u2026)[^<>]*>", "<\u2026>");
                    if (m == n)
                        break;
                    n = m;
                }
                return n;
            }
            void One(byte[] f, int o, int size)
            {
                ushort U16(int at) => BitConverter.ToUInt16(f, o + at);
                int I32(int at) => BitConverter.ToInt32(f, o + at);
                bool big = U16(0) == 0 && U16(2) == 0xFFFF && U16(4) >= 2;
                int machine = big ? U16(6) : U16(0);
                if (machine != (is64 ? 0x8664 : 0x14C))
                    return;
                int sections = big ? I32(44) : U16(2), table = big ? I32(48) : I32(8), count = big ? I32(52) : I32(12), first = big ? 56 : 20 + U16(16), wide = big ? 20 : 18, texts = table + count * wide;
                if (table == 0)
                    return;
                string Name(int k)
                {
                    int at = table + k * wide;
                    if (I32(at) != 0)
                        return Encoding.ASCII.GetString(f, o + at, 8).TrimEnd('\0');
                    at = o + texts + I32(at + 4);
                    return Encoding.ASCII.GetString(f, at, Array.IndexOf(f, (byte)0, at) - at);
                }
                var by = new Dictionary<int, List<(int at, string name)>>();
                for (int k = 0; k < count; k++)
                {
                    int at = table + k * wide, sec = big ? I32(at + 12) : (short)U16(at + 12), type = U16(at + (big ? 16 : 14));
                    byte kind = f[o + at + (big ? 18 : 16)], more = f[o + at + (big ? 19 : 17)];
                    if (sec > 0 && type == 0x20 && kind is 2 or 3 && sec > 0)
                    {
                        if (!by.TryGetValue(sec, out var x))
                            by[sec] = x = new();
                        x.Add((I32(at + 8), Name(k)));
                    }
                    k += more;
                }
                foreach (var (sec, list) in by)
                {
                    int s = first + (sec - 1) * 40, raw = I32(s + 16), data = I32(s + 20), rel = I32(s + 24), rels = U16(s + 32);
                    if (data == 0 || (I32(s + 36) & 0x20) == 0)
                        continue;
                    if ((I32(s + 36) & 0x01000000) != 0)
                    {
                        rels = I32(rel) - 1;
                        rel += 10;
                    }
                    var refs = new SortedDictionary<int, (int sym, int type)>();
                    for (int k = 0; k < rels; k++)
                        refs[I32(rel + k * 10)] = (I32(rel + k * 10 + 4), U16(rel + k * 10 + 8));
                    var code = new byte[raw];
                    Buffer.BlockCopy(f, o + data, code, 0, raw);
                    list.Sort();
                    for (int k = 0; k < list.Count; k++)
                    {
                        var (at, n) = list[k];
                        if (n.StartsWith('$') || n.Contains("$0@") || n.Contains("$1@") || n.StartsWith("?dtor$") || n.StartsWith("?catch$") || n.StartsWith("?filt$") || n.StartsWith("?fin$"))
                            continue;
                        int end = list.Skip(k + 1).Select(x => x.at).Where(x => x > at).DefaultIfEmpty(raw).First();
                        while (end > at && code[end - 1] is 0xCC or 0x90)
                            end--;
                        if (end - at < 5)
                            continue;
                        // as far as every address is one that a reader without the relocations would leave out too
                        var steps = new List<(int n, ulong h, int known)>();
                        Hash(code, at, end - at, is64, q => refs.ContainsKey(q), (m, h, sure) => { steps.Add((m, h, sure)); return true; });
                        if (steps.Count == 0)
                            continue;
                        int limit = steps[^1].n;
                        bool whole = limit == end - at;
                        foreach (var q in refs.Keys.Where(q => q >= at && q < at + limit))
                        {
                            var type = refs[q].type;
                            if (Covered(code, at, q - at, is64))
                                continue;
                            limit = q - at;
                            whole = false;
                            break;
                        }
                        while (steps.Count > 0 && steps[^1].n > limit)
                            steps.RemoveAt(steps.Count - 1);
                        if (steps.Count == 0 || !whole && steps[^1].known < 60)
                            continue;
                        var (len, hash, known) = steps[^1];
                        var nice = Id(Nice(n));
                        if (n.StartsWith("??_G") || n.StartsWith("??_E") || n.StartsWith("??__E") || n.StartsWith("??__F") || refs.Any(x => x.Key >= at && x.Key < at + len && Name(x.Value.sym).StartsWith("??_7")))
                            known = 0; /* a class of the game has the same code with other addresses in it: only a caller can tell */
                        var rs = new List<Ref>();
                        foreach (var (q, (sym, type)) in refs)
                        {
                            if (q < at || q + 4 > at + len)
                                continue;
                            bool direct = !is64 && type == 6, relative = is64 ? type is >= 4 and <= 9 : type == 0x14;
                            if (!direct && !relative)
                                continue;
                            var m = Name(sym);
                            if (m.StartsWith('$') || m.StartsWith("??_C@") || m.StartsWith('.') || m.StartsWith("__real@") || m.StartsWith("__xmm@") || m.StartsWith("??_7") || m.StartsWith("?") && m.Contains("$"))
                                continue;
                            int add = BitConverter.ToInt32(code, q);
                            if (add is < 0 or > 0xFFFF)
                                continue;
                            rs.Add(new(q - at, (byte)(is64 ? type - 4 : 0), direct, add, Id(Nice(m))));
                        }
                        if (l.Whole.TryGetValue(hash, out var was))
                        {
                            if (!was.Names.Contains(nice))
                                was.Names = was.Names.Append(nice).ToArray();
                            was.Known = Math.Min(was.Known, known);
                            was.Refs = was.Refs.Where(x => rs.Contains(x)).ToArray();
                        }
                        else
                            l.Whole[hash] = new Entry { Length = len, Known = known, Names = new[] { nice }, Refs = rs.ToArray() };
                        var begin = steps.FirstOrDefault(x => x.n >= Head);
                        if (begin.n == 0)
                            begin = steps[^1];
                        l.Begins[begin.h] = Math.Max(l.Begins.GetValueOrDefault(begin.h), len);
                    }
                }
            }
            static bool Covered(byte[] code, int at, int q, bool is64)
            {
                if (!is64)
                    return true;
                bool ok = false;
                var d = Decoder.Create(64, new ByteArrayCodeReader(code, at, code.Length - at), 0ul);
                while ((int)d.IP <= q)
                {
                    int from = (int)d.IP;
                    d.Decode(out var i);
                    if (i.IsInvalid)
                        return false;
                    var k = d.GetConstantOffsets(i);
                    if (q < from + i.Length)
                    {
                        ok = k.HasDisplacement && from + k.DisplacementOffset == q && i.IsIPRelativeMemoryOperand || k.HasImmediate && from + k.ImmediateOffset == q && i.Op0Kind == OpKind.NearBranch64;
                        break;
                    }
                }
                return ok;
            }
        }
    }
}
