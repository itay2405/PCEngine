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
            if (!x64) { Check("only 64-bit Unreal games are read", true); return; }
            using var q = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "..", "practice", "Unreal64.exe")) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                Check("it starts", q.StandardOutput.ReadLine() == "ready"); string Do(string c) { q.StandardInput.WriteLine(c); q.StandardInput.Flush(); return q.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).Result; }
                using var p = Proc.Open(q); var e = Engines.For(p, out var why) as UnrealView; Check("the engine is recognised", e != null, e?.Title ?? why + " " + Unreal.Why); if (e == null) return; var u = e.U;
                var hero = e.Classes().First(c => c.Name == "PracticeHero"); var k = e.Get(hero.Id); long at = e.Instances(hero.Id, 9).FirstOrDefault(o => u.NameOf(o) == "PracticeHero_1"); int Off(string n) => k.Fields.First(f => f.Name == n).Offset; Check("the hero and its fields", at != 0 && p.F32(at + Off("Health")) == 100 && p.I32(at + Off("Gold")) == 250);
                var ms = e.Methods(hero.Id); GameMethod M(string n) => ms.FirstOrDefault(m => m.Name == n); Check("functions with their values", string.Join(" ", ms.Select(m => m.Sign)) == "TakeHit(int Amount, float Weak) Heal(double By) IsGuarded() Rename(string NewTitle) Where(float Ahead) Nearest(PracticeHero Skip) GetGold() RestoreMaxStat(EPracticeStat Stat) OnScream()", string.Join(" ", ms.Select(m => m.Sign)));
                Check("what they give back", M("TakeHit").Result == "int" && M("Heal").Result == "void" && M("IsGuarded").Result == "bool" && M("Where").Result == "Vector" && M("Nearest").Result == "PracticeHero"); var add = e.MethodNamed("PracticeLibrary.Add"); Check("one without an object", add?.Static == true && !M("Heal").Static);
                var codes = ms.Where(m => m.Name is not ("GetGold" or "OnScream")).Append(add).Select(m => (m, at: e.Compile(m))).ToList(); Check("each has its own code, not the thunk", codes.All(c => p.IsCode(c.at) && !c.m.Wrapper) && codes.Select(c => c.at).Distinct().Count() == codes.Count, string.Join(" ", codes.Select(c => $"{c.m.Name} {c.at - p.Main.Base:X}{(c.m.Wrapper ? " wrapper" : "")}")));
                Check("one built into its thunk", e.Compile(M("GetGold")) != 0 && M("GetGold").Wrapper); Check("a Blueprint one has none", e.Compile(M("OnScream")) == 0); var names = e.CodeNames(); Check("by address", codes.All(c => names.GetValueOrDefault(c.at) == c.m.Owner + "." + c.m.Name && e.MethodAt(c.at)?.Id == c.m.Id), $"{names.Count}"); Check("thunks have names too", names.ContainsValue("PracticeHero.execTakeHit") && names.ContainsValue("PracticeLibrary.execAdd"));
                string Call(string n, params string[] a) { try { return e.Invoke(n == "Add" ? add : M(n), n == "Add" ? 0 : at, a); } catch (Exception x) when (x is NotSupportedException or TimeoutException or BadAddress) { return x.Message; } }
                Check("calls it", Call("TakeHit", "10", "2.5") is var r1 && r1 == "25" && Do("x").StartsWith("75 1 "), r1); Check("an answer made of numbers", Call("Where", "2") is var r2 && r2 == "X 12.5, Y 20, Z 30", r2); Check("yes or no", Call("IsGuarded") is var r3 && r3 == "false", r3); Check("an object", Call("Nearest", "null") is var r4 && r4 == p.ReadPtr(at + Off("Target")).ToString("X"), r4);
                Check("a text", Call("Rename", "\"Sir Lag\"") is var r5 && r5 == "Done." && Do("x").EndsWith(" Sir Lag"), r5); Check("without an object", Call("Add", "4", "5") is var r6 && r6 == "17", r6); Check("a Blueprint one", Call("OnScream") is var r7 && r7 == "Done." && Do("x").StartsWith("75 101 "), r7); Check("nonsense is refused", Call("TakeHit", "ten", "1").Contains("doesn't fit") && Call("Nearest", "1234").Contains("is an object"));
                Field Fd(string n) => k.Fields.First(f => f.Name == n); Check("a value from a list by its name", Fd("Mood").Type == "EPracticeStat" && e.Word(Fd("Mood").Names, 3, 1) == "E_STAMINA_CURRENT" && e.Valued(Fd("Mood").Names, "e_health_max") == 2, Fd("Mood").Type); Check("a name by its text", e.Word(Fd("Tag").Names, p.I32(at + Off("Tag")), 4) == "Knight_Tag"); Check("a list's names go to functions", Call("RestoreMaxStat", "E_STAMINA_CURRENT") == "true" && Call("RestoreMaxStat", "Luck").Contains("one of: None, E_HEALTH_CURRENT"), Call("RestoreMaxStat", "Luck"));
                string In(string f) { var h = e.Holds(at + Off(f), Fd(f)); return h == null ? "nothing" : string.Join(" ", h.All(9).SelectMany(x => h.Parts.Select(y => x.name + (y.Name == "" ? "" : "." + y.Name) + "=" + Values.Show(y.Kind, p.Read(x.at + y.Offset, Values.Size(y.Kind, 8)))))); } Check("a list, one of structures and a map with a gap", (In("Bag"), In("Way"), In("Stats")) == ("0=3 1=5", "0.X=1 0.Y=2 0.Z=3 1.X=4 1.Y=5 1.Z=6", "E_HEALTH_MAX=100 E_STAMINA_MAX=80"), In("Bag") + " | " + In("Way") + " | " + In("Stats"));
                var ideas = Cheats.Find(e).Select(i => i.Line).ToList(); Check("cheats every Unreal game has", ideas.Contains("times(\"PlayerController.Pawn.CustomTimeDilation\", 1.5)") && ideas.Contains("others(\"Pawn\", \"CustomTimeDilation\", 0)"), string.Join(" / ", ideas)); Check("refills from a stat list, no poison", ideas.Count(i => i.StartsWith("keep(")) == 2 && ideas.Any(i => i.EndsWith("\"RestoreMaxStat\", \"E_STAMINA_CURRENT\")")), string.Join(" / ", ideas.Where(i => i.StartsWith("keep("))));
                Check("damage is offered for you and for the others", ideas.Contains("damage(\"PracticeHero.TakeHit\", 0, 1)") && ideas.Contains("damage(\"PracticeHero.TakeHit\", 1, 1000)"), string.Join(" / ", ideas.Where(i => i.StartsWith("damage"))));
                string Hit(Hits.Amount what, double you, double others, long who, string fn, params string[] with) { var x = new Hits(p, e.Compile(M(fn)), what, you, others); x.Player(who); x.Set(true); try { return Call(fn, with); } finally { x.Set(false); } }
                var dmg = Hits.Of(e, true, M("TakeHit")); Check("which value is the damage", dmg is { Slot: 1, Kind: Kind.Int32, Name: "Amount" }, dmg?.ToString()); var hs = new[] { Hit(dmg, 0, 3, at, "TakeHit", "2", "2.5"), Hit(dmg, 0, 3, 0, "TakeHit", "2", "2.5"), Hit(new(2, 0, -1, Kind.Float, "Weak"), 2, 1, at, "TakeHit", "2", "2.5"), Call("TakeHit", "2", "2.5") }; Check("none for you, more for others", string.Join(" ", hs) == "1 15 10 5" /* a hit takes 1 at least */, string.Join(" ", hs));
                var a = Analysis.Run(p, p.Main); var hurt = codes[0].at; var patch = new Patch(p, hurt, new byte[] { 0xB8, 0, 0, 0, 0, 0xC3 }); var h0 = Do("x"); patch.Apply(); var h1 = Do("h"); patch.Undo(); var h2 = Do("h"); Check("changing its code changes the game", h1.Split(' ')[0] == h0.Split(' ')[0] && h2.Split(' ')[0] != h1.Split(' ')[0], $"{h0} | {h1} | {h2}");
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
    }
}
