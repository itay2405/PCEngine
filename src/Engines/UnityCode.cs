using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>The functions of a Unity game's classes: listed, found by name, found by address, and called.</summary>
    public sealed partial class UnityView
    {
        /// <summary>Unity's and .NET's own code, as opposed to the game's.</summary>
        public static bool Library(string m) => m != null && (m.StartsWith("Unity") || m.StartsWith("System") || m.StartsWith("mscorlib") || m.StartsWith("Mono.") || m.StartsWith("netstandard") || m is "Engine" or "Core" or "CoreUObject" or "GodotSharp" or "__Generated" or "I18N" or "Newtonsoft.Json");

        readonly Dictionary<long, List<GameMethod>> methods = new();
        public List<GameMethod> Methods(long id)
        {
            lock (gate)
            {
                Ready(new[] { id });
                return methods[id];
            }
        }
        /// <summary>Reads the functions of many classes in the time of one: what is asked of the runtime for each is asked for all of them at once.</summary>
        public void Ready(IEnumerable<long> ids)
        {
            lock (gate)
            {
                var want = ids.Where(i => !methods.ContainsKey(i)).Distinct().ToArray();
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
                var owns = ks.Zip(Strs(Each("class_get_namespace", ks))).ToDictionary(x => x.First, x => x.Second.StartsWith("UnityEngine") || x.Second.StartsWith("System"));
                var lines = want.Select(id =>
                {
                    var line = new List<long> { id };
                    for (long k = up[id]; k != 0 && line.Count < 32 && !owns[k]; k = up[k])
                        line.Add(k);
                    return line;
                }).ToList();
                var all = lines.SelectMany(l => l).Distinct().ToArray();
                var names = Strs(Each("class_get_name", all));
                var each = u.Members(all, f + "class_get_methods");
                var d = Describe(each.SelectMany(l => l).ToArray());
                var of = new Dictionary<long, List<GameMethod>>();
                for (int i = 0, at = 0; i < all.Length; at += each[i++].Count)
                {
                    of[all[i]] = d.GetRange(at, each[i].Count);
                    foreach (var m in of[all[i]])
                        m.Owner = names[i];
                }
                for (int i = 0; i < want.Length; i++)
                    methods[want[i]] = lines[i].SelectMany(k => of[k]).ToList();
            }
        }

        List<GameMethod> Describe(long[] ms, string owner = "")
        {
            var names = Strs(Each("method_get_name", ms));
            var flags = u.Batch(ms.Select(m => (f + "method_get_flags", new[] { m, 0L })));
            long[] ret;
            var takes = new List<long>[ms.Length];
            var called = new string[ms.Length][];
            var generic = il ? u.Has("il2cpp_method_is_generic") ? Each("method_is_generic", ms) : new long[ms.Length] : Generics(ms);
            if (il)
            {
                ret = Each("method_get_return_type", ms);
                var count = Each("method_get_param_count", ms);
                var pairs = ms.SelectMany((m, k) => Enumerable.Range(0, (int)(count[k] & 0xFF)).Select(i => (m, i, k))).ToList();
                var ts = u.Batch(pairs.Select(x => (f + "method_get_param", new[] { x.m, (long)x.i })));
                var ns = Strs(u.Batch(pairs.Select(x => (f + "method_get_param_name", new[] { x.m, (long)x.i }))));
                for (int k = 0; k < ms.Length; k++)
                    takes[k] = new();
                var words = ms.Select(_ => new List<string>()).ToArray();
                for (int j = 0; j < pairs.Count; j++)
                {
                    takes[pairs[j].k].Add(ts[j]);
                    words[pairs[j].k].Add(ns[j]);
                }
                for (int k = 0; k < ms.Length; k++)
                    called[k] = words[k].ToArray();
            }
            else
            {
                var sig = Each("method_signature", ms);
                ret = Each("signature_get_return_type", sig);
                takes = u.Members(sig, "mono_signature_get_params");
                int total = takes.Sum(t => t.Count);
                if (total > 0)
                {
                    long buf = p.Alloc(total * p.PtrSize);
                    int at = 0;
                    var from = takes.Select(t => { int s = at; at += t.Count; return s; }).ToArray();
                    p.Write(buf, new byte[total * p.PtrSize]);
                    u.Batch(ms.Select((m, k) => (f + "method_get_param_names", new[] { takes[k].Count == 0 ? 0 : m, buf + from[k] * p.PtrSize })));
                    for (int k = 0; k < ms.Length; k++)
                        called[k] = Strs(Enumerable.Range(0, takes[k].Count).Select(i => Ptr(buf + (from[k] + i) * p.PtrSize)));
                    p.Free(buf);
                }
            }
            var types = ret.Concat(takes.SelectMany(t => t)).ToArray();
            var tn = Strs(Each("type_get_name", types));
            var kinds = Kinds(types, Each("type_get_type", types));
            int q = ms.Length;
            var o = new List<GameMethod>();
            for (int k = 0; k < ms.Length; k++)
            {
                var g = new GameMethod { Id = ms[k], Name = names[k], Owner = owner, Static = (flags[k] & 0x10) != 0, Abstract = (flags[k] & 0x400) != 0, Generic = (generic[k] & 0xFF) != 0, Returns = tn[k], Gives = kinds[k] };
                for (int i = 0; i < takes[k].Count; i++, q++)
                    g.Takes.Add((called[k] != null && i < called[k].Length && called[k][i] is { Length: > 0 } w ? w : "a" + (i + 1), tn[q], kinds[q]));
                if (il)
                    g.Code = Ptr(ms[k]);
                o.Add(g);
            }
            return o;
        }

        readonly Dictionary<long, HashSet<long>> generics = new();
        /// <summary>Which functions still have types to fill in, their own or their class's: Mono can't make code for those, and an old one ends the game when asked. The file's own list of type parameters says.</summary>
        long[] Generics(long[] ms)
        {
            if (!u.Has("mono_metadata_decode_row_col") || !u.Has("mono_image_get_table_info") || !u.Has("mono_method_get_token") || !u.Has("mono_class_get_type_token"))
                return u.Has("unity_mono_method_is_generic") ? u.Batch(ms.Select(m => ("unity_mono_method_is_generic", new[] { m }))) : new long[ms.Length];
            var ks = Each("method_get_class", ms);
            var im = Each("class_get_image", ks);
            var kt = Each("class_get_type_token", ks);
            var mt = Each("method_get_token", ms);
            foreach (var i in im.Distinct())
                if (i != 0 && !generics.ContainsKey(i))
                {
                    int n = (int)u.Batch(new[] { ("mono_image_get_table_rows", new[] { i, 0x2AL }) })[0];
                    long t = u.Batch(new[] { ("mono_image_get_table_info", new[] { i, 0x2AL }) })[0];
                    generics[i] = n <= 0 || t == 0 ? new() : u.Batch(Enumerable.Range(0, n).Select(r => ("mono_metadata_decode_row_col", new[] { t, (long)r, 2L }))).Select(o => (o & 0xFFFFFFFF) is var c && (c & 1) != 0 ? 0x06000000 | c >> 1 : 0x02000000 | c >> 1).ToHashSet();
                }
            return ms.Select((_, k) => generics.TryGetValue(im[k], out var g) && (g.Contains(kt[k] & 0xFFFFFFFF) || g.Contains(mt[k] & 0xFFFFFFFF)) ? 1L : 0).ToArray();
        }

        /// <summary>The machine code of a function. IL2CPP has it from the start; Mono makes it now if the function hasn't run yet. 0 when there is none.</summary>
        public long Compile(GameMethod m)
        {
            if (m.Code != 0 || il || m.Generic || m.Abstract)
                return m.Code;
            lock (gate)
            {
                dataRead = default;
                return m.Code = Made(m.Id);
            }
        }
        int slotAt = -1, slotBit, tableFrom; readonly Dictionary<long, Dictionary<int, GameMethod>> virtuals = new();
        int SlotOf(long id) => (int)(BitConverter.ToUInt32(p.Read(id + slotAt, 4)) >> slotBit & 0xFFFF);
        /// <summary>
        /// Mono: every virtual function has a number, its place in the tables of all classes. Where a function's record keeps it, and where a table begins, is worked out once:
        /// the four that System.Object has are 0 to 3, System.String has the same ones, and a table is the first place in a class's data with nothing but code.
        /// </summary>
        void Slots()
        {
            slotAt = 0;
            var four = new[] { "Equals", "GetHashCode", "ToString" };
            long[] Of(string cls) => Classes().FirstOrDefault(c => c.Name == cls) is { } c ? four.Select(n => Methods(c.Id).FirstOrDefault(m => m.Name == n && !m.Static && m.Takes.All(t => t.type == "System.Object")) ?? new()).Select(m => m.Id).ToArray() : new long[1];
            long[] any = Of("System.Object"), text = Of("System.String");
            if (any.Contains(0) || text.Contains(0))
                return;
            for (int at = 0x10; at < 0x40 && slotAt == 0; at += 4)
                for (int bit = 0; bit <= 16 && slotAt == 0; bit++)
                {
                    (slotAt, slotBit) = (at, bit);
                    var a = any.Select(SlotOf).ToArray();
                    if (a.Any(x => x > 3) || a.Distinct().Count() < 3 || !text.Select(SlotOf).SequenceEqual(a))
                        slotAt = 0;
                }
            if (slotAt == 0)
                return;
            long table = u.Batch(new[] { ("mono_class_vtable", new[] { domain, Classes().First(c => c.Name == "System.String").Id }) })[0];
            for (int from = 3 * p.PtrSize; from < 0x100 && tableFrom == 0; from += p.PtrSize)
                if (Enumerable.Range(0, 4).All(i => p.IsCode(Ptr(table + from + i * p.PtrSize))))
                    tableFrom = from;
            Log.Write($"virtual functions: numbers at {slotAt:X} bit {slotBit}, tables from {tableFrom:X}");
        }
        public long Virtual(long id, int number)
        {
            if (il) // there a class's record holds its table, and compiled code reads it at a fixed distance
                return number > 8 && Ptr(id + (long)number * p.PtrSize) is var c && c != 0 && p.IsCode(c) ? c : 0;
            lock (gate)
            {
                if (slotAt < 0)
                    Slots();
                if (slotAt == 0 || tableFrom == 0 || (number -= tableFrom / p.PtrSize) < 0)
                    return 0;
                if (!virtuals.TryGetValue(id, out var l))
                {
                    virtuals[id] = l = new();
                    foreach (var m in Methods(id).Where(m => !m.Static && m.Id != 0 && (p.U8(m.Id) & 0x40) != 0))
                        l.TryAdd(SlotOf(m.Id), m);
                }
                if (!l.TryGetValue(number, out var hit))
                    return 0;
                long code = Compile(hit);
                if (code == 0)
                    starts[code = hit.Id] = hit; // it has no code of its own, only a name
                return code;
            }
        }
        long handleClass;
        /// <summary>Asks for a function's code the way C# itself would, so that one that can't be made ends as an error in the runtime's hands. Asking the compiler directly ends the game then.</summary>
        long Made(long id)
        {
            if (handleClass == 0)
            {
                handleClass = -1;
                var c = Classes().FirstOrDefault(c => c.Name == "System.RuntimeMethodHandle");
                if (c != null && Methods(c.Id).FirstOrDefault(m => m.Name == "GetFunctionPointer" && m.Takes.Count == 0) is { } g)
                    handleClass = g.Id;
                Log.Write($"code is asked for through {handleClass:X}");
            }
            if (handleClass == -1 || !u.Has("mono_runtime_invoke"))
                return 0;
            int n = p.PtrSize;
            long buf = p.Alloc(0x20);
            p.Write(buf, new byte[0x20]);
            p.WritePtr(buf, id);
            long box = u.Batch(new[] { ("mono_runtime_invoke", new[] { handleClass, buf, 0L, buf + 0x10 }) })[0];
            long bad = Ptr(buf + 0x10);
            p.Free(buf);
            return bad != 0 || box == 0 ? 0 : Ptr(box + 2 * n);
        }

        Dictionary<string, List<ClassInfo>> called;
        /// <summary>Finds "PlayerHealth.TakeDamage", "Game.PlayerHealth:TakeDamage" and the like.</summary>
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
            string cls = full[..cut].Replace(':', '.').Replace('/', '.'), name = full[(cut + 1)..];
            if (called == null)
            {
                var d = new Dictionary<string, List<ClassInfo>>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in Classes())
                    foreach (var n in new[] { c.Name, c.Name[(c.Name.LastIndexOf('.') + 1)..] }.Distinct())
                    {
                        if (!d.TryGetValue(n, out var l))
                            d[n] = l = new();
                        l.Add(c);
                    }
                called = d;
            }
            int nth = 1;
            var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.+)~(\d+)$");
            if (m.Success)
            {
                name = m.Groups[1].Value;
                nth = int.Parse(m.Groups[2].Value);
            }
            if (!called.TryGetValue(cls, out var cs))
                return null;
            foreach (var c in cs.OrderBy(c => Library(c.Module)))
                if (Methods(c.Id).Where(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && !x.Generic).Skip(nth - 1).FirstOrDefault() is { } hit)
                    return hit;
            return null;
        }

        /// <summary>
        /// Every function of the game's own classes by the address of its code (IL2CPP; Mono compiles as it goes, so there CodeAt answers).
        /// The runtime hands out each class's list of functions; the records themselves are read directly, once it's known where in them name and class are.
        /// </summary>
        public Dictionary<long, string> CodeNames()
        {
            var o = new Dictionary<long, string>();
            if (!il)
                return o;
            lock (gate)
            {
                walked = Walk(Classes().OrderBy(c => Library(c.Module)).ToArray());
                foreach (var (m, code, _, _) in walked)
                    if (code != 0)
                        records.TryAdd(code, m);
                var used = new Dictionary<string, int>();
                foreach (var g in walked.Where(x => x.code != 0 && x.name != null).GroupBy(x => x.code))
                {
                    var (_, _, of, name) = g.First();
                    var cls = of.Name;
                    var s = Plain(cls[(cls.LastIndexOf('.') + 1)..]) + "." + Plain(name);
                    int k = used[s] = used.GetValueOrDefault(s) + 1;
                    if (k > 1)
                        s += "~" + k;
                    int same = g.Count();
                    if (same > 1)
                        records.Remove(g.Key);
                    o[g.Key] = same > 1 ? $"Shared{same}_{s}" : s; // the linker keeps one copy of functions that are alike
                }
                Helpers(o);
                return o;
            }
        }
        List<(long m, long code, ClassInfo c, string name)> walked; readonly Dictionary<long, long> records = new(); readonly Dictionary<long, GameMethod> starts = new();
        public GameMethod MethodAt(long start)
        {
            lock (gate)
            {
                if (starts.TryGetValue(start, out var have))
                    return have;
                if (start != 0 && start == stopper)
                    return starts[start] = new GameMethod { Name = "il2cpp_throw_null", Owner = "", Static = true, Returns = "System.Void" };
                if (start != 0 && (start == starter || start == beginner))
                    return starts[start] = new GameMethod { Name = start == starter ? "il2cpp_start_global" : "il2cpp_start_class", Owner = "", Static = true, Returns = "System.Void", Takes = { ("what", "System.Object", Kind.Pointer) } };
                if (start != 0 && start == maker)
                    return starts[start] = new GameMethod { Name = "il2cpp_new", Owner = "", Static = true, Returns = "System.Object", Gives = Kind.Pointer, Takes = { ("type", "System.Object", Kind.Pointer) } };
                long m = 0;
                if (il)
                    records.TryGetValue(start, out m);
                else if (Stub(start) is var stub and not 0)
                    m = stub;
                else if (u.Has("mono_jit_info_table_find") && u.Batch(new[] { ("mono_jit_info_table_find", new[] { domain, start }) })[0] is var ji and not 0 && u.Batch(new[] { ("mono_jit_info_get_code_start", new[] { ji }), ("mono_jit_info_get_method", new[] { ji }) }) is var r && r[0] == start)
                    m = r[1];
                return starts[start] = m == 0 ? null : Describe(new[] { m }, FullOf(Each("method_get_class", new[] { m })[0]))[0];
            }
        }
        string FullOf(long k)
        {
            var s = Strs(new[] { Each("class_get_name", new[] { k })[0], Each("class_get_namespace", new[] { k })[0] });
            return s[1] == "" ? s[0] : s[1] + "." + s[0];
        }

        // compiled C# reaches a class through a global that points to its record, and text through one that points to the text object
        int staticsAt = -1; long textClass;
        int StaticsAt()
        {
            if (staticsAt >= 0)
                return staticsAt;
            lock (gate)
            {
                if (!u.Has("il2cpp_class_get_static_field_data"))
                    return staticsAt = 0;
                var some = Classes().Take(4000).Select(c => c.Id).ToArray();
                var data = Each("class_get_static_field_data", some);
                var with = Enumerable.Range(0, some.Length).Where(i => data[i] != 0).Take(12).ToArray();
                if (with.Length > 0)
                    for (int k = 0x40; k < 0x140; k += 8)
                        if (with.All(i => Ptr(some[i] + k) == data[i]))
                            return staticsAt = k;
                return staticsAt = 0;
            }
        }
        int nameIn = -1, classIn = -1; long starter = -1; HashSet<long> ids;
        bool IsClass(long k)
        {
            if (k < 0x10000 || k % 4 != 0)
                return false;
            return (ids ??= Classes().Select(c => c.Id).ToHashSet()).Contains(k);
        }
        /// <summary>
        /// IL2CPP leaves a number in place of a class or a text until the first function that needs it runs. The same routine the game would call turns
        /// it into the real thing; it is found by what stands at the start of most functions: a flag tested, then the address of a global handed to it.
        /// </summary>
        long Slot(long slot)
        {
            long v = Ptr(slot);
            if (!il || p.PtrSize != 8 || (v & 1) == 0 || v <= 0 || v > 0xFFFFFFFF || (v >> 29) is < 1 or > 6)
                return v;
            lock (gate)
            {
                if (starter < 0)
                    Helpers(null);
                if (starter == 0)
                    return v;
                u.Batch(new[] { ("@" + starter.ToString("X"), new[] { slot }) });
                return Ptr(slot);
            }
        }
        /// <summary>The runtime's own routines that compiled C# calls everywhere, known by how they are called: the one that starts globals, the one that makes an object, the one that reports a missing object.</summary>
        void Helpers(Dictionary<long, string> o)
        {
            if (starter < 0)
            {
                starter = 0;
                var makes = new Dictionary<long, int>();
                var begins = new Dictionary<long, int>();
                var ends = new Dictionary<long, int>();
                int made = 0, ended = 0;
                var votes = new Dictionary<long, int>();
                int all = 0;
                foreach (var code in records.Keys.Take(4000))
                {
                    if (!p.TryRead(code, 0x200, out var b))
                        continue;
                    for (int i = 0; i + 13 < b.Length; i++)
                    {
                        if (b[i] == 0x48 && b[i + 1] == 0x8B && b[i + 2] == 0x0D && b[i + 7] == 0xE8)
                        {
                            long to = code + i + 12 + BitConverter.ToInt32(b, i + 8);
                            makes[to] = makes.GetValueOrDefault(to) + 1;
                            made++;
                        }
                        if (i + 14 < b.Length && b[i] == 0x83 && b[i + 1] is 0xB8 or 0xB9 && b[i + 3] == 0 && b[i + 4] == 0 && b[i + 5] == 0 && b[i + 6] == 0 && b[i + 7] == 0x75)
                            for (int j = i + 9; j < i + 14 && j + 5 <= b.Length; j++)
                                if (b[j] == 0xE8)
                                {
                                    long to = code + j + 5 + BitConverter.ToInt32(b, j + 1);
                                    begins[to] = begins.GetValueOrDefault(to) + 1;
                                    break;
                                }
                        if (b[i] == 0xE8 && b[i + 5] == 0xCC && p.IsCode(code + i + 5 + BitConverter.ToInt32(b, i + 1)))
                        {
                            long to = code + i + 5 + BitConverter.ToInt32(b, i + 1);
                            ends[to] = ends.GetValueOrDefault(to) + 1;
                            ended++;
                        }
                    }
                    for (int i = 0; i + 21 < b.Length; i++)
                        if (b[i] == 0x80 && b[i + 1] == 0x3D && b[i + 6] == 0 && b[i + 7] == 0x75)
                        {
                            for (int j = i + 9; j < i + 24 && j + 12 <= b.Length; j++)
                                if (b[j] == 0x48 && b[j + 1] == 0x8D && b[j + 2] == 0x0D && b[j + 7] == 0xE8)
                                {
                                    long to = code + j + 12 + BitConverter.ToInt32(b, j + 8);
                                    votes[to] = votes.GetValueOrDefault(to) + 1;
                                    all++;
                                    break;
                                }
                            break;
                        }
                }
                if (all >= 20 && votes.MaxBy(x => x.Value) is var top && top.Value * 10 > all * 9 && p.IsCode(top.Key))
                    starter = top.Key;
                Log.Write(starter == 0 ? "no routine that starts globals" : $"globals are started by {starter:X} ({all} seen)");
                if (made >= 20 && makes.MaxBy(x => x.Value) is var mk && mk.Value * 10 > made * 6 && p.IsCode(mk.Key))
                    maker = mk.Key;
                if (ended >= 20 && ends.MaxBy(x => x.Value) is var en && en.Value * 10 > ended * 4)
                    stopper = en.Key;
                if (begins.Count > 0 && begins.MaxBy(x => x.Value) is var bg && bg.Value >= 10 && bg.Value * 10 > begins.Values.Sum() * 6)
                    beginner = bg.Key;
                Log.Write($"objects are made by {maker:X} ({made}), missing ones reported by {stopper:X} ({ended}): " + string.Join(" ", ends.OrderByDescending(x => x.Value).Take(4).Select(x => $"{x.Key:X}={x.Value}")) + " | " + string.Join(" ", makes.OrderByDescending(x => x.Value).Take(4).Select(x => $"{x.Key:X}={x.Value}")));
            }
            if (o == null)
                return;
            if (starter != 0)
                o[starter] = "il2cpp_start_global";
            if (maker != 0)
                o[maker] = "il2cpp_new";
            if (stopper != 0)
                o[stopper] = "il2cpp_throw_null";
            if (beginner != 0)
                o[beginner] = "il2cpp_start_class";
        }
        long maker, stopper, beginner;
        /// <summary>A call Mono hasn't made direct yet goes to a few bytes that name the function: a call, the length of what follows, and the function's record.</summary>
        long Stub(long at)
        {
            if (il || !p.Is64 || !p.TryRead(at, 24, out var b))
                return 0;
            int i = b[0] == 0xE8 ? 5 : b[0] == 0x49 && b[1] == 0xBB && b[10] == 0x41 && b[11] == 0xFF && b[12] == 0xD3 ? 13 : -1;
            if (i < 0 || b[i] is not (4 or 8))
                return 0;
            long m = b[i] == 4 ? BitConverter.ToUInt32(b, i + 1) : BitConverter.ToInt64(b, i + 1);
            return m > 0x10000 && m % 8 == 0 && p.TryRead(m, 16, out var r) && r[7] == 6 && IsClass(BitConverter.ToInt64(r, 8)) ? m : 0;
        }
        public (string name, string text)? Handle(long v)
        {
            if (!p.TryRead(v, p.PtrSize, out _))
                return null;
            if (IsClass(v))
                return ("class " + FullOf(v), null);
            if (Said1(v) is { } s)
                return (null, s);
            if (!il && IsClass(Ptr(v)) && Ptr(v) is var k && Table(k) == v)
                return ("table " + FullOf(k), null);
            return Stub(v) == 0 && !il && p.TryRead(v, 16, out var r) && r[7] == 6 && IsClass(BitConverter.ToInt64(r, 8 % r.Length)) ? (Last(FullOf(Ptr(v + 8))) + "." + Strs(Each("method_get_name", new[] { v }))[0] + "_method", null) : null;
        }
        public string Word(long names, long value, int size)
        {
            if (!words.TryGetValue(names, out var d))
                lock (gate)
                {
                    d = new();
                    var fs = u.Members(new[] { names }, f + "class_get_fields")[0].ToArray();
                    var flags = Each("field_get_flags", fs);
                    fs = fs.Where((_, i) => (flags[i] & 0x40) != 0).ToArray();
                    if (fs.Length > 0 && u.Has(f + "field_static_get_value"))
                    {
                        var called = Strs(Each("field_get_name", fs));
                        long buf = p.Alloc(fs.Length * 8);
                        p.Write(buf, new byte[fs.Length * 8]);
                        long vt = il ? 0 : u.Batch(new[] { ("mono_class_vtable", new[] { domain, names }) })[0];
                        u.Batch(fs.Select((x, i) => (f + "field_static_get_value", il ? new[] { x, buf + i * 8 } : new[] { vt, x, buf + i * 8 })));
                        var b = p.Read(buf, fs.Length * 8);
                        p.Free(buf);
                        for (int i = 0; i < fs.Length; i++)
                            d.TryAdd(BitConverter.ToInt64(b, i * 8), called[i]);
                    }
                    words[names] = d;
                }
            return d.GetValueOrDefault(size >= 8 ? value : value & (1L << size * 8) - 1);
        }
        static string Last(string s) => s[(s.LastIndexOf('.') + 1)..];
        string Said1(long o)
        {
            if (textClass == 0)
                textClass = Classes().First(c => c.Name == "System.String").Id;
            if (ClassAt(o) != textClass)
                return null;
            try
            {
                return Said(o);
            }
            catch (BadAddress) { return null; }
        }

        // where Mono keeps a class's table: learned from one class, so that no table has to be made just to look
        int infoAt = -1; bool viaDomain; (long at, long k)[] data; DateTime dataRead;
        long Table(long k)
        {
            if (infoAt < 0)
            {
                infoAt = 0;
                long s = Classes().First(c => c.Name == "System.String").Id, vt = u.Batch(new[] { ("mono_class_vtable", new[] { domain, s }) })[0];
                for (int i = 0x40; i < 0x180 && infoAt == 0; i += p.PtrSize)
                {
                    if (!p.TryRead(s + i, p.PtrSize, out _))
                        break;
                    long r = Ptr(s + i);
                    if (r == vt)
                        infoAt = i;
                    else if (r > 0x10000 && r % 8 == 0 && p.TryRead(r, 16, out _) && Ptr(r + p.PtrSize) == vt)
                    {
                        infoAt = i;
                        viaDomain = true;
                    }
                }
            }
            if (infoAt == 0 || !p.TryRead(k + infoAt, p.PtrSize, out _))
                return 0;
            long x = Ptr(k + infoAt);
            return !viaDomain || x == 0 ? x : p.TryRead(x + p.PtrSize, p.PtrSize, out _) ? Ptr(x + p.PtrSize) : 0;
        }
        public Field StaticAt(long at)
        {
            if (il || at < 0x10000)
                return null;
            lock (gate)
            {
                Field In()
                {
                    int i = Array.BinarySearch(data, (at, long.MaxValue));
                    i = i < 0 ? ~i - 1 : i;
                    if (i < 0 || at - data[i].at > 0x2000)
                        return null;
                    return Get(data[i].k).Fields.FirstOrDefault(f => f.Static && f.At == at);
                }
                if (data != null && In() is { } hit)
                    return hit;
                if (data != null && DateTime.UtcNow - dataRead < TimeSpan.FromSeconds(5))
                    return null;
                var with = Classes().Select(c => (c.Id, vt: Table(c.Id))).Where(x => x.vt > 0x10000).ToArray();
                var ds = Each("vtable_get_static_field_data", with.Select(x => x.vt));
                data = with.Select((x, i) => (ds[i], x.Id)).Where(x => x.Item1 != 0).OrderBy(x => x.Item1).ToArray();
                dataRead = DateTime.UtcNow;
                return In();
            }
        }
        /// <summary>A global that leads to a function's record.</summary>
        string MethodSlot(long k) => nameIn > 0 && classIn > 0 && p.TryRead(k, 0x60, out _) && Ptr(k + classIn) is var of and > 0x10000 && of % 8 == 0 && images.Contains(Ptr(of)) && p.IsCode(Ptr(k)) ? Last(FullOf(Ptr(k + classIn))) + "." + Strs(new[] { Ptr(k + nameIn) })[0] : null;
        public string MethodOf(long slot)
        {
            long k = Slot(slot);
            return il && k > 0x10000 && k % 8 == 0 ? MethodSlot(k) : null;
        }
        public string GlobalOf(long slot)
        {
            if (!il)
                return null;
            long k = Slot(slot);
            return il && k > 0x10000 && k % 8 == 0 && images.Contains(Ptr(k)) ? FullOf(k) : null;
        }
        /// <summary>The text a global leads to.</summary>
        public string Literal(long slot)
        {
            long o = Slot(slot);
            if (o == 0 || ClassAt(o) is not (var k and not 0))
                return null;
            if (textClass == 0)
                textClass = Classes().First(c => c.Name == "System.String").Id;
            if (k != textClass)
                return null;
            try
            {
                return Said(o);
            }
            catch (BadAddress) { return null; }
        }
        /// <summary>Fields of the two things only compiled code sees: a class's own record, and its block of static fields.</summary>
        public Field Special(string cls, int offset)
        {
            if (!il)
                return null;
            if (cls.StartsWith("class "))
                return offset == StaticsAt() && staticsAt != 0 ? new Field { Name = "statics", Kind = Kind.Pointer, Target = "statics " + cls[6..] } : null;
            if (!cls.StartsWith("statics "))
                return null;
            var c = Classes().FirstOrDefault(x => x.Name == cls[8..]);
            return c == null ? null : Get(c.Id).Fields.FirstOrDefault(x => x.Static && x.Offset == offset);
        }
        /// <summary>Names that can be typed: the compiler's own have brackets and bars in them.</summary>
        static string Plain(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s)
                b.Append(char.IsLetterOrDigit(c) || c is '_' or '.' or '<' or '>' or '$' or '@' or '?' ? c : '_');
            return b.ToString();
        }

        /// <summary>The Mono function around an address: where its code starts and ends, and what it is called.</summary>
        public (long start, long end, string name)? CodeAt(long at)
        {
            if (il || !u.Has("mono_jit_info_table_find"))
                return null;
            lock (gate)
            {
                if (Stub(at) is var stub and not 0)
                {
                    var w = Strs(new[] { Each("method_get_name", new[] { stub })[0], Each("class_get_name", Each("method_get_class", new[] { stub }))[0] });
                    return (at, at + 10, Plain(w[1]) + "." + Plain(w[0]));
                }
                long ji = u.Batch(new[] { ("mono_jit_info_table_find", new[] { domain, at }) })[0];
                if (ji == 0)
                    return null;
                var r = u.Batch(new[] { ("mono_jit_info_get_code_start", new[] { ji }), ("mono_jit_info_get_code_size", new[] { ji }), ("mono_jit_info_get_method", new[] { ji }) });
                if (r[2] == 0)
                    return null;
                var s = Strs(Each("method_get_name", new[] { r[2] }).Concat(Each("class_get_name", Each("method_get_class", new[] { r[2] }))));
                return (r[0], r[0] + (r[1] & 0xFFFFFFF), Plain(s[1]) + "." + Plain(s[0]));
            }
        }

        MainThread main; long args;
        /// <summary>
        /// Calls a function on the game's own thread between two frames, the way the runtime itself would: an error inside comes back as words
        /// and the game goes on. Numbers, yes/no, text in quotes or not, objects by address, and "1, 2, 3" for a position.
        /// </summary>
        readonly Queue<long> answered = new();
        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            lock (gate)
            {
                int n = p.PtrSize;
                long back = Raw(m, self, given);
                if (m.Returns == "System.Void")
                    return "Done.";
                if (back == 0)
                    return "null";
                if (m.Returns == "System.String")
                    return "\"" + Said(back) + "\"";
                if (m.Gives == Kind.Pointer)
                {
                    // nobody in the game holds a new object yet, and the collector would take it before it can be given to something
                    if (u.Has(f + "gchandle_new") && u.Has(f + "gchandle_free"))
                    {
                        answered.Enqueue(u.Batch(new[] { (f + "gchandle_new", new[] { back, 0L }) })[0]);
                        if (answered.Count > 16)
                            u.Batch(new[] { (f + "gchandle_free", new[] { answered.Dequeue() }) });
                    }
                    return back.ToString("X");
                }
                if (m.Returns == "System.Boolean")
                    return p.U8(back + 2 * n) != 0 ? "true" : "false";
                if (m.Gives == Kind.Auto)
                    return string.Join(", ", Enumerable.Range(0, 4).Select(i => Values.Show(Kind.Float, p.Read(back + 2 * n + 4 * i, 4)))) + "  (as decimals)";
                return Values.Show(m.Gives, p.Read(back + 2 * n, Values.Size(m.Gives, n)));
            }
        }
        /// <summary>The same, with what comes back as the runtime hands it over: an object, or a number in a box.</summary>
        long Raw(GameMethod m, long self, IReadOnlyList<string> given) => Together((m, self, given))[0];
        /// <summary>Several calls between the same two frames.</summary>
        long[] Together(params (GameMethod m, long self, IReadOnlyList<string> given)[] calls)
        {
            lock (gate)
            {
                if (args == 0)
                    args = p.Alloc(0x8000);
                if (calls.Length > 8)
                    throw new NotSupportedException("Too many calls at once.");
                main ??= u.NewMainThread();
                long invoke = p.Export(p.Mod(il ? "GameAssembly.dll" : Mono.Module(p).Name), f + "runtime_invoke");
                if (invoke == 0)
                    throw new NotSupportedException("This game hides the function that makes calls.");
                var back = main.RunAll(calls.Select((c, i) => (invoke, Packed(c.m, c.self, c.given, args + i * 0x1000))).ToList(), 5000);
                for (int i = 0; i < calls.Length; i++)
                {
                    long bad = Ptr(args + i * 0x1000 + 0x180);
                    if (bad == 0)
                        continue;
                    long k = Each("object_get_class", new[] { bad })[0];
                    var cls = Strs(Each("class_get_name", new[] { k }))[0];
                    string says = null;
                    for (long c = k; c != 0 && says == null; c = Each("class_get_parent", new[] { c })[0])
                        foreach (var w in new[] { "_message", "message" })
                            if (says == null && u.Field(c, w) is var off and > 0)
                                says = Said(Ptr(bad + off));
                    throw new InvalidOperationException($"The game answered with an error: {cls}{(string.IsNullOrEmpty(says) ? "" : ". " + says)}");
                }
                return back;
            }
        }
        /// <summary>A call's values written down where the runtime finds them.</summary>
        long[] Packed(GameMethod m, long self, IReadOnlyList<string> given, long args)
        {
            if (m.Generic)
                throw new NotSupportedException("A generic function needs its types filled in first; pick one that isn't.");
            if (m.Abstract)
                throw new NotSupportedException("This one has no code of its own. Pick the class that fills it in.");
            if (!m.Static && self == 0)
                throw new NotSupportedException("This function works on an object: choose one first.");
            if (given.Count != m.Takes.Count)
                throw new NotSupportedException($"This function takes {GameMethod.Count(m.Takes.Count)}.");
            if (given.Count > 16)
                throw new NotSupportedException("Too many values.");
            lock (gate)
            {
                int n = p.PtrSize;
                p.Write(args, new byte[0x1000]);
                for (int i = 0; i < given.Count; i++)
                {
                    var (name, type, kind) = m.Takes[i];
                    var t = given[i].Trim();
                    long slot = args + 0x200 + i * 0x80, v = slot;
                    if (type == "System.String")
                        v = t == "null" ? 0 : u.String(t.Length > 1 && t[0] == '"' && t[^1] == '"' ? t[1..^1] : t);
                    else if (type == "System.Boolean")
                        p.Write(slot, new[] { (byte)((Values.Yes(t) ?? throw new NotSupportedException($"\"{t}\" doesn't fit {name}, which is true or false.")) ? 1 : 0) });
                    else if (kind == Kind.Pointer)
                    {
                        if (t is "null" or "0" or "")
                            v = 0;
                        else if (!long.TryParse(t.StartsWith("0x") ? t[2..] : t, NumberStyles.HexNumber, null, out v))
                            throw new NotSupportedException($"{name} is an object: give its address, or null.");
                    }
                    else if (kind == Kind.Auto)
                    {
                        var parts = t.Split(',', StringSplitOptions.TrimEntries);
                        if (parts.Length is < 1 or > 16)
                            throw new NotSupportedException($"{name} ({type}) takes numbers with commas between them.");
                        for (int k = 0; k < parts.Length; k++)
                            p.Write(slot + 4 * k, Values.Parse(Kind.Float, parts[k], n) ?? throw new NotSupportedException($"{name} ({type}) takes numbers with commas between them."));
                    }
                    else
                        p.Write(slot, Values.Parse(kind, t, n) ?? throw new NotSupportedException($"\"{t}\" doesn't fit {name}, which is a {type}."));
                    p.WritePtr(args + i * n, v);
                }
                return new[] { m.Id, m.Static ? 0 : self, args, args + 0x180 };
            }
        }
        /// <summary>A text object's words.</summary>
        string Said(long s)
        {
            if (s == 0)
                return null;
            int n = p.PtrSize, l = p.I32(s + 2 * n);
            return l is < 0 or > 4096 ? null : Encoding.Unicode.GetString(p.Read(s + 2 * n + 4, l * 2));
        }
    }
}
