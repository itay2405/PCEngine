using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// What finds a place again after the game was updated and everything in its file moved: a pattern of the code there, or, for data,
    /// of an instruction that uses it. Build says which version of the file the offset belongs to.
    /// </summary>
    public sealed class Anchor
    {
        public string Build
        {
            get; set;
        }
        public string Sign
        {
            get; set;
        } /// <summary>The pattern finds an instruction that names the place, not the place itself.</summary>
        public bool Via
        {
            get; set;
        }
        /// <summary>A file's version as its header has it: when it was linked and how big it is in memory.</summary>
        public static string BuildOf(Proc p, Module m)
        {
            try
            {
                long pe = m.Base + p.I32(m.Base + 0x3C);
                return $"{p.I32(pe + 8):X8}-{p.I32(pe + 80):X}";
            }
            catch (BadAddress) { return null; }
        }
        /// <summary>The same for a file that was read from disk.</summary>
        public static string BuildOf(byte[] image)
        {
            int I(int at) => at >= 0 && at + 4 <= image.Length ? BitConverter.ToInt32(image, at) : 0;
            int pe = I(0x3C);
            return $"{I(pe + 8):X8}-{I(pe + 80):X}";
        }
        public static Anchor Of(Proc p, Module m, Analysis a, long at)
        {
            var o = new Anchor { Build = BuildOf(p, m) };
            if (a == null || o.Build == null)
                return o;
            if (a.IsCode((int)(at - m.Base)))
            {
                o.Sign = Code.Signature(p, m, at);
                return o;
            }
            foreach (var (from, kind) in a.RefsTo(at).Where(r => r.kind != RefKind.Data).Take(12))
                if (Code.Signature(p, m, from) is { } s && Target(p, from, at) == at)
                {
                    o.Sign = s;
                    o.Via = true;
                    return o;
                }
            return o;
        }
        /// <summary>The address an instruction names; among several, the one asked for.</summary>
        static long Target(Proc p, long line, long wanted = 0)
        {
            var i = Code.Decode(p, line, 1).FirstOrDefault();
            if (i.IsInvalid || i.Length == 0)
                return 0;
            var o = new List<long>();
            if (i.IsIPRelativeMemoryOperand)
                o.Add((long)i.IPRelativeMemoryAddress);
            else if (i.MemoryDisplacement64 != 0 && Enumerable.Range(0, i.OpCount).Any(k => i.GetOpKind(k) == OpKind.Memory))
                o.Add((long)i.MemoryDisplacement64);
            for (int k = 0; k < i.OpCount; k++)
                if (i.GetOpKind(k) is OpKind.Immediate32 or OpKind.Immediate64)
                    o.Add((long)i.GetImmediate(k));
            if (i.IsCallNear || i.IsJmpNear || i.IsJccShortOrNear)
                o.Add((long)i.NearBranchTarget);
            return wanted != 0 && o.Contains(wanted) ? wanted : o.FirstOrDefault();
        }
        /// <summary>Where the place is in this version of the file; 0 when that can't be said for sure.</summary>
        public long Find(Proc p, Module m)
        {
            if (Sign == null)
                return 0;
            var l = p.ScanAll(m, Sign, 2);
            if (l.Count != 1)
                return 0;
            long at = Via ? Target(p, l[0]) : l[0];
            return at >= m.Base && at < m.Base + m.Size ? at : 0;
        }
    }
}
