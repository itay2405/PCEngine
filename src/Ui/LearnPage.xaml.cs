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
        class Truth
        {
            public long World, Player, Weapon, Health, Ammo, Damage, X, Gold, Gems, Chest; public bool Open => S.Game.I32(Chest) != 0; public int Tried => S.Game.I32(Chest + 4); public bool Found => S.Game.I32(Chest + 8) != 0; public int Hits => S.Game.I32(Chest + 12); public float Mine => S.Game.F32(Health); public float Theirs
            {
                get
                {
                    var p = S.Game;
                    int n = p.PtrSize, all = p.I32(World + 18 * n);
                    float o = 0;
                    for (int i = 1; i < all && i < 16; i++)
                        o += p.F32(p.ReadPtr(World + 2 * n + i * n) + n + 4);
                    return o;
                }
            }
        }
        class Mission
        {
            public string Name, Why; public string[] Steps; public Func<Truth, bool> Done; /// <summary>The same in AssaultCube.</summary>
            public Func<Arena, bool> In; public bool Is;
        }
        readonly Mission[] all; readonly (string name, int from)[] groups = { ("First steps", 0), ("Read the code", 10), ("A real game: AssaultCube", 15) }; Mission shown; int chapter = -1; static string Store => System.IO.Path.Combine(Log.Folder, "learn.txt"); int beat; long firstPlayer; Address lasting;

        public LearnPage()
        {
            InitializeComponent();
            all = new[]
            {
                new Mission { Name = "Find your health", Why = "A game's numbers are bytes in memory. Searching for a value, changing it, and searching again leaves only the one that follows.", Steps = new[] { "In Search, look for the Health number you see.", "Press H in the game to get hit, then search for the new number.", "When only a few are left, right-click one and choose Keep." }, Done = t => S.Kept.Any(k => k.At == t.Health) },
                new Mission { Name = "Never run out of ammo", Why = "Holding a value means PCEngine writes it back again and again, faster than the game uses it up.", Steps = new[] { "Find Ammo the same way. Space shoots.", "Keep it, then press the lock next to it." }, Done = t => S.Kept.Any(k => k.At == t.Ammo && k.Held) },
                new Mission { Name = "Make it a cheat", Why = "A number changes because a piece of the game's code writes it. A cheat sits at that code and decides how much of the change counts.", Steps = new[] { "Open [Make a cheat|make] and find Gold: type it, press G in the game, type the new number.", "Choose *Rises 5\u00D7 as fast*, then *Watch it change*, and press G in the game once more.", "*Switch the cheat on* and press G again: what you earn counts five times. This works the same in any game." }, Done = t => S.Scripts.Any(x => x.Lua && x.On && (x.Text.StartsWith("gain(") || x.Text.StartsWith("steer{"))) && S.Kept.Any(k => k.At == t.Gold) },
                new Mission { Name = "Find where you stand", Why = "Positions aren't shown anywhere. You can still find one by how it changes.", Steps = new[] { "New search: Position or height.", "Press the right arrow in the game, then narrow with Went up. Left arrow, then Went down.", "Keep the value that follows you left and right." }, Done = t => S.Kept.Any(k => k.At == t.X) },
                new Mission { Name = "Make your weapon stronger", Why = "Values that belong together sit together. The player holds a pointer to a weapon, and the weapon holds its damage.", Steps = new[] { "Double-click your kept health to see the whole Player.", "Follow the pointer to Rifle.", "Type a damage of 50 or more over the old one, then shoot." }, Done = t => S.Game.TryRead(t.Damage, 4, out var b) && BitConverter.ToInt32(b, 0) >= 50 },
                new Mission { Name = "Survive a new world", Why = "Press N and everything moves to new addresses. A path of pointers from a fixed place still finds it.", Steps = new[] { "Right-click your kept ammo and choose Find paths.", "Use the first path.", "Press N in the game. If the value is still right, the path works." }, Done = t => { var k = S.Kept.FirstOrDefault(k => k.Stable && k.At == t.Ammo && k.Address.Steps.Length > 0); if (k != null && lasting == null) { lasting = k.Address; firstPlayer = t.Player; } return k != null && firstPlayer != t.Player && firstPlayer != 0; } },
                new Mission { Name = "Turn damage off", Why = "Every change is made by an instruction. Find it, turn it off, and the game can't hurt you, or anyone: enemies use the same code.", Steps = new[] { "Right-click your kept health and choose What writes this?", "Press H in the game. The instruction appears in Access.", "Go to it, press Delete to turn it off, then press H again." }, Done = t => S.Changes.Any(c => { var f = Code.Function(S.Game, c.At); return f.start != 0 && f.start == hurt; }) },
                new Mission { Name = "See what belongs together", Why = "Values that change at the same moment usually come from the same event. Seeing when they change tells you how a game works before you read any code.", Steps = new[] { "Keep both Ammo and Gold.", "Open Timeline, then shoot an enemy until it dies.", "Every shot is a step down in Ammo. The step up in Gold falls on the last one: the reward is paid by the shot that kills." }, Done = t => new[] { t.Ammo, t.Gold }.All(a => S.Kept.Any(k => k.At == a && k.Track.Count > 2)) },
                new Mission { Name = "Find code without a value", Why = "Some things have no number to search for. But the code still runs only when they happen, and that is enough to find it.", Steps = new[] { "Open What ran and press Start.", "Shoot and look around in the game, but don't get hit. Then press It didn't.", "Press H in the game, then It happened. A few functions are left, and one of them hurts you." }, Done = t => S.Rounds >= 2 && S.Left <= 20 && S.LeftNow.Contains(hurt) },
                new Mission { Name = "Find the camera", Why = "Every 3D game keeps its camera as 16 numbers with a shape of their own, so they can be found without knowing one of them. They tell you where a place in the world is on the screen.", Steps = new[] { "Open Camera and press Find the camera.", "Press E in the game a few times, then press I turned.", "One that is left stands at 120, 150, 60." }, Done = t => S.ShotRounds > 0 && S.Shots is { Count: > 0 and <= 6 } l && l.Any(c => Math.Abs(c.Eye.x - 120) < .1 && Math.Abs(c.Eye.y - 150) < .1 && Math.Abs(c.Eye.z - 60) < .1) },
                new Mission { Name = "Open the chest", Why = "Somewhere one jump decides between yes and no. The words on the screen lead to it.", Steps = new[] { "Press C in the game and type any four digits. It says Wrong code.", "Find those words in [Strings|strings] and double-click them: that shows the code that uses them.", "Just above, a jump goes past them. Right-click it, choose *Always take this jump*, and try any code again." }, Done = t => t.Open && t.Tried != Right },
                new Mission { Name = "Work out the code", Why = "Changing a decision opens this chest. Understanding it opens every chest like it.", Steps = new[] { "Put the jump back, and press N in the game for a new world with a closed chest.", "Read the same function in [Pseudocode|pseudo]. It does a sum with the digits you typed and compares the result.", "Do the sum backwards, press C and type the right four digits." }, Done = t => t.Open && t.Tried == Right },
                new Mission { Name = "The key nobody mentions", Why = "Makers leave keys for themselves in their games. The code that listens to the keyboard knows them all.", Steps = new[] { "Put the cursor on the name of the function you just read and press X. One of its two callers is long: open it.", "In [Pseudocode|pseudo] you see a *switch* with a case for every key. Most of them are named at the bottom of the game's window.", "Press the one that isn't." }, Done = t => t.Found },
                new Mission { Name = "A number that hides", Why = "Some games store money scrambled, so that a normal search never finds it. But it still moves when you earn something.", Steps = new[] { "[Search for a hidden number|search:A number the game hides] and type the Gems you see.", "Press J in the game and type the new number. Again, until one is left.", "PCEngine says how it was hidden. Keep it, and type any number of gems you like." }, Done = t => S.Kept.Any(k => k.At == t.Gems) },
                new Mission { Name = "Only you are safe", Why = "The code that hurts you also hurts your enemies. A few lines of your own can tell you apart.", Steps = new[] { "Open your Player in [Object|inspect] and compare it with an enemy: the number at 24 is 1 for you and 2 for them.", "Go to HurtEntity in [Functions|functions] and choose *Write a script that hooks this* on its first line.", "Below *your code here* write these four lines, and switch it on:\ncmp dword ptr [rcx+24],1\njne others\nret\nothers:", "Press H, then shoot. You stay as you are, they don't." }, Done = Safe },
            }.Concat(Shooter()).ToArray();
            var done = File.Exists(Store) ? File.ReadAllLines(Store).ToHashSet() : new();
            foreach (var m in all)
                m.Is = done.Contains(m.Name);
            shown = all.FirstOrDefault(m => !m.Is);
            chapter = Of(shown);
            Fill();
        }
        int Of(Mission m) => m == null ? -1 : Array.FindLastIndex(groups, g => g.from <= Array.IndexOf(all, m));
        const int Right = 4938; (int hits, float mine, float theirs)? before;
        /// <summary>A script of theirs is on, they were hit without losing health, and an enemy did lose some.</summary>
        bool Safe(Truth t)
        {
            if (!S.Scripts.Any(x => x.On && !x.Lua))
            {
                before = null;
                return false;
            }
            var (hits, mine, theirs) = (t.Hits, t.Mine, t.Theirs);
            if (before is not { } b || mine < b.mine || theirs > b.theirs)
            {
                before = (hits, mine, theirs);
                return false;
            }
            return hits > b.hits && theirs < b.theirs;
        }
        long hurt;

        // ---- "How do I…?": the same questions in every game, answered for this one ----
        Guides.Guide open; bool chosen;
        void TabClick(object s, RoutedEventArgs e)
        {
            chosen = true;
            Tab(s == AskTab);
        }
        void Tab(bool asks)
        {
            AskTab.IsChecked = asks;
            MissionTab.IsChecked = !asks;
            Asks.Visibility = asks ? Visibility.Visible : Visibility.Collapsed;
            Missions.Visibility = asks ? Visibility.Collapsed : Visibility.Visible;
            if (asks)
                FillAsks();
        }
        /// <summary>Opens one of the questions, from wherever somebody got stuck.</summary>
        internal void Ask(Guides.Guide g)
        {
            open = g;
            chosen = true;
            Tab(true);
            (AskList.Children.Cast<FrameworkElement>().FirstOrDefault(x => ReferenceEquals(x.Tag, g)))?.BringIntoView();
        }
        void FillAsks()
        {
            AskList.Children.Clear();
            foreach (var g in Guides.All)
            {
                var head = new Button { Content = g.Ask, HorizontalContentAlignment = HorizontalAlignment.Left, Style = (Style)Bits.Res("AskHead"), Tag = open == g ? "open" : null };
                head.Click += (s, e) => { open = open == g ? null : g; FillAsks(); (AskList.Children.Cast<Border>().First(x => ReferenceEquals(x.Tag, g)).Child as Panel)?.Children[0].Focus(); };
                var body = new StackPanel { Children = { head } };
                if (open == g)
                {
                    var steps = g.Steps(S);
                    for (int i = 0; i < steps.Length; i++)
                    {
                        var row = new DockPanel { Margin = new Thickness(26, i == 0 ? 0 : 3, 10, i == steps.Length - 1 ? 9 : 2) };
                        row.Children.Add(new TextBlock { Text = (i + 1).ToString(), Width = 18, FontSize = 12, Foreground = Ui.Brush("Faint") });
                        row.Children.Add(Guides.Text(steps[i], Lead));
                        body.Children.Add(row);
                    }
                }
                AskList.Children.Add(new Border { Style = (Style)FindResource("Group"), Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 5), Child = body, Tag = g });
            }
        }
        /// <summary>Where a link of a step leads: a panel, and what to look for in it.</summary>
        internal void Lead(string to)
        {
            var (where, what) = to.IndexOf(':') is var i and > 0 ? (to[..i], to[(i + 1)..]) : (to, null);
            if (where == "settings")
            {
                W.OpenSettings(what);
                return;
            }
            if (where == "web")
            {
                if (what.StartsWith("https://"))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true })?.Dispose();
                return;
            }
            if (where == "games")
            {
                W.ShowHome();
                return;
            }
            if (S.Game == null)
            {
                W.Say("Choose a game first.");
                return;
            }
            W.Open(where);
            if (where == "cheats")
                W.Panel<CheatsPanel>("cheats").Look(what ?? "");
            else if (where == "search" && what != null)
                W.Panel<SearchPage>("search").Use(what);
        }

        /// <summary>One mission is open at a time: the next one, or the one that was clicked.</summary>
        void Fill()
        {
            List.Children.Clear();
            for (int g = 0; g < groups.Length; g++)
            {
                var mine = all.Skip(groups[g].from).Take((g + 1 < groups.Length ? groups[g + 1].from : all.Length) - groups[g].from).ToList();
                int me = g;
                var top = new Button { Content = groups[g].name, HorizontalContentAlignment = HorizontalAlignment.Left, FontWeight = FontWeights.SemiBold, Style = (Style)Bits.Res("AskHead"), Tag = chapter == g ? "open" : null };
                System.Windows.Automation.AutomationProperties.SetName(top, $"{groups[g].name}, {mine.Count(m => m.Is)} of {mine.Count} done");
                top.Click += (s, e) => { chapter = chapter == me ? -1 : me; Fill(); List.Children.OfType<Grid>().First(x => Equals(x.Tag, me)).Children[0].Focus(); };
                List.Children.Add(new Grid { Tag = g, Margin = new Thickness(0, g == 0 ? 0 : 6, 0, 4), Children = { top, new TextBlock { Text = $"{mine.Count(m => m.Is)} of {mine.Count}", FontSize = 11.5, Foreground = Ui.Brush("Faint"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false } } });
                if (chapter != g)
                    continue;
                foreach (var m in mine)
                {
                    var head = new Button { Content = m.Name, HorizontalContentAlignment = HorizontalAlignment.Left, Style = (Style)Bits.Res("AskHead"), Tag = shown == m ? "open" : null };
                    System.Windows.Automation.AutomationProperties.SetName(head, m.Name + (m.Is ? ", done" : ""));
                    head.Click += (s, e) => { shown = shown == m ? null : m; Fill(); List.Children.OfType<Border>().First(x => ReferenceEquals(x.Tag, m)).Child.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First)); };
                    var line = new Grid { Children = { head } };
                    if (m.Is)
                        line.Children.Add(new TextBlock { Text = "\uEC61", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 13, Foreground = Ui.Brush("DReal"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false });
                    var body = new StackPanel { Children = { line } };
                    if (shown == m)
                    {
                        body.Children.Add(new TextBlock { Text = m.Why, Style = (Style)FindResource("Sub"), FontSize = 11.5, LineHeight = 16, Margin = new Thickness(26, 0, 10, 6) });
                        for (int i = 0; i < m.Steps.Length; i++)
                        {
                            var said = m.Steps[i].Split('\n');
                            var row = new DockPanel { Margin = new Thickness(26, 2, 10, i == m.Steps.Length - 1 ? 9 : 2) };
                            row.Children.Add(new TextBlock { Text = (i + 1).ToString(), Width = 18, FontSize = 12, Foreground = Ui.Brush("Faint") });
                            var text = new StackPanel { Children = { Guides.Text(said[0], Lead) } };
                            if (said.Length > 1)
                            {
                                var code = new TextBox { Text = string.Join("\r\n", said.Skip(1)), IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.Brush("Text"), FontFamily = (FontFamily)FindResource("MonoFont"), FontSize = 12, Padding = new Thickness(0), Margin = new Thickness(-2, 4, 0, 2) };
                                System.Windows.Automation.AutomationProperties.SetName(code, "Lines to copy");
                                text.Children.Add(code);
                            }
                            row.Children.Add(text);
                            body.Children.Add(row);
                        }
                    }
                    List.Children.Add(new Border { Style = (Style)FindResource("Group"), Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 5), Child = body, Tag = m });
                }
            }
        }

        static Truth Read()
        {
            var p = S.Game;
            var g = p.Export(p.Main, "g_world");
            if (g == 0)
                return null;
            int n = p.PtrSize;
            var t = new Truth { World = p.ReadPtr(g) };
            t.Player = p.ReadPtr(t.World + n);
            int id = n;
            t.Health = t.Player + id + 4;
            t.X = t.Player + id + 12;
            long weapon = t.Player + (n == 8 ? 0x28 : 0x24);
            t.Weapon = p.ReadPtr(weapon);
            t.Ammo = t.Weapon + n;
            t.Damage = t.Ammo + 4;
            t.Gold = weapon + n + 16;
            t.Gems = t.Gold + (n == 8 ? 0x14 : 0x18);
            t.Chest = t.World + (n == 8 ? 0x98 : 0x50);
            return t;
        }
        bool Practice => S.Game?.Name.StartsWith("Practice") == true;
        public override void Shown() => Reset(); public override void Reset()
        {
            if (!chosen)
                Tab(!Practice && !Arena.Runs(S.Game) && S.Game != null);
            else if (Asks.Visibility == Visibility.Visible)
                FillAsks();
            Start.Visibility = Practice || Arena.Runs(S.Game) ? Visibility.Collapsed : Visibility.Visible;
            if ((Practice || Arena.Runs(S.Game)) && all.FirstOrDefault(m => !m.Is && m.In != null == !Practice) is { } next && Of(next) != chapter && !(chapter >= 0 && all[groups[chapter].from].In != null == !Practice))
            { // the lessons of the game that was just opened
                shown = next;
                chapter = Of(next);
                Fill();
            }
            firstPlayer = 0;
            lasting = null;
            hurt = Practice ? S.Game.Export(S.Game.Main, "HurtEntity") : 0;
        }
        /// <summary>Runs on every page: missions are done elsewhere in the app.</summary>
        public void Check()
        {
            bool arena = Arena.Runs(S.Game);
            if (!Practice && !arena || ++beat % 10 != 0)
                return;
            Truth t = null;
            Arena a = null;
            try
            {
                if (arena)
                    a = Arena.Read(S);
                else
                    t = Read();
            }
            catch (BadAddress) { return; }
            if (t == null && a == null)
                return;
            if (hurt == 0 && !arena)
                Reset();
            bool Right_(Mission m)
            {
                try
                {
                    return (arena ? m.In?.Invoke(a) : m.Done?.Invoke(t)) == true;
                }
                catch (BadAddress) { return false; } // a new match has just begun
            }
            foreach (var m in all)
                if (!m.Is && Right_(m))
                {
                    m.Is = true;
                    if (shown == m)
                    {
                        shown = all.SkipWhile(x => x != m).Concat(all).FirstOrDefault(x => !x.Is);
                        chapter = Of(shown);
                    }
                    Fill();
                    try
                    {
                        Directory.CreateDirectory(Log.Folder);
                        File.WriteAllLines(Store, all.Where(x => x.Is).Select(x => x.Name));
                    }
                    catch (IOException e) { Log.Write(e.Message); }
                    var next = all.FirstOrDefault(x => !x.Is && x.In != null == arena);
                    if (IsVisible || arena || W.Practising)
                        S.Say($"Mission done: {m.Name}." + (next == null ? " That was the last one in this game." : $" Next: {next.Name}."));
                }
        }
        /// <summary>Where the steps of all lessons lead, and names that stand for two of them: what is done is remembered by name.</summary>
        internal IEnumerable<string> Links => all.SelectMany(m => m.Steps).SelectMany(Guides.Links).Distinct(); internal IEnumerable<string> Twice => all.GroupBy(m => m.Name).Where(g => g.Count() > 1).Select(g => g.Key);
        internal string Lines(string mission) => string.Join("\r\n", all.First(m => m.Name == mission).Steps.SelectMany(s => s.Split('\n').Skip(1)));
        internal bool Did(string mission) => all.First(m => m.Name == mission).Is;
        public (int done, int all) Progress => (all.Count(m => m.Is), all.Length);
        void StartClick(object s, RoutedEventArgs e) => W.OpenPractice();
    }
}
