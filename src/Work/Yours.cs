using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    public static partial class Cheats
    {
        /// <summary>Which ways lead from the player to the objects of the classes asked for: the class to start at, and the fields from there.</summary>
        public delegate Dictionary<long, (string root, string path)> Roader(IReadOnlyCollection<long> wanted, IEnumerable<long> players);
        static readonly HashSet<string> burden = W("weight encumbrance encumbered burden load");
        /// <summary>What a list is made of: "Array&lt;Stat&gt;", "List&lt;Stat&gt;", "Stat[]". Null when it is no list.</summary>
        static string Row(string type) => type == null ? null : Regex.Match(type, @"(?:^|\.)(?:Array|List(?:`1)?)<([\w.+/]+)>$") is { Success: true } m ? m.Groups[1].Value : type.EndsWith("[]") ? type[..^2] : null;
        /// <summary>
        /// Stats kept as entries of one list, each with a word that says which it is and its number: StatList[HEALTH].Value. A game that keeps them so has no health field, and its own functions for filling them may do something else.
        /// </summary>
        static IEnumerable<Idea> Entries(IEngine e, ClassInfo c, IEnumerable<Field> fs, double score, int living)
        {
            foreach (var f in fs)
            {
                if (Row(f.Type) is not { } t || f.Static || ByName(e, t) is not { } row || Is(Words(f.Name), W("buff buffs debuff equip equipment modifier modifiers bonus default initial table")) || e.Get(row.Id)?.Fields?.Where(x => !x.Static).ToList() is not { Count: > 1 and < 24 } own)
                    continue;
                var tag = own.FirstOrDefault(x => x.Names != 0 && Tagging(x.Name));
                var number_ = own.Where(x => Counts(x.Kind) && x.Names == 0 && Words(x.Name) is { Length: > 0 } y && y.All(wrap.Contains)).OrderBy(x => x.Name.Length).FirstOrDefault();
                if (tag == null || number_ == null || e.Listed(tag.Names) is not { Count: > 1 and < 600 } names)
                    continue;
                string At(string n) => $"{f.Name}[{n}].{number_.Name}";
                string[] Rest(string n) => Words(n).Where(y => y.Length > 1 && y is not ("point" or "points" or "current" or "cur" or "value" or "stat")).ToArray();
                int order = 0;
                Idea Make(string group, string title, string line, string why, string n) => new()
                {
                    Group = group,
                    Title = title,
                    Line = line,
                    Why = why,
                    Class = c,
                    Member = At(n),
                    Of = Short(c.Name),
                    Living = living,
                    Score = score + 9 - 0.2 * order++
                };
                var tops = names.Values.Where(x => Is(Words(x), most)).ToList(); // looked for once: a list of items has hundreds of names, and each is compared with these
                foreach (var n in names.Values)
                {
                    var w = Rest(n);
                    if (w.Length is 0 or > 3)
                        continue;
                    var top = tops.FirstOrDefault(x => x != n && Rest(x).Where(y => !most.Contains(y)).SequenceEqual(w));
                    var at = $"{Q(c.Name)}, {Q(At(n))}";
                    var said = Say(w);
                    if (w.All(burden.Contains) && top != null)
                        yield return Make("Never run out", "You carry no weight", $"hold({at}, 0)", $"{n} stays 0, whatever you wear.", n);
                    else if (Gauge(n, tops) != null)
                        yield return Make(Is(w, health) ? "Stay alive" : "Never run out", said + (top != null ? " stays full" : " never goes down"), top != null ? $"hold({at}, {Q(At(top))})" : $"hold({at})", top != null ? $"Filled up to {top} as soon as it falls." : $"{n} may rise, but what is lost comes back.", n);
                }
            }
        }

        /// <summary>What many have, the player and the enemies alike, once more for the player alone: by the way that leads from them to it.</summary>
        static void Yours(List<Idea> o, Roader roads, Func<string, string, bool> there, IEngine e, IEnumerable<long> players)
        {
            var many = o.Where(x => x.Class != null && x.Group != "Enemies" && x.Living > 1 && Lines.IsMatch(x.Line)).ToList();
            if (many.Count == 0)
                return;
            var ways = roads(many.Select(x => x.Class.Id).ToHashSet(), players);
            var fresh = new List<Idea>();
            foreach (var x in many)
            {
                if (!ways.TryGetValue(x.Class.Id, out var way))
                    continue;
                var m = Lines.Match(x.Line);
                if (m.Groups[2].Value != x.Class.Name)
                    continue;
                string pre = way.path == "" ? "" : way.path + ".", rest = m.Groups[4].Value;
                if (Regex.Match(rest, "^, \"([^\"]+)\"\\)$") is { Success: true } to)
                {
                    if (e.Get(x.Class.Id)?.Fields?.Any(f => f.Name == to.Groups[1].Value) != true && !to.Groups[1].Value.Contains('['))
                        continue; /* a function says how much: only the object itself can be asked */
                    rest = $", {Q(pre + to.Groups[1].Value)})";
                }
                var why = Regex.Replace(x.Why, @" Whoever has a .*$", "");
                fresh.Add(new()
                {
                    Group = x.Group,
                    Title = x.Title,
                    Line = $"{m.Groups[1].Value}({Q(way.root)}, {Q(pre + m.Groups[3].Value)}{rest}",
                    Why = why + " Yours only.",
                    Class = x.Class,
                    Member = x.Member + (x.Member?.EndsWith(" once") == true ? " yours" : " of yours"),
                    Of = x.Of,
                    Living = 1,
                    Score = x.Score + 4
                });
            }
            o.AddRange(fresh); /* a list that doesn't have the entry, although it is there */
            o.RemoveAll(x => x.Living > 0 && Lines.Match(x.Line) is { Success: true } m && Regex.IsMatch(m.Groups[3].Value, @"\[[^\]\d]") && !there(m.Groups[2].Value, m.Groups[3].Value));
        }
        static readonly Regex Lines = new("^(hold|times|gain|add)\\(\"([^\"\\[]+)\", \"([^\"]+)\"(.*)$", RegexOptions.Compiled);
    }

    public sealed partial class AiTools
    {
        internal static readonly HashSet<string> away = "target targets targeted targeting enemy enemies attacker victim killer killed last prev previous other others opponent boss npc parent instigator causer owner root manager system world level scene ui hud widget view menu camera icon default template prefab asset config settings pool spawner mesh anim animation animator skeleton effect effects fx vfx sfx audio sound material nearest closest hit focus focused lock interact interactable".Split(' ').ToHashSet();
        /// <summary>
        /// Walks from the player's own object through its parts, and theirs, until it meets objects of the classes asked for. What it goes by is what lies there right now, not what the fields are declared as; names that speak of someone else aren't followed.
        /// </summary>
        Dictionary<long, (string, string)> Roads(IReadOnlyCollection<long> wanted, IEnumerable<long> players)
        {
            var e = E;
            var g = G;
            var o = new Dictionary<long, (string, string)>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var classes = new Dictionary<long, ClassInfo>();
            foreach (var c in e.Classes())
                classes.TryAdd(c.Id, c);
            var named = classes.Values.GroupBy(c => c.Name).ToDictionary(x => x.Key, x => x.First());
            var line = new Queue<(long at, string root, string path, int deep)>();
            var seen = new HashSet<long>();
            if (e is UnrealView u)
            {
                if (u.Me() is var me and not 0 && classes.Values.Any(c => c.Name == "PlayerController"))
                {
                    line.Enqueue((me, "PlayerController", "Pawn", 0));
                    seen.Add(me);
                }
            }
            else
                foreach (var id in players)
                    if (classes.TryGetValue(id, out var c) && e.Instances(id, 2) is { Count: 1 } l && seen.Add(l[0]))
                        line.Enqueue((l[0], c.Name, "", 0));
            while (line.Count > 0 && seen.Count < 4000 && clock.Elapsed.TotalSeconds < 4)
            {
                var (at, root, path, deep) = line.Dequeue();
                try
                {
                    var k = e.ClassAt(at);
                    if (k == 0)
                        continue;
                    int up = 0;
                    for (var c = classes.GetValueOrDefault(k); c != null && up++ < 24; c = c.Up != 0 ? classes.GetValueOrDefault(c.Up) : c.Parent == null ? null : named.GetValueOrDefault(c.Parent))
                        if (wanted.Contains(c.Id) && !(path == "" && c.Name == root))
                            o.TryAdd(c.Id, (root, path));
                    if (deep == 3 || e.Get(k)?.Fields is not { } fs)
                        continue;
                    foreach (var f in fs)
                    {
                        if (f.Static || f.Kind != Kind.Pointer || f.Name == null || f.Type?.EndsWith("[]") == true || Cheats.Words(f.Name) is not { Length: > 0 } w || w.Any(away.Contains))
                            continue;
                        long to = e.Plain(g.ReadPtr(f.In(g, at)));
                        if (to == 0 || !seen.Add(to))
                            continue;
                        var t = e.ClassAt(to);
                        if (t == 0 || !classes.TryGetValue(t, out var tc) || deep > 0 && e.Foreign(tc.Module))
                            continue;
                        line.Enqueue((to, root, path == "" ? f.Name : path + "." + f.Name, deep + 1));
                    }
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
            }
            Log.Write($"yours: {o.Count} of {wanted.Count} classes from {seen.Count} objects in {clock.Elapsed.TotalSeconds:0.0} s");
            return o;
        }
        /// <summary>Whether a way leads somewhere right now. The object it starts at is looked for in all of the game's memory, so once for all ways from it.</summary>
        Func<string, string, bool> There()
        {
            var at = new Dictionary<string, long>();
            long To(string place)
            {
                try
                {
                    return Place(place).at;
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or ArgumentException) { return 0; }
            }
            return (root, path) =>
            {
                if (!at.TryGetValue(root, out var o))
                    at[root] = o = To(root);
                return To((o == 0 ? root : o.ToString("X")) + "." + path) != 0;
            };
        }
        /// <summary>The place in a list whose entry says it is this: StatList[HEALTH], where each has a word from a list of names. -1 when none does, or when the entries have no such word.</summary>
        long Entry(Held h, string key)
        {
            if (h.Key != null || h.Plain || h.Count is < 1 or > 5000 || h.Size is < 2 or > 4096 || h.Tag is not { } tag)
                return -1;
            int size = Values.Size(tag.Kind, G.PtrSize);
            if (size is < 1 or > 8 || tag.Offset + size > h.Size)
                return -1;
            var all = G.Read(h.First, (int)h.Count * h.Size);
            for (int i = 0; i < h.Count; i++)
                if (string.Equals(E.Word(tag.Names, (long)Values.Number(tag.Kind, all.AsSpan(i * h.Size + tag.Offset, size).ToArray()), size), key, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }
    }
}
