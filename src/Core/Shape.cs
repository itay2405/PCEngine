using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>One statement of the pseudocode, with the ones inside it.</summary>
    public sealed class Node
    {
        public enum Is { Step, If, Loop, While, DoWhile, For, Switch, Return, Goto, Label, Break, Continue }
        public Is K; public Step1 S; public Ex C; public List<Node> A = new(), B = new(); public int Id; public long At; public List<(List<long> values, List<Node> body)> Cases; public Node Init, Next;
        public IEnumerable<Node> All() { yield return this; foreach (var l in Lists()) foreach (var n in l) foreach (var x in n.All()) yield return x; } public IEnumerable<List<Node>> Lists() { yield return A; yield return B; if (Cases != null) foreach (var c in Cases) yield return c.body; }
        public bool Ends => K is Is.Return or Is.Goto or Is.Break or Is.Continue || K == Is.If && B.Count > 0 && A.Count > 0 && A[^1].Ends && B[^1].Ends || K == Is.Loop && !Breaks(A); public static bool Breaks(List<Node> l) => l.Any(n => n.K == Is.Break || n.K == Is.If && (Breaks(n.A) || Breaks(n.B)));
    }

    /// <summary>
    /// Finds the ifs, loops and switches in a function's jumps. Every block goes under the one all ways to it lead through; where that
    /// isn't enough a goto stays, so the result always does what the code does.
    /// </summary>
    public sealed class Structure
    {
        readonly List<Part> P; int[] rank, up; List<int>[] kids; bool[] merge, head; readonly Dictionary<int, int> outOf = new(); readonly HashSet<int> hoisted = new();
        public Structure(List<Part> p) { P = p; }
        sealed record Ctx(int Loop, int Out, int Follow, bool InSwitch);

        public List<Node> Run()
        {
            Join(); Order(); int n = P.Count; merge = new bool[n]; head = new bool[n];
            for (int t = 0; t < n; t++) { if (rank[t] < 0) continue; int ahead = 0; foreach (var u in P[t].Prev) { if (rank[u] < 0) continue; if (rank[u] >= rank[t]) { if (Under(u, t)) head[t] = true; else merge[t] = true; } else ahead++; } if (ahead > 1) merge[t] = true; }
            foreach (int h in Enumerable.Range(0, n).Where(t => rank[t] >= 0 && head[t]).OrderByDescending(t => rank[t]))
            {
                var body = new HashSet<int> { h }; var st = new Stack<int>(P[h].Prev.Where(u => rank[u] >= rank[h] && Under(u, h))); while (st.Count > 0) { int v = st.Pop(); if (body.Add(v)) foreach (var u in P[v].Prev) if (rank[u] >= 0) st.Push(u); }
                // the way out that leads to the most code goes behind the loop; short ones stay where they are
                int best = -1, most = -1; foreach (var v in body) foreach (var t in P[v].Next) if (!body.Contains(t) && Under(t, h) && !hoisted.Contains(t)) { int c = Size(t) * 4 + (v == h || P[v].Next.Contains(h) ? 3 : 0); if (c > most) { most = c; best = t; } } if (best >= 0) { outOf[h] = best; hoisted.Add(best); }
            }
            var o = Tree(0, new Ctx(-1, -1, -1, false)); for (int k = 0; k < 12; k++) { bool a = Clean(o, o); if (!Short(o) && !a) break; } if (o.Count > 0 && o[^1].K == Node.Is.Return && o[^1].C == null) o.RemoveAt(o.Count - 1); return o;
        }
        int Size(int v) { int n = 1; foreach (var k in kids[v]) n += Size(k); return n; }
        bool Under(int v, int d) { while (rank[v] > rank[d]) v = up[v]; return v == d; }

        /// <summary>Two tests in a row that share a way become one: a || b, a && b.</summary>
        void Join()
        {
            for (bool more = true; more;)
            {
                more = false; foreach (var a in P) while (a.End?.Kind == Step1.K.If && a.Next.Count == 2 && a.Next[0] != a.Next[1])
                {
                    int f = a.Next[1], t = a.Next[0]; bool Test(int k) => k != a.Index && P[k].Prev.Count == 1 && P[k].L.Count == 0 && P[k].End?.Kind == Step1.K.If && P[k].Next.Count == 2 && P[k].Next[0] != P[k].Next[1] && !P[k].Next.Contains(k) && !P[k].End.E.Impure; Ex c = a.End.E; Part b; int nt, nf; Ex e;
                    if (Test(f) && P[f].Next[0] == t) { b = P[f]; e = Ex.Mk(O.LOr, 1, c, b.End.E); nt = t; nf = b.Next[1]; } else if (Test(f) && P[f].Next[1] == t) { b = P[f]; e = Ex.Mk(O.LOr, 1, c, Ex.Mk(O.LNot, 1, b.End.E)); nt = t; nf = b.Next[0]; }
                    else if (Test(t) && P[t].Next[1] == f) { b = P[t]; e = Ex.Mk(O.LAnd, 1, c, b.End.E); nt = b.Next[0]; nf = f; } else if (Test(t) && P[t].Next[0] == f) { b = P[t]; e = Ex.Mk(O.LAnd, 1, c, Ex.Mk(O.LNot, 1, b.End.E)); nt = b.Next[1]; nf = f; } else break;
                    foreach (var k in b.Next) P[k].Prev.Remove(b.Index); a.Next.Clear(); a.Next.Add(nt); a.Next.Add(nf); foreach (var k in new[] { nt, nf }) if (!P[k].Prev.Contains(a.Index)) P[k].Prev.Add(a.Index); b.Next.Clear(); b.Prev.Clear(); b.End = null; a.End = new Step1 { Kind = Step1.K.If, E = e, At = a.End.At }; more = true;
                }
            }
        }

        void Order()
        {
            int n = P.Count; rank = Enumerable.Repeat(-1, n).ToArray(); up = Enumerable.Repeat(-1, n).ToArray(); kids = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray(); var post = new List<int>(); var state = new bool[n]; var st = new Stack<(int, int)>(); st.Push((0, 0)); state[0] = true;
            while (st.Count > 0) { var (v, i) = st.Pop(); if (i < P[v].Next.Count) { st.Push((v, i + 1)); int t = P[v].Next[i]; if (!state[t]) { state[t] = true; st.Push((t, 0)); } } else post.Add(v); } post.Reverse(); for (int i = 0; i < post.Count; i++) rank[post[i]] = i;
            up[0] = 0; for (bool more = true; more;) { more = false; foreach (var v in post.Skip(1)) { int d = -1; foreach (var u in P[v].Prev) { if (up[u] < 0 || rank[u] < 0) continue; if (d < 0) { d = u; continue; } int x = u, y = d; while (x != y) { while (rank[x] > rank[y]) x = up[x]; while (rank[y] > rank[x]) y = up[y]; } d = x; } if (up[v] != d) { up[v] = d; more = true; } } } foreach (var v in post.Skip(1)) kids[up[v]].Add(v);
        }

        Node N(Node.Is k, int id = 0, long at = 0) => new() { K = k, Id = id, At = at };
        List<Node> Tree(int x, Ctx c)
        {
            if (!head[x]) return Seq(x, c); var o = new List<Node> { N(Node.Is.Label, x) }; int f = outOf.GetValueOrDefault(x, -1); var loop = N(Node.Is.Loop, x, P[x].At); loop.A = Seq(x, new Ctx(x, f >= 0 ? f : c.InSwitch ? -1 : c.Follow, x, false)); o.Add(loop); if (f >= 0) { o.Add(N(Node.Is.Label, f)); o.AddRange(Tree(f, c)); } return o;
        }
        List<Node> Seq(int x, Ctx c)
        {
            var later = kids[x].Where(k => merge[k] && !hoisted.Contains(k)).OrderBy(k => rank[k]).ToList(); var q = P[x]; var o = new List<Node>(); foreach (var s in q.L) o.Add(new Node { K = Node.Is.Step, S = s, At = s.At }); var me = c with { Follow = later.Count > 0 ? later[0] : c.Follow };
            switch (q.End?.Kind)
            {
                case Step1.K.If: { var n = N(Node.Is.If, 0, q.End.At); n.C = q.End.E; n.A = Way(x, q.Next[0], me); n.B = Way(x, q.Next[1], me); o.Add(n); break; } case Step1.K.Return: { var n = N(Node.Is.Return, 0, q.End.At); n.C = q.End.E; o.Add(n); break; }
                case Step1.K.Switch when q.End.Cases != null: { var n = N(Node.Is.Switch, 0, q.End.At); n.C = q.End.E; n.Cases = q.End.Cases.GroupBy(k => k.to).Select(g => (g.Select(k => k.value).ToList(), g.Key)).Select(g => (g.Item1, q.Next.Where(t => P[t].At == g.Key).Take(1).SelectMany(t => Way(x, t, me with { InSwitch = true })).ToList())).ToList(); o.Add(n); break; }
                default: if (q.Next.Count > 0) o.AddRange(Way(x, q.Next[0], me)); break;
            }
            for (int i = 0; i < later.Count; i++) { o.Add(N(Node.Is.Label, later[i])); o.AddRange(Tree(later[i], c with { Follow = i + 1 < later.Count ? later[i + 1] : c.Follow })); } return o;
        }
        List<Node> Way(int from, int t, Ctx c)
        {
            if (rank[t] <= rank[from]) { if (t == c.Loop) return t == c.Follow && !c.InSwitch ? new() : new() { N(Node.Is.Continue) }; return new() { N(Node.Is.Goto, t) }; }
            if (t == c.Follow) return new(); if (t == c.Out && !c.InSwitch) return new() { N(Node.Is.Break) }; if (!merge[t] && !hoisted.Contains(t)) return Tree(t, c);
            if (P[t].Next.Count == 0 && P[t].L.Count <= 2 && P[t].End?.Kind == Step1.K.Return) { var o = P[t].L.Select(s => new Node { K = Node.Is.Step, S = s, At = s.At }).ToList(); var r = N(Node.Is.Return, 0, P[t].End.At); r.C = P[t].End.E; o.Add(r); return o; } return new() { N(Node.Is.Goto, t) };
        }

        // ---- making it read well ----

        /// <summary>A goto to a place that only leaves again leaves by itself.</summary>
        static bool Short(List<Node> root)
        {
            var to = new Dictionary<int, (Node n, Node loop)>(); bool did = false; void Find(List<Node> l, Node loop) { for (int i = 0; i < l.Count; i++) { if (l[i].K == Node.Is.Label) { int k = i + 1; while (k < l.Count && l[k].K == Node.Is.Label) k++; if (k < l.Count && l[k].K is Node.Is.Return or Node.Is.Goto or Node.Is.Break or Node.Is.Continue) to[l[i].Id] = (l[k], loop); } foreach (var s in l[i].Lists()) Find(s, l[i].K is Node.Is.If ? loop : l[i]); } } Find(root, null);
            void Go(List<Node> l, Node loop) { for (int i = 0; i < l.Count; i++) { var n = l[i]; if (n.K == Node.Is.Goto && to.TryGetValue(n.Id, out var t) && !(t.n.K == Node.Is.Goto && t.n.Id == n.Id) && (t.n.K is Node.Is.Return or Node.Is.Goto || t.loop == loop)) { l[i] = new Node { K = t.n.K, Id = t.n.Id, C = t.n.C, At = t.n.At }; did = true; continue; } foreach (var s in n.Lists()) Go(s, n.K is Node.Is.If ? loop : n); } } Go(root, null); return did;
        }
        static bool Continues(List<Node> l) => l.Any(n => n.K == Node.Is.Continue || n.K is Node.Is.If or Node.Is.Switch && n.Lists().Any(Continues));
        static bool Plain(Node n) => n.K == Node.Is.Step && n.S.Kind == Step1.K.Set && !n.S.E.Impure && !n.S.E.Loads; static bool Uses(Node n, Va v) => new[] { n.C, n.S?.E, n.S?.At_, n.Init?.S.E, n.Next?.S.E }.Any(e => e != null && e.Any(x => x.Is(O.Var) && x.V.Root == v)) || n.S?.V?.Root == v;
        static Ex Give(Ex e, Va v, Ex by) => e.Is(O.Var) ? e.V.Root == v.Root ? Ex.Fit(by, e.Size) : e : e.A.Length == 0 ? e : e.With(e.A.Select(a => Give(a, v, by)).ToArray());
        static Ex Not(Ex e) => Ex.Mk(O.LNot, 1, e);
        bool Clean(List<Node> l, List<Node> root)
        {
            bool did = false; var used = root.SelectMany(n => n.All()).Where(n => n.K == Node.Is.Goto).Select(n => n.Id).ToHashSet(); did |= l.RemoveAll(n => n.K == Node.Is.Label && !used.Contains(n.Id)) > 0;
            for (int i = 0; i < l.Count; i++)
            {
                var n = l[i]; foreach (var s in n.Lists()) did |= Clean(s, root);
                if (n.Ends && i + 1 < l.Count && l[i + 1].K != Node.Is.Label) { int k = i + 1; while (k < l.Count && l[k].K != Node.Is.Label) k++; l.RemoveRange(i + 1, k - i - 1); did = true; } if (n.K == Node.Is.Goto && i + 1 < l.Count && l[i + 1].K == Node.Is.Label && l[i + 1].Id == n.Id) { l.RemoveAt(i--); did = true; continue; }
                if (n.K == Node.Is.If)
                {
                    if (n.A.Count == 0 && n.B.Count == 0) { l.RemoveAt(i); if (n.C.Impure) l.Insert(i, new Node { K = Node.Is.Step, At = n.At, S = new Step1 { Kind = Step1.K.Do, E = n.C, At = n.At } }); else i--; did = true; continue; }
                    if (n.A.Count == 0) { (n.A, n.B) = (n.B, n.A); n.C = Not(n.C); did = true; }
                    if (n.B.Count > 0 && n.B[^1].Ends && (!n.A[^1].Ends || n.B.Count < n.A.Count)) { (n.A, n.B) = (n.B, n.A); n.C = Not(n.C); did = true; } if (n.B.Count > 0 && n.A[^1].Ends) { var rest = n.B; n.B = new(); l.InsertRange(i + 1, rest); did = true; }
                    if (n.B.Count == 0 && n.A.Count == 1 && n.A[0].K == Node.Is.If && n.A[0].B.Count == 0 && !n.A[0].C.Impure) { n.C = Ex.Mk(O.LAnd, 1, n.C, n.A[0].C); n.A = n.A[0].A; did = true; }
                }
                if (n.K is Node.Is.Loop or Node.Is.While && n.A.Count > 0 && n.A[^1].K == Node.Is.Continue) { n.A.RemoveAt(n.A.Count - 1); did = true; }
                if (n.K == Node.Is.Loop && n.A.Count > 1 && n.A[^1].Ends && n.A[^2] is { K: Node.Is.If } w && w.B.Count == 0 && w.A.Count == 1 && w.A[0].K == Node.Is.Continue) { w.A = new() { n.A[^1] }; w.C = Not(w.C); n.A.RemoveAt(n.A.Count - 1); did = true; }
                // compilers test once before a loop and then at its end; written by hand that is one test at the start
                if (n.K == Node.Is.If && n.B.Count == 0 && n.A[^1].K == Node.Is.DoWhile && n.A.Take(n.A.Count - 1).All(Plain))
                {
                    var d = n.A[^1]; var inner = n.A.Take(n.A.Count - 1).ToList(); var c = d.C; foreach (var s in inner.AsEnumerable().Reverse()) c = Give(c, s.S.V, s.S.E); for (int k = i - 1; k >= 0 && k > i - 8 && Plain(l[k]); k--) c = Give(c, l[k].S.V, l[k].S.E);
                    if (c.Reads(n.C) && inner.All(s => root.SelectMany(x => x.All()).Where(x => !n.All().Contains(x)).All(x => !Uses(x, s.S.V.Root)))) { d.K = Node.Is.While; l.RemoveAt(i); l.InsertRange(i, n.A); did = true; continue; }
                }
                if (n.K == Node.Is.DoWhile) { var c = n.C; for (int k = i - 1; k >= 0 && k > i - 8 && Plain(l[k]); k--) c = Give(c, l[k].S.V, l[k].S.E); if (c.IsNum && c.N != 0 && !n.C.IsNum) { n.K = Node.Is.While; did = true; } }
                if (n.K == Node.Is.Loop && n.A.Count > 0)
                {
                    if (n.A[0] is { K: Node.Is.If } a && a.B.Count == 0 && a.A.Count == 1 && a.A[0].K == Node.Is.Break) { n.K = Node.Is.While; n.C = Not(a.C); n.A.RemoveAt(0); did = true; }
                    else if (n.A[^1] is { K: Node.Is.If } z && z.B.Count == 0 && z.A.Count == 1 && z.A[0].K == Node.Is.Break && !Continues(n.A)) { n.K = Node.Is.DoWhile; n.C = Not(z.C); n.A.RemoveAt(n.A.Count - 1); did = true; }
                }
                if (n.K == Node.Is.While && n.A.Count > 1 && n.A[^1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } } step) // what counts the loop goes right before it
                    for (int k = i - 2; k >= 0 && k > i - 8 && Plain(l[k + 1]); k--) if (Plain(l[k]) && l[k].S.V.Root == step.S.V.Root) { if (Enumerable.Range(k + 1, i - k - 1).All(j => !Uses(l[j], step.S.V.Root) && !l[k].S.E.Any(x => x.Is(O.Var) && x.V.Root == l[j].S.V.Root))) { var m = l[k]; l.RemoveAt(k); l.Insert(i - 1, m); } break; }
                if (n.K == Node.Is.While && i > 0 && l[i - 1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } first } && n.A.Count > 1 && n.A[^1] is { K: Node.Is.Step, S: { Kind: Step1.K.Set } last } && first.V.Root == last.V.Root && n.C.Any(x => x.Is(O.Var) && x.V.Root == first.V.Root) && last.E.Any(x => x.Is(O.Var) && x.V.Root == first.V.Root) && !Continues(n.A)) { n.K = Node.Is.For; n.Init = l[i - 1]; n.Next = n.A[^1]; n.A.RemoveAt(n.A.Count - 1); l.RemoveAt(--i); did = true; }
            }
            return did;
        }
    }
}
