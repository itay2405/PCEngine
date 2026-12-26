using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// CD Projekt's REDengine 4 (Cyberpunk 2077 since version 2.0): reads the engine's own directory of types, so classes, fields and functions have the names their makers used, those of the game's scripts too.
    /// The game ships a list that says where everything the engine is made of ended up in this build, each by the hash of its name. Layouts and hashes from RED4ext.SDK (MIT, Octavian Dima and others).
    /// </summary>
    public sealed partial class RedView : IEngine
    {
        const uint TypesHash = 0x4A610F64, NamesHash = 0x68DF07DC, EngineHash = 0x97F209D6, FunctionsHash = 0x5A7D28A9, GlobalsHash = 0x39532858, ScriptedHash = 0xE1F920D6, NativeHash = 0xE1321AEB, StackHash = 0x349A0EE1, FrameHash = 3592689218;
        const long NameList = 1, Tweaks = 2, Functions = 0x1C0000000000; /* a class's id is where the engine describes it; with this on it, only what its scripts added, which is kept apart from the object */ const long Vars = 1; const int Holder = 0x38;
        enum Sort
        {
            Name, Plain, Class, Array, Simple, Enum, Static, Row, Pointer, Handle, Weak, Loaded, Path, Bits, Curve, Ref, Fixed
        }
        sealed class Ty
        {
            public long At, Of; public string Name, Shown; public Sort Sort; public int Size, Count;
        }
        readonly Proc p; readonly object gate = new(); readonly Dictionary<uint, long> places; readonly long pool, types; readonly Module exe; readonly ConcurrentDictionary<ulong, string> names = new(); long[] buckets; readonly ConcurrentDictionary<long, Ty> made = new(); readonly ConcurrentDictionary<long, ClassInfo> known = new();
        Dictionary<long, ulong> listed; readonly Dictionary<string, long> byName = new(); readonly Dictionary<ulong, ulong> alias = new(); List<ClassInfo> all; Dictionary<long, long> parents; readonly ConcurrentDictionary<long, long> vtables = new(), holders = new();
        public string Title => "REDengine"; public string About => $"REDengine 4, {all?.Count ?? 0:N0} classes";

        /// <summary>Null when this isn't a game of that engine.</summary>
        public static RedView For(Proc p)
        {
            if (!p.Is64 || p.File_ != null || p.Main is not { } m)
                return null;
            string list;
            try
            {
                var exe = p.PathOf(m);
                list = Directory.EnumerateFiles(Path.GetDirectoryName(exe), "*_addresses.json").FirstOrDefault(f => Path.GetFileName(f).Equals(Path.GetFileNameWithoutExtension(exe) + "_addresses.json", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
            if (list == null)
                return m.Name.Equals("Cyberpunk2077.exe", StringComparison.OrdinalIgnoreCase) ? throw new NotSupportedException("PCEngine reads Cyberpunk 2077 since version 2.0, which brings a list of where things are. This one has none.") : null;
            var at = Places(p, m, list, new[] { TypesHash, NamesHash, EngineHash, FunctionsHash, GlobalsHash, ScriptedHash, NativeHash, StackHash, FrameHash, DataHash });
            return at.ContainsKey(TypesHash) && at.ContainsKey(NamesHash) ? new RedView(p, m, at) : null;
        }

        /// <summary>The list has a million entries like {"hash": "N", …, "offset": "section:place"}; only a few are wanted, so it is gone through as bytes.</summary>
        static Dictionary<uint, long> Places(Proc p, Module m, string file, uint[] wanted)
        {
            var b = File.ReadAllBytes(file);
            var head = p.Read(m.Base, 0x1000);
            int pe = BitConverter.ToInt32(head, 0x3C), first = pe + 24 + BitConverter.ToUInt16(head, pe + 20), many = BitConverter.ToUInt16(head, pe + 6);
            var o = new Dictionary<uint, long>();
            ReadOnlySpan<byte> key = "\"hash\""u8, place = "\"offset\""u8;
            for (int i = 0; ;)
            {
                int n = b.AsSpan(i).IndexOf(key);
                if (n < 0)
                    return o;
                i += n + key.Length;
                while (i < b.Length && b[i] is (byte)' ' or (byte)':' or (byte)'"')
                    i++;
                ulong h = 0;
                while (i < b.Length && b[i] is >= (byte)'0' and <= (byte)'9')
                    h = h * 10 + (ulong)(b[i++] - '0');
                if (h > uint.MaxValue || Array.IndexOf(wanted, (uint)h) < 0)
                    continue;
                n = b.AsSpan(i).IndexOf(place);
                if (n < 0)
                    return o;
                i += n + place.Length;
                while (i < b.Length && b[i] is (byte)' ' or (byte)':' or (byte)'"')
                    i++;
                int e = b.AsSpan(i).IndexOf((byte)'"');
                var x = e < 0 ? Array.Empty<string>() : Encoding.ASCII.GetString(b, i, e).Split(':'); // the section, then how far into it, both in hex
                if (x.Length == 2 && int.TryParse(x[0], NumberStyles.HexNumber, null, out int s) && s >= 1 && s <= many && first + s * 40 <= head.Length && uint.TryParse(x[1], NumberStyles.HexNumber, null, out uint off))
                    o.TryAdd((uint)h, m.Base + BitConverter.ToUInt32(head, first + (s - 1) * 40 + 12) + off);
            }
        }

        RedView(Proc p, Module exe, Dictionary<uint, long> places)
        {
            this.p = p;
            this.exe = exe;
            this.places = places;
            types = Given(places[TypesHash], 0) is var t and not 0 ? t : throw Different();
            foreach (var i in Insns(places[NamesHash], 0x40))
                if (i.FlowControl == Iced.Intel.FlowControl.Call && Given((long)i.NearBranchTarget, 1) is var q and not 0)
                {
                    pool = q;
                    break;
                }
            if (pool == 0 || Num(pool + 0x10) != 0x80000)
                throw Different();
            for (int i = 0; i < 100 && Num(types + 0x18) == 0; i++)
                System.Threading.Thread.Sleep(100);
            Walk();
            if (listed.Count < 20)
                throw Different();
        }
        static NotSupportedException Different() => new("this version of REDengine is laid out differently.");
        IEnumerable<Iced.Intel.Instruction> Insns(long at, int n)
        {
            var b = new byte[n];
            n = p.ReadSome(at, b, n);
            var d = Iced.Intel.Decoder.Create(64, new Iced.Intel.ByteArrayCodeReader(b, 0, n));
            d.IP = (ulong)at;
            while (d.IP < (ulong)(at + n))
            {
                d.Decode(out var i);
                if (i.IsInvalid)
                    yield break;
                yield return i;
            }
        }
        /// <summary>What a function answers that always hands out the same thing: the last address it puts in rax before it returns.</summary>
        long Given(long fn, int deep)
        {
            long last = 0, far = 0;
            foreach (var i in Insns(fn, 0x800))
            {
                if (i.FlowControl == Iced.Intel.FlowControl.UnconditionalBranch)
                {
                    if (last == 0 && far == 0)
                        return deep > 3 ? 0 : Given((long)i.NearBranchTarget, deep + 1);
                    far = Math.Max(far, (long)i.NearBranchTarget < fn + 0x800 ? (long)i.NearBranchTarget : 0);
                }
                if (i.Mnemonic == Iced.Intel.Mnemonic.Lea && i.Op0Register == Iced.Intel.Register.RAX && i.IsIPRelativeMemoryOperand)
                    last = (long)i.IPRelativeMemoryAddress;
                if (i.FlowControl == Iced.Intel.FlowControl.ConditionalBranch)
                    far = Math.Max(far, (long)i.NearBranchTarget);
                if (i.FlowControl == Iced.Intel.FlowControl.Return && far < (long)i.NextIP)
                    break;
            }
            return last;
        }

        // ---- memory ----

        byte[] Get(long at, int n) => LuaMemory.Get(p, at, n, out var b) ? b : throw new BadAddress(at); static long Q(byte[] b, int at) => BitConverter.ToInt64(b, at); static int I(byte[] b, int at) => BitConverter.ToInt32(b, at); int Num(long at) => I(Get(at, 4), 0); long Ptr(long at) => Q(Get(at, 8), 0);
        /// <summary>The engine's lists of things by key: +0 where each chain begins, +8 how many, +C how many chains, +10 the entries {next, hash, key, value}, +1C the size of one.</summary>
        List<(long key, long at)> Map(long at)
        {
            var b = Get(at, 0x30);
            int n = I(b, 8), chains = I(b, 0xC), room = I(b, 0x18), size = I(b, 0x1C);
            var o = new List<(long, long)>();
            if (n == 0)
                return o;
            if (n < 0 || chains is < 1 or > 1 << 24 || room < n || room > 1 << 24 || size is < 16 or > 256)
                throw Different();
            var begins = p.Read(Q(b, 0), chains * 4);
            long list = Q(b, 0x10);
            var e = p.Read(list, room * size);
            for (int c = 0; c < chains; c++)
                for (int i = I(begins, c * 4), left = room; i != -1 && left-- > 0; i = I(e, i * size))
                {
                    if (i < 0 || i >= room)
                        throw Different();
                    o.Add((Q(e, i * size + 8), list + (long)i * size + 16));
                }
            return o;
        }
        long[] List(long at)
        {
            var b = Get(at, 16);
            int n = I(b, 12);
            if (n == 0)
                return Array.Empty<long>();
            if (n < 0 || n > 1 << 20)
                throw Different();
            var l = p.Read(Q(b, 0), n * 8);
            var o = new long[n];
            Buffer.BlockCopy(l, 0, o, 0, n * 8);
            return o;
        }

        // ---- names ----

        /// <summary>Names are kept once and told apart by a hash of their letters (FNV-1a).</summary>
        public static ulong Hash(string s)
        {
            ulong h = 0xCBF29CE484222325;
            if (s is null or "" or "None")
                return 0;
            foreach (byte c in Encoding.UTF8.GetBytes(s))
                h = (h ^ c) * 0x100000001B3;
            return h;
        }
        string Name(ulong h)
        {
            if (h == 0)
                return "None";
            if (names.TryGetValue(h, out var s))
                return s;
            try
            {
                for (int turn = 0; turn < 2; turn++)
                {
                    if (buckets == null || turn == 1)
                    {
                        var b = p.Read(pool + 0x18, 0x400000);
                        var l = new long[0x80000];
                        Buffer.BlockCopy(b, 0, l, 0, b.Length);
                        if (turn == 1 && l[h & 0x7FFFF] == buckets[h & 0x7FFFF])
                            return null;
                        buckets = l;
                    }
                    for (long n = buckets[h & 0x7FFFF], deep = 0; n > 0x10000 && deep < 1000; deep++)
                    {
                        var b = Get(n, 0x14);
                        if ((ulong)Q(b, 0) == h)
                            return names[h] = Encoding.UTF8.GetString(Get(n + 0x14, b[0x10])).TrimEnd('\0');
                        n = Q(b, 8);
                    }
                }
            }
            catch (BadAddress) { }
            return null;
        }
        string Named(ulong h) => Name(h) ?? "#" + h.ToString("X");
        /// <summary>Entries of the game's data ("Items.money") are only known by a checksum of their name and its length.</summary>
        public static long Tweak(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "None")
                return 0;
            var m = System.Text.RegularExpressions.Regex.Match(s, "^<TDBID:([0-9A-Fa-f]{8}):([0-9A-Fa-f]{2})>$");
            if (m.Success)
                return (long)(uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber) | ulong.Parse(m.Groups[2].Value, NumberStyles.HexNumber) << 32);
            return Tweak_(s);
        }
        readonly ConcurrentDictionary<long, string> tweaks = new(); string TweakName(long v)
        {
            v &= 0xFFFFFFFFFF;
            if (v != 0)
                Tell();
            return v == 0 ? "None" : tweaks.TryGetValue(v, out var s) ? s : $"<TDBID:{(uint)v:X8}:{v >> 32:X2}>";
        }

        // ---- types ----

        void Walk()
        {
            lock (gate)
                LuaMemory.Together(() =>
            {
                var l = new Dictionary<long, ulong>();
                foreach (var (k, at) in Map(types + 0x10))
                    if (Ptr(at) is var t and > 0x10000)
                        l[t] = (ulong)k;
                alias.Clear();
                foreach (var (k, at) in Map(types + 0x150))
                    alias.TryAdd((ulong)Ptr(at), (ulong)k);
                listed = l;
                made.Clear();
                known.Clear();
                byName.Clear();
                var o = new List<ClassInfo>();
                parents = new();
                foreach (var (t, _) in l.Where(x => Kind_(x.Key) == Sort.Class).ToList())
                {
                    var b = Get(t, 0x78);
                    parents[t] = Q(b, 0x10);
                }
                foreach (var t in parents.Keys)
                {
                    int f = Num(t + 0x70);
                    var y = Type(t);
                    byName.TryAdd(y.Shown, t);
                    byName.TryAdd(y.Name, t);
                    o.Add(new ClassInfo { Id = t, Name = y.Shown, Parent = parents[t] != 0 ? Type(parents[t]).Shown : null, Module = (f & 4) != 0 ? "scripts" : y.Name.StartsWith("gamedata") && y.Name.EndsWith("_Record") ? "data" : alias.ContainsKey(l[t]) || Num(t + 0x54) + Num(t + 0x64) > 0 ? "game" : "engine", Record = !Is(t, "ISerializable") });
                }
                o.Add(new()
                {
                    Id = Functions,
                    Name = "Functions",
                    Module = "scripts"
                });
                all = o.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            });
        }
        /// <summary>What sort of type it is: a function of the type that only answers a number.</summary>
        readonly ConcurrentDictionary<long, (Sort sort, int size)> sorts = new(); (Sort sort, int size) Told(long t) => sorts.GetOrAdd(Ptr(t), v => { int Fixed(long f) { for (int n = 0; n < 4; n++) { var b = Get(f, 8); if (b[0] == 0xE9) { f += 5 + I(b, 1); continue; } if (b[0] == 0xB0) return b[1]; if (b[0] == 0xB8) return I(b, 1); if (b[0] is 0x30 or 0x31 or 0x32 or 0x33 && b[1] == 0xC0) return 0; break; } return -1; } int s = Fixed(Ptr(v + 0x20)); return ((Sort)(s is >= 0 and <= 16 ? s : (int)Sort.Simple), Fixed(Ptr(v + 0x10))); });
        Sort Kind_(long t) => Told(t).sort; bool Is(long t, string root)
        {
            for (int n = 0; t != 0 && n < 64; n++)
            {
                if (listed.GetValueOrDefault(t) is var h && h != 0 && Named(h) == root)
                    return true;
                t = parents.GetValueOrDefault(t);
            }
            return false;
        }
        Ty Type(long t) => made.GetOrAdd(t, _ =>
        {
            var (sort, size) = Told(t);
            var y = new Ty { At = t, Name = listed.TryGetValue(t, out var h) ? Named(h) : sort == Sort.Class ? Named((ulong)Ptr(t + 0x18)) : "?", Sort = sort, Size = size };
            y.Shown = alias.TryGetValue(h, out var a) ? Named(a) : y.Name;
            if (sort is Sort.Array or Sort.Static or Sort.Row or Sort.Fixed or Sort.Pointer or Sort.Handle or Sort.Weak or Sort.Ref)
            {
                y.Of = Ptr(t + 0x10);
                var inner = Type(y.Of);
                y.Shown = sort switch
                {
                    Sort.Array or Sort.Static => inner.Shown + "[]",
                    Sort.Ref => inner.Shown,
                    Sort.Row or Sort.Fixed => inner.Shown + "[]",
                    _ => inner.Shown
                };
                if (sort is Sort.Row or Sort.Fixed or Sort.Static)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(y.Name, @"^(?:static:|\[)(\d+)");
                    y.Count = m.Success ? int.Parse(m.Groups[1].Value) : 0;
                    y.Size = y.Count * inner.Size + (sort == Sort.Static ? 4 : 0);
                }
            }
            else if (sort == Sort.Class)
                y.Size = Num(t + 0x68);
            else if (sort is Sort.Enum or Sort.Bits)
                y.Size = Get(t + 0x20, 1)[0];
            else if (sort == Sort.Plain)
                y.Shown = Sharp(y.Name);
            else if (y.Name == "String")
                y.Shown = "System.String";
            else if (sort is Sort.Loaded or Sort.Path)
                y.Shown = y.Name[(y.Name.IndexOf(':') + 1)..] + " file";
            return y;
        });
        static string Sharp(string n) => "System." + n switch { "Bool" => "Boolean", "Float" => "Single", "Int8" => "SByte", "Uint8" => "Byte", "Uint16" => "UInt16", "Uint32" => "UInt32", "Uint64" => "UInt64", _ => n };
        static Kind Holds(Ty t) => t.Sort switch
        {
            Sort.Name => Kind.Int64,
            Sort.Handle or Sort.Weak or Sort.Pointer => Kind.Pointer,
            Sort.Plain => t.Name switch { "Float" => Kind.Float, "Double" => Kind.Double, _ => Whole(t.Size) },
            Sort.Enum or Sort.Bits => Whole(t.Size),
            Sort.Class or Sort.Array or Sort.Static or Sort.Row or Sort.Fixed or Sort.Ref => Kind.Auto,
            _ => t.Size == 8 ? Kind.Int64 : Kind.Bytes
        };
        static Kind Whole(int size) => size switch { 1 => Kind.Byte, 2 => Kind.Int16, 4 => Kind.Int32, _ => Kind.Int64 };
        static long Listing(Ty t) => t.Sort switch { Sort.Name => NameList, Sort.Enum or Sort.Bits => t.At, _ => t.Name is "TweakDBID" ? Tweaks : t.Name is "gamedataLocKeyWrapper" ? NameList : 0 };
        Field Make(string name, Ty t, int offset, string owner)
        {
            var k = Holds(t);
            return new Field { Name = name, Type = t.Shown, Kind = k, Offset = offset, Owner = owner, Length = k == Kind.Bytes || t.Sort is Sort.Array or Sort.Static or Sort.Row or Sort.Fixed ? t.Size : 0, Names = Listing(t), Target = k == Kind.Pointer ? t.Shown : null, Prop = t.Sort is Sort.Array or Sort.Static or Sort.Row or Sort.Fixed || k == Kind.Bytes ? t.At : 0 };
        }

        // ---- classes ----

        /// <summary>What only the engine itself uses is left aside: classes no script and no function can reach.</summary>
        public bool Foreign(string module) => module is "engine" or "data"; public List<ClassInfo> Classes()
        {
            lock (gate)
                return all;
        }
        public void Forget()
        {
            Walk();
        }
        static long Bare(long id) => id & ~(Vars | Entry); ClassInfo Class(long id)
        {
            lock (gate)
                return id == Functions ? all.First(c => c.Id == id) : parents.ContainsKey(Bare(id)) ? new ClassInfo { Id = id, Name = Type(Bare(id)).Shown + ((id & Vars) != 0 ? " (scripts)" : "") } : null;
        }
        public string NameAt(long at) => ClassAt(at) is var c and not 0 ? Class(c)?.Name : null;
        public ClassInfo Get(long id) => known.TryGetValue(id, out var have) ? have : Class(id) is not { } c ? null : known[id] = Fill(c);
        public void Load(IEnumerable<long> ids) => LuaMemory.Together(() => { foreach (var id in ids) Get(id); });
        ClassInfo Fill(ClassInfo c)
        {
            c.Fields = new();
            c.Skip = new();
            if (c.Id == Functions)
            {
                c.Module = "scripts";
                return c;
            }
            long t = Bare(c.Id);
            bool vars = (c.Id & Vars) != 0, thing = Is(t, "ISerializable"), script = Is(t, "IScriptable");
            if (!vars && all.FirstOrDefault(x => x.Id == t) is { } said)
            {
                c.Parent = said.Parent;
                c.Module = said.Module;
                c.Record = said.Record;
            }
            if (IsEntry(t))
            {
                bool card = (c.Id & Entry) != 0;
                c.Fields = Lines(t, c.Name, card);
                foreach (var f in c.Fields)
                    if (card && f.Kind != Kind.Auto && (f.Length > 0 ? f.Length : Values.Size(f.Kind, 8)) is var z && (z & 7) != 0)
                        c.Skip.Add((f.Offset + z, 8 - (z & 7)));
                return c;
            }
            for (long k = t, n = 0; k != 0 && n < 64; k = parents.GetValueOrDefault(k), n++)
            {
                var owner = Type(k).Shown;
                foreach (long x in List(k + 0x28))
                {
                    var b = Get(x, 0x30);
                    var y = Type(Q(b, 0));
                    bool apart = (Q(b, 0x28) & 1 << 21) != 0;
                    if (vars && !apart)
                        continue;
                    var f = Make(Named((ulong)Q(b, 8)), y, I(b, 0x20), owner);
                    if (apart && !vars)
                        f.Via = Holder;
                    c.Fields.Add(f);
                    if (y.Sort is Sort.Handle or Sort.Weak && f.Via == 0)
                        c.Skip.Add((f.Offset + 8, 8)); // who else uses it
                }
            }
            if (!vars && thing)
            {
                c.Skip.Add((8, script ? 0x30 : 0x28));
                if (script && Num(t + 0x6C) == 0)
                    c.Skip.Add((Holder, 8));
                else if (script)
                    c.Fields.Add(new Field { Name = "scripts", Type = c.Name + " (scripts)", Kind = Kind.Pointer, Offset = Holder, Owner = "IScriptable", Target = c.Name + " (scripts)" });
            }
            c.Fields = c.Fields.OrderBy(f => f.Via != 0).ThenBy(f => f.Offset).ToList();
            return c;
        }

        // ---- objects ----

        /// <summary>Which class a table of functions belongs to: its first one always answers that.</summary>
        long Table(long v) => v < exe.Base || v >= exe.Base + exe.Size || (v & 7) != 0 ? 0 : vtables.GetOrAdd(v, _ => { try { long f = Ptr(v); for (int n = 0; n < 3; n++) { if (f < exe.Base || f >= exe.Base + exe.Size) return 0; var b = Get(f, 8); if (b[0] == 0xE9) { f += 5 + I(b, 1); continue; } if (b[0] != 0x48 || b[1] != 0x8B || b[2] != 5 || b[7] != 0xC3) return 0; long t = Ptr(f + 7 + I(b, 3)); return parents.ContainsKey(t) ? t : 0; } } catch (BadAddress) { } return 0; });
        public long ClassAt(long obj)
        {
            if ((obj & 7) != 0 || obj < 0x10000)
                return 0;
            if (laid.TryGetValue(obj, out var card))
                return card.Cls | Entry;
            if (holders.TryGetValue(obj, out long owner))
            {
                if (LuaMemory.Get(p, owner + Holder, 8, out var h) && Q(h, 0) == obj && Real(owner) is var c and not 0)
                    return c | Vars;
                holders.TryRemove(obj, out _);
            }
            long k = Real(obj);
            if (k != 0 && LuaMemory.Get(p, obj + Holder, 8, out var v) && Q(v, 0) is var vars and > 0x10000 && Num(k + 0x6C) > 0)
                holders[vars] = obj;
            return k;
        }
        long Real(long obj)
        {
            if (!LuaMemory.Get(p, obj, 8, out var b) || Table(Q(b, 0)) is not (var t and not 0))
                return 0;
            if (!Script(t))
                return t;
            return LuaMemory.Get(p, obj + 0x30, 8, out var d) && Q(d, 0) is var own && own != 0 ? parents.ContainsKey(own) ? own : 0 : t;
        }
        readonly ConcurrentDictionary<long, bool> scripts = new(); bool Script(long t) => scripts.GetOrAdd(t, _ => Is(t, "IScriptable"));
        HashSet<long> Below(IEnumerable<long> ids)
        {
            var want = ids.ToHashSet();
            lock (gate)
            {
                var o = new HashSet<long>();
                var no = new HashSet<long>();
                foreach (long t in parents.Keys)
                {
                    var way = new List<long>();
                    long k = t;
                    while (k != 0 && !want.Contains(k) && !o.Contains(k) && !no.Contains(k))
                    {
                        way.Add(k);
                        k = parents.GetValueOrDefault(k);
                    }
                    var to = k != 0 && !no.Contains(k) ? o : no;
                    if (want.Contains(k))
                        o.Add(k);
                    foreach (long w in way)
                        to.Add(w);
                }
                return o;
            }
        }
        /// <summary>Objects know themselves (+8) and, when scripts use them, their class (+30). The others are found by their table of functions.</summary>
        List<(long at, long cls)> Find(HashSet<long> cls, int max)
        {
            Tables();
            var all = vtables.Where(x => cls.Contains(x.Value)).Select(x => x.Key).Concat(cls.Where(Script)).ToHashSet();
            long At(long at, long v) => cls.Contains(v) ? at - 0x30 : at;
            return Engines.Holding(p, all, max, false, a => p.TryRead(a, 8, out var v) && At(a, Q(v, 0)) is var o && p.TryRead(o, 0x38, out var b) && Q(b, 8) == o && (o != a ? Table(Q(b, 0)) != 0 : !Script(vtables[Q(v, 0)]) || Q(b, 0x30) == 0)).Select(x => At(x.at, x.value) is var o && o != x.at ? (o, x.value) : (o, vtables[x.value])).ToList();
        }
        bool tabled; void Tables()
        {
            lock (gate)
            {
                if (tabled)
                    return;
                var img = p.Image(exe);
                var b = exe.Base;
                int pe = I(img, 0x3C), first = pe + 24 + BitConverter.ToUInt16(img, pe + 20);
                for (int s = 0; s < BitConverter.ToUInt16(img, pe + 6); s++)
                {
                    int h = first + s * 40, from = I(img, h + 12), n = I(img, h + 8);
                    if ((uint)I(img, h + 36) >> 29 != 2)
                        continue; /* only what can be read and not written or run */
                    for (int i = from + 7 & ~7; i + 8 <= Math.Min(img.Length, from + n); i += 8)
                    {
                        long f = Q(img, i) - b;
                        if (f > 0 && f + 8 < img.Length && img[f] == 0x48 && img[f + 1] == 0x8B && img[f + 2] == 5 && img[f + 7] == 0xC3)
                            Table(b + i);
                    }
                }
                tabled = true;
            }
        }
        /// <summary>There is one of each of the game's systems, and the game itself says where: no need to look everywhere.</summary>
        List<long> Alone(long id) => (id & Vars) != 0 || !Type(id).Shown.EndsWith("System") && !Type(id).Shown.EndsWith("Facility") ? null : Roots().Where(x => ClassAt(x.at) is var k && Is(Bare(k), Type(id).Name)).Select(x => x.at).ToList();
        public List<long> Instances(long id, int max) => id == Functions ? new() : parents.ContainsKey(Bare(id)) && IsEntry(Bare(id)) ? EntriesOf(Below(new[] { Bare(id) }), max).Select(Home).ToList() : Alone(id) is { Count: > 0 } one ? one : (id & Vars) != 0 ? Find(Below(new[] { id & ~Vars }), max).Select(x => { ClassAt(x.at); return Ptr(x.at + Holder); }).Where(x => x != 0).ToList() : Find(Below(new[] { id }), max).Select(x => x.at).ToList();
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids)
        {
            var o = ids.Distinct().ToDictionary(x => x, _ => 0);
            var mine = ids.Select(x => x & ~Vars).Where(parents.ContainsKey).ToHashSet();
            foreach (var g in Find(Below(mine), int.MaxValue).GroupBy(x => x.cls))
                for (long k = g.Key; k != 0; k = parents.GetValueOrDefault(k))
                {
                    if (o.ContainsKey(k))
                        o[k] += g.Count();
                    if (o.ContainsKey(k | Vars))
                        o[k | Vars] += g.Count();
                }
            return o;
        }
        long Game
        {
            get
            {
                try
                {
                    return places.TryGetValue(EngineHash, out long e) && Ptr(e) is var g and not 0 && Ptr(g + 0x348) is var f and not 0 ? Ptr(f + 0x10) : 0;
                }
                catch (BadAddress) { return 0; }
            }
        }
        /// <summary>The systems the game is made of: who fights whom, who owns what, the time of day, the police. Each is there once.</summary>
        public List<(string name, long at)> Roots()
        {
            long g = Game;
            if (g == 0)
                return new();
            return Map(g + 8).Select(x => Ptr(x.at)).Where(a => a != 0 && ClassAt(a) != 0).Distinct().Select(a => (NameAt(a), a)).OrderBy(x => Array.IndexOf(first, x.Item1) is >= 0 and var i ? i : first.Length).ThenBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static readonly string[] first = { "PlayerSystem", "TransactionSystem", "StatsSystem", "StatPoolsSystem", "GodModeSystem", "TimeSystem", "TeleportationFacility", "VehicleSystem", "QuestsSystem", "CameraSystem", "StatusEffectSystem", "JournalManager" }; // what a cheat needs most

        // ---- values ----

        readonly ConcurrentDictionary<long, Dictionary<long, string>> words = new(); Dictionary<long, string> Words(long id) => words.GetOrAdd(id, _ =>
        {
            var o = new Dictionary<long, string>();
            var y = Type(id);
            if (y.Sort == Sort.Enum)
            {
                var n = List(id + 0x28);
                var v = List(id + 0x38);
                for (int i = 0; i < Math.Min(n.Length, v.Length); i++)
                    o.TryAdd(Cut(v[i], y.Size), Named((ulong)n[i]));
            }
            else
            {
                long valid = Ptr(id + 0x28);
                var b = Get(id + 0x30, 64 * 8);
                for (int i = 0; i < 64; i++)
                    if ((valid >> i & 1) != 0)
                        o[1L << i] = Named((ulong)Q(b, i * 8));
            }
            return o;
        });
        static long Cut(long v, int size) => size >= 8 ? v : v & (1L << size * 8) - 1; bool Lists(long id) => listed.ContainsKey(id) && Kind_(id) is Sort.Enum or Sort.Bits;
        public string Word(long id, long value, int size)
        {
            if (id == NameList)
                return Name((ulong)value);
            if (id == Tweaks)
                return TweakName(value);
            if (!Lists(id))
                return null;
            var w = Words(id);
            value = Cut(value, size);
            if (w.TryGetValue(value, out var s) || Kind_(id) == Sort.Enum)
                return s;
            if (value == 0)
                return "none";
            var on = w.Where(x => (value & x.Key) != 0).ToList();
            return on.Aggregate(0L, (a, x) => a | x.Key) == value ? string.Join(" | ", on.Select(x => x.Value)) : null;
        }
        public Dictionary<long, string> Listed(long id) => Lists(id) ? Words(id) : null;
        /// <summary>The names a value can have, by the name of its type.</summary>
        public Dictionary<long, string> Choices(string name)
        {
            long id;
            lock (gate)
                id = listed.FirstOrDefault(x => x.Value == Hash(name)).Key;
            return id != 0 && Lists(id) ? Words(id) : null;
        }
        public long? Valued(long id, string word)
        {
            word = word.Trim().Trim('"');
            if (id == NameList)
                return long.TryParse(word, out _) ? null : word.StartsWith('#') && ulong.TryParse(word[1..], NumberStyles.HexNumber, null, out var h) ? (long)h : (long)Hash(word);
            if (id == Tweaks)
                try
                {
                    return IdOf(word);
                }
                catch (Exception e) when (e is ArgumentException or TimeoutException or InvalidOperationException or NotSupportedException) { return null; }
            if (!Lists(id))
                return null;
            var w = Words(id);
            long sum = 0;
            foreach (var one in word.Split('|', StringSplitOptions.TrimEntries))
            {
                if (w.Where(x => x.Value.Equals(one, StringComparison.OrdinalIgnoreCase)).Select(x => (long?)x.Key).FirstOrDefault() is not { } v)
                    return null;
                sum |= v;
            }
            return sum;
        }
        /// <summary>A whole number in the code that is the hash of a name.</summary>
        public (string name, string text)? Handle(long v) => (ulong)v > uint.MaxValue && v >> 47 != 0 && Name((ulong)v) is { } s ? (null, s) : null;
        /// <summary>A text: short ones are kept right here, longer ones elsewhere. The top two bits of its length say which.</summary>
        string Text(long at)
        {
            var b = Get(at, 0x20);
            int n = I(b, 0x14) & 0x3FFFFFFF;
            if (n == 0)
                return "";
            if ((uint)I(b, 0x14) >> 30 == 0)
                return n > 0x14 ? null : Encoding.UTF8.GetString(b, 0, n).TrimEnd('\0');
            return p.TryRead(Q(b, 0), Math.Min(n, 4096), out var t) ? Encoding.UTF8.GetString(t).TrimEnd('\0') : null;
        }
        public string Said(long at, Field f)
        {
            if (f == null || f.Prop == 0 || f.Kind != Kind.Bytes)
                return null;
            try
            {
                return Tell(Type(f.Prop), at, 0);
            }
            catch (BadAddress) { return null; }
        }
        string Tell(Ty t, long at, int deep)
        {
            if (t.Name == "String")
                return Text(at) is { } s ? "\"" + s + "\"" : null;
            if (t.Name == "LocalizationString")
                return Text(at + 8) is { } l ? "\"" + l + "\"" : null;
            if (t.Name == "Variant")
            {
                long y = Ptr(at) & ~7L;
                if (y == 0)
                    return "nothing";
                var v = Type(y);
                return $"{Tell(v, (Ptr(at) & 1) != 0 ? at + 8 : Ptr(at + 8), deep + 1)} ({GameMethod.Short(v.Shown)})";
            }
            switch (t.Sort)
            {
                case Sort.Handle:
                case Sort.Weak:
                case Sort.Pointer:
                    long to = Ptr(at);
                    return to == 0 ? "null" : to.ToString("X");
                case Sort.Ref:
                    return Ptr(at + 0x18) is var r && r == 0 ? "null" : Tell(Type(t.Of), r, deep);
                case Sort.Class:
                    if (deep > 3)
                        return "\u2026";
                    var parts = Get(t.At).Fields.Where(f => !f.Static && f.Via == 0).ToList();
                    return parts.Count == 0 ? $"{t.Size} bytes" : string.Join(", ", parts.Select(f => f.Name + " " + (Shown_(f, at + f.Offset, deep + 1) ?? "?")));
                case Sort.Array:
                case Sort.Static:
                case Sort.Row:
                case Sort.Fixed:
                    var h = Holds(at, new Field { Prop = t.At });
                    if (h == null)
                        return null;
                    var inner = Type(t.Of);
                    return "[" + string.Join(", ", Enumerable.Range(0, (int)Math.Min(h.Count, 50)).Select(i => inner.Sort == Sort.Class ? "(" + Tell(inner, h.First + i * h.Size, deep + 1) + ")" : Tell(inner, h.First + i * h.Size, deep + 1))) + (h.Count > 50 ? $", \u2026 {h.Count:N0} in all" : "") + "]";
            }
            var k = Holds(t);
            if (k is Kind.Bytes or Kind.Auto)
                return null;
            var raw = Get(at, t.Size);
            if (t.Name == "Bool")
                return raw[0] != 0 ? "true" : "false";
            return Listing(t) is var n and not 0 && Word(n, t.Size == 8 ? Q(raw, 0) : t.Size == 4 ? (uint)I(raw, 0) : t.Size == 2 ? BitConverter.ToUInt16(raw) : raw[0], t.Size) is { } w ? w : Values.Show(k, raw);
        }
        string Shown_(Field f, long at, int deep) => f.Kind == Kind.Auto ? f.Prop != 0 ? Tell(Type(f.Prop), at, deep) : byName.TryGetValue(f.Type, out long c) ? "(" + Tell(Type(c), at, deep) + ")" : null : f.Prop != 0 ? Tell(Type(f.Prop), at, deep) : f.Names != 0 && Word(f.Names, Values.Size(f.Kind, 8) is var z && z == 8 ? Ptr(at) : z == 4 ? (uint)Num(at) : z == 2 ? BitConverter.ToUInt16(Get(at, 2)) : Get(at, 1)[0], z) is { } w ? w : f.Type == "System.Boolean" ? Get(at, 1)[0] != 0 ? "true" : "false" : f.Kind == Kind.Pointer ? Ptr(at) is var o && o == 0 ? "null" : o.ToString("X") : Values.Show(f.Kind, Get(at, Values.Size(f.Kind, 8)));
        public Held Holds(long at, Field f)
        {
            if (f == null || f.Prop == 0 || f.Kind == Kind.Bytes)
                return null;
            var t = Type(f.Prop);
            if (t.Sort is not (Sort.Array or Sort.Static or Sort.Row or Sort.Fixed))
                return null;
            var inner = Type(t.Of);
            long first = at, n = t.Count;
            if (inner.Size <= 0)
                return null;
            if (t.Sort == Sort.Array)
            {
                if (!p.TryRead(at, 16, out var b))
                    return null;
                first = Q(b, 0);
                n = I(b, 12);
                if (n < 0 || n > I(b, 8) || n > 1 << 24 || n > 0 && first < 0x10000)
                    return null;
            }
            else if (t.Sort == Sort.Static)
            {
                if (!p.TryRead(at + (long)t.Count * inner.Size, 4, out var c) || I(c, 0) is var many && (many < 0 || many > t.Count))
                    return null;
                n = I(c, 0);
            }
            var parts = inner.Sort == Sort.Class && Get(inner.At).Fields is { Count: > 0 } own ? own.Select(x => Held.As(x, x.Name)).ToList() : new List<Field> { Make("", inner, 0, t.Shown) };
            return new Held { First = first, Count = n, Size = inner.Size, Parts = parts };
        }
    }
}
