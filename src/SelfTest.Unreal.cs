using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>A program laid out like an Unreal game: its classes, functions, their code, calls and pseudocode.</summary>
        static void UnrealTest(bool x64)
        {
            static string Crowd(Unreal view)
            { // the object list is read again every two seconds, while others are in the middle of it
                string wrong = null;
                view.Fresh = 0;
                long hero = view.FindClass("PracticeHero");
                var stop = DateTime.UtcNow.AddSeconds(5);
                System.Threading.Tasks.Task.WaitAll(Enumerable.Range(0, 24).Select(i => System.Threading.Tasks.Task.Run(() => { try { while (DateTime.UtcNow < stop && wrong == null) { view.Reindex(); if (view.FindClass("PracticeHero") != hero || view.Default(hero) == 0 || view.Counted().Count == 0) wrong ??= "another answer"; } } catch (Exception x) { wrong ??= x.GetType().Name + ": " + x.Message; } })).ToArray());
                return wrong;
            }
            if (!x64)
            {
                Check("only 64-bit Unreal games are read", true);
                return;
            }
            using var q = Process.Start(new ProcessStartInfo(Path.Combine(Built, "practice", "Unreal64.exe")) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                Check("it starts", q.StandardOutput.ReadLine() == "ready");
                string Do(string c)
                {
                    q.StandardInput.WriteLine(c);
                    q.StandardInput.Flush();
                    return q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).Result;
                }
                using var p = Proc.Open(q);
                var e = Engines.For(p, out var why) as UnrealView;
                Check("the engine is recognised", e != null, e?.Title ?? why + " " + Unreal.Why);
                if (e == null)
                    return;
                var u = e.U;
                var hero = e.Classes().First(c => c.Name == "PracticeHero");
                var k = e.Get(hero.Id);
                long at = e.Instances(hero.Id, 9).FirstOrDefault(o => u.NameOf(o) == "PracticeHero_1");
                int Off(string n) => k.Fields.First(f => f.Name == n).Offset;
                Check("the hero and its fields", at != 0 && p.F32(at + Off("Health")) == 100 && p.I32(at + Off("Gold")) == 250);
                var ms = e.Methods(hero.Id);
                GameMethod M(string n) => ms.FirstOrDefault(m => m.Name == n);
                Check("functions with their values", string.Join(" ", ms.Select(m => m.Sign)) == "TakeHit(int Amount, float Weak) Heal(double By) IsGuarded() Rename(string NewTitle) Where(float Ahead) Nearest(PracticeHero Skip) GetGold() RestoreMaxStat(EPracticeStat Stat) OnScream() Reward(int Kills, out int Coins) Shout(bool Loud) Dig(int Times)", string.Join(" ", ms.Select(m => m.Sign)));
                Check("what they give back", M("TakeHit").Result == "int" && M("Heal").Result == "void" && M("IsGuarded").Result == "bool" && M("Where").Result == "Vector" && M("Nearest").Result == "PracticeHero");
                var add = e.MethodNamed("PracticeLibrary.Add");
                Check("one without an object", add?.Static == true && !M("Heal").Static);
                var codes = ms.Where(m => m.Name != "GetGold" && !m.Written).Append(add).Select(m => (m, at: e.Compile(m))).ToList();
                Check("each has its own code, not the thunk", codes.All(c => p.IsCode(c.at) && !c.m.Wrapper) && codes.Select(c => c.at).Distinct().Count() == codes.Count, string.Join(" ", codes.Select(c => $"{c.m.Name} {c.at - p.Main.Base:X}{(c.m.Wrapper ? " wrapper" : "")}")));
                Check("one built into its thunk", e.Compile(M("GetGold")) != 0 && M("GetGold").Wrapper);
                Check("a Blueprint one has none", e.Compile(M("OnScream")) == 0);
                var names = e.CodeNames();
                Check("by address", codes.All(c => names.GetValueOrDefault(c.at) == c.m.Owner + "." + c.m.Name && e.MethodAt(c.at)?.Id == c.m.Id), $"{names.Count}");
                Check("thunks have names too", names.ContainsValue("PracticeHero.execTakeHit") && names.ContainsValue("PracticeLibrary.execAdd"));
                string Call(string n, params string[] a)
                {
                    try
                    {
                        return e.Invoke(n == "Add" ? add : M(n), n == "Add" ? 0 : at, a);
                    }
                    catch (Exception x) when (x is NotSupportedException or TimeoutException or BadAddress) { return x.Message; }
                }
                Check("calls it", Call("TakeHit", "10", "2.5") is var r1 && r1 == "25" && Do("x").StartsWith("75 1 "), r1);
                Check("an answer made of numbers", Call("Where", "2") is var r2 && r2 == "X 12.5, Y 20, Z 30", r2);
                Check("yes or no", Call("IsGuarded") is var r3 && r3 == "false", r3);
                Check("an object", Call("Nearest", "null") is var r4 && r4 == p.ReadPtr(at + Off("Target")).ToString("X"), r4);
                Check("a text", Call("Rename", "\"Sir Lag\"") is var r5 && r5 == "Done." && Do("x").EndsWith(" Sir Lag"), r5);
                Check("without an object", Call("Add", "4", "5") is var r6 && r6 == "17", r6);
                Check("a Blueprint one", Call("OnScream") is var r7 && r7 == "Done." && Do("x").StartsWith("75 101 "), r7);
                Check("nonsense is refused", Call("TakeHit", "ten", "1").Contains("doesn't fit") && Call("Nearest", "1234").Contains("is an object"));
                Field Fd(string n) => k.Fields.First(f => f.Name == n);
                Check("a value from a list by its name", Fd("Mood").Type == "EPracticeStat" && e.Word(Fd("Mood").Names, 3, 1) == "E_STAMINA_CURRENT" && e.Valued(Fd("Mood").Names, "e_health_max") == 2, Fd("Mood").Type);
                Check("a name by its text", e.Word(Fd("Tag").Names, p.I32(at + Off("Tag")), 4) == "Knight_Tag");
                Check("a list's names go to functions", Call("RestoreMaxStat", "E_STAMINA_CURRENT") == "true" && Call("RestoreMaxStat", "Luck").Contains("one of: None, E_HEALTH_CURRENT"), Call("RestoreMaxStat", "Luck"));
                string In(string f)
                {
                    var h = e.Holds(at + Off(f), Fd(f));
                    return h == null ? "nothing" : string.Join(" ", h.All(9).SelectMany(x => h.Parts.Select(y => x.name + (y.Name == "" ? "" : "." + y.Name) + "=" + Values.Show(y.Kind, p.Read(x.at + y.Offset, Values.Size(y.Kind, 8))))));
                }
                Check("a list, one of structures and a map with a gap", (In("Bag"), In("Way"), In("Stats")) == ("0=3 1=5", "0.X=1 0.Y=2 0.Z=3 1.X=4 1.Y=5 1.Z=6", "E_HEALTH_MAX=100 E_STAMINA_MAX=80"), In("Bag") + " | " + In("Way") + " | " + In("Stats"));
                {
                    var sh = new Shapes(p, e);
                    string Two() => string.Join(" ", sh.Read(at, sh.SizeOf(at)).Where(s => s.Field?.Bit >= 0).Select(s => s.Name + "=" + s.Value));
                    var angry = k.Fields.First(f => f.Bit == 1);
                    var was = Two();
                    foreach (var (to, b) in sh.Spell(at + angry.Offset, angry, "true"))
                        p.Write(to, b);
                    var on = Two();
                    foreach (var (to, b) in sh.Spell(at + angry.Offset, angry, "false"))
                        p.Write(to, b);
                    Check("two switches in one byte, each on its own", was.Split(' ').Length == 2 && on != was && on.Split(' ')[0] == was.Split(' ')[0] && Two() == was, was + " | " + on);
                }
                string S(string f) => e.Said(at + Off(f), Fd(f));
                void Write(string f, string t)
                {
                    foreach (var (to, b) in e.Spell(at + Off(f), Fd(f), t))
                        p.Write(to, b);
                }
                Check("texts, one of them the game's own kind", (S("Title"), S("Label")) == ("\"Sir Lag\"", "\"The brave\""), S("Title") + " " + S("Label"));
                var words = e.Holds(at + Off("Words"), Fd("Words"));
                Check("a list of texts", words != null && string.Join(" ", words.All(9).Select(x => e.Said(x.at, words.Parts[0]))) == "\"left\" \"right\"");
                var costs = e.Holds(at + Off("Prices"), Fd("Prices"));
                Check("a map found by text", costs != null && string.Join(" ", costs.All(9).Select(x => x.name + "=" + p.I32(x.at + costs.Parts[0].Offset))) == "Sword=120 Shield=75", costs == null ? "" : string.Join(" ", costs.All(9).Select(x => x.name + "=" + p.I32(x.at + costs.Parts[0].Offset))));
                var found = e.Holds(at + Off("Found"), Fd("Found"));
                Check("a set with a gap", found != null && string.Join(" ", found.All(9).Select(x => x.name + "=" + e.Word(found.Parts[0].Names, p.I32(x.at), 4))) == "0=Old_Key 2=Red_Gem");
                Check("lists say what they are of", string.Join(" ", new[] { "Bag", "Way", "Stats", "Words", "Prices", "Found" }.Select(n => Fd(n).Type)) == "Array<Int> Array<Vector> Map<EPracticeStat, Float> Array<String> Map<String, Int> Set<Name>", string.Join(" ", new[] { "Bag", "Way", "Stats", "Words", "Prices", "Found" }.Select(n => Fd(n).Type)));
                bool Task(string id, params (long, string, bool)[] kept) => LearnPage.Named[id](new(e, p, kept, Array.Empty<string>(), Array.Empty<GameMethod>()));
                Check("tasks of the course see what was kept", Task("which-engine-is-it") && Task("from-the-world-to-you", (at, "me.Health", false)) && !Task("from-the-world-to-you", (at, "", false)) && Task("a-list-instead-of-a-field", (at, "me.Sheet[E_HEALTH_CURRENT].Value", false)) && !Task("a-list-instead-of-a-field", (at, "me.Stats[2].Value", false)) && !Task("names-in-a-locked-box", (at, "me.Health", false)));
                var own = Belongings.Of(new Shapes(p, e), p);
                string Said(long a) => own.At(a) is { } o ? $"{o.Name} {o.Field} {o.Way} {o.Score:0.0}" : "nobody's";
                Check("what hangs from the player", own.Count > 3, own.Count + "");
                {
                    long worn = at + Off("Stamina"), rich = at + Off("Gold");
                    int w0 = p.I32(worn), r0 = p.I32(rich);
                    p.Write(worn, BitConverter.GetBytes(321400));
                    p.Write(rich, BitConverter.GetBytes(777));
                    var near = own.Like(321).FirstOrDefault();
                    Check("a number the game counts in thousandths", near.own != null && near.hit.At == worn && near.own.Code is { How: Coder.Way.Times, Key: 1000 } c && (int)c.Decode(p.I32(worn)) == 321, $"{near.own?.Name} {near.own?.Code}");
                    Check("and one kept as it is shown", own.Like(777).FirstOrDefault() is var plain && plain.own != null && plain.hit.At == rich && plain.own.Code == null, plain.own?.Name);
                    p.Write(worn, BitConverter.GetBytes(w0));
                    p.Write(rich, BitConverter.GetBytes(r0));
                }
                Check("a field of the player's", Said(at + Off("Health")) is var s1 && s1.EndsWith("Health @me.Health 6.5"), s1);
                {
                    var sheet = e.Holds(at + Off("Sheet"), Fd("Sheet"));
                    var part = sheet.Parts.First(x => x.Name == "Value");
                    long third = -1;
                    for (long i = 0; i < sheet.Count; i++)
                        if (Said(sheet.First + i * sheet.Size + part.Offset).Contains("E_HEALTH_CURRENT"))
                            third = i;
                    var s2 = third < 0 ? Said(sheet.First + part.Offset) : Said(sheet.First + third * sheet.Size + part.Offset);
                    Check("an entry of a list by its word", s2.Contains("Sheet.E_HEALTH_CURRENT") && s2.Contains("@me.Sheet[E_HEALTH_CURRENT].Value"), s2);
                    var stats = e.Holds(at + Off("Stats"), Fd("Stats"));
                    var s3 = Said(stats.All(9).First().at + stats.Parts[0].Offset);
                    Check("and of a map", s3.Contains("@me.Stats[") && s3.Contains("Stats."), s3);
                    Check("what isn't the player's isn't", own.At(p.Main.Base + 0x1000) == null);
                }
                Write("Title", "Dame Ping");
                Write("Label", "Quick");
                string much;
                try
                {
                    Write("Label", "A name far too long for it");
                    much = "went in";
                }
                catch (ArgumentException x) { much = x.Message; }
                Check("another text goes in where there is room", Do("x").EndsWith(" Dame Ping") && S("Label") == "\"Quick\"" && much == "There is room for 15 letters here, and that is 26.", $"{Do("x")} {S("Label")} {much}");
                Write("Title", "");
                Check("an empty one too", S("Title") == "\"\"", S("Title"));
                Write("Title", "Sir Lag");
                Check("and it is no longer empty", S("Title") == "\"Sir Lag\"", S("Title"));
                string Told(IEnumerable<(string c, string n, bool code)> l) => string.Join("\n", l.Select(x => $"{x.c}.{x.n} {x.code}").Distinct().OrderBy(x => x, StringComparer.Ordinal));
                var quick = Told(e.Names().Select(x => (x.c.Name, x.name, x.code)));
                var slow = Told(e.Classes().Where(c => !c.Record && !e.Foreign(c.Module)).SelectMany(c => e.Get(c.Id).Fields.Select(f => (c.Name, f.Name, false)).Concat(e.Methods(c.Id).Select(m => (c.Name, m.Name, true)))));
                Check("names read quickly are the same names", quick == slow && quick.Contains("PracticeHero.TakeHit True"), quick + "\n--\n" + slow);
                Check("scripts, cheats and panels may all ask at once", Crowd(Unreal.For(p)) is var mixed && mixed == null, mixed);
                var alive = e.Living(e.Classes().Select(c => c.Id).ToList());
                Check("objects counted in one look", alive[hero.Id] == e.Instances(hero.Id, 999).Count && alive.All(a => a.Value == e.Instances(a.Key, 9999).Count), string.Join(" ", alive.Where(a => a.Value > 0).Select(a => e.Get(a.Key).Name + "=" + a.Value)));
                var ideas = Cheats.Find(e).Select(i => i.Line).ToList();
                Check("cheats every Unreal game has", ideas.Contains("times(\"PlayerController.Pawn.CustomTimeDilation\", 1.5)") && ideas.Contains("others(\"Pawn\", \"CustomTimeDilation\", 0)"), string.Join(" / ", ideas));
                Check("refills from a stat list, no poison", ideas.Count(i => i.StartsWith("keep(")) == 2 && ideas.Any(i => i.EndsWith("\"RestoreMaxStat\", \"E_STAMINA_CURRENT\")")), string.Join(" / ", ideas.Where(i => i.StartsWith("keep("))));
                Check("damage is offered for you and for the others", ideas.Contains("damage(\"PracticeHero.TakeHit\", 0, 1)") && ideas.Contains("damage(\"PracticeHero.TakeHit\", 1, 1000)"), string.Join(" / ", ideas.Where(i => i.StartsWith("damage"))));
                string Hit(Hits.Amount what, double you, double others, long who, string fn, params string[] with)
                {
                    var x = new Hits(p, e.Compile(M(fn)), what, you, others);
                    x.Player(who);
                    x.Set(true);
                    try
                    {
                        return Call(fn, with);
                    }
                    finally { x.Set(false); }
                }
                var dmg = Hits.Of(e, true, M("TakeHit"));
                Check("which value is the damage", dmg is { Slot: 1, Kind: Kind.Int32, Name: "Amount" }, dmg?.ToString());
                var hs = new[] { Hit(dmg, 0, 3, at, "TakeHit", "2", "2.5"), Hit(dmg, 0, 3, 0, "TakeHit", "2", "2.5"), Hit(new(2, 0, -1, Kind.Float, "Weak"), 2, 1, at, "TakeHit", "2", "2.5"), Call("TakeHit", "2", "2.5") };
                Check("none for you, more for others", string.Join(" ", hs) == "1 15 10 5" /* a hit takes 1 at least */, string.Join(" ", hs));
                // what was drawn in Blueprints
                {
                    string Src(string n) => e.Source(e.Script("PracticeHero." + n).Id)?.Replace("// PracticeHero\n", "").Trim();
                    string Put(string n, string old, string now)
                    {
                        var id = e.Script("PracticeHero." + n).Id;
                        var t = e.Source(id);
                        return t.Contains(old) ? e.Rewrite(id, t.Replace(old, now)) : "it says " + t;
                    }
                    string Back(string n)
                    {
                        var id = e.Script("PracticeHero." + n).Id;
                        return e.Original(id) is { } was ? e.Rewrite(id, was) : "nothing changed";
                    }
                    string R(int kills) => Call("Reward", kills.ToString());
                    Check("Blueprints read back", Src("Reward") == "void Reward(int Kills, out int Coins) {\n  if (Kills > 3) {\n    Coins = Kills * 2;\n  } else {\n    Coins = 1;\n  }\n}" && Src("Dig") == "void Dig(int Times) {\n  for (int Index = 0; Index < Times; Index++) {\n    Gold -= 7;\n  }\n}" && Src("OnScream").Contains("Hits += 100;"), Src("Reward") + "\n" + Src("Dig") + "\n" + Src("OnScream"));
                    Check("they run", R(10) == "Coins = 20" && R(2) == "Coins = 1", R(10) + " " + R(2));
                    var plain = Src("Reward");
                    Check("what it gives back needn't be given", Call("Reward", "10", "0") == "Coins = 20" && Call("Reward").Contains("takes 1 value"), Call("Reward"));
                    var no = Put("Reward", "Kills * 2", "Kills * 5");
                    Check("a number", no == null && R(10) == "Coins = 50" && R(2) == "Coins = 1" && Src("Reward").Contains("Kills * 5"), no + " " + R(10));
                    no = Put("Reward", "Coins = 1;", "Coins = 777;");
                    Check("a longer one", no == null && R(2) == "Coins = 777" && R(10) == "Coins = 50", no + " " + R(2));
                    no = Put("Reward", "Kills * 5", "Kills + 5");
                    Check("a sign", no == null && R(10) == "Coins = 15", no + " " + R(10));
                    no = Put("Reward", "Kills > 3", "Kills < 3");
                    Check("a comparison", no == null && R(10) == "Coins = 777" && R(2) == "Coins = 7", no + " " + R(10) + " " + R(2));
                    no = Back("Reward");
                    Check("all of it goes back", no == null && Src("Reward") == plain && R(10) == "Coins = 20" && R(2) == "Coins = 1" && e.Original(e.Script("PracticeHero.Reward").Id) == null, no + " " + Src("Reward"));
                    no = Put("Reward", "if (Kills > 3)", "if (true)");
                    Check("a condition that always holds", no == null && R(2) == "Coins = 4", no + " " + R(2));
                    Back("Reward");
                    no = Put("Reward", "if (Kills > 3)", "if (false)");
                    Check("or never", no == null && R(10) == "Coins = 1", no + " " + R(10));
                    Back("Reward");
                    no = Put("Shout", "\"Loud\"", "\"Louder than before\"");
                    Call("Shout", "true");
                    var t1 = Do("x");
                    no += Put("Shout", "\"Soft\"", "\"L\u00E9ger\"");
                    Call("Shout", "false");
                    Check("texts, longer and in other letters", no == "" && t1.EndsWith(" Louder than before") && Src("Shout").Contains("L\u00E9ger") && S("Title") == "\"L\u00E9ger\"", no + " " + t1 + " " + S("Title"));
                    Back("Shout");
                    Call("Shout", "true");
                    Check("and back", S("Title") == "\"Loud\"", S("Title"));
                    int Gold() => p.I32(at + Off("Gold"));
                    int g0 = Gold();
                    Call("Dig", "3");
                    int g1 = Gold();
                    no = Put("Dig", "Gold -= 7", "Gold += 9");
                    Call("Dig", "3");
                    int g2 = Gold();
                    Check("what a loop does", no == null && g1 == g0 - 21 && g2 == g1 + 27, $"{no} {g0} {g1} {g2} {Src("Dig")}");
                    Back("Dig");
                    no = Put("Dig", "    Gold", "    // Gold");
                    Call("Dig", "3");
                    int g3 = Gold();
                    Check("a line switched off", no == null && g3 == g2 && Src("Dig").Contains("// Gold -= 7;"), $"{no} {g3} {Src("Dig")}");
                    no = Put("Dig", "// Gold", "Gold");
                    Call("Dig", "1");
                    Check("and on again", no == null && Gold() == g3 - 7, $"{no} {Gold()} {Src("Dig")}");
                    no = Put("Dig", "    Gold -= 7", "    // Gold -= 70");
                    no += Put("Dig", "// Gold -= 70", "Gold -= 70");
                    int g4 = Gold();
                    Call("Dig", "2");
                    Check("off with a new number, then on", no == "" && Gold() == g4 - 140, $"{no} {g4} {Gold()} {Src("Dig")}");
                    no = Put("Dig", "Gold -= 70", "// Gold -= 7");
                    no += Put("Dig", "// Gold -= 7", "Gold += 8");
                    g4 = Gold();
                    Call("Dig", "2");
                    Check("on with another sign and number", no == "" && Gold() == g4 + 16, $"{no} {g4} {Gold()} {Src("Dig")}");
                    Back("Dig");
                    no = Put("Reward", "Coins = Kills * 2;", "// Coins = Kills * 3;");
                    no += Put("Reward", "// Coins = Kills * 3;", "Coins = Kills * 3;");
                    Check("the same inside a condition", no == "" && R(10) == "Coins = 30" && R(2) == "Coins = 1", $"{no} {R(10)} {R(2)} {Src("Reward")}");
                    Back("Reward");
                    Check("what can't change says so", Put("Reward", "Coins = Kills", "Kills = Kills")?.StartsWith("Line 4: in Blueprints") == true && Put("Reward", "* 2", "* two") == "Line 4: a whole number goes here." && Put("Reward", "> 3", "&& 3")?.Contains("no &&") == true && Src("Reward") == plain, Put("Reward", "Coins = Kills", "Kills = Kills") + " / " + Put("Reward", "* 2", "* two") + " / " + Put("Reward", "> 3", "&& 3"));
                    no = e.Always(M("Reward"), "99");
                    Check("always one answer", no == null && R(10) == "Coins = 99" && R(2) == "Coins = 99" && Src("Reward").Contains("Coins = 99;"), no + " " + R(10));
                    no = e.Always(M("Reward"), null, true);
                    Check("until it is let go", no == null && R(10) == "Coins = 20", no + " " + R(10));
                    int h9 = p.I32(at + Off("Hits"));
                    no = e.Always(M("OnScream"), null);
                    Call("OnScream");
                    Check("does nothing", no == null && p.I32(at + Off("Hits")) == h9, no);
                    e.Always(M("OnScream"), null, true);
                    Call("OnScream");
                    Check("and something again", p.I32(at + Off("Hits")) == h9 + 100);
                    Check("searched for what they say", e.Script("?Kills") is { } look && e.Source(look.Id).Contains("void Reward") && !e.Source(look.Id).Contains("void Dig"));
                    Put("Reward", "Kills * 2", "Kills * 4");
                    Do("l");
                    var gone = Stopwatch.StartNew();
                    while (gone.Elapsed.TotalSeconds < 9 && u.Functions(hero.Id).FirstOrDefault(f => u.NameOf(f) == "Reward") is var fn && (fn == 0 || u.ScriptOf(fn) is not { } c0 || !c0.Contains((byte)6) || BitConverter.ToInt32(c0, Array.LastIndexOf(c0, (byte)6) + 1) is >= 0 and < 200 && e.Source(e.Script("PracticeHero.Reward")?.Id ?? 0)?.Contains("* 4") != true))
                        System.Threading.Thread.Sleep(100);
                    ms = e.Methods(hero.Id);
                    Check("a level brings it anew, and it is changed again", R(10) == "Coins = 40" && Src("Reward").Contains("* 4"), $"{gone.Elapsed.TotalSeconds:0.0} s {R(10)} {Src("Reward")}");
                    // PCEngine ended without letting go: the next one finds what it left, and puts it back
                    ((System.Collections.IDictionary)typeof(UnrealView).GetField("edits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(e)).Clear();
                    Check("left behind", R(10) == "Coins = 40");
                    ((System.Collections.IDictionary)typeof(UnrealView).GetField("wrote", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(e)).Clear();
                    Check("cleaned up", Src("Reward") == plain && R(10) == "Coins = 20", R(10) + " " + Src("Reward"));
                    string during;
                    using (var p2 = Proc.Open(Process.GetProcessById(q.Id)))
                    {
                        var e2 = (UnrealView)Engines.For(p2, out _);
                        var id = e2.Script("PracticeHero.Reward").Id;
                        e2.Rewrite(id, e2.Source(id).Replace("Kills * 2", "Kills * 4").Replace("Coins = 1;", "Coins = 9;"));
                        during = R(10) + R(2);
                    }
                    Check("everything goes back when PCEngine lets go", during == "Coins = 40Coins = 9" && R(10) == "Coins = 20" && Src("Reward") == plain, during + " " + R(10) + " " + Src("Reward"));
                    p.Write(at + Off("Gold"), 250);
                    string Say(string l)
                    {
                        try
                        {
                            return e.Talk(l, at);
                        }
                        catch (Exception x) when (x is NotSupportedException or ArgumentException) { return x.Message; }
                    }
                    Check("the console", Say("it.Gold") == "250" && Say("it.Gold = 300") == "300" && Say("it.bAngry = true\nit.bGuarded") == "true\nfalse" && Say("it.Reward(10)") == "Coins = 20" && Say("PracticeLibrary.Add(4, 5)") == "17" && Say("it.Title = \"Sir Lag\"") == "\"Sir Lag\"" && Say("it.Luck").Contains("no field Luck"), string.Join(" | ", new[] { "it.Gold", "it.bAngry", "it.Reward(10)", "PracticeLibrary.Add(4, 5)", "it.Title", "it.Luck" }.Select(Say)));
                }
                var a = Analysis.Run(p, p.Main);
                var hurt = codes[0].at;
                var patch = new Patch(p, hurt, new byte[] { 0xB8, 0, 0, 0, 0, 0xC3 });
                var h0 = Do("x");
                patch.Apply();
                var h1 = Do("h");
                patch.Undo();
                var h2 = Do("h");
                Check("changing its code changes the game", h1.Split(' ')[0] == h0.Split(' ')[0] && h2.Split(' ')[0] != h1.Split(' ')[0], $"{h0} | {h1} | {h2}");
                // whether a cheat works, asked the way an AI does, while the game goes on
                p.Dispose();
                using var ai = new Asked();
                ai.Do("attach", "game=" + q.Id);
                bool stop = false;
                var game = System.Threading.Tasks.Task.Run(() =>
                {
                    while (!System.Threading.Volatile.Read(ref stop))
                    {
                        Do("h");
                        System.Threading.Thread.Sleep(40);
                    }
                });
                try
                {
                    foreach (var line in new[] { "damage(\"PracticeHero.TakeHit\", 0, 1)", "damage(\"PracticeHero.TakeHit\", 0)", "always(\"PracticeHero.TakeHit\", 0)" })
                        Check("a check says it works: " + line, ai.Do("cheats", "do=prove", "line=" + line) is var t && t.StartsWith("Works: ") && t.Contains("code is as it was"), t);
                    var idle = ai.Do("cheats", "do=prove", "line=always(\"PracticeHero.Heal\")", "seconds=1");
                    Check("and that one waits for the game", idle.StartsWith("Waiting for the game: ") && idle.Contains("code is as it was"), idle);
                }
                finally { System.Threading.Volatile.Write(ref stop, true); game.Wait(3000); }
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
    }
}
