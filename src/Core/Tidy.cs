using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Makes a lifted function short: only what is used stays, in the size it is used, where it is used.</summary>
    public sealed class Tidy
    {
        readonly Lifter f; readonly List<Part> P; readonly int ptr; readonly Dictionary<Va, int> need = new(); readonly Dictionary<Va, Step1> def = new(); readonly Dictionary<Va, Phi> phi = new(); bool changed;
        public Tidy(Lifter f, int ptr) { this.f = f; P = f.Parts; this.ptr = ptr; }

        public void Run()
        {
            Index(); One(); foreach (var q in P) foreach (var s in q.L) if (s.E != null && s.E.Any(x => x.Is(O.Call))) s.E = Args(s.E); foreach (var q in P) if (q.End?.Kind == Step1.K.Return) { var e = Answer(q.End.E, false); if (e == null && q.End.At_ != null) e = Answer(q.End.At_, true); q.End.E = e; q.End.At_ = null; }
            Need(true); Narrow(); foreach (var q in P) foreach (var x in q.Phis) foreach (var v in x.From) Va.Join(x.V, v);
            for (int round = 0; round < 40; round++) { changed = false; Index(); Move(); Drop(); if (round >= 2) Apart(); if (round == 1 || round == 4) Divisions(); if (!changed && round > 4) break; }
            foreach (var s in Steps()) if (s.E != null && s.E.Any(x => x.Is(O.Call))) s.E = Bare(s.E); foreach (var q in P) foreach (var s in q.L) if (s.Kind == Step1.K.Do && s.E.Is(O.Call) && s.E.A.Skip(1).Any(x => x.Any(y => y.Is(O.Cookie)))) s.E = null; foreach (var q in P) q.L.RemoveAll(s => s.E == null);
            foreach (var q in P) q.L.RemoveAll(s => s.Kind == Step1.K.Store && s.E.Any(x => x.Is(O.Cookie)) || s.Kind == Step1.K.Set && s.E.Is(O.Var) && s.E.V.Root == s.V.Root);
        }

        /// <summary>Registers nobody filled aren't given to a call.</summary>
        static Ex Bare(Ex e) { if (e.A.Length == 0) return e; var a = e.A.Select(Bare).ToArray(); if (!e.Is(O.Call)) return e.With(a); int n = a.Length; while (n > 1 && (a[n - 1].Is(O.Undef) || a[n - 1].Is(O.Low) && a[n - 1].A[0].Is(O.Undef))) n--; return n == a.Length ? e.With(a) : new Ex { Op = O.Call, A = a[..n], Size = e.Size, At = e.At }; }

        /// <summary>A variable that is the same on every way here, or something nobody set, is that one thing.</summary>
        void One()
        {
            var to = new Dictionary<Va, Va>(); Va R(Va v) { while (to.TryGetValue(v, out var u)) v = u; return v; }
            for (bool more = true; more;) { more = false; foreach (var q in P) foreach (var x in q.Phis) { if (to.ContainsKey(x.V)) continue; Va only = null; bool one = true; foreach (var v in x.From) { var r = v == null ? null : R(v); if (r == null || r == x.V || r == only || def.TryGetValue(r, out var s) && s.E.Is(O.Undef)) continue; if (only != null) { one = false; break; } only = r; } if (one && only != null && only.Size == x.V.Size) { to[x.V] = only; more = true; } } }
            if (to.Count == 0) return; Ex S(Ex e) { if (e == null) return null; if (e.Is(O.Var)) return R(e.V) is var r && r != e.V ? Ex.Of(r) : e; if (e.A.Length == 0) return e; return e.With(e.A.Select(S).ToArray()); }
            foreach (var q in P) { q.Phis.RemoveAll(x => to.ContainsKey(x.V)); foreach (var x in q.Phis) for (int i = 0; i < x.From.Length; i++) if (x.From[i] != null) x.From[i] = R(x.From[i]); } foreach (var s in Steps()) { s.E = S(s.E); s.At_ = S(s.At_); } Index();
        }

        IEnumerable<Step1> Steps() { foreach (var q in P) { foreach (var s in q.L) yield return s; if (q.End != null) yield return q.End; } }
        void Index() { def.Clear(); phi.Clear(); foreach (var q in P) { foreach (var x in q.Phis) phi[x.V] = x; foreach (var s in q.L) if (s.V != null) def[s.V] = s; } }

        // ---- how much of a value is used ----

        /// <summary>The size a value was made in, through every way it can come: 0 when nothing says. -1: from a call.</summary>
        int Made(Ex e, bool bits, HashSet<Va> seen)
        {
            switch (e.Op) { case O.Zext: return e.A[0].Size; case O.Num: return -2; case O.Undef: return 0; case O.Ins: return bits || e.Size == 16 ? e.A[1].Size : e.Size; case O.Low: return e.A[0].Is(O.Var) && def.TryGetValue(e.A[0].V, out var d0) && d0.E.Is(O.Call) ? -1 : e.Size; case O.Call: return -1; case O.Sel: { int x = Made(e.A[1], bits, seen), y = Made(e.A[2], bits, seen); return x > 0 || y > 0 ? Math.Max(x, y) : x == -2 ? y : x; } }
            if (!e.Is(O.Var)) return e.Size; if (!seen.Add(e.V)) return -3; if (e.V.Entry) return e.V.Key is 1 or 2 or 8 or 9 or >= 32 and < 36 or > Lifter.SLOT ? -4 : 0; if (def.TryGetValue(e.V, out var d)) return Made(d.E, bits, seen);
            if (!phi.TryGetValue(e.V, out var f)) return e.Size; int most = 0; bool call = false, num = false, entry = false, none = false; foreach (var v in f.From) { int k = Made(Ex.Of(v), bits, seen); if (k > 0) most = Math.Max(most, k); else if (k == -1) call = true; else if (k == -2) num = true; else if (k == -4) entry = true; else if (k == 0) none = true; } return none ? 0 : entry ? -4 : call ? -1 : most > 0 ? most : num ? -2 : -3;
        }
        Ex Args(Ex c) => c.With(c.A.Select((x, k) => { if (k == 0 || x.Size < 8 || !c.Is(O.Call)) return x; if (x.Is(O.Var) && def.TryGetValue(x.V, out var part) && part.E.Is(O.Ins)) return Ex.Mk(O.Zext, x.Size, part.E.A[1]); // what stands above a small value says nothing
                if (x.Is(O.Undef)) return x; var v = x.Is(O.Low) && x.A[0].Is(O.Var) ? x.A[0] : x; int n = Made(v, v.Is(O.Var) && v.V.Key >= Lifter.SLOT / 2, new()); return n is 4 or 8 && n < x.Size ? Ex.Low(x, n) : x; }).ToArray());

        /// <summary>What a return gives back, or null when that is only something left in the register.</summary>
        Ex Answer(Ex e, bool real)
        {
            if (e == null || !e.Is(O.Var) || def.TryGetValue(e.V, out var d) && d.E.Is(O.Call)) return e; int n = Made(e, true, new()); if (e.V.Key >= 20 && e.V.Key < 32) return e; if (n == 0 || n == -3) return null;
            if (f.Answer == Lifter.Gives.Unknown) { if (n == -1) return null; if (need.Count == 0) Need(false); bool Left(Va v, HashSet<Va> seen) => seen.Add(v) && ((real ? need.GetValueOrDefault(v) > 0 : Leads(v)) && !phi.ContainsKey(v) || def.TryGetValue(v, out var q) && q.E.Is(O.Low) && q.E.A[0].Is(O.Var) && Left(q.E.A[0].V, seen) || phi.TryGetValue(v, out var x) && x.From.Any(y => Left(y, seen))); if (Left(e.V, new())) return null; }
            int size = n == -2 ? Math.Min(4, e.Size) : n < 0 ? e.V.Key >= 32 ? 4 : ptr : n; return Ex.Low(e, Math.Min(size, e.Size));
        }

        HashSet<Va> leads; /// <summary>Whether memory is reached through a variable: then it is left over from that, and not an answer.</summary>
        bool Leads(Va v) { if (leads == null) { leads = new(); void B(Ex at) { foreach (var x in at.All()) { if (x.Is(O.Var)) leads.Add(x.V); if (x.Is(O.Load)) break; } } foreach (var s in Steps()) { if (s.Kind == Step1.K.Store) B(s.At_); if (s.E != null) foreach (var x in s.E.All()) if (x.Is(O.Load)) B(x.A[0]); } } return leads.Contains(v); }

        void Need(bool answers)
        {
            need.Clear(); bool more = true; void Up(Va v, int d) { d = Math.Min(d, v.Size); if (need.GetValueOrDefault(v) < d) { need[v] = d; more = true; } }
            void W(Ex e, int d)
            {
                if (d <= 0) return; switch (e.Op)
                {
                    case O.Var: Up(e.V, d); return; case O.Low: W(e.A[0], Math.Min(d, e.Size)); return; case O.Zext: W(e.A[0], Math.Min(d, e.A[0].Size)); return; case O.Sext: W(e.A[0], Math.Min(d, e.A[0].Size)); return; case O.Ins: W(e.A[1], Math.Min(d, e.A[1].Size)); if (d > e.A[1].Size) W(e.A[0], d); return;
                    case O.Add: case O.Sub: case O.Mul: case O.And: case O.Or: case O.Xor: case O.Neg: case O.Not: foreach (var a in e.A) W(a, d); return; case O.Shl: W(e.A[0], d); W(e.A[1], 1); return; case O.Sel: W(e.A[0], 1); W(e.A[1], d); W(e.A[2], d); return;
                }
                foreach (var a in e.A) W(a, a.Size);
            }
            while (more)
            {
                more = false; for (int b = P.Count - 1; b >= 0; b--) { var q = P[b]; if (q.End?.E != null && (answers || q.End.Kind != Step1.K.Return)) W(q.End.E, q.End.E.Size); for (int i = q.L.Count - 1; i >= 0; i--) { var s = q.L[i]; if (s.V != null) { if (s.E.Impure) W(s.E, s.E.Size); else W(s.E, need.GetValueOrDefault(s.V)); } else { if (s.At_ != null) W(s.At_, s.At_.Size); W(s.E, s.E.Size); } } foreach (var x in q.Phis) if (need.GetValueOrDefault(x.V) is > 0 and var d) foreach (var v in x.From) Up(v, d); }
            }
        }

        void Narrow()
        {
            // joined variables keep one size: the most any of them needs
            var up = new Dictionary<Va, Va>(); Va R(Va v) { while (up.TryGetValue(v, out var u)) v = u; return v; } foreach (var q in P) { q.Phis.RemoveAll(x => need.GetValueOrDefault(x.V) == 0); foreach (var x in q.Phis) foreach (var v in x.From) { var a = R(x.V); var b = R(v); if (a != b) up[b] = a; } }
            var size = new Dictionary<Va, int>(); foreach (var (v, d) in need) size[R(v)] = Math.Max(size.GetValueOrDefault(R(v)), d); int New(Va v) => size.TryGetValue(R(v), out var d) ? d <= 2 ? d : d <= 4 ? 4 : d <= 8 ? 8 : 16 : 0; var old = new Dictionary<Va, int>(); foreach (var q in P) { foreach (var x in q.Phis) { old[x.V] = x.V.Size; foreach (var v in x.From) old[v] = v.Size; } foreach (var s in q.L) if (s.V != null) old[s.V] = s.V.Size; }
            Ex N(Ex e) { if (e == null) return null; if (e.Is(O.Var)) { int n = New(e.V); if (!old.TryGetValue(e.V, out var o)) old[e.V] = o = e.V.Size; if (n == 0) return Ex.Undef(o); if (n >= o) return e; e.V.Size = n; return Ex.Mk(O.Zext, o, Ex.Of(e.V)); } return e.A.Length == 0 ? e : e.With(e.A.Select(N).ToArray()); }
            foreach (var q in P)
            {
                foreach (var s in q.L) { s.At_ = N(s.At_); s.E = N(s.E); if (s.V == null) continue; int n = New(s.V); if (n == 0) { if (s.E.Impure) { s.Kind = Step1.K.Do; s.V = null; } else s.E = null; } else { if (!old.TryGetValue(s.V, out var o)) old[s.V] = o = s.V.Size; if (n < o) s.V.Size = n; if (!s.E.Is(O.Call)) s.E = Ex.Low(s.E, s.V.Size); } }
                if (q.End != null) q.End.E = N(q.End.E); q.L.RemoveAll(s => s.E == null); foreach (var x in q.Phis) { x.V.Size = New(x.V); foreach (var v in x.From) if (New(v) > 0) v.Size = New(v); }
            }
        }

        // ---- values go where they are used ----

        static bool Alone(Va v) => !v.Joined; bool Cheap(Ex e) => e.Op is O.Num or O.Frame or O.Var or O.Flags || e.Op is O.Zext or O.Sext or O.Low && e.A[0].Is(O.Var) || e.Is(O.Load) && e.A[0].IsNum && f.Fixed((long)(ulong)e.A[0].N) || e.Is(O.Cond) && e.A[0].Is(O.Flags);
        static int Count(Ex e) { int n = 1; foreach (var a in e.A) n += Count(a); return n; }
        /// <summary>A comparison that reads memory which changes before the jump: what it read gets a name, so the comparison itself can go where the jump is.</summary>
        void Apart()
        {
            foreach (var q in P) for (int i = 0; i < q.L.Count; i++) { var s = q.L[i]; if (s.V == null || !s.E.Is(O.Flags) || !s.E.Loads || s.E.Impure) continue; var a = (Ex[])s.E.A.Clone(); for (int k = 0; k < a.Length; k++) if (a[k].Loads) { var t = f.Temp(a[k].Size); t.Real = s.E.Name == "real"; t.Kept = true; q.L.Insert(i++, new Step1 { Kind = Step1.K.Set, V = t, E = a[k], At = s.At }); a[k] = Ex.Of(t); } s.E = s.E.With(a); changed = true; }
        }
        /// <summary>A store can't touch what is read when both are at a fixed distance from the same thing and don't overlap.</summary>
        bool Elsewhere(Ex e, Step1 store)
        {
            static (Ex b, long off) Cut(Ex x) => x.Is(O.Frame) ? (null, x.Slot) : x.Is(O.Add) && x.A[1].IsNum ? (x.A[0], x.A[1].I) : (x, 0); var (b, off) = Cut(store.At_); return e.All().Where(x => x.Is(O.Load)).All(x => { if (x.A[0].IsNum && f.Fixed((long)(ulong)x.A[0].N)) return true; var (b2, o2) = Cut(x.A[0]); return (b == null ? b2 == null : b2 != null && b.Same(b2)) && (o2 + x.Size <= off || off + store.E.Size <= o2); });
        }
        bool Blocked(Ex e, List<Step1> l, int from, int to, bool loads, bool impure, List<Va> shared) { for (int k = from; k < to; k++) { var s = l[k]; if (s == null) continue; if (loads && (s.E.Impure || s.Kind == Step1.K.Store && !Elsewhere(e, s)) || impure && (s.Kind == Step1.K.Store || s.E.Impure || s.E.Loads || s.At_?.Loads == true)) return true; if (s.V != null) foreach (var v in shared) if (v.Root == s.V.Root) return true; } return false; }
        static bool Hidden(Ex e, Va v, bool under = false) { if (e.Is(O.Var)) return under && e.V == v; for (int k = 0; k < e.A.Length; k++) if (Hidden(e.A[k], v, under || e.Op is O.Sel && k > 0 || e.Op is O.LAnd or O.LOr && k > 0)) return true; return false; }
        static bool Loads(Ex e, HashSet<int> _) => e.Loads;

        void Move()
        {
            var count = new Dictionary<Va, int>(); var where = new Dictionary<Va, List<(int b, int i)>>(); var inPhi = new HashSet<Va>(); foreach (var q in P) foreach (var x in q.Phis) { inPhi.Add(x.V); foreach (var v in x.From) inPhi.Add(v); }
            void Use(Ex e, int b, int i) { if (e == null) return; if (e.Is(O.Var)) { count[e.V] = count.GetValueOrDefault(e.V) + 1; if (!where.TryGetValue(e.V, out var l)) where[e.V] = l = new(); if (l.Count == 0 || l[^1] != (b, i)) l.Add((b, i)); return; } foreach (var a in e.A) Use(a, b, i); }
            for (int b = 0; b < P.Count; b++) { var q = P[b]; for (int i = 0; i < q.L.Count; i++) { Use(q.L[i].At_, b, i); Use(q.L[i].E, b, i); } Use(q.End?.E, b, q.L.Count); }
            for (int b = 0; b < P.Count; b++)
            {
                var L = P[b].L; for (int i = 0; i < L.Count; i++)
                {
                    var s = L[i]; if (s?.V == null || inPhi.Contains(s.V) || s.V.Joined || !where.TryGetValue(s.V, out var at)) continue; var e = s.E; int n = count[s.V]; bool cheap = Cheap(e); if (!cheap && n > 1) continue; if (Count(e) > 60) continue;
                    bool impure = e.Impure, loads = e.Loads && !(e.Is(O.Load) && cheap); var shared = e.All().Where(x => x.Is(O.Var) && !Alone(x.V)).Select(x => x.V).ToList(); int done = 0; var v = s.V;
                    foreach (var (b2, j) in at.ToList())
                    {
                        var l2 = P[b2].L; var t = j < l2.Count ? l2[j] : P[b2].End; if (t == null || t == s || v.Kept && t.E?.Is(O.Flags) == true) continue;
                        if (b2 == b) { if (j <= i || Blocked(e, L, i + 1, j, loads, impure, shared)) continue; } else if (impure) continue; else if (loads || shared.Count > 0) { if (P[b2].Prev.Count != 1 || P[b2].Prev[0] != b || Blocked(e, L, i + 1, L.Count, loads, false, shared) || Blocked(e, l2, 0, Math.Min(j, l2.Count), loads, false, shared)) continue; }
                        if (impure) { if (t.E != null && Hidden(t.E, v) || t.At_ != null && (t.At_.Loads || t.At_.Impure) || t.E != null && Others(t.E, v)) continue; } if (t.E != null && !cheap && Count(t.E) + Count(e) > 90) continue;
                        t.At_ = Put(t.At_, v, e); t.E = Put(t.E, v, e); done++; changed = true; foreach (var w in e.All().Where(x => x.Is(O.Var)).Select(x => x.V)) { count[w]++; if (!where.TryGetValue(w, out var lw)) where[w] = lw = new(); lw.Add((b2, j)); }
                    }
                    if (done == at.Count) { L[i] = null; foreach (var w in e.All().Where(x => x.Is(O.Var)).Select(x => x.V)) { count[w]--; where[w].Remove((b, i)); } }
                }
            }
            foreach (var q in P) q.L.RemoveAll(s => s == null);
        }
        static bool Others(Ex e, Va v) { bool Has(Ex x) => x.Is(O.Var) ? x.V == v : x.A.Any(Has); if (e.Op is O.Load or O.Call or O.Asm && !Has(e)) return true; if (e.Is(O.Load) || e.Is(O.Call)) { foreach (var a in e.A) if (Others(a, v)) return true; return false; } return e.A.Any(a => Others(a, v)); }
        static Ex Put(Ex e, Va v, Ex by) { if (e == null) return null; if (e.Is(O.Var)) return e.V == v ? by.Size == e.Size ? by : Ex.Fit(by, e.Size) : e; if (e.A.Length == 0) return e; Ex[] a = null; for (int i = 0; i < e.A.Length; i++) { var x = Put(e.A[i], v, by); if (!ReferenceEquals(x, e.A[i])) { a ??= (Ex[])e.A.Clone(); a[i] = x; } } return a == null ? e : e.With(a); }

        void Drop()
        {
            var used = new HashSet<Va>(); foreach (var s in Steps()) { if (s.At_ != null) foreach (var x in s.At_.All()) if (x.Is(O.Var)) used.Add(x.V); if (s.E != null) foreach (var x in s.E.All()) if (x.Is(O.Var) && x.V != s.V) used.Add(x.V); } bool more = true; while (more) { more = false; foreach (var q in P) foreach (var x in q.Phis) if (used.Contains(x.V)) foreach (var v in x.From) if (used.Add(v)) more = true; }
            foreach (var q in P) { int n = q.L.Count + q.Phis.Count; foreach (var s in q.L) if (s.V != null && !used.Contains(s.V)) { if (s.E.Impure) { s.Kind = Step1.K.Do; s.V = null; changed = true; } else s.E = null; } q.L.RemoveAll(s => s.E == null); q.Phis.RemoveAll(x => !used.Contains(x.V)); if (q.L.Count + q.Phis.Count != n) changed = true; }
        }

        // ---- divisions that were turned into multiplications ----

        Ex Look(Ex e) => e.Is(O.Var) && Alone(e.V) && def.TryGetValue(e.V, out var d) && !d.E.Loads && !d.E.Impure && d.E.Size == e.Size && d.E.Op is O.Add or O.Sub or O.Shr or O.Sar or O.MulHi or O.UMulHi or O.Mul or O.Div or O.UDiv or O.And or O.Zext or O.Low && d.E.All().All(x => !x.Is(O.Var) || Alone(x.V)) ? d.E : e;
        Ex Open(Ex e, int deep = 0) { e = deep < 8 ? Look(e) : e; return e.A.Length == 0 || e.Op is O.Load or O.Call or O.Asm or O.Div or O.UDiv ? e : new Ex { Op = e.Op, Size = e.Size, N = e.N, F = e.F, Name = e.Name, A = e.A.Select(a => Open(a, deep + 1)).ToArray() }; }
        void Divisions()
        {
            Index(); Ex T(Ex e)
            {
                if (e == null || e.A.Length == 0) return e;
                if (e.Op is O.Add or O.Sub or O.Shr or O.Sar or O.UMulHi or O.Low && e.Size is 4 or 8 && Open(e) is var o && (o.Any(x => x.Op is O.MulHi or O.UMulHi || x.Is(O.Mul) && x.Size == 8 && x.A[1].IsNum && x.A[1].N > 0xFFFFFF) || o.Is(O.Sar) && o.Any(x => x.Is(O.Sar) && x != o))) { if (Divide(o) is { } d) { changed = true; return d; } }
                if (e.Is(O.Sub) && Look(e.A[1]) is { Op: O.Mul } m && m.A[1].IsNum && Look(m.A[0]) is { Op: O.Div or O.UDiv } q && q.A[1].IsNum && q.A[1].N == m.A[1].N && q.A[0].Same(e.A[0]) && !e.A[0].Impure) { changed = true; return Ex.Mk(q.Is(O.Div) ? O.Mod : O.UMod, e.Size, e.A[0], q.A[1]); }
                return e.With(e.A.Select(T).ToArray());
            }
            foreach (var s in Steps()) { if (s.At_ != null) s.At_ = T(s.At_); if (s.E != null) s.E = T(s.E); }
        }
        /// <summary>The division an expression of one unknown amounts to. It is recognised by trying numbers, not by its shape, and a thousand of them have to agree.</summary>
        static Ex Divide(Ex e)
        {
            Ex x = null; bool one = true; int n = 0; void Leaf(Ex q) { n++; if (q.IsNum) return; if (q.A.Length == 0 || q.Op is O.Load or O.Call or O.Asm or O.Div or O.UDiv) { if (x == null) x = q; else if (!x.Same(q)) one = false; return; } foreach (var a in q.A) Leaf(a); } Leaf(e); if (x == null || !one || n > 40 || x.Size is not (4 or 8) || x.Impure || x.Size < e.Size) return null;
            int b = x.Size * 8; var all = Ex.Mask(x.Size); UInt128 V(UInt128 v) => Machine.Value(e, q => q.Same(x) ? v : null); try
            {
                foreach (bool signed in new[] { true, false })
                {
                    var top = signed ? all >> 1 : all; var q0 = V(top); if (q0 == 0 || q0 >= top) continue; var guess = (top + q0 / 2) / q0; for (var d = guess > 2 ? guess - 1 : 2; d <= guess + 1; d++)
                    {
                        if (top / d != q0) continue; bool ok = true; var r = new Random(7); for (int k = 0; k < 1000 && ok; k++) { UInt128 v = k < 40 ? (UInt128)k : k < 80 ? all - (UInt128)(k - 40) : k < 120 ? (all >> 1) - 20 + (UInt128)(k - 80) : (UInt128)(ulong)r.NextInt64(long.MinValue, long.MaxValue) >> r.Next(b) & all; if (k % 3 == 0 && k > 120) v = v / d * d + (UInt128)r.Next(3) - 1 & all; ok = V(v) == Sums.Do(signed ? O.Div : O.UDiv, x.Size, false, v, d, x.Size, null) % (Ex.Mask(e.Size) + (e.Size < 16 ? 1u : 0u)); }
                        if (ok) return Ex.Low(Ex.Mk(signed ? O.Div : O.UDiv, x.Size, x, Ex.Num(d, x.Size)), e.Size);
                    }
                }
            }
            catch (DivideByZeroException) { } catch (NotSupportedException) { } return null;
        }
    }
}
