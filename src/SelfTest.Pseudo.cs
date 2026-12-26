using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>What a reader has to find in these, not only something that comes to the same.</summary>
        static readonly Dictionary<string, string[]> Says = new() { ["i_len"] = new[] { "strlen(" }, ["i_len2"] = new[] { "strlen(" }, ["i_cpy"] = new[] { "strcpy(" }, ["i_cmp"] = new[] { "strcmp(" }, ["i_cmp2"] = new[] { "strcmp(" }, ["i_wide"] = new[] { "wcslen(" }, ["i_wcpy"] = new[] { "wcscpy(" }, ["i_wcmp"] = new[] { "wcscmp(" }, ["i_view2"] = new[] { "memcmp" }, ["i_bitset"] = new[] { "% 512", "% 64" }, ["i_spell"] = new[] { "strcpy(", "\"Score: 100\"" }, ["i_chars"] = new[] { "'-'", "'+'", "'x'" }, ["i_over"] = new[] { " / 60000", " / 255", " / 1000" }, ["i_names"] = new[] { "\"Climb_Vault\"" }, ["i_types"] = new[] { "Health::id", "Mana::id" }, ["i_once"] = new[] { "first_time(" } };

        /// <summary>Runs real functions and their pseudocode on the same numbers: both must answer the same and leave the same memory.</summary>
        static void PseudoTest(Proc game, Practice g)
        {
            var exe = Path.Combine(Built, "practice", game.Is64 ? "Sums64.exe" : "Sums32.exe");
            if (!File.Exists(exe))
            {
                Check("practice\\build.cmd has been run", false, exe);
                return;
            }
            using var q = Process.Start(new ProcessStartInfo(exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                long H(string s) => long.Parse(s, NumberStyles.HexNumber);
                var head = q.StandardOutput.ReadLine().Split(' ');
                long buf = H(head[0]);
                var fs = Enumerable.Range(0, int.Parse(head[1])).Select(_ => q.StandardOutput.ReadLine().Split(' ')).Select(s => (name: s[0], at: H(s[1]))).ToList();
                using var p = Proc.Open(q);
                var a = Analysis.Run(p, p.Main);
                var shapes = new Dictionary<long, Shape1>();
                var made = new Dictionary<long, Pseudo>();
                var known = new Known { Name = a.Name, Text = at => a.StringAt(at)?.Text };
                Pseudo Of(long at)
                {
                    if (!made.TryGetValue(at, out var o))
                        made[at] = o = Pseudo.Of(p, a, at, known, shapes);
                    return o;
                }
                var random = new Random(5);
                for (int k = 0; k < fs.Count; k++)
                {
                    var (name, at) = fs[k];
                    var o = Of(at);
                    if (o.Body == null)
                    {
                        Check(name, false, o.Why + " " + o.Error);
                        continue;
                    }
                    string wrong = null;
                    bool real = name[0] == 'f';
                    int runs = 0;
                    for (int t = 0; t < 60 && wrong == null; t++)
                    {
                        // the same start for both: small numbers now and then, so every branch is taken
                        var mem = new byte[1024];
                        for (int i = 0; i < 256; i++)
                            BitConverter.GetBytes(real ? BitConverter.SingleToInt32Bits((float)Math.Round(random.NextDouble() * 200 - 100, 2)) : t % 3 == 0 ? random.Next(-4, 12) : random.Next(int.MinValue, int.MaxValue)).CopyTo(mem, i * 4);
                        p.Write(buf, mem);
                        int N() => t % 3 == 0 ? random.Next(-3, 12) : t % 3 == 1 ? random.Next(-300, 300) : random.Next(int.MinValue, int.MaxValue);
                        int R() => BitConverter.SingleToInt32Bits((float)Math.Round(random.NextDouble() * 300 - 100, 2));
                        int x = real ? R() : N(), y = real ? R() : N(), z = real ? random.Next(0, 90) : N();
                        if (t < 8 && real)
                        {
                            y = BitConverter.ToInt32(mem, t % 3 * 4);
                        }
                        var over = new Dictionary<long, byte>();
                        long stack = p.Is64 ? 0x700000000000 : 0x70000000;
                        UInt128 Read(long w, int n)
                        {
                            UInt128 v = 0;
                            byte[] b = null;
                            for (int i = 0; i < n; i++)
                            {
                                if (!over.TryGetValue(w + i, out var c))
                                {
                                    if (b == null && !p.TryRead(w, n, out b))
                                        b = new byte[n];
                                    c = b[i];
                                }
                                v |= (UInt128)c << i * 8;
                            }
                            return v;
                        }
                        void Write(long w, int n, UInt128 v)
                        {
                            for (int i = 0; i < n; i++)
                                over[w + i] = (byte)(v >> i * 8);
                        }
                        UInt128 Call(long to, UInt128[] args, int deep, bool outer)
                        {
                            var c = Of(to);
                            if (c.Body == null)
                                throw new NotSupportedException($"{to:X}: {c.Why}");
                            if (deep > 20)
                                throw new NotSupportedException("too deep");
                            long sp = stack - deep * 0x10000;
                            var m = new Machine { Read = Read, Write = Write, Frame = sp, Call = (t2, a2) => Call(t2, a2, deep + 1, false) };
                            var place = new Dictionary<int, UInt128>();
                            if (p.Is64)
                                for (int i = 0; i < args.Length; i++)
                                {
                                    place[i] = args[i];
                                    Write(sp + 8 + 8 * i, 8, args[i]);
                                }
                            else
                            {
                                int i = 0;
                                var s = shapes.GetValueOrDefault(to);
                                if (!outer && s != null)
                                {
                                    if ((s.Whole & 1) != 0 && i < args.Length)
                                        place[0] = args[i++];
                                    if ((s.Whole & 2) != 0 && i < args.Length)
                                        place[1] = args[i++];
                                }
                                for (int j = 0; i < args.Length; i++, j++)
                                {
                                    place[2 + j] = args[i];
                                    Write(sp + 4 + 4 * j, 4, args[i]);
                                }
                            }
                            foreach (var (v, i) in c.Takes)
                                m.Vars[v.Root] = place.GetValueOrDefault(i) & Ex.Mask(v.Root.Size);
                            m.Run(c.Body);
                            return m.Answer;
                        }
                        UInt128 mine;
                        try
                        {
                            mine = Call(at, new UInt128[] { (ulong)buf, (uint)x, (uint)y, (uint)z }, 0, true);
                        }
                        catch (Exception e) when (e is NotSupportedException or TimeoutException or InvalidOperationException or DivideByZeroException or KeyNotFoundException) { wrong = e.Message; break; }
                        q.StandardInput.WriteLine($"{k} {x:X} {y:X} {z:X}");
                        q.StandardInput.Flush();
                        var line = q.StandardOutput.ReadLine();
                        if (line == null)
                        {
                            wrong = "the game stopped";
                            break;
                        }
                        uint theirs = (uint)H(line);
                        uint got = real && o.Return == 8 ? BitConverter.SingleToUInt32Bits((float)Sums.Real(mine, 8)) : (uint)(mine & 0xFFFFFFFF);
                        runs++;
                        bool same = got == theirs || real && Math.Abs(BitConverter.UInt32BitsToSingle(got) - BitConverter.UInt32BitsToSingle(theirs)) <= Math.Abs(BitConverter.UInt32BitsToSingle(theirs)) * 1e-5;
                        if (!same)
                        {
                            wrong = $"({x}, {y}, {z}): {(real ? BitConverter.UInt32BitsToSingle(got) : (int)got)} for {(real ? BitConverter.UInt32BitsToSingle(theirs) : (int)theirs)}";
                            break;
                        }
                        var after = p.Read(buf, 1024);
                        for (int i = 0; i < 256; i++)
                        {
                            var w = (uint)Read(buf + i * 4, 4); /* what the pseudocode didn't write is read from after the real run, so a missing write shows through what it should have been */
                            var was = BitConverter.ToUInt32(mem, i * 4);
                            var now = BitConverter.ToUInt32(after, i * 4);
                            bool wrote = Enumerable.Range(0, 4).Any(j => over.ContainsKey(buf + i * 4 + j));
                            if (!wrote && now != was || wrote && w != now && !(real && Math.Abs(BitConverter.UInt32BitsToSingle(w) - BitConverter.UInt32BitsToSingle(now)) < 1e-2))
                            {
                                wrong = $"({x}, {y}, {z}): b[{i}] is {(int)(wrote ? w : was)} for {(int)now}";
                                break;
                            }
                        }
                    }
                    int gotos = o.Body.SelectMany(n => n.All()).Count(n => n.K == Node.Is.Goto);
                    if (wrong == null && Says.TryGetValue(name, out var says))
                    {
                        var text = o.ToString();
                        wrong = says.FirstOrDefault(s => !text.Contains(s)) is { } missing ? $"does the right thing, but doesn't say {missing}:\n{text}" : null;
                    }
                    Check(name, wrong == null, wrong ?? $"{runs} runs, {o.Lines.Count} lines{(gotos > 0 ? $", {gotos} gotos" : "")}{(o.Fuzzy ? ", with instructions only named" : "")}");
                    log.WriteLine(o.ToString());
                    log.WriteLine();
                }
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }

        /// <summary>Every function of the practice game and of a few libraries it uses: none may fail for a reason of ours.</summary>
        static void PseudoAll(Proc p, Practice g)
        {
            if (Environment.GetEnvironmentVariable("PSEUDO") is { } only)
            {
                var a = Analysis.Run(p, p.Main);
                foreach (var s in only == "all" ? a.Starts : only.Split(',').Select(x => int.Parse(x, NumberStyles.HexNumber)))
                    log.WriteLine(Pseudo.Of(p, a, a.Base + s, new Known { Name = a.Name, Text = at => a.StringAt(at)?.Text }) + "\n");
            }
            var clock = Stopwatch.StartNew();
            foreach (var m in new[] { p.Main }.Concat(p.Modules().Where(m => m.Name.ToLowerInvariant() is "gdi32full.dll" or "msvcp_win.dll" or "user32.dll")))
            {
                var a = Analysis.Run(p, m);
                var shapes = new Dictionary<long, Shape1>();
                int n = 0, bad = 0, gotos = 0, lines = 0, fuzzy = 0, stuck = 0, code = 0;
                double worst = 0;
                long at = 0;
                var why = new Dictionary<string, int>();
                long first = 0;
                int other = 0, ran = 0;
                string how = "";
                int step = Math.Max(1, a.Starts.Length / 500);
                for (int i = 0; i < a.Starts.Length && clock.Elapsed.TotalSeconds < 40; i += step)
                {
                    long s = a.Base + a.Starts[i];
                    if (a.Owner(s) != 0)
                        continue;
                    var o = Pseudo.Of(p, a, s, null, shapes);
                    n++;
                    if (o.Took.TotalMilliseconds > worst)
                    {
                        worst = o.Took.TotalMilliseconds;
                        at = s;
                    }
                    if (o.Error != null)
                    {
                        bad++;
                        var key = o.Error.GetType().Name + " " + o.Error.Message + o.Error.StackTrace.Split('\n').FirstOrDefault();
                        why[key] = why.GetValueOrDefault(key) + 1;
                        if (first == 0)
                            first = s;
                        continue;
                    }
                    if (o.Body == null)
                    {
                        stuck++;
                        why[o.Why] = why.GetValueOrDefault(o.Why) + 1;
                        continue;
                    }
                    lines += o.Lines.Count;
                    if (o.Fuzzy)
                        fuzzy++;
                    gotos += o.Body.SelectMany(x => x.All()).Count(x => x.K == Node.Is.Goto);
                    code += (a.Ends[i] - a.Starts[i]);
                    if (!o.Fuzzy)
                    {
                        ran++;
                        if (SameWay(p, a, s, shapes, 6) is { } d)
                        {
                            other++;
                            how += $" {s - a.Base:X} {d}";
                        }
                    }
                }
                Check($"{m.Name}: {n} functions", bad == 0 && n > 50 && stuck < n / 20 + 2, $"{bad} failed, first {first:X}, {stuck} not followed, {fuzzy} with instructions only named, {gotos} gotos in {lines} lines, slowest {worst:0} ms at {at - a.Base:X}");
                Check($"{m.Name}: pseudocode does what the instructions do", other <= ran / 200, $"{ran} functions run, {other} do something else{how}");
                foreach (var (w, c) in why.OrderByDescending(x => x.Value).Take(5))
                    log.WriteLine($"   {c} x {w.Trim()}");
            }
            log.WriteLine($"{clock.ElapsedMilliseconds} ms");
        }
    }
}
