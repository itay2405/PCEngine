using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>A program laid out like one of Capcom's games, in four versions of their type database.</summary>
        static void ReTest(bool x64)
        {
            if (!x64)
            {
                Check("only 64-bit RE Engine games are read", true);
                return;
            }
            foreach (var version in new[] { 67, 69, 71, 81 })
            {
                using var q = Process.Start(new ProcessStartInfo(Path.Combine(Built, "practice", "Re64.exe"), version.ToString()) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                try
                {
                    void Is(string what, bool ok, string more = "") => Check($"{version}: {what}", ok, more);
                    Is("it starts", q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).Result == "ready");
                    string Do(string c)
                    {
                        q.StandardInput.WriteLine(c);
                        q.StandardInput.Flush();
                        return q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).Result;
                    }
                    using var p = Proc.Open(q);
                    var clock = Stopwatch.StartNew();
                    var e = Engines.For(p, out var why) as ReView;
                    Is("the engine is recognised", e != null, e?.About ?? why);
                    if (e == null)
                        continue;
                    Likely(p, e, "100", "PracticeHero.Health", (n, ok, more) => Is(n, ok, more));
                    var all = e.Classes();
                    var hero = all.First(c => c.Name == "app.PracticeHero");
                    var k = e.Get(hero.Id);
                    Is("classes with their parents", all.Count > 60000 && all.First(c => c.Name == "app.PracticeBoss").Parent == "app.PracticeHero" && all.Any(c => c.Name == "app.PracticeHero.Mood" && c.Parent == "System.Enum"), $"{all.Count} in {clock.Elapsed.TotalSeconds:0.0} s");
                    Field F(string n) => k.Fields.FirstOrDefault(f => f.Name == n);
                    Is("fields", string.Join(" ", k.Fields.Select(f => $"{GameMethod.Short(f.Type)} {f.Name}:{(f.Static ? "s" : "")}{f.Offset:X}")) == "float Health:10 int Gold:14 bool Guarded:18 app.PracticeHero.Mood Mood:1C via.vec3 Place:20 string Title:30 app.PracticeHero Target:38 int Hits:40 app.PracticeHero _Instance:s0 int Best:s8".Replace("app.PracticeHero.Mood ", GameMethod.Short("app.PracticeHero.Mood") + " ").Replace("via.vec3", GameMethod.Short("via.vec3")).Replace("app.PracticeHero ", GameMethod.Short("app.PracticeHero") + " "), string.Join(" ", k.Fields.Select(f => $"{GameMethod.Short(f.Type)} {f.Name}:{(f.Static ? "s" : "")}{f.Offset:X}")));
                    long at = p.ReadPtr(F("_Instance").At);
                    Is("the one the game keeps", e.ClassAt(at) == hero.Id && p.F32(at + F("Health").Offset) == 100 && p.I32(F("Best").At) == 7);
                    var there = e.Instances(hero.Id, 9);
                    Is("every hero, the boss too", there.Count == 2 && there.Contains(at) && there.Any(o => e.Get(e.ClassAt(o)).Name == "app.PracticeBoss"), $"{there.Count}");
                    Is("its text", e.Handle(p.ReadPtr(at + F("Title").Offset))?.text == "Knight");
                    Is("where to start", e.Roots() is var roots && roots.Count == 1 && roots[0] == ("PracticeHero", at));
                    Is("names of values", e.Word(F("Mood").Names, 2, 4) == "Beaten" && e.Word(F("Mood").Names, 9, 4) == null, e.Word(F("Mood").Names, 2, 4));
                    var ms = e.Methods(hero.Id);
                    GameMethod M(string n) => ms.First(m => m.Name == n);
                    var signs = string.Join(" ", ms.Select(m => m.Sign));
                    string S(string t) => GameMethod.Short(t);
                    Is("functions with their values", signs == $"TakeHit(int amount, float weak) Heal(float by) IsGuarded() Where(float ahead) Move({S("via.vec3")} to) Nearest({S("app.PracticeHero")} skip) Add(int a, int b) OnScream()", signs);
                    Is("what they give back", M("TakeHit").Result == "int" && M("Heal").Result == "void" && M("Where").Result == S("via.vec3") && M("Add").Static && M("OnScream").Abstract && M("OnScream").Code == 0);
                    clock.Restart();
                    var names = e.CodeNames();
                    Is("names by address", names.GetValueOrDefault(M("TakeHit").Code)?.EndsWith("PracticeHero.TakeHit") == true && names.Count == 10 && e.MethodAt(M("TakeHit").Code)?.Sign == M("TakeHit").Sign && e.MethodAt(M("Heal").Code) == null /* the boss has the same one */, $"{names.Count} in {clock.Elapsed.TotalSeconds:0.0} s: {string.Join(" ", names.Values)}");
                    Is("by name", e.MethodNamed("PracticeHero.Nearest")?.Id == M("Nearest").Id);
                    var h0 = Do("x");
                    var patch = new Patch(p, M("TakeHit").Code, new byte[] { 0x31, 0xC0, 0xC3 });
                    patch.Apply();
                    var h1 = Do("h");
                    patch.Undo();
                    var h2 = Do("h");
                    Is("changing its code changes the game", h0 == "100 0 0" && h1 == "100 0 0" && h2 == "85 1 15", $"{h0}, {h1}, {h2}");
                }
                finally { try { q.Kill(); } catch (InvalidOperationException) { } }
            }
        }
    }
}
