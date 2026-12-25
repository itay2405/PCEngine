using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Runs pseudocode. The tests use it to prove that pseudocode does what the machine code does.</summary>
    public sealed class Machine
    {
        public Func<long, int, UInt128> Read; public Action<long, int, UInt128> Write; public Func<long, UInt128[], UInt128> Call; public long Frame; public readonly Dictionary<Va, UInt128> Vars = new(); public int Steps;
        /// <summary>An expression's value when its unknowns are given: null for what isn't one.</summary>
        public static UInt128 Value(Ex e, Func<Ex, UInt128?> known)
        {
            if (e.IsNum) return e.N; if (known(e) is { } k) return k & Ex.Mask(e.Size); switch (e.Op)
            {
                case O.Ins: { var m = Ex.Mask(e.A[1].Size); return Value(e.A[0], known) & ~m | Value(e.A[1], known); } case O.Sel: return Value(e.A[Value(e.A[0], known) != 0 ? 1 : 2], known); case O.LNot: return Value(e.A[0], known) == 0 ? 1u : 0u; case O.LAnd: return Value(e.A[0], known) != 0 && Value(e.A[1], known) != 0 ? 1u : 0u; case O.LOr: return Value(e.A[0], known) != 0 || Value(e.A[1], known) != 0 ? 1u : 0u;
                case O.IDiv: case O.IMod: case O.UDiv2: case O.UMod2: return Sums.Do(e.Op, e.Size, e.F, Value(e.A[0], known), Value(e.A[1], known), e.A[0].Size, Value(e.A[2], known)); case O.Undef: return 0;
                case O.Pack: { UInt128 o = 0; int w = Ex.Lane(e); for (int i = 0; i < 16 / w; i++) { var l = Ex.Low(Ex.Mk(O.Shr, 16, e, Ex.Num(i * w * 8, 1)), w); if (i == 0) l = Ex.Low(e, w); if (l.Any(x => x.Op == O.Pack && x.Name == e.Name && x.N == e.N && ReferenceEquals(x.A[0], e.A[0]))) throw new NotSupportedException(e.Name); o |= Value(l, known) << i * w * 8; } return o; }
                case O.Var: case O.Load: case O.Call: case O.Asm: case O.Flags: case O.Cond: case O.Cookie: case O.Frame: throw new NotSupportedException(e.Op + " " + e.Name);
            }
            return Sums.Do(e.Op, e.Size, e.F, Value(e.A[0], known), e.A.Length > 1 ? Value(e.A[1], known) : 0, e.A[0].Size, null);
        }
        public UInt128 Eval(Ex e) => Value(e, Own);
        UInt128? Own(Ex e)
        {
            switch (e.Op)
            {
                case O.Var: return Vars.GetValueOrDefault(e.V.Root); case O.Frame: return (UInt128)(ulong)(Frame + e.Slot); case O.Load: return Read((long)(ulong)Eval(e.A[0]), e.Size); case O.Cookie: return 0; case O.Call: { var to = (long)(ulong)Eval(e.A[0]); return Call(to, e.A.Skip(1).Select(Eval).ToArray()); }
                case O.Asm when e.Name is "memcpy" or "memset": { long d = (long)(ulong)Eval(e.A[0]), n = (long)(ulong)Eval(e.A[2]); var s = Eval(e.A[1]); for (long i = 0; i < n; i++) Write(d + i, 1, e.Name == "memset" ? s & 255 : Read((long)(ulong)s + i, 1)); return 0; }
            }
            return null;
        }

        sealed class Go { public int To; } static readonly Go next = new(), brk = new(), cont = new(), ret = new(); public UInt128 Answer;
        public void Run(List<Node> l) { var g = Do(l); if (g != ret && g != next) throw new InvalidOperationException("ran out of the function"); }
        Go Do(List<Node> l, int from = 0)
        {
            for (int i = from; i < l.Count; i++)
            {
                var g = One(l[i]); while (g != next && g != brk && g != cont && g != ret) { int k = l.FindIndex(n => n.K == Node.Is.Label && n.Id == g.To); if (k < 0) return g; i = k; g = next; } if (g != next) return g;
            }
            return next;
        }
        Go One(Node n)
        {
            if (++Steps > 200000) throw new TimeoutException("pseudocode runs forever"); switch (n.K)
            {
                case Node.Is.Step: { var s = n.S; var v = s.E == null ? 0 : Eval(s.E); if (s.Kind == Step1.K.Store) Write((long)(ulong)Eval(s.At_), s.Size, v); else if (s.V != null) Vars[s.V.Root] = v & Ex.Mask(s.V.Root.Size); return next; }
                case Node.Is.If: return Do(Eval(n.C) != 0 ? n.A : n.B); case Node.Is.Return: Answer = n.C == null ? 0 : Eval(n.C); return ret; case Node.Is.Break: return brk; case Node.Is.Continue: return cont; case Node.Is.Goto: return new Go { To = n.Id }; case Node.Is.Label: return next;
                case Node.Is.Loop: case Node.Is.While: case Node.Is.For: case Node.Is.DoWhile:
                    if (n.Init != null) One(n.Init); while (true) { if (n.K is Node.Is.While or Node.Is.For && Eval(n.C) == 0) return next; if (++Steps > 200000) throw new TimeoutException("pseudocode runs forever"); var g = Do(n.A); if (g == brk) return next; if (g == ret || g != next && g != cont) return g; if (n.Next != null) One(n.Next); if (n.K == Node.Is.DoWhile && Eval(n.C) == 0) return next; }
                case Node.Is.Switch: { var v = (long)(ulong)Eval(n.C); var c = n.Cases.FirstOrDefault(c => c.values.Contains(v)); if (c.body == null) return next; var g = Do(c.body); return g == brk ? next : g; }
            }
            throw new NotSupportedException(n.K.ToString());
        }
    }
}
