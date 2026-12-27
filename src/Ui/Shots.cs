using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCEngine
{
    /// <summary>
    /// PCEngine.exe --shots DIR: walks the whole app the way a user would, with the practice game running without a window,
    /// checks what each page says and saves a picture of it. The window stays off screen; no mouse or keyboard is touched.
    /// </summary>
    static partial class Shots
    {
        static int failed; static TextWriter log;
        static void Check(string what, bool ok, string detail = "")
        {
            if (!ok)
                failed++;
            log.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : "  (" + detail + ")")}");
        }
        /// <summary>"kind|dll|data|name": walk through the scripting runtime of an installed Unity game instead.</summary>
        public static string Only;
        /// <summary>A folder for this walk alone: never the user's own lists, settings and progress.</summary>
        public static string Own(string dir) => Path.Combine(Path.GetFullPath(dir), "data-" + Guid.NewGuid().ToString("N")[..8]);
        public static int Run(Application app, string dir)
        {
            log = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Directory.CreateDirectory(dir);
            app.DispatcherUnhandledException += (s, e) => { Check("no error", false, e.Exception.ToString()); e.Handled = true; };
            var w = new MainWindow { Left = -6000, Top = -6000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            app.MainWindow = w;
            w.Loaded += async (s, e) => { try { await Walk(w, dir); } catch (Exception x) { Check("walk finished", false, x.ToString()); } log.WriteLine(failed == 0 ? "all good" : failed + " failed"); w.Close(); };
            app.Run(w);
            return failed;
        }
        /// <summary>The text really on screen inside an element, so a list of blank rows doesn't pass.</summary>
        static System.Collections.Generic.List<string> Drawn(DependencyObject d)
        {
            var o = new System.Collections.Generic.List<string>();
            if (d is System.Windows.Controls.TextBlock t && t.IsVisible)
                o.Add(t.Text);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                o.AddRange(Drawn(VisualTreeHelper.GetChild(d, i)));
            return o;
        }
        static async Task UnityWalk(MainWindow w, string what, Action<string> Pic, Func<Func<bool>, int, Task<bool>> Until)
        {
            var S = w.Session;
            var a = what.Split('|');
            bool re = a[0] == "re", lua = a[0] == "lua", osi = a[0] == "osiris", gd = a[0] == "godot" || lua || osi, real = a[0] == "unreal" || re || gd, net = a[0] == "net" || real;
            var q = Process.Start(new ProcessStartInfo(net ? Path.GetFullPath(a[1]) : Path.Combine(AppContext.BaseDirectory, "..", "practice", "Host64.exe"), re ? a[2] : gd ? a[2] : net ? "" : $"{a[0]} \"{a[1]}\" \"{a[2]}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = gd ? Path.GetDirectoryName(Path.GetFullPath(a[1])) : "" });
            try
            {
                string l;
                if (gd)
                {
                    await Task.Delay(3000);
                    l = "ready";
                }
                else
                    do
                        l = await q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
                    while (l != null && l.StartsWith("WARNING"));
                Check("the runtime starts", l?.StartsWith("ready") == true, l);
                string said = "";
                _ = Task.Run(() => { while (q.StandardOutput.ReadLine() is { } o) said = o; }); // it prints warnings, and would stop once nobody reads them
                Check("it opens", w.OpenGame(q));
                Check("the engine is read", await Until(() => S.Shapes?.Engine is UnityView or NetView or UnrealView or ReView or GodotView or LuaView or OsirisView or RedView, 20000), S.EngineNote);
                Check("its cheats come first", await Until(() => w.OnScreen().Contains("cheats") && !w.OnScreen().Contains("search"), 3000), string.Join(" ", w.OnScreen()));
                var clock = Stopwatch.StartNew();
                if (a[0] == "il2cpp")
                    Check("functions are named", await Until(() => S.Calls.Count > 1000, 20000), $"{S.Calls.Count} in {clock.Elapsed.TotalSeconds:0.0} s");
                w.SetLayout("Dissect");
                w.Open("classes");
                var ex = w.Panel<ExplorePage>("classes");
                Check("classes listed", await Until(() => ex.List.Items.Count > (net ? 4 : 100), 15000));
                await Until(() => S.Studying == null, 40000);
                var names = a.Length > 4 ? a[4].Split(',') : new[] { "Player" };
                if (names[0] == "-")
                    names = Array.Empty<string>();
                int n = 0;
                var ps = w.Panel<PseudoPanel>("pseudo");
                if (osi)
                {
                    var e = (OsirisView)S.Shapes.Engine;
                    Check("where to start is offered", await Until(() => ex.Roots.Children.Count == 5, 4000), ex.Roots.Children.Count + "");
                    w.Open("source");
                    w.Open("console");
                    w.Open("cheats");
                    var so = w.Panel<SourcePanel>("source");
                    var co = w.Panel<ConsolePanel>("console");
                    Pic($"u{++n}");
                    async Task Pick(string c)
                    {
                        ex.Filter.Text = c;
                        await Until(() => ex.List.Items.Cast<ClassInfo>().Any(x => x.Name == c), 4000);
                        ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First(x => x.Name == c);
                        await Until(() => ex.ClassTitle.Text == c, 4000);
                    }
                    const string crime = "PROC_Crime_RestoreAndClearNegativeStatuses";
                    await Pick("_CRIME_Prison");
                    Check("a goal's rules show with it", await Until(() => so.Title == "_CRIME_Prison" && so.Body.Contains("    " + crime + "(_Character)"), 15000), so.Title + " " + so.Status);
                    Check("and the procedures it has", await Until(() => ex.Fields.Items.OfType<ExplorePage.MethodItem>().Any(m => m.Name == crime), 5000));
                    Pic($"u{++n}");
                    ex.Show(ex.Fields.Items.OfType<ExplorePage.MethodItem>().First(m => m.Name == crime).M);
                    Check("a procedure's rules", await Until(() => so.Title == crime, 5000) && so.Body.Contains("// ==== What it does (1) ===="), so.Title);
                    so.Point("DB_Downed");
                    await so.Follow();
                    Check("a name in it leads on", so.Title == "DB_Downed" && so.Body.Contains("// ==== What fills it"), so.Title + " " + so.Status);
                    Pic($"u{++n}");
                    so.Before();
                    Check("and back", await Until(() => so.Title == crime, 5000), so.Title);
                    so.Body = so.Body.Replace("SetHitpoints(_Character, 1);", "SetHitpoints(_Character, 25);");
                    await so.Apply();
                    Check("a rule is changed", so.Status.StartsWith("The game runs your") && e.Source(e.Script(crime).Id).Contains("(_Character, 25)"), so.Status);
                    so.Body = so.Body.Replace("DB_Downed", "DB_Dead");
                    await so.Apply();
                    Check("what can't change is explained", so.Status.Contains("numbers, texts and comparisons"), so.Status);
                    Pic($"u{++n}");
                    await so.PutBack();
                    Check("and it goes back", await Until(() => e.Source(e.Script(crime).Id).Contains("(_Character, 1)"), 3000), so.Status);
                    await so.Search("AddGold(");
                    Check("every rule is searched", so.Title.Contains("AddGold(") && so.Body.StartsWith("// ") && so.Body.Split('\n').Count(x => x.Contains("AddGold(")) > 50, so.Title);
                    Pic($"u{++n}");
                    await co.Run("DB_PredefinedOriginOptions(\"Gale\", _)");
                    Check("the console answers", co.Last?.Contains("S_Player_Gale") == true, co.Last);
                    await co.Run("DB_PartOfTheTeam(\"S_Player_Astarion_c7c13742-bacd-460a-8f65-f864fe41f255\");");
                    await co.Run("SetHitpoints(1");
                    await Pick("DB_PartOfTheTeam");
                    ex.FindClick(null, null);
                    Check("a fact is an object", await Until(() => ex.Live.Items.Count == 1, 4000), ex.Live.Items.Count + "");
                    w.Inspect(((ExplorePage.LiveItem)ex.Live.Items[0]).At);
                    await Task.Delay(600);
                    Pic($"u{++n}");
                    Check("the game goes on", !q.HasExited);
                    return;
                }
                if (lua)
                {
                    var e = S.Shapes.Engine;
                    Check("where to start is offered", await Until(() => ex.Roots.Children.Count >= 2, 4000));
                    w.Open("source");
                    w.Open("console");
                    async Task Pick(string c)
                    {
                        ex.Filter.Text = c;
                        await Until(() => ex.List.Items.Count > 0 && ex.List.Items.Cast<ClassInfo>().First().Name == c, 4000);
                        ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First();
                        await Until(() => ex.Fields.Items.OfType<ExplorePage.MethodItem>().Any(), 5000);
                    }
                    var so = w.Panel<SourcePanel>("source");
                    var co = w.Panel<ConsolePanel>("console");
                    var ins = w.Panel<InspectPage>("inspect");
                    Pic($"u{++n}");
                    await Pick("Player");
                    Check("its script shows with it", await Until(() => so.Body.Contains("function Player:takeHit"), 5000), so.Title + " " + so.Status);
                    GameMethod M(string x) => ex.Fields.Items.OfType<ExplorePage.MethodItem>().First(m => m.Name == x).M;
                    string Of(string x) => ins.Slots.Items.Cast<SlotItem>().FirstOrDefault(s => s.Slot.Name == x)?.Value;
                    ex.Show(M("rename"));
                    await Task.Delay(300);
                    Check("a function is jumped to", so.Body.Split('\n')[so.Line - 1].Contains("Player:rename"), so.Line + "");
                    ex.FindClick(null, null);
                    Check("both players are found", await Until(() => ex.Live.Items.Count == 2, 4000), ex.Live.Items.Count + "");
                    long hero = 0;
                    foreach (var x in e.Instances(ex.List.Items.Cast<ClassInfo>().First().Id, 9))
                        if (e.Get(e.ClassAt(x)).Name == "Player")
                            hero = x;
                    w.Inspect(hero);
                    await Task.Delay(500);
                    Check("the hero opens on what it holds", ins.At == hero && Of("gold") == "250" && Of("name") == "\"Knight\"" && Of("guarded") == "false", ins.Title.Text + " " + string.Join(" ", ins.Slots.Items.Cast<SlotItem>().Select(x => x.Slot.Name + "=" + x.Value)));
                    await co.Run("it.gold");
                    Check("the console answers", co.Last is "250" or "250.0", co.Last);
                    await co.Run("it.gold = 777");
                    Check("and changes the game", await Until(() => Of("gold") == "777", 1500), Of("gold"));
                    await co.Run("it.target");
                    await co.Run("it.nothing(");
                    await Task.Delay(300);
                    Pic($"u{++n}");
                    so.Body = so.Body.Replace("self.health - real", "self.health + real");
                    await so.Apply();
                    Check("the script is changed", so.Status.StartsWith("The game runs your"), so.Status);
                    await co.Run("it:takeHit(5, 1)");
                    Check("and the game plays by it", await Until(() => Of("health") == "105.5", 1500), Of("health"));
                    Pic($"u{++n}");
                    so.Body = so.Body.Replace("return real", "return real +");
                    await so.Apply();
                    Check("a mistake is explained", so.Status.Contains("unexpected symbol"), so.Status);
                    Pic($"u{++n}");
                    await so.PutBack();
                    await co.Run("it:takeHit(5, 1)");
                    Check("and it goes back", await Until(() => Of("health") == "100.5", 1500), Of("health"));
                    w.Inspect(e.Home(((LuaView)e).Roots().First(x => x.name == "G").at));
                    await Task.Delay(400);
                    Check("the game's main table", Of("score") == "7" && Of("title") == "\"PCEngine practice\"", ins.Title.Text + " " + Of("score"));
                    await Pick("hero.lua");
                    await Until(() => ex.Fields.Items.OfType<ExplorePage.FieldItem>().Any(x => x.Name == "made" && x.Value != ""), 2000);
                    Check("with their values", ex.Fields.Items.OfType<ExplorePage.FieldItem>().Any(x => x.Name == "made" && x.Value == "2"), string.Join(" ", ex.Fields.Items.OfType<ExplorePage.FieldItem>().Select(x => x.Name + "=" + x.Value)));
                    Pic($"u{++n}");
                    Check("a script's own variables are listed", ex.Fields.Items.OfType<object>().Any(x => Drawn(ex.Fields).Contains("made")));
                    if (S.Views.Count > 1)
                    {
                        var other = S.Views.First(v => v != e);
                        ex.Views.Children.OfType<System.Windows.Controls.RadioButton>().First(b => b.Content as string == other.Title).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        Check("the other view", await Until(() => S.Shapes.Engine == other && ex.List.Items.Count > 0 && ex.Views.Children.Count == 2, 9000), $"{other.Title} {ex.List.Items.Count} {ex.Lead.Text}");
                        await Task.Delay(400);
                        await co.Run("G.score");
                        Check("the console goes on talking", co.Last is "7" or "7.0" && so.Body != "", co.Last);
                        Pic($"u{++n}");
                        S.Use(e);
                        await Until(() => ex.List.Items.Count > 0, 5000);
                    }
                    Check("the game goes on", !q.HasExited);
                    return;
                }
                if (gd)
                {
                    var e = S.Shapes.Engine;
                    Check("where to start is offered", await Until(() => ex.Roots.Children.Count == 2, 4000));
                    w.Open("source");
                    w.Open("console");
                    async Task Pick(string c)
                    {
                        ex.Filter.Text = c;
                        await Until(() => ex.List.Items.Count > 0 && ex.List.Items.Cast<ClassInfo>().First().Name == c, 4000);
                        ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First();
                        await Until(() => ex.Fields.Items.OfType<ExplorePage.MethodItem>().Any(), 5000);
                    }
                    var so = w.Panel<SourcePanel>("source");
                    var co = w.Panel<ConsolePanel>("console");
                    await Pick("Hero");
                    Check("its script shows with it", await Until(() => so.Title == "Hero" && so.Body.Contains("func take_hit"), 5000), so.Title);
                    GameMethod M(string x) => ex.Fields.Items.OfType<ExplorePage.MethodItem>().First(m => m.Name == x).M;
                    Pic($"u{++n}");
                    ex.Show(M("rename"));
                    await Task.Delay(300);
                    Check("a function is jumped to", so.Body.Split('\n')[so.Line - 1].Contains("func rename"), so.Line + "");
                    ex.FindClick(null, null);
                    await Until(() => ex.Live.Items.Count == 2, 4000);
                    long hero = e.Instances(ex.List.Items.Cast<ClassInfo>().First().Id, 9).First(x => e.Get(e.ClassAt(x)).Name == "Hero");
                    w.Inspect(hero);
                    await Task.Delay(500);
                    var ins = w.Panel<InspectPage>("inspect");
                    Check("the hero opens on its variables", ins.Title.Text == "Hero" && ins.At == hero && ins.Slots.Items.Cast<SlotItem>().Any(x => x.Slot.Name == "gold"), ins.Title.Text + " " + string.Join(" ", ins.Slots.Items.Cast<SlotItem>().Select(x => x.Slot.Name)));
                    await co.Run("it.gold");
                    Check("the console answers", co.Last == "250", co.Last);
                    await co.Run("it.gold = 777");
                    await co.Run("it.gold");
                    Check("and changes the game", co.Last == "777", co.Last);
                    await co.Run("it.target");
                    await co.Run("it.nothing(");
                    await Task.Delay(300);
                    Pic($"u{++n}");
                    so.Body = so.Body.Replace("health -= real", "health += real");
                    await so.Apply();
                    Check("the script is changed", so.Status.StartsWith("The game runs your"), so.Status);
                    await co.Run("it.take_hit(5, 1)");
                    await co.Run("it.health");
                    Check("and the game plays by it", co.Last is "105" or "105.0", co.Last);
                    Check("the object shows it", await Until(() => ins.Slots.Items.Cast<SlotItem>().First(x => x.Slot.Name == "health").Value == "105", 1500), ins.Slots.Items.Cast<SlotItem>().First(x => x.Slot.Name == "health").Value);
                    Pic($"u{++n}");
                    so.Body = so.Body.Replace("return real", "return reel");
                    await so.Apply();
                    Check("a mistake is explained", so.Status.Contains("reel") || so.Status.Contains("couldn't"), so.Status);
                    Pic($"u{++n}");
                    await so.PutBack();
                    await co.Run("it.take_hit(5, 1)");
                    await co.Run("it.health");
                    Check("and it goes back", co.Last is "100" or "100.0", co.Last + " " + so.Status);
                    await Pick("Node2D");
                    await Until(() => so.Title == "", 3000);
                    Check("an engine class has no script", so.Title == "", so.Title);
                    ex.Show(ex.Fields.Items.OfType<ExplorePage.MethodItem>().First().M);
                    await Until(() => w.ToastText.Text.Contains("belongs to the engine"), 2000);
                    Check("and says so", w.ToastText.Text.Contains("belongs to the engine"), w.ToastText.Text);
                    Pic($"u{++n}");
                    Check("the game goes on", !q.HasExited);
                    return;
                }
                if (a[0] == "net")
                {
                    w.Open("cheats");
                    var cp = w.Panel<CheatsPanel>("cheats");
                    Check("ready cheats are found", await Until(() => cp.Rows.Count() > 5, 6000), string.Join(" / ", cp.Rows.Select(r => r.Title)));
                    var rich = cp.Rows.First(r => r.Title.EndsWith("× gold"));
                    rich.Set("10");
                    Check("how much can be chosen", rich.Title.StartsWith("10") && rich.Line.EndsWith(", 10)"), rich.Title + " " + rich.Line);
                    rich.On = true;
                    Check("it switches on", rich.On && S.CheatOf(rich.Line)?.On == true);
                    await Task.Delay(300);
                    var once = cp.Rows.First(r => r.Once && r.Title == "Add gold");
                    Check("one that acts once has its amount", once.Shown == "1000" && once.Type("x") != null && once.Type("7") == null && once.Line.Contains(", 7, "), once.Line);
                    Pic("cheats");
                    rich.On = false;
                    once.On = true;
                    Check("it is done and gone", await Until(() => !once.On && S.CheatOf(once.Line) == null, 4000), S.CheatOf(once.Line)?.Problem ?? "still there");
                    var harm = cp.Rows.FirstOrDefault(r => r.Line.Contains("ClearSaveData"));
                    if (harm == null)
                        Check("what does harm is listed", false, string.Join(" / ", cp.Rows.Select(r => r.Line)));
                    else
                    {
                        cp.Use(harm);
                        await Task.Delay(300);
                        Check("what does harm asks first", !harm.On && S.CheatOf(harm.Line) == null && w.ToastText.Text.Contains("once more"), w.ToastText.Text);
                        cp.Use(harm);
                        Check("and does it when asked again", await Until(() => w.ToastText.Text.EndsWith(": done."), 4000), w.ToastText.Text);
                    }
                    w.Open("classes");
                }
                foreach (var name in names)
                {
                    var dot = name.LastIndexOf('.');
                    var cls = dot < 0 ? name : name[..dot];
                    ex.Filter.Text = cls;
                    await Until(() => ex.List.Items.Count > 0 && ex.List.Items.Cast<ClassInfo>().First().Name.Contains(cls), 4000);
                    ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().FirstOrDefault(c => c.Name == cls || c.Name.EndsWith("." + cls)) ?? ex.List.Items.Cast<ClassInfo>().First();
                    var picked = (ClassInfo)ex.List.SelectedItem;
                    Check(name + " has functions", await Until(() => ex.Fields.Items.OfType<ExplorePage.MethodItem>().Any(x => dot < 0 || x.Name == name[(dot + 1)..]), 5000), picked.Name);
                    var ms = ex.Fields.Items.OfType<ExplorePage.MethodItem>().ToList();
                    var m = dot >= 0 ? ms.FirstOrDefault(x => x.Name == name[(dot + 1)..]) : ms.Where(x => !x.M.Abstract && !x.M.Generic).ElementAtOrDefault(ms.Count / 3);
                    if (m == null)
                    {
                        Check(name + " exists", false, string.Join(" ", ms.Select(x => x.Name)));
                        continue;
                    }
                    ex.Fields.SelectedItem = m;
                    ex.Fields.ScrollIntoView(m);
                    ex.Show(m.M);
                    Check("its code opens", await Until(() => ps.View.Code != null && ps.View.Code.Lines.Count > 0 && ps.View.Code.Lines[0].ToString().Contains(m.Name.TrimStart('.')), 9000), ps.View.Code?.Lines.FirstOrDefault()?.ToString() ?? ps.View.Empty);
                    await Task.Delay(700);
                    Pic($"u{++n}");
                    log.WriteLine(ps.View.Code?.ToString());
                    if (ps.View.Code?.Error != null)
                        log.WriteLine(ps.View.Code.Error.ToString());
                    long at = S.Cursor;
                    var hook = S.HookText(at);
                    log.WriteLine("hook: " + string.Join(" / ", hook.Split("\r\n").Where(x => x.StartsWith("define") || x.StartsWith("aobscan") || x.StartsWith("assert"))));
                    var lines = Drawn(ex.Fields);
                    Check("functions are drawn", lines.Count > 3);
                    w.HookScript(at);
                    await Task.Delay(700);
                    var sp = w.Panel<ScriptPanel>("script");
                    if (!sp.Status.StartsWith("No mistakes"))
                        log.WriteLine(S.Scripts[^1].Text);
                    Check("the hook script has no mistakes", sp.Status.StartsWith("No mistakes"), sp.Status);
                    var sc = S.Scripts[^1];
                    sc.On = true;
                    Check("it switches on and off", sc.On, sp.Status);
                    sc.On = false;
                    w.Open("pseudo");
                }
                if (real)
                {
                    var e = S.Shapes.Engine;
                    var kl = e.Classes().First(c => c.Name is "PracticeHero" or "app.PracticeHero");
                    GameMethod M(string x) => e.Methods(kl.Id).First(m => m.Name == x);
                    long hero = e.Instances(kl.Id, 9)[0];
                    Check("functions are named", S.Calls.Values.Contains("PracticeHero.TakeHit"), $"{S.Calls.Count}");
                    if (re)
                    {
                        Check("where to start is offered", ex.Roots.Children.Count == 1);
                        ex.Always(M("TakeHit"), "3");
                        Check("another always answers 3", await Until(() => S.Changes.Count == 1, 3000));
                        S.PutBack(S.Changes[0]);
                        w.Open("inspect");
                        w.Inspect(hero);
                        await Task.Delay(700);
                        Pic($"u{++n}");
                        Check("the game goes on", !q.HasExited);
                        return;
                    }
                    ex.Call(M("TakeHit"));
                    Pic($"u{++n}");
                    w.AskText.Text = "10; 1.5";
                    bool sent = w.Answer();
                    Check("a function answers", await Until(() => ex.Answer != null, 9000) && ex.Answer == "15", $"{sent} {ex.Answer} {w.AskSays.Text} {w.ToastText.Text}");
                    ex.Always(M("GetGold"), "5");
                    await Task.Delay(300);
                    Check("one built into its caller isn't cut", S.Changes.Count == 0 && w.ToastText.Text.Contains("built into"), w.ToastText.Text);
                    ex.Show(M("OnScream"));
                    await Task.Delay(300);
                    Check("a Blueprint one opens in Source", await Until(() => w.Panel<SourcePanel>("source")?.Body.Contains("Hits += 100;") == true, 5000), w.Panel<SourcePanel>("source")?.Body);
                    ex.Always(M("TakeHit"), "3");
                    Check("another always answers 3", await Until(() => S.Changes.Count == 1, 3000));
                    S.PutBack(S.Changes[0]);
                    w.ShowChanges();
                    Check("the game goes on", !q.HasExited);
                    return;
                }
                if (net)
                {   // functions .NET makes again somewhere else: what was changed has to go along
                    async Task<string> Rests()
                    {
                        said = "";
                        q.StandardInput.WriteLine("rest");
                        q.StandardInput.Flush();
                        await Until(() => said != "", 4000);
                        return said;
                    }
                    var pl = S.Shapes.Engine.Classes().First(c => c.Name == "Arena.Player");
                    GameMethod M(string x)
                    {
                        var l = S.Shapes.Engine.Methods(pl.Id);
                        return l.FirstOrDefault(m => m.Name == x) ?? throw new Exception(x + " not in " + string.Join(" ", l.Select(m => m.Name)));
                    }
                    ex.Show(M("Rest"));
                    Check("a function that never ran says so", await Until(() => w.ToastText.Text.Contains("hasn't run yet") || S.Shapes.Engine.Compile(M("Rest")) != 0, 4000), w.ToastText.Text);
                    Check("cold functions run", await Rests() == "rest 9 nap 11", said);
                    S.Shapes.Engine.Forget();
                    var rest = M("Rest");
                    Check("one always answers 77", ex.Always(rest, "77") == null && await Until(() => S.Changes.Count == 1, 3000) && await Rests() == "rest 77 nap 11", said + " " + w.ToastText.Text);
                    long was = S.Changes[0].At;
                    S.Scripts.Add(new SavedScript(S, "nap", "[ENABLE]\ndefine(NAP,Player.Nap)\nNAP:\n  mov eax,#55\n  " + (S.Game.Is64 ? "ret" : "ret 4") + "\n[DISABLE]"));
                    var sn = S.Scripts[^1];
                    sn.On = true;
                    Check("a script on the other", sn.On && await Rests() == "rest 77 nap 55", said + " " + sn.Problem);
                    said = "";
                    q.StandardInput.WriteLine("many");
                    q.StandardInput.Flush();
                    await Until(() => said != "", 8000);
                    await Until(() => S.Changes[0].At != was, 5000);
                    await Task.Delay(1500);
                    Check(S.Shapes.Engine.Moves ? "the code moved" : "the code stayed", (S.Changes[0].At != was) == S.Shapes.Engine.Moves, $"{was:X} > {S.Changes[0].At:X}");
                    Check("both changes went along", await Rests() == "rest 77 nap 55" && sn.On, said + " " + w.ToastText.Text);
                    S.PutBack(S.Changes[0]);
                    sn.On = false;
                    Check("and are put back", await Rests() == "rest 9 nap 11", said);
                    Check("the game goes on", !q.HasExited);
                    return;
                }
                var math = S.Shapes.Engine.Classes().First(c => c.Name == "System.Char");
                var digit = S.Shapes.Engine.Methods(math.Id).First(x => x.Name == "IsDigit" && x.Takes.Count == 1);
                ex.Filter.Text = "System.Char";
                ex.Call(digit);
                w.AskText.Text = "65";
                w.Answer();
                Check("a function answers", await Until(() => ex.Answer != null, 8000) && ex.Answer == "false", ex.Answer);
                Check("and is made to answer something else", ex.Always(digit, "yes") == null && await Until(() => S.Changes.Count == 1, 3000), w.ToastText.Text);
                ex.Call(digit);
                w.Answer();
                Check("which it does", await Until(() => ex.Answer != null, 8000) && ex.Answer == "true", ex.Answer);
                foreach (var c in S.Changes.ToList())
                    S.PutBack(c);
                { // many functions from all over the game: none may fail, and most of what they call has a name
                    var own = S.Shapes.Engine.Classes().Where(c => !UnityView.Library(c.Module) && !c.Name.Contains('`')).ToList();
                    int tried = 0, bad = 0, called = 0, bare = 0, raw = 0, lines = 0;
                    double worst = 0;
                    string slow = "", last = "";
                    var why = new System.Collections.Generic.Dictionary<string, int>();
                    var odd = new System.Collections.Generic.Dictionary<string, int>();
                    var limit = Stopwatch.StartNew();
                    await Task.Run(() =>
                    {
                        for (int i = 0; i < 160 && limit.Elapsed.TotalSeconds < 45; i++)
                        {
                            var c = own[(int)((long)own.Count * i / 160)];
                            GameMethod m;
                            long code;
                            try
                            {
                                var ms = S.Shapes.Engine.Methods(c.Id).Where(x => !x.Abstract && !x.Generic).ToList();
                                if (ms.Count == 0)
                                    continue;
                                m = ms[i % ms.Count];
                                last = m.Owner + "." + m.Sign + " " + m.Id.ToString("X");
                                code = S.Shapes.Engine.Compile(m);
                            }
                            catch (Exception x) when (x is BadAddress or TimeoutException) { odd["compile " + last + ": " + x.Message] = 1; if (x is TimeoutException) foreach (var th in S.Game.AllThreads()) if (S.Game.RegistersOf(th.Id) is { } rs) log.WriteLine($"  thread {th.Id} {th.Name}: " + string.Join(" < ", Code.Frames(S.Game, rs, 14).Where(f => !f.Guess).Select(f => S.Label(f.R.Ip) ?? S.InFunction(f.R.Ip) ?? S.Shapes.Place(f.R.Ip) ?? f.R.Ip.ToString("X")))); continue; }
                            catch (System.ComponentModel.Win32Exception x) { log.WriteLine("  the runtime died at " + last + ": " + x.Message); break; }
                            if (code == 0)
                                continue;
                            var o = Pseudo.Of(S.Game, S.Study(code), code, S.Known(code));
                            tried++;
                            if (o.Took.TotalSeconds > worst)
                            {
                                worst = o.Took.TotalSeconds;
                                slow = m.Owner + "." + m.Name;
                            }
                            if (o.Why != null)
                            {
                                bad++;
                                why[o.Why.Split('\n')[0]] = why.GetValueOrDefault(o.Why.Split('\n')[0]) + 1;
                                log.WriteLine("  " + m.Owner + "." + m.Name + ": " + o.Why);
                                continue;
                            }
                            var t = o.ToString();
                            lines += o.Lines.Count;
                            foreach (System.Text.RegularExpressions.Match x in System.Text.RegularExpressions.Regex.Matches(t, @"\bflag_\w+|flags_\w+|insert\d+|\bunknown\b|\*0x\w+|\bdata_\w+|\b[a-z]\w*ps\("))
                            {
                                var w = System.Text.RegularExpressions.Regex.Replace(x.Value, "(0x|data_).*", "$1");
                                odd[w] = odd.GetValueOrDefault(w) + 1;
                                raw++;
                            }
                            called += System.Text.RegularExpressions.Regex.Matches(t, @"[\w>]\(").Count;
                            bare += System.Text.RegularExpressions.Regex.Matches(t, @"\bsub_\w+\(|vfunc_").Count;
                            Directory.CreateDirectory(Path.Combine(Log.Folder, "fn"));
                            File.WriteAllText(Path.Combine(Log.Folder, "fn", $"{i}.txt"), t);
                        }
                    });
                    Check("functions from all over read well", tried > 20 && bad * 20 <= tried, $"{tried} functions, {bad} failed, {lines} lines, {bare} of {called} calls unnamed, slowest {worst:0.00} s {slow}; {string.Join(", ", odd.OrderByDescending(x => x.Value).Take(12).Select(x => x.Key + " " + x.Value))}");
                }
                Check("the game goes on", !q.HasExited);
            }
            finally { S.Close(); try { q.Kill(); } catch (InvalidOperationException) { } }
        }
        static async Task Walk(MainWindow w, string dir)
        {
            var S = w.Session;
            Process g = null;
            string[] now = null;
            static ProcessStartInfo Bare(ProcessStartInfo i)
            {
                foreach (var k in i.Environment.Keys.ToList())
                    if (!k.Equals("SystemRoot", StringComparison.OrdinalIgnoreCase) && !k.Equals("windir", StringComparison.OrdinalIgnoreCase))
                        i.Environment.Remove(k);
                return i;
            } // its memory is in the pictures, and with it whatever this PC has in its environment
            void Pic(string name) => Shoot(w, name);
            void Shoot(Window w, string name)
            {
                w.UpdateLayout();
                var r = (FrameworkElement)w.Content;
                var b = new RenderTargetBitmap((int)(r.ActualWidth * 1.25), (int)(r.ActualHeight * 1.25), 120, 120, PixelFormats.Pbgra32);
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                    d.DrawRectangle(w.Background, null, new Rect(0, 0, r.ActualWidth, r.ActualHeight));
                b.Render(v);
                b.Render(r);
                var p = new PngBitmapEncoder();
                p.Frames.Add(BitmapFrame.Create(b));
                using var f = File.Create(Path.Combine(dir, name + ".png"));
                p.Save(f);
            }
            void Draw_(FrameworkElement f, string name)
            {
                var b = new RenderTargetBitmap((int)f.ActualWidth + 26, (int)f.ActualHeight + 40, 96, 96, PixelFormats.Pbgra32);
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                    d.DrawRectangle(Ui.Brush("Bg"), null, new Rect(0, 0, b.Width, b.Height));
                b.Render(v);
                b.Render(f);
                var p = new PngBitmapEncoder();
                p.Frames.Add(BitmapFrame.Create(b));
                using var o = File.Create(Path.Combine(dir, name + ".png"));
                p.Save(o);
            }
            async Task<bool> Until(Func<bool> f, int ms = 5000)
            {
                for (int i = 0; i < ms / 30 && !f(); i++)
                    await Task.Delay(30);
                return f();
            }
            async Task Do(string c)
            {
                g.StandardInput.WriteLine(c);
                g.StandardInput.Flush();
                now = (await g.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15))).Split(' ');
            }
            long H(int i) => Convert.ToInt64(now[i], 16);
            async Task Hurt(string c)
            {
                await Do(c);
                await Task.Delay(60);
            }
            string Text(string id) => string.Join(" | ", Drawn(w.Panel<PageBase>(id)).Where(t => t != ""));
            // every theme, size and settings page on the practice game: what is drawn, and that nothing is cut off
            async Task Looks()
            {
                await Task.Delay(700);
                w.Welcome.Visibility = Visibility.Collapsed;
                g = Process.Start(Bare(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Practice64.exe"), "--quiet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }));
                now = (await g.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15))).Split(' ');
                w.OpenGame(g);
                await Until(() => S.Shapes.Engine != null && S.Studying == null, 15000);
                var kept = S.Keep(H(1) + 12, Kind.Float, 4, "Health");
                w.Inspect(H(1));
                var p = Prefs.Now;
                long hurt = S.Symbols.Value("HurtEntity") ?? 0;
                void Fits(string what)
                {
                    w.UpdateLayout();
                    var bad = Screen.Check(w);
                    Check(what + " fits", bad.Count == 0, string.Join("; ", bad.Take(6)));
                }
                if (Only == "looks-f")
                { // the course: its list, and every lesson from top to bottom with all its hints
                    w.SetLayout("Learn");
                    w.Open("learn");
                    var book = w.Panel<LearnPage>("learn");
                    await Task.Delay(300);
                    Shoot(w, "f-list");
                    foreach (var l in Course.All)
                    {
                        book.Whole(l);
                        await Task.Delay(40);
                        book.Body.UpdateLayout();
                        Draw_(book.Body, $"f-{l.Part}-{l.Place:00}-{l.Id}");
                    }
                    book.Whole(Course.All.First());
                    Shoot(w, "f-lesson");
                    return;
                }
                if (Only == "looks-c")
                {
                    await Shell();
                    return;
                }
                if (Only == "looks-b")
                {
                    await Beside();
                    return;
                }
                if (Only == "looks-d")
                {
                    await Sizes();
                    return;
                }
                if (Only == "looks-e")
                {
                    await MakeWalk(w, Pic, (f, ms) => Until(f, ms), async c => { await Do(c); return now; }, Fits);
                    return;
                }
                foreach (var t in Skin.Themes)
                {
                    p.Theme = t.Name;
                    Skin.Apply();
                    w.SetLayout(t.Name is "Nord" or "Paper" ? "Dissect" : t.Name == "Solarized" ? "Script" : "Find");
                    if (w.Mode == "Dissect")
                        S.Go(hurt);
                    await Task.Delay(350);
                    Pic("theme-" + t.Name.Replace(" ", ""));
                }
                p.Theme = "Crimson";
                Skin.Apply();
                Check("every colour follows the theme", !Skin.Stuck.Any(), string.Join(" ", Skin.Stuck));
                // the setup window: first time, an older one there, this one there; and what its button does
                var (exe, link, desk, key) = (Setup.Exe, Setup.Shortcut, Setup.Desktop, Setup.Key);
                var to = Path.Combine(Path.GetFullPath(dir), "setup-" + Environment.ProcessId);
                try
                {
                    Setup.Exe = Path.Combine(to, "App", "PCEngine.exe");
                    Setup.Shortcut = Path.Combine(to, "Menu.lnk");
                    Setup.Desktop = Path.Combine(to, "Desk.lnk");
                    Setup.Key = @"Software\PCEngine-test-" + Environment.ProcessId;
                    Directory.CreateDirectory(to);
                    SetupWindow Ask()
                    {
                        var x = new SetupWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000, Top = -6000, ShowActivated = false, ShowInTaskbar = false };
                        x.Show();
                        return x;
                    }
                    var i = Ask();
                    await Task.Delay(200);
                    Shoot(i, "setup");
                    Check("setup asks for a desktop shortcut", i.Desk.IsChecked == true && (string)i.Go.Content == "Install");
                    i.Start.IsChecked = false;
                    i.Desk.IsChecked = false;
                    await i.Do();
                    Check("without one there is none", File.Exists(Setup.Exe) && File.Exists(Setup.Shortcut) && !File.Exists(Setup.Desktop) && !i.IsVisible, i.Says.Text);
                    i = Ask();
                    await Task.Delay(100);
                    Shoot(i, "setup-again");
                    Check("opened again it knows the choices", i.Desk.IsChecked == false && i.Menu.IsChecked == true && (string)i.Go.Content == "Save");
                    i.Start.IsChecked = false;
                    i.Desk.IsChecked = true;
                    await i.Do();
                    Check("and adds the shortcut", File.Exists(Setup.Desktop), i.Says.Text);
                    using (File.Open(Setup.Desktop, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        i = Ask();
                        i.Start.IsChecked = false;
                        i.Desk.IsChecked = false;
                        await i.Do();
                        await Task.Delay(100);
                        Shoot(i, "setup-failed");
                        Check("what fails is said, and it can be tried again", i.IsVisible && i.Says.IsVisible && i.Go.IsEnabled, i.Says.Text);
                        i.Close();
                    }
                }
                finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Setup.Key, false); (Setup.Exe, Setup.Shortcut, Setup.Desktop, Setup.Key) = (exe, link, desk, key); try { Directory.Delete(to, true); } catch (IOException) { } }
                foreach (var s in SettingsView.Names)
                {
                    w.OpenSettings(s);
                    await Task.Delay(120);
                    Pic("settings-" + s);
                    Fits("settings " + s);
                }
                p.Theme = "Paper";
                Skin.Apply();
                w.OpenSettings("Look");
                await Task.Delay(120);
                Pic("settings-light");
                p.Theme = "Crimson";
                Skin.Apply();
                w.CloseSettings();
                return;
                async Task Sizes()
                {
                    foreach (var (scale, code, roomy) in new[] { (1.25, 16.0, true), (.9, 10.0, false), (1.0, 12.5, false) })
                    {
                        p.Scale = scale;
                        p.CodeSize = code;
                        p.Roomy = roomy;
                        Skin.Apply();
                        foreach (var l in MainWindow.LayoutNames)
                        {
                            w.SetLayout(l);
                            if (l == "Dissect")
                                S.Go(hurt);
                            await Task.Delay(300);
                            Fits($"{l} at {scale * 100} %");
                            if (scale > 1)
                                Pic("big-" + l);
                        }
                    }
                    w.Width = 1100;
                    w.SetLayout("Find");
                    await Task.Delay(200);
                    Fits("a narrow window");
                    Pic("narrow");
                }
                async Task Shell()
                {
                    long big = hurt + 0x30;
                    w.SetLayout("Dissect");
                    S.Go(big);
                    var code = w.Panel<CodePanel>("code");
                    await Until(() => code.IsDrawn && code.Graph.Flow?.Start == big, 5000);
                    await Task.Delay(150);
                    Check("code opens as a graph", code.IsDrawn && code.Graph.Flow?.Start == big, code.Graph.Flow?.Start.ToString("X") ?? "no graph");
                    Pic("graph");
                    Fits("the graph");
                    code.Graph.Fit();
                    await Task.Delay(100);
                    Pic("graph-whole");
                    code.Draw(false);
                    CodeView.Lit = CodeView.Same("esi");
                    Check("parts of a register are one", CodeView.Lit == "RSI");
                    code.View.Scroll(14);
                    await Task.Delay(150);
                    Pic("list");
                    Fits("the list");
                    {
                        var st = S.Study(S.Game.Main.Base + 0x1000);
                        var tb = st.Tables.Where(x => st.Picks(x.start)).OrderByDescending(x => x.end - x.start).First();
                        var was = code.View.From;
                        S.Go(tb.start);
                        await Task.Delay(200);
                        Pic("switch");
                        Fits("a switch's table");
                        var said = code.View.Lines();
                        Check("a switch's table is shown as one", said.Count(l => l.Contains("goes to")) > 4 && said.Any(l => l.Contains("the table of a switch: ")), string.Join(" | ", said));
                        code.View.Mark(tb.start + 4);
                        code.View.Follow();
                        await Task.Delay(100);
                        Check("Enter goes where it leads", code.View.From == st.Goes(tb.start + 4), code.View.From.ToString("X"));
                        S.Go(tb.end);
                        await Task.Delay(100);
                        for (int k = 0; k < 6; k++)
                            code.View.Scroll(-1);
                        Check("and scrolling back stays in step", code.View.Top < tb.end && (st.TableAt(code.View.Top).size == 0 || (code.View.Top - tb.start) % 4 == 0), code.View.Top.ToString("X"));
                        S.Go(was);
                        await Task.Delay(100);
                    }
                    Check("the strip knows the code", code.Band.Kinds.Distinct().Count() > 4, string.Join(" ", code.Band.Kinds.Distinct()));
                    code.View.Peek.Now(hurt, new Rect(200, 100, 60, 18));
                    Check("a preview shows a function", code.View.Peek.Open && code.View.Peek.Said.Contains("movss"), code.View.Peek.Said);
                    w.UpdateLayout();
                    code.View.Peek.Close();
                    S.Go(big);
                    var ps = w.Panel<PseudoPanel>("pseudo").View;
                    await Until(() => ps.Code?.Start == big, 5000);
                    await Task.Delay(150);
                    int full = ps.Shown;
                    Pic("pseudo-hints");
                    ps.FoldAll(true);
                    await Task.Delay(100);
                    int less = ps.Shown;
                    Pic("folded");
                    int at0 = Enumerable.Range(0, less).First(k => { ps.Choose(k, null); return ps.Line.ToString().Contains(" lines }"); });
                    ps.Fold(at0);
                    Check("blocks fold and open", less < full / 2 && ps.Shown > less && ps.Text(true).Split('\n').Length == full, $"{full} {less} {ps.Shown}");
                    ps.FoldAll(false);
                    long inner = ps.Code.Lines[full / 2].At;
                    ps.FoldAll(true);
                    S.Go(inner);
                    await Task.Delay(100);
                    Check("a folded line is still found", ps.Line != null && ps.From < less, $"{ps.From}");
                    ps.FoldAll(false);
                    Check("all open again", ps.Shown == full);
                    w.Open("calls");
                    S.Go(big);
                    var calls = w.Panel<CallsPanel>("calls");
                    await Until(() => calls.View.Count > 2, 4000);
                    await Task.Delay(100);
                    Check("the call graph", calls.View.Middle == big && calls.Said.Contains("1 caller,"), calls.Said + " " + calls.View.Count);
                    Pic("calls");
                    Fits("the call graph");
                    w.Enlarge();
                    await Task.Delay(250);
                    Pic("calls-big");
                    w.Enlarge();
                    await Task.Delay(150);
                    long util = (S.Study(big).CallsFrom(big).SelectMany(x => S.Study(big).CallsFrom(x)).First(x => S.Study(big).Holds(x) && !S.Study(big).CallsFrom(big).Contains(x) && x != big && !S.Study(big).Imports.ContainsKey((int)(x - S.Study(big).Base))));
                    calls.Aim(util.ToString("X"));
                    await Until(() => calls.Said.Contains("reaches"), 4000);
                    Check("a way between two functions", calls.Said.Contains("in 2 calls"), calls.Said);
                    Pic("way");
                    calls.Aim("");
                    // a torn-off panel, kept away from the screen
                    w.Dock.LayoutFloatingWindowControlCreated += (o, e) => { var f = e.LayoutFloatingWindowControl; f.ShowActivated = false; f.ShowInTaskbar = false; f.Opacity = 0; f.SourceInitialized += (_, _) => f.Left = f.Top = -20000; f.Loaded += (_, _) => f.Left = f.Top = -20000; };
                    var wore = Prefs.Now.Theme;
                    foreach (var skin in new[] { "", "Paper" })
                    {
                        if (skin != "")
                        {
                            Prefs.Now.Theme = skin;
                            Skin.Apply();
                        }
                        w.TearOff("refs", 640, 360);
                        await Task.Delay(500);
                        var fw = w.Dock.FloatingWindows.FirstOrDefault();
                        Check("a panel in a window of its own " + skin, fw != null);
                        if (fw != null)
                        {
                            void Of(Visual v, string n)
                            {
                                var z = VisualTreeHelper.GetDescendantBounds(v);
                                if (z.IsEmpty)
                                    return;
                                var b = new RenderTargetBitmap((int)z.Width + 1, (int)z.Height + 1, 96, 96, PixelFormats.Pbgra32);
                                b.Render(v);
                                var g = new PngBitmapEncoder();
                                g.Frames.Add(BitmapFrame.Create(b));
                                using var o = File.Create(Path.Combine(dir, n + ".png"));
                                g.Save(o);
                            }
                            Of((Visual)VisualTreeHelper.GetChild(fw, 0), "torn-off" + skin);
                            if (PresentationSource.FromVisual(w.Panel<RefsPanel>("refs"))?.RootVisual is { } within)
                                Of(within, "torn-inside" + skin);
                            var guides = (Window)Activator.CreateInstance(typeof(AvalonDock.Controls.OverlayWindow), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, new object[] { w.Dock }, null);
                            guides.Resources.MergedDictionaries.Add(new HouseTheme().ThemeResourceDictionary);
                            guides.ShowActivated = false;
                            guides.ShowInTaskbar = false;
                            guides.Left = guides.Top = -20000;
                            guides.Width = 900;
                            guides.Height = 600;
                            guides.Show();
                            void Reveal(DependencyObject q)
                            {
                                for (int c = 0; c < VisualTreeHelper.GetChildrenCount(q); c++)
                                {
                                    var x = VisualTreeHelper.GetChild(q, c);
                                    if (x is UIElement u)
                                        u.Visibility = Visibility.Visible;
                                    Reveal(x);
                                }
                            }
                            Reveal(guides);
                            guides.UpdateLayout();
                            Reveal(guides);
                            guides.UpdateLayout();
                            await Task.Delay(150);
                            Of((Visual)VisualTreeHelper.GetChild(guides, 0), "guides" + skin);
                            guides.Close();
                        }
                        w.ResetLayout();
                        await Task.Delay(200);
                    }
                    Prefs.Now.Theme = Skin.Themes[0].Name;
                    Skin.Apply();
                    await Task.Delay(100);
                    w.Lookup(Seek.Text, "[*+0xC]");
                    var look = w.Panel<LookupPanel>("lookup");
                    await Until(() => !look.Busy && look.Rows.All.Count > 0, 5000);
                    await Task.Delay(100);
                    Check("lines found in the code", look.Rows.All.Count > 5 && look.Rows.All.All(r => r.Line.Contains("0xC")), look.Said);
                    Pic("lookup");
                    Fits("find in code");
                    look.Choose(Seek.Number, "30");
                    await Until(() => !look.Busy, 5000);
                    Check("a number found", look.Rows.All.Any(r => r.How == "constant"), look.Said);
                    w.Enlarge();
                    await Task.Delay(250);
                    Pic("lookup-big");
                    w.Enlarge();
                    await Task.Delay(150);
                    look = w.Panel<LookupPanel>("lookup");
                    look.Choose(Seek.Bytes, "4");
                    await Task.Delay(100);
                    Check("a wrong pattern is explained", look.Said.Contains("two signs"), look.Said);
                    { // two versions side by side
                        w.Open("compare");
                        await Task.Delay(150);
                        Pic("compare-empty");
                        var cmp = w.Panel<ComparePanel>("compare");
                        await cmp.With(new[] { Path.Combine(AppContext.BaseDirectory, ".."), Path.Combine(Path.GetDirectoryName(Environment.ProcessPath), "..") }.Select(d => Path.GetFullPath(Path.Combine(d, "practice", "later", "Practice64.exe"))).OrderByDescending(File.Exists).First());
                        await Task.Delay(200);
                        Check("two versions are compared", cmp.Rows.All.Count == 2 && cmp.Rows.All.Any(r => r.What == "2.25 \u2192 1.5"), cmp.Said + " / " + string.Join(" / ", cmp.Rows.All.Select(r => r.Name + " " + r.What)));
                        Check("both sides are shown", cmp.Side.Said.Contains("- mulsd") && cmp.Side.Said.Contains("+ mulsd"), cmp.Side.Said);
                        Pic("compare");
                        Fits("compare versions");
                        w.Enlarge();
                        await Task.Delay(250);
                        Pic("compare-big");
                        cmp.Side.Whole = true;
                        await Task.Delay(100);
                        Pic("compare-whole");
                        cmp.AsPseudo = true;
                        await Until(() => cmp.Side.Said.Contains("* 1.5"), 3000);
                        await Task.Delay(100);
                        Check("as pseudocode too", cmp.Side.Said.Split('\n').Count(x => x[0] is '-' or '+') == 2, cmp.Side.Said);
                        Pic("compare-pseudo");
                        cmp.AsPseudo = false;
                        w.Enlarge();
                        await Task.Delay(150);
                        var kept = Prefs.Now.Theme;
                        Prefs.Now.Theme = "Paper";
                        Skin.Apply();
                        await Task.Delay(200);
                        Pic("compare-paper");
                        var ink = cmp.Side.Tones.Distinct().ToList();
                        Check("a compared function is readable after a change of theme", ink.Count > 2 && ink.All(c => Skin.Contrast(c, Skin.Of("Bg")) > 2.4), string.Join(" ", ink));
                        Prefs.Now.Theme = kept;
                        Skin.Apply();
                        await Task.Delay(100);
                    }
                    w.Open("imports");
                    await Task.Delay(200);
                    var imp = w.Panel<ImportsPanel>("imports");
                    Check("imports listed", imp.Rows.All.Any(r => r.Name == "VirtualAlloc" && r.About == "Memory" && r.Used > 0));
                    Pic("imports");
                    Fits("imports");
                    imp.Pick(3);
                    await Task.Delay(100);
                    Check("sections listed", imp.Rows.All.Any(r => r.Name == ".text" && r.About == "Code"));
                    imp.Pick(1);
                    await Task.Delay(50);
                    Check("exports listed", imp.Rows.All.Any(r => r.Name == "HurtEntity"));
                    imp.Pick(0);
                    w.Open("functions");
                    foreach (System.Windows.Controls.MenuItem m in w.Bar.Items)
                    {
                        m.IsSubmenuOpen = true;
                        await Task.Delay(120);
                        Fits($"menu {m.Header}");
                        var l = m.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
                        Check($"menu {m.Header}", l.Count > 2 && l.All(i => i.Header is string { Length: > 2 }), string.Join(", ", l.Select(i => i.Header)));
                        if (m.Items.Count > 0 && m.Template.FindName("PART_Popup", m) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement f })
                            Draw(f, "menu-" + ((string)m.Header).Trim('_'));
                        m.IsSubmenuOpen = false;
                    }
                    Prefs.Now.RailSlim = true;
                    w.SetUpRail();
                    w.Enlarge();
                    await Task.Delay(300);
                    Pic("enlarged");
                    Check("one panel has the window", w.OnScreen().Count() == 1, string.Join(" ", w.OnScreen()));
                    w.Enlarge();
                    await Task.Delay(300);
                    Check("and the layout comes back", w.OnScreen().Count() > 3, string.Join(" ", w.OnScreen()));
                    Pic("rail");
                    Fits("names in the bar");
                    foreach (var k in MainWindow.PanelIds.ToList())
                    {
                        w.Open(k);
                        Check("opens " + k, await Until(() => w.OnScreen().Contains(k), 1500));
                    }
                    await Task.Delay(200);
                    Pic("all-panels");
                    w.ResetLayout();
                    await Task.Delay(100);
                }
                void Draw(FrameworkElement f, string name)
                {
                    var q = new RenderTargetBitmap((int)(f.ActualWidth * 1.25) + 1, (int)(f.ActualHeight * 1.25) + 1, 120, 120, PixelFormats.Pbgra32);
                    q.Render(f);
                    var c = new PngBitmapEncoder();
                    c.Frames.Add(BitmapFrame.Create(q));
                    using var o = File.Create(Path.Combine(dir, name + ".png"));
                    c.Save(o);
                }
                async Task Beside()
                {
                    w.Width = 1500;
                    w.SetLayout("Find");
                    S.Keep(H(0), Kind.Pointer, 0, "World");
                    var ammo = S.Game.ReadPtr(H(1) + 0x28) + 8;
                    S.Keep(ammo, Kind.Int32, 0, "Ammo");
                    S.Keep(H(1) + 0x40, Kind.Int32, 0, "Gold");
                    w.Open("learn");
                    var learn = w.Panel<LearnPage>("learn");
                    async Task Mission(string m) => Check("mission: " + m, await Until(() => learn.Did(m), 4000));
                    S.Keep(H(1) + 20, Kind.Float, 0, "Position X");
                    w.Open("time");
                    for (int i = 0; i < 12; i++)
                    {
                        await Hurt("h" + (i % 4 + 1));
                        if (i % 3 == 0)
                            await Hurt("f");
                        if (i % 5 == 3)
                            await Hurt("g25");
                        await Task.Delay(140);
                    }
                    Check("no mission is done by itself", !learn.Did("Find the camera") && !learn.Did("Find code without a value"));
                    await Mission("See what belongs together");
                    Pic("timeline");
                    Fits("the timeline");
                    var ranges = Screen.All<System.Windows.Controls.RadioButton>(w.Panel<TimelinePanel>("time")).ToList();
                    string Chosen() => string.Join(",", ranges.Where(r => r.IsChecked == true).Select(r => r.Content));
                    var at30 = Chosen();
                    ranges.First(r => (string)r.Content == "2 min").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    var at120 = Chosen();
                    ranges.Last().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    await Task.Delay(600);
                    var atAll = Chosen();
                    ranges[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Check("the chosen range is marked", at30 == "30 s" && at120 == "2 min" && atAll == "All" && Chosen() == "30 s", $"{at30}; {at120}; {atAll}; {Chosen()}");
                    p.Theme = "Paper";
                    Skin.Apply();
                    await Task.Delay(120);
                    Pic("timeline-light");
                    p.Theme = "Crimson";
                    Skin.Apply();
                    S.Mark(hurt);
                    w.SetLayout("Dissect");
                    S.Go(hurt);
                    await Task.Delay(250);
                    Pic("bookmark");
                    S.AddToPage("Health is a float in Player, 12 bytes in.\nHurtEntity takes it away, for enemies too.");
                    w.SetLayout("Dissect");
                    w.Open("notes");
                    w.Open("finds");
                    await Until(() => Text("finds").Contains("rand()"), 5000);
                    Pic("finds");
                    Fits("known code");
                    w.Open("notes");
                    await Task.Delay(120);
                    Pic("notes");
                    Fits("notes");
                    w.Open("names");
                    await Task.Delay(120);
                    Pic("names");
                    w.SetLayout("Find");
                    w.Open("camera");
                    Check("the camera is found", await S.FindCamera() == null);
                    await Hurt("y75");
                    await Task.Delay(300);
                    Check("and is the one that turned", await S.NextCamera(true) == null && S.Shots.Count == 2, S.Shots.Count + "");
                    await Task.Delay(250);
                    Pic("camera");
                    Fits("the camera");
                    await Mission("Find the camera");
                    await Hurt("y30");
                    w.SetLayout("Script");
                    var au = w.Panel<ScriptPanel>("script");
                    await Task.Delay(200);
                    Pic("script-begin");
                    Fits("the ways to begin a script");
                    Check("scripts to begin with have no mistakes", Starters.All.All(x => AiTools.LuaCheck(x.Text("My \\\"value\\\"")) == null), string.Join(" / ", Starters.All.Select(x => AiTools.LuaCheck(x.Text("A")))));
                    foreach (var (which, does, want) in new[] { (0, "h75", "100"), (3, "h10", "") })
                    {
                        Tree(au).OfType<System.Windows.Controls.Button>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == Starters.All[which].Name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        await Task.Delay(550);
                        au.Flip();
                        await Task.Delay(300);
                        await Hurt(does);
                        await Task.Delay(250);
                        await Hurt("h0");
                        Check("it works: " + Starters.All[which].Name, au.Status == "Running." && au.Output != "" && (want == "" || now[2] == want), au.Status + " " + au.Output + " " + now[2] + " " + au.Body);
                        au.Flip();
                        await Task.Delay(100);
                        S.Scripts.RemoveAt(S.Scripts.Count - 1);
                        S.SaveScripts();
                        await Task.Delay(100);
                    }
                    au.Add("Keep me alive", "-- Heals when health gets low, and counts how often.\nlocal times = 0\nprint(\"Watching \" .. #objects(\"Enemy\") .. \" enemies\")\n\nevery(50, function()\n  if read(\"Health\") < 40 then\n    write(\"Health\", 100)\n    times = times + 1\n    print(\"Healed\", times)\n  end\nend)\n", true);
                    await Task.Delay(600);
                    Check("Lua without mistakes", au.Status.StartsWith("No mistakes"), au.Status);
                    au.Flip();
                    await Until(() => au.Output != "");
                    await Hurt("h70");
                    await Task.Delay(200);
                    await Hurt("h0");
                    Check("a Lua script runs beside the game", au.Status == "Running." && au.Output.Contains("Watching 4") && au.Output.Contains("Healed\t1") && now[2] == "100", au.Status + " " + au.Output + now[2]);
                    Pic("lua");
                    Fits("a Lua script");
                    au.Flip();
                    await Task.Delay(100);
                    Check("and stops", au.Status.StartsWith("No mistakes") && !S.Scripts[^1].On, au.Status);
                    au.Body = "read(\"nobody\")";
                    au.Flip();
                    await Until(() => au.Status.StartsWith("Line 1"));
                    Check("its mistake is shown", au.Status.StartsWith("Line 1"), au.Status);
                    S.Scripts.RemoveAt(S.Scripts.Count - 1);
                    S.SaveScripts();
                    w.SetLayout("Find");
                    w.Open("map");
                    await Task.Delay(700);
                    var page = w.Panel<MemoryPage>("map");
                    page.Flag.IsChecked = true;
                    page.Flag.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    await Until(() => S.MemoryMark != null, 3000);
                    await Hurt("b200");
                    Check("new memory stands out", await Until(() => page.Lead.Text.Contains("mark: 20"), 8000), page.Lead.Text);
                    Check("and the strip agrees", S.Heap[^1].v > 200 << 20, S.Heap[^1].v + "");
                    Pic("memory");
                    Fits("the memory map");
                    await Hurt("b0");
                    w.Open("inspect");
                    w.Open("cheats");
                    var cp = w.Panel<CheatsPanel>("cheats");
                    await Until(() => cp.Rows.Any());
                    var spare = cp.Rows.FirstOrDefault(r => r.Title == "Gold never goes down");
                    Check("cheats for kept values", spare != null, string.Join(" / ", cp.Rows.Select(r => r.Title)));
                    var purse = S.Kept.First(k => k.Name == "Gold");
                    spare.On = true;
                    await Task.Delay(200);
                    S.Write(purse, "900");
                    await Task.Delay(200);
                    S.Write(purse, "5");
                    Check("gold can't fall", await Until(() => { purse.Tick(S.Game); return purse.Value == "900"; }), purse.Value);
                    Check("it is among the scripts while on", S.Scripts.Any(x => x.Group == "Cheats" && x.On));
                    Pic("cheats");
                    Fits("the cheats");
                    spare.On = false;
                    Check("and gone when off", S.Scripts.All(x => x.Group != "Cheats"));
                    await Task.Delay(150);
                    S.Write(purse, "5");
                    await Task.Delay(200);
                    purse.Tick(S.Game);
                    Check("gold is free again", purse.Value == "5", purse.Value);
                    w.Open("hunt");
                    Check("a code search starts", S.HuntStart() == null);
                    await Hurt("g1");
                    await Hurt("f");
                    await Task.Delay(200);
                    S.HuntAnswer(false);
                    await Hurt("h1");
                    await Task.Delay(150);
                    S.HuntAnswer(true);
                    w.Panel<PageBase>("hunt").Reset();
                    await Task.Delay(200);
                    Check("and finds the code", S.Left is > 0 and < 20 && S.LeftNow.Contains(hurt), S.Left + "");
                    Pic("ran");
                    Fits("what ran");
                    await Mission("Find code without a value");
                    S.HuntStop();
                    w.Open("learn");
                    await Task.Delay(200);
                    Pic("learn");
                    Fits("the missions");
                    Check("speed from the keyboard", w.Press("Ctrl+Alt+Up") && S.Speed == 1.5 && w.Press("Ctrl+Alt+Home") && S.Speed == 1);
                    var held = new HashSet<int>();
                    S.Down = held.Contains;
                    foreach (var c in Keymap.Codes("Ctrl+Alt+P"))
                        held.Add(c);
                    Check("the game pauses from inside the game", await Until(() => S.Frozen));
                    await Task.Delay(200);
                    Check("once for one press", S.Frozen);
                    held.Clear();
                    await Task.Delay(120);
                    foreach (var c in Keymap.Codes("Ctrl+Alt+P"))
                        held.Add(c);
                    Check("and goes on", await Until(() => !S.Frozen));
                    held.Clear();
                    w.OpenSettings("Keys");
                    w.UpdateLayout();
                    var set = (SettingsView)w.Settings.Child;
                    var chip = Tree(set).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Go to an address or name: G");
                    if (chip == null)
                        Check("the key is listed", false, string.Join(" / ", Tree(set).OfType<System.Windows.Controls.Button>().Select(System.Windows.Automation.AutomationProperties.GetName)));
                    chip.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Check("a key is caught", set.Caught(System.Windows.Input.ModifierKeys.None, System.Windows.Input.Key.F6) && Keymap.Label("go") == "F6");
                    Check("and only one", !set.Caught(System.Windows.Input.ModifierKeys.None, System.Windows.Input.Key.F7));
                    w.CloseSettings();
                    p.Keys.Clear();
                    Keymap.Tell();
                    // the missions about code, done the way their steps say
                    foreach (var x in S.Scripts)
                        x.On = false;
                    w.SetLayout("Dissect");
                    var st = S.Study(hurt);
                    var words = st.Strings.First(x => x.Text == "Wrong code");
                    long uses = st.RefsTo(st.Base + words.At)[0].from, decides = st.Function(uses).start;
                    long jump = (long)Code.Decode(S.Game, decides, 20).First(i => i.IsJccShortOrNear).IP;
                    await Hurt("c1234");
                    await Task.Delay(700);
                    Check("no mission about code is done by itself", new[] { "Open the chest", "Work out the code", "The key nobody mentions", "A number that hides", "Only you are safe" }.All(m => !learn.Did(m)));
                    var cv = w.Panel<CodePanel>("code");
                    w.Open("code");
                    S.Go(jump);
                    await Task.Delay(150);
                    cv.Always();
                    Check("a jump that always jumps", S.Changes.Any(c => c.At == jump) && S.Game.Read(jump, 1)[0] is 0xEB or 0x90);
                    var pc = w.Panel<PseudoPanel>("pseudo");
                    Check("the pseudocode follows a change", await Until(() => pc.View.Code != null && !pc.View.Text(true).Contains("Wrong code"), 3000), pc.View.Text(true));
                    Pic("always");
                    await Hurt("c1234");
                    await Mission("Open the chest");
                    S.PutBack(S.Changes.First(c => c.At == jump));
                    w.ShowChanges();
                    await Hurt("n");
                    await Hurt("c4938");
                    await Mission("Work out the code");
                    await Hurt("k75");
                    await Mission("The key nobody mentions");
                    S.Keep(H(1) + 0x54, Kind.Int32, 0, "Gems");
                    await Mission("A number that hides");
                    w.SetLayout("Find");
                    w.Open("learn");
                    await Task.Delay(300);
                    Pic("learn-code");
                    Fits("the missions about code");
                    au.Add("Only me", S.HookText(hurt).Replace("  // your code here", learn.Lines("Only you are safe")));
                    au.Flip();
                    await Until(() => S.Scripts[^1].On, 3000);
                    Check("the script of the last mission runs", S.Scripts[^1].On, au.Status);
                    await Task.Delay(700);
                    await Hurt("k72");
                    await Task.Delay(700);
                    Check("being hit isn't enough", !learn.Did("Only you are safe"));
                    await Hurt("k32");
                    await Mission("Only you are safe");
                    await Task.Delay(300);
                    Pic("learn-done");
                    au.Flip();
                    S.Scripts.RemoveAt(S.Scripts.Count - 1);
                    S.SaveScripts();
                }
            }
            IEnumerable<DependencyObject> Tree(DependencyObject d)
            {
                yield return d;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                    foreach (var x in Tree(VisualTreeHelper.GetChild(d, i)))
                        yield return x;
            }
            try
            {
                if (Only?.StartsWith("looks") == true)
                {
                    await Looks();
                    return;
                }
                if (Only != null)
                {
                    await Task.Delay(700);
                    w.Welcome.Visibility = Visibility.Collapsed;
                    if (Only.StartsWith("red|"))
                    {
                        await RedWalk(w, Only, Pic, (f, ms) => Until(f, ms));
                        return;
                    }
                    await UnityWalk(w, Only, Pic, (f, ms) => Until(f, ms));
                    return;
                }
                await Task.Delay(900);
                w.Welcome.Visibility = Visibility.Visible;
                Pic("00-welcome");
                w.Welcome.Visibility = Visibility.Collapsed;
                await Until(() => w.Start.Looked, 15000);
                await Task.Delay(300);
                Pic("01-home");
                Check("home: the programs that run are listed", w.Start.List.Items.Count + w.Start.Games.Items.Count > 0);
                {
                    // a program with a window comes up while a game is waited for: PCEngine opens that one by itself
                    var spare = Path.Combine(Path.GetTempPath(), "pcengine-spare-" + Environment.ProcessId);
                    Directory.CreateDirectory(spare);
                    File.WriteAllText(Path.Combine(spare, "agreed.txt"), "");
                    var me = new Installed { Name = "Spare", Store = "", Folder = Path.Combine(spare, "app"), Exe = Path.Combine(spare, "app", "PCEngine.exe") };
                    Directory.CreateDirectory(me.Folder);
                    foreach (var x in Setup.Packed ? new[] { Environment.ProcessPath } : Directory.GetFiles(AppContext.BaseDirectory))
                        File.Copy(x, Path.Combine(me.Folder, Path.GetFileName(x)));
                    Check("home: a game that can't start says so", new Installed { Name = "Nowhere", Exe = Path.Combine(spare, "no.exe") }.Run()?.StartsWith("Nowhere didn't start") == true);
                    using var other = Process.Start(new ProcessStartInfo(me.Exe, $"--unseen --data \"{spare}\"") { UseShellExecute = false });
                    try
                    {
                        w.Expect(me);
                        Check("home: a started game is opened when its window is there", await Until(() => S.Game?.Process?.Id == other.Id, 15000), S.Game?.Name);
                        Check("home: its cheats come first", await Until(() => S.Shapes?.Engine is NetView && w.OnScreen().Contains("cheats"), 15000), S.EngineNote);
                    }
                    finally { w.Expect(null); S.Close(); try { other.Kill(); other.WaitForExit(3000); Directory.Delete(spare, true); } catch (Exception x) when (x is InvalidOperationException or IOException) { } }
                }
                g = Process.Start(Bare(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Practice64.exe"), "--quiet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }));
                now = (await g.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15))).Split(' ');
                Check("game opens", w.OpenGame(g));
                await Task.Delay(400);
                Pic("02-find-empty");
                long player = H(1), health = player + 12, ammo = H(5);

                // find: search, keep, change, hold
                var se = w.Panel<SearchPage>("search");
                se.A.Text = "100";
                await se.Run();
                await Do("h18");
                se.A.Text = "82";
                await se.Run();
                await Task.Delay(300);
                Check("health in the results", se.Hits.Items.Cast<HitItem>().Any(h => h.Value == "82"), se.Count.Text);
                var k = S.Keep(health, Kind.Float, 4, "Health");
                var a = S.Keep(ammo, Kind.Int32, 4, "Ammo");
                a.Held = true;
                for (int i = 0; i < 12; i++)
                {
                    await Do(i % 2 == 0 ? "h4" : "h-2");
                    await Do("f");
                    await Task.Delay(110);
                }
                Check("held ammo stays", await Until(() => a.Value == "30"), a.Value);
                a.Held = false;
                k.Value = "77";
                await Task.Delay(120);
                await Do("h0");
                Check("typed value reaches the game", now[2] == "77", now[2]);
                k.Value = "abc";
                Check("nonsense isn't written", k.Value == "77", w.ToastText.Text);
                w.Toast.Visibility = Visibility.Collapsed;
                w.OpenKept(k);
                await Task.Delay(500);
                var ins = w.Panel<InspectPage>("inspect");
                Check("the player opens around its health", ins.Title.Text == "Player", ins.Title.Text);
                Check("health is selected", (ins.Slots.SelectedItem as SlotItem)?.At == health);
                var hex = w.Panel<HexPanel>("hex");
                Check("memory follows the cursor", hex.View.At == health, hex.View.At.ToString("X"));
                await Hurt("h1");
                await Task.Delay(260);
                Pic("03-find");
                Check("struct text", ins.Struct().Contains("float field_C"));
                Check("both kept values are drawn", Text("values").Contains("Health") || w.Panel<ValuesPanel>("values").IsVisible);
                Check("Find shows search, the way to a cheat, the object and values at once", new[] { "search", "make", "inspect", "values" }.All(w.OnScreen().Contains), string.Join(" ", w.OnScreen()));

                // dissect: what writes health, the code, its references
                Check("the exe is analysed", await Until(() => S.Studies.Any(x => x.Base == S.Game.Main.Base), 10000));
                w.SetLayout("Dissect");
                await Task.Delay(500);
                w.Watch(health, 4, Watch.Write);
                await Hurt("h3");
                await Hurt("h2");
                var acc = w.Panel<AccessPanel>("access");
                Check("writer found", await Until(() => acc.Found.Count > 0), w.ToastText.Text);
                long line = acc.Found[0].At;
                S.Go(line);
                await Task.Delay(300);
                var code = w.Panel<CodePanel>("code");
                Check("its code is open", code.View.From == line);
                var (start, _) = S.Study(line).Function(line);
                Check("the function is in the list", w.Panel<FunctionsPanel>("functions").Rows.All.Any(f => f.At == start));
                w.Open("refs");
                S.Go(start);
                await Task.Delay(200);
                var refs = w.Panel<RefsPanel>("refs");
                Check("its callers are listed", refs.Rows.All.Count > 0);
                Check("name taken", S.SetName(start, "Hurt") == null);
                S.SetComment(line, "health goes down here");
                S.Go(line);
                w.Inspect(player, true);
                await Task.Delay(400);
                Pic("04-dissect");
                Check("name shows in the list", w.Panel<FunctionsPanel>("functions").Rows.All.Any(f => f.Name == "Hurt"));
                long was = S.Cursor;
                S.Go(start);
                S.Back();
                Check("back returns", S.Cursor == was);
                S.Forward();
                Check("forward goes again", S.Cursor == start);
                Check("typed places", S.Find("Hurt+4", out _) == start + 4 && S.Find("nonsense!", out var why) == 0 && why != null);
                w.Open("strings");
                await Task.Delay(300);
                Check("strings listed", w.Panel<StringsPanel>("strings").Rows.All.Count > 10);
                Pic("05-strings");

                // the instruction off, edited, and hooked by a script
                S.Go(line);
                var i0 = code.View.Current;
                S.TurnOff(line, i0.Length, "test");
                w.ShowChanges();
                var before = now[2];
                await Do("h5");
                Check("turned off, health stays", now[2] == before);
                await Task.Delay(100);
                Pic("06-turned-off");
                S.PutBack(S.Changes[0]);
                w.ShowChanges();
                await Do("h5");
                Check("back on, it falls", now[2] != before);
                S.TurnOff(line, i0.Length, "test");
                w.MakeCheat(S.Changes[0], code);
                Check("a change wants a name to be a cheat", !w.Answer() && w.AskSays.Text != "", w.AskSays.Text);
                w.AskText.Text = "Unhurt";
                Check("and becomes one", w.Answer() && S.Scripts.LastOrDefault() is { Name: "Unhurt" } u && await Until(() => u.Ready) && S.Changes.Count == 1, S.Scripts.LastOrDefault()?.Problem);
                before = now[2];
                await Do("h5");
                Check("that works", now[2] == before);
                var made = S.Scripts[^1];
                w.Open("cheats");
                await Task.Delay(300);
                Pic("06b-made");
                var ch = w.Panel<CheatsPanel>("cheats");
                var mine = ch.Rows.FirstOrDefault();
                Check("it heads the list of cheats", mine is { Group: "Made by you", Title: "Unhurt", On: true }, mine?.Title);
                mine.On = false;
                Check("and goes off", await Until(() => S.Changes.Count == 0));
                ch.Check(mine);
                await Until(() => S.Changes.Count == 1);
                for (int i = 0; i < 60 && mine.Sign == null; i++)
                {
                    await Do("h1");
                    await Task.Delay(100);
                }
                Check("a check says it works, and leaves it off", mine is { Sign: "Works", Tone: "Good", On: false } && mine.SignHint.Contains("code is as it was") && S.Changes.Count == 0, $"{mine.Sign} {mine.SignHint}");
                await Task.Delay(200);
                Pic("06c-checked");
                Check("but stays, for it is the user's", ch.Rows.First().Title == "Unhurt" && S.Scripts.Contains(made));
                ch.Rows.First().On = true;
                Check("and on again", await Until(() => S.Changes.Count == 1));
                ch.Rows.First().On = false;
                await Until(() => S.Changes.Count == 0);
                S.DropCheat(made.Text.Trim());
                Check("until it is deleted", ch.Rows.All(r => r.Title != "Unhurt"));
                w.Open("code");
                before = now[2];
                await Do("h5");
                Check("and the game is itself", now[2] != before);
                code.Draw(true);
                await Task.Delay(150);
                Check("the function is drawn", code.Graph.Flow?.Start == start && code.Graph.Paper.Box.Length == code.Graph.Flow.Blocks.Count, code.Graph.Flow?.Blocks.Count + "");
                Pic("21-graph");
                var sa = S.Studies.First(x => x.Base == S.Game.Main.Base);
                S.Go(sa.Starts.Select(x => sa.Base + x).First(x => sa.Function(x).end - x is > 700 and < 1100));
                await Task.Delay(150);
                Pic("22-graph-big");
                code.Graph.Fit();
                await Task.Delay(100);
                Pic("23-graph-fit");
                S.Go(line);
                await Task.Delay(100);
                Check("the graph follows the cursor", code.Graph.Flow?.Start == start);
                code.Draw(false);
                // the same function as pseudocode: linked both ways, names and types everywhere
                S.Go(line);
                var ps = w.Panel<PseudoPanel>("pseudo");
                Check("pseudocode of the function", await Until(() => ps.View.Code?.Start == start), ps.View.Empty);
                await Task.Delay(150);
                string PsText() => ps.View.Code?.ToString() ?? "";
                Check("it calls the function by its name", PsText().Contains("Hurt("), PsText().Split('\n')[0]);
                int k0 = ps.View.From;
                Check("the line that writes health is marked", k0 > 0 && ps.View.Code.Lines[k0].ToString().Contains("="), k0 < 0 ? "" : ps.View.Code.Lines[k0].ToString());
                Pic("24-pseudo");
                ps.View.Choose(ps.View.Code.Lines.Count - 2, null);
                Check("the code follows the pseudocode", code.View.From == ps.View.Code.Lines[^2].At, $"{code.View.From:X}");
                async Task<string> Typed(string t)
                {
                    w.AskText.Text = t;
                    var ok = w.Answer();
                    await Task.Delay(250);
                    return ok ? null : w.AskSays.Text;
                }
                (int, Pseudo.Bit) Find(Func<Pseudo.Bit, bool> q)
                {
                    int i = ps.View.Code.Lines.FindIndex(l => l.T.Any(q));
                    return i < 0 ? (-1, default) : (i, ps.View.Code.Lines[i].T.First(q));
                }
                var (vl, vb) = Find(b => b.C == Pseudo.Tone.Variable && b.Id != null);
                ps.View.Choose(vl, vb);
                ps.Rename();
                Check("a bad name is refused", await Typed("two words") != null);
                Check("a variable gets a name", await Typed("who") == null && await Until(() => PsText().Contains("who")), PsText());
                (vl, vb) = Find(b => b.Id == vb.Id);
                ps.View.Choose(vl, vb);
                ps.SayType();
                Check("and a class", await Typed("Player") == null && await Until(() => PsText().Contains("Player*")), PsText().Split('\n')[0]);
                var (fl, fb) = Find(b => b.C == Pseudo.Tone.Field && b.Id != null);
                ps.View.Choose(fl, fb);
                ps.Rename();
                Check("a field gets a name", await Typed("hp") == null && await Until(() => PsText().Contains("->hp")), PsText());
                Pic("25-pseudo-named");
                S.NameFieldOf("Player", int.Parse(fb.Id.Split('>')[1]), null);
                S.SetVar(start, vb.Id, "");
                S.SetVarType(start, vb.Id, "");
                await Task.Delay(200);
                Check("names can be taken away", !PsText().Contains("who") && !PsText().Contains("->hp"), PsText());
                var ma = S.Studies.First(x => x.Base == S.Game.Main.Base);
                var longest = ma.Starts.Select(x => ma.Base + x).First(x => ma.Function(x).end - x is > 700 and < 1100);
                S.Go(longest);
                await Until(() => ps.View.Code?.Start == longest);
                await Task.Delay(150);
                Pic("26-pseudo-long");
                S.Go(line);
                await Until(() => ps.View.Code?.Start == start);
                code.Edit();
                w.AskText.Text = "gibberish";
                Check("a bad instruction is refused", !w.Answer() && w.AskSays.Text != "", w.AskSays.Text);
                w.AskText.Text = "nop";
                Check("a good one is written", w.Answer() && S.Changes.Count == 1);
                before = now[2];
                await Do("h5");
                Check("and works", now[2] == before);
                S.PutBack(S.Changes[0]);
                w.ShowChanges();
                w.SetLayout("Script");
                w.HookScript(line);
                await Task.Delay(700);
                var sp = w.Panel<ScriptPanel>("script");
                Check("the hook script has no mistakes", sp.Status.StartsWith("No mistakes"), sp.Status);
                var sc = S.Scripts[^1];
                sc.On = true;
                Check("it switches on", sc.On, sp.Status);
                before = now[2];
                await Do("h5");
                Check("the game runs through it", now[2] != before && !g.HasExited);
                await Task.Delay(300);
                Pic("07-script");
                sc.On = false;
                before = now[2];
                await Do("h5");
                Check("and off again", !sc.On && now[2] != before);

                // debug: stop, registers, callers, step, let go
                w.SetLayout("Debug");
                w.ToggleStop(start);
                var hit = Do("h1");
                Check("stops at a breakpoint", await Until(() => S.Debugger?.PausedAt != null));
                await Task.Delay(400);
                Check("registers shown", w.Panel<RegistersPanel>("registers").Rows.All.Count > 16);
                Check("compares read right", RegistersPanel.Compared(1).Contains("less (decimals)") && RegistersPanel.Compared(0x40).EndsWith("equal") && RegistersPanel.Compared(0x81).EndsWith("less") && RegistersPanel.Compared(0).EndsWith("greater"));
                Check("callers shown", w.Panel<CallersPanel>("callers").Rows.All.Count > 1);
                Check("stack shown", w.Panel<StackPanel_>("stack").Rows.All.Any(r => r.Means.StartsWith("returns to")));
                Pic("08-debug");
                long ip = S.Debugger.PausedAt.Ip;
                S.Debugger.StepOver();
                Check("steps", await Until(() => S.Debugger?.PausedAt is { } r && r.Ip != ip));
                await Task.Delay(150);
                Check("the code follows the step", code.View.From == S.Debugger.PausedAt.Ip);
                var tr = w.Panel<TracePanel>("trace");
                w.Open("trace");
                S.Debugger.Trace(100000);
                Check("trace shown", await Until(() => tr.Rows.All.Count > 3), tr.Rows.All.Count + "");
                Check("with what changed", tr.Rows.All.Any(r => r.Change.Contains("] = ")));
                await Task.Delay(200);
                Pic("08b-trace");
                S.Debugger.Run();
                Check("runs on", await Task.WhenAny(hit, Task.Delay(3000)) == hit);
                var stop = S.Debugger.Points.First(x => x.At == start && x.Kind == Watch.Run);
                S.Debugger.SetLog(stop, "hurt {edx}");
                stop.Pause = false;
                for (int i = 1; i < 6; i++)
                    await Do("h" + i);
                w.Open("stops");
                Check("lines reach the log", await Until(() => w.Panel<LogPanel>("log").Rows.Any(r => r.Text == "hurt 5")));
                S.Debugger.SetCondition(stop, "edx > 2");
                Check("its condition shows", await Until(() => Text("stops").Contains("edx > 2")), Text("stops"));
                Pic("08c-stops");
                w.Open("threads");
                Check("threads listed", await Until(() => w.Panel<ThreadsPanel>("threads").Rows.All.Count > 0));
                await Task.Delay(300);
                Pic("08d-threads");
                S.StopDebug();
                w.Redraw();
                await Do("h1");

                // the palette
                w.OpenPalette();
                w.PText.Text = "Hurt";
                await Task.Delay(100);
                Pic("09-palette");
                Check("a look at what is found", w.PPeek.Visibility == Visibility.Visible);
                w.PText.Text = "health";
                await Task.Delay(100);
                Check("texts in the palette", w.PList.Items.Cast<MainWindow.Hit>().Any(h => h.Kind == "Text"));
                Pic("09-palette-text");
                w.PText.Text = "Hurt";
                await Task.Delay(50);
                w.DoHit();
                Check("the palette goes there", S.Cursor == start && w.Palette.Visibility == Visibility.Collapsed);

                // map, paths, classes, learn
                w.SetLayout("Find");
                w.Open("map");
                await Task.Delay(1500);
                Pic("10-map");
                Check("memory drawn", w.Panel<MemoryPage>("map").Map.Cells.Count > 100);
                // a hidden number: found by its changes, read and written like any other
                w.SetLayout("Find");
                se.NewClick(null, null);
                se.RecipeRow.Children.OfType<System.Windows.Controls.Button>().First(b => (string)b.Content == "A number the game hides").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Do("h0");
                se.A.Text = now[4];
                await se.Run();
                foreach (var n in new[] { 37, 5, 90, 11 })
                {
                    await Do("g" + n);
                    se.A.Text = now[4];
                    await se.Run();
                }
                var veiled = se.Hits.Items.Cast<HitItem>().FirstOrDefault(h => h.Code?.ToString() == "xor 5A5A5A5A");
                Check("the hidden gold shows its real value", veiled != null && veiled.Value == now[4], se.Count.Text + " " + veiled?.KindName);
                se.Hits.SelectedItem = veiled;
                se.Keep();
                var vg = S.Kept[^1];
                await Task.Delay(120);
                Check("and keeps it", vg.Value == now[4] && vg.Code != null, vg.Value);
                vg.Value = "1234";
                Check("writes it scrambled", S.Game.I32(vg.At) == (1234 ^ 0x5A5A5A5A));
                Pic("19-hidden");
                S.Drop(vg);
                se.NewClick(null, null);
                se.RecipeRow.Children.OfType<System.Windows.Controls.Button>().First(b => (string)b.Content == "Several numbers of one thing").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                se.A.Text = now[3] + " 12";
                se.B.Text = "16";
                await se.Run();
                Check("ammo found with its damage at once", se.Hits.Items.Cast<HitItem>().Any(h => h.Hit.At == ammo), se.Count.Text);
                Pic("20-together");
                se.NewClick(null, null);
                long name = S.Game.Alloc(64);
                S.Game.Write(name, System.Text.Encoding.Unicode.GetBytes("Quillon"));
                se.A.Text = "Quillon";
                await se.Run();
                var word = se.Hits.Items.Cast<HitItem>().FirstOrDefault(h => h.Hit.At == name);
                Check("a word is looked for as text by itself", word?.Value == "Quillon", se.Count.Text + " " + word?.Value);
                S.Write(name, Kind.Text, "Moss", 14, out _);
                Check("and stays the kind of text it was", S.Game.Read(name, 14).SequenceEqual(System.Text.Encoding.Unicode.GetBytes("Moss\0\0\0")));
                se.NewClick(null, null);
                Check("a new search is for numbers again", se.KindBox.SelectedIndex == 0);

                // headings, shortcut keys, a table from Cheat Engine
                var vp = w.Panel<ValuesPanel>("values");
                w.Open("values");
                vp.Put(new() { k, a }, "Player");
                Check("a heading appears", vp.View.OfType<ValuesHeading>().Single().Count == 2 && vp.View.Count == S.Scripts.Count + 3);
                var held = new System.Collections.Generic.HashSet<int>();
                S.Down = held.Contains;
                vp.Bind(a, new Shortcut { Keys = { 17, 116 }, Do = Press.Add, By = "5" });
                vp.Bind(k, new Shortcut { Keys = { 97 } });
                var ammoWas = int.Parse(now[3]);
                held.Add(17);
                held.Add(116);
                await Until(() => S.Game.I32(ammo) != ammoWas);
                await Task.Delay(200);
                held.Clear();
                await Task.Delay(100);
                held.Add(97);
                await Task.Delay(120);
                held.Clear();
                await Do("h0");
                Check("Ctrl+F5 adds five, once", int.Parse(now[3]) == ammoWas + 5, now[3]);
                Check("Num1 holds", k.Held);
                k.Held = false;
                k.Keys.Clear();
                k.Keyed();
                a.Choices = new() { new[] { "7", "Seven" } };
                a.Value = "seven";
                await Until(() => a.Value == "Seven");
                await Do("h0");
                Check("a value by its name", now[3] == "7" && a.Value == "Seven", a.Value);
                a.Choices = new();
                a.Hex = true;
                await Until(() => a.Value == "0x7");
                Check("shown in hex", a.Value == "0x7", a.Value);
                a.Value = "0x1E";
                a.Hex = false;
                await Until(() => a.Value == "30");
                a.Slack = 2;
                a.Held = true;
                await Do("f");
                await Task.Delay(200);
                Check("held, but may fall", a.Held && a.Value == "29", a.Value);
                a.Slack = 1;
                await Do("f");
                Check("held, but may rise", await Until(() => a.Value == "29"));
                a.Held = false;
                a.Slack = 0;
                a.Value = "30";
                var ct = Path.Combine(Log.Folder, "test.CT");
                File.WriteAllText(ct, Export.CheatTable(S).Replace("Player", "Hero"));
                int had = S.Kept.Count;
                vp.Load(ct);
                await Task.Delay(200);
                Check("a table adds to the list", S.Kept.Count == had * 2 && S.Kept[^1].Group == "Hero" && S.Kept[^1].Keys.Count == 1, w.ToastText.Text);
                Pic("18-list");
                while (S.Kept.Count > had)
                    S.Drop(S.Kept[^1]);
                S.Scripts.RemoveAt(S.Scripts.Count - 1);
                S.SaveScripts();
                w.Toast.Visibility = Visibility.Collapsed;

                w.FindPaths(a);
                var pp = w.Panel<PathsPage>("paths");
                Check("paths listed", await Until(() => pp.List.Items.Count > 0 && (string)pp.FindB.Content == "Find paths", 20000));
                w.Open("inspect");
                Pic("11-paths");
                await Do("n");
                S.Game.Write(H(5), 4711);
                Check("what the paths show is asked for, and checked", pp.Keep("") != null && pp.Keep("4712") != null && pp.Keep("4711") == null, pp.Note.Text);
                Check("paths that no longer lead there go", pp.List.Items.Count > 0 && pp.List.Items.Cast<PathItem>().All(x => x.A.Resolve(S.Game) == H(5)), pp.Note.Text);
                var best = ((PathItem)pp.List.Items[0]).A;
                var second = H(5);
                a.MoveTo(best);
                await Do("n");
                Check("the path follows a new world", await Until(() => a.At == H(5)) && a.At != ammo && a.At != second, best.ToString());
                w.Inspect(H(1), true);
                await Until(() => ins.Slots.Items.Count > 3);
                ins.Slots.SelectedItem = ins.Slots.Items.Cast<SlotItem>().First(r => r.Slot.Offset == 0xC);
                await Task.Delay(1500);
                Check("a living object isn't called gone", ins.Gone.Visibility != Visibility.Visible, ins.GoneText.Text);
                long thrown = H(1);
                await Do("n");
                Check("an object thrown away is noticed", H(1) != thrown && await Until(() => ins.Gone.Visibility == Visibility.Visible, 6000), $"{thrown:X} {H(1):X} {ins.Title.Text}");
                Pic("11-gone");
                ins.AnewB.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check("and the new one opens at the same field", await Until(() => ins.At == H(1), 6000) && ins.Gone.Visibility != Visibility.Visible && (ins.Slots.SelectedItem as SlotItem)?.At == H(1) + 0xC, $"{ins.At:X} for {H(1):X}, {S.Shapes.Engine?.GetType().Name}");
                w.Open("learn");
                await Task.Delay(600);
                Pic("12-learn");
                var spot = S.Keep(H(1) + 0x14, Kind.Float, 0, "Position");
                var went = w.Panel<CheatsPanel>("cheats");
                w.Open("cheats");
                went.Look("Position");
                await Until(() => went.Rows.Count(r => r.Once) == 2);
                var (saved, there) = (went.Rows.First(r => r.Line == "spot(\"Position\")"), went.Rows.First(r => r.Line == "back(\"Position\")"));
                float stood = S.Game.F32(spot.At);
                saved.On = true;
                await Until(() => !saved.On);
                await Task.Delay(100);
                S.Game.Write(spot.At, 444f);
                there.On = true;
                Check("a kept place can be gone back to", await Until(() => S.Game.F32(spot.At) == stood), S.Game.F32(spot.At) + " for " + stood);
                var learn = w.Panel<LearnPage>("learn");
                var lost = new List<string>();
                foreach (var asked in Guides.All)
                {
                    learn.Ask(asked);
                    foreach (var to in asked.Steps(S).SelectMany(x => Guides.Links(x)).Distinct())
                    {
                        learn.Lead(to);
                        await Task.Delay(30);
                        if (to.StartsWith("settings"))
                            w.CloseSettings();
                        else if (to.StartsWith("cheats:") && !await Until(() => w.Panel<CheatsPanel>("cheats").Rows.Any(), 3000) || to.StartsWith("search:") && w.Panel<SearchPage>("search").Lead.Text == "")
                            lost.Add(to);
                    }
                }
                foreach (var to in learn.Links.Where(x => !x.StartsWith("web:") && x != "games"))
                {
                    learn.Lead(to);
                    await Task.Delay(30);
                    if (!w.OnScreen().Contains(to.Split(':')[0]) || to.StartsWith("search:") && w.Panel<SearchPage>("search").Lead.Text == "")
                        lost.Add(to);
                }
                Check("every link of the guides and lessons leads somewhere", lost.Count == 0, string.Join(", ", lost));
                Check("web links are safe ones", learn.Links.Where(x => x.StartsWith("web:")).All(x => x.StartsWith("web:https://")));
                var slips = Course.Slips(x => x == "games" || MainWindow.Has(x)).Concat(learn.Untested.Select(x => x + " has no check")).ToList();
                Check("the lessons are whole", slips.Count == 0, string.Join("; ", slips.Take(12)));
                S.Drop(spot);
                foreach (var x in S.Scripts.Where(x => x.Text.Contains("\"Position\"")).ToList())
                    S.DropCheat(x.Text.Trim());
                learn.Lead("cheats");
                w.OpenPalette();
                w.PText.Text = "restart";
                await Task.Delay(50);
                se.NewClick(null, null);
                w.Open("search");
                se.A.Text = "987654321987";
                await se.Run();
                var stuck = se.Lead.Inlines.OfType<System.Windows.Documents.Hyperlink>().FirstOrDefault();
                Pic("12-stuck");
                stuck?.DoClick();
                Check("and the next search starts anew", se.KindBox.IsEnabled && (string)se.Go.Content == "Search", se.Go.Content + "");
                Check("a search that finds nothing leads on", stuck != null && await Until(() => learn.IsVisible, 3000), se.Count.Text);
                se.NewClick(null, null);
                w.OpenPalette();
                w.PText.Text = "restart";
                await Task.Delay(50);
                Check("a guide is found by typing", w.PList.Items.Cast<MainWindow.Hit>().Any(h => h.Kind == "How do I"));
                w.PList.SelectedItem = w.PList.Items.Cast<MainWindow.Hit>().First(h => h.Kind == "How do I");
                w.DoHit();
                await Task.Delay(300);
                Pic("12-ask");
                w.Open("classes");
                var ex = w.Panel<ExplorePage>("classes");
                Check("C++ classes listed", await Until(() => ex.List.Items.Count > 0) && ex.List.Items.Cast<ClassInfo>().Any(c => c.Name == "Player" && c.Parent == "Entity"), ex.Lead.Text);
                w.Inspect(H(1), true);
                await Until(() => ins.Slots.Items.Count > 3);
                SlotItem At(int off, int level = 0) => ins.Slots.Items.Cast<SlotItem>().First(r => r.Slot.Offset == off && r.Block.Level == level);
                At(0xC).Name = "health";
                // structures: opened in place, named, compared
                w.SetLayout("Find");
                w.Inspect(H(1), true);
                await Task.Delay(200);
                var gun = ins.Slots.Items.Cast<SlotItem>().First(r => r.Slot.Value == "Rifle");
                int rowsBefore = ins.Slots.Items.Count;
                ins.Toggle(gun);
                Check("the gun opens in place", gun.IsOpen && ins.Slots.Items.Count > rowsBefore && At(8, 1).Value == now[3], At(8, 1).Value);
                At(8, 1).Name = "ammo";
                ins.Slots.SelectedItem = At(8, 1);
                await Do("f");
                Check("and is live", await Until(() => At(8, 1).Value == now[3]), At(8, 1).Value + " for " + now[3]);
                long young = S.Game.Alloc(0x1000);
                int shape = At(0x38).Slot.Size;
                S.Game.Write(H(1) + 0x38, BitConverter.GetBytes(young));
                Check("two empty numbers become a pointer when one is put there", shape == 4 && await Until(() => At(0x38).Slot.Target == young), shape + " " + At(0x38).Value);
                S.Game.Write(H(1) + 0x38, new byte[8]);
                S.Game.Free(young);
                rowsBefore--; // two rows became one
                var foes = Engines.For(S.Game, out _) is { } eng ? eng.Instances(eng.Classes().First(c => c.Name == "Enemy").Id, 12) : new();
                Check("enemies exist", foes.Count > 1, foes.Count + "");
                foreach (var f in foes.Take(2))
                    ins.With(f);
                await Task.Delay(300);
                Check("side by side", At(0xC).Cells.Count == 2 && At(0xC).Cells.All(c => float.TryParse(c.Text, out _)), string.Join(" ", At(0xC).Cells.Select(c => c.Text)));
                Check("this one's class stands alone", At(0).Alone && At(0).Differs, At(0).Value + ": " + string.Join(" ", At(0).Cells.Select(c => c.Text)));
                Pic("16-compare");
                ins.Toggle(gun);
                Check("and folds", !gun.IsOpen && ins.Slots.Items.Count == rowsBefore);
                w.Inspect(S.Game.ReadPtr(H(0)), true);
                await Task.Delay(200);
                Check("the world has no name", ins.Title.Text == "Memory", ins.Title.Text);
                Check("so it gets one", ins.CallIt("World") == null && ins.Title.Text == "World");
                At(8).Name = "player";
                ins.Inside(At(0x10), "Things 80");
                await Task.Delay(250);
                Check("its parts are known", At(8).Name == "player" && At(0x10).Slot.Inside && ins.Struct().Contains("Things field_10;") && ins.Struct().Contains("Player* player;"), ins.Struct().Replace("\n", " "));
                ins.Toggle(At(0x10));
                ins.Toggle(At(8));
                await Task.Delay(250);
                Pic("17-world");
                w.Open("classes");
                ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First(c => c.Name == "Player");
                Check("a named field shows on its class", await Until(() => ex.Fields.Items.OfType<ExplorePage.FieldItem>().Any(f => f.Name == "health")));
                w.UpdateLayout();
                Check("class names are drawn", Drawn(ex.List).Contains("Player"));
                ex.FindClick(null, null);
                Check("the player is found by class", await Until(() => ex.Live.Items.Cast<ExplorePage.LiveItem>().Any(x => x.At == H(1))));
                Check("a live object says how it is", await Until(() => ex.Live.Items.Cast<ExplorePage.LiveItem>().First(x => x.At == H(1)).Says.Contains("health "), 4000), ex.Live.Items.Cast<ExplorePage.LiveItem>().First().Says);
                Pic("13-classes");
                {
                    ex.Every(ex.Fields.Items.OfType<ExplorePage.FieldItem>().First(f => f.Name == "health").F, "limit", "never above", "1");
                    w.AskText.Text = "many";
                    Check("a cheat for all of them wants a number", !w.Answer() && w.AskSays.Text != "", w.AskSays.Text);
                    w.AskText.Text = "9999";
                    Check("and is there with one", w.Answer() && S.Scripts.Any(x => x.On && x.Text.StartsWith("limit(") && x.Text.EndsWith("\"health\", 9999)")), string.Join(" | ", S.Scripts.Select(x => x.Text)));
                    foreach (var x in S.Scripts.Where(x => x.Text.StartsWith("limit(")).ToList())
                    {
                        x.On = false;
                        S.Scripts.Remove(x);
                    }
                    S.SaveScripts();
                    int many = S.Kept.Count;
                    var list_ = w.Panel<ValuesPanel>("values");
                    foreach (var (typed, more) in new[] { (H(1).ToString("X") + " float", 1), (H(1).ToString("X") + " float", 1), ("nothing.here", 1) })
                    {
                        list_.Add();
                        w.AskText.Text = typed;
                        w.Answer();
                        await Task.Delay(400);
                        Check($"an address typed by hand: {typed.Split(' ')[^1]}", S.Kept.Count == many + more, $"{S.Kept.Count - many} {w.ToastText.Text}");
                    }
                    S.Drop(S.Kept[^1]);
                }

                // the layout and the notes survive
                w.SetLayout("Dissect");
                w.Open("map");
                w.SetLayout("Debug");
                w.SetLayout("Dissect");
                await Task.Delay(200);
                w.Open("map");
                Check("a layout remembers a panel added to it", w.OnScreen().Contains("map"));
                w.ResetLayout();
                await Task.Delay(200);
                w.Width = 1000;
                w.Height = 640;
                await Task.Delay(300);
                Pic("14-small");
                w.Width = 1500;
                w.Height = 900;
                Check("exports", Export.CheatTable(S).Contains("<Offset>") && Export.PMod(S).Contains("P.Ptr(P.Mod("));
                S.Close();
                w.OpenGame(g);
                var soon = S.Keep(H(1) + 16, Kind.Float, 4, "Soon");
                Check("what is kept before the code was read gets a lasting place too", await Until(() => soon.Stable, 8000), soon.Address + "");
                S.Drop(soon);
                S.Close();
                Check("remembered", w.OpenGame(g) && await Until(() => S.Kept.Select(k => k.Name).OrderBy(n => n).SequenceEqual(new[] { "Ammo", "Health" }) && S.Kept.All(k => k.At != 0)), string.Join(" ", S.Kept.Select(k => k.Name + " " + k.At.ToString("X"))));
                await Until(() => S.Shapes.Engine != null);
                Check("field names remembered", (S.Shapes.Engine as CppView)?.Said.Count == 4 && S.Own.Known().Contains("World"));
                Check("names and comments remembered", S.Named(start) == "Hurt" && S.Comment(line) != null);
                Check("scripts remembered", S.Scripts.Count == 1);
                await Do("f");
                Check("game still fine", !g.HasExited);
                g.Kill();
                Check("closing the game is noticed", await Until(() => S.Game == null), w.ToastText.Text);
                await Task.Delay(300);
                Pic("15-closed");
            }
            finally { try { if (g != null && !g.HasExited) g.Kill(); } catch (InvalidOperationException) { } }
        }
    }
}
