using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>The same JavaScript practice game in Electron and NW.js, old and new.</summary>
        static void JsTest(bool x64)
        {
            var root = Path.GetFullPath(Path.Combine(Built, "js"));
            if (!Directory.Exists(root))
            {
                Check("JavaScript practice games are there", false, root);
                return;
            }
            var only = Environment.GetEnvironmentVariable("JS");
            foreach (var dir in Directory.GetDirectories(root).Where(d => Path.GetFileName(d) is var n && (n.StartsWith("electron-") || n.StartsWith("nw-")) && n.EndsWith(x64 ? "-64" : "-32")))
            {
                var name = Path.GetFileName(dir);
                if (only != null && !name.Contains(only))
                    continue;
                void Is(string what, bool ok, string more = "") => Check($"{name}: {what}", ok, more);
                var state = Path.Combine(root, "state-" + name + "-" + Environment.ProcessId + ".txt");
                var data = Path.Combine(root, "data-" + name + "-" + Environment.ProcessId);
                var start = new ProcessStartInfo(Path.Combine(dir, name.StartsWith("nw") ? "nw.exe" : "electron.exe"), $"--user-data-dir=\"{data}\"") { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true };
                start.Environment["PCE_STATE"] = state;
                using var q = Process.Start(start);
                string Now()
                {
                    try
                    {
                        return File.ReadAllText(state);
                    }
                    catch (IOException) { return ""; }
                }
                bool Wait(Func<bool> f, int ms = 4000)
                {
                    var c = Stopwatch.StartNew();
                    while (!f())
                    {
                        if (c.ElapsedMilliseconds > ms || q.HasExited)
                            return false;
                        Thread.Sleep(10);
                    }
                    return true;
                }
                try
                {
                    Is("it starts", Wait(() => Now().EndsWith(" 12"), 20000), Now());
                    var p = Proc.Open(q);
                    using var gone = p;
                    Is("it is noticed", JsLink.Is(p));
                    var clock = Stopwatch.StartNew();
                    JsLink l;
                    try
                    {
                        l = JsLink.For(p);
                    }
                    catch (Exception x0) when (x0 is not OutOfMemoryException) { Is("the page answers", false, x0.ToString()); continue; }
                    Is("the page answers", true, $"{l.Title} {clock.Elapsed.TotalSeconds:0.00} s");
                    string Eval(string js) => l.Send("Runtime.evaluate", new
                    {
                        expression = js,
                        returnByValue = true
                    }).ToString();
                    Is("JavaScript runs there", Eval("Game.player.name + secret.gems").Contains("Knight5"), Eval("Game.player.name"));
                    clock.Restart();
                    for (int i = 0; i < 200; i++)
                        Eval("1");
                    Is("quickly", clock.ElapsedMilliseconds < 3000, $"{clock.ElapsedMilliseconds / 200.0:0.00} ms each");
                    l.Dispose();
                    Thread.Sleep(500);
                    l = JsLink.For(p);
                    Is("and a second time", Eval("1+1").Contains("2"), l.Title);
                    l.Dispose();
                    Thread.Sleep(500);
                    clock.Restart();
                    var e = JsView.For(p);
                    IEngine en = e;
                    var cs = e.Classes();
                    var took = clock.Elapsed.TotalSeconds;
                    var names = cs.Where(c => c.Module == "game").Select(c => c.Name).ToHashSet();
                    Is("classes", names.IsSupersetOf(new[] { "Player", "Boss", "Game", "Game.player", "secret", "Enemy", "Shop" }) && !names.Contains("Map") && cs.First(c => c.Name == "Boss").Parent == "Player" && cs.Any(c => c.Name == "game.js" && c.Module == "script"), $"{cs.Count} in {took:0.00} s: " + string.Join(" ", cs.Select(c => c.Name)));
                    ClassInfo K(string n) => cs.First(c => c.Name == n);
                    var two = e.Instances(K("Player").Id, 9);
                    Is("objects of a class", two.Count == 2 && e.Instances(K("Boss").Id, 9).Count == 1 && e.Instances(K("Enemy").Id, 9).Count == 2, two.Count + "");
                    long hero = two.First(a => en.NameAt(a) == "Player");
                    var sh = new Shapes(p, e, new Layouts());
                    string Seen(long a) => string.Join(" ", sh.Read(a, sh.SizeOf(a)).Select(x => x.Name + "=" + x.Value));
                    var seen = Seen(hero);
                    Is("the object as it is shown", seen.StartsWith("name=\"Knight\" health=100.5 gold=250 hits=0 guarded=false alive=true place=") && seen.Contains(" bag=Game.player.bag target=Boss") && seen.EndsWith("level=1") && sh.ObjectName(hero) == "Player", seen);
                    Field F(string n) => e.Get(e.ClassAt(hero)).Fields.First(f => f.Name == n);
                    p.Write(hero + F("gold").Offset, 999.0);
                    Is("what is written is what the game sees", Wait(() => Now().StartsWith("100.5 999 ")), Now());
                    p.Write(hero + F("guarded").Offset, (byte)1);
                    Is("yes too", Wait(() => Now().Contains(" true ")), Now());
                    p.Write(hero + F("guarded").Offset, (byte)0);
                    e.Talk("Game.player.health = 77.25", 0);
                    Is("what the game changes is seen", Wait(() => p.F64(hero + F("health").Offset) == 77.25), p.F64(hero + F("health").Offset) + "");
                    e.Talk("Game.player.health = 100.5", 0);
                    p.WritePtr(hero + F("target").Offset, 0);
                    Is("a link can be cut", Wait(() => e.Talk("Game.player.target === null", 0) == "true"));
                    e.Talk("Game.player.target = Game.boss", 0);
                    long bag = p.ReadPtr(hero + F("bag").Offset);
                    Is("a list", Seen(bag) == "[0]=\"sword\" [1]=\"potion\"", Seen(bag));
                    Is("a map", Seen(e.Meant(e.Talk("Game.seen", 0))) == "[\"cave\"]=3", e.Talk("Game.seen", 0) + " > " + Seen(e.Meant(e.Talk("Game.seen", 0))));
                    Is("where to start", e.Roots().Any(r => r.name == "Game") && e.Roots().Any(r => r.name == "secret"), string.Join(" ", e.Roots().Select(r => r.name)));
                    GameMethod M(string c, string n) => e.Methods(K(c).Id).First(x => x.Name == n);
                    Is("functions", M("Player", "takeHit").Sign == "takeHit(amount, weak)" && M("Boss", "takeHit").Owner == "Player" && M("Player", "count").Static && M("Enemy", "hurt").Written);
                    Is("a text needs no quotes in a call, and values can be left out", e.Invoke(M("Player", "rename"), hero, new[] { "stores.wood" }).Contains("stores.wood") && e.Invoke(M("Player", "rename"), hero, new[] { "Zed" }).Contains("Zed") && !IEngine.Bare("true") && !IEngine.Bare("a b"), e.Invoke(M("Player", "rename"), hero, new[] { "'Knight'" }));
                    Is("called", e.Invoke(M("Player", "takeHit"), hero, new[] { "10", "1.5" }) == "15" && e.Invoke(M("Player", "count"), 0, Array.Empty<string>()) == "2" && Wait(() => Now().StartsWith("85.5 999 1 ")), Now());
                    Is("a way by names leads to a value and back", e.Way(hero + F("gold").Offset) == "Game.player.gold" && Wait(() => e.Reach("Game.player.gold") == hero + F("gold").Offset) && e.Reach("alert(1)") == 0 && e.Way(e.Meant(e.Talk("Game.player.bag", 0)) + 16) is "Game.player.bag[1]", e.Way(hero + F("gold").Offset) + " " + e.Way(e.Meant(e.Talk("Game.player.bag", 0)) + 16));
                    Is("another name for the same object", e.Talk("$other = Game.player", 0) != "" && e.Variable("$other") == hero && e.Variable("noSuchName") == 0 && e.Variable("1+1") == 0);
                    Is("the console", e.Talk("it.gold", hero) == "999" && e.Talk("let q1 = 5; q1 + 1", hero) == "6" && e.Meant(e.Talk("it", hero)) == hero && e.Talk("it.nothing", hero) == "Done.", e.Talk("it", hero));
                    string Fail(Action a)
                    {
                        try
                        {
                            a();
                            return "nothing";
                        }
                        catch (FormatException x) { return x.Message; }
                    }
                    Is("a mistake is told", Fail(() => e.Talk("it.x.y", hero)).StartsWith("Line 1: TypeError") && Fail(() => e.Talk("1 +", hero)).Contains("SyntaxError"), Fail(() => e.Talk("1 +", hero)));
                    var text = e.Source(K("Player").Id);
                    Is("the script", text == File.ReadAllText(Path.Combine(name.StartsWith("nw") ? dir : Path.Combine(dir, "resources", "app"), "game.js")).Replace("\r", ""), text?.Length + " " + e.SourceWhy);
                    Is("a line of it", text != null && text.Split('\n')[e.LineOf(M("Player", "rename")) - 1].Contains("rename(to)"), e.LineOf(M("Player", "rename")) + "");
                    Is("one from a bundle", e.Source(K("Shop").Id)?.Contains("function Shop") == true);
                    var why = e.Rewrite(K("Player").Id, text.Replace("return real;", "return real +;"));
                    Is("a mistake changes nothing", why?.StartsWith("Line 20: ") == true, why);
                    why = e.Rewrite(K("Player").Id, text.Replace("this.health -= real;", "this.health += real;\n\t\tsecret.gems += 10;"));
                    var hit = why == null ? e.Invoke(M("Player", "takeHit"), hero, new[] { "10", "1.5" }) : "";
                    Is("a function is changed", why == null && hit == "15" && Wait(() => Now().StartsWith("100.5 999 2 false Knight 10 17")), $"{why} {hit} {Now()}");
                    Is("lines still fit", why == null && e.Source(K("Player").Id).Split('\n')[e.LineOf(M("Player", "rename")) - 1].Contains("rename(to)"), e.LineOf(M("Player", "rename")) + "");
                    if (why == null)
                    {
                        why = e.Rewrite(K("Player").Id, e.Original(K("Player").Id));
                        e.Invoke(M("Player", "takeHit"), hero, new[] { "10", "1.5" });
                        Is("and put back", why == null && e.Original(K("Player").Id) == null && Wait(() => Now().StartsWith("85.5 999 3 ")), why + " " + Now());
                    }
                    {
                        string had = e.Talk("secret.gems", 0), now = e.Source(K("Player").Id);
                        why = e.Rewrite(K("Player").Id, now.Replace("return n * 2;", "return n * 3;"));
                        var three = e.Talk("reward.toString().includes('n * 3')", 0);
                        var back = e.Rewrite(K("Player").Id, now);
                        Is("putting a new function in runs nothing of the old one", why == null && back == null && three == "true" && e.Talk("secret.gems", 0) == had && e.Talk("reward(4)", 0) == "8", $"{why} {back} {three} {had} > {e.Talk("secret.gems", 0)}");
                        e.Talk("secret.gems -= 1000", 0);
                    }
                    {
                        var th = M("Player", "takeHit");
                        string Hit() => e.Invoke(M("Player", "takeHit"), hero, new[] { "0", "1" });
                        var fresh = e.Source(K("Player").Id);
                        var fixes = new[] { ((IEngine)e).Always(th, "7"), Hit(), ((IEngine)e).Always(th, "8"), ((IEngine)e).Always(th, null, true), Hit(), ((IEngine)e).Always(th, "Bob"), Hit(), ((IEngine)e).Always(th, null, true) };
                        Is("one always answers the same", fixes[0] == null && fixes[1] == "7" && fixes[2]?.Contains("Put that back") == true && fixes[3] == null && fixes[4] != "7" && fixes[5] == null && fixes[6].Contains("Bob") && fixes[7] == null && e.Source(K("Player").Id) == fresh, string.Join(" | ", fixes));
                    }
                    text = e.Source(K("Player").Id);
                    why = e.Rewrite(K("Player").Id, text.Replace("return n * 2;", "return n * secret.gems;"));
                    var gems = e.Talk("secret.gems", 0);
                    Is("changing a function doesn't run it", why == null && (int.Parse(gems) < 100 || name.StartsWith("nw-0.123")) && e.Talk("reward(2)", 0) == (int.Parse(gems) + 1000) * 2 + "", $"{why} {gems} {e.Talk("secret.gems", 0)} {e.Talk("reward(2)", 0)} {e.Talk("reward.toString().includes(\"n * secret\")", 0)} {e.Talk("reward(2)", 0)}");
                    e.Rewrite(K("Player").Id, text);
                    e.Talk("secret.gems = " + gems, 0);
                    var purse = K("purse");
                    var squeezed = e.Source(purse.Id);
                    int By(string part) => Array.FindIndex((e.Source(purse.Id) ?? "").Split('\n'), x => x.Contains(part)) + 1;
                    Is("a squeezed script is laid out", squeezed != null && squeezed.Contains("\n\tadd(n) {\n\t\tif (n > 0) {\n"), squeezed + e.SourceWhy);
                    Is("its functions are found there", e.LineOf(M("Purse", "spend")) == By("spend(n) {") && By("spend(n) {") > 5, e.LineOf(M("Purse", "spend")) + " " + By("spend(n) {"));
                    why = e.Rewrite(purse.Id, squeezed.Replace("return n > 9", "return n >+ > 9"));
                    Is("a mistake there is at its line", why?.StartsWith($"Line {By("return n > 9")}: ") == true, why);
                    why = e.Rewrite(purse.Id, squeezed.Replace("\t\t\tthis.coins += n;\n", "\t\t\tthis.coins += n;\n\t\t\tthis.coins += 1000;\n"));
                    e.Talk("purse.add(5)", 0);
                    Is("and changed", why == null && e.Talk("purse.coins", 0) == "1012", why + " " + e.Talk("purse.coins", 0));
                    Is("the rest stays as it was", why == null && e.Talk("purse.spend.toString()", 0).Contains("spend(n){return this.coins>=n?(this.coins-=n,!0):!1}") && e.LineOf(M("Purse", "spend")) == By("spend(n) {"), e.Talk("purse.spend.toString()", 0) + " " + e.LineOf(M("Purse", "spend")));
                    why = e.Rewrite(purse.Id, e.Source(purse.Id).Replace("this.coins -= n", "this.coins -= 0"));
                    e.Talk("purse.spend(5)", 0);
                    Is("a second change", why == null && e.Talk("purse.coins", 0) == "1012", why + " " + e.Talk("purse.coins", 0));
                    why = e.Rewrite(purse.Id, e.Original(purse.Id));
                    e.Talk("purse.add(5); purse.spend(1010)", 0);
                    Is("all put back", why == null && e.Original(purse.Id) == null && e.Source(purse.Id) == squeezed && e.Talk("purse.coins", 0) == "7" && e.Talk("purse.add.toString()", 0).Contains("add(n){if(n>0){this.coins+=n;this.log"), why + " " + e.Talk("purse.coins", 0) + " " + e.Talk("purse.add.toString()", 0));
                    e.Talk("var many = []; for (let i = 0; i < 40000; i++) { let x = new Player('n' + i); x.place = { x: i }; many.push(x); } 1", 0);
                    clock.Restart();
                    int found = e.Instances(K("Player").Id, 100000).Count;
                    Is("a game full of objects", found == 40002 && clock.Elapsed.TotalSeconds < 5, $"{found} in {clock.Elapsed.TotalSeconds:0.00} s");
                    clock.Restart();
                    for (int i = 0; i < 100; i++)
                        sh.Read(hero, sh.SizeOf(hero));
                    Is("looking is cheap", clock.ElapsedMilliseconds < 500, $"{clock.ElapsedMilliseconds / 100.0:0.00} ms");
                    p.Dispose();
                    Thread.Sleep(400);
                    var was = Now();
                    Is("the game goes on", !q.HasExited, was);
                }
                finally { foreach (var x in Process.GetProcessesByName(q.ProcessName)) using (x) try { if (x.MainModule?.FileName == start.FileName && x.StartTime >= q.StartTime.AddSeconds(-1)) x.Kill(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { } Thread.Sleep(200); try { File.Delete(state); Directory.Delete(data, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
            }
        }
    }
}
