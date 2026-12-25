using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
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
            var x = CheatOf(line); if (!on) { if (x == null) return null; x.On = false; if (tried.Remove(x) && x.Keys.Count == 0 && x.Group == "Cheats") { Scripts.Remove(x); SaveScripts(); } return null; }
            if (x == null) { string name = title; for (int n = 2; Scripts.Any(s => s.Name == name); n++) name = $"{title} {n}"; x = new SavedScript(this, name, line) { Lua = true, Group = "Cheats" }; tried.Add(x); Scripts.Add(x); SaveScripts(); } x.On = true; return x;
        }
        /// <summary>A cheat that couldn't start is of no use in the list.</summary>
        internal void Failed(SavedScript x) { if (x.Problem != null && tried.Remove(x) && x.Keys.Count == 0) { Scripts.Remove(x); SaveScripts(); } }
    }

    public sealed class CheatHead { public string Name { get; init; } public int Count { get; init; } public bool IsOpen { get; init; } }
    /// <summary>A cheat on offer, with its switch.</summary>
    public sealed class CheatRow : Row
    {
        readonly Session s; public readonly Idea I; string line, title; public CheatRow(Session s, Idea i) { this.s = s; I = i; line = i.Line; title = i.Title; Look(); }
        public string Title => title; public string Line => line; public string Where => I.Where; public string Hint => $"{I.Why}\n\n{line}" + (I.Living > 0 ? $"\n\n{I.Living:N0} in the game right now." : I.Class == null ? "" : "\n\nNone in the game right now: it works once there is one."); public double Dim => I.Living == 0 && I.Class != null ? 0.62 : 1; public string KeyText => s.CheatOf(line)?.KeyText ?? "";
        public bool On { get => s.CheatOf(line)?.On == true; set { if (s.Game != null) s.Cheat(title, line, value); Tell(nameof(On)); Tell(nameof(KeyText)); } } public void Seen() { Tell(nameof(On)); Tell(nameof(KeyText)); }
        /// <summary>The number at the end of the line, for cheats that have one to choose.</summary>
        public string Much => Regex.Match(line, @"^(?:gain|times)\(.*, ([\d.]+)\)$") is { Success: true } m ? m.Groups[1].Value : null;
        void Look() { var x = s.Scripts.FirstOrDefault(x => x.Lua && Much is { } n && x.Text.Trim().StartsWith(line[..^(n.Length + 1)]) && Regex.IsMatch(x.Text.Trim()[(line.Length - n.Length - 1)..], @"^[\d.]+\)$")); if (x != null) Take(x.Text.Trim()); }
        void Take(string now) { line = now; title = Regex.Replace(I.Title, "^5\u00D7", Much + "\u00D7"); }
        public void Set(string much) { bool on = On; var keys = s.CheatOf(line)?.Keys; if (on) On = false; Take(line[..^(Much.Length + 1)] + much + ")"); if (on) On = true; Tell(nameof(Title)); Tell(nameof(Hint)); }
    }

    /// <summary>Ready cheats for the game that is open: PCEngine finds them by the names the game keeps, the user only switches them on.</summary>
    public sealed class CheatsPanel : PageBase
    {
        readonly ListBox list = new(); readonly ObservableCollection<object> view = new(); readonly HashSet<string> shut = new(); readonly TextBox filter = new() { Tag = "Filter cheats", Margin = new Thickness(0, 3, 4, 3) }; readonly TextBlock empty = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14), IsHitTestVisible = false }; readonly Button again; List<CheatRow> rows = new(); int looks; bool busy; IEngine done;
        const string Lines = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:l="clr-namespace:PCEngine;assembly=PCEngine">
            <DataTemplate DataType="{x:Type l:CheatRow}"><DockPanel Height="36" ToolTip="{Binding Hint}" Opacity="{Binding Dim}" LastChildFill="True"><CheckBox DockPanel.Dock="Right" IsChecked="{Binding On}" Style="{DynamicResource Switch}" VerticalAlignment="Center" Margin="6,0,8,0" ToolTip="Switch the cheat on. It is put back when you switch it off." AutomationProperties.Name="{Binding Title}"/><TextBlock DockPanel.Dock="Right" Text="{Binding KeyText, Mode=OneWay}" Foreground="{DynamicResource Faint}" FontSize="11" VerticalAlignment="Center" Margin="4,0"/>
              <StackPanel VerticalAlignment="Center" Margin="24,0,0,0"><TextBlock Text="{Binding Title, Mode=OneWay}" FontSize="12.5" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Where, Mode=OneWay}" FontFamily="{DynamicResource MonoFont}" FontSize="10.5" Foreground="{DynamicResource Muted}" TextTrimming="CharacterEllipsis"/></StackPanel></DockPanel></DataTemplate>
            <DataTemplate DataType="{x:Type l:CheatHead}"><DockPanel Height="26"><TextBlock x:Name="A" Text="&#xE76C;" FontFamily="{DynamicResource Icons}" FontSize="8" Width="24" TextAlignment="Center" Foreground="{DynamicResource Muted}" VerticalAlignment="Center" RenderTransformOrigin="0.5,0.5"/><TextBlock DockPanel.Dock="Right" Text="{Binding Count, Mode=OneWay}" Foreground="{DynamicResource Muted}" FontSize="11" VerticalAlignment="Center" Margin="0,0,10,0"/><TextBlock Text="{Binding Name, Mode=OneWay}" FontWeight="SemiBold" FontSize="12" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/></DockPanel>
              <DataTemplate.Triggers><DataTrigger Binding="{Binding IsOpen}" Value="True"><Setter TargetName="A" Property="RenderTransform"><Setter.Value><RotateTransform Angle="90"/></Setter.Value></Setter></DataTrigger></DataTemplate.Triggers></DataTemplate></ResourceDictionary>
            """;
        public CheatsPanel()
        {
            list.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Lines)); list.ItemsSource = view; list.Margin = new Thickness(2, 2, 2, 0); System.Windows.Automation.AutomationProperties.SetName(list, "Cheats"); System.Windows.Automation.AutomationProperties.SetName(filter, "Filter cheats"); filter.Style = (Style)Bits.Res("FilterBox"); empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            again = Bits.Word("Look again", "Look through the game again, for example once a level is loaded: what exists right now comes first", () => _ = Look(true)); filter.TextChanged += (s, e) => Fill(); filter.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && filter.Text != "") { filter.Text = ""; e.Handled = true; } else if (e.Key == Key.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex); (list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem)?.Focus(); e.Handled = true; } };
            Content = Bits.Dock((Bits.Strip(Bits.Dock((again, System.Windows.Controls.Dock.Right), (filter, System.Windows.Controls.Dock.Left)), true), System.Windows.Controls.Dock.Top), (new Grid { Children = { list, empty } }, System.Windows.Controls.Dock.Left)); ((Border)((DockPanel)Content).Children[0]).Height = 34;
            list.PreviewMouseLeftButtonUp += (s, e) => { if (Under<CheatHead>(e.OriginalSource) is { } h) Fold(h); }; list.PreviewMouseDoubleClick += (s, e) => { if (Under<CheatRow>(e.OriginalSource) is { } r && !OnSwitch(e.OriginalSource)) Show(r); }; list.MouseRightButtonUp += (s, e) => { if (Under<CheatRow>(e.OriginalSource) is { } r) { list.SelectedItem = r; Menu(r); e.Handled = true; } };
            list.KeyDown += (s, e) => { if (list.SelectedItem is CheatHead h && e.Key is Key.Enter or Key.Space or Key.Left or Key.Right) { if (list.SelectedItem is CheatHead q && (e.Key is Key.Enter or Key.Space || q.IsOpen == (e.Key == Key.Left))) Fold(q); } else if (list.SelectedItem is CheatRow r) { if (e.Key == Key.Space) r.On = !r.On; else if (e.Key == Key.Enter) Show(r); else if (e.Key == Key.Apps) Menu(r); else return; } else return; e.Handled = true; };
            S.Scripts.CollectionChanged += (s, e) => Seen(); S.Switched += x => { S.Failed(x); Seen(); }; S.Kept.CollectionChanged += (s, e) => { if (IsVisible) Fill(); }; S.EngineReady += () => { if (IsVisible) _ = Look(false); }; Fill();
        }
        public IEnumerable<CheatRow> Rows => view.OfType<CheatRow>();
        static bool OnSwitch(object source) { for (var d = source as DependencyObject; d != null && d is not ListBoxItem; d = d is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(d) : null) if (d is CheckBox) return true; return false; }
        void Seen() { foreach (var r in view.OfType<CheatRow>()) r.Seen(); }
        public override void Reset() { if (S.Game == null) { rows = new(); done = null; looks++; busy = false; } Fill(); if (IsVisible) _ = Look(false); }
        public override void Shown() { Fill(); _ = Look(false); }
        async Task Look(bool more)
        {
            var e = S.Shapes?.Engine; if (e == null || busy || !more && done == e) return; busy = true; int me = ++looks; Fill(); List<Idea> l = null; string bad = null; try { l = await Task.Run(() => S.Tools.Ideas(more)); } catch (Exception x) when (AiTools.Known(x)) { bad = x.Message; Log.Write("cheats: " + x); }
            if (me != looks) return; busy = false; done = e; if (l != null) rows = l.Select(i => new CheatRow(S, i)).ToList(); Fill(); if (bad != null) W.Say("The game's names couldn't be read: " + bad); else if (more) W.Say($"{rows.Count} cheats, {rows.Count(r => r.I.Living > 0)} for things that exist right now.");
        }
        /// <summary>What can be made of a value the user found: this works in every game.</summary>
        static IEnumerable<CheatRow> OfValues() => S.Kept.Where(k => k.Kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double && k.Code == null).SelectMany(k => new[] { ("never goes down", "hold(Q)", "What is lost comes back at once, and it may still rise."), ("rises 5\u00D7 as much", "gain(Q, 5)", "Whatever is earned is earned five times.") }.Select(x => new CheatRow(S, new Idea { Group = "Your values", Title = k.Name + " " + x.Item1, Line = x.Item2.Replace("Q", "\"" + k.Name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""), Why = x.Item3, Of = k.Address.ToString(), Member = null })));
        void Fill()
        {
            var words = filter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries); var sel = (list.SelectedItem as CheatRow)?.Line; view.Clear(); if (S.Game != null) foreach (var g in OfValues().Concat(rows).Where(r => words.All(w => (r.Title + " " + r.Where + " " + r.I.Group).Contains(w, StringComparison.OrdinalIgnoreCase))).GroupBy(r => r.I.Group)) { bool open = words.Length > 0 || !shut.Contains(g.Key); view.Add(new CheatHead { Name = g.Key, Count = g.Count(), IsOpen = open }); if (open) foreach (var r in g) view.Add(r); }
            if (sel != null) list.SelectedItem = view.OfType<CheatRow>().FirstOrDefault(r => r.Line == sel); again.IsEnabled = !busy && S.Shapes?.Engine != null; empty.Visibility = view.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Text = S.Game == null ? "Choose a game. Ready cheats for it appear here." : busy ? "Looking through the game's names\u2026" : words.Length > 0 ? "No cheat has these words." : S.Shapes?.Engine == null ? "This game keeps no names PCEngine can read. Find a value once with Search and keep it: cheats for it appear here." : "Nothing in this game's names suggests a cheat. Find a value once with Search and keep it: cheats for it appear here.";
        }
        void Fold(CheatHead h) { if (!shut.Remove(h.Name)) shut.Add(h.Name); Fill(); }
        /// <summary>Where the cheat acts: the function's code, or the class in the list.</summary>
        void Show(CheatRow r)
        {
            if (r.I.Class == null) { if (S.Kept.FirstOrDefault(k => r.Title.StartsWith(k.Name + " ")) is { } k) W.OpenKept(k); return; } var m = S.Shapes?.Engine?.Methods(r.I.Class.Id).FirstOrDefault(m => m.Name == r.I.Member); if (m != null && (r.Line.StartsWith("always") || r.Line.StartsWith("damage"))) { try { long at = S.Shapes.Engine.Compile(m); if (at != 0) { W.Open("code"); S.Go(at); return; } } catch (Exception e) when (AiTools.Known(e)) { W.Say(e.Message); return; } }
            W.Open("classes"); W.Panel<ExplorePage>("classes").Find(r.I.Class.Name);
        }
        void Edit(CheatRow r) { var x = S.CheatOf(r.Line) ?? S.Cheat(r.Title, r.Line, true); if (x == null) return; W.Open("script"); W.Panel<ScriptPanel>("script").Pick(x); }
        Rect Spot(CheatRow r) => list.ItemContainerGenerator.ContainerFromItem(r) is FrameworkElement f ? new Rect(f.TranslatePoint(new Point(20, 0), list), new Size(100, f.ActualHeight)) : new Rect(20, 0, 100, 20);
        void Menu(CheatRow r)
        {
            var o = new List<Control> { Acts.Do(r.On ? "Switch off" : "Switch on", "Space", () => r.On = !r.On), Acts.Do("Give it a key\u2026", "", () => W.Ask("Press the keys, then Enter. They switch the cheat on and off while the game is in front.", "", list, Spot(r), t => { if (Shortcut.Parse(t) is not { } k) return "Press a key, alone or with Ctrl, Shift or Alt."; var x = S.CheatOf(r.Line) ?? S.Cheat(r.Title, r.Line, true); x.Keys.Add(new Shortcut { Keys = k, Do = Press.Toggle }); x.Keyed(); r.Seen(); return null; }, true)) };
            if (r.Much is { } now) { var much = new MenuItem { Header = "How much" }; foreach (var n in r.Line.StartsWith("gain") ? new[] { "2", "3", "5", "10", "100" } : now == "0" ? new[] { "0", "0.25", "0.5" } : new[] { "0.5", "1.25", "1.5", "2", "3" }) { var i = Ui.Item(n + "\u00D7", () => r.Set(n)); i.IsCheckable = true; i.IsChecked = n == now; much.Items.Add(i); } o.Add(much); }
            o.Add(new Separator()); o.Add(Acts.Do("Show where it acts", "Enter", () => Show(r))); o.Add(Acts.Do("Open as a script", "", () => Edit(r))); o.Add(Acts.Do("Copy the line", "", () => { Clipboard.SetText(r.Line); W.Say("Copied."); })); Ui.Menu(list, o);
        }
    }
}
