using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>Whose a place in memory is: the object it lies in and the field, or for C++ how far in. Way leads there from the game's own file, for what hangs from the player. Score: how likely a player wants it.</summary>
    public sealed record Owned(string Name, string Class, string Field, Address Way, double Score, long Object = 0, Coder Code = null);

    /// <summary>A number stands in memory a hundred times by chance. The one that lies in an object of the player's is the one meant.</summary>
    public static class Owners
    {
        const int Back = 0x1000;
        /* beside the number that counts there are often its limit and what it was before */
        static readonly HashSet<string> aside = "max maximum min minimum cap limit last old prev previous default initial init start starting base total ever target display displayed shown text ui template id index hash seed layer mask face frame key guid version".Split(' ').ToHashSet();
        /// <summary>The object before a place, and its class: only read, nothing asked of the game.</summary>
        internal static (long o, long k) Before(IEngine e, Proc p, long at, ConcurrentDictionary<long, long> heads)
        {
            if (e is GodotView g)
                return g.Around(at); // this engine lists its objects
            if (e is LuaView l && l.Around(at) is { k: not 0 } table)
                return table;
            int ptr = p.PtrSize;
            long from = at / ptr * ptr;
            var part = System.Buffers.ArrayPool<byte>.Shared.Rent(Back + ptr);
            try
            {
                long low = Math.Max(0x10000, from - Back);
                int n = (int)(from - low) + ptr;
                if (p.ReadSome(low, part, n) < n)
                {
                    low = from & ~0xFFFL;
                    n = (int)(from - low) + ptr;
                    if (p.ReadSome(low, part, n) < n)
                        return default;
                } // the page before isn't there
                for (int i = n - ptr; i >= 0; i -= ptr)
                {
                    long v = ptr == 8 ? BitConverter.ToInt64(part, i) : BitConverter.ToUInt32(part, i);
                    if (v < 0x10000 || ptr == 8 && v > 0x7FFFFFFFFFFF || v % ptr != 0 && e is UnityView)
                        continue;
                    long k = heads != null && e is UnityView u ? heads.GetOrAdd(v, u.Headed) : e.ClassAt(low + i);
                    if (k != 0)
                        return (low + i, k);
                }
                return default;
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(part); }
        }
        public static Owned Of(Shapes s, Proc p, long at, (long o, long k)? near = null)
        {
            var e = s?.Engine;
            if (e == null)
                return null;
            if (e is CppView c)
                return c.Owner(at);
            if (e is JsView)
                return null;
            int ptr = p.PtrSize;
            if (e is GodotView g && g.Inside(at) is { } q)
            {
                var whose = e.Get(q.K).Name;
                return new($"{Cheats.Last(whose)}{q.Tail ?? "." + q.Name}", whose, q.Name, null, Worth(Math.Max(Math.Max(-1, Cheats.Person(whose)), Cheats.Person(q.Var)), q.F, q.Name), q.O);
            }
            var (o, k) = near ?? Before(e, p, at, null);
            if (k == 0)
                return null;
            // objects don't lie in each other here: the first one before the place is the one, or nobody
            if (at >= o + s.SizeOf(o))
                return null;
            string cls = e.NameAt(o) ?? e.Get(k).Name;
            if (s.Box(o) is { } h)
            {
                long nth = (at - h.First) / Math.Max(1, h.Size);
                return at < h.First || nth >= h.Count ? null : new($"{cls} [{nth}]", cls, null, null, 0.5, o);
            }
            var f = s.Fields(k).Where(f => !f.Static && f.Via == 0 && f.Offset <= at - o && at - o < f.Offset + Math.Max(1, Values.Size(f.Kind, ptr))).OrderByDescending(f => f.Offset).FirstOrDefault();
            if (f == null)
                return null;
            var name = (f.Name.Length > 17 && f.Name[0] == (char)60 ? f.Name[1..f.Name.IndexOf((char)62)] : f.Name);
            return new($"{Cheats.Last(cls)}.{name}", cls, f.Name, null, Worth(Math.Max(-1, Cheats.Person(cls)) - (e.Foreign(e.Get(k)?.Module) || Ways.Odd(cls) ? 2 : 0), f, name), o);
        }
        /// <summary>How likely a player means this number: by whose it is, and what it is called.</summary>
        internal static double Worth(double person, Field f, string name) => 1 + person + (f.Kind is Kind.Pointer ? -1 : 1) - (Cheats.Words(name).Any(aside.Contains) ? 0.5 : 0) + (Cheats.Watched(name) ? 0.5 : 0);
        /// <summary>Puts what belongs to the player first and says whose each is. Many thousands are left as they are: they need another search anyway.</summary>
        public static List<(Hit hit, Owned own)> Sort(Shapes s, Proc p, Scanner sc, int max)
        {
            var e = s?.Engine;
            var u = e as UnityView;
            int most = e is CppView ? 6000 : 100000;
            bool all = sc.Mode != Match.Group && e != null && sc.Count <= most;
            var hits = sc.Take(all ? most : max);
            var near = all && e is not (CppView or JsView) ? Near(e, p, hits) : null;
            double? said = sc.Mode == Match.Exact && double.TryParse(sc.Typed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var typed) ? typed : null;
            var mine = all || said != null ? Belongings.Of(s, p) : null;
            if (mine != null)
                Log.Write($"yours: {mine.Count} objects and lists in {mine.Took} ms");
            var l = hits.Select((h, i) => (h, i)).AsParallel().AsOrdered().Select(x => { try { return (x.h, mine?.At(x.h.At) ?? Of(s, p, x.h.At, near?[x.i])); } catch (Exception y) when (y is BadAddress or InvalidOperationException) { return (x.h, null); } /* a paused game can't be asked for names */ }).ToList();
            // what is yours is looked through by itself: it shows among millions of places, and when the game counts in thousandths
            if (mine != null && said is { } v0)
            {
                var like = mine.Like(v0).Where(x => !all || x.own.Code != null).ToList();
                var there = like.Select(x => x.hit.At).ToHashSet();
                l = like.Concat(l.Where(x => !there.Contains(x.Item1.At))).ToList();
            }
            if (all && e is UnityView or NetView or ReView)
                Listed(s, p, l);
            if (all)
                l = l.Select((x, i) => (x, i)).OrderByDescending(x => x.x.Item2?.Score ?? 0).ThenBy(x => /* 1234 was typed: 1234.81 fits too, but less */ x.x.h.Kind is Kind.Float or Kind.Double && Values.Number(x.x.h.Kind, x.x.h.Before) is var v && Math.Abs(v - Math.Round(v)) > 1e-3 ? 1 : 0).ThenBy(x => x.i).Select(x => x.x).ToList();
            if (all && u != null)
                Lively(p, l);
            if (all)
                Alone(l, sc.Followed);
            if (all && e is UnityView or NetView or ReView)
                for (int i = 0; i < l.Count && i < 24; i++)
                    if (l[i].Item2 is { Field: { } f, Object: not 0 } own && Cheats.Counts(f) && own.Name.EndsWith("." + f))
                        try
                        {
                            if (s.Tags.Thing(own.Object) is { } thing)
                                l[i] = (l[i].Item1, own with
                                {
                                    Name = $"{own.Name[..^(f.Length + 1)]}[{thing}].{f}",
                                    Field = thing
                                });
                        }
                        catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
            if (all)
                Alone(l, sc.Followed);
            return l.Take(max).ToList();
        }
        /// <summary>What lies in a list belongs to whoever has the list: Backpack.slots[Rope].count.</summary>
        static void Listed(Shapes s, Proc p, List<(Hit h, Owned own)> l)
        {
            var e = s.Engine;
            var rows = Enumerable.Range(0, l.Count).Where(i => l[i].own is { Field: null, Object: not 0 }).GroupBy(i => l[i].own.Object).ToDictionary(g => g.Key, g => g.ToList());
            if (rows.Count is 0 or > 500)
                return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var line = rows;
            for (int deep = 0; deep < 2 && line.Count > 0; deep++) /* the array, then the list around it */
            {
                var next = new Dictionary<long, List<int>>();
                foreach (var (where, value) in Engines.Holding(p, line.Keys.ToHashSet(), 5000, true))
                    try
                    {
                        var its = line[value].Where(i => l[i].own.Field == null).ToList();
                        if (its.Count == 0)
                            continue;
                        var f = e.StaticAt(where);
                        string cls = f?.Owner;
                        if (f == null)
                        {
                            var (h, k) = Before(e, p, where, null);
                            if (k == 0)
                                continue;
                            long place = l[its[0]].h.At;
                            if (e.Holds(h, null) is { } box && box.First <= place && place < box.First + box.Count * box.Size)
                            {
                                next[h] = its;
                                continue;
                            }
                            cls = e.Get(k)?.Name;
                            if (Ways.Odd(cls) || e.Foreign(e.Get(k).Module))
                                continue;
                            f = s.Fields(k).FirstOrDefault(f => !f.Static && f.Via == 0 && f.Kind == Kind.Pointer && f.Offset == where - h);
                        }
                        if (f == null || Ways.Odd(cls) || e.Holds(where, f) is not { Size: > 0 } held)
                            continue;
                        foreach (int i in its)
                            if (Ways.Entry(s, p, where, f, new(l[i].h.At, "", true)) is { } entry)
                            {
                                var part = held.Plain ? held.Parts[0] : Ways.In(held.Parts, (l[i].h.At - held.First) % held.Size, p.PtrSize);
                                var name = part is { Name: not "" } ? part.Name : f.Name;
                                var label = entry.tail[1..entry.tail.IndexOf(']')];
                                var called = long.TryParse(label, out _) ? name : part is { Name: not "" } && !Cheats.Counts(part.Name) ? label + " " + part.Name : label;
                                l[i] = (l[i].h, new($"{Cheats.Last(cls)}.{f.Name}{entry.tail}", cls, called, null, Worth(Math.Max(-1, Cheats.Person(cls)), part, name), l[i].own.Object));
                            }
                    }
                    catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
                line = next;
            }
            Log.Write($"in lists: {rows.Count} of them in {clock.ElapsedMilliseconds} ms");
        }
        /// <summary>Money often lies in no object of the player's, but in the game's own. When only one or two of all the places are called like something a player watches, they are the ones. So they are when they changed with the number, whatever they are called.</summary>
        static void Alone(List<(Hit h, Owned own)> l, bool followed)
        {
            if (l.Count == 0 || l[0].own?.Score >= 4.5)
                return;
            var few = l.Where(x => x.own is { Score: >= 1.5, Field: not null } o && (followed && !Ways.Odd(o.Class) || Cheats.Watched(o.Field)) && !Cheats.Words(o.Field).Any(aside.Contains)).Take(3).ToList();
            if (few.Count is 0 or 3)
                return;
            foreach (var x in few)
                l.Remove(x);
            l.InsertRange(0, few.Select(x => (x.h, x.own with { Score = 4.5 })));
        }
        /// <summary>A game often holds two objects of the player's kind, one it plays with and one from a save or a level before. More of the game points at the living one.</summary>
        static void Lively(Proc p, List<(Hit h, Owned own)> l)
        {
            int n = 0;
            while (n < l.Count && n < 24 && l[n].own?.Score >= 4.5)
                n++;
            var top = l.Take(n).ToList();
            if (!top.GroupBy(x => x.own.Name).Any(g => g.Count() > 1))
                return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var refs = Engines.Holding(p, top.Select(x => x.own.Object).ToHashSet(), 100000).GroupBy(x => x.value).ToDictionary(g => g.Key, g => g.Count());
            Log.Write($"who is alive: {string.Join(", ", top.Select(x => $"{x.own.Name} {x.own.Object:X} {refs.GetValueOrDefault(x.own.Object)}"))}, {clock.ElapsedMilliseconds} ms");
            top = top.Select(x => refs.GetValueOrDefault(x.own.Object) * 3 <= top.Where(y => y.own.Name == x.own.Name).Max(y => refs.GetValueOrDefault(y.own.Object)) ? (x.h, own: x.own with { Score = x.own.Score - 0.25 }) : x).OrderByDescending(x => x.own.Score).ThenByDescending(x => refs.GetValueOrDefault(x.own.Object)).ToList();
            for (int i = 0; i < n; i++)
                l[i] = top[i];
        }
        /// <summary>The objects around many places at once. Memory where the first few hundred lie in no object isn't where the game keeps its objects, and the classes are read all together.</summary>
        static (long o, long k)[] Near(IEngine e, Proc p, List<Hit> hits)
        {
            var o = new (long, long)[hits.Count];
            var heads = new ConcurrentDictionary<long, long>();
            (long, long k) At(int i)
            {
                try
                {
                    return o[i] = Before(e, p, hits[i].At, heads);
                }
                catch (BadAddress) { return default; }
            }
            var map = p.Map();
            var by = Enumerable.Range(0, hits.Count).GroupBy(i => { int lo = 0, hi = map.Count - 1; while (lo < hi) { int m = lo + hi + 1 >> 1; if (map[m].Base <= hits[i].At) lo = m; else hi = m - 1; } return lo; }).Select(g => g.ToArray()).ToList();
            const int some = 300;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var rest = by.AsParallel().SelectMany(g => { int step = e is GodotView ? 1 : Math.Max(1, g.Length / some); bool any = false; for (int i = 0; i < g.Length; i += step) any |= At(g[i]).k != 0; return any && step > 1 ? g.Where((_, i) => i % step != 0) : Array.Empty<int>(); }).ToList();
            long first = clock.ElapsedMilliseconds;
            rest.AsParallel().ForAll(i => At(i));
            Log.Write($"{by.Count} regions, {rest.Count} of {hits.Count} left after {first} ms, {clock.ElapsedMilliseconds}, {heads.Count} beginnings");
            if (e is UnityView u)
                try
                {
                    u.Load(o.Select(x => x.Item2).Where(k => k != 0).Distinct());
                }
                catch (InvalidOperationException) { }
            return o;
        }
    }
}
