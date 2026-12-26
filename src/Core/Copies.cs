using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Games keep a number once and show it from copies. A line that writes a copy works it out anew from the real one and never looks at what stood there: a cheat put there lasts until the next change.</summary>
    public sealed class Copies
    {
        /// <summary>A function on the way, and where its parameters come from.</summary>
        sealed class In
        {
            public ILookup<Va, Step1> Sets; public List<Step1> Steps; public List<Ex> Answers; public Ex From; public long Self; public readonly Dictionary<Va, (In f, Ex e)> Given = new(); public int Deep;
            public In(Pseudo o)
            {
                var all = o.Body.SelectMany(n => n.All()).ToList();
                Answers = all.Where(n => n.K == Node.Is.Return && n.C != null).Select(n => n.C).ToList();
                Steps = all.SelectMany(n => new[] { n, n.Init, n.Next }).Where(n => n?.S != null).Select(n => n.S).ToList();
                Sets = Steps.Where(s => s.Kind == Step1.K.Set && s.V != null).ToLookup(s => s.V.Root);
            }
            /// <summary>What is put into a place on the stack.</summary>
            public List<Step1> Slot(Ex at) => at.Any(x => x.Is(O.Frame)) ? Steps.Where(s => s.Kind == Step1.K.Store && s.At_.Same(at)).ToList() : new();
        }
        readonly Proc p; readonly long mask; readonly Func<long, Pseudo> look; HashSet<long> read = new(); readonly HashSet<(In, Va)> seen = new(); bool murky; int left = 12;
        Copies(Proc p, Func<long, Pseudo> look)
        {
            this.p = p;
            this.look = look;
            mask = p.Is64 ? -1 : 0xFFFFFFFF;
        }

        /// <summary>The place a line of code takes the number from, or 0 when it isn't certain. Of all places only those count that have shown the same number for as long as it was searched for.</summary>
        public static long Source(Pseudo o, Proc p, long line, long at, ICollection<long> same, Func<long, Pseudo> look = null)
        {
            if (o?.Body == null)
                return 0;
            var f = new In(o);
            if (f.Steps.FirstOrDefault(s => s.Kind == Step1.K.Store && s.At == line) is not { } st)
                return 0;
            // whatever the address is counted from: where it lies is known, because the place written to is
            f.From = st.At_;
            f.Self = at;
            if (f.From.Is(O.Add) && f.From.A[1].IsNum)
            {
                f.Self -= f.From.A[1].I;
                f.From = f.From.A[0];
            }
            var c = new Copies(p, look);
            c.Walk(f, st.E);
            if (c.murky || c.read.Contains(at))
                return 0;
            var of = c.read.Where(same.Contains).Take(2).ToList();
            return of.Count == 1 ? of[0] : 0;
        }

        long? Value(In f, Ex e, int deep = 0)
        {
            if (deep > 16)
                return null;
            if (f.From != null && (e.Same(f.From) || e.Is(O.Var) && f.From.Is(O.Var) && e.V.Root == f.From.V.Root))
                return f.Self;
            switch (e.Op)
            {
                case O.Num:
                    return e.I & mask;
                case O.Add:
                    return Value(f, e.A[0], deep + 1) + Value(f, e.A[1], deep + 1) & mask;
                case O.Load when e.Size == p.PtrSize:
                    {
                        var l = f.Slot(e.A[0]);
                        if (l.Count > 0)
                            return l.Count == 1 ? Value(f, l[0].E, deep + 1) : null;
                        return Value(f, e.A[0], deep + 1) is { } a && p.TryRead(a, p.PtrSize, out _) ? p.ReadPtr(a) : null;
                    }
                case O.Var:
                    {
                        var l = f.Sets[e.V.Root].Take(2).ToList();
                        return l.Count == 1 ? Value(f, l[0].E, deep + 1) : l.Count == 0 && f.Given.TryGetValue(e.V.Root, out var g) ? Value(g.f, g.e, deep + 1) : null;
                    }
                default:
                    return null;
            }
        }
        void Walk(In f, Ex e)
        {
            if (e.Is(O.Load))
            {
                var l = f.Slot(e.A[0]);
                if (l.Count > 0)
                {
                    foreach (var s in l)
                        Walk(f, s.E);
                    return;
                }
                if (Value(f, e.A[0]) is { } a)
                    read.Add(a);
                else
                    murky = true;
                return;
            }
            if (e.Is(O.Var))
            {
                if (!seen.Add((f, e.V.Root)))
                    return;
                foreach (var s in f.Sets[e.V.Root])
                    Walk(f, s.E);
                if (f.Given.TryGetValue(e.V.Root, out var g))
                    Walk(g.f, g.e);
                return;
            }
            if (!e.Is(O.Call))
            {
                foreach (var a in e.A)
                    Walk(f, a);
                return;
            }
            foreach (var a in e.A.Skip(1))
                Walk(f, a);
            // a small function that only reads something. What isn't clear in there is left out, because most functions don't answer with a number of the game's
            if (look == null || !e.A[0].IsNum || f.Deep > 2 || left-- <= 0 || look(e.A[0].I) is not { Body: not null } o)
                return;
            var into = new In(o) { Deep = f.Deep + 1 };
            if (into.Steps.Count > 12)
                return; // 32 bits: the two registers come first, but only when the function wants them
            int wants = p.Is64 ? 0 : o.Takes.Count(t => t.place < 2);
            foreach (var (v, place) in o.Takes)
            {
                int n = p.Is64 ? place + 1 : place >= 2 ? place - 1 + wants : Math.Min(place, wants - 1) + 1;
                if (n < e.A.Length)
                    into.Given[v.Root] = (f, e.A[n]);
            }
            var (had, was) = (new HashSet<long>(read), murky);
            murky = false;
            foreach (var e2 in into.Answers)
                Walk(into, e2);
            if (murky)
                read = had;
            murky = was;
        }
    }
}
