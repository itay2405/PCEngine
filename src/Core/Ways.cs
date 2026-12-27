using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// The way to a value by the game's own names, found backwards: from the object it lies in, over whoever holds that, to something with a fixed name. That is a static field, a place in Godot's scene, or a class there is only one object of.
    /// </summary>
    public static class Ways
    {
        /* what a class there's only one of is called, and that one object. In .NET, which moves its objects, the place that says where it is now */
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Shapes, ConcurrentDictionary<string, (long at, DateTime when)>> ones = new();
        internal sealed record End(long Place, string Tail, bool Open, bool Loose = false); /* Loose: somewhere on the way only the number in a list is known. That is right as long as the list keeps its order */ /* Open: the place lies in a list whose owner still has to say what the entry is called */

        /// <summary>Null when nothing with a name leads there. Reads all of the game's memory a few times, so not for the window's thread.</summary>
        public static Address To(Shapes s, Proc p, long at)
        {
            var e = s?.Engine;
            if (e is LuaView lua)
                return lua.Way(at) is { } its ? new()
                {
                    Module = "@" + its
                } : null;
            if (e is JsView js)
                return js.Way(at) is { } road ? new()
                {
                    Module = "@" + road
                } : null;
            if (e is not (UnityView or NetView or ReView or GodotView))
                return null;
            Address Named(string road) => new()
            {
                Module = "@" + road
            };
            string Static(Field f) => f == null || Odd(f.Owner) ? null : e.Classes().Where(c => c.Name == f.Owner || c.Name.EndsWith("." + f.Owner)).FirstOrDefault(c => e.Get(c.Id)?.Fields?.Any(x => x.Static && x.At == f.At && x.Name == f.Name) == true) is { } its ? $"{its.Name}.{f.Name}" : null;
            if (Static(e.StaticAt(at)) is { } own)
                return Named(own);
            var deepIn = (e as GodotView)?.Inside(at);
            var (o, k) = deepIn != null ? (deepIn.O, deepIn.K) : Owners.Before(e, p, at, null);
            if (k == 0)
                return null;
            End first;
            if (deepIn != null)
            {
                if (deepIn.Tail == null)
                    return null;
                first = new(at, deepIn.Tail, false);
            }
            else if (s.Box(o) is { } b)
            {
                if (at < b.First || at >= b.First + b.Count * b.Size)
                    return null;
                first = new(at, "", true);
            }
            else
            {
                var f = In(s.Fields(k), at - o, p.PtrSize);
                if (f == null)
                    return null;
                first = new(at, "." + f.Name, false);
            }
            Address spare = null;
            // a way that rests on a place in a list is taken when there is no better one
            Address Done(string road, bool loose)
            {
                if (!loose)
                    return Named(road);
                spare ??= Named(road);
                return null;
            }
            var line = new Dictionary<long, End> { [o] = first };
            var seen = new HashSet<long> { o };
            bool moves = e is NetView; // there the only object of a class is found by looking through all of them, so a static field is better
            string last = null;
            for (int deep = 0; deep < 10 && line.Count > 0; deep++) /* a list takes two steps, a dictionary as well */
            {
                foreach (var (obj, end) in line.OrderByDescending(x => Cheats.Person(e.Get(e.ClassAt(x.Key))?.Name ?? ""))) /* the player before a meter that shows it */
                    if (!moves && !end.Open && Only(s, p, obj) is { } name && Done(name + end.Tail, end.Loose) is { } there)
                        return there;
                var from = line.GroupBy(x => e is GodotView g ? g.Whose(x.Key) : x.Key).ToDictionary(x => x.Key, x => x.First());
                var next = new Dictionary<long, End>();
                var listed = new HashSet<long>(); // in a list there can be more of it tomorrow
                foreach (var (where, value) in Engines.Holding(p, from.Keys.ToHashSet(), 5000, true))
                {
                    var (obj, end) = from[value];
                    if (e.StaticAt(where) is { } st && Static(st) is { } root)
                    {
                        if (!end.Open)
                        {
                            if (Done(root + end.Tail, end.Loose) is { } there)
                                return there;
                        }
                        else if (Entry(s, p, where, st, end) is { } nth && Done(root + nth.tail, nth.loose) is { } there)
                            return there;
                        continue;
                    }
                    if (!end.Open && (e as GodotView)?.Inside(where) is { Tail: { } way } q)
                    {
                        if (seen.Add(q.O))
                            next[q.O] = new(where, way + end.Tail, false, end.Loose);
                        continue;
                    }
                    var (h, hk) = Owners.Before(e, p, where, null);
                    if (hk == 0 || seen.Contains(h) || next.Count >= 200)
                        continue;
                    var c = e.Get(hk);
                    if (c == null)
                        continue;
                    // an array, or the list around one: whoever has that says what it is called
                    long place = end.Open ? end.Place : where;
                    if (e.Holds(h, null) is { } inner && inner.First <= place && place < inner.First + inner.Count * inner.Size)
                    {
                        seen.Add(h);
                        listed.Add(obj);
                        next[h] = new(place, end.Tail, true, end.Loose);
                        continue;
                    }
                    if (e.Foreign(c.Module))
                        continue;
                    if (Odd(c.Name) || s.Fields(hk).FirstOrDefault(f => !f.Static && f.Via == 0 && f.Kind == Kind.Pointer && f.Offset == where - h) is not { } field || Cheats.Words(field.Name).Any(AiTools.away.Contains) /* whose target you are may be gone the next moment */)
                        continue;
                    if (!end.Open)
                    {
                        seen.Add(h);
                        next[h] = new(where, $".{field.Name}{end.Tail}", false, end.Loose);
                    }
                    else if (Entry(s, p, where, field, end) is { } entry)
                    {
                        seen.Add(h);
                        next[h] = new(where, $".{field.Name}{entry.tail}", false, entry.loose);
                    }
                }
                if (moves)
                    foreach (var (obj, end) in line.Where(x => !x.Value.Open && !x.Value.Loose && !listed.Contains(x.Key)).OrderByDescending(x => Cheats.Person(e.Get(e.ClassAt(x.Key))?.Name ?? "")))
                        if ((last == null || deep < 4) && Only(s, p, obj) is { } name)
                            last = name + end.Tail; // the farthest: a stage or a game rather than one of its parts
                line = next;
            }
            return spare ?? (last == null ? null : Named(last));
        }
        /// <summary>For an object without a name in .NET, which moves its objects: over a place that always says where it is now. Holds until the game ends.</summary>
        public static Address Follow(Shapes s, Proc p, long at) => s?.Engine is NetView e && Owners.Before(e, p, at, null) is { k: not 0 } x && e.Follow(x.o) is var slot and not 0 ? new Address { Offset = slot, Steps = new[] { (int)(at - x.o) } } : null;
        internal static Field In(IEnumerable<Field> l, long off, int ptr) => l.Where(f => !f.Static && f.Via == 0 && f.Offset <= off && off < f.Offset + Math.Max(1, Values.Size(f.Kind, ptr))).OrderByDescending(f => f.Offset).FirstOrDefault();
        /* made by the compiler, or one of many kinds of the same: no name to come back by */
        internal static bool Odd(string cls) => string.IsNullOrEmpty(cls) || cls.IndexOfAny(new[] { '<', '`', '[' }) >= 0;
        /// <summary>[name].part for the entry a place lies in, by what the entry is called or else by its number.</summary>
        internal static (string tail, bool loose)? Entry(Shapes s, Proc p, long where, Field f, End end)
        {
            if (s.Engine.Holds(where, f) is not { Size: > 0 } h || end.Place < h.First || end.Place >= h.First + h.Count * h.Size)
                return null;
            long i = (end.Place - h.First) / h.Size;
            var name = h.Key != null ? h.Key(i) : s.Tags.One(h, i) ?? i.ToString();
            if (name == null || !Nametags.Fits(name) || h.Key != null && System.Text.RegularExpressions.Regex.IsMatch(name, " [0-9A-F]{6,}$") /* an object without a name, by its address */)
                return null;
            bool loose = end.Loose || h.Key == null && name == i.ToString() && (!h.Plain || end.Tail != "");
            if (h.Plain)
                return ($"[{name}]{end.Tail}", loose);
            return In(h.Parts, (end.Place - h.First) % h.Size, p.PtrSize) is { } part ? ($"[{name}].{part.Name}{end.Tail}", loose) : null;
        }
        /// <summary>The name an object can be found by again: where it stands in the scene, or its class when it is the only one.</summary>
        static string Only(Shapes s, Proc p, long o)
        {
            var e = s.Engine;
            var c = e.Get(e.ClassAt(o));
            if (c == null || Odd(c.Name) || e.Foreign(c.Module))
                return null;
            if (e is GodotView g && g.Called(o) is { } path && path.StartsWith("/root/") && !path.Contains('@'))
            {
                Known(s)[path] = (o, DateTime.UtcNow);
                return path;
            }
            if (e.Instances(c.Id, 2) is not { Count: 1 } l || l[0] != o)
                return null;
            if (e is NetView net && (o = net.Follow(o)) == 0)
                return null;
            Known(s)[c.Name] = (o, DateTime.UtcNow);
            return c.Name;
        }
        static ConcurrentDictionary<string, (long at, DateTime when)> Known(Shapes s) => ones.GetValue(s, _ => new());

        /// <summary>Where such a way begins right now: an object, or the place of a static field, and how many parts of the way that took. Looking for the only one of a class takes a while, so that is done aside and answered the next time.</summary>
        internal static (long at, Field f, int used) Begin(Shapes s, Proc p, string[] parts)
        {
            var e = s?.Engine;
            if (e is not (UnityView or NetView or ReView or GodotView))
                return default;
            ClassInfo c = null;
            int n = 1;
            if (!parts[0].StartsWith('/'))
            {
                for (n = parts.Length - 1; n > 0; n--)
                    if (string.Join(".", parts.Take(n)) is var name && e.Classes().FirstOrDefault(x => x.Name == name) is { } x)
                    {
                        c = x;
                        break;
                    }
                if (c == null)
                    return default;
                if (e.Get(c.Id)?.Fields?.FirstOrDefault(f => f.Static && f.Name == parts[n]) is { } st)
                    return st.At == 0 ? default : (st.At, st, n + 1);
            }
            var key = c?.Name ?? parts[0];
            var known = Known(s);
            var had = known.GetValueOrDefault(key);
            long there = e is NetView && had.at != 0 ? p.ReadPtr(had.at) : had.at;
            if (there != 0 && Lives(e, p, there))
                return (there, null, n);
            if (DateTime.UtcNow - had.when < TimeSpan.FromSeconds(2))
                return default;
            known[key] = (0, DateTime.UtcNow);
            System.Threading.Tasks.Task.Run(() => { long at = 0; try { at = c == null ? ((GodotView)e).Node(key) : e.Instances(c.Id, 2) is { Count: 1 } l ? e is NetView net ? net.Follow(l[0]) : l[0] : 0; } catch (Exception x) when (x is BadAddress or InvalidOperationException or TimeoutException or NotSupportedException) { Log.Write($"way {key}: {x.Message}"); } known[key] = (at, DateTime.UtcNow); });
            return default;
        }
        internal static bool Lives(IEngine e, Proc p, long o)
        {
            try
            {
                return e switch
                {
                    UnityView u => u.Lives(o),
                    GodotView g => g.Lives(o),
                    ReView => e.ClassAt(o) != 0 && p.TryRead(o + 8, 4, out var refs) && BitConverter.ToInt32(refs) != 0,
                    _ => e.ClassAt(o) != 0
                };
            }
            catch (BadAddress) { return false; }
        }
    }
}
