using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace PCEngine
{
    public static class Engines
    {
        /// <summary>The engine's view of the game, or null when it isn't one PCEngine can read. Slow (seconds): call it in the background.</summary>
        public static IEngine For(Proc p, out string why)
        {
            why = null;
            try
            {
                var u = UnityRuntime.For(p);
                if (u != null)
                    return new UnityView(p, u);
                if (p.Is64)
                {
                    var e = Unreal.For(p);
                    if (e != null)
                        return new UnrealView(p, e);
                    var re = ReView.For(p);
                    if (re != null)
                        return re;
                    var red = RedView.For(p);
                    if (red != null)
                        return red;
                }
                if (NetView.Is(p))
                    return new NetView(p);
                if (p.Is64)
                {
                    var g = GodotView.For(p);
                    if (g != null)
                        return g;
                }
                var c = CppView.For(p);
                if (c != null)
                    return c;
                why = "This game has no class names to read. Search, Inspect and Code work the same.";
            }
            catch (Exception e) when (e is BadAddress or MissingMethodException or TimeoutException or System.ComponentModel.Win32Exception or NotSupportedException) { why = "The engine was recognised but couldn't be read: " + e.Message; Log.Write(e.ToString()); }
            return null;
        }

        /// <summary>Everything that can be read about a game, the most telling first: scripts inside a C++ game say more than its C++ names, but both are worth having.</summary>
        public static List<IEngine> All(Proc p, out string why)
        {
            var o = new List<IEngine>();
            why = null;
            if (p.File_ != null)
            {
                if (CppView.For(p) is { } c)
                    o.Add(c);
                else
                    why = "No classes in this file.";
                return o;
            }
            if (For(p, out why) is { } e)
                o.Add(e);
            try
            {
                if (LuaView.For(p) is { } l)
                {
                    o.Insert(o.Count == 0 || o[0] is CppView && l.Classes().Count(c => c.Module == "game") >= 4 /* big games carry a small Lua for one thing or another */ ? 0 : 1, l);
                    why = null;
                }
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception or NotSupportedException) { Log.Write("lua: " + x); }
            try
            {
                if (JsView.For(p) is { } j)
                {
                    o.Insert(0, j);
                    why = null;
                }
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception or NotSupportedException) { Log.Write("js: " + x); if (o.Count == 0) why = x.Message; }
            try
            {
                if (OsirisView.For(p) is { } s)
                {
                    o.Insert(0, s);
                    why = null;
                }
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or System.ComponentModel.Win32Exception or NotSupportedException) { Log.Write("osiris: " + x); if (o.Count == 0) why = x.Message; }
            return o;
        }

        /// <summary>Every aligned place in writable memory that holds one of these pointers.</summary>
        public static List<(long at, long value)> Holding(Proc p, HashSet<long> wanted, int max, bool statics = false, Func<long, bool> fits = null)
        {
            const int Chunk = 1 << 20;
            var o = new List<(long, long)>();
            var jobs = new List<(long, int)>();
            if (wanted.Count == 0)
                return o;
            foreach (var r in p.Map().Where(r => r.Writable && (r.Module == null || statics)))
                for (long a = 0; a < r.Size; a += Chunk)
                    jobs.Add((r.Base + a, (int)Math.Min(Chunk, r.Size - a)));
            long one = wanted.Count == 1 ? wanted.First() : 0;
            int ptr = p.PtrSize;
            Parallel.ForEach(jobs, () => new byte[Chunk], (j, s, buf) =>
            {
                int n = p.ReadSome(j.Item1, buf, j.Item2);
                for (int i = 0; i + ptr <= n; i += ptr)
                {
                    long v = ptr == 8 ? BitConverter.ToInt64(buf, i) : BitConverter.ToUInt32(buf, i);
                    if (one != 0 ? v == one : (ulong)v > 0x10000 && wanted.Contains(v))
                    {
                        if (fits != null && !fits(j.Item1 + i))
                            continue;
                        lock (o)
                            if (o.Count < max)
                                o.Add((j.Item1 + i, v));
                            else
                            {
                                s.Stop();
                                break;
                            }
                    }
                }
                return buf;
            }, _ => { });
            o.Sort();
            return o;
        }
    }

    /// <summary>Unity games: C# classes and fields through the runtime's own functions (IL2CPP or Mono).</summary>
    public sealed partial class UnityView : IEngine
    {
        readonly Proc p; readonly UnityRuntime u; readonly bool il; readonly string f; readonly ConcurrentDictionary<long, ClassInfo> known = new(); readonly HashSet<long> images; List<ClassInfo> all; readonly object gate = new(); readonly long domain;
        public string Title => il ? "Unity, IL2CPP" : "Unity, Mono"; public bool Sharp => true; public bool Makes => !il;

        public UnityView(Proc p, UnityRuntime u)
        {
            this.p = p;
            this.u = u;
            il = u is Il2Cpp;
            f = il ? "il2cpp_" : "mono_";
            images = u.Images().Select(i => i.image).ToHashSet();
            domain = u is Mono m ? m.Domain : 0;
        }

        long[] Each(string fn, IEnumerable<long> xs) => u.Batch(xs.Select(x => (f + fn, new[] { x })));
        string[] Strs(IEnumerable<long> xs) => xs.Select(x => { try { return x == 0 ? "" : p.Str(x, 512); } catch (BadAddress) { return "?"; } }).ToArray();

        public List<ClassInfo> Classes()
        {
            lock (gate)
            {
                if (all != null)
                    return all;
                var o = new List<ClassInfo>();
                foreach (var (image, name) in u.Images())
                {
                    int n = (int)(il ? u.Batch(new[] { ("il2cpp_image_get_class_count", new[] { image }) }) : u.Batch(new[] { ("mono_image_get_table_rows", new[] { image, 2L }) }))[0];
                    if (n <= 0 || n > 200000)
                        continue;
                    var ks = u.Batch(Enumerable.Range(0, n).Select(i => il ? ("il2cpp_image_get_class", new[] { image, (long)i }) : ("mono_class_get", new[] { image, 0x02000000L | (uint)(i + 1) }))).Where(k => k != 0).ToArray();
                    var names = Strs(Each("class_get_name", ks));
                    var spaces = Strs(Each("class_get_namespace", ks));
                    var ups = Each("class_get_parent", ks);
                    var parents = Strs(Each("class_get_name", ups));
                    for (int i = 0; i < ks.Length; i++)
                        if (names[i] != "<Module>")
                            o.Add(new ClassInfo { Id = ks[i], Name = spaces[i] == "" ? names[i] : spaces[i] + "." + names[i], Parent = parents[i], Up = ups[i], Module = name });
                }
                // a class written inside another is told apart by it: a game can have fifty called Properties
                var by = o.ToDictionary(c => c.Id);
                var outer = Each(il ? "class_get_declaring_type" : "class_get_nesting_type", o.Select(c => c.Id).ToArray());
                var within = new Dictionary<long, long>();
                for (int i = 0; i < outer.Length; i++)
                    if (outer[i] != 0 && outer[i] != o[i].Id && by.ContainsKey(outer[i]))
                        within[o[i].Id] = outer[i];
                string Full(long id, int deep) => (within.TryGetValue(id, out var x) && deep < 8 ? Full(x, deep + 1) + "." : "") + by[id].Name;
                foreach (var (id, full) in within.Keys.Select(k => (k, Full(k, 0))).ToList())
                    by[id].Name = full;
                foreach (var c in o)
                    fulls[c.Id] = c.Name;
                return all = o;
            }
        }
        readonly Dictionary<long, string> fulls = new();

        public ClassInfo Get(long id)
        {
            if (!known.ContainsKey(id))
                Load(new[] { id });
            else if (late.TryGetValue(id, out var l) && Environment.TickCount64 - l.when >= 2000)
                Renew();
            return known[id];
        }
        /// <summary>Asks for all classes that had no static fields yet at once whether they have some now. One by one, that took a game with hundreds of them ten seconds.</summary>
        void Renew()
        {
            lock (gate)
            {
                long now = Environment.TickCount64;
                var ask = late.Where(x => now - x.Value.when >= 2000).ToList();
                if (ask.Count == 0)
                    return; // another thread just did
                var data = StaticData(ask.SelectMany(x => x.Value.missing).Distinct().ToArray());
                foreach (var (id, l) in ask)
                    late[id] = (now, l.missing);
                Read(ask.Where(x => x.Value.missing.Any(k => data[k] != 0)).Select(x => x.Key).ToArray());
            }
        }
        /// <summary>Reads many classes in the time of one: what is asked of the runtime for each is asked for all of them at once.</summary>
        public void Load(IEnumerable<long> ids)
        {
            lock (gate)
            {
                Classes();
                Read(ids.Where(i => !known.ContainsKey(i)).Distinct().ToArray());
            }
        }
        void Read(long[] want)
        {
            {
                if (want.Length == 0)
                    return;
                var up = new Dictionary<long, long>();
                for (var ask = want; ask.Length > 0; ask = ask.Where(k => k != 0 && !up.ContainsKey(k)).Distinct().ToArray())
                {
                    var ps = Each("class_get_parent", ask);
                    for (int i = 0; i < ask.Length; i++)
                        up[ask[i]] = ps[i];
                    ask = ps;
                }
                var ks = up.Keys.ToArray();
                var at = ks.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i);
                var names = Strs(Each("class_get_name", ks));
                var spaces = Strs(Each("class_get_namespace", ks));
                var fs = u.Members(ks, f + "class_get_fields");
                var flat = fs.SelectMany((l, i) => l.Select(x => (x, i))).ToList();
                var fids = flat.Select(x => x.x).ToArray();
                var fn = Strs(Each("field_get_name", fids));
                var off = Each("field_get_offset", fids);
                var type = Each("field_get_type", fids);
                var flags = Each("field_get_flags", fids);
                var tn = Strs(Each("type_get_name", type));
                var code = Each("type_get_type", type);
                var kinds = Kinds(type, code);
                var statics = StaticData(flat.Select((x, i) => (x.i, i)).Where(x => (flags[x.Item2] & 0x50) == 0x10).Select(x => ks[x.Item1]).Distinct().ToArray());
                var of = ks.Select(_ => new List<Field>()).ToArray();
                for (int i = 0; i < flat.Count; i++)
                {
                    bool st = (flags[i] & 0x10) != 0, literal = (flags[i] & 0x40) != 0;
                    if (literal)
                        continue;
                    long to = 0;
                    if (st)
                    {
                        var data = statics[ks[flat[i].i]];
                        to = data == 0 || off[i] < 0 || off[i] > 0x100000 ? 0 : data + off[i];
                    }
                    of[flat[i].i].Add(new Field { Name = Bare(fn[i]), Type = tn[i], Offset = (int)off[i], Static = st, At = to, Kind = kinds[i], Names = lists.GetValueOrDefault(type[i]), Owner = names[flat[i].i] });
                }
                foreach (var id in want)
                {
                    int me = at[id];
                    var c = new ClassInfo { Id = id, Up = up[id], Name = fulls.TryGetValue(id, out var full) ? full : spaces[me] == "" ? names[me] : spaces[me] + "." + names[me], Parent = up[id] != 0 ? names[at[up[id]]] : null, Fields = new() };
                    int deep = 0;
                    var missing = new List<long>();
                    for (long k = id; k != 0 && deep++ < 32; k = up[k])
                    {
                        c.Fields.AddRange(of[at[k]]);
                        if (statics.TryGetValue(k, out var data) && data == 0)
                            missing.Add(k);
                    }
                    if (missing.Count > 0)
                        late[id] = (Environment.TickCount64, missing.ToArray());
                    else
                        late.TryRemove(id, out _);
                    c.Fields = c.Fields.OrderBy(x => x.Static).ThenBy(x => x.Offset).ToList();
                    known[id] = c;
                }
            }
        }

        /// <summary>Where a class keeps its static fields, 0 while the game hasn't used the class yet: running its start-up code early could upset the game.</summary>
        Dictionary<long, long> StaticData(long[] ks)
        {
            var o = ks.ToDictionary(k => k, _ => 0L);
            if (ks.Length == 0 || il && !u.Has("il2cpp_class_get_static_field_data"))
                return o;
            if (il)
            {
                var d = Each("class_get_static_field_data", ks);
                for (int i = 0; i < ks.Length; i++)
                    o[ks[i]] = d[i];
                return o;
            }
            var made = Marks(ks).ToArray();
            if (made.Length > 0)
            {
                var d = Each("vtable_get_static_field_data", made.Select(x => x.Key));
                for (int i = 0; i < made.Length; i++)
                    o[made[i].Value] = d[i];
            }
            return o;
        }
        /// <summary>Classes the game hadn't used when they were read, and when that was: their static fields get a place later.</summary>
        readonly ConcurrentDictionary<long, (long when, long[] missing)> late = new();

        readonly ConcurrentDictionary<long, long> lists = new(); readonly ConcurrentDictionary<long, Dictionary<long, string>> words = new();
        Kind[] Kinds(long[] type, long[] code)
        {
            var o = new Kind[type.Length];
            var ask = new List<int>();
            for (int i = 0; i < o.Length; i++)
                switch (code[i] & 0xFF)
                {
                    case 2:
                    case 4:
                    case 5:
                        o[i] = Kind.Byte;
                        break;
                    case 3:
                    case 6:
                    case 7:
                        o[i] = Kind.Int16;
                        break;
                    case 8:
                    case 9:
                        o[i] = Kind.Int32;
                        break;
                    case 10:
                    case 11:
                        o[i] = Kind.Int64;
                        break;
                    case 12:
                        o[i] = Kind.Float;
                        break;
                    case 13:
                        o[i] = Kind.Double;
                        break;
                    case 14:
                    case 15:
                    case 18:
                    case 20:
                    case 24:
                    case 25:
                    case 28:
                    case 29:
                        o[i] = Kind.Pointer;
                        break;
                    case 17:
                    case 21:
                        ask.Add(i);
                        break;
                }
            string from = il ? "class_from_type" : "class_from_mono_type";
            if (ask.Count == 0 || !u.Has(f + from))
                return o;
            var ks = Each(from, ask.Select(i => type[i]));
            var val = u.Has(f + "class_is_valuetype") ? Each("class_is_valuetype", ks) : null;
            var en = u.Has(f + "class_is_enum") ? Each("class_is_enum", ks) : null;
            for (int j = 0; j < ask.Count; j++)
            {
                bool list = en != null && (en[j] & 0xFF) != 0;
                if (list)
                    lists[type[ask[j]]] = ks[j];
                o[ask[j]] = val != null && (val[j] & 0xFF) == 0 ? Kind.Pointer : list ? Kind.Int32 : Kind.Auto;
            }
            var es = Enumerable.Range(0, ask.Count).Where(j => en != null && (en[j] & 0xFF) != 0).ToArray();
            if (es.Length > 0 && u.Has(f + "class_enum_basetype"))
            {
                var bs = Each("class_enum_basetype", es.Select(j => ks[j]));
                var bc = Each("type_get_type", bs);
                for (int j = 0; j < es.Length; j++)
                    o[ask[es[j]]] = (bc[j] & 0xFF) switch
                    {
                        4 or 5 or 2 => Kind.Byte,
                        6 or 7 or 3 => Kind.Int16,
                        10 or 11 => Kind.Int64,
                        _ => Kind.Int32
                    };
            }
            return o;
        }

        long Ptr(long at) => p.TryRead(at, p.PtrSize, out var b) ? p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0) : 0;
        public long ClassAt(long obj)
        {
            return obj % p.PtrSize != 0 ? 0 : Headed(Ptr(obj));
        }
        /// <summary>The class of what begins with this word.</summary>
        internal long Headed(long k)
        {
            if (k < 0x10000 || k % p.PtrSize != 0)
                return 0;
            // a class starts with its image, a Mono object with a table: class, layout, domain. Other things of the runtime look like that too, and asking it about one of them as if it were a class ends the game: a real class says so itself
            if (il)
                return k % p.PtrSize == 0 && images.Contains(Ptr(k)) && (Self() == 0 || Ptr(k + selfAt) == k) ? k : 0;
            if (Ptr(k + 2 * p.PtrSize) != domain)
                return 0;
            long table = k;
            k = Ptr(k);
            if (k < 0x10000)
                return 0;
            return Tables() == 0 ? IsClass(k) ? k : 0 : Ptr(k + tablesAt) is var r and > 0x10000 && Ptr(r + tableAt) == table ? k : 0;
        }
        int selfAt = -1;
        /// <summary>Where a class of IL2CPP points to itself, 0 when this version doesn't do that. An enumeration tells it from the place that names what a class is made of.</summary>
        int Self()
        {
            if (selfAt >= 0)
                return selfAt;
            var some = Classes().Where((_, i) => i % 50 == 0).Concat(Classes().Where(c => c.Parent == "Enum").Take(20)).Select(c => c.Id).ToArray();
            int found = 0;
            for (int at = p.PtrSize; at < 0x100 && found == 0 && some.Length > 20; at += p.PtrSize)
                if (some.All(k => Ptr(k + at) == k))
                    found = at;
            Log.Write($"a class points to itself at {found:X}");
            return selfAt = found;
        }

    }

    /// <summary>Unreal games: classes and properties through the engine's reflection. Only reads memory.</summary>
    public sealed partial class UnrealView : IEngine
    {
        readonly Proc p; public readonly Unreal U; readonly ConcurrentDictionary<long, ClassInfo> known = new(); readonly object gate = new(); List<ClassInfo> all;
        public bool Unreal => true; public string Title => U.Legacy ? "Unreal Engine 4" : "Unreal Engine 4/5";
        public UnrealView(Proc p, Unreal u)
        {
            this.p = p;
            U = u;
        }

        public List<ClassInfo> Classes()
        {
            Follow();
            lock (gate)
                return all ??= Read(U.AllClasses());
        }
        List<ClassInfo> Read(List<long> l)
        {
            return l.Select(k => { try { var s = U.SuperOf(k); return new ClassInfo { Id = k, Name = U.NameOf(k), Parent = s == 0 ? null : U.NameOf(s), Module = U.Package(k)?.Split('/').Last(), Record = U.NameOf(U.ClassOf(k)) is "ScriptStruct" or "UserDefinedStruct" }; } catch (BadAddress) { return null; } }).Where(c => c?.Name != null).ToList();
        }

        public ClassInfo Get(long id)
        {
            if (known.TryGetValue(id, out var c))
                return c;
            lock (gate)
            {
                var s = U.SuperOf(id);
                c = new ClassInfo { Id = id, Name = U.NameOf(id), Parent = s == 0 ? null : U.NameOf(s), Fields = new() };
                for (long k = id; k != 0 && c.Fields.Count < 5000; k = U.SuperOf(k))
                    Add(c.Fields, k, "", 0, 0, U.NameOf(k));
                c.Fields = c.Fields.OrderBy(f => f.Offset).ToList();
                return known[id] = c;
            }
        }

        void Add(List<Field> o, long k, string prefix, int at, int deep, string owner)
        {
            foreach (var f in U.Fields(k))
                One(o, f, prefix, at, deep, owner);
        }
        void One(List<Field> o, long f, string prefix, int at, int deep, string owner)
        {
            {
                var name = U.FieldName(f);
                var type = U.FieldType(f) ?? "?";
                int off = at + p.I32(f + U.PropOffsetOff);
                if (type == "StructProperty" && deep < 2) // a structure stored inside: its own fields say more than its name
                {
                    long inner = p.ReadPtr(f + U.PropInnerOff);
                    int n = o.Count;
                    if (inner != 0)
                        for (long q = inner; q != 0; q = U.SuperOf(q))
                            Add(o, q, prefix + name + ".", off, deep + 1, owner);
                    if (o.Count > n)
                        return;
                }
                if (type == "BoolProperty")
                {
                    off += p.U8(f + U.PropInnerOff + 1);
                    int mask = p.U8(f + U.PropInnerOff + 2);
                    if (mask != 0 && mask != 0xFF)
                        type = "bool, bit " + System.Numerics.BitOperations.TrailingZeroCount(mask);
                }
                var kind = type switch
                {
                    "FloatProperty" => Kind.Float,
                    "DoubleProperty" => Kind.Double,
                    "IntProperty" or "UInt32Property" or "NameProperty" => Kind.Int32,
                    "Int64Property" or "UInt64Property" => Kind.Int64,
                    "Int16Property" or "UInt16Property" => Kind.Int16,
                    "ByteProperty" or "Int8Property" or "EnumProperty" => Kind.Byte,
                    "ObjectProperty" or "ClassProperty" or "ObjectPtrProperty" => Kind.Pointer,
                    "StrProperty" or "TextProperty" => Kind.Bytes,
                    _ => type.StartsWith("bool") || type == "BoolProperty" ? Kind.Byte : Kind.Auto
                };
                if (type is "ObjectProperty" or "ObjectPtrProperty" && p.TryRead(f + U.PropInnerOff, 8, out var led) && U.NameOf(BitConverter.ToInt64(led)) is { } leads)
                    type = leads;
                long list = type == "NameProperty" ? NameList : EnumOf(f, type);
                if (list > 0)
                    type = U.NameOf(list);
                o.Add(new Field { Name = prefix + name, Names = list, Type = type is "ArrayProperty" or "MapProperty" or "SetProperty" ? Plain(f) : type.Replace("Property", ""), Offset = off, Kind = kind, Owner = owner, Length = kind == Kind.Bytes ? p.I32(f + U.PropBase + 4) is var z and >= 16 and <= 64 ? z : 16 : 0, Prop = type is "ArrayProperty" or "MapProperty" or "SetProperty" || kind == Kind.Bytes ? f : 0 });
            }
        }

        public long Ptr(long at) => p.ReadPtr(at); /// <summary>The body the player controls, 0 when there is none.</summary>
        long you; int looking; DateTime looked;
        /// <summary>Your body, for those who ask many times a second: where the short way to it leads nowhere, it is looked for aside.</summary>
        public long You()
        {
            try
            {
                if (U.Pawn() is var a and not 0)
                    return a;
            }
            catch (BadAddress) { }
            if (DateTime.UtcNow - looked > TimeSpan.FromSeconds(3) && System.Threading.Interlocked.Exchange(ref looking, 1) == 0)
                System.Threading.Tasks.Task.Run(() => { try { you = Me(); } catch (Exception e) when (e is BadAddress or InvalidOperationException) { you = 0; } finally { looked = DateTime.UtcNow; looking = 0; } });
            return you;
        }
        public long Me()
        {
            long a = 0;
            try
            {
                a = U.Pawn();
            }
            catch (BadAddress) { }
            if (a == 0 && U.FindClass("PlayerController") is var c && c != 0)
                foreach (var pc in U.Instances(c, 4))
                    try
                    {
                        if (U.Obj(pc, "Pawn") is var b && b != 0)
                            return b;
                    }
                    catch (BadAddress) { }
            return a;
        }
        public string Said(long at, Field f)
        {
            if (f == null || f.Kind != Kind.Bytes || f.Prop == 0)
                return null;
            try
            {
                lock (gate)
                    return f.Type == "Str" ? p.TryRead(at, 12, out var b) && BitConverter.ToInt32(b, 8) == 0 ? "\"\"" : Quoted(U.FString(at)) : U.Text(at) is { } t ? Quoted(t) : p.ReadPtr(at) > 0x10000 ? "\"\"" : null;
            }
            catch (BadAddress) { return null; }
        }
        static string Quoted(string s) => s == null ? null : "\"" + s + "\"";
        /// <summary>A text is written over the old one, where there is room: only the game's own code may move it to a bigger place.</summary>
        public (long at, byte[] now)[] Spell(long at, Field f, string text)
        {
            if (f == null || f.Kind != Kind.Bytes || f.Prop == 0)
                return null;
            long s;
            lock (gate)
                s = f.Type == "Str" ? at : U.TextAt(at);
            if (s == 0)
                throw new ArgumentException("The game keeps no words here right now.");
            long to = p.ReadPtr(s);
            int room = p.I32(s + 12);
            if (to == 0 || room < 1)
                throw new ArgumentException("This text is empty, and there is no room for another.");
            if (text.Length >= room)
                throw new ArgumentException($"There is room for {room - 1} letters here, and that is {text.Length}.");
            return new[] { (to, System.Text.Encoding.Unicode.GetBytes(text + "\0")), (s + 8, BitConverter.GetBytes(text.Length + 1)) };
        }
        const long NameList = -1; readonly ConcurrentDictionary<long, Dictionary<long, string>> lists = new();
        /// <summary>The list of names a value is one of, 0 for a plain number.</summary>
        long EnumOf(long f, string type) => type is "ByteProperty" or "EnumProperty" && p.TryRead(f + U.PropInnerOff + (type == "EnumProperty" ? 8 : 0), 8, out var b) && BitConverter.ToInt64(b) is var e && e > 0x10000 && U.IsObject(e) && ListOf(e).Count > 0 ? e : 0;
        Dictionary<long, string> ListOf(long e) => lists.GetOrAdd(e, _ =>
        {
            var o = new Dictionary<long, string>();
            if (!p.TryRead(e + 0x40, 12, out var h))
                return o;
            long at = BitConverter.ToInt64(h);
            int n = BitConverter.ToInt32(h, 8);
            if (n is < 1 or > 4096 || !p.TryRead(at, n * 16, out var b))
                return o;
            for (int i = 0; i < n; i++)
            {
                long v = BitConverter.ToInt64(b, i * 16 + 8);
                var s = U.Name(BitConverter.ToInt32(b, i * 16));
                if (s == null || v < -1 || v > uint.MaxValue)
                    return new();
                s = s[(s.LastIndexOf(':') + 1)..];
                if (!(i == n - 1 && s.EndsWith("_MAX")))
                    o.TryAdd(v, s);
            }
            if (o.Values.Any(s => s.StartsWith("NewEnumerator")))
                Titled(e, o);
            return o;
        });
        /// <summary>Lists made in the editor call their entries NewEnumerator0, 1, 2; what the designers called them is kept next to it.</summary>
        void Titled(long e, Dictionary<long, string> o)
        {
            try
            {
                long m = U.At(e, "DisplayNameMap"), at = p.ReadPtr(m);
                int n = p.I32(m + 8);
                if (n is < 1 or > 4096)
                    return;
                foreach (int step in new[] { 0x28, 0x20 }) // UE 5.5 made texts smaller
                {
                    var said = new Dictionary<string, string>();
                    bool good = true;
                    for (int i = 0; i < n && good; i++)
                    {
                        var key = U.Name(p.I32(at + i * step));
                        if (key?.StartsWith("NewEnumerator") != true)
                            good = false;
                        else if (U.Text(at + i * step + 8)?.Trim() is { Length: > 0 and < 80 } t)
                            said[key[(key.LastIndexOf(':') + 1)..]] = t;
                    }
                    if (good)
                    {
                        foreach (var (v, s) in o.ToList())
                            if (said.TryGetValue(s, out var t) && !o.ContainsValue(t))
                                o[v] = t;
                        return;
                    }
                }
            }
            catch (BadAddress) { }
        }
        public string Word(long names, long value, int size)
        {
            try
            {
                lock (gate)
                    return names == NameList ? U.Name((int)value) : names > 0 ? ListOf(names).GetValueOrDefault(value) : null;
            }
            catch (BadAddress) { return null; }
        }
        public long? Valued(long names, string word)
        {
            lock (gate)
            {
                if (names == NameList)
                    return U.NameIndex(word) is var i and >= 0 ? i : null;
                if (names <= 0)
                    return null;
                foreach (var (v, s) in ListOf(names))
                    if (s.Equals(word, StringComparison.OrdinalIgnoreCase))
                        return v;
                return null;
            }
        }
        /// <summary>The names a function's values are chosen from, null for a value that isn't from a list.</summary>
        public Dictionary<long, string> Choices(GameMethod m, int i)
        {
            lock (gate)
            {
                var v = U.Values(m.Id).Where(v => (v.flags & 0x400) == 0).ElementAtOrDefault(i);
                return v.f != 0 && EnumOf(v.f, v.type) is var e and > 0 ? ListOf(e) : null;
            }
        }
        internal static readonly System.Text.RegularExpressions.Regex Engine = new(@"^(CoreUObject|Engine|EngineSettings|NavigationSystem|Niagara\w*|MovieScene\w*|LevelSequence\w*|Geometry\w*|UMG|Slate\w*|Physics\w*|PhysX\w*|Chaos\w*|AIModule|GameplayTasks|GameplayAbilities|GameplayTags|Landscape|Foliage|Media\w*|Audio\w*|Synthesis|Online\w*|InputCore|EnhancedInput|PBIK|IKRig|ControlRig|RigVM|AnimGraphRuntime|AnimationCore|AnimationSharing|ApexDestruction|PropertyPath|PropertyAccess|Interchange\w*|Datasmith\w*|CinematicCamera|Paper2D|Water|CableComponent|ProceduralMeshComponent|WmfMedia\w*|AkAudio|Wwise\w*|DLSS\w*|Streamline\w*|FSR\w*|VariantManager\w*|TemplateSequence|TimeManagement|LiveLink\w*|Overlay|EyeTracker|HeadMountedDisplay|AugmentedReality|MRMesh|MagicLeap\w*|Oculus\w*|SteamVR\w*|Serialization|JsonUtilities|PacketHandler|NetCore|IrisCore|Clothing\w*|Renderer|TypedElement\w*|Hair\w*|Mesh\w*|StaticMeshDescription|DeveloperSettings|SignificanceManager|AssetRegistry|ImageWrapper|TcpMessaging|UdpMessaging|SessionServices|MoviePlayer|Sequencer\w*|InteractiveToolsFramework|HoudiniEngine\w*|Common(UI|Input|Game|User|LoadingScreen)|Modeling\w*|Composure|Flow|CameraCalibration\w*|MovieRender\w*|Discord\w*|Metasound\w*|KawaiiPhysics|Party|Lobby|Qos|Hotfix|GameplayCameras|ReplicationGraph|GameFeatures|ModularGameplay\w*|DataRegistry|Dataflow\w*|Constraints|MotionWarping|StructUtils|GLTFExporter|OpenColorIO|Landmass|FullBodyIK|ResonanceAudio|EngineMessages|SessionMessages|PlacementTools|BuildPatchServices|ImGui|WaveTable|TakeMovieScene|MaterialShaderQualitySettings|MobilePatchingUtils|WidgetCarousel|ImgMedia|ImageWriteQueue|HttpBlueprint|CoreOnline|SteamSockets|SocketSubsystem\w*|SunPosition|CustomMeshComponent|ArchVisCharacter|ActorSequence|ActorLayerUtilities|FieldSystem\w*|ProxyLOD\w*|StateTree\w*|Mass\w*|WorldPartition\w*|SubtitlesWidgets|WebBrowser\w*)$");
        /// <summary>Parts every Unreal game has.</summary>
        public bool Foreign(string module) => module != null && foreign.GetOrAdd(module, Engine.IsMatch); static readonly ConcurrentDictionary<string, bool> foreign = new(); /* asked for every class, and there are few modules */

        public long ClassAt(long obj)
        {
            try
            {
                return U.IsObject(obj) ? U.ClassOf(obj) : 0;
            }
            catch (BadAddress) { return 0; }
        }
        /// <summary>Only the names: nothing about types and parameters is read, and what classes have from the same parent is read once.</summary>
        public List<(ClassInfo c, string name, bool code)> Names()
        {
            var own = new Dictionary<long, List<(string name, bool code)>>();
            var inside = new Dictionary<(long, int), List<string>>();
            var o = new List<(ClassInfo, string, bool)>();
            List<string> Values(long k, int deep)
            {
                if (inside.TryGetValue((k, deep), out var l))
                    return l;
                inside[(k, deep)] = l = new();
                foreach (var (name, type, led) in U.Told(k))
                {
                    int n = l.Count;
                    if (type == "StructProperty" && deep < 2)
                        for (long q = led; q != 0; q = U.SuperOf(q))
                            l.AddRange(Values(q, deep + 1).Select(x => name + "." + x));
                    if (l.Count == n)
                        l.Add(name);
                }
                return l;
            }
            lock (gate)
                foreach (var c in Classes())
                    if (!c.Record && !Foreign(c.Module))
                        try
                        {
                            int deep = 0, fields = 0;
                            var seen = new HashSet<string>();
                            for (long k = c.Id; k != 0 && deep < 64; k = U.SuperOf(k), deep++)
                            {
                                if (!own.TryGetValue(k, out var l))
                                    own[k] = l = Values(k, 0).Select(n => (n, false)).Concat(U.Functions(k).Select(f => (U.NameOf(f), true))).Where(x => x.Item1 != null).ToList();
                                bool last = deep > 0 && U.NameOf(k) == "Object";
                                foreach (var (n, code) in l)
                                    if (code ? !last && deep < 24 && seen.Add(n) : fields++ < 5000)
                                        o.Add((c, n, code));
                            }
                        }
                        catch (BadAddress e) { Log.Write($"names of {c.Name}: {e.Message}"); }
            return o;
        }
        /// <summary>How many objects each class has, with those of the classes built on it: one look at the list of objects.</summary>
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids)
        {
            lock (gate)
            {
                U.Reindex();
                var o = ids.Distinct().ToDictionary(id => id, id => 0);
                foreach (var (cls, n) in U.Counted())
                    try
                    {
                        int deep = 0;
                        for (long k = cls; k != 0 && deep++ < 64; k = U.SuperOf(k))
                            if (o.ContainsKey(k))
                                o[k] += n;
                    }
                    catch (BadAddress) { }
                return o;
            }
        }
        public List<long> Instances(long id, int max)
        {
            lock (gate)
            {
                U.Reindex();
                return U.Instances(id, max).ToList();
            }
        }

        /// <summary>Good places to start: the world, the player's controller and the body it controls.</summary>
        public List<(string name, long at)> Roots()
        {
            var o = new List<(string, long)>();
            lock (gate)
                foreach (var (n, f) in new (string, Func<long>)[] { ("World", U.World), ("Player controller", U.Controller), ("Player character", U.Pawn) })
                    try
                    {
                        var a = f();
                        if (a != 0)
                            o.Add((n, a));
                    }
                    catch (BadAddress) { }
            return o;
        }
    }
}
