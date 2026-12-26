using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>Larian's story engine by itself with the whole story of Baldur's Gate 3, when that game is here. The practice program plays the game's part: it has two heroes.</summary>
        static void OsirisTest(bool x64)
        {
            if (Environment.GetEnvironmentVariable("OSILIVE") is { Length: > 0 } live)
            {
                using var g = Proc.Open(System.Diagnostics.Process.GetProcessById(int.Parse(live)));
                var v = OsirisView.For(g);
                try
                {
                    var t = v.Source(v.Script("*").Id);
                    File.WriteAllText(Path.Combine(Built, "bg3", "live.txt"), t);
                    Check("read", !t.Contains("couldn't read"), $"{t.Length} {Regex.Matches(t, "couldn't read").Count}");
                }
                catch (Exception x) { Check("read", false, x.ToString()); }
                return;
            }
            string home = AppContext.BaseDirectory, story = Path.Combine(Built, "bg3", "story.div.osi"), dll = @"C:\Games\Baldurs Gate 3\bin\Osiris.dll";
            if (!x64 || !File.Exists(dll) || !File.Exists(story))
            {
                Check("the story engine isn't here to be tried", true);
                return;
            }
            using var q = Process.Start(new ProcessStartInfo(Path.Combine(home, "..", "practice", "Osiris64.exe"), $"\"{dll}\" \"{Path.GetFullPath(story)}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, Environment = { ["OSIWAIT"] = "700" } });
            q.ErrorDataReceived += (_, _) => { };
            q.BeginErrorReadLine();
            /* two heroes and one who isn't */
            const string me = "S_Player_Astarion_c7c13742-bacd-460a-8f65-f864fe41f255", gale = "S_Player_Gale_ad9af97d-75da-406a-ae13-7071c563f604", foe = "S_Goblin_11111111-2222-3333-4444-555555555555";
            try
            {
                string early = null, menu = null;
                using (var p = Proc.Open(q))
                    for (var c = Stopwatch.StartNew(); early == null && c.ElapsedMilliseconds < 20000; Thread.Sleep(5))
                        try
                        {
                            early = OsirisView.For(p)?.About;
                        }
                        catch (NotSupportedException x) { menu = x.Message; }
                Check("it starts", q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).Result?.StartsWith("ready") == true);
                string Do(string c)
                {
                    q.StandardInput.WriteLine(c);
                    q.StandardInput.Flush();
                    return q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).Result;
                }
                using (var p = Proc.Open(q))
                {
                    var clock = Stopwatch.StartNew();
                    var e = Engines.All(p, out var why).FirstOrDefault() as OsirisView;
                    Check("the engine is recognised", e != null, e?.About ?? why);
                    if (e == null)
                        return;
                    Check("asked for while a save is loading, the story comes whole", early == e.About && menu?.Contains("Load a save first") == true, $"{menu} | {early}");
                    string T()
                    {
                        var t = $"{clock.ElapsedMilliseconds} ms";
                        clock.Restart();
                        return t;
                    }
                    T();
                    var all = e.Classes();
                    ClassInfo C(string n) => all.First(c => c.Name == n);
                    Check("databases, goals and functions", all.Count > 5000 && all.Any(c => c.Name == "DB_Players") && e.Instances(C("Goal").Id, 5000).Count > 800, $"{all.Count} classes, {all.Count(c => !e.Foreign(c.Module))} with something in them, {T()}");
                    GameMethod M(string n) => e.MethodNamed(n);
                    string Call(string n, params string[] with)
                    {
                        try
                        {
                            return e.Invoke(M(n), 0, with);
                        }
                        catch (Exception x) when (x is ArgumentException or InvalidOperationException or NotSupportedException or TimeoutException) { return "! " + x.Message; }
                    }
                    Check("how a function is called", M("Osi.GetPosition").Sign == "GetPosition(guid)" && M("GetPosition").Returns == "real, real, real" && M("AddBoosts").Takes.Count == 4 && M("NoSuchThing") == null, M("GetPosition").Sign + " -> " + M("GetPosition").Returns);
                    T();
                    Check("asking the game", Call("Osi.GetHitpoints", me) == "30", Call("Osi.GetHitpoints", me));
                    var first = T();
                    Check("several answers at once", Call("GetPosition", me) == "12.5, 20, -3.25", Call("GetPosition", me));
                    Check("a text", Call("GetHostCharacter") == $"\"{me}\"", Call("GetHostCharacter"));
                    Check("nobody there", Call("GetHitpoints", "null") == "null", Call("GetHitpoints", "null"));
                    T();
                    for (int i = 0; i < 20; i++)
                        Call("GetHitpoints", gale);
                    Check("quick", true, $"the first {first}, 20 more {T()}");
                    Check("doing something in it", Call("AddGold", me, "50") == "Done." && Call("GetGold", me) == "300" && Do("x").Contains(" 300 "));
                    Check("what isn't a number is told", Call("AddGold", me, "many").StartsWith("! integer of AddGold is a whole number"), Call("AddGold", me, "many"));
                    Check("what the game refuses is told", Call("AddGold", "null", "5").StartsWith("! The game refused"));
                    var rows = e.Rows("DB_PredefinedOriginOptions");
                    Check("a database", rows.Count == 7 && rows.Any(r => r[0] == "Astarion" && r[1] == me), string.Join(" | ", rows.Select(r => string.Join(",", r))));
                    var k = e.Get(C("DB_PredefinedOriginOptions").Id);
                    var o = e.Instances(k.Id, 9);
                    Check("its facts as objects", o.Count == 7 && e.ClassAt(o[0]) == k.Id && string.Join(" ", k.Fields.Select(f => $"{f.Type} {f.Name}:{f.Offset:X}")) == "text text:10 character character:50", string.Join(" ", k.Fields.Select(f => $"{f.Type} {f.Name}:{f.Offset:X}")));
                    var shapes = new Shapes(p, e);
                    var lines = shapes.Read(o[0], 0x80);
                    Check("shown by name", lines.Any(s => s.Name == "character" && s.Value.Contains("S_Player")), string.Join(" | ", lines.Select(s => $"{s.Offset:X} {s.Name} {s.Value}")));
                    var free = Engines.All(p, out _).Count;
                    int had = e.Rows("DB_Players").Count;
                    var add = Call("DB_Players.Add", me);
                    var again = Call("DB_Players.Add", me);
                    var inside = e.Rows("DB_Players");
                    Check("a new fact", add.StartsWith("Done.") && inside.Count == had + 1 && inside.Any(r => r[0] == me), $"{add} {string.Join(" ", inside.Select(r => r[0]))}");
                    Check("the same one again changes nothing", again.Contains("already"), again);
                    var gone = Call("DB_Players.Remove", me);
                    Check("taken away again", gone.StartsWith("Done.") && e.Rows("DB_Players").Count == had, gone);
                    Check("one that isn't there", Call("DB_Players.Remove", gale) == "There is no such fact.", Call("DB_Players.Remove", gale));
                    var goal = e.Instances(C("Goal").Id, 5000).First();
                    var gl = shapes.Read(goal, 0x60);
                    Check("a goal", gl.Any(s => s.Name == "state" && (s.Value.Contains("active") || s.Value.Contains("not started"))) && gl.Any(s => s.Name == "name"), string.Join(" | ", gl.Select(s => $"{s.Offset:X} {s.Name} {s.Value}")));
                    var was = Do("x");
                    Thread.Sleep(100);
                    Check("the game goes on", !q.HasExited && Do("x") is { } now, was); // the story's rules as text, and changed while it runs
                    string Say(string code)
                    {
                        try
                        {
                            return e.Talk(code, 0);
                        }
                        catch (Exception x) when (Editors.Expected(x) || x is ArgumentException) { return x.Message; }
                    }
                    int Life() => int.Parse(Do("x").Split("| ")[2].Split(' ')[0]);
                    p.Write(e.Instances(e.Script("__PROC").Id, 1)[0] + 0x58, new byte[] { 0 }); /* a goal every save has running */
                    var crime = e.Script("PROC_Crime_RestoreAndClearNegativeStatuses");
                    var rule = crime == null ? null : e.Source(crime.Id);
                    const string up = "SetHitpoints(_Character, 1);", bad = "RemoveStatus(_Character, \"DOWNED\", _Character);";
                    Check("a rule reads as script", rule?.Contains("PROC\n    PROC_Crime_RestoreAndClearNegativeStatuses(_Character)\n    AND DB_Downed(_Character)\nTHEN\n    " + bad + "\n    RemoveHarmfulStatuses(_Character);\n    " + up) == true, rule ?? e.SourceWhy);
                    var down = Say($"DB_Downed(\"{me}\"); DB_Downed(_)");
                    Check("a line of it can be run", down.EndsWith(me), down);
                    int Hit()
                    {
                        Say($"SetHitpoints(\"{me}\", 20); PROC_Crime_RestoreAndClearNegativeStatuses(\"{me}\")");
                        return Life();
                    }
                    string Turn(string to) => e.Rewrite(crime.Id, e.Source(crime.Id).Replace(up, to));
                    int hit = Hit();
                    Check("it does what it says", hit == 1, hit.ToString());
                    var gave = Turn(up.Replace("1", "7"));
                    hit = Hit();
                    Check("with another number", gave == null && hit == 7, gave + " " + hit);
                    gave = e.Rewrite(crime.Id, e.Original(crime.Id) ?? rule);
                    hit = Hit();
                    Check("and as it was", gave == null && hit == 1 && e.Original(crime.Id) == null, gave + " " + hit);
                    gave = Turn("// " + up);
                    hit = Hit();
                    Check("an action is switched off", gave == null && hit == 20 && e.Source(crime.Id).Contains("    // " + up), gave + " " + hit);
                    gave = e.Rewrite(crime.Id, e.Original(crime.Id) ?? rule);
                    hit = Hit();
                    Check("and on", gave == null && hit == 1, gave + " " + hit);
                    gave = Turn(up.Replace("1", "x"));
                    Check("a mistake is named", gave?.StartsWith("Line ") == true && gave.EndsWith("a whole number goes here.") && Hit() == 1, gave);
                    gave = Turn("Die(_Character);");
                    Check("what can't change is said", gave?.Contains("numbers, texts and comparisons") == true, gave);
                    string Text(string to) => e.Rewrite(crime.Id, e.Source(crime.Id).Replace("\"DOWNED\"", to));
                    gave = Text("\"DEAD\"");
                    Check("a text", gave == null && e.Source(crime.Id).Contains("_Character, \"DEAD\", _Character"), gave);
                    e.Rewrite(crime.Id, e.Original(crime.Id));
                    gave = Text("\"LONGER THAN IT\"");
                    Check("only as long as it was", gave?.Contains("room for 6 letters") == true, gave);
                    var limited = e.Script("PROC_ApplyLimitedDamagePercent");
                    int Burn()
                    {
                        Say($"SetHitpoints(\"{me}\", 20); PROC_ApplyLimitedDamagePercent(\"{me}\", 10, \"Fire\", \"{foe}\")");
                        return Life();
                    }
                    hit = Burn();
                    gave = e.Rewrite(limited.Id, e.Source(limited.Id).Replace("_Integer > 1\n", "_Integer <= 1\n"));
                    int then = Burn();
                    Check("a comparison decides", gave == null && hit == 17 && then == 20 && e.Original(limited.Id)?.Contains("AND _Integer > 1\n") == true, gave + " " + hit + " " + then);
                    e.Rewrite(limited.Id, e.Original(limited.Id));
                    then = Burn();
                    Check("as before", then == 17, then.ToString());
                    Say($"SetHitpoints(\"{me}\", 30)");
                    var asleep = e.Source(e.Script("PROC_CHA_DamagedByBoulder").Id);
                    Check("a rule that can't run says so", asleep.Contains(". Doesn't run: this goal is not started"), asleep);
                    var talk = e.Script("PROC_InternalMoveRestoreDialogState");
                    int Kept()
                    {
                        Say($"NOT DB_NPCHadDialog(\"{me}\", 1);");
                        Say($"DB_NPCHadDialog(\"{me}\", 1);");
                        Say($"PROC_InternalMoveRestoreDialogState(\"{me}\")");
                        return e.Rows("DB_NPCHadDialog").Count(r => r[0] == me);
                    }
                    int kept = Kept();
                    gave = e.Rewrite(talk.Id, e.Source(talk.Id).Replace("    AND DB_NPCHadDialog(_Character, 1)", "    AND DB_NPCHadDialog(_Character, 7)"));
                    then = Kept();
                    Check("a number in a fact it needs", gave == null && kept == 0 && then == 1 && e.Source(talk.Id).Contains("AND DB_NPCHadDialog(_Character, 7)"), $"{gave} {kept} {then} {e.SourceWhy}");
                    gave = e.Rewrite(talk.Id, e.Original(talk.Id));
                    then = Kept();
                    Check("needed as before", gave == null && then == 0, $"{gave} {then}");
                    var full = e.Script("SetHitpointsPercentage");
                    int Fill(int way)
                    {
                        Say($"SetHitpoints(\"{me}\", 9); SetHitpointsPercentage(\"{me}\", 100, \"G\", {way})");
                        return Life();
                    }
                    hit = Fill(0);
                    int not = Fill(5);
                    gave = e.Rewrite(full.Id, e.Source(full.Id).Replace("_Text, 0)", "_Text, 5)"));
                    Check("a number it is called with", gave == null && hit == 30 && not == 9 && Fill(0) == 9 && Fill(5) == 30, $"{gave} {hit} {not} {Fill(0)} {Fill(5)} {e.SourceWhy}");
                    gave = e.Rewrite(full.Id, e.Original(full.Id));
                    Check("called as before", gave == null && Fill(5) == 9 && Fill(0) == 30, gave);
                    var camp = e.Classes().FirstOrDefault(c => c.Name == "GLO_Camp");
                    var whole = e.Source(e.Script("*").Id);
                    Check("every rule is read", camp != null && e.Methods(camp.Id).Count > 20 && e.Instances(camp.Id, 9).Count == 1 && whole.Split("\nTHEN\n").Length > 42000 && !whole.Contains("couldn't read") && !whole.Contains("no goal"), whole.Split("\nTHEN\n").Length + " " + Regex.Matches(whole, "couldn't read").Count);
                    var line = e.LineOf(e.Methods(camp.Id)[0]);
                    Check("a function's line", line > 1, line.ToString());
                    foreach (var x in extra)
                        Console.WriteLine($"{x}: {Call(x.Split(' ')[0], x.Split(' ').Skip(1).ToArray())} {Do("x")}");
                    Turn(up.Replace("1", "9"));
                    p.Dispose();
                    hit = 0;
                    using (var p2 = Proc.Open(q))
                    {
                        var e2 = OsirisView.For(p2);
                        Check("everything is as it was after letting go", e2.Source(e2.Script("PROC_Crime_RestoreAndClearNegativeStatuses").Id) == rule, e2.Source(e2.Script("PROC_Crime_RestoreAndClearNegativeStatuses").Id));
                    }
                }
                // the same for scripts and one-line cheats, through the tools an AI has
                using var ai = new Asked();
                {
                    string Ask(string tool, params string[] with) => ai.Do(tool, with);
                    string Lua(string t) => Ask("lua", "text=" + t);
                    void Is(string what, string said, params string[] has) => Check(what, has.All(said.Contains), said.Length > 900 ? said[..900] : said);
                    string[] Heroes() => Do("x").Split("| "); // the goblin, Gale, Astarion: by their numbers
                    Is("attached", Ask("attach", "game=" + q.Id), "Osiris");
                    Is("nobody is in the party yet", Lua("boost('AC(5)')"), "ERROR", "no party yet");
                    Is("the party is made", Lua($"Osi.DB_PartOfTheTeam('{me}') Osi.DB_PartOfTheTeam('{gale}') print(#Osi.DB_PartOfTheTeam:Get(nil))"), "2");
                    Is("as scripts for these games are written", Lua($"local me = Osi.GetHostCharacter() print(me, Osi.GetHitpoints(me) + 1) local x, y, z = Osi.GetPosition(me) print(x, y, z) for _, r in ipairs(Osi.DB_PredefinedOriginOptions:Get('Gale', nil)) do print(r[1], r[2]) end"), me, "31", "12.5", "-3.25", "Gale", gale);
                    Is("a name that isn't there", Lua("Osi.NoSuch()"), "ERROR", "no NoSuch");
                    var on = Ask("script", "do=write", "name=t1", "lua=true", "on=true", "text=boost('Invulnerable()', 'AC(5)')");
                    Thread.Sleep(600);
                    var h = Heroes();
                    Check("a boost for the whole party", h[1].Contains("[Invulnerable()][AC(5)]") && h[2].Contains("[Invulnerable()][AC(5)]") && !h[0].Contains("AC"), on + " " + string.Join("|", h));
                    Ask("script", "do=off", "name=t1");
                    Thread.Sleep(600);
                    h = Heroes();
                    Check("and gone when it is off", !h.Any(x => x.Contains("AC(5)") || x.Contains("Invul")), string.Join("|", h));
                    Is("everyone is healed", Lua("print(act('Osi.SetHitpointsPercentage', 'party', 100, 'Guaranteed'))"), "2");
                    Check("in the game", Heroes()[1].StartsWith("30 "), Heroes()[1]);
                    Is("no fight, no enemies", Lua("act('Osi.ApplyDamage', 'enemies', 99999, 'Force', 'you')"), "ERROR", "Nobody fights");
                    Lua($"Osi.DB_Is_InCombat('{me}', '{foe}') Osi.DB_Is_InCombat('{foe}', '{foe}')");
                    Is("enemies are found", Lua("print(act('Osi.ApplyDamage', 'enemies', 99999, 'Force', 'you'))"), "1");
                    h = Heroes();
                    Check("only they are hurt", h.Count(x => x.StartsWith("-")) == 1 && h.Count(x => x.StartsWith("30 ")) == 2, string.Join("|", h));
                    Is("a place is remembered", Lua("spot()"), "Done");
                    Lua($"Osi.TeleportToPosition('{gale}', 1, 2, 3, '', 0, 0, 0, 0, 1)");
                    Is("moved", Lua($"print(Osi.GetPosition('{gale}'))"), "1", "2", "3");
                    Lua("back()");
                    Is("and back", Lua($"print(Osi.GetPosition('{gale}'))"), "12.5", "20", "-3.25");
                    var cheats = Ask("cheats");
                    Is("ready cheats", cheats, "Nothing hurts your party", "act(\"Osi.PartyAddGold\", \"you\", 5000)", "Everyone you fight dies");
                    Is("found by a word", Ask("cheats", "find=gold"), "PartyAddGold");
                    Is("facts are taken away", Lua($"Osi.DB_PartOfTheTeam:Delete('{gale}') print(#Osi.DB_PartOfTheTeam:Get())"), "1");
                }
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
        static readonly string[] extra = Environment.GetEnvironmentVariable("OSI")?.Split(';') ?? Array.Empty<string>();
    }
}
