using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// Unreal's functions. The engine lists each with its values, but only points at a small "thunk" that unpacks a call; the function the
    /// programmers wrote is what the thunk calls on the object it was given. Functions made in Blueprints have no machine code at all.
    /// </summary>
    public sealed partial class Unreal
    {
        int thunkOff, flagsOff; readonly Dictionary<long, int> common = new();
        public bool IsFunction(long o) => NameOf(ClassOf(o))?.EndsWith("Function") == true;
        /// <summary>The functions a class adds itself.</summary>
        public IEnumerable<long> Functions(long cls)
        {
            int n = 0;
            for (long f = p.ReadPtr(cls + ChildrenOff); f != 0 && n++ < 20000; f = p.ReadPtr(f + UFieldNext))
                if (IsFunction(f))
                    yield return f;
        }
        /// <summary>A function's values and what it gives back, with the flags that say which is which.</summary>
        public List<(long f, long flags, int off, int size, string type)> Values(long fn) => Fields(fn).Select(f => (f, p.ReadPtr(f + PropBase + 8), p.I32(f + PropOffsetOff), p.I32(f + PropBase + 4), FieldType(f))).Where(x => (x.Item2 & 0x80) != 0).ToList();

        /// <summary>Where a function's record keeps its flags and its thunk: that differs between versions, but the flags lie next to the number of values, which can be counted.</summary>
        void MeasureFunctions()
        {
            if (thunkOff != 0)
                return;
            var some = AllClasses().SelectMany(c => Functions(c)).Take(400).ToList();
            if (some.Count == 0)
                return;
            int thunk = Enumerable.Range(0, 24).Select(i => 0x80 + i * 8).MaxBy(o => some.Count(f => p.TryRead(f + o, 8, out var b) && p.IsCode(BitConverter.ToInt64(b, 0))));
            int Fits(int o) => some.Count(f => p.U8(f + o + 4) is var n && n > 0 && n == Values(f).Count);
            flagsOff = Enumerable.Range(4, 14).Select(i => thunk - i * 4).MaxBy(Fits);
            if (Fits(flagsOff) == 0)
                flagsOff = thunk - 0x28;
            thunkOff = thunk;
        }
        public uint FlagsOf(long fn)
        {
            MeasureFunctions();
            return thunkOff == 0 ? 0 : (uint)p.I32(fn + flagsOff);
        }
        public bool IsNative(long fn) => (FlagsOf(fn) & 0x400) != 0; public bool IsStatic(long fn) => (FlagsOf(fn) & 0x2000) != 0;
        public long ThunkOf(long fn)
        {
            MeasureFunctions();
            long t = thunkOff == 0 ? 0 : p.ReadPtr(fn + thunkOff);
            return p.IsCode(t) ? t : 0;
        }

        /// <summary>Everything a thunk calls, and whether the object it was given goes along as the first value.</summary>
        List<(long to, bool self, int adjust)> CallsOf(long thunk, long cls)
        {
            var o = new List<(long, bool, int)>();
            var self = new HashSet<Register> { Register.RCX };
            var tables = new HashSet<Register>();
            int first = 0;
            bool has = true;
            long far = thunk;
            foreach (var i in Code.Decode(p, thunk, 400, 0x800))
            {
                if (i.IsInvalid)
                    break;
                bool jump = i.FlowControl is FlowControl.UnconditionalBranch or FlowControl.IndirectBranch;
                long goal = i.IsJccShortOrNear || i.IsJmpShortOrNear || i.IsCallNear ? (long)i.NearBranchTarget : 0;
                if (i.IsCallNear || i.IsJmpNear && (goal < thunk || goal > (long)i.IP + 0x800 || goal > far && p.TryRead((long)i.NextIP, 1, out var pad) && pad[0] == 0xCC))
                    o.Add((goal, has, first)); // void thunks jump to their function as the last thing they do
                else if (i.Mnemonic is Mnemonic.Call or Mnemonic.Jmp && i.Op0Kind == OpKind.Memory && i.MemoryIndex == Register.None && tables.Contains(i.MemoryBase))
                {
                    long vt = Default(cls) is var d && d != 0 ? p.ReadPtr(d) : 0, to = vt == 0 ? 0 : p.ReadPtr(vt + (long)i.MemoryDisplacement64);
                    if (p.IsCode(to))
                        o.Add((to, has, first));
                }
                else if (goal > far)
                    far = goal;
                if (i.FlowControl is FlowControl.Call or FlowControl.IndirectCall)
                {
                    foreach (var r in new[] { Register.RAX, Register.RCX, Register.RDX, Register.R8, Register.R9, Register.R10, Register.R11 })
                    {
                        self.Remove(r);
                        tables.Remove(r);
                    }
                    has = false;
                    first = 0;
                }
                else if (i.OpCount > 0 && i.Op0Kind == OpKind.Register && i.Op0Register.GetFullRegister() is var into && i.Mnemonic is not (Mnemonic.Cmp or Mnemonic.Test or Mnemonic.Push))
                {
                    bool from = i.Mnemonic == Mnemonic.Mov && i.Op1Kind == OpKind.Register && self.Contains(i.Op1Register), part = i.Mnemonic == Mnemonic.Lea && i.MemoryIndex == Register.None && self.Contains(i.MemoryBase), table = i.Mnemonic == Mnemonic.Mov && i.Op1Kind == OpKind.Memory && i.MemoryDisplacement64 == 0 && i.MemoryIndex == Register.None && self.Contains(i.MemoryBase);
                    self.Remove(into);
                    tables.Remove(into);
                    if (from)
                        self.Add(into);
                    if (table)
                        tables.Add(into);
                    if (into == Register.RCX)
                    {
                        has = from || part;
                        first = part ? (int)i.MemoryDisplacement64 : 0;
                    }
                }
                if ((i.FlowControl == FlowControl.Return || jump) && (long)i.NextIP > far)
                    break;
            }
            return o;
        }

        /// <summary>The function behind a thunk. When the compiler put it into the thunk itself there is only that: wrapper is true then.</summary>
        public (long code, int adjust, bool wrapper) CodeOf(long fn, long cls)
        {
            long t = ThunkOf(fn);
            if (t == 0 || !IsNative(fn))
                return (0, 0, false);
            if (common.Count == 0)
                Count();
            var calls = CallsOf(t, cls);
            bool fixed_ = IsStatic(fn);
            var hit = fixed_ ? calls.LastOrDefault(c => common.GetValueOrDefault(c.to) < 12) : calls.LastOrDefault(c => c.self && common.GetValueOrDefault(c.to) < 12);
            return hit.to != 0 && p.IsCode(hit.to) ? (hit.to, hit.adjust, false) : (t, 0, true);
        }
        /// <summary>What many thunks call is a part of the engine that unpacks or frees values, never the function itself.</summary>
        void Count()
        {
            common[0] = 0;
            int n = 0;
            foreach (var c in AllClasses())
            {
                foreach (var f in Functions(c))
                    if (ThunkOf(f) is var t && t != 0 && IsNative(f))
                    {
                        foreach (var to in CallsOf(t, c).Select(x => x.to).Distinct())
                            common[to] = common.GetValueOrDefault(to) + 1;
                        n++;
                    }
                if (n > 3000)
                    break;
            }
        }
        public long Scratch => parms;
    }

    public sealed partial class UnrealView
    {
        readonly Dictionary<long, GameMethod> starts = new(); Dictionary<long, string> names; readonly Dictionary<long, List<GameMethod>> methods = new();

        (string type, Kind kind) TypeOf(long f, string type)
        {
            string Of() => U.NameOf(p.ReadPtr(f + U.PropInnerOff)) ?? "?";
            return type switch
            {
                "IntProperty" => ("System.Int32", Kind.Int32),
                "UInt32Property" => ("uint", Kind.Int32),
                "FloatProperty" => ("System.Single", Kind.Float),
                "DoubleProperty" => ("System.Double", Kind.Double),
                "BoolProperty" => ("System.Boolean", Kind.Byte),
                "Int64Property" or "UInt64Property" => ("System.Int64", Kind.Int64),
                "Int16Property" or "UInt16Property" => ("short", Kind.Int16),
                "ByteProperty" or "Int8Property" or "EnumProperty" => (EnumOf(f, type) is var en and > 0 ? U.NameOf(en) : "System.Byte", Kind.Byte),
                "ObjectProperty" or "ObjectPtrProperty" => (Of(), Kind.Pointer),
                "ClassProperty" => ("Class", Kind.Pointer),
                "StructProperty" => (Of(), Kind.Auto),
                "StrProperty" => ("System.String", Kind.Auto),
                _ => (type.Replace("Property", ""), Kind.Auto)
            };
        }
        GameMethod Read(long fn, long cls)
        {
            var m = new GameMethod { Id = fn, Name = U.NameOf(fn), Owner = U.NameOf(cls), Static = U.IsStatic(fn), Written = !U.IsNative(fn), Returns = "System.Void", Raw = new() };
            if (!m.Static)
                m.Raw.Add(("this", m.Owner, null, 8, false));
            var vs = U.Values(fn);
            var back = vs.FirstOrDefault(v => (v.flags & 0x400) != 0);
            if (back.f != 0)
            {
                (m.Returns, m.Gives) = TypeOf(back.f, back.type);
                if (m.Gives == Kind.Auto)
                    m.Raw.Add(("answer", m.Returns, GameMethod.Short(m.Returns) + "*", 8, false));
            } // structures come back in a place the caller made, right after the object
            foreach (var v in vs.Where(v => (v.flags & 0x400) == 0))
            {
                var name = U.FieldName(v.f);
                var (type, kind) = TypeOf(v.f, v.type);
                m.Takes.Add((name, type, kind));
                bool at = (v.flags & 0x8000100) != 0 || kind == Kind.Auto && (v.size is not (1 or 2 or 4 or 8) || v.type is "StrProperty" or "TextProperty" or "ArrayProperty" or "MapProperty" or "SetProperty");
                m.Raw.Add((name, kind == Kind.Pointer && !at || at && v.type == "StructProperty" ? type : null, GameMethod.Short(type) + (at || kind == Kind.Pointer ? "*" : ""), at ? 8 : v.size, !at && kind is Kind.Float or Kind.Double));
            }
            var gives = vs.Where(v => (v.flags & 0x400) == 0).Select(v => (v.flags & 0x8000102) == 0x100).ToArray();
            if (gives.Contains(true))
                m.Fills = gives;
            return m;
        }
        public List<GameMethod> Methods(long id)
        {
            lock (gate)
            {
                if (methods.TryGetValue(id, out var have))
                    return have;
                var o = new List<GameMethod>();
                var seen = new HashSet<string>();
                int deep = 0;
                for (long c = id; c != 0 && deep < 24; c = U.SuperOf(c), deep++)
                {
                    if (U.NameOf(U.ClassOf(c))?.EndsWith("Struct") == true || deep > 0 && U.NameOf(c) == "Object")
                        break;
                    foreach (var fn in U.Functions(c))
                        if (U.NameOf(fn) is { } n && seen.Add(n))
                            o.Add(Read(fn, c));
                }
                return methods[id] = o;
            }
        }
        public long Compile(GameMethod m)
        {
            lock (gate)
            {
                if (m.Code != 0)
                    return m.Code;
                var (code, _, wrapper) = U.CodeOf(m.Id, U.OuterOf(m.Id));
                m.Wrapper = wrapper;
                return m.Code = code;
            }
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOfAny(new[] { ':', '.' });
            if (cut <= 0)
                return null;
            var cls = full[..cut].TrimEnd(':');
            var c = Classes().FirstOrDefault(x => x.Name.Equals(cls, StringComparison.OrdinalIgnoreCase));
            return c == null ? null : Methods(c.Id).FirstOrDefault(m => m.Name.Equals(full[(cut + 1)..], StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Every function by its address. Equal functions of different classes are kept only once by the compiler, so an address can stand for several.</summary>
        public Dictionary<long, string> CodeNames()
        {
            lock (gate)
            {
                if (names != null)
                    return names;
                var all = new Dictionary<long, List<(long fn, long cls, bool wrapper)>>();
                foreach (var c in Classes())
                    try
                    {
                        foreach (var fn in U.Functions(c.Id))
                            if (U.CodeOf(fn, c.Id) is var (code, _, wrapper) && code != 0)
                            {
                                if (!all.TryGetValue(code, out var l))
                                    all[code] = l = new();
                                l.Add((fn, c.Id, wrapper));
                                if (!wrapper && U.ThunkOf(fn) is var thunk && thunk != 0)
                                {
                                    if (!all.TryGetValue(thunk, out l))
                                        all[thunk] = l = new();
                                    l.Add((fn, c.Id, true));
                                }
                            }
                    }
                    catch (BadAddress) { }
                var o = new Dictionary<long, string>(all.Count);
                foreach (var (code, l) in all)
                {
                    var (fn, cls, wrapper) = l[0];
                    var n = U.NameOf(cls) + "." + (wrapper ? "exec" : "") + U.NameOf(fn);
                    o[code] = l.Count == 1 ? n : $"Shared{l.Count}_{n}";
                    if (l.Count == 1)
                    {
                        var m = Read(fn, cls);
                        m.Code = code;
                        if (wrapper)
                        {
                            m.Wrapper = true;
                            m.Raw = new() { ("this", m.Owner, null, 8, false), ("stack", null, "FFrame*", 8, false), ("result", null, GameMethod.Short(m.Returns) + "*", 8, false) };
                            m.Returns = "System.Void";
                            m.Gives = Kind.Auto;
                        }
                        starts[code] = m;
                    }
                }
                return names = o;
            }
        }
        public GameMethod MethodAt(long start)
        {
            lock (gate)
            {
                if (names == null)
                    CodeNames();
                return starts.GetValueOrDefault(start);
            }
        }
        public string OwnerOf(long start) => MethodAt(start) is { Static: false } m ? m.Owner : null;
        public long Virtual(long id, int number)
        {
            lock (gate)
            {
                long d = U.Default(id);
                if (d == 0)
                    return 0;
                long f = p.ReadPtr(p.ReadPtr(d) + number * 8L);
                return p.IsCode(f) ? f : 0;
            }
        }

        // ---- calling ----

        /// <summary>The numbers a structure is made of, in order.</summary>
        List<(string name, int off, Kind kind)> Leaves(long st, int at = 0, string prefix = "", int deep = 0)
        {
            var o = new List<(string, int, Kind)>();
            for (long s = st; s != 0; s = U.SuperOf(s))
                foreach (var f in U.Fields(s))
                {
                    var t = U.FieldType(f);
                    int off = at + p.I32(f + U.PropOffsetOff);
                    var n = prefix + U.FieldName(f);
                    if (t == "StructProperty" && deep < 3)
                        o.AddRange(Leaves(p.ReadPtr(f + U.PropInnerOff), off, n + ".", deep + 1));
                    else
                        o.Add((n, off, TypeOf(f, t).kind));
                }
            return o;
        }
        long texts;
        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            if (!m.Static && self == 0)
                throw new NotSupportedException("This function works on an object: choose one first.");
            lock (gate)
            {
                if (given.Count == m.Asks && given.Count < m.Takes.Count)
                {
                    var g = new Queue<string>(given);
                    given = m.Takes.Select((_, i) => m.Out(i) ? null : g.Dequeue()).ToList();
                }
                if (given.Count != m.Takes.Count)
                    throw new NotSupportedException(m.Wants);
                long owner = U.OuterOf(m.Id);
                if (m.Static)
                    self = U.Default(owner);
                if (self == 0 || !U.IsObject(self))
                    throw new NotSupportedException("That isn't one of the game's objects.");
                if (!U.IsA(U.ClassOf(self), owner))
                    throw new NotSupportedException($"That object is a {U.NameOf(U.ClassOf(self))}, and this function belongs to {m.Owner}.");
                var vs = U.Values(m.Id);
                var ins = vs.Where(v => (v.flags & 0x400) == 0).ToList();
                var args = new object[ins.Count];
                for (int i = 0; i < args.Length; i++)
                {
                    if (given[i] == null)
                        continue;
                    var (name, type, kind) = m.Takes[i];
                    if (name.TrimStart('_') is "WorldContext" or "WorldContextObject" && given[i].Trim() is "null" or "0" or "")
                    {
                        args[i] = U.World();
                        continue;
                    }
                    var t = given[i].Trim();
                    var v = ins[i];
                    string bad = $"\"{t}\" doesn't fit {name}, which is a {GameMethod.Short(type)}.";
                    if (v.type == "BoolProperty")
                        args[i] = Values.Yes(t) ?? throw new NotSupportedException(bad);
                    else if (kind == Kind.Pointer)
                    {
                        if (t is "null" or "0" or "")
                            args[i] = 0L;
                        else if (long.TryParse(t.StartsWith("0x") ? t[2..] : t, NumberStyles.HexNumber, null, out var a) && U.IsObject(a))
                            args[i] = a;
                        else
                            throw new NotSupportedException($"{name} is an object: give the address of one, or null.");
                    }
                    else if (v.type == "StrProperty")
                    {
                        if (t.Length > 1 && t[0] == '"' && t[^1] == '"')
                            t = t[1..^1];
                        if (t.Length > 250)
                            throw new NotSupportedException("At most 250 letters.");
                        if (texts == 0)
                            texts = p.Alloc(0x2000);
                        long at = texts + i % 16 * 0x200;
                        p.Write(at, System.Text.Encoding.Unicode.GetBytes(t + "\0"));
                        args[i] = BitConverter.GetBytes(at).Concat(BitConverter.GetBytes(t.Length + 1)).Concat(BitConverter.GetBytes(t.Length + 1)).ToArray();
                    }
                    else if (v.type == "NameProperty")
                    {
                        int n = t is "" or "None" ? 0 : U.NameIndex(t);
                        if (n < 0)
                            throw new NotSupportedException($"The game has no name \"{t}\".");
                        args[i] = BitConverter.GetBytes((long)n);
                    }
                    else if (v.type == "StructProperty")
                    {
                        var l = Leaves(p.ReadPtr(v.f + U.PropInnerOff));
                        var parts = t.Split(',', StringSplitOptions.TrimEntries);
                        if (parts.All(x => x.Contains('=')))
                        { // some of it by name, the rest empty
                            var part = new byte[v.size];
                            foreach (var x in parts)
                            {
                                var (n, to) = (x[..x.IndexOf('=')].Trim(), x[(x.IndexOf('=') + 1)..].Trim());
                                var leaf = l.FirstOrDefault(y => y.kind != Kind.Auto && y.name.Equals(n, StringComparison.OrdinalIgnoreCase));
                                if (leaf.name == null)
                                    throw new NotSupportedException($"{type} has no number {n}. It has {string.Join(", ", l.Where(y => y.kind != Kind.Auto).Select(y => y.name).Take(60))}.");
                                (PCEngine.Values.Parse(leaf.kind, to, 8) ?? throw new NotSupportedException(bad)).CopyTo(part, leaf.off);
                            }
                            args[i] = part;
                            continue;
                        }
                        if (parts.Length != l.Count || l.Any(x => x.kind == Kind.Auto))
                            throw new NotSupportedException(l.Any(x => x.kind == Kind.Auto) ? $"{name} is a {type}, which holds more than numbers. Give those that matter by name, like {l.FirstOrDefault(x => x.kind != Kind.Auto).name ?? "Name"}=1; the rest stays empty." : $"{name} is a {type}: type {string.Join(", ", l.Select(x => x.name))} with commas between them.");
                        var b = new byte[v.size];
                        for (int k = 0; k < l.Count; k++)
                            (PCEngine.Values.Parse(l[k].kind, parts[k], 8) ?? throw new NotSupportedException(bad)).CopyTo(b, l[k].off);
                        args[i] = b;
                    }
                    else if (kind == Kind.Auto)
                        throw new NotSupportedException($"{name} is a {GameMethod.Short(type)}, which PCEngine can't make yet.");
                    else
                    {
                        long en = EnumOf(v.f, v.type);
                        args[i] = PCEngine.Values.Parse(kind, en > 0 && Valued(en, t) is { } chosen ? chosen.ToString() : t, 8) ?? throw new NotSupportedException(bad + (en > 0 ? " It is one of: " + string.Join(", ", ListOf(en).Values.Take(150)) + "." : ""));
                    }
                }
                var o = U.Send(self, m.Id, args);
                var back = vs.FirstOrDefault(v => (v.flags & 0x400) != 0);
                var says = back.f == 0 ? "Done." : Shown(back, o);
                foreach (var v in ins.Where(v => (v.flags & 0x100) != 0 && (v.flags & 2) == 0))
                    says = (says == "Done." ? "" : says + ", ") + $"{U.FieldName(v.f)} = {Shown(v, o)}";
                return says; // values it fills in for the caller
            }
        }
        string Shown((long f, long flags, int off, int size, string type) v, byte[] o)
        {
            var b = o.AsSpan(v.off, v.size).ToArray();
            var (_, kind) = TypeOf(v.f, v.type);
            if (v.type == "BoolProperty")
                return b[0] != 0 ? "true" : "false";
            if (kind == Kind.Pointer)
                return BitConverter.ToInt64(b, 0) is var a && a == 0 ? "null" : a.ToString("X");
            if (v.type == "StrProperty")
                return BitConverter.ToInt32(b, 8) <= 0 ? "\"\"" : "\"" + System.Text.Encoding.Unicode.GetString(p.Read(BitConverter.ToInt64(b, 0), Math.Min(4096, BitConverter.ToInt32(b, 8) - 1) * 2)) + "\"";
            if (v.type == "NameProperty")
                return U.Name(BitConverter.ToInt32(b, 0)) ?? "?";
            if (v.type == "StructProperty")
                return string.Join(", ", Leaves(p.ReadPtr(v.f + U.PropInnerOff)).Select(l => l.name + " " + (l.kind == Kind.Auto ? "?" : PCEngine.Values.Show(l.kind, b.AsSpan(l.off, PCEngine.Values.Size(l.kind, 8)).ToArray()))));
            if (EnumOf(v.f, v.type) is var en and > 0 && ListOf(en).TryGetValue(b[0], out var word))
                return word;
            return kind == Kind.Auto ? BitConverter.ToString(b).Replace('-', ' ') : PCEngine.Values.Show(kind, b);
        }
    }
}
