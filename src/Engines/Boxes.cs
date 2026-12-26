using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCEngine
{
    /// <summary>What an array, a list or a dictionary holds: things of one size, one after the other.</summary>
    public sealed class Held
    {
        public long First, Count; public int Size; /* what one of them is made of; a plain one has a single part without a name */ public List<Field> Parts = new(); /* what a place is called: null when they are only numbered, and null for a place nothing is in */ public Func<long, string> Key;
        /* where each entry is, when they don't lie side by side; and what the one at a place is, when every entry may be something else */
        public long[] Spots; public Func<long, Field> Each; public long At(long i) => Spots == null ? First + i * Size : Spots[i]; public Field Part(long at) => Each?.Invoke(at) ?? Parts[0];
        /* the part that says which an entry is, in a list of a kind and its number */
        public Field Tag => Parts.Where(f => f.Names != 0).OrderByDescending(f => Cheats.Tagging(f.Name)).FirstOrDefault();
        public bool Plain => Parts.Count == 1 && Parts[0].Name == ""; public string Name(long i) => Key == null ? i.ToString() : Key(i);
        public long Find(string key)
        {
            if (Key == null)
                return long.TryParse(key, out var n) && n >= 0 && n < Count ? n : -1;
            for (long i = 0; i < Count; i++)
                if (string.Equals(Key(i), key, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }
        public IEnumerable<(string name, long at)> All(int max)
        {
            int n = 0;
            for (long i = 0; i < Count && n < max; i++)
                if (Name(i) is { } s)
                {
                    n++;
                    yield return (s, At(i));
                }
        }

        /// <summary>
        /// The lists and dictionaries of C#, whichever runtime made them, once it is known how an array is laid out. row: the parts of an array's things, their size and where the first one is.
        /// </summary>
        public static Held Of(IEngine e, Proc p, long at, Func<long, (int first, int size, long count, List<Field> parts)?> row, Func<long, string> said)
        {
            if (at == 0)
                return null;
            long k = e.ClassAt(at);
            if (k == 0)
                return null;
            if (row(at) is { } a)
                return a.count is < 0 or > 1 << 28 ? null : new Held { First = at + a.first, Size = a.size, Count = a.count, Parts = a.parts };
            var fs = e.Get(k)?.Fields;
            if (fs == null)
                return null;
            Field F(params string[] names) => fs.FirstOrDefault(f => !f.Static && names.Contains(f.Name));
            Held Box(Field f) => f?.Kind == Kind.Pointer && p.ReadPtr(at + f.Offset) is var to and not 0 && row(to) is { } b && b.count is >= 0 and < 1 << 28 ? new Held { First = to + b.first, Size = b.size, Count = b.count, Parts = b.parts } : null;
            /* a description of an item, by the name in it */
            string Named(long o) => (e as UnityView)?.Called(o) is { Length: > 0 } own ? own : e.Get(e.ClassAt(o))?.Fields?.Where(x => !x.Static && x.Kind == Kind.Pointer && Cheats.Naming(x.Name)).OrderBy(x => x.Name.Length).Select(x => p.ReadPtr(x.In(p, o)) is var t and not 0 ? said(t) : null).FirstOrDefault(t => !string.IsNullOrEmpty(t));
            string Text(Field f, long there)
            {
                if (f.Kind == Kind.Pointer)
                {
                    long o = p.ReadPtr(there);
                    return o == 0 ? null : said(o) ?? Named(o) ?? e.NameAt(o) + " " + o.ToString("X");
                }
                int size = Values.Size(f.Kind, p.PtrSize);
                if (size == 0)
                    return null;
                var raw = p.Read(there, size);
                return f.Names != 0 && e.Word(f.Names, (long)Values.Number(f.Kind, raw), size) is { } w ? w : Values.Show(f.Kind, raw);
            }
            if (F("_size") is { } many && Box(F("_items", "_array")) is { } list)
            {
                list.Count = Math.Clamp(p.I32(at + many.Offset), 0, list.Count);
                return list;
            }
            if (F("_entries", "entries") is { } es && F("_count", "count") is { } n && Box(es) is { } d)
            {
                Field P(string s) => d.Parts.FirstOrDefault(x => x.Name == s);
                var key = P("key");
                var hash = P("hashCode");
                var next = P("next");
                if (key == null)
                    return null;
                d.Count = Math.Clamp(p.I32(at + n.Offset), 0, d.Count);
                long first = d.First;
                int size = d.Size;
                // an entry given back keeps its place: older runtimes mark it in the hash, newer ones in the link to the next
                d.Key = i => { long o = first + i * size; return next != null && p.I32(o + next.Offset) < -1 || hash != null && e is UnityView && p.I32(o + hash.Offset) < 0 ? null : Text(key, o + key.Offset); };
                d.Parts = d.Parts.Where(x => x.Name == "value" || x.Name.StartsWith("value.")).Select(x => As(x, x.Name == "value" ? "" : x.Name[6..])).ToList();
                return d;
            }
            if (Box(F("valueSlots")) is { } vs && Box(F("keySlots")) is { } ks && Box(F("linkSlots")) is { } ls && F("touchedSlots") is { } used && ls.Parts.FirstOrDefault(x => x.Name == "HashCode") is { } mark && ks.Plain) // the dictionaries of old Unity versions
            {
                vs.Count = Math.Clamp(p.I32(at + used.Offset), 0, vs.Count);
                vs.Key = i => p.I32(ls.First + i * ls.Size + mark.Offset) >= 0 ? null : Text(ks.Parts[0], ks.First + i * ks.Size);
                return vs;
            }
            return null;
        }
        public static Field As(Field f, string name, int offset = -1) => new() { Name = name, Type = f.Type, Kind = f.Kind, Names = f.Names, Offset = offset < 0 ? f.Offset : offset, Owner = f.Owner, Length = f.Length, Target = f.Target, Prop = f.Prop, Via = f.Via, Where = f.Where };
        /// <summary>A structure's fields as they lie inside something else. Some runtimes count them as if it stood alone, with an object's head in front.</summary>
        public static List<Field> Bare(IEnumerable<Field> fields, int head)
        {
            var l = fields.Where(f => !f.Static).ToList();
            int from = l.Count > 0 && l.Min(f => f.Offset) == head ? head : 0;
            return l.Select(f => As(f, f.Name, f.Offset - from)).ToList();
        }
    }

    public sealed partial class UnityView
    {
        readonly ConcurrentDictionary<long, (int size, List<Field> parts)> rows = new();
        /// <summary>What an array of this class holds; size 0 for a class that is no array.</summary>
        (int size, List<Field> parts) RowOf(long k) => rows.GetOrAdd(k, _ =>
        {
            lock (gate)
            {
                if (!Strs(Each("class_get_name", new[] { k }))[0].EndsWith("[]") || !u.Has(f + "class_get_element_class") || !u.Has(f + "class_array_element_size") || !u.Has(f + "class_get_type"))
                    return (0, null);
                long e = Each("class_get_element_class", new[] { k })[0];
                if (e == 0)
                    return (0, null);
                var type = Each("class_get_type", new[] { e });
                var name = Strs(Each("type_get_name", type))[0];
                if ((Each("class_is_valuetype", new[] { e })[0] & 0xFF) == 0)
                    return (p.PtrSize, new() { new Field { Name = "", Type = name, Kind = Kind.Pointer } });
                int size = (int)Each("class_array_element_size", new[] { e })[0];
                if (size is < 1 or > 0x10000)
                    return (0, null);
                var kind = Kinds(type, Each("type_get_type", type))[0];
                if (kind != Kind.Auto)
                    return (size, new() { new Field { Name = "", Type = name, Kind = kind, Names = lists.GetValueOrDefault(type[0]) } });
                return (size, Held.Bare(Get(e).Fields, 2 * p.PtrSize));
            }
        });
        public Held Holds(long at, Field f) => Held.Of(this, p, f == null ? at : f.Kind == Kind.Pointer ? Ptr(at) : 0, o => ClassAt(o) is var k and not 0 && RowOf(k) is { size: > 0 } r ? (4 * p.PtrSize, r.size, (uint)Ptr(o + 3 * p.PtrSize), r.parts) : null, Said1);
        public Dictionary<long, string> Listed(long id)
        {
            Word(id, 0, 4);
            return words.GetValueOrDefault(id);
        }
    }

    public sealed partial class NetView
    {
        readonly ConcurrentDictionary<long, (int first, int size, List<Field> parts)> rows = new();
        (int first, int size, List<Field> parts) RowOf(long k, long at) => rows.GetOrAdd(k, _ =>
        {
            lock (gate)
            {
                if (Ask("array " + at) is not { Count: > 0 } l)
                    return (0, 0, null);
                var r = l[0];
                int size = int.Parse(r[1]), first = int.Parse(r[2]);
                var kind = K(r[3]);
                if (kind != Kind.Auto || r[6] != "1")
                    return (first, size, new() { new Field { Name = "", Type = r[4], Kind = r[6] == "1" ? kind : Kind.Pointer, Names = L(r[5]) } });
                return (first, size, Held.Bare(Ask("fields " + r[0]).Select(x => new Field { Name = Tidy(x[0]), Type = x[1], Offset = int.Parse(x[2]) - p.PtrSize, Static = x[3] == "1", Kind = K(x[5]), Names = L(x[6]) }), -1));
            }
        });
        public Held Holds(long at, Field f) => Held.Of(this, p, f == null ? at : f.Kind == Kind.Pointer ? Ptr(at) : 0, o => ClassAt(o) is var k and not 0 && RowOf(k, o) is { size: > 0 } r ? (r.first, r.size, p.I32(o + p.PtrSize), r.parts) : null, Said);
        public Dictionary<long, string> Listed(long id)
        {
            Word(id, 0, 4);
            return words.GetValueOrDefault(id);
        }
    }

    public sealed partial class UnrealView
    {
        /// <summary>The properties a list is made of: one for an array, two for a map. They follow the list's own record and name it as their owner.</summary>
        List<long> Inner(long f)
        {
            var o = new List<long>();
            for (int i = U.PropInnerOff; i <= U.PropInnerOff + 0x18; i += 8)
            {
                long c = Ptr(f + i);
                if (c <= 0x10000)
                    continue;
                if (U.Legacy ? i < U.PropInnerOff + 0x10 && U.IsObject(c) && U.FieldType(c)?.EndsWith("Property") == true : p.TryRead(c + 0x10, 8, out var by) && (BitConverter.ToInt64(by) & ~7L) == f)
                    o.Add(c);
            }
            return o;
        }
        /// <summary>What a property is, in one word: what a structure or object is of, not only that it is one.</summary>
        string Plain(long f)
        {
            var t = U.FieldType(f) ?? "?";
            if (t is "ArrayProperty" or "MapProperty" or "SetProperty")
                return t[..^8] + (Inner(f) is { Count: > 0 } i ? "<" + string.Join(", ", i.Take(2).Select(Plain)) + ">" : "");
            long to = t is "StructProperty" or "ObjectProperty" or "ObjectPtrProperty" or "ClassProperty" or "WeakObjectProperty" or "SoftObjectProperty" ? Ptr(f + U.PropInnerOff) : EnumOf(f, t);
            return to > 0 && U.NameOf(to) is { } n ? n : t switch
            {
                "StrProperty" => "String",
                "IntProperty" => "Int",
                _ => t.Replace("Property", "")
            };
        }
        readonly ConcurrentDictionary<long, (List<Field> key, List<Field> parts, int size, int second)> made = new();
        List<Field> Parts(long f)
        {
            var o = new List<Field>();
            if (U.FieldType(f) == "StructProperty")
            {
                for (long q = Ptr(f + U.PropInnerOff); q != 0; q = U.SuperOf(q))
                    Add(o, q, "", 0, 1, "");
                if (o.Count > 0)
                    return o;
            }
            One(o, f, "", -p.I32(f + U.PropOffsetOff), 2, "");
            return o.Select(x => Held.As(x, "")).Take(1).ToList();
        }
        public Held Holds(long at, Field f)
        {
            if (f == null || f.Prop == 0 || f.Kind == Kind.Bytes || !p.TryRead(at, 0x38, out var b))
                return null;
            long data = BitConverter.ToInt64(b);
            int n = BitConverter.ToInt32(b, 8), room = BitConverter.ToInt32(b, 12);
            if (n < 0 || room < n || n > 1 << 24)
                return null;
            (List<Field> key, List<Field> parts, int size, int second) m;
            lock (gate)
                m = made.GetOrAdd(f.Prop, _ =>
            {
                var i = Inner(f.Prop);
                int Size(long x) => p.I32(x + U.PropBase + 4) * Math.Max(1, p.I32(x + U.PropBase));
                static int Up(int x, int by) => (x + by - 1) / by * by;
                int Round(long x) => Parts(x) is { Count: > 0 } l ? l.Max(y => y.Kind is Kind.Auto or Kind.Bytes ? 8 : Math.Max(1, Values.Size(y.Kind, 8))) : 8;
                if (i.Count == 0)
                    return default;
                if (f.Type.StartsWith("Array"))
                    return (null, Parts(i[0]), Size(i[0]), 0);
                if (f.Type.StartsWith("Set"))
                    return (Parts(i[0]).Take(1).ToList(), Parts(i[0]), Up(Up(Size(i[0]), 4) + 8, Math.Max(4, Round(i[0]))), 0);
                if (i.Count < 2)
                    return default;
                int second = Up(Size(i[0]), Round(i[1])), pair = Up(second + Size(i[1]), Math.Max(Round(i[0]), Round(i[1])));
                return (Parts(i[0]), Parts(i[1]).Select(x => Held.As(x, x.Name, x.Offset + second)).ToList(), Up(Up(pair, 4) + 8, Math.Max(4, Math.Max(Round(i[0]), Round(i[1])))), second); // a map's pairs are each followed by two numbers it finds them by
            });
            if (m.size <= 0)
                return null;
            var h = new Held { First = data, Size = m.size, Count = n, Parts = m.parts };
            if (m.key == null)
                return h;
            if (m.key.Count == 0)
                return null;
            bool alone = m.key.Count == 1 && !f.Type.StartsWith("Set");
            if (!alone && !f.Type.StartsWith("Set"))
                return null;
            var k = m.key[0];
            long far = BitConverter.ToInt64(b, 0x20);
            var bits = far != 0 ? p.Read(far, (n + 31) / 32 * 4) : b[0x10..0x20];
            h.Key = i => (bits[i >> 3] >> (int)(i & 7) & 1) == 0 ? null : !alone ? i.ToString() : k.Kind is Kind.Auto or Kind.Bytes ? Said(data + i * m.size, k)?.Trim('"') is { Length: > 0 } s ? s : i.ToString() : k.Kind == Kind.Pointer ? U.NameOf(p.ReadPtr(data + i * m.size + k.Offset)) : p.Read(data + i * m.size + k.Offset, Values.Size(k.Kind, 8)) is var raw && k.Names != 0 && Word(k.Names, (long)Values.Number(k.Kind, raw), raw.Length) is { } w ? w : Values.Show(k.Kind, raw);
            return h;
        }
        public Dictionary<long, string> Listed(long id)
        {
            lock (gate)
                return ListOf(id);
        }
    }
}
