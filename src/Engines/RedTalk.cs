using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>Single lines of REDscript, run in the game: calls, fields and sums.</summary>
    public sealed partial class RedView
    {
        /// <summary>What a piece of a line stands for: its text, and where it lies when it is more than a number or a word.</summary>
        sealed class Got
        {
            public string Text; public long At, Type; public ClassInfo Class; /* whom the player plays: the game asks for them in several ways */ public bool You; /* it can be written: by its type, or as this field */ public bool Kept; public Field Field;
        }
        public string Talk(string code, long it)
        {
            var o = new List<string>();
            foreach (var line in Regex.Replace(code.Replace("\r", ""), @"(?m)^\s*//.*$", "").Split('\n').SelectMany(Lines).Where(l => l != ""))
                o.Add(new Talker(this, line, it).Run());
            return string.Join("\n", o);
            static IEnumerable<string> Lines(string l)
            {
                bool said = false;
                int from = 0;
                for (int i = 0; i < l.Length; i++)
                    if (l[i] == '"')
                        said = !said;
                    else if (l[i] == ';' && !said)
                    {
                        yield return l[from..i].Trim();
                        from = i + 1;
                    }
                yield return l[from..].Trim();
            }
        }
        public long Meant(string answer)
        {
            var a = Regex.Match(answer ?? "", @"(?:^|\n)([0-9A-F]{6,16})$") is { Success: true } m ? Address(m.Groups[1].Value) : 0;
            try
            {
                return a != 0 && ClassAt(a) != 0 ? a : 0;
            }
            catch (BadAddress) { return 0; }
        }

        sealed class Talker
        {
            readonly RedView v; readonly string t; readonly long it; int i; public Talker(RedView v, string t, long it)
            {
                this.v = v;
                this.t = t;
                this.it = it;
            }
            FormatException No(string why) => new(why + (i < t.Length ? $" It is at \"{(t.Length - i > 30 ? t[i..(i + 30)] + "\u2026" : t[i..])}\"." : "")); void Skip()
            {
                while (i < t.Length && char.IsWhiteSpace(t[i]))
                    i++;
            }
            bool Next(string s)
            {
                Skip();
                if (string.CompareOrdinal(t, i, s, 0, s.Length) != 0)
                    return false;
                i += s.Length;
                return true;
            }
            string Word()
            {
                Skip();
                int a = i;
                while (i < t.Length && (char.IsLetterOrDigit(t[i]) || t[i] == '_'))
                    i++;
                return t[a..i];
            }
            public string Run()
            {
                Next("return ");
                var x = Sum(0);
                Skip();
                if (i < t.Length && t[i] == '=' && !(i + 1 < t.Length && t[i + 1] == '='))
                {
                    i++;
                    if (!x.Kept)
                        throw No("Only a field can be given a value.");
                    var y = Sum(0);
                    Done();
                    Put(x, y);
                    return x.Field == null ? Tell(Read(x.At, x.Type)) : v.Shown_(x.Field, x.At, 0);
                }
                Done();
                return x.Class != null ? $"{x.Class.Name} is a class. {x.Class.Name}.Function() calls one of its functions." : Tell(x);
            }
            void Done()
            {
                Skip();
                if (i < t.Length)
                    throw No("This can't be understood here.");
            }
            static string Tell(Got x) => x.Text;
            void Put(Got x, Got y)
            {
                if (x.Field is { } f)
                {
                    if (f.Kind is Kind.Pointer or Kind.Auto or Kind.Bytes)
                        throw new NotSupportedException($"{f.Name} holds something of the game, which can't be put there from here.");
                    var raw = f.Type == "System.Boolean" ? Values.Yes(y.Text) is { } yes ? new[] { (byte)(yes ? 1 : 0) } : null : f.Names != 0 && v.Valued(f.Names, y.Text.Trim('"')) is { } n ? BitConverter.GetBytes(n)[..Values.Size(f.Kind, 8)] : Values.Parse(f.Kind, y.Text, 8);
                    v.p.Write(x.At, raw ?? throw new ArgumentException($"{f.Name} can't be {y.Text}."));
                    return;
                }
                var ty = v.Type(x.Type);
                if (ty.Sort is Sort.Handle or Sort.Weak or Sort.Pointer or Sort.Array or Sort.Ref || ty.Name is "String" or "Variant")
                    throw new NotSupportedException($"A field of type {v.Written(x.Type)} can't be given a value from here, because the game keeps count of what it holds. A function of the game may do it.");
                var b = v.Give(ty, y.Text, "The value");
                v.p.Write(x.At, b[..ty.Size]);
            }
            Got Read(long at, long type)
            {
                var ty = v.Type(type);
                var s = v.Tell(ty, at, 0) ?? $"{ty.Size} bytes at {at:X}";
                return new()
                {
                    Text = s,
                    At = at,
                    Type = type,
                    Kept = true
                };
            }

            static readonly string[][] order = { new[] { "||" }, new[] { "&&" }, new[] { "==", "!=" }, new[] { "<=", ">=", "<", ">" }, new[] { "+", "-" }, new[] { "*", "/", "%" } };
            Got Sum(int level)
            {
                if (level == order.Length)
                    return One();
                var a = Sum(level + 1);
                while (true)
                {
                    Skip();
                    if (order[level].FirstOrDefault(s => string.CompareOrdinal(t, i, s, 0, s.Length) == 0) is not { } op)
                        return a;
                    i += op.Length;
                    var b = Sum(level + 1);
                    var no = CultureInfo.InvariantCulture;
                    bool N(Got s, out double d) => double.TryParse(s.Text, NumberStyles.Float, no, out d);
                    if (op is "||" or "&&")
                    {
                        if (a.Text is not ("true" or "false") || b.Text is not ("true" or "false"))
                            throw No($"{op} goes between two answers that are true or false.");
                        a = new()
                        {
                            Text = (op == "||" ? a.Text == "true" || b.Text == "true" : a.Text == "true" && b.Text == "true") ? "true" : "false"
                        };
                        continue;
                    }
                    bool nums = N(a, out var x) & N(b, out var y);
                    if (op is "==" or "!=")
                    {
                        a = new()
                        {
                            Text = ((nums ? x == y : a.Text.Trim('"') == b.Text.Trim('"')) == (op == "==")) ? "true" : "false"
                        };
                        continue;
                    }
                    if (!nums)
                    {
                        if (op == "+" && (a.Text.StartsWith('"') || b.Text.StartsWith('"')))
                        {
                            a = new()
                            {
                                Text = "\"" + a.Text.Trim('"') + b.Text.Trim('"') + "\""
                            };
                            continue;
                        }
                        throw No($"{op} goes between two numbers.");
                    }
                    if (op is "/" or "%" && y == 0)
                        throw No("That divides by 0.");
                    bool whole = !a.Text.Contains('.') && !b.Text.Contains('.');
                    double r = op switch
                    {
                        "+" => x + y,
                        "-" => x - y,
                        "*" => x * y,
                        "/" => whole ? Math.Truncate(x / y) : x / y,
                        "%" => x % y,
                        _ => 0
                    };
                    a = new()
                    {
                        Text = op switch
                        {
                            "<" => x < y ? "true" : "false",
                            ">" => x > y ? "true" : "false",
                            "<=" => x <= y ? "true" : "false",
                            ">=" => x >= y ? "true" : "false",
                            _ => r.ToString("R", no)
                        }
                    };
                }
            }
            /// <summary>A value with everything that hangs on it: .field, .Function(…), [2].</summary>
            Got One()
            {
                Skip();
                if (Next("!"))
                {
                    var x = One();
                    return new()
                    {
                        Text = x.Text == "true" ? "false" : x.Text == "false" ? "true" : throw No("! goes in front of something that is true or false.")
                    };
                }
                if (i + 1 < t.Length && t[i] == '-' && !char.IsDigit(t[i + 1]))
                {
                    i++;
                    var x = One();
                    return new()
                    {
                        Text = x.Text.StartsWith('-') ? x.Text[1..] : "-" + x.Text
                    };
                }
                var a = Start();
                while (true)
                {
                    if (Next("."))
                    {
                        var n = Word();
                        if (n == "")
                            throw No("A name is missing.");
                        if (Next("("))
                            a = Call(a, n, Given());
                        else
                            a = Part(a, n);
                        continue;
                    }
                    if (Next("["))
                    {
                        var n = Sum(0);
                        if (!Next("]"))
                            throw No("] is missing.");
                        var h = a.Type == 0 ? null : v.Holds(a.At, new Field { Prop = a.Type });
                        if (h == null)
                            throw No("Only a list has numbers behind it.");
                        if (!int.TryParse(n.Text, out int k) || k < 0 || k >= h.Count)
                            throw No($"This list has {h.Count} entries, counted from 0.");
                        a = Read(h.First + k * h.Size, v.Type(a.Type).Of);
                        continue;
                    }
                    Skip();
                    if (string.CompareOrdinal(t, i, "as ", 0, 3) == 0)
                    {
                        i += 3;
                        Word();
                        continue;
                    }
                    return a; // what an object is, it knows by itself
                }
            }
            List<string> Given()
            {
                var l = new List<string>();
                if (Next(")"))
                    return l;
                do
                {
                    Skip();
                    l.Add(t[i] == ',' || t[i] == ')' ? "" : Whole(Sum(0)));
                } while (Next(","));
                return Next(")") ? l : throw No(") is missing.");
            }
            /// <summary>How a value is handed on: things made of several numbers by where they lie.</summary>
            string Whole(Got x) => x.Class != null ? throw No($"{x.Class.Name} is a class, not a value.") : x.You ? "you" : x.Type != 0 && x.At != 0 && v.Type(x.Type).Sort == Sort.Class ? "@" + x.At.ToString("X") : x.Text;
            Got Start()
            {
                Skip();
                if (i >= t.Length)
                    throw No("Something is missing at the end.");
                char c = t[i];
                if (c is 'n' or 't' && i + 1 < t.Length && t[i + 1] == '"')
                {
                    i++;
                    c = '"';
                }
                if (c == '"')
                {
                    int a = i++;
                    while (i < t.Length && t[i] != '"')
                        i++;
                    if (i >= t.Length)
                        throw No("The text has no end.");
                    return new()
                    {
                        Text = t[a..++i]
                    };
                }
                if (char.IsDigit(c) || c == '-')
                {
                    var m = Regex.Match(t[i..], @"^-?(0x[0-9a-fA-F]+|[0-9]+(\.\d+)?([eE][-+]?\d+)?)[a-z]?(?!\w)");
                    if (m.Success)
                    {
                        i += m.Length;
                        var s = m.Value;
                        if (s.StartsWith("0x"))
                            return Thing(Address(s)) ?? new()
                            {
                                Text = Convert.ToUInt64(s[2..], 16).ToString()
                            };
                        return new()
                        {
                            Text = s.TrimEnd('u', 'l', 'd', 'f')
                        };
                    }
                }
                if (c == '[')
                {
                    int a = i, deep = 0;
                    bool said = false;
                    do
                    {
                        if (t[i] == '"')
                            said = !said;
                        else if (!said)
                            deep += t[i] == '[' ? 1 : t[i] == ']' ? -1 : 0;
                        i++;
                    } while (deep > 0 && i < t.Length);
                    return new()
                    {
                        Text = t[a..i]
                    };
                }
                if (Next("("))
                {
                    var x = Sum(0);
                    if (Next(")"))
                        return x;
                    if (Next(","))
                    {
                        var l = new List<string> { Whole(x) };
                        do
                            l.Add(Whole(Sum(0)));
                        while (Next(","));
                        if (Next(")"))
                            return new()
                            {
                                Text = "(" + string.Join(", ", l) + ")"
                            };
                    }
                    throw No(") is missing.");
                }
                int from = i;
                var w = Word();
                if (w == "")
                    throw No("This can't be understood.");
                if (w is "true" or "false" or "null" or "_")
                    return new()
                    {
                        Text = w == "_" ? "" : w
                    };
                if (w == "new")
                {
                    Word();
                    if (!Next("("))
                        throw No("( is missing.");
                    return new()
                    {
                        Text = "(" + string.Join(", ", Given()) + ")"
                    };
                }
                if (w is "it" or "this")
                    return it != 0 && v.ClassAt(it) != 0 ? Thing(it) : throw No("\"it\" is the object open in Object, and there is none right now.");
                if (w is "you" or "player")
                {
                    var me = Thing(v.You()) ?? throw new InvalidOperationException("You aren't in the game yet. Load a save, then try again.");
                    me.You = true;
                    return me;
                }
                if (Next("("))
                    return Do(v.MethodNamed(w) ?? throw No($"The game has no function {w} that belongs to no class."), 0, Given());
                if (w.Length >= 8 && w.Any(char.IsDigit) && Address(w) is var o and not 0 && Thing(o) is { } there)
                    return there;
                long id;
                lock (v.gate)
                    id = v.byName.GetValueOrDefault(w);
                if (id != 0)
                    return new()
                    {
                        Class = v.Get(id),
                        Text = w
                    };
                if (v.Roots().FirstOrDefault(r => r.name.Equals(w, StringComparison.OrdinalIgnoreCase)) is { at: not 0 } root)
                    return Thing(root.at);
                if (v.listed.Keys.FirstOrDefault(k => v.Type(k).Shown == w || v.Type(k).Name == w) is var list and not 0 && Next("."))
                    return new()
                    {
                        Text = Word()
                    };
                if (Regex.Match(t[from..], @"^\w+(\.\w+)+") is { Success: true } dots)
                    for (var n = dots.Value; n.Contains('.'); n = n[..n.LastIndexOf('.')])
                        if (v.EntryAt(n) is var entry and not 0)
                        {
                            i = from + n.Length;
                            return Thing(entry);
                        }
                i = from;
                throw No($"The game has nothing named {w}.");
            }
            Got Thing(long at)
            {
                at = v.Behind(at);
                return at != 0 && v.ClassAt(at) != 0 ? new()
                {
                    Text = at.ToString("X"),
                    At = at
                } : null;
            }
            Got Object(Got a) => a.Class == null && (a.Type == 0 || v.Type(a.Type).Sort is Sort.Handle or Sort.Weak or Sort.Pointer or Sort.Ref) ? Thing(Address(a.Text)) : null;
            Got Part(Got a, string n)
            {
                if (a.Class is { } c)
                {
                    if (v.Words(c.Id) is { Count: > 0 } ws && ws.ContainsValue(n))
                        return new()
                        {
                            Text = n
                        };
                    throw No($"{c.Name} is a class. Put an object in front of the dot, or call a function of it: {c.Name}.Function().");
                }
                var o = Object(a);
                long at = o?.At ?? a.At, cls = o != null ? v.ClassAt(o.At) : a.Type != 0 && v.Type(a.Type).Sort == Sort.Class ? a.Type : 0;
                if (cls == 0)
                    throw No(a.Text == "null" ? $"There is nothing to read {n} from: it is null." : $"{a.Text} has no fields.");
                var f = v.Get(cls)?.Fields.FirstOrDefault(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && !f.Static) ?? throw No($"{v.Get(cls)?.Name} has no field {n}. A function needs brackets: {n}().");
                if (o != null)
                    at = v.Home(at);
                long from = f.Where != null ? f.Where(at) : f.Via == 0 ? at : v.Ptr(at + f.Via);
                if (from == 0)
                    throw No($"{n} isn't there right now.");
                if (f.Prop != 0)
                    return Read(from + f.Offset, f.Prop);
                return new()
                {
                    At = from + f.Offset,
                    Field = f,
                    Kept = true,
                    Text = v.Shown_(f, from + f.Offset, 0) ?? throw No($"{n} can't be read as text.")
                };
            }
            Got Call(Got a, string n, List<string> given)
            {
                if (a.Class is { } c)
                {
                    var m = v.MethodNamed(c.Name + "." + n) ?? throw No($"{c.Name} has no function {n}.");
                    long on = 0;
                    if (!m.Static)
                    {
                        on = v.Roots().FirstOrDefault(r => v.Is(Bare(v.ClassAt(r.at)), c.Name)).at;
                        if (on == 0 && v.You() is var me and not 0 && v.Is(Bare(v.ClassAt(me)), c.Name))
                            on = me;
                        if (on == 0)
                            on = v.Instances(c.Id, 1).FirstOrDefault();
                        if (on == 0)
                            throw new InvalidOperationException($"There is no {c.Name} right now.");
                    }
                    return Do(m, on, given);
                }
                var o = Object(a) ?? throw No(a.Text == "null" ? $"There is nothing to call {n} on: it is null." : $"{a.Text} has no functions.");
                var name = v.NameAt(o.At);
                return Do(v.MethodNamed(name + "." + n) ?? throw No($"{name} has no function {n}."), o.At, given);
            }
            Got Do(GameMethod m, long on, List<string> given)
            {
                var (said, at) = v.Best(m, on, given);
                long r = v.Ptr(m.Id + 0x18), type = r == 0 ? 0 : v.Ptr(r);
                return new()
                {
                    Text = said,
                    At = type == 0 ? 0 : at,
                    Type = type
                };
            }
        }
    }
}
