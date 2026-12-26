using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>
        /// Whether a function's pseudocode does what its instructions say. It is run three times on made-up memory: as the steps of the instructions, after they were made short, and as ifs and loops. Each time it must
        /// change the same things, call the same functions and answer the same. Memory is different after every call, so a value that is read too early or too late shows. Null when all is well.
        /// </summary>
        public static string SameWay(Proc p, Analysis a, long at, Dictionary<long, Shape1> shapes, int times = 16)
        {
            var f = new Lifter(p, a, at, shapes);
            if (f.Flow == null || f.Flow.Cut || f.Flow.Blocks.Count > 3000 || !f.Run())
                return null;
            const long stack = 0x70000000;
            var rubbish = UInt128.MaxValue / 255 * 0xA7;
            bool Left(UInt128 v) => new[] { 4, 8 }.Any(n => v == (rubbish & Ex.Mask(n))) || v == rubbish;
            static bool Mine(long x) => x > stack - 0x10000000 && x < stack + 0x1000;
            static ulong Mix(ulong h, ulong v)
            {
                h = (h ^ v) * 0x9E3779B97F4A7C15;
                return h ^ h >> 29;
            }
            (List<(string what, UInt128[] with)> did, bool end) Try(int seed, int most, bool locals, Action<Machine> run)
            {
                var did = new List<(string, UInt128[])>();
                var mem = new Dictionary<long, byte>();
                var asked = new List<Ex>();
                int calls = 0;
                UInt128 Some(ulong h)
                {
                    h = Mix(h, (ulong)seed);
                    return (h >> 40 & 7) switch
                    {
                        0 or 1 => 0,
                        2 => 1,
                        3 => h >> 50 & 7,
                        4 => UInt128.MaxValue,
                        5 => h & 0xFF,
                        _ => (UInt128)h << 64 | Mix(h, 5)
                    };
                }
                var m = new Machine { Rubbish = rubbish, Frame = stack, Most = most, Unset = v => Some(Mix((ulong)v.Key + 77, (ulong)v.Ver)) };
                m.Read = (x, n) => { UInt128 v = 0; bool still = Mine(x) || f.Fixed(x); if (still && !Mine(x) && p.TryRead(x, n, out var real)) { for (int i = 0; i < n; i++) v |= (UInt128)real[i] << i * 8; return v; } for (int i = 0; i < n; i++) v |= (UInt128)(byte)(Some(Mix((ulong)(x + i & ~3) * 31, still ? 0 : (ulong)calls)) >> (int)(x + i & 3) * 8) << i * 8; for (int i = 0; i < n; i++) if (mem.TryGetValue(x + i, out var b)) v = v & ~((UInt128)255 << i * 8) | (UInt128)b << i * 8; return v & Ex.Mask(n); };
                m.Write = (x, n, v) => { if (locals || !Mine(x)) did.Add(($"{x:X}:{n}", new[] { v & Ex.Mask(n) })); for (int i = 0; i < n; i++) mem[x + i] = (byte)(v >> i * 8); };
                m.Call = (to, with) => { did.Add(($"{to:X}()", with)); return Some(Mix((ulong)to, (ulong)++calls)); };
                m.Named = (e, with) =>
                {
                    if (e.Is(O.Flags))
                    {
                        asked.Add(new Ex { Op = O.Flags, Size = e.Size, Name = e.Name, F = e.F, A = e.A.Select((x, i) => Ex.Num(with[i], x.Size)).ToArray() });
                        return (UInt128)asked.Count;
                    }
                    if (e.Is(O.Cond))
                    {
                        int k = (int)with[0] - 1;
                        if (k < 0 || k >= asked.Count)
                            return (UInt128)((ulong)e.N & 1);
                        var said = Ex.Mk(O.Cond, 1, false, e.N, new[] { asked[k] });
                        if (!said.Is(O.Cond))
                            return Machine.Value(said, _ => null);
                        if (asked[k].Name is "logic" or "result" && (Cc)(int)e.N is Cc.P or Cc.NP)
                            return (UInt128)(System.Numerics.BitOperations.PopCount((uint)(byte)asked[k].A[0].N) & 1 ^ ((Cc)(int)e.N == Cc.P ? 1 : 0));
                        ulong g = 9;
                        foreach (var x in asked[k].A)
                            g = Mix(g, (ulong)x.N);
                        return Mix(g, (ulong)e.N >> 1) >> 20 & 1 ^ (ulong)e.N & 1;
                    }
                    if (e.Name == "flagbits" && (int)with[0] - 1 is >= 0 and var ask && ask < asked.Count && asked[ask] is { Name: "real" } said2)
                    {
                        bool Is(O op) => Machine.Value(Ex.Mk(op, 1, false, 0, said2.A), _ => null) != 0;
                        return Is(O.FNan) ? 0x45u : Is(O.FLt) ? 1u : Is(O.FEq) ? 0x40u : 0u;
                    }
                    ulong h = (ulong)e.Op;
                    foreach (var c in e.Name ?? "")
                        h = Mix(h, c);
                    foreach (var w in with)
                        h = Mix(Mix(h, (ulong)w), (ulong)(w >> 64));
                    if (e.F && e.Op == O.Asm)
                    {
                        did.Add((e.Name, with));
                        h = Mix(h, (ulong)++calls);
                    }
                    return Some(h);
                };
                try
                {
                    run(m);
                    did.Add(("gives", new[] { m.Answer, m.Other }));
                    return (did, true);
                }
                catch (TimeoutException) { return (did, false); }
                catch (Exception e) when (e is NotSupportedException or OverflowException or DivideByZeroException) { return (did, false); }
            }
            static string Say((string what, UInt128[] with) x) => x.what == null ? "nothing" : x.what + " " + string.Join(",", x.with.Select(w => w.ToString("X")));
            string Differs(string stage, int s, (List<(string what, UInt128[] with)> did, bool end) was, (List<(string what, UInt128[] with)> did, bool end) now, Func<UInt128[], UInt128[], bool> same)
            {
                int n = was.end && now.end ? Math.Max(was.did.Count, now.did.Count) : Math.Min(was.did.Count, now.did.Count);
                for (int i = 0; i < n; i++)
                {
                    var x = was.did.ElementAtOrDefault(i);
                    var y = now.did.ElementAtOrDefault(i);
                    if (x.what != y.what || !same(x.with, y.with))
                    {
                        if (times > 100)
                            foreach (var (name, l) in new[] { ("was", was.did), ("now", now.did) })
                            {
                                Console.WriteLine($"-- {name}, {(was.end ? "" : "not ")}ended");
                                foreach (var z in l.Take(i + 6))
                                    Console.WriteLine("  " + Say(z));
                            }
                        return $"{stage} {s}, {i}: {Say(x)} became {Say(y)}";
                    }
                }
                return null;
            }
            // while it is made short, a call loses what it doesn't take and the answer what isn't part of it: what is left must have been there
            var raw = Enumerable.Range(0, times).Select(s => Try(s, 500, false, m => m.Run(f.Parts))).ToList();
            new Tidy(f, p.PtrSize).Run();
            bool void_ = f.Parts.All(q => q.End?.Kind != Step1.K.Return || q.End.E == null);
            bool Part(UInt128 x, UInt128 y) => x == y || Left(x) || Enumerable.Range(0, 16).All(i => (byte)(x >> i * 8) is var had && (had == 0xA7 || had == (byte)(y >> i * 8) || i > 3 && y >> i * 8 == 0)) || new[] { 1, 2, 4, 8 }.Any(n => (x & Ex.Mask(n)) == y);
            for (int s = 0; s < times; s++)
                if (Differs("short", s, raw[s], Try(s, 500, false, m => m.Run(f.Parts)), (x, y) => void_ && y.Length == 2 && x.Length == 2 || y.All(v => x.Any(w => Part(w, v)))) is { } bad)
                    return bad;
            var was = Enumerable.Range(0, times).Select(s => Try(s, 500, true, m => m.Run(f.Parts))).ToList();
            var body = new Structure(f.Parts).Run();
            for (int s = 0; s < times; s++)
                if (Differs("shape", s, was[s], Try(s, 8000, true, m => m.Run(body)), (x, y) => x.SequenceEqual(y)) is { } bad)
                    return bad;
            return null;
        }
        /// <summary>--pseudosteps FILE ADDRESS: the steps of one function as they come from the instructions, and after they were made short.</summary>
        public static int PseudoSteps(string file, long at)
        {
            static string T(Ex e) => e == null ? "-" : e.Op switch
            {
                O.Num => e.I is > -65536 and < 65536 ? e.I.ToString() : e.N.ToString("X"),
                O.Var => V(e.V),
                O.Frame => "&s" + e.Slot.ToString("X"),
                _ => $"{e.Op}{e.Size}{e.Name}{(e.Is(O.Cond) ? ((Cc)(int)e.N).ToString() : "")}({string.Join(", ", e.A.Select(T))})"
            };
            static string V(Va v) => v == null ? "none" : $"{(v.Root.Entry ? "in" : "v")}{v.Root.Key}_{v.Root.Ver}:{v.Root.Size}";
            using var p = new Proc(new Still(file));
            var a = Analysis.Run(p, p.Main);
            var f = new Lifter(p, a, at, null);
            if (!f.Run())
            {
                Console.WriteLine("can't");
                return 1;
            }
            void Show(string what)
            {
                Console.WriteLine($"---- {what}, answer {f.Answer}");
                foreach (var q in f.Parts)
                {
                    Console.WriteLine($"{q.Index} at {q.At:X} from {string.Join(" ", q.Prev)}");
                    foreach (var x in q.Phis)
                        Console.WriteLine($"    {V(x.V)} = one of {string.Join(", ", x.From.Select(V))}");
                    foreach (var s in q.L)
                        Console.WriteLine($"    {s.At:X} {(s.Kind == Step1.K.Store ? $"[{T(s.At_)}]:{s.Size}" : s.V == null ? "do" : V(s.V))} = {T(s.E)}");
                    Console.WriteLine($"    {q.End?.Kind} {T(q.End?.E)} {T(q.End?.At_)} -> {string.Join(" ", q.Next)}");
                }
            }
            Show("steps");
            new Tidy(f, p.PtrSize).Run();
            Show("short");
            Console.WriteLine(SameWay(p, a, at, null, 200) ?? "does the same");
            return 0;
        }
        /// <summary>--pseudostat FILE COUNT OUT: how well the functions of a real game read. Counts what a person wouldn't write, and says where the first ones are.</summary>
        public static int PseudoStat(string file, int count, string to)
        {
            using var p = new Proc(new Still(file));
            var a = Analysis.Run(p, p.Main);
            var seen = new ConcurrentDictionary<string, ConcurrentBag<(string at, int lines)>>();
            int lines = 0, n = 0;
            var text = new ConcurrentBag<(long at, string text)>();
            var wrong = new ConcurrentBag<string>();
            var odd = new (string name, Regex r)[] { ("goto", new(@"\bgoto ")), ("left register", new(@"[(, ](r[abcd]x|r[sd]i|rbp|r\d+|e[abcd]x|e[sd]i|xmm\d+)\b(?!\()")), ("caller's stack", new(@"\bstack_")), ("nothing known", new(@"\?\?|undef")), ("bare instruction", new(@"\b_?_?(cpuid|gs|fs|lock_|rep_)\w*\(")), ("large number", new(@"\b0x[0-9A-F]{8}\b")), ("cast twice", new(@"\(\w+\)\(\w+\)")), ("long line", new(@"^.{180,}", RegexOptions.Multiline)), ("made in pieces", new(@"high|low\(|join\(")), ("unused answer", new(@"^\s+\w+ v\d+ = v\d+;", RegexOptions.Multiline)) };
            int step = Math.Max(1, a.Starts.Length / count);
            Parallel.ForEach(Enumerable.Range(0, a.Starts.Length).Where(i => i % step == 0), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, () => new Dictionary<long, Shape1>(), (i, _, shapes) =>
            {
                long s = a.Base + a.Starts[i];
                using var slow = new System.Threading.Timer(_ => Console.WriteLine($"{s:X} takes long"), null, 15000, -1);
                if (a.Owner(s) != 0 || a.IsLibrary(s))
                    return shapes;
                var o = Pseudo.Of(p, a, s, new Known { Name = a.Name, Text = at => a.StringAt(at)?.Text }, shapes);
                System.Threading.Interlocked.Increment(ref n);
                var t = o.ToString();
                System.Threading.Interlocked.Add(ref lines, o.Lines.Count);
                text.Add((s, t));
                void Say(string what) => seen.GetOrAdd(what, _ => new()).Add((s.ToString("X"), o.Lines.Count));
                if (o.Body == null)
                {
                    Say(o.Why);
                    return shapes;
                }
                if (o.Fuzzy)
                    Say("instructions only named");
                foreach (var (name, r) in odd)
                    if (r.IsMatch(t))
                        Say(name);
                string other;
                try
                {
                    other = SameWay(p, a, s, shapes);
                }
                catch (Exception e) { other = e.GetType().Name + " " + e.Message; }
                if (other != null)
                {
                    Say("DOES SOMETHING ELSE");
                    wrong.Add($"{s:X} {other}");
                }
                return shapes;
            }, _ => { });
            using var w = new StreamWriter(to);
            w.WriteLine($"{Path.GetFileName(file)}: {n} of {a.Starts.Length} functions, {lines} lines");
            foreach (var (k, l) in seen.OrderByDescending(x => x.Value.Count))
                w.WriteLine($"{l.Count * 100.0 / n,5:0.0}% {k}: {string.Join(" ", l.OrderBy(x => x.lines).ThenBy(x => x.at).Take(12).Select(x => x.at))}");
            w.WriteLine();
            foreach (var x in wrong.OrderBy(x => x).Take(40))
                w.WriteLine("  " + x);
            w.WriteLine();
            foreach (var (at, t) in text.OrderBy(x => x.at))
                w.WriteLine($"== {at:X}\n{t}\n");
            return 0;
        }
    }
}
