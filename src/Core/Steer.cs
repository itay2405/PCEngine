using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// Decides how much of every change to a number stays. It sits at the game's own instructions that write the number: each notes what was there,
    /// lets the game write, and gives back a part of the difference. A register that holds the written number gets the decided one too, because games
    /// like to ask that one, not the number itself, whether somebody died. Losses and gains count apart, and the user's own number counts apart from everyone
    /// else's that goes through the same code. No name is needed for any of it, so it works in a game nobody has looked at before.
    /// </summary>
    public sealed class Steer
    {
        /// <summary>An instruction that writes the number, and how far into what it writes the number lies.</summary>
        public readonly record struct Line(long At, int Into)
        {
            /// <summary>For a small piece of code that gets the number's address handed to it and serves all kinds of numbers: who has to have called it for a change to count as others' number of this kind, and how far up the stack that stands.</summary>
            public long[] From
            {
                get; init;
            }
            public int Up
            {
                get; init;
            }
            public bool Equals(Line o) => At == o.At && Into == o.Into && Up == o.Up && (From ?? Array.Empty<long>()).SequenceEqual(o.From ?? Array.Empty<long>());
            public override int GetHashCode() => HashCode.Combine(At, Into);
        }
        const int Small = 0x60;
        /// <summary>How far up the stack the first caller of some size stands, when the code at a write is such a small one; -1 when it is code for this number alone.</summary>
        internal static int Through(Proc p, Registers r, long at)
        {
            var i = Code.Before(p, r.Ip, r, at);
            if (i.Length == 0 || i.MemoryBase == Register.None || i.IsIPRelativeMemoryOperand || i.MemoryIndex != Register.None || i.MemoryDisplacement64 != 0 || Code.Address(i, r) != at || !Little((long)i.IP))
                return -1;
            foreach (var (f, _) in Code.Frames(p, r, 6).Skip(1))
                if (!Little(f.Ip))
                    return f.Sp - p.PtrSize - r.Sp is >= 0 and < 0x1000 and var up && p.TryRead(r.Sp + up, p.PtrSize, out var b) && (p.Is64 ? BitConverter.ToInt64(b) : BitConverter.ToUInt32(b)) == f.Ip ? (int)up : -1;
            return -1;
            bool Little(long ip) => Code.Function(p, ip) is var (s, e) && s != 0 && e - s < Small;
        }
        // the numbers the added code reads: +0 whose number is the user's, +8 what counts of a loss and +16 of a gain, +24 and +32 the same for others,
        // +40 who else came by last, +48 and +64 how often each changed, +72 to +103 nothing, +104 the most a whole number holds
        // then who else came by lately, and the places that count as others', when only some do
        const int Ring = 0x100, Rings = 64, Listed = 0x300, Places_ = 1024, Spill = 128, Room = Listed + (Places_ + Spill) * 8, Cave = 0x1000;
        sealed class Window
        {
            public Flow.Block B; public int From, To; public readonly Dictionary<long, Line> Ours = new(); /* the empty bytes near by that a jump of two bytes goes through, when there is no room for five */ public long Hop; public long At => (long)B.Lines[From].IP; public int Length => (int)((long)B.Lines[To].NextIP - At);
        }
        sealed class Buffer : CodeWriter
        {
            public readonly List<byte> L = new(); public override void WriteByte(byte v) => L.Add(v);
        }

        /* only places that were named count as others' */
        readonly bool listed;
        readonly Proc p; readonly Kind kind; readonly long cell; readonly List<(long at, byte[] was, byte[] now)> sites = new(); bool on;
        string A => p.Is64 ? "rax" : "eax"; string C => p.Is64 ? "rcx" : "ecx"; string S => p.Is64 ? "rsp" : "esp"; int W => p.PtrSize;
        public static bool Can(Kind k, bool x64) => k is Kind.Float or Kind.Double or Kind.Int32 or Kind.Int16 or Kind.Byte || k == Kind.Int64 && x64;

        public Steer(Proc p, IEnumerable<Line> lines, Kind kind, Func<long, Analysis> known = null, bool listed = false)
        {
            this.p = p;
            this.listed = listed;
            this.kind = kind;
            var windows = Plan(p, lines, kind, known);
            cell = p.Alloc(Room, 0, true);
            p.Write(cell, new byte[Room]);
            Take(1, 1, 1, 1);
            p.Write(cell + 104, kind switch
            {
                Kind.Int64 => 9.2e18,
                Kind.Int16 => 32767.0,
                Kind.Byte => 255.0,
                _ => 2147483647.0
            });
            foreach (var w in windows)
            {
                long to = p.Alloc(Cave, w.At), put = to;
                for (int i = w.From; i <= w.To; i++)
                {
                    var line = w.B.Lines[i];
                    var code = w.Ours.TryGetValue((long)line.IP, out var one) ? Around(w.B, i, one, put) : Move(line, put);
                    p.Write(put, code);
                    put += code.Length;
                    if (put > to + Cave - 0x300)
                        throw new NotSupportedException("Too much of this code writes the number.");
                }
                p.Write(put, new Asm().Jmp(w.At + w.Length).Bytes(put));
                if (w.Hop != 0)
                    sites.Add((w.Hop, p.Read(w.Hop, 5), new Asm().Jmp(to).Bytes(w.Hop)));
                var j = w.Hop != 0 ? new Asm().Raw(0xEB, (byte)(w.Hop - w.At - 2)) : new Asm().Jmp(to);
                while (j.Length < w.Length)
                    j.Raw(0x90);
                sites.Add((w.At, p.Read(w.At, w.Length), j.Bytes(w.At)));
            }
            p.OnRelease(() => Set(false));
        }

        /// <summary>Why a line that writes the number can't be used; null when it can.</summary>
        public static string Problem(Proc p, Line l, Kind kind, Func<long, Analysis> known = null)
        {
            try
            {
                Plan(p, new[] { l }, kind, known);
                return null;
            }
            catch (Exception e) when (e is NotSupportedException or BadAddress) { return e.Message; }
        }

        static List<Window> Plan(Proc p, IEnumerable<Line> lines, Kind kind, Func<long, Analysis> known)
        {
            if (!Can(kind, p.Is64))
                throw new NotSupportedException("This works for numbers only" + (kind == Kind.Int64 ? ", and a 32-bit game writes such a big one in two pieces." : "."));
            var flows = new Dictionary<long, Flow>();
            var windows = new List<Window>();
            foreach (var l in lines.DistinctBy(x => x.At).OrderBy(x => x.At))
            {
                Flow f = flows.Values.FirstOrDefault(x => x.Blocks.Any(b => b.Lines.Any(i => (long)i.IP == l.At)));
                if (f == null)
                {
                    f = Flow.Of(p, known?.Invoke(l.At), l.At, 20000);
                    if (f != null)
                        flows[f.Start] = f;
                }
                var b = f?.Blocks.FirstOrDefault(x => x.Lines.Any(i => (long)i.IP == l.At));
                if (b == null || f.Cut)
                    throw new NotSupportedException("The function around this code can't be read to its end, so nothing can safely be put there.");
                int k = b.Lines.FindIndex(i => (long)i.IP == l.At);
                Fits(b.Lines[k]);
                var w = windows.FirstOrDefault(x => x.B == b && k >= x.From && k <= x.To);
                if (w != null)
                {
                    w.Ours[l.At] = l;
                    continue;
                }
                // the jump takes five bytes. What it covers moves along; nothing may jump into the middle of it, which the edges of a block make sure of
                var last = windows.LastOrDefault(x => x.B == b);
                w = new Window { B = b, From = k, To = k };
                int low = last == null ? 0 : last.To + 1;
                bool Moves(Instruction i) => i.FlowControl is not (FlowControl.Call or FlowControl.IndirectCall) && !i.IsInvalid;
                while (w.Length < 5 && w.To + 1 < b.Lines.Count && Moves(b.Lines[w.To + 1]))
                    w.To++;
                while (w.Length < 5 && w.From > low && Moves(b.Lines[w.From - 1]))
                    w.From--;
                if (w.Length < 5)
                {
                    if (last != null && w.From == low)
                    {
                        last.To = w.To;
                        w = last;
                    }
                    else if (w.Length >= 2 && Gap(p, w.At, windows) is var hop and not 0)
                    {
                        w.Hop = hop;
                        windows.Add(w);
                    }
                    else
                        throw new NotSupportedException("There is too little room around this code to put anything there.");
                }
                else
                    windows.Add(w);
                w.Ours[l.At] = l;
            }
            if (windows.Count == 0)
                throw new ArgumentException("No code that writes it is given.");
            return windows;
        }

        /// <summary>Five bytes nobody uses, as far as a jump of two bytes reaches: what fills the room between two functions.</summary>
        static long Gap(Proc p, long at, List<Window> taken)
        {
            long from = at - 120;
            if (!p.TryRead(from, 244, out var b))
                return 0;
            for (int i = 0, run = 0; i < b.Length; i++)
            {
                run = b[i] == 0xCC ? run + 1 : 0;
                long to = from + i - 4;
                if (run >= 6 && to - at - 2 is >= -128 and <= 127 && taken.All(w => w.Hop == 0 || Math.Abs(w.Hop - to) >= 5))
                    return to;
            }
            return 0;
        }

        /// <summary>Says no to instructions that can't be asked what they write.</summary>
        static void Fits(in Instruction i)
        {
            if (i.HasRepPrefix || i.HasRepnePrefix || i.IsStackInstruction || i.FlowControl != FlowControl.Next || !Enumerable.Range(0, i.OpCount).Any(HasMemory(i)))
                throw new NotSupportedException("This code writes the number as part of a bigger copy.");
            if (i.MemoryBase is Register.RSP or Register.ESP || i.SegmentPrefix is Register.FS or Register.GS || i.IsVsib)
                throw new NotSupportedException("This code writes to a place of its own, not to an object.");
            for (int k = 0; k < i.OpCount; k++)
                if (i.GetOpKind(k) == OpKind.Register && i.GetOpRegister(k).GetFullRegister() == Register.RSP)
                    throw new NotSupportedException("This code works with the stack.");
        }
        static Func<int, bool> HasMemory(Instruction i) => k => i.GetOpKind(k) == OpKind.Memory;
        byte[] Move(in Instruction i, long to)
        {
            var o = new Buffer();
            if (!BlockEncoder.TryEncode(p.Is64 ? 64 : 32, new InstructionBlock(o, new[] { i }, (ulong)to), out var bad, out _))
                throw new NotSupportedException("Part of this code can't be moved: " + bad);
            return o.L.ToArray();
        }

        /// <summary>One writing instruction with what stands before and after it. What it notes lies on the stack, so several threads don't disturb each other.</summary>
        byte[] Around(Flow.Block b, int n, Line one, long at) => Asm.Marked(at, (c, to, mark) =>
        {
            int into = one.Into;
            var i = b.Lines[n];
            void I(string line) => c.Raw(Assembler.Line(line, 0, p.Is64));
            void Jump(byte cc, string name) => c.Rel(to(name), 0x0F, cc);
            const byte Same = 0x84, NotBelow = 0x83, Less = 0x8C;
            int size = Values.Size(kind, W);
            string flags = p.Is64 ? "q" : "d";
            I($"lea {S}, [{S}-0x10]");
            I($"push {A}");
            I("pushf" + flags);
            c.Raw(Where(i, into));
            I($"mov [{S}+0x{2 * W:X}], {A}");
            if (size == 8 && !p.Is64)
                for (int k = 0; k < 8; k += 4)
                {
                    I($"push dword ptr [eax+{k}]");
                    I($"pop dword ptr [esp+0x{2 * W + 8 + k:X}]");
                }
            else
            {
                I(kind switch
                {
                    Kind.Byte => $"movzx eax, byte ptr [{A}]",
                    Kind.Int16 => $"movsx eax, word ptr [{A}]",
                    _ => size == 8 ? "mov rax, [rax]" : $"mov eax, dword ptr [{A}]"
                });
                I($"mov [{S}+0x{2 * W + 8:X}], {(size == 8 ? "rax" : "eax")}");
            }
            I("popf" + flags);
            I($"pop {A}");
            c.Raw(Move(i, at + c.Length));
            I($"push {A}");
            I($"push {C}");
            I("pushf" + flags);
            I($"lea {S}, [{S}-0x20]");
            I($"movdqu xmmword ptr [{S}], xmm0");
            I($"movdqu xmmword ptr [{S}+0x10], xmm1");
            int slot = 0x20 + 3 * W;
            I($"mov {A}, [{S}+0x{slot:X}]");
            // what is there now and what was, both as a double
            string old = $"[{S}+0x{slot + 8:X}]";
            if (kind is Kind.Float or Kind.Double)
            {
                var op = kind == Kind.Float ? "cvtss2sd {0}, dword ptr " : "movsd {0}, qword ptr ";
                I(string.Format(op, "xmm1") + $"[{A}]");
                I(string.Format(op, "xmm0") + old);
            }
            else
            {
                var word = size == 8 ? "qword ptr " : "dword ptr ";
                if (size < 4)
                {
                    I(kind == Kind.Byte ? $"movzx ecx, byte ptr [{A}]" : $"movsx ecx, word ptr [{A}]");
                    I("cvtsi2sd xmm1, ecx");
                }
                else
                    I($"cvtsi2sd xmm1, {word}[{A}]");
                I($"cvtsi2sd xmm0, {word}{old}");
            }
            I("subsd xmm1, xmm0");
            I($"mov {C}, 0x{cell:X}");
            I($"cmp {A}, [{C}]");
            Jump(Same, "mine");
            if (one.From is { Length: > 0 })
            { // somebody else's, or another kind of number altogether: only who called says that
                foreach (var f in one.From)
                {
                    I($"mov {C}, 0x{f:X}");
                    I($"cmp {C}, [{S}+0x{slot + 16 + one.Up:X}]");
                    Jump(Same, "theirs");
                }
                c.Jmp(to("done"));
                mark("theirs");
                I($"mov {C}, 0x{cell:X}");
            }
            if (listed)
            {
                I($"mov {C}, {A}");
                I($"shr {C}, 3");
                I($"and {C}, 0x{Places_ - 1:X}");
                I($"shl {C}, {(p.Is64 ? 3 : 2)}");
                I($"mov {A}, 0x{cell + Listed:X}");
                I($"add {C}, {A}");
                I($"mov {A}, [{S}+0x{slot:X}]");
                mark("look");
                I($"cmp {(p.Is64 ? "qword" : "dword")} ptr [{C}], 0");
                Jump(Same, "done");
                I($"cmp {A}, [{C}]");
                Jump(Same, "listed");
                I($"add {C}, {W}");
                c.Jmp(to("look"));
                mark("listed");
                I($"mov {C}, 0x{cell:X}");
            }
            I($"mov [{C}+0x28], {A}");
            I($"mov eax, dword ptr [{C}+0x40]");
            I($"and eax, 0x{Rings - 1:X}");
            I($"lea {C}, [{C}+{A}*{W}+0x{Ring:X}]");
            I($"mov {A}, [{S}+0x{slot:X}]");
            I($"mov [{C}], {A}");
            I($"mov {C}, 0x{cell:X}");
            I($"add {C}, 0x10");
            mark("mine");
            I($"ucomisd xmm1, qword ptr [{C}+0x50]");
            Jump(Same, "done");
            I($"inc dword ptr [{C}+0x30]"); /* leaves the carry as it was */
            Jump(NotBelow, "gain");
            I($"sub {C}, 8");
            mark("gain");
            I($"cmp dword ptr [{C}+0x14], 0x3FF00000");
            Jump(Same, "done"); /* times one */
            I($"ucomisd xmm0, qword ptr [{C}+0x50]");
            Jump(0x85, "more");
            I($"cmp dword ptr [{C}+0x14], 0x3FF00000");
            Jump(0x87, "done");
            mark("more"); /* a rise from nothing is mostly a save being loaded, so it isn't multiplied */
            I($"mulsd xmm1, qword ptr [{C}+0x10]");
            I("addsd xmm1, xmm0");
            // never below nothing by our doing: a whole number that holds no minus would become huge
            I($"ucomisd xmm1, qword ptr [{C}+0x50]");
            Jump(NotBelow, "put");
            if (kind != Kind.Byte)
            {
                I(kind == Kind.Double ? $"cmp dword ptr [{A}+4], 0" : kind == Kind.Int16 ? $"cmp word ptr [{A}], 0" : $"cmp {(size == 8 ? "qword" : "dword")} ptr [{A}], 0");
                Jump(Less, "put");
            }
            I($"movsd xmm1, qword ptr [{C}+0x50]");
            mark("put");
            if (kind == Kind.Double)
                I($"movsd qword ptr [{A}], xmm1");
            else if (kind == Kind.Float)
            {
                I("cvtsd2ss xmm1, xmm1");
                I($"movss dword ptr [{A}], xmm1");
            }
            else
            {
                I($"mov {C}, 0x{cell:X}");
                I($"minsd xmm1, qword ptr [{C}+0x68]");
                I($"cvtsd2si {(size == 8 ? "rcx" : "ecx")}, xmm1");
                I($"mov {(size switch { 8 => "qword", 4 => "dword", 2 => "word", _ => "byte" })} ptr [{A}], {(size switch { 8 => "rcx", 4 => "ecx", 2 => "cx", _ => "cl" })}");
            }
            // sub [health], 30 / jle dead: what the game asks next has to be about the number that is there now
            if (kind is not (Kind.Float or Kind.Double) && into == 0 && i.RflagsWritten != RflagsBits.None && Written(i) == size)
            {
                if (size == 8 && !p.Is64)
                {
                }
                else
                    I($"cmp {(size switch { 8 => "qword", 4 => "dword", 2 => "word", _ => "byte" })} ptr [{A}], 0");
                I("pushf" + flags);
                I($"pop {(p.Is64 ? "qword" : "dword")} ptr [{S}+0x20]");
            }
            mark("done");
            I($"movdqu xmm0, xmmword ptr [{S}]");
            I($"movdqu xmm1, xmmword ptr [{S}+0x10]");
            I($"lea {S}, [{S}+0x20]");
            I("popf" + flags);
            I($"pop {C}");
            I($"pop {A}");
            I($"lea {S}, [{S}+0x10]");
            foreach (var x in one.Into == 0 ? Again(b, n, size) : new())
                c.Raw(Move(x, at + c.Length));
        }).Bytes(at);
        static int Written(in Instruction i) => i.MemorySize.GetSize();
        /// <summary>What brings the decided number back into the register it was written from, and asks again what the game had asked about it just before.</summary>
        static List<Instruction> Again(Flow.Block b, int n, int size)
        {
            var o = new List<Instruction>();
            var i = b.Lines[n];
            if (i.OpCount != 2 || i.Op0Kind != OpKind.Memory || i.Op1Kind != OpKind.Register || Written(i) != size || i.SegmentPrefix != Register.None)
                return o;
            var from = i.Op1Register;
            var whole = from.GetFullRegister();
            if (whole == i.MemoryBase.GetFullRegister() || whole == i.MemoryIndex.GetFullRegister())
                return o;
            // the rest of a wide register stays as it is: it may hold a whole vector
            var load = i.Code switch
            {
                Iced.Intel.Code.Mov_rm8_r8 => Iced.Intel.Code.Mov_r8_rm8,
                Iced.Intel.Code.Mov_rm16_r16 => Iced.Intel.Code.Mov_r16_rm16,
                Iced.Intel.Code.Mov_rm32_r32 => Iced.Intel.Code.Mov_r32_rm32,
                Iced.Intel.Code.Mov_rm64_r64 => Iced.Intel.Code.Mov_r64_rm64,
                Iced.Intel.Code.Movss_xmmm32_xmm or Iced.Intel.Code.VEX_Vmovss_m32_xmm or Iced.Intel.Code.Movd_rm32_xmm => Iced.Intel.Code.Pinsrd_xmm_rm32_imm8,
                Iced.Intel.Code.Movsd_xmmm64_xmm or Iced.Intel.Code.VEX_Vmovsd_m64_xmm => Iced.Intel.Code.Movlpd_xmm_m64,
                _ => Iced.Intel.Code.INVALID
            };
            if (load == Iced.Intel.Code.INVALID)
                return o;
            var place = new MemoryOperand(i.MemoryBase, i.MemoryIndex, i.MemoryIndexScale, (long)i.MemoryDisplacement64, i.MemoryDisplSize);
            o.Add(load == Iced.Intel.Code.Pinsrd_xmm_rm32_imm8 ? Instruction.Create(load, from, place, 0) : Instruction.Create(load, from, place));
            var info = new InstructionInfoFactory();
            var since = new HashSet<Register>();
            for (int k = n - 1; k >= 0; k--)
            {
                var q = b.Lines[k];
                if (q.FlowControl != FlowControl.Next)
                    break;
                if (q.RflagsModified == RflagsBits.None)
                {
                    var all = info.GetInfo(q).GetUsedRegisters().ToList();
                    if (Turns(q) && all.Any(r => r.Register.GetFullRegister() == whole) && !all.Any(r => since.Contains(r.Register.GetFullRegister())))
                        o.Insert(1, q);
                    foreach (var r in all)
                        if (r.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite)
                            since.Add(r.Register.GetFullRegister());
                    continue;
                }
                if (q.Mnemonic is not (Mnemonic.Cmp or Mnemonic.Test or Mnemonic.Comiss or Mnemonic.Ucomiss or Mnemonic.Comisd or Mnemonic.Ucomisd or Mnemonic.Vcomiss or Mnemonic.Vucomiss or Mnemonic.Vcomisd or Mnemonic.Vucomisd))
                    break;
                /* it may read a number that never changes, but not one the game has written since */
                bool memory = Enumerable.Range(0, q.OpCount).Any(j => q.GetOpKind(j) == OpKind.Memory);
                if (memory && !(q.IsIPRelativeMemoryOperand || q.MemoryBase == Register.None && q.MemoryIndex == Register.None) || memory && q.MemoryDisplacement64 == i.MemoryDisplacement64)
                    break;
                var used = info.GetInfo(q).GetUsedRegisters().Select(r => r.Register.GetFullRegister()).ToList();
                if (used.Contains(whole) && !used.Any(since.Contains))
                    o.Add(q);
                break;
            }
            return o;
            /* what is shown is often worked out from the register before the number is written: (int)coins. Only what gives the same when it is done twice */
            static bool Turns(in Instruction q)
            {
                for (int j = 0; j < q.OpCount; j++)
                    if (q.GetOpKind(j) == OpKind.Memory)
                        return false;
                return q.Mnemonic is Mnemonic.Mov or Mnemonic.Movaps or Mnemonic.Movups or Mnemonic.Movapd or Mnemonic.Movd or Mnemonic.Movq or Mnemonic.Movsxd or Mnemonic.Cvttss2si or Mnemonic.Cvtss2si or Mnemonic.Cvttsd2si or Mnemonic.Cvtsd2si or Mnemonic.Cvtss2sd or Mnemonic.Cvtsd2ss or Mnemonic.Cvtsi2ss or Mnemonic.Cvtsi2sd or Mnemonic.Cvtps2pd or Mnemonic.Cvtpd2ps or Mnemonic.Cvtdq2ps or Mnemonic.Cvttps2dq or Mnemonic.Vcvttss2si or Mnemonic.Vcvttsd2si;
            }
        }
        /// <summary>Puts the address the instruction is about to write into the first register. Everything else is still as the game had it.</summary>
        byte[] Where(in Instruction i, int into)
        {
            if (i.IsIPRelativeMemoryOperand || i.MemoryBase == Register.None && i.MemoryIndex == Register.None)
                return Assembler.Line($"mov {A}, 0x{(i.IsIPRelativeMemoryOperand ? (long)i.IPRelativeMemoryAddress : (long)i.MemoryDisplacement64) + into:X}", 0, p.Is64);
            var any = i.MemoryBase != Register.None ? i.MemoryBase : i.MemoryIndex;
            if (any.GetSize() != W)
                throw new NotSupportedException("This code writes to a place given in an unusual way.");
            long far = (p.Is64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement32) + into;
            var lea = Instruction.Create(p.Is64 ? Iced.Intel.Code.Lea_r64_m : Iced.Intel.Code.Lea_r32_m, p.Is64 ? Register.RAX : Register.EAX, new MemoryOperand(i.MemoryBase, i.MemoryIndex, i.MemoryIndexScale, far, far == 0 ? 0 : W));
            var o = new Buffer();
            Encoder.Create(p.Is64 ? 64 : 32, o).Encode(lea, 0);
            return o.L.ToArray();
        }

        /// <summary>What counts: of the user's losses and gains, and of everyone else's. 1 leaves it as the game wants it, 0 takes it away.</summary>
        public void Take(double lose, double gain, double othersLose, double othersGain) => p.Write(cell + 8, new[] { lose, gain, othersLose, othersGain }.SelectMany(BitConverter.GetBytes).ToArray());
        /// <summary>Which number is the user's. 0 when it isn't known: then everyone counts as someone else.</summary>
        public void Mine(long at) => p.Write(cell, p.Is64 ? BitConverter.GetBytes(at) : BitConverter.GetBytes((int)at));
        /// <summary>How often the user's number and those of others were about to change since this was put in, and where the last other one lies.</summary>
        public (int mine, int others, long last) Seen => (p.I32(cell + 48), p.I32(cell + 64), p.ReadPtr(cell + 40));
        /// <summary>The last places others' numbers were written to.</summary>
        public List<long> Lately
        {
            get
            {
                var b = p.Read(cell + Ring, Rings * W);
                return Enumerable.Range(0, Rings).Select(i => p.Is64 ? BitConverter.ToInt64(b, i * W) : BitConverter.ToUInt32(b, i * W)).Where(x => x != 0).Distinct().ToList();
            }
        }
        /// <summary>Whose numbers count as others', when only some do. Each stands where its address says, or right after, so that the game finds it at once.</summary>
        public void Others(IEnumerable<long> places)
        {
            var t = new long[Places_ + Spill];
            foreach (var a in places.Distinct().Take(Places_ / 2))
            {
                int i = (int)(a >> 3 & Places_ - 1);
                while (i < t.Length - 1 && t[i] != 0)
                    i++;
                if (i < t.Length - 1)
                    t[i] = a;
            }
            p.Write(cell + Listed, t.SelectMany(x => p.Is64 ? BitConverter.GetBytes(x) : BitConverter.GetBytes((int)x)).ToArray());
        }
        public int Places => sites.Count; public bool Meets(long at, int length) => sites.Any(e => at < e.at + e.now.Length && e.at < at + length);
        public void Set(bool now)
        {
            if (now == on)
                return;
            if (now)
                foreach (var e in sites)
                    p.Journal.Did(e.at, e.was, e.now);
            p.Swap(sites.Select(e => (e.at, now ? e.now : e.was)).ToList());
            if (!now)
                foreach (var e in sites)
                    p.Journal.Undid(e.at);
            on = now;
        }
    }
}
