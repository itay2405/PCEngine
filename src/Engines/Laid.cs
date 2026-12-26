using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// A script as it is read, beside the script as the game has it. Games come with scripts squeezed into one endless line: here they get lines and room between the words.
    /// Every line knows which part of the game's own text it stands for, so a change goes back into that text and the rest of it stays as it was, letter for letter.
    /// </summary>
    public sealed class Laid
    {
        /// <summary>The game's own text.</summary>
        public string Raw
        {
            get;
        } /// <summary>The same for reading.</summary>
        public string Text
        {
            get;
        }
        readonly string[] lines; readonly int[] starts; // where each line's part of Raw begins; it ends where the next begins
        Laid(string raw, string text, IEnumerable<int> starts)
        {
            Raw = raw;
            Text = text;
            lines = text.Split('\n');
            this.starts = starts.Append(raw.Length).ToArray();
            if (this.starts.Length != lines.Length + 1)
                throw new InvalidOperationException($"{lines.Length} lines, {this.starts.Length - 1} places");
        }
        string Part(int line) => Raw[starts[line]..starts[line + 1]];
        /// <summary>The line, counted from 0, that shows a place of the game's text.</summary>
        public int LineAt(int raw)
        {
            int i = Array.BinarySearch(starts, 0, lines.Length, raw);
            if (i < 0)
                return Math.Max(0, ~i - 1);
            while (i + 1 < lines.Length && starts[i + 1] == raw)
                i++;
            return i;
        }

        /// <summary>Whether a script was squeezed, so that nobody could read it as it is.</summary>
        public static bool Needed(string t)
        {
            int far = 0, at = 0;
            while (at < t.Length)
            {
                int e = t.IndexOf('\n', at);
                if (e < 0)
                    e = t.Length;
                if (e - at > 250)
                    far += e - at;
                at = e + 1;
            }
            return far > t.Length / 2;
        }

        /// <summary>What the game's text becomes when the text for reading is changed to this.</summary>
        public Laid With(string text)
        {
            var now = text.Split('\n');
            var raw = new StringBuilder();
            var at = new List<int>();
            int i = 0, j = 0;
            void Same(int to)
            {
                for (; i < to; i++, j++)
                {
                    at.Add(raw.Length);
                    raw.Append(Raw, starts[i], starts[i + 1] - starts[i]);
                }
            }
            foreach (var (a, a2, b, b2) in Rows(lines, now))
            {
                Same(a);
                i = a2;
                if (b == b2)
                    continue; // the lines around a change may have had nothing between them in the game's text; for the reader there was an end of line
                for (; j < b2; j++)
                {
                    at.Add(raw.Length);
                    if (j == b && raw.Length > 0 && raw[^1] != '\n')
                        raw.Append('\n');
                    raw.Append(now[j]);
                    if (j < now.Length - 1)
                        raw.Append('\n');
                }
            }
            Same(lines.Length);
            return new Laid(raw.ToString(), text, at);
        }
        /// <summary>The places where the game's text differs from another version of it.</summary>
        public List<(int a, int aEnd, int b, int bEnd)> To(Laid other) => Rows(Enumerable.Range(0, lines.Length).Select(Part).ToArray(), Enumerable.Range(0, other.lines.Length).Select(other.Part).ToArray()).Select(r => (starts[r.a], starts[r.aEnd], other.starts[r.b], other.starts[r.bEnd])).ToList();

        /// <summary>Which lines of one text take the place of which lines of another.</summary>
        public static List<(int a, int aEnd, int b, int bEnd)> Rows(string[] x, string[] y)
        {
            int top = 0;
            while (top < x.Length && top < y.Length && x[top] == y[top])
                top++;
            int low = 0;
            while (low < x.Length - top && low < y.Length - top && x[^(low + 1)] == y[^(low + 1)])
                low++;
            int n = x.Length - top - low, m = y.Length - top - low;
            var o = new List<(int, int, int, int)>();
            if (n + m == 0)
                return o;
            if ((long)n * m > 9_000_000)
            {
                o.Add((top, top + n, top, top + m));
                return o;
            } // shortcut: two changes thousands of lines apart count as one, until somebody makes such changes
            var len = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
                for (int j = m - 1; j >= 0; j--)
                    len[i, j] = x[top + i] == y[top + j] ? len[i + 1, j + 1] + 1 : Math.Max(len[i + 1, j], len[i, j + 1]);
            int p = 0, q = 0;
            while (p < n || q < m)
            {
                if (p < n && q < m && x[top + p] == y[top + q])
                {
                    p++;
                    q++;
                    continue;
                }
                int p0 = p, q0 = q;
                while ((p < n || q < m) && !(p < n && q < m && x[top + p] == y[top + q]))
                    if (q >= m || p < n && len[p + 1, q] >= len[p, q + 1])
                        p++;
                    else
                        q++;
                o.Add((top + p0, top + p, top + q0, top + q));
            }
            return o;
        }

        // ---- JavaScript ----

        enum T
        {
            Word, Value, Mark, Note
        }
        readonly record struct Tok(T Kind, int At, int End);
        static readonly string[] marks = { ">>>=", "===", "!==", "**=", "<<=", ">>=", ">>>", "...", "&&=", "||=", "??=", "=>", "==", "!=", "<=", ">=", "&&", "||", "??", "?.", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "**" };
        static readonly HashSet<string> spaced = new() { "=", "==", "===", "!=", "!==", "=>", "&&", "||", "??", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>=", ">>>=", "**=", "&&=", "||=", "??=", "<", ">", "<=", ">=", "<<", ">>", ">>>", "**", "+", "-", "*", "/", "%", "&", "|", "^" }, // between two things
            before = new() { "return", "typeof", "instanceof", "in", "of", "new", "delete", "void", "throw", "case", "do", "else", "yield", "await", "extends", "default" }, // something begins after these
            asks = new() { "if", "while", "for", "with" }, joins = new() { "else", "catch", "finally", "from", "as", "of", "in", "instanceof" };
        static bool Letter(char c) => char.IsLetterOrDigit(c) || c is '_' or '$' or '#' or '\\' or '\u200C' or '\u200D' || c > 127 && !char.IsWhiteSpace(c) && c != '\uFEFF';

        /// <summary>Cuts a script into its words. Stops after the brace that closes what was open before it began, which is how the code inside a `text ${like this}` ends.</summary>
        static int Cut(string s, int i, List<Tok> to, bool inside)
        {
            var open = new Stack<(char c, bool then)>();
            string last = null;
            T kind = T.Mark;
            bool begins = true; // whether a value may begin here: then / opens a pattern, otherwise it divides
            void Add(T k, int end, bool next)
            {
                to?.Add(new Tok(k, i, end));
                last = k == T.Value ? "0" : s[i..Math.Min(end, i + 12)];
                kind = k;
                i = end;
                begins = next;
            }
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c) || c == '\uFEFF')
                {
                    i++;
                    continue;
                }
                char d = i + 1 < s.Length ? s[i + 1] : '\0';
                int e = i + 1;
                if (c == '/' && d is '/' or '*' && c == '/')
                {
                    e = d == '/' ? s.IndexOf('\n', i) : s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    e = e < 0 ? s.Length : d == '/' ? e : e + 2;
                    to?.Add(new Tok(T.Note, i, e));
                    i = e;
                    continue;
                }
                if (c is '"' or '\'')
                {
                    while (e < s.Length && s[e] != c && s[e] != '\n')
                        e += s[e] == '\\' ? 2 : 1;
                    Add(T.Value, Math.Min(e + 1, s.Length), false);
                    continue;
                }
                if (c == '`')
                {
                    while (e < s.Length && s[e] != '`')
                        if (s[e] == '\\')
                            e += 2;
                        else if (s[e] == '$' && e + 1 < s.Length && s[e + 1] == '{')
                            e = Cut(s, e + 2, null, true);
                        else
                            e++;
                    Add(T.Value, Math.Min(e + 1, s.Length), false);
                    continue;
                }
                if (char.IsDigit(c) || c == '.' && char.IsDigit(d))
                {
                    while (e < s.Length && (Letter(s[e]) || s[e] == '.' || s[e] is '+' or '-' && s[e - 1] is 'e' or 'E' && !(c == '0' && d is 'x' or 'X')))
                        e++;
                    Add(T.Value, e, false);
                    continue;
                }
                if (Letter(c))
                {
                    while (e < s.Length && Letter(s[e]))
                        e++;
                    bool of = last is "." or "?.";
                    Add(T.Word, e, !of && before.Contains(s[i..e]));
                    continue;
                }
                if (c == '/' && begins)
                {
                    bool set = false;
                    while (e < s.Length && s[e] != '\n' && (set || s[e] != '/'))
                    {
                        if (s[e] == '\\')
                            e++;
                        else if (s[e] == '[')
                            set = true;
                        else if (s[e] == ']')
                            set = false;
                        e++;
                    }
                    if (e < s.Length && s[e] == '/')
                    {
                        e++;
                        while (e < s.Length && char.IsLetter(s[e]))
                            e++;
                        Add(T.Value, e, false);
                        continue;
                    }
                    e = i + 1;
                }
                if (c is '(' or '[' or '{')
                {
                    open.Push((c, c == '(' && kind == T.Word && asks.Contains(last) || c == '{' && (last is ")" or "=>" or ";" or "{" or "}" or null || kind == T.Word && !(before.Contains(last) && last is not ("do" or "else")))));
                    Add(T.Mark, e, true);
                    continue;
                }
                if (c is ')' or ']' or '}')
                {
                    if (open.Count == 0 && inside && c == '}')
                        return i + 1;
                    bool then = open.Count > 0 && open.Pop().then;
                    Add(T.Mark, e, then);
                    continue;
                }
                foreach (var m in marks)
                    if (string.CompareOrdinal(s, i, m, 0, m.Length) == 0)
                    {
                        e = i + m.Length;
                        break;
                    }
                if (e == i + 2 && c == '?' && d == '.' && e < s.Length && char.IsDigit(s[e]))
                    e = i + 1;
                Add(T.Mark, e, !(e == i + 2 && (c == '+' && d == '+' || c == '-' && d == '-') && !begins));
            }
            return i;
        }

        /// <summary>A bracket that is open. More: a statement in it goes on in the next line, which stands further in.</summary>
        sealed class Box
        {
            public string Open; public bool Lines, Block, Do, Label, Case; public int Asks, More;
        }

        /// <summary>Lays a script out for reading. Lines are only broken after { ; , : and around }, where JavaScript never takes an end of line for the end of a statement.</summary>
        public static Laid Js(string s)
        {
            var l = new List<Tok>();
            Cut(s, 0, l, false);
            string W(int k) => k < 0 || k >= l.Count || l[k].Kind is T.Value or T.Note ? "" : l[k].End - l[k].At > 12 ? "\u2026" : s[l[k].At..l[k].End];
            var ends = new Dictionary<int, int>();
            var heap = new Stack<int>();
            for (int k = 0; k < l.Count; k++)
                if (l[k].Kind == T.Mark)
                {
                    var w = W(k);
                    if (w is "(" or "[" or "{")
                        heap.Push(k);
                    else if (w is ")" or "]" or "}" && heap.Count > 0)
                        ends[heap.Pop()] = k;
                }
            bool Word(int k) => k >= 0 && k < l.Count && l[k].Kind == T.Word;
            bool Operand(int k) => k >= 0 && (l[k].Kind == T.Value || Word(k) && W(k) != "function" && !before.Contains(W(k)) || W(k) is ")" or "]" or "}");
            bool Block(int k) => k == 0 || W(k - 1) is ")" or ";" or "{" or "}" or "=>" or "do" or "else" || Word(k - 1) && !before.Contains(W(k - 1));
            bool Short(int k)
            {
                if (!ends.TryGetValue(k, out int z))
                    return false;
                if (z == k + 1)
                    return true;
                if (Block(k) || l[z].At - l[k].At > 64)
                    return false;
                for (int q = k + 1; q < z; q++)
                    if (l[q].Kind == T.Note || W(q) is "{" or ";")
                        return false;
                return true;
            }
            var o = new StringBuilder(s.Length + s.Length / 3);
            var at = new List<int> { 0 };
            var open = new Stack<Box>();
            open.Push(new Box { Lines = true, Block = true });
            Box closed = null;
            bool cased = false; // the word before closed this; it was the : of a "case"
            for (int k = 0; k < l.Count; k++)
            {
                var t = l[k];
                string w = W(k), was = W(k - 1);
                Box shut = w is ")" or "]" or "}" && open.Count > 1 ? open.Pop() : null, box = open.Peek();
                if (k > 0)
                {
                    bool own = s.AsSpan(l[k - 1].End, t.At - l[k - 1].End).Contains('\n'), nl = own; // the script's own end of line may mean something, so it stays
                    bool label = box.Block && Word(k) && (w == "case" || w == "default" && W(k + 1) == ":") && (own || cased || was is "{" or ";" or "}");
                    if (label || cased)
                        nl = true;
                    else if (shut != null)
                        nl |= shut.Lines && was != "{";
                    else if (was is "{" or ";" or ",")
                        nl |= box.Lines;
                    else if (was == "}" && closed is { } c && (c.Lines || c.Block) && !(c.Do && w == "while"))
                        nl |= t.Kind == T.Word ? !joins.Contains(w) : t.Kind == T.Value ? c.Block : w is "{" or "!" or "~" or "++" or "--" || c.Block && w is "[" or "@";
                    if (nl)
                    {
                        if (shut == null)
                        {
                            if (was == ",")
                                box.More = box.Block ? 1 : 0;
                            else if (label || cased || was is "{" or ";" or "}")
                                box.More = 0;
                        }
                        if (label)
                        {
                            box.Case = false;
                            box.Label = true;
                        }
                        while (o[^1] == ' ')
                            o.Length--;
                        o.Append('\n').Append('\t', open.Sum(b => (b.Lines ? 1 : 0) + b.More + (b.Case ? 1 : 0)) - 1);
                        at.Add(t.At);
                    }
                    else if (t.At > l[k - 1].End || t.Kind == T.Note || l[k - 1].Kind == T.Note || Gap())
                        o.Append(' ');
                    bool Gap() => was is "," or ";" or "?" or ":" || w == "?" || w == ":" && box.Asks > 0 || spaced.Contains(w) && Operand(k - 1) || spaced.Contains(was) && Operand(k - 2) || w == "{" && !(was is "(" or "[" or "!" or "...")
                        || was is ")" or "}" && (Word(k) || was == ")" && t.Kind == T.Value) || t.Kind == T.Value && Word(k - 1) && s[t.At] != '`' || w == "(" && Word(k - 1) && W(k - 2) != "." && (asks.Contains(was) || was is "switch" or "catch")
                        || Word(k - 1) && before.Contains(was) && W(k - 2) != "." && t.Kind == T.Mark && !(w is ";" or "," or ")" or "]" or "}" or ":" or "." or "*") && !(was == "of" && w == "(") || (shut ?? box) is { Open: "{", Lines: false } && (was == "{") != (w == "}");
                }
                closed = shut;
                bool choice = cased;
                cased = false;
                if (w is "(" or "[" or "{")
                    open.Push(new Box { Open = w, Lines = w == "{" && (choice || !Short(k)), Block = w == "{" && (choice || Block(k)), Do = W(k - 1) == "do" });
                else if (w == "?")
                    box.Asks++;
                else if (w == ":")
                {
                    if (box.Asks > 0)
                        box.Asks--;
                    else if (box.Label)
                    {
                        box.Label = false;
                        box.Case = cased = true;
                    }
                }
                else if (w == ";" && box.Block)
                    box.More = 0;
                int from = t.At;
                for (int q = t.At; q < t.End; q++)
                    if (s[q] == '\n')
                    {
                        o.Append(s, from, q - from).Append('\n');
                        at.Add(q + 1);
                        from = q + 1;
                    }
                o.Append(s, from, t.End - from);
            }
            return new Laid(s, o.ToString(), at);
        }
    }
}
