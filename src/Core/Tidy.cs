using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Makes a lifted function short: only what is used stays, in the size it is used, where it is used.</summary>
    public sealed partial class Tidy
    {
        readonly Lifter f; readonly List<Part> P; readonly int ptr; readonly Dictionary<Va, int> need = new(); readonly Dictionary<Va, Step1> def = new(); readonly Dictionary<Va, Phi> phi = new(); bool changed;
        public Tidy(Lifter f, int ptr)
        {
            this.f = f;
            P = f.Parts;
            this.ptr = ptr;
        }

        public void Run()
        {
            Index();
            One();
            Loops();
            Rests();
            Knows();
            Tests();
            foreach (var q in P)
                foreach (var s in q.L)
                    if (s.E != null && s.E.Any(x => x.Is(O.Call)))
                        s.E = Target(Args(s.E));
            Answers();
            Need(true);
            Narrow();
            Fixed();
            foreach (var q in P)
                foreach (var x in q.Phis)
                    foreach (var v in x.From)
                        Va.Join(x.V, v);
            for (int round = 0; round < 40; round++)
            {
                changed = false;
                Index();
                Move();
                Drop();
                if (round >= 2)
                    Apart();
                if (round == 1 || round == 4)
                    Divisions();
                if (!changed && round > 4)
                {
                    if (late)
                        break;
                    late = true;
                    Tests();
                }
            }
            foreach (var s in Steps())
                if (s.E != null && s.E.Any(x => x.Is(O.Call)))
                    s.E = Bare(s.E);
            foreach (var q in P)
                foreach (var s in q.L)
                    if (s.Kind == Step1.K.Do && s.E.Is(O.Call) && s.E.A.Skip(1).Any(x => x.Any(y => y.Is(O.Cookie))))
                        s.E = null;
            foreach (var q in P)
                q.L.RemoveAll(s => s.E == null || s.Kind == Step1.K.Set && s.E.Is(O.Undef)); // to set a variable to nothing in particular is to leave it
            foreach (var q in P)
                q.L.RemoveAll(s => s.Kind == Step1.K.Store && s.E.Any(x => x.Is(O.Cookie)) || s.Kind == Step1.K.Store && s.At_.Is(O.Frame) && s.E.Is(O.Load) && s.E.Size == s.Size && s.E.A[0].Same(s.At_) || s.Kind == Step1.K.Set && s.E.Is(O.Var) && s.E.V.Root == s.V.Root);
            foreach (var s in Steps())
            {
                s.E = Longs(s.E);
                s.At_ = Longs(s.At_);
            }
            for (int k = 0; k < 4 && Merge(); k++)
            {
            }
        }

        /// <summary>"b = a" makes two variables of what was one in the source, unless both are needed with different values: then they stay apart.</summary>
        bool Merge()
        {
            static bool Copy(Step1 s) => s.Kind == Step1.K.Set && s.E.Is(O.Var) && s.V.Root is var a && s.E.V.Root is var b && a != b && a.Size == b.Size && s.V.Size == a.Size && s.E.Size == a.Size && a.Real == b.Real && !(a.Entry && b.Entry);
            var no = new Dictionary<Va, int>();
            foreach (var q in P)
                foreach (var s in q.L)
                    if (Copy(s))
                    {
                        no.TryAdd(s.V.Root, no.Count);
                        no.TryAdd(s.E.V.Root, no.Count);
                    }
            if (no.Count == 0)
                return false;
            int w = no.Count + 63 >> 6;
            var In = P.Select(_ => new ulong[w]).ToArray();
            var clash = new ulong[no.Count][];
            for (int k = 0; k < clash.Length; k++)
                clash[k] = new ulong[w];
            void Read(Ex e, ulong[] live)
            {
                if (e == null)
                    return;
                if (e.Is(O.Var))
                {
                    if (no.TryGetValue(e.V.Root, out int k))
                        live[k >> 6] |= 1UL << k;
                    return;
                }
                foreach (var a in e.A)
                    Read(a, live);
            }
            ulong[] Back(Part q, bool note)
            {
                var live = new ulong[w];
                foreach (int n in q.Next)
                    for (int k = 0; k < w; k++)
                        live[k] |= In[n][k];
                Read(q.End?.E, live);
                Read(q.End?.At_, live);
                for (int i = q.L.Count - 1; i >= 0; i--)
                {
                    var s = q.L[i];
                    if (s.V != null && no.TryGetValue(s.V.Root, out int d))
                    {
                        if (note)
                        {
                            int from = s.E.Is(O.Var) && no.TryGetValue(s.E.V.Root, out int u) ? u : -1;
                            for (int k = 0; k < w; k++)
                            {
                                ulong x = live[k];
                                if (k == d >> 6)
                                    x &= ~(1UL << d);
                                if (from >= 0 && k == from >> 6)
                                    x &= ~(1UL << from);
                                clash[d][k] |= x;
                            }
                        }
                        if (s.V.Size == s.V.Root.Size)
                            live[d >> 6] &= ~(1UL << d);
                    }
                    Read(s.E, live);
                    Read(s.At_, live);
                }
                return live;
            }
            for (bool more = true; more;)
            {
                more = false;
                for (int b = P.Count - 1; b >= 0; b--)
                {
                    var l = Back(P[b], false);
                    if (!l.AsSpan().SequenceEqual(In[b]))
                    {
                        In[b] = l;
                        more = true;
                    }
                }
            }
            foreach (var q in P)
                Back(q, true);
            /* what comes from outside is there from the start */
            var first = In[0];
            foreach (var (v, k) in no)
                if (v.Entry)
                    for (int j = 0; j < w; j++)
                        clash[k][j] |= first[j] & (j == k >> 6 ? ~(1UL << k) : ~0UL);
            bool did = false;
            var gone = new HashSet<Va>();
            foreach (var q in P)
                foreach (var s in q.L)
                {
                    if (!Copy(s))
                        continue;
                    Va a = s.V.Root, b = s.E.V.Root;
                    if (gone.Contains(a) || gone.Contains(b))
                        continue;
                    int x = no[a], y = no[b];
                    if ((clash[x][y >> 6] >> y & 1) != 0 || (clash[y][x >> 6] >> x & 1) != 0)
                        continue;
                    Va.Join(a, b);
                    gone.Add(a);
                    gone.Add(b);
                    did = true;
                }
            foreach (var q in P)
                q.L.RemoveAll(s => s.Kind == Step1.K.Set && s.E.Is(O.Var) && s.E.V.Root == s.V.Root && s.E.Size == s.V.Root.Size);
            return did;
        }

        /// <summary>How long a text of the program is, is known.</summary>
        Ex Long(Ex e)
        {
            if (!e.Is(O.Asm) || e.Name is not ("strlen" or "wcslen") || !e.A[0].IsNum)
                return e;
            long at = (long)(ulong)e.A[0].N;
            int w = e.Name[0] == 'w' ? 2 : 1;
            for (int n = 0; n < 1000; n++)
            {
                int c = 0;
                for (int k = 0; k < w; k++)
                {
                    int b = f.Fixed(at + n * w + k) ? f.Byte(at + n * w + k) : -1;
                    if (b < 0)
                        return e;
                    c |= b;
                }
                if (c == 0)
                    return Ex.Num((UInt128)n, e.Size);
            }
            return e;
        }
        Ex Longs(Ex e) => e == null || e.A.Length == 0 || !e.Any(x => x.Is(O.Asm)) ? e : Long(e.With(e.A.Select(Longs).ToArray()));
        /// <summary>A register that holds a number for a while is that number, also when it holds something else later.</summary>
        void Fixed()
        {
            var to = new Dictionary<Va, Ex>();
            foreach (var q in P)
                foreach (var s in q.L)
                    if (s.Kind == Step1.K.Set && s.E.IsNum)
                        to[s.V] = s.E;
            Ex S(Ex e) => e == null ? null : e.Is(O.Var) ? to.TryGetValue(e.V, out var n) ? Ex.Fit(n, e.Size) : e : e.A.Length == 0 ? e : Long(e.With(e.A.Select(S).ToArray()));
            foreach (var s in Steps())
            {
                if (s.Kind == Step1.K.Set && s.E.Is(O.Var) && s.E.Size == s.V.Size)
                    continue; /* a copy can still turn out to be the same variable */
                s.E = S(s.E);
                s.At_ = S(s.At_);
            }
        }

        /// <summary>Registers nobody filled aren't given to a call.</summary>
        static Ex Bare(Ex e)
        {
            if (e.A.Length == 0)
                return e;
            var a = e.A.Select(Bare).ToArray();
            if (!e.Is(O.Call))
                return e.With(a);
            int n = a.Length;
            while (n > 1 && (a[n - 1].Is(O.Undef) || a[n - 1].Is(O.Low) && a[n - 1].A[0].Is(O.Undef)))
                n--;
            return n == a.Length ? e.With(a) : new Ex { Op = O.Call, A = a[..n], Size = e.Size, At = e.At };
        }

        /// <summary>A variable that is the same on every way here, or something nobody set, is that one thing.</summary>
        void One()
        {
            var to = new Dictionary<Va, Va>();
            Va R(Va v)
            {
                while (to.TryGetValue(v, out var u))
                    v = u;
                return v;
            }
            for (bool more = true; more;)
            {
                more = false;
                foreach (var q in P)
                    foreach (var x in q.Phis)
                    {
                        if (to.ContainsKey(x.V))
                            continue;
                        Va only = null;
                        bool one = true;
                        foreach (var v in x.From)
                        {
                            var r = v == null ? null : R(v);
                            if (r == null || r == x.V || r == only || def.TryGetValue(r, out var s) && s.E.Is(O.Undef))
                                continue;
                            if (only != null)
                            {
                                one = false;
                                break;
                            }
                            only = r;
                        }
                        if (one && only != null && only.Size == x.V.Size)
                        {
                            to[x.V] = only;
                            more = true;
                        }
                    }
            }
            if (to.Count == 0)
                return;
            Ex S(Ex e)
            {
                if (e == null)
                    return null;
                if (e.Is(O.Var))
                    return R(e.V) is var r && r != e.V ? Ex.Of(r) : e;
                if (e.A.Length == 0)
                    return e;
                return e.With(e.A.Select(S).ToArray());
            }
            foreach (var q in P)
            {
                q.Phis.RemoveAll(x => to.ContainsKey(x.V));
                foreach (var x in q.Phis)
                    for (int i = 0; i < x.From.Length; i++)
                        if (x.From[i] != null)
                            x.From[i] = R(x.From[i]);
            }
            foreach (var s in Steps())
            {
                s.E = S(s.E);
                s.At_ = S(s.At_);
            }
            Index();
        }

        /// <summary>Several comparisons that lead to one jump: each says yes or no where it is made, so the jump doesn't have to ask the processor's flags.</summary>
        bool late; void Tests()
        {
            var made = new Dictionary<(Va, int), Va>();
            var after = new List<(Va of, Step1 step)>();
            var joins = new List<(Part at, Phi x)>();
            var where = P.SelectMany(q => q.Phis.Select(x => (x, q))).ToDictionary(x => x.x, x => x.q);
            Va Yes(Va v, int cc) // the answer to this question, as a variable of its own
            {
                if (v == null)
                    return null;
                if (made.TryGetValue((v, cc), out var y))
                    return y;
                made[(v, cc)] = y = new Va { Key = v.Key, Size = 1, Ver = 1000000 + made.Count };
                if (phi.TryGetValue(v, out var j))
                {
                    var x = new Phi { V = y, From = new Va[j.From.Length] };
                    joins.Add((where[j], x));
                    for (int i = 0; i < j.From.Length; i++)
                        x.From[i] = Yes(j.From[i], cc);
                }
                else
                    after.Add((v, new Step1 { Kind = Step1.K.Set, V = y, Size = 1, E = Ex.Mk(O.Cond, 1, false, (UInt128)cc, new[] { Ex.Of(v) }), At = def.TryGetValue(v, out var d) ? d.At : 0 }));
                return y;
            }
            Ex S(Ex e) => e == null || e.A.Length == 0 ? e : e.Is(O.Cond) && e.A[0].Is(O.Var) && (phi.ContainsKey(e.A[0].V) || late && def.TryGetValue(e.A[0].V, out var set) && set.E.Is(O.Flags) && !Ex.Mk(O.Cond, 1, false, e.N, new[] { set.E }).Is(O.Cond)) ? Ex.Of(Yes(e.A[0].V, (int)e.N)) : e.With(e.A.Select(S).ToArray());
            foreach (var s in Steps())
            {
                s.E = S(s.E);
                s.At_ = S(s.At_);
            }
            if (made.Count == 0)
                return;
            foreach (var (at, x) in joins)
                at.Phis.Add(x);
            foreach (var g in after.GroupBy(x => x.of))
                foreach (var q in P)
                {
                    int k = q.L.FindIndex(s => s.V == g.Key);
                    if (k >= 0)
                    {
                        q.L.InsertRange(k + 1, g.Select(x => x.step));
                        break;
                    }
                    if (g.Key.Entry && q.Index == 0)
                    {
                        q.L.InsertRange(0, g.Select(x => x.step));
                        break;
                    }
                }
            Index();
        }

        IEnumerable<Step1> Steps()
        {
            foreach (var q in P)
            {
                foreach (var s in q.L)
                    yield return s;
                if (q.End != null)
                    yield return q.End;
            }
        }
        void Index()
        {
            def.Clear();
            phi.Clear();
            foreach (var q in P)
            {
                foreach (var x in q.Phis)
                    phi[x.V] = x;
                foreach (var s in q.L)
                    if (s.V != null)
                        def[s.V] = s;
            }
        }

        // ---- how much of a value is used ----

        /// <summary>The size a value was made in, through every way it can come: 0 when nothing says. -1: from a call.</summary>
        int Made(Ex e, bool bits, HashSet<Va> seen)
        {
            switch (e.Op)
            {
                case O.Zext:
                    return e.A[0].Size;
                case O.Num:
                    return e.Size == 8 && e.I != (int)e.I && e.N > uint.MaxValue ? 8 : -2;
                case O.Undef:
                    return 0;
                case O.Ins:
                    return bits || e.Size == 16 ? e.A[1].Size : e.Size;
                case O.Low:
                    return e.A[0].Is(O.Var) && def.TryGetValue(e.A[0].V, out var d0) && d0.E.Is(O.Call) ? -1 : e.Size;
                case O.Call:
                    return -1;
                case O.Sel:
                    {
                        int x = Made(e.A[1], bits, seen), y = Made(e.A[2], bits, seen);
                        return x > 0 || y > 0 ? Math.Max(x, y) : x == -2 ? y : x;
                    }
            }
            if (!e.Is(O.Var))
                return e.Size;
            if (!seen.Add(e.V))
                return -3;
            if (e.V.Entry)
                return e.V.Key is 1 or 2 or 8 or 9 or >= 32 and < 36 or > Lifter.SLOT ? -4 : 0;
            if (def.TryGetValue(e.V, out var d))
                return Made(d.E, bits, seen);
            if (!phi.TryGetValue(e.V, out var f))
                return e.Size;
            int most = 0;
            bool call = false, num = false, entry = false, none = false;
            foreach (var v in f.From)
            {
                int k = Made(Ex.Of(v), bits, seen);
                if (k > 0)
                    most = Math.Max(most, k);
                else if (k == -1)
                    call = true;
                else if (k == -2)
                    num = true;
                else if (k == -4)
                    entry = true;
                else if (k == 0)
                    none = true;
            }
            return none ? 0 : entry ? -4 : call ? -1 : most > 0 ? most : num ? -2 : -3;
        }
        /// <summary>The register that only led to the function, by the list of its class's functions, isn't something it is given.</summary>
        Ex Target(Ex c)
        {
            if (!c.Is(O.Call))
                return c.A.Length == 0 ? c : c.With(c.A.Select(Target).ToArray());
            if (c.A[0].IsNum || ptr == 4)
                return c;
            var led = new HashSet<Va>();
            var x = c.A[0];
            for (int k = 0; k < 4; k++)
            {
                if (x.Is(O.Var))
                {
                    led.Add(x.V);
                    if (!def.TryGetValue(x.V, out var d))
                        break;
                    x = d.E;
                }
                else if (x.Is(O.Load))
                    x = x.A[0].Is(O.Add) && x.A[0].A[1].IsNum ? x.A[0].A[0] : x.A[0];
                else
                    break;
                if (x.Is(O.Var) && c.A.Length > 1 && c.A[1].Same(x))
                    break; /* the object itself */
            }
            int n = c.A.Length;
            while (n > 2 && c.A[n - 1].Is(O.Var) && led.Contains(c.A[n - 1].V))
                n--;
            return n == c.A.Length ? c : new Ex { Op = O.Call, A = c.A[..n], Size = c.Size, At = c.At, F = c.F, N = c.N, Name = c.Name };
        }
        Ex Args(Ex c) => c.With(c.A.Select((x, k) =>
        {
            if (k == 0 || x.Size < 8 || !c.Is(O.Call))
                return x;
            if (x.Is(O.Ins))
                return Ex.Mk(O.Zext, x.Size, x.A[1]);
            if (x.Is(O.Var) && def.TryGetValue(x.V, out var part) && part.E.Is(O.Ins))
                return Ex.Mk(O.Zext, x.Size, part.E.A[1]); // what stands above a small value says nothing
            if (x.Is(O.Undef))
                return x;
            var v = x.Is(O.Low) && x.A[0].Is(O.Var) ? x.A[0] : x;
            int n = Made(v, v.Is(O.Var) && v.V.Key >= Lifter.SLOT / 2, new());
            return n is 4 or 8 && n < x.Size ? Ex.Low(x, n) : x;
        }).ToArray());

        /// <summary>What a return gives back, or null when that is only something left in the register.</summary>
        void Answers()
        {
            var ends = P.Where(q => q.End?.Kind == Step1.K.Return).Select(q => q.End).ToList();
            if (ends.Count == 0)
                return;
            var whole = ends.Select(x => x.E).ToList();
            var real = ends.Select(x => x.At_).ToList();
            foreach (var x in ends)
                x.E = x.At_ = null;
            if (!All(whole, false))
                All(real, true);
            bool All(List<Ex> from, bool decimals)
            {
                if (f.Answer != Lifter.Gives.Unknown)
                {
                    for (int i = 0; i < ends.Count; i++)
                    {
                        var (k, e) = Answer(from[i], decimals);
                        if (k != Said.Nothing)
                            ends[i].E = e;
                    }
                    return ends.Any(x => x.E != null);
                }
                // one function answers on every way out or on none: a way that never set the register says there is no answer, one that set it on purpose says there is
                var l = from.Select(e => Answer(e, decimals)).ToList();
                if (l.Any(x => x.how == Said.Nothing) || l.All(x => x.how != Said.Sure) && l.Any(x => x.how == Said.Left))
                    return false;
                int size = l.Any(x => x.how == Said.Sure && !x.e.IsNum) ? l.Where(x => x.how == Said.Sure && !x.e.IsNum).Max(x => x.e.Size) : 16;
                for (int i = 0; i < ends.Count; i++)
                    ends[i].E = l[i].how == Said.Left ? Ex.Low(l[i].e, size) : l[i].e;
                return true;
            }
        }
        /* never set; left there by something else; what the function called last gives; set for the caller */
        enum Said
        {
            Nothing, Left, Called, Sure
        }
        (Said how, Ex e) Answer(Ex e, bool real)
        {
            if (e == null)
                return (Said.Nothing, null);
            bool open = f.Answer == Lifter.Gives.Unknown;
            if (real && open && Untouched(e))
                return (Said.Nothing, null);
            if (!e.Is(O.Var) || def.TryGetValue(e.V, out var d) && d.E.Is(O.Call))
                return (e.Is(O.Var) ? Said.Called : Said.Sure, e);
            int n = Made(e, true, new());
            if (e.V.Key >= 20 && e.V.Key < 32)
                return (Said.Sure, e);
            if (n == 0 || n == -3)
                return (Said.Nothing, null);
            if (open)
            {
                if (n == -1)
                    return (Said.Left, e);
                if (need.Count == 0)
                    Need(false);
                bool Left(Va v, HashSet<Va> seen) => seen.Add(v) && ((real ? need.GetValueOrDefault(v) > 0 : Leads(v)) && !phi.ContainsKey(v) || def.TryGetValue(v, out var q) && q.E.Is(O.Low) && q.E.A[0].Is(O.Var) && Left(q.E.A[0].V, seen) || phi.TryGetValue(v, out var x) && x.From.Any(y => Left(y, seen)));
                if (Left(e.V, new()))
                    return (Said.Left, e);
            }
            int size = n == -2 ? Math.Min(4, e.Size) : n < 0 ? e.V.Key >= 32 ? 4 : ptr : n;
            var o = Ex.Low(e, Math.Min(size, e.Size));
            return (Said.Sure, n == -2 && def.TryGetValue(e.V, out var num) && num.E.IsNum ? Ex.Low(num.E, o.Size) : o);
        }

        /// <summary>The first decimal number was brought in and never read here: it is still in its place, but nobody gives it back.</summary>
        bool Untouched(Ex e)
        {
            if (!f.Entry.TryGetValue(32, out var x) || !Comes(e.V, new()))
                return false;
            bool Comes(Va v, HashSet<Va> seen) => v != null && seen.Add(v) && (v == x || phi.TryGetValue(v, out var j) && j.From.Any(y => Comes(y, seen)));
            bool first = false, read = false;
            f.Entry.TryGetValue(1, out var whole);
            foreach (var q in P)
                foreach (var s in q.End == null || q.End.Kind == Step1.K.Return ? q.L : q.L.Append(q.End))
                    foreach (var part in new[] { s.E, s.At_ })
                        if (part != null)
                            foreach (var y in part.All())
                                if (y.Is(O.Var))
                                {
                                    if (y.V == x)
                                        read = true;
                                    else if (y.V == whole)
                                        first = true;
                                }
            return first || !read;
        }

        HashSet<Va> leads; /// <summary>Whether memory is reached through a variable: then it is left over from that, and not an answer.</summary>
        bool Leads(Va v)
        {
            if (leads == null)
            {
                leads = new();
                void B(Ex at)
                {
                    foreach (var x in at.All())
                    {
                        if (x.Is(O.Var))
                            leads.Add(x.V);
                        if (x.Is(O.Load))
                            break;
                    }
                }
                foreach (var s in Steps())
                {
                    if (s.Kind == Step1.K.Store)
                        B(s.At_);
                    if (s.E != null)
                        foreach (var x in s.E.All())
                            if (x.Is(O.Load))
                                B(x.A[0]);
                }
            }
            return leads.Contains(v);
        }

        void Need(bool answers)
        {
            need.Clear();
            bool more = true;
            void Up(Va v, int d)
            {
                d = Math.Min(d, v.Size);
                if (need.GetValueOrDefault(v) < d)
                {
                    need[v] = d;
                    more = true;
                }
            }
            void W(Ex e, int d)
            {
                if (d <= 0)
                    return;
                switch (e.Op)
                {
                    case O.Var:
                        Up(e.V, d);
                        return;
                    case O.Low:
                        W(e.A[0], Math.Min(d, e.Size));
                        return;
                    case O.Zext:
                        W(e.A[0], Math.Min(d, e.A[0].Size));
                        return;
                    case O.Sext:
                        W(e.A[0], Math.Min(d, e.A[0].Size));
                        return;
                    case O.Ins:
                        W(e.A[1], Math.Min(d, e.A[1].Size));
                        if (d > e.A[1].Size)
                            W(e.A[0], d);
                        return;
                    case O.Add:
                    case O.Sub:
                    case O.Mul:
                    case O.And:
                    case O.Or:
                    case O.Xor:
                    case O.Neg:
                    case O.Not:
                        foreach (var a in e.A)
                            W(a, d);
                        return;
                    case O.Shl:
                        W(e.A[0], d);
                        W(e.A[1], 1);
                        return;
                    case O.Pack:
                        {
                            int half = d > 8 ? 8 : 4;
                            switch (e.Name)
                            {
                                case "unpcklps":
                                case "punpckldq":
                                    W(e.A[0], half);
                                    W(e.A[1], half);
                                    return;
                                case "unpcklpd":
                                case "movlhps":
                                    W(e.A[0], d);
                                    W(e.A[1], d > 8 ? 8 : 0);
                                    return;
                                case "shufps" when d <= 8:
                                    W(e.A[0], 16);
                                    return;
                                case "addps":
                                case "subps":
                                case "mulps":
                                case "divps":
                                case "minps":
                                case "maxps":
                                case "sqrtps":
                                case "paddd":
                                case "psubd":
                                case "cvtdq2ps":
                                case "cvttps2dq":
                                    foreach (var a in e.A)
                                        W(a, (d + 3) & ~3);
                                    return;
                                case "addpd":
                                case "subpd":
                                case "mulpd":
                                case "divpd":
                                case "minpd":
                                case "maxpd":
                                case "sqrtpd":
                                    foreach (var a in e.A)
                                        W(a, (d + 7) & ~7);
                                    return;
                                case "cvtps2pd":
                                case "cvtdq2pd":
                                    W(e.A[0], half);
                                    return;
                                case "cvtpd2ps":
                                    W(e.A[0], d > 4 ? 16 : 8);
                                    return;
                                case "pshufd" when d <= 4:
                                    W(e.A[0], (((int)e.N & 3) + 1) * 4);
                                    return;
                            }
                            break;
                        }
                    case O.Sel:
                        W(e.A[0], 1);
                        W(e.A[1], d);
                        W(e.A[2], d);
                        return;
                }
                foreach (var a in e.A)
                    W(a, a.Size);
            }
            while (more)
            {
                more = false;
                for (int b = P.Count - 1; b >= 0; b--)
                {
                    var q = P[b];
                    if (q.End?.E != null && (answers || q.End.Kind != Step1.K.Return))
                        W(q.End.E, q.End.E.Size);
                    for (int i = q.L.Count - 1; i >= 0; i--)
                    {
                        var s = q.L[i];
                        if (s.V != null)
                        {
                            if (s.E.Impure)
                                W(s.E, s.E.Size);
                            else
                                W(s.E, need.GetValueOrDefault(s.V));
                        }
                        else
                        {
                            if (s.At_ != null)
                                W(s.At_, s.At_.Size);
                            W(s.E, s.E.Size);
                        }
                    }
                    foreach (var x in q.Phis)
                        if (need.GetValueOrDefault(x.V) is > 0 and var d)
                            foreach (var v in x.From)
                                Up(v, d);
                }
            }
        }

        void Narrow()
        {
            // joined variables keep one size: the most any of them needs
            var up = new Dictionary<Va, Va>();
            Va R(Va v)
            {
                while (up.TryGetValue(v, out var u))
                    v = u;
                return v;
            }
            foreach (var q in P)
            {
                q.Phis.RemoveAll(x => need.GetValueOrDefault(x.V) == 0);
                foreach (var x in q.Phis)
                    foreach (var v in x.From)
                    {
                        var a = R(x.V);
                        var b = R(v);
                        if (a != b)
                            up[b] = a;
                    }
            }
            var size = new Dictionary<Va, int>();
            foreach (var (v, d) in need)
                size[R(v)] = Math.Max(size.GetValueOrDefault(R(v)), d);
            int New(Va v) => size.TryGetValue(R(v), out var d) ? d <= 2 ? d : d <= 4 ? 4 : d <= 8 ? 8 : 16 : 0;
            var old = new Dictionary<Va, int>();
            foreach (var q in P)
            {
                foreach (var x in q.Phis)
                {
                    old[x.V] = x.V.Size;
                    foreach (var v in x.From)
                        old[v] = v.Size;
                }
                foreach (var s in q.L)
                    if (s.V != null)
                        old[s.V] = s.V.Size;
            }
            Ex N(Ex e)
            {
                if (e == null)
                    return null;
                if (e.Is(O.Var))
                {
                    int n = New(e.V);
                    if (!old.TryGetValue(e.V, out var o))
                        old[e.V] = o = e.V.Size;
                    if (n == 0)
                        return Ex.Undef(o);
                    if (n >= o)
                        return e;
                    e.V.Size = n;
                    return Ex.Mk(O.Zext, o, Ex.Of(e.V));
                }
                return e.A.Length == 0 ? e : e.With(e.A.Select(N).ToArray());
            }
            foreach (var q in P)
            {
                foreach (var s in q.L)
                {
                    s.At_ = N(s.At_);
                    s.E = N(s.E);
                    if (s.V == null)
                        continue;
                    int n = New(s.V);
                    if (n == 0)
                    {
                        if (s.E.Impure)
                        {
                            s.Kind = Step1.K.Do;
                            s.V = null;
                        }
                        else
                            s.E = null;
                    }
                    else
                    {
                        if (!old.TryGetValue(s.V, out var o))
                            old[s.V] = o = s.V.Size;
                        if (n < o)
                            s.V.Size = n;
                        if (!s.E.Is(O.Call))
                            s.E = Ex.Low(s.E, s.V.Size);
                    }
                }
                if (q.End != null)
                    q.End.E = N(q.End.E);
                q.L.RemoveAll(s => s.E == null);
                foreach (var x in q.Phis)
                {
                    x.V.Size = New(x.V);
                    foreach (var v in x.From)
                        if (New(v) > 0)
                            v.Size = New(v);
                }
            }
        }

        // ---- values go where they are used ----

        static bool Alone(Va v) => !v.Joined; bool Cheap(Ex e) => e.Op is O.Num or O.Frame or O.Var or O.Flags || e.Op is O.Zext or O.Sext or O.Low && e.A[0].Is(O.Var) || e.Is(O.Load) && e.A[0].IsNum && f.Fixed((long)(ulong)e.A[0].N) || e.Is(O.Cond) && e.A[0].Is(O.Flags);
        static int Count(Ex e)
        {
            int n = 1;
            foreach (var a in e.A)
                n += Count(a);
            return n;
        }
        /// <summary>A comparison that reads memory which changes before the jump: what it read gets a name, so the comparison itself can go where the jump is.</summary>
        void Apart()
        {
            foreach (var q in P)
                for (int i = 0; i < q.L.Count; i++)
                {
                    var s = q.L[i];
                    if (s.V == null || !s.E.Is(O.Flags) || !s.E.Loads && !s.E.Impure)
                        continue;
                    var a = (Ex[])s.E.A.Clone();
                    for (int k = 0; k < a.Length; k++)
                        if (a[k].Loads || a[k].Impure)
                        {
                            var t = f.Temp(a[k].Size);
                            t.Real = s.E.Name == "real";
                            t.Kept = true;
                            q.L.Insert(i++, new Step1 { Kind = Step1.K.Set, V = t, E = a[k], At = s.At });
                            a[k] = Ex.Of(t);
                        }
                    s.E = s.E.With(a);
                    changed = true;
                }
        }
        /// <summary>A store can't touch what is read when both are at a fixed distance from the same thing and don't overlap.</summary>
        bool Elsewhere(Ex e, Step1 store)
        {
            static (Ex b, long off) Cut(Ex x) => x.Is(O.Frame) ? (null, x.Slot) : x.Is(O.Add) && x.A[1].IsNum ? (x.A[0], x.A[1].I) : (x, 0);
            var (b, off) = Cut(store.At_);
            return e.All().Where(x => x.Is(O.Load)).All(x => { if (x.A[0].IsNum && f.Fixed((long)(ulong)x.A[0].N)) return true; var (b2, o2) = Cut(x.A[0]); return (b == null ? b2 == null : b2 != null && b.Same(b2)) && (o2 + x.Size <= off || off + store.E.Size <= o2); });
        }
        bool Blocked(Ex e, List<Step1> l, int from, int to, bool loads, bool impure, List<Va> shared)
        {
            for (int k = from; k < to; k++)
            {
                var s = l[k];
                if (s == null)
                    continue;
                if (loads && (s.E.Impure || s.Kind == Step1.K.Store && !Elsewhere(e, s)) || impure && (s.Kind == Step1.K.Store || s.E.Impure || s.E.Loads || s.At_?.Loads == true))
                    return true;
                if (s.V != null)
                    foreach (var v in shared)
                        if (v.Root == s.V.Root)
                            return true;
            }
            return false;
        }
        static bool Hidden(Ex e, Va v, bool under = false)
        {
            if (e.Is(O.Var))
                return under && e.V == v;
            for (int k = 0; k < e.A.Length; k++)
                if (Hidden(e.A[k], v, under || e.Op is O.Sel && k > 0 || e.Op is O.LAnd or O.LOr && k > 0))
                    return true;
            return false;
        }
        static bool Loads(Ex e, HashSet<int> _) => e.Loads;

        void Move()
        {
            var count = new Dictionary<Va, int>();
            var where = new Dictionary<Va, List<(int b, int i)>>();
            var inPhi = new HashSet<Va>();
            foreach (var q in P)
                foreach (var x in q.Phis)
                {
                    inPhi.Add(x.V);
                    foreach (var v in x.From)
                        inPhi.Add(v);
                }
            void Use(Ex e, int b, int i)
            {
                if (e == null)
                    return;
                if (e.Is(O.Var))
                {
                    count[e.V] = count.GetValueOrDefault(e.V) + 1;
                    if (!where.TryGetValue(e.V, out var l))
                        where[e.V] = l = new();
                    if (l.Count == 0 || l[^1] != (b, i))
                        l.Add((b, i));
                    return;
                }
                foreach (var a in e.A)
                    Use(a, b, i);
            }
            for (int b = 0; b < P.Count; b++)
            {
                var q = P[b];
                for (int i = 0; i < q.L.Count; i++)
                {
                    Use(q.L[i].At_, b, i);
                    Use(q.L[i].E, b, i);
                }
                Use(q.End?.E, b, q.L.Count);
            }
            for (int b = 0; b < P.Count; b++)
            {
                var L = P[b].L;
                for (int i = 0; i < L.Count; i++)
                {
                    var s = L[i];
                    if (s?.V == null || inPhi.Contains(s.V) || s.V.Joined || !where.TryGetValue(s.V, out var at))
                        continue;
                    var e = s.E;
                    int n = count[s.V];
                    bool cheap = Cheap(e) && (n == 1 || !e.Impure && (!e.Loads || e.Is(O.Load)));
                    if (!cheap && n > 1)
                        continue;
                    if (Count(e) > 60)
                        continue;
                    bool impure = e.Impure, loads = e.Loads && !(e.Is(O.Load) && cheap);
                    var shared = e.All().Where(x => x.Is(O.Var) && !Alone(x.V)).Select(x => x.V).ToList();
                    int done = 0;
                    var v = s.V;
                    foreach (var (b2, j) in at.ToList())
                    {
                        var l2 = P[b2].L;
                        var t = j < l2.Count ? l2[j] : P[b2].End;
                        if (t == null || t == s || v.Kept && t.E?.Is(O.Flags) == true)
                            continue;
                        if (b2 == b)
                        {
                            if (j <= i || Blocked(e, L, i + 1, j, loads, impure, shared))
                                continue;
                        }
                        else if (impure)
                            continue;
                        else if (loads || shared.Count > 0)
                        {
                            if (P[b2].Prev.Count != 1 || P[b2].Prev[0] != b || loads && P[b].End?.E?.Impure == true || Blocked(e, L, i + 1, L.Count, loads, false, shared) || Blocked(e, l2, 0, Math.Min(j, l2.Count), loads, false, shared))
                                continue;
                        }
                        if (impure)
                        {
                            if (t.E != null && Hidden(t.E, v) || t.At_ != null && (t.At_.Loads || t.At_.Impure) || t.E != null && Others(t.E, v))
                                continue;
                        }
                        if (t.E != null && !cheap && Count(t.E) + Count(e) > 90)
                            continue;
                        if (loads && (Beside(t.E, v) || Beside(t.At_, v)))
                            continue;
                        t.At_ = Put(t.At_, v, e);
                        t.E = Put(t.E, v, e);
                        done++;
                        changed = true;
                        foreach (var w in e.All().Where(x => x.Is(O.Var)).Select(x => x.V))
                        {
                            count[w]++;
                            if (!where.TryGetValue(w, out var lw))
                                where[w] = lw = new();
                            lw.Add((b2, j));
                        }
                    }
                    if (done == at.Count)
                    {
                        L[i] = null;
                        foreach (var w in e.All().Where(x => x.Is(O.Var)).Select(x => x.V))
                        {
                            count[w]--;
                            where[w].Remove((b, i));
                        }
                    }
                }
            }
            foreach (var q in P)
                q.L.RemoveAll(s => s == null);
        }
        /* a call in the same line that doesn't take it: nobody could say which of the two comes first */
        static bool Beside(Ex e, Va v) => e != null && ((e.Is(O.Call) || e.Is(O.Asm) && e.F) && !e.Any(x => x.Is(O.Var) && x.V == v) || e.A.Any(a => Beside(a, v)));
        static bool Others(Ex e, Va v)
        {
            bool Has(Ex x) => x.Is(O.Var) ? x.V == v : x.A.Any(Has);
            if (e.Op is O.Load or O.Call or O.Asm && !Has(e))
                return true;
            if (e.Is(O.Load) || e.Is(O.Call))
            {
                foreach (var a in e.A)
                    if (Others(a, v))
                        return true;
                return false;
            }
            return e.A.Any(a => Others(a, v));
        }
        static Ex Put(Ex e, Va v, Ex by)
        {
            if (e == null)
                return null;
            if (e.Is(O.Var))
                return e.V == v ? by.Size == e.Size ? by : Ex.Fit(by, e.Size) : e;
            if (e.A.Length == 0)
                return e;
            Ex[] a = null;
            for (int i = 0; i < e.A.Length; i++)
            {
                var x = Put(e.A[i], v, by);
                if (!ReferenceEquals(x, e.A[i]))
                {
                    a ??= (Ex[])e.A.Clone();
                    a[i] = x;
                }
            }
            return a == null ? e : e.With(a);
        }

        void Drop()
        {
            var used = new HashSet<Va>();
            foreach (var s in Steps())
            {
                if (s.At_ != null)
                    foreach (var x in s.At_.All())
                        if (x.Is(O.Var))
                            used.Add(x.V);
                if (s.E != null)
                    foreach (var x in s.E.All())
                        if (x.Is(O.Var) && x.V != s.V)
                            used.Add(x.V);
            }
            bool more = true;
            while (more)
            {
                more = false;
                foreach (var q in P)
                    foreach (var x in q.Phis)
                        if (used.Contains(x.V))
                            foreach (var v in x.From)
                                if (used.Add(v))
                                    more = true;
            }
            foreach (var q in P)
            {
                int n = q.L.Count + q.Phis.Count;
                foreach (var s in q.L)
                    if (s.V != null && !used.Contains(s.V))
                    {
                        if (s.E.Impure)
                        {
                            s.Kind = Step1.K.Do;
                            s.V = null;
                            changed = true;
                        }
                        else
                            s.E = null;
                    }
                q.L.RemoveAll(s => s.E == null);
                q.Phis.RemoveAll(x => !used.Contains(x.V));
                if (q.L.Count + q.Phis.Count != n)
                    changed = true;
            }
        }

        // ---- divisions that were turned into multiplications ----

        Ex Look(Ex e) => e.Is(O.Var) && Alone(e.V) && def.TryGetValue(e.V, out var d) && !d.E.Loads && !d.E.Impure && d.E.Size == e.Size && d.E.Op is O.Add or O.Sub or O.Shr or O.Sar or O.MulHi or O.UMulHi or O.Mul or O.Div or O.UDiv or O.And or O.Zext or O.Low && d.E.All().All(x => !x.Is(O.Var) || Alone(x.V)) ? d.E : e;
        Ex Open(Ex e, int deep = 0, Va stop = null, List<Va> met = null)
        {
            if (met != null && e.Is(O.Var) && !met.Contains(e.V))
                met.Add(e.V);
            e = deep < 8 && (stop == null || !e.Is(O.Var) || e.V != stop) ? Look(e) : e;
            return e.A.Length == 0 || e.Op is O.Load or O.Call or O.Asm or O.Div or O.UDiv ? e : new Ex { Op = e.Op, Size = e.Size, N = e.N, F = e.F, Name = e.Name, A = e.A.Select(a => Open(a, deep + 1, stop, met)).ToArray() };
        }
        /* the unknown can be a sum of its own */
        Ex Opened(Ex e, Func<Ex, Ex> say)
        {
            var met = new List<Va>();
            if (say(Open(e, 0, null, met)) is { } o)
                return o;
            foreach (var v in met.Take(8))
                if (def.TryGetValue(v, out var d) && !ReferenceEquals(Look(Ex.Of(v)).V, v) && say(Open(e, 0, v)) is { } o2)
                    return o2;
            return null;
        }
        void Divisions()
        {
            /* what is divided gets a step of its own, so that all the pieces of a division are seen to be about the same thing */
            foreach (var q in P)
                for (int i = 0; i <= q.L.Count; i++)
                {
                    var s = i < q.L.Count ? q.L[i] : q.End;
                    if (s?.E == null || !s.E.Any(x => x.Op is O.MulHi or O.UMulHi or O.Mul))
                        continue;
                    var m = s.E.All().Select(Magic).FirstOrDefault(x => x != null && x.Loads | x.Impure | x.Any(y => y.Is(O.Var) && !Alone(y.V)));
                    if (m == null || s.E.Impure && (!m.Impure || s.E.All().Count(x => x.Op is O.Load or O.Call or O.Asm) > m.All().Count(x => x.Op is O.Load or O.Call or O.Asm)) || s.At_ != null && m.Impure && s.At_.Loads || Under(s.E, m))
                        continue;
                    var t = f.Temp(m.Size);
                    Ex R(Ex e) => ReferenceEquals(e, m) || e.Same(m) && !m.Impure ? Ex.Of(t) : e.A.Length == 0 ? e : e.With(e.A.Select(R).ToArray());
                    q.L.Insert(i++, new Step1 { Kind = Step1.K.Set, V = t, Size = t.Size, E = m, At = s.At });
                    s.E = R(s.E);
                }
            static bool Under(Ex e, Ex m, bool maybe = false)
            {
                if (ReferenceEquals(e, m))
                    return maybe;
                for (int k = 0; k < e.A.Length; k++)
                    if (Under(e.A[k], m, maybe || k > 0 && e.Op is O.Sel or O.LAnd or O.LOr))
                        return true;
                return false;
            }
            Index();
            Ex T(Ex e)
            {
                if (e == null || e.A.Length == 0)
                    return e;
                if (e.Op is O.Add or O.Sub or O.Shr or O.Sar or O.UMulHi or O.Low && e.Size <= 8 && Open(e) is var o && (o.Any(x => x.Op is O.MulHi or O.UMulHi || x.Is(O.Mul) && x.Size == 8 && x.A[1].IsNum && x.A[1].N > 0xFFFFFF) || o.Is(O.Sar) && o.Any(x => x.Is(O.Sar) && x != o)))
                {
                    if (Opened(e, Divide) is { } d)
                    {
                        changed = true;
                        return d;
                    }
                }
                if ((e.Is(O.Sub) || e.Is(O.And) && e.A[1].IsNum && (e.A[1].N & e.A[1].N + 1) == 0) && e.Size <= 8 && Open(e) is var w && w.Any(x => x.Is(O.Sar) && x.A[1].IsNum && x.A[1].N >= 31) && w.Any(x => x.Is(O.And)) && Opened(e, Rest) is { } rest)
                {
                    changed = true;
                    return rest;
                }
                if (e.Op is O.IDiv or O.IMod && Look(e.A[0]) is { Op: O.Sar } top && top.A[1].IsNum && top.A[1].N == (UInt128)(e.Size * 8 - 1) && Look(top.A[0]).Same(Look(e.A[1])))
                {
                    changed = true;
                    return Ex.Mk(e.Is(O.IDiv) ? O.Div : O.Mod, e.Size, e.A[1], e.A[2]);
                }
                if (e.Is(O.ULt) && e.A[1].IsNum && Look(e.A[0]) is { Op: O.And } least && least.A[1].IsNum && least.A[1].N < e.A[1].N)
                {
                    changed = true;
                    return Ex.Num(1, 1);
                }
                if (e.Is(O.Sub) && Look(e.A[1]) is { Op: O.Mul } m && m.A[1].IsNum && Look(m.A[0]) is { Op: O.Div or O.UDiv } q && q.A[1].IsNum && q.A[1].N == m.A[1].N && q.A[0].Same(e.A[0]) && !e.A[0].Impure)
                {
                    changed = true;
                    return Ex.Mk(q.Is(O.Div) ? O.Mod : O.UMod, e.Size, e.A[0], q.A[1]);
                }
                return e.With(e.A.Select(T).ToArray());
            }
            foreach (var s in Steps())
            {
                if (s.At_ != null)
                    s.At_ = T(s.At_);
                if (s.E != null)
                    s.E = T(s.E);
            }
        }
        /// <summary>What is left over from a division by 2, 4, 8 and so on, or only its low bits. Recognised by trying numbers, too.</summary>
        static Ex Rest(Ex e)
        {
            if (Only(e) is not { } x)
                return null;
            Ex mask = null;
            void Find(Ex q)
            {
                if (q.Is(O.And) && q.A[1].IsNum && q.A[1].N > 0 && q.A[1].N < 1 << 20 && (q.A[1].N & q.A[1].N + 1) == 0)
                    mask = q.A[1];
                foreach (var a in q.A)
                    Find(a);
            }
            Find(e);
            if (mask == null)
                return null;
            int b = x.Size * 8;
            var all = Ex.Mask(x.Size);
            var d = mask.N + 1;
            bool rest = true, low = true;
            var r = new Random(7);
            try
            {
                for (int k = 0; k < 600 && (rest || low); k++)
                {
                    UInt128 v = k < 150 ? (UInt128)k : k < 300 ? all - (UInt128)(k - 150) : (UInt128)(ulong)r.NextInt64(long.MinValue, long.MaxValue) >> r.Next(b) & all, got = Machine.Value(e, q => q.Same(x) ? v : null) & Ex.Mask(e.Size);
                    rest &= got == (Sums.Do(O.Mod, x.Size, false, v, d, x.Size, null) & Ex.Mask(e.Size));
                    low &= got == (v & mask.N & Ex.Mask(e.Size));
                }
            }
            catch (NotSupportedException) { return null; }
            catch (DivideByZeroException) { return null; }
            return low ? Ex.Mk(O.And, e.Size, Ex.Low(x, e.Size), Ex.Num(mask.N, e.Size)) : rest ? Ex.Low(Ex.Mk(O.Mod, x.Size, x, Ex.Num(d, x.Size)), e.Size) : null;
        }
        /// <summary>The one unknown an expression is made of.</summary>
        static Ex Only(Ex e)
        {
            Ex x = null;
            bool one = true;
            int n = 0;
            void Leaf(Ex q)
            {
                n++;
                if (q.IsNum)
                    return;
                if (q.A.Length == 0 || q.Op is O.Load or O.Call or O.Asm or O.Div or O.UDiv)
                {
                    if (x == null)
                        x = q;
                    else if (!x.Same(q))
                        one = false;
                    return;
                }
                foreach (var a in q.A)
                    Leaf(a);
            }
            Leaf(e);
            return x == null || !one || n > 40 || x.Size is not (4 or 8) || x.Impure || x.Size < e.Size ? null : x;
        }
        /// <summary>The division an expression of one unknown amounts to. It is recognised by trying numbers, not by its shape, and a thousand of them have to agree.</summary>
        static Ex Divide(Ex e)
        {
            if (Only(e) is { } one && Divide(e, one) is { } d)
                return d;
            Ex o = null;
            int tried = 0;
            void Within(Ex q)
            {
                if (o != null)
                    return;
                if (Magic(q) is { } x && x.Size >= e.Size && !x.Impure && !x.Is(O.Var) && tried++ < 6)
                    o = Divide(e, x);
                foreach (var a in q.A)
                    Within(a);
            }
            if (o == null)
                Within(e);
            return o;
        }
        /// <summary>What is multiplied by one of the strange big numbers compilers divide with. It can be a sum of its own.</summary>
        static Ex Magic(Ex q)
        {
            if (!(q.Op is O.MulHi or O.UMulHi || q.Is(O.Mul) && q.Size == 8))
                return null;
            var x = q.A[0].IsNum ? q.A[1] : q.A[1].IsNum ? q.A[0] : null;
            var n = q.A[0].IsNum ? q.A[0] : q.A[1];
            if (x == null || n.N < 0xFFFFFF || x.IsNum)
                return null;
            if (q.Is(O.Mul))
                x = x.Op is O.Zext or O.Sext && x.A[0].Size == 4 ? x.A[0] : null;
            return x;
        }
        static Ex Divide(Ex e, Ex x)
        {
            int b = x.Size * 8;
            var all = Ex.Mask(x.Size);
            UInt128 V(UInt128 v) => Machine.Value(e, q => q.Same(x) ? v : null);
            try
            {
                foreach (bool signed in new[] { true, false })
                {
                    var top = signed ? all >> 1 : all;
                    var q0 = V(top);
                    var ds = new List<UInt128>();
                    if (e.Size == x.Size)
                    {
                        if (q0 == 0 || q0 >= top)
                            continue;
                        var guess = (top + q0 / 2) / q0;
                        for (var d0 = guess > 2 ? guess - 1 : 2; d0 <= guess + 1; d0++)
                            ds.Add(d0);
                    }
                    else if (e.All().FirstOrDefault(q => Magic(q) != null) is { } big)
                    {
                        var by = big.A[0].IsNum ? big.A[0].N : big.A[1].N;
                        for (int s = 0; s < b; s++)
                        {
                            var d0 = ((UInt128.One << b + s) + by / 2) / by;
                            if (d0 > 2 && d0 <= all >> 1)
                                ds.Add(d0);
                        }
                    } /* only the low part of the answer is wanted: the number multiplied by says what it is divided by */
                    foreach (var d in ds)
                    {
                        if ((top / d & Ex.Mask(e.Size)) != q0)
                            continue;
                        bool ok = true;
                        var r = new Random(7);
                        for (int k = 0; k < 1000 && ok; k++)
                        {
                            UInt128 v = k < 40 ? (UInt128)k : k < 80 ? all - (UInt128)(k - 40) : k < 120 ? (all >> 1) - 20 + (UInt128)(k - 80) : (UInt128)(ulong)r.NextInt64(long.MinValue, long.MaxValue) >> r.Next(b) & all;
                            if (k % 3 == 0 && k > 120)
                                v = v / d * d + (UInt128)r.Next(3) - 1 & all;
                            ok = V(v) == Sums.Do(signed ? O.Div : O.UDiv, x.Size, false, v, d, x.Size, null) % (Ex.Mask(e.Size) + (e.Size < 16 ? 1u : 0u));
                        }
                        if (ok)
                            return Ex.Low(Ex.Mk(signed ? O.Div : O.UDiv, x.Size, x, Ex.Num(d, x.Size)), e.Size);
                    }
                }
            }
            catch (DivideByZeroException) { }
            catch (NotSupportedException) { }
            return null;
        }
    }
}
