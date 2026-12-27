using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>A small game on Godot's own release player, in every version that build/godot holds (notes/godotget.py fetches them).</summary>
        static void GodotTest(bool x64)
        {
            var root = Path.Combine(Built, "godot");
            var only = Environment.GetEnvironmentVariable("GODOT");
            var all = !x64 || !Directory.Exists(root) ? Array.Empty<string>() : Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "Practice.exe")) && (only == null || Path.GetFileName(d) == only)).ToArray();
            if (all.Length == 0)
            {
                Check("no Godot players here to test on", true);
                return;
            }
            // the same game, run by the editor instead of an exported player: how the course's reader starts one
            var editors = Directory.Exists(Path.Combine(root, "editors")) ? all.Select(d => (d, Directory.GetFiles(Path.Combine(root, "editors", Path.GetFileName(d)) is var there && Directory.Exists(there) ? there : d, "Godot_v4*_win64.exe").FirstOrDefault())).Where(x => x.Item2 != null).ToArray() : Array.Empty<(string, string)>();
            foreach (var (dir, exe) in all.Select(d => (d, Path.Combine(d, "Practice.exe"))).Concat(editors))
            {
                File.Delete(Path.Combine(Path.GetDirectoryName(exe), "said.txt"));
                var v = Path.GetFileName(dir) + (exe.EndsWith("Practice.exe") ? "" : " from the editor");
                bool three = v[0] == '3';
                using var q = Process.Start(new ProcessStartInfo(exe, three ? "--no-window" : exe.EndsWith("Practice.exe") ? "--headless" : $"--headless --path \"{dir}\"") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                string last = "";
                var note = Path.Combine(Path.GetDirectoryName(exe), "said.txt");
                q.OutputDataReceived += (s, e) => { };
                q.BeginOutputReadLine();
                q.ErrorDataReceived += (s, e) => { };
                q.BeginErrorReadLine();
                bool Wait(Func<bool> f, int ms = 4000)
                {
                    var c = Stopwatch.StartNew();
                    while (true)
                    {
                        try
                        {
                            last = File.ReadAllText(note);
                        }
                        catch (IOException) { }
                        if (last != "" && f())
                            return true;
                        if (c.ElapsedMilliseconds > ms || q.HasExited)
                            return false;
                        Thread.Sleep(20);
                    }
                }
                try
                {
                    void Is(string what, bool ok, string more = "") => Check($"{v}: {what}", ok, more);
                    Is("it starts", Wait(() => last != "", 15000));
                    using var p = Proc.Open(q);
                    var clock = Stopwatch.StartNew();
                    var e = Engines.For(p, out var why) as GodotView;
                    Is("the engine is recognised", e != null, e != null ? $"{e.About}, {clock.Elapsed.TotalSeconds:0.0} s" : why);
                    if (e == null)
                        continue;
                    Likely(p, e, "100", "Hero.health", (n, ok, more) => Is(n, ok, more));
                    Likely(p, e, "321", "game.stats[hp]", (n, ok, more) => Is("in a dictionary: " + n, ok, more));
                    Likely(p, e, "654", "game.team[0][hp]", (n, ok, more) => Is("in one in an array: " + n, ok, more));
                    Likely(p, e, "777", "game.team[1][bag][2]", (n, ok, more) => Is("deeper still: " + n, ok, more));
                    var hero = e.Classes().First(c => c.Name == "Hero");
                    var k = e.Get(hero.Id);
                    Field F(string n) => k.Fields.FirstOrDefault(f => f.Name == n);
                    var said = string.Join(" ", k.Fields.Select(f => (f.Static ? "static " : "") + f.Type + " " + f.Name));
                    Is("a script's variables", said.StartsWith("float health int gold bool guarded ") && said.Contains("String title Vector2 place Array bag ") && said.Contains("target int hits float speed"), said);
                    Is("its classes", hero.Parent == "Node2D" && e.Classes().First(c => c.Name == "Boss").Parent == "Hero" && e.Classes().Count > 300, $"{e.Classes().Count}");
                    var roots = e.Roots();
                    Is("where to start", roots.Count == 2 && roots.Any(r => r.name == "Game"), string.Join(" ", roots.Select(r => r.name)));
                    var live = e.Instances(hero.Id, 9);
                    Is("both heroes are found", live.Count == 2, string.Join(" ", live.Select(a => $"{a:X} {e.Get(e.ClassAt(a)).Name}")));
                    long at = live.First(a => e.Get(e.ClassAt(a)).Name == "Hero"), boss = live.First(a => a != at);
                    string[] they = { e.Talk("it", at), e.Talk("it", boss) };
                    void Again() => (at, boss) = (e.Meant(they[0]), e.Meant(they[1])); // the editor's Godot moves an object's variables when its script changes
                    Is("its values", p.TryRead(at + F("health").Offset, 8, out var hb) && BitConverter.ToDouble(hb) == 100 && p.I64(at + F("gold").Offset) == 250, $"{at:X}");
                    var sh = new Shapes(p, e, new Layouts());
                    var slots = sh.Read(at, sh.SizeOf(at));
                    var seen = string.Join(" ", slots.Select(s => s.Name + "=" + s.Value)).Replace("mood=CALM", "mood=0"); /* newer ones know its name */
                    Is("the object as it is shown", seen.StartsWith("health=100 gold=250 guarded=0 mood=0 title=\"Knight\" place.x=10 place.y=20 bag=") && seen.Contains(" target=Boss hits=0 speed=2.5"), seen);
                    var game = roots.First(r => r.name == "Game").at;
                    var gk = e.Get(e.ClassAt(e.Home(game)));
                    {
                        long all_ = e.Home(game);
                        string In(string n)
                        {
                            var f = gk.Fields.First(x => x.Name == n);
                            var h = e.Holds(all_ + f.Offset, f);
                            return h == null ? "no list" : string.Join(" ", h.All(20).Select(x => x.name + "=" + (h.Part(x.at) is var y && y.Prop != 0 && y.Kind == Kind.Auto ? y.Type : sh.Said(x.at + y.Offset, y) ?? (y.Type == "bool" ? p.U8(x.at + 8) + "" : y.Kind == Kind.Pointer ? y.Type : Values.Show(y.Kind, p.Read(x.at + y.Offset, 8))))));
                        }
                        Is("what a dictionary holds", In("stats") == "hp=321 max_hp=400 coins=1234 speed=1.5 alive=1 name=\"Ann\" home=(3, 4) 7=70", In("stats"));
                        long At_(params string[] w)
                        {
                            var f = gk.Fields.First(x => x.Name == w[0]);
                            long to = all_ + f.Offset;
                            foreach (var n in w.Skip(1))
                            {
                                var h = e.Holds(to, f);
                                to = h.At(h.Find(n));
                                f = h.Part(to);
                                to += f.Offset;
                            }
                            return to;
                        }
                        long[] Near_(long a) => e.Same(a)?.OrderBy(x => x).ToArray();
                        Is("the same number of others", Near_(at + F("health").Offset) is [var bh] && bh == boss + F("health").Offset && Near_(At_("team", "0", "hp")) is [var ch] && ch == At_("team", "1", "hp") && Near_(At_("stats", "hp")) is [] && Near_(p.Main.Base) == null, $"{Near_(at + F("health").Offset)?.Length} {Near_(At_("team", "0", "hp"))?.Length} {Near_(At_("stats", "hp"))?.Length}");
                        Is("arrays", (In("team"), In("waves"), In("nothing")) == ("0=Dictionary 1=Dictionary", "0=11 1=22 2=33", "") && (three || In("marks") == "0=4 1=5 2=6"), In("team") + " | " + In("waves") + " | " + In("nothing") + (three ? "" : " | " + In("marks")));
                        e.Talk("it.waves.append(44)\nit.waves.append(55)\nit.stats[\"new\"] = 9\nit.stats.erase(\"max_hp\")", all_);
                        Is("after they grew", In("waves") == "0=11 1=22 2=33 3=44 4=55" && In("stats").StartsWith("hp=321 coins=") && In("stats").EndsWith("7=70 new=9"), In("waves") + " | " + In("stats"));
                        e.Talk("it.stats[\"max_hp\"] = 400", all_);
                        var st = gk.Fields.First(x => x.Name == "stats");
                        var inside = sh.Read(all_, sh.SizeOf(all_)).First(x => x.Name == "stats");
                        var rows = sh.Read(inside.Target, sh.SizeOf(inside.Target));
                        Is("opened like an object", inside.Value == "9 by name" && string.Join(" ", rows.Select(x => x.Name + "=" + x.Value)).StartsWith("[hp]=321 [coins]=1234 [speed]=1.5 [alive]=1 [name]=\"Ann\" [home]=(3, 4)") && p.I64(inside.Target + rows[1].Offset) == 1234, inside.Value + ": " + string.Join(" ", rows.Select(x => x.Name + "=" + x.Value)));
                    }
                    Is("from the shared object to the hero", p.I64(e.Home(game) + gk.Fields.First(f => f.Name == "score").Offset) == 7 && e.Home(p.ReadPtr(e.Home(game) + gk.Fields.First(f => f.Name == "player").Offset)) == at);
                    p.Write(at + F("gold").Offset, 999L);
                    Is("what is written is what the game sees", Wait(() => last.Split(' ')[1] == "999"), last);
                    Is("names of values", three || v.StartsWith("4.1") || e.Word(F("mood").Names, 2, 8) == "BEATEN", $"{F("mood").Type}");
                    if (!three)
                        Is("static variables", F("made") is { Static: true, At: not 0 } st && p.I64(st.At) == 2, $"{F("made")?.At:X}");
                    var ms = e.Methods(hero.Id);
                    GameMethod M(string n) => ms.First(m => m.Name == n);
                    var signs = string.Join(" ", ms.Select(m => $"{m.Result} {m.Sign}"));
                    Is("functions", three ? signs.Contains("int take_hit(int ") && signs.Contains("bool is_guarded()") && signs.Contains("String rename(String ") : signs.Contains(v.StartsWith("4.1") ? "int take_hit(int a1, float a2) void heal(float a1)" : "int take_hit(int amount, float weak) void heal(float by) bool is_guarded() String rename(String to)"), signs);
                    Is("a boss answers in its own way", e.Methods(e.Classes().First(c => c.Name == "Boss").Id).First(m => m.Name == "is_guarded").Owner == "Boss" && e.Methods(e.Classes().First(c => c.Name == "Boss").Id).First(m => m.Name == "heal").Owner == "Hero");
                    string Call(string n, params string[] a)
                    {
                        try
                        {
                            return e.Invoke(M(n), e.Meant(they[0]), a);
                        }
                        catch (Exception x) when (x is NotSupportedException or TimeoutException) { return x.Message; }
                    }
                    Is("calls it", Call("take_hit", "10", "1.5") is var r1 && r1 == "15" && Wait(() => last.StartsWith("85")), r1 + " " + last);
                    Is("a text", Call("rename", "Sir Lag") is var r2 && r2 == "\"now Sir Lag\"" && Wait(() => last.Contains("Sir Lag")), r2 + " " + last);
                    Is("nonsense is refused", Call("take_hit", "1 +", "2").Contains("couldn't read"));
                    var move = e.MethodNamed("Node2D.set_position");
                    Is("a function of the engine", move != null && e.Invoke(move, at, new[] { "Vector2(33, 5)" }) == "Done." && Wait(() => last.Split(' ')[^1].StartsWith("33")), move?.Sign + " " + last);
                    var text = e.Source(hero.Id);
                    string Bare(string s) => string.Concat(System.Text.RegularExpressions.Regex.Replace(s, "(?m)#.*$", "").Where(c => !char.IsWhiteSpace(c)));
                    var real = File.ReadAllText(Path.Combine(Built, "..", "practice", "godot" + v[0], "hero.gd"));
                    Is("the script as it was written", text != null && Bare(text) == Bare(real), text ?? e.SourceWhy);
                    int LineOf(string s, string w) => s.Split('\n').TakeWhile(l => !l.Contains(w)).Count();
                    if (text != null)
                        Is("its lines keep their numbers", LineOf(text, "func rename") == LineOf(real.Replace("\r", ""), "func rename"), $"{LineOf(text, "func rename")}");
                    if (v.Contains("packed"))
                        Console.WriteLine(text);
                    var wrong = e.Rewrite(hero.Id, text.Replace("return real", "return reel"));
                    Is("a mistake changes nothing", wrong != null && Call("take_hit", "1", "1") == "1", wrong);
                    wrong = e.Rewrite(hero.Id, text.Replace("var hits", "var extra = 1\nvar hits"));
                    Is("new variables are refused", wrong?.StartsWith("Variables") == true, wrong);
                    var hp = BitConverter.ToDouble(p.Read(at + F("health").Offset, 8));
                    wrong = e.Rewrite(hero.Id, text.Replace("health -= real", "health += real"));
                    Again();
                    var r3 = Call("take_hit", "3", "1");
                    Is("a changed script runs, and nothing is forgotten", wrong == null && r3 == "3" && BitConverter.ToDouble(p.Read(at + F("health").Offset, 8)) == hp + 3 && p.I64(at + F("gold").Offset) == 999 && (three || e.Get(hero.Id).Fields.First(f => f.Name == "made") is var made && p.I64(made.At) == 2), $"{wrong} {r3} {hp} {last}");
                    Is("the boss has it too", e.Invoke(M("take_hit"), boss, new[] { "4", "1" }) == "4" && BitConverter.ToDouble(p.Read(boss + F("health").Offset, 8)) == 104);
                    var undone = e.Rewrite(hero.Id, e.Original(hero.Id));
                    Again();
                    Is("and it is put back", undone == null && e.Original(hero.Id) == null && Call("take_hit", "3", "1") == "3" && BitConverter.ToDouble(p.Read(at + F("health").Offset, 8)) == hp);
                    string Hit() => Call("take_hit", "3", "1");
                    var fixes = new[] { ((IEngine)e).Always(M("take_hit"), "7"), Hit(), ((IEngine)e).Always(M("take_hit"), "8"), ((IEngine)e).Always(M("rename"), "Bob"), Call("rename", "x"), ((IEngine)e).Always(M("heal"), null), ((IEngine)e).Always(M("take_hit"), null, true), ((IEngine)e).Always(M("rename"), null, true), ((IEngine)e).Always(M("heal"), null, true), Hit() };
                    Is("one always answers the same", fixes[0] == null && fixes[1] == "7" && fixes[2]?.Contains("Put that back") == true && fixes[3] == null && fixes[4].Contains("Bob") && !fixes[4].Contains("now") && fixes[5] == null, string.Join(" | ", fixes));
                    Is("until it is put back", fixes[6] == null && fixes[7] == null && fixes[8] == null && fixes[9] == "3" && e.Source(hero.Id) == text, string.Join(" | ", fixes));
                    Again();
                    Is("lines of its own language", e.Talk("tree.root.get_node(\"Game\").score * 6", 0) == "42" && e.Talk("it.gold", at) == "999" && e.Talk("var x = 2\nit.gold = 500 * x", at) == "Done." && p.I64(at + F("gold").Offset) == 1000);
                    string bad;
                    try
                    {
                        bad = e.Talk("var a = 1\nit.gold = nothing_here", at);
                    }
                    catch (FormatException x) { bad = x.Message; }
                    Is("a wrong line says so", bad.Contains("couldn't") || bad.StartsWith("Line 2: "), bad);
                    var me = e.Talk("it", at);
                    Is("an object it answers can be opened", e.Meant(me) == at && e.Meant("7") == 0, me);
                    Is("nothing went wrong in the game", !q.HasExited);
                    p.Dispose();
                    Is("the game goes on afterwards", !q.WaitForExit(300));
                }
                finally { try { q.Kill(); } catch (InvalidOperationException) { } }
            }
        }
    }
}
