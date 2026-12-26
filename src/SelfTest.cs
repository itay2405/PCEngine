using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    /// <summary>PCEngine.exe --selftest: runs every part against the practice game, whose right answers are known.</summary>
    public static partial class SelfTest
    {
        static int failed, passed; static TextWriter log;
        static void Check(string what, bool ok, string detail = "")
        {
            if (ok)
                passed++;
            else
                failed++;
            log.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : "  (" + detail + ")")}");
            log.Flush();
        }

        /// <summary>The practice game without a window, driven through its input.</summary>
        /// <summary>Where the practice programs were built: beside the daily build, or where PCEBUILD says when the packed one is tested.</summary>
        internal static string Built => Environment.GetEnvironmentVariable("PCEBUILD") ?? Path.Combine(AppContext.BaseDirectory, "..");
        sealed class Practice : IDisposable
        {
            public readonly Process P; public long World, Player, AmmoAt; public double Health; public int Ammo, Gold;
            public Practice(string exe)
            {
                P = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, exe), "--quiet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                Read();
            }
            void Read()
            {
                var s = P.StandardOutput.ReadLine().Split(' ');
                long H(string x) => long.Parse(x, NumberStyles.HexNumber);
                World = H(s[0]);
                Player = H(s[1]);
                Health = double.Parse(s[2], CultureInfo.InvariantCulture);
                Ammo = int.Parse(s[3]);
                Gold = int.Parse(s[4]);
                AmmoAt = H(s[5]);
            }
            public void Do(string c)
            {
                P.StandardInput.WriteLine(c);
                P.StandardInput.Flush();
                Read();
            }
            public void Dispose()
            {
                try
                {
                    P.Kill();
                }
                catch (InvalidOperationException) { }
                P.Dispose();
            }
        }

        public static int Run(string only, string bits = null)
        {
            log = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            if (only == "unity")
            {
                UnityTest(bits);
                log.WriteLine($"{passed} passed, {failed} failed");
                return failed;
            }
            if (only is null or "body")
                try
                {
                    BodyTest(bits);
                }
                catch (Exception e) { Check("body ran", false, e.ToString()); }
            if (only is null or "app")
                try
                {
                    AppTest();
                }
                catch (Exception e) { Check("app ran", false, e.ToString()); }
            if (only is null or "net")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            NetTest(x64);
                        }
                        catch (Exception e) { Check("net ran", false, e.ToString()); }
            if (only is null or "godot")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            GodotTest(x64);
                        }
                        catch (Exception e) { Check("godot ran", false, e.ToString()); }
            if (only is null or "js")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            JsTest(x64);
                        }
                        catch (Exception e) { Check("js ran", false, e.ToString()); }
            if (only is null or "laid")
                try
                {
                    LaidTest();
                }
                catch (Exception e) { Check("laid ran", false, e.ToString()); }
            if (only is null or "twins")
                try
                {
                    TwinsTest();
                }
                catch (Exception e) { Check("twins ran", false, e.ToString()); }
            if (only is null or "installed")
                try
                {
                    InstalledTest();
                }
                catch (Exception e) { Check("installed ran", false, e.ToString()); }
            if (only is null or "names")
                try
                {
                    NamesTest();
                }
                catch (Exception e) { Check("names ran", false, e.ToString()); }
            if (only is null or "ai")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            AiTest(x64);
                        }
                        catch (Exception e) { Check("ai ran", false, e.ToString()); }
            if (only is null or "lua")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            LuaTest(x64);
                        }
                        catch (Exception e) { Check("lua ran", false, e.ToString()); }
            if (only is null or "words" && bits != "32")
                try
                {
                    WordsTest();
                }
                catch (Exception e) { Check("words ran", false, e.ToString()); }
            if (only is null or "red" && bits != "32")
                try
                {
                    RedTest();
                }
                catch (Exception e) { Check("red ran", false, e.ToString()); }
            if (only is null or "osiris")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            OsirisTest(x64);
                        }
                        catch (Exception e) { Check("osiris ran", false, e.ToString()); }
            if (only is null or "re")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            ReTest(x64);
                        }
                        catch (Exception e) { Check("re ran", false, e.ToString()); }
            if (only is null or "unreal")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            UnrealTest(x64);
                        }
                        catch (Exception e) { Check("unreal ran", false, e.ToString()); }
            if (only is null or "file")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            FileTest(x64);
                        }
                        catch (Exception e) { Check("file ran", false, e.ToString()); }
            if (only is null or "course")
                foreach (var x64 in new[] { true, false })
                    if (bits == null || bits == "64" == x64)
                        try
                        {
                            CourseTest(x64);
                        }
                        catch (Exception e) { Check("course ran", false, e.ToString()); }
            foreach (var exe in new[] { "Practice64.exe", "Practice32.exe" })
                foreach (var (name, test) in new (string, Action<Proc, Practice>)[] { ("scan", Scan), ("unknown", Unknown), ("text", Text), ("clever", Clever), ("asm", Asm), ("script", ScriptTest), ("analysis", AnalysisTest), ("clock", ClockTest), ("hunt", HuntTest), ("finds", FindsTest), ("camera", CameraTest), ("steer", SteerTest) }.Concat(More()))
                {
                    if (only != null && only != name || bits != null && !exe.Contains(bits))
                        continue;
                    log.WriteLine($"-- {name} {exe}");
                    try
                    {
                        using var g = new Practice(exe);
                        using var p = Proc.Open(g.P);
                        test(p, g);
                    }
                    catch (Exception e) { Check(name + " ran", false, e.ToString()); }
                }
            log.WriteLine($"{passed} passed, {failed} failed");
            return failed;
        }

        static void Scan(Proc p, Practice g)
        {
            using var s = new Scanner(p);
            var none = CancellationToken.None;
            s.First(Kind.Auto, Match.Exact, "100", null, null, none);
            long a = s.Count;
            g.Do("h18");
            s.Next(Match.Exact, "82", null, null, none);
            long b = s.Count;
            g.Do("h21");
            s.Next(Match.Decreased, null, null, null, none);
            s.Next(Match.Exact, "61", null, null, none);
            var hits = s.Take(10);
            Check("health found", hits.Count > 0 && hits.Any(h => h.Kind == Kind.Float && p.F32(h.At) == 61) && s.Count <= 3, $"{a} > {b} > {s.Count}");
            s.Undo();
            Check("undo goes back", s.CanUndo && s.Count >= hits.Count);
            s.First(Kind.Int32, Match.Between, "249", "251", null, none);
            g.Do("g37");
            s.Next(Match.IncreasedBy, "37", null, null, none);
            Check("gold by its increase", s.Take(100).Any(h => p.I32(h.At) == 287), s.Count + " left");
            try
            {
                s.First(Kind.Int32, Match.Exact, "abc", null, null, none);
                Check("nonsense refused", false);
            }
            catch (ArgumentException) { Check("nonsense refused", true); }
            // numbers past 2^53, where a double skips some
            long room = p.Alloc(0x1000);
            long big = 0x2C494A1DA412F26B, id = unchecked((long)0xCEBECAE898E55B86);
            p.Write(room, big);
            p.Write(room + 8, big + 1);
            p.Write(room + 16, id);
            p.Write(room + 24, unchecked((int)3000000000));
            s.Where = r => r.Base == room;
            long[] At(Kind k, Match m, string v, string to = null)
            {
                s.First(k, m, v, to, null, none);
                return s.Take(99).Select(h => h.At - room).ToArray();
            }
            string All(params long[][] l) => string.Join(" | ", l.Select(x => string.Join(",", x)));
            var said = All(At(Kind.Int64, Match.Exact, big.ToString()), At(Kind.Int64, Match.Exact, "0x2C494A1DA412F26C"), At(Kind.Int64, Match.Exact, "14897567717734570886"), At(Kind.Int64, Match.Exact, id.ToString()), At(Kind.Int64, Match.Bigger, big.ToString()), At(Kind.Int64, Match.Between, (big + 1).ToString(), (big + 2).ToString()), At(Kind.Int32, Match.Exact, "3000000000"), At(Kind.Auto, Match.Group, $"8:{big} 8:{big + 1}", "16"));
            Check("very large numbers", said == "0 | 8 | 16 | 16 | 8 | 8 | 24 | 0,8", said);
            At(Kind.Int64, Match.Between, big.ToString(), (big + 1).ToString());
            p.Write(room, big + 3);
            s.Next(Match.IncreasedBy, "3", null, null, none);
            var one = s.Take(9);
            s.Next(Match.Exact, (big + 3).ToString(), null, null, none);
            Check("and how they change", one.Count == 1 && one[0].At == room && s.Count == 1, $"{one.Count} {s.Count}");
            s.Where = null;
            p.Free(room);
            // Windows' own files are left out, unless they are asked for
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var own = p.Modules().Where(m => p.PathOf(m)?.StartsWith(win, StringComparison.OrdinalIgnoreCase) != true).Select(m => m.Base).ToHashSet();
            bool Theirs(long at) => p.Modules().Any(m => !own.Contains(m.Base) && at >= m.Base && at < m.Base + m.Size);
            s.First(Kind.Int32, Match.Between, "1", "40", null, none);
            var kept = s.Take(int.MaxValue);
            s.WritableOnly = false;
            s.First(Kind.Int32, Match.Between, "1", "40", null, none);
            var every = s.Take(int.MaxValue);
            s.WritableOnly = true;
            Check("nothing found in Windows' own files", kept.Count > 0 && !kept.Any(h => Theirs(h.At)), $"{kept.Count(h => Theirs(h.At))} of {kept.Count}");
            Check("unless they are asked for", every.Any(h => Theirs(h.At)), every.Count + " found");
            // compare with a slow, obvious search of the same memory
            foreach (var (k, lo, hi) in new[] { (Kind.Int32, 5.0, 40.0), (Kind.Float, 0.5, 100), (Kind.Double, 1, 1000), (Kind.Int16, -5, -1), (Kind.Int64, 1, 9), (Kind.Byte, 200, 201) })
            {
                s.First(k, Match.Between, lo.ToString(CultureInfo.InvariantCulture), hi.ToString(CultureInfo.InvariantCulture), null, none);
                int size = Values.Size(k), step = Math.Min(size, 4);
                var want = new HashSet<long>();
                foreach (var r in p.Map().Where(r => r.Writable && (r.Module == null || own.Contains(r.Module.Base))))
                {
                    var b2 = new byte[r.Size];
                    int n = p.ReadSome(r.Base, b2, b2.Length);
                    for (int i = 0; i + size <= n; i += step)
                    {
                        var v = Values.Number(k, b2.AsSpan(i, size));
                        if (v >= lo && v <= hi)
                            want.Add(r.Base + i);
                    }
                }
                var got = s.Take(int.MaxValue).Select(h => h.At).ToHashSet();
                int d = want.Except(got).Count() + got.Except(want).Count();
                Check($"{k} agrees with a plain search", d <= 6 && got.Count == s.Count, $"{got.Count} found, {d} differ"); // a live process changes a few slots of its own
            }
        }

        static void Unknown(Proc p, Practice g)
        {
            using var s = new Scanner(p);
            var none = CancellationToken.None;
            s.First(Kind.Auto, Match.Unknown, null, null, null, none);
            s.Next(Match.Unchanged, null, null, null, none);
            long a = s.Count;
            g.Do("h10");
            s.Next(Match.Decreased, null, null, null, none);
            g.Do("h3");
            s.Next(Match.Decreased, null, null, null, none);
            s.Next(Match.Unchanged, null, null, null, none);
            Check("unknown value narrowed", s.Take(1000).Any(h => h.Kind == Kind.Float && p.F32(h.At) == 87) && s.Count < 60, $"{a} > {s.Count}");
        }

        /// <summary>Scrambled numbers, several values together, and comparing with an earlier search.</summary>
        static void Clever(Proc p, Practice g)
        {
            using var s = new Scanner(p);
            var none = CancellationToken.None;
            int secret = g.Gold ^ 0x5A5A5A5A;
            foreach (var c in new[] { "xor 5A5A5A5A", "plus -7", "from 1000", "times 10", "float xor 1234" })
            {
                var k = Coder.Parse(c);
                Check("scrambled " + c, k.ToString() == c && k.Decode(k.Encode(250)) == 250 && Coder.Of(k.Encode(250), 250, k.Encode(287), 287)?.Decode(k.Encode(99)) == 99, Coder.Of(k.Encode(250), 250, k.Encode(287), 287)?.ToString());
            }
            Check("thousandths with a rest", Coder.Of(73519137, 73519, 73486137, 73486)?.ToString() == "times 1000" && Coder.Of(100600, 101, 82400, 82)?.ToString() == "times 1000" && Coder.Of(73519137, 73519, 63486137, 73486) == null);
            Check("nonsense isn't a way", Coder.Parse("xor zz") == null && Coder.Parse("times 0") == null && Coder.Parse("") == null);
            long some = p.Alloc(64);
            void Put(params float[] l) => p.Write(some, l.SelectMany(BitConverter.GetBytes).ToArray());
            Put(8117.4f, 8117.4f, 8117.9f, 8117.1f);
            s.First(Kind.Auto, Match.Exact, "8117", null, null, none);
            Put(8117.4f, 8118.2f, 8117.2f, 8117.6f);
            s.Next(Match.Exact, "8118", null, null, none);
            Check("a fraction that stood still or fell isn't the number that rose", s.Take(50).Where(h => h.At >= some && h.At < some + 64).Select(h => h.At - some).OrderBy(x => x).SequenceEqual(new long[] { 4, 12 }), string.Join(" ", s.Take(50).Select(h => (h.At - some).ToString("X"))));
            Put(8117.4f, 8118.2f, 8117.2f, 8117.7f);
            s.Next(Match.Exact, "8118", null, null, none);
            Check("the same number again rules nothing out by that", s.Take(50).Count(h => h.At >= some && h.At < some + 64) == 2, s.Count + "");
            p.Free(some);
            s.First(Kind.Auto, Match.Hidden, g.Gold.ToString(), null, null, none);
            foreach (var n in new[] { 37, 5, 90 })
            {
                g.Do("g" + n);
                s.Next(Match.Hidden, g.Gold.ToString(), null, null, none);
            }
            var hits = s.Take(50);
            var how = hits.Select(h => (h, s.How(h))).ToList();
            Check("the scrambled gold is found", how.Any(x => x.Item2?.ToString() == "xor 5A5A5A5A" && p.I32(x.h.At) == (g.Gold ^ 0x5A5A5A5A)), $"{s.Count}: " + string.Join(", ", how.Select(x => x.Item2)));
            Check("and little else", s.Count <= 6);
            // a second fixed place, lower down, that holds the same world for a moment: the way to the player still begins at the one the code uses
            long world = p.Export(p.Main, "g_world");
            int word = p.PtrSize;
            var home_ = p.Map().First(r => r.Writable && r.Module == p.Main && r.Base <= world && r.Base + r.Size > world);
            var low = new byte[world - home_.Base];
            p.ReadSome(home_.Base, low, low.Length);
            long spare = 0;
            for (int i = low.Length - low.Length % 16 - 16; i >= 32 && spare == 0; i -= 16)
                if (low.AsSpan(i - 32, 48).IndexOfAnyExcept((byte)0) < 0)
                    spare = home_.Base + i;
            Check("a spare place below", spare != 0);
            if (spare != 0)
            {
                p.Write(spare, p.Read(world, word));
                var way = CppView.For(p)?.Owner(p.ReadPtr(p.ReadPtr(world) + word) + 0xC)?.Way?.ToString();
                p.Write(spare, new byte[word]);
                Check("the way begins where the code looks", way?.Contains($"{world - p.Main.Base:X} >") == true, way + $", not {spare - p.Main.Base:X}");
            }
            // ammo and damage and the gun's name sit in one object; health and most health in another
            s.First(Kind.Auto, Match.Group, $"{g.Ammo} 12", "16", null, none);
            Check("two values together", s.Take(1000).Any(h => h.At == g.AmmoAt), s.Count + "");
            long many = s.Count;
            g.Do("f");
            s.Next(Match.Group, $"{g.Ammo} 12", "16", null, none);
            Check("and again after a shot", s.Take(1000).Any(h => h.At == g.AmmoAt) && s.Count <= many, s.Count + "");
            s.First(Kind.Auto, Match.Group, "100 100 f:0", null, null, none);
            Check("the same value twice", s.Take(1000).Any(h => h.At == g.Player + (p.Is64 ? 12 : 8)));
            foreach (var bad in new[] { "5", "", "x:3 4", "1 b" })
                try
                {
                    s.First(Kind.Auto, Match.Group, bad, null, null, none);
                    Check("refused: " + bad, false);
                }
                catch (ArgumentException) { }
            // against the first search and a saved one
            long hp = g.Player + (p.Is64 ? 12 : 8);
            s.First(Kind.Float, Match.Unknown, null, null, null, none);
            g.Do("h10");
            s.Next(Match.Decreased, null, null, null, none);
            s.Save("ten");
            g.Do("h-10");
            s.Versus = "";
            s.Next(Match.Unchanged, null, null, null, none);
            Check("back to what it was at first", s.Take(5000).Any(h => h.At == hp), s.Count + "");
            s.Versus = "ten";
            s.Next(Match.IncreasedBy, "10", null, null, none);
            Check("ten more than the saved one", s.Take(5000).Any(h => h.At == hp), s.Count + "");
            s.Undo();
            s.Undo();
            s.Undo();
            Check("all the way back", s.Started && !s.CanUndo);
            s.First(Kind.Float, Match.Unknown, null, null, null, none);
            s.Versus = "ten";
            s.Next(Match.Increased, null, null, null, none);
            Check("a saved search outlives a new one", s.Take(5000).Any(h => h.At == hp), s.Count + "");
            s.Versus = null;
            s.Where = r => r.Module != null;
            s.First(Kind.Int32, Match.Unknown, null, null, null, none);
            s.Next(Match.Unchanged, null, null, null, none);
            Check("only where it was told to look", s.Take(100000).All(h => p.Modules().Any(m => h.At >= m.Base && h.At < m.Base + m.Size)) && s.Count > 0);
        }

        static void Text(Proc p, Practice g)
        {
            using var s = new Scanner(p);
            s.First(Kind.Text, Match.Exact, "Warden", null, null, CancellationToken.None);
            Check("text found", s.Count >= 1);
            s.First(Kind.Bytes, Match.Exact, "57 61 ?? 64 65 6E", null, null, CancellationToken.None);
            Check("bytes with gaps found", s.Count >= 1);
            string Said(string t, System.Text.Encoding e) => Values.Show(Kind.Text, e.GetBytes(t + "\0"));
            Check("texts are read both ways", new[] { "Guest", "A", "\u05E9\u05DC\u05D5\u05DD", "\u041F\u0440\u0438\u0432\u0435\u0442" }.All(t => Said(t, System.Text.Encoding.Unicode) == t && Said(t, System.Text.Encoding.UTF8) == t) && !Values.Wide(new byte[8]));
        }
    }
}
