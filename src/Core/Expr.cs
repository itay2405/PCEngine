using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// What a breakpoint's condition or log line can say: registers, memory, names, arithmetic, comparisons.
    /// Numbers are hex like everywhere in the app; #10 is ten and 1.5 is a decimal. Memory: [rcx+10] is a pointer, float[rcx+C],
    /// int[..], uint[..], short[..], byte[..], long[..], double[..] the other types. "hits" counts, "thread" is the thread's number.
    /// </summary>
    public sealed class Expr
    {
        public struct V
        {
            public bool Real; public double D; public long L; public double Num => Real ? D : L; public bool True => Real ? D != 0 : L != 0; public static V Of(long l) => new() { L = l }; public static V Of(double d) => new() { Real = true, D = d }; public static V Of(bool b) => Of(b ? 1L : 0L);
        }
        public sealed class At
        {
            public Registers R; public Proc P; public INames Names; public long Hits; public int Thread;
        }
        readonly Func<At, V> run; public string Text
        {
            get;
        }
        Expr(string t, Func<At, V> f)
        {
            Text = t;
            run = f;
        }
        public V Run(At a) => run(a);
        /// <summary>Throws AsmError with what is wrong.</summary>
        public static Expr Parse(string text, bool x64)
        {
            var p = new Parser(text, x64);
            var f = p.Or();
            if (p.More)
                throw new AsmError($"\"{p.Rest}\" isn't understood here.");
            return new Expr(text, f);
        }

        sealed class Parser
        {
            readonly string s; readonly bool x64; int i; public Parser(string s, bool x64)
            {
                this.s = s;
                this.x64 = x64;
            }
            void Skip()
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                    i++;
            }
            public bool More
            {
                get
                {
                    Skip();
                    return i < s.Length;
                }
            }
            public string Rest => s[i..];
            bool Eat(string t)
            {
                Skip();
                if (string.CompareOrdinal(s, i, t, 0, t.Length) != 0)
                    return false;
                i += t.Length;
                return true;
            }
            public Func<At, V> Or()
            {
                var a = And();
                while (Eat("||"))
                {
                    var l = a;
                    var r = And();
                    a = c => V.Of(l(c).True || r(c).True);
                }
                return a;
            }
            Func<At, V> And()
            {
                var a = Cmp();
                while (Eat("&&"))
                {
                    var l = a;
                    var r = Cmp();
                    a = c => V.Of(l(c).True && r(c).True);
                }
                return a;
            }
            static int Compare(V a, V b) => a.Real || b.Real ? ((a.Real ? (float)a.D : a.D + a.L) is var x && (b.Real ? (float)b.D : b.D + b.L) is var y ? x.CompareTo(y) : 0) : a.L.CompareTo(b.L);
            Func<At, V> Cmp()
            {
                var l = Bits();
                foreach (var (t, f) in new (string, Func<int, bool>)[] { ("==", x => x == 0), ("!=", x => x != 0), ("<=", x => x <= 0), (">=", x => x >= 0), ("<", x => x < 0), (">", x => x > 0), ("=", x => x == 0) })
                    if (Eat(t))
                    {
                        var r = Bits();
                        return c => V.Of(f(Compare(l(c), r(c))));
                    }
                return l;
            }
            Func<At, V> Bits()
            {
                var a = Sum();
                for (; ; )
                {
                    var l = a;
                    Skip();
                    if (i + 1 < s.Length && (s[i] == '&' && s[i + 1] == '&' || s[i] == '|' && s[i + 1] == '|'))
                        return a;
                    if (Eat("&"))
                    {
                        var r = Sum();
                        a = c => V.Of(l(c).L & r(c).L);
                    }
                    else if (Eat("|"))
                    {
                        var r = Sum();
                        a = c => V.Of(l(c).L | r(c).L);
                    }
                    else
                        return a;
                }
            }
            static V Do(V a, V b, Func<long, long, long> f, Func<double, double, double> g) => a.Real || b.Real ? V.Of(g(a.Num, b.Num)) : V.Of(f(a.L, b.L));
            Func<At, V> Sum()
            {
                var a = Mul();
                for (; ; )
                {
                    var l = a;
                    if (Eat("+"))
                    {
                        var r = Mul();
                        a = c => Do(l(c), r(c), (x, y) => x + y, (x, y) => x + y);
                    }
                    else if (Eat("-"))
                    {
                        var r = Mul();
                        a = c => Do(l(c), r(c), (x, y) => x - y, (x, y) => x - y);
                    }
                    else
                        return a;
                }
            }
            Func<At, V> Mul()
            {
                var a = One();
                for (; ; )
                {
                    var l = a;
                    if (Eat("*"))
                    {
                        var r = One();
                        a = c => Do(l(c), r(c), (x, y) => x * y, (x, y) => x * y);
                    }
                    else if (Eat("/"))
                    {
                        var r = One();
                        a = c => { var (x, y) = (l(c), r(c)); if (!y.Real && !x.Real && y.L == 0) return V.Of(0L); return Do(x, y, (q, w) => q / w, (q, w) => q / w); };
                    }
                    else
                        return a;
                }
            }
            Func<At, V> One()
            {
                Skip();
                if (i >= s.Length)
                    throw new AsmError("Something is missing at the end.");
                if (Eat("-"))
                {
                    var x = One();
                    return c => { var v = x(c); return v.Real ? V.Of(-v.D) : V.Of(-v.L); };
                }
                if (Eat("!"))
                {
                    var x = One();
                    return c => V.Of(!x(c).True);
                }
                if (Eat("("))
                {
                    var x = Or();
                    if (!Eat(")"))
                        throw new AsmError("A ) is missing.");
                    return x;
                }
                if (Eat("["))
                    return Mem(x64 ? "long" : "uint");
                int from = i;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || "_.#!$@?:".Contains(s[i])) && !(s[i] == '!' && i + 1 < s.Length && s[i + 1] == '='))
                    i++;
                var w = s[from..i];
                if (w == "")
                    throw new AsmError($"\"{s[i]}\" isn't understood here.");
                var low = w.ToLowerInvariant();
                if (Eat("["))
                    return Mem(low);
                if (low == "hits")
                    return c => V.Of(c.Hits);
                if (low == "thread")
                    return c => V.Of((long)c.Thread);
                if (Reg(low) is { } reg)
                    return reg;
                if (w[0] == '#')
                {
                    if (long.TryParse(w[1..], out var dec))
                        return _ => V.Of(dec);
                    throw new AsmError($"{w} isn't a number.");
                }
                if (w.Contains('.') && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
                    return _ => V.Of(real);
                var hex = low.StartsWith("0x") ? w[2..] : w;
                if (ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h))
                    return _ => V.Of((long)h);
                return c => c.Names?.Value(w) is { } n ? V.Of(n) : throw new AsmError($"Nothing is called {w}.");
            }
            Func<At, V> Mem(string type)
            {
                int size = type switch
                {
                    "byte" => 1,
                    "short" => 2,
                    "int" or "uint" or "float" => 4,
                    "long" or "double" => 8,
                    "ptr" => x64 ? 8 : 4,
                    _ => throw new AsmError($"{type}[ ] isn't a type. Use float, int, uint, short, byte, long, double or ptr.")
                };
                if (type == "ptr")
                    type = x64 ? "long" : "uint";
                var a = Or();
                if (!Eat("]"))
                    throw new AsmError("A ] is missing.");
                return c => { long at = a(c).L; if (!c.P.TryRead(at, size, out var b)) throw new BadAddress(at); return type switch { "byte" => V.Of((long)b[0]), "short" => V.Of((long)BitConverter.ToInt16(b, 0)), "int" => V.Of((long)BitConverter.ToInt32(b, 0)), "uint" => V.Of((long)BitConverter.ToUInt32(b, 0)), "float" => V.Of((double)BitConverter.ToSingle(b, 0)), "double" => V.Of(BitConverter.ToDouble(b, 0)), _ => V.Of(BitConverter.ToInt64(b, 0)) }; };
            }
            Func<At, V> Reg(string w)
            {
                if (w is "rip" or "eip")
                    return c => V.Of(c.R.Ip);
                if (w is "rflags" or "eflags")
                    return c => V.Of((long)c.R.Flags);
                if (w.StartsWith("xmm") && int.TryParse(w[3..], out var n) && n is >= 0 and < 16)
                    return c => V.Of((double)c.R.Xmm[n]);
                int i = Array.FindIndex(Registers.Names64, x => x.ToLowerInvariant() == w);
                if (i >= 0)
                    return x64 ? c => V.Of(c.R.R[i]) : throw new AsmError($"This game is 32-bit: use e{w[1..]}.");
                i = Array.FindIndex(Registers.Names32, x => x.ToLowerInvariant() == w);
                if (i < 0 && w.Length >= 3 && w[0] == 'r' && w[^1] == 'd' && int.TryParse(w[1..^1], out var k) && k is >= 8 and < 16)
                    i = k;
                if (i >= 0)
                    return c => V.Of(c.R.R[i] & 0xFFFFFFFF);
                i = Array.IndexOf(new[] { "ax", "cx", "dx", "bx", "sp", "bp", "si", "di" }, w);
                if (i >= 0)
                    return c => V.Of(c.R.R[i] & 0xFFFF);
                i = Array.IndexOf(new[] { "al", "cl", "dl", "bl" }, w);
                if (i >= 0)
                    return c => V.Of(c.R.R[i] & 0xFF);
                return null;
            }
        }

        /// <summary>A line of text with {expressions} in it.</summary>
        public static Func<At, string> Line(string text, bool x64)
        {
            var parts = new List<Func<At, string>>();
            int i = 0;
            while (i < text.Length)
            {
                int a = text.IndexOf('{', i);
                if (a < 0)
                {
                    var t = text[i..];
                    parts.Add(_ => t);
                    break;
                }
                if (a > i)
                {
                    var t = text[i..a];
                    parts.Add(_ => t);
                }
                int b = text.IndexOf('}', a);
                if (b < 0)
                    throw new AsmError("A } is missing.");
                var e = Parse(text[(a + 1)..b], x64);
                parts.Add(c => { try { return Show(e.Run(c)); } catch (Exception x) when (x is BadAddress or AsmError) { return "?"; } });
                i = b + 1;
            }
            return c => string.Concat(parts.Select(p => p(c)));
        }
        public static string Show(V v) => v.Real ? ((float)v.D).ToString("0.####", CultureInfo.InvariantCulture) : v.L is > -1000000 and < 1000000 ? v.L.ToString() : v.L.ToString("X");
    }
}
