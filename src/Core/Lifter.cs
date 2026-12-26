using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>One step of a function: an assignment, a store, a call, or how a block ends.</summary>
    public sealed class Step1
    {
        public enum K
        {
            Set, Store, Do, If, Switch, Return
        }
        public K Kind; public Va V; public Ex At_, E; public int Size; public long At; public List<(long value, long to)> Cases;
    }
    public sealed class Phi
    {
        public Va V; public Va[] From;
    }
    public sealed class Part
    {
        public int Index; public long At; public List<Step1> L = new(); public List<Phi> Phis = new(); public List<int> Prev = new(), Next = new(); public int Up = -1; public Step1 End;
    }

    /// <summary>What a function takes and gives, as its callers must know it.</summary>
    public sealed class Shape1
    {
        public int Whole, Real; public int Stack; public int Pops; public bool Known; /* how deep it was asked for, when what it calls wasn't looked at for that reason */ public int Deep; /* registers it changes, itself or in what it calls */ public ulong Sets; /* 32 bit: registers it is given something in although no convention says so (programs optimised as a whole) */ public ulong Odd; /// <summary>Its answer comes on the old number stack.</summary>
        public bool Fpu;
    }

    /// <summary>
    /// Turns a function's instructions into steps on variables, each assigned once, and makes them simple: values move to where they are used,
    /// and what nobody uses goes. Compilers' usual tricks (divisions as multiplications, flags, saved registers) are undone on the way.
    /// </summary>
    public sealed class Lifter
    {
        readonly Proc p; readonly Analysis a; readonly bool x64; readonly int ptr; readonly Dictionary<long, Shape1> shapes; /// <summary>How a called function takes its values, when that is known: the size of each, and whether it is a decimal number.</summary>
        public Func<long, List<(int size, bool real)>> Sign = _ => null; /// <summary>The function a cell in memory leads to, for code that calls through cells.</summary>
        public Func<long, long> Through = _ => 0; /// <summary>32-bit .NET: the first two whole values come in ECX and EDX, the rest on the stack from left to right.</summary>
        public bool Fast; public Flow Flow; public List<Part> Parts = new(); public readonly long Start; public bool Fails; int temps = 1000;
        readonly InstructionInfoFactory infos = new(); /* one for each function: it isn't safe to share between threads */ const int FLAGS = 16, FPU = 20, XMM = 32; internal const int SLOT = 1 << 28;
        /// <summary>The entry values that count as parameters, and the stack slots that had to stay memory.</summary>
        public readonly Dictionary<int, Va> Entry = new(); public Module Main;
        public enum Gives
        {
            Nothing, Whole, Real, Unknown
        }
        public Gives Answer = Gives.Unknown; public Gives? Told; /// <summary>Which registers bring values in, when that is known: 1 for the first place, 2 for the second, and so on; decimal numbers from 16 on.</summary>
        public int? Brought;

        public Lifter(Proc p, Analysis a, long at, Dictionary<long, Shape1> shapes = null)
        {
            this.p = p;
            this.a = a;
            x64 = p.Is64;
            ptr = p.PtrSize;
            this.shapes = shapes ?? new();
            Flow = Flow.Of(p, a, at, 12000);
            Start = Flow?.Start ?? 0;
        }

        // ---- registers ----

        static int Num(Register r)
        {
            if (r == Register.None)
                return -1;
            var f = r.GetFullRegister();
            if (r.IsGPR())
                return f - Register.RAX;
            if (r.IsVectorRegister())
                return XMM + (f - Register.ZMM0);
            return -1;
        }
        readonly Dictionary<int, Va> raw = new(); Va Raw(int key, int size)
        {
            if (!raw.TryGetValue(key, out var v))
                raw[key] = v = new Va { Key = key, Size = size };
            return v;
        }
        Va G(int n) => Raw(n, ptr); Va X(int n) => Raw(n, 16); Va Flags => Raw(FLAGS, 4); Va Fsw => Raw(FLAGS + 1, 4); Va Fpu(int k) => Raw(FPU + Math.Clamp(k, 0, 11), 8);
        Ex Reg(Register r)
        {
            int n = Num(r);
            if (n < 0)
                return Ex.Raw(O.Asm, Math.Max(1, r.GetSize()), r.ToString().ToLowerInvariant(), false);
            int size = r.GetSize();
            if (n >= XMM)
                return Ex.Of(X(n));
            if (frame.TryGetValue(n, out var f) && size == ptr)
                return Ex.Frame(f, ptr);
            var e = Ex.Of(G(n));
            if (size <= 2 && bytes.TryGetValue((n, r is Register.AH or Register.BH or Register.CH or Register.DH ? 9 : size), out var kept))
                return Ex.Of(kept);
            if (r is Register.AH or Register.BH or Register.CH or Register.DH)
                return Ex.Low(Ex.Mk(O.Shr, ptr, e, Ex.Num(8, 1)), 1);
            return Ex.Low(e, size);
        }

        // ---- where the stack is ----

        Dictionary<int, long> frame = new(); readonly Dictionary<int, Dictionary<int, long>> enter = new(); readonly HashSet<long> escaped = new(); readonly Dictionary<long, int> direct = new(); readonly Dictionary<long, (int pops, int args)> calls = new(); readonly HashSet<long> saves = new(); internal const long Far = 1L << 24; /* a stack that was rounded down continues this far below, so it never meets what lies above */
        const int RBX = 3, RSP = 4, RBP = 5; static readonly HashSet<int> kept64 = new() { 3, 5, 6, 7, 12, 13, 14, 15 }, kept32 = new() { 3, 5, 6, 7 }; HashSet<int> Kept => x64 ? kept64 : kept32;
        static readonly int[] argRegs = { 1, 2, 8, 9 };

        /// <summary>The stack slot a memory operand means, when it is one place.</summary>
        long? Slot(in Instruction i)
        {
            if (i.MemoryIndex != Register.None || i.SegmentPrefix is Register.FS or Register.GS || i.IsIPRelativeMemoryOperand)
                return null;
            int b = Num(i.MemoryBase);
            return b >= 0 && frame.TryGetValue(b, out var f) ? f + (x64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement64) : null;
        }
        long put, put0; readonly Dictionary<long, int> helpers = new();
        /// <summary>32-bit code: what a call to one of the compiler's helpers does to the frame: 1 and 2 build it in a function with exception handling, 3 takes it down again, 4 makes room for a page or more (as much as EAX says), 5 is like 1 with the frame on an even address and EBX kept at what was given.</summary>
        int Helper(in Instruction i)
        {
            if (x64 || !i.IsCallNear)
                return 0;
            long t = (long)i.NearBranchTarget;
            if (helpers.TryGetValue(t, out int was))
                return was;
            if (!p.TryRead(t, 48, out var b))
                return helpers[t] = 0;
            for (int k = 0; k + 1 < b.Length; k++)
                if (b[k] == 0xC3 && b[k + 1] == 0xCC)
                {
                    b = b[..(k + 1)];
                    break;
                } /* what stands behind it is another function */
            bool Has(string hex) => b.AsSpan().IndexOf(Convert.FromHexString(hex)) >= 0;
            return helpers[t] = Has("8B442410896C24108D6C24102BE0") ? 1 : Has("8D44240C2B64240C53565789288BE8") ? 2 : b.AsSpan().IndexOf(Convert.FromHexString("595F5F5E5B8BE55D51")) is >= 0 and < 20 ? 3 : Has("518D4C24042BC81BC0F7D0") || Has("518D4C24082BC883E1") || b.AsSpan().StartsWith(Convert.FromHexString("3D00100000")) ? 4 : b.AsSpan().StartsWith(Convert.FromHexString("518B4C240C895C240C8D5C240C508D442408F7D923C1")) ? 5 : 0;
        }
        void Step(in Instruction i, bool note)
        {
            int n0 = i.Op0Kind == OpKind.Register ? Num(i.Op0Register) : -1, n1 = i.OpCount > 1 && i.Op1Kind == OpKind.Register ? Num(i.Op1Register) : -1;
            long sp = frame.GetValueOrDefault(RSP, -Far * 8);
            bool full = n0 >= 0 && i.Op0Register.GetSize() == ptr;
            if (note)
                Notes(i, n0, n1, full);
            switch (i.Mnemonic)
            {
                case Mnemonic.Push:
                case Mnemonic.Pushfq:
                case Mnemonic.Pushfd:
                    put0 = put;
                    put = i.Op0Kind.IsImm() ? (long)i.GetImmediate(0) : 0;
                    frame[RSP] = sp - ptr;
                    return;
                case Mnemonic.Pop:
                    frame[RSP] = sp + ptr;
                    if (n0 >= 0 && n0 != RSP)
                        frame.Remove(n0);
                    return;
                case Mnemonic.Mov when n0 >= 0 && n1 >= 0 && full:
                    if (frame.TryGetValue(n1, out var f))
                        frame[n0] = f;
                    else
                        frame.Remove(n0);
                    return;
                case Mnemonic.Lea when full && Slot(i) is { } s:
                    frame[n0] = s;
                    return;
                case Mnemonic.Add or Mnemonic.Sub when full && i.OpCount == 2 && i.Op1Kind.IsImm() && frame.TryGetValue(n0, out var g):
                    frame[n0] = i.Mnemonic == Mnemonic.Add ? g + (long)i.Imm() : g - (long)i.Imm();
                    return;
                case Mnemonic.Inc or Mnemonic.Dec when full && frame.TryGetValue(n0, out var q):
                    frame[n0] = q + (i.Mnemonic == Mnemonic.Inc ? 1 : -1);
                    return;
                case Mnemonic.Sub when n0 == RSP && n1 == 0 && lastEax > 0:
                    frame[RSP] = sp - lastEax;
                    return;
                case Mnemonic.And when n0 == RSP:
                    frame[RSP] = sp - Far;
                    return;
                case Mnemonic.Leave:
                    if (frame.TryGetValue(RBP, out var b))
                        frame[RSP] = b + ptr;
                    frame.Remove(RBP);
                    return;
                case Mnemonic.Call when Helper(i) is var h && h != 0:
                    if (h == 4)
                    {
                        frame[RSP] = sp - (lastEax > 0 ? lastEax : Far);
                        frame.Remove(0);
                        return;
                    }
                    if (h == 5)
                    {
                        frame[RBX] = sp + 4;
                        frame[RBP] = sp - Far;
                        frame[RSP] = sp - Far - 0x20 - put;
                        frame.Remove(0);
                        return;
                    }
                    if (h == 3)
                    {
                        if (frame.TryGetValue(RBP, out var b2))
                            frame[RSP] = b2 + ptr;
                        frame.Remove(RBP);
                        return;
                    }
                    long top = sp + (h == 1 ? 4 : 0);
                    frame[RBP] = top;
                    frame[RSP] = top - (h == 1 ? 0x20 + put0 : 0x1C + put);
                    return;
                case Mnemonic.Call:
                    if (calls.TryGetValue((long)i.IP, out var c))
                        frame[RSP] = sp + c.pops;
                    frame.Remove(0);
                    frame.Remove(1);
                    frame.Remove(2);
                    if (x64)
                        for (int k = 8; k < 12; k++)
                            frame.Remove(k);
                    return;
            }
            foreach (var u in infos.GetInfo(i).GetUsedRegisters())
                if (u.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite && Num(u.Register) is var w && w >= 0 && w != RSP)
                    frame.Remove(w);
        }
        long lastEax; int known = -1;
        void Notes(in Instruction i, int n0, int n1, bool full)
        {
            if (i.Mnemonic == Mnemonic.Mov && n0 == 0 && i.Op1Kind.IsImm())
                lastEax = (long)i.Imm();
            if (i.MemoryIndex != Register.None && i.Mnemonic != Mnemonic.Lea && Num(i.MemoryBase) is var mb && frame.TryGetValue(mb, out var fb))
            {
                escaped.Add(fb + (x64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement64));
                known = mb;
            }
            else if (i.Mnemonic == Mnemonic.Lea && i.MemoryIndex != Register.None && frame.TryGetValue(Num(i.MemoryBase), out var fl))
            {
                escaped.Add(fl + (x64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement64));
                known = Num(i.MemoryBase);
            }
            else
                known = -1;
            void Out(int n)
            {
                if (n >= 0 && n != RSP && n != known && frame.TryGetValue(n, out var f))
                    escaped.Add(f);
            }
            if (Slot(i) is { } s && i.Mnemonic != Mnemonic.Lea && Enumerable.Range(0, i.OpCount) is var ops)
            {
                int size = Math.Max(1, i.MemorySize.GetSize());
                if (i.Mnemonic is Mnemonic.Call or Mnemonic.Push or Mnemonic.Pop)
                    size = ptr;
                direct[s] = Math.Max(direct.GetValueOrDefault(s), size);
                if (size > 16 || i.HasRepPrefix)
                    escaped.Add(s);
                if ((i.Mnemonic == Mnemonic.Mov && n1 >= 0 && Kept.Contains(n1) && fresh.Contains(n1) || i.Mnemonic is Mnemonic.Movaps or Mnemonic.Movups or Mnemonic.Movdqa && n1 >= XMM + 6 && fresh.Contains(n1)) && i.Op0Kind == OpKind.Memory)
                    saves.Add(s);
                if (i.Mnemonic == Mnemonic.Mov && n1 >= 0 && i.Op0Kind == OpKind.Memory)
                    Out(n1);
                return;
            }
            if (i.Mnemonic == Mnemonic.Push)
            {
                long at = frame.GetValueOrDefault(RSP) - ptr;
                direct[at] = Math.Max(direct.GetValueOrDefault(at), ptr);
                if (n0 >= 0)
                {
                    if (Kept.Contains(n0) && fresh.Contains(n0))
                        saves.Add(at);
                    else
                        Out(n0);
                }
                return;
            }
            if (i.Mnemonic is Mnemonic.Mov or Mnemonic.Lea or Mnemonic.Pop or Mnemonic.Leave && n0 >= 0 && (n1 >= 0 || i.Mnemonic != Mnemonic.Mov) && (i.Mnemonic != Mnemonic.Lea || Slot(i) != null) || i.Mnemonic is Mnemonic.Add or Mnemonic.Sub or Mnemonic.Inc or Mnemonic.Dec && n0 >= 0 && full && (i.OpCount == 1 || i.Op1Kind.IsImm()) || i.Mnemonic is Mnemonic.And && n0 == RSP || i.Mnemonic == Mnemonic.Sub && n0 == RSP)
                return;
            if (i.Mnemonic == Mnemonic.Xor && n1 is RSP or RBP)
                return; // the check against overruns
            foreach (var u in infos.GetInfo(i).GetUsedRegisters())
                if (u.Access is not (OpAccess.Write or OpAccess.CondWrite or OpAccess.NoMemAccess))
                    Out(Num(u.Register));
            if (i.Mnemonic == Mnemonic.Call)
                foreach (var n in x64 ? argRegs : new[] { 1, 2 })
                    Out(n);
            if (i.FlowControl is FlowControl.UnconditionalBranch && !Inside((long)i.NearBranchTarget))
                foreach (var n in argRegs)
                    Out(n);
            if (i.FlowControl == FlowControl.Return)
                Out(0);
        }
        HashSet<int> fresh = new(); bool Inside(long t) => index.ContainsKey(t); readonly Dictionary<long, int> index = new();

        bool Frames()
        {
            for (int i = 0; i < Flow.Blocks.Count; i++)
                index[Flow.Blocks[i].At] = i;
            if (!x64)
                Cleaned();
            for (int pass = 0; pass < 2; pass++)
            {
                enter.Clear();
                enter[0] = new()
                {
                    [RSP] = 0
                };
                var todo = new Queue<int>(new[] { 0 });
                var visits = new int[Flow.Blocks.Count];
                var next = Flow.Edges.ToLookup(e => e.From, e => e.To);
                var clean = new Dictionary<int, HashSet<int>> { [0] = new(Enumerable.Range(0, 16).Concat(Enumerable.Range(XMM, 16))) };
                while (todo.Count > 0)
                {
                    int b = todo.Dequeue();
                    if (visits[b]++ > 80)
                        return false;
                    frame = new(enter[b]);
                    fresh = new(clean[b]);
                    foreach (var i in Flow.Blocks[b].Lines)
                    {
                        Step(i, pass == 1);
                        if (i.Mnemonic is not (Mnemonic.Push or Mnemonic.Call))
                            foreach (var u in infos.GetInfo(i).GetUsedRegisters())
                                if (u.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite && Num(u.Register) is var w && w >= 0)
                                    fresh.Remove(w);
                    }
                    foreach (var t in next[b])
                    {
                        if (!enter.TryGetValue(t, out var was))
                        {
                            enter[t] = new(frame);
                            clean[t] = new(fresh);
                            todo.Enqueue(t);
                            continue;
                        }
                        bool less = clean[t].RemoveWhere(k => !fresh.Contains(k)) > 0;
                        foreach (var (k, v) in was.ToList())
                            if (k != RSP && (!frame.TryGetValue(k, out var w) || w != v))
                            {
                                was.Remove(k);
                                less = true;
                                if (pass == 1)
                                    escaped.Add(v);
                            }
                        if (pass == 1)
                            foreach (var (k, v) in frame)
                                if (!was.ContainsKey(k) && !(k == RBP || saves.Contains(v)))
                                    escaped.Add(v);
                        if (less)
                            todo.Enqueue(t);
                    }
                }
            }
            // two sizes that overlap without starting together can't be one variable
            var l = direct.OrderBy(d => d.Key).ToList();
            long end = long.MinValue, from = 0;
            var bad = new List<long>();
            foreach (var (c, size) in l)
            {
                if (c < end)
                {
                    bad.Add(c);
                    bad.Add(from);
                }
                if (c + size > end)
                {
                    end = c + size;
                    from = c;
                }
            }
            foreach (var c in bad)
                lone.Add(c);
            return true;
        }
        readonly HashSet<long> lone = new(); long[] outs; long[] savesAt;
        /// <summary>Whether a slot is only ever touched by name, so it can be a variable.</summary>
        bool Plain(long c)
        {
            if (lone.Contains(c))
                return false;
            if (saves.Contains(c))
                return true;
            outs ??= escaped.OrderBy(x => x).ToArray();
            savesAt ??= saves.OrderBy(x => x).ToArray();
            int k = Array.BinarySearch(outs, c);
            if (k >= 0)
                return false;
            k = ~k - 1;
            if (k < 0)
                return true;
            long e = outs[k];
            if (e < 0 && c >= 0)
                return true;
            int s = Array.BinarySearch(savesAt, e);
            s = s < 0 ? ~s : s;
            return s < savesAt.Length && savesAt[s] < c; // something kept for later lies between: the object ended before it
        }
        Va SlotVar(long c) => Raw(SLOT + (int)Math.Clamp(c, -Far * 8, Far), direct.GetValueOrDefault(c, ptr) is var n && n > 8 ? 16 : n > 4 ? 8 : n > 2 ? 4 : n);

        // ---- calls: what is given and who cleans up ----

        long Real(in Instruction i)
        {
            long t = i.Op0Kind == OpKind.Memory ? x64 && i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : !x64 && i.MemoryBase == Register.None && i.MemoryIndex == Register.None ? (long)i.MemoryDisplacement64 : 0 : i.IsCallNear || i.IsJmpShortOrNear || i.IsJccShortOrNear ? (long)i.NearBranchTarget : 0;
            if (i.Op0Kind != OpKind.Memory || t == 0)
                return t;
            return p.TryRead(t, ptr, out var b) ? x64 ? BitConverter.ToInt64(b) : BitConverter.ToUInt32(b) : 0;
        }
        /// <summary>What the called function takes: for one of Windows' own as its headers say, otherwise by reading it.</summary>
        Shape1 Callee(in Instruction i, int deep = 0)
        {
            if (deep == 0 && i.Op0Kind == OpKind.Register && Held(i) is { } held)
                return held;
            var told = i.Op0Kind == OpKind.Memory && i.MemoryIndex == Register.None && (x64 ? i.IsIPRelativeMemoryOperand : i.MemoryBase == Register.None) ? Header(x64 ? (long)i.IPRelativeMemoryAddress : (long)i.MemoryDisplacement64) : null;
            if (x64 && told != null)
                return told;
            var s = told != null && p.File_ != null ? null : Of(Real(i), deep);
            return s?.Known == true ? s : told ?? s;
        }
        /// <summary>For "call esi": the function of Windows that a register was given just before, or holds in the whole function when nothing else is ever put there.</summary>
        Shape1 Held(in Instruction call)
        {
            bool Into(in Instruction i) => i.OpCount > 0 && i.Op0Kind == OpKind.Register && i.Mnemonic is not (Mnemonic.Push or Mnemonic.Call or Mnemonic.Cmp or Mnemonic.Test) && Kept.Contains(Num(i.Op0Register));
            long Cell(in Instruction i) => i.Mnemonic == Mnemonic.Mov && i.Op1Kind == OpKind.Memory && i.MemoryIndex == Register.None ? x64 ? i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : 0 : i.MemoryBase == Register.None ? (long)i.MemoryDisplacement64 : 0 : 0;
            int reg = Num(call.Op0Register);
            long at = (long)call.IP;
            if (Flow.Blocks.LastOrDefault(b => b.At <= at && b.Lines.Any(l => (long)l.IP == at)) is { } here)
                for (int k = here.Lines.FindIndex(l => (long)l.IP == at) - 1; k >= 0; k--)
                    if (Into(here.Lines[k]) && Num(here.Lines[k].Op0Register) == reg)
                        return Cell(here.Lines[k]) is var c0 && c0 != 0 ? Header(c0) : null;
            if (holds == null)
            {
                holds = new();
                foreach (var b in Flow.Blocks)
                    foreach (var i in b.Lines)
                    {
                        if (!Into(i) || i.Mnemonic == Mnemonic.Pop)
                            continue;
                        int r = Num(i.Op0Register);
                        long cell = Cell(i);
                        holds[r] = holds.TryGetValue(r, out var was) && was != cell ? 0 : cell;
                    }
            }
            return holds.TryGetValue(reg, out var c) && c != 0 ? Header(c) : null;
        }
        Dictionary<int, long> holds;
        Shape1 Header(long cell) => a != null && a.Imports.TryGetValue((int)(cell - a.Base), out var n) ? PCEngine.Takes.Shape(n, x64) : null;
        public Shape1 Of(long t, int deep = 0)
        {
            if (t == 0)
                return new();
            if (shapes.TryGetValue(t, out var s) && s.Deep <= deep)
                return s;
            s = new Shape1();
            if (deep > 3)
            {
                s.Deep = deep;
                return s;
            }
            shapes[t] = s;
            Flow f;
            try
            {
                f = Flow.Of(p, a != null && t >= a.Base && t < a.Base + a.Module.Size ? a : null, t, 2500);
            }
            catch (BadAddress) { return s; }
            if (f == null || f.Blocks.Count == 0 || f.Start != t && f.Blocks.All(b => b.At != t))
                return s;
            // which registers are read before anything is written to them, on any way through
            int n = f.Blocks.Count;
            var use = new ulong[n];
            var kill = new ulong[n];
            var sp = new long?[n];
            sp[0] = 0;
            var next = f.Edges.ToLookup(e => e.From, e => e.To);
            int order = 0;
            var todo = new Queue<int>(new[] { 0 });
            ulong saved = 0;
            long bp = 0, big = 0;
            bool hasBp = false, hasBx = false;
            long bx = 0;
            s.Known = !f.Cut;
            var held = new Dictionary<int, long>[n];
            held[0] = new(); /* 64 bit: registers that point into the stack */
            while (todo.Count > 0 && order++ < n)
            {
                int b = todo.Dequeue();
                long d = sp[b].Value;
                int fp = 0;
                foreach (var i in f.Blocks[b].Lines)
                {
                    void Use(int r)
                    {
                        if (r >= 0 && r < 64 && (kill[b] >> r & 1) == 0)
                            use[b] |= 1UL << r;
                    }
                    void Kill(int r)
                    {
                        if (r >= 0 && r < 64)
                            kill[b] |= 1UL << r;
                    }
                    if (!x64)
                    {
                        int k = Num(i.MemoryBase);
                        if (i.Mnemonic != Mnemonic.Lea || true)
                            if ((k == RSP || k == RBP && hasBp || k == RBX && hasBx) && i.MemoryIndex == Register.None && Enumerable.Range(0, i.OpCount).Any(o => { var q = o; return i.GetOpKind(q) == OpKind.Memory; }))
                            {
                                long c = (k == RSP ? d : k == RBX ? bx : bp) + (int)i.MemoryDisplacement64;
                                if (c >= 4 && c < 256)
                                    s.Stack = Math.Max(s.Stack, (int)c / 4);
                            }
                    }
                    else
                    {
                        long? to = i.MemoryBase == Register.None || i.MemoryIndex != Register.None ? null : Num(i.MemoryBase) == RSP ? d + (long)i.MemoryDisplacement64 : held[b].TryGetValue(Num(i.MemoryBase), out var from) ? from + (long)i.MemoryDisplacement64 : null;
                        if (i.Mnemonic != Mnemonic.Lea && to is >= 0x28 and < 0x128 && Enumerable.Range(0, i.OpCount).Any(o => { var q = o; return i.GetOpKind(q) == OpKind.Memory; }))
                            s.Stack = Math.Max(s.Stack, (int)(to.Value - 0x20) / 8);
                        if (i.Mnemonic == Mnemonic.Mov && i.Op0Kind == OpKind.Register && i.Op1Kind == OpKind.Register && i.Op0Register.GetSize() == 8)
                            to = Num(i.Op1Register) == RSP ? d : held[b].TryGetValue(Num(i.Op1Register), out var same) ? same : null;
                        else if (i.Mnemonic != Mnemonic.Lea)
                            to = null;
                        if (to is { } known && Num(i.Op0Register) != RSP)
                            held[b][Num(i.Op0Register)] = known;
                        else if (held[b].Count > 0)
                        {
                            foreach (var u in infos.GetInfo(i).GetUsedRegisters())
                                if (u.Access is not (OpAccess.Read or OpAccess.CondRead))
                                    held[b].Remove(Num(u.Register));
                            if (i.IsCallNear || i.IsCallNearIndirect)
                                foreach (int r in new[] { 0, 1, 2, 8, 9, 10, 11 })
                                    held[b].Remove(r);
                        }
                    }
                    if (i.Mnemonic == Mnemonic.Push)
                    {
                        d -= ptr;
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Pop)
                    {
                        d += ptr;
                        if (i.Op0Kind == OpKind.Register)
                            Kill(Num(i.Op0Register));
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Mov && i.Op0Register is Register.EBP && i.Op1Register == Register.ESP)
                    {
                        bp = d;
                        hasBp = true;
                    }
                    if (!x64 && i.OpCount > 1 && i.Op0Register == Register.EBX && i.Op0Kind == OpKind.Register)
                    {
                        hasBx = i.Mnemonic == Mnemonic.Mov && i.Op1Register == Register.ESP;
                        bx = d;
                    }
                    if (i.Mnemonic == Mnemonic.Mov && i.Op0Register is Register.EAX or Register.RAX && i.Op1Kind.IsImm())
                        big = (long)i.Imm();
                    if (i.Mnemonic == Mnemonic.Sub && Num(i.Op0Register) == RSP && Num(i.Op1Register) == 0)
                    {
                        d -= big;
                        continue;
                    } /* room for a page or more, asked for in EAX */
                    if (i.Mnemonic == Mnemonic.And && Num(i.Op0Register) == RSP)
                    {
                        d -= Far;
                        continue;
                    }
                    if (i.Mnemonic is Mnemonic.Sub or Mnemonic.Add && Num(i.Op0Register) == RSP && i.Op1Kind.IsImm())
                    {
                        d += i.Mnemonic == Mnemonic.Add ? (long)i.Imm() : -(long)i.Imm();
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Leave)
                    {
                        d = bp + ptr;
                        continue;
                    }
                    if (Helper(i) is var h && h != 0)
                    {
                        if (h == 4)
                        {
                            d -= big;
                            Use(0);
                        }
                        else if (h == 5)
                        {
                            bx = d + 4;
                            hasBx = true;
                            d -= Far;
                            Kill(0);
                            Kill(3);
                            continue;
                        }
                        else if (h == 3)
                            d = bp + ptr;
                        else
                        {
                            bp = d + (h == 1 ? 4 : 0);
                            d = bp - Far;
                            hasBp = true;
                        }
                        Kill(0);
                        Kill(1);
                        Kill(2);
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Vzeroupper /* listed as reading them all */ || i.Mnemonic == Mnemonic.Mov && i.Op0Kind == OpKind.Register && i.Op1Kind == OpKind.Register && i.Op0Register == i.Op1Register || i.Mnemonic == Mnemonic.Lea && i.MemoryBase == i.Op0Register && i.MemoryIndex == Register.None && i.MemoryDisplacement64 == 0)
                        continue; /* padding */
                    if (i.Op0Kind == OpKind.Register && (i.Mnemonic == Mnemonic.Or && i.Op1Kind.IsImm() && (long)i.Imm() == -1 || i.Mnemonic == Mnemonic.And && i.Op1Kind.IsImm() && i.Imm() == 0 || i.Mnemonic == Mnemonic.Sbb && i.Op1Kind == OpKind.Register && i.Op1Register == i.Op0Register))
                    {
                        Kill(Num(i.Op0Register));
                        continue;
                    } /* set, whatever was there */
                    if (i.Mnemonic is Mnemonic.Syscall or Mnemonic.Sysenter)
                    {
                        s.Known = false;
                        s.Whole = s.Real = 0;
                        shapes[t] = s;
                        return s;
                    }
                    if (i.IsCallNear || i.IsCallNearIndirect || i.IsJmpShortOrNear && f.Blocks.All(q => q.At != (long)i.NearBranchTarget) || i.IsJmpNearIndirect && !next[b].Any())
                    {
                        foreach (var u in infos.GetInfo(i).GetUsedRegisters())
                            if (u.Access == OpAccess.Read && Num(u.Register) != RSP)
                                Use(Num(u.Register));
                        var c = Callee(i, deep + 1);
                        if (c.Deep > deep)
                            s.Deep = deep;
                        s.Sets |= c.Sets;
                        if (x64)
                            for (int k = 0; k < 4; k++)
                            {
                                if ((c.Whole >> k & 1) != 0)
                                    Use(argRegs[k]);
                                if ((c.Real >> k & 1) != 0)
                                    Use(XMM + k);
                            }
                        else
                        {
                            if ((c.Whole & 1) != 0)
                                Use(1);
                            if ((c.Whole & 2) != 0)
                                Use(2);
                            for (int k = 0; k < 40; k++)
                                if ((c.Odd >> k & 1) != 0)
                                    Use(k);
                            d += c.Pops;
                        }
                        if (i.IsJmpShortOrNear || i.IsJmpNearIndirect)
                        {
                            s.Pops = Math.Max(s.Pops, c.Pops);
                            s.Fpu |= c.Fpu;
                            s.Stack = Math.Max(s.Stack, c.Stack);
                        }
                        foreach (var k in new[] { 0, 1, 2, 8, 9, 10, 11 })
                            Kill(k);
                        for (int k = 0; k < 6; k++)
                            Kill(XMM + k);
                        fp = c.Fpu ? 1 : 0;
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Ret)
                    {
                        if (i.OpCount > 0)
                            s.Pops = Math.Max(s.Pops, i.Immediate16);
                        if (fp > 0)
                            s.Fpu = true;
                    }
                    var fi = i.GetFpuStackIncrementInfo();
                    if (fi.WritesTop)
                        fp = Math.Max(0, fp - fi.Increment);
                    var used = infos.GetInfo(i).GetUsedRegisters();
                    foreach (var u in used)
                        if (u.Access is OpAccess.Read or OpAccess.ReadWrite or OpAccess.CondRead or OpAccess.ReadCondWrite && Num(u.Register) is var r && r != RSP)
                        {
                            if (i.Mnemonic is Mnemonic.Movaps or Mnemonic.Movups or Mnemonic.Movdqa && r >= XMM + 6 && i.Op0Kind == OpKind.Memory || !x64 && r is 3 or 6 or 7 && i.Mnemonic == Mnemonic.Mov && i.Op1Kind == OpKind.Register)
                                continue; /* put away for later */
                            Use(r);
                        }
                    foreach (var u in used)
                        if (u.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite && Num(u.Register) is >= 0 and < 64 and var w)
                        {
                            if (u.Access is OpAccess.Write or OpAccess.ReadWrite)
                                Kill(w);
                            s.Sets |= 1UL << w;
                        }
                }
                foreach (var t2 in next[b])
                    if (sp[t2] == null)
                    {
                        sp[t2] = d;
                        held[t2] = new(held[b]);
                        todo.Enqueue(t2);
                    }
                if (order > n * 2)
                    break;
            }
            var live = new ulong[n];
            for (bool more = true; more;)
            {
                more = false;
                for (int b = n - 1; b >= 0; b--)
                {
                    ulong o = 0;
                    foreach (var t2 in next[b])
                        o |= live[t2];
                    o = use[b] | o & ~kill[b];
                    if (o != live[b])
                    {
                        live[b] = o;
                        more = true;
                    }
                }
            }
            if (x64)
                for (int k = 0; k < 4; k++)
                {
                    if ((live[0] >> argRegs[k] & 1) != 0)
                        s.Whole |= 1 << k;
                    if ((live[0] >> XMM + k & 1) != 0)
                        s.Real |= 1 << k;
                }
            else
            {
                if ((live[0] >> 1 & 1) != 0)
                    s.Whole |= 1;
                if ((live[0] >> 2 & 1) != 0)
                    s.Whole |= 2;
                if (s.Known)
                    s.Odd = live[0] & (0b11001001 | 0xFFUL << XMM);
            }
            _ = saved;
            return s;
        }

        /// <summary>32-bit code: how much each call takes off the stack.</summary>
        void Cleaned()
        {
            // which of the registers kept for the caller may already hold something of this function's own: pushing one that doesn't only keeps it
            void Owns(in Instruction i, ref int own)
            {
                int r = i.OpCount > 0 && i.Op0Kind == OpKind.Register ? Num(i.Op0Register) : -1;
                if (r < 0 || r > 15 || !Kept.Contains(r) || i.Mnemonic is Mnemonic.Push or Mnemonic.Cmp or Mnemonic.Test || i.Mnemonic == Mnemonic.Mov && i.Op1Kind == OpKind.Register && i.Op1Register == i.Op0Register)
                    return;
                own = i.Mnemonic == Mnemonic.Pop ? own & ~(1 << r) : own | 1 << r;
            }
            var owned = new int[Flow.Blocks.Count];
            var next = Flow.Edges.ToLookup(e => e.From, e => e.To);
            for (bool more = true; more;)
            {
                more = false;
                for (int k = 0; k < owned.Length; k++)
                {
                    int o = owned[k];
                    foreach (var i in Flow.Blocks[k].Lines)
                        Owns(i, ref o);
                    foreach (int t in next[k])
                        if ((owned[t] | o) != owned[t])
                        {
                            owned[t] |= o;
                            more = true;
                        }
                }
            }
            foreach (var b in Flow.Blocks)
            {
                int pushed = 0, own = owned[Flow.Blocks.IndexOf(b)];
                bool first = b.At == Start;
                var guessed = new List<(long at, int pops, int args)>();
                for (int k = 0; k < b.Lines.Count; k++)
                {
                    var i = b.Lines[k];
                    if (i.Mnemonic == Mnemonic.Push)
                    {
                        if (!(i.Op0Kind == OpKind.Register && Kept.Contains(Num(i.Op0Register)) && (first || (own >> Num(i.Op0Register) & 1) == 0)))
                            pushed += 4;
                        continue;
                    }
                    Owns(i, ref own);
                    if (Helper(i) != 0)
                    {
                        pushed = 0;
                        continue;
                    }
                    if (i.Mnemonic == Mnemonic.Pop)
                    {
                        pushed = Math.Max(0, pushed - 4);
                        continue;
                    }
                    if (i.Mnemonic != Mnemonic.Call)
                    {
                        if (i.Mnemonic == Mnemonic.Add && Num(i.Op0Register) == RSP)
                            pushed = Math.Max(0, pushed - (int)i.Imm());
                        continue;
                    }
                    first = false;
                    int after = 0;
                    for (int j = k + 1; j < Math.Min(b.Lines.Count, k + 8); j++)
                    {
                        var q = b.Lines[j];
                        if (q.Mnemonic is Mnemonic.Push or Mnemonic.Call or Mnemonic.Ret || q.Mnemonic == Mnemonic.Pop && !(q.Op0Register == Register.ECX && j - k - 1 == after / 4))
                            break;
                        if (q.Mnemonic == Mnemonic.Add && Num(q.Op0Register) == RSP && q.Op1Kind.IsImm())
                        {
                            after = (int)q.Imm();
                            break;
                        }
                        if (q.Mnemonic == Mnemonic.Pop)
                        {
                            after += 4;
                            continue;
                        }
                        if (after > 0)
                            break;
                    }
                    var s = Callee(i);
                    if (after > pushed)
                        for (int need = after - pushed; need > 0 && guessed.Count > 0;)
                        {
                            var g = guessed[^1];
                            guessed.RemoveAt(guessed.Count - 1);
                            if (g.pops > need)
                                break;
                            calls[g.at] = (0, g.args);
                            need -= g.pops;
                            if (need == 0)
                                after = pushed;
                        } // one clean-up for several calls: the ones before didn't take theirs away
                    int pops = s.Known ? s.Pops : after > 0 ? 0 : pushed, args = s.Known && s.Pops > 0 ? s.Pops / 4 : s.Known && s.Stack > 0 ? Math.Min(s.Stack, Math.Max(pushed, after) / 4) : s.Known ? 0 : (after > 0 ? after : pushed) / 4;
                    calls[(long)i.IP] = (pops, args);
                    if (!s.Known && pops > 0)
                        guessed.Add(((long)i.IP, pops, args));
                    pushed = Math.Max(0, pushed - pops);
                }
            }
        }

        // ---- instructions to steps ----

        Part part; long now; int fpu; bool chk, guard;
        void Put(Va v, Ex e)
        {
            if (v.Key < 16 && !writing && bytes.Count > 0)
                foreach (var q in new[] { 1, 2, 9 })
                    bytes.Remove((v.Key, q));
            part.L.Add(new Step1 { Kind = Step1.K.Set, V = v, E = e, At = now });
        }
        bool writing; void SetFlags(string how, params Ex[] e) => Put(Flags, Ex.Raw(O.Flags, 4, how, false, e));
        void Write(Register r, Ex e)
        {
            int n = Num(r);
            if (n < 0)
                return;
            int size = r.GetSize();
            if (n >= XMM)
            {
                Put(X(n), e.Size == 16 ? e : Ex.Mk(O.Zext, 16, e));
                return;
            }
            var v = G(n);
            if (n == RSP)
                return;
            e = Ex.Fit(e, size);
            bool high = r is Register.AH or Register.BH or Register.CH or Register.DH;
            if (size > 2 || !high)
                foreach (var q in new[] { 1, 2, 9 })
                    if (q != 9 || size > 1)
                        bytes.Remove((n, q));
            if (high)
                bytes.Remove((n, 2));
            if (size <= 2 && !e.IsNum)
            {
                var t = Temp(size);
                Put(t, e);
                e = Ex.Of(t);
                bytes[(n, high ? 9 : size)] = t;
            }
            if (r is Register.AH or Register.BH or Register.CH or Register.DH)
            {
                writing = true;
                Put(v, Ex.Mk(O.Or, ptr, Ex.Mk(O.And, ptr, Ex.Of(v), Ex.Num(~0xFF00L, ptr)), Ex.Mk(O.Shl, ptr, Ex.Mk(O.Zext, ptr, e), Ex.Num(8, 1))));
                writing = false;
                return;
            }
            writing = true;
            Put(v, size == ptr ? e : size == 4 ? Ex.Mk(O.Zext, ptr, e) : Ex.Mk(O.Ins, ptr, Ex.Of(v), e));
            writing = false;
        }
        Ex Where(in Instruction i)
        {
            if (Slot(i) is { } s)
                return Ex.Frame(s, ptr);
            if (i.IsIPRelativeMemoryOperand)
                return Ex.Num((long)i.IPRelativeMemoryAddress, ptr);
            Ex e = Ex.Num(x64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement64, ptr);
            if (i.MemoryIndex != Register.None && Num(i.MemoryIndex) >= 0)
                e = Ex.Mk(O.Add, ptr, Ex.Mk(O.Mul, ptr, Ex.Fit(Reg(i.MemoryIndex), ptr), Ex.Num(i.MemoryIndexScale, ptr)), e);
            if (i.MemoryBase != Register.None && Num(i.MemoryBase) >= 0)
                e = Ex.Mk(O.Add, ptr, Ex.Fit(Reg(i.MemoryBase), ptr), e);
            return i.SegmentPrefix is Register.FS or Register.GS ? Ex.Raw(O.Asm, ptr, i.SegmentPrefix.ToString().ToLowerInvariant(), false, e) : e;
        }
        Ex Mem(Ex at, int size, bool real = false)
        {
            if (at.Is(O.Frame) && Plain(at.Slot))
            {
                var v = SlotVar(at.Slot);
                return Ex.Fit(Ex.Of(v), size);
            }
            return Ex.Load(at, size, real);
        }
        void Keep(Ex at, Ex e)
        {
            if (at.Is(O.Frame) && Plain(at.Slot))
            {
                var v = SlotVar(at.Slot);
                Put(v, e.Size == v.Size ? e : e.Size > v.Size ? Ex.Low(e, v.Size) : Ex.Mk(O.Ins, v.Size, Ex.Of(v), e));
                return;
            }
            part.L.Add(new Step1 { Kind = Step1.K.Store, At_ = at, E = e, Size = e.Size, At = now });
        }
        Ex Get(in Instruction i, int k, int size = 0, bool real = false)
        {
            switch (i.GetOpKind(k))
            {
                case OpKind.Register:
                    {
                        var r = Reg(i.GetOpRegister(k));
                        return size > 0 && r.Size != size ? Ex.Fit(r, size) : r;
                    }
                case OpKind.Memory:
                    return Mem(Where(i), size > 0 ? size : Math.Max(1, i.MemorySize.GetSize()), real);
            }
            if (i.GetOpKind(k).IsImm())
                return Ex.Num((long)i.GetImmediate(k), size > 0 ? size : ptr);
            return Ex.Undef(size > 0 ? size : ptr);
        }
        void Give(in Instruction i, int k, Ex e)
        {
            if (i.GetOpKind(k) == OpKind.Register)
                Write(i.GetOpRegister(k), e);
            else if (i.GetOpKind(k) == OpKind.Memory)
                Keep(Where(i), e);
        }
        static int Width(in Instruction i, int k) => i.GetOpKind(k) == OpKind.Register ? i.GetOpRegister(k).GetSize() : Math.Max(1, i.MemorySize.GetSize());

        Cc? Test(in Instruction i) => i.ConditionCode == ConditionCode.None ? null : i.ConditionCode switch { ConditionCode.o => Cc.O, ConditionCode.no => Cc.NO, ConditionCode.b => Cc.B, ConditionCode.ae => Cc.AE, ConditionCode.e => Cc.E, ConditionCode.ne => Cc.NE, ConditionCode.be => Cc.BE, ConditionCode.a => Cc.A, ConditionCode.s => Cc.S, ConditionCode.ns => Cc.NS, ConditionCode.p => Cc.P, ConditionCode.np => Cc.NP, ConditionCode.l => Cc.L, ConditionCode.ge => Cc.GE, ConditionCode.le => Cc.LE, _ => Cc.G };
        Ex If(Cc c) => Ex.Mk(O.Cond, 1, false, (UInt128)(int)c, new[] { Ex.Of(Flags) });
        readonly Dictionary<long, Va> picks = new(); internal Va Temp(int size) => new() { Key = temps++, Size = size }; readonly HashSet<int> given = new(); readonly Dictionary<(int, int), Va> bytes = new();

        static Ex Pair(Ex hi, Ex lo) => Ex.Mk(O.Or, 8, Ex.Mk(O.Shl, 8, Ex.Mk(O.Zext, 8, hi), Ex.Num(32, 1)), Ex.Mk(O.Zext, 8, lo));
        /// <summary>32-bit programs count with 64 bits through small helpers of their compiler: said as the operation it is.</summary>
        bool Big64(in Instruction i)
        {
            if (!i.IsCallNear || a?.Name((long)i.NearBranchTarget)?.TrimStart('_') is not ("aullshr" or "allshr" or "allshl" or "allmul" or "alldiv" or "aulldiv" or "allrem" or "aullrem" or "alldvrm" or "aulldvrm") || a.Name((long)i.NearBranchTarget).TrimStart('_') is not { } name)
                return false;
            Ex o;
            if (name.Contains("sh"))
            {
                var v = Pair(Ex.Of(G(2)), Ex.Of(G(0)));
                var n = Ex.Low(Ex.Of(G(1)), 1);
                var op = name == "allshl" ? O.Shl : name == "allshr" ? O.Sar : O.Shr;
                o = Ex.Mk(O.Sel, 8, Ex.Mk(O.ULt, 1, n, Ex.Num(64, 1)), Ex.Mk(op, 8, v, n), op == O.Sar ? Ex.Mk(O.Sar, 8, v, Ex.Num(63, 1)) : Ex.Num(0, 8));
            }
            else
            {
                long sp = frame.GetValueOrDefault(RSP);
                Ex Half(int k) => Mem(Ex.Frame(sp + 4 * k, 4), 4);
                o = Ex.Mk(name switch
                {
                    "allmul" => O.Mul,
                    "alldiv" => O.Div,
                    "aulldiv" => O.UDiv,
                    "allrem" => O.Mod,
                    "aullrem" => O.UMod,
                    "alldvrm" => O.Div,
                    _ => O.UDiv
                }, 8, Pair(Half(1), Half(0)), Pair(Half(3), Half(2)));
            }
            var whole = Temp(8);
            Put(whole, o);
            Put(Flags, Ex.Undef(4));
            if (name.EndsWith("dvrm"))
            {
                var rest = Temp(8);
                Put(rest, Ex.Mk(o.Is(O.Div) ? O.Mod : O.UMod, 8, o.A[0], o.A[1]));
                Write(Register.ECX, Ex.Low(Ex.Of(rest), 4));
                Write(Register.EBX, Ex.Low(Ex.Mk(O.Shr, 8, Ex.Of(rest), Ex.Num(32, 1)), 4));
            }
            else if (!name.Contains("sh"))
                Write(Register.ECX, Ex.Undef(4));
            Write(Register.EAX, Ex.Low(Ex.Of(whole), 4));
            Write(Register.EDX, Ex.Low(Ex.Mk(O.Shr, 8, Ex.Of(whole), Ex.Num(32, 1)), 4));
            return true;
        }
        void Call(in Instruction i, bool tail)
        {
            long t = Real(i);
            Shape1 known = null;
            Ex to;
            if (i.Op0Kind == OpKind.Register)
            {
                to = Reg(i.Op0Register);
                int key = Num(i.Op0Register);
                if (x64 && part.L.FindLast(q => q.V?.Key == key) is { } set && (set.E.IsNum || set.E.Is(O.Load) && set.E.A[0].IsNum))
                {
                    to = set.E;
                    if (to.IsNum)
                        t = (long)(ulong)to.N;
                    else
                        known = Header((long)(ulong)to.A[0].N);
                }
            }
            else if (i.Op0Kind == OpKind.Memory)
            {
                var at = Where(i);
                to = Mem(at, ptr);
                if (at.IsNum && Through((long)(ulong)at.N) is var goal and not 0)
                {
                    t = goal;
                    to = Ex.Num(goal, ptr);
                }
            }
            else
                to = Ex.Num(t, ptr);
            var s = known ?? (i.Op0Kind == OpKind.Register && Held(i) is { } held ? held : i.Op0Kind == OpKind.Memory && t == Real(i) ? Callee(i) : Of(t));
            var args = new List<Ex> { to };
            long sp = frame.GetValueOrDefault(RSP);
            if (tail)
                sp += ptr;
            if (x64 && to.IsNum && Sign(t) is { } told)
                for (int k = 0; k < told.Count; k++)
                    args.Add(k >= 4 ? Mem(Ex.Frame(sp + 0x20 + 8 * (k - 4), 8), told[k].size) : told[k].real ? Ex.Low(Ex.Of(X(XMM + k)), told[k].size) : Ex.Low(Reg(Regs[k]), told[k].size));
            else if (x64)
            {
                int whole = s.Whole, real = s.Real, count;
                if (s.Known)
                    count = s.Stack > 0 ? 4 : 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)(whole | real));
                else
                {
                    count = 0;
                    while (count < 4 && (given.Contains(argRegs[count]) || given.Contains(XMM + count) || count == 0 && !given.Contains(-1)))
                    {
                        if (given.Contains(XMM + count) && !given.Contains(argRegs[count]))
                            real |= 1 << count;
                        count++;
                    }
                }
                for (int k = 0; k < count; k++)
                    args.Add((real >> k & 1) != 0 && (whole >> k & 1) == 0 ? Ex.Low(Ex.Of(X(XMM + k)), 8) : Reg(Regs[k]));
                for (int k = 0; k < Math.Min(s.Stack, 16) - 0 && k < 16; k++)
                    args.Add(Mem(Ex.Frame(sp + 0x20 + 8 * k, 8), 8));
            }
            else if (Fast && to.IsNum && Sign(t) is { } told32)
            {
                int whole = 0, laid = told32.Count - told32.Where(a => !a.real && whole++ < 2).Count(), at32 = 0;
                whole = 0;
                foreach (var (size, real) in told32)
                    if (!real && whole < 2)
                        args.Add(Ex.Low(Reg(whole++ == 0 ? Register.ECX : Register.EDX), Math.Min(size, 4)));
                    else
                        args.Add(Mem(Ex.Frame(sp + 4 * (laid - 1 - at32++), 4), 4));
            }
            else
            {
                if (!s.Known ? given.Contains(1) : (s.Whole & 1) != 0)
                    args.Add(Reg(Register.ECX));
                if (s.Known && (s.Whole & 2) != 0)
                    args.Add(Reg(Register.EDX));
                int n = tail ? s.Stack : calls.GetValueOrDefault((long)i.IP).args;
                for (int k = 0; k < n; k++)
                    args.Add(Mem(Ex.Frame(sp + 4 * k, 4), 4));
                if (to.IsNum)
                    for (int k = 0; k < XMM + 8; k++)
                        if ((s.Odd >> k & 1) != 0)
                            args.Add(k >= XMM ? Ex.Low(Ex.Of(X(k)), 8) : Reg(Register.EAX + k));
            }
            var c = new Ex { Op = O.Call, A = args.ToArray(), Size = 16, At = now };
            var r = Temp(16);
            // checks the compiler adds against overruns, and the one that touches the stack, say nothing about the function
            Put(r, c);
            if (tail)
            {
                part.End = new Step1 { Kind = Step1.K.Return, E = Ex.Of(r), At = now };
                return;
            }
            bytes.Clear();
            bool code = s.Known && to.IsNum && known == null;
            Ex Lost(Ex had) => code && had.Any(q => q.Is(O.Var) && q.V.Key < 64 && (s.Sets >> q.V.Key & 1) != 0) || !code && !had.Is(O.Low) ? Ex.Undef(had.Size) : Ex.Raw(O.Undef, had.Size, null, false, had); /* gone, unless the code goes on using it: see Survivors */
            foreach (var k in x64 ? new[] { 1, 2, 8, 9, 10, 11 } : new[] { 1, 2 })
                Put(G(k), Lost(!x64 && k == 2 && (!code || (s.Sets >> 2 & 1) != 0) ? Ex.Low(Ex.Mk(O.Shr, 16, Ex.Of(r), Ex.Num(32, 1)), 4) : frame.TryGetValue(k, out var place) ? Ex.Frame(place, ptr) : Ex.Of(G(k))));
            for (int k = 0; k < (x64 ? 6 : 8); k++)
                if (k > 0 || !x64)
                    Put(X(XMM + k), Lost(Ex.Of(X(XMM + k))));
            Put(Flags, Ex.Undef(4));
            Put(G(0), Ex.Low(Ex.Of(r), ptr));
            if (x64 || code && !s.Fpu && (s.Sets >> XMM & 1) != 0)
                Put(X(XMM), Ex.Of(r));
            given.Clear();
            given.Add(-1);
        }
        static readonly Register[] Regs = { Register.RCX, Register.RDX, Register.R8, Register.R9 };

        Ex St(int k) => Ex.Of(Fpu(fpu - 1 - k)); void PushF(Ex e)
        {
            fpu++;
            Put(Fpu(fpu - 1), Ex.Fit(e, 8));
        }
        static Ex D(Ex e) => e.Size == 8 ? e : Ex.Mk(O.F2F, 8, e);

        /* the lower half of a number of 64 bits that a 32-bit program works on in two steps */
        (Ex x, Ex y)? half; Ex Hold(Ex e)
        {
            if (e.IsNum)
                return e;
            var t = Temp(e.Size);
            Put(t, e);
            return Ex.Of(t);
        }
        void Lift(Instruction i, Instruction next, Flow.Block b)
        {
            now = (long)i.IP;
            if (Flow.Chosen.TryGetValue(now, out var ch))
            {
                var t = Temp(4);
                Put(t, Ex.Fit(Reg(ch.reg), 4));
                picks[ch.jump] = t;
            }
            int w = i.OpCount > 0 && i.Op0Kind is OpKind.Register or OpKind.Memory ? Width(i, 0) : ptr;
            var m = i.Mnemonic;
            Ex x, y;
            if (i.HasRepPrefix || i.HasRepnePrefix)
                if (m is Mnemonic.Movsb or Mnemonic.Movsd or Mnemonic.Movsw or Mnemonic.Movsq or Mnemonic.Stosb or Mnemonic.Stosd or Mnemonic.Stosw or Mnemonic.Stosq)
                {
                    int unit = m is Mnemonic.Movsb or Mnemonic.Stosb ? 1 : m is Mnemonic.Movsw or Mnemonic.Stosw ? 2 : m is Mnemonic.Movsd or Mnemonic.Stosd ? 4 : 8;
                    bool copy = m is Mnemonic.Movsb or Mnemonic.Movsd or Mnemonic.Movsw or Mnemonic.Movsq;
                    Ex di = Reg(x64 ? Register.RDI : Register.EDI), si = Reg(x64 ? Register.RSI : Register.ESI), n = Ex.Mk(O.Mul, ptr, Reg(x64 ? Register.RCX : Register.ECX), Ex.Num(unit, ptr));
                    part.L.Add(new Step1 { Kind = Step1.K.Do, E = Ex.Raw(O.Asm, ptr, copy ? "memcpy" : unit == 1 ? "memset" : "memset" + unit * 8, true, di, copy ? si : Ex.Low(Ex.Of(G(0)), unit), n), At = now });
                    if (copy)
                        Put(G(6), Ex.Mk(O.Add, ptr, si, n));
                    Put(G(7), Ex.Mk(O.Add, ptr, di, n));
                    Put(G(1), Ex.Num(0, ptr));
                    return;
                }
            if (i.HasLockPrefix && m == Mnemonic.Or && i.Op1Kind is OpKind.Immediate8 or OpKind.Immediate8to32 or OpKind.Immediate32 && i.GetImmediate(1) == 0)
                return;
            if ((i.HasLockPrefix || m is Mnemonic.Xadd or Mnemonic.Cmpxchg or Mnemonic.Xchg) && i.Op0Kind == OpKind.Memory && w <= 8 && Atomic(i, m, w))
                return;
            if (m is Mnemonic.Cmpxchg16b && x64)
            {
                Ex Two(int hi, int lo) => Ex.Mk(O.Or, 16, Ex.Mk(O.Shl, 16, Ex.Mk(O.Zext, 16, Ex.Of(G(hi))), Ex.Num(64, 1)), Ex.Mk(O.Zext, 16, Ex.Of(G(lo))));
                var t = Temp(16);
                var want = Two(2, 0);
                Put(t, Ex.Raw(O.Asm, 16, "atomic_compare_exchange", true, Where(i), want, Two(1, 3)));
                SetFlags("cmp", want, Ex.Of(t));
                Write(Register.RAX, Ex.Low(Ex.Of(t), 8));
                Write(Register.RDX, Ex.Low(Ex.Mk(O.Shr, 16, Ex.Of(t), Ex.Num(64, 1)), 8));
                return;
            }
            if (m is Mnemonic.Xadd or Mnemonic.Cmpxchg)
            {
                Other(i);
                return;
            }
            switch (m)
            {
                case Mnemonic.Mov when !x64 && i.Op0Kind == OpKind.Memory && i.SegmentPrefix == Register.FS && i.MemoryBase == Register.None && i.MemoryIndex == Register.None && i.MemoryDisplacement64 == 0:
                    return; /* the chain of exception handlers */
                case Mnemonic.Vzeroupper:
                case Mnemonic.Vzeroall:
                case Mnemonic.Nop:
                case Mnemonic.Endbr64:
                case Mnemonic.Endbr32:
                case Mnemonic.Wait:
                case Mnemonic.Prefetchnta:
                case Mnemonic.Prefetcht0:
                case Mnemonic.Prefetchw:
                case Mnemonic.Fnclex:
                    return;
                case Mnemonic.Push:
                    {
                        x = Get(i, 0, ptr);
                        long at = frame.GetValueOrDefault(RSP) - ptr;
                        Keep(Ex.Frame(at, ptr), x);
                        return;
                    }
                case Mnemonic.Pop:
                    {
                        x = Mem(Ex.Frame(frame.GetValueOrDefault(RSP), ptr), ptr);
                        Give(i, 0, x);
                        return;
                    }
                case Mnemonic.Leave:
                    if (frame.TryGetValue(RBP, out var bp))
                        Put(G(RBP), Mem(Ex.Frame(bp, ptr), ptr));
                    return;
                case Mnemonic.Mov:
                    Give(i, 0, Get(i, 1, w));
                    return;
                case Mnemonic.Movzx:
                    Give(i, 0, Ex.Mk(O.Zext, w, Get(i, 1)));
                    return;
                case Mnemonic.Movsx:
                case Mnemonic.Movsxd:
                    Give(i, 0, Ex.Fit(Get(i, 1), w, true));
                    return;
                case Mnemonic.Lea:
                    Give(i, 0, Ex.Fit(Where(i), w));
                    return;
                case Mnemonic.Xchg:
                    if (i.Op0Kind == OpKind.Memory)
                    {
                        Other(i);
                        return;
                    }
                    x = Get(i, 0);
                    y = Get(i, 1);
                    {
                        var t = Temp(w);
                        Put(t, x);
                        Give(i, 0, y);
                        Give(i, 1, Ex.Of(t));
                    }
                    return;
                case Mnemonic.Add:
                case Mnemonic.Sub:
                case Mnemonic.And:
                case Mnemonic.Or:
                case Mnemonic.Xor:
                case Mnemonic.Cmp:
                case Mnemonic.Test:
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, w);
                        if (Num(i.Op0Register) == RSP && i.Op0Kind == OpKind.Register && m is not (Mnemonic.Cmp or Mnemonic.Test))
                            return;
                        bool same = i.Op0Kind == OpKind.Register && i.Op1Kind == OpKind.Register && i.Op0Register == i.Op1Register;
                        if (x.Is(O.Frame) && m is Mnemonic.Add or Mnemonic.Sub && y.IsNum)
                        {
                            Write(i.Op0Register, Ex.Mk(m == Mnemonic.Add ? O.Add : O.Sub, w, x, y));
                            return;
                        }
                        void Half()
                        {
                            half = null;
                            if (x64 || w != 4)
                                return;
                            int at = b.Lines.FindIndex(l => (long)l.IP == now);
                            for (int k = at + 1; k < Math.Min(b.Lines.Count, at + 7); k++)
                            {
                                if (b.Lines[k].Mnemonic is Mnemonic.Adc or Mnemonic.Sbb)
                                {
                                    half = (Hold(x), Hold(y));
                                    return;
                                }
                                if (b.Lines[k].RflagsWritten != 0)
                                    return;
                            }
                        }
                        if (m == Mnemonic.Cmp)
                        {
                            Half();
                            SetFlags("cmp", x, y);
                            return;
                        }
                        if (m == Mnemonic.Test)
                        {
                            if (y.IsNum && x.Is(O.Low) && x.A[0].Is(O.Shr))
                            {
                            }
                            SetFlags("logic", same ? x : Ex.Mk(O.And, w, x, y));
                            return;
                        }
                        if (m is Mnemonic.Xor or Mnemonic.Sub && same)
                        {
                            Give(i, 0, Ex.Num(0, w));
                            SetFlags("logic", Ex.Num(0, w));
                            return;
                        }
                        // the flags are worked out from what the operands were, so they come first
                        if (m is Mnemonic.Add or Mnemonic.Sub)
                            Half();
                        bool plain = m is Mnemonic.Sub or Mnemonic.Add && Test(next) is Cc.E or Cc.NE or Cc.S or Cc.NS;
                        if (plain)
                        {
                            Give(i, 0, Ex.Mk(m == Mnemonic.Sub ? O.Sub : O.Add, w, x, y));
                            SetFlags("result", Get(i, 0));
                            return;
                        }
                        if (m == Mnemonic.Sub)
                            SetFlags("cmp", x, y);
                        else if (m == Mnemonic.Add)
                            SetFlags("add", x, y);
                        Give(i, 0, Ex.Mk(m switch
                        {
                            Mnemonic.Add => O.Add,
                            Mnemonic.Sub => O.Sub,
                            Mnemonic.And => O.And,
                            Mnemonic.Or => O.Or,
                            _ => O.Xor
                        }, w, x, y));
                        if (m is not (Mnemonic.Sub or Mnemonic.Add))
                            SetFlags("logic", Get(i, 0));
                        return;
                    }
                case Mnemonic.Inc:
                    x = Get(i, 0);
                    Give(i, 0, Ex.Mk(O.Add, w, x, Ex.Num(1, w)));
                    SetFlags("result", Get(i, 0));
                    return;
                case Mnemonic.Dec:
                    x = Get(i, 0);
                    Give(i, 0, Ex.Mk(O.Sub, w, x, Ex.Num(1, w)));
                    SetFlags("dec", Ex.Mk(O.Add, w, Get(i, 0), Ex.Num(1, w)), Ex.Num(1, w));
                    return;
                case Mnemonic.Lahf:
                    Write(Register.AH, Ex.Raw(O.Asm, 1, "flagbits", false, Ex.Of(Flags)));
                    return;
                case Mnemonic.Sahf:
                    Put(Flags, Ex.Of(Fsw));
                    return;
                case Mnemonic.Fnstsw when i.Op0Kind == OpKind.Register:
                    Write(Register.AH, Ex.Raw(O.Asm, 1, "flagbits", false, Ex.Of(Fsw)));
                    return;
                case Mnemonic.Neg:
                    x = Get(i, 0);
                    SetFlags("cmp", Ex.Num(0, w), x);
                    Give(i, 0, Ex.Mk(O.Neg, w, x));
                    return;
                case Mnemonic.Not:
                    Give(i, 0, Ex.Mk(O.Not, w, Get(i, 0)));
                    return;
                case Mnemonic.Adc:
                case Mnemonic.Sbb:
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, w);
                        var c = Ex.Mk(O.Zext, w, If(Cc.B));
                        if (m == Mnemonic.Sbb && i.Op0Kind == OpKind.Register && i.Op1Kind == OpKind.Register && i.Op0Register == i.Op1Register)
                        {
                            Give(i, 0, Ex.Mk(O.Neg, w, c));
                            return;
                        }
                        var sum = Hold(Ex.Mk(m == Mnemonic.Adc ? O.Add : O.Sub, w, Ex.Mk(m == Mnemonic.Adc ? O.Add : O.Sub, w, x, y), c));
                        if (half is { } lo && !x64 && w == 4)
                        {
                            Ex Both(Ex h, Ex l) => Ex.Mk(O.Or, 8, Ex.Mk(O.Shl, 8, Ex.Mk(O.Zext, 8, h), Ex.Num(32, 1)), Ex.Mk(O.Zext, 8, l));
                            SetFlags("wide", Both(x, lo.x), Both(y, lo.y), sum, Ex.Num(m == Mnemonic.Adc ? 1 : 0, 1));
                        }
                        else
                            SetFlags("result", sum);
                        half = null;
                        Give(i, 0, sum);
                        return;
                    }
                case Mnemonic.Shl:
                case Mnemonic.Shr:
                case Mnemonic.Sar:
                case Mnemonic.Rol:
                case Mnemonic.Ror:
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, 1);
                        int mask = w == 8 ? 63 : 31;
                        y = y.IsNum ? Ex.Num(y.I & mask, 1) : Ex.Mk(O.And, 1, y, Ex.Num(mask, 1));
                        if (y.IsNum && y.N == 0)
                            return;
                        Give(i, 0, Ex.Mk(m switch
                        {
                            Mnemonic.Shl => O.Shl,
                            Mnemonic.Shr => O.Shr,
                            Mnemonic.Sar => O.Sar,
                            Mnemonic.Rol => O.Rol,
                            _ => O.Ror
                        }, w, x, y));
                        if (m is Mnemonic.Rol or Mnemonic.Ror)
                            Put(Flags, Ex.Undef(4));
                        else if (y.IsNum)
                            SetFlags("result", Get(i, 0));
                        else
                            Put(Flags, Ex.Undef(4));
                        return;
                    }
                case Mnemonic.Shld:
                case Mnemonic.Shrd:
                    if (i.GetOpKind(2).IsImm())
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, w);
                        int c = (int)i.GetImmediate(2) & (w == 8 ? 63 : 31);
                        var hi = m == Mnemonic.Shld ? Ex.Mk(O.Shl, w, x, Ex.Num(c, 1)) : Ex.Mk(O.Shr, w, x, Ex.Num(c, 1));
                        var lo = m == Mnemonic.Shld ? Ex.Mk(O.Shr, w, y, Ex.Num(w * 8 - c, 1)) : Ex.Mk(O.Shl, w, y, Ex.Num(w * 8 - c, 1));
                        Give(i, 0, Ex.Mk(O.Or, w, hi, lo));
                        Put(Flags, Ex.Undef(4));
                        return;
                    }
                    if (w == 4)
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, w);
                        bool up = m == Mnemonic.Shld;
                        var n = Ex.Mk(O.And, 1, Get(i, 2, 1), Ex.Num(31, 1));
                        Give(i, 0, up ? Ex.Low(Ex.Mk(O.Shr, 8, Ex.Mk(O.Shl, 8, Pair(x, y), n), Ex.Num(32, 1)), 4) : Ex.Low(Ex.Mk(O.Shr, 8, Pair(y, x), n), 4));
                        Put(Flags, Ex.Undef(4));
                        return;
                    }
                    break;
                case Mnemonic.Imul when i.OpCount >= 2:
                    x = i.OpCount == 3 ? Get(i, 1, w) : Get(i, 0);
                    y = i.OpCount == 3 ? Get(i, 2, w) : Get(i, 1, w);
                    SetFlags("smul", x, y);
                    Give(i, 0, Ex.Mk(O.Mul, w, x, y));
                    return;
                case Mnemonic.Mul or Mnemonic.Imul when w >= 4:
                    {
                        x = Get(i, 0);
                        var ax = Ex.Low(Ex.Of(G(0)), w);
                        var hi = Temp(w);
                        Put(hi, Ex.Mk(m == Mnemonic.Mul ? O.UMulHi : O.MulHi, w, ax, x));
                        SetFlags(m == Mnemonic.Mul ? "umul" : "smul", ax, x);
                        Write(w == 8 ? Register.RAX : Register.EAX, Ex.Mk(O.Mul, w, ax, x));
                        Write(w == 8 ? Register.RDX : Register.EDX, Ex.Of(hi));
                        return;
                    }
                case Mnemonic.Div or Mnemonic.Idiv when w >= 4:
                    {
                        x = Get(i, 0);
                        bool s = m == Mnemonic.Idiv;
                        Ex hi = Ex.Low(Ex.Of(G(2)), w), lo = Ex.Low(Ex.Of(G(0)), w);
                        Va q = Temp(w), r = Temp(w);
                        Put(q, Ex.Mk(s ? O.IDiv : O.UDiv2, w, hi, lo, x));
                        Put(r, Ex.Mk(s ? O.IMod : O.UMod2, w, hi, lo, x));
                        Write(w == 8 ? Register.RAX : Register.EAX, Ex.Of(q));
                        Write(w == 8 ? Register.RDX : Register.EDX, Ex.Of(r));
                        Put(Flags, Ex.Undef(4));
                        return;
                    }
                case Mnemonic.Cdq:
                    Write(Register.EDX, Ex.Mk(O.Sar, 4, Ex.Low(Ex.Of(G(0)), 4), Ex.Num(31, 1)));
                    return;
                case Mnemonic.Cqo:
                    Write(Register.RDX, Ex.Mk(O.Sar, 8, Ex.Of(G(0)), Ex.Num(63, 1)));
                    return;
                case Mnemonic.Cwde:
                    Write(Register.EAX, Ex.Mk(O.Sext, 4, Ex.Low(Ex.Of(G(0)), 2)));
                    return;
                case Mnemonic.Cdqe:
                    Write(Register.RAX, Ex.Mk(O.Sext, 8, Ex.Low(Ex.Of(G(0)), 4)));
                    return;
                case Mnemonic.Bts or Mnemonic.Btr or Mnemonic.Btc when i.Op0Kind == OpKind.Register || i.Op1Kind.IsImm():
                    {
                        x = Get(i, 0);
                        y = Get(i, 1, 1);
                        y = y.IsNum ? Ex.Num(y.I & w * 8 - 1, 1) : Ex.Mk(O.And, 1, y, Ex.Num(w * 8 - 1, 1));
                        var bit = y.IsNum ? Ex.Num(UInt128.One << (int)y.I, w) : Ex.Mk(O.Shl, w, Ex.Num(1, w), y);
                        var old = Temp(w);
                        Put(old, x);
                        x = Ex.Of(old);
                        Give(i, 0, m == Mnemonic.Btr ? Ex.Mk(O.And, w, x, bit.IsNum ? Ex.Num(~bit.N, w) : Ex.Mk(O.Not, w, bit)) : Ex.Mk(m == Mnemonic.Bts ? O.Or : O.Xor, w, x, bit));
                        SetFlags("bit", Ex.Mk(O.And, w, x, bit));
                        return;
                    }
                case Mnemonic.Bt when i.Op0Kind == OpKind.Register:
                    x = Get(i, 0);
                    y = Get(i, 1, 1);
                    y = y.IsNum ? Ex.Num(y.I & w * 8 - 1, 1) : Ex.Mk(O.And, 1, y, Ex.Num(w * 8 - 1, 1));
                    SetFlags("bit", y.IsNum ? Ex.Mk(O.And, w, x, Ex.Num(UInt128.One << (int)y.I, w)) : Ex.Mk(O.And, w, Ex.Mk(O.Shr, w, x, y), Ex.Num(1, w)));
                    return;
                case Mnemonic.Call:
                    if (chk)
                    {
                        chk = false;
                        return;
                    }
                    if (guard || Helper(i) != 0 || !x64 && Big64(i))
                        return;
                    Call(i, false);
                    if (!x64 && Returns(b, now))
                        PushF(Ex.Low(part.L.Last(q => q.E?.Op == O.Call).V is var rv ? Ex.Of(rv) : null, 8));
                    return;
                case Mnemonic.Ret:
                    part.End = new Step1 { Kind = Step1.K.Return, At = now, E = fpu > 0 && !x64 ? St(0) : null };
                    return;
                case Mnemonic.Int3:
                case Mnemonic.Ud2:
                case Mnemonic.Hlt:
                    return;
                case Mnemonic.Int:
                    part.L.Add(new Step1 { Kind = Step1.K.Do, At = now, E = Ex.Raw(O.Asm, 4, i.Immediate8 == 0x29 ? "__fastfail" : "__int" + i.Immediate8.ToString("X2"), true) });
                    return;
            }
            if (Test(i) is { } cc)
            {
                if (i.IsJccShortOrNear)
                {
                    part.End = new Step1 { Kind = Step1.K.If, E = If(cc), At = now };
                    return;
                }
                var name = m.ToString();
                if (name.StartsWith("Set"))
                {
                    Give(i, 0, If(cc));
                    return;
                }
                if (name.StartsWith("Cmov"))
                {
                    Give(i, 0, Ex.Mk(O.Sel, w, If(cc), Get(i, 1, w), Get(i, 0)));
                    return;
                }
            }
            if (i.IsLoop)
            {
                var c = Ex.Mk(O.Sub, ptr, Ex.Of(G(1)), Ex.Num(1, ptr));
                Put(G(1), c);
                part.End = new Step1 { Kind = Step1.K.If, E = Ex.Mk(O.Ne, 1, Ex.Of(G(1)), Ex.Num(0, ptr)), At = now };
                return;
            }
            if (i.IsJrcxz())
            {
                part.End = new Step1 { Kind = Step1.K.If, E = Ex.Mk(O.Eq, 1, Ex.Of(G(1)), Ex.Num(0, ptr)), At = now };
                return;
            }
            if (i.IsJmpShortOrNear)
            {
                if (!Inside((long)i.NearBranchTarget))
                    Call(i, true);
                return;
            }
            if (i.FlowControl == FlowControl.IndirectBranch)
            {
                if (Flow.Edges.Any(e => e.From == b.Index))
                {
                    x = picks.TryGetValue(now, out var pick) ? Ex.Of(pick) : Get(i, 0, ptr);
                    part.End = new Step1 { Kind = Step1.K.Switch, E = x, At = now, Cases = Flow.Cases.GetValueOrDefault(now) };
                }
                else
                    Call(i, true);
                return;
            }
            if (m is Mnemonic.Vmovdqu or Mnemonic.Vmovdqa or Mnemonic.Vmovups or Mnemonic.Vmovaps or Mnemonic.Vmovupd or Mnemonic.Vmovapd && i.OpCount == 2 && Width(i, 0) == 32 && Width(i, 1) == 32) // 32 bytes at once: two halves
            {
                if (i.Op0Kind == OpKind.Memory)
                {
                    var to = Where(i);
                    var from = Num(i.Op1Register);
                    Keep(to, Ex.Of(X(from)));
                    Keep(Ex.Mk(O.Add, ptr, to, Ex.Num(16, ptr)), Ex.Of(X(from + 48)));
                    return;
                }
                int into = Num(i.Op0Register);
                if (i.Op1Kind == OpKind.Register)
                {
                    Put(X(into), Ex.Of(X(Num(i.Op1Register))));
                    Put(X(into + 48), Ex.Of(X(Num(i.Op1Register) + 48)));
                    return;
                }
                var at = Where(i);
                var hi2 = Temp(16);
                Put(hi2, Mem(Ex.Mk(O.Add, ptr, at, Ex.Num(16, ptr)), 16));
                Put(X(into), Mem(at, 16));
                Put(X(into + 48), Ex.Of(hi2));
                return;
            }
            if (m is Mnemonic.Vxorps or Mnemonic.Vpxor or Mnemonic.Vxorpd && i.OpCount == 3 && i.Op0Register.GetSize() == 32 && Same(i, 1, 2))
            {
                Put(X(Num(i.Op0Register)), Ex.Num(0, 16));
                Put(X(Num(i.Op0Register) + 48), Ex.Num(0, 16));
                return;
            }
            if (m.ToString() is ['F', ..] && i.Code != Iced.Intel.Code.Femms && Old(i))
                return;
            if (Floats(i))
                return;
            Other(i);
        }

        /// <summary>32-bit: whether a call leaves a number on the old number stack: by looking at it, or by what the code after it takes.</summary>
        bool Returns(Flow.Block b, long at)
        {
            int k = b.Lines.FindIndex(i => (long)i.IP == at);
            var s = Callee(b.Lines[k]);
            if (s.Known)
                return s.Fpu;
            int d = fpu;
            for (int j = k + 1; j < b.Lines.Count; j++)
            {
                var i = b.Lines[j];
                if (i.Mnemonic == Mnemonic.Call)
                    break;
                var f = i.GetFpuStackIncrementInfo();
                if (!f.WritesTop)
                {
                    if (i.Mnemonic is Mnemonic.Fst or Mnemonic.Fadd or Mnemonic.Fmul && d == 0)
                        return true;
                    continue;
                }
                d -= f.Increment;
                if (d < 0)
                    return true;
            }
            return false;
        }

        bool Floats(in Instruction i)
        {
            var m = i.Mnemonic;
            var n = m.ToString().ToLowerInvariant();
            bool vex = n[0] == 'v' && i.OpCount >= 2;
            if (vex)
                n = n[1..];
            int A = vex && i.OpCount >= 3 ? 1 : 0, B = A + 1;
            if (vex && i.Op0Kind == OpKind.Register && i.Op0Register.GetSize() > 16)
                return false;
            var self = i;
            Ex Src(int size) => Get(self, self.OpCount - 1, size, true);
            Ex Two(int size) => Get(self, B, size, true);
            void Scalar(Ex e)
            {
                Ex old = Get(self, A);
                if (self.Op0Kind == OpKind.Memory)
                {
                    Give(self, 0, e);
                    return;
                }
                Put(X(Num(self.Op0Register)), Ex.Mk(O.Ins, 16, old, e));
            }
            switch (n)
            {
                case "movss":
                case "movsd":
                    {
                        int s = n == "movss" ? 4 : 8;
                        if (i.Op0Kind == OpKind.Memory)
                            Give(i, 0, Ex.Low(Get(i, 1), s));
                        else if (i.Op1Kind == OpKind.Memory && i.OpCount == 2)
                            Write(i.Op0Register, Get(i, 1, s, true));
                        else
                            Scalar(Ex.Low(Get(i, i.OpCount - 1), s));
                        return true;
                    }
                case "movaps":
                case "movups":
                case "movapd":
                case "movupd":
                case "movdqa":
                case "movdqu":
                case "lddqu":
                    Give(i, 0, Get(i, 1, 16, true));
                    return true;
                case "movd":
                case "movq":
                    {
                        int s = n == "movd" ? 4 : 8;
                        if (i.Op0Kind == OpKind.Register && Num(i.Op0Register) >= XMM)
                            Write(i.Op0Register, Ex.Mk(O.Zext, 16, Ex.Low(Get(i, 1, i.Op1Kind == OpKind.Memory ? s : 0), s)));
                        else
                            Give(i, 0, Ex.Low(Get(i, 1), Width(i, 0)));
                        return true;
                    }
                case "addss":
                case "subss":
                case "mulss":
                case "divss":
                case "minss":
                case "maxss":
                case "addsd":
                case "subsd":
                case "mulsd":
                case "divsd":
                case "minsd":
                case "maxsd":
                    {
                        int s = n[^1] == 's' ? 4 : 8;
                        Scalar(Ex.Mk(n[..3] switch
                        {
                            "add" => O.FAdd,
                            "sub" => O.FSub,
                            "mul" => O.FMul,
                            "div" => O.FDiv,
                            "min" => O.FMin,
                            _ => O.FMax
                        }, s, Ex.Low(Get(i, A), s), Two(s)));
                        return true;
                    }
                case "sqrtss":
                case "sqrtsd":
                    {
                        int s = n[^1] == 's' ? 4 : 8;
                        Scalar(Ex.Mk(O.FSqrt, s, Src(s)));
                        return true;
                    }
                case "cvtss2sd":
                    Scalar(Ex.Mk(O.F2F, 8, Src(4)));
                    return true;
                case "cvtsd2ss":
                    Scalar(Ex.Mk(O.F2F, 4, Src(8)));
                    return true;
                case "cvtsi2ss":
                case "cvtsi2sd":
                    {
                        int from = Width(i, i.OpCount - 1);
                        if (i.GetOpKind(i.OpCount - 1) == OpKind.Memory)
                            from = Math.Max(4, i.MemorySize.GetSize());
                        Scalar(Ex.Mk(O.I2F, n[^1] == 's' ? 4 : 8, Get(i, i.OpCount - 1, from)));
                        return true;
                    }
                case "cvttss2si":
                case "cvttsd2si":
                case "cvtss2si":
                case "cvtsd2si":
                    Give(i, 0, Ex.Mk(n[3] == 't' && n[4] == 't' ? O.F2I : n.StartsWith("cvtt") ? O.F2I : O.F2IR, Width(i, 0), Get(i, 1, n.Contains("ss2") ? 4 : 8, true)));
                    return true;
                case "comiss":
                case "ucomiss":
                    SetFlags("real", Ex.Low(Get(i, 0), 4), Get(i, 1, 4, true));
                    return true;
                case "comisd":
                case "ucomisd":
                    SetFlags("real", Ex.Low(Get(i, 0), 8), Get(i, 1, 8, true));
                    return true;
                case "xorps":
                case "xorpd":
                case "pxor":
                    if (Same(i, A, B))
                    {
                        Write(i.Op0Register, Ex.Num(0, 16));
                        return true;
                    }
                    Write(i.Op0Register, Ex.Mk(O.Xor, 16, Get(i, A), Wide(i, B)));
                    return true;
                case "andps":
                case "andpd":
                case "pand":
                    Write(i.Op0Register, Ex.Mk(O.And, 16, Get(i, A), Wide(i, B)));
                    return true;
                case "orps":
                case "orpd":
                case "por":
                    Write(i.Op0Register, Ex.Mk(O.Or, 16, Get(i, A), Wide(i, B)));
                    return true;
                case "andnps":
                case "andnpd":
                case "pandn":
                    Write(i.Op0Register, Ex.Mk(O.And, 16, Ex.Mk(O.Not, 16, Get(i, A)), Wide(i, B)));
                    return true;
                case "psrldq":
                    Write(i.Op0Register, Ex.Mk(O.Shr, 16, Get(i, A), Ex.Num((int)i.GetImmediate(i.OpCount - 1) * 8, 1)));
                    return true;
                case "addps":
                case "subps":
                case "mulps":
                case "divps":
                case "minps":
                case "maxps":
                case "addpd":
                case "subpd":
                case "mulpd":
                case "divpd":
                case "minpd":
                case "maxpd":
                case "unpcklps":
                case "unpckhps":
                case "unpcklpd":
                case "unpckhpd":
                case "punpckldq":
                case "paddd":
                case "psubd":
                case "movlhps":
                case "movhlps":
                    Write(i.Op0Register, Ex.Raw(O.Pack, 16, n, false, Get(i, A), Wide(i, B)));
                    return true;
                case "sqrtps":
                case "sqrtpd":
                case "cvtdq2ps":
                case "cvttps2dq":
                case "cvtpd2ps":
                    Write(i.Op0Register, Ex.Raw(O.Pack, 16, n, false, Wide(i, 1)));
                    return true;
                case "cvtps2pd":
                case "cvtdq2pd":
                    Write(i.Op0Register, Ex.Raw(O.Pack, 16, n, false, i.Op1Kind == OpKind.Memory ? Ex.Mk(O.Zext, 16, Get(i, 1, 8, true)) : Get(i, 1)));
                    return true;
                case "shufps":
                case "pshufd":
                    {
                        int k = i.OpCount - 1;
                        var e = n == "pshufd" ? Ex.Raw(O.Pack, 16, n, false, Wide(i, 1)) : Ex.Raw(O.Pack, 16, n, false, Get(i, A), Wide(i, B));
                        e.N = i.GetImmediate(k) & 255;
                        Write(i.Op0Register, e);
                        return true;
                    }
            }
            return false;
        }
        static bool Same(in Instruction i, int a, int b) => i.GetOpKind(a) == OpKind.Register && i.GetOpKind(b) == OpKind.Register && i.GetOpRegister(a) == i.GetOpRegister(b);
        Ex Wide(in Instruction i, int k)
        {
            if (i.GetOpKind(k) == OpKind.Memory && Where(i) is { IsNum: true } c && Fixed((long)(ulong)c.N) && p.TryRead((long)(ulong)c.N, 16, out var b))
                return Ex.Num(new UInt128(BitConverter.ToUInt64(b, 8), BitConverter.ToUInt64(b, 0)), 16);
            return Get(i, k, 16, true);
        }
        /// <summary>Whether an address lies in a part of the file that never changes.</summary>
        readonly Dictionary<long, bool> pool = new(); /// <summary>Code made while the game runs keeps its decimal numbers right beside it.</summary>
        bool Pool(long at)
        {
            if (at < 0x10000 || Math.Abs(at - Start) > 1 << 24 || at >= Start && at < Start + 16)
                return false;
            if (!pool.TryGetValue(at >> 12, out var y))
                pool[at >> 12] = y = p.IsCode(at);
            return y;
        }
        internal int Byte(long at) => p.TryRead(at, 1, out var b) ? b[0] : -1;
        public bool Fixed(long at)
        {
            if (a == null)
                return Pool(at);
            if (a == null || at < a.Base || at >= a.Base + a.Module.Size)
                return false;
            int o = (int)(at - a.Base);
            foreach (var s in a.Sections)
                if (o >= s.at && o < s.at + s.size)
                    return !s.write && !s.code;
            return false;
        }

        /// <summary>The old number unit: a stack of eight.</summary>
        bool Old(in Instruction i)
        {
            var n = i.Mnemonic.ToString().ToLowerInvariant();
            var self = i;
            Ex M() => D(Get(self, 0, 0, true));
            int K(int o) => self.GetOpRegister(o) - Register.ST0;
            bool mem = i.OpCount > 0 && i.Op0Kind == OpKind.Memory;
            if (mem && i.MemorySize.GetSize() > 8)
                return false;
            switch (n)
            {
                case "fld":
                    PushF(mem ? M() : St(K(i.OpCount - 1)));
                    return true;
                case "fld1":
                    PushF(Ex.Num(BitConverter.DoubleToUInt64Bits(1), 8));
                    return true;
                case "fldz":
                    PushF(Ex.Num(0, 8));
                    return true;
                case "fldpi":
                    PushF(Ex.Num(BitConverter.DoubleToUInt64Bits(Math.PI), 8));
                    return true;
                case "fild":
                    PushF(Ex.Mk(O.I2F, 8, Get(i, 0)));
                    return true;
                case "fst":
                case "fstp":
                    if (fpu < 1)
                        return false;
                    if (mem)
                    {
                        int s = i.MemorySize.GetSize();
                        Give(i, 0, s == 8 ? St(0) : Ex.Mk(O.F2F, s, St(0)));
                    }
                    else if (K(0) != 0)
                        Put(Fpu(fpu - 1 - K(0)), St(0));
                    if (n == "fstp")
                        fpu--;
                    return true;
                case "fistp":
                case "fist":
                case "fisttp":
                    if (fpu < 1)
                        return false;
                    Give(i, 0, Ex.Mk(n == "fisttp" ? O.F2I : O.F2IR, i.MemorySize.GetSize(), St(0)));
                    if (n != "fist")
                        fpu--;
                    return true;
                case "fchs":
                    Put(Fpu(fpu - 1), Ex.Mk(O.FNeg, 8, St(0)));
                    return true;
                case "fabs":
                    Put(Fpu(fpu - 1), Ex.Mk(O.FAbs, 8, St(0)));
                    return true;
                case "fsqrt":
                    Put(Fpu(fpu - 1), Ex.Mk(O.FSqrt, 8, St(0)));
                    return true;
                case "fxch":
                    {
                        int k = i.OpCount > 1 ? K(1) : i.OpCount == 1 ? K(0) : 1;
                        var t = Temp(8);
                        Put(t, St(0));
                        Put(Fpu(fpu - 1), St(k));
                        Put(Fpu(fpu - 1 - k), Ex.Of(t));
                        return true;
                    }
                case "fadd":
                case "fsub":
                case "fmul":
                case "fdiv":
                case "fsubr":
                case "fdivr":
                case "faddp":
                case "fsubp":
                case "fmulp":
                case "fdivp":
                case "fsubrp":
                case "fdivrp":
                case "fiadd":
                case "fisub":
                case "fimul":
                case "fidiv":
                case "fisubr":
                case "fidivr":
                    {
                        bool pop = n[^1] == 'p' && n.Length > 4;
                        var core = (n[1] == 'i' ? n[2..] : n[1..]);
                        if (pop)
                            core = core[..^1];
                        bool rev = core.Length == 4;
                        core = core[..3];
                        int d = mem ? 0 : K(0);
                        Ex x = St(d), y = mem ? n[1] == 'i' ? Ex.Mk(O.I2F, 8, Get(i, 0)) : M() : St(K(1));
                        if (rev)
                            (x, y) = (y, x);
                        Put(Fpu(fpu - 1 - d), Ex.Mk(core switch
                        {
                            "add" => O.FAdd,
                            "sub" => O.FSub,
                            "mul" => O.FMul,
                            _ => O.FDiv
                        }, 8, x, y));
                        if (pop)
                            fpu--;
                        return true;
                    }
                case "fcom":
                case "fcomp":
                case "fcompp":
                case "fucom":
                case "fucomp":
                case "fucompp":
                case "ficom":
                case "ficomp":
                case "ftst":
                    {
                        Ex y = n == "ftst" ? Ex.Num(0, 8) : mem ? n[1] == 'i' ? Ex.Mk(O.I2F, 8, Get(i, 0)) : M() : St(i.OpCount == 0 ? 1 : K(i.OpCount - 1));
                        Put(Fsw, Ex.Raw(O.Flags, 4, "real", false, St(0), y));
                        fpu -= n.EndsWith("pp") ? 2 : n[^1] == 'p' ? 1 : 0;
                        return true;
                    }
                case "fcomi":
                case "fcomip":
                case "fucomi":
                case "fucomip":
                    SetFlags("real", St(0), St(K(1)));
                    if (n[^1] == 'p')
                        fpu--;
                    return true;
            }
            return false;
        }

        /// <summary>What no other thread can come between. Each one gives back what stood there before.</summary>
        bool Atomic(in Instruction i, Mnemonic m, int w)
        {
            Ex at = Where(i), one = Ex.Num(1, w);
            var t = Temp(w);
            Ex was = Ex.Of(t);
            void Do(string how, params Ex[] with) => Put(t, Ex.Raw(O.Asm, w, "atomic_" + how, true, with.Prepend(at).ToArray()));
            Ex Minus(Ex x) => x.IsNum ? Ex.Num((UInt128)0 - x.N, w) : Ex.Mk(O.Neg, w, x);
            switch (m)
            {
                case Mnemonic.Inc:
                    Do("add", one);
                    SetFlags("result", Ex.Mk(O.Add, w, was, one));
                    return true;
                case Mnemonic.Dec:
                    Do("add", Minus(one));
                    SetFlags("dec", was, one);
                    return true;
                case Mnemonic.Add:
                    {
                        var y = Get(i, 1, w);
                        Do("add", y);
                        SetFlags("add", was, y);
                        return true;
                    }
                case Mnemonic.Sub:
                    {
                        var y = Get(i, 1, w);
                        Do("add", Minus(y));
                        SetFlags("cmp", was, y);
                        return true;
                    }
                case Mnemonic.Xadd:
                    {
                        var y = Get(i, 1);
                        Do("add", y);
                        SetFlags("add", was, y);
                        Give(i, 1, was);
                        return true;
                    }
                case Mnemonic.And:
                case Mnemonic.Or:
                case Mnemonic.Xor:
                    {
                        var y = Get(i, 1, w);
                        Do(m.ToString().ToLowerInvariant(), y);
                        SetFlags("logic", Ex.Mk(m == Mnemonic.And ? O.And : m == Mnemonic.Or ? O.Or : O.Xor, w, was, y));
                        return true;
                    }
                case Mnemonic.Xchg:
                    {
                        Do("exchange", Get(i, 1));
                        Give(i, 1, was);
                        return true;
                    }
                case Mnemonic.Cmpxchg:
                    {
                        var y = Ex.Low(Ex.Of(G(0)), w);
                        Do("compare_exchange", y, Get(i, 1));
                        SetFlags("cmp", y, was);
                        Write(w == 8 ? Register.RAX : w == 4 ? Register.EAX : w == 2 ? Register.AX : Register.AL, was);
                        return true;
                    }
                case Mnemonic.Bts or Mnemonic.Btr or Mnemonic.Btc when i.Op1Kind.IsImm():
                    {
                        var bit = Ex.Num(UInt128.One << (int)(i.GetImmediate(1) & (ulong)(w * 8 - 1)), w);
                        if (m == Mnemonic.Btr)
                            Do("and", Ex.Num(~bit.N, w));
                        else
                            Do(m == Mnemonic.Bts ? "or" : "xor", bit);
                        SetFlags("bit", Ex.Mk(O.And, w, was, bit));
                        return true;
                    }
            }
            return false;
        }
        /// <summary>An instruction without a rule of its own: shown by name, with what it reads and what it changes.</summary>
        void Other(in Instruction i)
        {
            var info = infos.GetInfo(i);
            var reads = new List<Ex>();
            var writes = new List<int>();
            int ops = i.OpCount;
            bool memWrite = false;
            for (int k = 0; k < ops; k++)
            {
                var acc = info.GetOpAccess(k);
                if (i.GetOpKind(k) == OpKind.Memory && acc is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite)
                {
                    memWrite = true;
                    if (!i.MemorySize.IsBroadcast())
                        reads.Add(Where(i));
                    continue;
                }
                if (acc is OpAccess.Write or OpAccess.CondWrite or OpAccess.NoMemAccess)
                    continue;
                reads.Add(Get(i, k));
            }
            foreach (var u in info.GetUsedRegisters())
                if (u.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite && Num(u.Register) is var w && w >= 0 && w != RSP && !writes.Contains(w))
                    writes.Add(w);
            bool impure = memWrite || writes.Count == 0 || i.IsPrivileged || i.Mnemonic is Mnemonic.Cpuid or Mnemonic.Rdtsc;
            var e = Ex.Raw(O.Asm, 16, "__" + i.Mnemonic.ToString().ToLowerInvariant(), impure, reads.ToArray());
            if (writes.Count == 0)
            {
                part.L.Add(new Step1 { Kind = Step1.K.Do, E = e, At = now });
            }
            else
            {
                var t = Temp(16);
                Put(t, e);
                for (int k = 0; k < writes.Count; k++)
                {
                    var v = writes[k] >= XMM ? X(writes[k]) : G(writes[k]);
                    Put(v, k == 0 ? Ex.Low(Ex.Of(t), v.Size) : Ex.Low(Ex.Raw(O.Asm, 16, "__also" + k, false, Ex.Of(t)), v.Size));
                }
            }
            if (i.RflagsModified != 0)
                Put(Flags, i.RflagsWritten != 0 ? Ex.Raw(O.Asm, 4, "__flags", false) : Ex.Undef(4));
            if (i.RflagsWritten != 0)
                Fuzzy = true;
        }
        /// <summary>Some instruction was only named, not understood.</summary>
        public bool Fuzzy;

        // ---- putting it together ----

        public bool Run()
        {
            if (Flow == null || Flow.Blocks.Count == 0 || Flow.Cut)
                return false;
            if (!Frames())
                return false;
            foreach (var b in Flow.Blocks)
                Parts.Add(new Part { Index = b.Index, At = b.At });
            Answer = Told ?? Asked();
            foreach (var e in Flow.Edges.GroupBy(e => e.From))
            {
                var l = e.ToList();
                var q = Parts[e.Key];
                if (l.Any(x => x.Way is Way.Yes))
                    l = l.OrderBy(x => x.Way != Way.Yes).ToList();
                foreach (var x in l)
                    if (x.Way != Way.Switch || !q.Next.Contains(x.To))
                        q.Next.Add(x.To);
            }
            var set = new Dictionary<int, HashSet<int>>();
            var depth = new Dictionary<int, int> { [0] = 0 };
            var seen = new HashSet<int>();
            var todo = new Queue<int>(new[] { 0 });
            var order = new List<int>();
            seen.Add(0);
            while (todo.Count > 0)
            {
                int v = todo.Dequeue();
                order.Add(v);
                foreach (var t in Parts[v].Next)
                    if (seen.Add(t))
                        todo.Enqueue(t);
            }
            if (Brought is { } bring && x64)
            {
                set[0] = new();
                for (int k = 0; k < 4; k++)
                {
                    if ((bring >> k & 1) != 0)
                        set[0].Add(argRegs[k]);
                    if ((bring >> 16 + k & 1) != 0)
                        set[0].Add(XMM + k);
                }
            }
            foreach (int k in order)
            {
                var b = Flow.Blocks[k];
                part = Parts[k];
                bytes.Clear();
                if (!enter.TryGetValue(k, out var f))
                    continue;
                frame = new(f);
                fpu = depth.GetValueOrDefault(k);
                given.Clear();
                if (set.TryGetValue(k, out var g))
                    given.UnionWith(g);
                for (int n = 0; n < b.Lines.Count; n++)
                {
                    var i = b.Lines[n];
                    var after = n + 1 < b.Lines.Count ? b.Lines[n + 1] : default;
                    if (i.Mnemonic == Mnemonic.Mov && i.Op0Register == Register.EAX && i.Op1Kind.IsImm())
                        lastEax = (long)i.Imm();
                    chk = i.Mnemonic == Mnemonic.Call && after.Mnemonic == Mnemonic.Sub && Num(after.Op0Register) == RSP && Num(after.Op1Register) == 0;
                    guard = false;
                    if (i.IsCallNear)
                        for (int g2 = n - 1; g2 >= 0 && g2 > n - 8; g2--)
                        {
                            var pre = b.Lines[g2];
                            if (pre.Op0Kind != OpKind.Register || Num(pre.Op0Register) != 1)
                                continue;
                            guard = pre.Mnemonic == Mnemonic.Xor && Num(pre.Op1Register) is RSP or RBP;
                            break;
                        } // the check against overruns
                    int c = part.L.Count;
                    Lift(i, after, b);
                    if (i.Mnemonic != Mnemonic.Call || guard)
                        for (; c < part.L.Count; c++)
                            if (part.L[c].Kind == Step1.K.Set)
                                given.Add(part.L[c].V.Key);
                    if (frame.Count > 0)
                        Step(i, false);
                    Copies(i);
                }
                if (part.End?.Kind == Step1.K.Switch)
                {
                    given.Clear();
                    given.Add(-1);
                }
                foreach (var t in part.Next)
                {
                    depth.TryAdd(t, fpu);
                    if (set.TryGetValue(t, out var h))
                        h.IntersectWith(given);
                    else
                        set[t] = new(given);
                }
                if (part.End?.Kind == Step1.K.If && part.Next.Count < 2)
                {
                    // one way leaves the function: a call that takes this function's place
                    var last = b.Lines[^1];
                    if (!Inside((long)last.NearBranchTarget))
                    {
                        var q = new Part { Index = Parts.Count, At = (long)last.NearBranchTarget };
                        var me = part;
                        Parts.Add(q);
                        part = q;
                        now = me.End.At;
                        Call(last, true);
                        part = me;
                        me.Next.Insert(0, q.Index);
                        if (me.Next.Count < 2)
                            return false;
                    }
                    else if (part.Next.Count == 1)
                        part.End = null;
                }
            }
            foreach (var q in Parts)
                foreach (var t in q.Next)
                    Parts[t].Prev.Add(q.Index);
            Reach();
            Dominators();
            Rename();
            Survivors();
            return true;
        }
        void Reach()
        {
            var seen = new HashSet<int> { 0 };
            var st = new Stack<int>(new[] { 0 });
            while (st.Count > 0)
                foreach (var t in Parts[st.Pop()].Next)
                    if (seen.Add(t))
                        st.Push(t);
            foreach (var q in Parts)
                if (!seen.Contains(q.Index))
                {
                    foreach (var t in q.Next)
                        Parts[t].Prev.Remove(q.Index);
                    q.Next.Clear();
                    q.L.Clear();
                    q.End = null;
                }
        }
        /// <summary>A register that holds a stack address is a constant to the rest; when it stops being one it gets the value it had.</summary>
        void Copies(in Instruction i)
        {
            if (i.Mnemonic is Mnemonic.Mov or Mnemonic.Lea or Mnemonic.Add or Mnemonic.Sub or Mnemonic.Inc or Mnemonic.Dec && i.Op0Kind == OpKind.Register && Num(i.Op0Register) is var n && n >= 0 && n != RSP && frame.TryGetValue(n, out var f))
                Put(G(n), Ex.Frame(f, ptr));
        }

        /// <summary>What callers do with the answer says more than the function itself: rubbish left in a register looks like one.</summary>
        Gives Asked()
        {
            if (a == null)
                return Gives.Unknown;
            int none = 0, seen = 0;
            foreach (var (from, kind) in a.RefsTo(Start).Where(r => r.kind == RefKind.Call).Take(12))
            {
                bool done = false;
                seen++;
                foreach (var i in Code.Decode(p, from, 14).Skip(1))
                {
                    foreach (var u in infos.GetInfo(i).GetUsedRegisters().OrderBy(u => u.Access is OpAccess.Read or OpAccess.ReadWrite or OpAccess.CondRead ? 0 : 1) /* (int)Health() reads the one while it writes the other */)
                    {
                        int n = Num(u.Register);
                        if (n != 0 && n != XMM)
                            continue;
                        if (n == XMM && !x64)
                            continue;
                        if (u.Access is OpAccess.Read or OpAccess.ReadWrite or OpAccess.CondRead)
                            return n == 0 ? Gives.Whole : Gives.Real;
                        if (n == 0)
                        {
                            none++;
                            done = true;
                            break;
                        }
                    }
                    if (done)
                        break;
                    if (i.Mnemonic == Mnemonic.Call)
                    {
                        none++;
                        break;
                    }
                    if (i.FlowControl != FlowControl.Next)
                    {
                        if (i.Mnemonic == Mnemonic.Ret)
                            seen += 100;
                        break;
                    }
                }
            }
            return none > 0 && none == seen ? Gives.Nothing : Gives.Unknown;
        }

        // ---- every assignment its own variable ----

        /// <summary>
        /// A register that code goes on using after a call without setting it again: the compiler saw that the called function leaves it alone, so it holds what it held.
        /// Without a use, or when it would only be handed to another call, nothing is known. On 32 bits the second register is the upper half of a long answer.
        /// </summary>
        void Survivors()
        {
            var set = new Dictionary<Va, Step1>();
            var joins = new Dictionary<Va, Phi>();
            foreach (var q in Parts)
            {
                foreach (var x in q.Phis)
                    joins[x.V] = x;
                foreach (var s in q.L)
                    if (s.V != null)
                        set[s.V] = s;
            }
            var wanted = new HashSet<Va>();
            var todo = new Stack<Va>();
            void Want(Va v)
            {
                if (v != null && wanted.Add(v))
                    todo.Push(v);
            }
            static Va Copy(Ex e) => e.Is(O.Var) ? e.V : e.Op is O.Low or O.Zext or O.Sext or O.Ins ? Copy(e.A[0]) : null;
            void Use(Ex e)
            {
                if (e == null || e.Is(O.Undef))
                    return;
                if (e.Is(O.Var))
                {
                    Want(e.V);
                    return;
                }
                for (int k = 0; k < e.A.Length; k++)
                    if (!e.Is(O.Call) || k == 0 || Copy(e.A[k]) == null)
                        Use(e.A[k]);
            }
            foreach (var q in Parts)
            {
                foreach (var s in q.L)
                {
                    Use(s.At_);
                    if (s.V != null && s.E.Is(O.Ins) && Copy(s.E) != null)
                        Use(s.E.A[1]);
                    else
                        Use(s.E);
                }
                if (q.End?.Kind != Step1.K.Return)
                    Use(q.End?.E);
            }
            while (todo.Count > 0)
            {
                var v = todo.Pop();
                if (joins.TryGetValue(v, out var x))
                    foreach (var w in x.From)
                        Want(w);
                else if (set.TryGetValue(v, out var s))
                    Want(s.E.Is(O.Undef) && s.E.A.Length > 0 ? Copy(s.E.A[0]) : Copy(s.E));
            }
            foreach (var (v, s) in set)
                if (s.E.Is(O.Undef) && s.E.A.Length > 0)
                    s.E = wanted.Contains(v) ? s.E.A[0] : Ex.Undef(s.E.Size);
            // a small value put into a register that holds nothing of ours: what stands above it means nothing
            ulong mine = Shaped();
            foreach (var (v, s) in set)
                if (s.E.Is(O.Ins) && s.E.A[0].Is(O.Var) && s.E.A[0].V.Entry && s.E.A[0].V.Key is var k && k < 16 && (mine >> k & 1) == 0)
                    s.E = Ex.Mk(O.Zext, s.E.Size, s.E.A[1]);
            ulong Shaped()
            {
                ulong m = 0;
                if (x64)
                    foreach (int r in argRegs)
                        m |= 1UL << r;
                else
                    m = Of(Start).Odd | 0b110;
                return m;
            }
        }

        List<int>[] kids; int[] rank;
        void Dominators()
        {
            int n = Parts.Count;
            rank = Enumerable.Repeat(-1, n).ToArray();
            var post = new List<int>();
            var state = new bool[n];
            var st = new Stack<(int, int)>();
            st.Push((0, 0));
            state[0] = true;
            while (st.Count > 0)
            {
                var (v, i) = st.Pop();
                if (i < Parts[v].Next.Count)
                {
                    st.Push((v, i + 1));
                    int t = Parts[v].Next[i];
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
            foreach (var q in Parts)
                q.Up = -1;
            Parts[0].Up = 0;
            for (bool more = true; more;)
            {
                more = false;
                foreach (var v in post.Skip(1))
                {
                    int d = -1;
                    foreach (var u in Parts[v].Prev)
                    {
                        if (Parts[u].Up < 0)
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
                                x = Parts[x].Up;
                            while (rank[y] > rank[x])
                                y = Parts[y].Up;
                        }
                        d = x;
                    }
                    if (Parts[v].Up != d)
                    {
                        Parts[v].Up = d;
                        more = true;
                    }
                }
            }
            kids = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray();
            foreach (var v in post.Skip(1))
                kids[Parts[v].Up].Add(v);
        }

        void Rename()
        {
            int n = Parts.Count;
            var front = new HashSet<int>[n];
            for (int i = 0; i < n; i++)
                front[i] = new();
            foreach (var q in Parts)
                if (q.Prev.Count > 1)
                    foreach (var u in q.Prev)
                        for (int r = u; r != q.Up && r >= 0; r = Parts[r].Up)
                        {
                            front[r].Add(q.Index);
                            if (r == 0)
                                break;
                        }
            foreach (var q in Parts)
                if (q.End?.Kind == Step1.K.Return && q.End.E == null && Answer != Gives.Nothing)
                {
                    q.End.E = Answer == Gives.Real ? Ex.Of(X(XMM)) : Ex.Of(G(0));
                    if (Answer == Gives.Unknown && x64)
                        q.End.At_ = Ex.Of(X(XMM));
                }
            // live at the start of each block, so nothing is joined that nobody reads
            var uses = new HashSet<Va>[n];
            var kill = new HashSet<Va>[n];
            var live = new HashSet<Va>[n];
            foreach (var q in Parts)
            {
                var u = uses[q.Index] = new();
                var k = kill[q.Index] = new();
                void R(Ex e)
                {
                    if (e != null)
                        foreach (var x in e.All())
                            if (x.Is(O.Var) && !k.Contains(x.V))
                                u.Add(x.V);
                }
                foreach (var s in q.L)
                {
                    R(s.At_);
                    R(s.E);
                    if (s.V != null)
                        k.Add(s.V);
                }
                R(q.End?.E);
                R(q.End?.At_);
                live[q.Index] = new(u);
            }
            for (bool more = true; more;)
            {
                more = false;
                for (int i = n - 1; i >= 0; i--)
                    foreach (var t in Parts[i].Next)
                        foreach (var v in live[t])
                            if (!kill[i].Contains(v) && live[i].Add(v))
                                more = true;
            }
            var defs = new Dictionary<Va, HashSet<int>>();
            foreach (var q in Parts)
                foreach (var v in kill[q.Index])
                {
                    if (!defs.TryGetValue(v, out var d))
                        defs[v] = d = new();
                    d.Add(q.Index);
                }
            var phi = new Dictionary<(int, Va), Phi>();
            foreach (var (v, d) in defs)
            {
                var todo = new Stack<int>(d);
                while (todo.Count > 0)
                    foreach (var t in front[todo.Pop()])
                        if (live[t].Contains(v) && !phi.ContainsKey((t, v)))
                        {
                            var x = new Phi { V = v, From = new Va[Parts[t].Prev.Count] };
                            phi[(t, v)] = x;
                            Parts[t].Phis.Add(x);
                            todo.Push(t);
                        }
            }
            var stacks = new Dictionary<Va, Stack<Va>>();
            int ver = 0;
            Va Now(Va v)
            {
                if (!stacks.TryGetValue(v, out var s))
                    stacks[v] = s = new();
                if (s.Count == 0)
                {
                    var e = new Va { Key = v.Key, Size = v.Size, Ver = 0, Entry = true };
                    Entry[v.Key] = e;
                    s.Push(e);
                }
                return s.Peek();
            }
            Va New(Va v)
            {
                var w = new Va { Key = v.Key, Size = v.Size, Ver = ++ver };
                Now(v);
                stacks[v].Push(w);
                return w;
            }
            Ex Sub(Ex e)
            {
                if (e == null)
                    return null;
                if (e.Is(O.Var))
                    return Ex.Of(Now(e.V));
                if (e.A.Length == 0)
                    return e;
                return e.With(e.A.Select(Sub).ToArray());
            }
            void Walk(int b)
            {
                var q = Parts[b];
                var mine = new List<Va>();
                foreach (var x in q.Phis)
                {
                    mine.Add(x.V);
                    x.V = New(x.V);
                }
                foreach (var s in q.L)
                {
                    s.At_ = Sub(s.At_);
                    s.E = Sub(s.E);
                    if (s.V != null)
                    {
                        mine.Add(s.V);
                        s.V = New(s.V);
                    }
                }
                if (q.End != null)
                {
                    q.End.E = Sub(q.End.E);
                    q.End.At_ = Sub(q.End.At_);
                }
                foreach (var t in q.Next)
                {
                    int at = Parts[t].Prev.IndexOf(b);
                    foreach (var ((where, v), x) in phiAt[t])
                        for (int j = 0; j < x.From.Length; j++)
                            if (Parts[t].Prev[j] == b)
                                x.From[j] = Now(v);
                }
                foreach (var k in kids[b])
                    Walk(k);
                foreach (var v in mine)
                    stacks[v].Pop();
            }
            phiAt = phi.ToLookup(x => x.Key.Item1, x => (x.Key, x.Value));
            Walk(0);
        }
        ILookup<int, ((int, Va), Phi)> phiAt;
    }

    static class OpKinds
    {
        public static bool IsImm(this OpKind k) => k is >= OpKind.Immediate8 and <= OpKind.Immediate32to64; public static ulong Imm(this in Instruction i) => i.GetImmediate(1);
    }
}
