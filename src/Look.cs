using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    /// <summary>PCEngine.exe --look EXE [class]: what PCEngine can tell about a running game, on the command line. Reads only.</summary>
    static class LookCommand
    {
        public static int Run(string exe, string cls)
        {
            using var o = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            var g = Process.GetProcessesByName(exe).OrderByDescending(x => x.WorkingSet64).FirstOrDefault();
            if (g == null)
            {
                o.WriteLine("not running");
                return 1;
            }
            using var p = Proc.Open(g);
            var t = Stopwatch.StartNew();
            string T()
            {
                var s = $"{t.ElapsedMilliseconds} ms";
                t.Restart();
                return s;
            }
            var map = p.Map();
            o.WriteLine($"{exe}: {(p.Is64 ? 64 : 32)}-bit, {map.Count} regions, {map.Where(r => r.Writable).Sum(r => r.Size) >> 20} MB writable, {T()}");
            var e = Engines.For(p, out var why);
            o.WriteLine($"engine: {e?.Title ?? why}, {T()}");
            if (e != null)
            {
                var all = e.Classes();
                o.WriteLine($"{all.Count} classes, {T()}");
                foreach (var c in all.Where(c => cls == null ? c.Module == "Assembly-CSharp" || e is CppView : c.Name == cls || c.Name.EndsWith("." + cls)).Take(e is CppView ? 80 : 3))
                {
                    var i = e.Get(c.Id);
                    var live = e.Instances(c.Id, 20);
                    o.WriteLine($"{i.Name} : {i.Parent}, {i.Fields.Count} fields, {live.Count} live, {T()}");
                    foreach (var f in i.Fields.Where(f => f.Owner == c.Name.Split('.').Last()).Take(8))
                        o.WriteLine($"   {f.Offset,5:X} {(f.Static ? "static " : "")}{f.Name} : {f.Type} ({f.Kind})");
                    if (live.Count > 0)
                    {
                        var s = new Shapes(p, e);
                        foreach (var x in s.Read(live[0], cls != null && e is CppView ? 0x400 : 0x100).Where(x => x.Name != null && cls == null || cls != null && x.Look != Look.Empty).Take(cls == null ? 14 : 200))
                            o.WriteLine($"      {live[0]:X}+{x.Offset:X} {x.Name} = {x.Value}");
                        o.WriteLine(T());
                    }
                }
                if (e is UnrealView u)
                    foreach (var (n, a) in u.Roots())
                        o.WriteLine($"{n}: {a:X} {e.Get(e.ClassAt(a))?.Name}");
            }
            using var s2 = new Scanner(p);
            s2.First(Kind.Auto, Match.Exact, "100", null, null, CancellationToken.None);
            o.WriteLine($"search for 100: {s2.Count:N0} found, {T()}");
            s2.Next(Match.Unchanged, null, null, null, CancellationToken.None);
            o.WriteLine($"unchanged: {s2.Count:N0}, {T()}");
            s2.First(Kind.Auto, Match.Unknown, null, null, null, CancellationToken.None);
            o.WriteLine($"unknown value: {T()}");
            s2.Next(Match.Changed, null, null, null, CancellationToken.None);
            o.WriteLine($"changed: {s2.Count:N0}, {T()}; PCEngine uses {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB at most");
            o.WriteLine(p.Alive ? "game still running" : "GAME CLOSED");
            return 0;
        }
    }
}
