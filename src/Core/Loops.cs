using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Loops that compilers write in place of strlen, strcpy and strcmp, said in one word again.</summary>
    public sealed partial class Tidy
    {
        int made_ = 2000000; Va New(int key, int size) => new() { Key = key, Size = size, Ver = made_++ };
        /// <summary>An expression with everything worked out in these parts put into it; what comes from elsewhere stays a name.</summary>
        Ex Whole(Ex e, Dictionary<Va, Ex> here, int deep = 0)
        {
            if (e == null || deep > 40)
                return e;
            if (e.Is(O.Var))
                return here.TryGetValue(e.V, out var by) ? Whole(by, here, deep + 1) : def.TryGetValue(e.V, out var d) && (d.E.IsNum || d.E.Is(O.Var) || d.E.Is(O.Frame)) ? Whole(d.E, here, deep + 1) : e;
            return e.A.Length == 0 ? e : e.With(e.A.Select(a => Whole(a, here, deep + 1)).ToArray());
        }
        static Ex Bared(Ex e)
        {
            while (e.Op is O.Zext or O.Low && e.A[0].Is(O.Load) && e.A[0].Size <= 2 || e.Op is O.Zext or O.Low && Bared(e.A[0]) is { Op: O.Load, Size: 1 or 2 })
                e = e.A[0];
            return e;
        }
        /// <summary>An address as a sum: what counts up in the loop, what stays, and a number.</summary>
        static bool Line(Ex e, List<Ex> parts, ref long off)
        {
            if (e.IsNum)
            {
                off += e.I;
                return true;
            }
            if (e.Is(O.Mul) && e.A[1].IsNum && e.A[0] is { Op: O.Add } i && i.A[1].IsNum)
            {
                off += i.A[1].I * e.A[1].I;
                e = Ex.Mk(O.Mul, e.Size, i.A[0], e.A[1]);
            }
            if (e.Is(O.Add))
                return Line(e.A[0], parts, ref off) && Line(e.A[1], parts, ref off);
            if (e.Is(O.Frame))
            {
                parts.Add(Ex.Frame(0, e.Size));
                off += e.Slot;
                return true;
            }
            parts.Add(e);
            return parts.Count < 6;
        }
        /// <summary>A sum with what cancels out taken away: 100 - n + (n + text) is text + 100.</summary>
        Ex Short(Ex e)
        {
            var l = new List<(Ex e, bool minus)>();
            long off = 0;
            void Add(Ex x, bool minus, int deep)
            {
                if (x.IsNum)
                    off += minus ? -x.I : x.I;
                else if (x.Is(O.Add) || x.Is(O.Sub))
                {
                    Add(x.A[0], minus, deep);
                    Add(x.A[1], x.Is(O.Sub) ? !minus : minus, deep);
                }
                else if (x.Is(O.Neg))
                    Add(x.A[0], !minus, deep);
                else if (deep < 6 && x.Is(O.Var) && def.TryGetValue(x.V, out var d) && d.E.Size == x.Size && d.E.Op is O.Add or O.Sub or O.Neg or O.Var or O.Num)
                    Add(d.E, minus, deep + 1);
                else
                {
                    if (x.Is(O.Frame))
                    {
                        off += minus ? -x.Slot : x.Slot;
                        x = Ex.Frame(0, x.Size);
                    }
                    int i = l.FindIndex(y => y.minus != minus && y.e.Same(x));
                    if (i >= 0)
                        l.RemoveAt(i);
                    else
                        l.Add((x, minus));
                }
            }
            Add(e, false, 0);
            int Terms(Ex x) => x.Is(O.Add) || x.Is(O.Sub) ? Terms(x.A[0]) + Terms(x.A[1]) : x.IsNum ? 0 : 1;
            return l.All(x => !x.minus) && l.Count < Terms(e) ? Sum(l.Select(x => x.e), off, e.Size) : e;
        }
        static Ex Sum(IEnumerable<Ex> parts, long off, int size)
        {
            Ex o = null;
            foreach (var x in parts)
                o = o == null ? x : Ex.Mk(O.Add, size, o, x);
            return o == null ? Ex.Num(off, size) : Ex.Mk(O.Add, size, o, Ex.Num(off, size));
        }

        /// <summary>x &amp; 0x800001FF, and when that is negative some more: what the compiler makes of x % 512.</summary>
        void Rests()
        {
            bool any = false;
            Dictionary<Va, int> much = null;
            foreach (var u in P)
            {
                if (u.End?.Kind != Step1.K.If || u.Next.Count != 2 || u.Next[0] == u.Next[1] || u.L.Count == 0)
                    continue;
                var c = u.End.E;
                if (!c.Is(O.Cond) || (Cc)(int)c.N is not (Cc.S or Cc.NS or Cc.L or Cc.GE) || !c.A[0].Is(O.Var) || !def.TryGetValue(c.A[0].V, out var fl) || !fl.E.Is(O.Flags) || fl.E.Name != "logic" || (fl.E.A[0] is { Op: O.Low } lo ? lo.A[0] : fl.E.A[0]) is not { Op: O.Var } was || !def.TryGetValue(was.V, out var first) || !u.L.Contains(first))
                    continue;
                var and = Half(first.E);
                if (!and.Is(O.And) || and.Size != 4 || !and.A[1].IsNum || and.A[1].N >> 31 != 1)
                    continue;
                var low = and.A[1].N & 0x7FFFFFFF;
                if (low == 0 || (low & low + 1) != 0)
                    continue;
                bool neg = (Cc)(int)c.N is Cc.S or Cc.L;
                int ia = neg ? u.Next[0] : u.Next[1], ij = neg ? u.Next[1] : u.Next[0];
                var a = P[ia];
                var j = P[ij];
                if (a.Prev.Count != 1 || a.Next.Count != 1 || a.Next[0] != ij || a.Phis.Count > 0 || a.End != null || a.L.Any(s => s.Kind != Step1.K.Set || s.E.Impure || s.E.Loads))
                    continue;
                var here = a.L.ToDictionary(s => s.V, s => s.E);
                int ka = j.Prev.IndexOf(ia), ku = j.Prev.IndexOf(u.Index);
                if (ka < 0 || ku < 0)
                    continue;
                var made = new List<Phi>();
                bool ok = true;
                UInt128 d = low + 1;
                if (much == null)
                {
                    Need(true);
                    much = new(need);
                    need.Clear();
                }
                foreach (var x in j.Phis)
                {
                    if (x.From[ka] == x.From[ku])
                        continue;
                    int size_ = Math.Min(much.GetValueOrDefault(x.V), 4);
                    if (x.From[ka] != null && x.From[ku] == was.V && Whole(Ex.Of(x.From[ka]), here) is var e && Enumerable.Range(0, 200).All(k => { UInt128 v = (UInt128)(uint)(0x80000000u | (uint)(k * 7919) & (uint)low); try { return (Machine.Value(e, q => q.Is(O.Var) && q.V == was.V ? v : null) & Ex.Mask(size_)) == (Sums.Do(O.Mod, 4, false, v | ~low & 0xFFFFFFFF, d, 4, null) & Ex.Mask(size_)); } catch (NotSupportedException) { return false; } }))
                        made.Add(x);
                    else if (size_ == 0)
                        continue;
                    else
                        ok = false;
                }
                if (!ok || made.Count == 0)
                    continue;
                int at = u.L.IndexOf(first);
                var v2 = New(first.V.Key, first.V.Size);
                u.L.Insert(at + 1, new Step1 { Kind = Step1.K.Set, V = v2, Size = v2.Size, At = first.At, E = Ex.Fit(Ex.Mk(O.Mod, 4, and.A[0], Ex.Num(d, 4)), v2.Size) });
                foreach (var x in made)
                    x.From[ku] = v2;
                j.Prev.RemoveAt(ka);
                foreach (var x in j.Phis)
                    x.From = x.From.Where((_, i) => i != ka).ToArray();
                a.L.Clear();
                a.Prev.Clear();
                a.Next.Clear();
                u.End = null;
                u.Next.Clear();
                u.Next.Add(ij);
                any = true;
            }
            if (any)
            {
                Straight();
                Index();
                One();
            }
            static Ex Half(Ex e) => e.Is(O.Zext) ? e.A[0] : e;
        }
        /// <summary>Behind "if (a == b)" nobody has to ask again which of the two is greater.</summary>
        void Knows()
        {
            (Ex a, Ex b)? Sides(Ex c) => c.Is(O.Cond) && (c.A[0].Is(O.Var) ? def.TryGetValue(c.A[0].V, out var f) ? f.E : null : c.A[0]) is { Op: O.Flags, Name: "cmp" } g && !g.A[0].IsNum && !g.A[1].IsNum && Plain_(g.A[0]) && Plain_(g.A[1]) ? (g.A[0], g.A[1]) : null;
            static bool Plain_(Ex e) => !e.Loads && !e.Impure && !e.Any(x => x.Is(O.Undef));
            static bool Pair(Ex c, Ex d, (Ex a, Ex b) of) => c.Same(of.a) && d.Same(of.b) || c.Same(of.b) && d.Same(of.a);
            var all = new List<(Part q, Ex a, Ex b)>();
            foreach (var q in P)
                foreach (var s in q.L)
                    if (s.E != null && !s.E.Is(O.Flags))
                        foreach (var x in s.E.All())
                            if (x.Is(O.Cond) && Sides(x) is { } y)
                                all.Add((q, y.a, y.b));
            if (all.Count == 0)
                return;
            bool any = false;
            foreach (var u in P)
            {
                if (u.End?.Kind != Step1.K.If || u.Next.Count != 2 || u.Next[0] == u.Next[1] || u.End.E is not { Op: O.Cond } c || (Cc)(int)c.N is not (Cc.E or Cc.NE) || Sides(c) is not { } two || !all.Any(x => Pair(x.a, x.b, two)))
                    continue;
                int t = (Cc)(int)c.N == Cc.E ? u.Next[0] : u.Next[1];
                if (P[t].Prev.Count != 1)
                    continue;
                var set = new HashSet<int> { t };
                var todo = new Stack<int>();
                todo.Push(t);
                while (todo.Count > 0)
                    foreach (int n in P[todo.Pop()].Next)
                        if (set.Add(n))
                            todo.Push(n);
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (int n in set.Where(n => n != t && P[n].Prev.Any(k => !set.Contains(k))).ToList())
                        more = set.Remove(n);
                }
                Ex S(Ex e)
                {
                    if (e.Is(O.Cond) && Sides(e) is { } y && Pair(y.a, y.b, two))
                    {
                        switch ((Cc)(int)e.N)
                        {
                            case Cc.E:
                            case Cc.AE:
                            case Cc.BE:
                            case Cc.GE:
                            case Cc.LE:
                                any = true;
                                return Ex.Num(1, 1);
                            case Cc.NE:
                            case Cc.A:
                            case Cc.B:
                            case Cc.G:
                            case Cc.L:
                                any = true;
                                return Ex.Num(0, 1);
                        }
                    }
                    return e.A.Length == 0 ? e : e.With(e.A.Select(S).ToArray());
                }
                foreach (int n in set)
                    foreach (var s in P[n].L)
                        if (!s.E.Is(O.Flags))
                        {
                            s.E = S(s.E);
                            if (s.At_ != null)
                                s.At_ = S(s.At_);
                        }
            }
            if (any)
                Index();
        }
        /// <summary>What is one straight piece becomes one part.</summary>
        void Straight()
        {
            foreach (var q in P)
                while (q.Next.Count == 1 && q.Next[0] is var to && to != q.Index && to != 0 && P[to] is { Prev.Count: 1 } t && (q.End == null || q.End.Kind is not (Step1.K.If or Step1.K.Switch)))
                {
                    foreach (var x in t.Phis)
                        q.L.Add(new Step1 { Kind = Step1.K.Set, V = x.V, Size = x.V.Size, At = t.At, E = x.From[0] == null ? Ex.Undef(x.V.Size) : Ex.Of(x.From[0]) });
                    q.L.AddRange(t.L);
                    q.End = t.End;
                    q.Next.Clear();
                    q.Next.AddRange(t.Next);
                    foreach (int n in t.Next)
                        for (int i = 0; i < P[n].Prev.Count; i++)
                            if (P[n].Prev[i] == to)
                                P[n].Prev[i] = q.Index;
                    t.Phis.Clear();
                    t.L.Clear();
                    t.End = null;
                    t.Prev.Clear();
                    t.Next.Clear();
                }
        }
        HashSet<Va> live = new(); /* what somebody reads in the end; the rest is only what registers happen to hold */ bool Asleep(Step1 s) => s?.V != null && !s.E.Impure && !live.Contains(s.V);
        void Loops()
        {
            if (!P.Any(q => q.Prev.Any(u => u >= q.Index)))
                return;
            Need(true);
            live = need.Where(x => x.Value > 0).Select(x => x.Key).ToHashSet();
            need.Clear();
            bool any = false;
            foreach (var q in P)
                if (q.Prev.Count > 1 && q.Prev.Any(u => u >= q.Index))
                    any |= q.Next.Contains(q.Index) ? Length(q) : Compared(q);
            if (!any)
                return;
            Straight();
            Index();
            One();
            Index();
            Ex T(Ex e)
            {
                if (e == null || e.A.Length == 0)
                    return e;
                var o = e.With(e.A.Select(T).ToArray());
                if (o.Is(O.Sub) && o.Size == ptr)
                    return Short(o); /* half of twice a length */
                return o.Op is O.Sar or O.Shr && o.A[1].IsNum && o.A[1].N == 1 && o.A[0] is { Op: O.Mul } m && m.A[1].IsNum && m.A[1].N == 2 && m.A[0].Is(O.Var) && def.TryGetValue(m.A[0].V, out var d) && d.E is { Op: O.Asm, Name: "wcslen" } ? m.A[0] : o;
            }
            foreach (var s in Steps())
            {
                s.E = T(s.E);
                s.At_ = T(s.At_);
            }
            Index();
        }
        static bool Lends(Ex e, Va v) => e.Is(O.Ins) && e.A[0].Is(O.Var) && e.A[0].V == v && Bared(e.A[1]) is { Op: O.Load, Size: 1 or 2 };
        HashSet<Va> Outside(HashSet<int> inside)
        {
            var o = new HashSet<Va>();
            foreach (var q in P)
                if (!inside.Contains(q.Index))
                {
                    foreach (var x in q.Phis.Where(x => live.Contains(x.V)))
                        for (int i = 0; i < x.From.Length; i++)
                            if (x.From[i] != null)
                                o.Add(x.From[i]);
                    foreach (var s in q.L.Append(q.End))
                        if (s != null && !Asleep(s))
                            foreach (var e in new[] { s.E, s.At_ })
                                if (e != null)
                                    foreach (var y in e.All())
                                        if (y.Is(O.Var))
                                            o.Add(y.V);
                }
            return o;
        }
        /// <summary>What each counter starts with, as one value: with several ways in, a choice of its own.</summary>
        Ex Before(Part q, Phi x, HashSet<int> inside, List<Phi> own)
        {
            var from = Enumerable.Range(0, q.Prev.Count).Where(i => !inside.Contains(q.Prev[i])).Select(i => x.From[i]).ToList();
            return from.Count == 0 || from.Any(v => v == null) ? null : from.All(v => v == from[0]) ? Ex.Of(from[0]) : Chosen(x, from, own);
        }
        Ex Chosen(Phi x, List<Va> from, List<Phi> own)
        {
            var v = New(x.V.Key, x.V.Size);
            own.Add(new Phi { V = v, From = from.ToArray() });
            return Ex.Of(v);
        }

        /// <summary>do v++ while (s[v] != 0), with or without writing each byte somewhere.</summary>
        bool Length(Part q)
        {
            if (q.End?.Kind != Step1.K.If || q.Next.Count != 2 || q.Next[0] == q.Next[1] || q.L.Any(s => s.E.Impure) || q.L.Count(s => s.Kind == Step1.K.Store) is var writes && writes > 1)
                return false;
            var here = q.L.Where(s => s.V != null).ToDictionary(s => s.V, s => s.E);
            var ask = Whole(q.End.E, here);
            bool again = q.Next[0] == q.Index;
            int wide = 0;
            if (!(again ? ask.Is(O.Ne) : ask.Is(O.Eq)) || !ask.A[1].IsNum || ask.A[1].N != 0 || Bared(ask.A[0]) is not { Op: O.Load, Size: 1 or 2 } byte_ || byte_.A[0].Size != ptr)
                return false;
            wide = byte_.Size;
            var own = new List<Phi>();
            var inside = new HashSet<int> { q.Index };
            int self = q.Prev.IndexOf(q.Index);
            var first = new Dictionary<Va, Ex>();
            var steps = new Dictionary<Va, long>();
            var rough = new HashSet<Va>(); /* registers that only lend their low byte */
            foreach (var x in q.Phis.Where(x => live.Contains(x.V)))
            {
                if (Before(q, x, inside, own) is not { } b)
                    return false;
                first[x.V] = b;
                var next = x.From[self] == null ? null : Whole(Ex.Of(x.From[self]), here);
                if (next == null)
                    return false;
                if (Lends(next, x.V))
                {
                    steps[x.V] = 0;
                    rough.Add(x.V);
                }
                else if (next.Is(O.Var) && next.V == x.V)
                    steps[x.V] = 0;
                else if (next.Is(O.Add) && next.A[0].Is(O.Var) && next.A[0].V == x.V && next.A[1].IsNum)
                    steps[x.V] = next.A[1].I;
                else
                    return false;
            }
            Ex Start(Ex at)
            {
                var l = new List<Ex>();
                long off = 0;
                if (!Line(at, l, ref off) || at.Any(y => y.Is(O.Var) && rough.Contains(y.V)))
                    return null;
                int counts = 0;
                for (int i = 0; i < l.Count; i++)
                {
                    if (l[i].Is(O.Var) && steps.TryGetValue(l[i].V, out long by))
                    {
                        if (by == wide)
                            counts++;
                        else if (by != 0)
                            return null;
                        l[i] = Whole(first[l[i].V], here);
                    }
                    else if (l[i].Is(O.Mul) && l[i].A[1].IsNum && l[i].A[0].Is(O.Var) && steps.TryGetValue(l[i].A[0].V, out by))
                    {
                        if (by * l[i].A[1].I == wide)
                            counts++;
                        else if (by != 0)
                            return null;
                        l[i] = Ex.Mk(O.Mul, l[i].Size, Whole(first[l[i].A[0].V], here), l[i].A[1]);
                    }
                    else if (l[i].Any(y => y.Is(O.Var) && (steps.ContainsKey(y.V) || here.ContainsKey(y.V)) || y.Is(O.Load) || y.Is(O.Undef)))
                        return null;
                }
                return counts == 1 ? Short(Sum(l, off, ptr)) : null;
            }
            if (Start(byte_.A[0]) is not { } text)
                return false;
            foreach (var s in q.L)
                if (Whole(s.E, here) is var w && w.Any(y => y.Is(O.Load) && !y.Reads(byte_)))
                    return false; // it reads something else as well
            Step1 copy = q.L.FirstOrDefault(s => s.Kind == Step1.K.Store);
            Ex to = null;
            if (copy != null)
            {
                if (copy.Size != wide || Bared(Whole(copy.E, here)) is not { Op: O.Load, Size: 1 or 2 } c || !c.Reads(byte_) || (to = Start(Whole(copy.At_, here))) == null)
                    return false;
            }
            bool wanted = Outside(inside) is var used && (q.Phis.Any(x => used.Contains(x.V)) || q.L.Any(s => s.V != null && used.Contains(s.V) && !Zero(Whole(s.E, here))));
            bool Zero(Ex e) => Bared(e).Reads(byte_) || e.Is(O.Flags);
            var begin = new List<Step1>();
            if (copy == null || wanted)
            {
                // nobody asks for the first byte of a text that is known not to be empty
                long less = 0;
                if (text.IsNum && (long)(ulong)text.N is var at && first.Values.Any(x => Whole(x, here) is { IsNum: true, N: var z } && z == 0) && f.Fixed(at) && f.Fixed(at - wide) && (f.Byte(at - wide) > 0 || wide == 2 && f.Byte(at - 1) > 0))
                {
                    text = Ex.Num(at - wide, ptr);
                    less = 1;
                }
                var n = New(q.Phis[0].V.Key, ptr);
                begin.Add(new Step1 { Kind = Step1.K.Set, V = n, Size = ptr, At = q.At, E = Ex.Raw(O.Asm, ptr, wide == 2 ? "wcslen" : "strlen", !(text.IsNum && f.Fixed((long)(ulong)text.N)), text) });
                foreach (var x in q.Phis.Where(x => live.Contains(x.V)))
                    begin.Add(new Step1 { Kind = Step1.K.Set, V = x.V, Size = x.V.Size, At = q.At, E = steps[x.V] == 0 ? first[x.V] : Ex.Mk(O.Add, x.V.Size, first[x.V], Ex.Mk(O.Add, x.V.Size, Ex.Mk(O.Mul, x.V.Size, Ex.Fit(Ex.Of(n), x.V.Size), Ex.Num(steps[x.V], x.V.Size)), Ex.Num(-less * steps[x.V], x.V.Size))) });
            }
            if (copy != null)
                begin.Add(new Step1 { Kind = Step1.K.Do, At = q.At, E = Ex.Raw(O.Asm, ptr, wide == 2 ? "wcscpy" : "strcpy", true, to, text) });
            if (copy != null && !wanted)
                q.L.Clear();
            else
            {
                q.L.Remove(copy);
                Ex Last(Ex e) => e == null ? null : e.Is(O.Load) && e.Size == wide ? Ex.Num(0, wide) : e.A.Length == 0 ? e : e.With(e.A.Select(Last).ToArray());
                foreach (var s in q.L)
                    s.E = Last(s.E);
            }
            q.L.InsertRange(0, begin);
            q.Phis.Clear();
            q.Phis.AddRange(own);
            q.End = null;
            q.Next.Remove(q.Index);
            q.Prev.RemoveAt(self);
            return true;
        }

        /// <summary>Two texts, or two pieces of memory, read side by side until they differ or end. Answers less, equal or more than nothing.</summary>
        bool Compared(Part q)
        {
            // the loop as a chain: is this byte the same, was it the last, the next one
            var chain = new List<Part>();
            var here = new Dictionary<Va, Ex>();
            var t = q;
            int no = -1, end = -1;
            long done = 0;
            var twins = new List<(Ex l, Ex r)>();
            var flags = new HashSet<Va>();
            var asked = new List<Va>();
            bool asks = false;
            int wide = 0;
            var own = new List<Phi>();
            Ex room = null, count = null;
            while (true)
            {
                if (chain.Count > 7 || t.End?.Kind != Step1.K.If || t.Next.Count != 2 || t != q && (t.Prev.Count != 1 || t.Phis.Count > 0) || t.L.Any(s => s.Kind != Step1.K.Set || s.E.Impure))
                    return false;
                chain.Add(t);
                foreach (var s in t.L)
                    here[s.V] = s.E;
                var ask = Whole(t.End.E, here);
                if (ask.Op is not (>= O.Eq and <= O.UGe))
                    return false;
                var (l, r) = (ask.A[0], ask.A[1]);
                if (!asks)
                {
                    if (ask.Op is not (O.Eq or O.Ne))
                        return false;
                    int same = ask.Is(O.Eq) ? t.Next[0] : t.Next[1], other = ask.Is(O.Eq) ? t.Next[1] : t.Next[0];
                    if (l.Is(O.Sub) && r.IsNum && r.N == 0)
                        (l, r) = (l.A[0], l.A[1]);
                    if (Bared(l) is not { Op: O.Load, Size: 1 or 2 } a || Bared(r) is not { Op: O.Load, Size: 1 or 2 } b || a.Size != b.Size || wide > 0 && a.Size != wide || no >= 0 && no != other)
                        return false;
                    twins.Add((a.A[0], b.A[0]));
                    wide = a.Size;
                    no = other;
                    asks = true;
                    t = P[same];
                }
                else if (r.IsNum && r.N == 0 && Bared(l) is { Op: O.Load, Size: 1 or 2 } a)
                {
                    if (ask.Op is not (O.Eq or O.Ne) || a.Size != wide || !a.A[0].Reads(twins[^1].l) && !a.A[0].Reads(twins[^1].r))
                        return false;
                    int same = ask.Is(O.Eq) ? t.Next[0] : t.Next[1], other = ask.Is(O.Eq) ? t.Next[1] : t.Next[0];
                    if (end >= 0 && end != same)
                        return false;
                    end = same;
                    asks = false;
                    done++;
                    if (other == q.Index)
                        break;
                    t = P[other];
                }
                else
                {
                    if (done > 0 || wide != 1 || !t.Next.Contains(q.Index))
                        return false;
                    done = 1;
                    end = t.Next[0] == q.Index ? t.Next[1] : t.Next[0];
                    room = t.Next[0] == q.Index ? ask : Ex.Mk(O.LNot, 1, ask);
                    break;
                }
            }
            var inside = chain.Select(x => x.Index).ToHashSet();
            if (inside.Contains(no) || inside.Contains(end) || q.Prev.Count(inside.Contains) != 1 || q.Phis.Count == 0)
                return false;
            int self = q.Prev.IndexOf(chain[^1].Index);
            if (self < 0)
                return false;
            var first = new Dictionary<Va, Ex>();
            var rough = new HashSet<Va>();
            var by = new Dictionary<Va, long>();
            foreach (var x in q.Phis.Where(x => live.Contains(x.V)))
            {
                if (Before(q, x, inside, own) is not { } b || x.From[self] == null)
                    return false;
                var next = Whole(Ex.Of(x.From[self]), here);
                if (Lends(next, x.V))
                    rough.Add(x.V);
                if (rough.Contains(x.V) || next.Is(O.Var) && next.V == x.V)
                {
                    first[x.V] = b;
                    continue;
                }
                if (room != null && next is { Op: O.Zext } half && half.A[0] is { Op: O.Add } sum && sum.A[1].IsNum && sum.A[0].Is(O.Low) && sum.A[0].A[0] is { Op: O.Var } self_ && self_.V == x.V)
                {
                    first[x.V] = b;
                    by[x.V] = sum.A[1].I;
                    continue;
                }
                if (!next.Is(O.Add) || !next.A[0].Is(O.Var) || next.A[0].V != x.V || !next.A[1].IsNum)
                    return false;
                first[x.V] = b;
                if (next.A[1].I == done * wide)
                    asked.Add(x.V);
                else if (room == null)
                    return false;
                by[x.V] = next.A[1].I;
            }
            Ex Start(Ex at, long k)
            {
                var l = new List<Ex>();
                long off = 0;
                if (!Line(at, l, ref off) || at.Any(y => y.Is(O.Var) && rough.Contains(y.V)))
                    return null;
                int counts = 0;
                var o = new List<Ex>();
                foreach (var y in l)
                {
                    if (y.Is(O.Var) && first.TryGetValue(y.V, out var b))
                    {
                        if (asked.Contains(y.V))
                            counts++;
                        else if (by.ContainsKey(y.V))
                            return null;
                        o.Add(Whole(b, here));
                    }
                    else if (y.Any(z => z.Is(O.Var) && (first.ContainsKey(z.V) || here.ContainsKey(z.V)) || z.Is(O.Load) || z.Is(O.Undef)))
                        return null;
                    else
                        o.Add(y);
                }
                return counts == 1 ? Sum(o, off - k * wide, ptr) : null;
            }
            Ex left = null, right = null;
            for (int k = 0; k < twins.Count; k++)
            {
                var (a, b) = (Start(twins[k].l, k), Start(twins[k].r, k));
                if (a == null || b == null || k > 0 && !(a.Reads(left) && b.Reads(right)))
                    return false;
                (left, right) = (a, b);
            }
            foreach (var x in chain)
                foreach (var s in x.L)
                    if (Whole(s.E, here).Any(y => y.Is(O.Load) && y.Size != wide))
                        return false;
            left = Short(left);
            right = Short(right);
            if (room != null && (count = Rounds()) == null)
                return false;

            // how many bytes: what the loop's own question allows, when the code made sure there is at least one
            Ex Rounds()
            {
                var (l, r) = (room.A.Length > 0 ? room.A[0] : null, room.A.Length > 1 ? room.A[1] : null);
                if (r == null || room.Op is not (O.Lt or O.ULt or O.Ne or O.Gt or O.UGt))
                    return null;
                bool Counts(Ex e) => e.Any(y => y.Is(O.Var) && by.ContainsKey(y.V));
                if (Counts(r))
                {
                    if (Counts(l))
                        return null;
                    (l, r) = (r, l);
                    if (room.Op is O.Lt or O.ULt)
                        return null;
                }
                else if (room.Op is O.Gt or O.UGt && !(r.IsNum && r.N == 0))
                    return null;
                if (r.Any(y => y.Is(O.Load) || y.Is(O.Undef) || y.Is(O.Var) && (first.ContainsKey(y.V) || here.ContainsKey(y.V))))
                    return null;
                var o = new List<Ex>();
                long off = 0, step = 0;
                bool low = l.Is(O.Low);
                if (low)
                {
                    l = l.A[0];
                    r = Ex.Fit(r, l.Size, true);
                }
                if (!Line(l, o, ref off))
                    return null;
                for (int i = 0; i < o.Count; i++)
                    if ((o[i] is { Op: O.Low } h ? h.A[0] : o[i]) is { Op: O.Var } its && by.TryGetValue(its.V, out long d))
                    {
                        step += d;
                        o[i] = Ex.Low(Whole(first[its.V], here), o[i].Size);
                    }
                    else if (Counts(o[i]) || o[i].Any(y => y.Is(O.Var) && first.ContainsKey(y.V)))
                        return null;
                int size = l.Size;
                var begin = Short(Sum(o, off, size)); /* begin is what is asked after the first round */
                Ex n = step == 1 ? Short(Ex.Mk(O.Add, size, Ex.Mk(O.Sub, size, r, begin), Ex.Num(1, size))) : step == -1 && room.Op is O.Ne or O.Gt or O.UGt ? Short(Ex.Mk(O.Add, size, Ex.Mk(O.Sub, size, begin, r), Ex.Num(1, size))) : null;
                if (n == null)
                    return null;
                if (n.IsNum)
                    return n.I > 0 ? n : null;
                if (room.Is(O.Ne) && step == 1 && r.Any(y => y.Is(O.Var)))
                {
                    return Sure(n) ? n : null;
                }
                return Sure(n) ? n : null;
            }
            bool Sure(Ex n)
            {
                var x = q;
                for (int k = 0; k < 6; k++)
                {
                    var from = x.Prev.Where(i => !inside.Contains(i)).ToList();
                    if (from.Count != 1)
                        return false;
                    var u = P[from[0]];
                    if (u.End?.Kind == Step1.K.If && u.Next.Count == 2 && u.Next[0] != u.Next[1])
                    {
                        var said = u.End.E;
                        if (said is { Op: O.Cond } && said.A[0].Is(O.Var) && def.TryGetValue(said.A[0].V, out var fd) && fd.E.Is(O.Flags))
                            said = Ex.Mk(O.Cond, 1, false, said.N, new[] { fd.E });
                        var c = Whole(said, new());
                        bool yes = u.Next[0] == x.Index;
                        if (c.Op is >= O.Eq and <= O.UGe && c.A[1].IsNum && c.A[1].N == 0 && Bare_(c.A[0]).Reads(Bare_(n)) && (yes ? c.Op is O.Gt or O.UGt or O.Ne : c.Op is O.Le or O.ULe or O.Eq))
                            return true;
                    }
                    x = u;
                }
                return false;
            }
            Ex Bare_(Ex e)
            {
                e = Whole(e, new());
                while (e.Op is O.Zext or O.Sext or O.Low || e.Is(O.Var) && def.TryGetValue(e.V, out var d) && d.E.Op is O.Zext or O.Sext or O.Low or O.Var)
                    e = e.Is(O.Var) ? def[e.V].E : e.A[0];
                return e;
            }

            // what the rest of the function takes from it: which of the two was less, or how far apart they were
            bool? sign = null;
            bool Below(Va v) => here.TryGetValue(v, out var e) && Twin(e);
            bool Twin(Ex e) => e.Is(O.Flags) && Whole(e, here) is { Op: O.Flags, Name: "cmp" } g && Bared(g.A[0]) is { Op: O.Load, Size: 1 or 2 } a && Bared(g.A[1]) is { Op: O.Load, Size: 1 or 2 } b && twins.Any(w => w.l.Reads(a.A[0]) && w.r.Reads(b.A[0]));
            bool Apart_(Va v) => here.TryGetValue(v, out var e) && Whole(e, here) is var g && (g.Is(O.Zext) ? g.A[0] : g) is { Op: O.Sub, Size: 4 } d && Bared(d.A[0]) is { Op: O.Load, Size: 1 or 2 } a && Bared(d.A[1]) is { Op: O.Load, Size: 1 or 2 } b && twins.Any(w => w.l.Reads(a.A[0]) && w.r.Reads(b.A[0]));
            foreach (var x in P[no].Phis.Where(x => no != end))
                if (Enumerable.Range(0, P[no].Prev.Count).All(i => inside.Contains(P[no].Prev[i]) && x.From[i] != null && Below(x.From[i])))
                    flags.Add(x.V);
            var apart = new HashSet<Va>();
            if (no == end)
                foreach (var x in P[no].Phis)
                    if (Enumerable.Range(0, P[no].Prev.Count).All(i => inside.Contains(P[no].Prev[i]) && x.From[i] != null && Apart_(x.From[i])))
                        apart.Add(x.V);
            if (no != end && P[no].Prev.All(inside.Contains))
                foreach (var s in P[no].L)
                    if (s.V != null && Twin(s.E))
                        flags.Add(s.V); /* compared once more, out of the loop */
            /* asked where they are known to differ: less or not */
            O Which(Ex e) => !e.Is(O.Cond) || !e.A[0].Is(O.Var) || !flags.Contains(e.A[0].V) && !Below(e.A[0].V) ? O.Undef : (Cc)(int)e.N switch
            {
                Cc.B or Cc.BE or Cc.L or Cc.LE => O.Lt,
                Cc.A or Cc.AE or Cc.G or Cc.GE => O.Gt,
                _ => O.Undef
            };
            bool Mine(Va v) => first.ContainsKey(v) || here.ContainsKey(v) || flags.Contains(v) || apart.Contains(v);
            bool ok = true;
            bool exact = false;
            void See(Ex e, bool sure)
            {
                if (e == null || !ok)
                    return;
                if (Which(e) != O.Undef)
                {
                    bool g = (Cc)(int)e.N is Cc.L or Cc.LE or Cc.G or Cc.GE;
                    if (!sure || sign != null && sign != g)
                        ok = false;
                    sign = g;
                    return;
                }
                if (sure && Twin(e))
                    return;
                if (e.Is(O.Var) && Mine(e.V))
                {
                    if (apart.Contains(e.V) || Apart_(e.V))
                        exact = true;
                    else
                        ok = false;
                }
                foreach (var a in e.A)
                    See(a, sure);
            }
            foreach (var x in P)
                if (!inside.Contains(x.Index))
                {
                    bool sure = x.Index == no && no != end && P[no].Prev.All(inside.Contains); /* there they did differ */
                    foreach (var s in x.L.Append(x.End))
                        if (s != null && !Asleep(s))
                        {
                            See(s.E, sure);
                            See(s.At_, sure);
                        }
                    foreach (var y in x.Phis.Where(y => live.Contains(y.V)))
                    {
                        if (flags.Contains(y.V) || apart.Contains(y.V))
                            continue;
                        for (int i = 0; i < y.From.Length; i++)
                            if (y.From[i] != null && Mine(y.From[i]))
                            {
                                if (Apart_(y.From[i]) && no == end && P[no].Prev.All(inside.Contains))
                                    exact = true;
                                else
                                    ok = false;
                            }
                    }
                }
            if (!ok || exact && (no != end || room != null) || sign == true && room == null)
                return false;

            var c = New(q.Phis[0].V.Key, 4);
            var word = room != null ? sign == true ? "memcmp_signed" : "memcmp" : wide == 2 ? "wcscmp" : "strcmp";
            var n = new Step1 { Kind = Step1.K.Set, V = c, Size = 4, At = q.At, E = count != null ? Ex.Raw(O.Asm, 4, word, true, left, right, count) : Ex.Raw(O.Asm, 4, word, true, left, right) };
            Ex Said(Ex e) => e == null ? null : Which(e) is var w && w != O.Undef ? Ex.Mk(w, 1, Ex.Of(c), Ex.Num(0, 4)) : e.Is(O.Var) && (apart.Contains(e.V) || Apart_(e.V)) ? Ex.Fit(Ex.Of(c), e.Size) : e.A.Length == 0 ? e : e.With(e.A.Select(Said).ToArray());
            foreach (var x in P)
                if (!inside.Contains(x.Index))
                {
                    foreach (var s in x.L.Append(x.End))
                        if (s != null)
                        {
                            s.E = Said(s.E);
                            s.At_ = Said(s.At_);
                        }
                    x.Phis.RemoveAll(y => flags.Contains(y.V) || apart.Contains(y.V));
                }
            foreach (int to in new[] { no, end }.Distinct())
            {
                var x = P[to];
                for (int i = x.Prev.Count - 1; i >= 0; i--)
                    if (inside.Contains(x.Prev[i]))
                    {
                        var had = x.Phis.Select(y => y.From[i]).ToList();
                        x.Prev.RemoveAt(i);
                        foreach (var y in x.Phis)
                            y.From = y.From.Where((_, k) => k != i).ToArray();
                        if (!x.Prev.Skip(i).Contains(q.Index) && !x.Prev.Contains(-1))
                        {
                            x.Prev.Add(-1);
                            for (int k = 0; k < had.Count; k++)
                                x.Phis[k].From = x.Phis[k].From.Append(had[k] != null && Mine(had[k]) ? null : had[k]).ToArray();
                        }
                    }
                x.Prev[x.Prev.IndexOf(-1)] = q.Index;
            }
            foreach (var x in chain)
            {
                x.L.Clear();
                x.Phis.Clear();
                if (x == q)
                {
                    q.Phis.AddRange(own);
                    continue;
                }
                x.Prev.Clear();
                x.Next.Clear();
                x.End = null;
            }
            q.Prev.RemoveAt(self);
            q.L.Add(n);
            q.Next.Clear();
            q.Next.Add(no);
            if (no == end)
                q.End = null;
            else
            {
                q.Next.Add(end);
                q.End = new Step1 { Kind = Step1.K.If, E = Ex.Mk(O.Ne, 1, Ex.Of(c), Ex.Num(0, 4)), At = q.At };
            }
            // "less gives -1, more gives 1, the same gives 0" is the answer itself
            if (no != end && P[no] is { End: null, Phis.Count: 0 } u && u.Prev.Count == 1 && u.Next.Count == 1 && u.Next[0] != q.Index && (u.Next[0] == end ? null : P[end]) is var w0 && (w0 == null || w0 is { End: null, Phis.Count: 0 } && w0.Next.Count == 1 && u.Next[0] == w0.Next[0]) && u.L.Concat(w0?.L ?? new()).All(s => s.Kind == Step1.K.Set && !s.E.Impure))
            {
                Index();
                var m = P[u.Next[0]];
                int iu = m.Prev.IndexOf(u.Index), iw = m.Prev.IndexOf(w0?.Index ?? q.Index);
                var hu = u.L.ToDictionary(s => s.V, s => s.E);
                var hw = (w0?.L ?? new()).ToDictionary(s => s.V, s => s.E);
                long At(Ex e, int v) => Put(e, c, Ex.Num(v, 4)) is { IsNum: true } r ? (int)(uint)(ulong)r.N : 99;
                var one = new Dictionary<Phi, Va>();
                bool all = true;
                foreach (var x in m.Phis)
                {
                    if (x.From[iu] == x.From[iw] && x.From[iu] is { } both && !hu.ContainsKey(both))
                    {
                        one[x] = both;
                        continue;
                    }
                    if (x.From[iu] != null && x.From[iw] != null && Whole(Ex.Of(x.From[iw]), hw) is { IsNum: true, N: var zero } && zero == 0 && Whole(Ex.Of(x.From[iu]), hu) is var how && !how.Any(y => y.Is(O.Var) && y.V != c || y.Loads || y.Impure) && At(how, -1) == -1 && At(how, 1) == 1)
                        one[x] = null;
                    else
                        all = false;
                }
                if (all && one.Values.Any(v => v == null))
                {
                    n.E.N = 1;
                    foreach (var (x, v) in one.ToList())
                    {
                        var z = v;
                        if (z == null)
                        {
                            z = New(x.V.Key, x.V.Size);
                            q.L.Add(new Step1 { Kind = Step1.K.Set, V = z, Size = z.Size, At = q.At, E = Ex.Fit(Ex.Of(c), z.Size) });
                        }
                        x.From[iu] = z;
                    }
                    m.Prev[iu] = q.Index;
                    w0?.Prev.Remove(q.Index);
                    if (w0 == null || w0.Prev.Count == 0)
                    {
                        m.Prev.RemoveAt(iw);
                        foreach (var x in m.Phis)
                            x.From = x.From.Where((_, i) => i != iw).ToArray();
                        w0?.L.Clear();
                        w0?.Next.Clear();
                    }
                    u.L.Clear();
                    u.Prev.Clear();
                    u.Next.Clear();
                    q.End = null;
                    q.Next.Clear();
                    q.Next.Add(m.Index);
                }
            }
            return true;
        }
    }
}
