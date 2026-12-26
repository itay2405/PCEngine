using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Two numbers of a class that behave like something that empties and fills: what there is, and the most there can be.</summary>
    public sealed record Gauge(ClassInfo Class, int At, int Most, Kind Kind, double Score, int Seen, int Full, string Shown)
    { /* the most, for a game that doesn't keep it next to it */
        public double Round
        {
            get; init;
        } /* what the most was in each object */
        internal List<(long at, int most)> Of
        {
            get; init;
        }
        public string Name => CppView.Label(Kind, At); public string Top => Most < 0 ? Round.ToString(System.Globalization.CultureInfo.InvariantCulture) : "\"" + CppView.Label(Kind, Most) + "\"";
    }

    /// <summary>C++ keeps the names of classes but not of what is in them. What a number does gives it away instead.</summary>
    public sealed partial class CppView
    {
        /// <summary>A field nobody named, by what it holds and where: float_10 is the real number 10h into the object.</summary>
        public static string Label(Kind k, int at) => (k switch { Kind.Float => "float_", Kind.Double => "double_", Kind.Int64 => "long_", Kind.Int16 => "short_", Kind.Byte => "byte_", _ => "int_" }) + at.ToString("X");
        public Field Unnamed(string name)
        {
            int cut = name.IndexOf('_');
            if (cut < 3 || !int.TryParse(name[(cut + 1)..], System.Globalization.NumberStyles.HexNumber, null, out int at) || at is < 0 or > 0x100000)
                return null;
            Kind? k = name[..cut] switch
            {
                "float" => Kind.Float,
                "double" => Kind.Double,
                "long" => Kind.Int64,
                "short" => Kind.Int16,
                "byte" => Kind.Byte,
                "int" => Kind.Int32,
                _ => null
            };
            return k == null ? null : new Field { Name = name, Kind = k.Value, Offset = at, Type = Values.Name(k.Value) };
        }

        Dictionary<long, List<long>> census; DateTime counted;
        /// <summary>Every living object by its class, found in one pass through the game's memory.</summary>
        Dictionary<long, List<long>> Census()
        {
            lock (tables)
            {
                if (census != null && DateTime.UtcNow - counted < TimeSpan.FromSeconds(20))
                    return census;
                var o = new Dictionary<long, List<long>>();
                foreach (var (at, value) in Engines.Holding(p, tables.Keys.Where(k => !placed.Contains(k)).ToHashSet(), 4_000_000, true))
                    (o.TryGetValue(value, out var l) ? l : o[value] = new()).Add(at);
                counted = DateTime.UtcNow;
                var line = o.SelectMany(x => x.Value.Select(a => (a, x.Key))).OrderBy(x => x.a).ToArray();
                ends = line.Select(x => x.a).ToArray();
                whose = line.Select(x => x.Key).ToArray();
                return census = o;
            }
        }
        Dictionary<string, List<long>> kin;
        /// <summary>The tables of a class and of those built on it, where theirs is the first thing in the object.</summary>
        List<long> Kin(string name)
        {
            kin ??= tables.SelectMany(t => t.Value.Bases.Where(b => b.at == 0).Select(b => b.name).Append(t.Value.Name).Distinct().Select(n => (n, t.Key))).GroupBy(x => x.n).ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());
            return kin.GetValueOrDefault(name) ?? new();
        }
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids)
        {
            var c = Census();
            return ids.Distinct().ToDictionary(id => id, id => tables.TryGetValue(id, out var t) ? roads.ContainsKey(id) ? End(id) != 0 ? 1 : 0 : placed.Contains(id) ? 1 : Kin(t.Name).Sum(k => c.TryGetValue(k, out var l) ? l.Count : 0) : 0);
        }

        /// <summary>The places in the game's own file that lead to an object: they are the same every time it runs. Those only one leads to come first.</summary>
        public List<(string name, long at)> Roots()
        {
            var of = new Dictionary<long, long>();
            foreach (var (k, l) in Census())
                foreach (var a in l)
                    of[a] = k;
            var o = Statics().Select(x => (x.slot, at: x.value, k: of[x.value]));
            return o.GroupBy(x => x.at).Select(g => g.First()).GroupBy(x => x.k).OrderBy(g => g.Count()).ThenByDescending(g => Cheats.Person(tables[g.Key].Name)).SelectMany(g => g.Take(3)).Select(x => ($"{tables[x.k].Name} at {p.Main.Name}+{x.slot - p.Main.Base:X}", x.at)).ToList();
        }

        /// <summary>The way to an object from a fixed place in the game's file, in the words of Address: "game.exe+17E0A8 > 0".</summary>
        public sealed record Way(string Place, long At, long Class);
        Way me; DateTime asked;
        /// <summary>The object that is you: of a class named like a player, and the one the game keeps a pointer to in its own file, or in an object such a pointer leads to.</summary>
        public Way Me()
        {
            lock (tables)
            {
                if (DateTime.UtcNow - asked < TimeSpan.FromSeconds(5) && (me == null || Plainly(me.At) == me.Class))
                    return me;
                if (me != null && Address.Parse(me.Place)?.Resolve(p) is { } same && same != 0 && Plainly(same) == me.Class)
                {
                    asked = DateTime.UtcNow;
                    return me = me with
                    {
                        At = same
                    };
                }
                List<(long slot, long value)> bare = null;
                var c = Census();
                var you = new Dictionary<long, long>();
                foreach (var (k, l) in c)
                    if (Cheats.Person(tables[k].Name) >= 4)
                        foreach (var a in l.Take(5000))
                            you[a] = k;
                me = null;
                asked = DateTime.UtcNow;
                if (you.Count == 0)
                    return null;
                var fixed_ = Statics();
                var roots = fixed_.GroupBy(r => r.value).Select(g => g.First()).Take(30_000).ToList();
                // you are built like the others: PlayerIns and EnemyIns are both a ChrIns, PlayerSession is not
                var rank = you.Values.Distinct().ToDictionary(k => k, k => Cheats.Person(tables[k].Name) - 0.3 * Cheats.Words(tables[k].Name).Length - 0.01 * Math.Min(100, Living(new[] { k })[k]) + (tables[k].Bases.Where(b => b.at == 0).Any(b => Kin(b.name).Any(o => o != k && c.ContainsKey(o) && Cheats.Person(tables[o].Name) is >= 2 and < 4)) ? 3 : 0));
                var ways = roots.Where(r => you.ContainsKey(r.value)).Select(r => (r.slot, at: -1, to: r.value)).Concat(roots.AsParallel().SelectMany(r => Links(r.value, 0x20000, false).Where(x => you.ContainsKey(x.to)).Select(x => (r.slot, x.at, x.to)))).ToList();
                // the world that holds you may be of a class the compiler left no name for
                if (ways.Count == 0)
                {
                    var files = p.Modules().Select(x => (x.Base, End: x.Base + x.Size)).ToArray();
                    bare = (fixed_ = Statics(v => v % p.PtrSize == 0 && !files.Any(f => v >= f.Base && v < f.End))).GroupBy(r => r.value).Select(g => g.First()).Take(30_000).ToList();
                    var starts = bare.Select(r => r.value).Concat(c.Values.SelectMany(l => l)).Distinct().OrderBy(a => a).ToArray();
                    int Room(long at)
                    {
                        int i = Array.BinarySearch(starts, at) + 1;
                        return i < starts.Length ? (int)Math.Min(0x4000, starts[i] - at) : 0x4000;
                    } /* what lies behind the next object isn't its own */
                    ways = bare.AsParallel().SelectMany(r => Links(r.value, Room(r.value), false).Where(x => you.ContainsKey(x.to)).Select(x => (r.slot, x.at, x.to))).ToList();
                }
                if (ways.Count == 0)
                    return null;
                double high = ways.Max(w => rank[you[w.to]]);
                ways = ways.Where(w => rank[you[w.to]] > high - 0.5).ToList();
                // several fixed places can hold the same object right now; each of them is asked how often the code names it
                var first = ways.Select(w => w.slot).ToHashSet();
                var value = fixed_.Where(r => first.Contains(r.slot)).ToDictionary(r => r.slot, r => r.value);
                var wanted = value.Values.ToHashSet();
                var twins = fixed_.Where(r => wanted.Contains(r.value)).ToLookup(r => r.value, r => r.slot);
                ways = ways.SelectMany(w => twins[value[w.slot]].Select(s => (slot: s, w.at, w.to))).ToList();
                var spoken = Uses(ways.Select(w => w.slot));
                var held = ways.Select(w => w.to).Distinct().ToList() is { Count: > 1 } many ? Engines.Holding(p, many.ToHashSet(), 200_000, true).GroupBy(x => x.value).ToDictionary(g => g.Key, g => g.Count()) : new();
                var best = ways.OrderByDescending(w => (w.at < 0 ? 1 : 0) + Math.Log2(1 + held.GetValueOrDefault(w.to)) + Math.Log2(1 + spoken[w.slot]) / 2 - (bare == null ? 0 : Math.Log2(1 + w.at / p.PtrSize) /* the further in, the likelier it's a neighbour's */)).ThenBy(w => w.slot).ThenBy(w => w.at).First();
                asked = DateTime.UtcNow;
                return me = new($"{p.Main.Name}+{best.slot - p.Main.Base:X} > {(best.at < 0 ? "" : $"{best.at:X} > ")}0", best.to, you[best.to]);
            }
        }
        /// <summary>How often the game's code names each of these places. The one that holds you is named all over; one that held you a moment ago, to follow with the camera, is not.</summary>
        Dictionary<long, int> Uses(IEnumerable<long> places)
        {
            var o = places.Distinct().ToDictionary(x => x, x => 0);
            if (o.Count < 2)
                return o;
            long low = o.Keys.Min(), high = o.Keys.Max();
            var b = p.Image(p.Main);
            long at = p.Main.Base;
            for (int i = 0; i + 4 <= b.Length; i++)
            {
                int v = BitConverter.ToInt32(b, i);
                long to = p.Is64 ? at + i + 4 + v : (uint)v;
                if (to >= low && to <= high && o.TryGetValue(to, out int n))
                    o[to] = n + 1;
            }
            return o;
        }
        /// <summary>Your own object of a class: you yourself, or what hangs from you by one or two pointers.</summary>
        public Way Mine(long id)
        {
            if (roads.ContainsKey(id))
                return End(id) is var its and not 0 ? new(Road(id), its, id) : null;
            if (Me() is not { } m)
                return null;
            var kin = Kin(tables[id].Name).ToHashSet();
            if (kin.Contains(m.Class))
                return m;
            string to = m.Place[..^1];
            bool Is(long at) => ClassAt(at) is var k and not 0 && kin.Contains(k);
            var first = Links(m.At, 0x2000, false);
            // where yours hangs, everyone else's hangs too
            var c = Census();
            var peers = tables[m.Class].Bases.Where(b => b.at == 0 && Cheats.Person(b.name) >= 2).SelectMany(b => Kin(b.name)).Append(m.Class).Distinct().SelectMany(k => c.GetValueOrDefault(k) ?? new()).Where(a => a != m.At).Take(12).ToList();
            long At(long a, int o) => p.TryRead(a + o, p.PtrSize, out var b) ? p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0) : 0;
            var same = (c.GetValueOrDefault(m.Class) ?? new()).Where(a => a != m.At).Take(8).ToList();
            bool Everyone(int at, int deep) => same.Count > 0 && All(same, at, deep) || All(peers, at, deep);
            bool All(List<long> who, int at, int deep)
            {
                var l = who.Select(a => At(a, at)).Select(a => deep < 0 || a == 0 ? a : At(a, deep)).ToList();
                l.RemoveAll(a => a == 0); /* only some have one: the others are no players */
                return l.Count == 0 ? who.Count == 0 : l.Count(Is) * 2 >= l.Count;
            }
            foreach (var (at, o) in first)
                if (Is(o) && Everyone(at, -1))
                    return new($"{to}{at:X} > 0", o, ClassAt(o));
            foreach (var (at, o) in first.Where(x => ClassAt(x.to) == 0))
                foreach (var (deep, x) in Links(o, 0x200, false))
                    if (Is(x) && Everyone(at, deep))
                        return new($"{to}{at:X} > {deep:X} > 0", x, ClassAt(x));
            return null;
        }
        Dictionary<long, (string way, int deep, int size)> yours; long[] starts; long toured; DateTime walked; readonly Dictionary<long, int> sizes = new();
        /// <summary>How big the objects of a class are at most, from those there are.</summary>
        int SizeOf(long k)
        {
            lock (sizes)
            {
                if (sizes.TryGetValue(k, out int n))
                    return n;
            }
            var l = Census().GetValueOrDefault(k) ?? new();
            if (l.Count > 64)
            {
                int step = l.Count / 64;
                l = l.Where((_, i) => i % step == 0).Take(64).ToList();
            }
            int z = l.Count == 0 ? 0x1000 : Size(l, 0x4000, Few(l.Count));
            lock (sizes)
                return sizes[k] = z;
        }
        /// <summary>Everything that hangs from the player, three pointers deep, with the way to it. Other characters and what the whole game shares don't belong to anyone.</summary>
        Dictionary<long, (string way, int deep, int size)> Yours()
        {
            lock (tables)
            {
                var m = Me();
                if (yours != null && toured == (m?.At ?? 0) && DateTime.UtcNow - walked < TimeSpan.FromSeconds(20))
                    return yours;
                var o = new Dictionary<long, (string way, int deep, int size)>();
                toured = m?.At ?? 0;
                lock (sizes)
                    sizes.Clear();
                if (m != null || roads.Count > 0)
                {
                    var shared = Statics().Select(x => x.value).ToHashSet();
                    var folk = m == null ? new HashSet<long>() : tables[m.Class].Bases.Where(b => b.at == 0 && Cheats.Person(b.name) >= 2).SelectMany(b => Kin(b.name)).Append(m.Class).ToHashSet();
                    var files = p.Modules().Select(x => (x.Base, End: x.Base + x.Size)).ToArray();
                    if (m != null)
                        o[m.At] = (m.Place[..^4], 0, Math.Max(0x800, SizeOf(m.Class)));
                    foreach (var id in roads.Keys)
                        if (End(id) is var its and not 0 && Road(id) is var way && way.EndsWith(" > 0") && told.TryGetValue(tables[id].Name, out var part))
                            o.TryAdd(its, (way[..^4], 0, part.Fields.Max(f => f.Offset) + 0x100));
                    var front = o.Keys.ToList();
                    for (int deep = 1; deep <= 3 && o.Count < 20_000; deep++)
                    {
                        var next = front.AsParallel().AsOrdered().SelectMany(a => { var (way, _, size) = o[a]; return Links(a, size, false).Select(x => (way: $"{way} > {x.at:X}", x.to)); }).Where(x => !shared.Contains(x.to) && !files.Any(f => x.to >= f.Base && x.to < f.End)).ToList();
                        front = new();
                        foreach (var (way, to) in next)
                        {
                            if (o.Count >= 20_000)
                                break;
                            if (o.ContainsKey(to))
                                continue;
                            long k = ClassAt(to);
                            if (k != 0 && folk.Contains(k))
                                continue;
                            if (k == 0)
                            {
                                int i = Array.BinarySearch(ends, to);
                                i = i < 0 ? ~i : i;
                                if (i > 0 && to - ends[i - 1] < SizeOf(whose[i - 1]))
                                    continue; /* the middle of an object */
                                int room = i < ends.Length ? (int)Math.Min(0x400, ends[i] - to) : 0x400;
                                if (room < 8 || !p.TryRead(to, 4, out _))
                                    continue;
                                o[to] = (way, deep, room);
                            }
                            else
                                o[to] = (way, deep, SizeOf(k));
                            front.Add(to);
                        }
                    }
                }
                starts = o.Keys.OrderBy(x => x).ToArray();
                walked = DateTime.UtcNow;
                return yours = o;
            }
        }
        /// <summary>Whose a place is: the object it lies in, and the way to it when that hangs from the player.</summary>
        public Owned Owner(long at)
        {
            bool Leads(Owned x) => x?.Way == null || x.Way.Resolve(p) == at;
            if (Whose(at) is var o && Leads(o))
                return o;
            lock (tables)
                if (DateTime.UtcNow - counted > TimeSpan.FromSeconds(1))
                {
                    census = null;
                    yours = null;
                } /* a new level: everything stands somewhere else now */
            o = Whose(at);
            return Leads(o) ? o : o with
            {
                Way = null
            };
        }
        Owned Whose(long at)
        {
            var o = Yours();
            int i = Array.BinarySearch(starts, at);
            if (i < 0)
                i = ~i - 1;
            for (int k = i; k >= 0 && k > i - 4 && at - starts[k] < 0x4000; k--)
                if (o[starts[k]] is var y && at - starts[k] < y.size)
                {
                    long c = ClassAt(starts[k]);
                    var cls = c == 0 ? null : tables[c].Name;
                    return new($"{(cls == null ? "yours" : Cheats.Last(cls.Replace("::", ".")))} +{at - starts[k]:X}", cls, null, Address.Parse($"{y.way} > {at - starts[k]:X}"), 10 - 2 * y.deep + (cls == null ? 0 : 1 + Cheats.Person(cls) / 4));
                }
            Census();
            int j = Array.BinarySearch(ends, at);
            if (j < 0)
                j = ~j - 1;
            if (j < 0 || at - ends[j] >= 0x4000 || at - ends[j] >= SizeOf(whose[j]))
                return null;
            var n = tables[whose[j]].Name;
            return new($"{Cheats.Last(n.Replace("::", "."))} +{at - ends[j]:X}", n, null, null, 0.5 + Math.Max(0, Cheats.Person(n)) / 4);
        }
        /// <summary>The pointers in an object, as far as it reaches.</summary>
        List<(int at, long to)> Links(long obj, int most, bool own = true)
        {
            int n = p.PtrSize;
            if (own && ends != null)
            {
                int i = Array.BinarySearch(ends, obj);
                if (i >= 0 && i + 1 < ends.Length)
                    most = (int)Math.Min(most, ends[i + 1] - obj);
            }
            var b = new byte[most];
            int got = p.ReadSome(obj, b, most);
            var o = new List<(int, long)>();
            for (int i = 0; i + n <= got; i += n)
                if ((n == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i)) is var v && v > 0x10000 && v % 4 == 0 && v != obj && (n == 4 || v < 0x7FFFFFFFFFFF))
                    o.Add((i, v));
            return o;
        }
        static int Few(int n) => n < 8 ? 0 : n / 8; /* leftovers of deleted objects may fit nothing */ long[] ends, whose; List<(long slot, long value)> Statics(Func<long, bool> wanted = null)
        {
            var of = wanted != null ? null : Census().Values.SelectMany(x => x).ToHashSet();
            int n = p.PtrSize;
            var o = new List<(long, long)>();
            foreach (var r in p.Map().Where(r => r.Writable && r.Module == p.Main))
            {
                var b = new byte[r.Size];
                int got = p.ReadSome(r.Base, b, b.Length);
                for (int i = 0; i + n <= got; i += n)
                    if ((n == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i)) is var v && v > 0x10000 && (n == 4 || v < 0x7FFFFFFFFFFF) && (of?.Contains(v) ?? wanted(v)))
                        o.Add((r.Base + i, v));
            }
            return o;
        }

        /// <summary>What looks like health, stamina and the rest. Each has to hold for every living object of its class: never below zero, never above its most.</summary>
        public List<Gauge> Gauges(int max = 40)
        {
            const int Sample = 64;
            static int Reach(int n) => n < 3 ? 0x800 : 0x2000;
            var living = Census();
            var o = new List<Gauge>();
            var taken = new HashSet<(string cls, int at)>();
            int ptr = p.PtrSize;
            bool people = living.Keys.Any(k => Cheats.Person(tables[k].Name) >= 2);
            bool crowd = tables.Keys.Any(k => Cheats.Person(tables[k].Name) >= 2 && Living(new[] { k })[k] >= 3);
            foreach (var (id, t) in tables.OrderBy(t => t.Value.Bases.Count))
            {
                var all = Kin(t.Name).SelectMany(k => living.TryGetValue(k, out var l) ? l : new()).ToList();
                if (all.Count == 0 || all.Count > 200_000)
                    continue;
                double who = Cheats.Person(t.Name);
                if (who < 0 || who == 0 && (people || all.Count < 3) || t.Name.Contains("<") || Bought(t.Name))
                    continue; /* one or two objects of anything prove nothing */
                if (all.Count > Sample)
                {
                    int step = all.Count / Sample;
                    all = all.Where((_, i) => i % step == 0).Take(Sample).ToList();
                }
                int size = Size(all, Reach(all.Count), Few(all.Count));
                var raw = new List<byte[]>();
                foreach (var a in all)
                {
                    var b = new byte[size];
                    int got = p.ReadSome(a, b, size);
                    if (got >= size || got >= 4 * ptr && all.Count < 8)
                    {
                        raw.Add(b);
                        size = Math.Min(size, got);
                    }
                }
                if (raw.Count == 0 || raw.Count == 1 && crowd)
                    continue;
                for (int at = ptr; at + 8 <= size; at += 4)
                    foreach (var kind in new[] { Kind.Float, Kind.Int32 })
                    {
                        if (taken.Contains((t.Name, at - 4)) /* that one's most */ || t.Bases.Any(b => b.at == 0 && (taken.Contains((b.name, at)) || taken.Contains((b.name, at - 4)))) || Fits(raw, at, at + 4, kind, size) is not { } f)
                            continue;
                        double score = f.score + who + (Fits(raw, at + 4, at + 8, kind, size) is { } more && more.full == raw.Count ? 1 : 0); // many games keep the most it can be with and without what one wears
                        if (raw.Count == 1)
                            score -= 4;
                        taken.Add((t.Name, at));
                        o.Add(new(Class(id), at, at + 4, kind, score, raw.Count, f.full, f.shown)
                        {
                            Of = all.Take(raw.Count).Select((a, i) => (a, BitConverter.ToInt32(raw[i], at + 4))).ToList()
                        });
                        break;
                    }
                // many games keep no most: then everyone who is unhurt has the same round number, and nobody has more
                if (who >= 2 && raw.Count >= 3)
                    for (int at = ptr; at + 4 <= size; at += 4)
                        foreach (var kind in new[] { Kind.Float, Kind.Int32 })
                        {
                            if (taken.Contains((t.Name, at)) || taken.Contains((t.Name, at - 4)) || t.Bases.Any(b => b.at == 0 && taken.Contains((b.name, at))))
                                continue;
                            var v = raw.Select(b => kind == Kind.Float ? BitConverter.ToSingle(b, at) : (double)BitConverter.ToInt32(b, at)).ToList();
                            double top = v.Max();
                            if (!(top >= 10 && top <= 100000) || !Round(top) || top % 90 == 0 || v.Count(x => !(x >= -20 * top) /* the dead can be below zero */ || x != 0 && Math.Abs(x) < 1e-4) > Few(raw.Count))
                                continue;
                            int full = v.Count(x => x == top);
                            int kinds = v.Distinct().Count();
                            if (full * 3 < raw.Count && !(top is 100 or 1000 && kinds >= 3))
                                continue;
                            taken.Add((t.Name, at));
                            o.Add(new(Class(id), at, -1, kind, who + 1.5 * full / raw.Count + (kinds == 1 ? -2 /* the same for everyone: as likely a setting */ : Math.Min(4, kinds - 1.0) * 0.9) + (top is 100 or 1000 ? 2 : top % 50 == 0 ? 0 : -1), raw.Count, full, $"{v[0]:0.##} of {top:0.##}")
                            {
                                Round = top
                            });
                            break;
                        }
            }
            // the most there can be stays the same for a while; a clock doesn't
            var likely = o.OrderByDescending(g => g.Score).Take(max * 3).ToList();
            System.Threading.Thread.Sleep(250);
            return likely.Where(g => g.Of == null || g.Of.Count(x => p.TryRead(x.at + g.Most, 4, out var b) && BitConverter.ToInt32(b) != x.most) <= Few(g.Of.Count)).Take(max).ToList();
        }
        /// <summary>How big the objects of a class are at most: one ends before the next begins. What sits at the same distance in nearly all of them is a part of them, unless it is another of the same class.</summary>
        int Size(List<long> all, int most, int few)
        {
            var own = all.Select(a => ClassAt(a)).ToHashSet();
            var next = all.Select(a => { var l = new List<(int at, long k)>(); int i = Array.BinarySearch(ends, a); if (i >= 0) for (i++; i < ends.Length && ends[i] - a < most && l.Count < 200; i++) l.Add(((int)(ends[i] - a), whose[i])); return l; }).ToList();
            var parts = all.Count < 3 ? new() : next.SelectMany(l => l).GroupBy(x => x).Where(g => g.Count() * 4 >= all.Count * 3 && !own.Contains(g.Key.k)).Select(g => g.Key).ToHashSet();
            return Math.Max(4 * p.PtrSize, next.Select(l => l.Where(x => !parts.Contains(x)).Select(x => x.at).DefaultIfEmpty(most).First()).OrderBy(x => x).ElementAt(few));
        }
        /// <summary>Classes of what games buy or borrow, by how their makers name them: physics, sound, menus.</summary>
        static bool Bought(string n) => n.StartsWith("hk") && n.Length > 3 && (char.IsUpper(n[2]) || char.IsUpper(n[3])) || n.StartsWith("hcl") || System.Text.RegularExpressions.Regex.IsMatch(n, @"^(std|physx|Scaleform|AK|Ak|FMOD|boost|Concurrency|nv|NvFlex|tbb|google|Json|btC|btS|ImGui|cv|CryptoPP|Havok)(::|(?=[A-Z][a-z]+::))");
        /// <summary>Another version of a game can have its numbers elsewhere. Names that say what can't be, such as more health than the most, are dropped with the rest of their class.</summary>
        void Doubt()
        {
            foreach (var x in told.Values.Where(x => !x.Fixed).ToList())
                foreach (var most in x.Fields.Where(f => f.Name.StartsWith("Max")))
                    if (x.Fields.FirstOrDefault(f => f.Name == most.Name[3..]) is { } f && all.FirstOrDefault(c => c.Name == x.Name) is { } c && Mine(c.Id) is { } m && p.TryRead(m.At + f.Offset, 4, out var a) && p.TryRead(m.At + most.Offset, 4, out var b))
                    {
                        double v = Values.Number(f.Kind, a), top = Values.Number(f.Kind, b);
                        if (v >= 0 && top > 0 && top < 1e7 && v <= top * 1.01)
                            continue;
                        Log.Write($"known: {x.Name}.{f.Name} is {v} of {top}, its names are not used");
                        told.Remove(x.Name);
                        known.Clear();
                        break;
                    }
        }
        /// <summary>Where a class keeps where somebody is: three numbers in a row, different for everyone, among the player's own things. Up is the one that differs least between characters standing around.</summary>
        public List<(ClassInfo c, Way way, int at, int up, double score)> Spots(IReadOnlyList<Gauge> gauges, int max = 5)
        {
            var o = new List<(ClassInfo c, Way way, int at, int up, double score, float x, float y, float z)>();
            if (told.Values.FirstOrDefault(x => x.Fields.Any(f => f.Name == "Height")) is { } sure && all.FirstOrDefault(k => k.Name == sure.Name) is { } its && Mine(its.Id) is { } spot && sure.Fields.FirstOrDefault(f => f.Name == "PositionX") is { } first)
                return new() { (its, spot, first.Offset, sure.Fields.First(f => f.Name == "Height").Offset - first.Offset, 20) };
            if (Me() is not { } me)
                return new();
            var c = Census();
            foreach (var (at, (way, deep, size)) in Yours().Where(x => x.Value.deep <= 3))
            {
                long k = ClassAt(at);
                if (k == 0)
                    continue;
                var kin = tables[k].Bases.Where(b => b.at == 0 && Cheats.Person(b.name) >= 1).SelectMany(b => Kin(b.name)).Append(k).Distinct();
                var peers = kin.SelectMany(q => c.GetValueOrDefault(q) ?? new()).Where(a => a != at).Take(24).ToList();
                if (peers.Count < 2)
                    continue;
                var mine = new byte[size];
                p.ReadSome(at, mine, size);
                var raw = peers.Select(a => { var b = new byte[size]; p.ReadSome(a, b, size); return b; }).ToList(); /* what can't be read stays nothing, which fits nowhere */
                static bool Fits(byte[] b, int i, out float x, out float y, out float z)
                {
                    x = BitConverter.ToSingle(b, i);
                    y = BitConverter.ToSingle(b, i + 4);
                    z = BitConverter.ToSingle(b, i + 8);
                    static bool N(float v) => v == 0 || Math.Abs(v) is > 1e-5f and < 1e6f;
                    return N(x) && N(y) && N(z) && (Math.Abs(x) > 1.5 || Math.Abs(y) > 1.5 || Math.Abs(z) > 1.5) && (x != 0 ? 1 : 0) + (y != 0 ? 1 : 0) + (z != 0 ? 1 : 0) >= 2 && x != y && y != z;
                }
                var full = gauges.Where(g => g.Kind == Kind.Float && Kin(g.Class.Name).Contains(k)).SelectMany(g => new[] { g.At, g.Most }).ToHashSet();
                for (int i = p.PtrSize; i + 12 <= size; i += 4)
                {
                    if (full.Contains(i) || full.Contains(i + 4) || full.Contains(i + 8) /* health next to the place */ || !Fits(mine, i, out float x, out float y, out float z))
                        continue;
                    var l = new List<(float x, float y, float z)>();
                    foreach (var b in raw)
                        if (Fits(b, i, out float a1, out float a2, out float a3))
                            l.Add((a1, a2, a3));
                    if (l.Count * 4 < raw.Count * 3 || l.Distinct().Count() * 4 < l.Count * 3 || l.Append((x, y, z)).Select(q => q.Item1).Distinct().Count() * 2 <= l.Count /* ground can be flat, but nobody stands in a line */)
                        continue;
                    static double Mid(IEnumerable<double> v)
                    {
                        var s = v.OrderBy(x => x).ToList();
                        return s[s.Count / 2];
                    }
                    double dy = Mid(l.Select(q => (double)Math.Abs(q.y - y))), dz = Mid(l.Select(q => (double)Math.Abs(q.z - z)));
                    var w = Cheats.Words(Cheats.Last(tables[k].Name.Replace("::", ".")));
                    double word = w.Any(q => q is "physics" or "position" or "transform" or "movement" or "move" or "body" or "location" or "motion") ? 3 : 0;
                    float four = i + 16 <= size ? BitConverter.ToSingle(mine, i + 12) : 9;
                    o.Add((all.First(q => q.Id == k), new Way(way + " > 0", at, k), i, dy <= dz ? 4 : 8, word - deep * 0.5 + (four is 1 or 0 ? 1 : 0) + (i % 16 == 0 ? 0.5 : 0) - i / 4096.0, x, y, z));
                    i += 8;
                }
            }
            // where you are is written down in many places: what stands alone is something else
            return o.Select(a => (a.c, a.way, a.at, a.up, score: a.score + Math.Min(3, o.Count(b => Math.Abs(a.x - b.x) < 3 && Math.Abs(a.y - b.y) < 3 && Math.Abs(a.z - b.z) < 3) - 1))).OrderByDescending(a => a.score).Take(max).ToList();
        }
        /// <summary>The living classes built on one.</summary>
        public List<ClassInfo> Built(long id)
        {
            var c = Census();
            return Kin(tables[id].Name).Where(k => k != id && c.ContainsKey(k)).Select(Class).ToList();
        }
        /// <summary>What a gauge says on one object: "63 of 100".</summary>
        public string Shown(Gauge g, long at)
        {
            string V(int o) => Values.Show(g.Kind, p.Read(at + o, 4));
            try
            {
                return $"{V(g.At)} of {(g.Most < 0 ? g.Round.ToString("0.##") : V(g.Most))}";
            }
            catch (BadAddress) { return g.Shown; }
        }
        /// <summary>A number somebody chose: one or two digits, then zeros.</summary>
        static bool Round(double v)
        {
            while (v >= 100 && v % 10 == 0)
                v /= 10;
            return v < 100 && v % 5 == 0;
        }
        ClassInfo Class(long id) => all.First(c => c.Id == id);
        (double score, int full, string shown)? Fits(List<byte[]> raw, int at, int most, Kind kind, int size)
        {
            if (most + 4 > size)
                return null;
            int full = 0, some = 0, odd = 0, none = 0, may = raw.Count < 8 ? 0 : raw.Count / 8 /* leftovers of deleted objects may fit nothing */;
            double high = 0;
            var tops = new HashSet<double>();
            bool two = true;
            string shown = null;
            foreach (var b in raw)
            {
                double v, m;
                bool fits;
                if (kind == Kind.Float)
                {
                    v = BitConverter.ToSingle(b, at);
                    m = BitConverter.ToSingle(b, most);
                    fits = m >= 1 && m <= 1e7 && v >= 0 && v <= m * 1.0001 && (v == 0 || v >= 1e-4) && Math.Abs(m * 10 - Math.Round(m * 10)) <= 0.01;
                }
                else
                {
                    v = BitConverter.ToInt32(b, at);
                    m = BitConverter.ToInt32(b, most);
                    fits = !Letters(BitConverter.ToInt32(b, most)) && m is >= 2 and <= 1e7 && v >= 0 && v <= m;
                    if (fits && at >= p.PtrSize && Leads(b, at - p.PtrSize))
                        return null; /* how many there are and how many fit, after the place they are kept */
                }
                if (!fits)
                {
                    if (v == 0 && m == 0)
                        none++;
                    else if (++odd > may)
                        return null;
                    continue;
                }
                if (v == m)
                    full++;
                else if (v > 0)
                    some++;
                tops.Add(m);
                high = Math.Max(high, m);
                two &= m > 0 && Math.Log2(m) % 1 == 0;
                shown ??= $"{v:0.##} of {m:0.##}";
            }
            int n = raw.Count - odd - none;
            if (n < 1 || none > 0 && (raw.Count < 3 || Same(raw, at, most, most + 4, size) == false))
                return null; /* most characters have no magic; then the third number, the most without what one wears, has to agree */
            if (full * 2 < n && some * 2 < n || two && (kind == Kind.Int32 || tops.Count == 1 && tops.First() <= 1))
                return null;
            return ((high < 10 ? -3 : 0) + (high > 50000 ? -2 : 0) + (full == 0 && raw.Count > 1 ? -3 : 0) + Math.Min(3, Math.Log2(tops.Count + 1)) + 2.0 * full / n + (some > 0 ? 2 : 0) - (none > 0 ? 1.5 : 0) + Math.Min(1, raw.Count / 8.0), full, shown);
        }
        /// <summary>Whether the numbers at two places are close to each other in every object, or both nothing.</summary>
        static bool Same(List<byte[]> raw, int at, int a, int b, int size) => b + 4 <= size && raw.Count(r => { int x = BitConverter.ToInt32(r, a), y = BitConverter.ToInt32(r, b); if (x == 0 || y == 0) return x != y; if (Math.Abs((long)x) > 1 << 28) { float p = BitConverter.ToSingle(r, a), q = BitConverter.ToSingle(r, b); return !(p > 0 && q > 0 && p <= q * 3 && q <= p * 3); } return !(x > 0 && y > 0 && x <= y * 3L && y <= x * 3L); }) <= Few(raw.Count);
        /// <summary>Whether a gauge makes sense on one object, such as yours.</summary>
        public bool Suits(Gauge g, long at)
        {
            double V(int o) => !p.TryRead(at + o, 4, out var b) ? double.NaN : g.Kind == Kind.Float ? BitConverter.ToSingle(b, 0) : BitConverter.ToInt32(b, 0);
            double v = V(g.At), m = g.Most < 0 ? g.Round : V(g.Most);
            return m is >= 2 and <= 1e7 && v >= (g.Most < 0 ? -20 * m : 0) && v <= m && (v == 0 || Math.Abs(v) >= 1e-4);
        }
        /// <summary>Text, read as a number.</summary>
        static bool Letters(int v) => v > 0xFFFF && ((v & 0xFF80FF80) == 0 && (v & 0x7F) >= 0x20 && (v >> 16 & 0x7F) >= 0x20 || (v & 0x7F) >= 0x20 && (v >> 8 & 0xFF) is >= 0x20 and < 0x7F && (v >> 16 & 0xFF) is >= 0x20 and < 0x7F);
        bool Leads(byte[] b, int i)
        {
            long v = p.Is64 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i);
            return v > 0x10000 && v % 4 == 0 && p.TryRead(v, 4, out _);
        }
    }
}
