using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCEngine
{
    public partial class LearnPage : PageBase
    {
        /// <summary>Where things really are in the practice game, read through the pointer it exports.</summary>
        class Truth { public long World, Player, Weapon, Health, Ammo, Damage, X, Gold; }
        class Mission { public string Name, Why; public string[] Steps; public Func<Truth, bool> Done; public Border Box; public TextBlock Mark; public bool Is; }
        readonly Mission[] all; static string Store => System.IO.Path.Combine(Log.Folder, "learn.txt"); int beat; long firstPlayer; Address lasting;

        public LearnPage()
        {
            InitializeComponent();
            all = new[]
            {
                new Mission { Name = "Find your health", Why = "A game's numbers are bytes in memory. Searching for a value, changing it, and searching again leaves only the one that follows.", Steps = new[] { "In Search, look for the Health number you see.", "Press H in the game to get hit, then search for the new number.", "When only a few are left, right-click one and choose Keep." }, Done = t => S.Kept.Any(k => k.At == t.Health) },
                new Mission { Name = "Never run out of ammo", Why = "Holding a value means PCEngine writes it back again and again, faster than the game uses it up.", Steps = new[] { "Find Ammo the same way. Space shoots.", "Keep it, then press the lock next to it." }, Done = t => S.Kept.Any(k => k.At == t.Ammo && k.Held) },
                new Mission { Name = "Make it a cheat", Why = "Once a value is yours, a cheat is one line that watches it. PCEngine writes the line for you.", Steps = new[] { "Find Gold and keep it, and name it Gold.", "Open Cheats and switch on Gold rises 5\u00D7 as much.", "Press G in the game: what you earn counts five times. Its line is in Script, to read and to change." }, Done = t => S.Scripts.Any(x => x.Lua && x.On && x.Text.StartsWith("gain(")) && S.Kept.Any(k => k.At == t.Gold) },
                new Mission { Name = "Find where you stand", Why = "Positions aren't shown anywhere. You can still find one by how it changes.", Steps = new[] { "New search: Position or height.", "Press the right arrow in the game, then narrow with Went up. Left arrow, then Went down.", "Keep the value that follows you left and right." }, Done = t => S.Kept.Any(k => k.At == t.X) },
                new Mission { Name = "Make your weapon stronger", Why = "Values that belong together sit together. The player holds a pointer to a weapon, and the weapon holds its damage.", Steps = new[] { "Double-click your kept health to see the whole Player.", "Follow the pointer to Rifle.", "Type a damage of 50 or more over the old one, then shoot." }, Done = t => S.Game.TryRead(t.Damage, 4, out var b) && BitConverter.ToInt32(b, 0) >= 50 },
                new Mission { Name = "Survive a new world", Why = "Press N and everything moves to new addresses. A path of pointers from a fixed place still finds it.", Steps = new[] { "Right-click your kept ammo and choose Find paths.", "Use the first path.", "Press N in the game. If the value is still right, the path works." }, Done = t => { var k = S.Kept.FirstOrDefault(k => k.Stable && k.At == t.Ammo && k.Address.Steps.Length > 0); if (k != null && lasting == null) { lasting = k.Address; firstPlayer = t.Player; } return k != null && firstPlayer != t.Player && firstPlayer != 0; } },
                new Mission { Name = "Turn damage off", Why = "Every change is made by an instruction. Find it, turn it off, and the game can't hurt you, or anyone: enemies use the same code.", Steps = new[] { "Right-click your kept health and choose What writes this?", "Press H in the game. The instruction appears in Access.", "Go to it, press Delete to turn it off, then press H again." }, Done = t => S.Changes.Any(c => { var f = Code.Function(S.Game, c.At); return f.start != 0 && f.start == hurt; }) },
                new Mission { Name = "See what belongs together", Why = "Values that change at the same moment usually come from the same event. Seeing when they change tells you how a game works before you read any code.", Steps = new[] { "Keep both Ammo and Gold.", "Open Timeline, then shoot an enemy until it dies.", "Every shot is a step down in Ammo. The step up in Gold falls on the last one: the reward is paid by the shot that kills." }, Done = t => new[] { t.Ammo, t.Gold }.All(a => S.Kept.Any(k => k.At == a && k.Track.Count > 2)) },
                new Mission { Name = "Find code without a value", Why = "Some things have no number to search for. But the code still runs only when they happen, and that is enough to find it.", Steps = new[] { "Open What ran and press Start.", "Shoot and look around in the game, but don't get hit. Then press It didn't.", "Press H in the game, then It happened. A few functions are left, and one of them hurts you." }, Done = t => S.Rounds >= 2 && S.Left <= 20 && S.LeftNow.Contains(hurt) },
                new Mission { Name = "Find the camera", Why = "Every 3D game keeps its camera as 16 numbers with a shape of their own, so they can be found without knowing one of them. They tell you where a place in the world is on the screen.", Steps = new[] { "Open Camera and press Find the camera.", "Press E in the game a few times, then press I turned.", "One that is left stands at 120, 150, 60." }, Done = t => S.ShotRounds > 0 && S.Shots is { Count: > 0 and <= 6 } l && l.Any(c => Math.Abs(c.Eye.x - 120) < .1 && Math.Abs(c.Eye.y - 150) < .1 && Math.Abs(c.Eye.z - 60) < .1) },
            };
            var done = File.Exists(Store) ? File.ReadAllLines(Store).ToHashSet() : new(); foreach (var m in all) { m.Is = done.Contains(m.Name); List.Children.Add(Card(m)); }
        }
        long hurt;

        Border Card(Mission m)
        {
            m.Mark = new TextBlock { FontFamily = (FontFamily)FindResource("Icons"), FontSize = 13, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 9, 0) }; var body = new StackPanel(); body.Children.Add(new TextBlock { Text = m.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold }); body.Children.Add(new TextBlock { Text = m.Why, Style = (Style)FindResource("Sub"), FontSize = 11.5, LineHeight = 16, Margin = new Thickness(0, 3, 0, 5) });
            for (int i = 0; i < m.Steps.Length; i++) { var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) }; var n = new TextBlock { Text = (i + 1).ToString(), Width = 18, Foreground = Ui.Brush("Faint") }; row.Children.Add(n); row.Children.Add(new TextBlock { Text = m.Steps[i], TextWrapping = TextWrapping.Wrap, FontSize = 12 }); body.Children.Add(row); }
            var d = new DockPanel(); d.Children.Add(m.Mark); d.Children.Add(body); m.Box = new Border { Style = (Style)FindResource("Group"), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 6), Child = d }; body.Children[0].SetValue(TextBlock.CursorProperty, System.Windows.Input.Cursors.Hand); ((TextBlock)body.Children[0]).MouseLeftButtonUp += (s, e) => Fold(m, body.Children[1].Visibility == Visibility.Visible); Paint(m); return m.Box;
        }
        static void Paint(Mission m) { Fold(m, m.Is); m.Mark.Text = m.Is ? "\uEC61" : "\uEA3A"; m.Mark.Foreground = Ui.Brush(m.Is ? "DReal" : "Faint"); }

        /// <summary>A finished mission shows only its name; a click opens it again.</summary>
        static void Fold(Mission m, bool shut) { var body = (Panel)((DockPanel)m.Box.Child).Children[1]; for (int i = 1; i < body.Children.Count; i++) body.Children[i].Visibility = shut ? Visibility.Collapsed : Visibility.Visible; }

        static Truth Read()
        {
            var p = S.Game; var g = p.Export(p.Main, "g_world"); if (g == 0) return null; int n = p.PtrSize; var t = new Truth { World = p.ReadPtr(g) }; t.Player = p.ReadPtr(t.World + n);
            int id = n; t.Health = t.Player + id + 4; t.X = t.Player + id + 12; long weapon = t.Player + (n == 8 ? 0x28 : 0x24); t.Weapon = p.ReadPtr(weapon); t.Ammo = t.Weapon + n; t.Damage = t.Ammo + 4; t.Gold = weapon + n + 16; return t;
        }
        bool Practice => S.Game?.Name.StartsWith("Practice") == true;
        public override void Shown() => Reset(); public override void Reset() { Start.Visibility = Practice ? Visibility.Collapsed : Visibility.Visible; firstPlayer = 0; lasting = null; hurt = Practice ? S.Game.Export(S.Game.Main, "HurtEntity") : 0; }
        /// <summary>Runs on every page: missions are done elsewhere in the app.</summary>
        public void Check()
        {
            if (!Practice || ++beat % 10 != 0) return; Truth t; try { t = Read(); } catch (BadAddress) { return; } if (t == null) return; if (hurt == 0) Reset();
            foreach (var m in all) if (!m.Is && m.Done(t)) { m.Is = true; Paint(m); try { Directory.CreateDirectory(Log.Folder); File.WriteAllLines(Store, all.Where(x => x.Is).Select(x => x.Name)); } catch (IOException e) { Log.Write(e.Message); } var next = all.FirstOrDefault(x => !x.Is); if (IsVisible || W.Practising) S.Say($"Mission done: {m.Name}." + (next == null ? " That was the last one." : $" Next: {next.Name}.")); }
        }
        internal bool Did(string mission) => all.First(m => m.Name == mission).Is;
        public (int done, int all) Progress => (all.Count(m => m.Is), all.Length);
        void StartClick(object s, RoutedEventArgs e) => W.OpenPractice();
    }
}
