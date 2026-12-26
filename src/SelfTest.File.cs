using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>A file read from disk has to say the same as the running program made from it.</summary>
        static void FileTest(bool x64)
        {
            string exe = Path.Combine(AppContext.BaseDirectory, x64 ? "Practice64.exe" : "Practice32.exe"), dir = Path.Combine(Path.GetTempPath(), "pcengine-file-" + Guid.NewGuid().ToString("N")[..8]);
            log.WriteLine("-- file " + Path.GetFileName(exe));
            Directory.CreateDirectory(dir);
            try
            {
                using var g = new Practice(Path.GetFileName(exe));
                using var live = Proc.Open(g.P);
                using var p = new Proc(new Still(exe));
                var a = Analysis.Run(p, p.Main);
                var b = Analysis.Run(live, live.Main);
                Check("the same functions as running", a.Starts.SequenceEqual(b.Starts) && a.Starts.Length > 100, $"{a.Starts.Length} and {b.Starts.Length}; only in the file: {string.Join(" ", a.Starts.Except(b.Starts).Take(9).Select(x => x.ToString("X")))}; only running, at {b.Base:X}: {string.Join(" ", b.Starts.Except(a.Starts).Take(9).Select(x => x.ToString("X")))}");
                Check("the same strings", a.Strings.Count(s => b.StringAt(b.Base + s.At)?.Text == s.Text) >= a.Strings.Count * 95 / 100 && a.Strings.Count > 50, $"{a.Strings.Count} and {b.Strings.Count}");
                Check("the same imports", a.Imports.Count > 20 && a.Imports.Values.OrderBy(x => x).SequenceEqual(b.Imports.Values.OrderBy(x => x)), $"{a.Imports.Count} and {b.Imports.Count}");
                long hurt = p.Export(p.Main, "HurtEntity");
                Check("its exports are found", hurt > p.Main.Base && hurt - p.Main.Base == live.Export(live.Main, "HurtEntity") - live.Main.Base, hurt.ToString("X"));
                Check("references", a.RefsTo(hurt).Count == b.RefsTo(hurt - p.Main.Base + live.Main.Base).Count && a.RefsTo(hurt).Count > 0);
                var flow = Flow.Of(p, a, hurt);
                Check("a graph", flow is { Blocks.Count: 3 }, flow?.Blocks.Count + "");
                // who calls whom, against reading every function again
                var plain = new Dictionary<long, HashSet<long>>();
                foreach (var s in a.Starts)
                {
                    long f = a.Base + s, home = a.Home(f);
                    if (!plain.TryGetValue(home, out var l))
                        plain[home] = l = new();
                    foreach (var i in Code.Decode(p, f, 100000))
                    {
                        if ((long)i.IP >= a.Base + a.Ends[Array.IndexOf(a.Starts, s)] || a.TableAt((long)i.IP).size > 0)
                            break; /* numbers from here on */
                        long t = Code.Target(i);
                        bool known = a.Imports.ContainsKey((int)(t - a.Base)) || Array.BinarySearch(a.Starts, (int)(t - a.Base)) >= 0;
                        if (known && (i.FlowControl is Iced.Intel.FlowControl.Call or Iced.Intel.FlowControl.IndirectCall || i.FlowControl is Iced.Intel.FlowControl.UnconditionalBranch or Iced.Intel.FlowControl.ConditionalBranch or Iced.Intel.FlowControl.IndirectBranch && t != home))
                            l.Add(t);
                    }
                }
                var off = plain.Where(x => x.Key != 0 && !x.Value.IsSubsetOf(a.CallsFrom(x.Key))).ToList();
                Check("who calls whom", off.Count == 0 && plain.Sum(x => x.Value.Count) > 500, $"{off.Count} differ of {plain.Count}; " + string.Join(" ", off.Take(3).Select(x => $"{x.Key:X}: {string.Join(",", x.Value.Except(a.CallsFrom(x.Key)).Select(y => y.ToString("X")))}")));
                Check("and from the other side", a.Starts.Take(300).All(s => a.CallsFrom(a.Base + s).All(t => a.CallersOf(t).Contains(a.Base + s))));
                int ways = 0;
                string astray = null;
                var pick = new Random(3);
                for (int n = 0; n < 200; n++)
                {
                    long x = a.Home(a.Base + a.Starts[pick.Next(a.Starts.Length)]), y = a.Home(a.Base + a.Starts[pick.Next(a.Starts.Length)]);
                    if (x == 0 || y == 0 || x == y)
                        continue;
                    var w = a.Ways(x, y);
                    var at = new HashSet<long> { x };
                    var been = new HashSet<long> { x };
                    int far = 0;
                    while (at.Count > 0 && !at.Contains(y))
                    {
                        at = at.SelectMany(a.CallsFrom).Where(been.Add).ToHashSet();
                        far++;
                    }
                    bool can = at.Contains(y);
                    if (can != w.Count > 0 || w.Any(q => !a.CallsFrom(q.from).Contains(q.to)))
                        astray ??= $"{x:X} to {y:X}";
                    if (can)
                    {
                        ways++;
                        int k = 0;
                        var on = new HashSet<long> { x };
                        while (!on.Contains(y) && k < 50)
                        {
                            on = w.Where(q => on.Contains(q.from)).Select(q => q.to).ToHashSet();
                            k++;
                        }
                        if (k != far)
                            astray ??= $"{x:X} to {y:X} is {far}, not {k}";
                    }
                }
                Check("the shortest way between two functions", astray == null && ways > 5, astray ?? ways + " ways");
                // the compiler's own functions, against the names in the .pdb of a program made the same way
                var likely = Path.Combine(Built, "practice", "named", p.Is64 ? "Sums64.exe" : "Sums32.exe");
                if (!File.Exists(likely))
                    Check("the program with a .pdb is built", false, likely);
                else
                {
                    using var sums = new Proc(new Still(likely));
                    var sa = Analysis.Run(sums, sums.Main);
                    static string Bare(string n)
                    {
                        n = n.TrimStart('_', '@');
                        int c = n.LastIndexOf('@');
                        if (c > 0)
                            n = n[..c];
                        c = n.IndexOf('<');
                        if (c > 0)
                            n = n[..c];
                        return n.Replace("`anonymous namespace'::", "");
                    }
                    var both = sa.Library.Where(x => sa.Debug.ContainsKey(x.Key)).ToList();
                    var astrays = both.Where(x => Bare(sa.Debug[x.Key]) != Bare(x.Value)).ToList();
                    Check("library functions named as the .pdb does", both.Count > 400 && astrays.Count <= both.Count / 50, $"{both.Count} names, {astrays.Count} others: {string.Join("; ", astrays.Take(4).Select(x => x.Value + " = " + sa.Debug[x.Key]))}");
                }
                Check("the game's own functions aren't a library's", a.CommonCount > 400 && a.CommonCount < a.Starts.Length - 30 && !a.IsLibrary(p.Export(p.Main, "HurtEntity")), $"{a.CommonCount} of {a.Starts.Length}");
                // numbers given to Windows' functions, by the names Windows has for them
                Check("numbers have names", Takes.Number("OpenProcess", "dwDesiredAccess", 0x18) == "PROCESS_VM_OPERATION | PROCESS_VM_READ" && Takes.Number("USER32!GetAsyncKeyState", "vKey", 0x20) == "VK_SPACE" && Takes.Number("VirtualProtect", "flNewProtect", 0x40) == "PAGE_EXECUTE_READWRITE" && Takes.Number("x", "dwSize", 4) == null && Takes.Number("VirtualAlloc", "flAllocationType", 0x3000 | 1) == null && Takes.Of("KERNEL32!Sleep")?.Length == 1, Takes.Number("OpenProcess", "dwDesiredAccess", 0x18));
                var saying = new Known { Name = a.Name };
                string Written(string import) => string.Join("\n", a.RefsTo(a.Base + a.Imports.First(x => x.Value.EndsWith("!" + import)).Key).Select(r => a.Function(r.from).start).Where(x => x != 0).Distinct().SelectMany(x => Pseudo.Of(p, a, x, saying).Lines).Select(l => l.ToString()).Where(l => l.Contains(import + "(")));
                var alloc = Written("VirtualAlloc");
                Check("pseudocode says what numbers are", alloc.Contains("MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE)"), alloc);
                var freed = Written("VirtualFree");
                Check("a rounded-down stack keeps its places apart", freed.Contains("dwSize: 0, MEM_RELEASE)"), freed);
                var font = Written("CreateFontA");
                Check("and what they are for", font.Contains("cHeight: -"), font.Split('\n')[0]);
                saying.Hints = false;
                Check("unless it's not wanted", !Written("CreateFontA").Contains("cHeight"));
                // numbers made from names, against published values
                {
                    string unlike = null;
                    foreach (var (way, text, v) in new (string, string, ulong)[] { ("fnv1a", "foobar", 0xBF9CF968), ("fnv1", "foobar", 0x31F0B262), ("fnv1a64", "foobar", 0x85944171F73967E8), ("fnv1_64", "foobar", 0x340D8765A4DDA9C2), ("crc32", "123456789", 0xCBF43926), ("jamcrc", "123456789", 0x340BC6D9), ("joaat", "The quick brown fox jumps over the lazy dog", 0x519E91F5), ("murmur3", "hello", 0x248BFA47), ("djb2", "hello", 0x0F923099), ("sdbm", "hello", 0x28D19932), ("hash31", "hello", 99162322) })
                        if (Hashed.Value(Hashed.Ways.First(w => w.Name == way), text) is var got && got != v)
                            unlike += $" {way} {got:X} for {v:X}";
                    Check("numbers made from names", unlike == null, unlike);
                }
                // searching the code, against looking at every line one by one
                var lines = a.Parts().SelectMany(x => Code.Decode(p, a.Base + x.start, x.end - x.start).TakeWhile(i => (long)i.IP < a.Base + x.end)).Where(i => !i.IsInvalid).ToList();
                long popular = a.Starts.Select(s => a.Base + s).MaxBy(s => a.RefsTo(s).Count(r => r.kind == RefKind.Call));
                List<CodeSearch.Hit> Look(Seek k, string q) => CodeSearch.Find(a, k, q, out _, n => n == "Popular" ? popular : 0);
                void Agree(string q, Func<Iced.Intel.Instruction, bool> is_, Seek k = Seek.Text)
                {
                    var got = Look(k, q).Select(x => x.At).ToList();
                    var want = lines.Where(is_).Select(i => (long)i.IP).Take(CodeSearch.Most).ToList();
                    Check($"search {k.ToString().ToLowerInvariant()} {q}", want.Count > 0 && got.SequenceEqual(want), $"{got.Count} of {want.Count}" + (got.Except(want).FirstOrDefault() is var x && x != 0 ? "; not " + Code.Text(lines.First(i => (long)i.IP == x)) : want.Except(got).FirstOrDefault() is var y && y != 0 ? "; missed " + Code.Text(lines.First(i => (long)i.IP == y)) : ""));
                }
                Agree("ret", i => Code.Text(i).Split(' ')[0] == "ret");
                Agree("jnz *", i => Code.Text(i).StartsWith("jne "));
                Agree("cmov*", i => Code.Text(i).StartsWith("cmov"));
                Agree("[*+0xC]", i => System.Text.RegularExpressions.Regex.IsMatch(Code.Text(i), @"\[.*\+0xC\]"));
                Agree("call Popular", i => Code.Text(i) == "call 0x" + popular.ToString("X"));
                Agree($"call 0x{popular:X}", i => Code.Text(i) == "call 0x" + popular.ToString("X"));
                Agree("mov eax, 1", i => Code.Text(i) == "mov eax, 1");
                Agree("MOV  EAX ,1", i => Code.Text(i) == "mov eax, 1");
                Agree("mov dword ptr [*], *", i => Code.Text(i).StartsWith("mov dword ptr ["));
                var pair = Look(Seek.Text, "test *; je *").Select(x => x.At).ToList();
                var follow = lines.Zip(lines.Skip(1)).Where(x => x.First.NextIP == x.Second.IP && Code.Text(x.First).StartsWith("test ") && Code.Text(x.Second).StartsWith("je ")).Select(x => (long)x.First.IP).ToList();
                Check("search two lines in a row", follow.Count > 0 && pair.SequenceEqual(follow), $"{pair.Count} of {follow.Count}");
                Check("search a decimal number", Look(Seek.Number, "30").Any(x => x.How is "constant" or "decimal number"), string.Join(", ", Look(Seek.Number, "30").Select(x => x.How).Distinct()));
                var c8 = Look(Seek.Number, "0xC");
                Check("search a field", c8.Any(x => x.How == "field") && c8.All(x => Code.Text(lines.First(i => (long)i.IP == x.At)).Contains("0xC") || x.How is "constant" or "decimal number"), string.Join("; ", c8.Where(x => x.How is "field" or "number").Take(3).Select(x => Code.Text(lines.First(i => (long)i.IP == x.At)))));
                var some = lines[lines.Count / 2];
                var sb = p.Read((long)some.IP, 12);
                var sig = string.Join(" ", sb.Select((x, i) => i is 2 or 5 ? "??" : x.ToString("X2")));
                Check("search bytes", Look(Seek.Bytes, sig).Any(x => x.At == (long)some.IP), sig);
                foreach (var junk in new[] { "4", "zz", "?? ??", "" })
                {
                    bool said = false;
                    try
                    {
                        Look(Seek.Bytes, junk);
                    }
                    catch (ArgumentException) { said = true; }
                    Check($"bytes \"{junk}\" are refused", said);
                }
                Check("code and data are told apart", p.IsCode(hurt) && p.Map().Any(r => r.Writable && !r.Code) && p.Map().All(r => r.Module != null), string.Join(" ", p.Map().Select(r => r.Use)));
                Check("nothing behind its end", !p.TryRead(p.Main.Base + p.Main.Size - 2, 4, out _) && !p.TryRead(p.Main.Base - 1, 1, out _));
                foreach (var (what, act) in new (string, Action)[] { ("memory", () => p.Alloc(64)), ("a pause", () => p.Freeze(true)), ("a thread", () => p.Start(hurt)), ("a debugger", () => new Debugger(p)) })
                    try
                    {
                        act();
                        Check("a file refuses " + what, false);
                    }
                    catch (InvalidOperationException e) { Check("a file refuses " + what, e.Message == Proc.NotRunning, e.Message); }
                var was = File.ReadAllBytes(exe);
                var to = Path.Combine(dir, "changed.exe");
                p.Write(hurt, new byte[] { 0xC3 });
                Check("a change is saved in a copy", p.File_.Save(to) == 1);
                using var again = new Proc(new Still(to));
                Check("and is there", again.U8(hurt) == 0xC3 && again.Read(hurt + 1, 32).SequenceEqual(p.Read(hurt + 1, 32)));
                try
                {
                    p.File_.Save(exe);
                    Check("the original can't be overwritten", false);
                }
                catch (InvalidOperationException) { Check("the original can't be overwritten", true); }
                Check("and is untouched", File.ReadAllBytes(exe).SequenceEqual(was));
                // broken files are refused or read, but never crash
                var random = new Random(7);
                int read = 0, refused = 0;
                string bad = Path.Combine(dir, "bad.exe"), wrong = null, slow = ""; /* timed from when the file is open: Windows may look at a broken program for seconds first */
                var clock = new System.Diagnostics.Stopwatch();
                void Try(byte[] bytes)
                {
                    clock.Reset();
                    Try1(bytes);
                    if (clock.ElapsedMilliseconds > 4000)
                        slow += $" {read + refused}: {clock.ElapsedMilliseconds} ms;";
                }
                void Try1(byte[] bytes)
                {
                    try
                    {
                        File.WriteAllBytes(bad, bytes);
                        using (File.OpenRead(bad))
                        {
                        }
                    }
                    catch (IOException e) when ((e.HResult & 0xFFFF) == 225) { refused++; return; } /* the virus guard refuses one of these now and then: nobody gets to read that */
                    try
                    {
                        clock.Start();
                        using var q = new Proc(new Still(bad));
                        q.Map();
                        using var limit = new System.Threading.CancellationTokenSource(4000);
                        try
                        {
                            Analysis.Run(q, q.Main, null, limit.Token);
                        }
                        catch (InvalidOperationException) { }
                        catch (OperationCanceledException) { slow += $" size {q.Main.Size:X}, {string.Join(" ", q.Map().Select(r => $"{r.Size:X}{(r.Code ? "x" : "")}"))};"; }
                        read++;
                    }
                    catch (InvalidOperationException) { refused++; }
                    catch (Exception e) { wrong ??= e.ToString(); }
                }
                foreach (var n in new[] { 0, 1, 63, 64, 100, 300, 512, 1024, 5000 })
                    Try(was[..n]);
                Try("hello, this isn't a program at all, but it is long enough to look at"u8.ToArray());
                for (int i = 0; i < 80; i++)
                {
                    var c = (byte[])was.Clone();
                    for (int k = 0; k < 6; k++)
                        c[random.Next(0x40, 0x400)] = (byte)random.Next(256);
                    Try(c);
                }
                Check("broken files", wrong == null && refused >= 8 && read > 5, wrong ?? $"{read} read, {refused} refused");
                Check("and quickly", slow == "", slow);
                var named = Path.Combine(Built, "practice", "named", x64 ? "Sums64.exe" : "Sums32.exe");
                if (!File.Exists(named))
                {
                    Check("practice\\build.cmd has been run", false, named);
                    return;
                }
                using var s1 = new Proc(new Still(named));
                var d = Analysis.Run(s1, s1.Main);
                Check("names from the .pdb", d.Debug.Values.Contains("main") && d.Debug.Count > 200, d.Debug.Count + " " + string.Join(", ", d.Debug.Values.Take(5)));
                int m = d.Debug.First(k => k.Value == "main").Key;
                Check("on the functions they belong to", d.Starts.Contains(m) && d.Name(d.Base + m) == "main");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
