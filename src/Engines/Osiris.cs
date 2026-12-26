using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCEngine
{
    /// <summary>
    /// Larian's story engine (Divinity: Original Sin 2, Baldur's Gate 3). It is a library of its own, Osiris.dll, and keeps everything the story is made of by name:
    /// the functions scripts can call in the game, the procedures scripts are written in, the databases they remember things in, and the goals, which are the quests.
    /// Here a database is a class and each of its facts an object. Calls run on the thread the story runs on, between two of its steps, just as a script would.
    /// </summary>
    public sealed partial class OsirisView : IEngine
    {
        enum Sort
        {
            Event = 1, Query, Call, Facts, Proc, SysQuery, SysCall, Ask
        }
        sealed class Fn
        {
            public int Index; public string Key, Name; public Sort Sort; public long At; public uint Handle; public (int type, bool gives)[] Takes; public string Class;
        }
        const long Tag = 0x2A0000000000, Of = 0x1000, Osi = Tag + 1, Events = Tag + 2, Procs = Tag + 3, Asks = Tag + 4, Goals = Tag + 5, States = Tag + 6, Add = 1L << 40, Remove = 1L << 41; const int Buckets = 1023, Cell = 0x40, Desc = 24, Room = 0x4000, Outs = 0x1000, Out = 0x100; public const string Nobody = "NULL_00000000-0000-0000-0000-000000000000";
        readonly Proc p; readonly Module lib; readonly object gate = new(), calling = new(); readonly long functions, types; long goals; readonly Dictionary<string, int> index = new(); readonly List<Fn> fns = new(); /* by "name/how many values" */ Dictionary<string, Fn> byKey = new(); Dictionary<string, List<Fn>> byName = new(); Dictionary<int, (string name, int of)> kinds = new(); Dictionary<long, long> rows = new(); Dictionary<long, string> quests = new(); List<ClassInfo> all; long seen;
        MainThread server; long mem, ran;

        public string Title => "Osiris, Larian's story engine"; public string About
        {
            get
            {
                lock (gate)
                    return $"{byKey.Values.Count(f => f.Sort is Sort.Call or Sort.Query):N0} functions of the game, {byKey.Values.Count(f => f.Sort == Sort.Proc):N0} procedures, {byKey.Values.Count(f => f.Sort == Sort.Facts):N0} databases, {quests.Count:N0} goals";
            }
        }
        public bool Foreign(string module) => module == "empty";

        /// <summary>Null when the game doesn't use it.</summary>
        public static OsirisView For(Proc p)
        {
            if (!Waits(p))
                return null;
            var lib = p.Mod("Osiris.dll");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
                try
                {
                    return new OsirisView(p, lib);
                }
                catch (Exception e) when (e is Loading or BadAddress && p.Alive) { if (clock.ElapsedMilliseconds > 20000) throw new NotSupportedException("the game is still loading its story."); }
        }
        /// <summary>A save that is being loaded fills one list after the other.</summary>
        sealed class Loading : InvalidOperationException
        {
            public Loading() : base("The game is loading a save. Try again when it is there.") { }
        }
        /// <summary>The game has the story engine, whether a story is loaded or not.</summary>
        public static bool Waits(Proc p) => p.Is64 && p.File_ == null && p.Mod("Osiris.dll") != null;
        OsirisView(Proc p, Module lib)
        {
            this.p = p;
            this.lib = lib;
            functions = Table("?GetFunctionMappings@COsiris@@QEAAXPEAPEAUMappingInfo@@PEAI@Z");
            types = Table("?GetTypeMappings@COsiris@@QEAAXPEAPEAUMappingInfo@@PEAI@Z");
            Walk();
        }
        long E(string name) => p.Export(lib, name) is var a and not 0 ? a : throw new NotSupportedException("this version of Osiris is laid out differently.");
        /// <summary>The library hands out its lists through functions of its own, so the first thing such a function loads is where the list is.</summary>
        long Table(string of, bool must = true)
        {
            long at = E(of);
            foreach (var i in Insns(at, 0x200))
                if (i.IsIPRelativeMemoryOperand && i.Mnemonic == Iced.Intel.Mnemonic.Mov && i.Op0Kind == Iced.Intel.OpKind.Register && i.MemorySize == Iced.Intel.MemorySize.UInt64 && (long)i.IPRelativeMemoryAddress is var g && p.ReadPtr(g) is > 0x10000 and var t && IsTable(t))
                    return g;
            return must ? throw new NotSupportedException("no story is loaded yet. Load a save, then choose the game again.") : 0;
        }
        bool IsTable(long t)
        {
            if (!p.TryRead(t, Buckets * 16, out var b))
                return false;
            int good = 0;
            for (int i = 0; i < Buckets; i += 93)
                if (BitConverter.ToInt64(b, i * 16) is > 0x10000 and var h && p.TryRead(h, 0x20, out var n) && n[0x19] == 1)
                    good++;
            return good == (Buckets + 92) / 93;
        }
        IEnumerable<Iced.Intel.Instruction> Insns(long at, int size)
        {
            var b = p.Read(at, size);
            var d = Iced.Intel.Decoder.Create(64, b, (ulong)at);
            while ((long)d.IP < at + size)
            {
                var i = d.Decode();
                if (i.IsInvalid)
                    yield break;
                yield return i;
            }
        }

        // ---- what the library keeps ----

        byte[] Get(long at, int n) => LuaMemory.Get(p, at, n, out var b) ? b : throw new BadAddress(at); static long Q(byte[] b, int at) => BitConverter.ToInt64(b, at); static int I(byte[] b, int at) => BitConverter.ToInt32(b, at);
        string Str(long at)
        {
            if (at < 0x10000)
                return null;
            if (!LuaMemory.Get(p, at, 160, out var b))
                return p.Str(at);
            int e = Array.IndexOf(b, (byte)0);
            return e < 0 ? p.Str(at, 1024) : Encoding.UTF8.GetString(b, 0, e);
        }
        /// <summary>Its lists by name: 1,023 trees, chosen by a number made of the name.</summary>
        IEnumerable<(string key, long value)> Map(long table)
        {
            var b = p.Read(table, Buckets * 16);
            var todo = new Stack<long>();
            int guard = 0;
            for (int i = 0; i < Buckets; i++)
            {
                long head = Q(b, i * 16);
                if (head == 0)
                    continue;
                todo.Push(Q(Get(head, 16), 8));
                while (todo.Count > 0 && guard++ < 2000000)
                {   // +0 left, +10 right, +19 the end, +20 the name, +40 what it stands for
                    var n = Get(todo.Pop(), 0x48);
                    if (n[0x19] != 0)
                        continue;
                    todo.Push(Q(n, 0));
                    todo.Push(Q(n, 0x10));
                    int len = I(n, 0x30);
                    if (len is <= 0 or > 1000)
                        continue;
                    yield return (Q(n, 0x38) < 16 ? Encoding.UTF8.GetString(n, 0x20, Math.Min(len, 16)) : Str(Q(n, 0x20)), Q(n, 0x40));
                }
            }
        }
        long Stamp()
        {
            long t = p.ReadPtr(functions);
            return t < 0x10000 ? 0 : HashCode.Combine(t, p.I32(t + 0x3FF0), p.ReadPtr(p.ReadPtr(t) + 8), p.ReadPtr(p.ReadPtr(t + 16 * 511) + 8));
        }
        /// <summary>Another save brings the whole story anew, at other places.</summary>
        void Fresh()
        {
            lock (gate)
                if (Stamp() is var s && s != seen)
                {
                    if (s == 0)
                        throw new InvalidOperationException("No story is loaded right now.");
                    Walk();
                }
        }
        void Walk()
        {
            lock (gate)
            {
                for (int calm = 0, had = -1; calm == 0 || quests.Count == 0 && calm < 4 /* there may be a version whose goals aren't found */; had = Size())
                {
                    if (had >= 0)
                        Thread.Sleep(250);
                    if (goals == 0)
                        goals = Table("?_ReadGoalData@COsiris@@IEAA_NAEAVCOsiSmartBuf@@@Z", false);
                    var s = Stamp();
                    LuaMemory.Together(WalkAll);
                    if (byKey.Count == 0)
                        throw new NotSupportedException("no story is loaded yet. Load a save first.");
                    if (had >= 0 && had != Size())
                    {
                        seen = 0;
                        throw new Loading();
                    }
                    if (had >= 0)
                        calm++;
                    seen = s;
                }
            }
            int Size() => HashCode.Combine(byKey.Count, quests.Count, byKey.Values.Count(f => f.Handle != 0), byKey.Values.Count(f => f.Sort == Sort.Facts)) & int.MaxValue;
        }
        void WalkAll()
        {
            var k = new Dictionary<int, (string, int)>();
            foreach (var (name, v) in Map(p.ReadPtr(types)))
                k[(int)(v & 0xFFFF)] = (name, (int)(v >> 16 & 0xFFFF));
            var keys = new Dictionary<string, Fn>();
            foreach (var (key, at) in Map(p.ReadPtr(functions)))
            {   // +18 how it is called, +20 the node that handles it, +30 what it is, +44 its number in the game
                var f = Get(at, 0x48);
                var sort = (Sort)I(f, 0x30);
                if (sort is < Sort.Event or > Sort.Ask || Q(f, 0x18) is var sig && sig < 0x10000)
                    continue;
                var s = Get(sig, 0x28);
                var list = Get(Q(s, 0x10), 0x18);
                long head = Q(list, 8);
                int count = (byte)I(list, 0x10);
                var mask = count > 0 && Q(s, 0x18) > 0x10000 ? Get(Q(s, 0x18), (count + 7) / 8) : new byte[32];
                var takes = new (int, bool)[count];
                long x = count == 0 ? 0 : Q(Get(head, 8), 0);
                for (int i = 0; i < count; i++)
                {
                    var n = Get(x, 0x18);
                    takes[i] = (BitConverter.ToUInt16(n, 0x10), sort is Sort.Query or Sort.SysQuery && (mask[i / 8] >> 7 - i % 8 & 1) != 0);
                    x = Q(n, 0);
                }
                if (!index.TryGetValue(key, out int no))
                {
                    index[key] = no = fns.Count;
                    fns.Add(null);
                }
                fns[no] = keys[key] = new Fn { Index = no, Key = key, Name = Str(Q(s, 8)), Sort = sort, At = at, Handle = (uint)I(f, 0x44), Takes = takes };
            }
            byKey = keys;
            byName = keys.Values.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.OrderBy(f => f.Takes.Length).ToList());
            foreach (var l in byName.Values)
                foreach (var f in l)
                    f.Class = l.Count(x => x.Sort == Sort.Facts) > 1 ? f.Key : f.Name;
            kinds = k;
            rows = new();
            quests = new();
            all = null;
            told = null;
            were.Clear();
            off.Clear();
            chains.Clear();
            ReadGoals();
        }
        void ReadGoals()
        {
            if (goals == 0 || p.ReadPtr(goals) is var t && t == 0)
                return;
            var o = new Dictionary<long, string>();
            foreach (var (name, at) in Map(t))
                o[at] = name;
            quests = o;
        }
        int Base(int type)
        {
            for (int i = 0; type > 5 && i < 9 && kinds.TryGetValue(type, out var k) && k.of != 0; i++)
                type = k.of;
            return type;
        }
        string Named(int type) => type switch { 1 => "integer", 2 => "integer64", 3 => "real", 4 => "text", 5 => "guid", _ => kinds.TryGetValue(type, out var k) ? k.name.ToLowerInvariant() : "value" };
        Kind Holds(int type) => Base(type) switch { 1 => Kind.Int32, 2 => Kind.Int64, 3 => Kind.Float, _ => Kind.Pointer };
        /// <summary>Values have no names of their own, only kinds, so they are told apart by those.</summary>
        IEnumerable<(string name, int type, bool gives)> Values(Fn f)
        {
            var had = new Dictionary<string, int>();
            foreach (var (t, g) in f.Takes)
            {
                var n = Named(t);
                int c = had[n] = had.GetValueOrDefault(n) + 1;
                yield return (c > 1 ? n + c : n, t, g);
            }
        }

        long Item(long list, int no) => list < 0x10000 || no <= 0 || Get(list, 16) is var b && no > I(b, 0) ? 0 : Q(Get(Q(b, 8) + (no - 1) * 8L, 8), 0);
        /// <summary>Where a database keeps its facts: +120 the list, +128 how many.</summary>
        long Store(Fn f)
        {
            var h = Get(f.At + 0x20, 16);
            long node = Item(Q(h, 8), I(h, 0));
            if (node == 0)
                return 0;
            h = Get(node + 0x20, 16);
            return Item(Q(h, 8), I(h, 0));
        }
        int Count(Fn f)
        {
            try
            {
                return Store(f) is var d and not 0 ? I(Get(d + 0x128, 4), 0) : 0;
            }
            catch (BadAddress) { return 0; }
        }
        List<long> Facts(Fn f, int max)
        {
            var o = new List<long>();
            long d = Store(f);
            if (d == 0)
                return o;
            long head = p.ReadPtr(d + 0x120);
            int n = p.I32(d + 0x128);
            if (n is < 0 or > 1000000)
                throw new NotSupportedException("this version of Osiris keeps its databases differently.");
            for (long x = p.ReadPtr(head); x != head && o.Count < Math.Min(n, max);)
            {
                var b = p.Read(x, 0x28);
                if (b[0x20] == f.Takes.Length && Q(b, 0x18) > 0x10000)
                {
                    o.Add(Q(b, 0x18));
                    lock (gate)
                        rows[Q(b, 0x18)] = Tag + Of + f.Index;
                }
                x = Q(b, 0);
            }
            return o;
        }

        // ---- classes and objects ----

        public void Forget()
        {
            lock (gate)
                seen = 0;
        }
        public List<ClassInfo> Classes()
        {
            Fresh();
            lock (gate)
            {
                if (all != null)
                    return all;
                var o = new List<ClassInfo> { new() { Id = Osi, Name = "Osi", Module = "story" }, new() { Id = Procs, Name = "Procedures", Module = "story" }, new() { Id = Asks, Name = "Questions", Module = "story" }, new() { Id = Events, Name = "Events", Module = "story" }, new() { Id = Goals, Name = "Goal", Module = "story" } };
                LuaMemory.Together(() => { foreach (var f in byKey.Values.Where(f => f.Sort == Sort.Facts).OrderBy(f => f.Key)) o.Add(new() { Id = Tag + Of + f.Index, Name = f.Class, Parent = "database", /* what the story's compiler made for itself, and what holds nothing, goes last */ Module = f.Name.Contains("__DEF__") || Count(f) == 0 ? "empty" : "story" }); foreach (var (at, name) in quests.OrderBy(q => q.Value, StringComparer.OrdinalIgnoreCase)) o.Add(GoalClass(at, name)); });
                return all = o;
            }
        }
        Fn FactsOf(long id)
        {
            lock (gate)
                return id >= Tag + Of && id < Tag + Of + fns.Count ? fns[(int)(id - Tag - Of)] : null;
        }
        public ClassInfo Get(long id)
        {
            if (Classes().FirstOrDefault(c => c.Id == id) is not { } c)
                return null;
            var o = new ClassInfo { Id = id, Name = c.Name, Parent = c.Parent, Module = c.Module, Fields = new(), Skip = new() };
            if (id == Goals)
            {
                o.Skip.AddRange(new[] { (0, 0x10), (0x14, 4), (0x20, 0x38), (0x59, 7) });
                o.Fields.Add(new()
                {
                    Name = "number",
                    Type = "integer",
                    Kind = Kind.Int32,
                    Offset = 0x10,
                    Owner = "Goal"
                });
                o.Fields.Add(new()
                {
                    Name = "name",
                    Type = "text",
                    Kind = Kind.Pointer,
                    Offset = 0x18,
                    Owner = "Goal"
                });
                o.Fields.Add(new()
                {
                    Name = "state",
                    Type = "state",
                    Kind = Kind.Byte,
                    Offset = 0x58,
                    Owner = "Goal",
                    Names = States
                });
            }
            if (FactsOf(id) is { } f)
            {
                int i = 0;
                foreach (var (n, t, _) in Values(f))
                {
                    int at = i++ * Cell;
                    var k = Holds(t);
                    int size = PCEngine.Values.Size(k, 8);
                    o.Skip.Add((at, 0x10));
                    o.Skip.Add((at + 0x10 + size, Cell - 0x10 - size));
                    o.Fields.Add(new()
                    {
                        Name = n,
                        Type = Named(t),
                        Kind = k,
                        Offset = at + 0x10,
                        Owner = c.Name
                    });
                }
            }
            return o;
        }
        /// <summary>Where to begin: the classes behind each of them.</summary>
        public List<(string name, string cls)> Starts() => new() { ("What the game can do", "Osi"), ("Procedures", "Procedures"), ("Goals", "Goal"), ("The party", "DB_PartOfTheTeam"), ("Who fights whom", "DB_Is_InCombat") };
        public long ClassAt(long at)
        {
            lock (gate)
                return rows.TryGetValue(at, out var id) ? id : quests.ContainsKey(at) ? Goals : 0;
        }
        public string NameAt(long at)
        {
            lock (gate)
                if (quests.TryGetValue(at, out var q))
                    return "Goal " + q;
            return ClassAt(at) is var c and not 0 ? FactsOf(c)?.Class : null;
        }
        public List<long> Instances(long id, int max)
        {
            Fresh();
            if (id >= Quest)
                lock (gate)
                    return quests.Keys.Where(at => I(Get(at + 0x10, 4), 0) == id - Quest).ToList();
            if (id == Goals)
                lock (gate)
                    return quests.OrderBy(q => q.Value, StringComparer.OrdinalIgnoreCase).Select(q => q.Key).Take(max).ToList();
            return FactsOf(id) is { Sort: Sort.Facts } f ? Facts(f, max) : new();
        }
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids)
        {
            lock (gate)
                return ids.Distinct().ToDictionary(id => id, id => id >= Quest ? 1 : id == Goals ? quests.Count : FactsOf(id) is { Sort: Sort.Facts } f ? Count(f) : 0);
        }
        static readonly string[] states = { "active", "completed", "not started", "completed" };
        public string Word(long names, long value, int size) => names == States && value is >= 0 and < 4 ? states[value] : null; public Dictionary<long, string> Listed(long id) => id == States ? new() { [0] = states[0], [2] = states[2], [3] = states[3] } : null; public long? Valued(long names, string word) => names == States && Array.LastIndexOf(states, word) is var i and >= 0 ? i : null;
        /// <summary>The facts of a database as rows of text and numbers; a character is told by its id alone, which is all the game looks at.</summary>
        public List<string[]> Rows(string name)
        {
            Fresh();
            if (Named(name).FirstOrDefault(f => f.Sort == Sort.Facts) is not { } f)
                return new();
            return Facts(f, 100000).Select(v => { var b = p.Read(v, f.Takes.Length * Cell); return f.Takes.Select((t, i) => Said(t.type, Q(b, i * Cell + 0x10), false)).ToArray(); }).ToList();
        }
        List<Fn> Named(string name)
        {
            lock (gate)
                return byKey.TryGetValue(name, out var one) ? new() { one } : byName.TryGetValue(name, out var l) ? l : new();
        }
        static readonly Regex id = new("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$"); public static string Id(string s) => s != null && id.Match(s) is { Success: true } m ? m.Value : s;
        string Said(int type, long v, bool quoted) => Holds(type) switch { Kind.Int32 => ((int)v).ToString(), Kind.Int64 => v.ToString(), Kind.Float => BitConverter.Int32BitsToSingle((int)v).ToString("R", CultureInfo.InvariantCulture), _ => (v < 0x10000 ? "" : p.Str(v, 1024)) is var s && quoted ? "\"" + s + "\"" : s };

        // ---- functions ----

        GameMethod Method(Fn f, long how = 0)
        {
            var m = new GameMethod { Id = (uint)f.Index | how, Owner = f.Sort switch { Sort.Facts => f.Class, Sort.Proc => "Procedures", Sort.Ask => "Questions", Sort.Event => "Events", _ => "Osi" }, Name = how == Add ? "Add" : how == Remove ? "Remove" : f.Name, Static = true, Free = true, Abstract = f.Sort == Sort.Ask, Written = true, Returns = "System.Void" };
            foreach (var (n, t, g) in Values(f))
                if (!g)
                    m.Takes.Add((n, null, Holds(t)));
            var gives = f.Takes.Where(t => t.gives).ToList();
            if (gives.Count > 0)
            {
                m.Returns = string.Join(", ", gives.Select(g => Named(g.type)));
                m.Gives = gives.Count == 1 && Holds(gives[0].type) is not Kind.Pointer and var k ? k : Kind.Auto;
            }
            else if (f.Sort == Sort.Query)
                m.Returns = "System.Boolean";
            return m;
        }
        public List<GameMethod> Methods(long id)
        {
            Fresh();
            if (FactsOf(id) is { Sort: Sort.Facts } d)
                return new() { Method(d, Add), Method(d, Remove) };
            if (id >= Quest)
            {
                var s = Told();
                lock (gate)
                    return (s.In.GetValueOrDefault((int)(id - Quest)) ?? new()).SelectMany(r => r.Uses.Where(u => u.how == 'd').Select(u => u.name)).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Named).Where(f => f.Sort is Sort.Proc or Sort.Ask).Select(f => Method(f)).OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
            }
            lock (gate)
                return byKey.Values.Where(f => id == Osi ? f.Sort is Sort.Call or Sort.Query : id == Procs ? f.Sort == Sort.Proc : id == Asks ? f.Sort == Sort.Ask : id == Events && f.Sort == Sort.Event).Where(f => !f.Name.Contains("__DEF__")).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Takes.Length).Select(f => Method(f)).ToList();
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf('.');
            var name = full[(cut + 1)..];
            if (cut > 0 && name is "Add" or "Remove" && Named(full[..cut]).FirstOrDefault(f => f.Sort == Sort.Facts) is { } d)
                return Method(d, name == "Add" ? Add : Remove);
            return cut > 0 && full[..cut] is not ("Osi" or "Procedures" or "Questions" or "Events") ? null : Named(name).FirstOrDefault(f => f.Sort is not (Sort.Facts or Sort.SysCall or Sort.SysQuery)) is { } m ? Method(m) : null;
        }
        /// <summary>A function by its name and how many values it is given. The same name can take two or four.</summary>
        public GameMethod Taking(string name, int given) => Named(name).Where(f => f.Sort is not (Sort.Facts or Sort.SysCall or Sort.SysQuery)).Select(f => Method(f)).OrderBy(m => m.Takes.Count == given ? 0 : 1).FirstOrDefault(); public bool Has(string name) => Named(name).Count > 0;

        public bool IsFacts(string name) => Named(name).Any(f => f.Sort == Sort.Facts); public string Invoke(GameMethod m, long self, IReadOnlyList<string> given) => Do(m, given, null);
        /// <summary>The same, with each answer by itself.</summary>
        public string Do(GameMethod m, IReadOnlyList<string> given, List<(Kind, string)> answers)
        {
            Fresh();
            Fn f;
            lock (gate)
                f = fns[(int)(m.Id & 0xFFFFFFFF)];
            long how = m.Id & (Add | Remove);
            if (f.Sort == Sort.Ask)
                throw new NotSupportedException("The story only asks this inside its own rules, so it can't be called.");
            if (m.Takes.Count != given.Count)
                throw new ArgumentException(m.Wants);
            lock (calling)
            {
                if (mem == 0)
                    mem = p.Alloc(Room + 0x1000);
                int n = f.Takes.Length, text = Math.Max(1, n) * Desc, next = 0;
                var b = new byte[Room];
                for (int i = 0; i < n; i++)
                {   // a list: +0 the next, +8 the value, +10 its kind
                    var (type, gives) = f.Takes[i];
                    int k = Base(type);
                    long v = 0;
                    if (!gives)
                    {
                        var s = given[next++].Trim();
                        if (s.Length > 1 && s[0] == '"' && s[^1] == '"')
                            s = s[1..^1];
                        if (s == "null")
                            s = k == 5 ? Nobody : k == 4 ? "" : "0";
                        if (k == 1 && s is "true" or "false")
                            s = s == "true" ? "1" : "0";
                        var bad = new ArgumentException($"{m.Takes[next - 1].name} of {m.Name} is {(k is 1 or 2 ? "a whole number" : "a number")}, not \"{s}\".");
                        if (k is 1 or 2)
                            v = long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var w) && (k == 2 || w is >= int.MinValue and <= uint.MaxValue) ? k == 1 ? (uint)w : w : throw bad;
                        else if (k == 3)
                            v = float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? (uint)BitConverter.SingleToInt32Bits(r) : throw bad;
                        else
                        {
                            var t = Encoding.UTF8.GetBytes(s);
                            if (text + t.Length + 1 > Room - Outs)
                                throw new ArgumentException("That text is too long for one call.");
                            t.CopyTo(b, text);
                            v = mem + text;
                            text += t.Length + 1;
                        }
                    }
                    if (i + 1 < n)
                        BitConverter.GetBytes(mem + (i + 1) * Desc).CopyTo(b, i * Desc);
                    BitConverter.GetBytes(v).CopyTo(b, i * Desc + 8);
                    b[i * Desc + 16] = (byte)k;
                }
                p.Write(mem, b.AsSpan(0, text).ToArray());
                long args = n == 0 ? 0 : mem;
                if (how == 0 && f.Sort == Sort.Event)
                    return Run(E(EventName), Self, f.Handle, args) is var r0 && (r0 & 0xFF) == 0 ? "Done." : "No rule of the story listens to it.";
                if (how != 0 || f.Sort == Sort.Proc)
                    return Fire(f, how == Remove, args);
                if ((Ask(f, p.ReadPtr(Handlers + (f.Sort == Sort.Call ? 8 : 16)), args) & 0xFF) == 0)
                    return f.Sort == Sort.Query ? m.Returns == "System.Boolean" ? "false" : "null" : throw new InvalidOperationException("The game refused it. Mostly that means a value it doesn't know, or somebody who isn't there right now.");
                if (f.Sort == Sort.Call)
                    return "Done.";
                var back = p.Read(mem, Math.Max(1, n) * Desc);
                var said = f.Takes.Select((t, i) => (t, i)).Where(x => x.t.gives).Select(x => { var v = Q(back, x.i * Desc + 8); if (Holds(x.t.type) == Kind.Pointer && v > 0x10000 && x.i < Outs / Out) v = mem + Room - Outs + x.i * Out; answers?.Add((Holds(x.t.type), Said(x.t.type, v, false))); return Said(x.t.type, v, true); }).ToList();
                return said.Count == 0 ? "true" : string.Join(", ", said);
            }
        }
        /// <summary>Texts the game answers with are only lent: a moment later something else is written there. So they are copied before the story goes on.</summary>
        long Ask(Fn f, long fn, long args)
        {
            var texts = Enumerable.Range(0, Math.Min(f.Takes.Length, Outs / Out)).Where(i => f.Takes[i].gives && Holds(f.Takes[i].type) == Kind.Pointer).ToList();
            if (texts.Count == 0)
                return Run(fn, f.Handle, args);
            long code = mem + Room, kept = code + 0xF00;
            var a = new Asm().Raw(0x48, 0x83, 0xEC, 0x28).Raw(0x48, 0xB9).Q(f.Handle).Raw(0x48, 0xBA).Q(args).Raw(0x48, 0xB8).Q(fn).Raw(0xFF, 0xD0).Raw(0x49, 0xBB).Q(kept).Raw(0x49, 0x89, 0x03);
            foreach (int i in texts)
                a.Raw(0x48, 0xB8).Q(args + i * Desc + 8).Raw(0x4C, 0x8B, 0x00) // r8: what it lent
                .Raw(0x49, 0xB9).Q(mem + Room - Outs + i * Out).Raw(0x41, 0xC6, 0x01, 0x00).Raw(0x4D, 0x85, 0xC0, 0x74, 0x1D).Raw(0xB9).D(Out - 1) // r9: ours, empty when there is none; ecx: how much fits
                .Raw(0x41, 0x8A, 0x10, 0x41, 0x88, 0x11, 0x49, 0xFF, 0xC0, 0x49, 0xFF, 0xC1, 0x84, 0xD2, 0x74, 0x08, 0xFF, 0xC9, 0x75, 0xEC, 0x41, 0xC6, 0x01, 0x00); // letter by letter, to its end
            p.Write(code, a.Raw(0x49, 0xBB).Q(kept).Raw(0x49, 0x8B, 0x03).Raw(0x48, 0x83, 0xC4, 0x28, 0xC3).Bytes(code));
            return Run(code);
        }
        const string EventName = "?Event@COsiris@@QEAA?AW4ReturnCode@osi@@IPEAVCOsiArgumentDesc@@@Z"; long Self => p.ReadPtr(E("?OsirisObject@COsiris@@2PEAV1@EA")) is var s and not 0 ? s : throw new InvalidOperationException("No story is loaded right now.");
        long handlers; /* where the game's own two functions for calls and queries are kept: what the library copies them to when the game hands them over */ long Handlers => handlers != 0 ? handlers : handlers = Insns(E("?RegisterDIVFunctions@COsiris@@QEAAXPEAUTOsirisInitFunction@@@Z"), 0x30).Where(i => i.Mnemonic == Iced.Intel.Mnemonic.Lea && i.IsIPRelativeMemoryOperand).Select(i => (long)i.IPRelativeMemoryAddress).FirstOrDefault() is var h and not 0 ? h : throw new NotSupportedException("this version of Osiris is laid out differently.");

        /// <summary>On the story's own thread. Baldur's Gate 3 has a function that lets the story go on, every tick; elsewhere it is when something happens in the story.</summary>
        long Run(long fn, params long[] args)
        {
            if (server == null)
            {
                var hit = p.ScanAll(p.Main, "48 89 5C 24 08 57 48 83 EC 20 48 8B F9 48 81 C1 E0 00 00 00 E8 ?? ?? ?? ?? 48 8D 8F E0 00 00 00 E8 ?? ?? ?? ?? 84 C0", 2);
                server = new MainThread(p, hit.Count == 1 ? hit[0] : E(EventName));
            }
            if (Environment.TickCount64 - ran > 1000)
            {
                long was = server.Frames;
                for (int i = 0; i < 300 && server.Frames == was; i++)
                    Thread.Sleep(10);
                if (server.Frames == was)
                    throw new TimeoutException("The story stands still. Load a save and let the game go on, then try again.");
            }
            var back = server.Run(fn, 8000, args);
            ran = Environment.TickCount64;
            return back;
        }
        int remove; /* which of a node's functions takes a fact away: the one used where the library writes "delete fact" to its log */
        int Removal()
        {
            if (remove != 0)
                return remove;
            long text = p.ScanAll(lib, string.Join(" ", " [delete fact]"u8.ToArray().Select(x => x.ToString("X2"))), 2).FirstOrDefault();
            if (text != 0)
                foreach (var r in p.Map().Where(r => r.Base >= lib.Base && r.Base < lib.Base + lib.Size && r.Code))
                {
                    var b = p.Read(r.Base, (int)r.Size);
                    for (int i = 0; i + 7 < b.Length; i++)
                        if (b[i + 1] == 0x8D && (b[i + 2] & 0xC7) == 5 && (b[i] & 0xF8) == 0x48 && r.Base + i + 7 + I(b, i + 3) == text)
                            foreach (var x in Insns(r.Base + i, 0x400))
                                if (x.FlowControl is Iced.Intel.FlowControl.IndirectCall or Iced.Intel.FlowControl.IndirectBranch && x.Op0Kind == Iced.Intel.OpKind.Memory && !x.IsIPRelativeMemoryOperand)
                                    return x.MemoryDisplacement64 is > 0 and < 0x200 and var d && d % 8 == 0 ? remove = (int)d : throw new NotSupportedException("this version of Osiris takes facts away differently.");
                }
            throw new NotSupportedException("this version of Osiris takes facts away differently.");
        }
        /// <summary>
        /// Procedures and databases are reached the way events are: the library hands the values to the node of the function. An event nobody listens to has no node, so for one call it gets
        /// the node that is wanted. All of that happens in one go on the story's thread. To take a fact away, the node is one of ours that passes the values on to the function that does it.
        /// </summary>
        string Fire(Fn f, bool away, long args)
        {
            Fn free;
            lock (gate)
                free = byKey.Values.Where(x => x.Sort == Sort.Event).FirstOrDefault(x => I(Get(x.At + 0x20, 16), 0) == 0) ?? throw new NotSupportedException("this story uses every event, so PCEngine has no way in.");
            var node = p.Read(f.At + 0x20, 16);
            long real = Item(Q(node, 8), I(node, 0));
            if (real == 0)
                throw new InvalidOperationException("The story has no rule for it.");
            int before = f.Sort == Sort.Facts ? Count(f) : 0;
            long code = mem + Room, data = code + 0x200, slot = free.At + 0x20;
            var was = p.Read(slot, 16);
            p.Write(data, was);
            if (away)
            {
                long list = data + 0x20, ours = data + 0x40, table = data + 0x60, pass = code + 0x180;
                p.Write(list, 1L);
                p.Write(list + 8, list + 0x10);
                p.Write(list + 0x10, ours);
                p.Write(ours, table);
                for (int i = 0; i < 40; i++)
                    p.Write(table + i * 8, pass);
                p.Write(pass, new Asm().Raw(0x48, 0xB9).Q(real).Raw(0x48, 0x8B, 0x01, 0xFF, 0xA0).D(Removal()).Bytes(pass));
                BitConverter.GetBytes(1L).CopyTo(node, 0);
                BitConverter.GetBytes(list).CopyTo(node, 8);
            }
            p.Write(data + 0x10, node);
            var a = new Asm().Raw(0x48, 0x83, 0xEC, 0x28).Raw(0x48, 0xB8).Q(data + 0x10).Raw(0x0F, 0x10, 0x00).Raw(0x48, 0xB8).Q(slot).Raw(0x0F, 0x11, 0x00) // the event gets the node
                .Raw(0x48, 0xB9).Q(Self).Raw(0x48, 0xBA).Q(free.Handle).Raw(0x49, 0xB8).Q(args).Raw(0x48, 0xB8).Q(E(EventName)).Raw(0xFF, 0xD0) // happens
                .Raw(0x48, 0xB9).Q(data).Raw(0x0F, 0x10, 0x01).Raw(0x48, 0xB9).Q(slot).Raw(0x0F, 0x11, 0x01).Raw(0x48, 0x83, 0xC4, 0x28, 0xC3);
            p.Write(code, a.Bytes(code)); // and is as it was
            if ((Run(code) & 0xFF) != 0)
                throw new InvalidOperationException("The story didn't take it.");
            if (f.Sort != Sort.Facts)
                return "Done.";
            int now = Count(f);
            return now == before ? away ? "There is no such fact." : "That fact was there already." : $"Done. {(now == 1 ? "1 fact" : $"{now:N0} facts")} now.";
        }
    }
}
