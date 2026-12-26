using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>The practice game on .NET Framework and on .NET 8: every class, field, function and object it really has.</summary>
        static void NetTest(bool x64)
        {
            foreach (var kind in new[] { "net48", "net8.0", "one" /* packed as one file */ })
            {
                if (kind == "one" && !File.Exists(Path.Combine(Built, "practice", kind + (x64 ? "-x64" : "-x86"), "PracticeNet.exe")))
                {
                    log.WriteLine("-- one: not built");
                    continue;
                }
                log.WriteLine("-- " + kind);
                using var q = Process.Start(new ProcessStartInfo(Path.Combine(Built, "practice", kind + (x64 ? "-x64" : "-x86"), "PracticeNet.exe")) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                try
                {
                    Check("it starts", q.StandardOutput.ReadLine() == "ready");
                    string Do(string c)
                    {
                        q.StandardInput.WriteLine(c);
                        q.StandardInput.Flush();
                        return q.StandardOutput.ReadLine();
                    }
                    using var p = Proc.Open(q);
                    var clock = Stopwatch.StartNew();
                    var e = Engines.For(p, out var why) as NetView;
                    Check("the engine is recognised", e != null, e?.Title ?? why);
                    if (e == null)
                        continue;
                    Likely(p, e, "100", "Player.Health", (n, ok, more) => Check(n, ok, more));
                    foreach (var (n, who) in new[] { ("64103", "Backpack.slots[Rope].count"), ("64107", "Backpack.many[Rope]"), ("64101", "Weapon.ammo") })
                        Likely(p, e, n, who, (what, ok, more) => Check("in a list: " + what, ok, more));
                    var cs = e.Classes();
                    ClassInfo C(string n) => cs.FirstOrDefault(c => c.Name == "Arena." + n);
                    Check("classes", new[] { "Player", "Enemy", "Body", "Mood" }.All(n => C(n) != null) && C("Player").Parent == "Arena.Body", $"{cs.Count} in {clock.Elapsed.TotalSeconds:0.0} s");
                    var k = e.Get(C("Player").Id);
                    Field F(string n) => k.Fields.FirstOrDefault(f => f.Name == n);
                    long at = F("Current") is { At: not 0 } cur ? p.ReadPtr(cur.At) : 0;
                    Check("a static field leads to the player", at != 0 && e.ClassAt(at) == C("Player").Id, at.ToString("X"));
                    if (at == 0)
                        continue;
                    Check("fields have their values", p.I32(at + F("Health").Offset) == 100 && p.F32(at + F("Speed").Offset) == 4.5f && BitConverter.ToDouble(p.Read(at + F("Gold").Offset, 8)) == 250 && p.I32(F("Deaths").At) == 2, $"health at {F("Health").Offset:X}");
                    Check("a text is read", e.Handle(p.ReadPtr(at + F("Name").Offset))?.text == "Hero");
                    Check("a value has its name", F("Mood").Names != 0 && e.Word(F("Mood").Names, 40, 4) == "Asleep");
                    Check("live objects", e.Instances(C("Enemy").Id, 50) is { Count: > 0 } l && l.Contains(p.ReadPtr(at + F("Target").Offset)) && e.Instances(C("Player").Id, 5).SequenceEqual(new[] { at }));
                    Check("and of what is built on it", e.Instances(C("Body").Id, 50) is var kin && kin.Contains(at) && kin.Count == e.Instances(C("Enemy").Id, 50).Count + 1, kin.Count + "");
                    var m = e.Methods(C("Player").Id);
                    var hurt = m.FirstOrDefault(x => x.Name == "Hurt");
                    Check("functions with their values", hurt?.Sign == "Hurt(int amount, float weak)" && hurt.Result == "int" && m.Any(x => x.Name == "Die" && x.Sign == "Die(string why)"), hurt?.Sign ?? "none");
                    long code = e.Compile(hurt);
                    Check("a function's code", code != 0 && e.CodeAt(code + 3) is { } f && f.start == code && f.end > code + 20 && f.name == "Player.Hurt", code.ToString("X"));
                    Check("by its name", e.MethodNamed("Arena.Player.Hurt")?.Id == hurt.Id && e.MethodNamed("player:hurt")?.Id == hurt.Id);
                    var names = e.CodeNames();
                    Check("all functions by name", names.GetValueOrDefault(code) == "Player.Hurt", names.Count.ToString());
                    Check("by its address", e.MethodAt(code)?.Sign == hurt.Sign);
                    if (kind == "one")
                    {
                        string said = null;
                        try
                        {
                            e.Invoke(e.MethodNamed("Arena.Asked.Foe"), 0, new[] { "null" });
                        }
                        catch (NotSupportedException x) { said = x.Message; }
                        Check("calls say why they can't be", said?.Contains("packed as one file") == true, said);
                    }
                    else
                    {
                        string Ask(string f, long on, params string[] with)
                        {
                            try
                            {
                                return e.Invoke(e.MethodNamed(f), on, with);
                            }
                            catch (Exception x) when (x is NotSupportedException or InvalidOperationException or TimeoutException) { return x.GetType().Name[0] + ": " + x.Message; }
                        }
                        void Says(string what, string got, string want) => Check(what, got == want, got);
                        Says("a call arrives on the thread of the window", Ask("Arena.Screen.RightThread", 0), "true");
                        Says("a slow one is waited for, and not called twice", Ask("Arena.Screen.Slow", 0), "1");
                        var made = Convert.ToInt64(Ask("Arena.Tidying.Fresh", 0), 16);
                        var stage = e.Instances(C("Stage").Id, 2)[0];
                        var round = stage + e.Get(C("Stage").Id).Fields.First(x => x.Name == "Round").Offset;
                        var looks = new Shapes(p, e);
                        var (named, bare) = (Ways.To(looks, p, round), Ways.Follow(looks, p, made + e.Get(C("Enemy").Id).Fields.First(x => x.Name == "Health").Offset));
                        Check("the only one of its class gives a name", named?.ToString() == "@Arena.Stage.Round", $"{named}");
                        Ask("Arena.Tidying.Tidy", 0);
                        Check(".NET moved both", bare != null && p.ReadPtr(bare.Offset) != made && e.Instances(C("Stage").Id, 2) is [var elsewhere] && elsewhere != stage, $"{made:X} {stage:X}");
                        Check("what was kept went along", bare != null && p.I32(bare.Resolve(p)) == 501, $"{bare}");
                        var from = Ways.Begin(looks, p, new[] { "Arena", "Stage", "Round" });
                        Check("and the name leads to where it is now", from.at != 0 && p.I32(from.at + round - stage) == 7, $"{from.at:X}");
                        Says("a call finds an object by its address from before", Ask("Arena.Tidying.Health", 0, made.ToString("X")), "501");
                        long Hero() => e.Instances(C("Player").Id, 1)[0];
                        var turn = Stopwatch.StartNew();
                        Says("calls a function with text, a word and yes or no", Ask("Arena.Asked.Greet", 0, "\"you, there\"", "Angry", "yes"), "\"HELLO you, there, Angry\"");
                        log.WriteLine($"     first call {turn.ElapsedMilliseconds} ms");
                        turn.Restart();
                        Says("with a position", Ask("Arena.Asked.Step", 0, "1.5, 4, 7", "0.5"), "2, 3.5, 8");
                        log.WriteLine($"     next call {turn.ElapsedMilliseconds} ms");
                        Says("large numbers", Ask("Arena.Asked.Half", 0, "9007199254740993"), "4503599627370496");
                        var foe = Ask("Arena.Asked.Foe", 0, Hero().ToString("X"));
                        Check("with an object, giving one back", long.TryParse(foe, System.Globalization.NumberStyles.HexNumber, null, out var fa) && e.ClassAt(fa) == C("Enemy").Id, foe);
                        Says("with none", Ask("Arena.Asked.Foe", 0, "null"), "null");
                        Says("on an object", Ask("Arena.Player.Hurt", Hero(), "20", "1.5"), "27");
                        Check("the game has it", Do("hp").Contains("73"), Do("hp"));
                        Says("the game's own error comes back", Ask("Arena.Asked.Fail", 0, "3"), "I: The game answered with an error: InvalidOperationException. no 3 left");
                        Says("a wrong value is told", Ask("Arena.Asked.Half", 0, "many"), "N: \"many\" doesn't fit n, which is a Int64.");
                        Check("a wrong object too", Ask("Arena.Asked.Foe", 0, fa.ToString("X")).StartsWith("N: ") && Ask("Arena.Player.Hurt", fa, "1", "1").StartsWith("N: That object isn't a Player") && Ask("Arena.Asked.Foe", 0, "12345670").StartsWith("N: There is no object"));
                        var unused = e.MethodNamed("Arena.Asked.Unused");
                        Check("one the game never ran is compiled to be read", unused.Code == 0 && e.Compile(unused) is var ua and not 0 && e.CodeAt(ua)?.name == "Asked.Unused", unused.Code.ToString("X"));
                        for (int i = 0; i < 40; i++)
                            Ask("Arena.Asked.Greet", 0, "x", "Calm", "no");
                        Check("and the game is well", !q.HasExited && Do("hp").StartsWith("73 "));
                        Do("heal");
                    }
                    at = e.Instances(C("Player").Id, 1)[0]; // it may have moved
                    p.Write(at + F("Health").Offset, 1000);
                    Check("the game uses what was written", Do("hurt") == "973 2"); // 20 * 1.5 - 3
                }
                finally { try { q.Kill(); } catch (InvalidOperationException) { } }
            }
        }
    }
}
