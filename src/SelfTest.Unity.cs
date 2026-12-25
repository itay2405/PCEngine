using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    public static partial class SelfTest
    {
        /// <summary>--selftest unity "kind|dll|data|name": reads the classes and functions of an installed Unity game, whose runtime runs in a small host without the game.</summary>
        static void UnityTest(string what)
        {
            var w = what.Split('|'); log.WriteLine("-- " + w[3] + ", " + w[0]); using var q = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "..", "practice", "Host64.exe"), $"{w[0]} \"{w[1]}\" \"{w[2]}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                string l; do l = q.StandardOutput.ReadLine(); while (l != null && l.StartsWith("WARNING")); if (l?.StartsWith("ready") != true) { Check("the runtime starts", false, l ?? "nothing"); return; } _ = System.Threading.Tasks.Task.Run(() => { while (q.StandardOutput.ReadLine() != null) { } }); var clock = Stopwatch.StartNew(); double last = 0; string T() { var s = $"{clock.Elapsed.TotalSeconds - last:0.0} s"; last = clock.Elapsed.TotalSeconds; return s; }
                using var p = Proc.Open(q); if (Engines.For(p, out var why) is not UnityView e) { Check("the engine is recognised", false, why); return; } var cs = e.Classes(); var own = cs.Where(c => !UnityView.Library(c.Module)).ToList(); Check("classes", cs.Count > 1000 && own.Count > 50, $"{own.Count} of the game's own, {cs.Count} in all, {T()}");
                var names = e.CodeNames(); if (w[0] == "il2cpp") Check("functions by name", names.Count > own.Count, $"{names.Count}, {names.Values.Count(n => n.StartsWith("Shared"))} shared, {T()}: {string.Join(", ", names.Values.Where(n => !n.StartsWith("Shared")).Take(3))}");
                T(); var ideas = Cheats.Find(e, x64: p.Is64); var all_ = e.Names(); Check("cheats by name", all_.Count > own.Count, $"{ideas.Count} from {all_.Count} names, {T()}: {string.Join(" | ", ideas.Take(400).GroupBy(i => i.Group).Select(g => g.Key + ": " + string.Join("; ", g.Take(4).Select(i => i.Title + " <" + i.Where + ">"))))}"); var some = own.Where(c => !c.Name.Contains('<') && !c.Name.Contains('`')).OrderBy(c => c.Name.GetHashCode() * 0).Where((_, i) => i % Math.Max(1, own.Count / 12) == 0).Take(12).ToList(); int fs = 0, ms = 0; GameMethod show = null; foreach (var c in some) { fs += e.Get(c.Id).Fields.Count; var m = e.Methods(c.Id); ms += m.Count; show ??= m.FirstOrDefault(x => x.Takes.Count > 1 && x.Returns != "System.Void"); } Check("fields and functions of a class", ms > 0, $"{fs} fields, {ms} functions in {some.Count} classes, {T()}{(show == null ? "" : ": " + show.Result + " " + show.Owner + "." + show.Sign)}");
                var twins = cs.GroupBy(c => (c.Name, c.Module)).Count(g => g.Count() > 1); Check("classes are told apart by name", twins * 100 < cs.Count, $"{twins} of {cs.Count} names stand for more than one");
                if (cs.FirstOrDefault(c => c.Name == "System.Convert") is { } conv && e.Methods(conv.Id).FirstOrDefault(m => m.Name == "ToInt32" && m.Takes.Count == 1 && m.Takes[0].type == "System.Boolean") is { } asks) { var said = ""; try { said = e.Invoke(asks, 0, new[] { "maybe" }); } catch (NotSupportedException x) { said = x.Message; } Check("nonsense isn't taken for a no", said.Contains("doesn't fit"), said); }
                GameMethod F(string n) => e.MethodNamed(n); foreach (var (n, given, want) in new[] { ("System.Math.Max", new[] { "3", "9" }, "9"), ("System.String.Concat", new[] { "\"ab\"", "\"cd\"" }, "\"abcd\""), ("System.Int32.Parse", new[] { "12x" }, "error"), ("System.Single.Parse", new[] { "2.5" }, "2.5"), ("System.Char.IsDigit", new[] { "55" }, "true") })
                {
                    var all = cs.Where(c => c.Name == n[..n.LastIndexOf('.')]).SelectMany(c => e.Methods(c.Id)).Where(x => x.Static && x.Name == n[(n.LastIndexOf('.') + 1)..] && x.Takes.Count == given.Length && !x.Generic).ToList(); var m = all.FirstOrDefault(x => n.EndsWith("Max") ? x.Returns == "System.Int32" : !n.EndsWith("Concat") || x.Takes.All(t => t.type == "System.String")); if (m == null) { log.WriteLine($"     {n} isn't in this game"); continue; }
                    string got; try { got = e.Invoke(m, 0, given); } catch (InvalidOperationException x) { got = "error: " + x.Message; } catch (Exception x) when (x is NotSupportedException or TimeoutException or MissingMethodException or BadAddress) { got = x.GetType().Name + " " + x.Message; } Check("calls " + m.Owner + "." + m.Sign, want == "error" ? got.StartsWith("error") : got == want, got);
                }
                string Lists(long o) { var h = e.Holds(o, null); return h == null ? ((IEngine)e).NameAt(o) + " isn't one" : $"{h.Count} " + string.Join(" ", h.All(4).Select(x => x.name + (h.Plain ? "=" + (h.Parts[0].Kind == Kind.Pointer ? e.Handle(p.ReadPtr(x.at))?.text ?? ((IEngine)e).NameAt(p.ReadPtr(x.at)) : Values.Show(h.Parts[0].Kind, p.Read(x.at, Math.Max(1, h.Size)))) : ""))); }
                if (cs.FirstOrDefault(c => c.Name == "System.BitConverter") is { } bits && e.Methods(bits.Id).FirstOrDefault(m => m.Name == "GetBytes" && m.Takes.Count == 1 && m.Takes[0].type == "System.Int32") is { } split) { var said = e.Invoke(split, 0, new[] { "513" }); Check("an array by number", long.TryParse(said.Split(' ')[0].TrimStart('@'), System.Globalization.NumberStyles.HexNumber, null, out var o) && Lists(o) == "4 0=1 1=2 2=0 3=0", said + ": " + (o == 0 ? "" : Lists(o))); }
                int maps = 0; foreach (var c in cs.Where(c => c.Name.StartsWith("System.") && !c.Name.Contains('`')).Take(3000)) foreach (var f in e.Get(c.Id).Fields) if (maps < 4 && f.Static && f.At != 0 && f.Kind == Kind.Pointer && (f.Type.Contains("Dictionary<") || f.Type.Contains("List<")) && p.ReadPtr(f.At) != 0) { maps++; log.WriteLine($"     {c.Name}.{f.Name}, {f.Type}: {Lists(p.ReadPtr(f.At))}"); }
                T(); var pick = some.SelectMany(c => e.Methods(c.Id)).FirstOrDefault(x => !x.Generic && !x.Abstract && x.Name.Length > 3 && !x.Name.StartsWith(".") && F(x.Owner + "." + x.Name) != null); if (pick != null) { long code = e.Compile(F(pick.Owner + "." + pick.Name)); Check("a function found by its name", code != 0 && p.IsCode(code), $"{pick.Owner}.{pick.Name} at {code:X}, {T()}"); if (w[0] == "mono" && code != 0) { var at = e.CodeAt(code + 3); Check("and back by its address", at != null && at.Value.start == code && at.Value.name.EndsWith("." + pick.Name) && at.Value.end > code + 3, at + ""); } }
                Check("the runtime is still alive", !q.HasExited);
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
    }
}
