using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>A field of a class, as the game's engine describes it.</summary>
    public class Field
    {
        public string Name, Type; public int Offset; public bool Static; public long At; public Kind Kind; public string Owner; public int Length; public string Target; public bool Yours; /// <summary>Which bit of its byte a switch is, for games that keep eight in one; -1 for everything else.</summary>
        public int Bit => Type != null && Type.StartsWith("bool, bit ") ? Type[10] - '0' : -1; /// <summary>The class of names its values have, for a field that holds one of a list.</summary>
        public long Names; /* the engine's own record of a list that is kept right here */ public long Prop; /* what a structure in a list is made of */ public List<Field> Parts; /* where the object has the pointer that leads to it, for fields that are kept apart from the object; 0: they are in it */ public int Via; public Func<long, long> Where;
        public long In(Proc p, long obj) => Where != null ? Where(obj) + Offset : Via == 0 ? obj + Offset : p.ReadPtr(obj + Via) is var h and not 0 ? h + Offset : throw new BadAddress(obj + Via);
    }

    public class ClassInfo
    {
        public long Id, Up; public string Name
        {
            get; set;
        }
        public string Parent
        {
            get; set;
        }
        public string Module
        {
            get; set;
        }
        public List<Field> Fields; /* a part of other objects, never one of its own */ public bool Record; /* bytes that only serve the engine, left out when an object is shown */ public List<(int at, int size)> Skip;
    }

    /// <summary>A function of a class, as the game's engine describes it. Code is 0 while it hasn't been compiled.</summary>
    public sealed class GameMethod
    {
        public long Id, Code; public string Owner, Returns; public Kind Gives; public bool Static, Abstract, Generic; /* in the game's script language: it has text, not machine code */ public bool Written; /* only unpacks a call: the function itself was built into it */ public bool Wrapper; /* belongs to no object, in a language that has none */ public bool Free; /* C++ only keeps where it is: not what it is called, takes or answers */ public bool Bare; /* how the machine code takes its values, when that differs from Takes */ public List<(string name, string cls, string type, int size, bool real)> Raw; public List<(string name, string type, Kind kind)> Takes = new(); public string Name
        {
            get; set;
        }
        public static string Short(string t) => t switch { "System.Void" => "void", "System.Int32" => "int", "System.Single" => "float", "System.Double" => "double", "System.Boolean" => "bool", "System.String" => "string", "System.Object" => "object", "System.Int64" => "long", "System.Byte" => "byte", null => "?", _ => t[(t.LastIndexOf('.') + 1)..] };
        public string Sign => Bare ? Name : $"{Name}({string.Join(", ", Takes.Select((t, i) => (Out(i) ? "out " : "") + (t.type == null ? "" : Short(t.type) + " ") + t.name))})"; /* which of what it takes it only gives back: those needn't be given */ public bool[] Fills; public bool Out(int i) => Fills?[i] == true; public int Asks => Fills == null ? Takes.Count : Fills.Count(x => !x); public string Wants => $"{Sign} takes {Count(Asks)}."; public static string Count(int n) => n == 0 ? "no values" : n == 1 ? "1 value" : n + " values"; public string Result => Bare ? "" : (Static && !Free ? "static " : "") + Short(Returns);
    }

    /// <summary>What an engine can tell about a game: its classes by name, and which class an object is.</summary>
    public interface IEngine
    {
        string Title
        {
            get;
        } /// <summary>Its code was C#. Its code is made while the game runs. A file with library code, not the game's.</summary>
          /// <summary>Whether a function can be called with fewer values than it takes, as in Lua and JavaScript.</summary>
        bool Loose => false;
        /// <summary>A value of a call that is written like a word, not like code: it may be a text without its quotes.</summary>
        static bool Bare(string given) => System.Text.RegularExpressions.Regex.IsMatch(given.Trim(), @"^[A-Za-z_][\w.]*$") && given.Trim() is not ("true" or "false" or "nil" or "null" or "undefined" or "it" or "NaN" or "Infinity");
        bool Sharp => false; bool Unreal => false; bool Makes => false; /* functions can move while the game runs */ bool Moves => false; void Forget()
        {
        }
        bool Foreign(string module) => UnityView.Library(module);
        /// <summary>Every class, without fields (Get reads those).</summary>
        List<ClassInfo> Classes();
        ClassInfo Get(long id); /* reads many at once, where that is quicker */ void Load(IEnumerable<long> ids)
        {
        }
        /// <summary>The class of the object at an address, 0 when there's no object there.</summary>
        long ClassAt(long obj); string NameAt(long at) => ClassAt(at) is var c and not 0 ? Get(c)?.Name : null;
        /// <summary>The fields and functions each of the game's own classes has, by name; and how many objects these classes have, with those built on them.</summary>
        List<(ClassInfo c, string name, bool code)> Names()
        {
            var o = new List<(ClassInfo, string, bool)>();
            foreach (var c in Classes())
                if (!c.Record && !Foreign(c.Module))
                    try
                    {
                        foreach (var f in Get(c.Id)?.Fields ?? new())
                            o.Add((c, f.Name, false));
                        foreach (var m in Methods(c.Id))
                            o.Add((c, m.Name, true));
                    }
                    catch (Exception e) when (e is BadAddress or InvalidOperationException or NotSupportedException) { Log.Write($"names of {c.Name}: {e.Message}"); }
            return o;
        }
        /// <summary>The fields and functions of these classes whose names are wanted, each once: with the class that brings it in.</summary>
        List<(ClassInfo c, GameMethod m)> Functions(IReadOnlyList<ClassInfo> cs, Func<string, bool> wanted)
        {
            var o = new List<(ClassInfo, GameMethod)>();
            foreach (var c in cs)
                try
                {
                    foreach (var m in Methods(c.Id))
                        if (wanted(m.Name))
                            o.Add((c, m));
                }
                catch (Exception e) when (e is BadAddress or InvalidOperationException or NotSupportedException) { Log.Write($"functions of {c.Name}: {e.Message}"); }
            return o;
        }
        Dictionary<long, int> Living(IReadOnlyCollection<long> ids) => ids.Distinct().ToDictionary(id => id, id => Instances(id, 50).Count);
        /* the living objects of a class with what their makers called them; null when they have no names */
        List<(long at, string name)> Assets(long id, int max) => null;
        List<long> Instances(long id, int max); /* where the fields of the object at an address are, for engines that keep them elsewhere */ long Home(long at) => at; /* pointers that carry more than an address, without the rest; and what a pointer leads to, for things only the engine can read */ long Plain(long value) => value; (Look look, string text)? Shown(long value) => null; /* the line of a function in its script */ int LineOf(GameMethod m) => 0;
        /// <summary>The class a function belongs to, when the engine knows; the address of a class's virtual function by its number.</summary>
        List<GameMethod> Methods(long id) => new(); long Compile(GameMethod m) => m.Code; GameMethod MethodNamed(string full) => null;
        /// <summary>Every function the engine knows by name; and for code made while the game runs, the function around an address.</summary>
        /// <summary>The function that starts at an address, with its parameters; null when unknown or when several share the code.</summary>
        GameMethod MethodAt(long start) => null; string Literal(long slot) => null; long Through(long cell) => 0; long Slot(long id, long first, long second) => 0; /// <summary>What a fixed number in code leads to: a class, a text. And the static field that is kept at an address.</summary>
        (string name, string text)? Handle(long value) => null; Field StaticAt(long at) => null; /// <summary>The name a value has in a list of names.</summary>
        string Word(long names, long value, int size) => null; /* the other way round */ long? Valued(long names, string word) => null; Field Special(string cls, int offset) => null; string GlobalOf(long slot) => null; string MethodOf(long slot) => null;
        Dictionary<long, string> CodeNames() => new(); (long start, long end, string name)? CodeAt(long at) => null;
        /// <summary>Calls a function in the game and says what came back. Throws with a reason when it can't.</summary>
        string Invoke(GameMethod m, long self, IReadOnlyList<string> given) => throw new NotSupportedException("PCEngine can't call functions in this kind of game yet.");
        /// <summary>The text of the script a class was written in, for games that carry theirs; and putting another in its place, which answers null when it was done, otherwise why not.</summary>
        /* Script("?words") finds every script that says so */
        bool Searches => false; /* the name of the smallest script around a line */ string Within(long id, int line) => null; /* makes a function written in the game's language answer one thing, or nothing */ string Always(GameMethod m, string value, bool undo = false) => Early.Always(this, m, value, undo);
        string Source(long id) => null; /* why there is none; after a change, what else it did */ string SourceWhy => null; string Rewrite(long id, string text) => "This game's scripts can't be changed."; string Original(long id) => null; /* a script by a name that is no class: a function whose text is told apart from its class */ ClassInfo Script(string name) => null; /* runs lines in the game's own language; null name: it has none */ string Tongue => null; string Talk(string code, long it) => throw new NotSupportedException(); /* the address of the object an answer speaks of */ long Meant(string answer) => 0;
        /* what a list holds: f is the field at that address, or null when an object starts there; and the names in a list of names */
        /* its scripts are run by an interpreter, so the code that writes one number writes all of them */
        bool Interprets => false;
        /* where other objects keep the number that stands at this place in this one; null when that isn't known */
        List<long> Same(long at) => null;
        Held Holds(long at, Field f) => null; /* a value only the engine can read, as text: f.Prop says what it is */ string Said(long at, Field f) => null; /* what to write where so that such a text says something else; null when it is no text */ (long at, byte[] now)[] Spell(long at, Field f, string text) => null; Dictionary<long, string> Listed(long id) => null; /* a field without a name, by what it holds and where */ Field Unnamed(string name) => null; string OwnerOf(long function) => null; long Virtual(long id, int number) => 0;
    }

    public enum Look
    {
        Empty, Number, Real, Text, Pointer, Object, Code, Class, Flag
    }

    /// <summary>One line of a structure: what is at an offset and what it most likely is.</summary>
    public class Slot
    { /* several switches can be in one byte */
        public (int, int) Key => (Offset, Field?.Bit ?? -1); public Field Field; /* only for what the engine itself puts into words */ public int Offset, Size; public Look Look; public Kind Kind; public string Name, Type, Value, Why; public long Target; public byte[] Raw; /// <summary>The structure it leads to, when the user named one; Inside: it starts right here instead of behind a pointer.</summary>
        public string Of; public bool Inside, Yours; public long Names;
    }

    /// <summary>Works out what the bytes around an address are, with the names the engine or the compiler left in the game.</summary>
    public class Shapes
    {
        readonly Proc p; public readonly IEngine Engine; List<Region> map; DateTime mapped; readonly ConcurrentDictionary<long, string> vtables = new();
        /* what the things in a list are called */
        public readonly Nametags Tags;
        public readonly Layouts Own; public Shapes(Proc p, IEngine engine, Layouts own = null)
        {
            Tags = new(this, p);
            this.p = p;
            Engine = engine;
            Own = own ?? new();
        }

        public List<Region> Map
        {
            get
            {
                if (map == null || (DateTime.UtcNow - mapped).TotalSeconds > 3)
                {
                    map = p.Map();
                    mapped = DateTime.UtcNow;
                }
                return map;
            }
        }

        /// <summary>The region an address is in right now. Games make memory all the time, so a miss is checked against a fresh map before it counts.</summary>
        public Region Region(long at)
        {
            var r = Map.At(at);
            if (r != null || at < 0x10000 || !p.Query(at, out var m) || m.State != 0x1000 || (m.Protect & 0x701) != 0)
                return r;
            map = p.Map();
            mapped = DateTime.UtcNow;
            return map.At(at);
        }

        /// <summary>The class name behind a C++ object's first pointer (its vtable), from the compiler's type information; null without it.</summary>
        public string Rtti(long vtable)
        {
            if (vtables.TryGetValue(vtable, out var s))
                return s;
            try
            {
                var r = Region(vtable);
                if (r?.Module == null || r.Code)
                    return vtables[vtable] = null;
                long col = p.ReadPtr(vtable - p.PtrSize);
                if (Region(col)?.Module == null)
                    return vtables[vtable] = null;
                long type;
                if (p.Is64)
                {
                    if (p.I32(col) != 1)
                        return vtables[vtable] = null;
                    type = r.Module.Base + (uint)p.I32(col + 12);
                }
                else
                {
                    if (p.I32(col) != 0)
                        return vtables[vtable] = null;
                    type = (uint)p.I32(col + 12);
                }
                var n = p.Str(type + 2 * p.PtrSize, 512);
                return vtables[vtable] = n != null && n.StartsWith(".?A") && n.Length > 6 ? Plain(n.Substring(4)) : null;
            }
            catch (BadAddress) { return vtables[vtable] = null; }
        }
        /// <summary>"Player@Game@@" as "Game::Player". Templates stay as the compiler wrote them.</summary>
        public static string Plain(string s)
        {
            if (s.StartsWith("?$"))
                return s.Split('@')[0].Substring(2) + "<...>";
            return string.Join("::", s.TrimEnd('@').Split('@').Reverse());
        }

        /// <summary>The name of the object at an address, from the engine or the compiler; null when nobody knows.</summary>
        public string ObjectName(long at)
        {
            if (at < 0x10000 || at % p.PtrSize != 0)
                return null;
            if (Engine != null)
            {
                var c = Engine.ClassAt(at);
                if (c != 0)
                    return Engine.NameAt(at);
                if (Engine is not CppView)
                    return Own.Given.GetValueOrDefault(at);
            }
            return (p.TryRead(at, p.PtrSize, out var b) ? Rtti(p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0)) : null) ?? Own.Given.GetValueOrDefault(at);
        }

        /// <summary>A short name for an address: module and offset, or null for plain heap.</summary>
        /// <summary>What the memory at an address is for. PCEngine's own copy of a script's object is that object, not the block it lies in.</summary>
        public string Use(long at) => Engine is JsView && Engine.ClassAt(at) != 0 ? "Script object" : (Engine as RedView)?.TitleOf(at) ?? Region(at)?.Use;
        public string Place(long at)
        {
            var r = Region(at);
            return r?.Module == null ? null : $"{r.Module.Name}+{at - r.Module.Base:X}";
        }

        /// <summary>How long the object at an address is, when its engine says; 0 when nobody knows (C++ doesn't keep it).</summary>
        public int SizeOf(long at)
        {
            if (Engine == null || Engine is CppView || Engine.ClassAt(at) is not (var c and not 0))
                return 0;
            if (Box(at) is { } h)
                return (int)Math.Clamp(h.First - at + h.Count * h.Size, 0x20, 0x4000);
            return Math.Clamp(Engine.Get(c).Fields.Where(f => !f.Static && f.Via == 0).Select(f => f.Offset + Math.Max(8, f.Length > 0 ? f.Length : Values.Size(f.Kind, p.PtrSize))).DefaultIfEmpty(0x40).Max(), 0x20, 0x4000);
        }

        /// <summary>A value that isn't simply a number, in words; null when it is one.</summary>
        public string Said(long at, Field f) => f == null ? null : f.Bit >= 0 ? p.TryRead(at, 1, out var b) ? (b[0] >> f.Bit & 1) != 0 ? "true" : "false" : null : Engine?.Said(at, f);
        /// <summary>What to write where so that it says something else; null when that can't be done. The other switches in the same byte stay as they are.</summary>
        public (long at, byte[] now)[] Spell(long at, Field f, string text)
        {
            if (f.Bit < 0)
                return Engine?.Spell(at, f, text);
            bool on = text.Trim().ToLowerInvariant() switch
            {
                "true" or "1" or "yes" or "on" => true,
                "false" or "0" or "no" or "off" => false,
                _ => throw new ArgumentException("This is a yes or no: type true or false.")
            };
            int was = p.U8(at);
            return new[] { (at, new[] { (byte)(on ? was | 1 << f.Bit : was & ~(1 << f.Bit)) }) };
        }

        public List<Slot> Read(long at, int length)
        {
            var o = new List<Slot>();
            var b = new byte[length + 8];
            int n = Math.Min(length, p.ReadSome(at, b, length + 8)), ptr = p.PtrSize;
            var known = new Dictionary<int, Field>();
            var bits = new Dictionary<int, List<Field>>();
            if (Box(at) is { } h)
            {
                if (h.Each != null)
                    return Spread(at, h);
                if (h.First - at is > 0 and < 0x40 and var head)
                    known[(int)head - ptr] = new Field { Name = "Length", Type = "System.Int32", Kind = Kind.Int32, Owner = "The array" };
                for (long k = 0; k < h.Count && h.First - at + k * h.Size < n; k++)
                    if (h.Name(k) is { } nm)
                        foreach (var f in h.Parts)
                            known.TryAdd((int)(h.First - at + k * h.Size) + f.Offset, Held.As(f, "[" + nm + "]" + (f.Name == "" ? "" : "." + f.Name)));
            }
            List<(int at, int size)> skip = null;
            if (known.Count == 0 && Engine != null && Engine.ClassAt(at) is var c and not 0)
            {
                var info = Engine.Get(c);
                skip = info.Skip;
                foreach (var f in Flat(info))
                    if (f.Via == 0 && !known.TryAdd(f.Offset, f) && f.Bit >= 0)
                    {
                        if (!bits.TryGetValue(f.Offset, out var l))
                            bits[f.Offset] = l = new();
                        l.Add(f);
                    }
            }
            if (known.Count == 0 && ObjectName(at) is { } own)
                foreach (var f in Own.Of(own))
                    known.TryAdd(f.Offset, f.ToField(own));
            for (int i = 0; i < n;)
            {
                if (skip != null && skip.FirstOrDefault(s => s.at == i) is { size: > 0 } no)
                {
                    i += no.size;
                    continue;
                }
                if (known.TryGetValue(i, out var f))
                {
                    var s = Known(at, b, i, n, f);
                    if (s != null)
                    {
                        o.Add(s);
                        if (f.Bit >= 0 && bits.TryGetValue(i, out var more))
                            foreach (var m in more)
                                if (Known(at, b, i, n, m) is { } t)
                                    o.Add(t);
                        i += s.Size;
                        continue;
                    }
                }
                int next = known.Keys.Concat(skip == null ? Array.Empty<int>() : skip.Select(s => s.at)).Where(k => k > i).DefaultIfEmpty(n).Min();
                var g = Guess(b, i, Math.Min(n, next) - i, ptr);
                o.Add(g);
                i += g.Size;
            }
            return o;
        }

        /// <summary>A list whose entries may each be something else, and lie anywhere: each by itself, however far it is.</summary>
        List<Slot> Spread(long at, Held h)
        {
            var o = new List<Slot>();
            for (long i = 0; i < Math.Min(h.Count, 1000); i++)
            {
                if (h.Name(i) is not { } name || h.Part(h.At(i)) is not { } f || h.At(i) + f.Offset is var spot && spot - at is < int.MinValue or > int.MaxValue || !p.TryRead(spot, 16, out var b))
                    continue;
                if (Known(spot, b, 0, 16, Held.As(f, "[" + name + "]", 0)) is not { } s)
                    continue;
                s.Offset = (int)(spot - at);
                s.Why = f.Type;
                o.Add(s);
            }
            return o;
        }

        /// <summary>Lists that are kept inside an object, by where their things are; read as such when that place is opened.</summary>
        readonly ConcurrentDictionary<long, (long at, Field f)> boxes = new();
        /// <summary>The list whose things start at an address, or whose object does.</summary>
        internal Held Box(long at)
        {
            try
            {
                if (boxes.TryGetValue(at, out var b) && Engine.Holds(b.at, b.f) is { } inside && inside.First == at)
                    return inside;
                return Engine?.Holds(at, null) is { } h && h.First >= at && h.First - at < 0x40 ? h : null;
            }
            catch (BadAddress) { return null; }
        }
        readonly ConcurrentDictionary<long, List<Field>> flat = new(); /// <summary>A class's fields as its objects have them, those of the structures inside included.</summary>
        public List<Field> Fields(long id)
        {
            List<Field> Now(long k) => Engine.Get(k) is { Fields: not null } c ? Flat(c).ToList() : new();
            return Engine is LuaView or JsView ? Now(id) : flat.GetOrAdd(id, Now); // there a table gets and loses fields at any time, and they move when it grows
        }
        Dictionary<string, long> named; long Named(string cls)
        {
            if (named == null)
            {
                var d = new Dictionary<string, long>();
                foreach (var c in Engine.Classes())
                    if (c.Name != null)
                        d.TryAdd(c.Name, c.Id);
                named = d;
            }
            return named.GetValueOrDefault(cls);
        }
        /// <summary>A class's fields, with a structure's own ones in its place: "place.x".</summary>
        IEnumerable<Field> Flat(ClassInfo c, int deep = 0)
        {
            foreach (var f in c.Fields.Where(f => !f.Static))
            {
                long id = f.Kind == Kind.Auto && f.Type != null && deep < 4 ? Named(f.Type) : 0;
                var parts = id != 0 && id != c.Id ? Engine.Get(id)?.Fields?.Where(x => !x.Static).ToList() : null;
                if (parts == null || parts.Count == 0)
                {
                    yield return f;
                    continue;
                }
                // some runtimes count a structure's own offsets as if it stood alone, with an object's two pointers in front
                int from = parts.Min(x => x.Offset);
                if (!Engine.Sharp || from != (Engine is NetView ? 1 : 2) * p.PtrSize)
                    from = 0; /* what stands before the fields of an object isn't there inside another one */
                foreach (var x in Flat(Engine.Get(id), deep + 1))
                    yield return new Field { Name = f.Name + "." + x.Name, Type = x.Type, Kind = x.Kind, Offset = f.Offset + x.Offset - from, Owner = f.Owner, Target = x.Target, Names = x.Names, Length = x.Length, Prop = x.Prop, Via = f.Via, Where = f.Where };
            }
        }
        Slot Known(long at, byte[] b, int i, int n, Field f)
        {
            if (f.Prop != 0 && i + 16 <= n && Engine.Holds(at + i, f) is { } h)
            {
                if (h.Count > 0)
                    boxes[h.First] = (at + i, f);
                int all = Math.Min(n - i, f.Type.StartsWith("Array") ? 16 : f.Length > 0 ? f.Length : 0x50);
                return new Slot { Offset = i, Size = all, Kind = Kind.Bytes, Look = Look.Object, Name = f.Name, Type = f.Type, Target = h.Count > 0 ? h.First : 0, Raw = b.AsSpan(i, all).ToArray(), Value = h.Key == null ? $"{h.Count:N0} in a row" : $"{h.All(100000).Count():N0} {(f.Type.StartsWith("Set") ? "in a set" : "by name")}", Why = $"{f.Owner} keeps a list here. Open it to see what it holds." };
            }
            if (f.Bit >= 0 && i < n)
                return new Slot { Offset = i, Size = 1, Kind = Kind.Byte, Field = f, Look = Look.Flag, Name = f.Name, Type = f.Type, Raw = new[] { b[i] }, Value = (b[i] >> f.Bit & 1) != 0 ? "true" : "false", Why = $"{f.Owner} declares {f.Name} as a switch: bit {f.Bit} of the byte at +{i:X}. Changing it leaves the others in that byte alone." };
            if (f.Prop != 0 && f.Kind == Kind.Bytes && i + f.Length <= n && Engine.Said(at + i, f) is { } told)
                return new Slot { Offset = i, Size = f.Length, Kind = Kind.Bytes, Field = f, Look = told.StartsWith('"') ? Look.Text : Look.Number, Name = f.Name, Type = f.Type, Raw = b.AsSpan(i, f.Length).ToArray(), Value = told, Why = $"{f.Owner} declares {f.Name} as {f.Type}, at +{i:X}." };
            if (f.Target != null && f.Kind == Kind.Bytes)
            {
                int len = Math.Min(Math.Max(1, f.Length), n - i);
                Own.Given[at + i] = f.Target;
                return new Slot { Offset = i, Size = len, Kind = Kind.Bytes, Look = Look.Object, Name = f.Name, Type = f.Target, Of = f.Target, Inside = true, Yours = true, Target = at + i, Raw = b.AsSpan(i, len).ToArray(), Value = $"{len:X} bytes, right here", Why = $"A {f.Target} that sits inside this one." };
            }
            int size = f.Kind == Kind.Auto ? 0 : f.Kind is Kind.Text or Kind.Bytes ? f.Length : Values.Size(f.Kind, p.PtrSize);
            if (size == 0 || i + size > n)
                return null;
            var raw = b.AsSpan(i, size).ToArray();
            if (f.Kind == Kind.Pointer && f.Target != null && (p.Is64 ? BitConverter.ToInt64(raw, 0) : BitConverter.ToUInt32(raw, 0)) is var to && Region(to) is { Code: false } && (Engine is null or CppView || Engine.ClassAt(to) == 0))
                Own.Given[to] = f.Target;
            var s = f.Kind == Kind.Pointer ? Link(i, raw) : new Slot { Offset = i, Size = size, Kind = f.Kind, Raw = raw, Value = f.Kind == Kind.Text ? "\"" + Values.Show(Kind.Text, raw) + "\"" : Values.Show(f.Kind, raw), Look = f.Kind == Kind.Text ? Look.Text : f.Kind is Kind.Float or Kind.Double ? Look.Real : f.Type is "bool" or "System.Boolean" or "BoolProperty" ? Look.Flag : Look.Number };
            s.Names = f.Names;
            if (f.Names != 0 && size <= 8 && Engine?.Word(f.Names, Whole(raw), size) is { } word)
                s.Value = word;
            s.Name = f.Name;
            s.Type = f.Type;
            s.Of = f.Target;
            s.Yours = f.Yours;
            s.Why = f.Yours ? $"You read this as {f.Type}, on every {f.Owner}." : $"{f.Owner} declares {f.Name} as {f.Type}, at +{i:X}.";
            return s;
        }

        static long Whole(byte[] b) => b.Length switch { 1 => b[0], 2 => BitConverter.ToInt16(b), 4 => BitConverter.ToInt32(b), 8 => BitConverter.ToInt64(b), _ => 0 };
        /// <summary>A value as it should be read: by its name when it is one of a list of names.</summary>
        public string Show(Field f, byte[] b) => f.Bit >= 0 && b.Length > 0 ? (b[0] >> f.Bit & 1) != 0 ? "true" : "false" : f.Kind == Kind.Pointer ? Link(0, b).Value : f.Names != 0 && Engine?.Word(f.Names, Whole(b), b.Length) is { } w ? w : Values.Show(f.Kind, b);
        /// <summary>What was typed, as a number when it is one of the names a value can have.</summary>
        public string Typed(long names, string text, int size)
        {
            if (names == 0 || Engine == null)
                return text;
            if (Engine.Valued(names, text.Trim()) is { } known)
                return known.ToString();
            foreach (long v in new[] { 0xFFFFFFFEL, 0xFFFFFFFDL, ~(1L << 47), ~(2L << 47) }.Concat(Enumerable.Range(0, 1024).Select(x => (long)x)))
                if (string.Equals(Engine.Word(names, v, size), text.Trim(), StringComparison.OrdinalIgnoreCase))
                    return (size == 4 ? (int)v : v).ToString();
            return text;
        }

        Slot Link(int i, byte[] raw)
        {
            long v = raw.Length == 8 ? BitConverter.ToInt64(raw, 0) : BitConverter.ToUInt32(raw, 0);
            var s = new Slot { Offset = i, Size = raw.Length, Kind = Kind.Pointer, Raw = raw, Look = Look.Pointer, Value = v == 0 ? "null" : v.ToString("X") };
            if (v == 0)
                return s;
            if (Engine != null)
            {
                v = Engine.Plain(v);
                if (Engine.Shown(v) is { } told)
                {
                    s.Look = told.look;
                    s.Value = told.text;
                    s.Target = v;
                    s.Why = told.look == Look.Text ? "Points to a text." : "Points to a function.";
                    return s;
                }
                if (Engine is not CppView && Engine.NameAt(v) is { } known)
                {
                    if (known == "System.String" && Sharp(v) is { } words)
                    {
                        s.Target = v;
                        s.Look = Look.Text;
                        s.Value = "\"" + words + "\"";
                        s.Why = "Points to a text.";
                        return s;
                    }
                    s.Target = v;
                    s.Look = Look.Object;
                    s.Value = known;
                    s.Why = $"Points to a {known}.";
                    return s;
                }
            }
            s.Target = v;
            var r = Region(v);
            if (r == null)
            {
                s.Target = 0;
                s.Look = Look.Number;
                return s;
            }
            if (Own.Given.TryGetValue(v, out var given) && Rtti(v) == null)
            {
                s.Look = Look.Object;
                s.Value = given;
                s.Why = $"Points to a {given}, a structure you named.";
                return s;
            }
            if (r.Code)
            {
                s.Look = Look.Code;
                s.Value = Place(v) ?? s.Value;
                s.Why = "Points into runnable code: a function.";
                return s;
            }
            var cls = Rtti(v);
            if (cls != null)
            {
                s.Look = Look.Class;
                s.Name = "vtable";
                s.Value = cls;
                s.Why = $"The list of {cls}'s virtual functions. C++ keeps a pointer to it at the start of every {cls}, which gives the class away.";
                return s;
            }
            var name = ObjectName(v);
            if (name != null)
            {
                s.Look = Look.Object;
                s.Value = name;
                s.Why = $"Points to a {name}.";
                return s;
            }
            var t = Words(v);
            if (t != null)
            {
                s.Look = Look.Text;
                s.Value = "\"" + t + "\"";
                s.Why = "Points to readable text.";
                return s;
            }
            s.Value = Place(v) ?? s.Value;
            s.Why = "Holds the address of other memory: a pointer. Open it to see what is there.";
            return s;
        }

        /// <summary>A C# text: its length, then its letters. Unity puts a lock before them that .NET keeps elsewhere.</summary>
        string Sharp(long at)
        {
            int head = p.PtrSize * (Engine is NetView ? 1 : 2);
            if (!p.TryRead(at + head, 4, out var b) || BitConverter.ToInt32(b) is var n && n is < 0 or > 0x1000000)
                return null;
            int show = Math.Min(n, 200);
            if (show == 0)
                return "";
            return p.TryRead(at + head + 4, show * 2, out var t) ? Encoding.Unicode.GetString(t).Replace("\n", "\\n") + (show < n ? "\u2026" : "") : null;
        }
        string Words(long at)
        {
            if (!p.TryRead(at, 8, out var h))
                return null;
            var b = new byte[96];
            int n = p.ReadSome(at, b, 96);
            int e = Run(b, 0, n, 1);
            if (e >= 4)
                return Encoding.ASCII.GetString(b, 0, e);
            e = Run(b, 0, n, 2);
            if (e >= 4)
                return Encoding.Unicode.GetString(b, 0, e * 2);
            e = Run(b, 0, n, 4);
            return e >= 3 ? Encoding.UTF32.GetString(b, 0, e * 4) : null;
        }
        /// <summary>How many printable characters start here, when a zero ends them (or they fill what was read).</summary>
        static int Run(byte[] b, int i, int n, int width)
        {
            int c = 0;
            for (; i + width <= n; i += width, c++)
            {
                if (b[i] == 0 && (width == 1 || b[i + 1] == 0) && (width < 4 || b[i + 2] == 0 && b[i + 3] == 0))
                    return c;
                if (b[i] < 0x20 || b[i] > 0x7E || width >= 2 && b[i + 1] != 0 || width == 4 && (b[i + 2] | b[i + 3]) != 0)
                    return 0;
            }
            return c;
        }

        Slot Guess(byte[] b, int i, int room, int ptr)
        {
            Slot Raw(int size, Kind k, Look l, string why)
            {
                var raw = b.AsSpan(i, size).ToArray();
                return new Slot { Offset = i, Size = size, Kind = k, Look = l, Raw = raw, Value = Values.Show(k, raw), Why = why };
            }
            Slot Words(int text)
            {
                int size = i % 4 == 0 ? Math.Min(room, (text + 4) & ~3) : Math.Min(room, text + 1);
                var raw = b.AsSpan(i, size).ToArray();
                return new Slot { Offset = i, Size = size, Kind = Kind.Text, Look = Look.Text, Raw = raw, Value = "\"" + Encoding.ASCII.GetString(b, i, text) + "\"", Why = "Readable text stored right here." };
            }
            int text = Run(b, i, i + room, 1);
            if (i % 4 != 0 && text >= 4)
                return Words(text);
            if (room < 4 || i % 4 != 0)
                return Raw(1, Kind.Byte, b[i] == 0 ? Look.Empty : Look.Number, "A single byte.");
            if (i % ptr == 0 && room >= ptr)
            {
                long v = ptr == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i);
                if (v > 0x10000 && v != 0xCDCDCDCD && v != 0x3F800000 && Region(v) != null && (ptr == 8 || v % 4 == 0))
                    return Link(i, b.AsSpan(i, ptr).ToArray());
            }
            // four letters can also be a tidy decimal number: 0.7 looks like "333?"
            float fl = BitConverter.ToSingle(b, i);
            if (text > 4 || text == 4 && !(Math.Abs(fl) is > 1e-3f and < 1e6f && fl.ToString("R", System.Globalization.CultureInfo.InvariantCulture).Length <= 6))
                return Words(text);
            // text can start in the middle of a word, right after a flag or two
            if (text == 0 && b[i] <= 1)
                for (int k = 1; k < 4 && i + k < i + room; k++)
                    if (b[i + k] > 1)
                    {
                        if (Run(b, i + k, i + room, 1) >= 5)
                            return Raw(1, Kind.Byte, b[i] == 0 ? Look.Empty : Look.Flag, "A single byte: 0 or 1, so probably a yes or no.");
                        break;
                    }
            int x = BitConverter.ToInt32(b, i);
            double d = room >= 8 && i % 8 == 0 ? BitConverter.ToDouble(b, i) : double.NaN;
            if (x == 0 && !(Math.Abs(d) is > 1e-3 and < 1e9))
                return Raw(4, Kind.Int32, Look.Empty, "Zero: unused, padding, or a value that is 0 right now.");
            if (Math.Abs(fl) is > 1e-4f and < 1e8f)
                return Raw(4, Kind.Float, Look.Real, $"These bytes make a tidy decimal number ({Values.Show(Kind.Float, b.AsSpan(i, 4))}); as a whole number they'd be {x}.");
            if (Math.Abs(d) is > 1e-3 and < 1e9 && (x & 0xFFF) == 0)
                return Raw(8, Kind.Double, Look.Real, "Eight bytes that make a tidy decimal number: a double.");
            return Raw(4, Kind.Int32, Look.Number, "Read as a whole number. Change its type if the value looks wrong.");
        }
    }
}
