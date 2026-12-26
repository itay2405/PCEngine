using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Unity games on Mono (MonoBleedingEdge): classes, fields and methods by name through the game's own mono_* functions,
    /// run remotely like the IL2CPP engine. Methods are compiled (mono_compile_method) to get callable native code.
    /// </summary>
    public class Mono : UnityRuntime
    {
        readonly Proc p;
        readonly Module mono;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> fns = new();
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> classes = new();
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> texts = new();
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> strings = new();
        readonly long scratch, domain;

        public static Module Module(Proc p) => p.Modules().FirstOrDefault(m => m.Name.StartsWith("mono-2.0", StringComparison.OrdinalIgnoreCase) || m.Name.Equals("mono.dll", StringComparison.OrdinalIgnoreCase));
        public static bool Is(Proc p) => Module(p) != null;

        public Mono(Proc p)
        {
            this.p = p;
            mono = Module(p) ?? throw new BadAddress(0);
            scratch = p.Alloc(0x1000);
            domain = p.Call(Fn("mono_get_root_domain"));
            if (domain == 0)
                throw new BadAddress(0);
        }

        long Fn(string name)
        {
            if (!fns.TryGetValue(name, out var a))
                fns[name] = a = p.Export(mono, name);
            if (a == 0)
                throw new MissingMethodException(mono.Name, name);
            return a;
        }

        internal override bool Has(string fn) => fns.TryGetValue(fn, out var a) ? a != 0 : (fns[fn] = p.Export(mono, fn)) != 0;
        internal long Domain => domain;
        public long Call(string fn, params long[] args) => Batch(new[] { (fn, args) })[0];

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

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        long Image(string assembly)
        {
            var img = Call("mono_image_loaded", Strings(assembly)[0]);
            if (img != 0)
                return img;
            var asm = Call("mono_domain_assembly_open", domain, Strings(assembly)[0]);
            return asm == 0 ? 0 : Call("mono_assembly_get_image", asm);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Class(string full, string assembly = "Assembly-CSharp")
        {
            var key = assembly + "|" + full;
            if (classes.TryGetValue(key, out var k))
                return k;
            var nested = full.Split('/');
            int dot = nested[0].LastIndexOf('.');
            string ns = dot < 0 ? "" : nested[0].Substring(0, dot), name = dot < 0 ? nested[0] : nested[0].Substring(dot + 1);
            var image = Image(assembly);
            var s = Strings(ns, name);
            k = image == 0 ? 0 : Call("mono_class_from_name", image, s[0], s[1]);
            for (int i = 1; i < nested.Length && k != 0; i++)
            {
                long n;
                p.Write(scratch, 0L);
                var want = nested[i];
                long found = 0;
                while ((n = Call("mono_class_get_nested_types", k, scratch)) != 0)
                    if (p.Str(Call("mono_class_get_name", n)) == want)
                    {
                        found = n;
                        break;
                    }
                k = found;
            }
            return classes[key] = k;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        long FieldInfo(long klass, string name)
        {
            for (var k = klass; k != 0; k = Call("mono_class_get_parent", k)) // inherited fields too
            {
                var f = Call("mono_class_get_field_from_name", k, Strings(name)[0]);
                if (f != 0)
                    return f;
            }
            return 0;
        }

        public override int Field(long klass, string name)
        {
            var f = klass == 0 ? 0 : FieldInfo(klass, name);
            return f == 0 ? -1 : (int)Call("mono_field_get_offset", f);
        }

        public override long StaticAddress(long klass, string name)
        {
            if (!statics.TryGetValue((klass, name), out var at) && (at = FindStatic(klass, name)) != 0)
                statics[(klass, name)] = at;
            return at;
        }
        long FindStatic(long klass, string name)
        {
            var f = klass == 0 ? 0 : FieldInfo(klass, name);
            if (f == 0)
                return 0;
            var vt = Call("mono_class_vtable", domain, klass);
            if (vt == 0)
                return 0;
            Call("mono_runtime_class_init", vt);
            var data = Call("mono_vtable_get_static_field_data", vt);
            return data == 0 ? 0 : data + Call("mono_field_get_offset", f);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long Static(long klass, string name)
        {
            var f = klass == 0 ? 0 : FieldInfo(klass, name);
            if (f == 0)
                return 0;
            var vt = Call("mono_class_vtable", domain, klass);
            p.Write(scratch, 0L);
            Call("mono_field_static_get_value", vt, f, scratch); // enum constants too
            return p.ReadPtr(scratch);
        }

        // compiled code and static data never move, and a lookup in a class with a thousand methods takes over a second
        readonly System.Collections.Concurrent.ConcurrentDictionary<(long, string, int), long> compiled = new System.Collections.Concurrent.ConcurrentDictionary<(long, string, int), long>();
        readonly System.Collections.Concurrent.ConcurrentDictionary<(long, string), long> statics = new System.Collections.Concurrent.ConcurrentDictionary<(long, string), long>();

        public override long Method(long klass, string name, int argc = -1)
        {
            if (!compiled.TryGetValue((klass, name, argc), out var code) && (code = FindMethod(klass, name, argc)) != 0)
                compiled[(klass, name, argc)] = code;
            return code;
        }
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, ILookup<string, long>> methodNames = new System.Collections.Concurrent.ConcurrentDictionary<long, ILookup<string, long>>();
        /// <summary>A class's own methods of that name.</summary>
        List<long> Named(long klass, string name) => methodNames.GetOrAdd(klass, k =>
        {
            var ms = Members(new[] { k }, "mono_class_get_methods")[0];
            var names = Batch(ms.Select(m => ("mono_method_get_name", new[] { m })));
            return Enumerable.Range(0, ms.Count).ToLookup(i => p.Str(names[i]), i => ms[i]);
        })[name].ToList();
        long FindMethod(long klass, string name, int argc)
        {
            // walk the methods ourselves: compiling an open generic method (FindObjectOfType<T>) would take the game down
            for (var k = klass; k != 0; k = Call("mono_class_get_parent", k))
            {
                var cand = Named(k, name);
                if (cand.Count == 0)
                    continue;
                var counts = Batch(Batch(cand.Select(m => ("mono_method_signature", new[] { m }))).Select(sg => ("mono_signature_get_param_count", new[] { sg })));
                var generic = Batch(cand.Select(m => ("unity_mono_method_is_generic", new[] { m })));
                for (int i = 0; i < cand.Count; i++)
                    if ((argc < 0 || (counts[i] & 0xFFFF) == argc) && (generic[i] & 0xFF) == 0)
                    {
                        var code = Call("mono_compile_method", cand[i]);
                        methodOf[code] = cand[i];
                        return code;
                    }
            }
            return 0;
        }

        /// <summary>
        /// Overloads by parameter types: params is the first parameter's type name, or all of them joined by commas
        /// ("PlayerId,Weapon"). Compiled code addresses, like Method.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long[] Methods(long klass, string name, int argc, string param0 = null)
        {
            if (klass == 0)
                return new long[0];
            var ms = Named(klass, name);
            var sigs = Batch(ms.Select(m => ("mono_method_signature", new[] { m })));
            var counts = Batch(sigs.Select(sg => ("mono_signature_get_param_count", new[] { sg })));
            var keep = Enumerable.Range(0, ms.Count).Where(i => argc < 0 || (counts[i] & 0xFFFF) == argc).ToList();
            if (param0 != null)
            {
                var types = Members(keep.Select(i => sigs[i]).ToArray(), "mono_signature_get_params");
                keep = keep.Where((i, j) =>
                {
                    var tn = Batch(types[j].Select(t => ("mono_type_get_name", new[] { t }))).Select(x => p.Str(x)).ToList();
                    return string.Join(",", tn) == param0 || (tn.Count > 0 && tn[0] == param0);
                }).ToList();
            }
            return keep.Select(i => { var code = Call("mono_compile_method", ms[i]); methodOf[code] = ms[i]; return code; }).ToArray();
        }

        readonly System.Collections.Concurrent.ConcurrentDictionary<long, long> methodOf = new();
        long invokeBuf;

        /// <summary>
        /// Calls a method found with Method() through mono_runtime_invoke on the game thread, so a managed exception comes
        /// back here as an error instead of unwinding through PCEngine's hook and taking the game down. For calls that may throw
        /// (menu handlers, scene loads). Value-type arguments (int, bool, enum); InvokeWith is for objects.
        /// </summary>
        public long Invoke(MainThread mt, long code, long self, params long[] args) => Invoke(mt, code, self, false, args);
        public long InvokeWith(MainThread mt, long code, long self, params long[] objects) => Invoke(mt, code, self, true, objects);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        long Invoke(MainThread mt, long code, long self, bool objects, long[] args)
        {
            if (!methodOf.TryGetValue(code, out var m))
                throw new ArgumentException("not a method PCEngine looked up");
            if (args.Length > 6)
                throw new NotSupportedException("at most 6 arguments");
            if (invokeBuf == 0)
                invokeBuf = p.Alloc(0x100);
            for (int i = 0; i < args.Length; i++)
            {
                p.Write(invokeBuf + 0x40 + i * 8, args[i]);
                p.WritePtr(invokeBuf + i * p.PtrSize, objects ? args[i] : invokeBuf + 0x40 + i * 8);
            }
            p.Write(invokeBuf + 0x38, 0L);
            var r = mt.Run(Fn("mono_runtime_invoke"), 5000, m, self, invokeBuf, invokeBuf + 0x38);
            var exc = p.ReadPtr(invokeBuf + 0x38);
            if (exc != 0)
            {
                // old Mono has no mono_object_to_string: read the exception's class name and its message field
                var k = Call("mono_object_get_class", exc);
                var f = Call("mono_class_get_field_from_name", k, Strings("message")[0]);
                p.Write(invokeBuf + 0x80, 0L);
                if (f != 0)
                    Call("mono_field_get_value", exc, f, invokeBuf + 0x80);
                var msg = p.ReadPtr(invokeBuf + 0x80);
                var utf = msg == 0 ? 0 : Call("mono_string_to_utf8", msg);
                throw new InvalidOperationException($"the game threw {p.Str(Call("mono_class_get_name", k))}: {(utf == 0 ? "(no message)" : p.Str(utf))}");
            }
            return r;
        }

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

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override long String(string s)
        {
            if (strings.TryGetValue(s, out var o))
                return o;
            o = Call("mono_string_new", domain, Text(s));
            Call("mono_gchandle_new", o, 1); // pinned: never collected or moved
            return strings[s] = o;
        }

        /// <summary>A new object of a class (its constructor not run yet), kept alive for the session.</summary>
        public long New(long klass)
        {
            var o = Call("mono_object_new", domain, klass);
            Call("mono_gchandle_new", o, 1);
            return o;
        }

        public override long TypeObject(long klass) => Call("mono_type_get_object", domain, Call("mono_class_get_type", klass));

        internal override List<(long image, string name)> Images() => Assemblies().Select(n => (Image(n), n)).Where(x => x.Item1 != 0).ToList();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.Synchronized)]
        public override List<string> Assemblies()
        {
            // the loaded game's managed folder lists what the runtime can load; keep the ones it has loaded
            string dir = null;
            for (var up = Path.GetDirectoryName(p.PathOf(mono)); up != null && dir == null; up = Path.GetDirectoryName(up))
                dir = up.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(up, "Managed")) ? Path.Combine(up, "Managed") : Directory.GetDirectories(up, "*_Data").Select(d => Path.Combine(d, "Managed")).FirstOrDefault(Directory.Exists);
            if (dir == null)
                return new List<string>();
            return Directory.GetFiles(dir, "*.dll").Select(Path.GetFileNameWithoutExtension).Where(n => Call("mono_image_loaded", Strings(n)[0]) != 0).ToList();
        }

        public override int Dump(string path, string assembly = "Assembly-CSharp")
        {
            var image = Image(assembly);
            int count = (int)Call("mono_image_get_table_rows", image, 2); // MONO_TABLE_TYPEDEF
            var ks = Batch(Enumerable.Range(0, count).Select(i => ("mono_class_get", new[] { image, 0x02000000L | (uint)(i + 1) }))).Where(k => k != 0).ToArray();
            var names = Batch(ks.Select(k => ("mono_class_get_name", new[] { k })));
            var nss = Batch(ks.Select(k => ("mono_class_get_namespace", new[] { k })));
            var parents = Batch(ks.Select(k => ("mono_class_get_parent", new[] { k })));
            var parentNames = Batch(parents.Select(k => ("mono_class_get_name", new[] { k })));
            var fields = Members(ks, "mono_class_get_fields");
            var methods = Members(ks, "mono_class_get_methods");
            var allF = fields.SelectMany(x => x).ToList();
            var fName = Batch(allF.Select(f => ("mono_field_get_name", new[] { f })));
            var fOff = Batch(allF.Select(f => ("mono_field_get_offset", new[] { f })));
            var fFlags = Batch(allF.Select(f => ("mono_field_get_flags", new[] { f })));
            var fType = Batch(allF.Select(f => ("mono_field_get_type", new[] { f })));
            var fTypeName = Batch(fType.Select(t => ("mono_type_get_name", new[] { t })));
            var allM = methods.SelectMany(x => x).ToList();
            var mName = Batch(allM.Select(m => ("mono_method_get_name", new[] { m })));
            var sig = Batch(allM.Select(m => ("mono_method_signature", new[] { m })));
            var mFlags = Batch(allM.Select(m => ("mono_method_get_flags", new[] { m, 0L })));
            var mArgs = Batch(sig.Select(s => ("mono_signature_get_param_count", new[] { s })));
            var mRet = Batch(Batch(sig.Select(s => ("mono_signature_get_return_type", new[] { s }))).Select(t => ("mono_type_get_name", new[] { t })));
            var prm = Members(sig, "mono_signature_get_params");
            var pNames = Batch(prm.SelectMany(x => x).Select(t => ("mono_type_get_name", new[] { t })));
            int pi = 0;
            var sb = new StringBuilder();
            int fi = 0, mi = 0;
            for (int i = 0; i < ks.Length; i++)
            {
                var ns = p.Str(nss[i]);
                sb.Append($"class {ns}{(ns == "" ? "" : ".")}{p.Str(names[i])} : {p.Str(parentNames[i])}\n");
                foreach (var f in fields[i])
                {
                    bool st = (fFlags[fi] & 0x10) != 0;
                    sb.Append($"  {(st ? "static " : "")}{p.Str(fTypeName[fi])} {p.Str(fName[fi])} @0x{fOff[fi]:X}\n");
                    fi++;
                }
                foreach (var m in methods[i])
                {
                    var ps = string.Join(", ", prm[mi].Select(_ => p.Str(pNames[pi++])));
                    sb.Append($"  {((mFlags[mi] & 0x10) != 0 ? "static " : "")}{p.Str(mRet[mi])} {p.Str(mName[mi])}({mArgs[mi] & 0xFFFF}: {ps})\n");
                    mi++;
                }
            }
            File.WriteAllText(path, sb.ToString());
            return ks.Length;
        }

        /// <summary>
        /// A per-frame method to run game code from, the first that's seen running: EventSystem.Update (Unity UI), NGUI's
        /// UICamera.Update, then Canvas.SendWillRenderCanvases. Update methods run even when nothing is drawn.
        /// </summary>
        public override MainThread NewMainThread()
        {
            var candidates = new[]
            {
                ("UnityEngine.EventSystems.EventSystem", "UnityEngine.UI", "Update"), ("UICamera", "Assembly-CSharp", "Update"),
                ("UICamera", "Assembly-CSharp-firstpass", "Update"), ("UnityEngine.Canvas", "UnityEngine.UIModule", "SendWillRenderCanvases"), ("UnityEngine.Canvas", "UnityEngine", "SendWillRenderCanvases"),
            };
            foreach (var (cls, asm, name) in candidates)
            {
                var k = Class(cls, asm);
                var code = k == 0 ? 0 : Method(k, name, 0);
                if (code == 0)
                    continue;
                MainThread mt;
                try
                {
                    mt = new MainThread(p, code);
                }
                catch (NotSupportedException e) { Log.Write($"{cls}.{name}: {e.Message}: {BitConverter.ToString(p.Read(code, 32))}"); continue; }
                for (int i = 0; i < 20 && mt.Frames == 0; i++)
                    System.Threading.Thread.Sleep(25);
                if (mt.Frames > 0)
                    return mt;
                Log.Write($"{cls}.{name} at {code:X} doesn't run every frame");
                mt.Remove();
            }
            throw new MissingMethodException("no per-frame method found to run game code from");
        }

        /// <summary>Runs mono calls in one game thread attached to the runtime for the batch. A call whose first argument is 0 gives 0.</summary>
        internal override long[] Batch(IEnumerable<(string fn, long[] args)> calls)
        {
            var all = calls.ToList();
            var o = new long[all.Count];
            var todo = Enumerable.Range(0, all.Count).Where(i => all[i].args.Length == 0 || all[i].args[0] != 0).ToList();
            for (int at = 0; at < todo.Count; at += 4000)
            {
                var part = todo.Skip(at).Take(4000).ToList();
                var list = new List<(long, long[])> { (Fn("mono_thread_attach"), new[] { domain }) };
                list.AddRange(part.Select(i => (Fn(all[i].fn), all[i].args)));
                list.Add((Fn("mono_thread_detach"), new[] { Proc.Result(0) }));
                var r = p.Calls(list);
                for (int j = 0; j < part.Count; j++)
                    o[part[j]] = r[j + 1];
            }
            return o;
        }

        internal override List<long>[] Members(long[] ks, string fn)
        {
            var o = ks.Select(_ => new List<long>()).ToArray();
            var iters = p.Alloc(ks.Length * 8 + 8);
            p.Write(iters, new byte[ks.Length * 8]);
            var live = Enumerable.Range(0, ks.Length).ToList();
            while (live.Count > 0)
            {
                int each = live.Count < 8 ? 64 : 1; // several steps per round trip: at its end the iterator keeps returning null
                var r = Batch(live.SelectMany(i => Enumerable.Repeat((fn, new[] { ks[i], iters + i * 8 }), each)));
                var next = new List<int>();
                for (int j = 0; j < live.Count; j++)
                {
                    o[live[j]].AddRange(Enumerable.Range(j * each, each).Select(n => r[n]).TakeWhile(m => m != 0));
                    if (r[j * each + each - 1] != 0)
                        next.Add(live[j]);
                }
                live = next;
            }
            p.Free(iters);
            return o;
        }
    }
}
