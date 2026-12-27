using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCEngine
{
    public partial class ExplorePage : PageBase
    {
        public class FieldItem : Row
        {
            public Field F; public string Off => F.Static ? "" : (F.Via != 0 ? "\u2192" : "") + F.Offset.ToString("X"); public string Name => F.Name; public string Type => F.Type; string v = ""; public string Value
            {
                get => v; set => Set(ref v, value);
            }
        }
        /// <summary>A living object: what it is called, and what a player would watch in it.</summary>
        public class LiveItem : Row
        {
            string says = "";
            public long At; public string Place => At.ToString("X"); public string Says
            {
                get => says; set => Set(ref says, value);
            }
        }
        /// <summary>A function of the class.</summary>
        public class MethodItem
        {
            public GameMethod M; public string Name => M.Name; public string Takes => M.Sign[M.Name.Length..]; public string Result => M.Result; public string Full => M.Result + " " + M.Owner + "." + M.Sign;
        }
        public class HeadItem
        {
            public string Text
            {
                get; set;
            }
        }
        sealed class Rows : DataTemplateSelector
        {
            public override DataTemplate SelectTemplate(object x, DependencyObject d) => (DataTemplate)Application.Current.FindResource(x is MethodItem ? "MethodRow" : x is HeadItem ? "HeadRow" : "FieldRow");
        }
        List<FieldItem> fields = new(); List<GameMethod> methods = new();
        List<ClassInfo> all; ClassInfo picked; int turn, resets;
        public ExplorePage()
        {
            InitializeComponent();
            Fields.ItemTemplateSelector = new Rows();
        }
        public void Find(string cls)
        {
            Shown();
            Filter.Text = cls;
            if (List.Items.Count > 0)
                List.SelectedIndex = 0;
        }
        /// <summary>Picks a class and looks for its living objects, or shows it for one object: its functions are called on that one then.</summary>
        public async void Living(long id, long of = 0)
        {
            Shown();
            Filter.Text = "";
            for (int i = 0; i < 20 && List.Items.OfType<ClassInfo>().All(c => c.Id != id); i++)
                await Task.Delay(100);
            if (List.Items.OfType<ClassInfo>().FirstOrDefault(c => c.Id == id) is not { } its)
                return;
            List.SelectedItem = its;
            List.ScrollIntoView(its);
            for (int i = 0; i < 20 && picked?.Id != id; i++)
                await Task.Delay(100);
            if (of == 0)
            {
                FindClick(null, null);
                return;
            }
            Live.ItemsSource = new List<LiveItem> { new() { At = of } };
            Live.SelectedIndex = 0;
            LiveText.Text = "What you call here is called on this object:";
            Tell();
            if (Fields.Items.OfType<HeadItem>().FirstOrDefault(h => h.Text == "Functions") is { } head)
            {
                Fields.ScrollIntoView(Fields.Items[^1]); // so that the heading comes to stand at the top
                Fields.UpdateLayout();
                Fields.ScrollIntoView(head);
            }
        }
        public override void Shown()
        {
            if (all == null)
                Reset();
        }
        public override async void Reset()
        {
            int mine = ++resets;
            all = null;
            picked = null;
            Detail.Visibility = Visibility.Hidden;
            Lower.Height = new GridLength(0);
            List.ItemsSource = null;
            Roots.Children.Clear();
            Views.Children.Clear();
            Count.Text = "";
            var e = S.Shapes?.Engine;
            Lead.Text = S.Game == null ? "Choose a game first." : e == null ? S.EngineNote : "Reading the classes\u2026";
            if (e == null)
                return;
            try
            {
                var l = await Task.Run(e.Classes);
                if (S.Shapes?.Engine != e || mine != resets)
                    return;
                all = l;
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception) { Lead.Text = "The classes couldn't be read: " + x.Message; return; }
            if (S.Views.Count > 1)
                foreach (var v in S.Views)
                {
                    var b = new RadioButton { Style = (Style)FindResource("Seg"), GroupName = "views", Content = v.Title, IsChecked = v == e };
                    b.Click += (s, x) => { if (v != S.Shapes?.Engine) { Filter.Text = ""; S.Use(v); } };
                    Views.Children.Add(b);
                }
            Lead.Text = e.Title + ". " + (e is OsirisView ? "Larian's games run on a story: goals, rules, and databases that remember facts. Pick a goal, a database or a function to read every rule that has to do with it." : e is JsView ? "The game's classes and global objects, its script files, and classes hidden inside bundles, found by going through everything the page holds." : e is LuaView ? "Lua keeps everything in tables, named here the way scripts reach them. A script file lists the local variables its functions share." : e is CppView ? "The game's own class names. C++ leaves out the names of fields and functions. Name fields in Object: they show up here and on every object of that class." : e is RedView ? "The names the game's developers used. Pick a class to see its fields and find its live objects. Type a name, like money or Ajax, and the entries of the game's data that have it are listed too: open one and change its numbers." : "The names the game's developers used: pick a class to see its fields, then find its live objects.");
            FilterChanged(null, null);
            if (e is OsirisView story)
            {
                Roots.Children.Clear();
                foreach (var (n, c) in story.Starts().Where(x => all.Any(c => c.Name == x.cls)))
                {
                    var b = new Button { Style = (Style)FindResource("ToolText"), Content = n };
                    b.Click += (s, x) => { Filter.Text = ""; List.SelectedItem = all.First(k => k.Name == c); List.ScrollIntoView(List.SelectedItem); };
                    Roots.Children.Add(b);
                }
                return;
            }
            if (e is CppView && S.Game?.File_ == null || e is UnrealView or ReView or RedView or GodotView or LuaView or JsView)
            {
                var r = await Task.Run(() => e is UnrealView u ? u.Roots() : e is GodotView gv ? gv.Roots() : e is LuaView lv ? lv.Roots() : e is JsView jv ? jv.Roots() : e is CppView cv ? cv.Roots().Take(12).ToList() : e is RedView rd ? rd.Roots().Take(12).ToList() : ((ReView)e).Roots().Take(12).ToList());
                if (S.Shapes?.Engine != e)
                    return;
                Roots.Children.Clear();
                foreach (var (n, a) in r)
                {
                    var b = new Button { Style = (Style)FindResource("ToolText"), Content = n };
                    b.Click += (s, x) => W.Inspect(a);
                    Roots.Children.Add(b);
                }
            }
        }
        const string Data = "game's data"; async void FilterChanged(object s, TextChangedEventArgs e)
        {
            if (all == null)
                return;
            var q = Filter.Text.Trim();
            var src = all;
            bool cpp = S.Shapes?.Engine is CppView;
            var main = S.Game?.Main?.Name;
            int mine = ++turn;
            await Task.Delay(q == "" ? 0 : 120);
            if (mine != turn)
                return;
            // the game's own classes first, then names that start with what was typed, then the shortest
            string Short(string n) => n.Substring(n.LastIndexOf('.') + 1);
            var e0 = S.Shapes.Engine;
            var l = await Task.Run(() => src.Where(c => q == "" || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).OrderBy(c => cpp ? c.Module != main : e0.Foreign(c.Module)).ThenBy(c => c.Name.Contains('<') && !cpp /* the compiler's */).ThenBy(c => q != "" && !Short(c.Name).StartsWith(q, StringComparison.OrdinalIgnoreCase)).ThenBy(c => q == "" ? 0 : c.Name.Length).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList());
            if (mine != turn)
                return;
            int found = l.Count, more = 0;
            if (e0 is RedView red && q.Length > 2)
            {
                var named = await Task.Run(() => { try { return red.EntriesNamed(q, 1000); } catch (BadAddress) { return new(); } });
                if (mine != turn)
                    return;
                more = named.Count;
                l.AddRange(named.Select(x => new ClassInfo { Name = x.name, Module = x.title ?? Data, Parent = x.cls }));
            }
            var kept = List.SelectedItem as ClassInfo;
            var roll = s == null ? Screen.All<ScrollViewer>(List).FirstOrDefault() : null; // the game brought or took classes: what is being read stays where it is
            int top = (int)(roll?.VerticalOffset ?? 0);
            var first = top > 0 && top < List.Items.Count ? List.Items[top] as ClassInfo : null;
            List.ItemsSource = l;
            if (first != null)
            {
                List.UpdateLayout();
                int now = l.FindIndex(c => c.Id == first.Id && c.Name == first.Name);
                roll.ScrollToVerticalOffset(now < 0 ? top : now);
            }
            if (s == null && kept != null && l.FirstOrDefault(c => c.Id == kept.Id && c.Name == kept.Name) is { } same)
            {
                keeping = true;
                List.SelectedItem = same;
                keeping = false;
            }
            Count.Text = (found == 0 ? more > 0 ? "" : "No class has that in its name." : found == 1 ? "1 class" : $"{found:N0} classes") + (more == 0 ? "" : (found > 0 ? ", " : "") + (more == 1 ? "1 entry" : more == 1000 ? "1,000 or more entries" : $"{more} entries"));
        }
        async void ClassPicked(object s, SelectionChangedEventArgs e)
        {
            if (keeping || List.SelectedItem is not ClassInfo c)
                return;
            var eng = S.Shapes?.Engine;
            if (eng == null)
                return;
            if (c.Id == 0 && eng is RedView red)
            {
                try
                {
                    var at = await Task.Run(() => red.EntryAt(c.Name));
                    if (List.SelectedItem != c)
                        return;
                    if (at != 0)
                        W.Inspect(at);
                    if (all.FirstOrDefault(x => x.Name == c.Parent) is not { } of)
                        return;
                    c = of;
                }
                catch (BadAddress x) { S.Say("This entry couldn't be read: " + x.Message); return; }
            }
            var asked = List.SelectedItem;
            ClassInfo i;
            List<GameMethod> ms;
            try
            {
                (i, ms) = await Task.Run(() => (eng.Get(c.Id), eng.Methods(c.Id)));
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception) { S.Say("This class couldn't be read: " + x.Message); return; }
            if (List.SelectedItem != asked)
                return;
            if (picked != null && picked.Name != i.Name)
                Member.Clear(); // what was looked for in the last class would hide most of this one
            picked = i;
            Detail.Visibility = Visibility.Visible;
            if (Lower.Height.Value == 0)
                Lower.Height = new GridLength(1.2, GridUnitType.Star);
            ClassTitle.Text = i.Name;
            ParentText.Text = (i.Parent == null ? "" : "Built on " + i.Parent + ". ") + (i.Fields.Count == 1 ? "1 field" : $"{i.Fields.Count} fields") + (ms.Count == 0 ? "" : ms.Count == 1 ? ", 1 function" : $", {ms.Count} functions");
            fields = i.Fields.Select(f => new FieldItem { F = f }).ToList();
            methods = ms;
            Members();
            if (eng.Tongue != null && W.OnScreen().Contains("source"))
                _ = W.Panel<SourcePanel>("source").Open(c);
            Live.ItemsSource = null;
            LiveText.Text = "";
            Beat();
        }
        public void FindClick(object s, RoutedEventArgs e) => _ = Find();
        async Task Find()
        {
            var c = picked;
            var eng = S.Shapes?.Engine;
            if (c == null || eng == null)
                return;
            FindB.IsEnabled = false;
            LiveText.Text = "Looking\u2026";
            List<long> l;
            try
            {
                l = await Task.Run(() => eng.Instances(c.Id, 200));
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception) { l = new(); S.Say(x.Message); }
            FindB.IsEnabled = true;
            if (picked != c)
                return;
            Live.ItemsSource = l.Select(a => new LiveItem { At = a }).ToList();
            Tell();
            if (l.Count > 1 && Lower.Height is { IsStar: true, Value: 1.2 })
                Lower.Height = new GridLength(2.4, GridUnitType.Star); // room for them and for the fields
            LiveText.Text = l.Count == 0 ? "None exist right now. The game may make one later: when a level loads, or when you meet that enemy." : l.Count == 1 ? "One object. Double-click to open it." : $"{l.Count} objects. Double-click one to open it.";
        }
        void LiveOpen(object s, MouseButtonEventArgs e)
        {
            if (Live.SelectedItem is LiveItem a)
                W.Inspect(a.At);
        }
        bool telling;
        /// <summary>Forty addresses don't say which one is the rat: its name, and its health, do.</summary>
        async void Tell()
        {
            if (telling || Live.ItemsSource is not List<LiveItem> l || S.Shapes is not { } sh)
                return;
            telling = true;
            var game = S.Game;
            var all = fields.Select(f => f.F).Where(f => !f.Static && f.Via == 0).ToList();
            var called = all.Where(f => Cheats.Words(f.Name) is var w && w.Length is 1 or 2 && w[^1] is "name" or "title" or "label").Take(1);
            var told = called.Concat(all.Where(f => f.Kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double && Cheats.Watched(f.Name)).Take(3)).ToList();
            string mine = picked?.Name;
            var says = await Task.Run(() => l.Select(x =>
            {
                var o = new List<string>();
                try
                {
                    if (sh.Engine?.NameAt(x.At) is { } n && n != mine)
                        o.Add(n);
                    foreach (var f in told)
                        if (game.TryRead(x.At + f.Offset, Values.Size(f.Kind, game.PtrSize), out var b) && sh.Show(f, b) is { Length: > 0 } v)
                            o.Add(f.Kind is Kind.Pointer or Kind.Text or Kind.Bytes ? v.Trim('"') : f.Name + " " + v);
                }
                catch (Exception e) when (e is BadAddress or InvalidOperationException or TimeoutException) { }
                return string.Join("   ", o);
            }).ToList());
            for (int i = 0; i < l.Count; i++)
                l[i].Says = says[i];
            telling = false;
        }
        void LivePicked(object s, SelectionChangedEventArgs e)
        {
            if (Live.SelectedItem is LiveItem a)
                S.Go(a.At, this);
        }
        void LiveKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Live.SelectedItem is LiveItem a)
                W.Inspect(a.At);
        }
        void MemberChanged(object s, TextChangedEventArgs e) => Members();
        void Members()
        {
            var q = Member.Text.Trim();
            var o = new List<object>();
            var fs = fields.Where(f => q == "" || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Type?.Contains(q, StringComparison.OrdinalIgnoreCase) == true).ToList();
            var ms = methods.Where(m => q == "" || m.Sign.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            if (methods.Count > 0 && fs.Count > 0)
                o.Add(new HeadItem { Text = "Fields" });
            o.AddRange(fs);
            if (ms.Count > 0)
                o.Add(new HeadItem { Text = "Functions" });
            o.AddRange(ms.Select(m => new MethodItem { M = m }));
            Fields.ItemsSource = o;
            Member.Visibility = fields.Count + methods.Count > 8 ? Visibility.Visible : Visibility.Collapsed;
        }
        public void CallPicked()
        {
            if (Fields.SelectedItem is MethodItem m)
                Call(m.M);
        }
        void MemberKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                FieldOpen(s, null);
            else if (e.Key == Key.Apps)
                Ui.Menu(Fields, Menu());
            else
                return;
            e.Handled = true;
        }
        void MemberMenu(object s, MouseButtonEventArgs e)
        {
            Ui.Menu(Fields, Menu());
            e.Handled = true;
        }
        /// <summary>A field alone is only a place in a plan. Its value is in an object: the marked one, or the first that lives.</summary>
        async void In(Field f, Action<InspectPage> act)
        {
            var (c, e) = (picked, S.Shapes?.Engine);
            if (e == null || c == null)
                return;
            long on = Live.SelectedItem is LiveItem a ? a.At : 0;
            int among = 1;
            try
            {
                if (on == 0)
                    (on, among) = await Task.Run(() => Cheats.One(e, c.Id));
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception) { S.Say(x.Message); return; }
            if (on == 0)
            {
                S.Say($"No {c.Name} exists right now, so {f.Name} has no value yet.");
                return;
            }
            W.Inspect(on);
            var page = W.Panel<InspectPage>("inspect");
            page.Follow(on + f.Offset, true);
            act?.Invoke(page);
            if (among > 1)
                S.Say($"This is one of {(among >= 60 ? "many" : among)}. Find live objects shows them all.");
        }
        /// <summary>One cheat for every object of the class, also for those that come later.</summary>
        internal void Every(Field f, string how, string says, string first) => W.Ask($"{f.Name}, in every {GameMethod.Short(picked.Name)}: {says}", first, Fields, new Rect(20, 20, 0, 0), t =>
        {
            if (!double.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n))
                return "A number, like " + first + ".";
            string many = n.ToString(System.Globalization.CultureInfo.InvariantCulture), title = $"Every {GameMethod.Short(picked.Name)}: {f.Name} {says} {many}";
            S.Keep(title, $"{how}(\"{picked.Name}\", \"{f.Name}\", {many})").On = true;
            S.Say(title + ". It is in Cheats, switched on.");
            return null;
        });
        IEnumerable<Control> OfField(Field f)
        {
            bool one = f.At != 0;
            yield return one ? Acts.Do(f.Kind == Kind.Pointer ? "Open what it points to" : "Keep its value", "Enter", () => FieldOpen(null, null)) : Acts.Do("Show it in a living object", "Enter", () => In(f, null), !f.Static);
            if (!one)
            {
                yield return Acts.Do("Keep its value", "", () => In(f, p => p.KeepClick(null, null)), !f.Static);
                yield return Acts.Do("Make a cheat of it", "", () => In(f, p => p.MakeClick(null, null)), !f.Static);
                var every = new MenuItem { Header = "In all of them", IsEnabled = !f.Static && f.Via == 0 && f.Names == 0 && f.Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double };
                every.Items.Add(Acts.Do("Never above\u2026", "", () => Every(f, "limit", "never above", "1")));
                every.Items.Add(Acts.Do("Always\u2026", "", () => Every(f, "hold", "always", "100")));
                every.Items.Add(Acts.Do("Times\u2026", "", () => Every(f, "times", "times", "2")));
                yield return every;
            }
            yield return new Separator();
            yield return Acts.Do("Copy its name", "", () => Clipboard.SetText(f.Owner + "." + f.Name));
        }
        IEnumerable<Control> Menu()
        {
            if (Fields.SelectedItem is FieldItem { F: var one })
            {
                foreach (var x in OfField(one))
                    yield return x;
                yield break;
            }
            if (Fields.SelectedItem is not MethodItem { M: var m })
                yield break;
            bool runs = !m.Abstract && !m.Generic, told = S.Shapes.Engine is { } e && e.Tongue != null && (e is not UnrealView || m.Written); /* the rest of an Unreal game is machine code */
            if (!told || m.Written)
                yield return Acts.Do(m.Free ? "Read the rules that use it" : m.Written ? "Read and change it" : "Read its code", "Enter", () => Show(m), runs || m.Free);
            if (!m.Bare)
                yield return Acts.Do("Call it\u2026", "@call", () => Call(m), runs);
            yield return new Separator();
            if (told && m.Written && Early.Can(S.Shapes.Engine))
            {
                bool untold = string.IsNullOrEmpty(m.Returns); /* these languages don't say what a function answers */
                yield return Acts.Do("Make it do nothing", "", () => _ = Fix(m, null), untold || m.Returns is "System.Void" or "void");
                yield return Acts.Do(m.Returns == "System.Boolean" ? "Always answer yes or no\u2026" : "Always answer\u2026", "", () => W.Ask($"What should {m.Name} always answer?", m.Returns == "System.Boolean" ? "true" : "0", Fields, new Rect(20, 20, 0, 0), t => { _ = Fix(m, t); return null; }), m.Returns is not ("System.Void" or "void"));
                yield return new Separator();
            }
            if (told)
            {
                yield return Acts.Do("Copy its name", "", () => Clipboard.SetText(m.Owner + "." + m.Name));
                yield break;
            }
            if (m.Bare)
            {
                yield return Acts.Do("Stop the game when it runs", "", () => With(m, W.ToggleStop), runs);
                yield return Acts.Do("Write a script that hooks it", "", () => With(m, W.HookScript), runs);
                yield return new Separator();
                yield return Acts.Do("Copy its name", "", () => Clipboard.SetText(m.Owner + "." + m.Name));
                yield break;
            }
            yield return Acts.Do("Make it do nothing", "", () => Always(m, null), runs && m.Returns == "System.Void");
            yield return Acts.Do(m.Returns == "System.Boolean" ? "Always answer yes or no\u2026" : "Always answer\u2026", "", () => W.Ask($"What should {m.Name} always answer?", m.Returns == "System.Boolean" ? "true" : "0", Fields, new Rect(20, 20, 0, 0), t => Always(m, t)), runs && (m.Returns == "System.Boolean" || m.Gives is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double));
            yield return Acts.Do("Stop the game when it runs", "", () => With(m, W.ToggleStop), runs);
            yield return Acts.Do("Write a script that hooks it", "", () => With(m, W.HookScript), runs);
            yield return new Separator();
            yield return Acts.Do("Copy its name", "", () => Clipboard.SetText(m.Owner + "." + m.Name));
        }
        /// <summary>Finds the function's machine code (Mono makes it now if it hasn't run yet), then does something with it.</summary>
        async void With(GameMethod m, Action<long> act)
        {
            var e = S.Shapes?.Engine;
            if (e == null)
                return;
            long at = 0;
            try
            {
                at = await Task.Run(() => e.Compile(m));
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception) { S.Say(x.Message); return; }
            if (S.Shapes?.Engine != e)
                return;
            if (at == 0)
            {
                S.Say(m.Name + (m.Written ? " is written in the game's script language, so it has no machine code. Change it in Source." : e is GodotView ? " belongs to the engine and can only be called." : e is NetView && !m.Abstract && !m.Generic ? " hasn't run yet, and .NET makes a function's code the first time it runs. Do in the game what would use it, then try again." : " has no code of its own."));
                return;
            }
            act(at);
        }
        public void Show(GameMethod m)
        {
            if (m.Written)
                _ = Read(m);
            else
                With(m, W.ShowCode);
        }
        Task Read(GameMethod m)
        {
            W.Open("source");
            return ((m.Free ? S.Shapes.Engine?.Script(m.Name is "Add" or "Remove" ? m.Owner : m.Name) : null) ?? all?.FirstOrDefault(c => c.Name == m.Owner)) is { } c ? W.Panel<SourcePanel>("source").Open(c, m) : Task.CompletedTask;
        }
        /// <summary>Makes a function answer one thing always. Null when it was asked for, otherwise what is wrong with the answer.</summary>
        public string Always(GameMethod m, string value)
        {
            var bad = Session.Answers(S.Game, m, value, out _);
            if (bad != null)
                return bad;
            With(m, at => { if (S.Always(m, at, value) is { } why) S.Say(why); else { W.ShowChanges(); W.Say(m.Name + (value == null ? " does nothing now." : $" always answers {value} now."), "Put back", () => { if (S.Changes.LastOrDefault(c => c.At == at) is { } c) { S.PutBack(c); W.ShowChanges(); } }); } });
            return null;
        }
        /// <summary>The same for a function written in the game's language. As a cheat, so it can be switched off again.</summary>
        async Task Fix(GameMethod m, string value)
        {
            var line = $"always({AiTools.Quoted(m.Owner + "." + m.Name)}{(value == null ? "" : ", " + (value is "true" or "false" || double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? value : AiTools.Quoted(value)))})";
            var name = m.Name + (value == null ? " does nothing" : " always answers " + value);
            var x = S.Cheat(name, line, true);
            await Task.Delay(600);
            if (x.Problem != null)
                S.Say(x.Problem);
            else
                W.Say(name + " now.", "Put back", () => S.Cheat(name, line, false));
        }
        /// <summary>Asks for the values, then calls the function on the marked live object.</summary>
        public void Call(GameMethod m)
        {
            if (m.Bare)
            {
                S.Say("C++ doesn't say what this function takes, so it can't be called from here. Its code shows it.");
                return;
            }
            if (m.Abstract || m.Generic)
            {
                S.Say("This one can't be called by itself.");
                return;
            }
            if (m.Asks == 0)
            {
                Go("", m);
                return;
            }
            var words = new Dictionary<int, IReadOnlyDictionary<long, string>>();
            for (int i = 0; i < m.Takes.Count; i++)
                if (m.Takes[i].kind != Kind.Pointer && S.Tools.WordsOf(m.Takes[i].type) is { } l)
                    words[i] = l;
            string First((string name, string type, Kind kind) t, int i) => words.TryGetValue(i, out var l) ? l.OrderBy(x => x.Key).First().Value : t.type == "System.Boolean" ? "true" : t.type == "System.String" ? "\"\"" : t.type == null ? S.Shapes?.Engine is JsView ? "null" : "nil" : t.kind == Kind.Pointer ? made.at != 0 && t.type == made.type ? made.at.ToString("X") : "null" : t.kind == Kind.Auto ? "0, 0, 0" : "1";
            var title = $"Call {m.Sign}" + (m.Asks > 1 ? ", with ; between the values" : "") + string.Concat(words.Select(x => $"\n{m.Takes[x.Key].name}: {string.Join(", ", x.Value.Values.Take(24))}{(x.Value.Count > 24 ? $" and {x.Value.Count - 24} more" : "")}"));
            W.Ask(title, string.Join("; ", m.Takes.Select((t, i) => (t, i)).Where(x => !m.Out(x.i)).Select(x => First(x.t, x.i))), Fields, new Rect(20, 20, 0, 0), t => { var given = t.Split(';'); if (given.Length != m.Asks && !(S.Shapes?.Engine?.Loose == true && given.Length < m.Asks)) return $"It takes {m.Asks} values, with ; between them."; Go(t, m); return null; });
        }
        (string type, long at) made; /* the last object a call answered with: often the next one wants it */
        public string Answer
        {
            get; private set;
        }
        async void Go(string t, GameMethod m)
        {
            var e = S.Shapes?.Engine;
            if (e == null)
                return;
            Answer = null;
            var c = picked;
            long on = Live.SelectedItem is LiveItem a ? a.At : 0;
            int among = 1;
            try
            {
                if (!m.Static && on == 0)
                    (on, among) = await Task.Run(() => Cheats.One(e, c.Id));
                if (among > 1)
                { // on whom is not a thing to guess: what a function does can't be taken back
                    await Find();
                    if (picked == c && Live.Items.OfType<LiveItem>().FirstOrDefault(x => x.At == on) is { } likely)
                    {
                        Live.SelectedItem = likely;
                        Live.ScrollIntoView(likely);
                    }
                    S.Say($"On which one? There are {(among >= 60 ? "many" : among)}. Mark it in the list of live objects, then call again.");
                    return;
                }
                Answer = await Task.Run(() => { if (!m.Static && on == 0) throw new NotSupportedException($"No {c.Name} exists right now, and this function works on one."); return e.Invoke(m, on, m.Asks == 0 ? Array.Empty<string>() : S.Tools.Worded(m, t.Split(';'))); });
                long o = 0;
                bool obj = m.Gives == Kind.Pointer && m.Returns != "System.String" && long.TryParse(Answer, System.Globalization.NumberStyles.HexNumber, null, out o) && o > 0x10000;
                if (obj)
                    made = (m.Returns, o);
                W.Say($"{m.Owner}.{m.Name}: {Answer}", obj ? "Open" : null, obj ? () => W.Inspect(o) : null);
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or NotSupportedException or InvalidOperationException or MissingMethodException or System.ComponentModel.Win32Exception) { Answer = x.Message; S.Say(x.Message); }
        }
        void FieldOpen(object s, MouseButtonEventArgs e)
        {
            if (Fields.SelectedItem is MethodItem m)
            {
                if (e == null || OnRow(e.OriginalSource))
                    Show(m.M);
                return;
            }
            if (Fields.SelectedItem is FieldItem { F: { At: 0, Static: false } of } && (e == null || OnRow(e.OriginalSource)))
                In(of, null);
            if (Fields.SelectedItem is FieldItem { F: { At: not 0 } f })
            {
                if (f.Kind == Kind.Pointer && S.Game.TryRead(f.At, S.Game.PtrSize, out var b))
                {
                    var t = S.Game.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
                    if (t != 0)
                        W.Inspect(S.Shapes.Engine.Plain(t));
                }
                else
                    S.Keep(f.At, f.Kind, 0, f.Owner + " " + f.Name);
            }
        }
        int beat; bool looking, keeping; /* levels bring classes and take them along */ async void Renew()
        {
            if (looking || all == null || S.Shapes?.Engine is not (UnrealView or GodotView or LuaView) || S.Shapes.Engine is not { } e || !IsVisible)
                return;
            looking = true;
            try
            {
                var l = await Task.Run(() => { (e as GodotView)?.Renew(); return e.Classes(); });
                if (S.Shapes?.Engine != e || l.Count == all.Count && l.Select(c => c.Id).SequenceEqual(all.Select(c => c.Id)))
                    return;
                all = l;
                FilterChanged(null, null);
            }
            catch (BadAddress) { }
            finally { looking = false; }
        }
        public override void Beat()
        {
            if (beat % 30 == 29)
                Renew();
            if (++beat % 10 != 1 || picked == null || S.Game == null)
                return;
            Tell();
            foreach (var f in fields.Where(f => f.F.At != 0 && f.F.Kind != Kind.Auto))
                f.Value = S.Game.TryRead(f.F.At, Values.Size(f.F.Kind, S.Game.PtrSize), out var b) ? S.Shapes.Show(f.F, b) : "";
        }
    }
}
