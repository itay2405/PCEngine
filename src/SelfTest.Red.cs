using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>REDengine: against the real game when REDLIVE is its process id, else against a small program laid out like it.</summary>
        static void RedTest()
        {
            if (Environment.GetEnvironmentVariable("REDLIVE") is { Length: > 0 } live)
            {
                using var g = Proc.Open(Process.GetProcessById(int.Parse(live)));
                RedLive(g);
                return;
            }
            string exe = Path.Combine(Built, "practice", "Red64.exe");
            if (!File.Exists(exe))
            {
                Check("the REDengine program is built", false, exe);
                return;
            }
            string got = null;
            foreach (var hooked in new[] { false, true })
            {
                using var q = Process.Start(new ProcessStartInfo(exe, hooked ? "hooked" : "") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                string Now(string c = "x")
                {
                    q.StandardInput.WriteLine(c);
                    q.StandardInput.Flush();
                    return got = q.StandardOutput.ReadLine();
                }
                q.StandardOutput.ReadLine();
                try
                {
                    if (hooked)
                    {
                        using (var p = Proc.Open(q))
                        {
                            var h = RedView.For(p);
                            var says = h.Invoke(h.MethodNamed("Functions.Add"), 0, new[] { "2", "3" });
                            Check("a game somebody else already hooked", says == "5", says);
                        }
                        var a1 = int.Parse(Now().Split("frames ")[1]);
                        Thread.Sleep(200);
                        Check("and it goes on by itself after", int.Parse(Now().Split("frames ")[1]) > a1 && got.Contains("wrong 0"), got);
                        continue;
                    }
                    using (var p = Proc.Open(q))
                    {
                        var e = Engines.All(p, out var why).FirstOrDefault() as RedView;
                        Check("the engine is recognised", e != null, e?.About ?? why);
                        if (e == null)
                            return;
                        ClassInfo C(string n) => e.Classes().First(c => c.Name == n);
                        long me = e.You();
                        string Do(string fn, long on, params string[] w)
                        {
                            try
                            {
                                return e.Invoke(e.MethodNamed(fn), on, w);
                            }
                            catch (Exception x) when (x is ArgumentException or InvalidOperationException) { return "NO " + x.Message; }
                        }
                        void Says(string what, string said, string want) => Check(what, said.Contains(want), said);
                        int Int(long at) => BitConverter.ToInt32(p.Read(at, 4), 0);
                        var f = e.Get(C("PlayerPuppet").Id).Fields;
                        Field F(string n) => f.First(x => x.Name == n);
                        Check("fields by name, those of its scripts too", F("place").Offset == 0x48 && F("entityID").Owner == "Entity" && F("kills").Via == 0x38 && Int(F("kills").In(p, me)) == 42 && Int(F("level").In(p, me)) == 3, string.Join(" ", f.Select(x => x.Name)));
                        RedScripts(e, p, me, Do);
                        Check("objects are found", e.Instances(C("PlayerPuppet").Id, 10).SequenceEqual(new[] { me }) && e.Living(new[] { C("Entity").Id })[C("Entity").Id] == 1 && e.Roots().Count == 5, e.Roots().Count + " systems");
                        Says("a value too many or too few", Do("Functions.Add", 0, "1", "2", "3"), "takes 1 to 2 values");
                        Says("one can be left out", Do("Functions.Add", 0, "2"), "1002");
                        Says("both", Do("Functions.Add", 0, "2", "3"), "5");
                        Says("short text", Do("Functions.Shout", 0, "hi"), "HI");
                        Says("long text", Do("Functions.Shout", 0, "hello there, a long sentence"), "HELLO THERE, A LONG SENTENCE");
                        Says("several answers", Do("Functions.Divide", 0, "17", "5", "out", "out"), "true, whole = 3, rest = 2");
                        Says("a list", Do("Functions.Total", 0, "[1, 2, 30]"), "33");
                        Says("written in the game's scripts", Do("PlayerPuppet.LevelUp", me, "2"), "5");
                        Check("one that never looks at its object needs none", e.MethodNamed("PlayerPuppet.Blind").Static && Do("PlayerPuppet.Blind", 0) == "77" && !e.MethodNamed("Entity.GetWorldYaw").Static);
                        Says("the wrong kind of object", Do("PlayerPuppet.LevelUp", e.Roots()[0].at, "2"), "is a function of PlayerPuppet");
                        Says("a choice that isn't there", Do("Functions.CreateStatModifier", 0, "Helth", "Additive", "1"), "Health");
                        var item = C("Item_Record");
                        var cards = e.Instances(item.Id, 10);
                        var g = e.Get(item.Id).Fields;
                        long Price(long c) => g.First(x => x.Name == "price").In(p, c);
                        Check("data entries by name", cards.Count == 3 && cards.Select(c => Int(Price(c))).OrderBy(x => x).SequenceEqual(new[] { 1, 250, 250 }) && g.Count == 7, string.Join(" ", g.Select(x => x.Name)));
                        long sword = cards.First(c => p.ReadPtr(c) == RedView.Tweak("Items.Sword"));
                        p.Write(Price(sword), 9);
                        Check("changing one leaves the other that shared its number", Now().Contains("sword 9/9 axe 250/250"), got);
                        string body = null;
                        var b = new AiTools.RedBody(e);
                        b.Put(new[] { 1f, 2, 3 });
                        Check("you are moved, looking the same way", Now().Contains("at 1.0 2.0 3.0 yaw 90"), got);
                        b.Move(new[] { 4f, 5, 6 });
                        Check("and again", Now().Contains("at 4.0 5.0 6.0 yaw 90") && b.Stand()[2] == 6 && b.Look()[0][1] == 1, body ?? got);
                    }
                    Check("everything is as it was after letting go", Now().Contains("sword 250/250 axe 250/250") && got.Contains("wrong 0"), got);
                    using (var p = Proc.Open(q))
                    {
                        var e = RedView.For(p);
                        Check("the scripts too", e.Original(e.Script("Hurt").Id) == null && e.Source(e.Script("Hurt").Id).Contains("amount * 2;") && e.Source(e.Script("Title").Id).Contains("\"nobody\"") && e.Invoke(e.MethodNamed("PlayerPuppet.Title"), e.You(), Array.Empty<string>()) == "\"nobody\"");
                    }
                    Now("l");
                    Now("m");
                    RedTools(q, Now);
                }
                finally { try { q.Kill(); } catch (InvalidOperationException) { } }
            }
        }
        /// <summary>The same through the tools an AI has: the words of a cheat.</summary>
        static void RedTools(Process q, Func<string, string> tell)
        {
            string got = null;
            string Now(string c = "x") => got = tell(c);
            using var ai = new Asked();
            {
                string Ask(string tool, params string[] with) => ai.Do(tool, with);
                void Is(string what, string said, params string[] has) => Check(what, has.All(said.Contains), said.Length > 900 ? said[..900] : said);
                string Make(string line) => ai.Make(line);
                void Off() => ai.Off();
                Is("attached", Ask("attach", "game=" + q.Id), "REDengine");
                Is("the values of a choice", Ask("class", "name=gamedataStatType"), "1 MaxSpeed");
                Is("an entry's fields are its data", Ask("class", "name=Item_Record"), "data+", "price: System.Int32");
                Is("entries by what the player reads", Ask("classes", "find=old kings"), "Items.Sword : Item_Record  \"Blade of the Old Kings\"");
                Is("a short one", Ask("classes", "find=hatchet"), "Items.Axe : ");
                Is("given by what the player reads", Ask("call", "function=TransactionSystem.GiveItemByTDBID", "with=[\"you\",\"hatchet\",\"1\"]"), "true");
                Is("what isn't there", Ask("call", "function=TransactionSystem.GiveItemByTDBID", "with=[\"you\",\"Items.Spoon\",\"1\"]"), "no entry \"Items.Spoon\"");
                Is("an entry by its checksum", Ask("object", $"at=<TDBID:{(uint)RedView.Tweak("Items.Axe"):X8}:09>"), "Items.Axe", "Hatchet");
                Is("its field", Ask("read", $"at=<TDBID:{(uint)RedView.Tweak("Items.Axe"):X8}:09>.price"), "price");
                Is("said with the object", Ask("object", "at=Items.Axe"), "\"Hatchet\"\n");
                Is("entries say their name", Ask("objects", "class=Item_Record"), "Items.Sword", "Items.Axe", "Old Sword");
                var on = Make("stat(\"MaxSpeed\", 2, \"times\")");
                Check("twice as fast", Now().Contains("speed 3.00") && got.Contains("mods 1"), on + " " + got);
                Off();
                Check("and back", Now().Contains("speed 1.50") && got.Contains("mods 0"), got);
                on = Make("stat(\"Health\", 500)");
                Check("more health", Now().Contains("health 600"), on + " " + got);
                Now("l");
                Now("m");
                Check("a loaded save starts afresh", Now().Contains("health 100"), got);
                Thread.Sleep(2600);
                Check("and gets it again", Now().Contains("health 600"), got);
                Off();
                Check("then it is gone", Now().Contains("health 100"), got);
                on = Make("during(\"GodModeSystem.AddGodMode\", \"GodModeSystem.RemoveGodMode\", \"you\", \"Immortal\", \"PCEngine\")");
                Check("a state while the cheat is on", Now().Contains("god 2"), on + " " + got);
                Off();
                Check("and not after", Now().Contains("god 0"), got);
                Is("the game says no", Make("during(\"GodModeSystem.AddGodMode\", \"GodModeSystem.RemoveGodMode\", \"you\", \"Immortal\", \"other\")"), "said no");
                Off();
                Make("act(\"TransactionSystem.GiveItemByTDBID\", \"you\", \"Items.money\", 50)");
                Check("something is given", Now().Contains("money 50 "), got);
                Off();
                on = Make("rewrite(\"PlayerPuppet.Hurt\", \"left -= amount;\", \"left += 1;\")");
                Check("only what can change", on.Contains("PlayerPuppet.Hurt, line 13: in these scripts"), on);
                Off();
                on = Make("rewrite(\"PlayerPuppet.Hurt\", \"left -= amount;\", \"left += amount;\"); rewrite(\"PlayerPuppet.Hurt\", \"amount * 2;\", \"amount * 0;\")");
                Is("a line of a script as a cheat", on + Ask("call", "function=PlayerPuppet.Hurt", "with=[\"9\",\"fire\"]") + Ask("source", "class=PlayerPuppet.Hurt"), "6", "left += amount", "amount * 0");
                Off();
                Is("and off", Ask("call", "function=PlayerPuppet.Hurt", "with=[\"9\",\"fire\"]") + Ask("change_source", "class=PlayerPuppet.Hurt", "restore=true"), "-12", "own version already");
                Make("always(\"PlayerPuppet.Hurt\", 77)");
                Is("a script always answers", Ask("call", "function=PlayerPuppet.Hurt", "with=[\"9\",\"fire\"]"), "77");
                Off();
                Is("until it is off", Ask("call", "function=PlayerPuppet.Hurt", "with=[\"9\",\"fire\"]"), "-12");
                Make("always(\"TransactionSystem.Cost\", 0)");
                Is("all of one name answer the same", Ask("call", "function=TransactionSystem.Cost", "with=[\"9\"]") + Ask("call", "function=TransactionSystem.Cost", "with=[\"Hero\"]") + ".", "00.");
                Off();
                Is("and are let go together", Ask("call", "function=TransactionSystem.Cost", "with=[\"9\"]") + Ask("call", "function=TransactionSystem.Cost", "with=[\"Hero\"]"), "10500");
                Is("a line is skipped", Make("skip(\"PlayerPuppet.Hurt\", \"amount * 2\")") + "=" + Ask("call", "function=PlayerPuppet.Hurt", "with=[\"9\",\"fire\"]"), "=6");
                Off();
                Is("two at once", Make("skip(\"PlayerPuppet.Hurt\", \"+= 1;\")") + Ask("source", "class=PlayerPuppet.Hurt"), "    // left += 1;", "    // i += 1;");
                Off();
                Is("and back", Ask("change_source", "class=PlayerPuppet.Hurt", "restore=true"), "own version already");
                Is("no such line", Make("skip(\"PlayerPuppet.Hurt\", \"mana\")"), "has no line with that");
                Off();
                Is("a place is remembered", Ask("lua", "text=spot()"), "Done");
                Ask("lua", "text=local t = 1");
                Now("l");
                Is("nobody plays", Make("stat(\"Health\", 5)"), "aren't in the game yet");
                Off();
                Now("m");
                Is("ready cheats", Ask("cheats"), "Nothing hurts you", "Fly through walls");
                Ask("detach");
                Check("nothing went wrong in the program", Now().Contains("wrong 0") && got.Contains("mods 0"), got);
            }
        }
        /// <summary>The scripts of the program as text, and changed while it runs.</summary>
        static void RedScripts(RedView e, Proc p, long me, Func<string, long, string[], string> call)
        {
            string Hurt(int n, string kind) => call("PlayerPuppet.Hurt", me, new[] { n + "", kind });
            ClassInfo C(string n) => e.Script(n) ?? e.Classes().First(c => c.Name == n);
            string Src(string n) => e.Source(C(n).Id);
            string Swap(string n, string old, string now)
            {
                var t = Src(n);
                return t.Contains(old) ? e.Rewrite(C(n).Id, t.Replace(old, now)) : "no " + old;
            }
            void Why(string what, string said, string want) => Check(what, said?.Contains(want) == true, said ?? "done");
            string[] want = { "// PlayerPuppet, line 12", "public func Hurt(amount: Int32, kind: CName) -> Int32 {", "  let i: Int32;", "  let left: Int32 = this.level;", "  if amount <= 0 {", "    return left;", "  }", "  switch kind {", "    case n\"fire\":", "      left = left - amount * 2;", "      break;", "    case n\"ice\":", "      left -= amount;", "      break;", "    default:", "      left = 0;", "  }", "  while i < 3 {", "    left += 1;", "    i += 1;", "  }", "  if left > 100 && amount != 5 {", "    return 100;", "  }", "  return left;", "}", "" };
            var hurt = Src("PlayerPuppet.Hurt");
            Check("a function reads like its script", hurt == string.Join("\n", want), hurt);
            var whole = Src("PlayerPuppet");
            Check("one that needs no object stands with its class", whole.Contains("public static func Worth(stat: gamedataStatType)") && whole.Contains("return stat == gamedataStatType.Health ? 10 : 2000;") && whole.StartsWith("class PlayerPuppet extends GameObject {\n  let place: Vector4;") && e.Methods(C("PlayerPuppet").Id).Any(m => m.Name == "Worth" && m.Static) && e.Methods(e.Classes().First(c => c.Name == "Functions").Id).All(m => m.Name != "Worth"), whole);
            Check("every script is searched", Src("?left -= amount").StartsWith("// 1 function has") && e.Script("?x") == null && e.Script("Nothing") == null);
            RedProof(e, 4);
            var one = p.Read(e.MethodNamed("PlayerPuppet.Hurt").Id + 0x80, 12);
            Check("it does what it says", Hurt(1, "fire") == "4" && Hurt(2, "ice") == "4" && Hurt(2, "x") == "3", Hurt(1, "fire"));
            Check("a number", Swap("PlayerPuppet.Hurt", "amount * 2", "amount * 20") == null && Hurt(1, "fire") == "-14", Hurt(1, "fire"));
            Check("a larger one needs a longer instruction", Swap("PlayerPuppet.Hurt", "left = 0;", "left = 500000;") == null && Hurt(5, "x") == "500003" && Hurt(6, "x") == "100" && Hurt(1, "fire") == "-14", Hurt(5, "x"));
            Check("a sign", Swap("PlayerPuppet.Hurt", "left -= amount", "left += amount") == null && Hurt(2, "ice") == "8", Hurt(2, "ice"));
            Check("a name", Swap("PlayerPuppet.Hurt", "n\"ice\"", "n\"Hero\"") == null && Hurt(2, "Hero") == "8" && Hurt(5, "ice") == "500003", Hurt(2, "Hero"));
            var off = Swap("PlayerPuppet.Hurt", "    left += 1;", "    // left += 1;");
            Check("a line is off", off == null && Hurt(2, "Hero") == "5" && Src("PlayerPuppet.Hurt").Contains("    // left += 1;"), off ?? Hurt(2, "Hero"));
            off = Swap("PlayerPuppet.Hurt", "let left: Int32 = this.level;", "// let left: Int32 = this.level;");
            Check("the first line too, and the text stays", off == null && Hurt(2, "Hero") == "2" && Src("PlayerPuppet.Hurt").Contains("  // let left: Int32 = this.level;"), off ?? Src("PlayerPuppet.Hurt"));
            Check("and on again", Swap("PlayerPuppet.Hurt", "// let left", "let left") == null && Swap("PlayerPuppet.Hurt", "// left += 1;", "left += 1;") == null && Hurt(2, "Hero") == "8", Hurt(2, "Hero"));
            Why("a name the game doesn't have", Swap("PlayerPuppet.Hurt", "n\"Hero\"", "n\"Zorro\""), "knows no name");
            Why("the wrong kind", Swap("PlayerPuppet.Hurt", "i < 3", "i < 3.5"), "Line 18: a whole number");
            Why("what was compiled in", Swap("PlayerPuppet.Hurt", "left > 100 &&", "amount > 100 &&"), "Line 22: in these scripts");
            Why("a sign that needs something else", Swap("PlayerPuppet.Hurt", "left > 100", "left + 100"), "doesn't work between");
            Why("too large", Swap("PlayerPuppet.Hurt", "i < 3", "i < 99999999999"), "too large");
            Check("none of it was done", Hurt(2, "Hero") == "8");
            var c = C("PlayerPuppet.Hurt");
            var line = SourcePanel.Changed(e, c);
            Check("the changes as a cheat", line?.Split("; rewrite(").Length == 3 && line.Contains("\"left = left - amount * 20;\")") && line.StartsWith("rewrite(\"PlayerPuppet.Hurt\", \"left = left - amount * 2;\""), line);
            Check("everything back", e.Rewrite(c.Id, e.Original(c.Id)) == null && e.Original(c.Id) == null && Src("PlayerPuppet.Hurt") == hurt && p.Read(e.MethodNamed("PlayerPuppet.Hurt").Id + 0x80, 12).SequenceEqual(one) && Hurt(1, "fire") == "4", Hurt(1, "fire"));
            Check("a line switched off in the whole class", Swap("PlayerPuppet", "left += 1;", "// left += 1;") == null && SourcePanel.Changed(e, C("PlayerPuppet")) == "skip(\"PlayerPuppet.Hurt\", \"left += 1;\")", SourcePanel.Changed(e, C("PlayerPuppet")));
            Swap("PlayerPuppet", "// left += 1;", "left += 1;");
            Check("a new text", Swap("PlayerPuppet.Title", "\"nobody\"", "\"a \\\"friend\\\" of everybody here\"") == null && call("PlayerPuppet.Title", me, Array.Empty<string>()) == "\"a \"friend\" of everybody here\"", call("PlayerPuppet.Title", me, Array.Empty<string>()));
            Check("a choice's name", Swap("PlayerPuppet.Worth", "gamedataStatType.Health", "gamedataStatType.Armor") == null && call("PlayerPuppet.Worth", 0, new[] { "Armor" }) == "10" && call("PlayerPuppet.Worth", 0, new[] { "Health" }) == "2000");
            Why("one it doesn't have", Swap("PlayerPuppet.Worth", "gamedataStatType.Armor", "gamedataStatType.Hunger"), "has no Hunger. It has ");
            Check("it is itself again", Swap("PlayerPuppet.Worth", "gamedataStatType.Armor", "gamedataStatType.Health") == null && e.Original(C("PlayerPuppet.Worth").Id) == null);
            var twice = e.MethodNamed("Functions.Twice");
            Check("one always answers", e.Always(twice, "7") == null && call("Functions.Twice", 0, new[] { "4" }) == "7" && Src("Functions.Twice").Contains("  return 7;"), call("Functions.Twice", 0, new[] { "4" }));
            Why("and says so", Swap("Functions.Twice", "return 7", "return 8"), "always answers the same now");
            Why("not a number", e.Always(e.MethodNamed("PlayerPuppet.Hurt"), "much"), "whole number");
            Check("and is let go", e.Always(twice, null, true) == null && call("Functions.Twice", 0, new[] { "4" }) == "2004");
            string Talk(string code)
            {
                try
                {
                    return e.Talk(code, me);
                }
                catch (Exception x) when (x is FormatException or ArgumentException or InvalidOperationException or NotSupportedException) { return "NO " + x.Message; }
            }
            void Says(string code, string said) => Check("console: " + code, Talk(code).Contains(said), Talk(code));
            Says("it.Hurt(1, n\"fire\") + 2 * 3", "10");
            Says("TransactionSystem.GiveItemByTDBID(it, Items.Axe, 1)", "true");
            Says("TransactionSystem.GiveItemByTDBID(it, \"Hatchet\", 1)", "true");
            Says("you.level; PlayerPuppet.Worth(gamedataStatType.Health)", "3\n10");
            Says("it.level = 4", "4");
            Says("it.level = 3; it.level == 3 && Twice(4) > 2000", "3\ntrue");
            Says("it.GetWorldPosition().Z", "5");
            Says("GetPlayer().level", "3");
            Says("TransactionSystem.Cost(4); TransactionSystem.Cost(n\"Hero\")", "5\n500");
            Says("TransactionSystem.Cost(4, 5)", "takes 1 value");
            Says("TransactionSystem.Better(Items.Sword)", "9");
            Says("Items.Axe.called; Items.Axe.price", "Axe\n250");
            Says("Items.Axe.price = 7; Items.Axe.price; Items.Sword.price", "7\n250");
            Says("Items.Axe.price = 250", "250");
            Says("Items.Bow.called", "nothing named Items");
            Says("it.Hurt(1)", "NO Hurt(int amount, CName kind) takes 2 values.");
            Says("it.luck[1]", "11");
            Says("it.luck[2]", "has 2 entries");
            Says("Shout(\"a;b\")", "\"A;B\"");
            Says("it.Hurt(1", "NO ) is missing");
            Says("it.nothing", "NO PlayerPuppet has no field nothing");
            Says("Nothing", "NO The game has nothing named Nothing");
            Says("it.weapon = you", "NO ");
            Says("(1 + 2) * -3; !true; \"a\" + \"b\"", "-9\nfalse\n\"ab\"");
            // what stays when PCEngine ended without letting go
            var gone = e.MethodNamed("Functions.Twice").Id;
            e.Always(twice, "9");
            var again = RedView.For(p);
            Check("a change another PCEngine left is known", again.Source(again.Script("Twice").Id).Contains("return 9;") && again.Original(again.Script("Twice").Id)?.Contains("PlayerPuppet.Worth") == true, again.Source(again.Script("Twice").Id));
            Check("and can go back", again.Rewrite(again.Script("Twice").Id, again.Original(again.Script("Twice").Id)) == null && call("Functions.Twice", 0, new[] { "4" }) == "2004", call("Functions.Twice", 0, new[] { "4" }));
            e.Always(twice, null, true);
            Swap("PlayerPuppet.Hurt", "amount * 2", "amount * 9");
            Swap("PlayerPuppet.Title", "\"nobody\"", "\"left behind\"");
        }
        static void RedProof(RedView e, int least)
        {
            var clock = Stopwatch.StartNew();
            var (n, l, bad) = e.Proof(6);
            Check("every script comes apart and together again", bad.Count == 0 && n >= least, $"{n:N0} functions, {l:N0} lines switched off, {bad.Count} wrong {string.Join("; ", bad.Take(5))} in {clock.Elapsed.TotalSeconds:0.0} s");
        }
        static void RedLive(Proc p)
        {
            var clock = Stopwatch.StartNew();
            var e = RedView.For(p);
            Check("the engine is recognised", e != null, $"{e?.About}, {clock.ElapsedMilliseconds} ms");
            var b = new AiTools.RedBody(e);
            var from = b.Stand();
            var look = b.Look();
            Check("where you are and look", from.Length == 3 && look.All(v => Math.Abs(v.Sum(x => x * x) - 1) < 0.01), $"{Flight.Say(from)} ahead {Flight.Say(look[0])}");
            var at = (float[])from.Clone();
            at[2] += 30;
            b.Put(at);
            clock.Restart();
            int n = 0;
            while (clock.ElapsedMilliseconds < 3000)
            {
                var d = Flight.Step(k => k == 0x57, () => look, 20, 1f / 60);
                for (int i = 0; i < 3; i++)
                    at[i] += d[i];
                look = b.Move(at);
                n++;
            }
            var now = b.Stand();
            double off = Math.Sqrt(now.Zip(at, (x, y) => (x - y) * (x - y)).Sum());
            Check("flying keeps up with the game", n > 60 && off < 1, $"{n / 3.0:0} steps a second, {off:0.00} m from where it should be, {Math.Sqrt(now.Zip(from, (x, y) => (x - y) * (x - y)).Sum()):0} m flown");
            b.Put(from);
            Thread.Sleep(1500);
            var back = b.Stand();
            Check("back on the ground", Math.Abs(back[2] - from[2]) < 1, Flight.Say(back));
            Check("alive", b.Alive);
            RedProof(e, 30000);
        }
    }
}
