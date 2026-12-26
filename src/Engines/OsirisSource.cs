using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>
    /// The story as script. The game carries it compiled: every condition of a rule is a node that hands what it found on to the next, and an adapter between two nodes says which value goes where.
    /// Walked back from a rule to the event it starts with, that gives the text again. Numbers, texts and comparisons in it can be changed, and single actions switched off, while the game runs.
    /// </summary>
    public sealed partial class OsirisView
    {
        enum Part
        {
            Value, Compare, Action
        }
        /// <summary>A piece of the text that can be changed, and where the game keeps it.</summary>
        sealed class Spot
        {
            public int From, Size, Type; public Part Part; public long At, List; public Rule In;
        }
        sealed class Rule
        {
            public long At; /* 0 for what a goal does when it starts or ends */ public int Goal, Line, Order; public char Kind = 'r'; public string Head, Text, First; public long Call, List; public readonly List<(string name, char how)> Uses = new(); public readonly List<Spot> Spots = new();
        }
        /// <summary>What a rule holds at one place: a value it was given, or one written there.</summary>
        readonly record struct Term(string Text, long At = 0, int Type = 0);
        sealed class Story
        {
            public long Nodes, Adapters; public long[] At; public Dictionary<long, Fn> Fns; public Dictionary<int, int> GoalOf = new(); public Dictionary<int, string> Goal = new(); public Dictionary<int, long> GoalAt = new(); public long And, Rel; public List<Rule> Rules = new(); public Dictionary<string, List<Rule>> By = new(StringComparer.OrdinalIgnoreCase); public Dictionary<int, List<Rule>> In = new();
        }
        const long Quest = Tag + 0x800000, Whole = Quest - 1, Asked = Tag + 0x700000; readonly List<string> asked = new(); /* what was searched for */ Story told; readonly Dictionary<long, byte[]> were = new(); /* what was written over, by address */ readonly HashSet<long> off = new(); /* actions switched off */ readonly Dictionary<long, List<(long node, long call)>> chains = new(); /* the lists they were in, as those were */ bool undoing;
        static readonly string[] compare = { "<", "<=", ">", ">=", "==", "!=" };

        public string Tongue => "Osiris"; public bool Searches => true; public string SourceWhy
        {
            get; private set;
        }
        /// <summary>Nodes come in several sizes, and a small one can be the last thing before memory that isn't there: what is missing is zero.</summary>
        byte[] Some(long at, int n)
        {
            if (LuaMemory.Get(p, at, n, out var b))
                return b;
            b = new byte[n];
            int got = p.ReadSome(at, b, n);
            if (got < 0x30)
                throw new BadAddress(at);
            Array.Clear(b, got, n - got);
            return b;
        }
        byte[] Node(Story s, int id) => id > 0 && id <= s.At.Length && s.At[id - 1] is var a and not 0 ? Some(a, 0x48) : throw new BadAddress(id);

        Story Told()
        {
            Fresh();
            lock (gate)
            {
                if (told != null)
                    return told;
                var s = new Story();
                LuaMemory.Together(() => Tell(s));
                return told = s;
            }
        }
        void Tell(Story s)
        {
            s.Fns = byKey.Values.ToDictionary(f => f.At);
            foreach (var f in byKey.Values)
                if (Get(f.At + 0x20, 16) is var r && I(r, 0) != 0 && Q(r, 8) > 0x10000)
                {
                    s.Nodes = Q(r, 8);
                    break;
                }
            if (s.Nodes == 0)
                throw new NotSupportedException("this story has no rules.");
            int count = I(Get(s.Nodes, 4), 0);
            if (count is <= 0 or > 10_000_000)
                throw new NotSupportedException("this version of Osiris keeps its rules differently.");
            s.At = new long[count];
            Buffer.BlockCopy(p.Read(Q(Get(s.Nodes, 16), 8), count * 8), 0, s.At, 0, count * 8);
            foreach (var (at, name) in quests)
            {
                int no = I(Get(at + 0x10, 4), 0);
                s.Goal[no] = name;
                s.GoalAt[no] = at;
            }
            // which goal a rule belongs to is written where the node before it hands on. The kinds of nodes are told apart by their function tables, and those by what the nodes do
            long hands = byKey.Values.Where(f => f.Sort == Sort.Facts).Select(f => I(Get(f.At + 0x20, 4), 0)).Where(i => i > 0 && i <= count).Select(i => Q(Get(s.At[i - 1], 0x38), 0x30)).FirstOrDefault(); /* the function table of the list of nodes a database hands on to */
            var kinds = new Dictionary<long, char>();
            var how = new Dictionary<long, int>();
            var rules = new List<int>();
            void Hands(int to, int goal)
            {
                if (to != 0 && goal != 0)
                    s.GoalOf[to] = goal;
            }
            for (int i = 0; i < count; i++)
            {
                if (s.At[i] == 0)
                    continue;
                var n = Some(s.At[i], 0x48);
                long table = Q(n, 0);
                if (!kinds.TryGetValue(table, out var k))
                {
                    if (Q(n, 0x18) != 0)
                        k = s.Fns.ContainsKey(Q(n, 0x18)) ? Q(n, 0x30) == hands ? 'd' : 'q' : '?';
                    else
                    {
                        var more = Some(s.At[i], 0xA8);
                        if (s.Adapters == 0)
                            foreach (int at in new[] { 0x60, 0x70 })
                                if (Q(more, at) is > 0x10000 and var a && a != s.Nodes)
                                {
                                    s.Adapters = a;
                                    break;
                                }
                        k = Q(more, 0x60) == s.Nodes ? 'j' : Q(more, 0xA0) - lib.Base is > 0 and var y && y < lib.Size ? 'o' : 'r';
                        if (k == 'o')
                            s.Rel = table;
                    }
                    kinds[table] = k;
                }
                how[table] = how.GetValueOrDefault(table) + 1;
                if (k == 'r')
                    rules.Add(i + 1);
                if (k is 'j' or 'o')
                    Hands(I(n, 0x30), I(n, 0x44));
                else if (k == 'd')
                {
                    long head = Q(n, 0x38);
                    long left = Q(n, 0x40);
                    for (long x = Q(Get(head, 8), 0); x != head && left-- > 0;)
                    {
                        var l = Get(x, 0x28);
                        Hands(I(l, 0x10), I(l, 0x24));
                        x = Q(l, 0);
                    }
                }
            }
            // shortcut: of the two kinds of joins the common one is AND and the other AND NOT; read the loader's own table if a story ever says otherwise
            s.And = kinds.Where(x => x.Value == 'j').OrderByDescending(x => how[x.Key]).Select(x => x.Key).FirstOrDefault();
            foreach (int id in rules)
            {
                long at = s.At[id - 1];
                var r = new Rule { At = at, Goal = s.GoalOf.GetValueOrDefault(id), Line = I(Get(at + 0x98, 4), 0) };
                try
                {
                    Write(s, r);
                }
                catch (Exception e) when (e is BadAddress or KeyNotFoundException) { r.Head = "?"; r.Text = "// PCEngine couldn't read this rule.\n"; }
                Keep(s, r);
            }
            foreach (var (no, at) in s.GoalAt)
                foreach (var (list, kind) in new[] { (Q(Get(at, 16), 0), 'i'), (Q(Get(at, 16), 8), 'x') })
                {
                    int n = 0;
                    foreach (long call in Calls(list))
                    {
                        var r = new Rule { Goal = no, Kind = kind, Order = n++, Call = call, List = list, Head = "" };
                        Write(s, r);
                        Keep(s, r);
                    }
                }
            foreach (var l in s.In.Values)
                l.Sort((a, b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Order.CompareTo(b.Order));
        }
        static void Keep(Story s, Rule r)
        {
            r.First = r.Text;
            s.Rules.Add(r);
            if (!s.In.TryGetValue(r.Goal, out var l))
                s.In[r.Goal] = l = new();
            l.Add(r);
            foreach (var n in r.Uses.Select(u => u.name).Distinct())
            {
                if (!s.By.TryGetValue(n, out var b))
                    s.By[n] = b = new();
                b.Add(r);
            }
        }
        /// <summary>The actions of a rule, or of a goal's start or end.</summary>
        IEnumerable<long> Calls(long list) => chains.TryGetValue(list, out var l) ? l.Select(x => x.call) : Links(list).Select(x => x.call);
        IEnumerable<(long node, long call)> Links(long list)
        {
            if (list < 0x10000)
                yield break;
            long head = Q(Get(list, 16), 8);
            int guard = 0;
            for (long x = Q(Get(head, 8), 0); x != head && guard++ < 100000;)
            {
                var n = Get(x, 0x18);
                yield return (x, Q(n, 0x10));
                x = Q(n, 0);
            }
        }

        // ---- one rule ----

        static string Bare(string name) => name.EndsWith("__DEF__") ? name[..^7] : name;
        void Write(Story s, Rule r)
        {
            r.Uses.Clear();
            r.Spots.Clear();
            var b = new StringBuilder();
            if (r.Kind != 'r')
            {
                Act(r, b, r.Call, r.List, "", null, 0, 0);
                r.Text = b.ToString();
                return;
            }
            var n = Get(r.At, 0xB0);
            var vars = Get(Q(n, 0xA0), 0x18);
            long first = Q(vars, 8);
            int count = vars[0x10];
            var own = new Term[count];
            var had = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {   // +8 the kind, +10 the value, +49 nobody uses it, +4A it is filled while the rule runs. They lost their names
                var v = Get(first + i * 80L, 80);
                if (v[0x49] != 0)
                    own[i] = new("_");
                else if (v[0x4A] != 0)
                    own[i] = new("\x01" + (char)i);
                else
                    own[i] = Fixed(first + i * 80L, v);
            }
            string head = null;
            void All()
            {
                var logical = new Dictionary<int, Term>();
                for (int i = 0; i < count; i++)
                    logical[i] = own[i];
                Conditions(s, r, b, I(n, 0x48), Adapt(s, I(n, 0x58), logical), ref head, 0);
            }
            // what a variable holds changes while the story runs, even its kind, so the name comes from what the conditions take there
            meant.Clear();
            All();
            b.Clear();
            r.Uses.Clear();
            r.Spots.Clear();
            for (int i = 0; i < count; i++)
                if (own[i].Text == "\x01" + (char)i)
                {
                    var name = meant.TryGetValue(i, out int type) ? Named(type) : "value";
                    if (name.StartsWith("guid"))
                        name = "guid";
                    name = "_" + char.ToUpperInvariant(name[0]) + name[1..];
                    int c = had[name] = had.GetValueOrDefault(name) + 1;
                    own[i] = new(c > 1 ? name + c : name);
                }
            All();
            r.Head = head;
            b.Insert(0, head + "\n");
            foreach (var x in r.Spots)
                x.From += head.Length + 1;
            b.Append("THEN\n");
            foreach (long call in Calls(Q(n, 0xA8)))
                Act(r, b, call, Q(n, 0xA8), "    ", own, first, count);
            r.Text = b.ToString();
        }
        readonly Dictionary<int, int> meant = new(); /* the kinds of a rule's variables */
        Term Fixed(long at, byte[] v)
        {
            int type = BitConverter.ToUInt16(v, 8), k = Base(type);
            long x = Q(v, 0x10);
            return new(k == 4 || k == 0 ? "\"" + (x < 0x10000 ? "" : Str(x)) + "\"" : k == 5 ? x < 0x10000 ? Nobody : Str(x) : Said(type, x, false) is var t && k == 3 && !t.Contains('.') && !t.Contains('E') ? t + ".0" : t, at + 0x10, type);
        }
        /// <summary>What the node before gets from the values of the one after it.</summary>
        (List<Term> row, Dictionary<int, Term> logical) Adapt(Story s, int id, Dictionary<int, Term> from)
        {
            var a = Get(Item(s.Adapters, id), 0x50);
            var row = new List<Term>();
            var fix = new Dictionary<int, Term>();
            long head = Q(a, 0x40);
            int guard = 0;
            for (long x = Q(Get(head, 8), 0); x != head && guard++ < 256;)
            {
                var n = Get(x, 0x58);
                fix[n[0x10]] = Fixed(x + 0x18, n[0x18..]);
                x = Q(n, 0);
            }
            long begin = Q(a, 0x20);
            int size = (int)(Q(a, 0x28) - begin);
            if (size is < 0 or > 256)
                throw new BadAddress(begin);
            var take = size == 0 ? Array.Empty<byte>() : Get(begin, size);
            for (int i = 0; i < size; i++)
                row.Add(take[i] != 0xFF && from.TryGetValue(take[i], out var t) ? t : fix.TryGetValue(i, out t) ? t : new("_"));
            var o = new Dictionary<int, Term>();
            var todo = new Stack<long>();
            todo.Push(Q(Get(Q(a, 0x10), 16), 8));
            while (todo.Count > 0 && guard++ < 1024)
            {
                var n = Get(todo.Pop(), 0x20);
                if (n[0x19] != 0)
                    continue;
                todo.Push(Q(n, 0));
                todo.Push(Q(n, 0x10));
                if (n[0x1B] < row.Count)
                    o[n[0x1A]] = row[n[0x1B]];
            }
            return (row, o);
        }
        void Conditions(Story s, Rule r, StringBuilder b, int id, (List<Term> row, Dictionary<int, Term> logical) given, ref string head, int deep, string with = null)
        {
            if (deep > 500)
                throw new BadAddress(id);
            var n = Node(s, id);
            long at = s.At[id - 1], table = Q(n, 0);
            if (Q(n, 0x18) is var fn and not 0)
            {
                var f = s.Fns.TryGetValue(fn, out var x) ? x : throw new KeyNotFoundException();
                var name = Bare(f.Name);
                if (with == null)
                    head = f.Sort switch
                    {
                        Sort.Proc => "PROC",
                        Sort.Ask => "QRY",
                        _ => "IF"
                    };
                for (int i = 0; i < f.Takes.Length && i < given.row.Count; i++)
                    if (given.row[i].Text is ['\x01', var no] && (!meant.TryGetValue(no, out int had) || had == 5))
                        meant[no] = f.Takes[i].type;
                r.Uses.Add((name, with != null ? 'c' : f.Sort is Sort.Proc or Sort.Ask ? 'd' : 'w'));
                b.Append("    ").Append(with).Append(name).Append('(');
                int nth = 0;
                foreach (var t in given.row.Take(f.Takes.Length) /* rows are never shorter than five */)
                {
                    if (nth++ > 0)
                        b.Append(", ");
                    if (t.At != 0)
                        r.Spots.Add(new()
                        {
                            From = b.Length,
                            Size = t.Text.Length,
                            Type = t.Type,
                            At = t.At,
                            In = r
                        });
                    b.Append(t.Text);
                }
                b.Append(")\n");
                return;
            }
            var more = Some(at, 0x128 is var size && table == s.Rel ? size : 0xF0);
            if (table == s.Rel)
            {
                var to = Adapt(s, I(more, 0x58), given.logical);
                Conditions(s, r, b, I(more, 0x48), to, ref head, deep + 1, with);
                b.Append("    AND ");
                void Side(int index, int value)
                {
                    var t = more[index] != 0xFF && to.logical.TryGetValue(more[index], out var x) ? x : Fixed(at + value, more[value..(value + 0x40)]);
                    if (more[index] == 0xFF)
                        r.Spots.Add(new()
                        {
                            From = b.Length,
                            Size = t.Text.Length,
                            Type = t.Type,
                            At = t.At,
                            In = r
                        });
                    b.Append(t.Text);
                }
                Side(0x98, 0xA0);
                var sign = compare[Math.Clamp(I(more, 0x120), 0, 5)];
                b.Append(' ');
                r.Spots.Add(new()
                {
                    From = b.Length,
                    Size = sign.Length,
                    Part = Part.Compare,
                    At = at + 0x120,
                    In = r
                });
                b.Append(sign).Append(' ');
                Side(0x99, 0xE0);
                b.Append('\n');
                return;
            }
            Conditions(s, r, b, I(more, 0x48), Adapt(s, I(more, 0x68), given.logical), ref head, deep + 1, with);
            string none = null;
            Conditions(s, r, b, I(more, 0x58), Adapt(s, I(more, 0x78), given.logical), ref none, deep + 1, table == s.And ? "AND " : "AND NOT ");
        }
        void Act(Rule r, StringBuilder b, long call, long list, string indent, Term[] own, long first, int count)
        {   // +0 its name, +8 what it is given, +10 taken away instead of added, +14 the goal it ends
            var c = Get(call, 0x18);
            bool stopped = off.Contains(call);
            long text = Q(c, 0);
            int goal = I(c, 0x14);
            if (text == 0 && goal <= 0)
                return;
            b.Append(indent);
            r.Spots.Add(new()
            {
                From = b.Length,
                Size = stopped ? 3 : 0,
                Part = Part.Action,
                At = call,
                List = list,
                In = r
            });
            if (stopped)
                b.Append("// ");
            if (text != 0)
            {
                var name = Bare(Str(text));
                bool not = c[0x10] != 0;
                r.Uses.Add((name, not ? 'n' : 'a'));
                b.Append(not ? "NOT " : "").Append(name).Append('(');
                bool next = false;
                foreach (long v in Calls(Q(c, 8)))
                {
                    if (next)
                        b.Append(", ");
                    next = true;
                    if (own != null && v >= first && v < first + count * 80L)
                    {
                        b.Append(own[(v - first) / 80].Text);
                        continue;
                    }
                    var t = Fixed(v, Get(v, 0x40));
                    r.Spots.Add(new()
                    {
                        From = b.Length,
                        Size = t.Text.Length,
                        Type = t.Type,
                        At = t.At,
                        In = r
                    });
                    b.Append(t.Text);
                }
                b.Append(')');
                if (goal > 0)
                    b.Append("; ");
            }
            if (goal > 0)
                b.Append("GoalCompleted");
            b.Append(";\n");
        }

        // ---- a whole text ----

        /// <summary>Everything a name of the story is: a goal, or any function or database, for which the text is every rule that has to do with it.</summary>
        public ClassInfo Script(string name)
        {
            Fresh();
            if (name == "*")
                return new()
                {
                    Id = Whole,
                    Name = "The whole story"
                };
            if (name.StartsWith('?'))
                lock (asked)
                {
                    name = name[1..].Trim();
                    int i = asked.IndexOf(name);
                    if (i < 0)
                    {
                        i = asked.Count;
                        asked.Add(name);
                    }
                    return new()
                    {
                        Id = Asked + i,
                        Name = $"Rules with \u201C{name}\u201D"
                    };
                }
            lock (gate)
            {
                if (name.StartsWith("Goal "))
                    name = name[5..];
                foreach (var (at, q) in quests)
                    if (string.Equals(q, name, StringComparison.OrdinalIgnoreCase))
                        return GoalClass(at, q);
                name = Bare(name[(name.LastIndexOf('.') + 1)..]);
                var f = Named(name).FirstOrDefault() ?? byKey.Values.FirstOrDefault(x => string.Equals(Bare(x.Name), name, StringComparison.OrdinalIgnoreCase));
                return f == null ? null : new()
                {
                    Id = Tag + Of + f.Index,
                    Name = Bare(f.Name)
                };
            }
        }
        ClassInfo GoalClass(long at, string name) => new() { Id = Quest + I(Get(at + 0x10, 4), 0), Name = name, Parent = "goal", Module = "goal" };
        (string text, List<Spot> spots) Compose(long id, bool first = false)
        {
            var s = Told();
            var b = new StringBuilder();
            var spots = new List<Spot>();
            void Add(Rule r, string indent = "")
            {
                if (!first)
                    foreach (var x in r.Spots)
                        spots.Add(new()
                        {
                            From = x.From + b.Length,
                            Size = x.Size,
                            Type = x.Type,
                            Part = x.Part,
                            At = x.At,
                            List = x.List,
                            In = r
                        });
                b.Append(first ? r.First : r.Text);
            }
            if (id == Whole)
            {
                foreach (var (no, _) in s.Goal.OrderBy(g => g.Value, StringComparer.OrdinalIgnoreCase))
                {
                    var one = Compose(Quest + no, first);
                    foreach (var x in one.spots)
                    {
                        x.From += b.Length;
                        spots.Add(x);
                    }
                    b.Append(one.text).Append('\n');
                }
                return (b.ToString(), spots);
            }
            if (id >= Quest)
            {
                int no = (int)(id - Quest);
                if (!s.Goal.TryGetValue(no, out var name))
                {
                    SourceWhy = "The story that runs now has no such goal.";
                    return default;
                }
                var l = s.In.GetValueOrDefault(no) ?? new();
                int state = StateOf(s, no);
                b.Append($"// Goal {name}: {states[state]} in this save.{(state == 0 ? "" : " Its rules only run while it is active.")}\n");
                void Section(string title, char kind, string blank)
                {
                    var part = l.Where(r => r.Kind == kind).ToList();
                    if (part.Count == 0)
                        return;
                    b.Append($"\n// ==== {title} ====\n{blank}");
                    foreach (var r in part)
                    {
                        if (kind == 'r')
                            b.Append('\n');
                        Add(r);
                    }
                }
                Section("When the goal starts", 'i', "\n");
                Section("While it is active", 'r', "");
                Section("When it ends", 'x', "\n");
                if (l.Count == 0)
                    b.Append("\n// It has no rules of its own. It only groups other goals.\n");
                return (b.ToString(), spots);
            }
            const int Most = 1500;
            string goal = null;
            bool plain = false;
            void One(Rule r)
            {
                var g = s.Goal.GetValueOrDefault(r.Goal, "no goal") + (r.Kind == 'i' ? ", when it starts" : r.Kind == 'x' ? ", when it ends" : "");
                if (g != goal || r.Kind == 'r' || !plain)
                    b.Append($"\n// {g}{(r.Kind != 'r' ? "" : $", line {r.Line}{(StateOf(s, r.Goal) is var now && now == 0 ? "" : $". Doesn't run: this goal is {states[now]}")}")}\n");
                goal = g;
                plain = r.Kind != 'r';
                Add(r);
            }
            if (id >= Asked)
            {
                string words;
                lock (asked)
                    words = id - Asked < asked.Count ? asked[(int)(id - Asked)] : "";
                var hit = s.Rules.Where(r => r.Text.Contains(words, StringComparison.OrdinalIgnoreCase)).OrderBy(r => StateOf(s, r.Goal) != 0).ThenBy(r => s.Goal.GetValueOrDefault(r.Goal), StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Kind == 'r').ThenBy(r => r.Line).ThenBy(r => r.Order).ToList();
                b.Append($"// {(hit.Count == 1 ? "1 place" : $"{hit.Count:N0} places")} with \"{words}\"{(hit.Count > Most ? $", of which the first {Most:N0} are shown" : "")}. Goals that are active come first.\n");
                foreach (var r in hit.Take(Most))
                    One(r);
                return (b.ToString(), spots);
            }
            if (FactsOf(id) is not { } f)
            {
                SourceWhy = "Pick a goal, a database or a function: its text is every rule that has to do with it.";
                return default;
            }
            var n = Bare(f.Name);
            var all = s.By.GetValueOrDefault(n) ?? new();
            b.Append($"// {n}: {(all.Count == 0 ? "no rule of the story uses it." : all.Count == 1 ? "1 place in the story." : $"{all.Count:N0} places in the story.")}\n");
            var done = new HashSet<Rule>();
            int shown = 0;
            foreach (var (title, how) in new[] { ("What it does", 'd'), ("Rules that start when it happens", 'w'), (f.Sort == Sort.Facts ? "What fills it" : "What calls it", 'a'), ("What takes facts away", 'n'), (f.Sort == Sort.Facts ? "Rules that look into it" : "Rules that ask it", 'c') })
            {
                var part = all.Where(r => !done.Contains(r) && r.Uses.Any(u => u.how == how && string.Equals(u.name, n, StringComparison.OrdinalIgnoreCase))).OrderBy(r => s.Goal.GetValueOrDefault(r.Goal), StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Kind == 'r').ThenBy(r => r.Line).ThenBy(r => r.Order).ToList();
                if (part.Count == 0)
                    continue;
                b.Append($"\n// ==== {title} ({part.Count:N0}) ====\n");
                goal = null;
                foreach (var r in part)
                {
                    done.Add(r);
                    if (++shown <= Most)
                        One(r);
                }
            }
            if (shown > Most)
                b.Append($"\n// Only the first {Most:N0} are shown.\n");
            return (b.ToString(), spots);
        }
        int StateOf(Story s, int goal) => s.GoalAt.TryGetValue(goal, out var at) && p.TryRead(at + 0x58, 1, out var g) ? g[0] & 3 : 0;
        public string Source(long id)
        {
            SourceWhy = null;
            lock (gate)
                return Compose(id).text;
        }
        public string Original(long id)
        {
            lock (gate)
            {
                if (were.Count == 0 && off.Count == 0 || Source(id) is not { } now)
                    return null;
                var t = Compose(id, true).text;
                return t == now ? null : t;
            }
        }
        public int LineOf(GameMethod m)
        {
            if (Script(m.Free && m.Name is "Add" or "Remove" ? m.Owner : m.Name) is not { } c || Source(c.Id) is not { } t)
                return 0;
            int i = Regex.Match(t, $@"(?m)^ *(?:AND )?(?:NOT )?{Regex.Escape(c.Name)}\(") is { Success: true } x ? x.Index : 0;
            return t.AsSpan(0, i).Count('\n') + 1;
        }

        /// <summary>Puts a changed text into the running story. All of it is checked before anything is written.</summary>
        public string Rewrite(long id, string text)
        {
            lock (gate)
            {
                var (was, spots) = Compose(id);
                if (was == null)
                    return SourceWhy;
                text = text.Replace("\r", "");
                if (text == was)
                    return null;
                var todo = new List<(Spot s, string now)>();
                int a = 0, b = 0;
                string No(int at, string why) => $"Line {text.AsSpan(0, Math.Min(at, text.Length)).Count('\n') + 1}: {why}";
                const string Only = "in this story numbers, texts and comparisons can change, and // in front of an action switches it off. The rest was compiled when the game was made.";
                foreach (var s in spots.OrderBy(x => x.From))
                {
                    int gap = s.From - a;
                    if (b + gap > text.Length || string.CompareOrdinal(was, a, text, b, gap) != 0)
                    {
                        int k = 0;
                        while (k < gap && b + k < text.Length && was[a + k] == text[b + k])
                            k++;
                        return No(b + k, Only);
                    }
                    a = s.From + s.Size;
                    b += gap;
                    var old = was.Substring(s.From, s.Size);
                    var m = Regex.Match(text[b..Math.Min(text.Length, b + 2000)], s.Part switch
                    {
                        Part.Action => @"^(//[ \t]*)?",
                        Part.Compare => "^(<=|>=|==|!=|<|>)",
                        _ => Base(s.Type) switch { 1 or 2 => @"^-?\d+", 3 => @"^-?\d+(\.\d+)?([eE][-+]?\d+)?", 4 or 0 => "^\"[^\"\n]*\"", _ => @"^[\w-]+" }
                    });
                    if (!m.Success)
                        return No(b, s.Part == Part.Compare ? "a comparison goes here: <, <=, >, >=, == or !=." : Base(s.Type) is 1 or 2 ? "a whole number goes here." : Base(s.Type) == 3 ? "a number goes here." : "a text goes here.");
                    var now = m.Value;
                    b += now.Length;
                    if (s.Part == Part.Action ? now == "" != (old == "") : now != old)
                    {
                        if (Why(s, now) is { } why)
                            return No(b, why);
                        todo.Add((s, now));
                    }
                }
                if (was[a..] != text[b..])
                {
                    int k = 0;
                    while (a + k < was.Length && b + k < text.Length && was[a + k] == text[b + k])
                        k++;
                    return No(b + k, Only);
                }
                if (!undoing)
                {
                    undoing = true;
                    p.OnRelease(PutBack);
                }
                foreach (var (s, now) in todo)
                    Put(s, now);
                var places = todo.Select(t => t.s.At).ToHashSet();
                var here = spots.Select(x => x.In).ToHashSet();
                var hit = told.Rules.Where(r => r.Spots.Any(x => places.Contains(x.At))).ToList();
                foreach (var r in hit)
                    Write(told, r);
                int more = hit.Count(r => !here.Contains(r));
                SourceWhy = more == 0 ? null : more == 1 ? "One other rule shares this and changed with it." : $"{more:N0} other rules share this and changed with it.";
                return null;
            }
        }
        string Why(Spot s, string now)
        {
            if (s.Part != Part.Value)
                return null;
            switch (Base(s.Type))
            {
                case 1:
                    return int.TryParse(now, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ? null : "this number is too large. It goes up to 2147483647.";
                case 2:
                    return long.TryParse(now, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ? null : "this number is too large.";
                case 3:
                    return float.TryParse(now, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && float.IsFinite(f) ? null : "this number is too large.";
                // the game frees these texts itself, so a new one goes into the room of the old
                default:
                    long at = p.ReadPtr(s.At);
                    int room = at < 0x10000 ? 0 : Room_(at);
                    return Encoding.UTF8.GetByteCount(now.Trim('"')) <= room ? null : $"this text has room for {room} letters.";
            }
        }
        int Room_(long at) => were.TryGetValue(at, out var b) ? b.Length - 1 : Encoding.UTF8.GetByteCount(Str(at));
        void Over(long at, byte[] now)
        {
            if (!were.ContainsKey(at))
                were[at] = p.Read(at, now.Length);
            p.Write(at, now);
            if (now.AsSpan().SequenceEqual(were[at]))
                were.Remove(at);
        }
        void Put(Spot s, string now)
        {
            if (s.Part == Part.Compare)
                Over(s.At, BitConverter.GetBytes(Array.IndexOf(compare, now)));
            else if (s.Part == Part.Action)
            {
                if (!chains.ContainsKey(s.List))
                    chains[s.List] = Links(s.List).ToList();
                if (now != "")
                    off.Add(s.At);
                else
                    off.Remove(s.At);
                Link(s.List);
            }
            else
                switch (Base(s.Type))
                {
                    case 1:
                        Over(s.At, BitConverter.GetBytes(int.Parse(now, CultureInfo.InvariantCulture)));
                        break;
                    case 2:
                        Over(s.At, BitConverter.GetBytes(long.Parse(now, CultureInfo.InvariantCulture)));
                        break;
                    case 3:
                        Over(s.At, BitConverter.GetBytes(float.Parse(now, CultureInfo.InvariantCulture)));
                        break;
                    default:
                        long at = p.ReadPtr(s.At);
                        var b = new byte[Room_(at) + 1];
                        Encoding.UTF8.GetBytes(now.Trim('"')).CopyTo(b, 0);
                        Over(at, b);
                        break;
                }
        }
        /// <summary>Joins a list of actions again, without those that are switched off. They stay as they are and only nobody comes past them, also when the game is just going through the list.</summary>
        void Link(long list)
        {
            var all = chains[list];
            var on = all.Where(x => !off.Contains(x.call)).Select(x => x.node).ToList();
            long head = Q(Get(list, 16), 8);
            for (int i = on.Count - 1; i >= 0; i--)
                p.Write(on[i], i + 1 < on.Count ? on[i + 1] : head);
            p.Write(head, on.Count > 0 ? on[0] : head);
            for (int i = 0; i < on.Count; i++)
                p.Write(on[i] + 8, i > 0 ? on[i - 1] : head);
            p.Write(head + 8, on.Count > 0 ? on[^1] : head);
            p.Write(list + 0x10, (long)on.Count);
            if (on.Count == all.Count)
                chains.Remove(list);
        }
        /// <summary>Another save brought a new story: what was changed in the old one is gone with it, and its places belong to something else now.</summary>
        void PutBack()
        {
            lock (gate)
            {
                undoing = false;
                if (were.Count + chains.Count > 0 && Stamp() == seen)
                {
                    foreach (var (at, b) in were)
                        p.Write(at, b);
                    off.Clear();
                    foreach (long l in chains.Keys.ToList())
                        Link(l);
                }
                were.Clear();
                off.Clear();
                chains.Clear();
                told = null;
            }
        }

        // ---- one line ----

        /// <summary>Runs a line of the story's script: an action, a question, or a database with _ for what is asked.</summary>
        public string Talk(string code, long it)
        {
            var o = new List<string>();
            foreach (var line in code.Replace("\r", "").Split('\n').Select(l => Regex.Replace(l, @"^\s*//.*$", "").Trim()).Where(l => l != ""))
                foreach (var part in Regex.Matches(line, "(?:\"[^\"]*\"|[^;\"])+").Select(m => m.Value.Trim()).Where(x => x != ""))
                {
                    var m = Regex.Match(part, @"^(NOT\s+)?([\w./]+)\s*\((.*)\)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                    if (!m.Success)
                        throw new FormatException($"\"{part}\" isn't a line of the story's script. They look like this: PartyAddGold(\"id\", 500);  DB_Players(_);  NOT DB_Players(\"id\");");
                    var name = m.Groups[2].Value;
                    if (name.StartsWith("Osi."))
                        name = name[4..];
                    var given = Regex.Matches(m.Groups[3].Value, "(?:\"[^\"]*\"|[^,\"])+").Select(x => Regex.Replace(x.Value.Trim(), @"^\(\w+\)\s*", "")).Where(x => x != "").ToList();
                    bool not = m.Groups[1].Success;
                    if (IsFacts(name))
                    {
                        if (!not && (given.Contains("_") || given.Count == 0))
                        {
                            var rows = Rows(name + "/" + given.Count) is { Count: > 0 } r ? r : Rows(name);
                            rows = rows.Where(r => given.Select((g, i) => g == "_" || i < r.Length && string.Equals(Id(r[i]), Id(g.Trim('"')), StringComparison.OrdinalIgnoreCase)).All(x => x)).ToList();
                            o.Add(rows.Count == 0 ? "No such fact." : string.Join("\n", rows.Take(200).Select(r => string.Join(", ", r))) + (rows.Count > 200 ? $"\n\u2026 {rows.Count:N0} in all" : ""));
                            continue;
                        }
                        if (given.Contains("_"))
                            throw new FormatException("To take a fact away, write all of its values.");
                        o.Add(Do(MethodNamed((Named(name + "/" + given.Count).Count > 0 ? name + "/" + given.Count : name) + (not ? ".Remove" : ".Add")), given, null));
                        continue;
                    }
                    if (not)
                        throw new FormatException("NOT goes in front of a database, to take a fact away.");
                    var f = Taking(name, given.Count(g => g != "_")) ?? throw new ArgumentException($"The story has nothing named {name}.");
                    o.Add(Do(f, given.Where(g => g != "_").ToList(), null));
                }
            return string.Join("\n", o);
        }
    }
}
