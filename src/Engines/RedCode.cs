using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>The functions of a REDengine game, those written in its scripts and those of the engine, and calling them on the game's own thread.</summary>
    public sealed partial class RedView
    {
        const int Room = 0x20000, Results = 0x80, Slot = 0x700, Kept = 8; int turn; long mem; int used; MainThread server; readonly object calling = new(); readonly (long type, long at)[] last = new (long, long)[Kept]; Dictionary<long, string> codes; readonly Dictionary<long, GameMethod> starts = new();
        long At(uint hash) => places.TryGetValue(hash, out long a) ? a : throw new NotSupportedException("This version of the game doesn't say where that part of the engine is.");

        // ---- what there is ----

        GameMethod Read(long at)
        {
            var b = Get(at, 0x100);
            int flags = I(b, 0xA8);
            bool native = (flags & 1) != 0, free = (flags & 2) != 0;
            long own = Belongs(at, Q(b, 0xF0));
            bool member = own != 0;
            var name = Named((ulong)Q(b, 0x10));
            if (name.IndexOf(';') is > 0 and var cut)
                name = name[..cut];
            var m = new GameMethod { Id = at, Name = name, Owner = member ? Type(own).Shown : "Functions", Static = free, Written = !native, Returns = "System.Void", Gives = Kind.Auto, Raw = new() };
            if (Q(b, 0x18) is var r and not 0)
            {
                var y = Type(Ptr(r));
                m.Returns = y.Shown;
                m.Gives = Holds(y) is var g and not Kind.Bytes ? g : Kind.Auto;
            }
            foreach (long x in List(at + 0x28))
            {
                var y = Type(Ptr(x));
                var k = Holds(y);
                m.Takes.Add((Named((ulong)Ptr(x + 8)), y.Shown, k == Kind.Bytes ? Kind.Auto : k));
            }
            if (native)
            {
                m.Code = Native(parents.ContainsKey(Q(b, 0xF0)) ? I(b, 0xF8) : I(b, 0xF0), free);
                if (!free && m.Code != 0 && !Itself(m.Code))
                    m.Static = free = true;
                m.Raw.Add(("self", free ? null : m.Owner, free ? "void*" : null, 8, false));
                m.Raw.Add(("frame", null, "Frame*", 8, false));
                m.Raw.Add(("answer", null, GameMethod.Short(m.Returns) + "*", 8, false));
                m.Raw.Add(("type", null, "Type*", 8, false));
            }
            return m; // the values themselves come through the frame of the script that calls
        }
        /// <summary>The engine keeps its own functions in two tables: one for those of an object, one for the others.</summary>
        long Native(int no, bool free) => no is < 0 or >= 0x8000 || !places.TryGetValue(free ? GlobalsHash : FunctionsHash, out long t) || !LuaMemory.Get(p, t + no * 8L, 8, out var b) || Q(b, 0) is var f && (f < exe.Base || f >= exe.Base + exe.Size) ? 0 : Q(b, 0);
        /// <summary>Some of the engine's functions are kept like those of an object and never look at it: scripts call them on the class. Such a one gives away the register the object comes in without reading it.</summary>
        readonly ConcurrentDictionary<long, bool> itself = new(); bool Itself(long code) => itself.GetOrAdd(code, _ =>
        {
            var info = new Iced.Intel.InstructionInfoFactory();
            foreach (var i in Insns(code, 0x60))
            {
                foreach (var r in info.GetInfo(i).GetUsedRegisters())
                    if (Iced.Intel.RegisterExtensions.GetFullRegister(r.Register) == Iced.Intel.Register.RCX && r.Access is not (Iced.Intel.OpAccess.Write or Iced.Intel.OpAccess.None))
                        return true;
                foreach (var r in info.GetInfo(i).GetUsedRegisters())
                    if (r.Access == Iced.Intel.OpAccess.Write && r.Register is Iced.Intel.Register.RCX or Iced.Intel.Register.ECX)
                        return false;
                if (i.FlowControl == Iced.Intel.FlowControl.Return)
                    return false;
                if (i.FlowControl != Iced.Intel.FlowControl.Next)
                    return true;
            }
            return true;
        });
        /// <summary>The functions a class declares. Those of its script that need no object are kept with the functions of no class, under a name that says whose they are.</summary>
        IEnumerable<long> Own(long t)
        {
            var l = List(t + 0x48).Concat(List(t + 0x58));
            Free();
            return statics.TryGetValue(t, out var more) ? l.Concat(more).Distinct() : l;
        }
        readonly Dictionary<long, List<long>> statics = new(); readonly Dictionary<long, long> whose = new(); long Belongs(long f, long own)
        {
            if (parents.ContainsKey(own))
                return own;
            Free();
            return whose.GetValueOrDefault(f);
        }
        IEnumerable<long> Loose() => Free().Where(f => !whose.ContainsKey(f));
        List<long> free; List<long> Free()
        {
            lock (gate)
            {
                if (free != null)
                    return free;
                var l = Map(types + 0xA0).Select(x => Ptr(x.at)).Where(x => x != 0).Distinct().ToList();
                var by = new Dictionary<string, long>();
                foreach (long k in parents.Keys)
                {
                    var y = Type(k);
                    by.TryAdd(y.Name, k);
                    by.TryAdd(y.Shown, k);
                }
                LuaMemory.Together(() => { foreach (long f in l) if (!parents.ContainsKey(Ptr(f + 0xF0)) && Named((ulong)Ptr(f + 8)) is var n && n.IndexOf("::") is > 0 and var i && by.TryGetValue(n[..i], out long c)) { whose[f] = c; if (!statics.TryGetValue(c, out var own)) statics[c] = own = new(); own.Add(f); } });
                return free = l;
            }
        }
        public List<GameMethod> Methods(long id)
        {
            var o = new List<GameMethod>();
            LuaMemory.Together(() => { lock (gate) { if (id == Functions) { o.AddRange(Loose().Select(Read).OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)); return; } var seen = new HashSet<string>(); int deep = 0; for (long t = Bare(id); t != 0 && deep < 64; t = parents.GetValueOrDefault(t), deep++) foreach (long f in Own(t)) if (Read(f) is var m && seen.Add(m.Sign)) o.Add(m); } });
            return o;
        }
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf('.');
            if (cut < 0)
                full = "Functions." + full;
            cut = full.LastIndexOf('.');
            var cls = full[..cut];
            var name = full[(cut + 1)..];
            long id;
            lock (gate)
                id = cls == "Functions" ? Functions : byName.GetValueOrDefault(cls);
            if (id == 0)
                id = all.FirstOrDefault(c => c.Name.Equals(cls, StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
            var found = id == 0 ? null : Methods(id).FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (found != null || id != Functions)
                return found;
            List<long> l;
            lock (gate)
                l = statics.Values.SelectMany(x => x).Where(f => Named((ulong)Ptr(f + 0x10)).Split(';')[0] == name).Take(2).ToList();
            return l.Count == 1 ? Read(l[0]) : null; // named without its class, and there is only one
        }
        /// <summary>The engine's own functions by where they are. Equal ones are kept once by the compiler, and then have several names.</summary>
        public Dictionary<long, string> CodeNames()
        {
            lock (gate)
            {
                if (codes != null)
                    return codes;
                var at = new Dictionary<long, (GameMethod m, int n)>();
                LuaMemory.Together(() => { foreach (long f in Loose().Concat(parents.Keys.SelectMany(Own))) if ((Num(f + 0xA8) & 1) != 0 && Read(f) is { Code: not 0 } m) at[m.Code] = at.TryGetValue(m.Code, out var x) ? (x.m, x.n + 1) : (m, 1); });
                var o = new Dictionary<long, string>(at.Count);
                var twice = new Dictionary<string, int>();
                foreach (var (c, (m, n)) in at)
                {
                    var s = m.Owner + "." + m.Name;
                    int k = twice[s] = twice.GetValueOrDefault(s) + 1;
                    if (k > 1)
                        s += "~" + k;
                    o[c] = n > 1 ? $"Shared{n}_{s}" : s;
                    if (n == 1)
                        starts[c] = m;
                }
                return codes = o;
            }
        }
        public GameMethod MethodAt(long start)
        {
            lock (gate)
            {
                if (codes == null)
                    CodeNames();
                return starts.GetValueOrDefault(start);
            }
        }
        public string OwnerOf(long start) => MethodAt(start) is { Static: false } m ? m.Owner : null;

        // ---- calling ----

        long Take(int size)
        {
            int at = used + 15 & ~15;
            if (at + size > Room)
                throw new ArgumentException("That is too much for one call.");
            used = at + size;
            return mem + at;
        }
        /// <summary>Things that belong together are written (a, b), lists [a, b]; a text can hold commas.</summary>
        static List<string> Split(string s)
        {
            var o = new List<string>();
            int deep = 0, from = 0;
            bool said = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '"')
                    said = !said;
                else if (said)
                    continue;
                else if (s[i] is '(' or '[')
                    deep++;
                else if (s[i] is ')' or ']')
                    deep--;
                else if (s[i] == ',' && deep == 0)
                {
                    o.Add(s[from..i].Trim());
                    from = i + 1;
                }
            }
            if (s[from..].Trim() is { Length: > 0 } rest || o.Count > 0)
                o.Add(s[from..].Trim());
            return o;
        }
        static long Address(string s) => long.TryParse(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s.TrimStart('@'), NumberStyles.HexNumber, null, out var a) && a > 0x10000 ? a : 0;
        /// <summary>The bytes of a value as a function of that type wants it.</summary>
        byte[] Give(Ty t, string s, string what)
        {
            s = s.Trim();
            var b = new byte[Math.Max(1, t.Size)];
            ArgumentException Bad(string need) => new($"{what} is {need}, not \"{s}\".");
            void Put(long v, int at = 0, int size = 8) => BitConverter.GetBytes(v).AsSpan(0, Math.Min(size, 8)).CopyTo(b.AsSpan(at));
            if (t.Name == "ScriptGameInstance")
            {
                Put(Game is var g and not 0 ? g : throw new InvalidOperationException("The game hasn't started yet."));
                return b;
            }
            if (s is "" or "null" or "nil" && t.Name != "String")
                return b;
            if (s == "you" && meAt != 0)
            {
                if (t.Name.EndsWith("EntityID") || t.Name.EndsWith("StatsObjectID"))
                {
                    meId.CopyTo(b, 0);
                    return b;
                }
                if (t.Sort is Sort.Handle or Sort.Weak or Sort.Pointer)
                    s = meAt.ToString("X");
            }
            var bare = s.Length > 1 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
            switch (t.Sort)
            {
                case Sort.Plain:
                    if (t.Name == "Bool")
                    {
                        b[0] = bare is "true" or "1" ? (byte)1 : bare is "false" or "0" ? (byte)0 : throw Bad("true or false");
                        return b;
                    }
                    if (t.Name is "Float" or "Double")
                    {
                        if (!double.TryParse(bare, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                            throw Bad("a number");
                        if (t.Size == 4)
                            BitConverter.GetBytes((float)d).CopyTo(b, 0);
                        else
                            BitConverter.GetBytes(d).CopyTo(b, 0);
                        return b;
                    }
                    if (t.Name == "Uint64" && ulong.TryParse(bare, out var big))
                    {
                        Put((long)big);
                        return b;
                    }
                    bool pos = t.Name[0] == 'U';
                    int bits = t.Size * 8;
                    if (!long.TryParse(bare, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) || bits < 64 && (n < (pos ? 0 : -(1L << bits - 1)) || n >= 1L << (pos ? bits : bits - 1)))
                        throw Bad("a whole number" + (bits < 64 ? pos ? $" from 0 to {(1L << bits) - 1}" : $" from {-(1L << bits - 1)} to {(1L << bits - 1) - 1}" : ""));
                    Put(n, 0, t.Size);
                    return b;
                case Sort.Name:
                    Put((long)(bare.StartsWith('#') && Valued(NameList, bare) is { } h ? (ulong)h : Hash(bare)));
                    return b;
                case Sort.Enum:
                case Sort.Bits:
                    Put(Valued(t.At, bare) ?? (long.TryParse(bare, out var e) ? e : throw Bad("one of " + string.Join(", ", Words(t.At).Values.OrderByDescending(w => w.Contains(bare, StringComparison.OrdinalIgnoreCase)).Take(12)) + (Words(t.At).Count > 12 ? $", \u2026 See class {Type(t.At).Name}" : ""))), 0, t.Size);
                    return b;
                case Sort.Handle:
                case Sort.Weak:
                case Sort.Pointer:
                    long o = Behind(Address(bare) is var typed and not 0 ? typed : EntryAt(bare)), k = o == 0 ? 0 : ClassAt(o);
                    if (k == 0)
                        throw Bad($"the address of a {t.Shown}");
                    if (!Is(Bare(k), Type(t.Of).Name))
                        throw new ArgumentException($"{what} is a {t.Shown}, and at {o:X} is a {NameAt(o)}.");
                    Put(o);
                    if (t.Sort != Sort.Pointer)
                        Put(Ptr(o + 0x10), 8);
                    return b; // who else uses it: the object knows
                case Sort.Class:
                    if (Address(bare) is var from and not 0 && bare[0] is not '(' && !bare.Contains(','))
                        return p.Read(from, t.Size);
                    var list = Split(bare[0] == '(' && bare[^1] == ')' ? bare[1..^1] : bare);
                    var fs = Get(t.At).Fields.Where(f => f.Via == 0).ToList();
                    if (list.Count > fs.Count)
                        throw Bad($"{t.Shown}: ({string.Join(", ", fs.Select(f => f.Name))})");
                    for (int i = 0; i < list.Count; i++)
                    {
                        int cut = list[i].IndexOf('=');
                        var f = cut > 0 && fs.FirstOrDefault(x => x.Name.Equals(list[i][..cut].Trim(), StringComparison.OrdinalIgnoreCase)) is { } by ? by : fs[i];
                        var y = Part(t.At, f.Name);
                        Give(y, cut > 0 && f != fs[i] || cut > 0 && list[i][..cut].Trim().Equals(f.Name, StringComparison.OrdinalIgnoreCase) ? list[i][(cut + 1)..] : list[i], what + "." + f.Name).AsSpan(0, y.Size).CopyTo(b.AsSpan(f.Offset));
                    }
                    return b;
                case Sort.Array:
                    {
                        var l = Split(bare.StartsWith('[') && bare.EndsWith(']') ? bare[1..^1] : bare);
                        var inner = Type(t.Of);
                        if (l.Count == 0)
                            return b;
                        long to = Take(l.Count * inner.Size);
                        for (int i = 0; i < l.Count; i++)
                            p.Write(to + i * inner.Size, Give(inner, l[i], $"{what}[{i}]").AsSpan(0, inner.Size).ToArray());
                        Put(to);
                        Put(l.Count, 8, 4);
                        Put(l.Count, 12, 4);
                        return b;
                    }
                case Sort.Ref:
                    {
                        var inner = Type(t.Of);
                        long to = Take(Math.Max(16, inner.Size));
                        p.Write(to, Give(inner, s, what));
                        Put(t.Of, 0x10);
                        Put(to, 0x18);
                        Put((long)listed.GetValueOrDefault(t.Of), 0x20);
                        return b;
                    }
            }
            if (t.Name == "TweakDBID")
            {
                Put(IdOf(bare));
                return b;
            }
            if (t.Name == "String")
            {
                var text = Encoding.UTF8.GetBytes(bare);
                if (text.Length < 0x14)
                {
                    text.CopyTo(b, 0);
                    Put(text.Length, 0x14, 4);
                }
                else
                {
                    long to = Take(text.Length + 1);
                    p.Write(to, text.Append((byte)0).ToArray());
                    Put(to);
                    Put(text.Length | 2L << 30, 0x14, 4);
                }
                return b;
            } // 2: somebody else's text, not to be given back
            if (t.Name == "Variant")
                throw new NotSupportedException($"{what} can be anything, which PCEngine can't pass on yet.");
            if (b.Length == 8 && Valued(NameList, bare) is { } name)
            {
                Put(ulong.TryParse(bare, out var raw) ? (long)raw : name);
                return b;
            }
            throw new NotSupportedException($"{what} is a {t.Name}, which PCEngine can't pass on yet.");
        }
        Ty Part(long cls, string field)
        {
            for (long k = cls, n = 0; k != 0 && n < 64; k = parents.GetValueOrDefault(k), n++)
                foreach (long x in List(k + 0x28))
                    if (Named((ulong)Ptr(x + 8)) == field)
                        return Type(Ptr(x));
            throw Different();
        }

        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            lock (calling)
                return Best(m, self, given).said;
        }
        /// <summary>Of several functions of one name, the one these values are for: what they can't be is said before anything is called.</summary>
        (string said, long at) Best(GameMethod m, long self, IReadOnlyList<string> given)
        {
            int n = given.Count;
            long id;
            lock (gate)
                id = m.Owner == "Functions" ? Functions : byName.GetValueOrDefault(m.Owner);
            var l = Methods(id).Where(x => x.Name == m.Name && x.Static == m.Static && n <= x.Takes.Count && n >= Must(x) - 1).ToList();
            if (l.Count < 2)
                return Together((l.FirstOrDefault() ?? m, self, given))[0];
            ArgumentException first = null;
            foreach (var x in l)
                try
                {
                    return Together((x, self, given))[0];
                }
                catch (ArgumentException e) { first ??= e; }
            throw new ArgumentException($"There are {l.Count} functions named {m.Name}, and none takes these values: {string.Join(", ", l.Select(x => x.Sign))}. {first.Message}");
        }
        /// <summary>Who "you" are, for the functions that ask: set before a call that says so.</summary>
        long meAt; byte[] meId; void Meet()
        {
            meAt = You();
            if (meAt == 0)
                throw new InvalidOperationException("You aren't in the game yet. Load a save, then try again.");
            var ask = MethodNamed("Entity.GetEntityID") ?? throw Different();
            meId = p.Read(Together((ask, meAt, Array.Empty<string>()))[0].at, 8);
        }
        /// <summary>One call after the other, all in the same frame. Each answer as text and where it lies.</summary>
        internal (string said, long at)[] Together(params (GameMethod m, long self, IReadOnlyList<string> given)[] calls)
        {
            lock (calling)
            {
                if (calls.Any(c => c.given.Any(g => Regex.IsMatch(g, @"(^|[\[(,=\s])you($|[\]),\s])"))))
                    Meet();
                if (mem == 0)
                    mem = p.Alloc(Room + 0x4000, exe.Base);
                used = Results + Kept * Slot;
                var a = new Asm().Raw(0x48, 0x83, 0xEC, 0x28);
                void Do(long type, long at, int what) => a.Raw(0x48, 0xB9).Q(type).Raw(0x48, 0xBA).Q(at).Raw(0x48, 0x8B, 0x01, 0xFF, 0x90).D(what);
                var answers = new List<Func<(string, long)>>();
                var fine = new List<long>();
                foreach (var (m, on, brought) in calls)
                {
                    long self = Behind(on), f = m.Id;
                    bool native = !m.Written;
                    var ps = List(f + 0x28);
                    var given = brought;
                    if (given.Count == Must(m) - 1 && Type(Ptr(ps[0])).Name == "ScriptGameInstance")
                        given = given.Prepend("").ToList(); /* the game itself goes without saying */
                    long flags(long x) => Ptr(x + 0x28);
                    int must = Must(m);
                    if (given.Count < must || given.Count > ps.Length)
                        throw new ArgumentException($"{m.Sign} takes {(must == ps.Length ? GameMethod.Count(must) : $"{must} to {ps.Length} values")}.");
                    if (m.Static)
                        self = Roots().Select(x => x.at).FirstOrDefault(x => x != 0) is var any and not 0 ? any : native && (Num(f + 0xA8) & 2) != 0 ? 0 : throw new InvalidOperationException("The game hasn't started yet."); /* a script always runs on some object, and hands it on to what it calls: the engine crashes when there is none */
                    else
                    {
                        long k = self == 0 ? 0 : ClassAt(self);
                        if (k == 0)
                            throw new ArgumentException($"{m.Name} needs a {m.Owner} to work on.");
                        if (!Is(Bare(k), Type(Ptr(f + 0xF0)).Name))
                            throw new ArgumentException($"{m.Name} is a function of {m.Owner}, and at {self:X} is a {NameAt(self)}.");
                    }
                    int n = given.Count;
                    long args = Take(Math.Max(1, n) * 16), stack = Take(0x60), answer = Take(16), kept = Take(16);
                    var clear = new List<(long type, long at)>();
                    var outs = new List<(string name, Ty t, long at)>();
                    long back = Ptr(f + 0x18), gives = back == 0 ? 0 : Ptr(back);
                    for (int i = 0; i < n; i++)
                    {
                        var t = Type(Ptr(ps[i]));
                        long at = Take(Math.Max(16, t.Size));
                        bool gets = (flags(ps[i]) & 1 << 9) != 0;
                        var said = given[i].Trim();
                        var name = m.Takes[i].name;
                        p.Write(at, new byte[Math.Max(16, t.Size)]);
                        if (gets)
                        {
                            outs.Add((name, t, at));
                            if (said is "" or "null" or "nil" or "_" or "out")
                                clear.Add((t.At, at));
                            else
                                p.Write(at, Give(t, said, name));
                        }
                        else
                            p.Write(at, Give(t, said, name));
                        p.Write(args + i * 16, t.At);
                        p.Write(args + i * 16 + 8, at);
                    }
                    var gave = gives == 0 ? null : Type(gives);
                    long result = 0;
                    (long type, long at) old = default;
                    if (gave != null)
                    { // an answer that is an object, or holds one, is kept for the next few calls, so it can be looked at and given to another function
                        bool plain = gave.Sort is Sort.Plain or Sort.Name or Sort.Enum or Sort.Bits || gave.Size > Slot;
                        int room = Math.Max(16, gave.Size);
                        if (plain)
                            result = Take(room);
                        else
                        {
                            turn = (turn + 1) % Kept;
                            result = mem + Results + turn * Slot;
                            old = last[turn];
                            last[turn] = (gives, result);
                        }
                        if (old.type != 0)
                            Do(old.type, old.at, 0x40);
                        clear.Add((gives, result));
                        p.Write(answer, gives);
                        p.Write(answer + 8, result);
                    }
                    var s = new byte[0x60];
                    BitConverter.GetBytes(At(StackHash)).CopyTo(s, 0);
                    BitConverter.GetBytes(self).CopyTo(s, 0x18);
                    BitConverter.GetBytes(self).CopyTo(s, 0x20);
                    lock (gate)
                        BitConverter.GetBytes(byName.GetValueOrDefault("IScriptable")).CopyTo(s, 0x28);
                    BitConverter.GetBytes(args).CopyTo(s, 0x30);
                    BitConverter.GetBytes(n).CopyTo(s, 0x38);
                    BitConverter.GetBytes(gives == 0 ? 0 : answer).CopyTo(s, 0x40);
                    p.Write(stack, s);
                    p.Write(kept, 0L);
                    // the game clears up what an older call left, makes room for what comes back, and calls
                    foreach (var (t, at) in clear)
                        Do(t, at, 0x38);
                    a.Raw(0x48, 0xB9).Q(f).Raw(0x48, 0xBA).Q(stack).Raw(0x45, 0x31, 0xC0).Raw(0x48, 0xB8).Q(At(native ? NativeHash : ScriptedHash)).Raw(0xFF, 0xD0).Raw(0x48, 0xB9).Q(kept).Raw(0x48, 0x89, 0x01);
                    fine.Add(kept);
                    answers.Add(() =>
                    {
                        var tell = new List<string>();
                        if (gave != null)
                        {
                            tell.Add(Tell(gave, result, 0) ?? $"{gave.Size} bytes at {result:X}");
                            if (gave.Sort == Sort.Class && gave.Size <= Slot)
                                tell[0] = $"({tell[0]}) @{result:X}";
                        }
                        foreach (var (name, t, at) in outs)
                            tell.Add($"{name} = {Tell(t, at, 0) ?? $"{t.Size} bytes at {at:X}"}");
                        return (tell.Count == 0 ? "Done." : string.Join(", ", tell), result);
                    });
                }
                a.Raw(0x48, 0x83, 0xC4, 0x28, 0xC3);
                long code = mem + Room;
                var made = a.Bytes(code);
                if (made.Length > 0x4000)
                    throw new ArgumentException("That is too much at once.");
                p.Write(code, made);
                Run(code);
                if (fine.Any(k => (Ptr(k) & 0xFF) == 0))
                    throw new InvalidOperationException("The game refused to run it.");
                return answers.Select(x => x()).ToArray();
            }
        }
        /// <summary>How many values a function has to be given: the last ones can be left out when it says so.</summary>
        internal int Must(GameMethod m)
        {
            var ps = List(m.Id + 0x28);
            int n = ps.Length;
            while (n > 0 && (Ptr(ps[n - 1] + 0x28) & 1 << 10) != 0)
                n--;
            return n;
        }
        /// <summary>Keeps the last answer for as long as the game runs: something the game was given still belongs to PCEngine too.</summary>
        internal void Own_(long at)
        {
            lock (calling)
                for (int i = 0; i < Kept; i++)
                    if (last[i].at == at)
                    {
                        last[i] = default;
                        p.Write(at, new byte[16]);
                    }
        } // shortcut: a few bytes stay behind in the game for each cheat that is switched on
        /// <summary>Between two frames, on the thread the game's own scripts run on.</summary>
        long Run(long fn)
        {
            if (server == null)
            {
                try
                {
                    server = new MainThread(p, At(FrameHash));
                }
                catch (NotSupportedException e) { throw new NotSupportedException("PCEngine can't get into this version's frame: " + e.Message); }
            }
            return server.Run(fn, 8000);
        }
        /// <summary>Whom the player plays right now, 0 in a menu.</summary>
        internal float[] Read3(long at)
        {
            var b = p.Read(at, 12);
            return new[] { BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4), BitConverter.ToSingle(b, 8) };
        }
        /// <summary>The player, when a function of this type works on it: the game keeps other objects of the player's classes, for the inventory's picture for one.</summary>
        public long YouAs(GameMethod m)
        {
            long t;
            lock (gate)
                t = byName.GetValueOrDefault(m.Owner);
            if (t == 0 || !Is(t, "entEntity"))
                return 0;
            long you = You();
            return you != 0 && Is(ClassAt(you), Type(t).Name) ? you : 0;
        }
        public long You()
        {
            var m = MethodNamed("Functions.GetPlayer");
            return m != null && Address(Invoke(m, 0, new[] { "" })) is var a && a != 0 && ClassAt(a) != 0 ? a : 0;
        }
    }
}
