using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>The same Lua practice game on every Lua there is: built into an exe without names, and in LÖVE.</summary>
        static void LuaTest(bool x64)
        {
            var root = Path.GetFullPath(Path.Combine(Built, "lua"));
            if (!Directory.Exists(root))
            {
                Check("Lua practice games are there", false, root);
                return;
            }
            var b = x64 ? "64" : "32";
            var only = Environment.GetEnvironmentVariable("LUA");
            foreach (var (name, exe, args) in Directory.GetFiles(root, $"Luasrc-*-{b}.exe").Select(f => (Path.GetFileName(f)[7..10], f, "")).Append(("jit", Path.Combine(root, "love" + b, "lovec.exe"), "game")))
            {
                if (only != null && only != name)
                    continue;
                void Is(string what, bool ok, string more = "") => Check($"{name}: {what}", ok, more);
                using var q = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = args == "" ? root : Path.GetDirectoryName(exe), RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                string last = "";
                q.OutputDataReceived += (s, e) => { if (e.Data != null) last = e.Data; };
                q.BeginOutputReadLine();
                q.ErrorDataReceived += (s, e) => { };
                q.BeginErrorReadLine();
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
                    Is("it starts", Wait(() => last.EndsWith(" 5"), 10000), last);
                    var p = Proc.Open(q);
                    using var gone = p;
                    var clock = Stopwatch.StartNew();
                    Is("Lua is noticed", LuaMemory.Likely(p));
                    var m = LuaMemory.For(p);
                    Is("Lua is found", m != null && (name == "jit" ? m.Shape.Jit != 0 : m.Shape.Name == "Lua " + name), $"{m?.Shape.Name} {m?.Shape.Jit}, {clock.Elapsed.TotalSeconds:0.00} s");
                    if (m == null)
                        continue;
                    {
                        var view = LuaView.For(p);
                        view.Classes();
                        long hp = view.Cell(LuaView.Parts("G.player.health")), item = view.Cell(LuaView.Parts("G.player.bag[2]"));
                        Is("a way by names leads to a value", hp != 0 && view.Way(hp) is "G.player.health" or "player.health", $"{hp:X} {view.Way(hp)}");
                        Is("into a list as well", item != 0 && view.Cell(LuaView.Parts("G.player.bag[99]")) == 0 && view.Cell(LuaView.Parts("G.nobody.health")) == 0, $"{item:X} {view.Way(item)}");
                    }
                    LuaValue At(params string[] path)
                    {
                        var v = new LuaValue { Kind = LuaKind.Table, To = m.Globals };
                        foreach (var n in path)
                            v = m.Field(m.Read(v.To), n);
                        return v;
                    }
                    var hero = m.Read(At("G", "player").To);
                    Is("numbers", m.Field(hero, "health").Number == 100.5 && m.Field(hero, "gold").Number == 250 && !m.Short, $"{m.Globals:X} " + string.Join(" ", m.Entries(m.Read(m.Globals)).Take(40).Select(x => m.Text(x.Key.To) + "=" + x.Value.Kind)));
                    Is("texts and answers", m.Text(m.Field(hero, "name").To) == "Knight" && !m.Field(hero, "guarded").Yes && m.Field(hero, "alive").Yes);
                    Is("lists", string.Join(" ", m.List(m.Read(m.Field(hero, "bag").To)).Select(e => e.number + m.Text(e.value.To))) == "1sword 2potion");
                    Is("a long table", m.Entries(m.Read(At("G", "words").To)).Count() == 300);
                    Is("the registry", m.Registry != 0);
                    Is("a class by its metatable", hero.Meta == At("Player").To);
                    var hit = m.Read(At("Player", "takeHit").To, LuaKind.Function);
                    Is("a function", hit is { Script: true, First: 13 } && hit.Source.TrimStart('@').EndsWith("hero.lua") && string.Join(" ", hit.Takes) == "self amount weak", $"{hit?.Source} {hit?.First}-{hit?.Last} {(hit == null ? "" : string.Join(" ", hit.Takes))}");
                    var gems = hit?.Shared.FirstOrDefault(s => s.name == "hidden").value ?? default;
                    Is("what it shares", gems.Kind == LuaKind.Table && m.Field(m.Read(gems.To), "gems").Number == 5, hit == null ? "" : string.Join(" ", hit.Shared.Select(s => s.name)));
                    var pr = At("print");
                    Is("one of the program's", m.Read(pr.To, pr.Kind) is { Script: false } nf && (nf.Native == -1 || p.IsCode(nf.Native)));
                    foreach (var g in m.Entries(hero))
                        if (m.Text(g.Key.To) == "gold")
                        {
                            if (g.Value.Whole)
                                p.Write(hero.Nodes + g.At, 999L);
                            else
                                p.Write(hero.Nodes + g.At, 999.0);
                        }
                    Is("what is written is what the game sees", Wait(() => last.StartsWith("100.5 999")), last);
                    var natives = m.Entries(m.Read(m.Globals)).Select(e => e.Value).Concat(m.Entries(m.Read(At("love", "timer").To)).Concat(m.Entries(m.Read(At("love", "event").To))).Concat(m.Entries(m.Read(At("math").To))).Select(e => e.Value)).Where(v => v.Kind == LuaKind.Function && m.Read(v.To, v.Kind) is { Native: > 0 }).Select(v => v.To);
                    LuaRun r;
                    try
                    {
                        r = new LuaRun(m, natives);
                    }
                    catch (Exception x) { Is("Lua can be run", false, x.ToString()); continue; }
                    string Try(string l, LuaValue it = default, LuaValue fn = default)
                    {
                        try
                        {
                            return r.Run(l, it, fn);
                        }
                        catch (Exception x) when (x is FormatException or TimeoutException) { return x.Message; }
                    }
                    Is("Lua runs in the game", Try("return 6*7") == "42", Try("return 6*7"));
                    var sees = Try("return G.player.name, #G.player.bag");
                    Is("and sees its things", sees == "Knight\t2", sees);
                    Is("an object can be given", Try("local it,fn=... return fn(it,10,1.5), it.health", At("G", "player"), At("Player", "takeHit")) is "15\t85.5", Try("local it=... return it.health", At("G", "player")));
                    Is("which the game sees", Wait(() => last.StartsWith("85.5 999 1")), last);
                    Is("a mistake is told", Try("return 1 +").StartsWith("Line 1:"), Try("return 1 +"));
                    Is("so is an error", Try("local x\nreturn x.y").StartsWith("Line 2:"), Try("local x\nreturn x.y"));
                    Is("a long answer", Try("return string.rep('abc', 3000)").Length == 9000);
                    var c2 = Stopwatch.StartNew();
                    int good = 0;
                    for (int i = 0; i < 300; i++)
                        if (Try($"local t = {{}} for i = 1, 200 do t[i] = {{i, tostring(i)}} end collectgarbage() return #t + {i}") == (200 + i).ToString())
                            good++;
                    Is("hundreds of times over, with its memory cleaned each time", good == 300, $"{good}, {c2.ElapsedMilliseconds / 300.0:0.0} ms each");
                    Try("G.player.name = 'Sir Lag'");
                    Is("the game goes on", Wait(() => last.Contains("Sir Lag")) && !q.HasExited, last);
                    Try("G.player.name = 'Knight' G.player.health = 100.5 G.player.hits = 0");
                    clock.Restart();
                    var e = LuaView.For(p);
                    var took = clock.Elapsed.TotalSeconds;
                    var cs = e.Classes();
                    var names = cs.Where(c => c.Module == "game").Select(c => c.Name).ToHashSet();
                    Is("classes", names.IsSupersetOf(new[] { "Player", "Boss", "G", "G.player", "hero.lua", "game.lua" }) && cs.First(c => c.Name == "Boss").Parent == "Player" && !names.Contains("string"), $"{cs.Count} in {took:0.00} s: " + string.Join(" ", names));
                    ClassInfo K(string n) => cs.First(c => c.Name == n);
                    long hg = e.Home(At("G", "player").To);
                    var sh = new Shapes(p, e, new Layouts());
                    var seen = string.Join(" ", sh.Read(hg, sh.SizeOf(hg)).Select(x => x.Name + "=" + x.Value).OrderBy(x => x, StringComparer.Ordinal));
                    Is("the object as it is shown", sh.ObjectName(hg) == "Player" && seen.Contains("alive=true") && seen.Contains("gold=999") && seen.Contains("guarded=false") && seen.Contains("health=100.5") && seen.Contains("name=\"Knight\"") && seen.Contains("target=Boss") && !seen.Contains(" ="), seen);
                    var bag = e.Home(m.Field(m.Read(At("G", "player").To), "bag").To);
                    Is("and its list", string.Join(" ", e.Get(e.ClassAt(bag)).Fields.Where(f => f.Name[0] == '[').Select(f => f.Name)) == "[1] [2]");
                    // where a table begins must be seen whatever its first slot holds, and what that is, chance decides
                    var lost = new[] { At("G", "words"), At("G", "player") }.Select(v => m.Read(v.To)).SelectMany(t => { e.Home(t.At); return m.Entries(t).Where(x => x.Value.Kind == LuaKind.Number).Select(x => (t, at: t.Nodes + x.At)); }).Where(x => Owners.Before(e, p, x.at, null).o != x.t.Nodes).ToList();
                    Is("every number knows its table", lost.Count == 0, $"{lost.Count} don't, as {lost.FirstOrDefault().at:X}");
                    Is("objects of a class", e.Instances(K("Player").Id, 9).Count == 2 && e.Instances(K("Boss").Id, 9).Count == 1);
                    var shared = e.Get(K("hero.lua").Id).Fields;
                    Is("a script's own variables", shared.Any(f => f.Name == "made" && f.At != 0) && shared.Any(f => f.Name == "hidden"), string.Join(" ", shared.Select(f => f.Name)));
                    var yes = e.Get(e.ClassAt(hg)).Fields.First(f => f.Name == "guarded");
                    int ys = Values.Size(yes.Kind, p.PtrSize);
                    p.Write(hg + yes.Offset, Values.Parse(yes.Kind, sh.Typed(yes.Names, "true", ys), p.PtrSize));
                    Is("yes can be typed", Wait(() => last.Contains(" true ")), last);
                    Try("G.player.guarded = false");
                    GameMethod F(string c, string n) => e.Methods(K(c).Id).First(x => x.Name == n);
                    Is("functions", F("Player", "takeHit").Sign == "takeHit(amount, weak)" && F("Boss", "takeHit").Owner == "Player" && F("game.lua", "update").Written);
                    Is("a text needs no quotes in a call, and values can be left out", e.Invoke(F("Player", "rename"), hg, new[] { "stores.wood" }).Contains("stores.wood") && e.Invoke(F("Player", "rename"), hg, new[] { "Zed" }).Contains("Zed") && !IEngine.Bare("true") && !IEngine.Bare("a b"), e.Invoke(F("Player", "rename"), hg, new[] { "'Knight'" }));
                    Is("called", e.Invoke(F("Player", "takeHit"), hg, new[] { "10", "1" }) == "10" && e.Invoke(F("Player", "count"), 0, Array.Empty<string>()) == "2");
                    Is("the console", e.Talk("it.gold", hg) is "999" or "999.0" && e.Talk("it.gold = 5", hg) == "Done." && e.Meant(e.Talk("G.player", 0)) == hg, e.Talk("it.gold", hg) + " " + e.Talk("G.player", 0));
                    var real = File.ReadAllText(Path.Combine(root, "hero.lua")).Replace("\r", "");
                    var text = e.Source(K("Player").Id);
                    Is("the script", text == real, text ?? e.SourceWhy);
                    if (text == null)
                        continue;
                    Is("a line of it", text.Split('\n')[e.LineOf(F("Player", "rename")) - 1].Contains("rename"));
                    var why = e.Rewrite(K("Player").Id, text.Replace("return real", "return real +"));
                    Is("a mistake changes nothing", why?.StartsWith("Line ") == true, why);
                    why = e.Rewrite(K("Player").Id, text.Replace("local made = 0", "local made = 1"));
                    Is("outside a function is refused", why?.StartsWith("Line 2: only") == true, why);
                    double Gems() => m.Field(m.Read(e.Get(K("hero.lua").Id).Fields.First(f => f.Name == "hidden") is var hf && p.TryRead(hf.At, 8, out var hb) ? e.Plain(p.PtrSize == 8 ? BitConverter.ToInt64(hb) : m.Shape.Jit != 0 || m.Shape.Hidden ? (long)BitConverter.ToUInt32(hb) : BitConverter.ToUInt32(hb)) : 0), "gems").Number;
                    double g0 = Gems();
                    var next = text.Replace("self.health = self.health - real", "self.health = self.health + real\n\tmade = made + 10").Replace("return \"now \" .. to", "return \"then \" .. to");
                    why = e.Rewrite(K("Player").Id, next);
                    var hitNow = why == null ? e.Invoke(F("Player", "takeHit"), hg, new[] { "10", "1" }) : "";
                    Is("two functions are changed", why == null && hitNow == "10" && Wait(() => last.StartsWith("100.5 ")) && e.Invoke(F("Player", "rename"), hg, new[] { "\"X\"" }) == "then X", $"{why} {hitNow} {last}");
                    Is("they share the script's variables", Gems() == g0 + 1 && e.Invoke(F("Player", "count"), 0, Array.Empty<string>()) == "12", $"{g0} {Gems()} {e.Invoke(F("Player", "count"), 0, Array.Empty<string>())}");
                    Is("lines still fit", next.Split('\n')[e.LineOf(F("Player", "rename")) - 1].Contains("rename"));
                    why = e.Rewrite(K("Player").Id, e.Original(K("Player").Id));
                    e.Invoke(F("Player", "takeHit"), hg, new[] { "10", "1" });
                    Is("and put back", why == null && e.Original(K("Player").Id) == null && Wait(() => last.StartsWith("90.5 ")), why + " " + last);
                    {
                        GameMethod th() => F("Player", "takeHit");
                        string Hit() => e.Invoke(th(), hg, new[] { "0", "1" });
                        var fresh = e.Source(K("Player").Id);
                        var fixes = new[] { ((IEngine)e).Always(th(), "7"), Hit(), ((IEngine)e).Always(th(), "8"), ((IEngine)e).Always(th(), null, true), Hit(), ((IEngine)e).Always(th(), "Bob"), Hit(), ((IEngine)e).Always(th(), null, true) };
                        Is("one always answers the same", fixes[0] == null && fixes[1] == "7" && fixes[2]?.Contains("Put that back") == true && fixes[3] == null && fixes[4] != "7" && fixes[5] == null && fixes[6].Contains("Bob") && fixes[7] == null && e.Source(K("Player").Id) == fresh, string.Join(" | ", fixes));
                    }
                    Try("G.many = {} for i = 1, 40000 do G.many[i] = setmetatable({ name = 'n' .. i, health = i, place = { x = i, y = 0 } }, Player) end");
                    clock.Restart();
                    int found = e.Instances(K("Player").Id, 100000).Count;
                    took = clock.Elapsed.TotalSeconds;
                    clock.Restart();
                    e.Get(K("G").Id);
                    Is("a game full of objects", found >= 20000 && took < 6, $"{found} in {took:0.00} s, one again {clock.Elapsed.TotalSeconds:0.000} s");
                    clock.Restart();
                    var many = e.Home(m.Field(m.Read(At("G").To), "many").To);
                    var len = sh.SizeOf(many);
                    sh.Read(many, Math.Min(Math.Max(len, 64), 0x4000));
                    Is("a long list opens", clock.Elapsed.TotalSeconds < 1, $"{clock.Elapsed.TotalSeconds:0.00} s");
                    Try("G.many = nil");
                    Try("G.player.gold = 1");
                    p.Dispose();
                    last = "";
                    Thread.Sleep(300);
                    Is("and after PCEngine lets go", !q.HasExited);
                }
                finally { if (q.HasExited) Console.WriteLine($"{name}: the practice program ended by itself, {q.ExitCode:X}"); if (!q.HasExited) q.Kill(); }
            }
        }
    }
}
