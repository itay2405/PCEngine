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
        readonly List<ClassInfo> all = new(); readonly Dictionary<long, List<GameMethod>> methods = new(); readonly Dictionary<long, ClassInfo> by; public bool Unreal
        {
            get;
        }
        public string Title
        {
            get;
        }
        static readonly Regex field = new(@"^  (static )?(.+) (\S+) @0x([0-9A-F]+)(?: mask [0-9A-F]+)?$", RegexOptions.Compiled), method = new(@"^  (static )?(\S+) (\S+)\((\d+)(?:: ?(.*))?\)(?: = \S+)?$", RegexOptions.Compiled), fn = new(@"^  fn (\S+?)\((.*)\)(?: -> (.+))?$", RegexOptions.Compiled), head = new(@"^class (.*?) : (.*?)(?:\s+\[(.*)\])?$", RegexOptions.Compiled);
        public Paper(string file)
        {
            Title = Path.GetFileNameWithoutExtension(file);
            var parts = new Dictionary<(long, string), string>();
            ClassInfo c = null;
            List<GameMethod> ms = null;
            var lines = File.ReadAllLines(file);
            var enums = lines.Select(l => head.Match(l)).Where(m => m.Success && m.Groups[2].Value.EndsWith("Enum")).Select(m => m.Groups[1].Value).ToHashSet();
            Unreal = lines.Any(l => l.StartsWith("  fn "));
            foreach (var l in lines)
            {
                if (head.Match(l) is { Success: true } h)
                {
                    var parent = h.Groups[2].Value.Trim();
                    var module = h.Groups[3].Value;
                    all.Add(c = new()
                    {
                        Id = all.Count + 1,
                        Name = h.Groups[1].Value,
                        Parent = parent == "" ? null : parent,
                        Module = Unreal ? module.Split('/').Last() : module == "" ? "Assembly-CSharp" : module,
                        Fields = new()
                    });
                    methods[c.Id] = ms = new();
                    continue;
                }
                if (c == null)
                    continue;
                GameMethod m = null;
                if (fn.Match(l) is { Success: true } u)
                {
                    m = new()
                    {
                        Name = u.Groups[1].Value,
                        Returns = "System.Void"
                    };
                    if (u.Groups[3].Success)
                        (m.Returns, m.Gives) = Kinded(u.Groups[3].Value.Split(' '));
                    foreach (var t in Regex.Split(u.Groups[2].Value, @", (?![^<]*>)").Where(t => t != ""))
                    {
                        var w = t.Split(' ');
                        var (type, kind) = Kinded(w[..^1]);
                        m.Takes.Add((w[^1], type, kind));
                    }
                }
                else if (field.Match(l) is { Success: true } f)
                {
                    var type = f.Groups[2].Value;
                    if (Unreal && type.EndsWith("GameplayAttributeData"))
                    {
                        foreach (var part in new[] { "BaseValue", "CurrentValue" })
                            c.Fields.Add(new()
                            {
                                Name = f.Groups[3].Value + "." + part,
                                Type = "Float",
                                Kind = Kind.Float,
                                Owner = c.Name
                            });
                        continue;
                    }
                    var (n, k) = Unreal ? Kinded(type.Split(' ')) : Sharp(type);
                    if (Unreal && type.StartsWith("StructProperty "))
                        parts[(c.Id, f.Groups[3].Value)] = n;
                    c.Fields.Add(new()
                    {
                        Name = f.Groups[3].Value,
                        Type = n,
                        Kind = k,
                        Static = f.Groups[1].Success,
                        At = f.Groups[1].Success ? 1 : 0,
                        Offset = int.TryParse(f.Groups[4].Value, System.Globalization.NumberStyles.HexNumber, null, out var at) && at >= 0 ? at : 0,
                        Owner = c.Name,
                        Names = !Unreal && enums.Contains(type) || Unreal && type.StartsWith("EnumProperty") ? 1 : 0
                    });
                }
                else if (method.Match(l) is { Success: true } s)
                {
                    m = new()
                    {
                        Name = s.Groups[3].Value,
                        Static = s.Groups[1].Success
                    };
                    (m.Returns, m.Gives) = Sharp(s.Groups[2].Value);
                    int i = 0;
                    foreach (var t in Regex.Split(s.Groups[5].Value, @",(?![^<]*>)").Select(t => t.Trim()).Where(t => t != ""))
                    {
                        var w = t.Split(' ');
                        var (type, kind) = Sharp(w[0]);
                        m.Takes.Add((w.Length > 1 ? w[1] : "a" + ++i, type, kind));
                    }
                }
                if (m != null)
                {
                    m.Owner = c.Name;
                    m.Id = c.Id << 20 | (uint)ms.Count;
                    ms.Add(m);
                }
            }
            // what a class has from the one it is built on it has too, as the real engines tell it
            by = all.ToDictionary(x => x.Id);
            var first = all.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());
            var last = all.GroupBy(x => x.Name.Split('.').Last()).ToDictionary(g => g.Key, g => g.First());
            foreach (var x in all)
                x.Up = x.Parent == null ? 0 : (first.GetValueOrDefault(x.Parent) ?? last.GetValueOrDefault(x.Parent.Split('.').Last()))?.Id ?? 0;
            if (!Unreal)
                return; // a structure is a part of other objects, never one of its own: its fields are theirs, two deep, as the real reader has it
            bool Part(ClassInfo x, int deep) => x.Parent == null ? x.Name != "Object" : deep < 40 && first.TryGetValue(x.Parent, out var up) && up != x && Part(up, deep + 1);
            foreach (var x in all)
                x.Record = Part(x, 0);
            var was = all.ToDictionary(x => x.Id, x => x.Fields);
            IEnumerable<Field> Open(ClassInfo of, Field f, string pre, int at, int deep, string owner)
            {
                var inner = deep < 2 && parts.TryGetValue((of.Id, f.Name), out var n) && first.TryGetValue(n, out var s) && s.Record ? s : null;
                int k = 0;
                for (var q = inner; q != null; q = q.Up == 0 ? null : by[q.Up])
                    foreach (var g in was[q.Id])
                        foreach (var r in Open(q, g, pre + f.Name + ".", at + f.Offset, deep + 1, owner))
                        {
                            k++;
                            yield return r;
                        }
                if (k == 0)
                    yield return pre == "" ? f : new()
                    {
                        Name = pre + f.Name,
                        Type = f.Type,
                        Kind = f.Kind,
                        Offset = at + f.Offset,
                        Owner = owner,
                        Names = f.Names
                    };
            }
            foreach (var x in all.Where(x => !x.Record))
                x.Fields = was[x.Id].SelectMany(f => Open(x, f, "", 0, 0, x.Name)).ToList();
        }
        static (string, Kind) Sharp(string t) => (t, t switch { "System.Int32" or "System.UInt32" => Kind.Int32, "System.Single" => Kind.Float, "System.Double" => Kind.Double, "System.Int64" or "System.UInt64" => Kind.Int64, "System.Int16" or "System.UInt16" => Kind.Int16, "System.Boolean" or "System.Byte" or "System.SByte" => Kind.Byte, "System.Void" => Kind.Auto, _ => Kind.Pointer });
        static (string, Kind) Kinded(string[] w) => w.FirstOrDefault() switch { "IntProperty" or "UInt32Property" => ("System.Int32", Kind.Int32), "FloatProperty" => ("System.Single", Kind.Float), "DoubleProperty" => ("System.Double", Kind.Double), "BoolProperty" => ("System.Boolean", Kind.Byte), "Int64Property" or "UInt64Property" => ("System.Int64", Kind.Int64), "Int16Property" or "UInt16Property" => ("short", Kind.Int16), "ByteProperty" or "Int8Property" or "EnumProperty" => (w.Length > 1 ? w[1] : "System.Byte", Kind.Byte), "ObjectProperty" or "ObjectPtrProperty" or "ClassProperty" => (w.Length > 1 ? w[1] : "Object", Kind.Pointer), _ => (w.LastOrDefault() ?? "?", Kind.Auto) };
        public bool Foreign(string module) => Unreal ? UnrealView.Engine.IsMatch(module ?? "") : NetView.Library(module);
        public List<ClassInfo> Classes() => all; IEnumerable<ClassInfo> Line(long id)
        {
            for (int i = 0; i < 30 && by.TryGetValue(id, out var c); i++, id = c.Up)
                yield return c;
        }
        public ClassInfo Get(long id) => by.TryGetValue(id, out var c) ? new() { Record = c.Record, Id = c.Id, Name = c.Name, Parent = c.Parent, Up = c.Up, Module = c.Module, Fields = Line(id).SelectMany(x => x.Fields).ToList() } : null;
        public List<GameMethod> Methods(long id) => Line(id).SelectMany(x => methods[x.Id]).ToList(); public long ClassAt(long obj) => 0; public List<long> Instances(long id, int max) => new();
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids) => new();
        public List<(ClassInfo c, string name, bool code)> Names() => all.Where(c => !c.Record && !Foreign(c.Module)).SelectMany(c => c.Fields.Select(f => (c, f.Name, false)).Concat(methods[c.Id].Select(m => (c, m.Name, true)))).ToList();

        /// <summary>--exam FOLDER OUT: what PCEngine offers for every game in a folder of class lists, one line for each cheat, best first within its group.</summary>
        public static int Exam(string from, string to)
        {
            Directory.CreateDirectory(to);
            Parallel.ForEach(Directory.GetFiles(from, "*.txt"), new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var e = new Paper(f);
                var l = Cheats.Find(e);
                File.WriteAllLines(Path.Combine(to, Path.GetFileName(f)), l.Select(i => string.Join("\t", i.Group, i.Title, i.Class?.Name, i.Member, i.Score.ToString("0.0"), i.Line, i.Best ? "best" : "")));
                lock (from)
                    Console.WriteLine($"{e.Title}: {l.Count(i => i.Best)} cheats and {l.Count(i => !i.Best)} more, {clock.Elapsed.TotalSeconds:0.0} s");
            });
            return 0;
        }

        /// <summary>--blueprints PID OUT: every Blueprint function of a running Unreal game as text, and how many of them couldn't be read.</summary>
        public static int Drawn(int pid, string to)
        {
            using var game = Proc.Open(System.Diagnostics.Process.GetProcessById(pid));
            if (Engines.For(game, out _) is not UnrealView v)
                return 1;
            v.Reads_ = new();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var l = v.ProofOfDrawings().ToList();
            using var o = new StreamWriter(to);
            foreach (var (name, why, text) in l.OrderBy(x => x.name, StringComparer.Ordinal))
                o.WriteLine($"// {name}\n{text}");
            Console.WriteLine($"{l.Count:N0} functions, {l.Sum(x => x.text.Count(c => c == '\n')):N0} lines, {clock.Elapsed.TotalSeconds:0.0} s, names of {v.U.ScriptName} bytes at {v.U.ScriptOff:X}, {l.Count(x => x.text.Contains("goto ")):N0} with a goto, {l.Count(x => x.why != null):N0} not read");
            foreach (var g in l.Where(x => x.why != null).GroupBy(x => System.Text.RegularExpressions.Regex.Replace(x.why, "[0-9A-F]{2,}", "#")).OrderByDescending(g => g.Count()).Take(20))
                Console.WriteLine($"{g.Count(),6}  {g.Key}   e.g. {string.Join(", ", g.Take(3).Select(x => x.name))}: {g.First().why}");
            var left = v.Untold();
            Console.WriteLine($"{left.Count:N0} event graphs with something no event tells");
            foreach (var x in left.Take(12))
                Console.WriteLine("  " + x);
            return 0;
        }
        /// <summary>--paper "runtime|dll|data|name" OUT, or --paper PID OUT: writes the class list of an installed Unity game, read from its runtime without starting the game, or of any running game.</summary>
        public static int Write(string what, string to)
        {
            if (int.TryParse(what, out var pid))
            {
                using var game = Proc.Open(System.Diagnostics.Process.GetProcessById(pid));
                var it = Engines.For(game, out _);
                if (it is UnrealView v)
                {
                    v.U.Dump(to, null);
                    return 0;
                }
                if (it == null)
                    return 1;
                using var file = new StreamWriter(to);
                return List(it, file, it.Title ?? "game");
            } // a running game
            var w = what.Split('|');
            using var q = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(SelfTest.Built, "practice", "Host64.exe"), $"{w[0]} \"{w[1]}\" \"{w[2]}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            try
            {
                string l;
                do
                    l = q.StandardOutput.ReadLine();
                while (l != null && l.StartsWith("WARNING"));
                if (l?.StartsWith("ready") != true)
                    return 1;
                _ = Task.Run(() => { while (q.StandardOutput.ReadLine() != null) { } });
                using var p = Proc.Open(q);
                if (Engines.For(p, out _) is not UnityView e)
                    return 1;
                using var o = new StreamWriter(to);
                return List(e, o, w[3]);
            }
            finally { try { q.Kill(); } catch (InvalidOperationException) { } }
        }
        static int List(IEngine e, StreamWriter o, string name)
        {
            var cs = e.Classes().Where(c => !UnityView.Library(c.Module) && !e.Foreign(c.Module) && c.Name != null).ToList();
            e.Load(cs.Select(c => c.Id));
            var ms = e.Functions(cs, _ => true).ToLookup(x => x.c.Id, x => x.m);
            foreach (var c in cs)
            {
                o.WriteLine($"class {c.Name} : {c.Parent} [{c.Module}]");
                foreach (var f in e.Get(c.Id).Fields.Where(f => f.Owner == null || f.Owner.Split('.').Last() == c.Name.Split('.').Last()))
                    o.WriteLine($"  {(f.Static ? "static " : "")}{(f.Type ?? "?").Replace(' ', '_')} {f.Name} @0x{Math.Max(0, f.Offset):X}");
                foreach (var m in ms[c.Id].Where(m => m.Owner == null || m.Owner.Split('.').Last() == c.Name.Split('.').Last()))
                    o.WriteLine($"  {(m.Static ? "static " : "")}{(m.Returns ?? "?").Replace(' ', '_')} {m.Name}({m.Takes.Count}: {string.Join(", ", m.Takes.Select(t => (t.type ?? "?").Replace(' ', '_') + " " + t.name))})");
            }
            Console.WriteLine($"{name}: {cs.Count} classes");
            return 0;
        }
    }
}
