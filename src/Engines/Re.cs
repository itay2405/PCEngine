using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Capcom's RE Engine: reads the game's own type database from outside, so classes, fields and functions have the names their makers used.
    /// Versions 67 (Devil May Cry 5) to 84. Layouts from REFramework's shared/sdk (MIT, praydog). Nothing is started in the game.
    /// </summary>
    public sealed class ReView : IEngine
    {
        const int Static = 0x10, Literal = 0x40; readonly Proc p; readonly object gate = new(); readonly long tdb, statics, typesAt; readonly int version, count, typeSize, bits; readonly bool v67, v69; readonly byte[] types, impls, fields, fieldImpls, methods, methodImpls, pars, strings, bytes, consts;
        readonly int methodSize; readonly string[] names; readonly Dictionary<string, int> byName = new(); List<ClassInfo> all; readonly ConcurrentDictionary<long, ClassInfo> known = new(); long codeBase = -1; Dictionary<long, string> codes; readonly Dictionary<long, GameMethod> starts = new();
        public string Title => "RE Engine"; public string About => $"RE Engine, type database {version}, {count:N0} types";

        /// <summary>Null when this isn't one of Capcom's games.</summary>
        public static ReView For(Proc p)
        {
            long vm = 0;
            foreach (var pat in new[] { "48 8B 0D ?? ?? ?? ?? BA FF FF FF FF E8", "48 8B 0D ?? ?? ?? ?? 83 CA FF E8" }) // what asks for the current thread's record passes the engine's VM: the most used global of these
            {
                var hit = p.ScanAll(p.Main, pat, 4000).Select(h => p.Rip(h, 3, 7)).GroupBy(x => x).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (hit != null && hit.Count() > 10 && p.TryRead(hit.Key, 8, out var q))
                {
                    vm = BitConverter.ToInt64(q);
                    break;
                }
            }
            if (vm == 0)
                return null;
            var b = new byte[0x20000];
            int n = p.ReadSome(vm, b, b.Length);
            for (int i = 0x30; i + 8 <= n; i += 8)
            {
                long t = BitConverter.ToInt64(b, i);
                if (t > 0x10000 && (t & 7) == 0 && p.TryRead(t, 8, out var m) && BitConverter.ToUInt32(m) == 0x424454)
                    return new ReView(p, t, BitConverter.ToInt64(b, i - 0x30));
            }
            return null;
        }

        ReView(Proc p, long tdb, long statics)
        {
            this.p = p;
            this.tdb = tdb;
            this.statics = statics;
            version = p.I32(tdb + 4);
            if (version is not (67 or >= 69 and <= 71 or 73 or 74 or 78 or >= 81 and <= 84))
                throw new NotSupportedException($"its type database has version {version}, which PCEngine doesn't know yet.");
            var h = p.Read(tdb, 0x100);
            int N(int i) => BitConverter.ToInt32(h, i * 4);
            v67 = version == 67;
            v69 = version is >= 69 and <= 71 && version < 71;
            bits = version < 71 ? 18 : version < 74 ? 19 : 20;
            // the header is a list of counts, then a list of tables; newer versions put a count or two more in between
            count = N(version is >= 73 ? 2 : 3);
            int more = version >= 74 ? 1 : 0, nMethods = N(4 + more), nFields = N(5 + more), at = v67 ? 0x50 : version < 74 ? 0x60 : 0x68;
            long T(int i) => BitConverter.ToInt64(h, at + i * 8);
            typesAt = T(0);
            if (count is < 2 or > 4000000)
                throw new NotSupportedException("its type database isn't laid out as expected.");
            if (v67)
            {
                typeSize = 0x78;
                if (!Counts(0x78, 17))
                    typeSize = 0x80;
                if (!Counts(typeSize, 17))
                    throw new NotSupportedException("its type database isn't laid out as expected."); // the first Resident Evil 3 has larger records of the same version
                types = Big(typesAt, count, typeSize);
                methods = Big(T(1), nMethods, methodSize = 0x20);
                fields = Big(T(2), nFields, 0x18);
                consts = Big(T(6), N(11), 4);
                strings = Big(T(9), N(16), 1);
                bytes = Big(T(10), N(17), 1);
            }
            else
            {
                typeSize = version is 71 or 73 ? 0x48 : 0x50;
                if (!Counts(typeSize, v69 ? 18 : 19))
                    throw new NotSupportedException("its type database isn't laid out as expected.");
                int pool = version >= 82 ? 22 : version >= 74 ? 21 : 20, late = version == 69 ? 0 : 1;
                types = Big(typesAt, count, typeSize);
                impls = Big(T(1), N(6 + more), 0x30);
                methods = Big(T(2), nMethods, methodSize = v69 ? 0x10 : 0xC);
                methodImpls = Big(T(3), N(8 + more), 0xC);
                fields = Big(T(4), nFields, 8);
                fieldImpls = Big(T(5), N(7 + more), 0xC);
                pars = Big(T(9), N(12 + more), 0xC);
                consts = Big(T(11), N(14 + more), 4);
                strings = Big(T(13 + late), N(pool), 1);
                bytes = Big(T(14 + late), N(pool + 1), 1);
            }
            names = new string[count];
            for (int t = 1; t < count; t++)
                if (Name(t) is { Length: > 0 } n)
                    byName.TryAdd(n, t);
        }
        /// <summary>Every record starts with its own number, which tells whether a record's size is right.</summary>
        bool Counts(int size, int bits)
        {
            for (int i = 1; i < Math.Min(count, 40); i++)
                if (!p.TryRead(typesAt + (long)i * size, 8, out var b) || (BitConverter.ToUInt64(b) & ((1UL << bits) - 1)) != (ulong)i)
                    return false;
            return true;
        }
        byte[] Big(long at, long n, int size)
        {
            long total = n * size;
            if (at == 0 || total is < 0 or > 1 << 30)
                throw new NotSupportedException("its type database isn't laid out as expected.");
            var b = new byte[total];
            for (long o = 0; o < total; o += 1 << 20)
            {
                int part = (int)Math.Min(1 << 20, total - o);
                p.Read(at + o, part).CopyTo(b, o);
            }
            return b;
        }

        // ---- records ----

        static int Bits(ulong v, int at, int n) => (int)(v >> at & (1UL << n) - 1); ulong Q(int t, int o) => BitConverter.ToUInt64(types, t * typeSize + o); int I(int t, int o) => BitConverter.ToInt32(types, t * typeSize + o); static int I(byte[] b, long o) => o >= 0 && o + 4 <= b.Length ? BitConverter.ToInt32(b, (int)o) : 0; static ushort S(byte[] b, long o) => o >= 0 && o + 2 <= b.Length ? BitConverter.ToUInt16(b, (int)o) : (ushort)0;
        string Str(int o)
        {
            if (o <= 0 || o >= strings.Length)
                return "";
            int e = Array.IndexOf(strings, (byte)0, o);
            return Encoding.UTF8.GetString(strings, o, (e < 0 ? strings.Length : e) - o);
        }
        int Parent(int t) => v67 ? Bits(Q(t, 0), 30, 17) : v69 ? Bits(Q(t, 0), 18, 18) : Bits(Q(t, 0), 19, 19); int Outer(int t) => v67 ? Bits(Q(t, 0), 47, 17) : v69 ? Bits(Q(t, 0), 36, 18) : Bits(Q(t, 0), 38, 19); long Impl(int t) => 0x30L * (v69 ? Bits(Q(t, 8), 36, 18) : Bits(Q(t, 8), 38, 18));
        bool IsValue(int t) => (v67 ? types[t * typeSize + 0x26] : v69 ? Bits(Q(t, 0), 61, 3) : (uint)I(t, 0x2C) >> 26 & 7) == 5; long Vt(int t)
        {
            long v = p.ReadPtr(typesAt + (long)t * typeSize + (v67 ? typeSize - 8 : v69 ? 0x48 : 0x40));
            return v;
        }
        long Id(int t) => typesAt + (long)t * typeSize; int Index(long id) => (int)((id - typesAt) / typeSize);
        string Name(int t, int deep = 0)
        {
            if (t <= 0 || t >= count)
                return null;
            if (names[t] != null)
                return names[t];
            int o = v67 ? I(t, 0x18) : I(impls, Impl(t)), s = v67 ? I(t, 0x1C) : I(impls, Impl(t) + 4);
            if (version == 84)
            {
                ulong both = (uint)o | (ulong)(uint)s << 32;
                o = Bits(both, 0, 28);
                s = Bits(both, 28, 28);
            }
            var n = Str(o);
            if (n == "")
                return names[t] = "";
            int d = Outer(t);
            return names[t] = d > 0 && d != t && deep < 8 && Name(d, deep + 1) is { Length: > 0 } outer ? outer + "." + n : Str(s) is { Length: > 0 } space ? space + "." + n : n;
        }
        IEnumerable<(string name, int offset, int flags, int type, int init)> Fields(int t)
        {
            if (v67)
            {
                bool wide = typeSize == 0x80;
                int first = wide ? I(t, 0x40) : I(t, 0x3C) >> 12 & 0x7FFFF, n = wide ? I(t, 0x44) : I(t, 0x3C) & 0xFFF;
                for (long b = first * 0x18L; n-- > 0 && b + 0x18 <= fields.Length; b += 0x18)
                    yield return (Str(I(fields, b + 8)), I(fields, b + 0x10), S(fields, b + 0xC), Bits(BitConverter.ToUInt64(fields, (int)b), 17, 17), S(fields, b + 0xE));
                yield break;
            }
            int from = v69 ? I(t, 0x2C) : Bits(Q(t, 0x20), 44, bits), many = v69 ? I(impls, Impl(t) + 0x14) : I(impls, Impl(t) + 0x14) >> 1 & 0xFFFFFF;
            for (long b = from * 8L; many-- > 0 && b + 8 <= fields.Length; b += 8)
            {
                ulong f = BitConverter.ToUInt64(fields, (int)b);
                long i = 12L * Bits(f, v69 ? 18 : 19, v69 ? 20 : 19);
                if (v69)
                    yield return (Str(I(fieldImpls, i + 8) & 0x3FFFFFFF), Bits(f, 38, 26), S(fieldImpls, i + 2), I(fieldImpls, i + 4) & 0x3FFFF, I(fieldImpls, i + 4) >>> 18 | I(fieldImpls, i + 8) >>> 30 << 14);
                else
                    yield return (Str(I(fieldImpls, i + 8) & 0xFFFFFFF), I(fieldImpls, i + 4) & 0x3FFFFFF, S(fieldImpls, i + 2) >> 1, Bits(f, 38, 19), I(fieldImpls, i + 4) >>> 26 | I(fieldImpls, i + 8) >>> 28 << 6 | Bits(f, 57, 6) << 10);
            }
        }
        /// <summary>A type as PCEngine's other readers would say it: numbers by their size, lists of names by the number underneath.</summary>
        (string name, Kind kind, int size) Of(int t)
        {
            var n = Name(t) ?? "?";
            switch (n)
            {
                case "System.Void":
                    return (n, Kind.Auto, 0);
                case "System.Boolean":
                case "System.Byte":
                case "System.SByte":
                    return (n, Kind.Byte, 1);
                case "System.Int16":
                case "System.UInt16":
                case "System.Char":
                    return (n, Kind.Int16, 2);
                case "System.Int32":
                case "System.UInt32":
                    return (n, Kind.Int32, 4);
                case "System.Int64":
                case "System.UInt64":
                    return (n, Kind.Int64, 8);
                case "System.Single":
                    return (n, Kind.Float, 4);
                case "System.Double":
                    return (n, Kind.Double, 8);
                case "System.IntPtr":
                case "System.UIntPtr":
                    return (n, Kind.Pointer, 8);
            }
            if (t <= 0 || t >= count || !IsValue(t))
                return (n, Kind.Pointer, 8);
            if (Name(Parent(t)) == "System.Enum")
                foreach (var f in Fields(t))
                    if ((f.flags & Static) == 0)
                        return (n, Of(f.type).kind, Of(f.type).size);
            return (n, Kind.Auto, v67 ? I(t, 0x2C) : I(impls, Impl(t) + 8));
        }

        // ---- classes ----

        public bool Foreign(string module) => module is "System" or "via";
        public List<ClassInfo> Classes()
        {
            lock (gate)
                return all ??= Enumerable.Range(1, count - 1).Where(t => !string.IsNullOrEmpty(Name(t))).Select(t => new ClassInfo { Id = Id(t), Name = Name(t), Parent = Name(Parent(t)) is { Length: > 0 } s ? s : null, Module = Name(t).Split('.')[0] }).ToList();
        }
        /// <summary>Where an object's own fields begin: the engine keeps that in front of the class's table of functions.</summary>
        int Start(int t)
        {
            if (IsValue(t))
                return 0;
            for (int k = t, n = 0; k > 0 && n < 32; k = Parent(k), n++)
                if (Vt(k) is var v && v > 0x10000 && p.TryRead(v - 8, 4, out var b) && BitConverter.ToInt32(b) is >= 0 and < 0x100000 and var s)
                    return s;
            return 0x10;
        }
        public ClassInfo Get(long id)
        {
            if (known.TryGetValue(id, out var have))
                return have;
            lock (gate)
            {
                int t = Index(id);
                if (t <= 0 || t >= count || Id(t) != id)
                    return null;
                int start = Start(t);
                bool whole = true;
                var c = new ClassInfo { Id = id, Name = Name(t), Parent = Name(Parent(t)) is { Length: > 0 } s ? s : null, Module = Name(t).Split('.')[0], Fields = new() };
                for (int k = t, n = 0; k > 0 && n < 64; k = Parent(k), n++)
                {
                    long own = statics == 0 || !p.TryRead(statics + 8L * k, 8, out var sb) ? 0 : BitConverter.ToInt64(sb);
                    foreach (var f in Fields(k))
                    {
                        if ((f.flags & Literal) != 0)
                            continue;
                        bool fixed_ = (f.flags & Static) != 0;
                        var (type, kind, _) = Of(f.type);
                        if (fixed_ && own == 0)
                            whole = false;
                        c.Fields.Add(new Field { Name = f.name.StartsWith('<') && f.name.EndsWith("k__BackingField") ? f.name[1..f.name.IndexOf('>')] : f.name, Type = type, Kind = kind, Offset = fixed_ ? f.offset : start + f.offset, Static = fixed_, At = fixed_ && own != 0 ? own + f.offset : 0, Owner = Last(Name(k)), Target = kind == Kind.Pointer && byName.ContainsKey(type) ? type : null, Names = f.type > 0 && f.type < count && Name(Parent(f.type)) == "System.Enum" ? Id(f.type) : 0 });
                    }
                }
                c.Fields = c.Fields.OrderBy(f => f.Static).ThenBy(f => f.Offset).ToList();
                if (whole)
                    known[id] = c;
                return c;
            }
        }
        static string Last(string n) => n?[(n.LastIndexOf('.') + 1)..];
        public long ClassAt(long obj)
        {
            if ((obj & 7) != 0 || !p.TryRead(obj, 8, out var a) || BitConverter.ToInt64(a) is var v && (v < 0x10000 || (v & 7) != 0) || !p.TryRead(v, 8, out var b))
                return 0;
            long d = BitConverter.ToInt64(b) - typesAt;
            return d > 0 && d % typeSize == 0 && d / typeSize < count ? typesAt + d : 0;
        }
        public List<long> Instances(long id, int max)
        {
            int want = Index(id);
            var vts = new HashSet<long>();
            for (int t = 1; t < count; t++)
            {
                int k = t, n = 0;
                while (k > 0 && k != want && n++ < 64)
                    k = Parent(k);
                if (k == want && Vt(t) is var v && v > 0x10000)
                    vts.Add(v);
            }
            var stacks = p.Map().Where(r => r.Thread != 0).ToList();
            return Engines.Holding(p, vts, max, false, a => (a < typesAt || a >= typesAt + (long)count * typeSize) && !stacks.Any(s => a >= s.Base && a < s.Base + s.Size) && ClassAt(a) != 0 && p.TryRead(a + 8, 4, out var refs) && BitConverter.ToInt32(refs) != 0).Select(x => x.at).ToList(); // an object counts who uses it; without that it is only a pointer to the table
        }
        Dictionary<long, (int t, string name)> fixedAt;
        public Field StaticAt(long at)
        {
            if (statics == 0)
                return null;
            if (fixedAt == null)
            {
                var o = new Dictionary<long, (int, string)>();
                var own = p.Read(statics, count * 8);
                for (int t = 1; t < count; t++)
                    if (BitConverter.ToInt64(own, t * 8) is var a && a > 0x10000 && !Foreign(Name(t)?.Split('.')[0]))
                        foreach (var f in Fields(t))
                            if ((f.flags & (Static | Literal)) == Static)
                                o.TryAdd(a + f.offset, (t, f.name));
                fixedAt = o;
            }
            return fixedAt.TryGetValue(at, out var x) ? new Field { Name = x.name, Owner = Name(x.t), Static = true, At = at, Kind = Kind.Pointer } : null;
        }
        /// <summary>What the game keeps one of: its managers, which lead to nearly everything else. The ones with a fixed place, by name.</summary>
        public List<(string name, long at)> Roots()
        {
            var o = new List<(string, long)>();
            if (statics == 0)
                return o;
            var own = p.Read(statics, count * 8);
            for (int t = 1; t < count; t++)
                if (BitConverter.ToInt64(own, t * 8) is var at && at > 0x10000 && !Foreign(Name(t)?.Split('.')[0]))
                    foreach (var f in Fields(t))
                        if (f.name == "_Instance" && (f.flags & (Static | Literal)) == Static && p.TryRead(at + f.offset, 8, out var b) && BitConverter.ToInt64(b) is var v && ClassAt(v) is var c && c != 0)
                            o.Add((Last(Name(Index(c))), v));
            return o.OrderBy(x => x.Item1).ToList();
        }
        readonly Dictionary<long, Dictionary<long, string>> words = new();
        /// <summary>The names of a list of names are constants of the class, whose values lie in the database.</summary>
        public string Word(long id, long value, int size)
        {
            lock (gate)
            {
                if (!words.TryGetValue(id, out var d))
                {
                    d = words[id] = new();
                    int t = Index(id), wide = Of(t).size;
                    if (wide is 1 or 2 or 4 or 8)
                        foreach (var f in Fields(t))
                            if ((f.flags & Literal) != 0)
                            {
                                int at = I(consts, f.init * 4L);
                                if (at < 0 || at + 8 > bytes.Length)
                                    continue;
                                long v = BitConverter.ToInt64(bytes, at);
                                d.TryAdd(wide == 8 ? v : v & (1L << wide * 8) - 1, f.name);
                            }
                }
                return d.GetValueOrDefault(size >= 8 ? value : value & (1L << size * 8) - 1);
            }
        }
        public (string name, string text)? Handle(long v) => ClassAt(v) is var c && c != 0 && Name(Index(c)) == "System.String" && p.TryRead(v + Start(Index(c)), 4, out var b) && BitConverter.ToInt32(b) is > 0 and < 4096 and var n && p.TryRead(v + Start(Index(c)) + 4, n * 2, out var t) ? (null, Encoding.Unicode.GetString(t)) : null;

        // ---- functions ----

        GameMethod Read(int m, int t)
        {
            long b = (long)m * methodSize, id = 1L << 40 | (uint)m;
            if (b < 0 || b + methodSize > methods.Length)
                return null;
            var g = new GameMethod { Id = id, Owner = Name(t), Raw = new() };
            int flags;
            var takes = new List<(string name, int type, bool by)>();
            int back;
            if (v67)
            {
                ulong q = BitConverter.ToUInt64(methods, (int)b);
                int n = Bits(q, 33, 6);
                back = Bits(q, 47, 17);
                g.Name = Str(I(methods, b + 0xC));
                flags = S(methods, b + 0x10);
                long at = (uint)I(methods, b + 0x14);
                for (int i = 0; i < n && at + 8 <= bytes.Length; i++, at += 8)
                {
                    ulong x = BitConverter.ToUInt64(bytes, (int)at);
                    takes.Add((Str(Bits(x, 33, 31)), Bits(x, 0, 17), false));
                }
            }
            else
            {
                ulong q = BitConverter.ToUInt64(methods, (int)b);
                int impl = v69 ? Bits(q, 18, 20) : Bits(q, 32, 19);
                long list = v69 ? Bits(q, 38, 26) : Bits(q, 51, 13) << 13 | Bits(q, 19, 13);
                g.Name = Str(I(methodImpls, impl * 12L + 8));
                flags = S(methodImpls, impl * 12L + 4);
                int mask = v69 ? 0x3FFFF : 0x7FFFF;
                back = I(pars, 12L * I(bytes, list + 4) + 8) & mask;
                int n = S(bytes, list);
                for (int i = 0; i < n && i < 64; i++)
                {
                    long x = 12L * (I(bytes, list + 8 + i * 4) & 0x3FFFFFF);
                    takes.Add((Str(I(pars, x + 4) & 0x3FFFFFFF), I(pars, x + 8) & mask, (I(pars, x + 4) >>> 30) != 0));
                }
            }
            g.Static = (flags & 0x10) != 0;
            g.Abstract = (flags & 0x400) != 0;
            var (r, rk, _) = Of(back);
            g.Returns = back == 0 ? "System.Void" : r;
            g.Gives = back == 0 ? Kind.Auto : rk;
            if (g.Gives == Kind.Auto && g.Returns != "System.Void")
                g.Raw.Add(("answer", g.Returns, Last(g.Returns) + "*", 8, false));
            g.Raw.Add(("thread", null, "Thread*", 8, false));
            if (!g.Static)
                g.Raw.Add(("this", g.Owner, null, 8, false)); // every function gets the current thread's record first
            foreach (var (n, type, by) in takes)
            {
                var (name, kind, size) = Of(type);
                g.Takes.Add((n == "" ? "a" + (g.Takes.Count + 1) : n, name, kind));
                bool at = by || kind == Kind.Auto; /* structures are never handed over in a register */
                g.Raw.Add((g.Takes[^1].Item1, at || kind == Kind.Pointer ? name : null, GameMethod.Short(name) + (at || kind == Kind.Pointer ? "*" : ""), at ? 8 : size, !at && kind is Kind.Float or Kind.Double));
            }
            g.Code = CodeOf(m);
            if (g.Code == 0 && !v67 && !v69 && codeBase == 0)
                g.Abstract = true;
            return g;
        }
        List<Region> runs; bool Code(long a)
        {
            runs ??= p.Map().Where(r => r.Code).ToList();
            int lo = 0, hi = runs.Count;
            while (lo < hi)
            {
                int k = (lo + hi) / 2;
                if (runs[k].Base <= a)
                    lo = k + 1;
                else
                    hi = k;
            }
            return lo > 0 && a < runs[lo - 1].Base + runs[lo - 1].Size;
        } // asked for hundreds of thousands of functions
        long CodeOf(int m)
        {
            long b = (long)m * methodSize;
            if (v67 || v69)
            {
                long f = BitConverter.ToInt64(methods, (int)b + (v67 ? 0x18 : 8));
                if (f == 0)
                    f = p.ReadPtr(p.ReadPtr(tdb + (v67 ? 0x58 : 0x70)) + b + (v67 ? 0x18 : 8));
                return Code(f) ? f : 0;
            }
            int off = I(methods, b + 8);
            if (off == 0)
                return 0;
            if (codeBase < 0)
                codeBase = Base();
            return codeBase != 0 && Code(codeBase + off) ? codeBase + off : 0;
        }
        /// <summary>Newer versions keep functions as distances from one fixed function. Which one is seen in code that adds such a distance, and only believed when the functions it gives are ones the program itself lists.</summary>
        long Base()
        {
            var mod = p.Main;
            var img = p.Image(mod);
            int pe = BitConverter.ToInt32(img, 0x3C), at = BitConverter.ToInt32(img, pe + 24 + 112 + 24), size = BitConverter.ToInt32(img, pe + 24 + 112 + 28);
            if (at <= 0 || size <= 0 || at + size > img.Length)
                return 0;
            var begins = new HashSet<int>();
            for (int i = at; i + 12 <= at + size; i += 12)
                begins.Add(BitConverter.ToInt32(img, i));
            var some = new List<int>();
            int total = methods.Length / methodSize, step = Math.Max(1, total / 4000);
            for (int m = 1; m < total; m += step)
                if (I(methods, (long)m * methodSize + 8) is var o && o != 0)
                    some.Add(o);
            if (some.Count == 0)
                return 0;
            var tries = new Dictionary<long, int>();
            for (int i = 0; i + 10 < img.Length; i++)
                if (img[i] == 0x48 && img[i + 1] == 0x63 && img[i + 2] >= 0xC0 && img[i + 3] is 0x48 or 0x4C && img[i + 4] == 0x8D && (img[i + 5] & 0xC7) == 5)
                {
                    long t = i + 10 + BitConverter.ToInt32(img, i + 6);
                    tries[t] = tries.GetValueOrDefault(t) + 1;
                }
            tries.TryAdd(0, 1);
            // functions that call nothing aren't in the program's list; those still begin on a round address after padding. The first few weed out most guesses
            bool Begins(long a) => begins.Contains((int)a) || a > 0 && a < img.Length && (a & 15) == 0 && img[a - 1] == 0xCC;
            int Hits(long t, int n) => some.Take(n).Count(o => Begins(t + o));
            var (best, hits) = tries.Keys.Where(t => t == 0 || Begins(t)).OrderByDescending(t => Hits(t, 100)).Take(20).Select(t => (t, Hits(t, some.Count))).DefaultIfEmpty().MaxBy(x => x.Item2);
            if (hits * 3 >= some.Count)
                return mod.Base + best;
            Log.Write($"RE Engine: no base for functions, best {best:X} with {hits} of {some.Count}");
            return 0;
        }
        IEnumerable<int> Own(int t)
        {
            bool wide = v67 && typeSize == 0x80;
            int from = v67 ? wide ? I(t, 0x38) : I(t, 0x38) >> 12 & 0x7FFFF : v69 ? I(t, 0x28) : Bits(Q(t, 0x20), 22, 22), n = v67 ? wide ? I(t, 0x3C) : I(t, 0x38) & 0xFFF : S(impls, Impl(t) + (v69 ? 0x12 : 0x18));
            return n is <= 0 or > 20000 ? Array.Empty<int>() : Enumerable.Range(from, n);
        }
        public List<GameMethod> Methods(long id)
        {
            lock (gate)
            {
                var o = new List<GameMethod>();
                var seen = new HashSet<string>();
                int deep = 0;
                for (int t = Index(id); t > 0 && t < count && deep < 24; t = Parent(t), deep++)
                {
                    if (deep > 0 && Name(t) is "System.Object" or "via.clr.ManagedObject" or "System.ValueType")
                        break;
                    foreach (var m in Own(t))
                        if (Read(m, t) is { Name.Length: > 0 } g && (seen.Add(g.Sign) || deep == 0))
                            o.Add(g);
                }
                return o;
            }
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf(':');
            if (cut < 0)
            {
                cut = full.LastIndexOf('.');
                if (cut > 0 && full[cut - 1] == '.')
                    cut--;
            }
            if (cut <= 0)
                return null;
            var cls = full[..cut].TrimEnd(':');
            var name = full[(cut + 1)..];
            foreach (var c in Classes().Where(c => c.Name.Equals(cls, StringComparison.OrdinalIgnoreCase) || c.Name.EndsWith("." + cls, StringComparison.OrdinalIgnoreCase)).OrderBy(c => Foreign(c.Module)))
                if (Methods(c.Id).FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } m)
                    return m;
            return null;
        }
        /// <summary>Every function by its address. Equal ones are kept once by the compiler, and then have several names.</summary>
        public Dictionary<long, string> CodeNames()
        {
            lock (gate)
            {
                if (codes != null)
                    return codes;
                var at = new Dictionary<long, (int m, int t, int n)>();
                for (int t = 1; t < count; t++)
                    if (!string.IsNullOrEmpty(Name(t)))
                        foreach (var m in Own(t))
                            if ((long)(m + 1) * methodSize <= methods.Length && CodeOf(m) is var c && c != 0)
                                at[c] = at.TryGetValue(c, out var x) ? (x.m, x.t, x.n + 1) : (m, t, 1);
                var o = new Dictionary<long, string>(at.Count);
                var used = new Dictionary<string, int>();
                foreach (var (c, (m, t, n)) in at)
                {
                    var g = Read(m, t);
                    var s = Last(g.Owner) + "." + g.Name;
                    int k = used[s] = used.GetValueOrDefault(s) + 1;
                    if (k > 1)
                        s += "~" + k;
                    o[c] = n > 1 ? $"Shared{n}_{s}" : s;
                    if (n == 1)
                        starts[c] = g;
                }
                return codes = o;
            }
        }
        public GameMethod MethodAt(long start)
        {
            lock (gate)
            {
                if (codes == null)
                    CodeNames();
                return starts.GetValueOrDefault(start);
            }
        }
        public string OwnerOf(long start) => MethodAt(start) is { Static: false } m ? m.Owner : null;
    }
}
