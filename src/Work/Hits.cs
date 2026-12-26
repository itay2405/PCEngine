using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// Makes a function that is handed damage get more or less of it: a few instructions at its start multiply the value before the function sees it.
    /// The player can have another factor than everyone else, told apart by the object the function works on.
    /// </summary>
    public sealed class Hits
    {
        /// <summary>Which value is the damage: the how-manyeth the machine code takes, and, when that is a record, where in it.</summary>
        public sealed record Amount(int Slot, int Stack, int Offset, Kind Kind, string Name);
        static readonly HashSet<string> sure = new() { "damage", "dmg", "hurt" }, maybe = new() { "amount", "value", "points", "power", "hit", "health", "hp" }, not = new() { "type", "id", "index", "count", "ratio", "rate", "time", "delay", "duration", "force", "radius", "chance", "source", "critical", "crit", "name", "code" };
        static bool Number(Kind k) => k is Kind.Int32 or Kind.Float or Kind.Double;
        static int Fit(string name)
        {
            var w = Cheats.Words(name);
            return w.Any(not.Contains) ? 0 : w.Any(sure.Contains) ? 100 - w.Length : w.Any(maybe.Contains) ? 50 - w.Length : 0;
        }

        /// <summary>The damage a function takes; null when it takes none that can be found.</summary>
        public static Amount Of(IEngine e, bool x64, GameMethod m)
        {
            if (e is not (UnityView or UnrealView or NetView or Paper) || m.Static || m.Abstract || m.Generic || m.Written || m.Wrapper || m.Bare || m.Takes.Count == 0 || !x64 && e is not UnityView)
                return null;
            if (!e.Unreal && m.Gives == Kind.Auto && m.Returns is not ("System.Void" or "void"))
                return null; // a record as the answer moves everything by one, and how depends on the runtime
            var l = new List<(Amount a, int fit)>();
            int stack = 8;
            for (int i = 0; i < m.Takes.Count; i++)
            {
                var (name, type, kind) = m.Takes[i];
                int slot = i + 1;
                string raw = null;
                if (m.Raw != null)
                {
                    slot = m.Raw.FindIndex(r => r.name == name);
                    if (slot < 1)
                        continue;
                    raw = m.Raw[slot].type;
                }
                bool far = raw?.EndsWith("*") == true;
                if (Number(kind) && !far && type?.EndsWith("&") != true)
                    l.Add((new(slot, stack, -1, kind, name), Math.Max(1, Fit(name))));
                else if (kind == Kind.Pointer && !e.Unreal || far && kind == Kind.Auto)
                    try
                    {
                        if (type != null && e.Classes().FirstOrDefault(c => c.Name == type) is { } c && e.Get(c.Id)?.Fields is { } fs)
                            foreach (var f in fs.Where(f => !f.Static && f.Via == 0 && f.Offset >= 0 && f.Names == 0 && Number(f.Kind)))
                                if (Fit(f.Name) is >= 97 and var fit)
                                    l.Add((new(slot, stack, (int)f.Offset, f.Kind, name + "." + f.Name), fit - 5));
                    }
                    catch (BadAddress) { }
                if (!x64 && kind == Kind.Auto)
                    break; /* how much room it takes on the stack isn't known */
                stack += kind is Kind.Double or Kind.Int64 ? 8 : 4;
            }
            var best = l.OrderByDescending(x => x.fit).FirstOrDefault();
            return best.a == null || best.fit <= 1 && l.Count > 1 ? null : best.a;
        }

        readonly Hook hook; public Hits(Proc p, long at, Amount a, double you, double others)
        {
            var code = Code.Decode(p, at, 4000, (int)Math.Clamp(Code.Function(p, at).end - at, 0, 0x8000));
            var first = new List<Instruction>();
            int len = 0;
            foreach (var i in code)
            {
                if (len >= 5)
                    break;
                first.Add(i);
                len += i.Length;
                if (i.FlowControl is FlowControl.Return or FlowControl.UnconditionalBranch)
                    break;
            }
            if (len < 5)
                throw new NotSupportedException("This function is too short to put anything before it.");
            if (code.Any(i => (i.IsJccShortOrNear || i.IsJmpShortOrNear) && (long)i.NearBranchTarget > at && (long)i.NearBranchTarget < at + len))
                throw new NotSupportedException("This function jumps back to its own start, so nothing can be put before it.");
            hook = new Hook(p, at, len, d =>
            {
                // data: the player's object, their factor, everyone else's, the most a whole number may become
                p.Write(d, 0L);
                p.Write(d + 8, you);
                p.Write(d + 0x10, others);
                p.Write(d + 0x18, 2e9);
                p.Write(d + Runs, 0);
                var c = new Asm();
                void I(string line) => c.Raw(Assembler.Line(line, 0, p.Is64));
                bool whole = a.Kind == Kind.Int32;
                string A = p.Is64 ? "rax" : "eax", B = p.Is64 ? "r11" : "ecx", at_ = null, reg = null;
                I($"mov {A}, 0x{d:X}");
                I($"inc dword ptr [{A}+0x{Runs:X}]");
                I($"movsd xmm5, [{A}+8]");
                if (p.Is64)
                    I("cmp rcx, [rax]");
                else
                {
                    I("mov ecx, [esp+4]");
                    I("cmp ecx, [eax]");
                }
                var two = Assembler.Line($"movsd xmm5, [{A}+0x10]", 0, p.Is64);
                c.Raw(0x74, (byte)two.Length).Raw(two); // je past it
                if (p.Is64 && a.Slot < 4)
                {
                    if (a.Offset >= 0)
                    {
                        I($"mov r11, {new[] { "rcx", "rdx", "r8", "r9" }[a.Slot]}");
                        at_ = $"[r11+0x{a.Offset:X}]";
                    }
                    else
                        reg = whole ? new[] { "ecx", "edx", "r8d", "r9d" }[a.Slot] : "xmm" + a.Slot;
                }
                else
                {
                    I($"{(a.Offset >= 0 ? "mov" : "lea")} {B}, [{(p.Is64 ? "rsp" : "esp")}+0x{(p.Is64 ? 8 + 8 * a.Slot : a.Stack):X}]");
                    at_ = $"[{B}+0x{Math.Max(0, a.Offset):X}]";
                }
                string from = reg ?? (a.Kind == Kind.Double ? "qword ptr " : "dword ptr ") + at_;
                I($"{(whole ? "cvtsi2sd" : a.Kind == Kind.Float ? "cvtss2sd" : "movsd")} xmm4, {from}");
                I("mulsd xmm4, xmm5");
                if (whole)
                {
                    I($"minsd xmm4, qword ptr [{A}+0x18]");
                    I("cvttsd2si eax, xmm4");
                    I($"mov {from}, eax");
                }
                else if (a.Kind == Kind.Float)
                {
                    I("cvtsd2ss xmm4, xmm4");
                    I($"movss {from}, xmm4");
                }
                else
                    I($"movsd {from}, xmm4");
                // the instructions the jump takes the place of, written anew for where they are now
                var o = new Bytes();
                if (!BlockEncoder.TryEncode(p.Is64 ? 64 : 32, new InstructionBlock(o, first, (ulong)(d - 0x800 + c.Length)), out var bad, out _))
                    throw new NotSupportedException("The start of this function can't be moved: " + bad);
                return c.Raw(o.ToArray());
            }, keepOriginal: false);
            this.p = p;
        }
        sealed class Bytes : CodeWriter
        {
            readonly List<byte> l = new(); public override void WriteByte(byte v) => l.Add(v); public byte[] ToArray() => l.ToArray();
        }
        const int Runs = 0x20; readonly Proc p; /* how often the function ran since */ public int Ran => p.TryRead(hook.Data + Runs, 4, out var n) ? BitConverter.ToInt32(n) : 0; public void Player(long o) => p.Write(hook.Data, o); public void Set(bool on) => hook.Set(on);
    }
}
