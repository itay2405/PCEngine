using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>What names mean while assembling: labels, modules, symbols.</summary>
    public interface INames
    {
        /// <summary>The value of a name, or null when it isn't known.</summary>
        long? Value(string name);
        /// <summary>How many characters at i belong to a name with odd characters in it, like UE4-Win64-Shipping.exe. 0 when none.</summary>
        int Known(string s, int i);
    }

    public class AsmError : Exception
    {
        public AsmError(string s) : base(s) { }
    }

    /// <summary>
    /// Text to machine code, in the syntax the Code view shows. Iced has the encoder but no parser: this reads the operands, then lets the
    /// encoder judge every form the instruction has and keeps the shortest that means exactly what was written.
    /// Numbers are hex, as in every tool of this kind; #100 is decimal, (float)1.5 and (double)1.5 are the bits of a decimal number.
    /// </summary>
    public static class Assembler
    {
        sealed class Nothing : INames
        {
            public long? Value(string n) => null; public int Known(string s, int i) => 0;
        }
        public static readonly INames NoNames = new Nothing();

        static readonly Dictionary<string, Iced.Intel.Code[]> forms = Enum.GetValues<Iced.Intel.Code>().Where(c => c.ToOpCode().IsInstruction).GroupBy(c => c.Mnemonic().ToString().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.ToArray());
        static readonly Dictionary<string, Register> registers = Enum.GetValues<Register>().Where(r => r != Register.None && !r.ToString().StartsWith("DontUse")).SelectMany(r => Spelled(r).Select(n => (n, r))).GroupBy(x => x.n).ToDictionary(g => g.Key, g => g.First().r);
        static IEnumerable<string> Spelled(Register r)
        {
            var n = r.ToString().ToLowerInvariant();
            yield return n;
            if (r is >= Register.R8L and <= Register.R15L)
                yield return n[..^1] + "b";
            if (r == Register.ST0)
                yield return "st";
        }
        static readonly string[] compares = "eq lt le unord neq nlt nle ord eq_uq nge ngt false neq_oq ge gt true eq_os lt_oq le_oq unord_s neq_us nlt_uq nle_uq ord_s eq_us nge_uq ngt_uq false_os neq_os ge_oq gt_oq true_us".Split(' ');
        static readonly Dictionary<string, int> sizes = new() { ["byte"] = 1, ["word"] = 2, ["dword"] = 4, ["fword"] = 6, ["qword"] = 8, ["mmword"] = 8, ["tbyte"] = 10, ["tword"] = 10, ["oword"] = 16, ["xmmword"] = 16, ["ymmword"] = 32, ["zmmword"] = 64 };
        // names other tools write for the same instruction
        static readonly Dictionary<string, string> same = new()
        {
            ["jz"] = "je",
            ["jnz"] = "jne",
            ["jc"] = "jb",
            ["jnae"] = "jb",
            ["jnc"] = "jae",
            ["jnb"] = "jae",
            ["jna"] = "jbe",
            ["jnbe"] = "ja",
            ["jnge"] = "jl",
            ["jnl"] = "jge",
            ["jng"] = "jle",
            ["jnle"] = "jg",
            ["jpe"] = "jp",
            ["jpo"] = "jnp",
            ["setz"] = "sete",
            ["setnz"] = "setne",
            ["setc"] = "setb",
            ["setnc"] = "setae",
            ["setnb"] = "setae",
            ["setna"] = "setbe",
            ["setnbe"] = "seta",
            ["setnge"] = "setl",
            ["setnl"] = "setge",
            ["setng"] = "setle",
            ["setnle"] = "setg",
            ["cmovz"] = "cmove",
            ["cmovnz"] = "cmovne",
            ["cmovc"] = "cmovb",
            ["cmovnc"] = "cmovae",
            ["cmovna"] = "cmovbe",
            ["cmovnbe"] = "cmova",
            ["cmovnge"] = "cmovl",
            ["cmovnl"] = "cmovge",
            ["cmovng"] = "cmovle",
            ["cmovnle"] = "cmovg",
            ["retn"] = "ret",
            ["sal"] = "shl",
            ["fwait"] = "wait",
            ["xlat"] = "xlatb"
        };

        public static bool IsInstruction(string word)
        {
            word = word.ToLowerInvariant();
            return forms.ContainsKey(word) || same.ContainsKey(word) || word is "lock" or "rep" or "repe" or "repz" or "repne" or "repnz" or "nop";
        }
        public static bool IsRegister(string word) => registers.ContainsKey(word.ToLowerInvariant());

        sealed class Operand
        {
            public Register Reg; public bool Mem, Imm; public Register Base, Index, Segment; public int Scale = 1, Size; public long Value; public bool Short, Near;
        }

        /// <summary>One instruction as bytes for this address. Throws AsmError with a reason a person can act on.</summary>
        public static byte[] Line(string text, long at, bool x64, INames names = null)
        {
            names ??= NoNames;
            var s = text.Trim();
            if (s == "")
                return Array.Empty<byte>();
            bool rep = false, repne = false, locked = false;
            string word;
            while (true)
            {
                int sp = s.IndexOfAny(new[] { ' ', '\t' });
                word = (sp < 0 ? s : s[..sp]).ToLowerInvariant();
                if (word == "lock")
                    locked = true;
                else if (word is "rep" or "repe" or "repz")
                    rep = true;
                else if (word is "repne" or "repnz")
                    repne = true;
                else
                {
                    s = sp < 0 ? "" : s[sp..].Trim();
                    break;
                }
                if (sp < 0)
                {
                    word = "";
                    s = "";
                    break;
                }
                s = s[sp..].Trim();
            }
            if (word == "")
                throw new AsmError("A prefix needs an instruction after it.");
            if (same.TryGetValue(word, out var usual))
                word = usual;
            if (word == "ret" && s.StartsWith("far", StringComparison.OrdinalIgnoreCase))
            {
                word = "retf";
                s = s[3..].Trim();
            }
            if (word == "prefetch_exclusive")
                word = "prefetch";
            if (word.Length >= 12 && word[^12..^6] == "pclmul" && word.EndsWith("dq"))
            {
                s += word[^6..^4] == "hq" ? word[^4..^2] == "hq" ? ", 11" : ", 1" : word[^4..^2] == "hq" ? ", 10" : ", 0";
                word = word[..^6] + "qdq";
            }
            if (!forms.ContainsKey(word) && word.Length > 6 && word[^2..] is "ps" or "pd" or "ss" or "sd") // cmpltss a, b is cmpss a, b, 1
            {
                int start = word[0] == 'v' ? 4 : 3, k = start < word.Length - 2 ? Array.IndexOf(compares, word[start..^2]) : -1;
                if (k >= 0 && word[(start - 3)..start] == "cmp" && (k < 8 || word[0] == 'v'))
                {
                    word = word[..start] + word[^2..];
                    s += ", " + k.ToString("X");
                }
            }
            if (!forms.TryGetValue(word, out var codes))
                throw new AsmError($"\"{word}\" isn't an instruction.");
            var ops = Split(s).Select(o => Parse(o, x64, names)).ToArray();
            if (word == "nop" && ops.Length == 1 && ops[0].Imm)
            {
                if (ops[0].Value is < 0 or > 0x1000)
                    throw new AsmError("nop takes a count up to 1000.");
                return Enumerable.Repeat((byte)0x90, (int)ops[0].Value).ToArray();
            }

            if (word[0] == 'f' && ops.Length == 2 && ops.Count(o => o.Mem) == 1)
                ops = ops.Where(o => o.Mem).ToArray(); // "fld st, [x]": the st is only for reading
            if (word[0] == 'f' && ops.Length == 2 && ops[0].Reg.IsST() && ops[1].Reg.IsST() && codes.All(c => c.ToOpCode().OpCount == 1))
                ops = new[] { ops[0].Reg == Register.ST0 && word is not ("fst" or "fstp") ? ops[1] : ops[0] };
            if (word == "nop" && ops.Length == 2)
                codes = forms["reservednop"];
            if (word == "xlatb")
                ops = Array.Empty<Operand>();
            if (word == "imul" && ops.Length == 2 && ops[1].Imm)
                ops = new[] { ops[0], ops[0], ops[1] };
            byte[] best = null;
            int bestSize = -1;
            bool ambiguous = false;
            string why = null;
            var writer = new Buffer();
            foreach (var code in codes)
            {
                var form = code.ToOpCode();
                var given = ops;
                ops = Implied(form, ops, x64);
                if (ops.All(o => o.Imm) && ops.Length > 0 && form.OperandSize == 16)
                {
                    ops = given;
                    continue;
                } // "push 80" pushes a whole slot, never half of one
                try
                {
                    if (form.OpCount != ops.Length || !(x64 ? form.Mode64 : form.Mode32))
                        continue;
                    // a jump written "short" or "near" means that form
                    if (ops.Length == 1 && ops[0].Short && !code.IsJmpShort() && !code.IsJccShort())
                        continue;
                    if (ops.Length == 1 && ops[0].Near && (code.IsJmpShort() || code.IsJccShort()))
                        continue;
                    foreach (var i in Fill(code, form, ops, x64))
                    {
                        var x = i;
                        x.HasLockPrefix = locked;
                        x.HasRepPrefix = rep;
                        x.HasRepnePrefix = repne;
                        writer.Clear();
                        var enc = Encoder.Create(x64 ? 64 : 32, writer);
                        if (!enc.TryEncode(x, (ulong)at, out _, out var err))
                        {
                            why = err;
                            continue;
                        }
                        var b = writer.ToArray();
                        int size = ops.Any(o => o.Mem) ? x.MemorySize.GetSize() : 0;
                        if (!Means(b, at, x64, x, ops))
                            continue;
                        // no size written and forms of different sizes fit: 4 bytes is what people mean, anything else has to be said
                        if (best != null && size != bestSize && size is not (14 or 28 or 94 or 108) && ops.Any(o => o.Mem && o.Size == 0))
                        {
                            ambiguous = true;
                            if (bestSize == 4)
                                continue;
                            if (size == 4)
                            {
                                best = b;
                                bestSize = size;
                                continue;
                            }
                        }
                        if (best == null || b.Length <= best.Length)
                        {
                            best = b;
                            bestSize = size;
                        }
                    }
                }
                finally { ops = given; }
            }
            if (best != null)
            {
                if (ambiguous && bestSize != 4)
                    throw new AsmError("Say how big the value is: byte ptr, word ptr, dword ptr or qword ptr before the bracket.");
                return best;
            }
            // too far for a jump of 5 bytes: the long way, through an address stored right after it
            if (x64 && ops.Length == 1 && ops[0].Imm && !ops[0].Short && word is ("jmp" or "call"))
                return (word == "jmp" ? new byte[] { 0xFF, 0x25, 0, 0, 0, 0 } : new byte[] { 0xFF, 0x15, 2, 0, 0, 0, 0xEB, 8 }).Concat(BitConverter.GetBytes(ops[0].Value)).ToArray();
            if (codes.All(c => c.ToOpCode().OpCount != ops.Length))
                throw new AsmError($"{word} takes {string.Join(" or ", codes.Select(c => c.ToOpCode().OpCount).Distinct().OrderBy(n => n))} operands, not {ops.Length}.");
            if (x64 && ops.Any(o => o.Mem && o.Base == Register.None && o.Index == Register.None))
                throw new AsmError("That address is more than 2 GB away. Put it in a register first.");
            throw new AsmError($"{word} doesn't work with these operands." + (why != null && why.Contains("displacement") ? " The target is too far away." : ""));
        }

        /// <summary>Operands people leave out because the instruction has only one choice: al in stosb, st in fadd, everything in movsb.</summary>
        static Operand[] Implied(OpCodeInfo f, Operand[] ops, bool x64)
        {
            if (ops.Length >= f.OpCount)
                return ops;
            var o = new List<Operand>();
            int next = 0;
            Register di = x64 ? Register.RDI : Register.EDI, si = x64 ? Register.RSI : Register.ESI;
            bool text = Enumerable.Range(0, f.OpCount).Any(k => f.GetOpKind(k) is OpCodeOperandKind.es_rDI or OpCodeOperandKind.seg_rSI or OpCodeOperandKind.seg_rBX_al);
            for (int k = 0; k < f.OpCount; k++)
            {
                int missing = f.OpCount - k - (ops.Length - next);
                var kind = f.GetOpKind(k);
                if (missing <= 0)
                {
                    o.Add(ops[next++]);
                    continue;
                }
                if (next < ops.Length && text && ops[next].Mem && kind is OpCodeOperandKind.es_rDI or OpCodeOperandKind.seg_rSI)
                {
                    o.Add(ops[next++]);
                    continue;
                }
                Operand x = kind switch
                {
                    OpCodeOperandKind.st0 => new Operand { Reg = Register.ST0 },
                    OpCodeOperandKind.sti_opcode when ops.Length == 0 => new Operand { Reg = Register.ST1 },
                    OpCodeOperandKind.es_rDI => new Operand { Mem = true, Base = di },
                    OpCodeOperandKind.seg_rSI => new Operand { Mem = true, Base = si },
                    OpCodeOperandKind.seg_rBX_al => new Operand { Mem = true, Base = x64 ? Register.RBX : Register.EBX, Index = Register.AL },
                    OpCodeOperandKind.al when text => new Operand { Reg = Register.AL },
                    OpCodeOperandKind.ax when text => new Operand { Reg = Register.AX },
                    OpCodeOperandKind.eax when text => new Operand { Reg = Register.EAX },
                    OpCodeOperandKind.rax when text => new Operand { Reg = Register.RAX },
                    OpCodeOperandKind.dx when text => new Operand { Reg = Register.DX },
                    _ => null
                };
                if (x == null)
                    return ops;
                o.Add(x);
            }
            return next == ops.Length ? o.ToArray() : ops;
        }

        /// <summary>Every way to put the operands into this form; the encoder rejects the ones that don't exist.</summary>
        static IEnumerable<Instruction> Fill(Iced.Intel.Code code, OpCodeInfo form, Operand[] ops, bool x64)
        {
            var list = new List<Instruction> { new Instruction { Code = code } };
            for (int k = 0; k < ops.Length; k++)
            {
                var o = ops[k];
                var next = new List<Instruction>();
                foreach (var i0 in list)
                {
                    if (o.Reg != Register.None)
                    {
                        var i = i0;
                        i.SetOpKind(k, OpKind.Register);
                        i.SetOpRegister(k, o.Reg);
                        next.Add(i);
                    }
                    else if (o.Mem)
                    {
                        foreach (var kind in StringOp(form.GetOpKind(k), o, x64))
                        {
                            var i = i0;
                            i.SetOpKind(k, kind);
                            if (o.Segment != Register.None && kind is not (OpKind.MemoryESEDI or OpKind.MemoryESRDI))
                                i.SegmentPrefix = o.Segment;
                            next.Add(i);
                        }
                        foreach (var (b, size) in Reach(o, x64))
                        {
                            var i = i0;
                            i.SetOpKind(k, OpKind.Memory);
                            i.MemoryBase = b;
                            i.MemoryIndex = o.Index;
                            i.MemoryIndexScale = o.Scale;
                            i.MemoryDisplacement64 = (ulong)o.Value;
                            i.MemoryDisplSize = size;
                            if (o.Segment != Register.None)
                                i.SegmentPrefix = o.Segment;
                            next.Add(i);
                        }
                    }
                    else
                        foreach (var kind in Immediates)
                        {
                            if (kind == (x64 ? OpKind.NearBranch32 : OpKind.NearBranch64))
                                continue;
                            var i = i0;
                            i.SetOpKind(k, kind);
                            long v = o.Value;
                            switch (kind)
                            {
                                case OpKind.NearBranch64:
                                    i.NearBranch64 = (ulong)v;
                                    break;
                                case OpKind.NearBranch32:
                                    i.NearBranch32 = (uint)v;
                                    break;
                                case OpKind.Immediate8:
                                    if (v is < -128 or > 255)
                                        continue;
                                    i.Immediate8 = (byte)v;
                                    break;
                                case OpKind.Immediate8_2nd:
                                    if (v is < -128 or > 255)
                                        continue;
                                    i.Immediate8_2nd = (byte)v;
                                    break;
                                case OpKind.Immediate16:
                                    if (v is < short.MinValue or > ushort.MaxValue)
                                        continue;
                                    i.Immediate16 = (ushort)v;
                                    break;
                                case OpKind.Immediate32:
                                    if (v is < int.MinValue or > uint.MaxValue)
                                        continue;
                                    i.Immediate32 = (uint)v;
                                    break;
                                case OpKind.Immediate64:
                                    i.Immediate64 = (ulong)v;
                                    break;
                                case OpKind.Immediate8to16:
                                    if (v is < short.MinValue or > ushort.MaxValue || (short)v is < -128 or > 127)
                                        continue;
                                    i.Immediate8to16 = (short)v;
                                    break;
                                case OpKind.Immediate8to32:
                                    if (v is < int.MinValue or > uint.MaxValue || (int)v is < -128 or > 127)
                                        continue;
                                    i.Immediate8to32 = (int)v;
                                    break;
                                case OpKind.Immediate8to64:
                                    if (v is < -128 or > 127)
                                        continue;
                                    i.Immediate8to64 = v;
                                    break;
                                case OpKind.Immediate32to64:
                                    if (v is < int.MinValue or > int.MaxValue)
                                        continue;
                                    i.Immediate32to64 = v;
                                    break;
                            }
                            next.Add(i);
                        }
                }
                list = next;
            }
            // the size of the memory operand is part of the form, not of the operand
            foreach (var i in list)
            {
                var m = ops.FirstOrDefault(o => o.Mem && o.Size > 0);
                if (m == null || i.MemorySize.GetSize() is var z && (z == m.Size || z == 0))
                    yield return i;
            }
        }
        static readonly OpKind[] Immediates = { OpKind.NearBranch64, OpKind.NearBranch32, OpKind.Immediate8, OpKind.Immediate8_2nd, OpKind.Immediate16, OpKind.Immediate32, OpKind.Immediate64, OpKind.Immediate8to16, OpKind.Immediate8to32, OpKind.Immediate8to64, OpKind.Immediate32to64 };

        /// <summary>The ways to encode one address: relative to the next instruction (64-bit) and absolute.</summary>
        static IEnumerable<(Register, int)> Reach(Operand o, bool x64)
        {
            if (o.Base != Register.None || o.Index != Register.None)
            {
                yield return (o.Base, o.Value == 0 ? 0 : 1);
                if (o.Base == Register.None || o.Value != 0)
                    yield return (o.Base, x64 ? 8 : 4);
                yield break;
            }
            if (!x64)
            {
                yield return (Register.None, 4);
                yield break;
            }
            if (o.Segment is not (Register.GS or Register.FS))
                yield return (Register.RIP, 8);
            yield return (Register.None, 8);
        }

        /// <summary>movsb and friends: their memory operands are fixed.</summary>
        static IEnumerable<OpKind> StringOp(OpCodeOperandKind k, Operand o, bool x64)
        {
            if (o.Index != Register.None || o.Value != 0)
                yield break;
            if (k is OpCodeOperandKind.seg_rSI)
            {
                if (o.Base == Register.RSI)
                    yield return OpKind.MemorySegRSI;
                if (o.Base == Register.ESI)
                    yield return OpKind.MemorySegESI;
            }
            if (k is OpCodeOperandKind.es_rDI)
            {
                if (o.Base == Register.RDI)
                    yield return OpKind.MemoryESRDI;
                if (o.Base == Register.EDI)
                    yield return OpKind.MemoryESEDI;
            }
            if (k is OpCodeOperandKind.seg_rDI)
            {
                if (o.Base == Register.RDI)
                    yield return OpKind.MemorySegRDI;
                if (o.Base == Register.EDI)
                    yield return OpKind.MemorySegEDI;
            }
        }

        /// <summary>Reads the bytes back: the encoder can cut a number that doesn't fit, and that must never go unnoticed.</summary>
        static bool Means(byte[] b, long at, bool x64, in Instruction want, Operand[] ops)
        {
            var d = Decoder.Create(x64 ? 64 : 32, new ByteArrayCodeReader(b), (ulong)at);
            d.Decode(out var i);
            if (i.IsInvalid || i.Length != b.Length || i.OpCount != ops.Length)
                return false;
            for (int k = 0; k < ops.Length; k++)
            {
                var o = ops[k];
                var kind = i.GetOpKind(k);
                if (o.Reg != Register.None)
                {
                    if (kind != OpKind.Register || i.GetOpRegister(k) != o.Reg)
                        return false;
                }
                else if (o.Mem)
                {
                    if (kind == OpKind.Memory && i.IsIPRelativeMemoryOperand)
                    {
                        if (o.Base != Register.None || o.Index != Register.None || (long)i.IPRelativeMemoryAddress != o.Value)
                            return false;
                    }
                    else if (kind == OpKind.Memory && (x64 ? (long)i.MemoryDisplacement64 != o.Value : (uint)i.MemoryDisplacement64 != (uint)o.Value))
                        return false;
                }
                else if (kind is OpKind.NearBranch64 && (long)i.NearBranch64 != o.Value || kind is OpKind.NearBranch32 && i.NearBranch32 != (uint)o.Value)
                    return false;
            }
            return true;
        }

        // ---- reading operands ----

        static List<string> Split(string s)
        {
            var o = new List<string>();
            int depth = 0, from = 0;
            bool quote = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"')
                    quote = !quote;
                else if (quote)
                    continue;
                else if (c is '[' or '(')
                    depth++;
                else if (c is ']' or ')')
                    depth--;
                else if (c == ',' && depth == 0)
                {
                    o.Add(s[from..i].Trim());
                    from = i + 1;
                }
            }
            if (s.Trim() != "")
                o.Add(s[from..].Trim());
            if (o.Any(x => x == ""))
                throw new AsmError("An operand is missing next to a comma.");
            return o;
        }

        static Operand Parse(string s, bool x64, INames names)
        {
            var o = new Operand();
            while (true)
            {
                int sp = s.IndexOfAny(new[] { ' ', '\t', '[' });
                if (sp <= 0)
                    break;
                var w = s[..sp].ToLowerInvariant();
                if (sizes.TryGetValue(w, out var z))
                    o.Size = z;
                else if (w == "short")
                    o.Short = true;
                else if (w is "near" or "long" or "far")
                    o.Near = w != "far";
                else if (w is not ("ptr" or "offset"))
                    break;
                s = s[sp..].Trim();
            }
            var low = s.ToLowerInvariant();
            if (registers.TryGetValue(low, out var r))
            {
                if (!x64 && Only64(r))
                    throw new AsmError($"{low} doesn't exist in a 32-bit game.");
                o.Reg = r;
                return o;
            }
            if (low.StartsWith("st(") && low.EndsWith(")") && registers.TryGetValue("st" + low[3..^1], out r))
            {
                o.Reg = r;
                return o;
            }
            int open = s.IndexOf('['), colon = s.IndexOf(':');
            if (colon == 2 && registers.TryGetValue(low[..2], out var seg) && seg.IsSegmentRegister())
            {
                o.Segment = seg;
                s = s[3..].Trim();
                open = s.IndexOf('[');
                if (open != 0)
                {
                    s = "[" + s + "]";
                    open = 0;
                }
            }
            if (open == 0)
            {
                if (!s.EndsWith("]"))
                    throw new AsmError("A bracket isn't closed.");
                o.Mem = true;
                s = s[1..^1];
                if (s.Length > 3 && s[2] == ':' && registers.TryGetValue(s[..2].ToLowerInvariant(), out seg) && seg.IsSegmentRegister())
                {
                    o.Segment = seg;
                    s = s[3..];
                }
                foreach (var (sign, term) in Terms(s, names))
                {
                    var parts = term.Split('*');
                    Register reg = Register.None;
                    int scale = 1;
                    if (parts.Length == 2)
                    {
                        var (a, b) = (parts[0].Trim().ToLowerInvariant(), parts[1].Trim().ToLowerInvariant());
                        if (registers.ContainsKey(b))
                            (a, b) = (b, a);
                        if (!registers.TryGetValue(a, out reg) || !int.TryParse(b, out scale) || scale is not (1 or 2 or 4 or 8))
                            throw new AsmError($"\"{term}\" isn't a register times 1, 2, 4 or 8.");
                    }
                    else
                        registers.TryGetValue(term.ToLowerInvariant(), out reg);
                    if (reg == Register.None)
                    {
                        o.Value += sign * Number(term, names);
                        continue;
                    }
                    if (sign < 0)
                        throw new AsmError("A register can't be subtracted.");
                    if (!x64 && Only64(reg))
                        throw new AsmError($"{term} doesn't exist in a 32-bit game.");
                    if (parts.Length == 1 && o.Base == Register.None)
                        o.Base = reg;
                    else if (o.Index == Register.None)
                    {
                        o.Index = reg;
                        o.Scale = scale;
                    }
                    else if (o.Base == Register.None && scale == 1)
                        o.Base = reg;
                    else
                        throw new AsmError("An address has at most two registers.");
                }
                if (o.Index is Register.RSP or Register.ESP)
                {
                    if (o.Scale != 1)
                        throw new AsmError("The stack pointer can't be multiplied.");
                    (o.Base, o.Index) = (o.Index, o.Base);
                }
                if (!x64)
                    o.Value = (uint)o.Value;
                return o;
            }
            if (open > 0)
                throw new AsmError($"\"{s[..open].Trim()}\" in front of the bracket isn't understood.");
            o.Imm = true;
            o.Value = Value(s, names);
            return o;
        }
        static bool Only64(Register r) => r.GetSize() == 8 && r.IsGPR64() || r is Register.RIP || r.IsGPR() && r.GetNumber() >= 8 || r is Register.SPL or Register.BPL or Register.SIL or Register.DIL;

        /// <summary>A sum of numbers and names, like game.exe+1A20-8.</summary>
        public static long Value(string s, INames names)
        {
            long v = 0;
            foreach (var (sign, t) in Terms(s, names))
                v += sign * Number(t, names);
            return v;
        }

        static List<(int sign, string text)> Terms(string s, INames names)
        {
            var o = new List<(int, string)>();
            int i = 0, sign = 1;
            bool any = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '+')
                {
                    i++;
                    continue;
                }
                if (c == '-')
                {
                    sign = -sign;
                    i++;
                    continue;
                }
                int from = i, known = c == '"' ? 0 : names.Known(s, i);
                string t;
                if (c == '"')
                {
                    int end = s.IndexOf('"', i + 1);
                    if (end < 0)
                        throw new AsmError("A quote isn't closed.");
                    t = s[(i + 1)..end];
                    i = end + 1;
                }
                else if (known > 0)
                {
                    t = s.Substring(i, known);
                    i += known;
                }
                else
                {
                    int depth = 0;
                    while (i < s.Length && (depth > 0 || s[i] is not ('+' or '-') || i > from && s[i - 1] is 'e' or 'E' && s[from] == '('))
                    {
                        if (s[i] == '(')
                            depth++;
                        if (s[i] == ')')
                            depth--;
                        if (depth == 0 && s[i] == ')' && i + 1 < s.Length && s[i + 1] == '-')
                            i++;
                        i++;
                    }
                    t = s[from..Math.Min(i, s.Length)].Trim();
                }
                o.Add((sign, t));
                sign = 1;
                any = true;
            }
            if (!any)
                throw new AsmError("A value is missing.");
            return o;
        }

        public static long Number(string t, INames names)
        {
            t = t.Trim();
            if (names.Value(t) is { } v)
                return v;
            var c = CultureInfo.InvariantCulture;
            var low = t.ToLowerInvariant();
            if (low.StartsWith("(float)") && float.TryParse(t[7..], NumberStyles.Float, c, out var f))
                return (uint)BitConverter.SingleToInt32Bits(f);
            if (low.StartsWith("(double)") && double.TryParse(t[8..], NumberStyles.Float, c, out var d))
                return BitConverter.DoubleToInt64Bits(d);
            if (low.StartsWith("(int)") && long.TryParse(t[5..], NumberStyles.AllowLeadingSign, c, out var n))
                return n;
            if (t.StartsWith('#') && long.TryParse(t[1..], NumberStyles.AllowLeadingSign, c, out n))
                return n;
            if (t.Length == 3 && t[0] == '\'' && t[2] == '\'')
                return t[1];
            var h = low.StartsWith("0x") ? t[2..] : t.StartsWith('$') ? t[1..] : low.EndsWith("h") ? t[..^1] : t;
            if (ulong.TryParse(h, NumberStyles.AllowHexSpecifier, c, out var u))
                return (long)u;
            throw new AsmError($"\"{t}\" isn't a number, a label or a known name.");
        }

        sealed class Buffer : CodeWriter
        {
            readonly List<byte> b = new(); public override void WriteByte(byte v) => b.Add(v); public void Clear() => b.Clear(); public byte[] ToArray() => b.ToArray();
        }
    }
}
