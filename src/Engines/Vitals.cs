using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Two numbers of a class that behave like something that empties and fills: what there is, and the most there can be.</summary>
    public sealed record Gauge(ClassInfo Class, int At, int Most, Kind Kind, double Score, int Seen, int Full, string Shown) { /* the most, for a game that doesn't keep it next to it */ public double Round { get; init; } /* what the most was in each object */ internal List<(long at, int most)> Of { get; init; } public string Name => CppView.Label(Kind, At); public string Top => Most < 0 ? Round.ToString(System.Globalization.CultureInfo.InvariantCulture) : "\"" + CppView.Label(Kind, Most) + "\""; }

    /// <summary>C++ keeps the names of classes but not of what is in them. What a number does gives it away instead.</summary>
    public sealed partial class CppView
    {
        /// <summary>A field nobody named, by what it holds and where: float_10 is the real number 10h into the object.</summary>
        public static string Label(Kind k, int at) => (k switch { Kind.Float => "float_", Kind.Double => "double_", Kind.Int64 => "long_", Kind.Int16 => "short_", Kind.Byte => "byte_", _ => "int_" }) + at.ToString("X");
        public Field Unnamed(string name)
        {
            int cut = name.IndexOf('_'); if (cut < 3 || !int.TryParse(name[(cut + 1)..], System.Globalization.NumberStyles.HexNumber, null, out int at) || at is < 0 or > 0x100000) return null; Kind? k = name[..cut] switch { "float" => Kind.Float, "double" => Kind.Double, "long" => Kind.Int64, "short" => Kind.Int16, "byte" => Kind.Byte, "int" => Kind.Int32, _ => null }; return k == null ? null : new Field { Name = name, Kind = k.Value, Offset = at, Type = Values.Name(k.Value) };
        }

        Dictionary<long, List<long>> census; DateTime counted;
        /// <summary>Every living object by its class, found in one pass through the game's memory.</summary>
        Dictionary<long, List<long>> Census()
        {
            lock (tables) { if (census != null && DateTime.UtcNow - counted < TimeSpan.FromSeconds(20)) return census; var o = new Dictionary<long, List<long>>(); foreach (var (at, value) in Engines.Holding(p, tables.Keys.ToHashSet(), 4_000_000, true)) (o.TryGetValue(value, out var l) ? l : o[value] = new()).Add(at); counted = DateTime.UtcNow; ends = o.Values.SelectMany(x => x).OrderBy(x => x).ToArray(); return census = o; }
        }
        Dictionary<string, List<long>> kin;
        /// <summary>The tables of a class and of those built on it, where theirs is the first thing in the object.</summary>
        List<long> Kin(string name) { kin ??= tables.SelectMany(t => t.Value.Bases.Where(b => b.at == 0).Select(b => b.name).Append(t.Value.Name).Distinct().Select(n => (n, t.Key))).GroupBy(x => x.n).ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList()); return kin.GetValueOrDefault(name) ?? new(); }
        public Dictionary<long, int> Living(IReadOnlyCollection<long> ids) { var c = Census(); return ids.Distinct().ToDictionary(id => id, id => tables.TryGetValue(id, out var t) ? Kin(t.Name).Sum(k => c.TryGetValue(k, out var l) ? l.Count : 0) : 0); }

        /// <summary>The places in the game's own file that lead to an object: they are the same every time it runs. Those only one leads to come first.</summary>
        public List<(string name, long at)> Roots()
        {
            var of = new Dictionary<long, long>(); foreach (var (k, l) in Census()) foreach (var a in l) of[a] = k; var o = Statics().Select(x => (x.slot, at: x.value, k: of[x.value]));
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
                if (DateTime.UtcNow - asked < TimeSpan.FromSeconds(5) && (me == null || ClassAt(me.At) == me.Class)) return me; asked = DateTime.UtcNow; if (me != null && Address.Parse(me.Place)?.Resolve(p) is { } same && same != 0 && ClassAt(same) == me.Class) return me = me with { At = same };
                var c = Census(); var you = new Dictionary<long, long>(); foreach (var (k, l) in c) if (Cheats.Person(tables[k].Name) >= 4) foreach (var a in l) you[a] = k; me = null; if (you.Count == 0) return null; var roots = Statics(); double Rank(long k) => Cheats.Person(tables[k].Name) - 0.3 * Cheats.Words(tables[k].Name).Length - 0.01 * Math.Min(100, Living(new[] { k })[k]);
                var plain = roots.Where(r => you.ContainsKey(r.value)).ToList(); var uses = Uses(plain.Select(r => r.slot)); var direct = plain.OrderByDescending(r => Rank(you[r.value])).ThenByDescending(r => uses[r.slot]).ThenBy(r => r.slot).FirstOrDefault(); if (direct.slot != 0) return me = new($"{p.Main.Name}+{direct.slot - p.Main.Base:X} > 0", direct.value, you[direct.value]);
                var far = roots.GroupBy(r => r.value).Take(4000).SelectMany(g => Links(g.Key, 0x20000).Where(x => you.ContainsKey(x.to)).Select(x => (g.First().slot, x.at, x.to))).OrderByDescending(x => Rank(you[x.to])).ThenBy(x => x.slot).FirstOrDefault(); return me = far.to == 0 ? null : new($"{p.Main.Name}+{far.slot - p.Main.Base:X} > {far.at:X} > 0", far.to, you[far.to]);
            }
        }
        /// <summary>How often the game's code names each of these places. The one that holds you is named all over; one that held you a moment ago, to follow with the camera, is not.</summary>
        Dictionary<long, int> Uses(IEnumerable<long> places)
        {
            var o = places.Distinct().ToDictionary(x => x, x => 0); if (o.Count < 2) return o; var b = p.Image(p.Main); long at = p.Main.Base; for (int i = 0; i + 4 <= b.Length; i++) { int v = BitConverter.ToInt32(b, i); long to = p.Is64 ? at + i + 4 + v : (uint)v; if (o.TryGetValue(to, out int n)) o[to] = n + 1; } return o;
        }
        /// <summary>Your own object of a class: you yourself, or what hangs from you by one or two pointers.</summary>
        public Way Mine(long id)
        {
            if (Me() is not { } m) return null; var kin = Kin(tables[id].Name).ToHashSet(); if (kin.Contains(m.Class)) return m; var first = Links(m.At, 0x4000); string to = m.Place[..^1];
            foreach (var (at, o) in first) if (ClassAt(o) is var k and not 0 && kin.Contains(k)) return new($"{to}{at:X} > 0", o, k); foreach (var (at, o) in first.Where(x => ClassAt(x.to) == 0)) foreach (var (deep, x) in Links(o, 0x200)) if (ClassAt(x) is var k and not 0 && kin.Contains(k)) return new($"{to}{at:X} > {deep:X} > 0", x, k); return null;
        }
        /// <summary>The pointers in an object, as far as it reaches.</summary>
        List<(int at, long to)> Links(long obj, int most)
        {
            int n = p.PtrSize; if (ends != null) { int i = Array.BinarySearch(ends, obj); if (i >= 0 && i + 1 < ends.Length) most = (int)Math.Min(most, ends[i + 1] - obj); } var b = new byte[most]; int got = p.ReadSome(obj, b, most); var o = new List<(int, long)>(); for (int i = 0; i + n <= got; i += n) if ((n == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i)) is var v && v > 0x10000 && v % 4 == 0 && v != obj && (n == 4 || v < 0x7FFFFFFFFFFF)) o.Add((i, v)); return o;
        }
        long[] ends; List<(long slot, long value)> Statics() { var of = Census().Values.SelectMany(x => x).ToHashSet(); int n = p.PtrSize; var o = new List<(long, long)>(); foreach (var r in p.Map().Where(r => r.Writable && r.Module == p.Main)) { var b = new byte[r.Size]; int got = p.ReadSome(r.Base, b, b.Length); for (int i = 0; i + n <= got; i += n) if ((n == 8 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i)) is var v && v > 0x10000 && of.Contains(v)) o.Add((r.Base + i, v)); } return o; }

        /// <summary>What looks like health, stamina and the rest. Each has to hold for every living object of its class: never below zero, never above its most.</summary>
        public List<Gauge> Gauges(int max = 40)
        {
            const int Sample = 64; static int Reach(int n) => n < 3 ? 0x800 : 0x2000; var living = Census(); var o = new List<Gauge>(); var taken = new HashSet<(string cls, int at)>(); int ptr = p.PtrSize; bool people = living.Keys.Any(k => Cheats.Person(tables[k].Name) >= 2); 
            bool crowd = tables.Keys.Any(k => Cheats.Person(tables[k].Name) >= 2 && Living(new[] { k })[k] >= 3);
            foreach (var (id, t) in tables.OrderBy(t => t.Value.Bases.Count))
            {
                var all = Kin(t.Name).SelectMany(k => living.TryGetValue(k, out var l) ? l : new()).ToList(); if (all.Count == 0 || all.Count > 200_000) continue; double who = Cheats.Person(t.Name); if (who < 0 || who == 0 && (people || all.Count < 3) || t.Name.Contains("<") || t.Name.StartsWith("std::")) continue; /* one or two objects of anything prove nothing */ if (all.Count > Sample) { int step = all.Count / Sample; all = all.Where((_, i) => i % step == 0).Take(Sample).ToList(); }
                // an object ends before the next one begins; what lies between them can still belong to neither, but then it won't fit for all
                int size = Reach(all.Count); foreach (var a in all) { int i = Array.BinarySearch(ends, a) + 1; if (i > 0 && i < ends.Length) size = (int)Math.Min(size, Math.Max(ends[i] - a, 4 * ptr)); }
                var raw = new List<byte[]>(); foreach (var a in all) { var b = new byte[size]; int got = p.ReadSome(a, b, size); if (got >= 4 * ptr) { raw.Add(b); size = Math.Min(size, got); } } if (raw.Count == 0 || raw.Count == 1 && crowd) continue;
                for (int at = ptr; at + 8 <= size; at += 4) foreach (var kind in new[] { Kind.Float, Kind.Int32 })
                {
                    if (taken.Contains((t.Name, at - 4)) /* that one's most */ || t.Bases.Any(b => b.at == 0 && (taken.Contains((b.name, at)) || taken.Contains((b.name, at - 4)))) || Fits(raw, at, at + 4, kind, size) is not { } f) continue; double score = f.score + who + (Fits(raw, at + 4, at + 8, kind, size) is { } more && more.full == raw.Count ? 1 : 0); // many games keep the most it can be with and without what one wears
                    if (raw.Count == 1) score -= 4; taken.Add((t.Name, at)); o.Add(new(Class(id), at, at + 4, kind, score, raw.Count, f.full, f.shown) { Of = all.Take(raw.Count).Select((a, i) => (a, BitConverter.ToInt32(raw[i], at + 4))).ToList() }); break;
                }
                // many games keep no most: then everyone who is unhurt has the same round number, and nobody has more
                if (who >= 2 && raw.Count >= 3) for (int at = ptr; at + 4 <= size; at += 4) foreach (var kind in new[] { Kind.Float, Kind.Int32 })
                {
                    if (taken.Contains((t.Name, at)) || taken.Contains((t.Name, at - 4)) || t.Bases.Any(b => b.at == 0 && taken.Contains((b.name, at)))) continue; var v = raw.Select(b => kind == Kind.Float ? BitConverter.ToSingle(b, at) : (double)BitConverter.ToInt32(b, at)).ToList(); double top = v.Max(); if (!(top >= 10 && top <= 100000) || !Round(top) || top % 90 == 0 || v.Any(x => !(x >= -20 * top) /* the dead can be below zero */ || x != 0 && Math.Abs(x) < 1e-4)) continue; int full = v.Count(x => x == top); int kinds = v.Distinct().Count(); if (full * 3 < raw.Count && !(top is 100 or 1000 && kinds >= 3)) continue;
                    taken.Add((t.Name, at));  o.Add(new(Class(id), at, -1, kind, who + 1.5 * full / raw.Count + (kinds == 1 ? -2 /* the same for everyone: as likely a setting */ : Math.Min(4, kinds - 1.0) * 0.9) + (top is 100 or 1000 ? 2 : top % 50 == 0 ? 0 : -1), raw.Count, full, $"{v[0]:0.##} of {top:0.##}") { Round = top }); break;
                }
            }
            // the most there can be stays the same for a while; a clock doesn't
            var likely = o.OrderByDescending(g => g.Score).Take(max * 3).ToList(); System.Threading.Thread.Sleep(250); return likely.Where(g => g.Of == null || g.Of.All(x => !p.TryRead(x.at + g.Most, 4, out var b) || BitConverter.ToInt32(b) == x.most)).Take(max).ToList();
        }
        /// <summary>The living classes built on one.</summary>
        public List<ClassInfo> Built(long id) { var c = Census(); return Kin(tables[id].Name).Where(k => k != id && c.ContainsKey(k)).Select(Class).ToList(); }
        /// <summary>What a gauge says on one object: "63 of 100".</summary>
        public string Shown(Gauge g, long at) { string V(int o) => Values.Show(g.Kind, p.Read(at + o, 4)); try { return $"{V(g.At)} of {(g.Most < 0 ? g.Round.ToString("0.##") : V(g.Most))}"; } catch (BadAddress) { return g.Shown; } }
        /// <summary>A number somebody chose: one or two digits, then zeros.</summary>
        static bool Round(double v) { while (v >= 100 && v % 10 == 0) v /= 10; return v < 100 && v % 5 == 0; }
        ClassInfo Class(long id) => all.First(c => c.Id == id);
        (double score, int full, string shown)? Fits(List<byte[]> raw, int at, int most, Kind kind, int size)
        {
            if (most + 4 > size) return null; int full = 0, some = 0; double high = 0; var tops = new HashSet<double>(); bool two = true; string shown = null; foreach (var b in raw)
            {
                double v, m; if (kind == Kind.Float) { v = BitConverter.ToSingle(b, at); m = BitConverter.ToSingle(b, most); if (!(m >= 1 && m <= 1e7) || !(v >= 0 && v <= m * 1.0001) || v != 0 && v < 1e-4 || Math.Abs(m * 10 - Math.Round(m * 10)) > 0.01) return null; }
                else { v = BitConverter.ToInt32(b, at); m = BitConverter.ToInt32(b, most); if (Letters(BitConverter.ToInt32(b, most)) || m is < 2 or > 1e7 || v < 0 || v > m) return null; if (at >= p.PtrSize && Leads(b, at - p.PtrSize)) return null; /* how many there are and how many fit, after the place they are kept */ }
                if (v == m) full++; else if (v > 0) some++; tops.Add(m); high = Math.Max(high, m); two &= m > 0 && Math.Log2(m) % 1 == 0; shown ??= $"{v:0.##} of {m:0.##}";
            }
            if (full * 2 < raw.Count && some * 2 < raw.Count || two && (kind == Kind.Int32 || tops.Count == 1 && tops.First() <= 1)) return null; return ((high < 10 ? -3 : 0) + (high > 50000 ? -2 : 0) + (full == 0 && raw.Count > 1 ? -3 : 0) + Math.Min(3, Math.Log2(tops.Count + 1)) + 2.0 * full / raw.Count + (some > 0 ? 2 : 0) + Math.Min(1, raw.Count / 8.0), full, shown);
        }
        /// <summary>Text, read as a number.</summary>
        static bool Letters(int v) => v > 0xFFFF && ((v & 0xFF80FF80) == 0 && (v & 0x7F) >= 0x20 && (v >> 16 & 0x7F) >= 0x20 || (v & 0x7F) >= 0x20 && (v >> 8 & 0xFF) is >= 0x20 and < 0x7F && (v >> 16 & 0xFF) is >= 0x20 and < 0x7F);
        bool Leads(byte[] b, int i) { long v = p.Is64 ? BitConverter.ToInt64(b, i) : BitConverter.ToUInt32(b, i); return v > 0x10000 && v % 4 == 0 && p.TryRead(v, 4, out _); }
    }
}
