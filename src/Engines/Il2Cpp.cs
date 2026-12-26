using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Unity games built with IL2CPP: finds classes, fields and methods by name through the game's own il2cpp_* functions
    /// (run remotely), so a trainer names what it needs ("PlayerStats.Power") instead of hard offsets that move with
    /// every update. Field offsets and method addresses are looked up once per attach.
    /// </summary>
    public class Il2Cpp : UnityRuntime
    {
        readonly Proc p;
        readonly Module ga;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> fns = new();
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> classes = new();
        long scratch, domain;

        public Il2Cpp(Proc p)
        {
            this.p = p;
            ga = p.Mod("GameAssembly.dll") ?? throw new BadAddress(0);
            scratch = p.Alloc(0x1000);
            domain = p.Call(Fn("il2cpp_domain_get"));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long String(string s)
        {
            if (strs.TryGetValue(s, out var o))
                return o;
            o = Call("il2cpp_string_new", Text(s));
            Call("il2cpp_gchandle_new", o, 1); // pinned: never collected or moved
            return strs[s] = o;
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> strs = new();

        public override long TypeObject(long klass) => Call("il2cpp_type_get_object", Call("il2cpp_class_get_type", klass));

        public override MainThread NewMainThread() => new MainThread(p, this);

        public static bool Is(Proc p) => p.Mod("GameAssembly.dll") != null;

        long Fn(string name)
        {
            if (name[0] == '@')
                return Convert.ToInt64(name[1..], 16);
            if (!fns.TryGetValue(name, out var a))
                fns[name] = a = p.Export(ga, name);
            if (a == 0)
                throw new MissingMethodException("GameAssembly.dll", name);
            return a;
        }

        internal override bool Has(string fn) => fns.TryGetValue(fn, out var a) ? a != 0 : (fns[fn] = p.Export(ga, fn)) != 0;
        internal long Domain => domain;
        public long Call(string fn, params long[] args) => Batch(new[] { (fn, args) })[0];

        /// <summary>Writes zero-ended strings into the scratch memory; returns their addresses.</summary>
        long[] Strings(params string[] s)
        {
            var o = new long[s.Length];
            long at = scratch + 0x100;
            for (int i = 0; i < s.Length; i++)
            {
                var b = Encoding.UTF8.GetBytes(s[i] + "\0");
                p.Write(at, b);
                o[i] = at;
                at += b.Length;
            }
            return o;
        }

        /// <summary>A class by its full name ("Namespace.Name", or "Name" outside a namespace; nested classes "Outer/Inner"), 0 when missing.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Class(string full, string assembly = "Assembly-CSharp")
        {
            var key = assembly + "|" + full;
            if (classes.TryGetValue(key, out var k))
                return k;
            var nested = full.Split('/');
            int dot = nested[0].LastIndexOf('.');
            string ns = dot < 0 ? "" : nested[0].Substring(0, dot), name = dot < 0 ? nested[0] : nested[0].Substring(dot + 1);
            var s = Strings(assembly, ns, name);
            var asm = Call("il2cpp_domain_assembly_open", domain, s[0]);
            var image = asm == 0 ? 0 : Call("il2cpp_assembly_get_image", asm);
            k = image == 0 ? 0 : Call("il2cpp_class_from_name", image, s[1], s[2]);
            for (int i = 1; i < nested.Length && k != 0; i++)
                k = Nested(k, nested[i]);
            return classes[key] = k;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        long Nested(long outer, string name)
        {
            p.Write(scratch, 0L);
            for (long n; (n = Call("il2cpp_class_get_nested_types", outer, scratch)) != 0;)
                if (p.Str(Call("il2cpp_class_get_name", n)) == name)
                    return n;
            return 0;
        }

        /// <summary>A zero-ended string in the game's memory, kept for the session (for function arguments).</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Text(string s)
        {
            if (texts.TryGetValue(s, out var a))
                return a;
            var b = Encoding.UTF8.GetBytes(s + "\0");
            a = p.Alloc(b.Length);
            p.Write(a, b);
            return texts[s] = a;
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> texts = new();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        long FieldInfo(long klass, string name) => klass == 0 ? 0 : Call("il2cpp_class_get_field_from_name", klass, Strings(name)[0]);

        /// <summary>A field's offset inside its object (-1 when missing).</summary>
        public override int Field(long klass, string name)
        {
            var f = FieldInfo(klass, name);
            return f == 0 ? -1 : (int)Call("il2cpp_field_get_offset", f);
        }

        /// <summary>The address of a static field (stable for the session; read it directly), 0 when missing.</summary>
        public override long StaticAddress(long klass, string name)
        {
            var f = FieldInfo(klass, name);
            if (f == 0)
                return 0;
            Call("il2cpp_runtime_class_init", klass);
            var data = Call("il2cpp_class_get_static_field_data", klass);
            return data == 0 ? 0 : data + Call("il2cpp_field_get_offset", f);
        }

        /// <summary>The value (8 bytes) of a static field, read the official way.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Static(long klass, string name)
        {
            var f = FieldInfo(klass, name);
            if (f == 0)
                return 0;
            p.Write(scratch, 0L);
            Call("il2cpp_runtime_class_init", klass); // runs the static constructor if it hasn't yet, so the value exists
            Call("il2cpp_field_static_get_value", f, scratch);
            return p.ReadPtr(scratch);
        }

        /// <summary>The compiled code of a method (argc -1: any overload), 0 when missing.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Method(long klass, string name, int argc = -1)
        {
            if (klass == 0)
                return 0;
            var m = Call("il2cpp_class_get_method_from_name", klass, Strings(name)[0], argc);
            return m == 0 ? 0 : p.ReadPtr(m);
        }

        public override long[] Methods(long klass, string name, int argc, string param0 = null)
        {
            if (klass == 0)
                return new long[0];
            var ms = Members(new[] { klass }, "il2cpp_class_get_methods")[0];
            var names = Batch(ms.Select(m => ("il2cpp_method_get_name", new[] { m })));
            var args = Batch(ms.Select(m => ("il2cpp_method_get_param_count", new[] { m })));
            ms = ms.Where((m, i) => p.Str(names[i]) == name && args[i] == argc).ToList();
            if (param0 != null && argc > 0)
            {
                var types = Batch(ms.Select(m => ("il2cpp_method_get_param", new[] { m, 0L })));
                var tnames = Batch(types.Select(t => ("il2cpp_type_get_name", new[] { t })));
                ms = ms.Where((m, i) => p.Str(tnames[i]) == param0).ToList();
            }
            return ms.Select(m => p.ReadPtr(m)).ToArray();
        }

        /// <summary>
        /// Writes every class of an assembly with its fields (offset, type, static) and methods to a text file. For building
        /// trainers; batched so a few thousand classes take seconds.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override int Dump(string path, string assembly = "Assembly-CSharp")
        {
            var image = Call("il2cpp_assembly_get_image", Call("il2cpp_domain_assembly_open", domain, Strings(assembly)[0]));
            int count = (int)Call("il2cpp_image_get_class_count", image);
            var ks = Batch(Enumerable.Range(0, count).Select(i => ("il2cpp_image_get_class", new[] { image, (long)i })));
            var names = Batch(ks.Select(k => ("il2cpp_class_get_name", new[] { k })));
            var nss = Batch(ks.Select(k => ("il2cpp_class_get_namespace", new[] { k })));
            var parents = Batch(ks.Select(k => ("il2cpp_class_get_parent", new[] { k })));
            var parentNames = Batch(parents.Select(k => ("il2cpp_class_get_name", new[] { k })));
            var fields = Members(ks, "il2cpp_class_get_fields");
            var methods = Members(ks, "il2cpp_class_get_methods");
            var allF = fields.SelectMany(x => x).ToList();
            var fName = Batch(allF.Select(f => ("il2cpp_field_get_name", new[] { f })));
            var fOff = Batch(allF.Select(f => ("il2cpp_field_get_offset", new[] { f })));
            var fType = Batch(allF.Select(f => ("il2cpp_field_get_type", new[] { f })));
            var fTypeName = Batch(fType.Select(t => ("il2cpp_type_get_name", new[] { t })));
            var fAttrs = Batch(fType.Select(t => ("il2cpp_type_get_attrs", new[] { t })));
            var allM = methods.SelectMany(x => x).ToList();
            var mName = Batch(allM.Select(m => ("il2cpp_method_get_name", new[] { m })));
            var mArgs = Batch(allM.Select(m => ("il2cpp_method_get_param_count", new[] { m })));
            var mRetType = Batch(allM.Select(m => ("il2cpp_method_get_return_type", new[] { m })));
            var mFlags = Batch(allM.Select(m => ("il2cpp_method_get_flags", new[] { m, 0L }))); // 0x10: static (no "this" in rcx)
            var mRet = Batch(mRetType.Select(t => ("il2cpp_type_get_name", new[] { t })));
            var pairs = allM.SelectMany((m, k) => Enumerable.Range(0, (int)Math.Min(mArgs[k], 8)).Select(i => (m, i))).ToList();
            var pType = Batch(pairs.Select(x => ("il2cpp_method_get_param", new[] { x.m, (long)x.i })));
            var pName = Batch(pType.Select(t => ("il2cpp_type_get_name", new[] { t })));
            int pi = 0;
            var sb = new StringBuilder();
            int fi = 0, mi = 0;
            for (int i = 0; i < ks.Length; i++)
            {
                sb.Append($"class {p.Str(nss[i])}{(p.Str(nss[i]) == "" ? "" : ".")}{p.Str(names[i])} : {p.Str(parentNames[i])}\n");
                foreach (var f in fields[i])
                {
                    bool st = (fAttrs[fi] & 0x10) != 0;
                    sb.Append($"  {(st ? "static " : "")}{p.Str(fTypeName[fi])} {p.Str(fName[fi])} @0x{fOff[fi]:X}\n");
                    fi++;
                }
                foreach (var m in methods[i])
                {
                    var ps = string.Join(", ", Enumerable.Range(0, (int)Math.Min(mArgs[mi], 8)).Select(_ => p.Str(pName[pi++])));
                    sb.Append($"  {((mFlags[mi] & 0x10) != 0 ? "static " : "")}{p.Str(mRet[mi])} {p.Str(mName[mi])}({mArgs[mi]}: {ps}) = +0x{p.ReadPtr(m) - ga.Base:X}\n");
                    mi++;
                }
            }
            File.WriteAllText(path, sb.ToString());
            return count;
        }

        /// <summary>
        /// Runs il2cpp calls in one game thread that is attached to the runtime for the batch (its garbage collector must
        /// know every thread that touches managed memory). A call whose first argument is 0 isn't made: it gives 0.
        /// </summary>
        /// <summary>The names of the game's assemblies (Assembly-CSharp, the game's own, Unity's...).</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override List<string> Assemblies()
        {
            p.Write(scratch, 0L);
            var arr = Call("il2cpp_domain_get_assemblies", domain, scratch);
            int n = (int)p.ReadPtr(scratch);
            var asms = Enumerable.Range(0, n).Select(i => p.ReadPtr(arr + i * 8)).ToList();
            var images = Batch(asms.Select(a => ("il2cpp_assembly_get_image", new[] { a })));
            return Batch(images.Select(i => ("il2cpp_image_get_name", new[] { i }))).Select(s => p.Str(s)?.Replace(".dll", "")).ToList();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        internal override List<(long image, string name)> Images()
        {
            p.Write(scratch, 0L);
            var arr = Call("il2cpp_domain_get_assemblies", domain, scratch);
            int n = (int)p.ReadPtr(scratch);
            var images = Batch(Enumerable.Range(0, n).Select(i => ("il2cpp_assembly_get_image", new[] { p.ReadPtr(arr + i * 8) })));
            var names = Batch(images.Select(i => ("il2cpp_image_get_name", new[] { i })));
            return images.Select((m, i) => (m, p.Str(names[i])?.Replace(".dll", ""))).ToList();
        }

        internal override long[] Batch(IEnumerable<(string fn, long[] args)> calls)
        {
            var all = calls.ToList();
            var o = new long[all.Count];
            var todo = Enumerable.Range(0, all.Count).Where(i => all[i].args.Length == 0 || all[i].args[0] != 0).ToList();
            for (int at = 0; at < todo.Count; at += 4000)
            {
                var part = todo.Skip(at).Take(4000).ToList();
                var list = new List<(long, long[])> { (Fn("il2cpp_thread_attach"), new[] { domain }) };
                list.AddRange(part.Select(i => (Fn(all[i].fn), all[i].args)));
                list.Add((Fn("il2cpp_thread_detach"), new[] { Proc.Result(0) }));
                var r = p.Calls(list);
                for (int j = 0; j < part.Count; j++)
                    o[part[j]] = r[j + 1];
            }
            return o;
        }

        /// <summary>The fields or methods of each class, walking il2cpp's iterators in rounds (one batch per round).</summary>
        internal override List<long>[] Members(long[] ks, string fn)
        {
            var o = ks.Select(_ => new List<long>()).ToArray();
            var iters = p.Alloc(ks.Length * 8 + 8);
            p.Write(iters, new byte[ks.Length * 8]);
            var live = Enumerable.Range(0, ks.Length).ToList();
            while (live.Count > 0)
            {
                var r = Batch(live.Select(i => (fn, new[] { ks[i], iters + i * 8 })));
                var next = new List<int>();
                for (int j = 0; j < live.Count; j++)
                    if (r[j] != 0)
                    {
                        o[live[j]].Add(r[j]);
                        next.Add(live[j]);
                    }
                live = next;
            }
            p.Free(iters);
            return o;
        }
    }
}
