using System;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>What an instruction does, in a sentence.</summary>
    public static class Explain
    {
        public static string Of(Instruction i)
        {
            string Op(int k) => i.OpCount <= k ? "" : i.GetOpKind(k) switch
            {
                OpKind.Register => i.GetOpRegister(k).ToString().ToUpperInvariant(),
                OpKind.Memory => "the " + Size(i.MemorySize) + " at " + Place(i),
                OpKind.NearBranch16 or OpKind.NearBranch32 or OpKind.NearBranch64 => i.NearBranchTarget.ToString("X"),
                _ => Imm(i, k)
            };
            string a = Op(0), b = Op(1), c = Op(2);
            bool toMem = i.OpCount > 0 && i.GetOpKind(0) == OpKind.Memory;
            var m = i.Mnemonic;
            if (i.FlowControl == FlowControl.Return)
                return "Goes back to the code that called this function.";
            if (i.IsCallNear || i.FlowControl is FlowControl.Call)
                return $"Calls the function at {a}, then continues here.";
            if (i.FlowControl == FlowControl.IndirectCall)
                return $"Calls the function whose address is in {a}. Games do this for virtual functions: which one runs depends on the object.";
            if (i.FlowControl == FlowControl.UnconditionalBranch)
                return $"Jumps to {a}.";
            if (i.FlowControl == FlowControl.IndirectBranch)
                return $"Jumps to the address in {a}.";
            if (i.FlowControl == FlowControl.ConditionalBranch)
                return $"Jumps to {a} {When(i.ConditionCode)}. Otherwise goes on with the next line.";
            switch (m)
            {
                case Mnemonic.Mov:
                case Mnemonic.Movss:
                case Mnemonic.Movsd:
                case Mnemonic.Movaps:
                case Mnemonic.Movups:
                case Mnemonic.Movd:
                case Mnemonic.Movq:
                case Mnemonic.Movapd:
                case Mnemonic.Movupd:
                case Mnemonic.Movdqa:
                case Mnemonic.Movdqu:
                case Mnemonic.Vmovss:
                case Mnemonic.Vmovsd:
                case Mnemonic.Vmovups:
                case Mnemonic.Vmovaps:
                    return toMem ? $"Stores {b} into {a}." : $"Copies {b} into {a}.";
                case Mnemonic.Movzx:
                case Mnemonic.Movsx:
                case Mnemonic.Movsxd:
                    return $"Copies {b} into {a}, made wider{(m == Mnemonic.Movzx ? " with zeros" : ", keeping its sign")}.";
                case Mnemonic.Lea:
                    return $"Works out the address {Place(i)} and puts it in {a}. Nothing is read; compilers also use this for quick sums.";
                case Mnemonic.Add:
                case Mnemonic.Addss:
                case Mnemonic.Addsd:
                    return $"Adds {b} to {a}.";
                case Mnemonic.Sub:
                case Mnemonic.Subss:
                case Mnemonic.Subsd:
                    return $"Subtracts {b} from {a}." + (toMem ? " Damage, spending and ammo often look like this." : "");
                case Mnemonic.Inc:
                    return $"Adds 1 to {a}.";
                case Mnemonic.Dec:
                    return $"Takes 1 from {a}.";
                case Mnemonic.Neg:
                    return $"Turns {a} into its negative.";
                case Mnemonic.Mulss:
                case Mnemonic.Mulsd:
                    return $"Multiplies {a} by {b}.";
                case Mnemonic.Imul:
                    return i.OpCount == 3 ? $"Puts {b} times {c} in {a}." : i.OpCount == 2 ? $"Multiplies {a} by {b}." : $"Multiplies by {a}.";
                case Mnemonic.Divss:
                case Mnemonic.Divsd:
                    return $"Divides {a} by {b}.";
                case Mnemonic.Xor:
                case Mnemonic.Xorps:
                case Mnemonic.Pxor:
                    return a == b ? $"Sets {a} to 0." : $"Flips the bits of {a} that are set in {b}. Games also hide values this way.";
                case Mnemonic.And:
                case Mnemonic.Andps:
                    return $"Keeps only the bits of {a} that are also set in {b}.";
                case Mnemonic.Or:
                    return $"Switches on in {a} the bits set in {b}.";
                case Mnemonic.Shl:
                    return $"Shifts {a} left by {b} bits (doubles it each time).";
                case Mnemonic.Shr:
                case Mnemonic.Sar:
                    return $"Shifts {a} right by {b} bits (halves it each time).";
                case Mnemonic.Cmp:
                case Mnemonic.Comiss:
                case Mnemonic.Ucomiss:
                case Mnemonic.Comisd:
                case Mnemonic.Ucomisd:
                    return $"Compares {a} with {b}. A jump right after acts on the answer.";
                case Mnemonic.Test:
                    return a == b ? $"Checks whether {a} is 0. A jump right after acts on the answer." : $"Checks whether {a} and {b} share any bits.";
                case Mnemonic.Push:
                    return $"Saves {a} on the stack.";
                case Mnemonic.Pop:
                    return $"Takes the last saved value off the stack into {a}.";
                case Mnemonic.Nop:
                    return "Does nothing.";
                case Mnemonic.Int3:
                    return "Padding between functions (or a breakpoint).";
                case Mnemonic.Minss:
                case Mnemonic.Minsd:
                    return $"Keeps the smaller of {a} and {b} in {a}. Used to cap a value.";
                case Mnemonic.Maxss:
                case Mnemonic.Maxsd:
                    return $"Keeps the larger of {a} and {b} in {a}. Used to stop a value going below a limit.";
                case Mnemonic.Cvtsi2ss:
                case Mnemonic.Cvtsi2sd:
                case Mnemonic.Cvtdq2ps:
                    return $"Turns the whole number {b} into a decimal one in {a}.";
                case Mnemonic.Cvttss2si:
                case Mnemonic.Cvttsd2si:
                case Mnemonic.Cvtss2si:
                    return $"Turns the decimal number {b} into a whole one in {a}.";
                case Mnemonic.Fld:
                    return $"Loads {a} for decimal maths.";
                case Mnemonic.Fstp:
                case Mnemonic.Fst:
                    return $"Stores the result of decimal maths into {a}.";
                case Mnemonic.Xchg:
                    return $"Swaps {a} and {b}.";
            }
            if (m.ToString().StartsWith("Cmov"))
                return $"Copies {b} into {a}, but only {When(i.ConditionCode)}.";
            if (m.ToString().StartsWith("Set") && i.ConditionCode != ConditionCode.None)
                return $"Sets {a} to 1 {When(i.ConditionCode)}, otherwise to 0.";
            return m.ToString().ToLowerInvariant() + " has no explanation here yet.";
        }
        static string Imm(Instruction i, int k)
        {
            try
            {
                var v = (long)i.GetImmediate(k);
                return v is > -10 and < 10 ? v.ToString() : $"{v} (0x{(v < 0 ? "-" + (-v).ToString("X") : v.ToString("X"))})";
            }
            catch (ArgumentException) { return "a value"; }
        }
        static string Size(MemorySize s) => s switch { MemorySize.Float32 or MemorySize.Packed128_Float32 => "float", MemorySize.Float64 => "double", _ => s.GetSize() switch { 1 => "byte", 2 => "2-byte value", 8 => "8-byte value", 16 => "16 bytes", _ => "value" } };
        static string Place(Instruction i)
        {
            if (i.IsIPRelativeMemoryOperand)
                return i.IPRelativeMemoryAddress.ToString("X");
            var s = i.MemoryBase == Register.None ? "" : i.MemoryBase.ToString();
            if (i.MemoryIndex != Register.None)
                s += (s == "" ? "" : " + ") + i.MemoryIndex + (i.MemoryIndexScale > 1 ? " × " + i.MemoryIndexScale : "");
            long d = (long)i.MemoryDisplacement64;
            if (s == "")
                return d.ToString("X");
            return d == 0 ? s : d > 0 ? $"{s} + {d:X}" : $"{s} - {-d:X}";
        }
        static string When(ConditionCode c) => c switch { ConditionCode.e => "if they were equal (or the result was 0)", ConditionCode.ne => "if they were different (or the result wasn't 0)", ConditionCode.l or ConditionCode.b => "if the first was smaller", ConditionCode.le or ConditionCode.be => "if the first was smaller or equal", ConditionCode.g or ConditionCode.a => "if the first was bigger", ConditionCode.ge or ConditionCode.ae => "if the first was bigger or equal", ConditionCode.s => "if the result was negative", ConditionCode.ns => "if the result wasn't negative", _ => "if the last check says so" };
    }
}
