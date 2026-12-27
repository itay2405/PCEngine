using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace PCEngine
{
    public sealed class ValuesHeading
    {
        public string Path; public string Name
        {
            get; set;
        }
        public int Level; public Thickness Indent => new(Level * 12, 0, 0, 0); public int Count
        {
            get; set;
        }
        public bool IsOpen
        {
            get; set;
        }
    }

    /// <summary>What the user keeps: values, changed by typing and held with the lock, and scripts with their switch, under headings.</summary>
    public sealed class ValuesPanel : PageBase
    {
        readonly ListBox list = new() { SelectionMode = SelectionMode.Extended }; readonly TextBlock empty = new(); readonly ObservableCollection<object> view = new(); readonly HashSet<string> shut = new();
        const string Lines = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:l="clr-namespace:PCEngine;assembly=PCEngine">
            <DataTemplate DataType="{x:Type l:Kept}"><Grid Height="28" ToolTip="{Binding Hint}" Margin="{Binding Indent}"><Grid.ColumnDefinitions><ColumnDefinition Width="32"/><ColumnDefinition/><ColumnDefinition Width="102"/><ColumnDefinition Width="52"/></Grid.ColumnDefinitions>
              <ToggleButton IsChecked="{Binding Held}" Style="{DynamicResource ToolSwitch}" ToolTip="Hold this value: PCEngine writes it back whenever the game changes it" AutomationProperties.Name="Hold" Content="&#xE72E;" Width="28" Height="24"/>
              <l:LiveBox Grid.Column="1" Style="{DynamicResource Inline}" SaveOnLeave="True" Live="{Binding Name}" FontFamily="{DynamicResource UiFont}" Foreground="{DynamicResource Text}" FontSize="12" AutomationProperties.Name="Name"/>
              <l:LiveBox Grid.Column="2" Style="{DynamicResource Inline}" Live="{Binding Value}" Foreground="{Binding Tone}" FontSize="12.5" AutomationProperties.Name="Value"/>
              <l:Spark x:Name="Past" Grid.Column="3" Data="{Binding History}" Tone="{Binding Tone}" Height="15" Margin="4,0" Opacity="0.75" Visibility="Collapsed"/>
              <TextBlock Grid.Column="3" Text="{Binding KeyText, Mode=OneWay}" ToolTip="{Binding KeyText, Mode=OneWay}" Foreground="{DynamicResource Muted}" FontSize="11" HorizontalAlignment="Right" VerticalAlignment="Center" TextTrimming="CharacterEllipsis" Margin="0,0,6,0"/></Grid>
              <DataTemplate.Triggers><DataTrigger Binding="{Binding KeyText, Mode=OneWay}" Value=""><Setter TargetName="Past" Property="Visibility" Value="Visible"/></DataTrigger></DataTemplate.Triggers></DataTemplate>
            <DataTemplate DataType="{x:Type l:SavedScript}"><DockPanel Height="28" Margin="{Binding Indent}"><CheckBox DockPanel.Dock="Right" IsChecked="{Binding On}" Style="{DynamicResource Switch}" VerticalAlignment="Center" Margin="4,0,8,0" ToolTip="Switch the script on in the game" AutomationProperties.Name="Script on"/><TextBlock DockPanel.Dock="Right" Text="{Binding KeyText, Mode=OneWay}" Foreground="{DynamicResource Faint}" FontSize="11" VerticalAlignment="Center" Margin="4,0"/>
              <TextBlock Text="&#xE943;" FontFamily="{DynamicResource Icons}" FontSize="15" Width="32" TextAlignment="Center" Foreground="{DynamicResource DCode}" VerticalAlignment="Center"/><TextBlock Text="{Binding Name}" FontSize="12" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/></DockPanel></DataTemplate>
            <DataTemplate DataType="{x:Type l:ValuesHeading}"><DockPanel Height="24" Margin="{Binding Indent, Mode=OneWay}"><TextBlock x:Name="A" Text="&#xE76C;" FontFamily="{DynamicResource Icons}" FontSize="10" Width="24" TextAlignment="Center" Foreground="{DynamicResource Muted}" VerticalAlignment="Center" RenderTransformOrigin="0.5,0.5"/><TextBlock DockPanel.Dock="Right" Text="{Binding Count, Mode=OneWay}" Foreground="{DynamicResource Faint}" FontSize="11" VerticalAlignment="Center" Margin="0,0,10,0"/><TextBlock Text="{Binding Name, Mode=OneWay}" FontWeight="SemiBold" FontSize="12" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/></DockPanel>
              <DataTemplate.Triggers><DataTrigger Binding="{Binding IsOpen}" Value="True"><Setter TargetName="A" Property="RenderTransform"><Setter.Value><RotateTransform Angle="90"/></Setter.Value></Setter></DataTrigger></DataTemplate.Triggers></DataTemplate></ResourceDictionary>
            """;
        public ValuesPanel()
        {
            var res = (ResourceDictionary)XamlReader.Parse(Lines);
            list.Resources.MergedDictionaries.Add(res);
            list.ItemsSource = view;
            list.Margin = new Thickness(2, 4, 2, 0);
            System.Windows.Automation.AutomationProperties.SetName(list, "Kept values and scripts");
            empty.Style = (Style)Bits.Res("Sub");
            empty.Margin = new Thickness(14, 14, 14, 0);
            empty.IsHitTestVisible = false;
            empty.Text = "The numbers you keep stand here: double-click a search result, or right-click any address. Type over one to change it, press its lock to hold it, or make a cheat of it. Cheat Engine tables open here too.";
            var g = new Grid();
            g.Children.Add(list);
            g.Children.Add(empty);
            var tools = new WrapPanel();
            tools.Children.Add(Bits.Word("Make a cheat", "Of the chosen value, or of a new one: never goes down, rises faster and more", () => { if (list.SelectedItem is Kept k) W.MakeOf(k); else W.Open("make"); }));
            tools.Children.Add(Bits.Word("Add an address\u2026", "One you know: a number, a way or a name", Add));
            tools.Children.Add(Bits.Word("Open table", "Add the values and scripts of a Cheat Engine table (.CT)", OpenTable));
            tools.Children.Add(Bits.Word("Save table", "Save this list as a Cheat Engine table (.CT)", SaveTable));
            var strip = Bits.Strip(tools, true);
            strip.Height = double.NaN; // a narrow panel gets a second row, so that none of them hides
            strip.MinHeight = 35;
            strip.Padding = new Thickness(6, 3, 4, 3);
            Content = Bits.Dock((strip, Dock.Top), (g, Dock.Left));
            S.Kept.CollectionChanged += (s, e) => Reset();
            S.Scripts.CollectionChanged += (s, e) => Reset();
            S.Grouped += Reset;
            Reset();
            list.MouseRightButtonUp += (s, e) => { if (Pick(e.OriginalSource) is { } x) { if (!list.SelectedItems.Contains(x)) list.SelectedItem = x; Menu(x); e.Handled = true; } };
            list.PreviewMouseDoubleClick += (s, e) => { if (InBox(e.OriginalSource) || Under<CheckBox>(e.OriginalSource) != null) return; Go(Pick(e.OriginalSource)); };
            list.PreviewMouseLeftButtonUp += (s, e) => { if (Pick(e.OriginalSource) is ValuesHeading h && e.ClickCount < 2) Fold(h); };
            list.SelectionChanged += (s, e) => { if (list.SelectedItem is Kept { At: not 0 } k) S.Point(k.At, this); };
            list.KeyDown += (s, e) =>
            {
                if (e.OriginalSource is TextBox || list.SelectedItem is not { } x)
                    return;
                if (e.Key == Key.Delete)
                    Remove(Picked());
                else if (e.Key == Key.Space)
                {
                    foreach (var q in Picked())
                        if (q is Kept k)
                            k.Held = !k.Held;
                        else if (q is SavedScript c)
                            c.On = !c.On;
                }
                else if (e.Key == Key.Apps)
                    Menu(x);
                else if (e.Key == Key.Enter)
                    Go(x);
                else if (x is ValuesHeading h && (e.Key == Key.Left && h.IsOpen || e.Key == Key.Right && !h.IsOpen))
                    Fold(h);
                else
                    return;
                e.Handled = true;
            };
        }
        public void Add() => W.Ask("An address, a way or a name. A type may follow.\n1F00A0 float     game.exe+4A10     Player.health", "", list, new Rect(10, 4, 0, 0), t =>
        {
            if (S.Game == null)
                return "Open a game first.";
            if (t.Trim() == "")
                return "Nothing was typed.";
            _ = Take(t);
            return null;
        });
        async System.Threading.Tasks.Task Take(string t)
        {
            var g = S.Game;
            try
            {
                var (at, kind, name, by) = await System.Threading.Tasks.Task.Run(() => S.Tools.Given(t));
                if (S.Game != g)
                    return;
                var k = S.Kept.FirstOrDefault(x => x.At == at && x.Kind == kind && (x.Stable || by == null));
                if (k != null)
                    S.Say("Already in your list as " + k.Name + ".");
                k ??= S.Keep(at, kind, 0, name, by);
                list.SelectedItem = k;
                list.ScrollIntoView(k);
            }
            catch (Exception x) when (x is ArgumentException or BadAddress or InvalidOperationException or TimeoutException or NotSupportedException or System.ComponentModel.Win32Exception) { S.Say(x.Message); }
        }
        static object Pick(object source) => (object)Under<Kept>(source) ?? (object)Under<SavedScript>(source) ?? Under<ValuesHeading>(source);
        static string GroupOf(object x) => x switch { Kept k => k.Group, SavedScript s => s.Group, _ => "" }; static string NameOf(object x) => x switch { Kept k => k.Name, SavedScript s => s.Name, _ => "" };
        void Go(object x)
        {
            if (x is Kept k)
                W.OpenKept(k);
            else if (x is SavedScript s)
            {
                W.Open("script");
                W.Panel<ScriptPanel>("script").Pick(s);
            }
            else if (x is ValuesHeading h)
                Fold(h);
        }
        void Fold(ValuesHeading h)
        {
            if (!shut.Remove(h.Path))
                shut.Add(h.Path);
            Reset();
        }
        /// <summary>The marked lines, with everything under a marked heading.</summary>
        List<object> Picked()
        {
            var o = new List<object>();
            foreach (var x in list.SelectedItems.Cast<object>().ToList())
                if (x is ValuesHeading h)
                    o.AddRange(All().Where(q => GroupOf(q) is var g && (g == h.Path || g.StartsWith(h.Path + Entry.Sep))));
                else
                    o.Add(x);
            return o.Distinct().ToList();
        }
        // shortcut: scripts come before values under each heading, so a mixed order from a .CT isn't kept; give both one list if that is missed
        static IEnumerable<object> All() => S.Scripts.Cast<object>().Concat(S.Kept);

        public override void Reset()
        {
            var sel = list.SelectedItem;
            var all = All().ToList();
            var o = new List<object>();
            void Level(string path, int depth)
            {
                var heads = all.Select(GroupOf).Where(g => path == "" ? g != "" : g.StartsWith(path + Entry.Sep)).Select(g => g[(path == "" ? 0 : path.Length + Entry.Sep.Length)..].Split(Entry.Sep)[0]).Distinct().ToList();
                foreach (var x in all.Where(x => GroupOf(x) == path))
                {
                    if (x is Kept k)
                        k.Level = depth;
                    else
                        ((SavedScript)x).Level = depth;
                    o.Add(x);
                    if (heads.Remove(NameOf(x)))
                        Level(Entry.Join(path, NameOf(x)), depth + 1);
                }
                foreach (var h in heads)
                {
                    var p = Entry.Join(path, h);
                    bool open = !shut.Contains(p);
                    o.Add(new ValuesHeading { Path = p, Name = h, Level = depth, IsOpen = open, Count = all.Count(x => GroupOf(x) == p || GroupOf(x).StartsWith(p + Entry.Sep)) });
                    if (open)
                        Level(p, depth + 1);
                }
            }
            Level("", 0);
            if (!o.SequenceEqual(view))
            {
                view.Clear();
                foreach (var x in o)
                    view.Add(x);
                if (sel is ValuesHeading was)
                    sel = view.OfType<ValuesHeading>().FirstOrDefault(h => h.Path == was.Path);
                if (sel != null && view.Contains(sel))
                    list.SelectedItem = sel;
            }
            empty.Visibility = view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void Remove(List<object> l)
        {
            if (l.Count == 0)
                return;
            var kept = S.Kept.ToList();
            var scripts = S.Scripts.ToList();
            foreach (var x in l)
                if (x is Kept k)
                    S.Kept.Remove(k);
                else if (x is SavedScript s)
                {
                    if (s.On)
                        s.On = false;
                    S.Scripts.Remove(s);
                }
            S.Save();
            S.SaveScripts();
            var game = S.Game;
            W.Say(l.Count == 1 ? NameOf(l[0]) + " removed." : $"{l.Count} lines removed.", "Undo", () => { if (S.Game != game) return; foreach (var x in l) if (x is Kept k && !S.Kept.Contains(k)) S.Kept.Insert(Math.Min(kept.IndexOf(k), S.Kept.Count), k); else if (x is SavedScript s && !S.Scripts.Contains(s)) S.Scripts.Insert(Math.Min(scripts.IndexOf(s), S.Scripts.Count), s); S.Save(); S.SaveScripts(); });
        }
        Rect Spot() => list.SelectedItem != null && list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is FrameworkElement f ? new Rect(f.TranslatePoint(new Point(20, 0), list), new Size(100, f.ActualHeight)) : new Rect(20, 0, 100, 20);
        public void Put(List<object> l, string group)
        {
            foreach (var x in l)
                if (x is Kept k)
                    k.Group = group;
                else if (x is SavedScript s)
                    s.Group = group;
        }
        public void NewGroup()
        {
            var l = Picked();
            if (l.Count > 0)
                W.Ask("Name of the heading", "", list, Spot(), t => { t = t.Trim(); if (t == "" || t.Contains(Entry.Sep.Trim())) return "Type a name."; Put(l, Entry.Join(l.Select(GroupOf).Distinct().Count() == 1 ? GroupOf(l[0]) : "", t)); return null; });
        }

        /// <summary>Adds a shortcut: first the amount when it needs one, then the keys.</summary>
        void NewKey(object x, Press p)
        {
            void Keys(string by) => W.Ask("Press the keys, then Enter. They work while the game is in front.", "", list, Spot(), t => { if (Shortcut.Parse(t) is not { } k) return "Press a key, alone or with Ctrl, Shift or Alt."; Bind(x, new Shortcut { Keys = k, Do = p, By = by }); return null; }, true);
            if (p < Press.Set)
                Keys("");
            else
                W.Ask(p == Press.Set ? "Set it to" : p == Press.Add ? "How much to add" : "How much to take away", "", list, Spot(), t => { if (t.Trim() == "" || p != Press.Set && !double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out _)) return "Type a number."; Dispatcher.BeginInvoke(() => Keys(t.Trim())); return null; });
        }
        public void Bind(object x, Shortcut k)
        {
            if (x is Kept v)
            {
                v.Keys.Add(k);
                v.Keyed();
            }
            else if (x is SavedScript s)
            {
                s.Keys.Add(k);
                s.Keyed();
            }
        }

        void Menu(object x)
        {
            var l = Picked();
            var o = new List<Control>();
            if (x is ValuesHeading h)
            {
                o.Add(Acts.Do("Rename\u2026", "", () => W.Ask("Name of the heading", h.Name, list, Spot(), t => { t = t.Trim(); if (t == "" || t.Contains(Entry.Sep.Trim())) return "Type a name."; var up = h.Path[..^h.Name.Length]; foreach (var q in l) Put(new() { q }, up + t + GroupOf(q)[h.Path.Length..]); return null; })));
                o.Add(Acts.Do("Hold everything under it", "", () => { foreach (var k in l.OfType<Kept>()) k.Held = true; }, l.OfType<Kept>().Any()));
                o.Add(Acts.Do("Let go of everything under it", "", () => { foreach (var k in l.OfType<Kept>()) k.Held = false; }, l.OfType<Kept>().Any(k => k.Held)));
                o.Add(new Separator());
            }
            if (x is SavedScript s)
            {
                o.Add(Acts.Do("Open the script", "Enter", () => Go(s)));
                o.Add(Acts.Do(s.On ? "Switch off" : "Switch on", "Space", () => s.On = !s.On));
                o.Add(new Separator());
            }
            if (x is Kept k0)
            {
                bool on = k0.At != 0;
                o.AddRange(new Control[] { Acts.Do("Open as an object", "Enter", () => W.OpenKept(k0), on), Acts.Memory(k0.At), Acts.Do("What writes this?", "", () => W.Watch(k0.At, k0.Length, Watch.Write), on), Acts.Do("What reads or writes this?", "", () => W.Watch(k0.At, k0.Length, Watch.Access), on), Acts.Do("Find pointer paths", "", () => W.FindPaths(k0), on), new Separator() });
                var hold = new MenuItem { Header = "Hold it" };
                foreach (var (t, m) in new[] { ("Exactly here", 0), ("But let it rise", 1), ("But let it fall", 2) })
                {
                    var i = Ui.Item(t, () => { k0.Slack = m; k0.Held = true; S.Save(); }, on);
                    i.IsCheckable = true;
                    i.IsChecked = k0.Held && k0.Slack == m;
                    hold.Items.Add(i);
                }
                o.Add(hold);
                var show = new MenuItem { Header = "Show as" };
                var hex = Ui.Item("Hex", () => { k0.Hex = !k0.Hex; S.Save(); }, k0.Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64);
                hex.IsCheckable = true;
                hex.IsChecked = k0.Hex;
                show.Items.Add(hex);
                show.Items.Add(Ui.Item("Stored scrambled\u2026", () => W.Ask("How the game hides it: xor 5A5A5A5A, plus 100, from 1000, times 10, float xor 1234. Empty for a plain number", k0.Code?.ToString() ?? "", list, Spot(), t => { var c = Coder.Parse(t); if (c == null && t.Trim() != "") return "Not understood. Example: xor 5A5A5A5A"; k0.Code = c; return null; }), k0.Length == 4));
                show.Items.Add(Ui.Item("Names for its values\u2026", () => W.Ask("What each value means. Example: 0 None, 1 Potion, 2 Sword", string.Join(", ", k0.Choices.Select(c => c[0] + " " + c[1])), list, Spot(), t => { var c = t.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(q => q.Split(' ', 2)).ToList(); if (c.Any(q => q.Length != 2)) return "Write a value, a space and its name, with commas between."; k0.Choices = c; S.Save(); return null; })));
                o.Add(show);
                if (k0.Choices.Count > 0)
                {
                    var set = new MenuItem { Header = "Set to" };
                    foreach (var c in k0.Choices.Take(200))
                        set.Items.Add(Ui.Item(c[1], () => k0.Value = c[1], on));
                    o.Add(set);
                }
            }
            if (x is Kept or SavedScript)
            {
                var keys = new MenuItem { Header = "Shortcut key" };
                keys.Items.Add(Ui.Item(x is Kept ? "Hold or let go\u2026" : "Switch on or off\u2026", () => NewKey(x, Press.Toggle)));
                if (x is Kept)
                {
                    keys.Items.Add(Ui.Item("Set to a value\u2026", () => NewKey(x, Press.Set)));
                    keys.Items.Add(Ui.Item("Add\u2026", () => NewKey(x, Press.Add)));
                    keys.Items.Add(Ui.Item("Take away\u2026", () => NewKey(x, Press.Take)));
                }
                var have = x is Kept v ? v.Keys : ((SavedScript)x).Keys;
                if (have.Count > 0)
                {
                    keys.Items.Add(new Separator());
                    foreach (var q in have.ToList())
                        keys.Items.Add(Ui.Item("Remove: " + q.Says, () => { have.Remove(q); if (x is Kept y) y.Keyed(); else ((SavedScript)x).Keyed(); }));
                }
                o.Add(keys);
            }
            var put = new MenuItem { Header = "Move under" };
            foreach (var g in All().Select(GroupOf).Where(g => g != "").Distinct().OrderBy(g => g).Take(40))
                put.Items.Add(Ui.Item(g, () => Put(l, g)));
            put.Items.Add(Acts.Do("New heading\u2026", "@group", NewGroup));
            put.Items.Add(Ui.Item("No heading", () => Put(l, "")));
            if (x is not ValuesHeading)
            {
                o.Add(put);
                o.Add(new Separator());
            }
            var copy = new MenuItem { Header = "Copy the list as" };
            copy.Items.Add(Ui.Item("Cheat Engine table", () => Copy(Export.CheatTable(S))));
            copy.Items.Add(Ui.Item("PMod trainer (C#)", () => Copy(Export.PMod(S))));
            if (x is Kept k2)
                o.Add(Acts.Do("Copy address", "", () => Clipboard.SetText(k2.Address.ToString())));
            o.Add(copy);
            o.Add(new Separator());
            o.Add(Acts.Do(l.Count > 1 ? $"Remove {l.Count} lines" : "Remove", "Del", () => Remove(l)));
            Ui.Menu(list, o);
        }
        void Copy(string s)
        {
            Clipboard.SetText(s);
            W.Say(S.Kept.All(k => k.Stable) ? "Copied." : "Copied. Values without a path only work until the game restarts.");
        }
        public void OpenTable()
        {
            if (S.Game == null)
            {
                W.Say("Choose a game first.");
                return;
            }
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Cheat Engine tables (*.ct)|*.ct|All files|*.*", Title = "Open a table" };
            if (d.ShowDialog(W) == true)
                Load(d.FileName);
        }
        public void Load(string file)
        {
            try
            {
                var (v, s, notes) = S.Import(File.ReadAllText(file));
                W.Say($"{v} values and {s} scripts added." + (notes.Count == 0 ? "" : $" {notes.Count} things couldn't be carried over: see the Log."), notes.Count == 0 ? null : "Show", () => W.Open("log"));
                foreach (var n in notes)
                    W.Panel<LogPanel>("log").Add(n, true);
                if (s > 0)
                    W.Panel<LogPanel>("log").Add("Scripts from others change the game's code when switched on. Read them first.", true);
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { W.Say(e.Message); }
        }
        public void SaveTable()
        {
            if (S.Game == null || S.Kept.Count + S.Scripts.Count == 0)
            {
                W.Say("There's nothing in the list to save yet.");
                return;
            }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Cheat Engine table (*.ct)|*.ct", FileName = S.Game.Process.ProcessName + ".CT", Title = "Save the list as a table" };
            if (d.ShowDialog(W) != true)
                return;
            try
            {
                File.WriteAllText(d.FileName, Export.CheatTable(S));
                W.Say("Saved. Open it in Cheat Engine or here." + (S.Scripts.Any(x => x.Lua) ? " Lua scripts aren't in it: they speak to PCEngine only." : ""));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { W.Say("Couldn't save: " + e.Message); }
        }
        public IReadOnlyList<object> View => view; public ListBox List => list;
    }
}
