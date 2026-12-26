using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// Games on Microsoft's .NET (Framework, or .NET 5 and later). That runtime has no functions to ask from outside, so a small helper of the
    /// game's own bitness reads its records. Looking only reads; calling a function, or opening one the game never ran, happens in the game (NetCalls.cs).
    /// </summary>
    public sealed partial class NetView : IEngine
    {
        readonly Proc p; Process helper; readonly object gate = new(); readonly Dictionary<long, ClassInfo> known = new(); readonly Dictionary<long, List<GameMethod>> methods = new(); readonly Dictionary<long, GameMethod> starts = new(); readonly Dictionary<long, Dictionary<long, string>> words = new(); List<ClassInfo> all;
        public string Title
        {
            get;
        }
        public bool Sharp => true; public bool Makes => true; public bool Moves => !Title.StartsWith(".NET Framework");

        public static bool Is(Proc p) => p.Modules().Any(m => m.Name.Equals("clr.dll", StringComparison.OrdinalIgnoreCase) || m.Name.Equals("coreclr.dll", StringComparison.OrdinalIgnoreCase)) || Packed(p);
        /// <summary>A game packed as one file has .NET inside its own program, which says so by this name.</summary>
        static bool Packed(Proc p) => p.Main is { } m && p.Export(m, "DotNetRuntimeInfo") != 0;

        /// <summary>The reader is a program of its own because .NET's debugging library can crash on odd classes: then it is started again, and only that one question stays without an answer.</summary>
        string Start()
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "net", p.Is64 ? "64" : "86", "NetRead.exe");
            helper = Process.Start(new ProcessStartInfo(exe, p.Process.Id.ToString()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 });
            return helper.StandardOutput.ReadLine();
        }
        public NetView(Proc p)
        {
            this.p = p;
            var exe = Path.Combine(AppContext.BaseDirectory, "net", p.Is64 ? "64" : "86", "NetRead.exe");
            if (!File.Exists(exe))
                throw new NotSupportedException("PCEngine's .NET reader is missing from its folder.");
            var hello = Start();
            p.OnRelease(() => { try { helper.StandardInput.Close(); if (!helper.WaitForExit(500)) helper.Kill(); } catch (Exception e) when (e is IOException or InvalidOperationException) { } });
            if (hello == null || !hello.StartsWith("ok\t"))
                throw new NotSupportedException("the .NET reader couldn't read it" + (hello == null ? "." : ": " + hello.TrimStart('!', ' ')));
            var w = hello.Split('\t');
            Title = w[1] == "Desktop" ? ".NET Framework " + string.Join(".", w[2].Split('.').Take(2)) : ".NET " + string.Join(".", w[2].Split('.').Take(2));
        }

        List<string[]> Ask(string q, bool once = false)
        {
            lock (gate)
            {
                try
                {
                    helper.StandardInput.WriteLine(q);
                    helper.StandardInput.Flush();
                    var n = helper.StandardOutput.ReadLine();
                    if (n == null)
                    {
                        Log.Write($".NET reader ended at \"{q}\": {(helper.WaitForExit(500) ? helper.ExitCode.ToString("X") : "still there")}");
                        if (p.Alive)
                        {
                            Again();
                            if (!once)
                                return Ask(q, true);
                        }
                        throw new BadAddress(0);
                    }
                    if (n.StartsWith("!"))
                    {
                        Log.Write(".NET reader, " + q + ": " + n);
                        throw new BadAddress("the game's .NET doesn't tell that right now:" + n[1..]);
                    }
                    if (q.StartsWith("methods "))
                        told.Add(q);
                    var o = new List<string[]>();
                    for (int i = int.Parse(n); i > 0; i--)
                        o.Add((helper.StandardOutput.ReadLine() ?? throw new BadAddress(0)).Split('\t'));
                    return o;
                }
                catch (Exception e) when (e is IOException or InvalidOperationException) { throw new BadAddress(0); }
            }
        }
        readonly HashSet<string> told = new();
        /// <summary>A new reader in place of one that ended. It knows a function that never ran only once it has listed its class, so it lists again what the old one had.</summary>
        void Again()
        {
            if (Start()?.StartsWith("ok\t") != true)
                return;
            foreach (var q in told)
            {
                helper.StandardInput.WriteLine(q);
                helper.StandardInput.Flush();
                if (helper.StandardOutput.ReadLine() is not { } n)
                    return;
                if (int.TryParse(n, out int i))
                    while (i-- > 0)
                        helper.StandardOutput.ReadLine();
            }
        }
        static long L(string s) => s.StartsWith('-') ? long.Parse(s) : (long)ulong.Parse(s);
        static Kind K(string k) => k switch { "1" => Kind.Byte, "2" => Kind.Int16, "4" => Kind.Int32, "8" => Kind.Int64, "f" => Kind.Float, "d" => Kind.Double, "o" or "p" => Kind.Pointer, _ => Kind.Auto };
        /// <summary>Microsoft's and the frameworks' own code, as opposed to the game's.</summary>
        public static bool Library(string m) => m != null && (UnityView.Library(m) || m.StartsWith("Microsoft.") || m.StartsWith("Windows") || m is "WindowsBase" or "PresentationCore" or "PresentationFramework" or "Mono.Cecil" or "ReLogic" or "0Harmony" or "FNA" or "Steamworks.NET");
        public bool Foreign(string module) => Library(module);

        public List<ClassInfo> Classes()
        {
            lock (gate)
                return all ??= Ask("classes").Select(r => new ClassInfo { Id = L(r[0]), Name = r[1], Parent = r[2] == "" ? null : r[2], Module = r[3] }).ToList();
        }
        Dictionary<long, ClassInfo> ids; Dictionary<string, ClassInfo> names; ClassInfo ById(long id)
        {
            lock (gate)
                return (ids ??= Classes().GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First())).GetValueOrDefault(id);
        }
        ClassInfo Up(ClassInfo c)
        {
            lock (gate)
                return c?.Parent == null ? null : (names ??= Classes().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First())).GetValueOrDefault(c.Parent);
        }
        /// <summary>All names in one go: asked class by class, a large game takes minutes.</summary>
        public List<(ClassInfo c, string name, bool code)> Names()
        {
            var own = Ask("members").GroupBy(r => L(r[0])).ToDictionary(g => g.Key, g => { var r = g.First(); string[] Part(int i) => r.Length > i && r[i] != "" ? r[i].Split('\x01') : Array.Empty<string>(); return (fields: Part(1).Select(Tidy).ToArray(), code: Part(2)); });
            var o = new List<(ClassInfo, string, bool)>();
            foreach (var c in Classes())
                if (!Foreign(c.Module) && c.Parent != "System.Enum")
                {
                    int deep = 0;
                    for (var k = c; k != null && deep < 16 && (deep == 0 || !Library(k.Module)); k = Up(k), deep++)
                        if (own.TryGetValue(k.Id, out var n))
                        {
                            foreach (var f in n.fields)
                                o.Add((c, f, false));
                            foreach (var m in n.code)
                                o.Add((c, m, true));
                        }
                }
            return o;
        }
        public Dictionary<long, int> Living(IReadOnlyCollection<long> wanted)
        {
            var o = wanted.Distinct().ToDictionary(x => x, x => 0);
            if (o.Count > 0)
                foreach (var r in Ask("living " + string.Join(" ", o.Keys.Select(x => (ulong)x))))
                    o[L(r[0])] = int.Parse(r[1]);
            return o;
        }
        public void Forget()
        {
            lock (gate)
            {
                all = null;
                ids = null;
                names = null;
                methods.Clear();
                starts.Clear();
            }
        }

        static string Tidy(string n) => n.StartsWith("<") && n.IndexOf('>') is var e && e > 1 && n.EndsWith("k__BackingField") ? n[1..e] : n;
        public ClassInfo Get(long id)
        {
            lock (gate)
            {
                if (known.TryGetValue(id, out var c))
                    return c;
                var i = ById(id);
                if (i == null)
                {
                    var m = Ask("methods " + id);
                    i = new ClassInfo { Name = m.Count > 0 ? "?" : "?" };
                }
                c = new ClassInfo { Id = id, Name = i.Name, Parent = i.Parent, Module = i.Module, Fields = Ask("fields " + id).Select(r => new Field { Name = Tidy(r[0]), Type = r[1], Offset = int.Parse(r[2]), Static = r[3] == "1", At = L(r[4]), Kind = K(r[5]), Names = L(r[6]), Owner = r[7][(r[7].LastIndexOf('.') + 1)..] }).OrderBy(f => f.Static).ThenBy(f => f.Offset).ToList() };
                if (c.Fields.All(f => !f.Static || f.At != 0))
                    known[id] = c;
                return c; // statics get their place when the class is first used
            }
        }

        static GameMethod Read(string[] r, string owner)
        {
            var g = new GameMethod { Id = L(r[0]), Name = r[1], Code = L(r[2]), Static = r[3].Contains('s'), Abstract = r[3].Contains('a'), Generic = r[3].Contains('g'), Returns = r[4], Gives = r[5] == "v" ? Kind.Auto : K(r[5]), Owner = owner };
            for (int i = 6; i + 2 < r.Length; i += 3)
                g.Takes.Add((r[i], r[i + 1], K(r[i + 2])));
            return g;
        }
        public List<GameMethod> Methods(long id)
        {
            lock (gate)
            {
                if (methods.TryGetValue(id, out var have))
                    return have;
                var o = new List<GameMethod>();
                var k = ById(id);
                var seen = new HashSet<string>();
                for (int deep = 0; k != null && deep < 16; deep++)
                {
                    if (deep > 0 && Library(k.Module))
                        break;
                    foreach (var r in Ask("methods " + k.Id))
                    {
                        var m = Read(r, k.Name[(k.Name.LastIndexOf('.') + 1)..]);
                        if (seen.Add(m.Sign) || deep == 0)
                            o.Add(m);
                    }
                    k = Up(k);
                }
                return methods[id] = o;
            }
        }
        /// <summary>A function's code now. It is made the first time the game runs it, and made again, better, when it runs often.</summary>
        public long Compile(GameMethod m)
        {
            if (m.Abstract || m.Generic)
                return 0;
            long Now() => L(Ask("method " + m.Id)[0][2]);
            m.Code = Now();
            if (m.Code == 0 && Make(m))
                m.Code = Now();
            return m.Code;
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf(':');
            if (cut < 0)
            {
                cut = full.LastIndexOf('.');
                if (cut > 0 && full[cut - 1] == '.')
                    cut--;
            }
            if (cut <= 0 || cut == full.Length - 1)
                return null;
            string cls = full[..cut].Replace(':', '.').Replace('+', '.'), name = full[(cut + 1)..];
            foreach (var c in Classes().Where(c => { var n = c.Name.Replace('+', '.'); return n.Equals(cls, StringComparison.OrdinalIgnoreCase) || n.EndsWith("." + cls, StringComparison.OrdinalIgnoreCase); }).OrderBy(c => Library(c.Module)))
                if (Methods(c.Id).FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && !m.Generic) is { } hit)
                    return hit;
            return null;
        }
        public GameMethod MethodAt(long start)
        {
            lock (gate)
            {
                if (starts.TryGetValue(start, out var have))
                    return have;
                long id = Stub(start);
                if (id == 0 && Ask("at " + start) is { Count: 1 } r && (L(r[0][0]) == start || (start < L(r[0][0]) || start >= L(r[0][1])) && Jump(start)))
                    id = L(r[0][2]);
                // .NET Framework knows its own stubs, and answers with the function behind one
                GameMethod m = null;
                if (id != 0)
                    try
                    {
                        var q = Ask("method " + id)[0];
                        m = Read(q[..^2], q[^1]);
                    }
                    catch (BadAddress) { }
                return starts[start] = m;
            }
        }
        /// <summary>For the gaps between functions .NET answers with the function before them. Only where a stub can be is the answer about that place.</summary>
        bool Jump(long at) => at % 8 == 0 && p.TryRead(at, 1, out var b) && b[0] is 0xE8 or 0xE9;
        /// <summary>Calls go through a few bytes that jump to wherever the code is now, or to the compiler while there is none.</summary>
        long Stub(long at)
        {
            // the bytes themselves say which function they stand for, in one of the forms the versions of .NET use
            if (!p.TryRead(at, 24, out var s))
                return 0;
            long id = 0;
            if (p.Is64 && s[0] == 0xFF && s[1] == 0x25 && s[6] == 0x4C && s[7] == 0x8B && s[8] == 0x15)
                id = Ptr(at + 13 + BitConverter.ToInt32(s, 9));
            else if (!p.Is64 && s[0] == 0xFF && s[1] == 0x25 && s[6] == 0xA1)
                id = Ptr(BitConverter.ToUInt32(s, 7));
            else if (p.Is64 && s[0] == 0x49 && s[1] == 0xBA)
                id = BitConverter.ToInt64(s, 2);
            else if (!p.Is64 && s[0] == 0xB8 && s[5] is 0xE9 or 0x89 or 0x90)
                id = BitConverter.ToUInt32(s, 1);
            else if (s[0] is 0xE8 or 0xE9 && s[5] is 0x5E or 0x5F)
                id = Ptr(at + (s[7] + 1) * 8) + s[6] * p.PtrSize;
            if (id > 0x10000 && id % p.PtrSize == 0)
                try
                {
                    Ask("method " + id);
                    return id;
                }
                catch (BadAddress) { }
            for (int hop = 0; hop < 4; hop++)
            {
                if (!p.TryRead(at, 24, out var b))
                    return 0;
                long to = b[0] == 0xE9 ? at + 5 + BitConverter.ToInt32(b, 1) : b[0] == 0xFF && b[1] == 0x25 && p.TryRead(p.Is64 ? at + 6 + BitConverter.ToInt32(b, 2) : BitConverter.ToUInt32(b, 2), p.PtrSize, out var t) ? p.Is64 ? BitConverter.ToInt64(t, 0) : BitConverter.ToUInt32(t, 0) : 0;
                int count = p.Is64 && b[0] == 0x48 && b[1] == 0x8B && b[2] == 0x05 && b[7] == 0x66 && b[8] == 0xFF ? 12 : !p.Is64 && b[0] == 0xA1 && b[5] == 0x66 && b[6] == 0xFF ? 10 : 0; // counts how often it is called, then goes on
                if (count > 0)
                {
                    int at2 = BitConverter.ToInt32(b, count + 2);
                    to = Ptr(p.Is64 ? at + count + 6 + at2 : (uint)at2);
                }
                if (to == 0)
                    return 0;
                if (Ask("at " + to) is { Count: 1 } r)
                    return L(r[0][0]) == to ? L(r[0][2]) : 0;
                at = to;
            }
            return 0;
        }
        public (long start, long end, string name)? CodeAt(long at)
        {
            if (Ask("at " + at) is { Count: 1 } r)
                return at >= L(r[0][0]) && at < L(r[0][1]) ? (L(r[0][0]), L(r[0][1]), Plain(r[0][3])) : Jump(at) ? (at, at + 6, Plain(r[0][3])) : null;
            return Stub(at) != 0 && MethodAt(at) is { } m ? (at, at + 6, Plain(m.Owner[(m.Owner.LastIndexOfAny(new[] { '.', '+' }) + 1)..] + "." + m.Name)) : null;
        }
        public long Through(long cell)
        {
            try
            {
                long to = Ptr(cell);
                return to > 0x10000 && MethodAt(to) != null ? to : 0;
            }
            catch (BadAddress) { return 0; }
        }
        public long Slot(long id, long first, long second) => Through(Ptr(id + first) + second);
        static string Plain(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '<' or '>' or '$' or '@' ? c : '_'));
        public Dictionary<long, string> CodeNames()
        {
            var o = new Dictionary<long, string>();
            foreach (var r in Ask("names"))
                o.TryAdd(L(r[0]), Plain(r[1]));
            return o;
        }

        long Ptr(long at) => p.TryRead(at, p.PtrSize, out var b) ? p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0) : 0;
        bool IsClass(long v) => ById(v) != null;
        public long ClassAt(long obj)
        {
            if (obj < 0x10000 || obj % p.PtrSize != 0)
                return 0;
            long k = Ptr(obj) & (p.Is64 ? ~7L : ~3L);
            if (IsClass(k))
                return k;
            return k > 0x10000 && Ptr(k) != 0 && p.TryRead(obj - p.PtrSize, p.PtrSize, out _) && Mark(k) && Ask("class " + obj) is { Count: 1 } r ? L(r[0][0]) : 0;
        }
        /// <summary>A class's record repeats no fixed value, but it names its own size and points to its parent's: enough to not ask the helper about every number.</summary>
        bool Mark(long k) => p.TryRead(k, 8 + 4 * p.PtrSize, out var b) && BitConverter.ToInt32(b, 4) is var size && size >= 3 * p.PtrSize && size < 1 << 24;
        public List<long> Instances(long id, int max) => Ask($"objects {id} {max}").Select(r => L(r[0])).ToList();
        public string Word(long names, long value, int size)
        {
            lock (gate)
            {
                if (!words.TryGetValue(names, out var d))
                {
                    d = new();
                    foreach (var r in Ask("words " + names))
                        d.TryAdd(L(r[0]), r[1]);
                    words[names] = d;
                }
                return d.GetValueOrDefault(value) ?? (size == 4 ? d.GetValueOrDefault((int)value) : null);
            }
        }
        string Said(long o)
        {
            long k = ClassAt(o);
            if (k == 0 || ById(k)?.Name != "System.String")
                return null;
            int l = p.I32(o + p.PtrSize);
            return l is < 0 or > 4096 ? null : System.Text.Encoding.Unicode.GetString(p.Read(o + p.PtrSize + 4, l * 2));
        }
        public (string name, string text)? Handle(long v)
        {
            if (IsClass(v))
                return ("table " + ById(v).Name, null);
            try
            {
                return Said(v) is { } s ? (null, s) : null;
            }
            catch (BadAddress) { return null; }
        }
        public string Literal(long slot)
        {
            try
            {
                return Ptr(slot) is var o && o > 0x10000 ? Said(o) : null;
            }
            catch (BadAddress) { return null; }
        }

        Dictionary<long, Field> statics; DateTime staticsRead;
        public Field StaticAt(long at)
        {
            lock (gate)
            {
                if (statics != null && statics.TryGetValue(at, out var f))
                    return f;
                if (statics != null && DateTime.UtcNow - staticsRead < TimeSpan.FromSeconds(30))
                    return null;
                statics = new();
                foreach (var c in Classes().Where(c => !Library(c.Module)).Take(6000))
                    try
                    {
                        foreach (var x in Get(c.Id).Fields.Where(x => x.Static && x.At != 0))
                            statics.TryAdd(x.At, x);
                    }
                    catch (BadAddress) { }
                staticsRead = DateTime.UtcNow;
                return statics.GetValueOrDefault(at);
            }
        }
        public string OwnerOf(long start) => MethodAt(start) is { Static: false } m ? m.Owner : null;
    }
}
