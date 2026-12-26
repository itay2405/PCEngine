using System;
using System.Collections.Generic;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// Makes a function that works a number out answer more or less of it: at every place where it ends, the number is multiplied on its way out.
    /// Nothing is put on the stack and nothing is called, so errors the game throws and what cleans up after it find everything as it was.
    /// </summary>
    public sealed class Answers
    {
        public static bool Can(IEngine e, GameMethod m) => e is UnityView or NetView or Paper && !m.Abstract && !m.Generic && !m.Written && !m.Wrapper && !m.Bare && m.Returns is "System.Single" or "System.Double" or "System.Int32" or "System.Int64";
        sealed class Bytes : CodeWriter
        {
            public readonly List<byte> L = new(); public override void WriteByte(byte v) => L.Add(v);
        }

        /// <summary>One place where the function ends. A short one jumps through five bytes a longer one near by has to spare.</summary>
        sealed class End
        {
            public Flow.Block B; public int First, Length; public Instruction Ret; public End Through; public bool Lends; public long Code; public long At => (long)B.Lines[First].IP; public bool Grow()
            {
                if (First == 0 || B.Lines[First - 1].FlowControl != FlowControl.Next)
                    return false;
                Length += B.Lines[--First].Length;
                return true;
            }
        }

        readonly Proc p; readonly List<(long at, byte[] was, byte[] now)> ends = new(); bool on; long cave; const int Runs = 0x18; /* how often the function answered since */ public int Ran => p.TryRead(cave + Runs, 4, out var n) ? BitConverter.ToInt32(n) : 0;
        /// <summary>Why a function's answer can't be multiplied; null when it can.</summary>
        public static string Problem(Proc p, long at, Kind kind)
        {
            try
            {
                Ends(p, at, kind);
                return null;
            }
            catch (Exception e) when (e is NotSupportedException or BadAddress) { return e.Message; }
        }
        static List<End> Ends(Proc p, long at, Kind kind)
        {
            if (!p.Is64 && kind == Kind.Int64)
                throw new NotSupportedException("A 32-bit game hands such a big number back in two pieces, which can't be multiplied yet.");
            var flow = Flow.Of(p, null, at, 6000);
            if (flow == null || flow.Cut || flow.Blocks.Count == 0)
                throw new NotSupportedException("The end of this function can't be found.");
            var starts = flow.Blocks.Select(b => b.At).ToHashSet();
            var sites = new List<End>();
            foreach (var b in flow.Blocks)
            {
                var last = b.Lines[^1];
                if (last.IsInvalid)
                    throw new NotSupportedException("Part of this function can't be read.");
                if (last.FlowControl is FlowControl.UnconditionalBranch or FlowControl.ConditionalBranch && !starts.Contains((long)last.NearBranchTarget) || last.FlowControl == FlowControl.IndirectBranch && !flow.Edges.Any(e => e.From == b.Index))
                    throw new NotSupportedException("Another function works out the last part of the answer. Take that one instead.");
                if (last.FlowControl != FlowControl.Return)
                    continue;
                // the jump takes five bytes: the ones that fill the gap behind the function, then what comes before the end
                long end = (long)last.NextIP;
                int gap = 0;
                while (gap < 4 && !starts.Contains(end + gap) && p.TryRead(end + gap, 1, out var x) && x[0] == 0xCC)
                    gap++;
                var e = new End { B = b, First = b.Lines.Count - 1, Length = last.Length + gap, Ret = last };
                while (e.Length < 5 && e.Grow())
                {
                }
                sites.Add(e);
            }
            foreach (var e in sites.Where(e => e.Length < 5).ToList())
            {
                foreach (var x in sites.Where(x => x.Length >= 5 && !x.Lends))
                {
                    while (x.Length < 10 && x.Grow())
                    {
                    }
                    if (x.Length >= 10 && e.Length >= 2 && x.At + 5 - e.At - 2 is >= -128 and <= 127)
                    {
                        e.Through = x;
                        x.Lends = true;
                        break;
                    }
                }
                if (e.Through == null)
                    throw new NotSupportedException("One end of this function is too short to put anything there.");
            }
            if (sites.Count == 0)
                throw new NotSupportedException("This function never comes back.");
            if (sites.Count > 60)
                throw new NotSupportedException("This function ends in too many places.");
            return sites;
        }
        public Answers(Proc p, long at, Kind kind, double by)
        {
            this.p = p;
            var sites = Ends(p, at, kind);
            cave = p.Alloc(0x3000, at);
            long put = cave + 0x40;
            p.Write(cave, by);
            p.Write(cave + 8, (float)by);
            p.Write(cave + 16, kind == Kind.Int64 ? 9e18 : 2147483647.0);
            foreach (var e in sites)
            {
                var move = e.B.Lines.GetRange(e.First, e.B.Lines.Count - 1 - e.First);
                var ret = e.Ret;
                e.Code = put;
                var c = new Asm();
                void I(string line) => c.Raw(Assembler.Line(line, 0, p.Is64));
                if (move.Count > 0)
                {
                    var o = new Bytes();
                    if (!BlockEncoder.TryEncode(p.Is64 ? 64 : 32, new InstructionBlock(o, move, (ulong)put), out var bad, out _))
                        throw new NotSupportedException("The end of this function can't be moved: " + bad);
                    c.Raw(o.L.ToArray());
                }
                bool whole = kind is Kind.Int32 or Kind.Int64;
                string A = p.Is64 ? "r11" : "ecx", R = kind == Kind.Int64 ? "rax" : "eax";
                if (!whole && !p.Is64)
                    c.Raw(0xFF, 0x05).Raw(BitConverter.GetBytes((int)cave + Runs)).Raw(0xDC, 0x0D).Raw(BitConverter.GetBytes((int)cave)); // fmul qword ptr [cave]: 32-bit code hands it back on the old number stack
                else
                {
                    I($"mov {A}, 0x{cave:X}");
                    I($"inc dword ptr [{A}+0x{Runs:X}]");
                    if (kind == Kind.Double)
                        I($"mulsd xmm0, qword ptr [{A}]");
                    else if (kind == Kind.Float)
                        I($"mulss xmm0, dword ptr [{A}+8]");
                    else
                    {
                        I($"cvtsi2sd xmm4, {R}");
                        I($"mulsd xmm4, qword ptr [{A}]");
                        I($"minsd xmm4, qword ptr [{A}+0x10]");
                        I($"cvtsd2si {R}, xmm4");
                    }
                }
                c.Raw(p.Read((long)ret.IP, ret.Length));
                var code = c.Bytes(put);
                if (put + code.Length > cave + 0x3000)
                    throw new NotSupportedException("This function ends in too many places.");
                p.Write(put, code);
                put += code.Length + 15 & ~15L;
            }
            foreach (var e in sites)
            {
                var j = e.Through is { } x ? new Asm().Raw(0xEB, (byte)(x.At + 5 - e.At - 2)) : new Asm().Jmp(e.Code);
                if (sites.Find(s => s.Through == e) is { } guest)
                    j.Jmp(guest.Code);
                while (j.Length < e.Length)
                    j.Raw(0xCC);
                ends.Add((e.At, p.Read(e.At, e.Length), j.Bytes(e.At)));
            }
            p.OnRelease(() => Set(false));
        }
        /// <summary>Whether something was changed where this would change something.</summary>
        public bool Meets(long at, int length) => ends.Any(e => at < e.at + e.now.Length && e.at < at + length);
        public void Set(bool now)
        {
            if (now == on)
                return;
            if (now)
                foreach (var e in ends)
                    p.Journal.Did(e.at, e.was, e.now);
            p.Swap(ends.Select(e => (e.at, now ? e.now : e.was)).ToList());
            if (!now)
                foreach (var e in ends)
                    p.Journal.Undid(e.at);
            on = now;
        }
    }

    public static partial class Cheats
    {
        static readonly HashSet<string> reckon = W("get calc calculate compute current total final modified effective actual adjusted real real base by for of the player value amount stat");
        /// <summary>Numbers a game works out each time it needs them: there is no field to change, but what the function answers can be multiplied.</summary>
        static Idea Worked(IEngine e, GameMethod m, string[] w, string[] cw, bool foe, bool mine, HashSet<string> fields, string full, Func<string, string, string, string, string, string, double, Idea> make, string of, Func<GameMethod, bool> fits)
        {
            if (!Answers.Can(e, m) || w[0] is "set" or "add" or "on" or "default" || Is(cw, noise) || Is(w, W("text ui color colour index id time timer count animation anim camera rotation angular turn audio pitch volume sound text label percent percentage ratio normalized old previous last min display original tooltip preview price cost network net frame")))
                return null;
            var r = w.Where(x => !reckon.Contains(x)).ToArray();
            if (r.Length is 0 or > 4 || fields.Contains(string.Join(" ", w.Where(x => x != "get"))))
                return null;
            double plus = -0.7 * (r.Length - 1);
            Idea It(string group, string title, string by, string more) => fits?.Invoke(m) == false ? null : make(group, title, $"times({Q(full)}, {by})", $"{m.Name} works this out each time the game asks. {more}", m.Name, of, plus);
            string said = Low(Say(r)), who = mine || foe ? "" : " Whoever has a " + Last(m.Owner ?? "") + " gets it, enemies too.";
            bool gun = Is(cw, W("weapon gun attack ability skill spell tower turret projectile"));
            if (foe || Is(w, enemy) && !Is(w, player))
            {
                if (r[^1] == "speed" && !Is(w, W("attack fire reload")))
                    return It("Enemies", "Enemies are slower", "0.5", "Every enemy gets half of it. 0 stops them.");
                if (w.Contains("max") && Is(w, health) || r is ["hp"] or ["health"] && Is(w, W("default base starting max")))
                    return It("Enemies", "Enemies are weaker", "0.3", "Every new enemy gets 0.3 times as much. More than 1 makes it harder.");
                return null;
            }
            if (!mine && !gun && !Is(cw, W("character stats stat attributes motor movement controller buffs modifiers upgrades manager unit vehicle car ship")))
                return null;
            if (Is(w, W("damage")) && Is(w, W("taken received receive incoming take reduction resist resistance fall self")))
                return mine && !Is(w, W("reduction resist resistance")) ? It("Stay alive", "Hits hurt less", "0.2", "0 is no damage at all.") : null;
            if (Is(w, W("rate cooldown delay interval")) && Is(w, W("frames cooldown delay interval")) && (gun || mine) && Is(w, W("attack fire rate shoot shot reload ability skill")))
                return It("Stronger", "Shorter waits: " + said, "0.5", "It is the wait between two, so less is faster." + who);
            if (r[^1] is "speed" or "rate" && Is(w, W("attack fire firing shoot shooting reload swing cast casting")))
                return It("Stronger", "Faster: " + said, "2", "It is doubled." + who);
            if (r[^1] == "speed" && r.All(x => x is "speed" or "max" || move.Contains(x) || x is "forward" or "ground" or "dodge" or "roll" or "swim" or "drive"))
                return It("Movement", "Faster: " + said, "1.5", "It is half as much again. Change the 1.5 to what you like." + who);
            if (r[0] == "jump" && r[^1] is "height" or "force" or "power" or "velocity" or "strength")
                return It("Movement", "Jump higher", "1.5", "It is half as much again." + who);
            if (w.Contains("max") && (Is(w, health) || Is(w, store)) && r.Length < 4)
                return It("Stronger", "More " + said, "2", "It is doubled." + who);
            if (r[^1] is "damage" or "dmg" || r.Length > 1 && r[0] == "damage" && r[^1] is "multiplier" or "modifier" or "bonus")
                return It("Stronger", "More " + said, "3", "It is three times as much." + who);
            if (r[^1] is "chance" && Is(w, W("crit critical drop loot dodge evade evasion block")) || r is ["luck"] || r[^1] is "range" or "radius" && Is(w, W("pickup attack collect magnet loot interact interaction")))
                return It("Stronger", "More " + said, "2", "It is doubled." + who);
            if (r[^1] is "multiplier" or "modifier" or "gain" or "bonus" && Is(w, money))
                return It("Money and experience", "More " + said, "3", "It is three times as much.");
            return null;
        }
    }
}
