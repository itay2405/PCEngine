using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    public partial class Session
    {
        /// <summary>A number whose changes are being decided right now, for the panel that shows how often that happened.</summary>
        public sealed class Steered
        {
            public string Place; public Steer At; /* changes that came some other way, and were put right afterwards */ public int Missed; /* what the user should know about everyone else */ public string Note;
        }
        public readonly List<Steered> Steering = new();
    }

    public sealed partial class AiTools
    {
        /// <summary>What should count of the changes to a number. 1 is as the game has it, 0 is nothing.</summary>
        public readonly record struct Share(double Lose, double Gain, double OthersLose, double OthersGain, bool Everyone)
        {
            public string Line(string place, IEnumerable<string> at)
            {
                static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
                var o = new List<string> { Q(place) };
                if (Lose != 1)
                    o.Add("lose=" + N(Lose));
                if (Gain != 1)
                    o.Add("gain=" + N(Gain));
                if (Everyone)
                    o.Add("everyone=true");
                else
                {
                    if (OthersLose != 1)
                        o.Add("others_lose=" + N(OthersLose));
                    if (OthersGain != 1)
                        o.Add("others_gain=" + N(OthersGain));
                }
                if (at?.Any() == true)
                    o.Add("at={" + string.Join(", ", at) + "}");
                return $"steer{{{string.Join(", ", o)}}}";
            }
            public static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        /// <summary>A line of the game's code that was seen changing a number, and whether a cheat can sit there.</summary>
        public sealed class Writer
        {
            public Steer.Line Line; public string Where, Problem; public int Count; public string Sign; public Touch Seen; internal Func<Writer, string> Spell; public string Spelled => Spell?.Invoke(this) ?? Sign; /// <summary>The place this line takes the number from, when what it writes is only a copy.</summary>
            public long Source;
        }
        /// <summary>What the debugger caught, as something a cheat can be made of.</summary>
        public Writer WriterOf(Touch t, long at, Kind kind, ICollection<long> same = null)
        {
            var (ip, last) = (t.Ip, t.Last);
            var i = Code.Before(G, ip, last, at);
            if (i.Length == 0)
                return new()
                {
                    Line = new(ip, 0),
                    Where = ip.ToString("X"),
                    Problem = "The instruction before this place can't be read."
                };
            var l = new Steer.Line((long)i.IP, (int)(at - Code.Address(i, last)));
            var st = Study(l.At);
            long start = st?.Function(l.At).start ?? 0;
            if (st != null && start != 0 && st.Owner(start) is var whole and not 0)
                start = whole;
            if (start == 0)
                start = On(() => S.FunctionMade(l.At, true)?.start ?? 0); /* code made while the game runs, and its name with it */
            /* a helper's name says nothing: who called it does */
            long shown = t.Up >= 0 && !t.From.IsEmpty ? t.From.Keys.Min() : l.At;
            var w = new Writer { Line = l, Seen = t, Spell = Through, Where = On(() => S.InFunction(shown) ?? S.Short(shown)), Problem = Steer.Problem(G, l, kind, a => On(() => S.Study(a))) };
            if (w.Problem == null && (w.Sign = SpellCode(l)) == null)
                w.Problem = "This code can't be told apart from other code, so it wouldn't be found again.";
            if (same?.Contains(at) == true && start != 0)
            {
                w.Source = Copies.Source(Pseudo.Of(G, st, start, On(() => S.Known(start))), G, l.At, at, same, to => Study(to) is { } s2 && s2.Function(to).start == to ? Pseudo.Of(G, s2, to, On(() => S.Known(to))) : On(() => S.FunctionMade(to, true)?.start) is { } made && made == to ? Pseudo.Of(G, null, to, On(() => S.Known(to))) : null);
            }
            return w;
        }

        /// <summary>The line with those who called it, when it serves more numbers than this one: {"48 89 01", 0, up=0, from={"..."}}.</summary>
        string Through(Writer w)
        {
            if (w.Sign == null || w.Seen is not { Up: >= 0 } t)
                return w.Sign;
            var from = t.From.Keys.OrderBy(x => x).Select(x => SpellCode(new(x, 0))).Where(x => x != null).ToList();
            if (from.Count == 0)
                return w.Sign;
            var line = w.Sign.StartsWith('{') ? w.Sign[1..^1] : w.Sign + ", 0";
            return $"{{{line}, up={t.Up}, from={{{string.Join(", ", from)}}}}}";
        }
        /// <summary>From a value to a cheat in one go: watches what writes it while the game changes it, and puts the cheat there.</summary>
        string SteerNow(Args a, string name)
        {
            double Part(string n) => a.Str(n) is not { } s ? 1 : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : throw new ArgumentException($"{n} is how many times as much counts: 0 is nothing, 1 as ever, 5 five times.");
            bool all = a.Yes("everyone");
            var share = new Share(Part("lose"), Part("gain"), Part("others_lose"), Part("others_gain"), all);
            if (share is { Lose: 1, Gain: 1, OthersLose: 1, OthersGain: 1 })
                throw new ArgumentException("Say what should change: lose=0 for never going down, gain=5 for five times as much.");
            var text = a.Must("at");
            var k = On(() => S.Kept.FirstOrDefault(x => x.Name.Equals(text, StringComparison.OrdinalIgnoreCase)));
            int many = On(() => S.Kept.Count);
            if (k == null)
            {
                var (at, f) = Place(text);
                var kind = a.Str("type") is { } t ? KindOf(t, Kind.Float) : f?.Kind ?? throw new ArgumentException("Say its type, for example type=float.");
                k = On(() => S.Keep(at, kind, 0, name + " value"));
            }
            bool own = On(() => S.Kept.Count) > many;
            try
            {
                if (k.Code is { Even: false })
                    throw new ArgumentException("It is stored scrambled, so only holding it works.");
                if (On(() => S.Scripts.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
                    throw new ArgumentException($"There is already a script named {name}.");
                int s = Math.Clamp(a.Int("seconds", 10), 0, 120);
                var l = new List<Writer>();
                if (s > 0)
                {
                    bool had = S.Debugger?.Attached == true;
                    var d = On(S.Debug);
                    var p = d.Add(k.At, k.Length, Watch.Write);
                    try
                    {
                        var c = System.Diagnostics.Stopwatch.StartNew();
                        while (c.Elapsed.TotalSeconds < s)
                        {
                            System.Threading.Thread.Sleep(50);
                            if (!p.Touches.IsEmpty && c.Elapsed.TotalSeconds > Math.Min(s, 3))
                                break;
                        }
                        var same = On(() => S.Scanner?.Started == true ? S.Scanner.Take(300).Select(h => h.At).ToHashSet() : null);
                        l = p.Touches.Values.Select(t => { var w = WriterOf(t, k.At, k.Kind, same); w.Count = t.Count; return w; }).ToList();
                    }
                    finally { d.Remove(p); if (!had) On(S.StopDebug); }
                    if (l.Count == 0)
                        throw new InvalidOperationException($"Nothing changed it in {s} seconds. Make it happen in the game meanwhile, or use seconds=0 to do without the code.");
                }
                if (l.FirstOrDefault(w => w.Source != 0) is { } copy)
                    throw new ArgumentException($"{k.Name} is only a copy: {copy.Where} works it out from {copy.Source:X} each time, so a cheat on it wouldn't last. Use at={copy.Source:X} instead.");
                var good = l.Where(w => w.Problem == null).ToList();
                var line = share.Line(k.Name, good.Select(w => w.Spelled));
                var seen = string.Concat(l.Select(w => $"\n{w.Where}  {w.Count}x{(w.Problem == null ? "" : "  not used: " + w.Problem)}"));
                var o = new System.Text.Json.Nodes.JsonObject { ["do"] = "make", ["name"] = name, ["line"] = line };
                return CheatsOf(new Args(o)) + (good.Count > 0 ? $" It sits in {good.Count} place{(good.Count == 1 ? "" : "s")} that write{(good.Count == 1 ? "s" : "")} the number." : " It looks at the number 20 times a second, because no code was usable.") + "\n" + line + seen;
            }
            catch when (own) { On(() => S.Drop(k)); throw; }
        }

        /// <summary>A line of code written so that it is found again: by its bytes when it lies in one of the game's files, else by the function it is in. Null when neither works.</summary>
        public string SpellCode(Steer.Line l)
        {
            var p = G;
            string text;
            if (On(() => S.ModuleAt(l.At)) is { } m)
            {
                if (Code.Signature(p, m, l.At) is not { } sign)
                    return null;
                text = m.Base == p.Main.Base ? l.Into == 0 ? Share.Q(sign) : $"{{{Share.Q(sign)}, {l.Into}}}" : $"{{{Share.Q(sign)}, {l.Into}, {Share.Q(m.Name)}}}";
            }
            else
            {
                if (S.Shapes?.Engine is not { } e || S.FunctionMade(l.At, true) is not { } f || e.MethodAt(f.start) is not { } x)
                    return null;
                var i = Code.Decode(p, l.At, 1).FirstOrDefault();
                if (i.Length == 0)
                    return null;
                var way = $"{x.Owner}.{x.Name}+{l.At - f.start:X} {string.Join(" ", p.Read(l.At, i.Length).Select(b => b.ToString("X2")))}";
                text = l.Into == 0 ? Share.Q(way) : $"{{{Share.Q(way)}, {l.Into}}}";
                try
                {
                    if (Spelled(way, null).At != l.At)
                        return null;
                }
                catch (Exception q) when (Known(q)) { return null; } /* one of several functions with that name */
            }
            return text;
        }
        /// <summary>Where such a line is now. Code that .NET made again may have moved a little inside its function: there it is known by its own bytes.</summary>
        Steer.Line Spelled(string sign, string file, int into = 0)
        {
            var p = G;
            if (Regex.Match(sign, @"^(.*[^\s+])\+([0-9A-Fa-f]+)((?: [0-9A-Fa-f]{2})+)$") is { Success: true } f)
            {
                var m = Method(f.Groups[1].Value);
                long from = CodeOf(m), at = from + Convert.ToInt64(f.Groups[2].Value, 16);
                var want = Convert.FromHexString(f.Groups[3].Value.Replace(" ", ""));
                if (p.TryRead(at, want.Length, out var b) && b.SequenceEqual(want))
                    return new(at, into);
                var end = Code.Function(p, from).end;
                var l = Code.Decode(p, from, 20000, (int)Math.Clamp(end - from, 0, 0x20000)).Where(i => i.Length == want.Length && p.TryRead((long)i.IP, want.Length, out var c) && c.SequenceEqual(want)).ToList();
                return l.Count == 1 ? new((long)l[0].IP, into) : throw new InvalidOperationException($"{m.Owner}.{m.Name} has changed: this is another version of the game, or it is changed already.");
            }
            if (Sig(sign) is { } bad)
                throw new ArgumentException(bad);
            var d = file == null ? p.Main : p.Mod(file) ?? throw new ArgumentException($"The game has no file {file}.");
            long found = Lore.Find(p, d, sign);
            return found != 0 ? new(found, into) : throw new InvalidOperationException("The code that writes this number isn't there: this is another version of the game, or another cheat has changed it. Make the cheat again from its value.");
        }

        readonly record struct Written_(string Sign, int Into, string File)
        {
            public List<Written_> From
            {
                get; init;
            }
            public int Up
            {
                get; init;
            }
        }
        /// <summary>steer{"Health", lose=0, others_lose=10, at={"F3 0F 11 41 0C"}}: how much of every change to a number counts, decided where the game writes it.</summary>
        void SteerWord(Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn) => fn("steer", a =>
        {
            var t = a.Count > 0 && a[0].Type == Moon.DataType.Table ? a[0].Table : throw new ArgumentException("steer takes braces: steer{\"Health\", lose=0, at={\"...\"}}.");
            var place = t.Get(1).Type == Moon.DataType.String ? t.Get(1).String : throw new ArgumentException("The value is missing.");
            foreach (var k in t.Keys.Where(k => k.Type == Moon.DataType.String && k.String is not ("lose" or "gain" or "others_lose" or "others_gain" or "everyone" or "at")))
                throw new ArgumentException($"steer has no {k.String}. There are lose, gain, others_lose, others_gain, everyone and at.");
            double Of(string n) => t.Get(n) is var v && v.IsNil() ? 1 : v.Type == Moon.DataType.Number && v.Number is >= 0 and <= 1e9 ? v.Number : throw new ArgumentException($"{n} is how many times as much counts: 0 is nothing, 1 as ever, 5 five times.");
            bool all = t.Get("everyone").CastToBool();
            var share = new Share(Of("lose"), Of("gain"), all ? Of("lose") : Of("others_lose"), all ? Of("gain") : Of("others_gain"), all);
            var spelled = t.Get("at").Type == Moon.DataType.Table ? t.Get("at").Table.Values.Select(v => Code_(v) with
            {
                From = v.Type == Moon.DataType.Table && v.Table.Get("from") is { Type: Moon.DataType.Table } by ? by.Table.Values.Select(Code_).ToList() : null,
                Up = v.Type == Moon.DataType.Table && (v.Table.Get("up").CastToNumber() is >= 0 and < 0x1000) ? (int)v.Table.Get("up").CastToNumber().Value : 0
            }).ToList() : new();
            static Written_ Code_(Moon.DynValue v) => v.Type == Moon.DataType.String ? new(v.String, 0, null) : v.Type == Moon.DataType.Table ? new(v.Table.Get(1).CastToString() ?? "", (int)(v.Table.Get(2).CastToNumber() ?? 0), v.Table.Get(3).CastToString()) : throw new ArgumentException("at is a list of places in the code.");
            if (spelled.Count == 0 && !all && (share.OthersLose != 1 || share.OthersGain != 1))
                throw new ArgumentException("at is missing: only the code that writes the number knows about others. Make a cheat finds it for you.");
            var p = G;
            Kept Mine() => On(() => S.Kept.FirstOrDefault(k => k.Name == place));
            (long at, Kind kind) Now()
            {
                if (Mine() is { } k)
                    return k.Code is { Even: false } ? throw new ArgumentException($"{place} is stored scrambled, so what the game writes isn't the number. Its lock in Values can hold it.") : (k.At, k.Kind);
                try
                {
                    var (at, f) = j.Lead(place);
                    return (at, f?.Kind ?? Kind.Int32);
                }
                catch (Exception x) when (x is InvalidOperationException or BadAddress) { return (0, Kind.Auto); }
            }
            var (first, kind) = Now();
            if (kind == Kind.Auto)
                throw new InvalidOperationException($"{place} isn't there right now. Try again while you play.");
            List<Steer.Line> Lines() => spelled.Select(s => Spelled(s.Sign, s.File, s.Into) with { Up = s.Up, From = s.From?.Select(x => Spelled(x.Sign, x.File).At).ToArray() }).ToList();
            var e = S.Shapes?.Engine;
            // an interpreter writes every number of the game with the same code: there only the same number of others may count as theirs
            bool split = !all && (share.OthersLose != 1 || share.OthersGain != 1), only = e?.Interprets == true && (split || all), judged = !split || only;
            var theirs = (lose: share.OthersLose, gain: share.OthersGain);
            if (only && spelled.Count > 0 && e.Same(first) == null)
                throw new InvalidOperationException($"All numbers of this game are written by the same code, and PCEngine can't tell which of them are others' {place}. Choose that everyone else stays as they are.");
            Steer s = null;
            Session.Steered shown = null;
            System.Threading.Tasks.Task looking = null;
            /* who else came by: when it was another kind of number, this code serves everything, and what others lose must not be more of that */
            void Judge(Steer at, long mine)
            {
                if (only)
                {
                    if (e.Same(mine) is { } l)
                        at.Others(l);
                    return;
                }
                string Called(long a) => Owners.Of(S.Shapes, p, a)?.Field is { } f ? Cheats.Nice(f) : null;
                if (judged || Called(mine) is not { } name)
                {
                    if (!judged)
                        at.Take(share.Lose, share.Gain, theirs.lose, theirs.gain);
                    judged = true;
                    return;
                }
                var seen = at.Lately.Select(Called).Where(x => x != null).Distinct().ToList();
                if (seen.FirstOrDefault(x => x != name) is { } other)
                {
                    judged = true;
                    theirs = (1, 1);
                    at.Take(share.Lose, share.Gain, 1, 1);
                    if (shown is { } to)
                        to.Note = $"The same code also changes other numbers, like {other}, so everyone else stays as they are.";
                }
                else if (at.Lately.Count > 0)
                    at.Take(share.Lose, share.Gain, theirs.lose, theirs.gain); /* and it goes on being looked at */
            }
            List<Steer.Line> put = null;
            void Put()
            {
                if (spelled.Count == 0)
                {
                    if (shown == null)
                    {
                        shown = new()
                        {
                            Place = place
                        };
                        On(() => S.Steering.Add(shown));
                    }
                    return;
                } /* without the code: every change is looked at once it has happened */
                var now = Lines();
                if (put != null && now.SequenceEqual(put))
                    return;
                s?.Set(false);
                if (shown != null)
                    On(() => S.Steering.Remove(shown));
                s = null;
                var made = new Steer(p, now, kind, at => On(() => S.Study(at)), only);
                if (On(() => S.Changes.Any(c => made.Meets(c.At, c.Length))))
                    throw new InvalidOperationException("The code that writes this number is already changed. Put that back first.");
                made.Take(share.Lose, share.Gain, judged ? theirs.lose : 1, judged ? theirs.gain : 1);
                made.Mine(first);
                if (only)
                    Judge(made, first);
                made.Set(true);
                s = made;
                put = now;
                shown = new()
                {
                    Place = place,
                    At = made,
                    Missed = shown?.Missed ?? 0
                };
                On(() => S.Steering.Add(shown));
            }
            bool Taken() => On(() => S.Steering.Any(x => x.Place == place));
            for (int i = 0; i < 30 && Taken(); i++)
                Thread.Sleep(50); /* one that was switched off a moment ago is still letting go */
            if (Taken())
                throw new InvalidOperationException($"Another cheat already decides about {place}. Switch that one off first, or set both things in one.");
            Put();
            j.Proof.Code("The game changed it {0}, and the cheat decided how much of that counts.", () => s is { } now ? now.Seen.mine + now.Seen.others : 0);
            // code nobody has seen may change it too. What never goes down, or never changes, is put back when that happens
            double? last = null;
            long where = 0;
            var next = DateTime.UtcNow.AddSeconds(1);
            var look = DateTime.UtcNow;
            var number = new Field { Name = place, Kind = kind };
            j.Each(() =>
            {
                try
                {
                    if (DateTime.UtcNow > next)
                    {
                        next = DateTime.UtcNow.AddSeconds(1);
                        if (S.Shapes?.Engine is { Moves: true })
                            Put();
                    }
                    if (shown == null)
                        return;
                    long at = Now().at;
                    if (at != where)
                    {
                        where = at;
                        last = null;
                        s?.Mine(at);
                    }
                    if (at == 0)
                        return;
                    if (s is { } now && (only || !judged) && looking?.IsCompleted != false && DateTime.UtcNow > look)
                    {
                        look = DateTime.UtcNow.AddMilliseconds(only ? 500 : 200);
                        looking = System.Threading.Tasks.Task.Run(() => { try { Judge(now, at); } catch (Exception x) when (x is BadAddress or InvalidOperationException) { } });
                    }
                    double v = j.Get(at, number);
                    if (last is { } was && v != was && (v < was ? share.Lose : share.Gain) is var part && (part == 0 || s == null && part != 1 && !(part > 1 && was == 0)))
                    {
                        double to = was + (v - was) * part;
                        if (to < 0 && v >= 0)
                            to = 0;
                        to = Jobs.Rounded(number, to);
                        j.Set(at, number, to, true);
                        v = to;
                        shown.Missed++;
                    }
                    last = v;
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException) { }
            });
            j.Restore(() => { s?.Set(false); On(() => S.Steering.Remove(shown)); });
            return Moon.DynValue.Nil;
        });
    }
}
