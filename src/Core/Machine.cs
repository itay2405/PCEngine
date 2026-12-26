using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Runs pseudocode. The tests use it to prove that pseudocode does what the machine code does.</summary>
    public sealed class Machine
    {
        public Func<long, int, UInt128> Read; public Action<long, int, UInt128> Write; public Func<long, UInt128[], UInt128> Call; public long Frame; public readonly Dictionary<Va, UInt128> Vars = new(); public int Steps, Most = 200000; public UInt128 Rubbish, Other; /* the answer as a decimal number; what a value is that nothing gave, and what an instruction does that is only named */ public Func<Va, UInt128> Unset = _ => 0; public Func<Ex, UInt128[], UInt128> Named;
        /// <summary>An expression's value when its unknowns are given: null for what isn't one.</summary>
        public static UInt128 Value(Ex e, Func<Ex, UInt128?> known)
        {
            if (e.IsNum)
                return e.N;
            if (known(e) is { } k)
                return k & Ex.Mask(e.Size);
            switch (e.Op)
            {
                case O.Ins:
                    {
                        var m = Ex.Mask(e.A[1].Size);
                        return Value(e.A[0], known) & ~m | Value(e.A[1], known);
                    }
                case O.Sel:
                    return Value(e.A[Value(e.A[0], known) != 0 ? 1 : 2], known);
                case O.LNot:
                    return Value(e.A[0], known) == 0 ? 1u : 0u;
                case O.LAnd:
                    return Value(e.A[0], known) != 0 && Value(e.A[1], known) != 0 ? 1u : 0u;
                case O.LOr:
                    return Value(e.A[0], known) != 0 || Value(e.A[1], known) != 0 ? 1u : 0u;
                case O.IDiv:
                case O.IMod:
                case O.UDiv2:
                case O.UMod2:
                    return Sums.Do(e.Op, e.Size, e.F, Value(e.A[0], known), Value(e.A[1], known), e.A[0].Size, Value(e.A[2], known));
                case O.Undef:
                    return 0;
                case O.Pack:
                    {
                        UInt128 o = 0;
                        int w = Ex.Lane(e);
                        for (int i = 0; i < 16 / w; i++)
                        {
                            var l = Ex.Low(Ex.Mk(O.Shr, 16, e, Ex.Num(i * w * 8, 1)), w);
                            if (i == 0)
                                l = Ex.Low(e, w);
                            if (l.Any(x => x.Op == O.Pack && x.Name == e.Name && x.N == e.N && ReferenceEquals(x.A[0], e.A[0])))
                                throw new NotSupportedException(e.Name);
                            o |= Value(l, known) << i * w * 8;
                        }
                        return o;
                    }
                case O.Var:
                case O.Load:
                case O.Call:
                case O.Asm:
                case O.Flags:
                case O.Cond:
                case O.Cookie:
                case O.Frame:
                    throw new NotSupportedException(e.Op + " " + e.Name);
            }
            return Sums.Do(e.Op, e.Size, e.F, Value(e.A[0], known), e.A.Length > 1 ? Value(e.A[1], known) : 0, e.A[0].Size, null);
        }
        public UInt128 Eval(Ex e) => Value(e, Own);
        UInt128? Own(Ex e)
        {
            switch (e.Op)
            {
                case O.Var:
                    return Vars.TryGetValue(e.V.Root, out var held) ? held : Unset(e.V.Root);
                case O.Frame:
                    return (UInt128)(ulong)(Frame + e.Slot);
                case O.Load:
                    return At((long)(ulong)Eval(e.A[0]), e.Size, e.A[0].Size == 4);
                case O.Cookie:
                    return 0;
                case O.Undef:
                    return Rubbish;
                case O.Call:
                    {
                        var to = (long)(ulong)Eval(e.A[0]);
                        return Call(to, e.A.Skip(1).Select(Eval).ToArray());
                    }
                case O.Asm when e.Name == "first_time" && Named == null:
                    return 0; /* it was made long ago */
                case O.Asm when e.Name is "strlen" or "wcslen":
                    {
                        int w = e.Name[0] == 'w' ? 2 : 1;
                        long s = (long)(ulong)Eval(e.A[0]), n = 0;
                        long m = e.A[0].Size == 4 ? uint.MaxValue : -1;
                        while (At(s + n * w & m, w, m > 0) != 0)
                            if (++n > 4096)
                                throw new TimeoutException("a text without an end");
                        return (UInt128)n;
                    }
                case O.Asm when e.Name is "strcpy" or "wcscpy":
                    {
                        int w = e.Name[0] == 'w' ? 2 : 1;
                        long d = (long)(ulong)Eval(e.A[0]), s = (long)(ulong)Eval(e.A[1]);
                        for (int i = 0; ; i++)
                        {
                            long m = e.A[0].Size == 4 ? uint.MaxValue : -1;
                            var c = At(s + i * w & m, w, m > 0);
                            Write(d + i * w & m, w, c);
                            if (c == 0)
                                break;
                            if (i > 4096)
                                throw new TimeoutException("a text without an end");
                        }
                        return 0;
                    }
                case O.Asm when e.Name is "memcmp" or "memcmp_signed":
                    {
                        long l = (long)(ulong)Eval(e.A[0]), r = (long)(ulong)Eval(e.A[1]), n = (long)(ulong)Eval(e.A[2]), m = e.A[0].Size == 4 ? uint.MaxValue : -1;
                        for (long i = 0; i < n; i++)
                        {
                            int x = (int)Read(l + i & m, 1), y = (int)Read(r + i & m, 1);
                            if (x == y)
                            {
                                if (i > 4096)
                                    throw new TimeoutException("a lot of memory");
                                continue;
                            }
                            if (e.Name != "memcmp")
                            {
                                x = (sbyte)x;
                                y = (sbyte)y;
                            }
                            return (UInt128)(uint)(e.N == 1 ? x < y ? -1 : 1 : x - y);
                        }
                        return 0;
                    }
                case O.Asm when e.Name is "strcmp" or "wcscmp":
                    {
                        int w = e.Name[0] == 'w' ? 2 : 1;
                        long l = (long)(ulong)Eval(e.A[0]), r = (long)(ulong)Eval(e.A[1]);
                        for (int i = 0; ; i++)
                        {
                            long m = e.A[0].Size == 4 ? uint.MaxValue : -1;
                            int x = (int)At(l + i * w & m, w, m > 0), y = (int)At(r + i * w & m, w, m > 0);
                            if (x != y)
                                return (UInt128)(uint)(e.N == 1 ? x < y ? -1 : 1 : x - y);
                            if (x == 0)
                                return 0;
                            if (i > 4096)
                                throw new TimeoutException("a text without an end");
                        }
                    }
                case O.Asm when e.Name is "memcpy" or "memset":
                    {
                        long d = (long)(ulong)Eval(e.A[0]), n = (long)(ulong)Eval(e.A[2]);
                        var s = Eval(e.A[1]);
                        if (n is < 0 or > 1 << 20)
                            throw new TimeoutException("fills all memory");
                        for (long i = 0; i < n; i++)
                            Write(d + i, 1, e.Name == "memset" ? s & 255 : Read((long)(ulong)s + i, 1));
                        return 0;
                    }
                case O.Asm when Named == null && e.Name.StartsWith("atomic_"):
                    {
                        var v = e.A.Select(Eval).ToArray();
                        long d = (long)(ulong)v[0];
                        int n = e.Size;
                        var had = Read(d, n);
                        Write(d, n, (e.Name switch
                        {
                            "atomic_add" => had + v[1],
                            "atomic_and" => had & v[1],
                            "atomic_or" => had | v[1],
                            "atomic_xor" => had ^ v[1],
                            "atomic_exchange" => v[1],
                            "atomic_compare_exchange" => had == (v[1] & Ex.Mask(n)) ? v[2] : had,
                            _ => throw new NotSupportedException(e.Name)
                        }) & Ex.Mask(n));
                        return had;
                    }
                case O.Asm when Named == null && e.Name == "__cmpps":
                    {
                        UInt128 o = 0;
                        UInt128 l = Eval(e.A[0]), r = Eval(e.A[1]);
                        int how = (int)Eval(e.A[2]);
                        for (int i = 0; i < 128; i += 32)
                        {
                            float x = BitConverter.UInt32BitsToSingle((uint)(l >> i)), y = BitConverter.UInt32BitsToSingle((uint)(r >> i));
                            if ((how & 3) switch
                            {
                                0 => x == y,
                                1 => x < y,
                                2 => x <= y,
                                _ => float.IsNaN(x) || float.IsNaN(y)
                            } != (how & 4) > 0)
                                o |= (UInt128)uint.MaxValue << i;
                        }
                        return o;
                    }
                case O.Pack when e.A.Any(x => !x.IsNum):
                    return Eval(new Ex { Op = O.Pack, Name = e.Name, N = e.N, Size = e.Size, F = e.F, A = e.A.Select(x => Ex.Num(Eval(x), x.Size)).ToArray() }); /* once, not once for each of the four */
                case O.Asm:
                case O.Flags:
                case O.Cond:
                case O.Pack:
                    if (Named == null || e.Is(O.Pack) && Enumerable.Range(0, 16 / Ex.Lane(e)).All(k => Ex.Packed(e, k) != null))
                        break;
                    return Named(e, e.A.Select(Eval).ToArray());
            }
            return null;
        }

        /// <summary>Follows the jumps as they are, before anything was made of them.</summary>
        public void Run(List<Part> p)
        {
            for (int at = 0, was = -1; ;)
            {
                if (++Steps > Most)
                    throw new TimeoutException("runs forever");
                var q = p[at];
                if (q.Phis.Count > 0 && was >= 0)
                {
                    int k = q.Prev.IndexOf(was);
                    foreach (var (v, n) in q.Phis.Select(x => (x.V, x.From[k] is { } f ? Eval(Ex.Of(f)) : 0)).ToList())
                        Vars[v.Root] = n & Ex.Mask(v.Root.Size);
                }
                was = at;
                foreach (var s in q.L)
                    Do(s);
                switch (q.End?.Kind)
                {
                    case Step1.K.Return:
                        Answer = q.End.E == null ? 0 : Eval(q.End.E);
                        Other = q.End.At_ == null ? Answer : Eval(q.End.At_);
                        return;
                    case Step1.K.If:
                        at = q.Next[Eval(q.End.E) != 0 ? 0 : 1];
                        break;
                    case Step1.K.Switch:
                        {
                            var v = (long)(ulong)Eval(q.End.E);
                            int k = q.End.Cases == null ? -1 : q.End.Cases.FindIndex(c => c.value == v);
                            if (k < 0)
                                throw new NotSupportedException("no such case");
                            at = q.Next.First(t => p[t].At == q.End.Cases[k].to);
                            break;
                        }
                    default:
                        if (q.Next.Count == 0)
                            return;
                        at = q.Next[0];
                        break;
                }
            }
        }
        /// <summary>In 32 bits the first address comes after the last one.</summary>
        UInt128 At(long at, int size, bool small)
        {
            if (!small || at + size <= 1L << 32)
                return Read(at, size);
            UInt128 v = 0;
            for (int i = 0; i < size; i++)
                v |= Read(at + i & uint.MaxValue, 1) << i * 8;
            return v;
        }
        void Do(Step1 s)
        {
            var v = s.E == null ? 0 : Eval(s.E);
            if (s.Kind == Step1.K.Store)
                Write((long)(ulong)Eval(s.At_), s.Size, v);
            else if (s.V != null)
                Vars[s.V.Root] = v & Ex.Mask(s.V.Root.Size);
        }

        sealed class Go
        {
            public int To;
        }
        static readonly Go next = new(), brk = new(), cont = new(), ret = new(); public UInt128 Answer;
        public void Run(List<Node> l)
        {
            var g = Do(l);
            if (g != ret && g != next)
                throw new InvalidOperationException("ran out of the function");
        }
        Go Do(List<Node> l, int from = 0)
        {
            for (int i = from; i < l.Count; i++)
            {
                var g = One(l[i]);
                while (g != next && g != brk && g != cont && g != ret)
                {
                    int k = l.FindIndex(n => n.K == Node.Is.Label && n.Id == g.To);
                    if (k < 0)
                        return g;
                    i = k;
                    g = next;
                }
                if (g != next)
                    return g;
            }
            return next;
        }
        Go One(Node n)
        {
            if (++Steps > Most)
                throw new TimeoutException("pseudocode runs forever");
            switch (n.K)
            {
                case Node.Is.Step:
                    Do(n.S);
                    return next;
                case Node.Is.If:
                    return Do(Eval(n.C) != 0 ? n.A : n.B);
                case Node.Is.Return:
                    Answer = Other = n.C == null ? 0 : Eval(n.C);
                    return ret;
                case Node.Is.Break:
                    return brk;
                case Node.Is.Continue:
                    return cont;
                case Node.Is.Goto:
                    return new Go { To = n.Id };
                case Node.Is.Label:
                    return next;
                case Node.Is.Stop:
                    return ret;
                case Node.Is.Loop:
                case Node.Is.While:
                case Node.Is.For:
                case Node.Is.DoWhile:
                    if (n.Init != null)
                        One(n.Init);
                    while (true)
                    {
                        if (n.K is Node.Is.While or Node.Is.For && Eval(n.C) == 0)
                            return next;
                        if (++Steps > Most)
                            throw new TimeoutException("pseudocode runs forever");
                        var g = Do(n.A);
                        if (g == brk)
                            return next;
                        if (g == ret || g != next && g != cont)
                            return g;
                        if (n.Next != null)
                            One(n.Next);
                        if (n.K == Node.Is.DoWhile && Eval(n.C) == 0)
                            return next;
                    }
                case Node.Is.Switch:
                    {
                        var v = (long)(ulong)Eval(n.C);
                        var c = n.Cases.FirstOrDefault(c => c.values.Contains(v));
                        if (c.body == null)
                            c = n.Cases.FirstOrDefault(c => c.values.Count == 0);
                        if (c.body == null && n.Open)
                            return next;
                        if (c.body == null)
                            throw new NotSupportedException("no such case");
                        var g = Do(c.body);
                        return g == brk ? next : g;
                    }
            }
            throw new NotSupportedException(n.K.ToString());
        }
    }
}
