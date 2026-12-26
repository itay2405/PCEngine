using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>Every change to a number, let through in part: the user's own and everyone else's, in the game's own code.</summary>
        static void SteerTest(Proc p, Practice g)
        {
            long hp = g.Player + (p.Is64 ? 12 : 8), gold = g.Player + (p.Is64 ? 0x40 : 0x34), xp = g.Player + (p.Is64 ? 0x48 : 0x38);
            // what writes a value, as the debugger sees it while the game does something
            List<Steer.Line> Writers(long at, int size, params string[] does)
            {
                using var d = new Debugger(p);
                var w = d.Add(at, size, Watch.Write);
                foreach (var x in does)
                    g.Do(x);
                for (int i = 0; i < 40 && w.Touches.IsEmpty; i++)
                    Thread.Sleep(25);
                Thread.Sleep(60);
                return w.Touches.Values.Select(t => { var i = Code.Before(p, t.Ip, t.Last, at); return new Steer.Line((long)i.IP, (int)(at - Code.Address(i, t.Last))); }).ToList();
            }
            g.Do("n");
            hp = g.Player + (p.Is64 ? 12 : 8);
            gold = At(Kind.Int32, 250);
            long At(Kind k, double v)
            {
                for (long a = hp + 4; a < g.Player + 0x90; a += 4)
                    if (Values.Number(k, p.Read(a, Values.Size(k))) == v)
                        return a;
                return 0;
            }
            var hurt = Writers(hp, 4, "h5", "h-5", "h999", "h-100");
            Check("health is written in some places", hurt.Count >= 1, string.Join(" ", hurt.Select(x => x.At.ToString("X") + "+" + x.Into)));
            double Hp() => p.F32(hp);
            g.Do("n");
            hp = g.Player + (p.Is64 ? 12 : 8);
            var s = new Steer(p, hurt, Kind.Float);
            s.Mine(hp);
            s.Set(true);
            g.Do("h30");
            Check("in place, nothing is different", Hp() == 70, Hp() + "");
            Check("and it counts", s.Seen.mine == 1, s.Seen + "");
            s.Take(0, 1, 1, 1);
            g.Do("h30");
            Check("never goes down", Hp() == 70, Hp() + "");
            g.Do("h-10");
            Check("but still up", Hp() == 80, Hp() + "");
            s.Take(0.5, 1, 1, 1);
            g.Do("h30");
            Check("half of it", Hp() == 65, Hp() + "");
            s.Take(1, 3, 1, 1);
            g.Do("h-5");
            Check("three times up", Hp() == 80, Hp() + "");
            s.Take(0, 0, 1, 1);
            g.Do("h-5");
            g.Do("h5");
            Check("nothing at all", Hp() == 80, Hp() + "");
            s.Take(10, 1, 1, 1);
            g.Do("h9");
            Check("ten times, but not below nothing", Hp() == 0, Hp() + "");
            s.Take(0, 1, 1, 1);
            s.Mine(0);
            g.Do("h-50");
            g.Do("h20");
            Check("somebody else's isn't touched", Hp() == 30, Hp() + "");
            Check("but seen", s.Seen.others >= 2 && s.Seen.last == hp, s.Seen + " " + hp);
            s.Take(1, 1, 2, 1);
            g.Do("h10");
            Check("others lose twice", Hp() == 10, Hp() + "");
            s.Set(false);
            g.Do("h-40");
            g.Do("h10");
            Check("taken out, the game is itself", Hp() == 40, Hp() + "");
            // whole numbers and a double
            gold = At(Kind.Int32, g.Gold);
            if (gold == 0)
            {
                Check("gold is there", false);
                return;
            }
            var earn = Writers(gold, 4, "g7");
            var e = new Steer(p, earn, Kind.Int32);
            e.Mine(gold);
            e.Take(1, 5, 1, 1);
            e.Set(true);
            int had = p.I32(gold);
            g.Do("g7");
            Check("gold five times", p.I32(gold) == had + 35, $"{had} {p.I32(gold)}");
            g.Do("g-7");
            Check("spending is as ever", p.I32(gold) == had + 28);
            e.Take(1, 1e12, 1, 1);
            g.Do("g1");
            Check("no more than fits", p.I32(gold) == int.MaxValue, p.I32(gold) + "");
            e.Set(false);
            p.Write(gold, had);
            for (xp = gold + 4 & ~7L; xp < gold + 24 && !(p.F64(xp) is > 1 and < 1e7); xp += 4)
            {
            }
            var learn = Writers(xp, 8, "g4");
            var x2 = new Steer(p, learn, Kind.Double);
            x2.Mine(xp);
            x2.Set(true);
            double x0 = p.F64(xp);
            g.Do("g4");
            double one = p.F64(xp) - x0;
            x2.Take(1, 2.5, 1, 1);
            x0 = p.F64(xp);
            g.Do("g4");
            Check("a double two and a half times", one > 0 && Math.Abs(p.F64(xp) - x0 - 2.5 * one) < 1e-9, $"{one} {p.F64(xp) - x0}");
            x2.Set(false);
            // what is only shown is worked out from the real number, in the same object and from another one
            g.Do("w100");
            long shown = 0;
            using (var look = new Scanner(p))
            {
                var none = CancellationToken.None;
                look.First(Kind.Auto, Match.Exact, "100", null, null, none);
                foreach (var n in new[] { 7, 23, 41 })
                {
                    g.Do("w" + n);
                    look.Next(Match.Exact, g.Gold.ToString(), null, null, none);
                }
                var all = look.Take(300);
                var set = all.Select(h => h.At).ToHashSet();
                var study = Analysis.Run(p, p.Main);
                long Of(long at) => Writers(at, 4, "w3").Select(l => Copies.Source(Pseudo.Of(p, study, study.Function(l.At).start), p, l.At, at, set, to => Pseudo.Of(p, study, to))).FirstOrDefault();
                var real = all.Where(h => h.Kind == Kind.Float && p.I32(h.At + 4) == g.Gold).Select(h => h.At).FirstOrDefault();
                shown = real + 4;
                var others = all.Where(h => h.Kind == Kind.Int32 && h.At != shown).ToList();
                Check("a coin purse and its copies", real != 0 && others.Count > 0, $"{all.Count} places");
                Check("a copy in the same object", Of(shown) == real, $"{Of(shown):X}, not {real:X}");
                Check("a copy in another object", others.Any(h => Of(h.At) == real), string.Join(" ", others.Select(h => $"{h.At:X}:{Of(h.At):X}")) + (others.Any(h => Of(h.At) == real) ? "" : string.Concat(others.SelectMany(h => Writers(h.At, 4, "w3")).Select(l => "\n" + Pseudo.Of(p, study, study.Function(l.At).start)))));
                Check("the real one is no copy", Of(real) == 0, $"{Of(real):X}");
                set.Remove(real);
                Check("nothing is said without having watched both", Of(shown) == 0);
                var pay = new Steer(p, Writers(real, 4, "w3"), Kind.Float);
                pay.Mine(real);
                pay.Take(1, 5, 1, 1);
                pay.Set(true);
                int sees = p.I32(shown);
                g.Do("w10");
                Check("what is shown goes along at once", p.F32(real) == sees + 50 && p.I32(shown) == sees + 50, $"{sees}: {p.F32(real)} {p.I32(shown)}");
                pay.Set(false);
            }
            // ammo, in an object of its own, under load and with switching while it runs
            long ammo = g.AmmoAt;
            var fire = Writers(ammo, 4, "f");
            var a = new Steer(p, fire, Kind.Int32);
            a.Mine(ammo);
            a.Take(0, 1, 1, 1);
            a.Set(true);
            int left = p.I32(ammo);
            for (int i = 0; i < 60; i++)
            {
                g.Do("f");
                if (i % 10 == 9)
                {
                    a.Set(false);
                    a.Set(true);
                }
            }
            Check("sixty shots cost nothing", p.I32(ammo) == left, $"{left} {p.I32(ammo)}");
            a.Set(false);
            g.Do("f");
            Check("the next one does", p.I32(ammo) < left);
            // the ways a game asks whether somebody died: the register it wrote from, before or after the write, and what the subtraction left behind
            long hold = p.Alloc(0x100, 0, true);
            foreach (var (name, k, body, write) in new (string, Kind, string[], int)[]
            {
                ("the register, after the write", Kind.Int32, new[] { "mov eax, [C]", "sub eax, edx", "mov [C], eax", "test eax, eax", "?8E" }, 2), ("the register, before it", Kind.Int32, new[] { "mov eax, [C]", "sub eax, edx", "test eax, eax", "mov [C], eax", "?8E" }, 3), ("the subtraction itself", Kind.Int32, new[] { "sub dword ptr [C], edx", "nop", "nop", "nop", "?8E" }, 0),
                ("a short number", Kind.Int16, new[] { "movsx eax, word ptr [C]", "sub eax, edx", "mov word ptr [C], ax", "test ax, ax", "?8E" }, 2), ("a float, after the write", Kind.Float, new[] { "cvtsi2ss xmm2, edx", "movss xmm1, dword ptr [C]", "subss xmm1, xmm2", "movss dword ptr [C], xmm1", "xorps xmm3, xmm3", "comiss xmm1, xmm3", "?86" }, 3), ("a float, before it", Kind.Float, new[] { "cvtsi2ss xmm2, edx", "movss xmm1, dword ptr [C]", "xorps xmm3, xmm3", "subss xmm1, xmm2", "comiss xmm1, xmm3", "movss dword ptr [C], xmm1", "?86" }, 5),
                ("a double, before it", Kind.Double, new[] { "cvtsi2sd xmm2, edx", "movsd xmm1, qword ptr [C]", "xorps xmm3, xmm3", "subsd xmm1, xmm2", "ucomisd xmm1, xmm3", "movsd qword ptr [C], xmm1", "?86" }, 5),
            })
            {
                long page = p.Alloc(0x1000, p.Main.Base), fn = page + 0x40, line = 0;
                p.Write(page, Enumerable.Repeat((byte)0xCC, 0x200).ToArray());
                int n = 0;
                var code = PCEngine.Asm.Marked(fn, (c, to, mark) =>
                {
                    void L(string t) => c.Raw(Assembler.Line(t, fn + c.Length, p.Is64));
                    n = 0;
                    if (!p.Is64)
                    {
                        L("mov ecx, [esp+4]");
                        L("mov edx, [esp+8]");
                    }
                    foreach (var t in body)
                    {
                        if (n++ == write)
                            line = fn + c.Length;
                        if (t[0] == '?')
                            c.Rel(to("dead"), 0x0F, Convert.ToByte(t[1..], 16));
                        else
                            L(t.Replace("[C]", p.Is64 ? "[rcx]" : "[ecx]"));
                    }
                    L("mov eax, 1");
                    L("ret");
                    mark("dead");
                    L("xor eax, eax");
                    L("ret");
                }).Bytes(fn);
                p.Write(fn, code);
                void Hold(double v) => p.Write(hold, k switch
                {
                    Kind.Float => BitConverter.GetBytes((float)v),
                    Kind.Double => BitConverter.GetBytes(v),
                    Kind.Int16 => BitConverter.GetBytes((short)v),
                    _ => BitConverter.GetBytes((int)v)
                });
                double Held() => Values.Number(k, p.Read(hold, Values.Size(k)));
                bool Lives(int hit) => (int)p.Call(fn, hold, hit) == 1;
                Hold(100);
                bool own = Lives(30) && !Lives(500);
                var t2 = new Steer(p, new[] { new Steer.Line(line, 0) }, k);
                t2.Mine(hold);
                t2.Set(true);
                Hold(100);
                bool same = Lives(30) && Held() == 70 && !Lives(500);
                t2.Take(0, 1, 1, 1);
                Hold(100);
                bool lives = Lives(500) && Held() == 100 && Lives(30);
                t2.Take(1, 1, 10, 1);
                t2.Mine(0);
                Hold(100);
                bool falls = !Lives(30);
                t2.Set(false);
                Hold(100);
                Check($"a blow that would kill: {name}", own && same && lives && falls && Lives(30) && !Lives(500), $"own {own}, same {same}, lives {lives}, others fall at once {falls}");
            }
            // one small function takes from everything: only who called it tells a wound from being out of breath
            long d0 = p.Export(p.Main, "g_dummies"), d1 = d0 + 104;
            Steer.Line shared;
            Touch seen;
            using (var d = new Debugger(p))
            {
                var w = d.Add(d0, 4, Watch.Write);
                g.Do("t0");
                g.Do("t0");
                seen = w.Touches.Values.FirstOrDefault(t => t.Up >= 0);
                Check("a function that serves all says who called", seen != null && seen.From.Count == 1, string.Join(" ", w.Touches.Values.Select(t => $"{t.Ip:X} up {t.Up} from {string.Join(",", t.From.Keys.Select(x => x.ToString("X")))}")));
                if (seen == null)
                    return;
                shared = new Steer.Line((long)Code.Before(p, seen.Ip, seen.Last, d0).IP, 0) { Up = seen.Up.Value, From = seen.From.Keys.ToArray() };
            }
            int Of4(long a) => p.I32(a);
            foreach (long one4 in new[] { d0, d0 + 4, d1, d1 + 4 })
                p.Write(one4, BitConverter.GetBytes(100));
            var t3 = new Steer(p, new[] { shared }, Kind.Int32);
            t3.Mine(d0);
            t3.Take(0, 1, 5, 1);
            t3.Set(true);
            for (int i = 0; i < 4; i++)
                g.Do("t" + i);
            Check("and only such changes count", Of4(d0) == 100 && Of4(d1) == 50 && Of4(d0 + 4) == 90 && Of4(d1 + 4) == 90, $"life {Of4(d0)} {Of4(d1)}, breath {Of4(d0 + 4)} {Of4(d1 + 4)}");
            t3.Set(false);
            // and when no caller tells them apart, only named places count
            foreach (long one5 in new[] { d0, d0 + 4, d1, d1 + 4 })
                p.Write(one5, BitConverter.GetBytes(100));
            t3 = new Steer(p, new[] { shared with { From = null } }, Kind.Int32, null, true);
            t3.Mine(d0);
            t3.Take(0, 1, 5, 1);
            t3.Others(new[] { d1, d1 + 4 * 5, 0x7FFF0000L });
            t3.Set(true);
            for (int i = 0; i < 4; i++)
                g.Do("t" + i);
            Check("only the named ones count as others", Of4(d0) == 100 && Of4(d1) == 50 && Of4(d0 + 4) == 90 && Of4(d1 + 4) == 90 && t3.Lately is [var late] && late == d1, $"life {Of4(d0)} {Of4(d1)}, breath {Of4(d0 + 4)} {Of4(d1 + 4)}, lately {string.Join(" ", t3.Lately.Select(x => x.ToString("X")))}");
            t3.Set(false);
            try
            {
                _ = new Steer(p, new[] { new Steer.Line(p.Main.Base + 0x10, 0) }, Kind.Int32);
                Check("not where there is no code", false);
            }
            catch (Exception x) when (x is NotSupportedException or BadAddress) { Check("not where there is no code", true, x.Message); }
        }
    }
}
