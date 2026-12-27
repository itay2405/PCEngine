using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>
    /// A game's Lua as classes and objects. Lua has only tables, so a class here is a table with a name: how scripts reach it, "G.player". What scripts keep in local variables
    /// is found through the functions that use them, and shown under the script's file.
    /// </summary>
    public sealed partial class LuaView : IEngine
    {
        sealed class Def
        {
            public int Index; public string Name; public long At; public string File; public bool Lib, Listed; public List<(string name, LuaValue f)> Functions = new(); public Dictionary<long, (string name, long at)> Shared; public long Class; public Def Base;
        }
        sealed class Fn
        {
            public string Name; public Def Of; public LuaValue Value; public LuaMemory.Function F; public bool Self;
        }
        const long Tag = 0x1A0000000000, ListOnly = 1L << 32; const string Lib = "Lua"; static readonly HashSet<string> Known = new() { "string", "table", "math", "os", "io", "debug", "coroutine", "package", "bit", "bit32", "utf8", "ffi", "jit", "love", "_G" };
        readonly Proc p; public readonly LuaMemory M; readonly object gate = new(); List<Def> defs = new(); Dictionary<long, Def> byTable = new(); /* where a table keeps its values, and whose they are */ readonly System.Collections.Concurrent.ConcurrentDictionary<long, Def> homes = new(); readonly Dictionary<string, Def> byFile = new(); Dictionary<string, Def> byName = new(); readonly List<Fn> fns = new(); readonly Dictionary<(long, long), int> fnOf = new(); List<long> native = new(); LuaRun run; string cannot; DateTime walked; List<ClassInfo> all;
        readonly string folder;
        LuaView(LuaMemory m)
        {
            p = m.P;
            M = m;
            folder = (Path.GetDirectoryName(p.PathOf(p.Main)) ?? "?").Replace('\\', '/') + "/";
            Walk();
        }
        public static LuaView For(Proc p) => LuaMemory.Likely(p) && LuaMemory.For(p) is { } m ? new LuaView(m) : null;
        public string Title => M.Shape.Name; public string Tongue => "Lua"; public bool Interprets => true; public bool Foreign(string module) => module == Lib;

        string Nice(string source)
        {
            if (source == null)
                return "?";
            if (source.Length > 0 && source[0] is '@' or '=')
            {
                var n = source[1..].Replace('\\', '/');
                if (n.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                    n = n[folder.Length..];
                return n.StartsWith("./", StringComparison.Ordinal) ? n[2..] : n;
            }
            var l = source.TrimStart().Split('\n')[0].Trim();
            return "script \"" + (l.Length > 40 ? l[..40] + "\u2026" : l) + "\"";
        }
        static bool Word(string s) => s.Length > 0 && !char.IsDigit(s[0]) && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

        /// <summary>Goes through everything scripts can reach, nearest first, so each table gets its shortest name.</summary>
        void Walk() => LuaMemory.Together(WalkAll);
        void WalkAll()
        {
            var now = new Dictionary<long, Def>();
            var next = new List<Def>();
            var funcs = new HashSet<long>();
            var nat = new List<long>();
            var texts = new Dictionary<long, string>();
            string Text(long at) => texts.TryGetValue(at, out var t) ? t : texts[at] = M.Text(at);
            foreach (var f in byFile.Values)
            {
                f.Functions = new();
                f.Shared = new();
            }
            var near = new Queue<(Def d, int deep)>();
            var far = new Queue<(Def, int)>();
            var last = new Queue<(Def, int)>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int read = 0;
            var metas = new List<(Def d, long meta)>();
            Def Add(long at, string name, bool lib, bool listed, int deep, Queue<(Def, int)> q)
            {
                if (at == 0 || now.ContainsKey(at))
                    return null;
                if (!byTable.TryGetValue(at, out var d))
                    d = new Def { At = at };
                d.Name = name;
                d.Lib = lib;
                d.Listed = listed;
                d.Functions = new();
                d.Class = 0;
                d.Base = null;
                now[at] = d;
                next.Add(d);
                q.Enqueue((d, deep));
                return d;
            }
            void Function(LuaValue v, string name, Def owner)
            {
                if (!funcs.Add(v.To))
                    return;
                var f = M.Read(v.To, v.Kind);
                if (f == null)
                    return;
                if (!f.Script)
                {
                    if (f.Native > 0 && v.Kind == LuaKind.Function)
                        nat.Add(v.To);
                    return;
                }
                var file = Nice(f.Source);
                if (!byFile.TryGetValue(file, out var d))
                    byFile[file] = d = new Def { Name = file, File = f.Source, Listed = true, Shared = new() };
                if (owner == null || owner.At == M.Globals)
                    d.Functions.Add((name, v));
                foreach (var s in f.Shared)
                {
                    if (s.name is null or "_ENV")
                        continue;
                    d.Shared[s.shared] = (s.name, s.at);
                    if (s.value.Kind == LuaKind.Table)
                        Add(s.value.To, s.name, false, true, 1, far);
                    else if (s.value.Kind == LuaKind.Function)
                        Function(s.value, s.name, null);
                }
            }
            Add(M.Globals, "_G", false, true, 0, near);
            foreach (var q in new[] { near, far, last })
            {
                if (q == last && M.Registry != 0)
                    Add(M.Registry, "registry", true, true, 3, last);
                while (q.Count > 0 || far.Count > 0 && q == last)
                {
                    var (d, deep) = q.Count > 0 ? q.Dequeue() : far.Dequeue();
                    if (++read > 1000000 || clock.ElapsedMilliseconds > 8000)
                    {
                        Log.Write($"lua: stopped after {read} tables");
                        goto done;
                    }
                    var t = M.Read(d.At);
                    if (t == null)
                        continue;
                    if (t.Meta != 0)
                        metas.Add((d, t.Meta));
                    bool loaded = d.Name == "package.loaded";
                    foreach (var e in M.Entries(t))
                    {
                        var k = e.Key.Kind == LuaKind.Text ? Text(e.Key.To) : e.Key.Kind == LuaKind.Number ? "[" + e.Key.Number.ToString("R", CultureInfo.InvariantCulture) + "]" : null;
                        if (k == null)
                        {
                            if (e.Key.Kind == LuaKind.Table)
                                Add(e.Key.To, "table", d.Lib, false, deep + 1, q);
                            k = "[]";
                        }
                        if (k == "")
                            k = "[\"\"]";
                        bool item = k[0] == '[';
                        var full = d.At == M.Globals || loaded ? k : item ? d.Name + k : Word(k) ? d.Name + "." + k : d.Name + "[\"" + k + "\"]";
                        if (e.Value.Kind == LuaKind.Table)
                            Add(e.Value.To, full, d.Lib || (d.At == M.Globals || loaded) && Known.Contains(k), d.Listed && !item && (deep < 4 || k == "__index"), deep + 1, q);
                        else if (e.Value.Kind is LuaKind.Function or LuaKind.Native)
                        {
                            if (!item)
                                d.Functions.Add((k, e.Value));
                            Function(e.Value, k, d);
                        }
                        else if (e.Value.Kind == LuaKind.User && M.MetaOf(e.Value) is var um and > 0x10000)
                            Add(um, "registry." + k, true, false, deep + 1, q);
                    }
                    foreach (var (_, v, _, _) in M.List(t))
                        if (v.Kind == LuaKind.Table)
                            Add(v.To, d.Name + "[]", d.Lib, false, deep + 1, q);
                        else if (v.Kind == LuaKind.Function)
                            Function(v, "function", d);
                    if (t.Meta != 0)
                        Add(t.Meta, d.Name + "'s metatable", d.Lib, false, deep + 1, q);
                }
            }
        done:
            foreach (var (d, meta) in metas)
            {
                var c = ClassOf(meta, now);
                if (c != null && c != d)
                {
                    if (d.Functions.Any(f => !f.name.StartsWith("__")))
                        d.Base = c;
                    else
                        d.Class = c.At;
                }
            }
            lock (gate)
            {
                foreach (var d in next.Concat(byFile.Values))
                    if (d.Index == 0)
                    {
                        defs.Add(d);
                        d.Index = defs.Count;
                    }
                byTable = now;
                native = nat;
                walked = DateTime.UtcNow;
                all = null;
                var names = new Dictionary<string, Def>();
                foreach (var d in next.Where(d => d.Listed).Concat(byFile.Values))
                    names.TryAdd(d.Name, d);
                byName = names;
            }
        }
        /// <summary>A class in Lua is what objects look in for what they don't have themselves: __index of their metatable.</summary>
        Def ClassOf(long meta, Dictionary<long, Def> known)
        {
            var mt = M.Read(meta);
            var i = M.Field(mt, "__index");
            return i.Kind == LuaKind.Table && known.TryGetValue(i.To, out var d) ? d : known.GetValueOrDefault(meta) is { } m && (i.Kind != LuaKind.Nil || !m.Name.EndsWith("'s metatable")) ? m : null;
        }
        void Fresh(int seconds)
        {
            if (DateTime.UtcNow - walked > TimeSpan.FromSeconds(seconds))
                Walk();
        }

        // ---- classes and objects ----

        Def ById(long id)
        {
            int i = (int)(id & 0xFFFFFFFF);
            return i > 0 && i <= defs.Count ? defs[i - 1] : null;
        }
        Def At(long table)
        {
            if (byTable.TryGetValue(table, out var d))
                return d;
            if (M.Read(table) is not { } t)
                return null;
            lock (gate)
            {
                d = new Def { At = table, Name = "table" };
                if (t.Meta != 0 && ClassOf(t.Meta, byTable) is { } c)
                    d.Class = c.At;
                defs.Add(d);
                d.Index = defs.Count;
                byTable[table] = d;
                return d;
            }
        }
        public long Plain(long v) => M.Shape.Jit == 64 && v >> 47 is < 0 ? v & (1L << 47) - 1 : (M.Shape.Jit == 32 && (uint)(v >> 32) > 0xFFFFFFF0 || M.Shape.Hidden) ? (uint)v : v;
        static bool Used(LuaMemory m, LuaMemory.Table t) => t.NodeCount > 1 || m.Entries(t).Any();
        /// <summary>A table's own bytes only lead elsewhere: to its named values, or to its list when it has only that.</summary>
        public long Home(long at)
        {
            at = Plain(at);
            if (homes.ContainsKey(at) || M.Read(at) is not { } t || At(at) is not { } d)
                return at;
            long h = Used(M, t) ? t.Nodes : t.ListCount > 0 && M.Shape.Version != 55 ? t.List : 0;
            if (h == 0)
                return at;
            homes[h] = d;
            return h;
        }
        /// <summary>The table whose values this lies among, by where it begins and ends: what stands at its beginning may be a plain number.</summary>
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, string> words = new();
        /// <summary>Where the value lies right now that a way by names leads to: _G.gold, main.current.player.hp, units[2].level. 0 when nowhere. Only the tables on the way are read, so it can be asked often: a table that grows moves everything in it.</summary>
        internal long Cell(IReadOnlyList<string> parts)
        {
            var at = Cell(parts, words);
            if (at != 0)
                return at;
            words.Clear(); // a text that is gone may have left its place to another
            return Cell(parts, words);
        }
        long Cell(IReadOnlyList<string> parts, System.Collections.Concurrent.ConcurrentDictionary<long, string> known)
        {
            long table = M.Globals;
            for (int i = parts[0] == "_G" ? 1 : 0; i < parts.Count; i++)
            {
                if (M.Read(table) is not { } t)
                    return 0;
                var key = parts[i];
                double number = key[0] == '[' && double.TryParse(key.Trim('[', ']'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN;
                if (double.IsNaN(number))
                    key = key.Trim('[', ']', '"');
                (LuaValue v, long at) hit = default;
                foreach (var e in M.Entries(t))
                    if (e.Key.Kind == LuaKind.Number ? e.Key.Number == number : e.Key.Kind == LuaKind.Text && known.GetOrAdd(e.Key.To, M.Text) == key && M.Text(e.Key.To) == key)
                    {
                        hit = (e.Value, t.Nodes + e.At);
                        break;
                    }
                if (hit.at == 0 && !double.IsNaN(number))
                    hit = M.List(t).Where(x => x.number == number).Select(x => (x.value, x.at)).FirstOrDefault();
                if (hit.at == 0)
                    return 0;
                if (i == parts.Count - 1)
                    return Of(key, hit.v, hit.at, 0, null, true).At;
                if (hit.v.Kind != LuaKind.Table)
                    return 0;
                table = hit.v.To;
            }
            return 0;
        }
        /// <summary>The way by names to a value, when there is one. Null otherwise.</summary>
        internal string Way(long at)
        {
            Fresh(20);
            var (o, k) = Around(at);
            if (k == 0) // found by searching: the table it is in was never opened
            {
                Def[] tables;
                lock (gate)
                    tables = byTable.Values.ToArray();
                foreach (var x in tables)
                    if (M.Read(x.At) is { } t && at >= t.Nodes && at < t.Nodes + (long)t.NodeCount * M.Shape.Node)
                    {
                        Home(x.At);
                        (o, k) = Around(at);
                        break;
                    }
            }
            if (k == 0 || ById(k) is not { File: null } d || Get(k).Fields.FirstOrDefault(f => (f.Static ? f.At : o + f.Offset) == at) is not { } f)
                return null;
            var way = d.Name + (f.Name[0] == '[' ? "" : ".") + f.Name;
            var parts = Parts(way);
            return parts.Length > 1 && Cell(parts) == at ? way : null;
        }
        internal static string[] Parts(string way) => System.Text.RegularExpressions.Regex.Matches(way, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
        internal (long o, long k) Around(long at)
        {
            long o = 0;
            foreach (var h in homes.Keys)
                if (h <= at && h > o)
                    o = h;
            if (o == 0 || ClassAt(o) is not (var k and not 0) || M.Read(homes[o].At) is not { } t)
                return default;
            return at < o + ((k & ListOnly) != 0 ? (long)t.ListCount * M.Shape.Cell : (long)t.NodeCount * M.Shape.Node) ? (o, k) : default;
        }
        public long ClassAt(long at)
        {
            if (at < 0x10000)
                return 0;
            if (homes.TryGetValue(at, out var d))
            {
                if (M.Read(d.At) is { } t)
                {
                    if (t.Nodes == at && Used(M, t))
                        return Tag + d.Index;
                    if (t.List == at)
                        return Tag + d.Index | ListOnly;
                }
                return 0;
            }
            return p.TryRead(at, 16, out var h) && M.Shape.IsHead(h[M.Shape.Head], LuaKind.Table) && At(at) is { } o ? Tag + o.Index | Whole : 0;
        }
        const long Whole = 1L << 33; // the table itself, not what is in it
        string NameOf(Def d) => d.Class != 0 && byTable.TryGetValue(d.Class, out var c) ? c.Name : d.Name;
        public List<ClassInfo> Classes()
        {
            Fresh(20);
            lock (gate)
                return all ??= byTable.Values.Where(d => d.Listed).Concat(byFile.Values).Select(d => new ClassInfo { Id = Tag + d.Index, Name = d.Name, Parent = d.Base?.Name ?? (d.Class != 0 ? NameOf(d) : null), Module = d.Lib ? Lib : "game" }).ToList();
        }
        const long YesNo = 1;
        Field Of(string name, LuaValue v, long at, int off, string owner, bool fixedPlace)
        {
            var s = M.Shape;
            var f = new Field { Name = name, Owner = owner, Offset = off, Static = fixedPlace };
            int more = 0;
            switch (v.Kind)
            {
                case LuaKind.Number:
                    f.Kind = v.Whole ? s.Jit != 0 ? Kind.Int32 : Kind.Int64 : M.Short ? Kind.Float : Kind.Double;
                    f.Type = "number";
                    break;
                case LuaKind.Bool:
                    f.Type = "yes or no";
                    f.Names = YesNo;
                    f.Kind = s.Jit == 64 ? Kind.Int64 : s.Version >= 54 ? Kind.Byte : Kind.Int32;
                    more = s.Version >= 54 ? 8 : s.Jit == 32 ? 4 : 0;
                    break;
                case LuaKind.Text:
                    f.Type = "text";
                    f.Kind = Kind.Pointer;
                    break;
                case LuaKind.Table:
                    f.Type = At(v.To) is { Class: not 0 } d ? NameOf(d) : "table";
                    f.Kind = Kind.Pointer;
                    break;
                default:
                    f.Type = v.Kind is LuaKind.Function or LuaKind.Native ? "function" : v.Kind == LuaKind.Thread ? "coroutine" : "the program's";
                    f.Kind = Kind.Pointer;
                    break;
            }
            f.Offset += more;
            if (fixedPlace)
                f.At = at + more;
            return f;
        }
        public string Word(long names, long value, int size)
        {
            if (names != YesNo)
                return null;
            var s = M.Shape;
            if (s.Jit == 64)
                return value == ~(1L << 47) ? "false" : value == ~(2L << 47) ? "true" : null;
            if (s.Jit == 32)
                return (uint)value == 0xFFFFFFFE ? "false" : (uint)value == 0xFFFFFFFD ? "true" : null;
            return s.Version >= 54 ? value == 1 ? "false" : value == 0x11 ? "true" : null : value == 0 ? "false" : value == 1 ? "true" : null;
        }
        public ClassInfo Get(long id)
        {
            var d = ById(id);
            if (d == null)
                return null;
            var c = new ClassInfo { Id = id, Name = NameOf(d), Parent = d.Base?.Name, Module = d.Lib ? Lib : "game", Fields = new(), Skip = new() };
            if (d.File != null)
            {
                c.Name = d.Name;
                foreach (var (name, at) in d.Shared.Values.OrderBy(x => x.name))
                    if (p.TryRead(at, M.Shape.Cell, out var b) && M.Value(b, 0) is { Kind: not LuaKind.Nil } v)
                        c.Fields.Add(Of(name, v, at, 0, d.Name, true));
                return c;
            }
            var t = M.Read(d.At);
            if (t == null)
                return c;
            int size = M.Shape.Node, step = p.PtrSize;
            if ((id & Whole) != 0)
            {
                c.Fields.Add(new Field { Name = "names", Type = "the named values", Kind = Kind.Pointer, Offset = M.Shape.Nodes, Owner = c.Name });
                if (t.ListCount > 0)
                    c.Fields.Add(new Field { Name = "list", Type = "the list", Kind = Kind.Pointer, Offset = M.Shape.Lists, Owner = c.Name });
                if (M.Shape.Version == 55 && !Used(M, t)) /* values and their kinds lie apart there, so they are listed instead */
                    foreach (var (n, v, at, _) in M.List(t).Take(500))
                        c.Fields.Add(Of($"[{n}]", v, at, 0, c.Name, true));
                return c;
            }
            void Put(Field f, int from, int whole)
            {
                c.Fields.Add(f);
                int n = Values.Size(f.Kind, p.PtrSize);
                if (f.Offset > from)
                    c.Skip.Add((from, f.Offset - from));
                if (f.Offset + n < from + whole)
                    c.Skip.Add((f.Offset + n, from + whole - f.Offset - n));
            }
            if ((id & ListOnly) != 0)
            {
                foreach (var (n, v, at, _) in M.List(t).Take(2000))
                    Put(Of($"[{n}]", v, at, (int)(at - t.List), c.Name, false), (int)(at - t.List), M.Shape.Cell);
                return c;
            }
            int done = 0;
            foreach (var e in M.Entries(t))
            {
                if (e.At > done)
                    c.Skip.Add((done, e.At - done));
                var k = e.Key.Kind == LuaKind.Text ? M.Text(e.Key.To) : e.Key.Kind == LuaKind.Number ? $"[{e.Key.Number.ToString("R", CultureInfo.InvariantCulture)}]" : $"[{e.Key.Kind}]".ToLowerInvariant();
                Put(Of(k, e.Value, 0, e.At, c.Name, false), e.At, size);
                done = e.At + size;
            }
            foreach (var (n, v, at, _) in M.List(t).Take(500))
                c.Fields.Add(Of($"[{n}]", v, at, 0, c.Name, true));
            return c;
        }
        public List<long> Instances(long id, int max)
        {
            Walk();
            var d = ById(id);
            if (d == null || d.File != null)
                return new();
            var l = byTable.Values.Where(x => x.Class == d.At || x.Class != 0 && Under(byTable.GetValueOrDefault(x.Class), d)).OrderBy(x => x.Name.Length).Select(x => x.At).Take(max).ToList();
            if (l.Count == 0)
                l.Add(d.At);
            return l.Select(Home).ToList();
        }
        /// <summary>The same number of everyone else: what other tables keep under the same name, as the same kind of number.</summary>
        public List<long> Same(long at)
        {
            var (o, k) = Owners.Before(this, p, at, null);
            if (k == 0 || (k & (Whole | ListOnly)) != 0 || ById(k) is not { } d || M.Read(d.At) is not { } t || t.Nodes != o)
                return null;
            var mine = M.Entries(t).FirstOrDefault(e => at - o - e.At is >= 0 and var in_ && in_ < M.Shape.Node);
            if (mine.Key.Kind != LuaKind.Text || M.Text(mine.Key.To) is not { } name)
                return null;
            Fresh(3); /* who came since */
            var l = new List<long>();
            foreach (var x in byTable.Values)
                if (x.At != d.At && M.Read(x.At) is { } other)
                    foreach (var e in M.Entries(other))
                        if (e.Key.Kind == LuaKind.Text && e.Value.Kind == mine.Value.Kind && e.Value.Whole == mine.Value.Whole && (e.Key.To == mine.Key.To || M.Text(e.Key.To) == name))
                            l.Add(other.Nodes + e.At + (at - o - mine.At));
            return l;
        }
        static bool Under(Def d, Def what)
        {
            for (int n = 0; d != null && n++ < 32; d = d.Base)
                if (d == what)
                    return true;
            return false;
        }
        public List<(string name, long at)> Roots() => byTable.Values.Where(d => !d.Lib && d.Listed && d.Functions.Count == 0 && d.At != M.Globals && !d.Name.Contains('.')).Select(d => (d, n: M.Read(d.At) is { } t ? M.Entries(t).Count() : 0)).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(8).Select(x => (x.d.Name, x.d.At)).Append(("_G", M.Globals)).ToList();
        public (Look, string)? Shown(long v)
        {
            v = Plain(v);
            if (v < 0x10000 || !p.TryRead(v, 16, out var h))
                return null;
            if (M.Shape.IsHead(h[M.Shape.Head], LuaKind.Text) && M.Text(v) is { } t)
                return (Look.Text, "\"" + (t.Length > 200 ? t[..200] + "\u2026" : t).Replace("\n", "\\n") + "\"");
            if (M.Shape.IsHead(h[M.Shape.Head], LuaKind.Function) && M.Read(v, LuaKind.Function) is { } f)
                return (Look.Code, f.Script ? $"{Nice(f.Source)}:{f.First}" : f.Native > 0 ? "the program's code" : "built in");
            return null;
        }

        // ---- functions ----

        public List<GameMethod> Methods(long id)
        {
            var d = ById(id);
            if (d == null)
                return new();
            if (d.Class != 0 && byTable.TryGetValue(d.Class, out var c))
                d = c;
            var o = new List<GameMethod>();
            var seen = new HashSet<string>();
            for (int n = 0; d != null && n++ < 16; d = d.Base)
                foreach (var (name, v) in d.Functions.ToList())
                {
                    if (!seen.Add(name))
                        continue;
                    var f = M.Read(v.To, v.Kind);
                    if (f == null)
                        continue;
                    int i;
                    lock (gate)
                    {
                        if (!fnOf.TryGetValue((d.Index, v.To), out i))
                        {
                            fns.Add(new Fn());
                            fnOf[(d.Index, v.To)] = i = fns.Count;
                        }
                        var x = fns[i - 1];
                        x.Name = name;
                        x.Of = d;
                        x.Value = v;
                        x.F = f;
                        x.Self = f.Script && f.Takes.FirstOrDefault() == "self";
                    }
                    o.Add(new GameMethod { Id = i, Name = name, Owner = d.Name, Returns = "", Static = !fns[i - 1].Self, Written = f.Script, Code = f.Native > 0 && p.IsCode(f.Native) ? f.Native : 0, Takes = f.Takes.Skip(fns[i - 1].Self ? 1 : 0).Select(t => (t, (string)null, Kind.Auto)).ToList() });
                }
            return o;
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf('.');
            if (cut <= 0)
                return null;
            return byName.TryGetValue(full[..cut], out var d) ? Methods(Tag + d.Index).FirstOrDefault(m => m.Name == full[(cut + 1)..]) : null;
        }
        LuaValue Table(long at) => at != 0 && (homes.TryGetValue(at, out var d) ? d.At : at) is var t && M.Read(t) != null ? new LuaValue { Kind = LuaKind.Table, To = t } : default;
        LuaRun Runner
        {
            get
            {
                lock (gate)
                {
                    if (cannot != null)
                        throw new NotSupportedException(cannot);
                    if (run != null)
                        return run;
                    try
                    {
                        return run = new LuaRun(M, native);
                    }
                    catch (NotSupportedException e) { cannot = e.Message; throw; }
                }
            }
        }
        public bool Loose => true;
        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            var f = fns[(int)m.Id - 1];
            var it = Table(self);
            if (f.Self && it.Kind == LuaKind.Nil)
                throw new NotSupportedException("There is no object of that kind any more.");
            if (M.Read(f.Value.To, f.Value.Kind) == null)
                throw new NotSupportedException("The game has thrown that function away.");
            try
            {
                var r = Runner.Run($"local it,fn=... return fn({string.Join(", ", (f.Self ? new[] { "it" } : Array.Empty<string>()).Concat(given.Select(g => g.Trim() == "" ? "nil" : IEngine.Bare(g) ? $"(function() local ok,v=pcall(function() return {g} end) if ok and v~=nil then return v end return '{g.Trim()}' end)()" : g)))})", it, f.Value);
                return r == "" ? "Done." : r;
            }
            catch (FormatException e) { throw new NotSupportedException(e.Message); }
        }
        public string Talk(string code, long it)
        {
            code = code.Replace("\r", "");
            var o = Table(it);
            const string pre = "local it=... ";
            string R(string c)
            {
                var r = Runner.Run(pre + c, o);
                return r == "" ? "Done." : r;
            }
            if (code.TrimStart().StartsWith('='))
                code = "return " + code.TrimStart()[1..];
            if (Regex.IsMatch(code, @"^\s*(return|local|for|while|if|do|repeat|function)\b"))
                return R(code);
            try
            {
                Runner.Run("return " + Chunk("return " + code) + " and 1", default);
            }
            catch (FormatException) { return R(code); }
            return R("return " + code);
        }
        static string Chunk(string code) => $"assert((loadstring or load)({Quote(code)}))";
        static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\0", "\\0") + "\"";
        public long Meant(string said) => Regex.Match(said ?? "", @"^table: (?:0x)?([0-9A-Fa-f]{4,16})$") is { Success: true } m && long.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, null, out var at) && M.Read(at) != null ? Home(at) : 0;
    }
}
