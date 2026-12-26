using System;
using System.IO;
using System.Linq;

namespace PCEngine
{
    static partial class SelfTest
    {
        static Analysis Whole(string file)
        {
            var s = new Still(file);
            return Analysis.Run(s.Module, s.Image, s.Is64, known: Pdb.Read(file, s.Module));
        }
        /// <summary>Two versions of a program: which function became which. The names both give their functions are kept back and used to check the answers. TWINS=old|new for files of one's own.</summary>
        static void TwinsTest()
        {
            var dir = Path.Combine(Built, "practice");
            var own = Environment.GetEnvironmentVariable("TWINS")?.Split('|');
            foreach (var (old, now, least) in own != null ? new[] { (own[0], own[1], 0.0) } : new[] { ("Practice64.exe", "next/Practice64.exe", 1.0), ("Practice32.exe", "next/Practice32.exe", 1.0) })
            {
                var a = Whole(own != null ? old : Path.Combine(dir, old));
                var b = Whole(own != null ? now : Path.Combine(dir, now));
                var t = new Twins(a, b, false);
                int asked = 0, right = 0, none = 0, unsure = 0;
                var lost = new System.Collections.Generic.List<string>();
                var wrong = new System.Collections.Generic.List<string>();
                var places = b.Exports.Where(e => b.IsCode(e.Key)).GroupBy(e => e.Value).ToDictionary(g => g.Key, g => g.First().Key);
                foreach (var (at, name) in a.Exports)
                    if (a.IsCode(at) && places.TryGetValue(name, out var goal) && t.OfThen(a.Base + at) is { } p)
                    {
                        asked++;
                        if (p.Now == goal)
                            right++;
                        else if (p.Now < 0)
                        {
                            none++;
                            lost.Add(name + " " + (a.Function(a.Base + at) is var f ? f.end - f.start : 0) + "/" + (b.Function(b.Base + goal) is var h ? h.end - h.start : 0));
                        }
                        else if (!p.Sure)
                            unsure++;
                        else
                            wrong.Add($"{name}: {(b.Exports.TryGetValue(p.Now, out var n) ? n : p.Now.ToString("X"))} ({p.How}, {p.Alike:0.00})");
                    }
                var said = $"{Path.GetFileName(old)}: {a.Starts.Length:N0} and {b.Starts.Length:N0} functions; same {t.Count(Twins.State.Same):N0}, changed {t.Count(Twins.State.Changed):N0}, new {t.Count(Twins.State.New):N0}, gone {t.Count(Twins.State.Gone):N0}; of {asked} with a name {right} right, {wrong.Count} wrong, {unsure} guessed wrong and said to be unsure, {none} not found; read in {a.Took.TotalSeconds:0.0} and {b.Took.TotalSeconds:0.0} s, compared in {t.Took.TotalSeconds:0.0} s";
                if (own == null)
                {
                    // the version after that one has two functions with other numbers, and one less: exactly that is said
                    Check("nothing but the new function is new", t.Count(Twins.State.Changed) == 0 && t.Count(Twins.State.New) == 1 && t.Count(Twins.State.Gone) == 0, said);
                    var c = Whole(Path.Combine(dir, now.Replace("next", "later")));
                    var u = new Twins(b, c, false);
                    var l = u.All.Where(p => p.Is == Twins.State.Changed).Select(u.What).ToList();
                    Check("what changed is told", l.Count == 2 && l.Contains("1.5 \u2192 2.25") && l.Any(x => x.Contains("dec") && x.Contains("3")) && u.Count(Twins.State.Gone) == 1 && u.Count(Twins.State.New) == 0, string.Join(" / ", l) + $"; {u.Count(Twins.State.Gone)} gone, {u.Count(Twins.State.New)} new");
                    long Of(Analysis x, string n) => x.Base + x.Exports.First(e => e.Value == n).Key;
                    Check("a variable is found in the next version", u.Place(Of(b, "g_world")) == Of(c, "g_world"), u.Place(Of(b, "g_world")).ToString("X"));
                    var ch = u.All.First(p => p.Is == Twins.State.Changed && u.What(p).StartsWith("1.5"));
                    var rows = u.Side(ch);
                    Check("and every line of a function", rows.Count > 5 && rows.All(r => !r.Old || u.Place((long)r.Then.IP) == (r.New ? (long)r.Now.IP : 0)));
                }
                Check("functions found again in another version", asked > 0 && wrong.Count == 0 && right >= least * asked || own != null, said + "\n" + string.Join("\n", wrong.Take(40)));
                if (own != null)
                    Console.WriteLine(said + "\n  " + string.Join("\n  ", wrong.Take(own.Length > 2 ? 9999 : 40)) + "\n  lost: " + string.Join(" ", lost.Take(60)) + "\n  " + string.Join("\n  ", t.All.Where(p => p.Is == Twins.State.Changed).Take(400).Select(p => $"~ {p.Then:X} {p.Now:X} {p.Alike:0.00} {p.Lines} | {t.What(p)} | {p.How}" + (Environment.GetEnvironmentVariable("WIDE") != null ? "\n" + string.Join("\n", t.Side(p).Where(r => !r.Same).Take(6).Select(r => $"      {(r.Old ? r.Then : "")}   |   {(r.New ? r.Now : "")}")) : ""))));
            }
        }
    }
}
