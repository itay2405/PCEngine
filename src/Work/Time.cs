using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace PCEngine
{
    /// <summary>The game's clock: how fast it runs, and whether it runs at all.</summary>
    public partial class Session
    {
        SpeedHack clock; public const double Slowest = 0.02, Fastest = 50; public double Speed { get; private set; } = 1; public bool Frozen => Game?.Frozen == true; public event Action TimeChanged;
        /// <summary>Makes the game's time run faster or slower. Returns what is in the way, or null.</summary>
        public string SetSpeed(double x)
        {
            if (Game == null)
                return "Choose a game first.";
            if (Game.File_ != null)
                return Proc.NotRunning;
            if (!double.IsFinite(x) || x is < Slowest or > Fastest)
                return $"The speed goes from {Slowest} to {Fastest}.";
            try
            {
                if (clock == null && x == 1)
                    return null;
                if (clock == null)
                {
                    var home = Path.GetDirectoryName(Game.Process.MainModule.FileName);
                    var own = new HashSet<string>(Game.Process.Modules.Cast<ProcessModule>().Where(m => m.FileName.StartsWith(home, StringComparison.OrdinalIgnoreCase)).Select(m => m.ModuleName), StringComparer.OrdinalIgnoreCase);
                    var c = new SpeedHack(Game, Game.Modules().Where((m, i) => i == 0 || own.Contains(m.Name)));
                    if (c.Hooked == 0)
                        return "This game doesn't ask Windows for the time in a way PCEngine knows, so its speed can't be changed.";
                    clock = c;
                }
                clock.Set(x);
                Speed = x;
                TimeChanged?.Invoke();
                return null;
            }
            catch (Exception e) when (e is BadAddress or Win32Exception or InvalidOperationException) { return "The speed couldn't be changed: " + e.Message; }
        }
        static readonly double[] steps = { 0.02, 0.05, 0.1, 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 5, 10, 20, 50 }; public string Faster(bool up) => SetSpeed(up ? steps.FirstOrDefault(s => s > Speed + 1e-9, Fastest) : steps.LastOrDefault(s => s < Speed - 1e-9, Slowest));
        /// <summary>Stops all of the game, or lets it go on.</summary>
        public string Freeze(bool on)
        {
            if (Game == null)
                return "Choose a game first.";
            if (on && Debugger?.PausedAt != null)
                return "The debugger has already stopped the game.";
            try
            {
                Game.Freeze(on);
                TimeChanged?.Invoke();
                return null;
            }
            catch (InvalidOperationException e) { return e.Message; }
        }
        /// <summary>Lets a paused game run for about a frame.</summary>
        public async Task<string> Moment(int ms = 17)
        {
            if (!Frozen)
                return Freeze(true);
            var g = Game;
            try
            {
                g.Freeze(false);
                await Task.Delay(ms);
                if (Game == g)
                    g.Freeze(true);
                TimeChanged?.Invoke();
                return null;
            }
            catch (InvalidOperationException e) { return e.Message; }
        }
        void StopClock()
        {
            try
            {
                if (Game.Alive)
                {
                    Game.Freeze(false);
                    clock?.Set(1);
                }
            }
            catch (Exception e) when (e is BadAddress or InvalidOperationException) { Log.Write("clock: " + e.Message); }
            clock = null;
            Speed = 1;
            TimeChanged?.Invoke();
        }

        // ---- keys that work while playing ----

        Dictionary<string, List<int>> hot; readonly HashSet<string> held = new();
        /// <summary>Commands marked for it, from inside the game.</summary>
        void HotKeys(Func<int, bool> down)
        {
            if (hot == null)
            {
                hot = new();
                foreach (var c in Keymap.All.Where(c => c.Game))
                    foreach (var k in Keymap.Split(Keymap.KeysOf(c)))
                        hot[c.Id + "/" + k] = Keymap.Codes(k);
                Keymap.Changed -= Renew;
                Keymap.Changed += Renew;
            }
            foreach (var (id, keys) in hot)
            {
                bool now = keys.Count > 0;
                foreach (var k in keys)
                    now &= down(k);
                if (!now)
                    held.Remove(id);
                else if (held.Add(id))
                    Keymap.All.First(c => c.Id == id[..id.IndexOf('/')]).Do();
            }
        }
        void Renew() => hot = null;
    }

    public partial class MainWindow
    {
        ToggleButton pauseB; Button stepB, speedB; string waiting; Installed expected; DateTime since, looked; readonly DispatcherTimer slow = new() { Interval = TimeSpan.FromSeconds(2) };
        void Tell(string wrong)
        {
            if (wrong != null)
                Say(wrong);
        }
        static string Times(double x) => x.ToString("0.##", CultureInfo.InvariantCulture) + "\u00D7";
        void SetUpTime()
        {
            pauseB = Keymap.Tip(Bits.Switch("\uE769", "Pause the game", false, on => Tell(S.Freeze(on))), "Pause the game", "freeze");
            stepB = Keymap.Tip(Bits.Tool("\uE893", "Let it run for one frame", async () => Tell(await S.Moment())), "Let it run for one frame", "moment");
            speedB = Bits.Word("1\u00D7", "Game speed", SpeedMenu);
            speedB.MinWidth = 40;
            System.Windows.Automation.AutomationProperties.SetName(speedB, "Game speed");
            foreach (var b in new FrameworkElement[] { pauseB, stepB, speedB })
            {
                b.Height = 26;
                Clock.Children.Add(b);
            }
            S.TimeChanged += ShowTime;
            S.Opened += ShowTime;
            ShowTime();
            slow.Tick += (s, e) => Slowly();
            slow.Start();
            S.Opened += () => { waiting = null; Expect(null); if (S.Game.Process is { } p) { string path = null; try { path = p.MainModule?.FileName; } catch (Exception x) when (x is Win32Exception or InvalidOperationException) { } if (path != null) { var l = Prefs.Now.Recent; l.RemoveAll(r => r.Equals(path, StringComparison.OrdinalIgnoreCase)); l.Insert(0, path); if (l.Count > 12) l.RemoveRange(12, l.Count - 12); Prefs.Now.Save(); } } };
            S.Quit += n => waiting = Prefs.Now.Reattach ? n : null;
        }
        void ShowTime()
        {
            bool on = S.Game is { File_: null };
            Clock.IsEnabled = on;
            Clock.Opacity = on ? 1 : .4;
            pauseB.IsChecked = S.Frozen;
            pauseB.Content = S.Frozen ? "\uE768" : "\uE769";
            stepB.IsEnabled = S.Frozen;
            stepB.Opacity = S.Frozen ? 1 : .4;
            speedB.Content = Times(S.Speed);
            speedB.SetResourceReference(Control.ForegroundProperty, S.Speed == 1 ? "Muted" : "AccentText");
            Status();
        }
        void SpeedMenu()
        {
            var o = new List<Control>();
            foreach (var x in new[] { .1, .25, .5, 1, 1.5, 2, 3, 5, 10 })
            {
                var i = Ui.Item(Times(x) + (x == 1 ? "   normal" : ""), () => Tell(S.SetSpeed(x)));
                i.IsChecked = x == S.Speed;
                if (x == 1)
                    i.InputGestureText = Keymap.Label("speed.normal");
                o.Add(i);
            }
            o.Add(new Separator());
            o.Add(Acts.Do("Faster", "@speed.up", () => Tell(S.Faster(true))));
            o.Add(Acts.Do("Slower", "@speed.down", () => Tell(S.Faster(false))));
            o.Add(Ui.Item("Another speed\u2026", () => Ask("How many times the normal speed", S.Speed.ToString(CultureInfo.InvariantCulture), speedB, new Rect(0, 26, 0, 0), t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? S.SetSpeed(x) : "Type a number like 2 or 0.3.")));
            Ui.Menu(speedB, o);
        }
        /// <summary>Every two seconds: a game that restarted is opened again, and once in a while a newer PCEngine is looked for.</summary>
        void Slowly()
        {
            if (Setup.Installed && Prefs.Now.Updates && Updater.Now != Updater.Step.Ready && DateTime.Now - looked > TimeSpan.FromHours(Updater.Now == Updater.Step.Failed ? 1 : 24))
            {
                looked = DateTime.Now;
                _ = Updater.Check();
            }
            UpdateB.Visibility = Updater.Now == Updater.Step.Ready ? Visibility.Visible : Visibility.Collapsed;
            if (Home.Visibility == Visibility.Visible && WindowState != WindowState.Minimized)
                home.Renew();
            if (Came())
                return;
            if (waiting == null || S.Game != null)
                return;
            var l = Process.GetProcessesByName(waiting);
            if (l.FirstOrDefault(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch (InvalidOperationException) { return false; } }) is { } back)
            {
                waiting = null;
                if (OpenGame(back))
                    Say(S.Title + " is back, with your values and names.");
            }
        }
        /// <summary>Starts a game that is on this PC and opens it here once its window is there.</summary>
        public bool StartGame(Installed g)
        {
            if (g.Run() is { } bad)
            {
                Say(bad);
                return false;
            }
            Expect(g);
            Say($"{g.Name} is starting. PCEngine opens it when its window is there." + (g.Guard == null ? "" : $" It comes with {g.Guard}, which may keep PCEngine out. Stay away from online play: it can get you banned."));
            return true;
        }
        public void Expect(Installed g)
        {
            expected = g;
            since = DateTime.Now;
            if (g == null)
                home.Came();
        }
        /// <summary>Whether the game that was started is here now. A store may want to update it first, so this waits a while.</summary>
        bool Came()
        {
            if (expected is not { } g)
                return false;
            if (DateTime.Now - since > TimeSpan.FromMinutes(15))
            {
                Expect(null);
                return false;
            }
            foreach (var id in HomePage.Titles().Keys)
                try
                {
                    if (id == Environment.ProcessId || !g.Is(Installed.PathOf(id)))
                        continue;
                    Expect(null);
                    if (OpenGame(Process.GetProcessById(id)))
                        Say(S.Title + " is open.");
                    return true;
                }
                catch (ArgumentException) { /* it ended just now */ }
            return false;
        }
        void UpdateClick(object s, RoutedEventArgs e) => OpenSettings("Updates");

        /// <summary>The window comes back where it was, if that is still on a screen.</summary>
        void Place()
        {
            if (Prefs.Now.Window is { } r && r[2] >= MinWidth && r[3] >= MinHeight && r[0] + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && r[0] + r[2] - 100 > SystemParameters.VirtualScreenLeft && r[1] >= SystemParameters.VirtualScreenTop - 8 && r[1] + 60 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = r[0];
                Top = r[1];
                Width = r[2];
                Height = r[3];
            }
            if (Prefs.Now.Large)
                WindowState = WindowState.Maximized;
        }
        void Leaving()
        {
            if (ShowInTaskbar)
            {
                var b = RestoreBounds;
                if (!b.IsEmpty)
                    Prefs.Now.Window = new[] { b.Left, b.Top, b.Width, b.Height };
                Prefs.Now.Large = WindowState == WindowState.Maximized;
            }
            Prefs.Now.LastLayout = Mode ?? "Find";
            Prefs.Now.Save();
            if (Setup.Installed && Prefs.Now.Updates)
                Updater.Swap();
        }
    }

    public sealed partial class AiTools
    {
        string Time(Args a)
        {
            _ = G;
            var act = a.Str("do", "state");
            string bad = null;
            switch (act)
            {
                case "state":
                    break;
                case "pause":
                    bad = On(() => S.Freeze(true));
                    break;
                case "go":
                    bad = On(() => S.Freeze(false));
                    break;
                case "step":
                    bad = On(() => S.Moment(Math.Clamp(a.Int("ms", 17), 1, 10000))).GetAwaiter().GetResult();
                    break;
                case "speed":
                    bad = double.TryParse(a.Must("speed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? On(() => S.SetSpeed(x)) : "speed is a number like 0.5 or 2.";
                    break;
                default:
                    throw new ArgumentException("do: state, pause, go, step or speed.");
            }
            if (bad != null)
                throw new InvalidOperationException(bad);
            return On(() => $"The game {(S.Frozen ? "is paused" : "runs")}, at {S.Speed.ToString("0.##", CultureInfo.InvariantCulture)} times its normal speed.");
        }
    }
}
