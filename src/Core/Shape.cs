using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>One statement of the pseudocode, with the ones inside it.</summary>
    public sealed class Node
    {
        public enum Is
        {
            Step, If, Loop, While, DoWhile, For, Switch, Return, Goto, Label, Break, Continue, /* what was called last doesn't come back */ Stop
        }
        public Is K; public Step1 S; public Ex C; public List<Node> A = new(), B = new(); public int Id; public long At; public List<(List<long> values, List<Node> body)> Cases; public Node Init, Next; /// <summary>A switch asked with any number: those it has no case for pass it by.</summary>
        public bool Open;
        public List<Node> All()
        {
            var o = new List<Node>();
            void Add(Node n)
            {
                o.Add(n);
                foreach (var l in n.Lists())
                    foreach (var x in l)
                        Add(x);
            }
            Add(this);
            return o;
        }
        public IEnumerable<List<Node>> Lists()
        {
            yield return A;
            yield return B;
            if (Cases != null)
                foreach (var c in Cases)
                    yield return c.body;
        }
        public bool Ends => K is Is.Return or Is.Goto or Is.Break or Is.Continue or Is.Stop || K == Is.If && B.Count > 0 && A.Count > 0 && A[^1].Ends && B[^1].Ends || K == Is.Loop && !Breaks(A); public static bool Breaks(List<Node> l) => l.Any(n => n.K == Is.Break || n.K == Is.If && (Breaks(n.A) || Breaks(n.B)));
    }

    /// <summary>
    /// Finds the ifs, loops and switches in a function's jumps. Every block goes under the one all ways to it lead through; where that
    /// isn't enough a goto stays, so the result always does what the code does.
    /// </summary>
    public sealed class Structure
    {
        readonly List<Part> P; int[] rank, up; List<int>[] kids; bool[] merge, head; readonly Dictionary<int, int> outOf = new(); readonly HashSet<int> hoisted = new();
        public Structure(List<Part> p)
        {
            P = p;
        }
        sealed record Ctx(int Loop, int Out, int Follow, bool InSwitch);

        public List<Node> Run()
        {
            Join();
            Order();
            int n = P.Count;
            merge = new bool[n];
            head = new bool[n];
            for (int t = 0; t < n; t++)
            {
                if (rank[t] < 0)
                    continue;
                int ahead = 0;
                foreach (var u in P[t].Prev)
                {
                    if (rank[u] < 0)
                        continue;
                    if (rank[u] >= rank[t])
                    {
                        if (Under(u, t))
                            head[t] = true;
                        else
                            merge[t] = true;
                    }
                    else
                        ahead++;
                }
                if (ahead > 1)
                    merge[t] = true;
            }
            foreach (int h in Enumerable.Range(0, n).Where(t => rank[t] >= 0 && head[t]).OrderByDescending(t => rank[t]))
            {
                var body = new HashSet<int> { h };
                var st = new Stack<int>(P[h].Prev.Where(u => rank[u] >= rank[h] && Under(u, h)));
                while (st.Count > 0)
                {
                    int v = st.Pop();
                    if (body.Add(v))
                        foreach (var u in P[v].Prev)
                            if (rank[u] >= 0)
                                st.Push(u);
                }
                // what comes behind the loop: where its ways out meet again, or else the one that leads to the most code; short ones stay where they are
                var ways = Enumerable.Range(0, n).Where(t => rank[t] >= 0 && t != 0 && !body.Contains(t) && body.Contains(up[t]) && !hoisted.Contains(t)).OrderByDescending(t => rank[t]).ToList();
                if (ways.Count == 0)
                    continue;
                var way = new Dictionary<int, int>();
                void Mark(int v, int t)
                {
                    way[v] = t;
                    foreach (var k in kids[v])
                        Mark(k, t);
                }
                foreach (var t in ways)
                    Mark(t, t);
                var meets = ways.ToDictionary(t => t, t => { var from = new HashSet<int> { t }; for (bool more = true; more;) { more = false; foreach (var (v, w) in way) if (!from.Contains(w) && P[v].Next.Any(x => way.TryGetValue(x, out int o) && x == o && from.Contains(o))) more |= from.Add(w); } return from.Count - 1; });
                bool leaves = false;
                int best = -1, most = -1;
                foreach (var t in ways)
                {
                    int c = meets[t] * 100000 + Size(t) * 4 + (P[t].Prev.Any(v => v == h || P[v].Next.Contains(h)) ? 3 : 0);
                    if (c > most)
                    {
                        most = c;
                        best = t;
                    }
                }
                foreach (var v in body.Concat(way.Where(x => x.Value != best).Select(x => x.Key)))
                    foreach (var t in P[v].Next)
                        if (!Under(t, h) && Quick(t) == null)
                            leaves = true;
                if (!leaves)
                {
                    outOf[h] = best;
                    hoisted.Add(best);
                } // a way that goes further out needs "break" for itself
            }
            var o = Tree(0, new Ctx(-1, -1, -1, false));
            for (int k = 0; k < 40; k++)
            {
                bool a = Clean(o, o);
                a |= Short(o);
                if (!Falls(o, new()) && !a)
                    break;
            }
            Lower(o, o, new());
            for (int k = 0; k < 8 && Clean(o, o); k++)
                ;
            if (o.Count > 0 && o[^1].K == Node.Is.Return && o[^1].C == null)
                o.RemoveAt(o.Count - 1);
            return o;
        }
        int Size(int v)
        {
            int n = 1;
            foreach (var k in kids[v])
                n += Size(k);
            return n;
        }
        bool Under(int v, int d)
        {
            while (rank[v] > rank[d])
                v = up[v];
            return v == d;
        }

        /// <summary>A few steps that end the function: said again wherever they are gone to.</summary>
        List<Node> Quick(int t)
        {
            var o = new List<Node>();
            for (int far = 0; far < 4; far++)
            {
                var q = P[t];
                o.AddRange(q.L.Select(s => new Node { K = Node.Is.Step, S = s, At = s.At }));
                if (o.Count > 3)
                    return null;
                if (q.End?.Kind == Step1.K.Return)
                {
                    var r = N(Node.Is.Return, 0, q.End.At);
                    r.C = q.End.E;
                    o.Add(r);
                    return o;
                }
                if (q.End != null)
                    return null;
                if (q.Next.Count == 0)
                {
                    o.Add(N(Node.Is.Stop, 0, q.At));
                    return o;
                }
                t = q.Next[0];
            }
            return null;
        }

        /// <summary>Two tests in a row that share a way become one: a || b, a && b.</summary>
        void Join()
        {
            for (bool more = true; more;)
            {
                more = false;
                foreach (var a in P)
                    while (a.End?.Kind == Step1.K.If && a.Next.Count == 2 && a.Next[0] != a.Next[1])
                    {
                        int f = a.Next[1], t = a.Next[0];
                        bool Test(int k) => k != a.Index && P[k].Prev.Count == 1 && P[k].L.Count == 0 && P[k].End?.Kind == Step1.K.If && P[k].Next.Count == 2 && P[k].Next[0] != P[k].Next[1] && !P[k].Next.Contains(k);
                        Ex c = a.End.E;
                        Part b;
                        int nt, nf;
                        Ex e;
                        if (Test(f) && P[f].Next[0] == t)
                        {
                            b = P[f];
                            e = Ex.Mk(O.LOr, 1, c, b.End.E);
                            nt = t;
                            nf = b.Next[1];
                        }
                        else if (Test(f) && P[f].Next[1] == t)
                        {
                            b = P[f];
                            e = Ex.Mk(O.LOr, 1, c, Ex.Mk(O.LNot, 1, b.End.E));
                            nt = t;
                            nf = b.Next[0];
                        }
                        else if (Test(t) && P[t].Next[1] == f)
                        {
                            b = P[t];
                            e = Ex.Mk(O.LAnd, 1, c, b.End.E);
                            nt = b.Next[0];
                            nf = f;
                        }
                        else if (Test(t) && P[t].Next[0] == f)
                        {
                            b = P[t];
                            e = Ex.Mk(O.LAnd, 1, c, Ex.Mk(O.LNot, 1, b.End.E));
                            nt = b.Next[1];
                            nf = f;
                        }
                        else
                            break;
                        foreach (var k in b.Next)
                            P[k].Prev.Remove(b.Index);
                        a.Next.Clear();
                        a.Next.Add(nt);
                        a.Next.Add(nf);
                        foreach (var k in new[] { nt, nf })
                            if (!P[k].Prev.Contains(a.Index))
                                P[k].Prev.Add(a.Index);
                        b.Next.Clear();
                        b.Prev.Clear();
                        b.End = null;
                        a.End = new Step1 { Kind = Step1.K.If, E = e, At = a.End.At };
                        more = true;
                    }
            }
        }

        void Order()
        {
            int n = P.Count;
            rank = Enumerable.Repeat(-1, n).ToArray();
            up = Enumerable.Repeat(-1, n).ToArray();
            kids = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray();
            var post = new List<int>();
            var state = new bool[n];
            var st = new Stack<(int, int)>();
            st.Push((0, 0));
            state[0] = true;
            while (st.Count > 0)
            {
                var (v, i) = st.Pop();
                if (i < P[v].Next.Count)
                {
                    st.Push((v, i + 1));
                    int t = P[v].Next[i];
                    if (!state[t])
                    {
                        state[t] = true;
                        st.Push((t, 0));
                    }
                }
                else
                    post.Add(v);
            }
            post.Reverse();
            for (int i = 0; i < post.Count; i++)
                rank[post[i]] = i;
            up[0] = 0;
            for (bool more = true; more;)
            {
                more = false;
                foreach (var v in post.Skip(1))
                {
                    int d = -1;
                    foreach (var u in P[v].Prev)
                    {
                        if (up[u] < 0 || rank[u] < 0)
                            continue;
                        if (d < 0)
                        {
                            d = u;
                            continue;
                        }
                        int x = u, y = d;
                        while (x != y)
                        {
                            while (rank[x] > rank[y])
                                x = up[x];
                            while (rank[y] > rank[x])
                                y = up[y];
                        }
                        d = x;
                    }
                    if (up[v] != d)
                    {
                        up[v] = d;
                        more = true;
                    }
                }
            }
            foreach (var v in post.Skip(1))
                kids[up[v]].Add(v);
        }

        Node N(Node.Is k, int id = 0, long at = 0) => new() { K = k, Id = id, At = at };
        List<Node> Tree(int x, Ctx c)
        {
            if (!head[x])
                return Seq(x, c);
            var o = new List<Node> { N(Node.Is.Label, x) };
            int f = outOf.GetValueOrDefault(x, -1);
            var loop = N(Node.Is.Loop, x, P[x].At);
            loop.A = Seq(x, new Ctx(x, f >= 0 ? f : c.Follow, x, false));
            o.Add(loop);
            if (f >= 0)
            {
                o.Add(N(Node.Is.Label, f));
                o.AddRange(Tree(f, c));
            }
            return o;
        }
        List<Node> Seq(int x, Ctx c)
        {
            var later = kids[x].Where(k => merge[k] && !hoisted.Contains(k)).OrderBy(k => rank[k]).ToList();
            var q = P[x];
            var o = new List<Node>();
            foreach (var s in q.L)
                o.Add(new Node { K = Node.Is.Step, S = s, At = s.At });
            var me = c with
            {
                Follow = later.Count > 0 ? later[0] : c.Follow
            };
            switch (q.End?.Kind)
            {
                case Step1.K.If:
                    {
                        var n = N(Node.Is.If, 0, q.End.At);
                        n.C = q.End.E;
                        n.A = Way(x, q.Next[0], me);
                        n.B = Way(x, q.Next[1], me);
                        o.Add(n);
                        break;
                    }
                case Step1.K.Return:
                    {
                        var n = N(Node.Is.Return, 0, q.End.At);
                        n.C = q.End.E;
                        o.Add(n);
                        break;
                    }
                case Step1.K.Switch when q.End.Cases != null:
                    {
                        var n = N(Node.Is.Switch, 0, q.End.At);
                        n.C = q.End.E;
                        n.Cases = q.End.Cases.GroupBy(k => k.to).Select(g => (g.Select(k => k.value).ToList(), g.Key)).Select(g => (g.Item1, q.Next.Where(t => P[t].At == g.Key).Take(1).SelectMany(t => Way(x, t, me with { InSwitch = true })).ToList())).ToList();
                        o.Add(n);
                        break;
                    }
                default:
                    if (q.Next.Count > 0)
                        o.AddRange(Way(x, q.Next[0], me));
                    else
                        o.Add(N(Node.Is.Stop, 0, q.At));
                    break;
            }
            for (int i = 0; i < later.Count; i++)
            {
                o.Add(N(Node.Is.Label, later[i]));
                o.AddRange(Tree(later[i], c with
                {
                    Follow = i + 1 < later.Count ? later[i + 1] : c.Follow
                }));
            }
            return o;
        }
        List<Node> Way(int from, int t, Ctx c)
        {
            if (rank[t] <= rank[from])
            {
                if (t == c.Loop)
                    return t == c.Follow && !c.InSwitch ? new() : new() { N(Node.Is.Continue) };
                return new() { N(Node.Is.Goto, t) };
            }
            if (t == c.Follow)
                return new();
            if (t == c.Out && !c.InSwitch)
                return new() { N(Node.Is.Break) };
            if (!merge[t] && !hoisted.Contains(t))
                return Tree(t, c);
            return Quick(t) ?? new() { N(Node.Is.Goto, t) };
        }

        // ---- making it read well ----

        /// <summary>A goto to a place that only leaves again leaves by itself.</summary>
        static bool Short(List<Node> root)
        {
            var to = new Dictionary<int, (Node n, Node loop)>();
            bool did = false;
            void Find(List<Node> l, Node loop)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    if (l[i].K == Node.Is.Label)
                    {
                        int k = i + 1;
                        while (k < l.Count && l[k].K == Node.Is.Label)
                            k++;
                        if (k < l.Count && l[k].K is Node.Is.Return or Node.Is.Goto or Node.Is.Break or Node.Is.Continue or Node.Is.Stop)
                            to[l[i].Id] = (l[k], loop);
                    }
                    foreach (var s in l[i].Lists())
                        Find(s, l[i].K is Node.Is.If ? loop : l[i]);
                }
            }
            Find(root, null);
            void Go(List<Node> l, Node loop)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    var n = l[i];
                    if (n.K == Node.Is.Goto && to.TryGetValue(n.Id, out var t) && !(t.n.K == Node.Is.Goto && t.n.Id == n.Id) && (t.n.K is Node.Is.Return or Node.Is.Goto or Node.Is.Stop || t.loop == loop))
                    {
                        l[i] = new Node { K = t.n.K, Id = t.n.Id, C = t.n.C, At = t.n.At };
                        did = true;
                        continue;
                    }
                    foreach (var s in n.Lists())
                        Go(s, n.K is Node.Is.If ? loop : n);
                }
            }
            Go(root, null);
            return did;
        }
        /// <summary>A number counted from a switch's lowest case, worked out some lines earlier: the switch asks the number itself, and its cases are called what the program calls them.</summary>
        static void Lower(List<Node> l, List<Node> root, List<(List<Node> l, int i)> above)
        {
            for (int i = 0; i < l.Count; i++)
            {
                above.Add((l, i));
                if (l[i].K == Node.Is.Switch && Bare(l[i].C) is var had && had.Is(O.Var))
                    Lower(l[i], had.V.Root, root, above);
                if (i < l.Count)
                    foreach (var s in l[i].Lists())
                        Lower(s, root, above);
                above.RemoveAt(above.Count - 1);
            }
        }
        static void Lower(Node pick, Va v, List<Node> root, List<(List<Node> l, int i)> above)
        {
            var between = new HashSet<Va>();
            void Sets(IEnumerable<Node> l)
            {
                foreach (var x in l.SelectMany(x => x.All()))
                    foreach (var s in new[] { x.S, x.Init?.S, x.Next?.S })
                        if (s?.Kind == Step1.K.Set)
                            between.Add(s.V.Root);
            }
            for (int up = above.Count - 1; up >= 0; up--)
            {
                var (l, i) = above[up];
                if (up < above.Count - 1 && l[i].K is Node.Is.Loop or Node.Is.While or Node.Is.DoWhile or Node.Is.For)
                    Sets(new[] { l[i] });
                for (int k = i - 1; k >= 0; k--)
                {
                    if (l[k].All().Any(x => x.K == Node.Is.Label))
                        return;
                    if (l[k] is not { K: Node.Is.Step, S: { Kind: Step1.K.Set } def } || def.V.Root != v)
                    {
                        Sets(new[] { l[k] });
                        if (between.Contains(v))
                            return;
                        continue;
                    }
                    if (Bare(def.E) is not { Op: O.Add } from || !from.A[1].IsNum || between.Contains(v))
                        return;
                    if (Bare(from.A[0]) is not { Op: O.Var } x || x.V.Root == v || between.Contains(x.V.Root))
                    {
                        // no name for it yet: the variable keeps the number itself, and what asks takes the lowest case off
                        var asks = root.SelectMany(y => y.All()).Where(y => y != l[k] && Uses(y, v)).ToList();
                        if (v.Entry || from.A[0].Any(y => y.Is(O.Var) && y.V.Root == v) || asks.Any(y => y.K is not (Node.Is.If or Node.Is.Switch)))
                            return;
                        Ex Put(Ex e, Ex by) => ReferenceEquals(e, from) ? by : e.With(e.A.Select(y => Put(y, by)).ToArray());
                        var less = Put(def.E, Ex.Mk(O.Add, from.Size, Ex.Fit(Ex.Of(def.V), from.Size), from.A[1]));
                        def.E = Put(def.E, from.A[0]);
                        foreach (var y in asks)
                            y.C = Give(y.C, v, less);
                        return;
                    }
                    pick.C = Give(pick.C, v, def.E);
                    var left = root.SelectMany(y => y.All()).Where(y => y != l[k] && Uses(y, v)).ToList();
                    if (left.Count == 0)
                    {
                        l.RemoveAt(k);
                        return;
                    }
                    if (left.Count == 1 && k + 1 < l.Count && l[k + 1] == left[0] && left[0].K == Node.Is.If)
                    {
                        left[0].C = Give(left[0].C, v, def.E);
                        l.RemoveAt(k);
                    }
                    return;
                }
            }
        }
        /// <summary>A goto to what comes next anyway goes; what it jumped over goes into an else.</summary>
        static bool Falls(List<Node> l, HashSet<int> end)
        {
            bool did = false;
            HashSet<int> After(int i)
            {
                var o = new HashSet<int>();
                for (int k = i + 1; ; k++)
                {
                    if (k == l.Count)
                    {
                        o.UnionWith(end);
                        return o;
                    }
                    if (l[k].K != Node.Is.Label)
                        return o;
                    o.Add(l[k].Id);
                }
            }
            for (int i = 0; i < l.Count; i++)
            {
                var n = l[i];
                if (n.K == Node.Is.Goto && After(i).Contains(n.Id))
                {
                    l.RemoveAt(i--);
                    did = true;
                    continue;
                }
                if (n.K == Node.Is.If && n.B.Count == 0 && n.A.Count > 0 && n.A[^1].K == Node.Is.Goto && end.Contains(n.A[^1].Id) && i + 1 < l.Count && l.Skip(i + 1).All(x => x.K != Node.Is.Label))
                {
                    n.A.RemoveAt(n.A.Count - 1);
                    n.B = l.GetRange(i + 1, l.Count - i - 1);
                    l.RemoveRange(i + 1, l.Count - i - 1);
                    did = true;
                }
                // a step or two that one of the ways jumps over: each way says them itself
                if (n.K == Node.Is.If)
                    for (int k = i + 1; k < l.Count && k <= i + 3; k++)
                    {
                        if (l[k].K == Node.Is.Label && k > i + 1 && n.Lists().Any(x => x.Any(y => y.K == Node.Is.If && y.B.Count == 0 && y.A.Count > 0 && y.A[^1].K == Node.Is.Goto && y.A[^1].Id == l[k].Id)) && !Ends(n.A) && !Ends(n.B))
                        {
                            var some = l.GetRange(i + 1, k - i - 1);
                            l.RemoveRange(i + 1, some.Count);
                            n.A.AddRange(some);
                            n.B.AddRange(some.Select(x => new Node { K = x.K, S = x.S, At = x.At }));
                            did = true;
                            break;
                        }
                        if (l[k].K != Node.Is.Step)
                            break;
                    }
                var to = n.K is Node.Is.If or Node.Is.Switch ? After(i) : new();
                foreach (var s in n.Lists())
                    did |= Falls(s, to);
            }
            return did;
        }
        static bool Ends(List<Node> l) => l.Count > 0 && l[^1].Ends;
        static bool Continues(List<Node> l) => l.Any(n => n.K == Node.Is.Continue || n.K is Node.Is.If or Node.Is.Switch && n.Lists().Any(Continues));
        static bool Plain(Node n) => n.K == Node.Is.Step && n.S.Kind == Step1.K.Set && !n.S.E.Impure && !n.S.E.Loads; static bool Uses(Node n, Va v) => new[] { n.C, n.S?.E, n.S?.At_, n.Init?.S.E, n.Next?.S.E }.Any(e => e != null && e.Any(x => x.Is(O.Var) && x.V.Root == v)) || n.S?.V?.Root == v;
        /// <summary>What a question amounts to with everything that was set right before it filled in, until two of them are the same one.</summary>
        static void Before(List<Node> l, int i, ref Ex c, ref Ex asked)
        {
            bool crossed = false;
            c = Norm(c);
            if (asked != null)
                asked = Norm(asked);
            for (int k = i - 1; k >= 0 && k > i - 25 && (asked == null ? !c.IsNum : !c.Reads(asked)); k--)
            {
                var n = l[k];
                var (c0, a0) = (c, asked);
                bool Asked(Va v) => c0.Any(x => x.Is(O.Var) && x.V.Root == v.Root) || a0 != null && a0.Any(x => x.Is(O.Var) && x.V.Root == v.Root);
                if (n.K == Node.Is.Step)
                {
                    if (n.S.Kind != Step1.K.Set)
                    {
                        crossed = true;
                        continue;
                    }
                    if (!Asked(n.S.V))
                    {
                        crossed |= n.S.E.Impure;
                        continue;
                    }
                    if (n.S.E.Impure || n.S.E.Loads && crossed)
                        return;
                    c = Norm(Give(c, n.S.V, n.S.E));
                    if (asked != null)
                        asked = Norm(Give(asked, n.S.V, n.S.E));
                    continue;
                }
                if (n.K == Node.Is.Label)
                    return;
                crossed = true;
                if (n.All().Any(x => x.K is Node.Is.Label || x.S?.V != null && Asked(x.S.V) || x.Init?.S.V != null && Asked(x.Init.S.V) || x.Next?.S.V != null && Asked(x.Next.S.V)))
                    return;
            }
        }
        /// <summary>0 &lt; n and n &gt; 0 are one question.</summary>
        static Ex Norm(Ex e)
        {
            if (e.Op is not (>= O.Eq and <= O.UGe))
                return e;
            var (l, r, op) = (e.A[0], e.A[1], e.Op);
            if (l.IsNum && !r.IsNum)
                (l, r, op) = (r, l, op switch
                {
                    O.Lt => O.Gt,
                    O.Le => O.Ge,
                    O.Gt => O.Lt,
                    O.Ge => O.Le,
                    O.ULt => O.UGt,
                    O.ULe => O.UGe,
                    O.UGt => O.ULt,
                    O.UGe => O.ULe,
                    _ => op
                });
            if (r.IsNum && r.N == 0 && op == O.UGt)
                op = O.Ne;
            if (r.IsNum && r.N == 0 && op == O.ULe)
                op = O.Eq;
            return op == e.Op && ReferenceEquals(l, e.A[0]) && ReferenceEquals(r, e.A[1]) ? e : Ex.Mk(op, 1, l, r);
        }
        static Ex Give(Ex e, Va v, Ex by) => e.Is(O.Var) ? e.V.Root == v.Root ? Ex.Fit(by, e.Size) : e : e.A.Length == 0 ? e : e.With(e.A.Select(a => Give(a, v, by)).ToArray());
        static Ex Bare(Ex e)
        {
            while (e.Op is O.Zext or O.Sext or O.Low && e.A[0].Size >= 4)
                e = e.A[0];
            return e;
        }
        static Ex Not(Ex e) => Ex.Mk(O.LNot, 1, e);
        bool Clean(List<Node> l, List<Node> root, HashSet<int> used = null)
        {
            bool did = false;
            used ??= root.SelectMany(n => n.All()).Where(n => n.K == Node.Is.Goto).Select(n => n.Id).ToHashSet(); /* once for the round */
            did |= l.RemoveAll(n => n.K == Node.Is.Label && !used.Contains(n.Id)) > 0;
            for (int i = 0; i < l.Count; i++)
            {
                var n = l[i];
                if (n.K == Node.Is.Label && i > 0 && l[i - 1].K == Node.Is.Label && l[i - 1].Id == n.Id)
                {
                    l.RemoveAt(i--);
                    continue;
                }
                foreach (var s in n.Lists())
                    did |= Clean(s, root, used);
                if (n.Ends && i + 1 < l.Count && l[i + 1].K != Node.Is.Label)
                {
                    int k = i + 1;
                    while (k < l.Count && l[k].K != Node.Is.Label)
                        k++;
                    l.RemoveRange(i + 1, k - i - 1);
                    did = true;
                }
                if (n.K == Node.Is.Goto && i + 1 < l.Count && l[i + 1].K == Node.Is.Label && l[i + 1].Id == n.Id)
                {
                    l.RemoveAt(i--);
                    did = true;
                    continue;
                }
                if (n.K == Node.Is.Return && n.C != null && i > 0 && l[i - 1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } given } && n.C.Is(O.Var) && n.C.V.Root == given.V.Root)
                {
                    l[i] = n = new Node { K = Node.Is.Return, At = n.At, C = Ex.Fit(Ex.Low(given.E, given.V.Root.Size), n.C.Size) };
                    l.RemoveAt(--i);
                    did = true;
                }
                if (n.K == Node.Is.If)
                {
                    if (n.A.Count == 0 && n.B.Count == 0)
                    {
                        l.RemoveAt(i);
                        if (n.C.Impure)
                            l.Insert(i, new Node { K = Node.Is.Step, At = n.At, S = new Step1 { Kind = Step1.K.Do, E = n.C, At = n.At } });
                        else
                            i--;
                        did = true;
                        continue;
                    }
                    if (n.A.Count == 0)
                    {
                        (n.A, n.B) = (n.B, n.A);
                        n.C = Not(n.C);
                        did = true;
                    }
                    if (n.B.Count > 0 && n.B[^1].Ends && (!n.A[^1].Ends || n.B.Count < n.A.Count))
                    {
                        (n.A, n.B) = (n.B, n.A);
                        n.C = Not(n.C);
                        did = true;
                    }
                    if (n.B.Count > 0 && n.A[^1].Ends)
                    {
                        var rest = n.B;
                        n.B = new();
                        l.InsertRange(i + 1, rest);
                        did = true;
                    }
                    if (n.B.Count == 0 && n.A.Count == 1 && n.A[0].K == Node.Is.If && n.A[0].B.Count == 0)
                    {
                        n.C = Ex.Mk(O.LAnd, 1, n.C, n.A[0].C);
                        n.A = n.A[0].A;
                        did = true;
                    }
                }
                // compilers test first whether a table has the number at all, and count it from the lowest case; written by hand that is only the switch
                static bool Asks(Ex c, Node pick, bool inside) => (inside ? c.Op is O.ULe or O.ULt : c.Op is O.UGt or O.UGe) && c.A[1].IsNum && pick is { K: Node.Is.Switch, Open: false } && pick.Cases.All(x => x.values.Count > 0 && x.values.All(v => (ulong)v < (ulong)c.A[1].N + (c.Op is O.ULe or O.UGt ? 1u : 0u))) && Bare(c.A[0]).Reads(Bare(pick.C));
                static void Else(Node pick, List<Node> body)
                {
                    pick.Cases.RemoveAll(c => c.body.Count == 1 && body.Count == 1 && c.body[0].K == body[0].K && (body[0].K == Node.Is.Goto && c.body[0].Id == body[0].Id || body[0].K == Node.Is.Return && (c.body[0].C == null ? body[0].C == null : body[0].C?.IsNum == true && c.body[0].C.Reads(body[0].C))));
                    pick.Cases.Add((new(), body));
                }
                if (n.K == Node.Is.If && n.A.Count == 1 && Asks(n.C, n.A[0], true) && !Node.Breaks(n.B))
                {
                    if (n.B.Count == 0)
                        n.A[0].Open = true;
                    else
                        Else(n.A[0], n.B);
                    l[i] = n = n.A[0];
                    did = true;
                }
                if (n.K == Node.Is.If && n.B.Count == 0 && n.A.Count is > 0 and < 6 && n.A[^1].Ends && i + 1 < l.Count && Asks(n.C, l[i + 1], false) && !Node.Breaks(n.A))
                {
                    Else(l[i + 1], n.A);
                    l.RemoveAt(i);
                    n = l[i];
                    did = true;
                }
                if (n.K == Node.Is.Switch && Bare(n.C) is var had && had.Is(O.Var))
                    for (int k = i - 1; k >= 0 && k > i - 8 && l[k].K == Node.Is.Step; k--)
                    {
                        if (l[k].S.Kind != Step1.K.Set || l[k].S.V.Root != had.V.Root)
                            continue;
                        var low = l[k].S;
                        if (low.E.Impure || l.GetRange(k + 1, i - k - 1).Any(x => x.S.E.Impure || x.S.Kind == Step1.K.Store && low.E.Loads || x.S.Kind == Step1.K.Set && low.E.Any(y => y.Is(O.Var) && y.V.Root == x.S.V.Root)))
                            break;
                        bool only = root.SelectMany(x => x.All()).All(x => x == n || x == l[k] || !Uses(x, low.V.Root));
                        if (only || Bare(low.E) is var from && from.Is(O.Add) && from.A[1].IsNum && from.A[0].Is(O.Var) && from.A[0].V.Root != low.V.Root)
                        {
                            n.C = Give(n.C, low.V.Root, low.E);
                            did = true;
                            if (only)
                            {
                                l.RemoveAt(k);
                                i--;
                            }
                        }
                        break;
                    }
                if (n.K is Node.Is.Loop or Node.Is.While && n.A.Count > 0 && n.A[^1].K == Node.Is.Continue)
                {
                    n.A.RemoveAt(n.A.Count - 1);
                    did = true;
                }
                if (n.K == Node.Is.Loop && n.A.Count > 1 && n.A[^1].Ends && n.A[^2] is { K: Node.Is.If } w && w.B.Count == 0 && w.A.Count == 1 && w.A[0].K == Node.Is.Continue)
                {
                    w.A = new() { n.A[^1] };
                    w.C = Not(w.C);
                    n.A.RemoveAt(n.A.Count - 1);
                    did = true;
                }
                // compilers test once before a loop and then at its end; written by hand that is one test at the start
                if (n.K == Node.Is.If && n.B.Count == 0 && n.A[^1].K == Node.Is.DoWhile && n.A.Take(n.A.Count - 1).All(Plain))
                {
                    var d = n.A[^1];
                    var inner = n.A.Take(n.A.Count - 1).ToList();
                    var c = d.C;
                    foreach (var s in inner.AsEnumerable().Reverse())
                        c = Give(c, s.S.V, s.S.E);
                    var asked = n.C; /* both are asked at the same place: what was set right before it is the same for both */
                    Before(l, i, ref c, ref asked);
                    if (c.Reads(asked) && inner.All(s => root.SelectMany(x => x.All()).Where(x => !n.All().Contains(x)).All(x => !Uses(x, s.S.V.Root))))
                    {
                        d.K = Node.Is.While;
                        l.RemoveAt(i);
                        l.InsertRange(i, n.A);
                        did = true;
                        continue;
                    }
                }
                if (n.K == Node.Is.DoWhile)
                {
                    var c = n.C;
                    Ex none = null;
                    Before(l, i, ref c, ref none);
                    if (c.IsNum && c.N != 0 && !n.C.IsNum)
                    {
                        n.K = Node.Is.While;
                        did = true;
                    }
                }
                if (n.K == Node.Is.Loop && n.A.Count > 0)
                {
                    if (n.A[0] is { K: Node.Is.If } a && a.B.Count == 0 && a.A.Count == 1 && a.A[0].K == Node.Is.Break)
                    {
                        n.K = Node.Is.While;
                        n.C = Not(a.C);
                        n.A.RemoveAt(0);
                        did = true;
                    }
                    else if (n.A[^1] is { K: Node.Is.If } z && z.B.Count == 0 && z.A.Count == 1 && z.A[0].K == Node.Is.Break && !Continues(n.A))
                    {
                        n.K = Node.Is.DoWhile;
                        n.C = Not(z.C);
                        n.A.RemoveAt(n.A.Count - 1);
                        did = true;
                    }
                }
                if (n.K == Node.Is.While && n.A.Count > 1 && n.A[^1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } } step) // what counts the loop goes right before it
                    for (int k = i - 2; k >= 0 && k > i - 8 && Plain(l[k + 1]); k--)
                        if (Plain(l[k]) && l[k].S.V.Root == step.S.V.Root)
                        {
                            if (Enumerable.Range(k + 1, i - k - 1).All(j => !Uses(l[j], step.S.V.Root) && !l[k].S.E.Any(x => x.Is(O.Var) && x.V.Root == l[j].S.V.Root)))
                            {
                                var m = l[k];
                                l.RemoveAt(k);
                                l.Insert(i - 1, m);
                            }
                            break;
                        }
                if (n.K == Node.Is.While && i > 0 && l[i - 1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } first } && n.A.Count > 1 && n.A[^1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } last } && first.V.Root == last.V.Root && n.C.Any(x => x.Is(O.Var) && x.V.Root == first.V.Root) && last.E.Any(x => x.Is(O.Var) && x.V.Root == first.V.Root) && !Continues(n.A))
                {
                    n.K = Node.Is.For;
                    n.Init = l[i - 1];
                    n.Next = n.A[^1];
                    n.A.RemoveAt(n.A.Count - 1);
                    l.RemoveAt(--i);
                    did = true;
                }
            }
            return did;
        }
    }
}
