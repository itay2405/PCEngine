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
        readonly Progress progress; Lesson shown; int beat; long firstPlayer; Address lasting;

        public LearnPage()
        {
            InitializeComponent();
            progress = new(System.IO.Path.Combine(Log.Folder, "learn.txt"));
            tests = Tests();
            shown = Course.Find(progress.Last ?? "");
            Fill();
        }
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
            if (where == "lesson")
            {
                Show(Course.Find(what));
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
        void StartClick(object s, RoutedEventArgs e) => W.OpenPractice();
    }
}
