using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using AvalonDock.Layout;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace PCEngine
{
    public partial class Session
    {
        readonly HashSet<SavedScript> tried = new();
        public SavedScript CheatOf(string line) => Scripts.FirstOrDefault(x => x.Lua && x.Text.Trim() == line);
        /// <summary>Switches a suggested cheat on, which puts it among the saved scripts, or off, which takes it away again unless the user gave it a key or a heading.</summary>
        public SavedScript Cheat(string title, string line, bool on)
        {
            var x = CheatOf(line);
            if (!on)
            {
                if (x == null)
                    return null;
                x.On = false;
                if (tried.Remove(x) && x.Keys.Count == 0 && x.Group == "Cheats")
                {
                    Scripts.Remove(x);
                    SaveScripts();
                }
                return null;
            }
            if (x == null)
            {
                x = Keep(title, line);
                tried.Add(x);
            }
            x.On = true;
            return x;
        }
        /// <summary>Puts a cheat among the saved scripts without switching it on.</summary>
        public SavedScript Keep(string title, string line)
        {
            if (CheatOf(line) is { } had)
                return had;
            string name = title;
            for (int n = 2; Scripts.Any(s => s.Name == name); n++)
                name = $"{title} {n}";
            var x = new SavedScript(this, name, line) { Lua = true, Group = "Cheats" };
            Scripts.Add(x);
            SaveScripts();
            return x;
        }
        /// <summary>A cheat that couldn't start is of no use in the list, and neither is one that acts once and has.</summary>
        /// <summary>Those the user wrote, or made out of a change to the code.</summary>
        public IEnumerable<SavedScript> OwnCheats => Scripts.Where(x => x.Lua && x.Group == "Cheats" && !tried.Contains(x)); public void DropCheat(string line)
        {
            if (CheatOf(line) is not { } x)
                return;
            x.On = false;
            Scripts.Remove(x);
            SaveScripts();
        }
        internal void Failed(SavedScript x)
        {
            bool once = x.Lua && !x.On && x.Problem == null && Cheats.Once(x.Text);
            if (once)
                Say(x.Name + ": done.");
            if ((once || x.Problem != null) && tried.Remove(x) && x.Keys.Count == 0 && x.Group == "Cheats")
            {
                Scripts.Remove(x);
                SaveScripts();
            }
        }
    }

    /// <summary>The end of a heading whose less likely cheats are left out.</summary>
    public sealed class CheatMore
    {
        public string Of
        {
            get; init;
        }
        public string Text
        {
            get; init;
        }
    }
    public sealed class CheatHead
    {
        public string Name
        {
            get; init;
        }
        public int Count
        {
            get; init;
        }
        public bool IsOpen
        {
            get; init;
        }
    }
    /// <summary>A cheat on offer, with its switch, or a button when it acts once. What it does can often be done in several ways; the likeliest comes first.</summary>
    public sealed class CheatRow : Row
    {
        readonly Session s; readonly List<Idea> ways; int way; public Idea I => ways[way]; string line, title; public CheatRow(Session s, Idea i)
        {
            this.s = s;
            ways = i.Ways ?? new() { i };
            way = Math.Max(0, ways.FindIndex(x => s.CheatOf(x.Line) != null));
            Pick();
        }
        void Pick()
        {
            line = I.Line;
            title = I.Title;
            Look();
            Signs();
        }
        public bool Best => ways[0].Best; public IEnumerable<string> Lines => ways.Select(w => w.Line).Append(line); public string Ways => ways.Count > 1 ? $"way {way + 1} of {ways.Count}" : null; public bool Once => Cheats.Once(line);
        /// <summary>Another function or field that may do the same, for when this one does nothing.</summary>
        public void Next()
        {
            bool on = On;
            if (on)
                On = false;
            way = (way + 1) % ways.Count;
            Pick();
            foreach (var n in new[] { nameof(Title), nameof(Where), nameof(Hint), nameof(Dim), nameof(Ways), nameof(Once), nameof(Much), nameof(Shown), nameof(KeyText), nameof(On), nameof(Sign), nameof(Tone) })
                Tell(n);
            if (on && !Once)
                On = true;
        }
        public bool Has(string w) => Group.Contains(w, StringComparison.OrdinalIgnoreCase) || ways.Any(x => (x.Title + " " + x.Where).Contains(w, StringComparison.OrdinalIgnoreCase)); public string Group => I.Group;
        public string Title => title; public string Line => line; public string Where => I.Where; public string Hint => $"{I.Why}\n\n{line}" + (I.Living > 0 ? $"\n\n{I.Living:N0} in the game right now." : I.Class == null ? "" : "\n\nNone in the game right now: it works once there is one."); public double Dim => I.Living == 0 && I.Class != null ? 0.62 : 1; public string KeyText => s.CheatOf(line)?.KeyText ?? "";
        public bool On
        {
            get => s.CheatOf(line)?.On == true; set
            {
                if (s.Game != null)
                    s.Cheat(title, line, value);
                Tell(nameof(On));
                Tell(nameof(KeyText));
            }
        }
        public void Seen()
        {
            Tell(nameof(On));
            Tell(nameof(KeyText));
            Signs();
        }
        Proof.Is? shown; Checked last; (Proof.Is state, string text)? Live => s.CheatOf(line) is { On: true, Ready: true, Proof: { } p } ? p.Now() : null; Checked Was => s.Checks.TryGetValue(line, out var c) ? c : null;
        /// <summary>What the cheat was seen doing: while it is on, or in the last check.</summary>
        public string Sign => shown is { } l && l != Proof.Is.Unseen ? Proof.Word(l) : last?.Word; public string Tone => shown is { } l && l != Proof.Is.Unseen ? Of(l) : last == null ? null : last.Problem != null || last.Stuck > 0 ? "Bad" : Of(last.State); static string Of(Proof.Is s) => s switch { Proof.Is.Works or Proof.Is.Used => "Good", Proof.Is.Copy => "Warn", _ => "Muted" };
        /// <summary>The same in a whole sentence, looked up when the mouse asks.</summary>
        public string SignHint => Live is { } l && l.state != Proof.Is.Unseen ? l.text : last?.Whole;
        /// <summary>Looks again at what the cheat does; the window is only told when that changed.</summary>
        public void Signs()
        {
            var now = Live?.state;
            var was = Was;
            if (now == shown && was == last)
                return;
            shown = now;
            last = was;
            Tell(nameof(Sign));
            Tell(nameof(Tone));
            Tell(nameof(SignHint));
        }
        /// <summary>The number at the end of the line, for cheats that have one to choose.</summary>
        public string Much => Number is { Success: true } m ? m.Groups[1].Value : null; public List<string> Options => I.Options; System.Text.RegularExpressions.Match Number => Options != null && line.StartsWith("hold(") ? Regex.Match(line, """^hold\(.*, ("[^"]*")\)$""") : Regex.Match(line, """^(?:(?:gain|times|add|harm)\(.*, (?=[\d.]+\)$)|act\("(?:[^"\\]|\\.)*"(?:, (?:"you"|true|false))*, )([\d.]+|"[^"]*")""");
        public string Shown => Much is not { } n ? null : n == "\"\"" ? "text\u2026" : Once || Options != null ? n.Trim('"') : "\u00D7" + n; string With(string much)
        {
            var g = Number.Groups[1];
            return line[..g.Index] + much + line[(g.Index + g.Length)..];
        }
        void Look()
        {
            if (Much == null)
                return;
            var g = Number.Groups[1];
            string pre = line[..g.Index], post = line[(g.Index + g.Length)..];
            var x = s.Scripts.FirstOrDefault(x => x.Lua && x.Text.Trim() is var t && t.Length > pre.Length + post.Length && t.StartsWith(pre) && t.EndsWith(post) && Regex.IsMatch(t[pre.Length..^post.Length], """^([\d.]+|"[^"]*")$"""));
            if (x != null)
                Take(x.Text.Trim());
        }
        void Take(string now)
        {
            line = now;
            title = Once ? I.Title : Regex.Replace(I.Title, "^5\u00D7", Much + "\u00D7");
        }
        public void Set(string much)
        {
            bool on = On;
            var keys = s.CheatOf(line)?.Keys;
            if (on)
                On = false;
            Take(With(much));
            if (on && !Once)
                On = true;
            Tell(nameof(Title));
            Tell(nameof(Hint));
            Tell(nameof(Much));
            Tell(nameof(Shown));
        }
        /// <summary>Takes what was typed as the amount; answers what is wrong with it, or null.</summary>
        public string Type(string t)
        {
            t = t.Trim();
            if (Much[0] == '"')
            {
                if (t.Contains('"') || t.Contains('\\'))
                    return "Without quotes and backslashes, please.";
                Set("\"" + t + "\"");
                return null;
            }
            if (!double.TryParse(t, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var v) || v < 0)
                return "A number, like 2 or 0.5.";
            Set(v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
            return null;
        }
    }

    public partial class MainWindow
    {
        bool offered;
        /// <summary>A game whose names can be read, or that is known by heart, has cheats ready to switch on: they are the first thing shown. In any other, the search is. Not when the user is at something already.</summary>
        void Offer()
        {
            if (offered || S.Game is not { } g)
                return;
            offered = true;
            if (Mode != "Find" || S.Kept.Count > 0 || !Panel<SearchPage>("search").Untouched)
                return;
            bool ready = S.Shapes?.Engine is not (null or CppView) || g.Main != null && Lore.Of(g.Main.Name) != null;
            string to = ready ? "cheats" : "search", from = ready ? "search" : "cheats";
            if (Docked.OfType<LayoutAnchorable>().FirstOrDefault(c => c.ContentId == from) is { IsSelected: true, IsHidden: false } c && c.Parent is LayoutAnchorablePane p && p.Children.Any(x => x.ContentId == to))
                Open(to, false);
        }
    }

    /// <summary>Ready cheats for the game that is open: PCEngine finds them by the names the game keeps, the user only switches them on.</summary>
    public sealed class CheatsPanel : PageBase
    {
        readonly ListBox list = new(); readonly ObservableCollection<object> view = new(); readonly HashSet<string> shut = new(), whole = new(); readonly TextBox filter = new() { Tag = "Filter cheats", Margin = new Thickness(0, 3, 4, 3) }; readonly TextBlock empty = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14), IsHitTestVisible = false }; readonly Button again; List<CheatRow> rows = new(); int looks; bool busy; IEngine done;
        const string Lines = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:l="clr-namespace:PCEngine;assembly=PCEngine">
            <DataTemplate DataType="{x:Type l:CheatRow}"><DockPanel Height="42" ToolTip="{Binding Hint}" Opacity="{Binding Dim}" LastChildFill="True"><Button x:Name="Go" DockPanel.Dock="Right" Tag="go" Content="Do it" Visibility="Collapsed" Style="{DynamicResource Ghost}" Padding="11,0" MinWidth="0" Height="26" FontSize="12" VerticalAlignment="Center" Margin="6,0,8,0" ToolTip="Does it once, now." AutomationProperties.Name="{Binding Title}"/><CheckBox x:Name="Sw" DockPanel.Dock="Right" IsChecked="{Binding On}" Style="{DynamicResource Switch}" VerticalAlignment="Center" Margin="6,0,8,0" ToolTip="Switch the cheat on. It is put back when you switch it off." AutomationProperties.Name="{Binding Title}"/><Button DockPanel.Dock="Right" Tag="much" Content="{Binding Shown, Mode=OneWay}" Style="{DynamicResource KeyChip}" FontSize="11" VerticalAlignment="Center" Margin="4,0,0,0" ToolTip="How much. Click to change it." x:Name="Mu"/><TextBlock DockPanel.Dock="Right" Text="{Binding KeyText, Mode=OneWay}" Foreground="{DynamicResource Faint}" FontSize="11" VerticalAlignment="Center" Margin="4,0"/>
              <StackPanel VerticalAlignment="Center" Margin="24,0,0,0"><TextBlock Text="{Binding Title, Mode=OneWay}" FontSize="12.5" TextTrimming="CharacterEllipsis"/><DockPanel><Button x:Name="Wy" DockPanel.Dock="Right" Tag="way" Content="{Binding Ways, Mode=OneWay}" Style="{DynamicResource Link}" FontSize="10.5" Padding="0" Margin="6,0,0,0" ToolTip="If this does nothing, try the next way: another function or field that may do the same."/><Button x:Name="Ck" DockPanel.Dock="Right" Tag="check" Content="Check it" Style="{DynamicResource Link}" FontSize="10.5" Padding="0" Margin="6,0,0,0" Visibility="Hidden" ToolTip="Switches it on, watches whether the game comes by, switches it off again and looks whether everything went back." AutomationProperties.Name="Check it"/><TextBlock x:Name="Si" DockPanel.Dock="Left" Text="{Binding Sign, Mode=OneWay}" ToolTip="{Binding SignHint}" FontSize="10.5" FontWeight="SemiBold" Foreground="{DynamicResource Muted}" Margin="0,0,8,0"/><TextBlock Text="{Binding Where, Mode=OneWay}" FontFamily="{DynamicResource MonoFont}" FontSize="10.5" Foreground="{DynamicResource Muted}" TextTrimming="CharacterEllipsis"/></DockPanel></StackPanel></DockPanel>
              <DataTemplate.Triggers><DataTrigger Binding="{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ListBoxItem}}" Value="True"><Setter TargetName="Ck" Property="Visibility" Value="Visible"/></DataTrigger><DataTrigger Binding="{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}" Value="True"><Setter TargetName="Ck" Property="Visibility" Value="Visible"/></DataTrigger><DataTrigger Binding="{Binding Once}" Value="True"><Setter TargetName="Ck" Property="Visibility" Value="Collapsed"/><Setter TargetName="Go" Property="Visibility" Value="Visible"/><Setter TargetName="Sw" Property="Visibility" Value="Collapsed"/></DataTrigger><DataTrigger Binding="{Binding Shown}" Value="{x:Null}"><Setter TargetName="Mu" Property="Visibility" Value="Collapsed"/></DataTrigger><DataTrigger Binding="{Binding Sign}" Value="{x:Null}"><Setter TargetName="Si" Property="Visibility" Value="Collapsed"/></DataTrigger><DataTrigger Binding="{Binding Tone}" Value="Good"><Setter TargetName="Si" Property="Foreground" Value="{DynamicResource DReal}"/></DataTrigger><DataTrigger Binding="{Binding Tone}" Value="Warn"><Setter TargetName="Si" Property="Foreground" Value="{DynamicResource Warn}"/></DataTrigger><DataTrigger Binding="{Binding Tone}" Value="Bad"><Setter TargetName="Si" Property="Foreground" Value="{DynamicResource Bad}"/></DataTrigger><DataTrigger Binding="{Binding Ways}" Value="{x:Null}"><Setter TargetName="Wy" Property="Visibility" Value="Collapsed"/></DataTrigger></DataTemplate.Triggers></DataTemplate>
            <DataTemplate DataType="{x:Type l:CheatMore}"><TextBlock Text="{Binding Text, Mode=OneWay}" Margin="24,5,0,7" FontSize="11.5" Foreground="{DynamicResource Accent}"/></DataTemplate>
            <DataTemplate DataType="{x:Type l:CheatHead}"><DockPanel Height="30"><TextBlock x:Name="A" Text="&#xE76C;" FontFamily="{DynamicResource Icons}" FontSize="10" Width="24" TextAlignment="Center" Foreground="{DynamicResource Muted}" VerticalAlignment="Center" RenderTransformOrigin="0.5,0.5"/><TextBlock DockPanel.Dock="Right" Text="{Binding Count, Mode=OneWay}" Foreground="{DynamicResource Muted}" FontSize="11" VerticalAlignment="Center" Margin="0,0,10,0"/><TextBlock Text="{Binding Name, Mode=OneWay}" FontWeight="SemiBold" FontSize="12" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/></DockPanel>
              <DataTemplate.Triggers><DataTrigger Binding="{Binding IsOpen}" Value="True"><Setter TargetName="A" Property="RenderTransform"><Setter.Value><RotateTransform Angle="90"/></Setter.Value></Setter></DataTrigger></DataTemplate.Triggers></DataTemplate></ResourceDictionary>
            """;
        public CheatsPanel()
        {
            list.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Lines));
            list.ItemsSource = view;
            list.Margin = new Thickness(2, 2, 2, 0);
            System.Windows.Automation.AutomationProperties.SetName(list, "Cheats");
            System.Windows.Automation.AutomationProperties.SetName(filter, "Filter cheats");
            filter.Style = (Style)Bits.Res("FilterBox");
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            again = Bits.Word("Look again", "Look through the game again, for example once a level is loaded: what exists right now comes first", () => _ = Look(true));
            filter.TextChanged += (s, e) => Fill();
            filter.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && filter.Text != "") { filter.Text = ""; e.Handled = true; } else if (e.Key == Key.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex); (list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem)?.Focus(); e.Handled = true; } };
            Content = Bits.Dock((Bits.Strip(Bits.Dock((again, System.Windows.Controls.Dock.Right), (Bits.Word("Make a cheat", "Of any number you see in the game", () => W.Open("make")), System.Windows.Controls.Dock.Right), (filter, System.Windows.Controls.Dock.Left)), true), System.Windows.Controls.Dock.Top), (new Grid { Children = { list, empty } }, System.Windows.Controls.Dock.Left));
            ((Border)((DockPanel)Content).Children[0]).Height = 36;
            list.PreviewMouseLeftButtonUp += (s, e) => { if (Under<CheatHead>(e.OriginalSource) is { } h) Fold(h); else if (Under<CheatMore>(e.OriginalSource) is { } m) More(m); };
            list.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { if (e.OriginalSource is not Button { DataContext: CheatRow r } b) return; list.SelectedItem = r; switch (b.Tag) { case "go": Use(r); break; case "much": Much(r); break; case "way": r.Next(); break; case "check": Check(r); break; } }));
            list.PreviewMouseDoubleClick += (s, e) => { if (Under<CheatRow>(e.OriginalSource) is { } r && !OnSwitch(e.OriginalSource)) Show(r); };
            list.MouseRightButtonUp += (s, e) => { if (Under<CheatRow>(e.OriginalSource) is { } r) { list.SelectedItem = r; Menu(r); e.Handled = true; } };
            list.KeyDown += (s, e) => { if (list.SelectedItem is CheatHead h && e.Key is Key.Enter or Key.Space or Key.Left or Key.Right) { if (list.SelectedItem is CheatHead q && (e.Key is Key.Enter or Key.Space || q.IsOpen == (e.Key == Key.Left))) Fold(q); } else if (list.SelectedItem is CheatRow r) { if (e.Key == Key.Space) Use(r); else if (e.Key == Key.Enter) Show(r); else if (e.Key == Key.Apps) Menu(r); else if (e.Key == Key.Delete && r.Group == Yours) S.DropCheat(r.Line); else return; } else if (list.SelectedItem is CheatMore m && e.Key is Key.Enter or Key.Space && list.SelectedItem is CheatMore n) More(n); else return; e.Handled = true; };
            S.Scripts.CollectionChanged += (s, e) => Seen();
            S.Switched += x => { S.Failed(x); Seen(); };
            S.Kept.CollectionChanged += (s, e) => { if (IsVisible) Fill(); };
            S.EngineReady += () => { if (IsVisible) _ = Look(false); };
            int beat = 0;
            S.Tick += () => { if (IsVisible && ++beat % 10 == 0) foreach (var r in view.OfType<CheatRow>()) r.Signs(); };
            Fill();
        }
        internal void Look(string what) => filter.Text = what;
        public IEnumerable<CheatRow> Rows => view.OfType<CheatRow>();
        static bool OnSwitch(object source)
        {
            for (var d = source as DependencyObject; d != null && d is not ListBoxItem; d = d is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(d) : null)
                if (d is System.Windows.Controls.Primitives.ButtonBase)
                    return true;
            return false;
        }
        /// <summary>What isn't a suggestion of PCEngine's own, whichever way of it is chosen.</summary>
        IEnumerable<CheatRow> OfYours()
        {
            var known = rows.SelectMany(r => r.Lines).Concat(OfValues().Select(r => r.Line)).ToHashSet();
            return S.OwnCheats.Where(x => !known.Contains(x.Text.Trim())).Select(x => new CheatRow(S, new Idea { Group = Yours, Title = x.Name, Line = x.Text.Trim(), Why = "You made this one. It is kept with the game.", Of = x.Text.Trim().Split('\n')[0].Trim(), Member = null })).ToList();
        }
        const string Yours = "Made by you"; string made = ""; string Made => S.Game == null ? "" : string.Join("\n", OfYours().Select(r => r.Title + r.Line));
        void Seen()
        {
            if (IsVisible && Made is var now && now != made)
                Fill();
            foreach (var r in view.OfType<CheatRow>())
                r.Seen();
        }
        public override void Reset()
        {
            if (S.Game == null)
            {
                rows = new();
                whole.Clear();
                done = null;
                looks++;
                busy = false;
            }
            Fill();
            if (IsVisible)
                _ = Look(false);
        }
        public override void Shown()
        {
            Fill();
            _ = Look(false);
        }
        async Task Look(bool more)
        {
            var e = S.Shapes?.Engine;
            if (e == null || busy || !more && done == e && e is not (GodotView or LuaView or JsView) /* their scripts come as the game goes on */)
                return;
            busy = true;
            int me = ++looks;
            Fill();
            List<Idea> l = null;
            string bad = null;
            try
            {
                l = await Task.Run(() => S.Tools.Ideas(more));
            }
            catch (Exception x) when (AiTools.Known(x)) { bad = x.Message; Log.Write("cheats: " + x); }
            if (me != looks)
                return;
            busy = false;
            done = e;
            if (l != null)
                rows = l.Where(i => i.Ways != null).Select(i => new CheatRow(S, i)).ToList();
            Fill();
            if (bad != null)
                W.Say("The game's names couldn't be read: " + bad);
            else if (more)
                W.Say($"{rows.Count} cheats, {rows.Count(r => r.I.Living > 0)} for things that exist right now.");
        }
        /// <summary>What can be made of a value the user found: this works in every game.</summary>
        static IEnumerable<CheatRow> OfValues() => S.Kept.Where(k => k.Kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double && k.Code == null).SelectMany(k => new[] { ("never goes down", "hold(Q)", "What is lost comes back at once, and it may still rise."), ("rises 5\u00D7 as much", "gain(Q, 5)", "Whatever is earned is earned five times.") }.Concat(k.Kind == Kind.Float && Regex.IsMatch(k.Name, @"(?i)^[xyz]$|position|place|height|where") ? new[] { (": remember it", "spot(Q)", "This number and the two after it: where you stand, if this is the first of the three."), (": go back there", "back(Q)", "Puts you where you were when you remembered the place.") } : Array.Empty<(string, string, string)>()).Select(x => new CheatRow(S, new Idea { Group = "Your values", Title = k.Name + (x.Item1[0] == ':' ? "" : " ") + x.Item1, Line = x.Item2.Replace("Q", "\"" + k.Name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""), Why = x.Item3, Of = k.Address.ToString(), Member = null })));
        void Fill()
        {
            made = Made;
            var words = filter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var sel = (list.SelectedItem as CheatRow)?.Line;
            view.Clear();
            if (S.Game != null)
                foreach (var g in OfYours().Concat(OfValues()).Concat(rows).Where(r => words.All(r.Has)).GroupBy(r => r.Group))
                {
                    bool open = words.Length > 0 || !shut.Contains(g.Key);
                    view.Add(new CheatHead { Name = g.Key, Count = g.Count(), IsOpen = open });
                    if (!open)
                        continue;
                    bool every = words.Length > 0 || whole.Contains(g.Key);
                    foreach (var r in g)
                        if (every || r.Best || r.On)
                            view.Add(r);
                    if (!every && g.Count(r => !r.Best && !r.On) is var left and > 0)
                        view.Add(new CheatMore { Of = g.Key, Text = $"Show {left} less likely" });
                }
            if (sel != null)
                list.SelectedItem = view.OfType<CheatRow>().FirstOrDefault(r => r.Line == sel);
            again.IsEnabled = !busy && S.Shapes?.Engine != null;
            empty.Visibility = view.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Text = S.Game == null ? "Choose a game. Ready cheats for it appear here." : busy ? "Looking through the game's names\u2026" : words.Length > 0 ? "No cheat has these words." : S.Shapes?.Engine == null ? "This game keeps no names PCEngine can read. \u201CMake a cheat\u201D above makes one from any number you see." : "Nothing in this game's names suggests a cheat. \u201CMake a cheat\u201D above makes one from any number you see.";
        }
        void Fold(CheatHead h)
        {
            if (!shut.Remove(h.Name))
                shut.Add(h.Name);
            Fill();
        }
        void More(CheatMore m)
        {
            whole.Add(m.Of);
            int at = view.IndexOf(m);
            Fill();
            if (at < view.Count)
                list.SelectedIndex = at;
        }
        /// <summary>Switches it, or does it when it acts once. One that needs a word asks for it first.</summary>
        CheatRow asked; DateTime when; internal void Use(CheatRow r)
        {
            if (r.I.Harms && r.Once && !r.On && (asked != r || DateTime.UtcNow - when > TimeSpan.FromSeconds(15)))
            {
                asked = r;
                when = DateTime.UtcNow;
                r.Seen();
                W.Say($"{r.Title}: by its name this takes something from you, and it can't be undone. Press it once more if that is what you want.");
                return;
            }
            asked = null;
            if (!r.Once)
                r.On = !r.On;
            else if (r.Much == "\"\"")
                Much(r, true);
            else if (!r.On)
                r.On = true;
        }
        /// <summary>The names there are, to pick from: under their first letters when there are many.</summary>
        static IEnumerable<Control> Picks(CheatRow r)
        {
            MenuItem One(string n)
            {
                var i = Ui.Item(n == "every" ? "One of each" : n, () => r.Set("\"" + n + "\""));
                i.IsCheckable = true;
                i.IsChecked = r.Much == "\"" + n + "\"";
                return i;
            }
            var l = r.Options.Where(n => !n.Contains('"') && !n.Contains('\\')).ToList();
            if (l.Count <= 24)
                return l.Select(One);
            return l.Where(n => n == "every").Select(One).Concat(l.Where(n => n != "every").GroupBy(n => char.IsLetter(n[0]) ? char.ToUpperInvariant(n[0]) : '#').OrderBy(g => g.Key).Select(g => { var i = new MenuItem { Header = $"{g.Key}   ({g.Count()})" }; foreach (var n in g.OrderBy(n => n)) i.Items.Add(One(n)); return i; }));
        }
        void Much(CheatRow r, bool go = false)
        {
            if (r.Options != null)
            {
                Ui.Menu(list, Picks(r).ToList());
                return;
            }
            Type(r, go);
        }
        void Type(CheatRow r, bool go) => W.Ask(r.Much[0] == '"' ? "The text to give " + r.I.Member : r.Once ? "How much" : "How many times as much", r.Much.Trim('"'), list, Spot(r), t => { if (r.Type(t) is { } bad) return bad; if (go) r.On = true; return null; });
        /// <summary>Where the cheat acts: the function's code, or the class in the list.</summary>
        void Show(CheatRow r)
        {
            if (Regex.Match(r.Line, "patch\\(\"([^\"]+)\"(?:, \"[^\"]*\"(?:, (\\d+)(?:, \"([^\"]+)\")?)?)?") is { Success: true } p)
            {
                var file = p.Groups[3].Success ? S.Game.Mod(p.Groups[3].Value) : S.Game.Main;
                var x = S.CheatOf(r.Line);
                long at = S.Changes.FirstOrDefault(c => x != null && c.Name == x.Name)?.At ?? 0;
                try
                {
                    if (at == 0 && file != null && Lore.Find(S.Game, file, p.Groups[1].Value) is var there and not 0)
                        at = there + (p.Groups[2].Success ? int.Parse(p.Groups[2].Value) : 0);
                }
                catch (BadAddress) { }
                if (at == 0)
                    W.Say("This game has no such code.");
                else
                {
                    W.Open("code");
                    S.Go(at);
                }
                return;
            }
            if (r.Group == Yours)
            {
                Edit(r);
                return;
            }
            if (r.I.Class == null)
            {
                if (S.Kept.FirstOrDefault(k => r.Title.StartsWith(k.Name + " ")) is { } k)
                    W.OpenKept(k);
                return;
            }
            var m = S.Shapes?.Engine?.Methods(r.I.Class.Id).FirstOrDefault(m => m.Name == r.I.Member);
            if (m != null && (r.Line.StartsWith("always") || r.Line.StartsWith("damage")))
            {
                try
                {
                    long at = S.Shapes.Engine.Compile(m);
                    if (at != 0)
                    {
                        W.Open("code");
                        S.Go(at);
                        return;
                    }
                }
                catch (Exception e) when (AiTools.Known(e)) { W.Say(e.Message); return; }
            }
            W.Open("classes");
            W.Panel<ExplorePage>("classes").Find(r.I.Class.Name);
        }
        void Edit(CheatRow r)
        {
            var x = S.Keep(r.Title, r.Line);
            W.Open("script");
            W.Panel<ScriptPanel>("script").Pick(x);
        }
        Rect Spot(CheatRow r) => list.ItemContainerGenerator.ContainerFromItem(r) is FrameworkElement f ? new Rect(f.TranslatePoint(new Point(20, 0), list), new Size(100, f.ActualHeight)) : new Rect(20, 0, 100, 20);
        readonly HashSet<string> checking = new();
        /// <summary>On, watched, and off again: whether the cheat really does something, and whether it leaves the game as it was.</summary>
        internal async void Check(CheatRow r)
        {
            if (S.Game == null || !checking.Add(r.Line))
                return;
            var (title, line) = (r.Title, r.Line);
            W.Say($"Checking {title}. Do in the game what it is for, for up to 10 seconds.");
            try
            {
                var c = await Task.Run(() => S.Tools.Prove(title, line, 10));
                W.Say($"{title}: {c.Word}. {c.Whole}");
            }
            catch (Exception e) when (AiTools.Known(e)) { W.Say($"{title} couldn't be checked: {e.Message}"); }
            finally { checking.Remove(line); }
            Seen();
        }
        void Menu(CheatRow r)
        {
            var o = new List<Control> { Acts.Do(r.Once ? "Do it now" : r.On ? "Switch off" : "Switch on", "Space", () => Use(r)), Acts.Do("Give it a key\u2026", "", () => W.Ask("Press the keys, then Enter. They " + (r.Once ? "do it" : "switch the cheat on and off") + " while the game is in front.", "", list, Spot(r), t => { if (Shortcut.Parse(t) is not { } k) return "Press a key, alone or with Ctrl, Shift or Alt."; var x = S.Keep(r.Title, r.Line); x.Keys.Add(new Shortcut { Keys = k, Do = Press.Toggle }); x.Keyed(); r.Seen(); return null; }, true)) };
            if (!r.Once)
                o.Add(Acts.Do("Check it", "", () => Check(r)));
            if (r.Ways != null)
                o.Add(Acts.Do("Try the next way", "", r.Next));
            if (r.Options != null)
            {
                var pick = new MenuItem { Header = "Choose" };
                foreach (var x in Picks(r))
                    pick.Items.Add(x);
                o.Add(pick);
            }
            else if (r.Much != null && r.Once)
                o.Add(Acts.Do("How much\u2026", "", () => Much(r)));
            else if (r.Much is { } now)
            {
                var much = new MenuItem { Header = "How much" };
                foreach (var n in r.Line.StartsWith("gain") ? new[] { "2", "3", "5", "10", "100" } : now == "0" ? new[] { "0", "0.25", "0.5" } : new[] { "0.5", "1.25", "1.5", "2", "3" })
                {
                    var i = Ui.Item(n + "\u00D7", () => r.Set(n));
                    i.IsCheckable = true;
                    i.IsChecked = n == now;
                    much.Items.Add(i);
                }
                much.Items.Add(Ui.Item("Another\u2026", () => Much(r)));
                o.Add(much);
            }
            o.Add(new Separator());
            o.Add(Acts.Do("Show where it acts", "Enter", () => Show(r)));
            o.Add(Acts.Do("Open as a script", "", () => Edit(r)));
            o.Add(Acts.Do("Copy the line", "", () => { Clipboard.SetText(r.Line); W.Say("Copied."); }));
            if (S.OwnCheats.FirstOrDefault(x => x.Text.Trim() == r.Line.Trim()) is { } own)
                o.Add(Acts.Do("Submit to PMod\u2026", "", () => Submit.Open(S, new[] { own })));
            if (r.Group == Yours)
                o.Add(Acts.Do("Delete", "Del", () => S.DropCheat(r.Line)));
            Ui.Menu(list, o);
        }
    }
}
