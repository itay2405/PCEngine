using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Input;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>The app around the engine: every theme can be read, keys mean one thing, settings survive a damaged file, updates are checked before they are used.</summary>
        /// <summary>Installing and removing, in a folder of the test's own.</summary>
        static void Install(string home)
        {
            var (exe, link, desk, key) = (Setup.Exe, Setup.Shortcut, Setup.Desktop, Setup.Key);
            try
            {
                Setup.Exe = Path.Combine(home, "Programs", "PC Engine & co", "PCEngine.exe");
                Setup.Shortcut = Path.Combine(home, "PCEngine.lnk");
                Setup.Desktop = Path.Combine(home, "Desk.lnk");
                Setup.Key = @"Software\PCEngine-test-" + Environment.ProcessId;
                Check("nothing is there yet", Setup.There == null);
                Setup.Put();
                Setup.Links(true, true);
                Setup.Register();
                string Reg(string n)
                {
                    using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Setup.Key);
                    return k?.GetValue(n)?.ToString();
                }
                Check("Windows lists it", Reg("DisplayVersion") == Updater.Mine.ToString() && Reg("UninstallString") == $"\"{Setup.Exe}\" --remove", Reg("DisplayVersion"));
                Check("a desktop shortcut only when wanted", File.Exists(Setup.Desktop));
                Setup.Links(true, false);
                Check("and not when not", !File.Exists(Setup.Desktop) && File.Exists(Setup.Shortcut));
                Setup.Links(true, true);
                Check("it installs", File.Exists(Setup.Exe) && new FileInfo(Setup.Exe).Length == new FileInfo(Environment.ProcessPath).Length);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                Check("the Start menu leads to it", ((string)shell.CreateShortcut(Setup.Shortcut).TargetPath).Equals(Setup.Exe, StringComparison.OrdinalIgnoreCase));
                Setup.Put();
                Check("again over itself", File.Exists(Setup.Exe) && Directory.GetFiles(Path.GetDirectoryName(Setup.Exe), "*.old").Length == 1);
                using (File.OpenRead(Setup.Exe))
                {
                    Setup.Wipe();
                    Thread.Sleep(1500);
                    Check("removing waits while it runs", File.Exists(Setup.Exe));
                }
                var c = Stopwatch.StartNew();
                while (Directory.Exists(Path.GetDirectoryName(Setup.Exe)) && c.ElapsedMilliseconds < 8000)
                    Thread.Sleep(50);
                Check("and leaves nothing", !Directory.Exists(Path.GetDirectoryName(Setup.Exe)));
                Setup.Remove();
                Check("no shortcuts or entries either", !File.Exists(Setup.Shortcut) && !File.Exists(Setup.Desktop) && Reg("DisplayName") == null);
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Setup.Key, false); (Setup.Exe, Setup.Shortcut, Setup.Desktop, Setup.Key) = (exe, link, desk, key); }
            var root = Path.Combine(home, "unpacked");
            string D(string n, double hours)
            {
                var d = Path.Combine(root, n);
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "a.dll"), "x");
                Directory.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddHours(-hours));
                return d;
            }
            var mine = D("mine", 9);
            D("old", 9);
            D("new", 0);
            var runs = D("runs", 9);
            File.WriteAllText(Path.Combine(runs, "b.dll"), "x");
            Directory.SetLastWriteTimeUtc(runs, DateTime.UtcNow.AddHours(-9));
            using (File.OpenRead(Path.Combine(runs, "b.dll")))
                Updater.SweepUnpacked(root, mine + "\\");
            Check("old versions are cleared, not those in use", string.Join(" ", Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(x => x)) == "mine new runs" && Directory.GetFiles(runs).Length == 2, string.Join(" ", Directory.GetDirectories(root).Select(Path.GetFileName)));
        }

        /// <summary>A game that has only just been started is opened while Windows still loads its files.</summary>
        static void Starting()
        {
            int bad = 0, n = 40;
            string saw = "";
            for (int i = 0; i < n; i++)
            {
                using var q = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, i % 2 == 0 ? "Practice64.exe" : "Practice32.exe"), "--quiet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                try
                {
                    Thread.Sleep(i % 10);
                    using var p = Proc.Open(q);
                    var t = Stopwatch.StartNew();
                    var l = p.Modules();
                    if (l.FirstOrDefault()?.Name.StartsWith("Practice") != true || l.Any(m => m.Name == "" || m.Size == 0))
                    {
                        bad++;
                        saw += $"; {(i % 2 == 0 ? 64 : 32)}-bit after {t.ElapsedMilliseconds} ms: " + string.Join(" ", l.Select(m => m.Name));
                    }
                }
                finally { q.Kill(); }
            }
            Check("a game opened as it starts is seen whole", bad == 0, $"{bad} of {n} were not{saw}");
        }

        static void Spelled()
        {
            var b = new byte[] { 0, 0, 0xC8, 0x42, 7, 0, 0, 0, 1 };
            string As(string n) => Acts.Spellings.First(s => s.name == n).make(b);
            Check("bytes in every spelling", As("Hex") == "00 00 C8 42 07 00 00 00 01" && As("C++ array").StartsWith("unsigned char data[9] = { 0x00, 0x00, 0xC8,") && As("Python bytes") == "data = bytes.fromhex(\"0000C8420700000001\")" && As("Whole numbers").EndsWith(", 7") && As("Decimal numbers").StartsWith("100, "), As("Decimal numbers"));
        }

        static void Tracks()
        {
            Region R(long a, long n) => new()
            {
                Base = a,
                Size = n
            };
            string D(Region[] a, Region[] b) => string.Join(" ", MapDiff.Beyond(a.ToList(), b.ToList()).Select(r => $"{r.Base}+{r.Size}"));
            Check("what is new in memory", D(new[] { R(0, 10), R(20, 30), R(60, 5) }, new[] { R(0, 10), R(25, 5), R(40, 3) }) == "20+5 30+10 43+7 60+5" && D(new[] { R(5, 5) }, new[] { R(0, 100) }) == "" && D(new[] { R(0, 4), R(4, 4) }, new[] { R(2, 4) }) == "0+2 6+2" && D(new[] { R(1, 2) }, Array.Empty<Region>()) == "1+2");
            var l = new List<(double t, double v)> { (1, 100), (2, 90), (4, double.NaN), (5, 95) };
            Check("a value stays until it changes", double.IsNaN(Track.At(l, .5)) && Track.At(l, 1) == 100 && Track.At(l, 3.9) == 90 && double.IsNaN(Track.At(l, 4.5)) && Track.At(l, 99) == 95);
            Check("the range of a time", Track.Range(l, 1.5, 3) == (90, 100) && Track.Range(l, 2.5, 3) == (90, 90) && Track.Range(l, 4.1, 4.5) is var (lo, hi) && lo > hi);
        }

        /// <summary>A file that another program is reading just then is still replaced, and one that stays locked says so.</summary>
        static void Saving(string home)
        {
            var f = Path.Combine(home, "held.json");
            Disk.Save(f, "old");
            bool refused = false;
            using (File.OpenRead(f))
            {
                File.WriteAllText(f + ".x", "x");
                try
                {
                    File.Move(f + ".x", f, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { refused = true; }
            }
            Check("Windows refuses to replace a file being read", refused);
            var held = File.OpenRead(f);
            System.Threading.Tasks.Task.Run(() => { Thread.Sleep(100); held.Dispose(); });
            Disk.Save(f, "new");
            Check("a save waits for it", File.ReadAllText(f) == "new");
            using (File.OpenRead(f))
            {
                bool told = false;
                try
                {
                    Disk.Save(f, "never");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { told = true; }
                Check("and says so when it can't", told);
            }
            Check("what was there is kept", File.ReadAllText(f) == "new");
        }

        static void AppTest()
        {
            var folder = Log.Folder;
            var home = Path.Combine(Path.GetTempPath(), "pcengine-app-" + Guid.NewGuid().ToString("N")[..8]);
            Log.Folder = home;
            Directory.CreateDirectory(home);
            try
            {
                Saving(home);
                Starting();
                Spelled();
                Tracks();
                Install(home);
                Themes();
                KeyTest();
                Settings_(home);
                Update(home);
            }
            finally { Log.Folder = folder; Prefs.Forget(); try { Directory.Delete(home, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static void Themes()
        {
            foreach (var t in Skin.Themes)
            {
                var c = Skin.Mix(t, null);
                var bad = new List<string>();
                void Need(string a, string b, double n)
                {
                    var x = Skin.Contrast(c[a], c[b]);
                    if (x < n)
                        bad.Add($"{a} on {b} {x:0.00}");
                }
                Need("Rim", "Surface", 2.9);
                Need("Rim", "Raised", 2.9);
                Need("Face", "Sidebar", Skin.Contrast(c["Bg"], System.Windows.Media.Colors.White) < 2 ? 1.08 : 1.28);
                Need("Line", "Sidebar", 1.4);
                Need("Edge", "Sidebar", 1.95);
                Need("Hover", "Face", 1.15);
                Need("Text", "Face", 5);
                Need("Text", "Hover", 4.5);
                Need("Muted", "Face", 4.5);
                foreach (var on in new[] { "Bg", "Surface", "Surface2", "Raised" })
                {
                    Need("Text", on, 7);
                    Need("Muted", on, 4.5);
                }
                foreach (var k in new[] { "Faint", "DNumber", "DReal", "DText", "DPointer", "DCode", "Warn", "Bad", "AccentText" })
                    foreach (var on in new[] { "Bg", "Surface" })
                        Need(k, on, 4.4);
                Need("OnAccent", "Accent", 3.6);
                Need("DEmpty", "Bg", 3);
                Check(t.Name + " can be read", bad.Count == 0, string.Join(", ", bad));
            }
            var own = Skin.Mix(Skin.Themes[0], new Dictionary<string, string> { ["Bg"] = "#808080", ["Text"] = "#888888", ["DCode"] = "#808080" });
            Check("own colours that can't be read are pushed until they can", Skin.Contrast(own["Text"], own["Bg"]) >= 5 && Skin.Contrast(own["DCode"], own["Surface"]) >= 4.4, $"{Skin.Contrast(own["Text"], own["Bg"]):0.0}");
            Check("nonsense isn't a colour", Skin.Parse("#12").A == 0 && Skin.Parse("red").A == 0 && Skin.Parse("#GGGGGG").A == 0 && Skin.Parse("4C7DFF").A == 255);
        }
        static void KeyTest()
        {
            Check("keys as words", Keymap.Text(ModifierKeys.Control | ModifierKeys.Shift, Key.OemComma) == "Ctrl+Shift+," && Keymap.Text(ModifierKeys.None, Key.D5) == "5" && Keymap.Text(ModifierKeys.Alt, Key.LeftAlt) == null);
            Check("and as Windows' numbers", Keymap.Codes("Ctrl+Alt+Up").SequenceEqual(new[] { 0x11, 0x12, 0x26 }) && Keymap.Codes("Shift+F5").SequenceEqual(new[] { 0x10, 0x74 }) && Keymap.Codes("Num+").SequenceEqual(new[] { 0x6B }) && Keymap.Codes("Ctrl+").Count == 0, string.Join(",", Keymap.Codes("Ctrl+Alt+Up")));
            string did = "";
            var all = Keymap.All;
            try
            {
                Prefs.Forget();
                Keymap.All = new Command[] { new("a", "G", "A", "F5 / Ctrl+A", () => did += "a", Typing: true), new("b", "G", "B", "K", () => did += "b", Panel: "p"), new("c", "G", "C", "K", () => did += "c") };
                Command F(string k, bool inside = false, bool typing = false, bool game = true) => Keymap.Find(k, _ => inside, typing, game);
                Check("the panel's own meaning wins", F("K", true)?.Id == "b" && F("K")?.Id == "c");
                Check("letters type while typing", F("K", true, true) == null && F("F5", false, true)?.Id == "a");
                Check("nothing acts without a game", F("F5", game: false) == null);
                var a = Keymap.All[0];
                Keymap.Set(a, "F6");
                Check("a changed key", F("F6")?.Id == "a" && F("F5") == null && Keymap.Label("a") == "F6");
                Prefs.Forget();
                Check("is remembered", Keymap.KeysOf(a) == "F6");
                Check("a clash is known", Keymap.Clash(a with
                {
                    Id = "z"
                }, "K").Single().Id == "c");
                Keymap.Set(a, "");
                Check("a command can have no key", F("F6") == null && Keymap.Label("a") == "");
                Keymap.Set(a, a.Keys);
                Check("back to normal", Prefs.Now.Keys.Count == 0);
            }
            finally { Keymap.All = all; }
        }
        static void Settings_(string home)
        {
            var f = Path.Combine(home, "settings.json");
            Prefs.Forget();
            Prefs.Now.Theme = "Nord";
            Prefs.Now.Save();
            Prefs.Forget();
            Check("settings are kept", Prefs.Now.Theme == "Nord");
            File.WriteAllText(f, "{ \"Theme\": ");
            Prefs.Forget();
            Check("a damaged file gives the normal ones", Prefs.Now.Theme == "Crimson");
            Check("and is kept aside", File.Exists(f + ".unreadable"));
            File.WriteAllText(f, "{\"CodeSize\": 900, \"Keys\": null, \"Window\": [1]}");
            Prefs.Forget();
            Check("impossible values are put right", Prefs.Now.CodeSize == 22 && Prefs.Now.Keys != null && Prefs.Now.Window == null);
        }
        static void Update(string home)
        {
            var csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
            string Make(string v, int exit)
            {
                var s = Path.Combine(home, "a.cs");
                File.WriteAllText(s, $"[assembly:System.Reflection.AssemblyVersion(\"{v}.0\")] class A {{ static int Main() {{ return {exit}; }} }}");
                var o = Path.Combine(home, $"{v}-{exit}.exe");
                using var p = Process.Start(new ProcessStartInfo(csc, $"/nologo \"/out:{o}\" \"{s}\"") { CreateNoWindow = true, UseShellExecute = false });
                p.WaitForExit();
                return o;
            }
            string good = Environment.GetEnvironmentVariable("PCE_GOOD") ?? Make("9.1.0", 0), dead = Make("9.1.0", 3), old = Make("9.0.0", 0), place = Path.Combine(home, "app");
            Directory.CreateDirectory(place);
            var (feed, exe, mine) = (Updater.Feed, Updater.Exe, Updater.Mine);
            string answer = "";
            byte[] file = null;
            int port = 0;
            HttpListener web = null;
            for (int t = 0; web == null; t++)
            {
                port = 20000 + Random.Shared.Next(30000);
                var w = new HttpListener();
                w.Prefixes.Add($"http://127.0.0.1:{port}/");
                try
                {
                    w.Start();
                    web = w;
                }
                catch (HttpListenerException) when (t < 20) { }
            }
            new Thread(() => { try { while (true) { var c = web.GetContext(); var b = c.Request.Url.AbsolutePath == "/feed" ? System.Text.Encoding.UTF8.GetBytes(answer) : file; if (b == null || b.Length == 0) c.Response.StatusCode = 404; else c.Response.OutputStream.Write(b); c.Response.Close(); } } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { } }) { IsBackground = true }.Start();
            try
            {
                Updater.Feed = $"http://127.0.0.1:{port}/feed";
                Updater.Exe = Path.Combine(place, "PCEngine.exe");
                Updater.Mine = new Version(9, 0, 0);
                File.Copy(old, Updater.Exe);
                void Offer(string v, string f, string sum = null, string url = null)
                {
                    file = File.ReadAllBytes(f);
                    answer = $"{{\"tag_name\":\"v{v}\",\"assets\":[{{\"name\":\"PCEngine.exe\",\"size\":{file.Length},\"digest\":\"sha256:{sum ?? Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant()}\",\"browser_download_url\":\"{url ?? $"http://127.0.0.1:{port}/file"}\"}}]}}";
                }
                void Not(string what, string says)
                {
                    Updater.Check().Wait();
                    Check(what, Updater.Now == Updater.Step.Failed && Updater.Line.Contains(says) && !Updater.Swap(), Updater.Line);
                }
                Not("nothing published", "No published version");
                Offer("9.0.0", old);
                Updater.Check().Wait();
                Check("the same version is the newest", Updater.Now == Updater.Step.Newest, Updater.Line);
                Offer("9.1.0", good, new string('0', 64));
                Not("a damaged download", "damaged");
                Offer("9.1.0", good, "1");
                Not("no checksum", "no checksum");
                Offer("9.1.0", good, null, "http://example.com/x");
                Not("a file from elsewhere", "isn't on GitHub");
                Offer("9.2.0", good);
                Not("another version inside", "another version");
                Offer("9.1.0", dead);
                Not("one that doesn't start", "doesn't start");
                answer = "<html>";
                Not("no answer to speak of", "couldn't be read");
                Offer("9.1.0", good);
                Updater.Check().Wait();
                Check("a good one is ready", Updater.Now == Updater.Step.Ready, Updater.Line);
                using (var busy = new FileStream(Updater.Exe, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    Check("it goes in while the old one runs", Updater.Swap() && FileVersionInfo.GetVersionInfo(Updater.Exe).FileMinorPart == 1, Updater.Line);
                Check("the old one stays beside it", Directory.GetFiles(place, "*.old").Length == 1);
                Updater.Sweep();
                Check("until the next start", Directory.GetFiles(place, "*.old").Length == 0);
            }
            finally { web.Close(); (Updater.Feed, Updater.Exe, Updater.Mine) = (feed, exe, mine); }
        }

        /// <summary>Every function of the practice game watched at once, down to the one that hurts.</summary>
        static void HuntTest(Proc p, Practice g)
        {
            var a = Analysis.Run(p, p.Main);
            var all = a.Starts.Select(s => a.Base + s).Where(x => a.Owner(x) == 0).ToHashSet();
            long hurt = p.Export(p.Main, "HurtEntity");
            var before = p.Copy(p.Main);
            using (var d = new Debugger(p))
            {
                var t = d.Trap(all);
                Check("all functions are watched", t.Count == all.Count && all.Count > 300, all.Count + "");
                Check("and read as before", p.Read(hurt, 16).SequenceEqual(before.Skip((int)(hurt - a.Base)).Take(16)));
                g.Do("g1");
                g.Do("f");
                Check("many ran", t.Hits > 5, t.Hits + "");
                var left = all.Except(t.Ran).ToHashSet();
                Check("the one that hurts didn't", left.Contains(hurt));
                t = d.Trap(left);
                g.Do("h1");
                Check("now it did", t.Ran.Contains(hurt), string.Join(" ", t.Ran.Select(x => (x - a.Base).ToString("X"))));
                left = t.Ran.ToHashSet();
                t = d.Trap(left);
                for (int i = 0; i < 5; i++)
                    g.Do("g2");
                Check("the rest is quiet", !t.Ran.Contains(hurt) && left.Count < 8, left.Count + "");
                p.Write(hurt, p.Read(hurt, 4));
                g.Do("h2");
                Check("a write under it leaves it in place", t.Ran.Contains(hurt));
                var stop = d.Add(hurt, 1, Watch.Run);
                g.Do("h1");
                Check("other breakpoints still work", stop.Hits == 1, stop.Hits + "");
                t = d.Trap(all);
            }
            Check("nothing is left in the code", p.Read(a.Base + a.Sections.First(s => s.code).at, 0x4000).SequenceEqual(before.Skip(a.Sections.First(s => s.code).at).Take(0x4000)));
            double h = g.Health;
            g.Do("h1");
            Check("the game goes on", Math.Abs(h - g.Health - 1) < .01);
        }

        /// <summary>The practice game's camera stands at 120, 150, 60 and looks along its yaw, 20 degrees down.</summary>
        static void CameraTest(Proc p, Practice g)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var l = Cameras.Find(p);
            Check("cameras are found", l.Any(s => s.Sort == Cameras.Sort.Screen) && l.Any(s => s.Sort == Cameras.Sort.Turn), $"{l.Count} in {clock.ElapsedMilliseconds} ms");
            l = Cameras.Next(p, l, false);
            Check("standing still keeps them", l.Any(s => s.Sort == Cameras.Sort.Screen), l.Count + "");
            g.Do("y75");
            foreach (var s in l)
                Cameras.Read(p, s);
            l = Cameras.Next(p, l, true);
            Check("turning leaves the two", l.Count == 2 && l[0].Sort == Cameras.Sort.Screen && l[1].Sort == Cameras.Sort.Turn, l.Count + "");
            if (l.Count != 2)
                return;
            bool Near(double a, double b, double by = .02) => Math.Abs(a - b) < by;
            foreach (var s in l)
            {
                var e = s.Eye;
                var d = s.Looks;
                double y = 75 * Math.PI / 180;
                Check($"where the camera is and looks, from the {s.Sort} one", Near(e.x, 120) && Near(e.y, 150) && Near(e.z, 60) && Near(d.x, Math.Cos(.35) * Math.Cos(y)) && Near(d.y, Math.Cos(.35) * Math.Sin(y)) && Near(d.z, -Math.Sin(.35)), CameraPanel.Say(e) + " along " + CameraPanel.Say(d));
            }
            var c = l[0];
            var at = c.Eye;
            var to = c.Looks;
            Check("its angle", Near(c.Angle, 60, .1), c.Angle + "");
            Check("straight ahead is the middle", c.See(at.x + to.x * 50, at.y + to.y * 50, at.z + to.z * 50) is var (sx, sy, away) && Near(sx, .5) && Near(sy, .5) && Near(away, 50, .1));
            Check("behind is nowhere", c.See(at.x - to.x * 5, at.y - to.y * 5, at.z - to.z * 5) == null);
            Check("higher is higher up", c.See(at.x + to.x * 50, at.y + to.y * 50, at.z + to.z * 50 + 10) is var (hx, hy, _) && Near(hx, .5) && hy < .45);
            var m = new float[16];
            for (int i = 0; i < 16; i++)
                m[i] = c.M[i % 4 * 4 + i / 4];
            long room = p.Alloc(4096);
            p.Write(room, MemoryMarshal.AsBytes(m.AsSpan()).ToArray());
            var flat = new Cameras.Shot { At = room, Sort = Cameras.Sort.Screen, M = m, Was = m };
            Check("the other way of storing it is read the same", Cameras.Read(p, flat) && !flat.Turned && Near(flat.Eye.x, 120) && Near(flat.Eye.z, 60));
            g.Do("y30");
        }

        static void FindsTest(Proc p, Practice g)
        {
            var a = Analysis.Run(p, p.Main);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var l = Finds.Of(a);
            foreach (var f in l)
                log.WriteLine($"     {f.Sort}: {f.What} at +{f.At - a.Base:X}, {a.CountTo(f.At)} uses");
            var rand = l.Where(f => f.What == "C's rand()").ToList();
            Check("C's random generator is found once", rand.Count == 1);
            Check("and is used", rand.Count == 1 && a.CountTo(rand[0].At) > 0);
            Check("nothing is made up", l.All(f => f.Sort is not ("Cipher" or "Left in" or "Protection")));
            Check("quickly", clock.ElapsedMilliseconds < 3000, clock.ElapsedMilliseconds + " ms");
            Check("leftovers are told from other words", new[] { "GodMode", "Toggle noclip", "OpenDebugMenu", "give_item %s", "InfiniteAmmo" }.All(Finds.IsLeftover) && !new[] { "Godrick", "debug", "Give up?", "escheat", "Unlock the door" }.Any(Finds.IsLeftover));
            Check("the lowest number there is doesn't trip anything", Address.Parse("game.exe+10 > 8000000000000000") == null && Address.Parse("game.exe+10 > -8") != null);
            Check("words are taken from notes", NotesPanel.Word("gold is at Practice64.exe+1A20 > maybe", 14) == "Practice64.exe+1A20" && NotesPanel.Word("see Player::Hurt.", 6) == "Player::Hurt" && NotesPanel.Word("a  b", 1) == null);
        }

        /// <summary>The game's clock, asked through the very slot the game reads it from.</summary>
        static void ClockTest(Proc p, Practice g)
        {
            var s = new SpeedHack(p, p.Modules().Take(1));
            Check("the game's timers are found", s.Hooked > 0, s.Hooked + "");
            long buf = p.Alloc(8);
            long Now()
            {
                p.Call(s.Counter, buf);
                return p.I64(buf);
            }
            double Rate(double x)
            {
                s.Set(x);
                Now();
                long a = Now();
                var c = Stopwatch.StartNew();
                Thread.Sleep(400);
                long b = Now();
                return (b - a) / (c.Elapsed.TotalSeconds * Stopwatch.Frequency);
            }
            foreach (var x in new[] { 1, 3, .25, 1 })
            {
                var r = Rate(x);
                Check($"time runs at {x}", Math.Abs(r - x) < x * .15, r.ToString("0.00"));
            }
            long last = Now();
            bool back = false;
            for (int i = 0; i < 60; i++)
            {
                s.Set(i % 2 == 0 ? 10 : .1);
                long t = Now();
                back |= t < last;
                last = t;
            }
            Check("and never backwards", !back);
            var again = new SpeedHack(p, p.Modules().Take(1));
            again.Set(1);
            Check("a second look finds the same timers", again.Hooked == s.Hooked && again.Counter == s.Counter);
            p.Freeze(true);
            var waits = System.Threading.Tasks.Task.Run(() => g.Do("h1"));
            Check("a paused game does nothing", !waits.Wait(400));
            Check("it can be read", p.I32(p.Main.Base) != 0);
            bool no = false;
            try
            {
                p.Call(s.Counter, buf);
            }
            catch (InvalidOperationException) { no = true; }
            Check("nothing in it can be called", no);
            p.Freeze(false);
            Check("and it goes on", waits.Wait(3000));
        }
    }
}
