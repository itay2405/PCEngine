using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PCEngine
{
    public sealed partial class Unreal
    {
        /// <summary>Where a function keeps its Blueprint instructions (a list of bytes), how long a name in them is, and whether vectors are made of doubles; 0 while nobody asked, -1 when this game has none.</summary>
        public int ScriptOff
        {
            get; private set;
        }
        public int ScriptName { get; private set; } = 12; public bool ScriptWide
        {
            get; private set;
        }
        public byte[] ScriptOf(long fn) => ScriptOff > 0 && p.TryRead(fn + ScriptOff, 12, out var b) && BitConverter.ToInt64(b, 0) is var at and > 0x10000 && BitConverter.ToInt32(b, 8) is var n and > 0 and < 1 << 22 && p.TryRead(at, n, out var c) ? c : null;
        public long ScriptAt(long fn) => p.ReadPtr(fn + ScriptOff);
        /// <summary>Every list of instructions ends in the same byte (53), which finds the place; which way of writing them the game uses shows by all of them being readable to the end.</summary>
        public void FindScripts(List<long> fns)
        {
            if (ScriptOff != 0)
                return;
            int best = 0, most = 0;
            for (int off = ChildrenOff + 8; off <= ChildrenOff + 0x48; off += 8)
            {
                int n = 0;
                foreach (long f in fns.Take(4000))
                    if (p.TryRead(f + off, 16, out var b) && BitConverter.ToInt64(b, 0) is var at and > 0x10000 && BitConverter.ToInt32(b, 8) is var many and > 1 and < 1 << 22 && BitConverter.ToInt32(b, 12) >= many && p.TryRead(at + many - 1, 1, out var end) && end[0] == 0x53)
                        n++;
                if (n > most)
                {
                    most = n;
                    best = off;
                }
            }
            if (most < 3)
            {
                ScriptOff = -1;
                return;
            }
            ScriptOff = best;
            var some = fns.Select(ScriptOf).Where(c => c != null && c.Length > 40).Take(300).ToList();
            int top = -1;
            foreach (int name in new[] { 12, 8 })
                foreach (bool wide in new[] { false, true })
                {
                    int ok = some.Count(c => { try { UnrealView.Kismet.All(c, name, wide); return true; } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException) { return false; } });
                    if (ok > top)
                    {
                        top = ok;
                        ScriptName = name;
                        ScriptWide = wide;
                    }
                }
        }
        /// <summary>A name with the number behind it, as the instructions tell variables apart.</summary>
        public string FullName(long f)
        {
            var b = p.Read(f + FieldNameOff, 8);
            int n = BitConverter.ToInt32(b, 4);
            return Name(BitConverter.ToInt32(b, 0)) + (n is > 0 and < 1 << 20 ? "_" + (n - 1) : "");
        }
    }

    /// <summary>
    /// What was drawn in Blueprints. It runs as small instructions that carry pointers to the variables and functions they use, so it reads back as text: conditions and loops out of the jumps, values where they are used,
    /// every event with what it does. Numbers and yes or no can be changed and lines switched off, right where the instructions are.
    /// </summary>
    public sealed partial class UnrealView
    {
        /// <summary>One instruction with the ones that belong to it.</summary>
        internal sealed class Kismet
        {
            public int At, End, To = -1; public byte Op; public string T; public long P; public double N; /* distances in it that change when something before them grows: from the start of the script, or from behind themselves */ public List<(int at, bool from)> Far; public List<Kismet> A = new(); public IEnumerable<Kismet> All()
            {
                yield return this;
                foreach (var a in A)
                    foreach (var x in a.All())
                        yield return x;
            }
            public static List<Kismet> All(byte[] c, int name, bool wide)
            {
                var r = new Bytes { C = c, Name = name, Wide = wide };
                var o = new List<Kismet>();
                while (r.I < c.Length)
                {
                    o.Add(r.Read());
                    if (o[^1].Op == 0x53 && r.I != c.Length)
                        throw new FormatException("ends too early");
                }
                if (o.Count == 0 || o[^1].Op != 0x53)
                    throw new FormatException("doesn't end");
                return o;
            }

            /// <summary>One value by itself.</summary>
            public static Kismet One(byte[] c, int name, bool wide) => new Bytes { C = c, Name = name, Wide = wide }.Read();
            sealed class Bytes
            {
                public byte[] C; public int I, Name; public bool Wide; int deep; int I4()
                {
                    int v = BitConverter.ToInt32(C, I);
                    I += 4;
                    return v;
                }
                long P8()
                {
                    long v = BitConverter.ToInt64(C, I);
                    I += 8;
                    return v is 0 or > 0x10000 and < 0x7FFFFFFFFFFF ? v : throw new FormatException("a pointer is missing");
                }
                string Id()
                {
                    int i = BitConverter.ToInt32(C, I), n = BitConverter.ToInt32(C, I + Name - 4);
                    I += Name;
                    return i + ":" + n;
                }
                double Real()
                {
                    double v = Wide ? BitConverter.ToDouble(C, I) : BitConverter.ToSingle(C, I);
                    I += Wide ? 8 : 4;
                    return v;
                }
                public Kismet Read()
                {
                    if (++deep > 200)
                        throw new FormatException("too deep");
                    var o = new Kismet { At = I, Op = C[I++] };
                    void One() => o.A.Add(Read());
                    void Until(byte end)
                    {
                        while (C[I] != end)
                            One();
                        I++;
                    }
                    switch (o.Op)
                    {
                        case 0x00:
                        case 0x01:
                        case 0x02:
                        case 0x48:
                        case 0x6C:
                        case 0x33:
                            o.P = P8();
                            break;
                        case 0x04:
                        case 0x51:
                        case 0x5D:
                        case 0x67:
                        case 0x6D:
                        case 0x4E:
                        case 0x4F:
                        case 0x72:
                            One();
                            break;
                        case 0x06:
                        case 0x4C:
                        case 0x5B:
                            o.To = I4();
                            break;
                        case 0x18:
                            o.Far = new() { (I, true) };
                            o.To = I4();
                            One();
                            break;
                        case 0x07:
                            o.To = I4();
                            One();
                            break;
                        case 0x09:
                            I += 3;
                            One();
                            break;
                        case 0x0B:
                        case 0x15:
                        case 0x16:
                        case 0x17:
                        case 0x25:
                        case 0x26:
                        case 0x27:
                        case 0x28:
                        case 0x2A:
                        case 0x2D:
                        case 0x30:
                        case 0x32:
                        case 0x3A:
                        case 0x3C:
                        case 0x3E:
                        case 0x40:
                        case 0x4D:
                        case 0x50:
                        case 0x53:
                        case 0x5A:
                        case 0x5E:
                        case 0x66:
                            break;
                        case 0x0C:
                            I4();
                            break;
                        case 0x0F:
                            o.P = P8();
                            One();
                            One();
                            break;
                        case 0x11:
                            o.P = P8();
                            o.N = C[I++];
                            break;
                        case 0x14:
                        case 0x43:
                        case 0x44:
                        case 0x5C:
                        case 0x5F:
                        case 0x60:
                        case 0x62:
                        case 0x6B:
                            One();
                            One();
                            break;
                        case 0x64:
                            o.P = P8();
                            One();
                            break;
                        case 0x12:
                        case 0x19:
                        case 0x1A:
                            {
                                One();
                                o.Far = new() { (I, false) };
                                int n = I4();
                                P8();
                                int from = I;
                                One();
                                if (I - from != n)
                                    throw new FormatException("a distance is wrong");
                                break;
                            }
                        case 0x13:
                        case 0x2E:
                        case 0x42:
                        case 0x52:
                        case 0x54:
                        case 0x55:
                            o.P = P8();
                            One();
                            break;
                        case 0x38:
                            o.N = C[I++];
                            One();
                            break;
                        case 0x1B:
                        case 0x45:
                            o.T = Id();
                            Until(0x16);
                            break;
                        case 0x1C:
                        case 0x46:
                        case 0x68:
                            o.P = P8();
                            Until(0x16);
                            break;
                        case 0x63:
                            o.P = P8();
                            One();
                            Until(0x16);
                            break;
                        case 0x1D:
                            o.N = I4();
                            break;
                        case 0x1E:
                            o.N = BitConverter.ToSingle(C, I);
                            I += 4;
                            break;
                        case 0x37:
                            o.N = BitConverter.ToDouble(C, I);
                            I += 8;
                            break;
                        case 0x24:
                        case 0x2C:
                            o.N = C[I++];
                            break;
                        case 0x20:
                            o.P = P8();
                            break;
                        case 0x21:
                        case 0x4B:
                            o.T = Id();
                            break;
                        case 0x35:
                        case 0x36:
                            o.T = o.Op == 0x35 ? BitConverter.ToInt64(C, I).ToString() : BitConverter.ToUInt64(C, I).ToString();
                            I += 8;
                            break;
                        case 0x1F:
                            {
                                int e = Array.IndexOf(C, (byte)0, I);
                                if (e < 0)
                                    throw new FormatException("a text without end");
                                o.T = Encoding.Latin1.GetString(C, I, e - I);
                                I = e + 1;
                                break;
                            }
                        case 0x34:
                            {
                                int e = I;
                                while (C[e] != 0 || C[e + 1] != 0)
                                    e += 2;
                                o.T = Encoding.Unicode.GetString(C, I, e - I);
                                I = e + 2;
                                break;
                            }
                        case 0x22:
                        case 0x23:
                        case 0x41:
                        case 0x2B:
                            {
                                bool w = Wide;
                                if (o.Op == 0x41)
                                    Wide = false;
                                for (int k = o.Op == 0x2B ? 10 : 3; k > 0; k--)
                                {
                                    int at = I;
                                    o.A.Add(new Kismet { Op = (byte)(Wide ? 0xF3 : 0xF2), At = at, N = Real(), End = I });
                                }
                                Wide = w;
                                break;
                            }
                        case 0x29:
                            {
                                int kind = C[I++];
                                o.N = kind;
                                if (kind == 4)
                                    P8();
                                for (int k = kind switch
                                {
                                    0 => 0,
                                    1 => 3,
                                    2 or 3 => 1,
                                    4 => 2,
                                    _ => throw new FormatException("a text of another kind")
                                }; k > 0; k--)
                                    One();
                                break;
                            }
                        case 0x2F:
                            o.P = P8();
                            I4();
                            Until(0x30);
                            break;
                        case 0x31:
                            One();
                            Until(0x32);
                            break;
                        case 0x39:
                            One();
                            I4();
                            Until(0x3A);
                            break;
                        case 0x3B:
                            One();
                            I4();
                            Until(0x3C);
                            break;
                        case 0x3D:
                            P8();
                            I4();
                            Until(0x3E);
                            break;
                        case 0x3F:
                            P8();
                            P8();
                            I4();
                            Until(0x40);
                            break;
                        case 0x65:
                            P8();
                            I4();
                            Until(0x66);
                            break;
                        case 0x61:
                            o.T = Id();
                            One();
                            One();
                            break;
                        case 0x6A:
                            if (C[I++] == 4)
                                Id();
                            break;
                        case 0x70:
                            I4();
                            I4();
                            break;
                        case 0x71:
                            I4();
                            I++;
                            break;
                        case 0x69:
                            {
                                int n = BitConverter.ToUInt16(C, I);
                                I += 2;
                                o.Far = new() { (I, true) };
                                int end = I4();
                                One();
                                for (int k = 0; k < n; k++)
                                {
                                    One();
                                    o.Far.Add((I, true));
                                    int next = I4();
                                    One();
                                    if (I != next)
                                        throw new FormatException("a distance is wrong");
                                }
                                One();
                                if (I != end)
                                    throw new FormatException("a distance is wrong");
                                break;
                            }
                        default:
                            throw new FormatException($"instruction {o.Op:X2} isn't known");
                    }
                    o.End = I;
                    deep--;
                    return o;
                }
            }
            public static string Said(double v)
            {
                var s = ((float)v).ToString("R", CultureInfo.InvariantCulture);
                return s.Contains('.') || s.Contains('E') || !double.IsFinite(v) ? s : s + ".0";
            }
        }

        enum Spot_
        {
            Int, Real, Yes, Byte, Name, Text, Word, Sign, Ask, Line
        } /// <summary>A place in the text that can change: which instruction it stands for, the list its word is from, whether it is told the other way round, and for a line what else is part of it.</summary>
        sealed class Place
        {
            public int From, Size, Op, End; public Spot_ What; public long Fn, Among; public bool Not; public int[] With; /* the end of another place */ public Place Of;
        }
        /// <summary>A piece of text, how strongly it holds together (14: needs no brackets anywhere), and what in it can change.</summary>
        sealed class Said_
        {
            public int Tight = 14; /* a comparison the other way round */ public Func<Said_> Not; public readonly List<(string text, Place spot)> Bits = new(); public Said_ Add(string t)
            {
                Bits.Add((t, null));
                return this;
            }
            public Said_ Add(Said_ e)
            {
                Bits.AddRange(e.Bits);
                return this;
            }
            public Said_ Held(Said_ e, int least) => e.Tight < least ? Add("(").Add(e).Add(")") : Add(e); public override string ToString() => string.Concat(Bits.Select(b => b.text));
        }
        sealed class Fun
        {
            public long At, Owner; public string Name; public long Flags; public List<(long f, long flags, int off, int size, string type)> Takes; public long Back; public bool Pure => (Flags & 0x50000000) != 0; public bool Static => (Flags & 0x2000) != 0;
        }
        readonly ConcurrentDictionary<long, Fun> funs = new(); Fun FunOf(long f) => funs.GetOrAdd(f, _ => { var v = U.Values(f); return new Fun { At = f, Owner = U.OuterOf(f), Name = U.NameOf(f) ?? "?", Flags = U.FlagsOf(f), Takes = v.Where(x => (x.flags & 0x400) == 0).ToList(), Back = v.FirstOrDefault(x => (x.flags & 0x400) != 0).f }; });
        readonly ConcurrentDictionary<long, Dictionary<string, long>> own = new(); /// <summary>The function a class answers a name with: its own, or the nearest one above.</summary>
        long Reached(long cls, string name)
        {
            for (int n = 0; cls != 0 && n < 64; cls = U.SuperOf(cls), n++)
                if (own.GetOrAdd(cls, c => { var o = new Dictionary<string, long>(); foreach (long f in U.Functions(c)) if (U.NameOf(f) is { } w) o.TryAdd(w, f); return o; }).TryGetValue(name, out long at))
                    return at;
            return 0;
        }
        readonly ConcurrentDictionary<long, long> classFor = new(); /// <summary>The class of the object a variable leads to, 0 for other variables.</summary>
        long Leads(long f) => f == 0 ? 0 : classFor.GetOrAdd(f, _ => U.FieldType(f) is "ObjectProperty" or "ObjectPtrProperty" or "WeakObjectProperty" or "SoftObjectProperty" or "InterfaceProperty" or "ClassProperty" && p.ReadPtr(f + U.PropInnerOff) is var c && c > 0x10000 && U.IsObject(c) ? c : 0);
        Dictionary<string, List<long>> byWord; List<(long cls, long fn)> drawn; /// <summary>Every function of the game that has instructions, with its class.</summary>
        List<(long cls, long fn)> Drawn()
        {
            lock (gate)
            {
                if (drawn != null)
                    return drawn;
                var o = new List<(long, long)>();
                var words = new Dictionary<string, List<long>>();
                var every = new List<(long c, long f)>();
                foreach (long c in U.AllClasses())
                    try
                    {
                        foreach (long f in U.Functions(c))
                            every.Add((c, f));
                    }
                    catch (BadAddress) { }
                U.FindScripts(every.Where(x => !U.IsNative(x.f)).Select(x => x.f).ToList());
                foreach (var (c, f) in every)
                    try
                    {
                        if (U.NameOf(f) is { } n)
                        {
                            if (!words.TryGetValue(n, out var l))
                                words[n] = l = new();
                            l.Add(f);
                        }
                        if (U.ScriptOff > 0 && !U.IsNative(f) && p.I32(f + U.ScriptOff + 8) > 1)
                            o.Add((c, f));
                    }
                    catch (BadAddress) { }
                byWord = words;
                return drawn = o;
            }
        }
        string Words(string id)
        {
            int cut = id.IndexOf(':');
            int n = int.Parse(id[(cut + 1)..]);
            return (U.Name(int.Parse(id[..cut])) ?? "?") + (n is > 0 and < 1 << 20 ? "_" + (n - 1) : "");
        }
        static string Plainly(string n) => Regex.IsMatch(n, @"^\w+$") ? n : "`" + n + "`"; static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
        readonly ConcurrentDictionary<long, string> kindOf = new(); string TypeText(long f) => kindOf.GetOrAdd(f, _ => { var t = U.FieldType(f) ?? "?"; return t is "ArrayProperty" or "MapProperty" or "SetProperty" ? Plain(f) : t is "NameProperty" ? "Name" : t is "TextProperty" ? "Text" : GameMethod.Short(TypeOf(f, t).type); });
        readonly ConcurrentDictionary<long, string> called = new(); string Var(long f) => f == 0 ? "nothing" : called.GetOrAdd(f, _ => U.FullName(f)); long ListAt(long f) => f == 0 ? 0 : EnumOf(f, U.FieldType(f)); /* the list a list's own entries are named in */ readonly ConcurrentDictionary<(long, int), long> within = new(); long ListIn(long f, int part) => f == 0 ? 0 : within.GetOrAdd((f, part), _ => Inner(f) is var l && part < l.Count ? ListAt(l[part]) : 0);

        /// <summary>Reads one function back.</summary>
        sealed class Drawing
        {
            readonly Edit edit; readonly UnrealView v; readonly Fun f; readonly Fun[] frame; readonly byte[] c; readonly Dictionary<int, Kismet> at = new(); readonly Dictionary<long, HashSet<int>> reads = new(); readonly Dictionary<long, int> writes = new(); readonly HashSet<long> outs = new(); public readonly List<(int deep, Said_ text, Place line)> Lines = new(); /* what the numbers of a stub are called in the function that does the work */ readonly Dictionary<long, string> alias = new(); readonly Dictionary<long, string> says = new(); readonly HashSet<string> taken = new(); readonly HashSet<long> declared = new(); /* statements that were written */ public readonly HashSet<int> Seen = new(); public List<Kismet> Code;
            Dictionary<Kismet, Kismet> put = new(); // what stands where it is used, in the stretch that is being written
            public Drawing(UnrealView v, Fun f, byte[] c, Edit edit, params Fun[] frame)
            {
                this.edit = edit;
                this.v = v;
                this.f = f;
                this.c = c;
                this.frame = frame;
                Code = Kismet.All(c, v.U.ScriptName, v.U.ScriptWide);
                if (edit?.Says.Count > 0)
                    foreach (var y in Code.SelectMany(s => s.All()))
                        if (edit.Says.TryGetValue(y.At, out var now))
                            v.Put(y, now);
                foreach (var s in Code)
                {
                    at[s.At] = s;
                    Reach(s, f.Owner);
                    foreach (var (n, how) in Uses(s))
                    {
                        if ((how & 1) != 0)
                        {
                            if (!reads.TryGetValue(n.P, out var l))
                                reads[n.P] = l = new();
                            l.Add(n.At);
                        }
                        if ((how & 2) != 0)
                            writes[n.P] = writes.GetValueOrDefault(n.P) + 1;
                        if (how == 3)
                            outs.Add(n.P);
                    }
                    if (s.Op == 0x64)
                        writes[s.P] = writes.GetValueOrDefault(s.P) + 1;
                }
                foreach (var g in frame.Append(f))
                    foreach (var t in g.Takes)
                    {
                        declared.Add(t.f);
                        near.Add(Plainly(v.Var(t.f)));
                    }
                foreach (long x in v.U.Fields(f.At))
                    near.Add(Plainly(v.Var(x)));
            }
            /* the names of its own variables: one of the object that is called the same needs to say so */
            readonly HashSet<string> near = new(); static bool Lets(Kismet s) => s.Op is 0x0F or 0x14 or 0x43 or 0x44 or 0x5F or 0x60; static bool Local(Kismet e) => e.Op is 0x00 or 0x48;
            /// <summary>Finds the function behind every call by name, from the class of the object it is asked of. Answers what class of object an expression gives, 0 when it can't be told.</summary>
            long Reach(Kismet s, long self)
            {
                switch (s.Op)
                {
                    case 0x00:
                    case 0x01:
                    case 0x02:
                    case 0x48:
                    case 0x6C:
                        return v.Leads(s.P);
                    case 0x42:
                        Reach(s.A[0], self);
                        return v.Leads(s.P);
                    case 0x17:
                        return f.Owner;
                    case 0x20:
                        {
                            if (s.P == 0)
                                return 0;
                            long k = v.U.ClassOf(s.P);
                            return v.U.NameOf(k)?.EndsWith("Class") == true ? s.P : k;
                        }
                    case 0x13:
                    case 0x2E:
                    case 0x52:
                    case 0x54:
                    case 0x55:
                        Reach(s.A[0], self);
                        return s.P;
                    case 0x12:
                    case 0x19:
                    case 0x1A:
                        return Reach(s.A[1], Reach(s.A[0], self));
                    case 0x51:
                    case 0x38:
                        return Reach(s.A[0], self);
                    case 0x1B:
                    case 0x45:
                    case 0x1C:
                    case 0x46:
                    case 0x68:
                        {
                            foreach (var a in s.A)
                                Reach(a, f.Owner);
                            if (s.Op is 0x1B or 0x45 && self != 0)
                                s.P = v.Reached(self, v.U.Name(int.Parse(s.T[..s.T.IndexOf(':')])) ?? "");
                            if (Gets(s) is not { Back: not 0 } g)
                                return 0;
                            long gives = v.Leads(g.Back); // "give me the one of this class" gives one of this class
                            if (gives != 0)
                                foreach (var a in s.A)
                                    if (a.Op == 0x20 && a.P != 0 && v.U.NameOf(v.U.ClassOf(a.P))?.EndsWith("Class") == true && v.U.IsA(a.P, gives))
                                        return a.P;
                            return gives;
                        }
                    default:
                        foreach (var a in s.A)
                            Reach(a, f.Owner);
                        return 0;
                }
            }
            /// <summary>The own variables a statement reads (1), writes (2), or hands to something that may do both (3).</summary>
            List<(Kismet n, int how)> Uses(Kismet s)
            {
                var o = new List<(Kismet, int)>();
                void Go(Kismet e, int how)
                {
                    if (Local(e))
                    {
                        o.Add((e, how));
                        return;
                    }
                    if (Lets(e))
                    {
                        Go(e.A[1], 1);
                        Go(e.A[0], 2);
                        return;
                    }
                    if (e.Op == 0x61)
                    {
                        Go(e.A[1], 1);
                        Go(e.A[0], 2);
                        return;
                    }
                    if (e.Op is 0x31 or 0x39 or 0x3B)
                    {
                        foreach (var a in e.A.Skip(1))
                            Go(a, 1);
                        Go(e.A[0], 2);
                        return;
                    }
                    if (e.Op is 0x5C or 0x62 or 0x5D)
                    {
                        foreach (var a in e.A.Skip(1))
                            Go(a, 1);
                        Go(e.A[0], 3);
                        return;
                    }
                    if (e.Op is 0x42 or 0x6B)
                    {
                        Go(e.A[0], how == 2 ? 3 : how);
                        foreach (var a in e.A.Skip(1))
                            Go(a, 1);
                        return;
                    }
                    if (e.Op is 0x12 or 0x19 or 0x1A)
                    {
                        Go(e.A[0], 1);
                        Go(e.A[1], how);
                        return;
                    }
                    if (e.Op is 0x1B or 0x1C or 0x45 or 0x46 or 0x68 or 0x63)
                    {
                        var g = e.Op == 0x63 ? e.P == 0 ? null : v.FunOf(e.P) : Gets(e);
                        int skip = e.Op == 0x63 ? 1 : 0;
                        for (int i = 0; i < e.A.Count; i++)
                        {
                            bool gives = i >= skip && (g == null || i - skip >= g.Takes.Count || Out(g.Takes[i - skip].flags));
                            if (gives && g != null && i - skip < g.Takes.Count && Local(e.A[i]))
                                given.TryAdd(e.A[i].P, v.Var(g.Takes[i - skip].f));
                            Go(e.A[i], gives ? 3 : 1);
                        }
                        return;
                    }
                    foreach (var a in e.A)
                        Go(a, 1);
                }
                Go(s, 1);
                return o;
            }
            readonly Dictionary<long, string> given = new(); // what the function that fills a variable calls it
            /* given back to the caller, and not only looked at */
            static bool Out(long flags) => (flags & 0x100) != 0 && (flags & 2) == 0;
            Fun Gets(Kismet s)
            {
                if (s.Op is not (0x1B or 0x1C or 0x45 or 0x46 or 0x68))
                    return null;
                if (s.P != 0)
                    return v.FunOf(s.P);
                if (s.T == null || !v.byWord.TryGetValue(v.U.Name(int.Parse(s.T[..s.T.IndexOf(':')])) ?? "", out var l))
                    return null;
                var a = v.FunOf(l[0]);
                return l.Count == 1 || l.Skip(1).Take(20).Select(v.FunOf).All(b => b.Takes.Count == a.Takes.Count && b.Takes.Zip(a.Takes).All(q => Out(q.First.flags) == Out(q.Second.flags))) ? a : null;
            }
            static bool Acts2(Kismet s) => s.Op is 0x1B or 0x1C or 0x45 or 0x46 or 0x68 or 0x63; bool Acts(Kismet s) => s.Op == 0x63 || s.Op is 0x1B or 0x1C or 0x45 or 0x46 or 0x68 && Gets(s)?.Pure != true;

            // ---- names ----

            string Name(long x)
            {
                if (alias.TryGetValue(x, out var a))
                    return a;
                if (says.TryGetValue(x, out var s))
                    return s;
                var full = v.Var(x);
                if (!Passing(full))
                {
                    taken.Add(full);
                    return says[x] = Plainly(full);
                }
                var n = Regex.Replace(full, @"_\d+$", "");
                if (Regex.Match(n, @"^Temp_[a-zA-Z0-9]+?_(\w+?)_?Variable$") is { Success: true } m && m.Groups[1].Value != "Variable")
                    n = m.Groups[1].Value == "True_if_break_was_hit" ? "stopped" : m.Groups[1].Value.Replace("_", "");
                else if (n.StartsWith("Temp_"))
                    n = "temp";
                else if (given.TryGetValue(x, out var g) && g.Length > 1)
                    n = g;
                else
                {
                    n = Regex.Replace(n, @"^(CallFunc|K2Node_(Custom|Component|Input\w*?)?(Bound)?Event|K2Node)_", "");
                    n = Regex.Replace(n, @"_ReturnValue$", "");
                    n = Regex.Replace(n, @"^K2_", "");
                    if (Regex.Match(n, "^(Add|Subtract|Multiply|Divide|Concat|Less|LessEqual|Greater|GreaterEqual|EqualEqual|NotEqual|BooleanAND|BooleanOR|Not|Percent|Conv)_[A-Za-z0-9]+$") is { Success: true } sum)
                        n = sum.Groups[1].Value switch
                        {
                            "Add" => "sum",
                            "Subtract" => "difference",
                            "Multiply" => "product",
                            "Divide" => "ratio",
                            "Percent" => "remainder",
                            "Concat" => "joined",
                            "Conv" => "converted",
                            _ => "test"
                        };
                    n = Regex.Replace(n, @"^Get(?=[A-Z])", "");
                    n = Regex.Replace(n, @"^DynamicCast_As(?=\w)", "As");
                    n = Regex.Replace(n, @"^MakeStruct_|^CreateDelegate_|^Select_|^Make(Array|Map|Set|Variable)_", "");
                }
                n = Regex.Replace(n, @"\W", "_");
                if (n.Length == 0 || char.IsDigit(n[0]))
                    n = "_" + n;
                if (n.Length > 1 && char.IsUpper(n[0]) && !char.IsUpper(n[1]))
                    n = char.ToLowerInvariant(n[0]) + n[1..];
                if (n is "this" or "null" or "true" or "false" or "return" or "out" or "wait" or "after" or "in" or "if" or "else")
                    n += "_";
                var one = n;
                for (int i = 2; !taken.Add(n); i++)
                    n = one + "_" + i;
                return says[x] = n;
            }
            static bool Passing(string n) => n.StartsWith("CallFunc_") || n.StartsWith("K2Node_") || n.StartsWith("Temp_");

            // ---- values ----

            static Said_ T(string s) => new Said_().Add(s); Said_ Mark(Kismet e, Spot_ what, string s)
            {
                var o = new Said_();
                if (s.StartsWith('-'))
                    o.Tight = 12;
                o.Bits.Add((s, new()
                {
                    Op = e.At,
                    End = e.End,
                    What = what,
                    Fn = f.At
                }));
                return o;
            }
            /// <summary>The list of names a value is one of.</summary>
            long Among(Kismet e) => e.Op switch { 0x00 or 0x01 or 0x02 or 0x48 or 0x6C => put.TryGetValue(e, out var by) && Among(by) is var b and not 0 ? b : v.ListAt(e.P), 0x42 => v.ListAt(e.P), 0x19 or 0x1A or 0x12 => Among(e.A[1]), 0x1C or 0x46 or 0x68 or 0x1B or 0x45 => Gets(e) is { Back: not 0 } g ? v.ListAt(g.Back) : 0, _ => 0 };
            public static readonly Dictionary<string, (string sign, int tight)> signs = new() { ["Add"] = ("+", 10), ["Concat"] = ("+", 10), ["Subtract"] = ("-", 10), ["Multiply"] = ("*", 11), ["Divide"] = ("/", 11), ["Percent"] = ("%", 11), ["Less"] = ("<", 8), ["LessEqual"] = ("<=", 8), ["Greater"] = (">", 8), ["GreaterEqual"] = (">=", 8), ["EqualEqual"] = ("==", 7), ["NotEqual"] = ("!=", 7), ["BooleanAND"] = ("&&", 3), ["BooleanOR"] = ("||", 2), ["BooleanXOR"] = ("^", 5), ["And"] = ("&", 6), ["Or"] = ("|", 4), ["Xor"] = ("^", 5) };
            Said_ E(Kismet e, long among = 0, bool member = false)
            {
                var no = CultureInfo.InvariantCulture;
                switch (e.Op)
                {
                    case 0x00:
                    case 0x48:
                        return put.TryGetValue(e, out var by) ? E(by, among) : T(Name(e.P));
                    case 0xF1:
                        return new Said_().Held(E(e.A[0]), 14).Add("." + Plainly(v.Words(e.T)));
                    case 0x01:
                    case 0x02:
                    case 0x6C:
                        {
                            var n = Name(e.P);
                            return T(!member && near.Contains(n) ? "this." + n : n);
                        }
                    case 0x33:
                        return T(Name(e.P));
                    case 0x17:
                        return T("this");
                    case 0x0B:
                        return T("");
                    case 0x2A:
                    case 0x2D:
                        return T("null");
                    case 0x27:
                        return Mark(e, Spot_.Yes, "true");
                    case 0x28:
                        return Mark(e, Spot_.Yes, "false");
                    case 0x11:
                        return T(e.N != 0 ? "true" : "false");
                    case 0x25:
                        return Mark(e, Spot_.Int, "0");
                    case 0x26:
                        return Mark(e, Spot_.Int, "1");
                    case 0x1D:
                        return Mark(e, Spot_.Int, ((int)e.N).ToString());
                    case 0x1E:
                        return Mark(e, Spot_.Real, Kismet.Said(e.N));
                    case 0x37:
                        {
                            var s = e.N.ToString("R", no);
                            return Mark(e, Spot_.Real, s.Contains('.') || s.Contains('E') || !double.IsFinite(e.N) ? s : s + ".0");
                        }
                    case 0x24:
                    case 0x2C:
                        {
                            if (among != 0 && v.ListOf(among).GetValueOrDefault((long)e.N) is { } w)
                            {
                                var o = Mark(e, Spot_.Word, GameMethod.Short(v.U.NameOf(among) ?? "") + "." + Plainly(w));
                                o.Bits[0].spot.Among = among;
                                return o;
                            }
                            return Mark(e, Spot_.Byte, ((int)e.N).ToString());
                        }
                    case 0x35:
                    case 0x36:
                        return Mark(e, Spot_.Int, e.T);
                    case 0x1F:
                    case 0x34:
                        return Mark(e, Spot_.Text, Quote(e.T));
                    case 0x21:
                        return Mark(e, Spot_.Name, "'" + v.Words(e.T) + "'");
                    case 0x4B:
                        return T("'" + v.Words(e.T) + "'");
                    case 0x22:
                        return List(T("Rotator("), e.A, ")");
                    case 0x23:
                    case 0x41:
                        return List(T("Vector("), e.A, ")");
                    case 0x2B:
                        return List(T("Transform("), e.A, ")");
                    case 0xF2:
                    case 0xF3:
                        return Mark(e, Spot_.Real, Kismet.Said(e.N));
                    case 0x20:
                        return T(Object(e.P));
                    case 0x29:
                        return e.N == 0 ? T("\"\"") : E(e.A[(int)e.N == 4 ? 1 : 0]);
                    case 0x5B:
                        return T($"at_{e.To:X}");
                    case 0x2F:
                        {
                            var o = T(GameMethod.Short(v.U.NameOf(e.P) ?? "") + "(");
                            return List(o, e.A, ")");
                        }
                    case 0x3D:
                    case 0x65:
                        return List(T("["), e.A, "]");
                    case 0x3F:
                        {
                            var o = T("{");
                            for (int i = 0; i + 1 < e.A.Count; i += 2)
                                o.Add(i > 0 ? ", " : " ").Add(E(e.A[i])).Add(": ").Add(E(e.A[i + 1]));
                            return o.Add(" }");
                        }
                    case 0x13:
                    case 0x2E:
                    case 0x52:
                    case 0x54:
                    case 0x55:
                        return T($"Cast<{Plainly(v.U.NameOf(e.P) ?? "?")}>(").Add(E(e.A[0])).Add(")");
                    case 0x38:
                    case 0x51:
                    case 0x67:
                    case 0x6D:
                        return E(e.A[0], among);
                    case 0x18:
                        return E(e.A[0]);
                    case 0x42:
                        return new Said_().Held(E(e.A[0]), 14).Add("." + Plainly(Field(v.Var(e.P))));
                    case 0x6B:
                        return new Said_().Held(E(e.A[0]), 14).Add("[").Add(E(e.A[1])).Add("]");
                    case 0x12:
                    case 0x19:
                    case 0x1A:
                        {
                            var who = e.A[0];
                            while (Local(who) && put.TryGetValue(who, out var w))
                                who = w;
                            if (who.Op == 0x17)
                                return E(e.A[1], among);
                            if (who.Op == 0x20 && v.U.NameOf(who.P) is { } n && n.StartsWith("Default__"))
                                return Gets(e.A[1]) is { } g && Known(g, e.A[1]) is { } known ? known : T(Plainly(n[9..]) + ".").Add(E(e.A[1], among));
                            return new Said_().Held(E(who), 14).Add(".").Add(E(e.A[1], among, true));
                        }
                    case 0x1B:
                    case 0x1C:
                    case 0x45:
                    case 0x46:
                    case 0x68:
                        {
                            var g = Gets(e);
                            if (g != null && Known(g, e) is { } known)
                                return known;
                            var name = e.T != null ? Plainly(v.Words(e.T)) : Plainly(g?.Name ?? "?"); /* a parent's version of itself */
                            if (e.Op is 0x1C or 0x46 && g != null && !g.Static && !member && g.Name == f.Name && g.At != f.At)
                                name = "super." + name;
                            else if (g is { Static: true } && e.Op == 0x68)
                                name = Plainly(v.U.NameOf(g.Owner) ?? "?") + "." + name;
                            return Call(name, g, e.A);
                        }
                    case 0x63:
                        return Call(E(e.A[0]) + ".Broadcast", e.P == 0 ? null : v.FunOf(e.P), e.A.Skip(1).ToList());
                    case 0x69:
                        {
                            int n = (e.A.Count - 2) / 2;
                            if (n == 2 && e.A[1].Op is 0x27 or 0x28 && e.A[3].Op is 0x27 or 0x28 && e.A[1].Op != e.A[3].Op)
                            {
                                var (yes, not) = e.A[1].Op == 0x27 ? (e.A[2], e.A[4]) : (e.A[4], e.A[2]);
                                return new Said_ { Tight = 1 }.Held(E(e.A[0]), 2).Add(" ? ").Held(E(yes, among), 2).Add(" : ").Held(E(not, among), 1);
                            }
                            long of = Among(e.A[0]);
                            var o = T("pick(").Add(E(e.A[0])).Add(")");
                            string gap = n > 3 ? "\n" : " ";
                            o.Add(" {" + gap);
                            for (int i = 0; i < n; i++)
                                o.Add(E(e.A[1 + 2 * i], of)).Add(": ").Add(E(e.A[2 + 2 * i], among)).Add("," + gap);
                            return o.Add("else: ").Add(E(e.A[^1], among)).Add(" }");
                        }
                    default:
                        throw new FormatException($"instruction {e.Op:X2} where a value goes");
                }
            }
            /* fields of structures made in the editor carry a number and a long id */
            static string Field(string n) => Regex.Replace(n, @"_\d+_[0-9A-F]{32}$", "");
            string Object(long o)
            {
                if (o == 0)
                    return "null";
                var n = v.U.NameOf(o) ?? "?";
                var k = v.U.NameOf(v.U.ClassOf(o)) ?? "";
                return n.StartsWith("Default__") ? Plainly(n[9..]) : k.EndsWith("Class") || k.EndsWith("Struct") ? Plainly(n) : $"{k}'{n}'";
            }
            long Of(Kismet e, int part)
            {
                while (e.Op is 0x12 or 0x19 or 0x1A)
                    e = e.A[1];
                return e.Op is 0x00 or 0x01 or 0x02 or 0x48 or 0x42 or 0x6C ? v.ListIn(e.P, part) : 0;
            }
            Said_ List(Said_ o, List<Kismet> l, string end, long among = 0)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    if (i > 0)
                        o.Add(", ");
                    o.Add(E(l[i], among));
                }
                return o.Add(end);
            }
            /// <summary>What the engine's libraries do in other languages with a sign.</summary>
            Said_ Known(Fun g, Kismet e)
            {
                if (!g.Static)
                    return null;
                int cut = g.Name.IndexOf('_');
                var word = cut > 0 ? g.Name[..cut] : g.Name;
                var a = e.A;
                var from = v.U.NameOf(g.Owner);
                if (from is not ("KismetMathLibrary" or "KismetStringLibrary" or "KismetTextLibrary" or "KismetArrayLibrary" or "KismetSystemLibrary" or "BlueprintGameplayTagLibrary"))
                    return null;
                if (a.Count == 2 && signs.TryGetValue(word, out var s))
                {
                    long of = Among(a[0]) is var x and not 0 ? x : Among(a[1]);
                    Said_ l = E(a[0], of), r = E(a[1], of);
                    Said_ Two(string sign, string other)
                    {
                        var o = new Said_ { Tight = s.tight }.Held(l, s.tight).Add(" ");
                        if (e.T == null)
                            o.Bits.Add((sign, new()
                            {
                                Op = e.At,
                                End = e.At + 9,
                                What = Spot_.Sign,
                                Fn = f.At,
                                Not = sign != s.sign
                            }));
                        else
                            o.Add(sign);
                        o.Add(" ").Held(r, s.tight + 1);
                        if (other != null)
                            o.Not = () => Two(other, sign);
                        return o;
                    }
                    /* with numbers with a point, "not less" isn't "greater or the same": one of them may be no number */
                    return Two(s.sign, s.sign switch
                    {
                        "==" => "!=",
                        "!=" => "==",
                        "<" when g.Name.EndsWith("IntInt") => ">=",
                        ">" when g.Name.EndsWith("IntInt") => "<=",
                        "<=" when g.Name.EndsWith("IntInt") => ">",
                        ">=" when g.Name.EndsWith("IntInt") => "<",
                        _ => null
                    });
                }
                if (g.Name == "Not_PreBool")
                {
                    var no = E(a[0]);
                    return no.Not != null ? no.Not() : new Said_ { Tight = 12, Not = () => no }.Add("!").Held(no, 13);
                }
                if (g.Name.StartsWith("MakeLiteral") && a.Count == 1)
                    return E(a[0], g.Back != 0 ? v.ListAt(g.Back) : 0);
                if (word == "Conv" && a.Count > 0 && Regex.Match(g.Name, @"To([A-Z]\w*)$") is { Success: true } to)
                {
                    a = a.Take(1).ToList();
                    return List(T("To" + to.Groups[1].Value + "("), a, ")");
                }
                if (g.Name == "SelectFloat" || g.Name.StartsWith("Select") && a.Count == 3 && g.Takes[2].type == "BoolProperty")
                    return new Said_ { Tight = 1 }.Held(E(a[2]), 2).Add(" ? ").Held(E(a[0]), 2).Add(" : ").Held(E(a[1]), 1);
                if (from == "KismetArrayLibrary" && word == "Array" && a.Count > 0)
                {
                    var who = new Said_().Held(E(a[0]), 14);
                    var what = g.Name[6..];
                    if (what == "Get" && a.Count == 3)
                        return new Said_ { Tight = 0 }.Add(Local(a[2]) && declared.Add(a[2].P) ? v.TypeText(a[2].P) + " " : "").Add(E(a[2])).Add(" = ").Add(who).Add("[").Add(E(a[1])).Add("]");
                    return who.Add(what == "Length" ? ".Length" : "." + what + "(") is var o && what == "Length" ? o : Args(who, g, a, 1);
                }
                return Args(T(g.Name switch
                {
                    "GreaterGreater_VectorRotator" => "RotateVector",
                    "LessLess_VectorRotator" => "UnrotateVector",
                    "NegateRotator" => "InvertRotator",
                    var other => Plainly(other)
                } + "("), g, a, 0);
            }
            Kismet latent; Said_ Call(string name, Fun g, List<Kismet> a) => Args(T(name + "("), g, a, 0);
            Said_ Args(Said_ o, Fun g, List<Kismet> a, int from)
            {
                bool any = false;
                for (int i = from; i < a.Count; i++)
                {
                    var t = g != null && i < g.Takes.Count ? g.Takes[i] : default;
                    if (t.f != 0 && a[i].Op == 0x17 && v.Var(t.f) is "WorldContextObject" or "__WorldContext" or "WorldContext" or "ContextObject")
                        continue;
                    if (a[i].Op == 0x2F && v.U.NameOf(a[i].P) == "LatentActionInfo")
                    {
                        latent = a[i];
                        continue;
                    }
                    if (any)
                        o.Add(", ");
                    any = true;
                    if (t.f != 0 && Out(t.flags) && a[i].Op is 0x00 or 0x48 or 0x01 or 0x42 or 0x19 or 0x1A)
                    {
                        bool both = (t.flags & 0x8000000) != 0;
                        o.Add(both ? "ref " : "out ");
                        if (!both && a[i].Op == 0 && declared.Add(a[i].P))
                            o.Add(v.TypeText(a[i].P) + " ");
                    }
                    o.Add(E(a[i], t.f != 0 ? v.ListAt(t.f) : 0));
                }
                return o.Add(")");
            }

            // ---- statements ----

            Said_ Changes(Kismet e, string into)
            {
                while (true)
                {
                    if (put.TryGetValue(e, out var by))
                        e = by;
                    else if (e.Op is 0x12 or 0x19 or 0x1A && e.A[0].Op == 0x20)
                        e = e.A[1];
                    else
                        break;
                }
                return Gets(e) is { Static: true } g && e.A.Count == 2 && Regex.Match(g.Name, "^(Add|Subtract|Multiply|Divide|Concat)_") is { Success: true } m && E(e.A[0]).ToString() == into ? Sum(e, signs[m.Groups[1].Value].sign).Add(" ").Add(E(e.A[1])) : null;
            }
            Said_ Sum(Kismet e, string sign)
            {
                var o = T(" ");
                o.Bits.Add((sign + "=", new()
                {
                    Op = e.At,
                    End = e.At + 9,
                    What = Spot_.Sign,
                    Fn = f.At,
                    With = e.T == null ? Array.Empty<int>() : null
                }));
                return o;
            }
            readonly HashSet<Node> told = new(); readonly HashSet<(Kismet, object)> bare = new(); Said_ Step(Kismet s)
            {
                if (bare.Contains((s, put)))
                    return E(s.A[1]);
                switch (s.Op)
                {
                    case 0x0F:
                    case 0x14:
                    case 0x43:
                    case 0x44:
                    case 0x5F:
                    case 0x60:
                        {
                            string type = "";
                            if (Local(s.A[0]) && s.A[0].Op == 0 && declared.Add(s.A[0].P))
                                type = v.TypeText(s.A[0].P) + " ";
                            var into = E(s.A[0]);
                            if (type == "" && Changes(s.A[1], into.ToString()) is { } changes)
                                return new Said_ { Tight = 0 }.Add(into).Add(changes);
                            return new Said_ { Tight = 0 }.Add(type).Add(into).Add(" = ").Add(E(s.A[1], Among(s.A[0])));
                        }
                    case 0x64:
                        return new Said_ { Tight = 0 }.Add(Name(s.P)).Add(" = ").Add(E(s.A[0], v.ListAt(s.P)));
                    case 0x31:
                    case 0x39:
                        {
                            if (Local(s.A[0]))
                                declared.Add(s.A[0].P);
                            return List(E(s.A[0]).Add(s.Op == 0x31 ? " = [" : " = {"), s.A.Skip(1).ToList(), s.Op == 0x31 ? "]" : "}", Of(s.A[0], 0));
                        }
                    case 0x3B:
                        {
                            var o = E(s.A[0]).Add(" = {");
                            string gap = s.A.Count > 7 ? "\n" : " ";
                            if (Local(s.A[0]))
                                declared.Add(s.A[0].P);
                            for (int i = 1; i + 1 < s.A.Count; i += 2)
                                o.Add(i > 1 ? "," + gap : gap).Add(E(s.A[i], Of(s.A[0], 0))).Add(": ").Add(E(s.A[i + 1], Of(s.A[0], 1)));
                            return o.Add(" }");
                        }
                    case 0x5C:
                        return E(s.A[0]).Add(" += ").Add(E(s.A[1]));
                    case 0x62:
                        return E(s.A[0]).Add(" -= ").Add(E(s.A[1]));
                    case 0x5D:
                        return E(s.A[0]).Add(".Clear()");
                    case 0x61:
                        return E(s.A[0]).Add(" = ").Held(E(s.A[1]), 14).Add("." + Plainly(v.Words(s.T)));
                    case 0x09:
                        return T("assert(").Add(E(s.A[0])).Add(")");
                    default:
                        return E(s);
                }
            }

            // ---- the way through ----

            sealed class Spot
            {
                public Kismet S; public int Yes = -1, Not = -1; public bool Ends; public int Before;
            }
            /// <summary>Follows the jumps from a place on. Blueprints keep a list of where to go on when a branch is done; every place is told apart by that list, so what is left are plain ways from one place to the next.</summary>
            public bool Again; List<Spot> Follow(int from)
            {
                var o = new List<Spot>();
                var known = new Dictionary<string, int>();
                var todo = new Stack<(int id, int at, int[] back)>();
                int Go(int a, int[] back)
                {
                    for (int n = 0; n < 10000; n++)
                    {
                        if (!at.TryGetValue(a, out var s))
                            throw new FormatException($"a jump to {a:X}, where nothing begins");
                        switch (s.Op)
                        {
                            case 0x06:
                                a = s.To;
                                continue;
                            case 0x0B:
                            case 0x0C:
                            case 0x50:
                            case 0x5A:
                            case 0x5E:
                            case 0x6A:
                            case 0x70:
                            case 0x71:
                                a = s.End;
                                continue;
                            case 0x4C:
                                if (back.Length > 1 && back[^1] == s.To && back[^2] == s.To)
                                    Again = true; /* every round of a loop leaves one more */
                                else
                                    back = back.Append(s.To).ToArray();
                                a = s.End;
                                if (back.Length > 200)
                                    throw new FormatException("too many ways to go back to");
                                continue;
                            case 0x4D:
                                if (back.Length == 0)
                                    return End();
                                a = back[^1];
                                back = back[..^1];
                                continue;
                            case 0x53:
                                return End();
                        }
                        var key = a + "|" + string.Join(",", back);
                        if (known.TryGetValue(key, out int id))
                            return id;
                        if (o.Count > 30000)
                            throw new FormatException("too long");
                        id = known[key] = o.Count;
                        o.Add(new()
                        {
                            S = s
                        });
                        todo.Push((id, a, back));
                        return id;
                    }
                    return End();
                }
                int end = -1;
                int End()
                {
                    if (end < 0)
                    {
                        end = o.Count;
                        o.Add(new()
                        {
                            Ends = true
                        });
                    }
                    return end;
                }
                Go(from, Array.Empty<int>());
                while (todo.Count > 0)
                {
                    var (id, a, back) = todo.Pop();
                    var s = o[id].S;
                    switch (s.Op)
                    {
                        case 0x04:
                            o[id].Ends = true;
                            break;
                        case 0x07:
                            o[id].Yes = Go(s.End, back);
                            o[id].Not = Go(s.To, back);
                            break;
                        case 0x4F:
                            o[id].Yes = Go(s.End, back);
                            o[id].Not = back.Length == 0 ? End() : Go(back[^1], back[..^1]);
                            break;
                        case 0x4E:
                            throw new FormatException("a jump nobody can foresee");
                        default:
                            {
                                int next = Go(s.End, back);
                                if (Later(s) is var then and >= 0 && at.ContainsKey(then))
                                {
                                    int more = Go(then, Array.Empty<int>());
                                    if (o[next].Ends && o[next].S == null)
                                        o[id].Yes = more;
                                    else
                                    {
                                        o[id].Yes = more;
                                        o[id].Not = next;
                                    }
                                }
                                else
                                    o[id].Yes = next;
                                break;
                            }
                    }
                }
                foreach (var x in o)
                {
                    if (x.Yes >= 0)
                        o[x.Yes].Before++;
                    if (x.Not >= 0 && x.Not != x.Yes)
                        o[x.Not].Before++;
                }
                return o;
            }
            /// <summary>Where it goes on after a wait, -1 for what doesn't make one wait.</summary>
            static int Later(Kismet s)
            {
                foreach (var x in s.All())
                    if (x.Op == 0x5B)
                        return x.To;
                return -1;
            }

            /// <summary>What a statement works out for a variable of its own, when it does only that.</summary>
            static (Kismet into, Kismet by) Sets(Kismet s) => Lets(s) && s.A[0].Op == 0 ? (s.A[0], s.A[1]) : s.Op == 0x61 && s.A[0].Op == 0 ? (s.A[0], new Kismet { Op = 0xF1, At = s.At, End = s.End, T = s.T, A = { s.A[1] } }) : default;
            /// <summary>Statements in a row: values used once are put where they are used, as long as nothing in between could change them. Variables in "loose" bring something along from one stretch into another.</summary>
            Dictionary<Kismet, Kismet> Fold(List<Kismet> l, Kismet end, HashSet<long> loose)
            {
                var o = new Dictionary<Kismet, Kismet>();
                var all = end == null ? l.ToList() : l.Append(end).ToList();
                var uses = all.Select(Uses).ToList();
                var gone = new HashSet<Kismet>();
                IEnumerable<Kismet> Whole(Kismet e)
                {
                    foreach (var y in e.All())
                    {
                        yield return y;
                        if (o.TryGetValue(y, out var inner))
                            foreach (var z in Whole(inner))
                                yield return z;
                    }
                }
                for (int i = 0; i < l.Count; i++)
                {
                    var (into, by) = Sets(l[i]);
                    if (by == null || !Passing(v.Var(into.P)) && into.P != f.Back || alias.ContainsKey(into.P) || Later(l[i]) >= 0)
                        continue;
                    long x = into.P;
                    if (loose.Contains(x) && (writes.GetValueOrDefault(x) != 1 || reads.GetValueOrDefault(x)?.Count != 1))
                        continue;
                    int use = -1;
                    Kismet there = null;
                    bool fine = true;
                    for (int j = i + 1; j < all.Count && fine; j++)
                    {
                        var mine = uses[j].Where(u => u.n.P == x).ToList();
                        int n = mine.Count(u => u.how == 1);
                        if (mine.Any(u => u.how == 3) || n > 1 || n == 1 && use >= 0)
                            fine = false;
                        else if (n == 1)
                        {
                            use = j;
                            there = mine.First(u => u.how == 1).n;
                        }
                        if (mine.Any(u => u.how == 2))
                            break;
                    }
                    if (!fine || use < 0)
                        continue;
                    var parts = Whole(by).ToList();
                    bool acts = parts.Any(Acts);
                    var from = parts.Where(y => y.Op is 0x00 or 0x01 or 0x02 or 0x48 or 0x6C).Select(y => y.P).ToHashSet();
                    var fills = uses[i].Where(u => u.how == 3).Select(u => u.n.P).ToHashSet();
                    foreach (var y in parts)
                        if (y != by && Acts2(y))
                            foreach (var u in Uses(y))
                                if (u.how == 3)
                                    fills.Add(u.n.P);
                    bool memory = parts.Any(y => y.Op is 0x01 or 0x02 or 0x6C or 0x42 or 0x19 or 0x1A or 0x12 or 0x6B or 0x68 or 0x1C or 0x46 or 0x1B or 0x45);
                    for (int j = i + 1; j <= use && fine; j++)
                    {
                        if (gone.Contains(all[j]))
                            continue;
                        if (fills.Count > 0 && uses[j].Any(u => fills.Contains(u.n.P)))
                        {
                            fine = false;
                            break;
                        }
                        var said = Whole(all[j]).ToList();
                        if (j == use)
                        {
                            bool Holds(Kismet e) => e.All().Any(y => y == there || o.TryGetValue(y, out var inner) && Holds(inner));
                            if (acts && (said.Any(y => Acts(y) && !Holds(y)) || said.Any(y => y.Op == 0x69 && y.A.Skip(1).Any(Holds))))
                                fine = false;
                            break;
                        }
                        if (acts || memory && (said.Any(Acts) || Lets(all[j]) && !Local(all[j].A[0]) || all[j].Op is 0x5C or 0x62 or 0x5D) || all[j].Op == 0x64 && from.Contains(all[j].P) || uses[j].Any(u => (u.how & 2) != 0 && from.Contains(u.n.P)))
                            fine = false;
                    }
                    if (fine)
                    {
                        o[there] = by;
                        gone.Add(l[i]);
                    }
                }
                l.RemoveAll(gone.Contains);
                return o;
            }

            public void Read(int from, int deep)
            {
                var spots = Follow(from);
                var head = new bool[spots.Count];
                head[0] = true;
                for (int i = 0; i < spots.Count; i++)
                {
                    var s = spots[i];
                    if (s.Before > 1)
                        head[i] = true;
                    if (s.Not >= 0)
                    {
                        head[s.Yes] = head[s.Not] = true;
                    }
                }
                var parts = new List<Part>();
                var index = new Dictionary<int, int>();
                var folds = new List<Dictionary<Kismet, Kismet>>();
                var steps = new List<(Kismet s, int part)>();
                if (spots[0].Before > 0)
                {
                    parts.Add(new Part { Index = 0 });
                    folds.Add(new());
                }
                foreach (int h in Enumerable.Range(0, spots.Count).Where(i => head[i]))
                {
                    index[h] = parts.Count;
                    parts.Add(new Part { Index = parts.Count, At = spots[h].S?.At ?? 0 });
                    folds.Add(null);
                }
                Ex Atom(Kismet s, int part)
                {
                    steps.Add((s, part));
                    return Ex.Raw(O.Asm, 4, "#" + (steps.Count - 1), false);
                }
                void Way(Part a, int to)
                {
                    int t = index[to];
                    a.Next.Add(t);
                    if (!parts[t].Prev.Contains(a.Index))
                        parts[t].Prev.Add(a.Index);
                }
                if (spots[0].Before > 0)
                    Way(parts[0], 0);
                var rows = new Dictionary<int, (List<Kismet> l, Spot last)>();
                var loose = new HashSet<long>();
                foreach (var (h, k) in index)
                {
                    var l = new List<Kismet>();
                    int i = h;
                    while (true)
                    {
                        var s = spots[i];
                        if (s.S != null)
                            Seen.Add(s.S.At);
                        if (s.Not >= 0 || s.Ends)
                            break;
                        l.Add(s.S);
                        if (head[s.Yes])
                            break;
                        i = s.Yes;
                    }
                    rows[k] = (l, spots[i]);
                    var set = new HashSet<long>();
                    foreach (var s in spots[i].Not >= 0 || spots[i].Ends && spots[i].S != null ? l.Append(spots[i].S) : l)
                    {
                        var u = Uses(s);
                        foreach (var (n, how) in u)
                            if ((how & 1) != 0 && !set.Contains(n.P))
                                loose.Add(n.P);
                        foreach (var (n, how) in u)
                            if ((how & 2) != 0)
                                set.Add(n.P);
                    }
                }
                // what is read somewhere this way doesn't lead to stays as it is: another event may ask for it
                var here = rows.Values.SelectMany(r => r.last.S == null || r.l.Contains(r.last.S) ? r.l : r.l.Append(r.last.S)).Distinct().SelectMany(Uses).Where(u => (u.how & 1) != 0).Select(u => u.n.At).ToHashSet();
                foreach (var (x, all) in reads)
                    if (all.Any(a => !here.Contains(a)))
                        loose.Add(x);
                foreach (var (k, (l, last)) in rows)
                {
                    var q = parts[k];
                    folds[k] = Fold(l, last.Not >= 0 || last.Ends ? last.S : null, loose);
                    Unread(l, last.Not >= 0 || last.Ends ? last.S : null, folds[k]);
                    foreach (var s in l)
                        q.L.Add(new Step1 { Kind = Step1.K.Do, E = Atom(s, k), At = s.At });
                    if (last.Ends)
                        q.End = new Step1 { Kind = Step1.K.Return, At = last.S?.At ?? 0, E = last.S == null || last.S.A[0].Op == 0x0B ? null : Atom(last.S, k) };
                    else if (last.Not < 0 || last.Yes == last.Not)
                        Way(q, last.Yes);
                    else
                    {
                        q.End = new Step1 { Kind = Step1.K.If, At = last.S.At, E = Atom(last.S, k) };
                        Way(q, last.Yes);
                        Way(q, last.Not);
                    }
                }
                /* nobody looks at it: only what it does matters */
                void Unread(List<Kismet> l, Kismet end, Dictionary<Kismet, Kismet> with)
                {
                    var asked = new HashSet<long>();
                    void Ask_(Kismet s)
                    {
                        foreach (var (n, how) in Uses(s))
                            if ((how & 1) != 0)
                            {
                                if (with.TryGetValue(n, out var by))
                                    Ask_(by);
                                else
                                    asked.Add(n.P);
                            }
                    }
                    bool Does(Kismet e) => e.All().Any(y => Acts(y) || with.TryGetValue(y, out var by) && Does(by));
                    if (end != null)
                        Ask_(end);
                    for (int i = l.Count - 1; i >= 0; i--)
                    {
                        if (Sets(l[i]) is { by: not null } s && Passing(v.Var(s.into.P)) && !loose.Contains(s.into.P))
                        {
                            if (!asked.Contains(s.into.P))
                            {
                                if (Later(l[i]) < 0 && !Does(s.by) && !Uses(l[i]).Any(u => u.how == 3))
                                {
                                    l.RemoveAt(i);
                                    continue;
                                }
                                if (s.by.Op is not (0x2E or 0xF1))
                                    bare.Add((l[i], with));
                            }
                            asked.Remove(s.into.P);
                        }
                        Ask_(l[i]);
                    }
                }
                // one value compared with one constant after the other is a switch
                var labels = new List<(Kismet e, long among)>();
                (string text, Kismet of, Kismet with, int same, int other) Compares(Part q)
                {
                    if (q.End?.Kind != Step1.K.If || rows.GetValueOrDefault(q.Index).last?.S is not { Op: 0x07 or 0x4F } s)
                        return default;
                    put = folds[q.Index];
                    var e = s.A[0];
                    bool not = false;
                    while (true)
                    {
                        if (put.TryGetValue(e, out var by))
                        {
                            e = by;
                            continue;
                        } while (e.Op is 0x12 or 0x19 or 0x1A)
                            e = e.A[1];
                        if (Gets(e) is { Name: "Not_PreBool" })
                        {
                            not = !not;
                            e = e.A[0];
                            continue;
                        }
                        break;
                    }
                    if (Gets(e) is not { Static: true } g || !Regex.IsMatch(g.Name, "^(NotEqual|EqualEqual)_") || e.A.Count != 2 || e.A[1].Op is not (0x21 or 0x1D or 0x24 or 0x25 or 0x26 or 0x2C or 0x1F or 0x34) || Whole(e.A[0]).Any(Acts))
                        return default;
                    not ^= g.Name[0] == 'N';
                    return (E(e.A[0]).ToString(), e.A[0], e.A[1], q.Next[not ? 1 : 0], q.Next[not ? 0 : 1]);
                    IEnumerable<Kismet> Whole(Kismet x)
                    {
                        foreach (var y in x.All())
                        {
                            yield return y;
                            if (put.TryGetValue(y, out var inner))
                                foreach (var z in Whole(inner))
                                    yield return z;
                        }
                    }
                }
                foreach (var q in parts.ToList())
                {
                    var one = Compares(q);
                    if (one.text == null || q.Prev.Count == 1 && parts[q.Prev[0]] is { End.Kind: Step1.K.If } before && q.L.Count == 0 && Compares(before) is var b && b.text == one.text && b.other == q.Index)
                        continue;
                    var chain = new List<(Part q, Kismet with, int same)> { (q, one.with, one.same) };
                    int rest = one.other;
                    while (parts[rest] is { L.Count: 0 } next && next.Prev.Count == 1 && !chain.Any(c => c.q == next) && Compares(next) is var more && more.text == one.text)
                    {
                        chain.Add((next, more.with, more.same));
                        rest = more.other;
                    }
                    if (chain.Count < 3)
                        continue;
                    put = folds[q.Index];
                    long among = Among(one.of);
                    var known = new HashSet<string>();
                    var cases = new List<(long, long)>();
                    foreach (var (_, with, same) in chain)
                        if (known.Add(E(with, among).ToString()))
                        {
                            cases.Add((labels.Count, same));
                            labels.Add((with, among));
                        }
                    cases.Add((-1, rest));
                    foreach (var (c, _, _) in chain)
                    {
                        foreach (int t in c.Next)
                            parts[t].Prev.Remove(c.Index);
                        c.Next.Clear();
                        if (c != q)
                        {
                            c.Prev.Clear();
                            c.End = null;
                        }
                    }
                    q.End = new Step1 { Kind = Step1.K.Switch, At = q.End.At, E = Atom(new Kismet { Op = 0x04, At = one.of.At, End = one.of.End, A = { one.of } }, q.Index), Cases = cases };
                    foreach (var (_, t) in cases)
                        if (!q.Next.Contains((int)t))
                            Way2(q, (int)t);
                }
                void Way2(Part a, int t)
                {
                    a.Next.Add(t);
                    if (!parts[t].Prev.Contains(a.Index))
                        parts[t].Prev.Add(a.Index);
                }
                foreach (var q in parts)
                    q.At = q.Index; // cases find their stretch by this
                if (Again)
                    Lines.Add((deep, T("// a loop in here leaves something to do behind in every round: what comes after it may run more than once"), null));
                var body = new Structure(parts).Run();
                Counted(body, 0);
                var aims = body.SelectMany(n => n.All()).Where(n => n.K == Node.Is.Goto).Select(n => n.Id).ToHashSet();
                Show(body, deep, aims);

                /* what a statement is, with what was put into it */
                Kismet Plain(Node n, out int part)
                {
                    part = -1;
                    if (n is not { K: Node.Is.Step })
                        return null;
                    var (s, k) = steps[int.Parse(n.S.E.Name[1..])];
                    part = k;
                    return s;
                }
                HashSet<int> ReadIn(IEnumerable<Node> l, long x)
                {
                    var o = new HashSet<int>();
                    void Look(Ex e)
                    {
                        if (e == null)
                            return;
                        if (e.Is(O.Asm))
                        {
                            var (s, k) = steps[int.Parse(e.Name[1..])];
                            void In(Kismet y)
                            {
                                foreach (var (n, how) in Uses(y))
                                {
                                    if (n.P == x && (how & 1) != 0)
                                        o.Add(n.At);
                                    if (folds[k].TryGetValue(n, out var by))
                                        In(by);
                                }
                            }
                            In(s);
                        }
                        else
                            foreach (var a in e.A)
                                Look(a);
                    }
                    foreach (var n in l.SelectMany(n => n.All()))
                    {
                        Look(n.S?.E);
                        Look(n.C);
                        Look(n.Init?.S.E);
                        Look(n.Next?.S.E);
                    }
                    return o;
                }
                bool Adds(Node n, long x)
                {
                    if (Plain(n, out int k) is not { } s || !Lets(s) || !Local(s.A[0]) || x != 0 && s.A[0].P != x)
                        return false;
                    var by = s.A[1];
                    while (folds[k].TryGetValue(by, out var more))
                        by = more;
                    while (by.Op is 0x12 or 0x19 or 0x1A)
                        by = by.A[1];
                    return Gets(by) is { Name: "Add_IntInt" } && by.A.Count == 2 && by.A[0].P == s.A[0].P && Local(by.A[0]) && (by.A[1].Op == 0x26 || by.A[1].Op == 0x1D && by.A[1].N == 1);
                }
                // loops that count
                void Counted(List<Node> l, int d)
                {
                    for (int i = 0; i < l.Count; i++)
                    {
                        var n = l[i];
                        foreach (var s in n.Lists())
                            Counted(s, n.K is Node.Is.While or Node.Is.For or Node.Is.Loop or Node.Is.DoWhile ? d + 1 : d);
                        if (n.K != Node.Is.While || n.C == null || n.A.Count < 2 || !Adds(n.A[^1], 0) || n.A.Take(n.A.Count - 1).Any(Goes))
                            continue;
                        long x = Plain(n.A[^1], out _).A[0].P;
                        if (ReadIn(new[] { new Node { K = Node.Is.If, C = n.C } }, x).Count == 0)
                            continue;
                        int from = -1;
                        for (int j = i - 1; j >= 0 && j > i - 8 && l[j].K == Node.Is.Step; j--)
                        {
                            var s = Plain(l[j], out _);
                            if (Lets(s) && Local(s.A[0]) && s.A[0].P == x)
                            {
                                from = j;
                                break;
                            }
                            if (Uses(s).Any(u => u.n.P == x))
                                break;
                        }
                        if (from < 0 || Sets(Plain(l[from], out _)).by is { } start && Uses(start).Any())
                            continue;
                        n.K = Node.Is.For;
                        n.Init = l[from];
                        n.Next = n.A[^1];
                        n.A.RemoveAt(n.A.Count - 1);
                        l.RemoveAt(from);
                        i--;
                        if (Passing(v.Var(x)) && !says.ContainsKey(x))
                        {
                            var w = d < 6 ? "ijklmn"[d].ToString() : "i";
                            var one = w;
                            bool within = !near.Contains(w) && reads.TryGetValue(x, out var every) && ReadIn(new[] { n }, x).IsSupersetOf(every);
                            if (within)
                                taken.Add(w);
                            else
                                for (int k = 2; !taken.Add(w); k++)
                                    w = one + "_" + k;
                            says[x] = w;
                        }
                        if (Plain(n.A.FirstOrDefault(), out _) is { } first && Lets(first) && Local(first.A[0]) && Local(first.A[1]) && first.A[1].P == x && first.A[0].P is var y && Passing(v.Var(y)) && !says.ContainsKey(y) && reads.TryGetValue(y, out var all) && ReadIn(n.A, y).IsSupersetOf(all) && !n.A.Skip(1).SelectMany(q => q.All()).Any(q => Adds(q, x)))
                        {
                            says[y] = says[x];
                            declared.Add(y);
                            n.A.RemoveAt(0);
                            int zero = l.FindLastIndex(Math.Max(0, i - 1), Math.Max(0, i), q => Plain(q, out _) is { } s && Lets(s) && Local(s.A[0]) && s.A[0].P == y);
                            if (zero >= 0)
                            {
                                l.RemoveAt(zero);
                                i--;
                            }
                        }
                    }
                }
                /* on to the next round from the middle of it */
                static bool Goes(Node n) => n.K == Node.Is.Continue || n.K is Node.Is.If or Node.Is.Switch && n.Lists().Any(l => l.Any(Goes));
                (Kismet s, Said_ text) Of(Ex e)
                {
                    var (s, part) = steps[int.Parse(e.Name[1..])];
                    put = folds[part];
                    latent = null;
                    return (s, s.Op is 0x07 or 0x4F or 0x04 ? E(s.A[0]) : Step(s));
                }
                Said_ Ask(Ex e) => e.Op switch
                {
                    O.LAnd => new Said_ { Tight = 3 }.Held(Ask(e.A[0]), 3).Add(" && ").Held(Ask(e.A[1]), 4),
                    O.LOr => new Said_ { Tight = 2 }.Held(Ask(e.A[0]), 2).Add(" || ").Held(Ask(e.A[1]), 3),
                    O.LNot => Not(Ask(e.A[0])),
                    O.Eq when e.A[1].IsNum && e.A[1].N == 0 => Not(Ask(e.A[0])),
                    O.Ne when e.A[1].IsNum && e.A[1].N == 0 => Ask(e.A[0]),
                    O.Num => T(e.N != 0 ? "true" : "false"),
                    O.Asm => Of(e).text,
                    _ => throw new FormatException("a condition of another kind")
                };
                static Said_ Not(Said_ e)
                {
                    if (e.Not != null)
                        return e.Not();
                    if (e.Tight == 12 && e.Bits[0].text == "!")
                    {
                        var o = new Said_();
                        o.Bits.AddRange(e.Bits.Skip(1));
                        return o;
                    }
                    return new Said_ { Tight = 12 }.Add("!").Held(e, 13);
                }
                void Line(int d, Said_ t, Kismet s = null) => Lines.Add((d, t, s == null ? null : new Place { Op = s.At, End = s.End, What = Spot_.Line, Fn = f.At, With = Parts(s) }));
                /* the statements whose values were put into this one */
                int[] Parts(Kismet s)
                {
                    var o = new HashSet<int>();
                    void In(Kismet e)
                    {
                        foreach (var y in e.All())
                            if (put.TryGetValue(y, out var by))
                            {
                                o.Add(Code.Last(q => q.At <= by.At).At);
                                In(by);
                            }
                    }
                    In(s);
                    return o.ToArray();
                }
                void Show(List<Node> l, int d, HashSet<int> aims)
                {
                    foreach (var n in l)
                        if (!told.Contains(n))
                            switch (n.K)
                            {
                                case Node.Is.Step:
                                    {
                                        var (s, t) = Of(n.S.E);
                                        Line(d, latent != null ? T("wait ").Add(t).Add(";") : t.Add(";"), latent == null ? s : null);
                                        break;
                                    }
                                case Node.Is.If:
                                    If(n, d, "", aims);
                                    break;
                                case Node.Is.Loop:
                                case Node.Is.While:
                                    Line(d, T("while (").Add(n.C == null ? T("true") : Ask(n.C)).Add(") {"));
                                    Show(n.A, d + 1, aims);
                                    Line(d, T("}"));
                                    break;
                                case Node.Is.DoWhile:
                                    Line(d, T("do {"));
                                    Show(n.A, d + 1, aims);
                                    Line(d, T("} while (").Add(Ask(n.C)).Add(");"));
                                    break;
                                case Node.Is.For:
                                    For(n, d, aims);
                                    break;
                                case Node.Is.Switch:
                                    {
                                        Line(d, T("switch (").Add(Of(n.C).text).Add(") {"));
                                        int part = steps[int.Parse(n.C.Name[1..])].part;
                                        foreach (var (values, inside) in n.Cases.OrderBy(c => c.values.Contains(-1)))
                                        {
                                            if (inside.Count == 0 && values.Contains(-1))
                                                continue;
                                            put = folds[part];
                                            foreach (long k in values)
                                                Line(d + 1, k < 0 ? T("default:") : T("case ").Add(E(labels[(int)k].e, labels[(int)k].among)).Add(":"));
                                            Show(inside, d + 2, aims);
                                            if (inside.Count == 0 || inside[^1].K is not (Node.Is.Return or Node.Is.Goto or Node.Is.Break or Node.Is.Continue))
                                                Line(d + 2, T("break;"));
                                        }
                                        Line(d, T("}"));
                                        break;
                                    }
                                case Node.Is.Return:
                                    Line(d, n.C == null ? T("return;") : T("return ").Add(Of(n.C).text).Add(";"));
                                    break;
                                case Node.Is.Goto:
                                    Line(d, T($"goto at_{n.Id};"));
                                    break;
                                case Node.Is.Label:
                                    if (aims.Contains(n.Id))
                                        Line(d - 1, T($"at_{n.Id}:"));
                                    break;
                                case Node.Is.Break:
                                    Line(d, T("break;"));
                                    break;
                                case Node.Is.Continue:
                                    Line(d, T("continue;"));
                                    break;
                            }
                }
                void For(Node n, int d, HashSet<int> aims)
                {
                    long x = Plain(n.Next, out _).A[0].P;
                    if (Each(n, x) is var (item, list, get, part))
                    {
                        put = folds[part];
                        bool isNew = declared.Add(item);
                        Line(d, T($"foreach ({(isNew ? v.TypeText(item) + " " : "")}{Name(item)} in ").Add(E(list)).Add(") {"));
                        Show(n.A, d + 1, aims);
                        Line(d, T("}"));
                        return;
                    }
                    var begin = Of(n.Init.S.E).text;
                    var until = Ask(n.C);
                    Line(d, T("for (").Add(begin).Add("; ").Add(until).Add($"; {Name(x)}++) {{"));
                    Show(n.A, d + 1, aims);
                    Line(d, T("}"));
                }
                /* a loop that takes one after the other out of a list, and asks its number for nothing else */
                (long item, Kismet list, Kismet get, int part)? Each(Node n, long x)
                {
                    if (!n.C.Is(O.Asm) || !Passing(v.Var(x)) || Sets(Plain(n.Init, out _)).by is not { Op: 0x25 or 0x1D, N: 0 } || Take(n.A.FirstOrDefault(), out int k) is not { } get || !Local(get.A[2]))
                        return null;
                    var (c, ck) = steps[int.Parse(n.C.Name[1..])];
                    var ask = Bare(c.A[0], ck);
                    if (Gets(ask) is not { Name: "Less_IntInt" } || Bare(ask.A[0], ck) is var no && (!Local(no) || no.P != x))
                        return null;
                    put = folds[ck];
                    var many = E(ask.A[1]).ToString();
                    put = folds[k];
                    var list = E(get.A[0]).ToString();
                    if (many != list + ".Length")
                        return null;
                    bool Same(Node q)
                    {
                        if (Take(q, out int qk) is not { } s || !Local(s.A[2]) || s.A[2].P != get.A[2].P)
                            return false;
                        put = folds[qk];
                        return E(s.A[0]).ToString() == list;
                    }
                    var all = n.A.SelectMany(q => q.All()).ToList();
                    var same = all.Where(Same).ToHashSet();
                    if (all.Any(q => !same.Contains(q) && ReadIn(new[] { new Node { K = q.K, S = q.S, C = q.C, Init = q.Init, Next = q.Next } }, x).Count > 0))
                        return null;
                    told.UnionWith(same);
                    return (get.A[2].P, get.A[0], get, k);
                    Kismet Bare(Kismet e, int part)
                    {
                        while (true)
                        {
                            if (folds[part].TryGetValue(e, out var by))
                                e = by;
                            else if (e.Op is 0x12 or 0x19 or 0x1A)
                                e = e.A[1];
                            else
                                return e;
                        }
                    }
                    Kismet Take(Node q, out int part)
                    {
                        part = -1;
                        if (q == null || Plain(q, out part) is not { } s)
                            return null;
                        while (s.Op is 0x12 or 0x19 or 0x1A)
                            s = s.A[1];
                        return Gets(s) is { Name: "Array_Get" } && s.A.Count == 3 && Bare(s.A[1], part) is var i && Local(i) && (i.P == x || says.TryGetValue(i.P, out var w) && w == says[x]) ? s : null;
                    }
                }
                /* a condition that is one instruction can be made true or false as a whole */
                Said_ Whole(Ex c, bool not, Said_ said)
                {
                    while (!c.Is(O.Asm))
                        if (c.Is(O.LNot) || c.Op == O.Eq && c.A[1].IsNum && c.A[1].N == 0)
                        {
                            not = !not;
                            c = c.A[0];
                        }
                        else if (c.Op == O.Ne && c.A[1].IsNum && c.A[1].N == 0)
                            c = c.A[0];
                        else
                            return said;
                    var s = steps[int.Parse(c.Name[1..])].s;
                    if (s.Op is not (0x07 or 0x4F))
                        return said;
                    if (edit?.Asks.TryGetValue(s.At, out bool now) == true)
                        said = T(now != not ? "true" : "false");
                    var place = new Place { Op = s.At, End = s.End, What = Spot_.Ask, Fn = f.At, Not = not };
                    var o = new Said_ { Tight = said.Tight };
                    o.Bits.Add(("", place));
                    o.Add(said);
                    o.Bits.Add(("", new()
                    {
                        Of = place
                    }));
                    return o;
                }
                void If(Node n, int d, string lead, HashSet<int> aims)
                {
                    var (a, b) = (n.A, n.B);
                    bool waits = n.C.Is(O.Asm) && steps[int.Parse(n.C.Name[1..])].s.Op is not (0x07 or 0x4F);
                    if (waits)
                    {
                        Line(d, T(lead + "after ").Add(Of(n.C).text).Add(" {"));
                        Show(a, d + 1, aims);
                        Line(d, T("}"));
                        Show(b, d, aims);
                        return;
                    }
                    var ask = Ask(n.C);
                    bool turn = a.Count == 0;
                    if (turn)
                    {
                        (a, b) = (b, a);
                        ask = Not(ask);
                    }
                    Line(d, T(lead + "if (").Add(Whole(n.C, turn, ask)).Add(") {"));
                    Show(a, d + 1, aims);
                    if (b.Count == 1 && b[0].K == Node.Is.If && !(b[0].C.Is(O.Asm) && steps[int.Parse(b[0].C.Name[1..])].s.Op is not (0x07 or 0x4F)))
                    {
                        If(b[0], d, "} else ", aims);
                        return;
                    }
                    if (b.Count > 0)
                    {
                        Line(d, T("} else {"));
                        Show(b, d + 1, aims);
                    }
                    Line(d, T("}"));
                }
            }
            /// <summary>An event is a stub that keeps its numbers and jumps into the function all events of the class share. Where to, or -1.</summary>
            public (long into, int at, List<(long kept, long given)> with) Stub()
            {
                var with = new List<(long, long)>();
                foreach (var s in Code)
                {
                    if (s.Op is 0x04 or 0x53 or 0x0B or 0x5A or 0x5E)
                        continue;
                    if (s.Op == 0x64 && Local(s.A[0]))
                    {
                        with.Add((s.P, s.A[0].P));
                        continue;
                    }
                    if (s.Op is 0x1C or 0x46 or 0x1B or 0x45 && s.A.Count == 1 && s.A[0].Op is 0x1D or 0x25 or 0x26 && Gets(s) is { } g && g.Name.StartsWith("ExecuteUbergraph"))
                        return (s.Op is 0x1C or 0x46 ? s.P : 0, s.A[0].Op == 0x1D ? (int)s.A[0].N : s.A[0].Op - 0x25, with);
                    break;
                }
                return (0, -1, null);
            }
            public void Alias(long kept, string name)
            {
                alias[kept] = name;
                taken.Add(name);
            }
            /// <summary>Where the shared function of all events begins its own work: behind the jump to the place asked for.</summary>
            public bool Shared => Code.Any(s => s.Op == 0x4E);
        }

        // ---- texts ----

        public string Tongue => "Blueprint"; public string SourceWhy
        {
            get; private set;
        }
        public bool Searches => true;
        const long Sought = 1L << 50; readonly List<string> sought = new(); readonly ConcurrentDictionary<long, string> wrote = new();
        string HeadOf(Fun g, bool on) => (on && g.Back == 0 && (g.Flags & 0x800) != 0 ? "event" : g.Back == 0 ? "void" : TypeText(g.Back)) + " " + Plainly(g.Name) + "(" + string.Join(", ", g.Takes.Select(t => ((t.flags & 0x100) == 0 || (t.flags & 2) != 0 ? "" : (t.flags & 0x8000000) != 0 ? "ref " : "out ") + TypeText(t.f) + " " + Plainly(Var(t.f)))) + ")";
        void Write(StringBuilder b, List<Place> spots, long fn, string indent, bool first = false, HashSet<long> shown = null)
        {
            var g = FunOf(fn);
            shown?.Add(fn);
            Edit mine = null, its = null;
            if (!first)
                lock (edits)
                    mine = edits.GetValueOrDefault(fn);
            var l = new List<(int deep, Said_ text, Place line)>();
            bool on = false;
            try
            {
                var d = new Drawing(this, g, Now(fn), mine);
                if (mine?.Answer != null && !d.Shared)
                {
                    b.Append(indent).Append(HeadOf(g, d.Stub().at >= 0)).Append(" {\n").Append(indent).Append("  ").Append(mine.Says_).Append('\n').Append(indent).Append("}\n");
                    return;
                }
                var (into, at, with) = d.Stub();
                if (at >= 0)
                {
                    if (into == 0)
                        into = byWord[d.Code.SelectMany(s => s.All()).Where(s => s.T != null && s.Op is 0x1B or 0x45).Select(s => Words(s.T)).First(n => n.StartsWith("ExecuteUbergraph"))].First(x => U.OuterOf(x) == g.Owner);
                    shown?.Add(into);
                    if (!first)
                        lock (edits)
                            its = edits.GetValueOrDefault(into);
                    var all = new Drawing(this, FunOf(into), Now(into), its, g);
                    foreach (var (kept, given) in with)
                        all.Alias(kept, Plainly(Var(given)));
                    all.Read(at, 1);
                    l = all.Lines;
                    if (Reads_ != null)
                        lock (Reads_)
                        {
                            if (!Reads_.TryGetValue(into, out var seen))
                                Reads_[into] = seen = new();
                            seen.UnionWith(all.Seen);
                        }
                    on = true;
                }
                else if (!d.Shared)
                {
                    d.Read(0, 1);
                    l = d.Lines;
                }
                else
                    return;
            }
            catch (Exception x) when (x is FormatException or BadAddress or IndexOutOfRangeException or ArgumentException or KeyNotFoundException or InvalidOperationException or NullReferenceException) { Log.Write($"blueprint {U.NameOf(g.Owner)}.{g.Name}: {(x is FormatException ? x.Message : x)}"); l = new() { (1, new Said_().Add("// PCEngine can't read this one: " + x.Message), null) }; }
            while (l.Count > 0 && l[^1].deep == 1 && l[^1].text.ToString() == "return;")
                l.RemoveAt(l.Count - 1);
            b.Append(indent).Append(HeadOf(g, on)).Append(" {\n");
            foreach (var (deep, text, line) in l)
            {
                b.Append(indent).Append(' ', deep * 2);
                if (line != null)
                {
                    bool off = (line.Fn == fn ? mine : its)?.Off.ContainsKey(line.Op) == true;
                    line.From = b.Length;
                    line.Size = off ? 3 : 0;
                    spots?.Add(line);
                    if (off)
                        b.Append("// ");
                }
                foreach (var (t, s) in text.Bits)
                {
                    if (s?.Of != null)
                    {
                        s.Of.Size = b.Length - s.Of.From;
                        continue;
                    }
                    if (s != null && spots != null)
                    {
                        s.From = b.Length;
                        s.Size = t.Length;
                        spots.Add(s);
                    }
                    b.Append(s == null && t.Contains('\n') ? t.Replace("\n", "\n" + indent + new string(' ', deep * 2 + 4)) : t);
                }
                b.Append('\n');
            }
            b.Append(indent).Append("}\n");
        }
        string One(long fn)
        {
            bool changed;
            lock (edits)
                changed = edits.Count > 0;
            if (!changed && wrote.TryGetValue(fn, out var had))
                return had;
            var b = new StringBuilder();
            var of = new HashSet<long>();
            Write(b, null, fn, "", false, of);
            if (changed)
                lock (edits)
                    changed = of.Any(edits.ContainsKey);
            if (!changed)
                return wrote[fn] = b.ToString();
            Write(b, null, fn, "", true);
            return b.ToString(); // found by what it was, too: else it could not be put back
        }
        (string text, List<Place> spots) Compose(long id, bool first = false, HashSet<long> shown = null)
        {
            var b = new StringBuilder();
            var spots = new List<Place>();
            var all = Drawn();
            if (id >= Sought)
            {
                string words;
                lock (sought)
                    words = sought[(int)(id - Sought)];
                const int Most = 300;
                List<(long cls, long fn)> l;
                if (words[0] == '?')
                {
                    words = words[1..];
                    var hit = new ConcurrentBag<(long, long)>();
                    Parallel.ForEach(all, x => { if (One(x.fn).Contains(words, StringComparison.OrdinalIgnoreCase)) hit.Add(x); });
                    l = hit.ToList();
                    b.Append($"// {(l.Count == 1 ? "1 function has" : $"{l.Count:N0} functions have")} \"{words}\" in it{(l.Count > Most ? $", of which the first {Most} are shown" : "")}.\n");
                }
                else
                {
                    int cut = words.LastIndexOf('.');
                    l = all.Where(x => U.NameOf(x.fn) == words[(cut + 1)..] && (cut < 0 || U.NameOf(x.cls) == words[..cut])).ToList();
                }
                foreach (var (cls, fn) in l.OrderBy(x => U.NameOf(x.cls), StringComparer.OrdinalIgnoreCase).ThenBy(x => U.NameOf(x.fn)).Take(Most))
                {
                    if (b.Length > 0)
                        b.Append('\n');
                    b.Append($"// {U.NameOf(cls)}\n");
                    Write(b, spots, fn, "", first, shown);
                }
                return (b.ToString(), spots);
            }
            var own = all.Where(x => x.cls == id).Select(x => x.fn).ToList();
            if (own.Count == 0 && !U.IsObject(id))
            {
                SourceWhy = "The game has thrown this away.";
                return default;
            }
            if (own.Count == 0)
            {
                SourceWhy = U.NameOf(U.ClassOf(id))?.Contains("Blueprint") == true ? "Nothing is drawn in this Blueprint: it only has values and what it is built on." : "This class was written in C++. Its functions are machine code: open one from its list, and Pseudocode explains it.";
                return default;
            }
            long up = U.SuperOf(id);
            b.Append($"class {Plainly(U.NameOf(id))}{(up == 0 ? "" : " : " + Plainly(U.NameOf(up)))} {{\n");
            foreach (long f in U.Fields(id))
                if (Var(f) != "UberGraphFrame")
                    b.Append($"  {TypeText(f)} {Plainly(Var(f))};\n");
            own.Reverse();
            foreach (long fn in own.OrderBy(x => !(U.NameOf(x) ?? "").StartsWith("Receive")))
            {
                int was = b.Length;
                b.Append('\n');
                int from = b.Length;
                Write(b, spots, fn, "  ", first, shown);
                if (b.Length == from)
                    b.Length = was;
            }
            b.Append("}\n");
            return (b.ToString(), spots);
        }
        public ClassInfo Script(string name)
        {
            name = name.Trim();
            if (name.StartsWith('?'))
            {
                if (name.Length < 3)
                    return null;
            }
            else
            {
                if (Classes().Any(c => c.Name == name))
                    return null;
                int cut = name.LastIndexOf('.');
                var n = name[(cut + 1)..].Trim('`');
                name = cut < 0 ? n : name[..cut] + "." + n;
                if (!Drawn().Any(x => U.NameOf(x.fn) == n && (cut < 0 || U.NameOf(x.cls) == name[..cut])))
                    return null;
            }
            lock (sought)
            {
                int i = sought.IndexOf(name);
                if (i < 0)
                {
                    i = sought.Count;
                    sought.Add(name);
                }
                return new()
                {
                    Id = Sought + i,
                    Name = name[0] == '?' ? $"Functions with \u201C{name[1..]}\u201D" : name
                };
            }
        }
        public string Source(long id)
        {
            SourceWhy = null;
            return Compose(id).text;
        }
        public int LineOf(GameMethod m)
        {
            long id = U.OuterOf(m.Id);
            return Source(id) is { } t && Regex.Match(t, $@"(?m)^  \S.* {Regex.Escape(Plainly(m.Name))}\(") is { Success: true } x ? t.AsSpan(0, x.Index).Count('\n') + 1 : 0;
        }
        public string Within(long id, int line)
        {
            var l = (Source(id) ?? "").Split('\n');
            for (int i = Math.Min(line, l.Length) - 1; i >= 0; i--)
                if (Regex.Match(l[i], @"^(?:  )?[\w<>, ]+ (`[^`]+`|\w+)\(.*\) \{$") is { Success: true } m && !l[i].TrimStart().StartsWith("if "))
                    return (id < Sought ? U.NameOf(id) : Enumerable.Range(1, i).Select(k => l[i - k]).FirstOrDefault(x => x.StartsWith("// "))?[3..]) + "." + m.Groups[1].Value.Trim('`');
            return null;
        }

        static IEnumerable<(string word, string sign)> Signs => Drawing.signs.Select(s => (s.Key, s.Value.sign));
        /* which statements of a shared function were told by one of its events */
        internal Dictionary<long, HashSet<int>> Reads_; internal List<string> Untold()
        {
            var o = new List<string>();
            foreach (var (cls, fn) in Drawn())
            {
                var d = new Drawing(this, FunOf(fn), U.ScriptOf(fn), null);
                if (!d.Shared)
                    continue;
                var left = d.Code.Where(s => s.Op is not (0x06 or 0x4C or 0x4D or 0x53 or 0x0B or 0x4E or 0x5A or 0x5E or 0x50 or 0x04) && !(Reads_.GetValueOrDefault(fn)?.Contains(s.At) == true)).ToList();
                if (left.Count > 0)
                    o.Add($"{U.NameOf(cls)}.{U.NameOf(fn)}: {left.Count} of {d.Code.Count} statements, first at {left[0].At:X} ({left[0].Op:X2})");
            }
            return o;
        }
        internal IEnumerable<(string name, string why, string text)> ProofOfDrawings() => Drawn().AsParallel().Select(x => { var name = $"{U.NameOf(x.cls)}.{U.NameOf(x.fn)}"; string t; try { t = One(x.fn); } catch (Exception e) { return (name, e.GetType().Name + " " + e.Message, ""); } int i = t.IndexOf("can't read this one: "); return (name, i < 0 ? null : t[(i + 21)..].Split('\n')[0], t); });
    }
}
