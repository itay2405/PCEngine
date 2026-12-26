using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCEngine;

namespace ACLab
{
    /// <summary>
    /// ACLab.exe --test DIR: tries every cheat in a running bot match and measures what the game does, with the same measurement taken
    /// first with the cheat off. The game's window is moved off the screen, no real mouse or keyboard is used.
    /// </summary>
    static class Test
    {
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f); [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f); [DllImport("user32")] static extern bool GetClientRect(IntPtr h, out Int32Rect r);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr h, int w, int t); [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr d, IntPtr o); [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32")] static extern bool DeleteDC(IntPtr o); [DllImport("user32")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr d);
        static int failed; static TextWriter log; static void Check(string what, bool ok, string more = "")
        {
            if (!ok)
                failed++;
            log.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}  {more}");
        }
        static void Go(Match m, Vec v) => m.Move(m.Self, v);
        /// <summary>A crashed game can sit behind its error message as a living process, so look for life in the match itself.</summary>
        static bool Moves(Match m)
        {
            var a = m.Bots();
            Thread.Sleep(700);
            var b = m.Bots();
            return !m.P.Process.HasExited && a.Any(x => b.Any(y => y.At == x.At && (y.O - x.O).Length > 0.01f));
        }
        static bool Alive(Match m, string after)
        {
            if (Moves(m))
                return true;
            Check("game alive after " + after, false);
            return false;
        }
        static bool Until(Func<bool> f, int ms)
        {
            for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(15))
                if (f())
                    return true;
            return f();
        }

        public static int Run(Cheats c, string dir)
        {
            log = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Directory.CreateDirectory(dir);
            c.Testing = true;
            Until(() => c.Match != null, 5000);
            if (c.Match == null)
            {
                log.WriteLine("no game: " + c.Status);
                return 1;
            }
            var win = c.Match.P.Process.MainWindowHandle;
            SetWindowPos(win, new IntPtr(1), -4000, 100, 0, 0, 0x11); // it has to be drawing already: the game works out where shots go while it draws
            Check("in a match", Until(() => c.Status == null, 6000), c.Status ?? "");
            if (c.Status != null)
                return 1;
            var m = c.Match;
            var p = m.P;
            Body Me() => m.Self;
            if (dir.EndsWith("probe"))
            {
                Until(() => m.HasMatrix, 3000);
                log.WriteLine($"matrix {m.HasMatrix}, map {m.HasWorld}, alive {Me().Alive}, yaw {Me().YawNow:0}, eye {Me().O}");
                Picture(win, c, dir);
                return 0;
            }
            if (!Me().Alive)
            {
                log.WriteLine("the player is dead: run notes/ac.sh for a fresh match");
                return 1;
            }
            c["Endless health"].On = true;
            Check("view matrix found", Until(() => m.HasMatrix, 4000));
            if (!m.HasMatrix)
            {
                log.WriteLine("the game isn't drawing");
                return 1;
            }
            Check("map found", Until(() => m.HasWorld, 6000));
            Thread.Sleep(300);
            var me = Me();
            Check("health held", me.HealthNow > 900, me.HealthNow + "");
            int deaths = p.I32(m.Me + Body.Deaths);
            void Fire(bool on) => p.Write(m.Me + Body.Attacking, (byte)(on ? 1 : 0));
            long Gun() => p.ReadPtr(m.Me + Body.Weapon);
            int Type() => p.I32(Gun() + 4);
            int Mag() => p.I32(m.Me + Body.Mag + Type() * 4);
            int Shots(int ms)
            {
                int total = 0, last = Mag();
                for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(3))
                {
                    Fire(true);
                    int now = Mag();
                    if (now < last)
                        total += last - now;
                    last = now;
                }
                Fire(false);
                return total;
            }

            if (!Alive(m, "health"))
                return 1;
            // recoil: how far the view climbs over the same burst
            float Climb()
            {
                p.Write(m.Me + Body.Pitch, 0f);
                Thread.Sleep(60);
                float top = 0;
                for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < 700; Thread.Sleep(3))
                {
                    Fire(true);
                    top = Math.Max(top, Math.Abs(p.F32(m.Me + Body.Pitch)));
                }
                Fire(false);
                Thread.Sleep(250);
                return top;
            }
            p.Write(m.Me + Body.Mag + Type() * 4, 20);
            float kick = Climb();
            p.Write(m.Me + Body.Mag + Type() * 4, 20);
            c["No recoil or spread"].On = true;
            Thread.Sleep(100);
            float calm = Climb();
            Check("recoil gone", kick > 0.3 && calm < kick / 10, $"view climbs {kick:0.00} degrees without, {calm:0.00} with");
            c["No recoil or spread"].On = false;
            Thread.Sleep(80);
            p.Write(m.Me + Body.Mag + Type() * 4, 20);
            int slow = Shots(900);
            p.Write(m.Me + Body.Mag + Type() * 4, 20);
            c["Rapid fire"].On = true;
            Thread.Sleep(100);
            int quick = Shots(900);
            Check("fires faster", quick > slow * 1.4, $"{slow} shots without, {quick} with");
            long bots = m.Bots().Count(b => p.ReadPtr(p.ReadPtr(b.At + Body.Weapon) + 0xC) == p.ReadPtr(Gun() + 0xC));
            Check("bots keep their own guns", bots == 0);
            if (!Alive(m, "rapid fire"))
                return 1;
            c["Rapid fire"].On = false;
            Thread.Sleep(80);
            c["Endless ammo"].On = true;
            Thread.Sleep(80);
            Shots(1500);
            Thread.Sleep(50);
            Check("magazine full after 1.5 s of fire", Mag() == 20, Mag() + "");

            if (!Alive(m, "ammo"))
                return 1;
            // the matrix: a bot placed at a known spot ahead must come out in the middle of the screen, and a step to the right must come out to the right
            p.Write(m.Me + Body.Pitch, 0f);
            Thread.Sleep(120);
            me = Me();
            var v = m.View() ?? new float[16];
            var ahead = Match.OnScreen(v, me.O + Match.Ahead(me.YawNow, me.PitchNow) * 40, 1000, 1000);
            var right = Match.OnScreen(v, me.O + Match.Ahead(me.YawNow + 15, me.PitchNow) * 40, 1000, 1000);
            Check("projection", ahead is { } q && Math.Abs(q.X - 500) < 40 && Math.Abs(q.Y - 500) < 40 && right is { } k && k.X > q.X + 50, $"{ahead} {right}");

            float open = Enumerable.Range(0, 36).Select(i => i * 10f).OrderByDescending(y => Enumerable.Range(1, 60).TakeWhile(n => m.Sees(Me().O, Me().O + Match.Ahead(y, 0) * n)).Count()).First();
            var start = Me().O; // the direction with the most room
            float Sprint()
            {
                Go(m, start);
                p.Write(m.Me + Body.Yaw, open);
                Thread.Sleep(250);
                var from = Me().O;
                p.Write(m.Me + Body.Move, (byte)1);
                Thread.Sleep(450);
                p.Write(m.Me + Body.Move, (byte)0);
                return (Me().O - from).Length;
            }
            float walk = Sprint();
            c["Fast run"].On = true;
            float run = Sprint();
            c["Fast run"].On = false;
            Check("runs faster", run > walk * 1.6, $"{walk:0.0} cubes in 0.45 s without, {run:0.0} with");
            if (!Alive(m, "fast run"))
                return 1;
            c["Blink"].On = true;
            Thread.Sleep(60);
            var here = Me().O;
            p.Write(m.Me + Body.Vel + 8, 0f);
            var bot = m.Bots().First(b => b.Alive);
            Go(m, bot.O with
            {
                Z = bot.O.Z + 1
            });
            Thread.Sleep(120);
            var there = Me().O;
            c["Blink"].On = false;
            Thread.Sleep(60);
            Check("blink", (there - here).Length > 3 && (Me().O - here).Length < 2, $"went {(there - here).Length:0.0} cubes away, came back to {(Me().O - here).Length:0.00}");

            if (!Alive(m, "blink"))
                return 1;
            // the real question: does it win? the same time standing still and shooting, without and with
            void Meet()
            {
                foreach (var b in m.Bots().Where(b => b.Alive))
                    for (int a = 0; a < 360; a += 20)
                    {
                        var at = b.O + Match.Ahead(a, 0) * 8;
                        if (m.Sees(b.O, at) && m.Sees(at, at with
                        {
                            Z = at.Z - 4
                        }) && m.Sees(at with
                        {
                            X = at.X + 1.5f
                        }, at with
                        {
                            X = at.X - 1.5f
                        }) && m.Sees(at with
                        {
                            Y = at.Y + 1.5f
                        }, at with
                        {
                            Y = at.Y - 1.5f
                        }))
                        {
                            Go(m, at);
                            return;
                        }
                    }
            }
            int Frags(int ms)
            {
                long next = 0;
                int f = Me().FragsNow;
                for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(4))
                {
                    if (t.ElapsedMilliseconds >= next)
                    {
                        Meet();
                        next += 1200;
                    }
                    if (!c["Triggerbot"].On)
                        Fire(true);
                }
                Fire(false);
                return Me().FragsNow - f;
            }
            c.SeenOnly = true;
            int plain = Frags(7000);
            if (!Alive(m, "plain firing"))
                return 1;
            c["No recoil or spread"].On = true;
            c["Aimbot"].On = true;
            c["Triggerbot"].On = true;
            int hits = Frags(7000);
            Check("aimbot and triggerbot win fights", hits >= plain + 2, $"{plain} kills in 7 s without, {hits} with, from the same kind of spots");
            if (!Alive(m, "aiming"))
                return 1;
            c["One-hit kills"].On = true;
            Thread.Sleep(100);
            Check("bots at 1 health", m.Bots().Where(b => b.Alive).All(b => b.HealthNow <= 1));
            int one = Frags(5000);
            Check("still going", Moves(m));
            log.WriteLine($"     {one} kills in 5 s with one-hit kills");
            c["Triggerbot"].On = false;
            Meet();
            Thread.Sleep(250);
            Picture(win, c, dir);
            c["Aimbot"].On = false;
            Check("never died", p.I32(m.Me + Body.Deaths) == deaths);

            foreach (var x in c.All)
                x.On = false;
            Thread.Sleep(150);
            Check("everything is put back", p.ReadPtr(Gun() + 0xC) is var info && p.Map0(info) != null && p.Map().At(info)?.Module != null && Me().HealthNow <= 100);
            Check("game still running", p.Alive && !p.Process.HasExited && Moves(m), "bots still move");
            log.WriteLine(failed == 0 ? "all good" : failed + " failed");
            return failed;
        }

        /// <summary>A picture of the game with the overlay drawn on it, and one of the lab's window.</summary>
        static void Picture(IntPtr win, Cheats c, string dir)
        {
            c["Wallhack"].On = c["Radar"].On = true;
            Thread.Sleep(50);
            GetClientRect(win, out var r);
            int w = r.Width, h = r.Height;
            var screen = GetDC(IntPtr.Zero);
            var dc = CreateCompatibleDC(screen);
            var bmp = CreateCompatibleBitmap(screen, w, h);
            var old = SelectObject(dc, bmp);
            PrintWindow(win, dc, 3);
            SelectObject(dc, old);
            var shot = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            DeleteObject(bmp);
            DeleteDC(dc);
            ReleaseDC(IntPtr.Zero, screen);
            var s = new Scene(c) { Shown = true, Width = w, Height = h };
            s.Measure(new Size(w, h));
            s.Arrange(new Rect(0, 0, w, h));
            s.UpdateLayout();
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
                d.DrawImage(shot, new Rect(0, 0, w, h));
            Save(Path.Combine(dir, "wallhack.png"), w, h, 96, v, s);
            var l = new LabWindow(c) { Left = -6000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            l.Show();
            l.Pick(c["Aimbot"]);
            l.UpdateLayout();
            var root = (FrameworkElement)l.Content;
            var bg = new DrawingVisual();
            double W = l.ActualWidth, H = l.ActualHeight;
            using (var d = bg.RenderOpen())
                d.DrawRectangle(l.Background, null, new Rect(0, 0, W, H));
            Save(Path.Combine(dir, "lab.png"), (int)W, (int)H, 96, bg, root);
            l.Close();
        }
        static void Save(string f, int w, int h, double dpi, params Visual[] v)
        {
            var b = new RenderTargetBitmap(w, h, dpi, dpi, PixelFormats.Pbgra32);
            foreach (var x in v)
                b.Render(x);
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b));
            using var o = File.Create(f);
            e.Save(o);
        }
    }
}
