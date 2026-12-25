using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>A game's classes from a text file, without the game: so that what PCEngine makes of names can be examined on many games at once.</summary>
    public sealed class Paper : IEngine
    {
        readonly List<ClassInfo> all = new(); readonly Dictionary<long, List<GameMethod>> methods = new(); readonly Dictionary<long, ClassInfo> by; public bool Unreal { get; } public string Title { get; }
        static readonly Regex field = new(@"^  (static )?(.+) (\S+) @0x([0-9A-F]+)$", RegexOptions.Compiled), method = new(@"^  (static )?(\S+) (\S+)\((\d+)(?:: ?(.*))?\)(?: = \S+)?$", RegexOptions.Compiled), fn = new(@"^  fn (\S+?)\((.*)\)(?: -> (.+))?$", RegexOptions.Compiled), head = new(@"^class (.*?) : (.*?)(?:\s+\[(.*)\])?$", RegexOptions.Compiled);
        public Paper(string file)
        {
            Title = Path.GetFileNameWithoutExtension(file); ClassInfo c = null; List<GameMethod> ms = null; var lines = File.ReadAllLines(file); var enums = lines.Select(l => head.Match(l)).Where(m => m.Success && m.Groups[2].Value.EndsWith("Enum")).Select(m => m.Groups[1].Value).ToHashSet(); Unreal = lines.Any(l => l.StartsWith("  fn "));
            foreach (var l in lines)
            {
                if (head.Match(l) is { Success: true } h) { var parent = h.Groups[2].Value.Trim(); var module = h.Groups[3].Value; all.Add(c = new() { Id = all.Count + 1, Name = h.Groups[1].Value, Parent = parent == "" ? null : parent, Module = Unreal ? module.Split('/').Last() : module == "" ? "Assembly-CSharp" : module, Fields = new() }); methods[c.Id] = ms = new(); continue; }
                if (c == null) continue; GameMethod m = null;
                if (fn.Match(l) is { Success: true } u) { m = new() { Name = u.Groups[1].Value, Returns = "System.Void" }; if (u.Groups[3].Success) (m.Returns, m.Gives) = Kinded(u.Groups[3].Value.Split(' ')); foreach (var t in Regex.Split(u.Groups[2].Value, @", (?![^<]*>)").Where(t => t != "")) { var w = t.Split(' '); var (type, kind) = Kinded(w[..^1]); m.Takes.Add((w[^1], type, kind)); } }
                else if (field.Match(l) is { Success: true } f) { var type = f.Groups[2].Value; if (Unreal && type.EndsWith("GameplayAttributeData")) { foreach (var part in new[] { "BaseValue", "CurrentValue" }) c.Fields.Add(new() { Name = f.Groups[3].Value + "." + part, Type = "Float", Kind = Kind.Float, Owner = c.Name }); continue; } var (n, k) = Unreal ? Kinded(type.Split(' ')) : Sharp(type); c.Fields.Add(new() { Name = f.Groups[3].Value, Type = n, Kind = k, Static = f.Groups[1].Success, At = f.Groups[1].Success ? 1 : 0, Offset = int.TryParse(f.Groups[4].Value, System.Globalization.NumberStyles.HexNumber, null, out var at) && at >= 0 ? at : 0, Owner = c.Name, Names = !Unreal && enums.Contains(type) || Unreal && type.StartsWith("EnumProperty") ? 1 : 0 }); }
                else if (method.Match(l) is { Success: true } s) { m = new() { Name = s.Groups[3].Value, Static = s.Groups[1].Success }; (m.Returns, m.Gives) = Sharp(s.Groups[2].Value); int i = 0; foreach (var t in Regex.Split(s.Groups[5].Value, @",(?![^<]*>)").Select(t => t.Trim()).Where(t => t != "")) { var w = t.Split(' '); var (type, kind) = Sharp(w[0]); m.Takes.Add((w.Length > 1 ? w[1] : "a" + ++i, type, kind)); } }
                if (m != null) { m.Owner = c.Name; m.Id = c.Id << 20 | (uint)ms.Count; ms.Add(m); }
            }
            // what a class has from the one it is built on it has too, as the real engines tell it
            by = all.ToDictionary(x => x.Id); var first = all.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First()); var last = all.GroupBy(x => x.Name.Split('.').Last()).ToDictionary(g => g.Key, g => g.First()); foreach (var x in all) x.Up = x.Parent == null ? 0 : (first.GetValueOrDefault(x.Parent) ?? last.GetValueOrDefault(x.Parent.Split('.').Last()))?.Id ?? 0;
        }
        static (string, Kind) Sharp(string t) => (t, t switch { "System.Int32" or "System.UInt32" => Kind.Int32, "System.Single" => Kind.Float, "System.Double" => Kind.Double, "System.Int64" or "System.UInt64" => Kind.Int64, "System.Int16" or "System.UInt16" => Kind.Int16, "System.Boolean" or "System.Byte" or "System.SByte" => Kind.Byte, "System.Void" => Kind.Auto, _ => Kind.Pointer });
        static (string, Kind) Kinded(string[] w) => w.FirstOrDefault() switch { "IntProperty" or "UInt32Property" => ("System.Int32", Kind.Int32), "FloatProperty" => ("System.Single", Kind.Float), "DoubleProperty" => ("System.Double", Kind.Double), "BoolProperty" => ("System.Boolean", Kind.Byte), "Int64Property" or "UInt64Property" => ("System.Int64", Kind.Int64), "Int16Property" or "UInt16Property" => ("short", Kind.Int16), "ByteProperty" or "Int8Property" or "EnumProperty" => (w.Length > 1 ? w[1] : "System.Byte", Kind.Byte), "ObjectProperty" or "ObjectPtrProperty" or "ClassProperty" => (w.Length > 1 ? w[1] : "Object", Kind.Pointer), _ => (w.LastOrDefault() ?? "?", Kind.Auto) };
        public bool Foreign(string module) => Unreal ? UnrealView.Engine.IsMatch(module ?? "") : NetView.Library(module);
        public List<ClassInfo> Classes() => all; IEnumerable<ClassInfo> Line(long id) { for (int i = 0; i < 30 && by.TryGetValue(id, out var c); i++, id = c.Up) yield return c; }
        public ClassInfo Get(long id) => by.TryGetValue(id, out var c) ? new() { Id = c.Id, Name = c.Name, Parent = c.Parent, Up = c.Up, Module = c.Module, Fields = Line(id).SelectMany(x => x.Fields).ToList() } : null;
        public List<GameMethod> Methods(long id) => Line(id).SelectMany(x => methods[x.Id]).ToList(); public long ClassAt(long obj) => 0; public List<long> Instances(long id, int max) => new();
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids) => new();
        public List<(ClassInfo c, string name, bool code)> Names() => all.Where(c => !Foreign(c.Module)).SelectMany(c => c.Fields.Select(f => (c, f.Name, false)).Concat(methods[c.Id].Select(m => (c, m.Name, true)))).ToList();

        /// <summary>--exam FOLDER OUT: what PCEngine offers for every game in a folder of class lists, one line for each cheat, best first within its group.</summary>
        public static int Exam(string from, string to)
        {
            Directory.CreateDirectory(to); Parallel.ForEach(Directory.GetFiles(from, "*.txt"), new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var e = new Paper(f); var l = Cheats.Find(e); File.WriteAllLines(Path.Combine(to, Path.GetFileName(f)), l.Select(i => string.Join("\t", i.Group, i.Title, i.Class?.Name, i.Member, i.Score.ToString("0.0"), i.Line, i.Best ? "best" : ""))); lock (from) Console.WriteLine($"{e.Title}: {l.Count(i => i.Best)} cheats and {l.Count(i => !i.Best)} more, {clock.Elapsed.TotalSeconds:0.0} s");
            }); return 0;
        }

        /// <summary>--paper "runtime|dll|data|name" OUT: writes the class list of an installed Unity game, read from its runtime without starting the game.</summary>
        public static int Write(string what, string to)
        {
            var w = what.Split('|'); using var q = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "..", "practice", "Host64.exe"), $"{w[0]} \"{w[1]}\" \"{w[2]}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                string l; do l = q.StandardOutput.ReadLine(); while (l != null && l.StartsWith("WARNING")); if (l?.StartsWith("ready") != true) return 1; _ = Task.Run(() => { while (q.StandardOutput.ReadLine() != null) { } }); using var p = Proc.Open(q); if (Engines.For(p, out _) is not UnityView e) return 1;
                using var o = new StreamWriter(to); var cs = e.Classes().Where(c => !UnityView.Library(c.Module)).ToList(); e.Load(cs.Select(c => c.Id)); var ms = ((IEngine)e).Functions(cs, _ => true).ToLookup(x => x.c.Id, x => x.m);
                foreach (var c in cs)
                {
                    o.WriteLine($"class {c.Name} : {c.Parent} [{c.Module}]"); foreach (var f in e.Get(c.Id).Fields.Where(f => f.Owner == null || f.Owner.Split('.').Last() == c.Name.Split('.').Last())) o.WriteLine($"  {(f.Static ? "static " : "")}{(f.Type ?? "?").Replace(' ', '_')} {f.Name} @0x{Math.Max(0, f.Offset):X}");
                    foreach (var m in ms[c.Id].Where(m => m.Owner == null || m.Owner.Split('.').Last() == c.Name.Split('.').Last())) o.WriteLine($"  {(m.Static ? "static " : "")}{(m.Returns ?? "?").Replace(' ', '_')} {m.Name}({m.Takes.Count}: {string.Join(", ", m.Takes.Select(t => (t.type ?? "?").Replace(' ', '_') + " " + t.name))})");
                }
                Console.WriteLine($"{w[3]}: {cs.Count} classes"); return 0;
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
    }
}
