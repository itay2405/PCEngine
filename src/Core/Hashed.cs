using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    /// <summary>
    /// Games often don't keep names but numbers worked out from them: 0x6ABB8D5EDE1364EA instead of "Climb_Vault". Which way of working them out a game uses shows when
    /// numbers in its code are what comes out for texts it also contains, far more often than by chance. From then on such a number is shown as the name.
    /// </summary>
    public sealed class Hashed
    {
        public sealed record Way(string Name, int Size, Func<byte[], ulong> Of, bool Lower = false, bool Wide = false);
        static ulong Fnv(byte[] b, ulong h, ulong by, bool first)
        {
            foreach (var c in b)
                h = first ? (h ^ c) * by : h * by ^ c;
            return h;
        }
        static uint Fnv(byte[] b, bool first)
        {
            uint h = 0x811C9DC5;
            foreach (var c in b)
                h = first ? (h ^ c) * 0x1000193 : h * 0x1000193 ^ c;
            return h;
        }
        static uint Times(byte[] b, uint h, uint by, bool xor = false)
        {
            foreach (var c in b)
                h = xor ? h * by ^ c : h * by + c;
            return h;
        }
        static readonly uint[] table = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; return c; }).ToArray(); static uint Crc(byte[] b, uint start, uint end)
        {
            foreach (var c in b)
                start = table[(start ^ c) & 255] ^ start >> 8;
            return start ^ end;
        }
        static uint Joaat(byte[] b)
        {
            uint h = 0;
            foreach (var c in b)
            {
                h += c;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            return h + (h << 15);
        }
        static uint Murmur(byte[] b, uint h)
        {
            static uint Rot(uint x, int n) => x << n | x >> 32 - n;
            int i = 0;
            for (; i + 4 <= b.Length; i += 4)
            {
                h ^= Rot(BitConverter.ToUInt32(b, i) * 0xCC9E2D51, 15) * 0x1B873593;
                h = Rot(h, 13) * 5 + 0xE6546B64;
            }
            uint k = 0;
            for (int n = b.Length - 1; n >= i; n--)
                k = k << 8 | b[n];
            if (k != 0)
                h ^= Rot(k * 0xCC9E2D51, 15) * 0x1B873593;
            h ^= (uint)b.Length;
            h ^= h >> 16;
            h *= 0x85EBCA6B;
            h ^= h >> 13;
            h *= 0xC2B2AE35;
            return h ^ h >> 16;
        }
        public static readonly Way[] Ways =
        {
            new("fnv1a64", 8, b => Fnv(b, 0xCBF29CE484222325, 0x100000001B3, true)), new("fnv1_64", 8, b => Fnv(b, 0xCBF29CE484222325, 0x100000001B3, false)), new("fnv1a64_lower", 8, b => Fnv(b, 0xCBF29CE484222325, 0x100000001B3, true), true),
            new("fnv1a", 4, b => Fnv(b, true)), new("fnv1", 4, b => Fnv(b, false)), new("fnv1a_lower", 4, b => Fnv(b, true), true), new("fnv1_lower", 4, b => Fnv(b, false), true), new("crc32", 4, b => Crc(b, 0xFFFFFFFF, 0xFFFFFFFF)), new("crc32_lower", 4, b => Crc(b, 0xFFFFFFFF, 0xFFFFFFFF), true), new("jamcrc", 4, b => Crc(b, 0xFFFFFFFF, 0)), new("jamcrc_lower", 4, b => Crc(b, 0xFFFFFFFF, 0), true),
            new("joaat", 4, b => Joaat(b)), new("joaat_lower", 4, b => Joaat(b), true), new("djb2", 4, b => Times(b, 5381, 33)), new("djb2_lower", 4, b => Times(b, 5381, 33), true), new("djb2_xor", 4, b => Times(b, 5381, 33, true)), new("sdbm", 4, b => Times(b, 0, 65599)), new("sdbm_lower", 4, b => Times(b, 0, 65599), true), new("hash31", 4, b => Times(b, 0, 31)), new("hash31_lower", 4, b => Times(b, 0, 31), true), new("hash37_lower", 4, b => Times(b, 0, 37), true), new("hash131", 4, b => Times(b, 0, 131)),
            new("murmur3", 4, b => Murmur(b, 0)), new("murmur3_ff", 4, b => Murmur(b, 0xFFFFFFFF)), new("murmur3_wide", 4, b => Murmur(b, 0xFFFFFFFF), false, true),
        };
        static byte[] Bytes(Way w, string text)
        {
            if (w.Lower)
                text = text.ToLowerInvariant();
            return w.Wide ? Encoding.Unicode.GetBytes(text) : Encoding.UTF8.GetBytes(text);
        }
        public static ulong Value(Way w, string text) => w.Of(Bytes(w, text));

        /// <summary>The ways this program uses, and how many names were found by each.</summary>
        public readonly List<(Way way, int found)> Used = new(); readonly Dictionary<ulong, (Way way, Analysis.Str text)> of = new();
        public (string way, string text, int at)? Name(ulong v, int size) => size is 4 or 8 && of.TryGetValue(v, out var x) && x.way.Size == size ? (x.way.Name, x.way.Lower ? x.text.Text.ToLowerInvariant() : x.text.Text, x.text.At) : null; public int Count => of.Count; /// <summary>Which lines hold a text's number, by where the text is.</summary>
        public readonly Dictionary<int, List<int>> From = new(); public IEnumerable<string> Some(Way w, int n) => of.Values.Where(x => x.way == w).Select(x => x.text.Text).Take(n);

        /// <summary>numbers: what stands in the code. A way counts when it explains ten times more of them than chance would.</summary>
        public static Hashed In(Analysis a, CancellationToken stop)
        {
            var o = new Hashed();
            var texts = a.Strings.Where(s => s.Text.Length is > 2 and < 200).GroupBy(s => s.Text).Select(g => g.First()).ToList();
            if (texts.Count < 5)
                return o;
            var numbers = Numbers(a, stop);
            var lower = texts.Select(t => t.Text.ToLowerInvariant()).ToList();
            var found = new Dictionary<ulong, Analysis.Str>[Ways.Length];
            Parallel.For(0, Ways.Length, new ParallelOptions { CancellationToken = stop }, k =>
            {
                var w = Ways[k];
                var with = numbers[w.Size == 8 ? 1 : 0].set;
                var hits = new Dictionary<ulong, Analysis.Str>();
                for (int i = 0; i < texts.Count; i++)
                {
                    var t = w.Lower ? lower[i] : texts[i].Text;
                    ulong v = w.Of(w.Wide ? Encoding.Unicode.GetBytes(t) : Encoding.UTF8.GetBytes(t));
                    if (with.Contains(v))
                        hits.TryAdd(v, texts[i]);
                }
                double chance = w.Size == 8 ? 0 : (double)with.Count * texts.Count / uint.MaxValue;
                if (hits.Count >= (w.Size == 8 ? 1 : 6) && hits.Count > chance * 10)
                    found[k] = hits;
            });
            /* names without capitals come out the same in two ways: the one that explains more is meant */
            var taken = new HashSet<ulong>();
            foreach (int k in Enumerable.Range(0, Ways.Length).Where(k => found[k] != null).OrderByDescending(k => found[k].Count).ThenBy(k => k))
            {
                int more = 0;
                foreach (var (v, t) in found[k])
                    if (taken.Add(v))
                    {
                        o.of[v] = (Ways[k], t);
                        more++;
                    }
                if (more > 0)
                    o.Used.Add((Ways[k], more));
            }
            foreach (var (_, lines) in numbers)
                foreach (var (v, at) in lines)
                    if (o.of.TryGetValue(v, out var x))
                    {
                        if (!o.From.TryGetValue(x.text.At, out var l))
                            o.From[x.text.At] = l = new();
                        l.Add(at);
                    }
            foreach (var (t, l) in o.From)
            {
                l.Sort();
                if (a.StringAt(a.Base + t) is { } s)
                    s.Uses += l.Count;
            }
            return o;
        }

        /// <summary>Every whole number of four and of eight bytes that an instruction holds itself.</summary>
        static (HashSet<ulong> set, List<(ulong v, int at)> lines)[] Numbers(Analysis a, CancellationToken stop)
        {
            var all = new[] { (set: new HashSet<ulong>(), lines: new List<(ulong v, int at)>()), (new(), new()) };
            long from = a.Base, to = a.Base + a.Module.Size;
            Parallel.ForEach(a.Parts().Chunk(2000), new ParallelOptions { CancellationToken = stop }, () => new[] { new List<(ulong, int)>(), new List<(ulong, int)>() }, (parts, _, mine) =>
            {
                foreach (var (start, end) in parts)
                {
                    var d = Decoder.Create(a.Is64 ? 64 : 32, new ByteArrayCodeReader(a.Image, start, end - start), (ulong)(a.Base + start));
                    while (d.IP < (ulong)(a.Base + end))
                    {
                        d.Decode(out var i);
                        if (i.IsInvalid)
                            break;
                        int at = (int)((long)i.IP - a.Base);
                        for (int k = 0; k < i.OpCount; k++)
                            switch (i.GetOpKind(k))
                            {
                                case OpKind.Immediate32:
                                case OpKind.Immediate32to64:
                                    {
                                        ulong v = i.Immediate32;
                                        if (v > 0xFFFF && v < 0xFFFF0000 && (a.Is64 || (long)v < from || (long)v >= to))
                                            mine[0].Add((v, at));
                                        break;
                                    }
                                case OpKind.Immediate64:
                                    {
                                        ulong v = i.Immediate64;
                                        if (v >> 32 is not 0 and not uint.MaxValue)
                                            mine[1].Add((v, at));
                                        else
                                            mine[0].Add(((uint)v, at));
                                        break;
                                    }
                            }
                    }
                }
                return mine;
            }, mine => { lock (all) for (int k = 0; k < 2; k++) all[k].lines.AddRange(mine[k]); });
            foreach (var (set, lines) in all)
                foreach (var (v, _) in lines)
                    set.Add(v);
            return all;
        }
        /// <summary>The name an instruction holds as a number.</summary>
        public (string way, string text, int at)? Name(in Instruction i)
        {
            for (int k = 0; k < i.OpCount; k++)
                if (i.GetOpKind(k) is var kind and (OpKind.Immediate32 or OpKind.Immediate32to64 or OpKind.Immediate64) && (kind == OpKind.Immediate64 ? Name(i.Immediate64, 8) ?? Name((uint)i.Immediate64, 4) : Name(i.Immediate32, 4)) is { } n)
                    return n;
            return null;
        }
    }
}
