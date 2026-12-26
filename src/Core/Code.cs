using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    /// <summary>Machine code: reading it, finding function bounds, callers, and signatures that survive a game update.</summary>
    public static class Code
    {
        public static List<Instruction> Decode(Proc p, long at, int count, int maxBytes = 0)
        {
            var o = new List<Instruction>();
            int want = maxBytes > 0 ? maxBytes : count * 15;
            var b = new byte[want];
            int n = p.ReadSome(at, b, want);
            var d = Decoder.Create(p.Is64 ? 64 : 32, new ByteArrayCodeReader(b, 0, n), (ulong)at);
            while (o.Count < count && d.IP < (ulong)(at + n))
            {
                d.Decode(out var i);
                if (i.IsInvalid)
                {
                    if (d.LastError == DecoderError.NoMoreBytes)
                        break;
                }
                o.Add(i);
                if (i.Length == 0)
                    break;
            }
            return o;
        }

        sealed class Resolver : ISymbolResolver
        {
            public Func<long, string> Name;
            public bool TryGetSymbol(in Instruction i, int op, int iop, ulong a, int size, out SymbolResult s)
            {
                var n = a > 0x10000 ? Name((long)a) : null;
                s = n == null ? default : new SymbolResult(a, n);
                return n != null;
            }
        }

        public static string Text(Instruction i, Func<long, string> name = null)
        {
            var f = Writer(name);
            var s = new StringOutput();
            f.Format(i, s);
            return s.ToStringAndReset();
        }
        /// <summary>Writes instructions the way PCEngine shows them.</summary>
        public static IntelFormatter Writer(Func<long, string> name = null)
        {
            var f = name == null ? new IntelFormatter() : new IntelFormatter(new Resolver { Name = name });
            f.Options.HexSuffix = "";
            f.Options.HexPrefix = "0x";
            f.Options.SpaceAfterOperandSeparator = true;
            f.Options.SmallHexNumbersInDecimal = true;
            f.Options.MemorySizeOptions = MemorySizeOptions.Minimal;
            f.Options.UppercaseHex = true;
            f.Options.RipRelativeAddresses = false;
            f.Options.BranchLeadingZeros = false;
            return f;
        }

        /// <summary>Where an instruction jumps, calls or points, when that is written in the instruction itself. 0 otherwise.</summary>
        public static long Target(Instruction i) => i.IsCallNear || i.IsJmpShortOrNear || i.IsJccShortOrNear ? (long)i.NearBranchTarget : i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : 0;

        /// <summary>
        /// A data breakpoint reports the instruction after the one that did it. This finds that one: it must end where the
        /// report points, and use memory; the one whose operands add up to the watched address wins.
        /// </summary>
        public static Instruction Before(Proc p, long next, Registers r, long watched)
        {
            // reading from the start of the function can't land inside an instruction
            var (start, end) = Function(p, next - 1);
            if (start != 0 && next - start < 0x10000)
                foreach (var i in Decode(p, start, 20000, (int)(next - start)))
                    if ((long)i.NextIP == next && !i.IsInvalid)
                        return i;
            Instruction best = default;
            int score = -1;
            for (int back = 1; back <= 15; back++)
            {
                var i = Decode(p, next - back, 1, back).FirstOrDefault();
                if (i.Length != back || i.IsInvalid)
                    continue;
                bool mem = Enumerable.Range(0, i.OpCount).Any(k => i.GetOpKind(k) is OpKind.Memory or OpKind.MemoryESRDI or OpKind.MemoryESEDI or OpKind.MemorySegRSI or OpKind.MemorySegESI);
                int s = mem ? 1 : 0;
                if (mem && r != null)
                    for (int k = 0; k < i.OpCount; k++)
                        if (i.GetOpKind(k) == OpKind.Memory && Address(i, r) is var a && watched >= a && watched < a + Math.Max(1, i.MemorySize.GetSize()))
                            s = 3;
                if (s > score || s == score && s == 3 && p.U8(next - back) is (0xF2 or 0xF3 or 0x66 or (>= 0x40 and <= 0x4F)))
                {
                    score = s;
                    best = i;
                } // with its prefix, the same instruction is one byte longer
            }
            return best;
        }

        /// <summary>The address an instruction's memory operand means with these registers.</summary>
        public static long Address(Instruction i, Registers r)
        {
            if (i.IsIPRelativeMemoryOperand)
                return (long)i.IPRelativeMemoryAddress;
            var a = (long)i.MemoryDisplacement64 + Reg(i.MemoryBase, r) + Reg(i.MemoryIndex, r) * i.MemoryIndexScale;
            return r.Is64 ? a : (uint)a;
        }
        static long Reg(Register x, Registers r) => x == Register.None ? 0 : r.R[x.GetFullRegister() - Register.RAX];

        // ---- functions ----

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Proc, Dictionary<long, int[]>> tables = new();

        /// <summary>The start and end of the function around an address. 64-bit programs list theirs; elsewhere the padding between functions shows it. (0, 0) when unknown.</summary>
        public static (long start, long end) Function(Proc p, long at)
        {
            var m = p.Modules().FirstOrDefault(x => at >= x.Base && at < x.Base + x.Size);
            if (m != null && p.Is64)
            {
                var map = tables.GetOrCreateValue(p);
                int[] t;
                lock (map)
                    if (!map.TryGetValue(m.Base, out t))
                        map[m.Base] = t = Table(p, m);
                int rva = (int)(at - m.Base), lo = 0, hi = t.Length / 3 - 1;
                while (lo <= hi)
                {
                    int mid = (lo + hi) / 2;
                    if (rva < t[mid * 3])
                        hi = mid - 1;
                    else if (rva >= t[mid * 3 + 1])
                        lo = mid + 1;
                    else
                    {
                        int start = t[mid * 3], end = t[mid * 3 + 1], info = t[mid * 3 + 2];
                        for (int k = 0; k < 32 && p.TryRead(m.Base + info, 4, out var u) && (u[0] >> 3 & 4) != 0; k++) // a piece chained to its function
                        {
                            int codes = (u[2] + 1) & ~1;
                            if (!p.TryRead(m.Base + info + 4 + codes * 2, 12, out var c))
                                break;
                            start = BitConverter.ToInt32(c, 0);
                            info = BitConverter.ToInt32(c, 8);
                        }
                        return (m.Base + start, m.Base + Math.Max(end, start + 1));
                    }
                }
            }
            if (at < 0x10000)
                return (0, 0);
            if (p.Bounds?.Invoke(at) is { start: not 0 } known)
                return known; // look back for padding or a return followed by padding
            const int back = 0x4000;
            var b = new byte[back + 0x4000];
            long from = Math.Max(0x10000, at - back);
            int skip = (int)(at - from);
            for (int got; skip > 0 && (got = p.ReadSome(from, b, skip)) < skip;)
            {
                from = Math.Min(at, (from + got | 0xFFF) + 1);
                skip = (int)(at - from);
            } // only what is joined to the line without a hole
            int n = p.ReadSome(from, b, skip + 0x4000);
            if (n <= skip)
                return (0, 0);
            bool Gap(int k)
            {
                if (b[k - 1] != 0xCC || b[k - 2] != 0xCC)
                    return false;
                if ((from + k) % 16 == 0)
                    return true;
                int r = k;
                while (r > 0 && b[r - 1] == 0xCC)
                    r--;
                return k - r > 3 || r > 0 && b[r - 1] == 0xC3 || r > 2 && b[r - 3] == 0xC2;
            } // numbers can hold these bytes too
            bool Behind(int k)
            {
                if (p.Is64 || (from + k) % 16 != 0 || k < 12)
                    return false;
                for (int i = 1; i <= 3; i++)
                    if (BitConverter.ToUInt32(b, k - 4 * i) is var v && (v < from || v >= from + k))
                        return false;
                return true;
            } /* right behind the table of a switch there is no padding */
            int s = skip;
            while (s > 1 && !Gap(s) && !Behind(s) && !(b[s - 1] is 0xCC or 0x90 && (b[s - 2] == 0xC3 || s > 3 && b[s - 4] == 0xC2)))
                s--;
            int e = skip;
            var d = Decoder.Create(p.Is64 ? 64 : 32, new ByteArrayCodeReader(b, s, n - s), (ulong)s);
            for (; e + 1 < n; e++)
                if (b[e] == 0xCC && b[e + 1] == 0xCC)
                {
                    while ((int)d.IP < e)
                    {
                        d.Decode(out var step);
                        if (step.Length == 0)
                            break;
                    }
                    if ((int)d.IP <= e)
                        break;
                    e = (int)d.IP - 1;
                }
            return s <= 1 ? (0, 0) : (from + s, from + e);
        }

        /// <summary>The entry a 64-bit module keeps about the code at an address: where the piece starts, ends, and how to unwind it.</summary>
        internal static (int start, int end, int info)? Unwind(Proc p, Module m, long at)
        {
            var map = tables.GetOrCreateValue(p);
            int[] t;
            lock (map)
                if (!map.TryGetValue(m.Base, out t))
                    map[m.Base] = t = Table(p, m);
            int rva = (int)(at - m.Base), lo = 0, hi = t.Length / 3 - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (rva < t[mid * 3])
                    hi = mid - 1;
                else if (rva >= t[mid * 3 + 1])
                    lo = mid + 1;
                else
                    return (t[mid * 3], t[mid * 3 + 1], t[mid * 3 + 2]);
            }
            return null;
        }

        static int[] Table(Proc p, Module m)
        {
            try
            {
                int pe = p.I32(m.Base + 0x3C), rva = p.I32(m.Base + pe + 24 + 112 + 3 * 8), size = p.I32(m.Base + pe + 24 + 112 + 3 * 8 + 4);
                if (rva == 0 || size <= 0)
                    return Array.Empty<int>();
                var b = p.Read(m.Base + rva, size / 12 * 12);
                var t = new int[b.Length / 4];
                Buffer.BlockCopy(b, 0, t, 0, b.Length);
                int n = t.Length;
                while (n >= 3 && t[n - 3] == 0)
                    n -= 3;
                Array.Resize(ref t, n);
                return t;
            }
            catch (BadAddress) { return Array.Empty<int>(); }
        }

        /// <summary>
        /// Who called whom, newest first. 64-bit code is unwound with the program's own tables; where there are none, the
        /// rest of the stack is searched for addresses that sit right after a call (marked as guesses).
        /// </summary>
        public static List<(long ip, bool guess)> Stack(Proc p, Registers r, int max = 48) => Frames(p, r, max).Select(f => (f.R.Ip, f.Guess)).ToList();
        /// <summary>The same with each function's registers as they were at its call.</summary>
        public static List<(Registers R, bool Guess)> Frames(Proc p, Registers r, int max = 48)
        {
            var o = new List<(Registers, bool)> { (r, false) };
            int ptr = p.PtrSize;
            var map = p.Map();
            var last = r;
            while (o.Count < max && Threads.Caller(p, last) is { } up && up.Ip != 0)
            {
                if (map.At(up.Ip)?.Code != true)
                    break;
                o.Add((up, false));
                if (up.Sp <= last.Sp)
                    break;
                last = up;
            }
            if (o.Count > 1 && p.Modules().Any(m => last.Ip >= m.Base && last.Ip < m.Base + m.Size))
                return o; // reached the thread's start
            if (!p.Is64)
            {
                // the frame pointer leads to the caller only once this function has set its own up; before that (or when it never does) the nearest return address is it
                var (f0, _) = Function(p, r.Ip);
                bool own = f0 != 0 && r.Ip >= f0 + 3 && p.TryRead(f0, 3, out var pre) && pre[0] == 0x55 && pre[1] == 0x8B && pre[2] == 0xEC;
                if (!own)
                    for (int k = 0; k < 0x400; k += 4)
                        if (p.TryRead(r.Sp + k, 4, out var w) && BitConverter.ToUInt32(w, 0) is var v && map.At(v)?.Code == true && AfterCall(p, v))
                        {
                            o.Add((new Registers { Ip = v, R = { [4] = r.Sp + k + 4, [5] = r.R[5] } }, !(f0 == r.Ip && k == 0)));
                            break;
                        }
                        else if (f0 == r.Ip)
                            break;
            }
            if (!p.Is64)
                for (long bp = r.R[5]; o.Count < max && bp > r.Sp - 8 && p.TryRead(bp, 8, out var f);)
                {
                    long back = BitConverter.ToUInt32(f, 4), next = BitConverter.ToUInt32(f, 0);
                    if (map.At(back)?.Code != true || !AfterCall(p, back))
                        break;
                    o.Add((new Registers { Ip = back, R = { [4] = bp + 8, [5] = next } }, false));
                    if (next <= bp)
                        break;
                    bp = next;
                }
            if (!p.Is64 && o.Count > 2)
                return o;
            var b = new byte[0x4000];
            int n = p.ReadSome(last.Sp, b, b.Length);
            var (s0, _) = Function(p, last.Ip);
            bool sure = s0 == last.Ip; // on a function's first instruction the return address is on top
            for (int i = 0; i + ptr <= n && o.Count < max; i += ptr)
            {
                long v = ptr == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i);
                if (map.At(v)?.Code != true)
                    continue;
                if (AfterCall(p, v) && !o.Any(q => q.Item1.Ip == v))
                    o.Add((new Registers { Is64 = p.Is64, Ip = v, R = { [4] = last.Sp + i + ptr } }, !(sure && i == 0)));
            }
            return o;
        }
        static bool AfterCall(Proc p, long v)
        {
            for (int k = 2; k <= 7; k++)
            {
                var i = Decode(p, v - k, 1, k).FirstOrDefault();
                if (i.Length == k && i.FlowControl is FlowControl.Call or FlowControl.IndirectCall && i.Length == k)
                    return true;
            }
            return false;
        }

        // ---- signatures ----

        /// <summary>
        /// The shortest byte pattern that finds this instruction and nothing else in its module, with every byte a game
        /// update is likely to move (jump distances, addresses) left open. Where the code after it is there more than once,
        /// the code before it is taken in too: a | then stands before the instruction. Null when all of that isn't unique.
        /// </summary>
        public static string Signature(Proc p, Module m, long at)
        {
            const int most = 96, many = 4000;
            var after = new List<int>();
            int own = 0;
            List<long> same = null, few = null;
            bool Inside(long v) => v >= m.Base && v < m.Base + m.Size;
            // the bytes of an instruction, -1 for one that may change
            List<int> Of(Instruction i)
            {
                var b = p.Read((long)i.IP, i.Length);
                var o = b.Select(x => (int)x).ToList();
                var d = Decoder.Create(p.Is64 ? 64 : 32, new ByteArrayCodeReader(b), i.IP);
                d.Decode(out var again);
                var c = d.GetConstantOffsets(again);
                if (c.HasDisplacement && (i.IsIPRelativeMemoryOperand || Inside((long)i.MemoryDisplacement64)))
                    for (int k = 0; k < c.DisplacementSize; k++)
                        o[c.DisplacementOffset + k] = -1;
                if (c.HasImmediate && (i.IsCallNear || i.IsJmpNear || i.IsJccNear || c.ImmediateSize >= 4 && Inside(c.ImmediateSize == 8 ? (long)i.GetImmediate(i.OpCount - 1) : (uint)i.GetImmediate(i.OpCount - 1))))
                    for (int k = 0; k < c.ImmediateSize; k++)
                        o[c.ImmediateOffset + k] = -1;
                return o;
            }
            string Text(IEnumerable<int> l) => string.Join(" ", l.Select(x => x < 0 ? "??" : x.ToString("X2")));
            bool Fits(long there, List<int> l) => p.TryRead(there, l.Count, out var b) && !l.Where((x, k) => x >= 0 && b[k] != x).Any();
            foreach (var i in Decode(p, at, 40))
            {
                if (i.IsInvalid)
                    break;
                int from = after.Count;
                var more = Of(i);
                after.AddRange(more);
                if (after.Count < 5)
                    continue;
                if (same != null)
                    same.RemoveAll(x => !Fits(x + from, more));
                else
                {
                    var l = p.ScanAll(m, Text(after), many + 1);
                    if (l.Count == 0)
                        return null;
                    if (l.Count <= many)
                    {
                        same = l.Where(x => x != at).ToList();
                        few = same.ToList();
                        own = after.Count;
                    }
                }
                if (same?.Count == 0)
                    return Text(after);
                if (after.Count > most)
                    break;
            }
            if (same == null || Function(p, at).start is not (> 0 and var start) || at - start > 0x4000)
                return null;
            var before = Decode(p, start, 6000, (int)(at - start)).TakeWhile(i => (long)i.IP < at).ToList();
            if (before.Count == 0 || (long)before[^1].NextIP != at)
                return null;
            // with little after it when that will do: a long pattern breaks sooner with an update
            var head = new List<int>();
            string far = null;
            for (int k = before.Count - 1; k >= 0 && head.Count < most; k--)
            {
                var more = Of(before[k]);
                head.InsertRange(0, more);
                int n = head.Count;
                few.RemoveAll(x => !Fits(x - n, more));
                same.RemoveAll(x => !Fits(x - n, more));
                if (few.Count == 0)
                    return Text(head) + " | " + Text(after.Take(own));
                if (same.Count == 0)
                    far ??= Text(head) + " | " + Text(after);
            }
            return far;
        }
    }
}
