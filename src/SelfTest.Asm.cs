using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>Real code to text and back: the new bytes must read exactly like the old ones.</summary>
        static void Asm(Proc p, Practice g)
        {
            string Hex(byte[] b) => string.Join(" ", b.Select(x => x.ToString("X2")));
            void Is(string text, string bytes, long at = 0x140001000)
            {
                string got;
                try
                {
                    got = Hex(Assembler.Line(text, at, p.Is64));
                }
                catch (AsmError e) { got = e.Message; }
                Check(text, got == bytes, got);
            }
            void Refused(string text)
            {
                try
                {
                    Check(text + " refused", false, Hex(Assembler.Line(text, 0x140001000, p.Is64)));
                }
                catch (AsmError e) { Check(text + " refused", true, e.Message); }
            }
            if (p.Is64)
            {
                Is("mov eax, 5", "B8 05 00 00 00");
                Is("mov rax, 5", "48 C7 C0 05 00 00 00");
                Is("mov [rax], 5", "C7 00 05 00 00 00");
                Is("mov byte ptr [rax], 5", "C6 00 05");
                Is("mov rax, 1122334455667788", "48 B8 88 77 66 55 44 33 22 11");
                Is("mov [rbx+7C], (float)100", "C7 43 7C 00 00 C8 42");
                Is("add dword ptr [rcx+rdx*4-8], #16", "83 44 91 F8 10");
                Is("jmp 140001010", "EB 0E");
                Is("jz near 140001010", "0F 84 0A 00 00 00");
                Is("mov eax, [140002000]", "8B 05 FA 0F 00 00");
                Is("mov rax, gs:[58]", "65 48 8B 04 25 58 00 00 00");
                Is("jmp 7FF000000000", "FF 25 00 00 00 00 00 00 00 00 F0 7F 00 00");
                Is("rep movsb byte ptr [rdi], byte ptr [rsi]", "F3 A4");
                Is("nop 3", "90 90 90");
                Is("mulss xmm0, [rsp+20]", "F3 0F 59 44 24 20");
                Is("cmp eax, FFFFFFFF", "83 F8 FF");
                Is("push 80", "68 80 00 00 00");
                Is("movsb", "A4");
                Is("stosd", "AB");
                Is("cmpltss xmm0, xmm1", "F3 0F C2 C1 01");
                Is("mov r9b, 1", "41 B1 01");
                Is("movsd xmm0, [rax]", "F2 0F 10 00");
                Is("lock inc dword ptr [rcx]", "F0 FF 01");
                Refused("mov eax, 123456789");
                Refused("movzx eax, [rcx]");
                Refused("mov [rax], [rbx]");
                Refused("bananas 5");
                Refused("mov eax, banana");
                Refused("add rax, 11223344556677");
                Refused("mov eax");
                Refused("mov eax, [rbx");
                Refused("mov al, 1FF");
                Refused("jmp short 7FF000000000");
            }
            else
            {
                Is("mov eax, [402000]", "A1 00 20 40 00", 0x401000);
                Is("mov ecx, [402000]", "8B 0D 00 20 40 00", 0x401000);
                Is("push 5", "6A 05", 0x401000);
                Is("jmp 401000", "EB FE", 0x401000);
                Refused("mov rax, 5");
                Refused("mov r8d, 5");
            }

            var junk = new[] { "data16", "addr16", "bnd ", "hint-", "es:[", "fs:[0x7", "gs:[0x7", "[si", "[di", "[bx", "[bp", "notrack", "prefetch_e", "xacquire", "xrelease", "fpuenv", "fstpnce" }; // only seen where data is read as code
            foreach (var m in new[] { p.Main, p.Mod("ntdll.dll"), p.Mod("kernelbase.dll"), p.Mod("ucrtbase.dll"), p.Mod("gdi32full.dll") }.Where(m => m != null))
            {
                // every different shape of instruction, from the starts of real functions
                var img = p.Image(m);
                var bad = new List<string>();
                var seen = new HashSet<string>();
                int n = 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var r in p.Map().Where(r => r.Module?.Base == m.Base && r.Code))
                    for (long at = r.Base; at < r.Base + r.Size && clock.ElapsedMilliseconds < 6000;)
                    {
                        var list = Code.Decode(p, at, 4000);
                        if (list.Count == 0)
                            break;
                        foreach (var i in list)
                        {
                            at = (long)i.NextIP;
                            if (i.IsInvalid || i.Op0Kind is Iced.Intel.OpKind.FarBranch16 or Iced.Intel.OpKind.FarBranch32)
                                continue;
                            var text = Code.Text(i);
                            if (junk.Any(text.Contains))
                                continue;
                            if (!seen.Add(i.Code + " " + i.Op0Kind + i.Op1Kind + i.Op2Kind + i.MemoryBase + i.MemoryIndex + i.MemoryDisplSize + i.Op0Register + i.Op1Register))
                                continue;
                            n++;
                            string back;
                            try
                            {
                                var b = Assembler.Line(text, (long)i.IP, p.Is64);
                                var d = Iced.Intel.Decoder.Create(p.Is64 ? 64 : 32, new Iced.Intel.ByteArrayCodeReader(b), i.IP);
                                d.Decode(out var j);
                                back = Code.Text(j).Replace("short ", "");
                            }
                            catch (AsmError e) { back = e.Message; }
                            if (back != text.Replace("short ", "") && back.Replace("st(0)", "st") != text.Replace("st(0)", "st"))
                                bad.Add(text + "  >  " + back);
                        }
                    }
                Check($"{m.Name}: text and back", bad.Count == 0, $"{n} shapes in {clock.ElapsedMilliseconds} ms, {bad.Count} wrong" + string.Concat(bad.Take(9).Select(b => "\n      " + b)));
            }
        }

        static void ScriptTest(Proc p, Practice g)
        {
            var names = new Symbols(p);
            long hurt = names.Value(p.Main.Name + "!HurtEntity") ?? 0;
            Check("export by name", hurt != 0);
            var before = p.Read(hurt, 64);
            float Health() => p.F32(g.Player + (p.Is64 ? 0xC : 8));
            string Bytes(int n) => string.Join(" ", p.Read(hurt, n).Select(b => b.ToString("X2")));
            int len = 0;
            foreach (var i in Code.Decode(p, hurt, 8))
            {
                if (len >= 5)
                    break;
                len += i.Length;
            }
            string Refuse(string t)
            {
                try
                {
                    new Script(p, names, t).Enable();
                    return null;
                }
                catch (ScriptError e) { return e.Message; }
            }

            // no damage, the short way
            var ret = p.Is64 ? "ret" : Code.Decode(p, hurt, 400).First(i => i.Mnemonic == Iced.Intel.Mnemonic.Ret) is var r && r.OpCount > 0 ? Code.Text(r) : "ret";
            var god = new Script(p, names, $"[ENABLE]\naobscanmodule(HURT,{p.Main.Name},{Bytes(24)})\nHURT:\n  {ret}\nregistersymbol(HURT)\n[DISABLE]\nunregistersymbol(HURT)");
            float h0 = Health();
            g.Do("h7");
            float h1 = Health();
            god.Enable();
            g.Do("h7");
            float h2 = Health();
            Check("script stops damage", h1 < h0 && h2 == h1, $"{h0} > {h1} > {h2}");
            Check("symbol registered", names.Value("HURT") == hurt);
            god.Disable();
            g.Do("h7");
            Check("off again", Health() < h2 && p.Read(hurt, 64).SequenceEqual(before) && names.Value("HURT") == null);

            // a detour with memory, labels, data and a jump back
            string hook = $"""
                // counts hits, then does what the game did
                define(SPOT,{p.Main.Name}+{hurt - p.Main.Base:X})
                [ENABLE]
                assert(SPOT, {Bytes(5)})
                alloc(newmem,$1000,SPOT)
                label(code)
                label(back)
                newmem:
                  push {(p.Is64 ? "rax" : "eax")}
                  {(p.Is64 ? "lea rax, [count]" : "mov eax, count")}
                  add dword ptr [{(p.Is64 ? "rax" : "eax")}], 1
                  cmp dword ptr [{(p.Is64 ? "rax" : "eax")}], #1000
                  jl @f
                  mov dword ptr [{(p.Is64 ? "rax" : "eax")}], 0
                @@:
                  pop {(p.Is64 ? "rax" : "eax")}
                code:
                  db {Bytes(len)}
                  jmp back
                count:
                  dd 0
                SPOT:
                  jmp newmem
                  nop {len - 5}
                back:
                registersymbol(count)
                [DISABLE]
                SPOT:
                  db {Bytes(len)}
                """;
            Check("script checks out", Script.Check(p, names, hook) == null, Script.Check(p, names, hook) ?? "");
            Check("checking changes nothing", p.Read(hurt, 64).SequenceEqual(before));
            var s = new Script(p, names, hook);
            for (int round = 0; round < 3; round++)
            {
                h0 = Health();
                s.Enable();
                for (int i = 0; i < 5; i++)
                    g.Do("h1");
                int n = p.I32(names.Value("count") ?? 0);
                Check("detour counts", n == 5 && Health() == h0 - 5, $"{n} hits, {h0} > {Health()}");
                s.Disable();
                Check("game as before", p.Read(hurt, 64).SequenceEqual(before));
            }

            // a careless script: nothing in its [DISABLE]
            var careless = new Script(p, names, $"[ENABLE]\n{hurt:X}:\nnop 3\n[DISABLE]\n");
            careless.Enable();
            Check("careless script on", p.U8(hurt) == 0x90);
            careless.Disable();
            Check("put back anyway", p.Read(hurt, 64).SequenceEqual(before));

            var room = new Script(p, names, $"[ENABLE]\nalloc(room,$100,{hurt:X})\nregistersymbol(room)\nroom:\nnop 3\nresb 2\nalign 10 CC\ndb 77\nalign 8\nresd 2 11\ndb 99\n[DISABLE]\nunregistersymbol(room)\ndealloc(room)");
            room.Enable();
            var laid = string.Join(" ", p.Read(names.Value("room") ?? 0, 33).Select(b => b.ToString("X2")));
            room.Disable();
            Check("room and even addresses", laid == "90 90 90 00 00 CC CC CC CC CC CC CC CC CC CC CC 77 00 00 00 00 00 00 00 11 11 11 11 11 11 11 11 99", laid);
            foreach (var (what, t, says) in new[] { ("too much room", $"{hurt:X}:\nalign 0", "a number from 1"), ("wrong version", $"assert({hurt:X}, 11 22 33 44)\n{hurt:X}:\nret", "another version"), ("missing bytes", $"aobscanmodule(A,{p.Main.Name},11 22 33 44 55 66 77 88 99 AA)\nA:\nret", "aren't in the game"), ("typo", $"{hurt:X}:\n  mvo eax, 1", "Line 2"), ("no place", "ret", "no place"), ("lost label", "alloc(m,100)\nlabel(x)\nm:\njmp x", "never placed"), ("overlap", "alloc(m,100)\nm:\ndq 1 2 3\nm+8:\ndq 5", "overlap"), ("unknown name", $"{hurt:X}:\njmp nowhere", "nowhere") })
            {
                var e = Refuse(t);
                Check(what + " refused", e != null && e.Contains(says), e ?? "accepted");
            }
            Check("refused scripts change nothing", p.Read(hurt, 64).SequenceEqual(before));

            // code that runs all the time, switched many times
            var busy = new Script(p, names, hook.Replace("count", "count2").Replace("newmem", "newmem2"));
            var stop = false;
            int hits = 0;
            var t2 = new System.Threading.Thread(() => { while (!stop) { p.Call(hurt, p.Is64 ? new long[] { g.Player, 0 } : new long[] { g.Player, 0 }); hits++; } });
            if (p.Is64)
            {
                t2.Start();
                for (int i = 0; i < 100; i++)
                {
                    busy.Enable();
                    busy.Disable();
                }
                stop = true;
                t2.Join();
                Check("switched 100 times under load", !g.P.HasExited && p.Read(hurt, 64).SequenceEqual(before), hits + " calls meanwhile");
            }
        }

        /// <summary>References found another way: every known function read from its start to its end, line by line.</summary>
        static Dictionary<long, HashSet<long>> PlainAll(Proc p, Analysis a)
        {
            var o = new Dictionary<long, HashSet<long>>();
            long lo = a.Base, hi = a.Base + a.Module.Size;
            void Add(long to, long from)
            {
                if (to < lo || to >= hi)
                    return;
                if (!o.TryGetValue(to, out var s))
                    o[to] = s = new();
                s.Add(from);
            }
            for (int f = 0; f < a.Starts.Length; f++)
                foreach (var i in Code.Decode(p, a.Base + a.Starts[f], 1000000, Math.Max(1, a.Ends[f] - a.Starts[f])))
                {
                    long at = (long)i.IP;
                    if (i.IsInvalid)
                        break;
                    if (Code.Target(i) is var t && t != 0)
                        Add(t, at);
                    if (p.Is64)
                        continue;
                    for (int k = 0; k < i.OpCount; k++)
                    {
                        if (i.GetOpKind(k) == Iced.Intel.OpKind.Immediate32)
                            Add(i.Immediate32, at);
                        if (i.GetOpKind(k) == Iced.Intel.OpKind.Memory)
                            Add((long)i.MemoryDisplacement64, at);
                    }
                }
            foreach (var (start, end) in a.FarParts)
                foreach (var i in Code.Decode(p, start, 1000000, (int)(end - start)))
                    if (Code.Target(i) is var t && t != 0)
                        Add(t, (long)i.IP);
            return o;
        }
        static HashSet<long> Plain(Proc p, Analysis a, long at) => PlainAll(p, a).GetValueOrDefault(at) ?? new();

        static void AnalysisTest(Proc p, Practice g)
        {
            var a = Analysis.Run(p, p.Main);
            long hurt = p.Export(p.Main, "HurtEntity"), world = p.Export(p.Main, "g_world");
            Check("read", true, $"{a.Starts.Length} functions, {a.RefCount} references, {a.Strings.Count} strings, {a.Imports.Count} imports in {a.Took.TotalMilliseconds:0} ms");
            Check("export named", a.Name(hurt) == "HurtEntity");
            Check("function starts there", a.Function(hurt).start == hurt && a.Function(hurt + 3).start == hurt);
            Check("imports", a.Imports.Values.Any(v => v.EndsWith("!CreateWindowExA") || v.EndsWith("!CreateWindowExW")));
            foreach (var (what, at) in new[] { ("the hurt function", hurt), ("the world pointer", world) })
            {
                var want = Plain(p, a, at).OrderBy(x => x).ToList();
                var got = a.RefsTo(at).Where(r => r.kind != RefKind.Data).Select(r => r.from).Distinct().OrderBy(x => x).ToList();
                Check("references to " + what, want.Count > 0 && want.SequenceEqual(got), $"{want.Count} by plain search, {got.Count} here" + string.Concat(want.Except(got).Take(3).Select(x => $"  only plain: {x:X} {Code.Text(Code.Decode(p, x, 1)[0])}")) + string.Concat(got.Except(want).Take(3).Select(x => $"  only here: {x:X} {Code.Text(Code.Decode(p, x, 1)[0])}")));
            }
            Check("the world pointer is written and read", a.RefsTo(world).Select(r => r.kind).ToHashSet() is var ks && ks.Contains(RefKind.Write) && ks.Contains(RefKind.Read));
            Check("a string with its user", a.Strings.Any(s => s.Text.Contains("Warden") && s.Uses > 0), string.Join(" | ", a.Strings.Where(s => s.Uses > 0).Take(3).Select(s => s.Text)));
            foreach (var m in new[] { "ntdll.dll", "user32.dll" })
            {
                var mod = p.Mod(m);
                if (mod == null)
                    continue;
                var b = Analysis.Run(p, mod);
                var exports = b.Exports.Keys.Where(b.IsCode).ToList();
                int known = exports.Count(x => b.Function(b.Base + x).start == b.Base + x);
                var last = b.Exports.Where(x => x.Value is "RtlExitUserThread" or "RtlRaiseStatus" or "RtlExitUserProcess").Select(x => x.Key).ToList();
                if (last.Count > 0)
                {
                    int calls = last.SelectMany(x => b.RefsTo(b.Base + x)).Count(r => r.kind == RefKind.Call), told = last.SelectMany(x => b.RefsTo(b.Base + x)).Count(r => r.kind == RefKind.Call && b.Never(Code.Decode(p, r.from, 1)[0]));
                    Check("what never comes back", told == calls && calls > 5 && !b.Never(Code.Decode(p, b.RefsTo(b.Base + b.Exports.First(x => x.Value == "RtlEnterCriticalSection").Key).First(r => r.kind == RefKind.Call).from, 1)[0]), $"{told} of {calls}");
                }
                Check(m, known >= exports.Count * 0.97, $"{b.Starts.Length} functions ({known} of {exports.Count} exports), {b.RefCount} references, {b.Took.TotalMilliseconds:0} ms");
                var tt = TableTest(p, b);
                Check(m + ": switches", tt.wrong == null && (tt.tables > 0 || p.Is64), $"{tt.tables} tables and {tt.bytes} of bytes, {tt.switches} switches in {tt.ways} functions, a way into one: {tt.wrong ?? "none"}");
                var plain = PlainAll(p, b);
                int bad = 0, n = 0;
                foreach (var x in exports.Where((_, i) => i % (exports.Count / 12 + 1) == 0))
                {
                    var want = plain.TryGetValue(b.Base + x, out var w) ? w.ToHashSet() : new();
                    var got = b.RefsTo(b.Base + x).Where(r => r.kind != RefKind.Data).Select(r => r.from).ToHashSet();
                    n += want.Count;
                    bad += want.Except(got).Count() + got.Except(want).Count(q => b.Function(q).start != 0);
                    foreach (var q in want.Except(got).Concat(got.Except(want)).Take(3))
                        log.WriteLine($"  {m} {q - b.Base:X} {(want.Contains(q) ? "plain" : "here")} {Code.Text(Code.Decode(p, q, 1)[0])} in {b.Function(q).start - b.Base:X}..{b.Function(q).end - b.Base:X}");
                }
                Check(m + " references agree with a plain search", bad <= n / 20, $"{n} checked, {bad} differ");
            }
        }

        /// <summary>No way through a function may run into a table, and what a table says must be where its switch goes.</summary>
        static (int tables, int bytes, int ways, int switches, string wrong) TableTest(Proc p, Analysis a, int most = int.MaxValue)
        {
            var t = a.Tables.ToList();
            string wrong = null, odd = null;
            int same = 0, differ = 0;
            int ways = 0, switches = 0;
            foreach (var f in t.Select(x => a.Home(x.start)).Where(x => x != 0).Distinct().Take(most))
            {
                var flow = Flow.Of(p, a, f);
                if (flow == null)
                    continue;
                ways++;
                switches += flow.Cases.Count;
                foreach (var i in flow.Blocks.SelectMany(b => b.Lines))
                    if (a.TableAt((long)i.IP).size > 0 || a.TableAt((long)i.NextIP - 1).size > 0)
                    {
                        wrong ??= $"{(long)i.IP - a.Base:X} {Code.Text(i)} in {f - a.Base:X}";
                        break;
                    }
            }
            // the list and the pseudocode have to call each case by the same number
            foreach (var x in t.Where(x => a.Picks(x.start)).Take(400))
            {
                var f = a.Home(x.start);
                if (f == 0 || t.Count(y => a.Picks(y.start) && a.Home(y.start) == f) > 1)
                    continue;
                var ps = Pseudo.Of(p, a, f, null);
                if (ps.Lines.Count == 0)
                    continue;
                var said = System.Text.RegularExpressions.Regex.Matches(ps.ToString(), @"case (-?\d+)(?: '[^\n]{1,2}')?(?: \.\. (-?\d+))?").SelectMany(m => m.Groups[2].Success ? Enumerable.Range(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value) - int.Parse(m.Groups[1].Value) + 1) : new[] { int.Parse(m.Groups[1].Value) }).ToHashSet();
                if (said.Count == 0 || ps.ToString().Contains("case 0x"))
                    continue;
                same++;
                var told = Enumerable.Range(0, (int)(x.end - x.start) / 4).SelectMany(k => a.Numbers(x.start + 4 * k)).ToHashSet();
                if (said.Count(told.Contains) < said.Count * .9)
                {
                    differ++;
                    odd ??= $"{f - a.Base:X}: {string.Join(" ", told.Take(6))} here, {string.Join(" ", said.Except(told).Take(6))} only in pseudocode";
                    if (differ < 6)
                        log.WriteLine($"    {f - a.Base:X} table {x.start - a.Base:X}: {told.Min()}..{told.Max()} here, only in pseudocode {string.Join(" ", said.Except(told).Take(6))}");
                }
            }
            if (differ > 0)
                log.WriteLine($"  cases: {differ} of {same} differ, {odd}");
            if (differ > 1 + same / 50)
                wrong ??= $"cases differ in {differ} of {same}, {odd}";
            return (t.Count(x => a.Picks(x.start)), t.Count(x => x.size == 1), ways, switches, wrong);
        }

        /// <summary>--analyze FILE: how long a big game takes, without starting it.</summary>
        public static int Analyze(string file)
        {
            log = new System.IO.StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            using var p = new Proc(new Still(file));
            bool x64 = p.Is64;
            var a = Analysis.Run(p, p.Main);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int calls = a.CallsFrom(a.Base + a.Starts[0]).Count;
            var linked = clock.Elapsed;
            clock.Restart();
            var x0 = a.Home(a.Base + a.Starts[a.Starts.Length / 3]);
            int ways = a.Ways(x0, a.Home(a.Base + a.Starts[a.Starts.Length / 2])).Count;
            log.WriteLine($"{a.Module.Name}: {(x64 ? 64 : 32)}-bit, {a.Image.Length >> 20} MB, {a.Starts.Length:N0} functions, {a.RefCount:N0} references, {a.Strings.Count:N0} strings, {a.Imports.Count:N0} imports, {a.Took.TotalSeconds:0.00} s, calls {linked.TotalSeconds:0.00} s, a way ({ways} steps) {clock.Elapsed.TotalSeconds:0.00} s, {GC.GetTotalMemory(true) >> 20} MB kept");
            log.WriteLine($"  library: {a.CommonCount:N0} functions, {a.Library.Count:N0} names: {string.Join(", ", a.Library.Where(x => a.IsCode(x.Key)).Where((x, i) => i % Math.Max(1, a.Library.Count / 12) == 0).Select(x => x.Value))}");
            if (a.Debug.Count > 0)
            {
                static string Bare(string n)
                {
                    n = n.TrimStart('_', '@');
                    int c = n.LastIndexOf('@');
                    return c > 0 ? n[..c] : n;
                }
                var both = a.Library.Where(x => a.Debug.ContainsKey(x.Key)).ToList();
                var off = both.Where(x => Bare(a.Debug[x.Key]) != Bare(x.Value)).ToList();
                log.WriteLine($"  against the .pdb: {both.Count} names, {off.Count} others: {string.Join("; ", off.Take(25).Select(x => x.Value + " = " + a.Debug[x.Key]))}");
            }
            var tt = TableTest(p, a, 3000);
            log.WriteLine($"  tables of switches: {tt.tables} and {tt.bytes} of bytes, {tt.ways} functions with {tt.switches} switches, a way into one: {tt.wrong ?? "none"}");
            {   // behind a call that never comes back stands padding, the function's end, or the start of another way; anything else was written by a compiler that didn't know, or is a mistake of ours
                clock.Restart();
                var ends = a.Starts.Where(s => { return a.NeverBack(a.Base + s); }).ToList();
                int sites = 0, fits = 0;
                var odd = new Dictionary<string, int>();
                foreach (var s in ends)
                    foreach (var r in a.RefsTo(a.Base + s).Where(r => r.kind == RefKind.Call).Take(200))
                    {
                        var i = Code.Decode(p, r.from, 1)[0];
                        if (!i.IsCallNear)
                            continue;
                        sites++;
                        long n = (long)i.NextIP;
                        int o = (int)(n - a.Base);
                        if (a.Image[o] is 0xCC or 0x90 || a.Function(n).start != a.Function(r.from).start || a.TableAt(n).size > 0 || a.RefsTo(n).Any(x => x.kind is RefKind.Jump or RefKind.Address or RefKind.Data) || Code.Decode(p, n, 1)[0].Mnemonic is Iced.Intel.Mnemonic.Nop or Iced.Intel.Mnemonic.Int3)
                            fits++;
                        else
                        {
                            var name = a.Name(a.Base + s) ?? "sub_" + s.ToString("X");
                            odd[name] = odd.GetValueOrDefault(name) + 1;
                        }
                    }
                log.WriteLine($"  never come back: {ends.Count} functions, {fits} of {sites} calls end there ({clock.Elapsed.TotalSeconds:0.00} s); the rest: {string.Join(", ", odd.OrderByDescending(x => x.Value).Take(12).Select(x => x.Key + " " + x.Value))}");
            }
            var hashed = a.Hashed;
            log.WriteLine($"  names as numbers: {string.Join(", ", hashed.Used.Select(u => $"{u.found} {u.way.Name}"))}");
            foreach (var u in hashed.Used)
                log.WriteLine($"    {u.way.Name}: {string.Join(", ", hashed.Some(u.way, 12))}");
            clock.Restart();
            var ids = TypeIds.In(a);
            log.WriteLine($"  numbers of types: {ids.Count} ({clock.Elapsed.TotalSeconds:0.00} s)  {string.Join(", ", ids.Values.Take(8))}");
            foreach (var (k, q) in new[] { (Seek.Text, "[*+0x54]"), (Seek.Text, "movss *; addss *; movss [*"), (Seek.Number, "100"), (Seek.Number, "0.0166666675"), (Seek.Bytes, "48 8B ?? 05 ?? ?? 00") })
            {
                clock.Restart();
                try
                {
                    var hits = CodeSearch.Find(a, k, q, out var cut);
                    log.WriteLine($"  {k} {q}: {hits.Count}{(cut ? "+" : "")} in {clock.Elapsed.TotalSeconds:0.00} s  {string.Join(", ", hits.GroupBy(h => h.How).Select(g => g.Key + " " + g.Count()))}");
                }
                catch (ArgumentException e) { log.WriteLine(e.Message); }
            }
            foreach (var x in a.Strings.OrderByDescending(x => x.Uses).Take(3))
                log.WriteLine($"  {x.Uses,5} uses  {x.Text}");
            return 0;
        }
    }
}
