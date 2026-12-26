using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// C++ games without an engine PCEngine knows. Microsoft's compiler leaves a record for every class with virtual functions: its name,
    /// what it is built on, and its table of functions. Field names are not in there, so those are the user's own, kept per class.
    /// Only reads memory.
    /// </summary>
    public sealed partial class CppView : IEngine
    {
        class Info
        {
            public string Name, Module; public List<(string name, int at)> Bases = new();
        }
        readonly Proc p; readonly Dictionary<long, Info> tables; readonly ConcurrentDictionary<long, ClassInfo> known = new(); readonly List<ClassInfo> all;
        /// <summary>The names the user gave to fields.</summary>
        public List<Named> Said = new();
        public string Title => "C++";
        CppView(Proc p, Dictionary<long, Info> t)
        {
            this.p = p;
            tables = t;
            all = t.Select(x => new ClassInfo { Id = x.Key, Name = x.Value.Name, Parent = x.Value.Bases.Skip(1).FirstOrDefault().name, Module = x.Value.Module }).ToList();
        }

        /// <summary>The view, or null when the game's own files have no class records.</summary>
        public static CppView For(Proc p)
        {
            var o = new Dictionary<long, Info>();
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            int n = p.PtrSize;
            var paths = new Dictionary<long, string>();
            if (p.File_ == null)
                try
                {
                    foreach (System.Diagnostics.ProcessModule x in p.Process.Modules)
                        paths[(long)x.BaseAddress] = x.FileName;
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            foreach (var m in p.Modules())
            {
                if (paths.TryGetValue(m.Base, out var full) && full.StartsWith(win, StringComparison.OrdinalIgnoreCase) /* the graphics driver has thousands */ || System.IO.File.Exists(System.IO.Path.Combine(win, p.Is64 ? "System32" : "SysWOW64", m.Name)))
                    continue;
                try
                {
                    Read(p, m, o);
                }
                catch (BadAddress e) { Log.Write($"classes of {m.Name}: {e.Message}"); }
            }
            var k = p.File_ == null ? Lore.Of(p.Main.Name) : null;
            if (o.Count == 0 && k == null)
                return null;
            var v = new CppView(p, o);
            if (k != null)
                v.Learn(k);
            return v.all.Count == 0 && v.Deeds.Count == 0 ? null : v;
        }

        static void Read(Proc p, Module m, Dictionary<long, Info> o)
        {
            var b = p.Image(m);
            int n = p.PtrSize;
            bool x64 = n == 8;
            long Ptr(int i) => x64 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i);
            bool In(long i, int size) => i >= 0 && i + size <= b.Length;
            int U(int i) => BitConverter.ToInt32(b, i);
            // names look like .?AVplayerent@@ and sit two pointers into their record
            var types = new Dictionary<int, string>();
            int at = 0;
            var span = b.AsSpan();
            while (true)
            {
                int k = span.Slice(at).IndexOf(".?A"u8);
                if (k < 0)
                    break;
                at += k;
                int start = at - 2 * n;
                int end = span.Slice(at, Math.Min(1024, b.Length - at)).IndexOf((byte)0);
                if (end > 5 && b[at + 3] is (byte)'V' or (byte)'U' && start >= 0 && start % n == 0)
                    types[start] = Shapes.Plain(System.Text.Encoding.ASCII.GetString(b, at + 4, end - 4));
                at += 3;
            }
            if (types.Count == 0)
                return;
            // in 64-bit files the records refer to each other by distance from the start of the file, in 32-bit ones by address
            int Rel(int i) => x64 ? U(i) : (int)((uint)U(i) - m.Base);
            var locators = new Dictionary<long, Info>();
            for (int i = 0; i + 24 <= b.Length; i += 4)
            {
                if (U(i) != (x64 ? 1 : 0) || U(i + 4) != 0 || !types.TryGetValue(Rel(i + 12), out var name) || x64 && U(i + 20) != i)
                    continue;
                var c = new Info { Name = name, Module = m.Name };
                int h = Rel(i + 16);
                if (!In(h, 16))
                    continue;
                int count = U(h + 8), list = Rel(h + 12);
                if (count is < 1 or > 200 || !In(list, count * 4))
                    continue;
                for (int j = 0; j < count; j++)
                {
                    int d = Rel(list + j * 4);
                    if (In(d, 12) && types.TryGetValue(Rel(d), out var s))
                        c.Bases.Add((s, U(d + 8)));
                }
                locators[m.Base + i] = c;
            }
            // the word before a class's table of functions points to its record
            for (int i = 0; i + 2 * n <= b.Length; i += n)
                if (locators.TryGetValue(Ptr(i), out var c))
                    o.TryAdd(m.Base + i + n, c);
        }

        readonly Dictionary<string, Lore.Part> told = new(); /// <summary>The game whose insides PCEngine knows by heart, if this is one.</summary>
        public string Told
        {
            get; private set;
        } /// <summary>Ready cheats for this version of the game, their code found.</summary>
        public readonly List<Lore.Deed> Deeds = new(); readonly HashSet<long> placed = new(); readonly Dictionary<long, Address> roads = new(); readonly Dictionary<long, (long at, long when)> ends_ = new();
        /// <summary>Where the object at the end of a known way is right now; 0 while there is none.</summary>
        long End(long id)
        {
            lock (roads)
            {
                if (ends_.TryGetValue(id, out var x) && Environment.TickCount64 - x.when < 50)
                    return x.at;
                long at;
                try
                {
                    at = roads[id].Resolve(p);
                    if (at != 0 && !p.TryRead(at, 4, out _))
                        at = 0;
                }
                catch (BadAddress) { at = 0; }
                ends_[id] = (at, Environment.TickCount64);
                return at;
            }
        }
        /// <summary>The way to an object that isn't found by its class; null for all others.</summary>
        public string Road(long id) => roads.GetValueOrDefault(id)?.ToString();
        void Learn(Lore k)
        {
            try
            {
                if (!k.Fits(p))
                {
                    Log.Write($"known: {k.Game}, but another version");
                    return;
                }
            }
            catch (BadAddress) { return; }
            var have = tables.Values.Select(t => t.Name).ToHashSet();
            foreach (var x in k.Parts)
                try
                {
                    if (x.Sign == null)
                    {
                        if (have.Contains(x.Name))
                            told[x.Name] = x;
                        continue;
                    }
                    long at = Lore.Find(p, x);
                    if (at == 0)
                    {
                        Log.Write($"known: {x.Name} not found, another version?");
                        continue;
                    }
                    told[x.Name] = x;
                    tables[at] = new Info { Name = x.Name, Module = p.Main.Name, Bases = { (x.Name, 0) } };
                    all.Add(new ClassInfo { Id = at, Name = x.Name, Module = p.Main.Name });
                    placed.Add(at);
                    if (x.Way != null)
                        roads[at] = new Address { Module = p.Main.Name, Offset = at - p.Main.Base, Steps = x.Way };
                }
                catch (BadAddress e) { Log.Write($"known {x.Name}: {e.Message}"); }
            foreach (var d in k.Deeds)
            {
                var line = System.Text.RegularExpressions.Regex.Replace(d.Line, @"\{(\w+)\}", m => told.ContainsKey(m.Groups[1].Value) && all.FirstOrDefault(c => c.Name == m.Groups[1].Value) is { } c ? Road(c.Id) ?? c.Name : "?");
                if (line.Contains("\"?\""))
                    continue;
                if (System.Text.RegularExpressions.Regex.Matches(line, "patch\\(\"([^\"]+)\"").All(m => Lore.Find(p, p.Main, m.Groups[1].Value) != 0))
                    Deeds.Add(d with
                    {
                        Line = line
                    });
                else
                    Log.Write($"known: {d.Title}: its code isn't here, another version?");
            }
            if (told.Count + Deeds.Count > 0)
                Told = k.Game;
            Log.Write($"known: {k.Game}, {told.Count} of {k.Parts.Count} parts");
        }
        /// <summary>What PCEngine knows by heart about this game: each class with its fields.</summary>
        public List<(ClassInfo c, Lore.Part part)> Learned()
        {
            Doubt();
            return all.Where(c => told.ContainsKey(c.Name)).Select(c => (Get(c.Id), told[c.Name])).ToList();
        }
        /// <summary>Only what has names of its own: the numbers of virtual functions say nothing.</summary>
        public List<(ClassInfo c, string name, bool code)> Names()
        {
            Doubt();
            HashSet<string> named;
            lock (Said)
                named = Said.Select(n => n.Class).ToHashSet();
            return all.Where(c => named.Contains(c.Name)).SelectMany(c => Get(c.Id).Fields.Where(f => f.Name != null && f.Yours).Select(f => (c, f.Name, false))).ToList();
        }
        public List<(ClassInfo c, GameMethod m)> Functions(IReadOnlyList<ClassInfo> cs, Func<string, bool> wanted) => new();
        public List<ClassInfo> Classes() => all;
        public ClassInfo Get(long id) => known.GetOrAdd(id, _ =>
        {
            var t = tables[id];
            var o = new ClassInfo { Id = id, Name = t.Name, Parent = t.Bases.Skip(1).FirstOrDefault().name, Module = t.Module, Fields = new() };
            lock (Said)
                foreach (var (name, at) in t.Bases)
                    foreach (var f in Said.Where(f => f.Class == name))
                        if (o.Fields.All(x => x.Offset != at + f.Offset))
                            o.Fields.Add(f.ToField(name, at));
            foreach (var (name, at) in t.Bases.Append((name: t.Name, at: 0)).Distinct())
                if (told.TryGetValue(name, out var part))
                    foreach (var f in part.Fields)
                        if (o.Fields.All(x => x.Offset != at + f.Offset))
                        {
                            var d = f.ToField(name, at);
                            d.Yours = false;
                            if (f.Target?.StartsWith("bool") == true)
                            {
                                d.Type = f.Target;
                                d.Target = null;
                            }
                            if (part.Fixed)
                            {
                                d.Static = true;
                                d.At = id + f.Offset;
                            }
                            o.Fields.Add(d);
                        }
            o.Fields = o.Fields.OrderBy(f => f.Offset).ToList();
            return o;
        });
        public long ClassAt(long obj)
        {
            foreach (var id in roads.Keys)
                if (obj != 0 && End(id) == obj)
                    return id;
            return Plainly(obj);
        }
        /// <summary>The class by the object's own table, whatever else is known about it.</summary>
        long Plainly(long obj)
        {
            if (!p.TryRead(obj, p.PtrSize, out var b))
                return 0;
            long v = p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
            return tables.ContainsKey(v) && !placed.Contains(v) ? v : 0;
        }
        /// <summary>Leftovers of deleted objects can still be among them: C++ doesn't wipe memory it gives back.</summary>
        public List<long> Instances(long id, int max) => roads.ContainsKey(id) ? End(id) is var one and not 0 ? new() { one } : new() : Engines.Holding(p, tables.TryGetValue(id, out var me) ? tables.Where(t => t.Value.Bases.Any(b => b.at == 0 && b.name == me.Name)).Select(t => t.Key).Append(id).ToHashSet() : new HashSet<long> { id }, max, true).OrderBy(x => x.value != id).ThenBy(x => x.at).Select(x => x.at).ToList();

        Dictionary<long, (long id, int number)> owners; HashSet<long> shared; (long start, long end)[] code;
        /// <summary>The functions in a class's table: it ends where the next table begins, or at something that isn't code.</summary>
        IEnumerable<long> Table(long at)
        {
            int n = p.PtrSize;
            code ??= p.Map().Where(r => r.Code).Select(r => (r.Base, End: r.Base + r.Size)).OrderBy(r => r.Base).ToArray();
            bool In(long f)
            {
                int l = 0, h = code.Length - 1;
                while (l <= h)
                {
                    int m = (l + h) / 2;
                    if (f < code[m].start)
                        h = m - 1;
                    else if (f >= code[m].end)
                        l = m + 1;
                    else
                        return true;
                }
                return false;
            }
            var b = new byte[512 * n];
            int got = p.ReadSome(at, b, b.Length);
            for (int i = 0; i + n <= got; i += n)
            {
                if (i > 0 && tables.ContainsKey(at + i))
                    break;
                long f = n == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i);
                if (!In(f))
                    break;
                yield return f;
            }
        }
        /// <summary>Virtual functions sit in the tables of every class built on theirs; the class with the fewest parents is where they come from. Compilers also keep one copy for equal functions of classes that have nothing to do with each other: those belong to nobody.</summary>
        (long id, int number)? From(long function)
        {
            lock (tables)
            {
                if (owners == null)
                {
                    var o = new Dictionary<long, (long id, int number)>();
                    shared = new();
                    foreach (var (at, info) in tables.OrderBy(t => t.Value.Bases.Count))
                    {
                        int k = 0;
                        foreach (var f in Table(at))
                        {
                            if (!o.TryAdd(f, (at, k)) && (o[f].id == at || info.Bases.All(b => b.name != tables[o[f].id].Name)))
                                shared.Add(f);
                            k++;
                        }
                    }
                    owners = o;
                }
                return !shared.Contains(function) && owners.TryGetValue(function, out var x) ? x : null;
            }
        }
        const string Word = "virtual_";
        public string OwnerOf(long function) => From(function) is { } x ? tables[x.id].Name : null;
        /// <summary>The virtual functions of a class by their place in its table, which is all C++ leaves of them.</summary>
        public List<GameMethod> Methods(long id)
        {
            List<long> l;
            lock (tables)
                l = Table(id).ToList();
            return l.Select((f, k) => new GameMethod { Id = id + (long)k * p.PtrSize, Code = f, Name = Word + k, Owner = OwnerOf(f) ?? tables[id].Name, Bare = true }).ToList();
        }
        public GameMethod MethodNamed(string full)
        {
            int i = full.LastIndexOf("." + Word, StringComparison.OrdinalIgnoreCase);
            if (i <= 0 || !int.TryParse(full[(i + 1 + Word.Length)..], out int k))
                return null;
            foreach (var t in tables.Where(t => t.Value.Name.Equals(full[..i], StringComparison.OrdinalIgnoreCase)))
                if (Methods(t.Key).ElementAtOrDefault(k) is { } m)
                    return m;
            return null;
        }
        public Dictionary<long, string> CodeNames()
        {
            From(0);
            return owners.Where(x => !shared.Contains(x.Key)).ToDictionary(x => x.Key, x => tables[x.Value.id].Name + "." + Word + x.Value.number);
        }
        public long Virtual(long id, int number) => number is >= 0 and < 4096 && p.TryRead(id + (long)number * p.PtrSize, p.PtrSize, out var b) && (p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0)) is var f && p.IsCode(f) ? f : 0;

        /// <summary>Reads the names again after they were changed elsewhere.</summary>
        public void Forget() => known.Clear();
        /// <summary>Describes a field for every object of this class and those built on it. Null forgets it.</summary>
        public void Name(long id, int offset, Named n)
        {
            var c = tables[id];
            lock (Said)
            {
                foreach (var (b, at) in c.Bases)
                    Said.RemoveAll(f => f.Class == b && f.Offset == offset - at);
                if (n != null)
                {
                    n.Class = c.Name;
                    n.Offset = offset;
                    Said.Add(n);
                }
            }
            known.Clear();
        }
    }
}
