using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    public enum Way
    {
        Always, Yes, No, Switch
    }

    /// <summary>A function as blocks of straight code and the ways between them.</summary>
    public sealed class Flow
    {
        public sealed class Block
        {
            public long At, End; public List<Instruction> Lines = new(); public int Index;
        }
        public readonly record struct Edge(int From, int To, Way Way);
        public long Start; public List<Block> Blocks = new(); public List<Edge> Edges = new(); public bool Cut;

        /// <summary>Follows every way through the function that holds an address. Null when there's no function there.</summary>
        public static Flow Of(Proc p, Analysis a, long at, int max = 40000)
        {
            var (start, end) = a?.Function(at) ?? Code.Function(p, at);
            if (start == 0)
            {
                (start, end) = Code.Function(p, at);
                if (start == 0)
                    return null;
            }
            if (a?.Owner(start) is long own && own != 0)
                (start, end) = a.Function(own);
            bool Mine(long t) => t >= start && t < end || a != null && a.Owner(t) == start;
            var line = new Dictionary<long, Instruction>();
            var heads = new SortedSet<long> { start };
            var ways = new Dictionary<long, List<(long, Way)>>();
            var todo = new Stack<long>(new[] { start });
            var f = new Flow { Start = start };
            while (todo.Count > 0)
            {
                long q = todo.Pop();
                while (!line.ContainsKey(q))
                {
                    if (line.Count >= max)
                    {
                        f.Cut = true;
                        break;
                    }
                    var some = Code.Decode(p, q, 64);
                    if (some.Count == 0)
                        break;
                    bool stop = false;
                    foreach (var i in some)
                    {
                        long ip = (long)i.IP;
                        if (line.ContainsKey(ip) || !Mine(ip) || a?.TableAt(ip).size > 0)
                        {
                            stop = true;
                            break;
                        }
                        line[ip] = i;
                        q = (long)i.NextIP;
                        if (i.IsInvalid)
                        {
                            stop = true;
                            break;
                        }
                        var o = new List<(long, Way)>();
                        if (i.IsJccShortOrNear || i.IsLoop || i.IsLoopcc || i.IsJrcxz())
                        {
                            long t = (long)i.NearBranchTarget;
                            if (Mine(t))
                                o.Add((t, Way.Yes));
                            o.Add((q, Way.No));
                        }
                        else if (i.IsJmpShortOrNear)
                        {
                            long t = (long)i.NearBranchTarget;
                            if (Mine(t))
                                o.Add((t, Way.Always));
                        }
                        else if (i.FlowControl == FlowControl.IndirectBranch)
                            o.AddRange(f.Table(p, line, ip, Mine).Distinct().Select(t => (t, Way.Switch)));
                        else if (i.FlowControl is FlowControl.Return or FlowControl.Interrupt or FlowControl.Exception || a?.Never(i) == true)
                        {
                        }
                        else
                            continue;
                        ways[ip] = o;
                        foreach (var (t, _) in o)
                        {
                            heads.Add(t);
                            todo.Push(t);
                        }
                        stop = true;
                        break;
                    }
                    if (stop)
                        break;
                }
            }
            // cut the lines into blocks where something jumps in
            foreach (var h in heads.Where(line.ContainsKey))
            {
                var b = new Block { At = h };
                long q = h;
                while (line.TryGetValue(q, out var i))
                {
                    b.Lines.Add(i);
                    q = (long)i.NextIP;
                    if (ways.ContainsKey((long)i.IP) || heads.Contains(q) || i.IsInvalid)
                        break;
                }
                b.End = q;
                f.Blocks.Add(b);
            }
            f.Blocks = f.Blocks.OrderBy(b => b.At != start).ThenBy(b => b.At).ToList();
            var index = new Dictionary<long, int>();
            for (int i = 0; i < f.Blocks.Count; i++)
            {
                f.Blocks[i].Index = i;
                index[f.Blocks[i].At] = i;
            }
            foreach (var b in f.Blocks)
                if (ways.TryGetValue((long)b.Lines[^1].IP, out var o))
                {
                    foreach (var (t, w) in o)
                        if (index.TryGetValue(t, out var k))
                            f.Edges.Add(new(b.Index, k, w));
                }
                else if (!b.Lines[^1].IsInvalid && index.TryGetValue(b.End, out var k))
                    f.Edges.Add(new(b.Index, k, Way.Always));
            return f;
        }

        /// <summary>What each number leads to, for every switch by the address of its jump; and the line that uses that number, by its address, with the register that holds it.</summary>
        public readonly Dictionary<long, List<(long value, long to)>> Cases = new(); public readonly Dictionary<long, (long jump, Register reg)> Chosen = new();
        /// <summary>Where a switch goes: the table of places the compiler wrote for it, and often a table of bytes before that one.</summary>
        IEnumerable<long> Table(Proc p, Dictionary<long, Instruction> line, long at, Func<long, bool> mine)
        {
            var o = new List<(long, long)>();
            var i = line[at];
            var m = p.Modules().FirstOrDefault(m => at >= m.Base && at < m.Base + m.Size);
            long table = 0;
            int size = p.PtrSize;
            long add = 0;
            long use = at;
            Register by = i.Op0Kind == OpKind.Memory ? i.MemoryIndex : Register.None;
            var none = Enumerable.Empty<long>();
            if (i.Op0Kind == OpKind.Memory)
            {
                if (i.IsIPRelativeMemoryOperand || i.MemoryIndex == Register.None && i.MemoryBase == Register.None)
                    return none;
                if (!p.Is64)
                    table = (uint)i.MemoryDisplacement64;
            }
            var back = line.Values.Where(x => (long)x.IP < at && (long)x.IP > at - 160).OrderByDescending(x => x.IP).ToList();
            long Lea(Register r) => back.FirstOrDefault(x => x.Mnemonic == Mnemonic.Lea && x.Op0Register == r && (x.IsIPRelativeMemoryOperand || !p.Is64 && x.MemoryBase == Register.None && x.MemoryIndex == Register.None)) is { Length: > 0 } l ? p.Is64 ? (long)l.IPRelativeMemoryAddress : (uint)l.MemoryDisplacement32 : 0;
            long Sign(ulong d) => (long)d > int.MaxValue && (long)d <= uint.MaxValue ? (long)d - (1L << 32) : (long)d;
            if (table == 0)
            {
                // mov ecx,[base+rax*4+offset]; add rcx,base; jmp rcx, or movsxd from a table next to a lea. .NET adds another place than the one the table lies at
                var load = back.FirstOrDefault(x => x.Mnemonic is Mnemonic.Mov or Mnemonic.Movsxd && x.Op1Kind == OpKind.Memory && x.MemoryIndexScale == 4 && x.MemoryIndex != Register.None);
                if (load.Length == 0)
                    return none;
                long b = Lea(load.MemoryBase);
                if (b == 0)
                {
                    if (!p.Is64 || m == null)
                        return none;
                    b = m.Base;
                }
                table = b + Sign(load.MemoryDisplacement64);
                add = b;
                var sum = back.FirstOrDefault(x => x.IP > load.IP && x.Mnemonic == Mnemonic.Add && x.Op0Kind == OpKind.Register && x.Op1Kind == OpKind.Register && x.Op0Register == i.Op0Register);
                if (sum.Length > 0)
                {
                    var from = sum.Op0Register.GetFullRegister() == load.Op0Register.GetFullRegister() ? sum.Op1Register : sum.Op0Register;
                    if (from != load.MemoryBase && Lea(from) is var own and not 0)
                        add = own;
                }
                else if (!p.Is64)
                    add = 0;
                size = 4;
                use = (long)load.IP;
                by = load.MemoryIndex;
            }
            // how many there are: the comparison that guards the jump says so
            int most = 1024;
            int g = back.FindIndex(x => x.Mnemonic is Mnemonic.Ja or Mnemonic.Jae);
            if (g >= 0)
            {
                var c = back.Skip(g + 1).FirstOrDefault(x => x.Mnemonic == Mnemonic.Cmp);
                if (c.Length > 0 && c.Op1Kind.IsImm() && c.Op0Kind == OpKind.Register)
                    most = (int)Math.Clamp((long)c.Imm() + (back[g].Mnemonic == Mnemonic.Ja ? 1 : 0), 1, 4096);
            }
            long To(int k)
            {
                if (!p.TryRead(table + k * size, size, out var v))
                    return 0;
                long t = size == 8 ? BitConverter.ToInt64(v, 0) : p.Is64 ? add + BitConverter.ToInt32(v, 0) : (uint)(add + BitConverter.ToInt32(v, 0));
                return mine(t) ? t : 0;
            }
            var first = back.FirstOrDefault(x => (long)x.IP < use && x.Mnemonic == Mnemonic.Movzx && x.Op0Register.GetFullRegister() == by.GetFullRegister() && x.Op1Kind == OpKind.Memory && x.MemorySize.GetSize() == 1 && x.MemoryDisplacement64 != 0);
            long bytes = 0;
            Register r1 = Register.None;
            if (first.Length > 0 && (g < 0 || first.IP > back[g].IP))
            {
                if (!p.Is64)
                {
                    bytes = (uint)first.MemoryDisplacement64;
                    r1 = first.MemoryBase != Register.None ? first.MemoryBase : first.MemoryIndex;
                }
                else if (first.MemoryIndex != Register.None && first.MemoryIndexScale == 1)
                {
                    long l1 = Lea(first.MemoryBase), l2 = Lea(first.MemoryIndex);
                    if (l1 != 0)
                    {
                        bytes = l1 + Sign(first.MemoryDisplacement64);
                        r1 = first.MemoryIndex;
                    }
                    else if (l2 != 0)
                    {
                        bytes = l2 + Sign(first.MemoryDisplacement64);
                        r1 = first.MemoryBase;
                    }
                }
            }
            if (bytes != 0)
            {
                use = (long)first.IP;
                by = r1;
                for (int k = 0; k < most && p.TryRead(bytes + k, 1, out var v) && To(v[0]) is var t && t != 0; k++)
                    o.Add((k, t));
            }
            else
                for (int k = 0; k < most && To(k) is var t && t != 0; k++)
                    o.Add((k, t));
            if (o.Count > 0)
            {
                Cases[at] = o;
                Chosen[use] = (at, by);
            }
            return o.Select(x => x.Item2);
        }

        // ---- where each block goes on paper ----

        public sealed class Paper
        {
            public (double x, double y, double w, double h)[] Box; public List<(Edge edge, List<(double x, double y)> line)> Lines = new(); public double Width, Height;
        }
        sealed class Node
        {
            public int Block = -1, Layer; public double X, W, Want; public List<Node> Up = new(), Down = new();
        }

        /// <summary>Layers from top to bottom, each block under what leads to it; lines run between blocks and never through them.</summary>
        public Paper Lay(Func<Block, (double w, double h)> size, double gapX = 26, double lane = 8)
        {
            int n = Blocks.Count;
            var pg = new Paper { Box = new (double, double, double, double)[n] };
            if (n == 0)
                return pg;
            var next = Edges.GroupBy(e => e.From).ToDictionary(g => g.Key, g => g.ToList());
            var none = new List<Edge>();
            // ways that lead back up, found by walking the function
            var state = new int[n];
            var backward = new HashSet<Edge>();
            var order = new List<int>();
            for (int r = 0; r < n; r++)
            {
                if (state[r] != 0)
                    continue;
                var st = new Stack<(int v, int i)>();
                st.Push((r, 0));
                state[r] = 1;
                while (st.Count > 0)
                {
                    var (v, i) = st.Pop();
                    var l = next.GetValueOrDefault(v, none);
                    if (i < l.Count)
                    {
                        st.Push((v, i + 1));
                        int t = l[i].To;
                        if (state[t] == 1)
                            backward.Add(l[i]);
                        else if (state[t] == 0)
                        {
                            state[t] = 1;
                            st.Push((t, 0));
                        }
                    }
                    else
                    {
                        state[v] = 2;
                        order.Add(v);
                    }
                }
            }
            order.Reverse();
            var rank = new int[n];
            foreach (var v in order)
                foreach (var e in next.GetValueOrDefault(v, none))
                    if (!backward.Contains(e))
                        rank[e.To] = Math.Max(rank[e.To], rank[v] + 1);
            var layers = Enumerable.Range(0, rank.Max() + 1).Select(_ => new List<Node>()).ToArray();
            var node = new Node[n];
            var sizes = Blocks.Select(size).ToArray();
            foreach (var v in order)
            {
                node[v] = new Node { Block = v, Layer = rank[v], W = sizes[v].w };
                layers[rank[v]].Add(node[v]);
            }
            var chains = new List<(Edge e, List<Node> via)>();
            void Join(Node a, Node b)
            {
                a.Down.Add(b);
                b.Up.Add(a);
            }
            foreach (var e in Edges.Distinct())
            {
                bool up = backward.Contains(e);
                int a = up ? rank[e.To] : rank[e.From] + 1, b = up ? rank[e.From] : rank[e.To] - 1;
                var via = new List<Node>();
                for (int k = a; k <= b; k++)
                {
                    var d = new Node { Layer = k, W = 4 };
                    layers[k].Add(d);
                    if (via.Count > 0)
                        Join(via[^1], d);
                    via.Add(d);
                }
                if (up)
                {
                    via[0].Up.Add(node[e.To]);
                    via[^1].Down.Add(node[e.From]);
                    via.Reverse();
                }
                else if (via.Count == 0)
                    Join(node[e.From], node[e.To]);
                else
                {
                    Join(node[e.From], via[0]);
                    Join(via[^1], node[e.To]);
                }
                chains.Add((e, via));
            }
            void Pack(List<Node> l)
            {
                double x = 0;
                foreach (var d in l)
                {
                    d.X = x;
                    x += d.W + gapX;
                }
            }
            foreach (var l in layers)
                Pack(l);
            double Mid(Node d) => d.X + d.W / 2;
            for (int t = 0; t < 10; t++)
            {
                bool down = t % 2 == 0;
                for (int q = 0; q < layers.Length; q++)
                {
                    var l = layers[down ? q : layers.Length - 1 - q];
                    foreach (var d in l)
                    {
                        var by = down ? d.Up : d.Down;
                        d.Want = by.Count == 0 ? Mid(d) : by.Average(Mid);
                    }
                    var s = l.OrderBy(d => d.Want).ToList();
                    l.Clear();
                    l.AddRange(s);
                    Pack(l);
                }
            }
            // slide every layer towards what it connects to, keeping the order
            for (int t = 0; t < 12; t++)
            {
                bool down = t % 2 == 0;
                for (int q = 0; q < layers.Length; q++)
                {
                    var l = layers[down ? q : layers.Length - 1 - q];
                    foreach (var d in l)
                    {
                        var by = t > 9 ? d.Up.Concat(d.Down).ToList() : down ? d.Up : d.Down;
                        d.Want = (by.Count == 0 ? Mid(d) : by.Average(Mid)) - d.W / 2;
                    }
                    Slide(l, gapX);
                }
            }
            double left = layers.SelectMany(l => l).Min(d => d.X);
            foreach (var d in layers.SelectMany(l => l))
                d.X -= left;
            // places where lines leave and enter a block, side by side in the order they go
            var outX = new Dictionary<(Edge, bool), double>();
            foreach (var v in node)
            {
                void Ports(List<(Edge e, List<Node> via)> l, bool leave)
                {
                    var s = l.OrderBy(c => c.via.Count > 0 ? Mid(leave ? c.via[0] : c.via[^1]) : Mid(node[leave ? c.e.To : c.e.From])).ToList();
                    double step = Math.Min(14, (v.W - 12) / Math.Max(1, s.Count));
                    for (int i = 0; i < s.Count; i++)
                        outX[(s[i].e, leave)] = Math.Round(Mid(v) + (i - (s.Count - 1) / 2.0) * step);
                }
                Ports(chains.Where(c => c.e.From == v.Block).ToList(), true);
                Ports(chains.Where(c => c.e.To == v.Block).ToList(), false);
            }
            // the sideways parts share lanes in the gap between two layers. gap k lies above layer k
            var lanes = Enumerable.Range(0, layers.Length + 1).Select(_ => new List<List<(double a, double b)>>()).ToArray();
            var segs = new List<(int chain, int gap, double x1, double x2, int lane)>();
            var turns = new List<(int chain, int gap, double x1, double x2)>();
            for (int c = 0; c < chains.Count; c++)
            {
                var (e, via) = chains[c];
                bool up = backward.Contains(e);
                double x = outX[(e, true)], end = outX[(e, false)];
                int g = rank[e.From] + 1;
                if (via.Count == 0)
                {
                    turns.Add((c, g, x, end));
                    continue;
                }
                if (up)
                {
                    turns.Add((c, g, x, Mid(via[0])));
                    for (int i = 1; i < via.Count; i++)
                        turns.Add((c, via[i].Layer + 1, Mid(via[i - 1]), Mid(via[i])));
                    turns.Add((c, rank[e.To], Mid(via[^1]), end));
                }
                else
                {
                    foreach (var d in via)
                    {
                        turns.Add((c, d.Layer, x, Mid(d)));
                        x = Mid(d);
                    }
                    turns.Add((c, rank[e.To], x, end));
                }
            }
            foreach (var t in turns.OrderBy(t => Math.Abs(t.x1 - t.x2)))
            {
                int k = -1;
                if (Math.Abs(t.x1 - t.x2) >= 1)
                {
                    double a = Math.Min(t.x1, t.x2) - 3, b = Math.Max(t.x1, t.x2) + 3;
                    var l = lanes[t.gap];
                    k = l.FindIndex(q => q.All(s => b < s.a || a > s.b));
                    if (k < 0)
                    {
                        k = l.Count;
                        l.Add(new());
                    }
                    l[k].Add((a, b));
                }
                segs.Add((t.chain, t.gap, t.x1, t.x2, k));
            }
            var gapY = new double[layers.Length + 1];
            var layY = new double[layers.Length];
            double y = 0;
            for (int k = 0; k <= layers.Length; k++)
            {
                gapY[k] = y;
                y += (k == 0 && lanes[0].Count == 0 ? 0 : 22) + lanes[k].Count * lane;
                if (k < layers.Length)
                {
                    layY[k] = y;
                    y += layers[k].Where(d => d.Block >= 0).Select(d => sizes[d.Block].h).DefaultIfEmpty(0).Max();
                }
            }
            for (int v = 0; v < n; v++)
                pg.Box[v] = (node[v].X, layY[rank[v]], sizes[v].w, sizes[v].h);
            var by2 = segs.ToLookup(s => s.chain);
            for (int c = 0; c < chains.Count; c++)
            {
                var e = chains[c].e;
                bool up = backward.Contains(e);
                var l = new List<(double, double)> { (outX[(e, true)], pg.Box[e.From].y + pg.Box[e.From].h) };
                foreach (var s in up ? by2[c].OrderByDescending(s => s.gap) : by2[c].OrderBy(s => s.gap))
                    if (s.lane >= 0)
                    {
                        double ly = gapY[s.gap] + 10 + s.lane * lane;
                        l.Add((s.x1, ly));
                        l.Add((s.x2, ly));
                    }
                l.Add((outX[(e, false)], pg.Box[e.To].y));
                pg.Lines.Add((e, l));
            }
            pg.Width = Math.Max(layers.SelectMany(l => l).Max(d => d.X + d.W), pg.Lines.SelectMany(l => l.line).Select(q => q.x).DefaultIfEmpty(0).Max());
            pg.Height = y;
            return pg;
        }
        /// <summary>Moves nodes as near as possible to where they want to be without passing each other: neighbours that push into each other move as one.</summary>
        static void Slide(List<Node> l, double gap)
        {
            var groups = new List<(double sum, int count, double width)>();
            foreach (var d in l)
            {
                double at = d.Want;
                groups.Add((at, 1, d.W + gap));
                while (groups.Count > 1)
                {
                    var b = groups[^1];
                    var a = groups[^2];
                    if (a.sum / a.count + a.width <= b.sum / b.count)
                        break;
                    groups.RemoveRange(groups.Count - 2, 2);
                    groups.Add((a.sum + b.sum - b.count * a.width, a.count + b.count, a.width + b.width));
                }
            }
            int i = 0;
            foreach (var g in groups)
            {
                double x = g.sum / g.count;
                for (int k = 0; k < g.count; k++, i++)
                {
                    l[i].X = x;
                    x += l[i].W + gap;
                }
            }
        }
    }
    static class MoreCode
    {
        public static bool IsJrcxz(this Instruction i) => i.Mnemonic is Mnemonic.Jrcxz or Mnemonic.Jecxz or Mnemonic.Jcxz;
    }
}
