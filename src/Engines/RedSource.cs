using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// The scripts of a REDengine game. They were compiled to small instructions that carry pointers to the functions and fields they use, so they read back as REDscript, the language modders of these games write.
    /// Numbers, texts, names, comparisons and arithmetic can be changed, and lines switched off: the function gets new instructions beside the old ones and is led there, so a call that is under way ends in the old.
    /// What each instruction means: redscript (MIT, jac3km4).
    /// </summary>
    public sealed partial class RedView
    {
        const long Asked = 1L << 50; readonly List<string> asked = new(); public string Tongue => places.ContainsKey(FunctionsHash) ? "REDscript" : null; public string SourceWhy
        {
            get; private set;
        }
        enum What
        {
            Int, Real, Bool, Name, Entry, Text, Choice, Sign, Same, Line
        }
        /// <summary>A place in the text that can change: which instruction of which function it is.</summary>
        sealed class Spot
        {
            public int From, Size, Op; public What What; public Fnc In; public long Type;
        }
        sealed class Bit
        {
            public string Text; public Spot Spot;
        }
        /// <summary>A piece of an expression, and how strongly it holds together: 14 needs no brackets anywhere.</summary>
        sealed class Ex
        {
            public int Tight = 14; public readonly List<Bit> Bits = new(); public Ex Add(string t)
            {
                Bits.Add(new()
                {
                    Text = t
                });
                return this;
            }
            public Ex Add(Ex e)
            {
                Bits.AddRange(e.Bits);
                return this;
            }
            public Ex Held(Ex e, int least) => e.Tight < least ? Add("(").Add(e).Add(")") : Add(e);
        }
        sealed class Var
        {
            public long At, Type; public string Name; public long Flags;
        }
        sealed class Fnc
        {
            public long At, Owner, Back; public string Name, Full; public int Flags, File, Line; public Var[] Takes, Has; public bool Native => (Flags & 1) != 0; public bool Free => (Flags & 2) != 0;
        }
        /// <summary>What was changed in a function: the new texts by the instruction they stand for, and the instructions of lines that are off.</summary>
        sealed class Edit
        {
            public long Code, Now; public int Size; public byte[] Answer; public bool Old; public readonly Dictionary<int, (string text, Spot spot)> Says = new(); public readonly HashSet<int> Off = new();
        }
        readonly ConcurrentDictionary<long, Fnc> fncs = new(); readonly ConcurrentDictionary<long, Var> vars = new(); readonly Dictionary<long, Edit> edits = new();

        Var VarOf(long at) => vars.GetOrAdd(at, a => { var b = Get(a, 0x30); return new Var { At = a, Type = Q(b, 0), Name = Named((ulong)Q(b, 8)), Flags = Q(b, 0x28) }; });
        Fnc FncOf(long at) => fncs.GetOrAdd(at, a =>
        {
            var b = Get(a, 0xF8);
            long own = Q(b, 0xF0), r = Q(b, 0x18);
            var full = Named((ulong)Q(b, 8));
            var name = Named((ulong)Q(b, 0x10));
            int cut = name.IndexOf(';');
            return new Fnc { At = a, Flags = I(b, 0xA8), Owner = Belongs(a, own), Full = full, Name = cut > 0 ? name[..cut] : name, Back = r == 0 ? 0 : Ptr(r), File = I(b, 0x78), Line = I(b, 0x7C), Takes = List(a + 0x28).Select(VarOf).ToArray(), Has = List(a + 0x38).Select(VarOf).ToArray() };
        });
        string Written(long type)
        {
            if (type == 0)
                return "Void";
            var y = Type(type);
            return y.Sort switch
            {
                Sort.Handle => $"ref<{Written(y.Of)}>",
                Sort.Weak => $"wref<{Written(y.Of)}>",
                Sort.Array => $"array<{Written(y.Of)}>",
                Sort.Ref => $"script_ref<{Written(y.Of)}>",
                Sort.Static or Sort.Row or Sort.Fixed => $"[{Written(y.Of)}; {y.Count}]",
                Sort.Plain or Sort.Simple => y.Name,
                _ => y.Shown
            };
        }
        string Head(Fnc f)
        {
            bool On(int bit) => (f.Flags >> bit & 1) != 0;
            var b = new StringBuilder(f.Owner == 0 ? "" : On(7) ? "private " : On(8) ? "protected " : "public ");
            if (On(0))
                b.Append("native ");
            if (On(1) && f.Owner != 0)
                b.Append("static ");
            if (On(2))
                b.Append("final ");
            if (On(4))
                b.Append("exec ");
            if (On(13))
                b.Append("const ");
            if (On(14))
                b.Append("quest ");
            if (On(3))
                b.Append("cb ");
            return b.Append("func ").Append(f.Name).Append('(').Append(string.Join(", ", f.Takes.Select(v => ((v.Flags & 1 << 10) != 0 ? "opt " : "") + ((v.Flags & 1 << 9) != 0 ? "out " : "") + v.Name + ": " + Written(v.Type)))).Append(')').Append(f.Back == 0 ? "" : " -> " + Written(f.Back)).ToString();
        }
        string CallName(Fnc f) => f.Free ? (f.Owner != 0 ? Type(f.Owner).Shown + "." : f.Full.IndexOf("::") is > 0 and var i ? f.Full[..i] + "." : "") + f.Name : f.Name;

        // ---- instructions ----

        /// <summary>How many bytes follow each instruction's first one.</summary>
        static readonly byte[] sizes = Sizes(); static byte[] Sizes()
        {
            var o = new byte[104];
            Array.Fill(o, (byte)255);
            void Set(int n, params int[] ops)
            {
                foreach (int x in ops)
                    o[x] = (byte)n;
            }
            Set(0, 0, 1, 2, 3, 19, 20, 22, 23, 27, 30, 38, 39, 49, 50, 86, 87, 94, 95, 96, 97, 98, 99, 100, 101);
            Set(1, 4, 8);
            Set(2, 5, 9, 31, 32, 33, 41);
            Set(4, 6, 10, 12, 16, 29, 34);
            Set(8, 7, 11, 13, 14, 17, 18, 24, 25, 26, 40, 42, 43, 44, 45, 46, 47, 48, 91, 92, 93, 102, 103);
            for (int i = 52; i < 86; i++)
                o[i] = 8;
            Set(9, 35, 88, 89, 90);
            Set(10, 28);
            Set(14, 36, 37);
            Set(16, 15);
            Set(19, 21);
            return o;
        }
        static int Length(byte[] c, int i) => c[i] == 51 ? 6 + I(c, i + 1) : c[i] < 104 && sizes[c[i]] != 255 ? 1 + sizes[c[i]] : throw new FormatException($"instruction {c[i]} isn't known"); static short S(byte[] b, int at) => BitConverter.ToInt16(b, at);
        /// <summary>Where the distances of an instruction are kept, and what each is counted from.</summary>
        static IEnumerable<(int field, int from)> Ways(byte op)
        {
            if (op == 28)
                yield return (9, 11);
            else if (op is 29 or 34)
            {
                yield return (1, 3);
                yield return (3, 5);
            }
            else if (op is 31 or 32 or 33 or 36 or 37 or 41)
                yield return (1, 3);
        }
        static readonly string[] arrays = { "Clear", "Size", "Resize", "FindFirst", "FindFirst", "FindLast", "FindLast", "Contains", "Contains", "Count", "Count", "Push", "Pop", "Insert", "Remove", "Remove", "Grow", "Erase", "Erase", "Last", "", "Sort", "SortByPredicate" }; static readonly int[] arrayTakes = { 1, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 1, 3, 2, 2, 2, 2, 2, 1, 2, 1, 1 };
        static readonly Dictionary<string, (string sign, int tight)> signs = new() { ["OperatorAdd"] = ("+", 10), ["OperatorSubtract"] = ("-", 10), ["OperatorMultiply"] = ("*", 11), ["OperatorDivide"] = ("/", 11), ["OperatorModulo"] = ("%", 11), ["OperatorLess"] = ("<", 8), ["OperatorLessEqual"] = ("<=", 8), ["OperatorGreater"] = (">", 8), ["OperatorGreaterEqual"] = (">=", 8), ["OperatorEqual"] = ("==", 7), ["OperatorNotEqual"] = ("!=", 7), ["OperatorLogicAnd"] = ("&&", 3), ["OperatorLogicOr"] = ("||", 2), ["OperatorAnd"] = ("&", 6), ["OperatorOr"] = ("|", 4), ["OperatorXor"] = ("^", 5), ["OperatorAssignAdd"] = ("+=", 0), ["OperatorAssignSubtract"] = ("-=", 0), ["OperatorAssignMultiply"] = ("*=", 0), ["OperatorAssignDivide"] = ("/=", 0), ["OperatorAssignAnd"] = ("&=", 0), ["OperatorAssignOr"] = ("|=", 0) };

        /// <summary>Reads one function back.</summary>
        sealed class Reader
        {
            readonly RedView v; readonly Fnc f; readonly byte[] c; readonly Edit edit; int i; /* every statement that was written, to see that none is missing or there twice */ public readonly List<int> Seen = new(); public readonly List<(int deep, Ex text, Spot line)> Lines = new(); readonly HashSet<int> aims = new(); readonly HashSet<string> told = new(), early = new(); readonly HashSet<int> marks = new();
            public Reader(RedView v, Fnc f, byte[] c, Edit edit)
            {
                this.v = v;
                this.f = f;
                this.c = c;
                this.edit = edit;
            }
            Ex T(string s) => new Ex().Add(s); Ex Mark(int op, What part, string text, long type = 0)
            {
                if (edit != null && edit.Says.TryGetValue(op, out var x))
                    text = x.text;
                var e = new Ex();
                e.Bits.Add(new()
                {
                    Text = text,
                    Spot = new()
                    {
                        Op = op,
                        What = part,
                        In = f,
                        Type = type
                    }
                });
                if (text.StartsWith('-'))
                    e.Tight = 12;
                return e;
            }
            static string Real(double d, string s) => s.Contains('E') || s.Contains('.') || !double.IsFinite(d) ? s : s + ".0"; public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";

            /// <summary>One value. member: what stands after a dot, so whose it is was said already.</summary>
            Ex Value(bool member = false)
            {
                int at = i;
                byte op = c[i];
                i += Length(c, i);
                string own = member || f.Free ? "" : "this.";
                var no = CultureInfo.InvariantCulture;
                switch (op)
                {
                    case 0:
                        return T("");
                    case 1:
                    case 101:
                        return T("null");
                    case 2:
                        return Mark(at, What.Int, "1");
                    case 3:
                        return Mark(at, What.Int, "0");
                    case 4:
                        return Mark(at, What.Int, ((sbyte)c[at + 1]).ToString());
                    case 5:
                        return Mark(at, What.Int, S(c, at + 1).ToString());
                    case 6:
                        return Mark(at, What.Int, I(c, at + 1).ToString());
                    case 7:
                        return Mark(at, What.Int, Q(c, at + 1).ToString());
                    case 8:
                        return Mark(at, What.Int, c[at + 1].ToString());
                    case 9:
                        return Mark(at, What.Int, ((ushort)S(c, at + 1)).ToString());
                    case 10:
                        return Mark(at, What.Int, ((uint)I(c, at + 1)).ToString());
                    case 11:
                        return Mark(at, What.Int, ((ulong)Q(c, at + 1)).ToString());
                    case 12:
                        {
                            float x = BitConverter.ToSingle(c, at + 1);
                            return Mark(at, What.Real, Real(x, x.ToString("R", no)));
                        }
                    case 13:
                        {
                            double x = BitConverter.ToDouble(c, at + 1);
                            return Mark(at, What.Real, Real(x, x.ToString("R", no)));
                        }
                    case 14:
                        return Mark(at, What.Name, "n" + Quote(v.Named((ulong)Q(c, at + 1))));
                    case 17:
                        return Mark(at, What.Entry, "t" + Quote(v.EntryName(Q(c, at + 1))));
                    case 18:
                        return T($"r\"{(ulong)Q(c, at + 1):X}\"");
                    case 16:
                        return Mark(at, What.Text, Quote(v.TextNo(I(c, at + 1))));
                    case 19:
                        return Mark(at, What.Bool, "true");
                    case 20:
                        return Mark(at, What.Bool, "false");
                    case 15:
                        {
                            long t = Q(c, at + 1), x = Q(c, at + 9);
                            var y = v.Type(t);
                            return v.Word(t, x, y.Size) is { } w && !w.Contains(' ') ? T(y.Shown + ".").Add(Mark(at, What.Choice, w, t)) : T($"IntEnum<{y.Shown}>({x})");
                        }
                    case 22:
                        {
                            var a = Value();
                            var b = Value();
                            var e = new Ex { Tight = 0 };
                            return e.Add(a).Add(" = ").Add(b);
                        }
                    case 24:
                    case 25:
                        {
                            var x = v.VarOf(Q(c, at + 1));
                            if (op == 24 && !told.Contains(x.Name))
                                early.Add(x.Name);
                            return T(x.Name);
                        }
                    case 26:
                        return T(own + v.VarOf(Q(c, at + 1)).Name);
                    case 40:
                        {
                            var x = v.VarOf(Q(c, at + 1)).Name;
                            return new Ex().Held(Value(), 14).Add("." + x);
                        }
                    case 27:
                        return T("external");
                    case 50:
                        return T("this");
                    case 41:
                        {
                            var who = Value();
                            var e = new Ex().Held(who, 14).Add(".");
                            return e.Add(Value(true));
                        }
                    case 33:
                        return Value();
                    case 34:
                        {
                            var ask = Value();
                            var yes = Value();
                            var not = Value();
                            var e = new Ex { Tight = 1 };
                            return e.Held(ask, 2).Add(" ? ").Held(yes, 2).Add(" : ").Held(not, 1);
                        }
                    case 35:
                        {
                            var e = T("new " + v.Type(Q(c, at + 2)).Shown + "(");
                            for (int k = 0; k < c[at + 1]; k++)
                            {
                                if (k > 0)
                                    e.Add(", ");
                                e.Add(Value());
                            }
                            return e.Add(")");
                        }
                    case 48:
                        return T("new " + v.Type(Q(c, at + 1)).Shown + "()");
                    case 36:
                        {
                            var g = v.FncOf(Q(c, at + 5));
                            return Call(at, g, (g.Free || g.Owner == 0 ? "" : own != "" && g.Owner != f.Owner && (g.Flags & 4) == 0 && (!g.Native || g.Name == f.Name) ? "super." : own) + v.CallName(g));
                        } /* one that a class may replace, called without asking which one */
                    case 37:
                        return Call(at, null, own + v.Named((ulong)Q(c, at + 5)) is var nm && nm.IndexOf(';') is > 0 and var cut ? nm[..cut] : nm);
                    case 42:
                    case 43:
                    case 44:
                    case 45:
                    case 46:
                    case 47:
                        {
                            var a = Value();
                            var b = Value();
                            var e = new Ex { Tight = 7 };
                            return e.Held(a, 8).Add(" ").Add(Mark(at, What.Same, op < 45 ? "==" : "!=")).Add(" ").Held(b, 8);
                        }
                    case 86:
                    case 87:
                        return T("IsDefined(").Add(Value()).Add(")");
                    case 88:
                        return T("EnumInt(").Add(Value()).Add(")");
                    case 89:
                        return T($"IntEnum<{v.Type(Q(c, at + 1)).Shown}>(").Add(Value()).Add(")");
                    case 90:
                        {
                            var e = new Ex { Tight = 12 };
                            return e.Held(Value(), 12).Add(" as " + v.Type(Q(c, at + 1)).Shown);
                        }
                    case 91:
                        return T("ToString(").Add(Value()).Add(")");
                    case 92:
                        return T("ToVariant(").Add(Value()).Add(")");
                    case 93:
                        return T($"FromVariant<{v.Written(Q(c, at + 1))}>(").Add(Value()).Add(")");
                    case 94:
                    case 95:
                    case 96:
                    case 97:
                    case 98:
                        return T(new[] { "IsDefined", "VariantIsRef", "VariantIsArray", "VariantTypeName", "VariantToString" }[op - 94] + "(").Add(Value()).Add(")");
                    case 99:
                    case 100:
                    case 102:
                    case 103:
                        return Value(member); // the same thing held another way: the language does that by itself
                    case >= 52 and <= 85:
                        {
                            int k = op <= 74 ? op - 52 : op switch
                            {
                                75 => 1,
                                84 => 19,
                                85 => 20,
                                _ => op - 73
                            };
                            var a = Value();
                            if (k == 20)
                            {
                                var by = Value();
                                return new Ex().Held(a, 14).Add("[").Add(by).Add("]");
                            }
                            var e = T("Array" + arrays[k] + "(").Add(a);
                            for (int n = 1; n < arrayTakes[k]; n++)
                                e.Add(", ").Add(Value());
                            if (k == 22)
                            {
                                while (c[i] != 38)
                                    e.Add(", ").Add(Value());
                                i++;
                            }
                            return e.Add(")");
                        }
                    default:
                        throw new FormatException($"instruction {op} where a value goes");
                }
            }
            Ex Call(int at, Fnc g, string name)
            {
                var l = new List<Ex>();
                while (c[i] != 38)
                    l.Add(Value());
                i++;
                while (l.Count > 0 && l[^1].Bits.All(b => b.Text == ""))
                    l.RemoveAt(l.Count - 1); // what was left out
                if (g != null && g.Free && l.Count == 2 && signs.TryGetValue(g.Name, out var s))
                {
                    var e = new Ex { Tight = s.tight };
                    bool set = s.tight == 0;
                    return e.Held(l[0], set ? 1 : s.tight).Add(" ").Add(Mark(at, What.Sign, s.sign, g.At)).Add(" ").Held(l[1], set ? 1 : s.tight + 1);
                }
                if (g != null && g.Free && l.Count == 1 && g.Name is "OperatorLogicNot" or "OperatorNeg" or "OperatorBitNot")
                    return new Ex { Tight = 12 }.Add(g.Name switch
                    {
                        "OperatorLogicNot" => "!",
                        "OperatorNeg" => "-",
                        _ => "~"
                    }).Held(l[0], 13);
                var o = T(name + (g?.Name == "Cast" ? $"<{v.Written(g.Back)}>" : "") + "(");
                for (int k = 0; k < l.Count; k++)
                {
                    if (k > 0)
                        o.Add(", ");
                    if (l[k].Bits.All(b => b.Text == ""))
                        o.Add("_");
                    else
                        o.Add(l[k]);
                }
                return o.Add(")");
            }

            int Aim(int at) => at + 3 + S(c, at + 1); void Line(int deep, Ex e, int at = -1)
            {
                Lines.Add((deep, e, at < 0 ? null : new Spot { Op = at, What = What.Line, In = f }));
            }
            /// <summary>Statements from here to there. begin and end: where the loop or choice around them goes on and stops.</summary>
            void Block(int to, int deep, int again, int past)
            {
                while (i < to)
                {
                    if (aims.Contains(i) && marks.Add(i))
                        Line(deep - 1, T($"at_{i:X}:"));
                    int at = i;
                    byte op = c[i];
                    if (op is not (0 or 21 or 23 or 28 or 31 or 32 or 51))
                        Seen.Add(at);
                    switch (op)
                    {
                        case 0:
                        case 21:
                        case 23:
                        case 51:
                            i += Length(c, i);
                            continue;
                        case 49:
                            i++;
                            Line(deep, T("delete ").Add(Value()).Add(";"), at);
                            continue;
                        case 39:
                            {
                                i++;
                                var e = i < c.Length ? Value() : T("");
                                Line(deep, e.Bits.All(b => b.Text == "") ? T("return;") : T("return ").Add(e).Add(";"));
                                continue;
                            }
                        case 22:
                            {
                                i++;
                                bool plain = c[i] == 24;
                                long who = plain ? Q(c, i + 1) : 0;
                                var x = plain ? v.VarOf(who) : null;
                                bool first = plain && deep == 1 && !told.Contains(x.Name) && !early.Contains(x.Name);
                                Ex to_;
                                if (first)
                                {
                                    i += 9;
                                    to_ = T($"let {x.Name}: {v.Written(x.Type)}");
                                }
                                else
                                    to_ = Value();
                                var by = Value();
                                if (first)
                                {
                                    if (early.Contains(x.Name))
                                        to_ = T(x.Name);
                                    else
                                        told.Add(x.Name);
                                }
                                Line(deep, to_.Add(" = ").Add(by).Add(";"), at);
                                continue;
                            }
                        case 31:
                            {
                                int t = Aim(at);
                                i += 3;
                                if (t == i)
                                    continue;
                                Line(deep, T(t == past ? "break;" : t == again ? "continue;" : Jump(t)));
                                continue;
                            }
                        case 32:
                            If(at, to, deep, again, past, "");
                            continue;
                        case 28:
                            Choose(at, to, deep, again);
                            continue;
                        default:
                            Line(deep, Value().Add(";"), at);
                            continue;
                    }
                }
            }
            string Jump(int t)
            {
                aims.Add(t);
                return $"goto at_{t:X};";
            }
            void If(int at, int to, int deep, int again, int past, string lead)
            {
                Seen.Add(at);
                int end = Aim(at);
                i = at + 3;
                var ask = Value();
                if (end < i || end > to)
                {
                    Line(deep, T(lead + "if !(").Add(ask).Add(") { " + (end == past ? "break;" : Jump(end)) + " }"));
                    return;
                }
                int last = Tail(i, end);
                bool jumps = last >= 0;
                int t = jumps ? Aim(last) : 0;
                if (jumps && t == at)
                {
                    Line(deep, T("while ").Add(ask).Add(" {"));
                    Block(last, deep + 1, at, end);
                    i = end;
                    Line(deep, T("}"));
                    return;
                }
                bool other = jumps && t > end && t <= to && t != past && !Lands(i, last, end);
                Line(deep, T(lead + "if ").Add(ask).Add(" {"));
                Block(other ? last : end, deep + 1, again, past);
                i = end;
                if (!other)
                {
                    Line(deep, T("}"));
                    return;
                }
                if (c[end] == 32 && Whole(end, t))
                {
                    int from = Lines.Count;
                    If(end, t, deep, again, past, "} else ");
                    i = t;
                    return;
                }
                Line(deep, T("} else {"));
                Block(t, deep + 1, again, past);
                i = t;
                Line(deep, T("}"));
            }
            /// <summary>Whether one choice is all there is between two places, so it can stand behind an else.</summary>
            bool Whole(int at, int to)
            {
                int end = Aim(at);
                if (end == to)
                    return Tail(at, end) is var l && (l < 0 || Aim(l) != at);
                if (end < at || end > to)
                    return false;
                int last = Tail(at, end);
                return last >= 0 && Aim(last) == to && !Lands(at + 3, last, end);
            }
            /// <summary>Whether a choice between two places goes on at a third: then the jump in front of that is its own, and no else follows.</summary>
            bool Lands(int from, int to, int there)
            {
                for (int k = from; k < to; k += Length(c, k))
                    if (c[k] == 32 && Aim(k) == there)
                        return true;
                return false;
            }
            /// <summary>The jump that ends a stretch of instructions, -1 when something else does.</summary>
            int Tail(int from, int to)
            {
                int last = -1;
                for (int k = from; k < to; k += Length(c, k))
                    if (c[k] != 0)
                        last = k;
                return last >= 0 && c[last] == 31 ? last : -1;
            }
            /// <summary>The labels of a switch lead from one to the next in any order, several may share what they do, and the one for all others can stand between them.</summary>
            void Choose(int at, int to, int deep, int again)
            {
                Seen.Add(at);
                int k = at + 11 + S(c, at + 9);
                i = at + 11;
                var ask = Value();
                var cases = new List<(int label, int body)>();
                while (k < to && c[k] == 29 && cases.All(x => x.label != k))
                {
                    cases.Add((k, k + 5 + S(c, k + 3)));
                    k = Aim(k);
                }
                int rest = k < to && c[k] == 30 ? k : -1; /* a switch in a switch ends where the next case of the outer one stands */
                if (rest >= 0)
                    cases.Add((rest, rest + 1));
                var groups = cases.GroupBy(x => x.body).OrderBy(g => g.Key).ToList();
                int last = groups.Count == 0 ? i : groups[^1].Key, end = k;
                if (rest >= 0)
                {
                    int near = int.MaxValue;
                    for (int n = i; n < last; n += Length(c, n))
                        if (c[n] == 31 && Aim(n) is var t && t > last)
                            near = Math.Min(near, t);
                    if (near == int.MaxValue)
                    {
                        near = 0;
                        for (int n = last; n < to && (near == 0 || n < near); n += Length(c, n))
                            if (c[n] == 31 && Aim(n) is var t && t <= to)
                                near = Math.Max(near, t);
                        if (near == 0)
                            near = to;
                    }
                    end = Math.Min(near, to);
                }
                Line(deep, T("switch ").Add(ask).Add(" {"));
                for (int g = 0; g < groups.Count; g++)
                {
                    foreach (var (label, _) in groups[g].OrderBy(x => x.label))
                        if (label == rest)
                            Line(deep + 1, T("default:"));
                        else
                        {
                            i = label + 5;
                            Line(deep + 1, T("case ").Add(Value()).Add(":"));
                        }
                    int from = groups[g].Key, stop = cases.Select(x => x.label).Where(x => x >= from).Append(end).Min();
                    i = from;
                    Block(stop, deep + 2, again, end);
                    int falls = cases.Where(x => x.label == stop).Select(x => x.body).DefaultIfEmpty(end).First(), next = g + 1 < groups.Count ? groups[g + 1].Key : end;
                    if (falls != next && !Leaves(from, stop))
                        Line(deep + 2, T(falls == end ? "break;" : Jump(falls)));
                }
                i = end;
                Line(deep, T("}"));
            }
            /// <summary>Whether a stretch ends by going somewhere else.</summary>
            bool Leaves(int from, int to)
            {
                int end = -1;
                for (int k = from; k < to; k = c[k] == 0 ? k + 1 : EndOf(c, k))
                    if (c[k] != 0)
                        end = k;
                return end >= 0 && c[end] is 31 or 39;
            }
            /// <summary>The whole body; where a jump fits none of the usual forms, the text says goto.</summary>
            public void Read()
            {
                i = 0;
                Block(c.Length, 1, -1, -1);
                if (aims.Except(marks).Any())
                {
                    Lines.Clear();
                    Seen.Clear();
                    told.Clear();
                    early.Clear();
                    marks.Clear();
                    i = 0;
                    Block(c.Length, 1, -1, -1);
                }
                var none = f.Has.Where(x => !told.Contains(x.Name)).ToList();
                if (none.Count > 0)
                    Lines.InsertRange(0, none.Select(x => (1, T($"let {x.Name}: {v.Written(x.Type)};"), (Spot)null)));
            }
        }
        static T Once<T>(Func<T> f)
        {
            T o = default;
            LuaMemory.Together(() => o = f());
            return o;
        }
        long textsAt; int textsMany; string TextNo(int no)
        {
            if (textsAt == 0)
            {
                textsMany = Num(types + 0x1BC);
                textsAt = Ptr(types + 0x1B0);
            }
            if (no < 0 || no >= textsMany)
                return "";
            var b = Get(textsAt + no * 32L, 32);
            uint n = (uint)I(b, 0x14);
            int size = (int)(n & 0x3FFFFFFF);
            return size > 1 << 20 ? "" : Encoding.UTF8.GetString(n >> 30 != 0 ? size == 0 ? Array.Empty<byte>() : Get(Q(b, 0), size) : b[..Math.Min(size, 0x14)]).TrimEnd('\0');
        }
        string EntryName(long v) => TweakName(v);

        // ---- texts ----

        byte[] CodeOf(Fnc f, out Edit e, bool first = false)
        {
            lock (edits)
                edits.TryGetValue(f.At, out e);
            if (f.Native)
                return null;
            var b = Get(f.At + 0x80, 12);
            if (e == null && Q(b, 0) is var left and not 0 && Left(f, left, I(b, 8)) is { } old)
                e = old;
            if (!first && e?.Answer != null)
                return e.Answer;
            long at = e?.Code ?? Q(b, 0);
            int n = e?.Size ?? I(b, 8);
            return at == 0 || n is <= 0 or > 1 << 20 ? null : p.Read(at, n);
        }
        /// <summary>One function as text, with the places in it that can change.</summary>
        void Write(StringBuilder b, List<Spot> spots, Fnc f, string indent, bool first = false)
        {
            b.Append(indent).Append(Head(f));
            if (f.Native)
            {
                b.Append(";\n");
                return;
            }
            var c = CodeOf(f, out var e, first);
            if (first || e?.Answer != null)
                e = null;
            b.Append(" {\n");
            if (c != null)
            {
                var r = new Reader(this, f, c, e);
                try
                {
                    r.Read();
                }
                catch (Exception x) when (x is FormatException or BadAddress or IndexOutOfRangeException or ArgumentException) { Log.Write($"script {f.Full}: {x.Message}"); r.Lines.Clear(); r.Lines.Add((1, new Ex().Add("// PCEngine can't read this one: " + x.Message), null)); }
                foreach (var (deep, text, line) in r.Lines)
                {
                    b.Append(indent).Append(' ', deep * 2);
                    if (line != null)
                    {
                        bool off = e?.Off.Contains(line.Op) == true;
                        line.From = b.Length;
                        line.Size = off ? 3 : 0;
                        spots?.Add(line);
                        if (off)
                            b.Append("// ");
                    }
                    foreach (var x in text.Bits)
                    {
                        if (x.Spot is { } s && spots != null)
                        {
                            s.From = b.Length;
                            s.Size = x.Text.Length;
                            spots.Add(s);
                        }
                        b.Append(x.Text);
                    }
                    b.Append('\n');
                }
            }
            b.Append(indent).Append("}\n");
        }
        List<Fnc> all_; List<Fnc> Every()
        {
            lock (gate)
                return all_ ??= Loose().Concat(parents.Keys.SelectMany(Own)).Distinct().Select(FncOf).ToList();
        }
        readonly ConcurrentDictionary<long, string> read = new(); List<Fnc> With(string words)
        {
            var l = Every().Where(f => !f.Native).ToList();
            if (read.IsEmpty)
                TweakName(1);
            var hit = new ConcurrentBag<Fnc>();
            Parallel.ForEach(l, f => { if (!read.TryGetValue(f.At, out var t)) { var b = new StringBuilder(); try { Write(b, null, f, ""); } catch (BadAddress) { } t = b.ToString(); bool changed; lock (edits) changed = edits.ContainsKey(f.At); if (!changed) read[f.At] = t; else { b.Clear(); try { Write(b, null, f, "", true); } catch (BadAddress) { } t += b; /* found by what it was, too: else it could not be put back */ } } if (t.Contains(words, StringComparison.OrdinalIgnoreCase)) hit.Add(f); });
            return hit.ToList();
        }
        (string text, List<Spot> spots) Compose(long id, bool first = false)
        {
            var b = new StringBuilder();
            var spots = new List<Spot>();
            string Of(Fnc f) => f.Owner != 0 ? Type(f.Owner).Shown : f.Full.IndexOf("::") is > 0 and var i ? f.Full[..i] : "";
            (string text, List<Spot> spots) Done() => (b.ToString(), spots);
            if (id >= Asked)
            {
                string words;
                lock (asked)
                    words = asked[(int)(id - Asked)];
                List<Fnc> l;
                const int Most = 300;
                if (words[0] == '?')
                {
                    words = words[1..];
                    l = With(words);
                    b.Append($"// {(l.Count == 1 ? "1 function has" : $"{l.Count:N0} functions have")} \"{words}\" in it{(l.Count > Most ? $", of which the first {Most} are shown" : "")}.\n");
                }
                else
                {
                    int cut = words.LastIndexOf('.');
                    l = Every().Where(f => f.Name == words[(cut + 1)..] && (cut < 0 || Of(f) == (words[..cut] == "Functions" ? "" : words[..cut]))).ToList();
                }
                foreach (var f in l.OrderBy(Of, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.File).ThenBy(f => f.Line).Take(Most))
                {
                    if (b.Length > 0)
                        b.Append('\n');
                    b.Append($"// {(Of(f) is { Length: > 0 } o ? o : "no class")}, line {f.Line}\n");
                    Write(b, spots, f, "", first);
                }
                return Done();
            }
            long t = Bare(id);
            var fs = (id == Functions ? Loose().Select(FncOf).Where(f => !f.Native) : Own(t).Distinct().Select(FncOf)).OrderBy(f => f.Native).ThenBy(f => f.File).ThenBy(f => f.Line).ThenBy(f => f.Name).ToList();
            if (id == Functions)
            {
                b.Append("// Functions that belong to no class.\n");
                foreach (var f in fs)
                {
                    b.Append('\n');
                    Write(b, spots, f, "", first);
                }
                return Done();
            }
            if (fs.Count == 0 && Num(t + 0x34) == 0)
            {
                SourceWhy = "This class has no functions and no fields of its own.";
                return default;
            }
            var up = parents.GetValueOrDefault(t);
            bool native = (Num(t + 0x70) & 4) == 0;
            b.Append($"{(native ? "native " : "")}class {Type(t).Shown}{(up == 0 ? "" : " extends " + Type(up).Shown)} {{\n");
            foreach (long x in List(t + 0x28))
            {
                var f = VarOf(x);
                b.Append($"  let {f.Name}: {Written(f.Type)};\n");
            }
            bool bare = false;
            foreach (var f in fs)
            {
                if (!f.Native || !bare)
                    b.Append('\n');
                bare = f.Native;
                Write(b, spots, f, "  ", first);
            }
            b.Append("}\n");
            return Done();
        }
        public ClassInfo Script(string name)
        {
            name = name.Trim();
            if (name.StartsWith('?') ? name.Length < 3 : !Regex.IsMatch(name, @"^\w+(\.\w+)?$"))
                return null;
            if (name[0] != '?')
            {
                lock (gate)
                    if (byName.ContainsKey(name))
                        return null;
                int cut = name.LastIndexOf('.');
                var n = name[(cut + 1)..];
                if (!Every().Any(f => f.Name == n))
                    return null;
            }
            lock (asked)
            {
                int i = asked.IndexOf(name);
                if (i < 0)
                {
                    i = asked.Count;
                    asked.Add(name);
                }
                return new()
                {
                    Id = Asked + i,
                    Name = name[0] == '?' ? $"Functions with \u201C{name[1..]}\u201D" : name
                };
            }
        }
        public string Source(long id)
        {
            SourceWhy = null;
            return Once(() => Compose(id).text);
        }
        public string Original(long id)
        {
            lock (edits)
                if (edits.Count == 0)
                    return null;
            return Once(() => { var (now, spots) = Compose(id); if (now == null) return null; HashSet<long> mine; lock (edits) mine = edits.Keys.ToHashSet(); return spots.Any(s => mine.Contains(s.In.At)) ? Compose(id, true).text : null; });
        }
        public int LineOf(GameMethod m)
        {
            long id;
            lock (gate)
                id = m.Owner == "Functions" ? Functions : byName.GetValueOrDefault(m.Owner);
            if (id == 0 || Source(id) is not { } t)
                return 0;
            return t.IndexOf("func " + m.Name + "(", StringComparison.Ordinal) is >= 0 and var i ? t.AsSpan(0, i).Count('\n') + 1 : 0;
        }

        // ---- changing it ----

        public string Rewrite(long id, string text)
        {
            var (was, spots) = Once(() => Compose(id));
            if (was == null)
                return SourceWhy;
            text = text.Replace("\r", "");
            if (text == was)
                return null;
            if (text == Original(id))
            {
                lock (edits)
                    foreach (long f in spots.Select(s => s.In.At).Distinct().ToList())
                        Again(f);
                return null;
            }
            var todo = new List<(Spot s, string now)>();
            int a = 0, b = 0;
            string No(int at, string why) => $"Line {text.AsSpan(0, Math.Min(at, text.Length)).Count('\n') + 1}: {why}";
            const string Only = "in these scripts numbers, texts, names, comparisons and arithmetic can change, and // in front of a line that does something switches it off. The rest was compiled when the game was made.";
            string Fixed(Fnc f)
            {
                lock (edits)
                    return !edits.TryGetValue(f.At, out var e) || e.Answer == null ? null : f.Name + (e.Old ? " was changed before, and what was changed isn't known any more. Put it back first." : " always answers the same now. Put that back first.");
            }
            foreach (var s in spots.OrderBy(x => x.From).ThenBy(x => x.What != What.Line))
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
                var m = Regex.Match(text[b..Math.Min(text.Length, b + 4000)], s.What switch
                {
                    What.Line => @"^(//[ \t]*)?",
                    What.Int => @"^-?\d+(?![\d.])",
                    What.Real => @"^-?\d+(\.\d+)?([eE][-+]?\d+)?",
                    What.Bool => @"^(true|false)\b",
                    What.Name => "^n\"(\\\\.|[^\"\\\\\n])*\"",
                    What.Entry => "^t\"[^\"\n]*\"",
                    What.Text => "^\"(\\\\.|[^\"\\\\\n])*\"",
                    What.Choice => @"^\w+",
                    _ => @"^[-+*/%<>=!&|^]+"
                });
                if (!m.Success)
                    return No(b, s.What switch
                    {
                        What.Int => "a whole number goes here.",
                        What.Real => "a number goes here.",
                        What.Bool => "true or false goes here.",
                        What.Name => "a name goes here, like n\"Health\".",
                        What.Entry => "an entry of the game's data goes here, like t\"Items.money\".",
                        What.Text => "a text goes here.",
                        What.Choice => "one of the names of this list goes here.",
                        _ => "a comparison or a sign of arithmetic goes here."
                    });
                var now = m.Value;
                b += now.Length;
                if (s.What == What.Line ? now == "" != (old == "") : now != old)
                {
                    if (Fixed(s.In) is { } told)
                        return told;
                    if (s.What != What.Line && Bytes(s, now, out var why) == null)
                        return No(b - now.Length, why);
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
            lock (edits)
            {
                if (!undoing)
                {
                    undoing = true;
                    p.OnRelease(PutBack);
                }
                foreach (var g in todo.GroupBy(x => x.s.In))
                {
                    var f = g.Key;
                    if (!edits.TryGetValue(f.At, out var e))
                    {
                        var h = p.Read(f.At + 0x80, 12);
                        edits[f.At] = e = new Edit { Code = Q(h, 0), Size = I(h, 8) };
                    }
                    var code = p.Read(e.Code, e.Size);
                    foreach (var (s, now) in g)
                        if (s.What == What.Line)
                        {
                            if (now == "")
                                e.Off.Remove(s.Op);
                            else
                                e.Off.Add(s.Op);
                        }
                        else
                        {
                            e.Says[s.Op] = (now, s);
                            if (Bytes(s, now, out _).AsSpan().SequenceEqual(code.AsSpan(s.Op, Length(code, s.Op))))
                                e.Says.Remove(s.Op);
                        }
                    read.TryRemove(f.At, out _);
                    if (e.Says.Count + e.Off.Count == 0)
                    {
                        Lead(f.At, e.Code, e.Size);
                        edits.Remove(f.At);
                        continue;
                    }
                    var made = Build(code, e);
                    long to = Lay(e, made);
                    Lead(f.At, to, made.Length);
                    e.Now = to;
                }
            }
            return null;
        }
        /// <summary>A changed function as the game made it.</summary>
        void Again(long f)
        {
            if (!edits.Remove(f, out var e))
                return;
            Lead(f, e.Code, e.Size);
            read.TryRemove(f, out _);
        }
        public string Always(GameMethod m, string value, bool undo = false)
        {
            var f = FncOf(m.Id);
            if (f.Native)
                return $"{f.Name} is one of the engine's own functions, not a script.";
            lock (edits)
            {
                if (undo)
                {
                    Again(f.At);
                    return null;
                }
                if (edits.ContainsKey(f.At))
                    return $"{f.Name} is already changed. Put that back first.";
                if (value == null && f.Back != 0)
                    return $"{f.Name} answers a {Written(f.Back)}. Say which.";
                if (value != null && f.Back == 0)
                    return $"{f.Name} answers nothing. Leave the answer out, and it does nothing.";
                var code = new List<byte> { 39 };
                if (f.Back == 0)
                    code.Add(0);
                else
                {
                    var t = Type(f.Back);
                    byte op = t.Name switch
                    {
                        "Int8" => 4,
                        "Int16" => 5,
                        "Int32" => 6,
                        "Int64" => 7,
                        "Uint8" => 8,
                        "Uint16" => 9,
                        "Uint32" => 10,
                        "Uint64" => 11,
                        "Float" => 12,
                        "Double" => 13,
                        "CName" => 14,
                        "String" => 16,
                        "TweakDBID" => 17,
                        _ => 0
                    };
                    if (t.Sort is Sort.Handle or Sort.Weak && value is "null" or "nil")
                        code.Add((byte)(t.Sort == Sort.Handle ? 1 : 101));
                    else if (t.Name == "Bool")
                    {
                        if (Values.Yes(value) is not { } yes)
                            return "Type yes or no.";
                        code.Add((byte)(yes ? 19 : 20));
                    }
                    else if (t.Name == "String")
                    {
                        code.Add(16);
                        code.AddRange(BitConverter.GetBytes(TextFor(value.Trim('"'))));
                    }
                    else
                    {
                        if (op == 0 && t.Sort is not (Sort.Enum or Sort.Bits))
                            return $"{f.Name} answers a {Written(f.Back)}, which can't be written down here.";
                        byte[] b;
                        try
                        {
                            b = Give(t, value, "The answer");
                        }
                        catch (ArgumentException e) { return e.Message; }
                        if (op != 0)
                        {
                            code.Add(op);
                            code.AddRange(b[..t.Size]);
                        }
                        else
                        {
                            long v = 0;
                            for (int i = Math.Min(8, t.Size) - 1; i >= 0; i--)
                                v = v << 8 | b[i];
                            if (t.Size == 4)
                                v = (int)v;
                            code.Add(15);
                            code.AddRange(BitConverter.GetBytes(f.Back));
                            code.AddRange(BitConverter.GetBytes(v));
                        }
                    }
                }
                if (!undoing)
                {
                    undoing = true;
                    p.OnRelease(PutBack);
                }
                var h = p.Read(f.At + 0x80, 12);
                var made = code.Append((byte)0).ToArray();
                var e_ = new Edit { Code = Q(h, 0), Size = I(h, 8), Answer = made };
                long to = e_.Now = Lay(e_, made);
                edits[f.At] = e_;
                read.TryRemove(f.At, out _);
                Lead(f.At, to, made.Length);
                return null;
            }
        }
        /// <summary>The smallest script that a line stands in: Class.Function.</summary>
        public string Within(long id, int line)
        {
            var l = (Source(id) ?? "").Split('\n');
            for (int i = Math.Min(line, l.Length) - 1; i >= 0; i--)
                if (Regex.Match(l[i], @"^(  )?[a-z ]*\bfunc (\w+)\(") is { Success: true } m)
                {
                    if (id < Asked)
                        return (id == Functions ? "Functions" : Type(Bare(id)).Shown) + "." + m.Groups[2].Value;
                    var who = i > 0 ? Regex.Match(l[i - 1], @"^// (.+), line \d+$").Groups[1].Value : "";
                    return (who is "" or "no class" ? "Functions" : who) + "." + m.Groups[2].Value;
                }
            return null;
        }
        public bool Searches => true;
        /// <summary>In front of every changed function stands what it was, for a PCEngine that comes after one that ended without letting go.</summary>
        static readonly byte[] mark = Encoding.ASCII.GetBytes("PCEngine: before"); Edit Left(Fnc f, long at, int size)
        {
            if (!p.TryRead(at - 32, 32, out var h) || !h.AsSpan(0, 16).SequenceEqual(mark))
                return null;
            var e = new Edit { Code = Q(h, 16), Size = I(h, 24), Answer = p.Read(at, size), Now = at, Old = true };
            lock (edits)
            {
                edits[f.At] = e;
                if (!undoing)
                {
                    undoing = true;
                    p.OnRelease(PutBack);
                }
            }
            return e;
        }
        long Lay(Edit e, byte[] made)
        {
            var b = new byte[32 + made.Length];
            mark.CopyTo(b, 0);
            BitConverter.GetBytes(e.Code).CopyTo(b, 16);
            BitConverter.GetBytes(e.Size).CopyTo(b, 24);
            made.CopyTo(b, 32);
            return Lay(b) + 32;
        }
        bool undoing; long laying, layEnd; readonly object layer = new(); long Lay(byte[] b)
        {
            lock (layer)
            {
                int n = b.Length + 31 & ~15;
                if (laying + n > layEnd)
                {
                    int size = Math.Max(n, 0x10000);
                    laying = p.Alloc(size, 0, true);
                    layEnd = laying + size;
                }
                long at = laying;
                laying += n;
                p.Write(at, b);
                return at;
            }
        }
        void Lead(long f, long code, int size)
        {
            var b = new byte[12];
            BitConverter.GetBytes(code).CopyTo(b, 0);
            BitConverter.GetBytes(size).CopyTo(b, 8);
            p.Write(f + 0x80, b);
        }
        void PutBack()
        {
            lock (edits)
            {
                undoing = false;
                foreach (var (f, e) in edits)
                    try
                    {
                        Lead(f, e.Code, e.Size);
                    }
                    catch (BadAddress) { }
                edits.Clear();
                if (table_ != 0)
                {
                    var b = new byte[16];
                    BitConverter.GetBytes(tableWas).CopyTo(b, 0);
                    BitConverter.GetBytes(tableCap).CopyTo(b, 8);
                    BitConverter.GetBytes(tableMany).CopyTo(b, 12);
                    try
                    {
                        p.Write(types + 0x1B0, b);
                    }
                    catch (BadAddress) { }
                    table_ = 0;
                    textsAt = 0;
                }
            }
        }
        /// <summary>The instructions with what was changed: others in their place, or none, and every distance counted anew.</summary>
        byte[] Build(byte[] c, Edit e)
        {
            var o = new List<byte>(c.Length + 64);
            var to = new Dictionary<int, int>();
            var fix = new List<(int at, int from, int aim)>();
            var ends = new Dictionary<int, int>();
            foreach (int s in e.Off)
                ends[s] = EndOf(c, s);
            for (int i = 0; i < c.Length;)
            {
                to[i] = o.Count;
                if (ends.TryGetValue(i, out int skip))
                {
                    for (int k = i; k < skip; k += Length(c, k))
                        to[k] = o.Count;
                    i = skip;
                    continue;
                }
                int n = Length(c, i);
                var b = e.Says.TryGetValue(i, out var x) ? Bytes(x.spot, x.text, out var why) ?? throw new NotSupportedException(why) : c[i..(i + n)];
                foreach (var (field, from) in Ways(c[i]))
                    fix.Add((o.Count + field, o.Count + from, i + from + S(c, i + field)));
                o.AddRange(b);
                i += n;
            }
            to[c.Length] = o.Count;
            var made = o.ToArray();
            foreach (var (at, from, aim) in fix)
            {
                int d = to[aim] - from;
                if (d is < short.MinValue or > short.MaxValue)
                    throw new NotSupportedException("This function is too long for that change.");
                BitConverter.GetBytes((short)d).CopyTo(made, at);
            }
            return made;
        }
        /// <summary>Where a statement ends: an instruction says how many values follow it.</summary>
        static int EndOf(byte[] c, int i)
        {
            byte op = c[i];
            int at = i;
            i += Length(c, i);
            int more = op switch
            {
                22 or 41 => 2,
                39 or 32 or 28 or 29 => 1,
                34 => 3,
                35 => c[at + 1],
                33 or 40 or 49 or 86 or 87 or 88 or 89 or 90 or 91 or 92 or 93 or 94 or 95 or 96 or 97 or 98 or 99 or 100 or 102 or 103 => 1,
                >= 42 and <= 47 => 2,
                >= 52 and <= 74 => arrayTakes[op - 52],
                75 or 84 => 1,
                >= 76 and <= 83 or 85 => 2,
                _ => 0
            };
            for (; more > 0; more--)
                i = EndOf(c, i);
            if (op is 36 or 37 or 74)
            {
                while (c[i] != 38)
                    i = EndOf(c, i);
                i++;
            }
            return i;
        }
        /// <summary>For the self-test: every function of the game is taken apart and put together again, unchanged and with each of its lines switched off, and read once more.</summary>
        internal (int functions, int lines, List<string> bad) Proof(int each)
        {
            var bad = new ConcurrentBag<string>();
            int fs = 0, ls = 0;
            Parallel.ForEach(Every().Where(f => !f.Native), f =>
            {
                try
                {
                    var c = CodeOf(f, out var e, true);
                    if (c == null)
                        return;
                    System.Threading.Interlocked.Increment(ref fs);
                    if (!Build(c, new Edit()).AsSpan().SequenceEqual(c))
                    {
                        bad.Add(f.Full + ": not the same");
                        return;
                    }
                    var r = new Reader(this, f, c, null);
                    r.Read();
                    foreach (var l in r.Lines.Where(l => l.line != null).Take(each))
                    {
                        var off = new Edit();
                        off.Off.Add(l.line.Op);
                        var made = Build(c, off);
                        System.Threading.Interlocked.Increment(ref ls);
                        var again = new Reader(this, f, made, null);
                        again.Read();
                        if (made.Length >= c.Length)
                            bad.Add($"{f.Full}: {l.line.Op:X} is still there");
                    }
                    int at = 0;
                    var there = new List<int>();
                    while (at < c.Length)
                    {
                        byte op = c[at];
                        if (op is not (0 or 21 or 23 or 29 or 30 or 31 or 51))
                            there.Add(at);
                        at = EndOf(c, at);
                    }
                    if (at != c.Length)
                        bad.Add($"{f.Full}: ends at {at:X}, not {c.Length:X}");
                    r.Seen.Sort();
                    if (!there.SequenceEqual(r.Seen))
                        bad.Add($"{f.Full}: {there.Count} statements, {r.Seen.Count} written, first missing {there.Except(r.Seen).Select(x => x.ToString("X")).FirstOrDefault() ?? "none"}");
                }
                catch (Exception x) { bad.Add(f.Full + ": " + x.Message); }
            });
            return (fs, ls, bad.ToList());
        }
        static string Plain(string quoted) => Regex.Replace(quoted[(quoted.IndexOf('"') + 1)..^1], @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "r" => "\r", "t" => "\t", var x => x });
        /// <summary>The instruction for a new text, null with the reason when it can't be.</summary>
        byte[] Bytes(Spot s, string now, out string why)
        {
            byte op;
            {
                byte[] c;
                lock (edits)
                    c = p.Read(edits.TryGetValue(s.In.At, out var e) ? e.Code : Ptr(s.In.At + 0x80), edits.TryGetValue(s.In.At, out e) ? e.Size : Num(s.In.At + 0x88));
                op = c[s.Op];
                why = null;
                byte[] With(byte code, byte[] v)
                {
                    var o = new byte[1 + v.Length];
                    o[0] = code;
                    v.CopyTo(o, 1);
                    return o;
                }
                var no = CultureInfo.InvariantCulture;
                switch (s.What)
                {
                    case What.Int:
                        {
                            if (op is 2 or 3 or 6 ? int.TryParse(now, out int i) : (i = 0) != 0)
                                return op != 6 && i is 0 or 1 && op is 2 or 3 ? new[] { (byte)(i == 1 ? 2 : 3) } : With(6, BitConverter.GetBytes(i));
                            switch (op)
                            {
                                case 4 when sbyte.TryParse(now, out var x):
                                    return With(4, new[] { (byte)x });
                                case 5 when short.TryParse(now, out var x):
                                    return With(5, BitConverter.GetBytes(x));
                                case 7 when long.TryParse(now, out var x):
                                    return With(7, BitConverter.GetBytes(x));
                                case 8 when byte.TryParse(now, out var x):
                                    return With(8, new[] { x });
                                case 9 when ushort.TryParse(now, out var x):
                                    return With(9, BitConverter.GetBytes(x));
                                case 10 when uint.TryParse(now, out var x):
                                    return With(10, BitConverter.GetBytes(x));
                                case 11 when ulong.TryParse(now, out var x):
                                    return With(11, BitConverter.GetBytes(x));
                            }
                            why = op switch
                            {
                                4 => "this number goes from -128 to 127.",
                                5 => "this number goes from -32768 to 32767.",
                                8 => "this number goes from 0 to 255.",
                                9 => "this number goes from 0 to 65535.",
                                10 or 11 => "this number is too large, or below 0.",
                                _ => "this number is too large."
                            };
                            return null;
                        }
                    case What.Real:
                        {
                            if (op == 13 && double.TryParse(now, NumberStyles.Float, no, out var d) && double.IsFinite(d))
                                return With(13, BitConverter.GetBytes(d));
                            if (op == 12 && float.TryParse(now, NumberStyles.Float, no, out var x) && float.IsFinite(x))
                                return With(12, BitConverter.GetBytes(x));
                            why = "this number is too large.";
                            return null;
                        }
                    case What.Bool:
                        return new[] { (byte)(now == "true" ? 19 : 20) };
                    case What.Same:
                        {
                            if (now is not ("==" or "!="))
                            {
                                why = "here only == and != can stand.";
                                return null;
                            }
                            var b = c[s.Op..(s.Op + 9)];
                            b[0] = (byte)((op < 45 ? op : op - 3) + (now == "==" ? 0 : 3));
                            return b;
                        }
                    case What.Name:
                        {
                            ulong h = Hash(Plain(now));
                            if (h != 0 && Name(h) == null)
                            {
                                why = $"the game knows no name {now[1..]}.";
                                return null;
                            }
                            return With(14, BitConverter.GetBytes(h));
                        }
                    case What.Entry:
                        {
                            long v = Regex.Match(now, "^t\"<TDBID:([0-9A-Fa-f]{8}):([0-9A-Fa-f]{2})>\"$") is { Success: true } raw ? Convert.ToInt64(raw.Groups[2].Value + raw.Groups[1].Value, 16) : Tweak(Plain(now));
                            if (v != 0 && !Entries().ContainsKey(v & 0xFFFFFFFFFF) && !IsValue(v))
                            {
                                why = $"the game's data has no {now[1..]}.";
                                return null;
                            }
                            return With(17, BitConverter.GetBytes(v));
                        }
                    case What.Choice:
                        {
                            var w = Words(s.Type);
                            if (w.Where(x => x.Value == now).Select(x => (long?)x.Key).FirstOrDefault() is not { } v)
                            {
                                why = $"{Type(s.Type).Shown} has no {now}. It has {string.Join(", ", w.Values.OrderBy(x => Apart(x, now)).Take(8))}{(w.Count > 8 ? " and others" : "")}.";
                                return null;
                            }
                            var b = c[s.Op..(s.Op + 17)];
                            BitConverter.GetBytes(v).CopyTo(b, 9);
                            return b;
                        }
                    case What.Text:
                        return With(16, BitConverter.GetBytes(TextFor(Plain(now))));
                    case What.Sign:
                        {
                            var was = FncOf(s.Type);
                            var f = signs.Where(x => x.Value.sign == now).SelectMany(x => Free().Select(FncOf).Where(f => f.Name == x.Key)).FirstOrDefault(f => f.Back == was.Back && f.Takes.Length == 2 && f.Takes[0].Type == was.Takes[0].Type && f.Takes[1].Type == was.Takes[1].Type);
                            if (f == null)
                            {
                                why = $"{now} doesn't work between these two values here.";
                                return null;
                            }
                            var b = c[s.Op..(s.Op + 15)];
                            BitConverter.GetBytes(f.At).CopyTo(b, 5);
                            return b;
                        }
                }
                why = "this can't change.";
                return null;
            }
        }
        static int Apart(string a, string b)
        {
            int same = 0;
            while (same < a.Length && same < b.Length && char.ToLowerInvariant(a[same]) == char.ToLowerInvariant(b[same]))
                same++;
            return a.Contains(b, StringComparison.OrdinalIgnoreCase) ? -100 : -same;
        }
        bool IsValue(long id)
        {
            lock (changed)
            {
                if (flats == null)
                {
                    long d = Data;
                    if (d == 0)
                        return false;
                    var raw = p.Read(Ptr(d + 0x40), Num(d + 0x4C) * 8);
                    flats = new long[raw.Length / 8];
                    Buffer.BlockCopy(raw, 0, flats, 0, raw.Length);
                }
                return Array.Exists(flats, x => ((x ^ id) & 0xFFFFFFFFFF) == 0);
            }
        }
        /// <summary>The number of a text. The game keeps those of all scripts in one table; one it doesn't have goes behind them, in a copy of the table that has room.</summary>
        long table_, tableWas; int tableMany, tableCap; Dictionary<string, int> textNos; int TextFor(string t)
        {
            lock (layer)
            {
                TextNo(0);
                if (textNos == null)
                {
                    textNos = new();
                    LuaMemory.Together(() => { for (int i = 0; i < textsMany; i++) textNos.TryAdd(TextNo(i), i); });
                }
                if (textNos.TryGetValue(t, out int no) && no < textsMany)
                    return no;
                const int Room = 1024;
                if (table_ == 0)
                {
                    tableWas = Ptr(types + 0x1B0);
                    tableCap = Num(types + 0x1B8);
                    tableMany = Num(types + 0x1BC);
                    table_ = p.Alloc((tableMany + Room) * 32, 0, true);
                    p.Write(table_, p.Read(tableWas, tableMany * 32));
                }
                if (textsMany >= tableMany + Room)
                    throw new NotSupportedException("That is too many new texts at once.");
                var raw = Encoding.UTF8.GetBytes(t);
                var b = new byte[32];
                if (raw.Length < 0x14)
                {
                    raw.CopyTo(b, 0);
                    BitConverter.GetBytes(raw.Length).CopyTo(b, 0x14);
                }
                else
                {
                    BitConverter.GetBytes(Lay(raw.Append((byte)0).ToArray())).CopyTo(b, 0);
                    BitConverter.GetBytes((uint)raw.Length | 1u << 30).CopyTo(b, 0x14);
                }
                no = textsMany;
                p.Write(table_ + no * 32L, b);
                var h = new byte[16];
                BitConverter.GetBytes(table_).CopyTo(h, 0);
                BitConverter.GetBytes(tableMany + Room).CopyTo(h, 8);
                BitConverter.GetBytes(no + 1).CopyTo(h, 12);
                p.Write(types + 0x1B0, h);
                textsAt = table_;
                textsMany = no + 1;
                textNos[t] = no;
                return no;
            }
        }
    }
}
