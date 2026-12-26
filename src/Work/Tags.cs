using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    public static partial class Cheats
    {
        /// <summary>What the objects of a class call themselves, by the field that says so: health, mana and gold can all be objects of one class.</summary>
        public delegate (string field, List<(string name, int many, string with)> names)? Tagger(ClassInfo c);
        static readonly HashSet<string> ails = W("guilt burn burnt burning bleed bleeding poison poisoned frozen freeze freezing chill chilled shock shocked electrocuted knocked stunned slowed cursed corrosion rot");
        static readonly HashSet<string> tagging = W("id type kind name stat key tag label identifier definition def data item resource currency attribute info config asset so scriptable object"), number = W("count amount quantity qty stack stacks num number owned"), pile = W("item items stack stacks slot inventory consumable consumables ingredient ingredients material materials currency resource resources pickup loot");
        /// <summary>A field that may say what an object is: statId, itemType, data.</summary>
        internal static bool Tagging(string field) => Words(field) is { Length: > 0 and < 4 } w && w.All(tagging.Contains);
        /// <summary>So and so many of a thing: an entry in a bag or a purse.</summary>
        static bool Piled(string[] cw) => cw.Length is > 0 and < 5 && Is(cw, pile) && !Is(cw, W("ui view panel button editor settings drag tooltip icon shop store vendor reward drop recipe cost price requirement required craft crafting spawn spawner generator table database event quest objective achievement manager controller system request requested response animation effect trigger gift collectable spec persist persisted exchange startup page"));
        /// <summary>Called an item and nothing else: whatever tells them apart, its count is how many you have.</summary>
        static bool Things(string[] cw) => cw.Where(x => x.Length > 1).ToArray() is { Length: 1 or 2 } w && w.All(x => x is "item" or "stack" or "slot" or "inventory" or "entry" or "consumable" or "material");
        static bool Amount(string[] w) => w.Length is > 0 and < 4 && Is(w, number) && w.All(x => number.Contains(x) || x is "current" or "cur" or "item" or "items" or "of" or "value" or "in" or "the" or "total");

        /// <summary>Whether it is bad to have: guilt, poisoned. A resistance to it is not.</summary>
        internal static bool Ails(string tag) => Words(tag) is var w && (Is(w, ill) || Is(w, ails) || Is(w, afflict)) && !Is(w, W("res resist resistance immunity"));
        /// <summary>One cheat for each thing a class has objects for, and one for all of them.</summary>
        static IEnumerable<Idea> Sorts(ClassInfo c, Field f, Field full, string name, bool pile, Tagger tags, Func<string, string, string, string, string, string, double, Idea> make, string of)
        {
            if (tags?.Invoke(c) is (var by, var names))
                foreach (var (tag, many, with) in names)
                {
                    var cw = Words(name).ToHashSet();
                    var w = Words(tag).Where(x => !cw.Contains(x) && !(x is "id" or "stat" or "so" or "st" or "data" or "type" or "asset" or "definition")).ToArray();
                    if (w.Length == 0)
                        w = Words(tag);
                    if (w.Length == 0)
                        continue;
                    var said = Say(w);
                    if (said.Length < 5 && tag.Any(char.IsDigit) || said == "")
                        said = tag;
                    string at = $"{Q($"{c.Name}[{by}={tag}{(with == null ? "" : " with " + with)}]")}, {Q(f.Name)}", who = with != null ? $" {many} exist, and only yours is kept with one that says {with}." : many > 1 ? $" {many} of them exist right now: whoever has it gets it." : "", it = $"{f.Name} of the {name} whose {by} says {tag}";
                    Idea Make(string group, string title, string line, string why, double plus)
                    {
                        var x = make(group, title, line, why + who, f.Name + " " + tag + (line.StartsWith("add(") ? " once" : ""), of, plus);
                        x.Living = with != null ? 1 : many;
                        return x;
                    }
                    if (with != null && Is(w, health) && !Is(w, side))
                        yield return make("Enemies", "Enemies die from one hit", $"limit({Q($"{c.Name}[{by}={tag} without {with}]")}, {Q(f.Name)}, 1)", $"{it} never goes above 1, for all but you: yours is kept with one that says {with}.", f.Name + " " + tag + " theirs", of, 6);
                    if (Ails(tag))
                        yield return Make("Stay alive", (w.Length == 1 && w[0][^1] is 'd' or 't' or 'n' && w[0] is not ("guilt" or "rot" or "burn" or "poison" or "chill") && !ill.Contains(w[0]) ? "Never " : "No ") + Low(said), $"hold({at}, 0)", $"{it} stays 0.", 4);
                    else if (Is(w, money) && full == null)
                    {
                        yield return Make("Money and experience", $"5\u00D7 {Low(said)}", $"gain({at}, 5)", $"Whenever {it} rises, it rises five times as much.", 4);
                        yield return Make("Money and experience", $"More {Low(said)}", $"add({at}, 1000)", "Added once, each time you press it.", 3);
                    }
                    else if (full == null && !Is(w, health) && !Is(w, store))
                        yield return Make("Money and experience", "More " + Low(said), $"add({at}, 1)", "One more, each time you press it. It may be written into your save.", 1);
                    else
                        yield return Make(Is(w, health) ? "Stay alive" : "Never run out", full != null ? said + " stays full" : said + " never goes down", full != null ? $"hold({at}, {Q(full.Name)})" : $"hold({at})", full != null ? $"{it} is filled up to {full.Name}." : $"{it} may rise, but what is lost comes back.", Is(w, health) || Is(w, store) ? 4 : 2);
                }
            var all = $"{Q(c.Name)}, {Q(f.Name)}";
            if (pile)
                yield return make("Never run out", "What you carry never runs out", $"hold({all})", $"{f.Name} may rise but not fall in every {name} there is.", f.Name, of, 1);
            else
                yield return full != null ? make("Stay alive", $"Every {name} stays full", $"hold({all}, {Q(full.Name)})", $"{f.Name} is filled up to {full.Name} in every {name} there is, whatever it counts and whoever it belongs to.", f.Name, of, 1) : make("Never run out", $"Every {name} never goes down", $"hold({all})", $"{f.Name} may rise but not fall in every {name} there is, whatever it counts and whoever it belongs to.", f.Name, of, 0);
        }
    }

    public sealed partial class AiTools
    {
        readonly Dictionary<long, string> tagged = new();
        /// <summary>What a field of an object says it is: a text, a word from a list, or the name of the thing it leads to. Null when it says nothing.</summary>
        string Tag(long obj, Field f)
        {
            var g = G;
            var e = E;
            int size = Values.Size(f.Kind, g.PtrSize);
            if (size is < 1 or > 8)
                return null;
            long at = f.In(g, obj);
            var b = g.Read(at, size);
            if (f.Names != 0)
                return e.Word(f.Names, size switch
                {
                    1 => b[0],
                    2 => BitConverter.ToInt16(b),
                    4 => BitConverter.ToInt32(b),
                    _ => BitConverter.ToInt64(b)
                }, size);
            if (f.Kind != Kind.Pointer)
                return null;
            string Quoted(string s) => s?.Length is > 2 and < 80 && s[0] == '"' ? s[1..^1] : null;
            if (Quoted(S.Shapes.Show(f, b)) is { } own)
                return own;
            long to = g.ReadPtr(at);
            if (to == 0)
                return null;
            lock (tagged)
                if (tagged.TryGetValue(to, out var had))
                    return had;
            string says = null;
            if (e is UnityView u)
                says = u.Called(to);
            if (string.IsNullOrEmpty(says) && e.Get(e.ClassAt(to))?.Fields is { } fs)
                foreach (var x in fs.Where(x => !x.Static && x.Kind == Kind.Pointer && Cheats.Words(x.Name) is { Length: > 0 } w && w[^1] is "name" or "id" or "key" or "title" or "identifier").OrderBy(x => x.Name.Length))
                    if (Quoted(S.Shapes.Show(x, g.Read(x.In(g, to), g.PtrSize))) is { } t)
                    {
                        says = t;
                        break;
                    }
            if (says == "")
                says = null;
            lock (tagged)
            {
                if (tagged.Count > 20000)
                    tagged.Clear();
                tagged[to] = says;
            }
            return says;
        }
        /// <summary>The names the living objects of a class go by, when one of its fields tells them apart.</summary>
        (string, List<(string, int, string)>)? Tags(ClassInfo c)
        {
            var e = E;
            var fs = e.Get(c.Id)?.Fields?.Where(f => !f.Static && f.Names != 0 | f.Kind == Kind.Pointer && Cheats.Tagging(f.Name)).OrderByDescending(f => Cheats.Words(f.Name)[^1] is "id" or "type" or "name").Take(4).ToList();
            if (fs == null || fs.Count == 0)
                return null;
            var l = e.Instances(c.Id, 600);
            if (l.Count < 2)
                return null;
            foreach (var f in fs)
            {
                var n = new Dictionary<string, int>();
                int mute = 0;
                foreach (var o in l)
                {
                    string t = null;
                    try
                    {
                        t = Tag(o, f);
                    }
                    catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
                    if (t == null || t.IndexOfAny(new[] { ']', '\\' }) >= 0)
                    {
                        if (++mute > 40 && n.Count == 0)
                            break;
                    }
                    else
                        n[t] = n.GetValueOrDefault(t) + 1;
                }
                if (n.Count is > 1 and <= 60 && mute <= l.Count / 2)
                { // what several have and what only one has, kept together: that one is the player
                    string with = null;
                    HashSet<string> mine = null;
                    if (n.Values.Any(v => v > 1) && n.Values.Any(v => v == 1))
                        try
                        {
                            mine = Together(c).Select(g => g.Select(o => Tag(o, f)).Where(t => t != null).ToHashSet()).OrderByDescending(g => g.Count(t => n.GetValueOrDefault(t) == 1)).FirstOrDefault();
                            with = mine?.Where(t => n.GetValueOrDefault(t) == 1).OrderBy(t => Cheats.Ails(t)).ThenBy(t => t.Length).ThenBy(t => t, StringComparer.Ordinal).FirstOrDefault();
                        }
                        catch (Exception x) when (x is BadAddress or InvalidOperationException) { Log.Write($"who has a {c.Name}: {x.Message}"); }
                    return (f.Name, n.OrderBy(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => (x.Key, x.Value, x.Value > 1 && with != null && mine.Contains(x.Key) ? with : null)).ToList());
                }
            }
            return null;
        }
        readonly Dictionary<long, (DateTime at, List<List<long>> l)> groups = new(); readonly Dictionary<long, List<(ClassInfo c, Field f)>> keepers = new();
        /// <summary>The objects of a class, as lists, arrays and dictionaries of other objects keep them together: all the stats of one character.</summary>
        List<List<long>> Together(ClassInfo c)
        {
            lock (groups)
            {
                if (groups.TryGetValue(c.Id, out var had) && DateTime.UtcNow - had.at < TimeSpan.FromSeconds(1))
                    return had.l;
                var e = E;
                if (!keepers.TryGetValue(c.Id, out var by))
                { // a field that keeps them is nearly always named after them
                    var words = Cheats.Words(Cheats.Last(c.Name));
                    var last = words.Length == 0 ? "" : words[^1];
                    var near = e.Names().Where(x => !x.code && last != "" && Cheats.Words(x.name).Any(w => w == last || w == last + "s")).Select(x => x.c).DistinctBy(x => x.Id).Take(400).ToList();
                    e.Load(near.Select(x => x.Id));
                    keepers[c.Id] = by = near.SelectMany(x => (e.Get(x.Id)?.Fields ?? new()).Where(f => !f.Static && f.Kind == Kind.Pointer && f.Type != null && f.Type != c.Name && Regex.IsMatch(f.Type, @"(^|[<,\s])" + Regex.Escape(c.Name) + @"(>|\[\]$)")).Take(1).Select(f => (x, f))).ToList();
                }
                var o = new List<List<long>>();
                foreach (var (k, f) in by)
                    foreach (var who in e.Instances(k.Id, 500))
                        try
                        {
                            if (e.Holds(f.In(G, who), f) is { Count: > 1 } h && h.Parts.FirstOrDefault(p => p.Kind == Kind.Pointer && p.Name is "" or "value" or "Value") is { } part)
                                o.Add(h.All(200).Select(x => G.ReadPtr(x.at + part.Offset)).Where(x => x != 0).ToList());
                        }
                        catch (BadAddress) { }
                groups[c.Id] = (DateTime.UtcNow, o);
                return o;
            }
        }
        /// <summary>"Stat[id=Health]": only the objects of Stat whose id says Health; "with Mana" those kept together with one that says Mana, "without Mana" the others. The class, and what tells them apart.</summary>
        (string cls, Func<long, bool> only) Told(string cls)
        {
            if (Regex.Match(cls, @"^(.+)\[(\w+|<\w+>k__BackingField)\s*=\s*([^\]]+)\]$") is not { Success: true } m)
                return (cls, null);
            var c = Class(m.Groups[1].Value);
            var f = E.Get(c.Id).Fields?.FirstOrDefault(x => !x.Static && x.Name.Equals(m.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{c.Name} has no field {m.Groups[2].Value}.");
            var want = m.Groups[3].Value.Trim();
            string other = null;
            bool not = false;
            if (Regex.Match(want, @"^(.+?)\s+(with|without)\s+(.+)$") is { Success: true } b)
            {
                want = b.Groups[1].Value;
                not = b.Groups[2].Value == "without";
                other = b.Groups[3].Value;
            }
            bool Says(long o, string what)
            {
                try
                {
                    return string.Equals(Tag(o, f), what, StringComparison.OrdinalIgnoreCase);
                }
                catch (BadAddress) { return false; }
            }
            return (m.Groups[1].Value, o => Says(o, want) && (other == null || Together(c).Any(g => g.Contains(o) && g.Any(x => Says(x, other))) != not));
        }
    }

    public sealed partial class UnityView
    {
        int titleIn = -1; // where the engine's own half of an object keeps what it is called
        public List<(long at, string name)> Assets(long id, int max)
        {
            if (Get(id)?.Fields?.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) is not { } half)
                return null;
            long Half(long o)
            {
                try
                {
                    return p.ReadPtr(o + half.Offset);
                }
                catch (BadAddress) { return 0; }
            }
            var l = Instances(id, max).Where(o => Half(o) != 0).ToList();
            if (l.Count == 0)
                return new();
            // asking the game takes long, so it is asked for a few, and where their names stand is where the others have theirs
            var some = l.Take(6).Select(o => (half: Half(o), name: Called(o))).Where(x => x.name?.Length > 3).ToList();
            bool Fits(int at) => at >= 0 && some.All(x => Text(x.half + at) == x.name);
            if (some.Count > 0 && !Fits(titleIn))
            {
                titleIn = -1;
                if (some.Select(x => x.name).Distinct().Count() > 1 || some.Count == 1)
                    for (int at = p.PtrSize; at < 0x100 && titleIn < 0; at += p.PtrSize)
                        if (Fits(at))
                            titleIn = at;
            }
            return (some.Count > 0 && titleIn > 0 ? l.Select(o => (o, Text(Half(o) + titleIn))) : l.Take(60).Select(o => (o, Called(o)))).Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => (x.o, x.Item2.EndsWith("(Clone)") ? x.Item2[..^7].Trim() : x.Item2)).ToList();
        }
        /// <summary>A text the engine keeps right there when it is short, and behind a pointer when it is long.</summary>
        string Text(long at)
        {
            string Read(long a)
            {
                if (a < 0x10000 || !p.TryRead(a, 1, out _))
                    return null;
                var b = new byte[128];
                int n = p.ReadSome(a, b, b.Length), end = Array.IndexOf(b, (byte)0, 0, n);
                if (end < 1)
                    return null;
                var s = System.Text.Encoding.UTF8.GetString(b, 0, end);
                return s.Any(c => char.IsControl(c) || c == '\uFFFD') ? null : s;
            }
            try
            {
                return p.ReadPtr(at) is var to && Read(to) is { } far ? far : Read(at);
            }
            catch (BadAddress) { return null; }
        }
        /// <summary>What a thing of the engine is called in its editor; null for anything else.</summary>
        public string Called(long at)
        {
            if (Own("Object", "get_name") is not { } get)
                return null;
            long top = Classes().FirstOrDefault(c => c.Name == "UnityEngine.Object")?.Id ?? 0;
            if (top == 0 || !Below(top).Contains(ClassAt(at)))
                return null;
            try
            {
                return Said(Send(get, at));
            }
            catch (InvalidOperationException) { return null; }
        }
    }
}
