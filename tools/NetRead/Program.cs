using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using Microsoft.Diagnostics.Runtime;

// One question per line on the input. The answer is a line with the number of rows, then the rows, tabs between columns; "! words" when it failed.
//   classes              id, name, parent, file
//   fields ID            name, type, offset from the object's start, static, address, kind, enum id, owner
//   methods ID           id, name, code, flags (s static, a abstract, g generic), return type, return kind, then for each parameter name, type, kind
//   method ID            the same for one function, by its own id, with its class's id and name at the end
//   token ID             its number in its file, the name of that file
//   at ADDRESS           start, end, id, class.name
//   names                code, class.name of everything compiled so far
//   class ADDRESS        id of the object there
//   objects ID MAX       addresses
//   living ID ID...      id, how many objects, with those of classes built on it
//   members              id, names of its own fields, names of its own functions (between them: character 1), of every class
//   words ID             value, name of an enum
//   array ADDRESS        what it holds: id, size, how far the first is from the start, kind, name, enum id, whether they lie in it
static unsafe class NetRead
{
    static ClrRuntime rt; static int ptr; static readonly Dictionary<ulong, (MetadataReader md, byte[] raw)> meta = new(); static readonly Dictionary<ulong, ClrType> types = new(); static readonly Dictionary<ulong, ClrMethod> methods = new(); static readonly Dictionary<string, ClrType> byName = new(); static DateTime fresh;

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        using var dt = DataTarget.AttachToProcess(int.Parse(args[0]), suspend: false);
        var v = dt.ClrVersions.FirstOrDefault();
        if (v == null)
        {
            Console.WriteLine("! no .NET in this process");
            return 1;
        }
        try
        {
            rt = v.CreateRuntime();
        }
        catch (Exception e) { Console.WriteLine($"! the file that reads .NET {v.Version} isn't on this PC, and it couldn't be fetched from Microsoft ({e.Message.Replace('\r', ' ').Replace('\n', ' ')})"); return 1; }
        ptr = dt.DataReader.PointerSize;
        var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16);
        o.Write($"ok\t{v.Flavor}\t{v.Version}\n");
        o.Flush();
        string line;
        // records that change while they are read can lead in a circle: rather end than keep everybody waiting. PCEngine starts another one
        using var late = new System.Threading.Timer(_ => System.Diagnostics.Process.GetCurrentProcess().Kill());
        while ((line = Console.In.ReadLine()) != null)
        {
            late.Change(30000, -1);
            List<string> rows;
            try
            {
                rows = Answer(line.Split(' ')).ToList();
            }
            catch (Exception e) { o.Write("! " + e.GetType().Name + ": " + e.Message.Replace('\n', ' ').Replace('\r', ' ') + "\n"); o.Flush(); late.Change(-1, -1); continue; }
            o.Write(rows.Count + "\n");
            foreach (var r in rows)
            {
                o.Write(r.Replace('\n', ' ').Replace('\r', ' '));
                o.Write('\n');
            }
            o.Flush();
            late.Change(-1, -1);
        }
        return 0;
    }

    /// <summary>What was compiled or loaded since is only seen after forgetting what is known.</summary>
    static void Fresh()
    {
        if (DateTime.UtcNow - fresh >= TimeSpan.FromSeconds(1))
            Forget();
    }
    /// <summary>A class or function kept from before this would lead to records that are gone, which ends this program.</summary>
    static void Forget()
    {
        rt.FlushCachedData();
        types.Clear();
        methods.Clear();
        byName.Clear();
        fresh = DateTime.UtcNow;
    }
    static ulong N(string s) => ulong.Parse(s); static ClrType Type(ulong id)
    {
        if (types.TryGetValue(id, out var t))
            return t;
        return types[id] = rt.GetTypeByMethodTable(id) ?? throw new ArgumentException("no class " + id.ToString("X"));
    }
    /// <summary>A class and those it is built on. While a game loads, its records can lead in a circle.</summary>
    static IEnumerable<ClrType> Line(ClrType t)
    {
        for (int deep = 0; t != null && deep < 64; t = t.BaseType, deep++)
            yield return t;
    }
    static string Row(params object[] c) => string.Join("\t", c.Select(x => x?.ToString()?.Replace('\t', ' ')));
    static IEnumerable<ClrType> All()
    {
        foreach (var m in rt.EnumerateModules())
            foreach (var (mt, _) in m.EnumerateTypeDefToMethodTableMap())
            {
                ClrType t;
                try
                {
                    t = Type(mt);
                }
                catch (ArgumentException) { continue; }
                if (t.Name != null && t.Name != "<Module>")
                    yield return t;
            }
    }

    static IEnumerable<string> Answer(string[] a)
    {
        switch (a[0])
        {
            case "classes":
                Fresh();
                foreach (var t in All())
                    yield return Row(t.MethodTable, t.Name, t.BaseType?.Name, Path.GetFileNameWithoutExtension(t.Module.Name ?? ""));
                break;
            case "fields":
                {
                    var t = Type(N(a[1]));
                    foreach (var k in Line(t))
                        foreach (var f in k.Fields)
                            if (k.BaseType == null || !k.BaseType.Fields.Any(b => b.Name == f.Name && b.Offset == f.Offset))
                                yield return Row(f.Name, f.Type?.Name ?? f.ElementType.ToString(), ptr + f.Offset, 0, 0, Kind(f.ElementType), f.Type?.IsEnum == true ? f.Type.MethodTable : 0, f.ContainingType?.Name ?? k.Name);
                    foreach (var k in Line(t))
                        if (!k.IsEnum) /* a list's names have no place, and asking for one ends this program */
                            foreach (var f in k.StaticFields)
                            {
                                ulong at = 0;
                                try
                                {
                                    var d = rt.AppDomains.FirstOrDefault(x => f.IsInitialized(x));
                                    if (d != null)
                                        at = f.GetAddress(d);
                                }
                                catch (Exception) { }
                                yield return Row(f.Name, f.Type?.Name ?? f.ElementType.ToString(), f.Offset, 1, at, Kind(f.ElementType), f.Type?.IsEnum == true ? f.Type.MethodTable : 0, k.Name);
                            }
                    break;
                }
            case "methods":
                Fresh();
                foreach (var r in Methods(N(a[1])))
                    yield return r;
                break;
            case "method":
                {
                    Fresh();
                    if (rt.GetMethodByHandle(N(a[1])) is not { } old || Code(old) == 0)
                    {
                        fresh = default;
                        Fresh();
                    } /* it may have run a moment ago */
                    if (cold.TryGetValue(N(a[1]), out var c) && rt.GetMethodByHandle(N(a[1])) == null)
                    {
                        yield return Cold(N(a[1])) + "\t" + c.t.MethodTable + "\t" + c.t.Name;
                        break;
                    }
                    var m = Of(N(a[1]));
                    yield return Method(m) + "\t" + m.Type.MethodTable + "\t" + m.Type.Name;
                    break;
                }
            case "token":
                {
                    ulong id = N(a[1]);
                    if (!cold.ContainsKey(id) || rt.GetMethodByHandle(id) != null)
                    {
                        var m = Of(id);
                        yield return Row(m.MetadataToken, File(m.Type.Module));
                    }
                    else
                        yield return Row(cold[id].token, File(cold[id].t.Module));
                    break;
                }
            case "at":
                {
                    var m = rt.GetMethodByInstructionPointer(N(a[1]));
                    if (m == null)
                    {
                        Fresh();
                        m = rt.GetMethodByInstructionPointer(N(a[1]));
                    }
                    if (m == null)
                        yield break;
                    methods[m.MethodDesc] = m;
                    var (s, e) = Part(m, N(a[1]));
                    yield return Row(s, e, m.MethodDesc, Name(m));
                    break;
                }
            case "names":
                Fresh();
                foreach (var t in All())
                    foreach (var m in t.Methods)
                        if (Code(m) is var c && c != 0 && m.Type.MethodTable == t.MethodTable)
                            yield return Row(c, Name(m));
                break;
            case "class":
                {
                    var t = rt.Heap.GetObjectType(N(a[1]));
                    if (t != null && !t.IsFree)
                    {
                        types[t.MethodTable] = t;
                        yield return t.MethodTable.ToString();
                    }
                    break;
                }
            case "objects":
                {
                    int max = int.Parse(a[2]);
                    ulong id = N(a[1]);
                    Forget();
                    var kin = new Dictionary<ulong, bool>();
                    bool Kin(ClrType t)
                    {
                        if (t == null)
                            return false;
                        if (!kin.TryGetValue(t.MethodTable, out var yes))
                        {
                            try
                            {
                                yes = t.MethodTable == id || Kin(t.BaseType);
                            }
                            catch (Exception e) when (e is not OutOfMemoryException) { yes = false; /* a type the reader can't follow isn't the game's */ }
                            kin[t.MethodTable] = yes;
                        }
                        return yes;
                    }
                    foreach (var o in rt.Heap.EnumerateObjects())
                        if (Kin(o.Type))
                        {
                            yield return o.Address.ToString();
                            if (--max <= 0)
                                break;
                        }
                    break;
                }
            case "living":
                {
                    var wanted = a.Skip(1).Select(N).ToHashSet();
                    Forget();
                    var count = new Dictionary<ulong, (ClrType t, int n)>();
                    foreach (var o in rt.Heap.EnumerateObjects())
                        if (o.Type is { } t)
                        {
                            count.TryGetValue(t.MethodTable, out var c);
                            count[t.MethodTable] = (t, c.n + 1);
                        }
                    var sum = wanted.ToDictionary(x => x, x => 0);
                    foreach (var (t, n) in count.Values)
                        try
                        {
                            int deep = 0;
                            for (var k = t; k != null && deep++ < 32; k = k.BaseType)
                                if (wanted.Contains(k.MethodTable))
                                    sum[k.MethodTable] += n;
                        }
                        catch (Exception e) when (e is not OutOfMemoryException) { /* a type the reader can't follow isn't the game's */ }
                    foreach (var x in sum)
                        yield return Row(x.Key, x.Value);
                    break;
                }
            case "members":
                foreach (var m in rt.EnumerateModules())
                {
                    if (Meta(m) is not { } md)
                        continue;
                    int rows = md.GetTableRowCount(TableIndex.TypeDef);
                    foreach (var (mt, token) in m.EnumerateTypeDefToMethodTableMap())
                    {
                        int row = (int)token & 0xFFFFFF;
                        if (row == 0 || row > rows)
                            continue;
                        var d = md.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(row));
                        string All<H>(IEnumerable<H> l, Func<H, string> n) => string.Join("\x01", l.Select(n));
                        yield return Row(mt, All(d.GetFields(), f => md.GetString(md.GetFieldDefinition(f).Name)), All(d.GetMethods(), f => md.GetString(md.GetMethodDefinition(f).Name)));
                    }
                }
                break;
            case "array":
                {
                    ulong at = N(a[1]);
                    var t = rt.Heap.GetObjectType(at);
                    if (t == null || !t.IsArray || t.ComponentType is not { } c || t.Name.EndsWith(",]"))
                        break;
                    types[c.MethodTable] = c;
                    yield return Row(c.MethodTable, t.ComponentSize, (long)(t.GetArrayElementAddress(at, 0) - at), Kind(c.ElementType), c.Name, c.IsEnum ? c.MethodTable : 0, c.IsValueType ? 1 : 0);
                    break;
                }
            case "words":
                {
                    var t = Type(N(a[1]));
                    if (t.IsEnum)
                        foreach (var (n, v) in t.AsEnum().EnumerateValues())
                            yield return Row(Convert.ToInt64(v is ulong u ? unchecked((long)u) : v), n);
                    break;
                }
            default:
                throw new ArgumentException("unknown question");
        }
    }

    static string File(ClrModule m)
    {
        var n = Meta(m) is { IsAssembly: true } md ? md.GetString(md.GetAssemblyDefinition().Name) : null;
        return n ?? Path.GetFileNameWithoutExtension(m.Name ?? "");
    }
    static ClrMethod Of(ulong id)
    {
        if (methods.TryGetValue(id, out var m))
            return m;
        return methods[id] = rt.GetMethodByHandle(id) ?? throw new ArgumentException("no function " + id.ToString("X"));
    }
    /// <summary>Every function that was listed. .NET 5 and later has some it hasn't run yet, and some it is compiling anew: ClrMD leaves them out, though the runtime has a record for each. Its question for that isn't public in ClrMD, whose version is fixed in the project file.</summary>
    static readonly Dictionary<ulong, (ClrType t, int token)> cold = new(); static MethodInfo find;
    static ulong Record(ClrModule m, int token)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object In(object o, string f) => o?.GetType().GetField(f, any)?.GetValue(o);
        var help = In(m, "_helpers");
        object sos = In(help, "_sos"), target = In(help, "_target");
        if (sos == null || target == null)
            return 0;
        find ??= sos.GetType().GetMethod("GetMethodDescFromToken", any);
        var place = find?.ReturnType;
        var made = place?.GetMethod("FromTargetAddress", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, new[] { m.Address, target });
        if (made == null)
            return 0;
        return place.GetMethod("ToAddress", any)?.Invoke(find.Invoke(sos, new[] { made, token }), new[] { target }) is ulong id ? id : 0;
    }
    static IEnumerable<string> Methods(ulong id)
    {
        var t = Type(id);
        var seen = new HashSet<int>();
        foreach (var m in t.Methods)
            if (rt.GetMethodByHandle(m.MethodDesc) is { } real && real.Type.MethodTable == id)
            {
                seen.Add(real.MetadataToken);
                cold[real.MethodDesc] = (t, real.MetadataToken); // while .NET compiles a function anew, it can't be asked about by its record for a moment
                yield return Method(real);
            } // the list has what a class takes over from its parents too
        if (Meta(t.Module) is not { } md || (t.MetadataToken & 0xFFFFFF) is var row && (row == 0 || row > md.GetTableRowCount(TableIndex.TypeDef)))
            yield break;
        foreach (var h in md.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(row)).GetMethods())
            if (MetadataTokens.GetToken(h) is var token && !seen.Contains(token) && Record(t.Module, token) is var at && at != 0)
            {
                cold[at] = (t, token);
                yield return Cold(at);
            }
    }
    static string Cold(ulong id)
    {
        var (t, token) = cold[id];
        return Method(id, Meta(t.Module).GetString(Meta(t.Module).GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(token & 0xFFFFFF)).Name), 0, t.Module, token);
    }
    static ulong Code(ClrMethod m) => m.NativeCode == ulong.MaxValue || m.CompilationType == MethodCompilationType.None /* only a stub that would compile it */ ? 0 : m.NativeCode;
    static (ulong, ulong) Part(ClrMethod m, ulong at)
    {
        var h = m.HotColdInfo;
        if (h.ColdStart != 0 && at >= h.ColdStart && at < h.ColdStart + h.ColdSize)
            return (h.ColdStart, h.ColdStart + h.ColdSize);
        return (h.HotStart, h.HotStart + h.HotSize);
    }
    static string Name(ClrMethod m)
    {
        var n = m.Type.Name ?? "?";
        int g = n.IndexOf('<');
        if (g > 0 && !n.StartsWith("<"))
            n = n.Substring(0, g);
        return n.Substring(n.LastIndexOfAny(new[] { '.', '+' }) + 1) + "." + m.Name;
    }
    static string Kind(ClrElementType e) => e switch { ClrElementType.Boolean or ClrElementType.Int8 or ClrElementType.UInt8 => "1", ClrElementType.Char or ClrElementType.Int16 or ClrElementType.UInt16 => "2", ClrElementType.Int32 or ClrElementType.UInt32 => "4", ClrElementType.Int64 or ClrElementType.UInt64 => "8", ClrElementType.Float => "f", ClrElementType.Double => "d", ClrElementType.NativeInt or ClrElementType.NativeUInt or ClrElementType.Pointer or ClrElementType.FunctionPointer => "p", ClrElementType.Struct => "s", _ => "o" };

    // names of parameters and what a function gives back are only in the file's own tables, which are in the game's memory
    static MetadataReader Meta(ClrModule m)
    {
        if (meta.TryGetValue(m.Address, out var have))
            return have.md;
        MetadataReader md = null;
        byte[] raw = null;
        if (m.MetadataAddress != 0 && m.MetadataLength is > 0 and < 1 << 28)
        {
            raw = GCAlloc((int)m.MetadataLength, out var at);
            if (rt.DataTarget.DataReader.Read(m.MetadataAddress, raw) == raw.Length)
                try
                {
                    md = new MetadataReader((byte*)at, raw.Length);
                }
                catch (BadImageFormatException) { }
        }
        meta[m.Address] = (md, raw);
        return md;
    }
    static byte[] GCAlloc(int n, out IntPtr at)
    {
        var b = new byte[n];
        at = System.Runtime.InteropServices.GCHandle.Alloc(b, System.Runtime.InteropServices.GCHandleType.Pinned).AddrOfPinnedObject();
        return b;
    }

    static string Method(ClrMethod m)
    {
        methods[m.MethodDesc] = m;
        return Method(m.MethodDesc, m.Name, Code(m), m.Type.Module, m.MetadataToken);
    }
    static string Method(ulong id, string name, ulong code, ClrModule module, int token)
    {
        var o = new List<object> { id, name, code };
        var md = Meta(module);
        if (md == null || (token & 0xFFFFFF) is var row && (row == 0 || row > md.GetTableRowCount(TableIndex.MethodDef)) /* .NET's own for arrays: no file describes them */)
        {
            o.Add("?");
            o.Add("?");
            o.Add("o");
            return Row(o.ToArray());
        }
        MethodDefinition d;
        try
        {
            d = md.GetMethodDefinition((MethodDefinitionHandle)MetadataTokens.Handle(token));
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidCastException or ArgumentException) { o.Add("?"); o.Add("?"); o.Add("o"); return Row(o.ToArray()); }
        var flags = ((d.Attributes & MethodAttributes.Static) != 0 ? "s" : "") + ((d.Attributes & MethodAttributes.Abstract) != 0 ? "a" : ""); // ClrMD's own reading of these crashes on .NET Framework
        var owner = md.GetTypeDefinition(d.GetDeclaringType());
        if (d.GetGenericParameters().Count > 0 || owner.GetGenericParameters().Count > 0)
            flags += "g";
        o.Add(flags);
        var s = d.DecodeSignature(new Words(), null);
        o.Add(s.ReturnType.name);
        o.Add(s.ReturnType.kind);
        var names = d.GetParameters().Select(h => md.GetParameter(h)).Where(p => p.SequenceNumber > 0).ToDictionary(p => p.SequenceNumber, p => md.GetString(p.Name));
        int i = 1;
        foreach (var p in s.ParameterTypes)
        {
            o.Add(names.TryGetValue(i, out var n) && n != "" ? n : "a" + i);
            o.Add(p.name);
            o.Add(p.kind);
            i++;
        }
        return Row(o.ToArray());
    }

    /// <summary>Types in a signature, as words and as what goes into a register.</summary>
    sealed class Words : ISignatureTypeProvider<(string name, string kind), object>
    {
        static readonly Dictionary<string, (string, bool)> known = new(); static string Full(MetadataReader r, StringHandle ns, StringHandle n) => ns.IsNil ? r.GetString(n) : r.GetString(ns) + "." + r.GetString(n);
        public (string name, string kind) GetPrimitiveType(PrimitiveTypeCode t) => t switch { PrimitiveTypeCode.Void => ("System.Void", "v"), PrimitiveTypeCode.Boolean => ("System.Boolean", "1"), PrimitiveTypeCode.SByte => ("System.SByte", "1"), PrimitiveTypeCode.Byte => ("System.Byte", "1"), PrimitiveTypeCode.Char => ("System.Char", "2"), PrimitiveTypeCode.Int16 => ("System.Int16", "2"), PrimitiveTypeCode.UInt16 => ("System.UInt16", "2"), PrimitiveTypeCode.Int32 => ("System.Int32", "4"), PrimitiveTypeCode.UInt32 => ("System.UInt32", "4"), PrimitiveTypeCode.Int64 => ("System.Int64", "8"), PrimitiveTypeCode.UInt64 => ("System.UInt64", "8"), PrimitiveTypeCode.Single => ("System.Single", "f"), PrimitiveTypeCode.Double => ("System.Double", "d"), PrimitiveTypeCode.IntPtr or PrimitiveTypeCode.UIntPtr => ("System.IntPtr", "p"), PrimitiveTypeCode.String => ("System.String", "o"), _ => ("System.Object", "o") };
        static string Value(byte raw) => raw == 0x11 ? "s" : "o";
        public (string name, string kind) GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte raw)
        {
            var d = r.GetTypeDefinition(h);
            var n = Full(r, d.Namespace, d.Name);
            if (!d.GetDeclaringType().IsNil)
                n = GetTypeFromDefinition(r, d.GetDeclaringType(), 0x12).Item1 + "+" + n;
            if (raw != 0x11)
                return (n, "o"); // an enum is as large as the number in it
            if (Based(r, d.BaseType) == "System.Enum")
                foreach (var fh in d.GetFields())
                {
                    var f = r.GetFieldDefinition(fh);
                    if ((f.Attributes & FieldAttributes.Static) == 0)
                        return (n, f.DecodeSignature(this, null).kind);
                }
            return (n, "s");
        }
        static string Based(MetadataReader r, EntityHandle h) => h.IsNil ? null : h.Kind == HandleKind.TypeReference ? r.GetTypeReference((TypeReferenceHandle)h) is var t ? Full(r, t.Namespace, t.Name) : null : h.Kind == HandleKind.TypeDefinition ? r.GetTypeDefinition((TypeDefinitionHandle)h) is var d ? Full(r, d.Namespace, d.Name) : null : null;
        public (string name, string kind) GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte raw)
        {
            var t = r.GetTypeReference(h);
            return (Full(r, t.Namespace, t.Name), Value(raw));
        }
        public (string name, string kind) GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte raw) => r.GetTypeSpecification(h).DecodeSignature(this, c);
        public (string name, string kind) GetSZArrayType((string name, string kind) e) => (e.name + "[]", "o"); public (string name, string kind) GetArrayType((string name, string kind) e, ArrayShape s) => (e.name + "[" + new string(',', s.Rank - 1) + "]", "o"); public (string name, string kind) GetByReferenceType((string name, string kind) e) => (e.name + "&", "p"); public (string name, string kind) GetPointerType((string name, string kind) e) => (e.name + "*", "p"); public (string name, string kind) GetPinnedType((string name, string kind) e) => e; public (string name, string kind) GetModifiedType((string name, string kind) m, (string name, string kind) e, bool req) => e;
        public (string name, string kind) GetGenericInstantiation((string name, string kind) g, ImmutableArray<(string name, string kind)> a) => (g.name + "<" + string.Join(", ", a.Select(x => x.name)) + ">", g.kind); public (string name, string kind) GetGenericMethodParameter(object c, int i) => ("T" + i, "s"); public (string name, string kind) GetGenericTypeParameter(object c, int i) => ("T" + i, "s"); public (string name, string kind) GetFunctionPointerType(MethodSignature<(string name, string kind)> s) => ("function", "p");
    }
}
