using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// What hangs from the player right now, lists included, and the way to each by name: @me.StatComponent.StatList[HEALTH].Value. Such a way leads there again after a restart, and to the next body after a death.
    /// </summary>
    public sealed class Belongings
    {
        sealed class Part
        {
            public long From, To, Id; public string Road, Class, List; public Held Held; public string[] Words; public bool Sure;
        }
        readonly Shapes s; readonly Proc p; Part[] parts; public int Count => parts.Length; public long Took;
        Belongings(Shapes s, Proc p)
        {
            this.s = s;
            this.p = p;
        }

        /// <summary>Null where PCEngine doesn't know which object is the player's.</summary>
        public static Belongings Of(Shapes s, Proc p)
        {
            // shortcut: only Unreal says which object is yours; Unity and .NET need a first object found by its name
            if (s?.Engine is not UnrealView u)
                return null;
            IEngine e = u;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var o = new Belongings(s, p);
            var l = new List<Part>();
            var seen = new HashSet<long>();
            var line = new Queue<(long at, string road, int deep, bool sure)>();
            void Enter(long at, string road, int deep, bool sure)
            {
                if (at != 0 && seen.Add(at) && u.ClassAt(at) is var k && k != 0 && (deep == 0 || !u.Foreign(u.Get(k)?.Module)))
                    line.Enqueue((at, road, deep, sure));
            }
            try
            {
                Enter(u.Me(), "me", 0, true);
                Enter(u.U.Controller(), "PlayerController", 0, true);
            }
            catch (BadAddress) { }
            while (line.Count > 0 && seen.Count < 4000 && clock.ElapsedMilliseconds < 1500)
            {
                var (at, road, deep, sure) = line.Dequeue();
                try
                {
                    var k = u.ClassAt(at);
                    if (k == 0)
                        continue;
                    var name = Cheats.Last(u.Get(k).Name);
                    l.Add(new()
                    {
                        From = at,
                        To = at + s.SizeOf(at),
                        Id = k,
                        Road = road,
                        Class = name,
                        Sure = sure
                    });
                    if (deep == 4)
                        continue;
                    foreach (var f in s.Fields(k))
                    {
                        if (f.Static || f.Name == null || Cheats.Words(f.Name) is not { Length: > 0 } w || w.Any(AiTools.away.Contains))
                            continue;
                        long there;
                        try
                        {
                            there = f.In(p, at);
                        }
                        catch (BadAddress) { continue; }
                        var to = road + "." + f.Name;
                        if (u.Holds(there, f) is { Count: > 0 and <= 5000, Size: > 0 and <= 4096 } h)
                        {
                            l.Add(new()
                            {
                                From = h.First,
                                To = h.First + h.Count * h.Size,
                                Road = to,
                                Class = name,
                                List = f.Name,
                                Held = h,
                                Sure = sure
                            });
                            foreach (var x in h.Parts.Where(x => x.Kind == Kind.Pointer))
                                for (int i = 0; i < Math.Min(h.Count, 40); i++)
                                    if (h.Name(i) is { } nth)
                                        Enter(e.Plain(p.ReadPtr(h.First + i * h.Size + x.Offset)), $"{to}[{nth}]" + (h.Plain ? "" : "." + x.Name), deep + 1, sure && h.Key != null); // by a bare number something else may be next time
                        }
                        else if (f.Kind == Kind.Pointer)
                            Enter(e.Plain(p.ReadPtr(there)), to, deep + 1, sure);
                    }
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
            }
            o.parts = l.OrderBy(x => x.From).ToArray();
            o.Took = clock.ElapsedMilliseconds;
            return o;
        }

        /// <summary>What a place is when it belongs to the player; null for everything else.</summary>
        public Owned At(long at)
        {
            int lo = 0, hi = parts.Length - 1;
            while (lo < hi)
            {
                int m = lo + hi + 1 >> 1;
                if (parts[m].From <= at)
                    lo = m;
                else
                    hi = m - 1;
            }
            if (hi < 0 || parts[lo] is not { } x || at < x.From || at >= x.To)
                return null;
            string road, name;
            Field f;
            int ptr = p.PtrSize;
            Field In(IEnumerable<Field> l, long off) => l.Where(f => !f.Static && f.Via == 0 && f.Offset <= off && off < f.Offset + Math.Max(1, Values.Size(f.Kind, ptr))).OrderByDescending(f => f.Offset).FirstOrDefault();
            if (x.Held is { } h)
            {
                long i = (at - x.From) / h.Size;
                if ((f = In(h.Parts, (at - x.From) % h.Size)) == null || h.Name(i) == null)
                    return null;
                string word = null;
                if (h.Key == null)
                {
                    lock (x)
                        x.Words ??= Tags(h);
                    if (x.Words.Length > 0 && x.Words[i] is { } said && Array.IndexOf(x.Words, said) == i)
                        word = said;
                }
                var plain = h.Plain || Cheats.Words(f.Name).All(Cheats.wrap.Contains);
                name = (word ?? (h.Key == null ? $"{x.List}[{i}]" : h.Name(i))) + (plain ? "" : "." + f.Name);
                road = $"{x.Road}[{word ?? h.Name(i)}]" + (h.Plain ? "" : "." + f.Name);
                return new($"{x.List}.{name}", x.Class, name, x.Sure && (word ?? (object)h.Key) != null ? new Address { Module = "@" + road } : null, Owners.Worth(Math.Max(3, Cheats.Person(x.Class)), f, name), x.From);
            }
            if ((f = In(s.Fields(x.Id), at - x.From)) == null)
                return null;
            double person = Cheats.Person(x.Class);
            return new($"{x.Class}.{f.Name}", x.Class, f.Name, x.Sure ? new Address { Module = $"@{x.Road}.{f.Name}" } : null, Owners.Worth(person < 0 ? -1 : Math.Max(3, person), f, f.Name), x.From);
        }
        /// <summary>The player's own numbers the game may show as this one, the likeliest first: as they are, or counted in tenths, hundredths or thousandths when the name says it is something a player watches.</summary>
        internal List<(Hit hit, Owned own)> Like(double said)
        {
            int ptr = p.PtrSize;
            bool whole = said == Math.Floor(said);
            bool Fits(double v) => whole ? Math.Abs(v - said) < 1 : Math.Abs(v - said) < 0.051;
            var o = new System.Collections.Concurrent.ConcurrentBag<(Hit hit, Owned own)>();
            System.Threading.Tasks.Parallel.ForEach(parts, x =>
            {
                try
                {
                    long size = x.To - x.From;
                    if (size is <= 0 or > 1 << 20 || !p.TryRead(x.From, (int)size, out var all))
                        return;
                    var fields = x.Held?.Parts ?? s.Fields(x.Id).Where(f => !f.Static && f.Via == 0);
                    foreach (var f in fields.Where(f => f.Kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double && f.Bit < 0))
                    {
                        int n = Values.Size(f.Kind, ptr);
                        for (long off = f.Offset; off >= 0 && off + n <= size; off += x.Held?.Size ?? size)
                        {
                            var v = Values.Number(f.Kind, all.AsSpan((int)off, n));
                            bool counted = f.Kind is Kind.Int32 or Kind.Int64 && said > 0 && Math.Abs(v) < int.MaxValue;
                            int k = Fits(v) ? 1 : !counted ? 0 : Fits(v / 1000) ? 1000 : Fits(v / 100) ? 100 : Fits(v / 10) ? 10 : 0;
                            if (k == 0 || At(x.From + off) is not { Field: not null, Score: >= 4.5 } own || k > 1 && (own.Score < 5.5 || !Cheats.Watched(own.Field)))
                                continue;
                            var hit = new Hit { At = x.From + off, Kind = k > 1 ? Kind.Int32 : f.Kind, Before = all.AsSpan((int)off, k > 1 ? 4 : n).ToArray() };
                            o.Add((hit, k > 1 ? own with
                            {
                                Code = new Coder(Coder.Way.Times, k),
                                Score = own.Score - 0.1
                            } : own));
                        }
                    }
                }
                catch (Exception y) when (y is BadAddress or InvalidOperationException) { }
            });
            return o.GroupBy(x => x.hit.At).Select(g => g.First()).OrderByDescending(x => x.own.Score).ThenBy(x => x.hit.At).Take(100).ToList();
        }
        /// <summary>The word that says which each entry is, for lists of a kind and its number.</summary>
        string[] Tags(Held h)
        {
            if (h.Tag is not { } t || Values.Size(t.Kind, p.PtrSize) is var n && (n is < 1 or > 8 || t.Offset + n > h.Size))
                return Array.Empty<string>();
            byte[] all;
            try
            {
                all = p.Read(h.First, (int)(h.Count * h.Size));
            }
            catch (BadAddress) { return Array.Empty<string>(); }
            return Enumerable.Range(0, (int)h.Count).Select(i => s.Engine.Word(t.Names, (long)Values.Number(t.Kind, all.AsSpan(i * h.Size + t.Offset, n).ToArray()), n)).ToArray();
        }
    }

    public sealed partial class AiTools
    {
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long at, DateTime when)> roads = new();
        /// <summary>Where a way by names leads right now, 0 when nowhere. Asked many times a second, so an answer stands for a moment.</summary>
        public long Road(string way)
        {
            if (roads.TryGetValue(way, out var x) && (DateTime.UtcNow - x.when).TotalMilliseconds < 200)
                return x.at;
            long at = 0;
            try
            {
                var parts = System.Text.RegularExpressions.Regex.Matches(way, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
                if (parts.Length > 1)
                {
                    if (S.Shapes?.Engine is UnrealView u)
                    {
                        if ((parts[0] == "me" ? u.You() : u.U.Controller()) is var from and not 0)
                            at = Walk(from, null, parts, 1).at;
                    }
                    else if (S.Shapes?.Engine is JsView js)
                        at = js.Reach(way);
                    else if (S.Shapes?.Engine is LuaView lua)
                        at = lua.Cell(parts);
                    else if (Ways.Begin(S.Shapes, S.Game, parts) is { at: not 0 } b)
                        at = Walk(b.at, b.f, parts, b.used).at;
                }
            }
            catch (Exception e) when (e is BadAddress or InvalidOperationException or ArgumentException or NotSupportedException) { }
            roads[way] = (at, DateTime.UtcNow);
            return at;
        }
    }
}
