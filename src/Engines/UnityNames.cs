using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>The names of everything in the game's own classes at once, and how many objects each class has. Asking the runtime about every class by itself takes minutes in a big game; its records, read directly, take a second or two.</summary>
    public sealed partial class UnityView
    {
        long Num(byte[] b, int at) => p.PtrSize == 8 ? BitConverter.ToInt64(b, at) : BitConverter.ToUInt32(b, at);

        /// <summary>Every function of these classes: its record, its code (IL2CPP only) and its name.</summary>
        List<(long m, long code, ClassInfo c, string name)> Walk(ClassInfo[] cs)
        {
            var found = new List<(long, long, ClassInfo, string)>();
            if (cs.Length == 0)
                return found;
            int n = p.PtrSize;
            var (first, at) = First(cs, "class_get_methods");
            // learn the record from a few functions whose name and class the runtime tells
            var some = Enumerable.Range(0, cs.Length).Where(i => first[i] != 0).Take(40).ToArray();
            if (some.Length == 0)
                return found;
            var nm = Each("method_get_name", some.Select(i => first[i]));
            int nameAt = -1, classAt = -1;
            for (int k = n; k < 0x60 && (nameAt < 0 || classAt < 0); k += n)
            {
                if (nameAt < 0 && some.Select((i, j) => Ptr(first[i] + k) == nm[j]).All(x => x))
                    nameAt = k;
                else if (classAt < 0 && some.All(i => Ptr(first[i] + k) == cs[i].Id))
                    classAt = k;
            }
            nameIn = nameAt;
            classIn = classAt;
            bool direct = nameAt > 0 && classAt > 0 && some.All(i => Ptr(at[i]) == first[i]);
            Log.Write($"functions by name: {(direct ? $"name at {nameAt:X}, class at {classAt:X}" : "one at a time")}");
            var str = Strings();
            int size = Math.Max(nameAt, classAt) + n;
            if (direct)
                for (int i = 0; i < cs.Length; i++)
                {
                    if (first[i] == 0)
                        continue;
                    for (int from = 0; from < 20000; from += 64)
                    {
                        var list = new byte[64 * n];
                        int got = p.ReadSome(at[i] + from * n, list, list.Length) / n;
                        bool end = got < 64;
                        for (int j = 0; j < got; j++)
                        {
                            long m = Num(list, j * n);
                            if (m < 0x10000 || !p.TryRead(m, size, out var r) || Num(r, classAt) != cs[i].Id)
                            {
                                end = true;
                                break;
                            }
                            found.Add((m, il ? Num(r, 0) : 0, cs[i], str(Num(r, nameAt))));
                        }
                        if (end)
                            break;
                    }
                }
            else
            {
                var all = u.Members(cs.Select(c => c.Id).ToArray(), f + "class_get_methods");
                var flat = all.SelectMany((l, i) => l.Select(m => (m, i))).ToList();
                var ns = Each("method_get_name", flat.Select(x => x.m));
                for (int j = 0; j < flat.Count; j++)
                    found.Add((flat[j].m, il ? Ptr(flat[j].m) : 0, cs[flat[j].i], str(ns[j])));
            }
            return found;
        }
        (long[] first, long[] at) First(ClassInfo[] cs, string fn)
        {
            int n = p.PtrSize;
            long iters = p.Alloc(cs.Length * n + 8);
            p.Write(iters, new byte[cs.Length * n]);
            var first = u.Batch(cs.Select((c, i) => (f + fn, new[] { c.Id, iters + i * n })));
            var where = p.Read(iters, cs.Length * n);
            p.Free(iters);
            return (first, Enumerable.Range(0, cs.Length).Select(i => Num(where, i * n)).ToArray());
        }
        Func<long, string> Strings()
        {
            var have = new Dictionary<long, string>();
            return at => { if (have.TryGetValue(at, out var s)) return s; try { s = p.Str(at, 512); } catch (BadAddress) { s = null; } return have[at] = s; };
        }

        /// <summary>Every field these classes add themselves. A class's fields lie side by side.</summary>
        IEnumerable<(ClassInfo c, string name)> FieldNames(ClassInfo[] cs)
        {
            if (cs.Length == 0)
                yield break;
            int n = p.PtrSize;
            var (first, _) = First(cs, "class_get_fields");
            var some = Enumerable.Range(0, cs.Length).Where(i => first[i] != 0).Take(40).ToArray();
            if (some.Length == 0)
                yield break;
            var each = u.Members(some.Select(i => cs[i].Id).ToArray(), f + "class_get_fields");
            var nm = Each("field_get_name", some.Select(i => first[i]));
            int nameAt = -1, classAt = -1;
            for (int k = 0; k < 0x40; k += n)
            {
                if (nameAt < 0 && some.Select((i, j) => Ptr(first[i] + k) == nm[j]).All(x => x))
                    nameAt = k;
                else if (classAt < 0 && some.All(i => Ptr(first[i] + k) == cs[i].Id))
                    classAt = k;
            }
            var steps = each.Where(l => l.Count > 1).SelectMany(l => l.Zip(l.Skip(1), (a, b) => b - a)).Distinct().ToList();
            var str = Strings();
            if (nameAt < 0 || classAt < 0 || steps.Count != 1 || steps[0] is < 8 or > 0x100)
            {
                Log.Write("fields by name: one at a time");
                var all = u.Members(cs.Select(c => c.Id).ToArray(), f + "class_get_fields");
                var flat = all.SelectMany((l, i) => l.Select(m => (m, i))).ToList();
                var ns = Each("field_get_name", flat.Select(x => x.m));
                for (int j = 0; j < flat.Count; j++)
                    if (str(ns[j]) is { } s)
                        yield return (cs[flat[j].i], Bare(s));
                yield break;
            }
            int step = (int)steps[0];
            var b = new byte[64 * step];
            for (int i = 0; i < cs.Length; i++)
                if (first[i] != 0)
                    for (int from = 0; from < 20000; from += 64)
                    {
                        int got = p.ReadSome(first[i] + (long)from * step, b, b.Length) / step, j = 0;
                        for (; j < got && Num(b, j * step + classAt) == cs[i].Id; j++)
                            if (str(Num(b, j * step + nameAt)) is { } s)
                                yield return (cs[i], Bare(s));
                        if (j < 64)
                            break;
                    }
        }
        /// <summary>The name of a property whose field the compiler made.</summary>
        static string Bare(string s) => s.StartsWith("<") && s.IndexOf('>') is > 1 and var end ? s[1..end] : s;

        List<(ClassInfo c, string name, bool code)> spoken;
        public List<(ClassInfo c, string name, bool code)> Names()
        {
            lock (gate)
            {
                if (spoken != null)
                    return spoken;
                var cs = Classes().Where(c => !Library(c.Module)).ToArray();
                return spoken = FieldNames(cs).Select(x => (x.c, x.name, false)).Concat((walked ??= Walk(cs)).Where(x => x.name != null && !Library(x.c.Module)).Select(x => (x.c, x.name, true))).ToList();
            }
        }

        public List<(ClassInfo c, GameMethod m)> Functions(IReadOnlyList<ClassInfo> cs, Func<string, bool> wanted)
        {
            Names();
            lock (gate)
            {
                byClass ??= walked.ToLookup(x => x.c.Id);
                var l = cs.SelectMany(c => byClass[c.Id]).Where(x => x.name != null && wanted(x.name)).ToList();
                var d = l.Count == 0 ? new() : Describe(l.Select(x => x.m).ToArray(), "");
                for (int i = 0; i < d.Count; i++)
                    d[i].Owner = l[i].c.Name[(l[i].c.Name.LastIndexOf('.') + 1)..];
                return d.Select((m, i) => (l[i].c, m)).ToList();
            }
        }
        ILookup<long, (long m, long code, ClassInfo c, string name)> byClass;

        // ---- objects ----

        Dictionary<long, long> above; Dictionary<long, List<long>> under;
        /// <summary>A class and every class built on it. Parents with their types filled in aren't in any file's list, so they are asked for.</summary>
        List<long> Below(long id)
        {
            lock (gate)
            {
                if (under == null)
                {
                    above = Classes().ToDictionary(c => c.Id, c => c.Up);
                    for (int n = 0; n < 32; n++)
                    {
                        var ask = above.Values.Where(v => v != 0 && !above.ContainsKey(v)).Distinct().ToArray();
                        if (ask.Length == 0)
                            break;
                        var up = Each("class_get_parent", ask);
                        for (int i = 0; i < ask.Length; i++)
                            above[ask[i]] = up[i];
                    }
                    under = above.Where(x => x.Value != 0).GroupBy(x => x.Value, x => x.Key).ToDictionary(g => g.Key, g => g.ToList());
                }
                var o = new List<long> { id };
                for (int i = 0; i < o.Count; i++)
                    if (under.TryGetValue(o[i], out var l))
                        o.AddRange(l);
                return o;
            }
        }

        int tablesAt = -1, tableAt;
        int Tables()
        {
            if (tablesAt < 0)
                Marks(Array.Empty<long>());
            return tablesAt;
        }
        /// <summary>What the objects of these classes begin with: the class itself, in Mono the table it got when the game first used it. A class without one has no objects, and none is made for it.</summary>
        Dictionary<long, long> Marks(IEnumerable<long> ks)
        {
            if (il)
                return ks.ToDictionary(k => k);
            lock (gate)
            {
                if (tablesAt < 0)
                {
                    int found = 0;
                    var known = Classes().Where(c => c.Name is "System.String" or "System.Object").Select(c => c.Id).ToArray();
                    var ts = u.Batch(known.Select(k => ("mono_class_vtable", new[] { domain, k })));
                    if (known.Length == 2)
                        for (int at = 0x20; at < 0x200 && found == 0; at += p.PtrSize)
                            for (int j = 1; j < 16; j++)
                                if (known.Select((k, i) => Ptr(k + at) is var r and > 0x10000 && Ptr(r + j * p.PtrSize) == ts[i]).All(x => x))
                                {
                                    found = at;
                                    tableAt = j * p.PtrSize;
                                    break;
                                }
                    tablesAt = found; /* last: others look without waiting */
                    Log.Write($"tables of classes: {tablesAt:X}, {tableAt:X}");
                }
                var all = ks.ToArray();
                if (tablesAt == 0)
                    return u.Batch(all.Take(1).Select(k => ("mono_class_vtable", new[] { domain, k }))).Where(v => v != 0).ToDictionary(v => v, _ => all[0]);
                var o = new Dictionary<long, long>();
                foreach (var k in all)
                    if (Ptr(k + tablesAt) is var r and > 0x10000 && Ptr(r + tableAt) is var v and > 0x10000 && Ptr(v) == k)
                        o[v] = k;
                return o;
            }
        }
        // real objects start on the collector's 16-byte grid (8 in 32-bit games), and the word after the class, a lock, is nearly always empty; the runtime's own tables name a class hundreds of times
        bool Stands(long a) => a % (2 * p.PtrSize) == 0 && Ptr(a + p.PtrSize) == 0;
        /// <summary>Whether what begins like an object of this class is one. Memory that was given back keeps its old beginning, and a function called on such a leftover ends the game: a scene object has to have its living half in the engine, and what any other refers to has to be objects too.</summary>
        Func<long, bool> Alive(long id)
        {
            var fs = Get(id).Fields;
            if (fs.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) is { } half)
            {
                player ??= p.Mod("UnityPlayer.dll") ?? p.Main;
                return a => Ptr(a + half.Offset) is var n and > 0x10000 && Ptr(n) is var table && table >= player.Base && table < player.Base + player.Size;
            }
            var refs = fs.Where(f => !f.Static && f.Kind == Kind.Pointer && f.Type?.EndsWith("*") == false && f.Type is not ("System.IntPtr" or "System.UIntPtr")).Take(8).Select(f => f.Offset).ToArray();
            return a => { foreach (var o in refs) if (Ptr(a + o) is var v && v != 0 && ClassAt(v) == 0) return false; return true; };
        }
        Module player; internal bool Lives(long o) => ClassAt(o) is var k and not 0 && Stands(o) && Alive(k)(o);
        public List<long> Instances(long id, int max)
        {
            var marks = Marks(Below(id));
            var alive = Alive(id);
            return Engines.Holding(p, marks.Keys.ToHashSet(), max, false, a => Stands(a) && alive(a)).OrderBy(x => marks[x.value] != id).ThenBy(x => x.at).Select(x => x.at).ToList();
        }
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids)
        {
            var kin = ids.Distinct().ToDictionary(id => id, Below);
            var marks = Marks(kin.Values.SelectMany(l => l).Distinct());
            Load(kin.Keys);
            var n = Engines.Holding(p, marks.Keys.ToHashSet(), int.MaxValue, false, Stands).GroupBy(x => marks[x.value]).ToDictionary(g => g.Key, g => g.Select(x => x.at).ToList());
            return kin.ToDictionary(x => x.Key, x => { var alive = Alive(x.Key); return x.Value.Sum(k => n.TryGetValue(k, out var l) ? l.Count(alive) : 0); });
        }
    }
}
