using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PCEngine
{
    /// <summary>
    /// A Godot game: its scripts are the classes. A script's variables don't lie in the object itself but in a block the object leads to
    /// (object, script instance, variables), 24 bytes each: what kind it is, then the value. Where those pointers are differs between versions, so it is measured.
    /// </summary>
    public sealed partial class GodotView : IEngine
    {
        sealed class Def
        {
            public int Index; public string Name, Path, Id, Native; public bool Script, Read; public Def Base; public long At; public List<(string name, int type, string cls, bool list)> Vars = new(), Statics = new(); public List<GameMethod> Methods = new(); public Dictionary<string, Dictionary<long, string>> Lists = new(); public int First; public ClassInfo Info;
        }
        sealed class Live
        {
            public long At, Id, Block; public Def Of;
        }
        const long Tag = 0x60D0000000; const string Lib = "Godot"; readonly Proc p; public readonly Godot G; readonly object gate = new(); readonly List<Def> defs = new(); readonly Dictionary<string, Def> byName = new(), byId = new(); readonly Dictionary<long, Def> byAt = new(), vtables = new(); readonly List<Dictionary<long, string>> lists = new();
        readonly int idAt, instanceAt = -1, scriptAt, blockAt = -1; readonly long table, tableAt; Dictionary<long, Live> objects = new(), blocks = new(); DateTime seen; readonly HashSet<string> ours = new(); List<ClassInfo> all;
        public string Title => "Godot"; public string About => $"Godot, {objects.Count:N0} objects, {defs.Count(d => d.Script)} scripts"; public bool Foreign(string module) => module == Lib;
        readonly bool three; readonly string[] Types; readonly int Obj; readonly long mapAt; static readonly string[] Types3 = { "Variant", "bool", "int", "float", "String", "Vector2", "Rect2", "Vector3", "Transform2D", "Plane", "Quat", "AABB", "Basis", "Transform", "Color", "NodePath", "RID", "Object", "Dictionary", "Array", "PoolByteArray", "PoolIntArray", "PoolRealArray", "PoolStringArray", "PoolVector2Array", "PoolVector3Array", "PoolColorArray" };
        static readonly string[] Types4 = { "Variant", "bool", "int", "float", "String", "Vector2", "Vector2i", "Rect2", "Rect2i", "Vector3", "Vector3i", "Transform2D", "Vector4", "Vector4i", "Plane", "Quaternion", "AABB", "Basis", "Transform3D", "Projection", "Color", "StringName", "NodePath", "RID", "Object", "Callable", "Signal", "Dictionary", "Array", "PackedByteArray", "PackedInt32Array", "PackedInt64Array", "PackedFloat32Array", "PackedFloat64Array", "PackedStringArray", "PackedVector2Array", "PackedVector3Array", "PackedColorArray", "PackedVector4Array" };
        /// <summary>The structures that fit into a variable, with their parts, all of four bytes.</summary>
        static readonly Dictionary<string, (string[] parts, bool real)> Parts = new() { ["Vector2"] = (new[] { "x", "y" }, true), ["Vector2i"] = (new[] { "x", "y" }, false), ["Rect2"] = (new[] { "x", "y", "width", "height" }, true), ["Rect2i"] = (new[] { "x", "y", "width", "height" }, false), ["Vector3"] = (new[] { "x", "y", "z" }, true), ["Vector3i"] = (new[] { "x", "y", "z" }, false), ["Vector4"] = (new[] { "x", "y", "z", "w" }, true), ["Vector4i"] = (new[] { "x", "y", "z", "w" }, false), ["Plane"] = (new[] { "x", "y", "z", "d" }, true), ["Quat"] = (new[] { "x", "y", "z", "w" }, true), ["Quaternion"] = (new[] { "x", "y", "z", "w" }, true), ["Color"] = (new[] { "r", "g", "b", "a" }, true) };

        public static GodotView For(Proc p)
        {
            var g = Godot.For(p);
            return g == null ? null : new GodotView(p, g);
        }
        GodotView(Proc p, Godot g)
        {
            this.p = p;
            G = g;
            three = g is Godot3;
            Types = three ? Types3 : Types4;
            Obj = three ? Godot3.Object : 24;
            p.OnRelease(() => { PutBack(); g.Leave(); });
            foreach (var (n, (parts, real)) in Parts)
            {
                var d = Add(n, false);
                d.Read = true;
                d.Info = new ClassInfo { Id = Tag + d.Index, Name = n, Module = Lib, Fields = parts.Select((x, i) => new Field { Name = x, Type = real ? "float" : "int", Kind = real ? Kind.Float : Kind.Int32, Offset = i * 4, Owner = n }).ToList() };
            }
            foreach (var c in g.Json("var o := []\nfor c in ClassDB.get_class_list(): o.append([c, ClassDB.get_parent_class(c)])\nreturn JSON.stringify(o)").EnumerateArray())
                Add(c[0].GetString(), false).Native = c[1].GetString();
            foreach (var d in defs)
                if (!string.IsNullOrEmpty(d.Native))
                    d.Base = byName.GetValueOrDefault(d.Native);
            foreach (var c in g.Json("var o := []\nfor c in " + (three ? "ProjectSettings.get_setting(\"_global_script_classes\") if ProjectSettings.has_setting(\"_global_script_classes\") else []" : "ProjectSettings.get_global_class_list()") + ": o.append([c[\"class\"], c.path])\nreturn JSON.stringify(o)").EnumerateArray())
            {
                var d = Add(c[0].GetString(), true);
                d.Path = c[1].GetString();
            }

            // some nodes, and where they lie: enough to see how this version lays objects out
            var some = g.Json("var o := []\nvar left := [tree.root]\nwhile left.size() > 0 and o.size() < 1500:\n\tvar n = left.pop_back()\n\tleft.append_array(n.get_children())\n\tvar s = n.get_script()\n\tif n != bridge: o.append([str(n.get_instance_id()), str(s.get_instance_id()) if s else \"\"])\nreturn JSON.stringify(o)").EnumerateArray().Select(x => (id: x[0].GetString(), script: x[1].GetString())).ToList();
            var at = g.Pointers(some.Select(s => s.id));
            var scripts = some.Select(s => s.script).Where(s => s != "").Distinct().ToList();
            var scriptPtrs = g.Pointers(scripts);
            var where = scripts.Zip(scriptPtrs).ToDictionary(x => x.First, x => x.Second);
            var nodes = some.Zip(at).Select(x => (x.First.id, x.First.script, at: x.Second)).Where(x => x.at != 0).ToList();
            if (nodes.Count == 0)
                throw new NotSupportedException("the game has no nodes yet. Try again once it runs.");
            byte[] Of(long a, int n)
            {
                var b = new byte[n];
                p.ReadSome(a, b, n);
                return b;
            }
            long L(byte[] b, int o) => o >= 0 && o + 8 <= b.Length ? BitConverter.ToInt64(b, o) : 0;
            idAt = Enumerable.Range(1, 0x80).Select(i => i * 8).FirstOrDefault(o => nodes.Take(20).All(n => L(Of(n.at, 0x408), o) == long.Parse(n.id)));
            if (idAt == 0)
                throw new NotSupportedException("this version keeps its objects in a way PCEngine doesn't know.");
            if (three)
                mapAt = MapOf(nodes.Select(n => (long.Parse(n.id), n.at)).ToList());
            else
            {
                var (hit, _) = Engines.Holding(p, nodes.Take(200).Select(n => n.at).ToHashSet(), 40000).Select(h => (at: h.at - 8 - Slot(long.Parse(nodes.First(n => n.at == h.value).id)) * 16L, 0)).GroupBy(x => x.at).Where(x => x.Count() >= Math.Min(3, nodes.Count)).OrderByDescending(x => x.Count()).Select(x => (x.Key, x.Count())).FirstOrDefault();
                table = hit;
                if (table != 0)
                {
                    tableAt = Engines.Holding(p, new() { table }, 200, true).Select(x => x.at).FirstOrDefault(a => a >= p.Main.Base && a < p.Main.Base + p.Main.Size);
                }
            }
            foreach (var n in nodes.Where(n => n.script != "" && where[n.script] != 0).Take(30))
            {
                var o = Of(n.at, 0x408);
                for (int i = 8; i < 0x400 && instanceAt < 0; i += 8)
                {
                    long q = L(o, i);
                    if (q < 0x10000 || (q & 7) != 0)
                        continue;
                    var b = Of(q, 0x60);
                    int owner = Enumerable.Range(1, 6).Select(k => k * 8).FirstOrDefault(k => L(b, k) == n.at), own = Enumerable.Range(1, 8).Select(k => k * 8).FirstOrDefault(k => L(b, k) == where[n.script]);
                    if (owner != 0 && own != 0)
                    {
                        instanceAt = i;
                        scriptAt = own;
                    }
                }
            }
            if (instanceAt > 0)
            {
                Describe(scripts);
                foreach (var (id, a) in where)
                    if (byId.TryGetValue(id, out var d))
                    {
                        d.At = a;
                        byAt[a] = d;
                    }
                // the block of variables is what a pointer after the script leads to when every kind in it is the one the game says
                foreach (var n in nodes.Where(n => byId.TryGetValue(n.script, out var d) && Chain(d).Count > 0).OrderByDescending(n => Chain(byId[n.script]).Count).Take(12))
                {
                    var vars = Chain(byId[n.script]);
                    var kinds = g.Json($"var s = instance_from_id({n.id})\nreturn JSON.stringify([{string.Join(", ", vars.Select(v => $"typeof(s.get(\"{v.v.name}\"))"))}])").EnumerateArray().Select(x => x.GetInt32()).ToList();
                    var ins = Of(L(Of(n.at + instanceAt, 8), 0), 0x80);
                    for (int i = scriptAt + 8; i < 0x60 && blockAt < 0; i += 8)
                        if (L(ins, i) is var q && q > 0x10000 && (q & 7) == 0 && p.TryRead(q, kinds.Count * 24, out var b) && kinds.Select((k, j) => BitConverter.ToInt32(b, j * 24) == k).All(x => x))
                            blockAt = i;
                    if (blockAt > 0)
                        break;
                }
            }
            Look(true);
            Describe(objects.Values.Where(o => o.Of is { Script: true, Read: false }).Select(o => o.Of.Id).Where(i => i != null).Distinct().ToList());
        }
        static int Slot(long id) => (int)(id & 0xFFFFFF);
        Def Add(string name, bool script)
        {
            var d = new Def { Index = defs.Count + 1, Name = name, Script = script };
            defs.Add(d);
            byName.TryAdd(name, d);
            all = null;
            return d;
        }
        Def ById(long id) => id > Tag && id - Tag <= defs.Count ? defs[(int)(id - Tag) - 1] : null;

        // ---- scripts ----

        const string Tell = @"var out := []
for id in [IDS]:
	var s = instance_from_id(id)
	if s == null or s == bridge.get_script() or s.source_code.begins_with('extends RefCounted\nvar bridge\n'): continue
	var b = s.get_base_script()
	var d := {id = str(id), path = s.resource_path, native = str(s.get_instance_base_type()), base = str(b.get_instance_id()) if b else '', name = str(s.get_global_name()) if s.has_method('get_global_name') else '', vars = [], statics = [], funcs = [], lists = {}, inner = {}}
	for v in s.get_script_property_list():
		if v.usage & 4096: d.vars.append([v.name, v.type, str(v['class_name']), v.usage & 65536 != 0])
	for v in s.get_property_list():
		if v.usage & 4096: d.statics.append([v.name, v.type, str(v['class_name']), v.usage & 65536 != 0])
	for f in s.get_script_method_list():
		var a := []
		for x in f.args: a.append([x.name, x.type, str(x['class_name']), x.usage & 65536 != 0])
		d.funcs.append([f.name, f.flags, a, f['return'].type, str(f['return']['class_name']), f['return'].usage])
	var c = s.get_script_constant_map()
	for k in c:
		if c[k] is Script: d.inner[k] = str(c[k].get_instance_id())
		elif c[k] is Dictionary:
			var l := {}
			for n in c[k]:
				if typeof(c[k][n]) == 2: l[str(n)] = str(c[k][n])
			if l.size() > 0 and l.size() == c[k].size(): d.lists[k] = l
	out.append(d)
return JSON.stringify(out)";

        /// <summary>Asks the game about scripts, and about those they are built on.</summary>
        void Describe(List<string> ids)
        {
            var told = new List<(Def d, JsonElement j)>();
            var left = ids.Where(i => !byId.TryGetValue(i, out var d) || !d.Read).Distinct().ToList();
            while (left.Count > 0)
            {
                var next = new List<string>();
                foreach (var part in left.Chunk(40))
                    foreach (var j in G.Json((three ? Tell.Replace("& 4096", "& 8192").Replace("RefCounted", "Reference").Replace("65536", "0") : Tell).Replace("IDS", string.Join(", ", part))).EnumerateArray())
                    {
                        string S(string k) => j.GetProperty(k).GetString();
                        var id = S("id");
                        if (!byId.TryGetValue(id, out var d))
                        {
                            var path = S("path");
                            var file = path.Split('/')[^1].Split('.')[0];
                            d = S("name") is { Length: > 0 } g && byName.TryGetValue(g, out var gd) && gd.Script ? gd : defs.FirstOrDefault(x => x.Script && x.Path == path && path != "" && x.Id == null) ?? Add(S("name") is { Length: > 0 } g2 ? g2 : file == "" ? "Script" + id : !byName.ContainsKey(file) ? file : path.Split("://")[^1].Split('.')[0], true);
                            d.Path = path;
                        }
                        if (d.Read)
                            continue;
                        d.Id = id;
                        d.Native = S("native");
                        d.Read = true;
                        byId[id] = d;
                        told.Add((d, j));
                        if (S("base") is { Length: > 0 } b && !byId.ContainsKey(b))
                            next.Add(b);
                        foreach (var x in j.GetProperty("inner").EnumerateObject())
                            if (!byId.ContainsKey(x.Value.GetString()))
                            {
                                next.Add(x.Value.GetString());
                                inner[x.Value.GetString()] = d.Name + "." + x.Name;
                            }
                    }
                left = next.Distinct().ToList();
            }
            foreach (var (d, _) in told)
                if (d.Path == "" && inner.TryGetValue(d.Id, out var n))
                {
                    byName.Remove(d.Name);
                    d.Name = n;
                    byName.TryAdd(n, d);
                    all = null;
                }
            foreach (var (d, j) in told)
            {
                d.Base = j.GetProperty("base").GetString() is { Length: > 0 } b ? byId.GetValueOrDefault(b) : byName.GetValueOrDefault(d.Native);
                foreach (var l in j.GetProperty("lists").EnumerateObject())
                    d.Lists[l.Name] = l.Value.EnumerateObject().Aggregate(new Dictionary<long, string>(), (o, x) => { o.TryAdd(long.Parse(x.Value.GetString()), x.Name); return o; });
            }
            (string, int, string, bool) V(JsonElement v) => (v[0].GetString(), v[1].GetInt32(), v[2].GetString(), v[3].ValueKind == JsonValueKind.True);
            foreach (var (d, j) in told.OrderBy(x => Deep(x.d)))
            {   // both lists hold those of the scripts below as well
                var below = d.Base is { Script: true } ? Chain(d.Base).Select(v => v.v.name).ToHashSet() : new();
                d.Vars = j.GetProperty("vars").EnumerateArray().Select(V).Where(v => !below.Contains(v.Item1)).ToList();
                d.First = below.Count;
                d.Statics = j.GetProperty("statics").EnumerateArray().Select(V).ToList();
                var had = d.Base is { Script: true } ? AllMethods(d.Base).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Count()) : new();
                var count = new Dictionary<string, int>();
                foreach (var f in j.GetProperty("funcs").EnumerateArray())
                {
                    var n = f[0].GetString();
                    int c = count[n] = count.GetValueOrDefault(n) + 1;
                    if (c > 1 || had.ContainsKey(n) && f.GetArrayLength() > 0 && j.GetProperty("funcs").EnumerateArray().Count(x => x[0].GetString() == n) <= had[n])
                        continue;
                    d.Methods.Add(MethodOf(d, n, N(f[1]), f[2], N(f[3]), f[4].GetString(), N(f[5])));
                }
            }
        }
        readonly Dictionary<string, string> inner = new(); static int Deep(Def d)
        {
            int n = 0;
            while (d.Base is { Script: true } && n < 50)
            {
                d = d.Base;
                n++;
            }
            return n;
        }
        static List<((string name, int type, string cls, bool list) v, Def of)> Chain(Def d)
        {
            var o = new List<((string, int, string, bool), Def)>();
            int n = 0;
            for (var k = d; k is { Script: true } && n++ < 50; k = k.Base)
                o.InsertRange(0, k.Vars.Select(v => (v, k)));
            return o;
        }
        static IEnumerable<GameMethod> AllMethods(Def d)
        {
            int n = 0;
            for (var k = d; k is { Script: true } && n++ < 50; k = k.Base)
                foreach (var m in k.Methods)
                    yield return m;
        }
        string TypeName(int type, string cls) => cls is { Length: > 0 } ? cls : type >= 0 && type < Types.Length ? Types[type] : "Variant";
        Kind KindOf(int type) => type switch { 1 => Kind.Byte, 2 => Kind.Int64, 3 => Kind.Double, 0 => Kind.Auto, _ => PropOf(type) != 0 ? Kind.Auto : type < Types.Length && Parts.ContainsKey(Types[type]) ? Kind.Auto : Kind.Pointer };
        static int N(JsonElement e) => e.ValueKind == JsonValueKind.Number ? (int)e.GetDouble() : 0; GameMethod MethodOf(Def d, string name, int flags, JsonElement args, int back, string backCls, int usage) => new() { Id = (long)d.Index << 32 | (uint)(d.Methods.Count + 1), Owner = d.Name, Name = name, Static = !three && (flags & 32) != 0, Written = d.Script, Returns = back == 0 && !three && (usage & 131072) == 0 ? "void" : TypeName(back, backCls), Gives = KindOf(back), Takes = args.EnumerateArray().Select((a, i) => (a[0].GetString() is { Length: > 0 } an ? an : "a" + (i + 1), TypeName(N(a[1]), a[2].GetString()), KindOf(N(a[1])))).ToList() };

        // ---- objects ----

        /// <summary>Reads the engine's table of every object, from outside.</summary>
        void Look(bool now = false)
        {
            if (!now && DateTime.UtcNow - seen < TimeSpan.FromSeconds(2))
                return;
            var found = three ? Map() : Table();
            if (found == null)
                return;
            seen = DateTime.UtcNow;
            var os = new Dictionary<long, Live>();
            var bs = new Dictionary<long, Live>();
            var strange = new Dictionary<long, long>();
            var head = new byte[Math.Max(idAt, instanceAt) + 8];
            var news = new List<Live>();
            var where = found.ToDictionary(x => x.id, x => x.at);
            foreach (var (id, o) in found)
            {
                if ((o & 7) != 0 || p.ReadSome(o, head, head.Length) != head.Length || BitConverter.ToInt64(head, idAt) != id)
                    continue;
                var l = new Live { At = o, Id = id };
                long vt = BitConverter.ToInt64(head, 0);
                l.Of = vtables.GetValueOrDefault(vt);
                if (l.Of == null)
                {
                    strange.TryAdd(vt, id);
                    news.Add(l);
                }
                long ins = instanceAt > 0 ? BitConverter.ToInt64(head, instanceAt) : 0;
                if (ins > 0x10000 && p.TryRead(ins, 0x60, out var q))
                {
                    long s = BitConverter.ToInt64(q, scriptAt);
                    if (!byAt.TryGetValue(s, out var d) && p.TryRead(s + idAt, 8, out var sid) && where.GetValueOrDefault(BitConverter.ToInt64(sid)) == s)
                    {
                        var key = BitConverter.ToInt64(sid).ToString();
                        if (!byId.TryGetValue(key, out d) && ours.Add(key))
                        {
                            try
                            {
                                Describe(new() { key });
                            }
                            catch (Exception e) when (e is TimeoutException or FormatException) { ours.Remove(key); }
                            byId.TryGetValue(key, out d);
                        }
                        if (d != null)
                        {
                            d.At = s;
                            byAt[s] = d;
                        }
                    }
                    if (d != null)
                    {
                        l.Of = d;
                        if (blockAt > 0 && BitConverter.ToInt64(q, blockAt) is var k && k > 0x10000 && Chain(d).Count > 0)
                        {
                            l.Block = k;
                            bs[k] = l;
                        }
                    }
                }
                os[o] = l;
            }
            if (strange.Count > 0)
                try
                {
                    var ids = strange.ToList();
                    var said = G.Json($"var o := []\nfor i in [{string.Join(", ", ids.Select(x => x.Value))}]:\n\tvar x = instance_from_id(i)\n\to.append({(three ? "x.get_class()" : "str(x).get_slice(\"<\", str(x).get_slice_count(\"<\") - 1).get_slice(\"#\", 0)" /* the few classes scripts don't know refuse every call */)} if x else \"\")\nreturn JSON.stringify(o)");
                    int j = 0;
                    foreach (var n in said.EnumerateArray())
                        if (byName.TryGetValue(n.GetString() ?? "", out var d))
                            vtables[ids[j++].Key] = d;
                        else
                            j++;
                    foreach (var l in news)
                        if (l.Of == null && p.TryRead(l.At, 8, out var v))
                            l.Of = vtables.GetValueOrDefault(BitConverter.ToInt64(v));
                }
                catch (Exception e) when (e is TimeoutException or FormatException) { }
            objects = os;
            blocks = bs;
            laid = bs.Keys.OrderBy(x => x).ToArray();
        }
        /// <summary>Godot 4: a list of {number and flags, object}.</summary>
        List<(long id, long at)> Table()
        {
            long at = tableAt != 0 ? p.I64(tableAt) : table;
            if (at == 0)
                return null;
            int max = 0;
            if (tableAt != 0 && p.TryRead(tableAt - 0x20, 0x48, out var near))
                for (int i = 0; i < 0x48; i += 4)
                    if (BitConverter.ToInt32(near, i) is var n && n is >= 256 and <= 1 << 24 && (n & n - 1) == 0)
                        max = Math.Max(max, n);
            if (max == 0)
                max = 1 << 16;
            var b = new byte[Math.Min(max, 1 << 22) * 16];
            for (int k = 0; k < b.Length; k += 1 << 20)
            {
                var part = new byte[1 << 20];
                int n = p.ReadSome(at + k, part, Math.Min(part.Length, b.Length - k));
                Array.Copy(part, 0, b, k, n);
                if (n < part.Length)
                    break;
            }
            var o = new List<(long, long)>();
            for (int i = 0; i + 16 <= b.Length; i += 16)
                if (BitConverter.ToInt64(b, i + 8) is var x && x > 0x10000 && (x & 7) == 0 && p.TryRead(x + idAt, 8, out var ib) && BitConverter.ToInt64(ib) is var id && Slot(id) == i / 16)
                    o.Add((id, x));
            return o;
        }
        /// <summary>Godot 3: a hash map, {its lists, how many bits, count}, and in the lists {hash, next, number, object}. Where the engine keeps it, found through objects that are known.</summary>
        long MapOf(List<(long id, long at)> known)
        {
            var ids = known.GroupBy(k => k.at).ToDictionary(g => g.Key, g => g.First().id);
            var els = Engines.Holding(p, known.Take(60).Select(k => k.at).ToHashSet(), 40000).Where(h => p.TryRead(h.at - 24, 32, out var b) && BitConverter.ToInt64(b, 16) == ids[h.value]).Select(h => h.at - 24).ToHashSet();
            if (els.Count == 0)
                return 0;
            var hash = els.ToDictionary(e => e, e => (uint)p.I32(e));
            var hold = Engines.Holding(p, els, 40000).ToList();
            var bases = new Dictionary<(long, int), int>();
            foreach (var h in hold)
                for (int bits = 3; bits < 24; bits++)
                {
                    var k = (h.at - (hash[h.value] & (1u << bits) - 1) * 8L, bits);
                    bases[k] = bases.GetValueOrDefault(k) + 1;
                }
            foreach (var ((at, bits), n) in bases.Where(x => x.Value >= Math.Min(3, els.Count)).OrderByDescending(x => x.Value).Take(50))
                foreach (var h in Engines.Holding(p, new() { at }, 20, true))
                    if (h.at >= p.Main.Base && h.at < p.Main.Base + p.Main.Size && p.TryRead(h.at + 8, 1, out var pw) && pw[0] == bits)
                        return h.at;
            return 0;
        }
        List<(long id, long at)> Map()
        {
            if (mapAt == 0)
                return null;
            var o = new List<(long, long)>();
            long lists = p.I64(mapAt);
            int bits = p.Read(mapAt + 8, 1)[0];
            if (bits is < 1 or > 24)
                return null;
            var heads = new byte[8 << bits];
            for (int k = 0; k < heads.Length; k += 1 << 20)
                if (p.TryRead(lists + k, Math.Min(1 << 20, heads.Length - k), out var part))
                    part.CopyTo(heads, k);
            for (int i = 0; i < heads.Length; i += 8)
            {
                long e = BitConverter.ToInt64(heads, i);
                for (int n = 0; e > 0x10000 && n < 1000 && p.TryRead(e, 32, out var b); n++)
                {
                    o.Add((BitConverter.ToInt64(b, 16), BitConverter.ToInt64(b, 24)));
                    e = BitConverter.ToInt64(b, 8);
                }
            }
            return o;
        }
        Live Find(long at)
        {
            if (at < 0x10000 || (at & 7) != 0)
                return null;
            if (objects.TryGetValue(at, out var l) || blocks.TryGetValue(at, out l))
                return l;
            if (three && p.TryRead(at, 8, out var rc) && objects.TryGetValue(BitConverter.ToInt64(rc), out l))
                return l;
            Look();
            return objects.GetValueOrDefault(at) ?? blocks.GetValueOrDefault(at);
        }
        long[] laid = Array.Empty<long>();
        /// <summary>The block of variables a place lies in, and its class.</summary>
        internal (long o, long k) Around(long at)
        {
            lock (gate)
            {
                Look();
                int i = Array.BinarySearch(laid, at);
                i = i < 0 ? ~i - 1 : i;
                return i >= 0 && blocks[laid[i]] is var l && at < l.Block + Chain(l.Of).Count * 24L ? (l.Block, Tag + l.Of.Index) : default;
            }
        }
        /// <summary>The object a block of variables belongs to: others point at that.</summary>
        internal long Whose(long at)
        {
            lock (gate)
                return Find(at)?.At ?? at;
        }
        internal bool Lives(long at)
        {
            lock (gate)
                return Find(at) is { } l && p.TryRead(l.At + idAt, 8, out var id) && BitConverter.ToInt64(id) == l.Id && (l.Block == 0 || Around(l.Block).o == l.Block);
        }
        /// <summary>The object at a place in the scene, 0 when nothing stands there now.</summary>
        internal long Node(string path)
        {
            lock (gate)
            {
                var id = G.Eval($"var n = tree.root.get_node_or_null({Quote(path)})\nreturn n.get_instance_id() if n else 0");
                return id is null or "0" ? 0 : Home(G.Pointers(new[] { id })[0]);
            }
        }
        /// <summary>An object's own fields are in its block of variables: open that instead of the object.</summary>
        public long Home(long at)
        {
            lock (gate)
                return Find(at) is { } l && at != l.Block ? l.Block != 0 ? l.Block : l.At : at;
        }
        public long ClassAt(long at)
        {
            lock (gate)
                return Find(at) is { Of: { } d } l ? Tag + d.Index | (l.Block != at && l.Block != 0 ? Whole : 0) : 0;
        }
        const long Whole = 1L << 40; // the object itself, not its variables

        /// <summary>A new scene brings scripts of its own, and their classes only exist from then on.</summary>
        public void Renew()
        {
            lock (gate)
                Look();
        }
        public List<ClassInfo> Classes()
        {
            lock (gate)
                return all ??= defs.Select(d => new ClassInfo { Id = Tag + d.Index, Name = d.Name, Parent = d.Base?.Name, Module = d.Script ? "game" : Lib }).ToList();
        }
        public ClassInfo Get(long id)
        {
            lock (gate)
            {
                bool whole = (id & Whole) != 0;
                var d = ById(id & ~Whole);
                if (d == null)
                    return null;
                if (whole)
                    return new ClassInfo { Id = id, Name = d.Name, Parent = d.Base?.Name, Module = "game", Fields = new() { new Field { Name = "script instance", Type = "GDScriptInstance", Kind = Kind.Pointer, Offset = instanceAt, Owner = "Object" } } };
                if (d.Info != null)
                    return d.Info;
                if (d.Script && !d.Read)
                    Load(d);
                var c = new ClassInfo { Id = id, Name = d.Name, Parent = d.Base?.Name, Module = d.Script ? "game" : Lib, Fields = new(), Skip = new() };
                if (!d.Script)
                    return d.Info = c;
                var vars = Chain(d);
                var first = blocks.Values.FirstOrDefault(l => Is(l.Of, d));
                byte[] now = first != null && p.TryRead(first.Block, vars.Count * 24, out var nb) ? nb : null;
                int i = 0;
                foreach (var (v, of) in vars)
                {   // a variable without a declared type is what it holds right now
                    int type = v.type == 0 && now != null ? BitConverter.ToInt32(now, i * 24) : v.type;
                    bool obj = type == Obj;
                    var name = TypeName(type, v.cls);
                    long Now(int at) => now == null || BitConverter.ToInt32(now, i * 24) != Obj /* an empty variable leaves rubbish behind */ ? 0 : BitConverter.ToInt64(now, i * 24 + at);
                    int late = !obj || three && (Now(8) != 0 || Now(16) == 0 && !(byName.TryGetValue(name, out var od) && Is(od, byName.GetValueOrDefault("Reference")))) ? 8 : 16; // an object's number comes before its address; in 3 a record does, unless it is counted
                    c.Skip.Add((i * 24, late)); // which kind it is, before the value; an object's number comes before its address
                    c.Fields.Add(new Field { Name = v.name, Type = name, Kind = KindOf(type), Offset = i * 24 + late, Prop = PropOf(type), Length = PropOf(type) != 0 ? 16 : 0, Owner = of.Name, Target = obj && byName.ContainsKey(name) ? name : null, Names = v.list ? ListOf(name) : 0 });
                    int full = obj ? 8 : Parts.TryGetValue(name, out var ps) ? ps.parts.Length * 4 : type == 1 ? 1 : 8;
                    int end = late + full;
                    if (end < 24)
                        c.Skip.Add((i * 24 + end, 24 - end));
                    i++;
                }
                foreach (var s in StaticsOf(d))
                    c.Fields.Add(s);
                if (first != null || vars.All(v => v.v.type != 0))
                    d.Info = c;
                return c;
            }
        }
        /// <summary>Static variables lie in the script's own object, in a block of the same make: found by kinds and values.</summary>
        IEnumerable<Field> StaticsOf(Def d)
        {
            if (d.Statics.Count == 0 || d.At == 0)
                return Array.Empty<Field>();
            var o = new List<Field>();
            try
            {
                var said = G.Json($"var s = instance_from_id({d.Id})\nreturn JSON.stringify([{string.Join(", ", d.Statics.Select(v => $"[typeof(s.get(\"{v.name}\")), str(s.get(\"{v.name}\"))]"))}])").EnumerateArray().Select(x => (type: x[0].GetInt32(), text: x[1].GetString())).ToList();
                var own = new byte[0x600];
                int n = p.ReadSome(d.At, own, own.Length);
                for (int i = 0x40; i + 8 <= n; i += 8)
                {
                    long q = BitConverter.ToInt64(own, i);
                    if (q < 0x10000 || (q & 7) != 0 || !p.TryRead(q, said.Count * 24, out var b))
                        continue;
                    bool ok = true;
                    for (int k = 0; k < said.Count && ok; k++)
                        ok = BitConverter.ToInt32(b, k * 24) == said[k].type && (said[k].type != 2 || BitConverter.ToInt64(b, k * 24 + 8).ToString() == said[k].text) && (said[k].type != 1 || (b[k * 24 + 8] != 0 ? "true" : "false") == said[k].text);
                    if (!ok)
                        continue;
                    for (int k = 0; k < said.Count; k++)
                    {
                        var v = d.Statics[k];
                        bool obj = said[k].type == Obj;
                        var name = TypeName(said[k].type, v.cls);
                        int off = k * 24 + (obj ? 16 : 8);
                        o.Add(new Field { Name = v.name, Type = name, Kind = KindOf(said[k].type), Prop = PropOf(said[k].type), Length = PropOf(said[k].type) != 0 ? 16 : 0, Offset = off, Static = true, At = q + off, Owner = d.Name, Target = obj && byName.ContainsKey(name) ? name : null });
                    }
                    break;
                }
            }
            catch (Exception e) when (e is TimeoutException or FormatException) { }
            return o;
        }
        long ListOf(string name)
        {
            int cut = name.LastIndexOf('.');
            if (cut < 0)
                return 0;
            var of = name[..cut];
            var d = byName.GetValueOrDefault(of) ?? defs.FirstOrDefault(x => x.Script && x.Path == of);
            if (d == null || !d.Lists.TryGetValue(name[(cut + 1)..], out var l))
                return 0;
            int i = lists.IndexOf(l);
            if (i < 0)
            {
                lists.Add(l);
                i = lists.Count - 1;
            }
            return i + 1;
        }
        public string Word(long names, long value, int size) => names > 0 && names <= lists.Count ? lists[(int)names - 1].GetValueOrDefault(value) : null;
        static bool Is(Def d, Def what)
        {
            int n = 0;
            for (; d != null && n++ < 64; d = d.Base)
                if (d == what)
                    return true;
            return false;
        }
        public List<long> Instances(long id, int max)
        {
            lock (gate)
            {
                Look(true);
                var d = ById(id & ~Whole);
                return d == null ? new() : objects.Values.Where(l => Is(l.Of, d)).Take(max).Select(l => l.Block != 0 ? l.Block : l.At).ToList();
            }
        }
        /// <summary>What the game keeps one of: the scripts it starts with, and the scene that is open.</summary>
        public List<(string name, long at)> Roots()
        {
            lock (gate)
            {
                var l = G.Json("var o := []\nfor n in tree.root.get_children():\n\tif n != bridge: o.append([n.name, str(n.get_instance_id())])\nreturn JSON.stringify(o)").EnumerateArray().Select(x => (x[0].GetString(), x[1].GetString())).ToList();
                return l.Zip(G.Pointers(l.Select(x => x.Item2))).Where(x => x.Second != 0).Select(x => (x.First.Item1, x.Second)).ToList();
            }
        }
        /// <summary>The name a node has in the scene.</summary>
        public string Called(long at)
        {
            lock (gate)
                return Find(at) is { } l ? G.Eval($"var n = instance_from_id({l.Id})\nreturn str(n.get_path()) if n is Node and n.is_inside_tree() else str(n)") : null;
        }

        // ---- functions ----

        void Load(Def d)
        {
            var id = G.Eval($"var s = load({Quote(d.Path)})\nbridge.mem[{Quote("s" + d.Path)}] = s\nreturn s.get_instance_id() if s else 0");
            if (id == "0")
                return;
            d.Id = id;
            Describe(new() { id });
            if (byId.TryGetValue(id, out var k))
            {
                k.At = G.Pointers(new[] { id })[0];
                byAt[k.At] = k;
            }
        }
        public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
        public List<GameMethod> Methods(long id)
        {
            lock (gate)
            {
                var d = ById(id & ~Whole);
                if (d == null)
                    return new();
                if (d.Script)
                {
                    if (!d.Read)
                        Load(d);
                    var seen = new HashSet<string>();
                    return AllMethods(d).Where(m => seen.Add(m.Name)).ToList();
                }
                if (!d.Read)
                {
                    d.Read = true;
                    foreach (var f in G.Json($"var o := []\nfor f in ClassDB.class_get_method_list({Quote(d.Name)}, true):\n\tvar a := []\n\tfor x in f.args: a.append([x.name, x.type, str(x[\"class_name\"]), false])\n\to.append([f.name, f.flags, a, f[\"return\"].type, str(f[\"return\"][\"class_name\"]), f[\"return\"].usage])\nreturn JSON.stringify(o)").EnumerateArray())
                        d.Methods.Add(MethodOf(d, f[0].GetString(), N(f[1]), f[2], N(f[3]), f[4].GetString(), N(f[5])));
                    // shipped games before 4.8 only keep the names; what a property takes says it for its two functions
                    if (d.Methods.All(m => m.Takes.Count == 0))
                        foreach (var v in G.Json($"var o := []\nfor v in ClassDB.class_get_property_list({Quote(d.Name)}, true): o.append([v.name, v.type, str(v[\"class_name\"])])\nreturn JSON.stringify(o)").EnumerateArray())
                            foreach (var m in d.Methods)
                            {
                                var n = v[0].GetString();
                                int t = N(v[1]);
                                if (m.Name == "set_" + n)
                                    m.Takes.Add((n, TypeName(t, v[2].GetString()), KindOf(t)));
                                else if (m.Name == "get_" + n || m.Name == "is_" + n || m.Name == n)
                                {
                                    m.Returns = TypeName(t, v[2].GetString());
                                    m.Gives = KindOf(t);
                                }
                            }
                }
                return d.Methods;
            }
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf('.');
            if (cut <= 0)
                return null;
            lock (gate)
                return byName.TryGetValue(full[..cut], out var d) ? Methods(Tag + d.Index).FirstOrDefault(m => m.Name.Equals(full[(cut + 1)..], StringComparison.OrdinalIgnoreCase)) : null;
        }
        /// <summary>Calls it in the game. What is given may be anything GDScript understands, or the address of an object.</summary>
        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            lock (gate)
            {
                var d = defs[(int)(m.Id >> 32) - 1];
                Live o = null;
                if (!m.Static && (o = Find(self)) == null)
                    throw new NotSupportedException("There is no object of that kind any more.");
                if (d.Script && given.Count > m.Takes.Count)
                    throw new NotSupportedException($"{m.Name} takes {m.Takes.Count}, not {given.Count}.");
                var args = given.Select((g, i) => { g = g.Trim(); if (i >= m.Takes.Count) return g; if (m.Takes[i].type is "String" or "StringName" && !(g.StartsWith('"') && g.EndsWith('"'))) return Quote(g); return m.Takes[i].kind == Kind.Pointer && long.TryParse(g, NumberStyles.HexNumber, null, out var a) && a > 0x10000 && Find(a) is { } x ? $"instance_from_id({x.Id})" : g; });
                if (m.Static && !d.Script)
                    throw new NotSupportedException("Static functions of the engine can't be called yet.");
                try
                {
                    var r = G.Eval($"var o = instance_from_id({(m.Static ? d.Id : o.Id)})\nvar r = o.callv({Quote(m.Name)}, [{string.Join(", ", args)}])\nreturn JSON.stringify(r) if typeof(r) == 4 else str(r)");
                    return m.Returns == "void" || r is "<null>" or "Null" ? "Done." : r;
                }
                catch (FormatException) { throw new NotSupportedException("The game couldn't read those values. Write them the way GDScript does: 5, 2.5, true, \"text\", Vector2(1, 2)."); }
            }
        }
    }
}
