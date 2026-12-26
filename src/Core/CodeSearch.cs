using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    public enum Seek
    {
        Text, Number, Bytes
    }

    /// <summary>Searches a program's instructions: by how they read, by a number in them, or by raw bytes.</summary>
    public static class CodeSearch
    {
        public sealed record Hit(long At, string How);
        public const int Most = 5000;
        static readonly HashSet<string> Words = Enum.GetNames<Mnemonic>().Select(x => x.ToLowerInvariant()).ToHashSet(), Fixed = Enum.GetNames<Register>().Select(x => x.ToLowerInvariant()).Concat(new[] { "ptr", "byte", "word", "dword", "qword", "tbyte", "xmmword", "ymmword", "st", "offset" }).ToHashSet();
        /// <summary>Other names for the same conditions, as other tools write them.</summary>
        static readonly Dictionary<string, string> Same = new() { ["z"] = "e", ["nz"] = "ne", ["c"] = "b", ["nae"] = "b", ["nc"] = "ae", ["nb"] = "ae", ["na"] = "be", ["nbe"] = "a", ["nge"] = "l", ["nl"] = "ge", ["ng"] = "le", ["nle"] = "g", ["pe"] = "p", ["po"] = "np" };

        /// <summary>Everything that matches, in order of address. At most <see cref="Most"/>, then cut is true. name turns a word into an address, for "call HurtEntity".</summary>
        public static List<Hit> Find(Analysis a, Seek how, string text, out bool cut, Func<string, long> name = null, CancellationToken stop = default)
        {
            text = (text ?? "").Trim();
            if (text == "")
                throw new ArgumentException("Type what to look for.");
            var o = how switch
            {
                Seek.Bytes => Raw(a, text, stop),
                Seek.Number => Number(a, text, stop),
                _ => Read(a, text, name, stop)
            };
            cut = o.Count > Most;
            if (cut)
                o.RemoveRange(Most, o.Count - Most);
            return o;
        }

        // ---- how a line reads ----

        /// <summary>A line as something to search for: its registers may be others, its numbers and offsets stay.</summary>
        public static string Like(Instruction i)
        {
            var s = Code.Text(i);
            if (i.IsCallNear || i.OpCount == 0)
                return s;
            if (i.IsJccShortOrNear || i.IsJmpShortOrNear)
                return s.Split(' ')[0] + " *";
            int cut = s.IndexOf(' ');
            return cut < 0 ? s : s[..cut] + Regex.Replace(s[cut..], @"\b[a-z][a-z0-9]*\b(?! ptr\b)", m => Enum.TryParse<Register>(m.Value, true, out var r) && r is not (Register.RIP or Register.RSP or Register.ESP) ? "*" : m.Value).Replace("***", "*");
        }
        sealed record Line(Regex Is, Mnemonic Only);
        static string Plain(string s, bool sizes)
        {
            s = s.ToLowerInvariant();
            if (!sizes)
                s = Regex.Replace(s, @"\b(?:byte|word|dword|fword|qword|tbyte|xmmword|ymmword|zmmword|oword) (?:ptr|bcst) ", "");
            s = Regex.Replace(s, @"\b(?:short|near) ", "");
            s = Regex.Replace(s, @"(\w)\s*\*\s*([1248]\b)", "$1*$2");
            return Regex.Replace(Regex.Replace(Regex.Replace(s, @"\s*([,+\-\]:])\s*", "$1"), @"\[\s+", "["), @"\s+", " ").Trim();
        }
        static Line Make(string part, bool sizes, Func<string, long> name)
        {
            var s = Plain(part, sizes);
            if (s == "")
                throw new ArgumentException("One of the lines is empty.");
            var first = s.Split(' ')[0];
            var cc = Regex.Match(first, "^(j|set|cmov)(.+)$");
            if (cc.Success && Same.TryGetValue(cc.Groups[2].Value, out var other))
            {
                var b = cc.Groups[1].Value + other;
                s = b + s[first.Length..];
                first = b;
            }
            bool known = Words.Contains(first), whole = known || first.Contains('*') && !first.Contains('[');
            var r = new StringBuilder(whole ? "^" : "");
            for (int i = 0; i < s.Length;)
            {
                char c = s[i];
                if (c == '*')
                {
                    bool scale = i > 0 && char.IsLetterOrDigit(s[i - 1]) && i + 1 < s.Length && s[i + 1] is '1' or '2' or '4' or '8' && (i + 2 == s.Length || !char.IsLetterOrDigit(s[i + 2]));
                    r.Append(scale ? @"\*" : ".*?");
                    i++;
                    continue;
                }
                if (c == '?')
                {
                    r.Append('.');
                    i++;
                    continue;
                }
                if (!(char.IsLetterOrDigit(c) || c is '_' or '.' or '!'))
                {
                    r.Append(Regex.Escape(c.ToString()));
                    i++;
                    continue;
                }
                int e = i;
                while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] is '_' or '.' or '!'))
                    e++;
                var w = s[i..e];
                bool open = e < s.Length && s[e] is '*' or '?', behind = i > 0 && s[i - 1] is '*' or '?';
                i = e;
                if (char.IsDigit(w[0]) && !(i < s.Length && open) && !behind && Numbers(w) is { Length: > 0 } ns)
                {
                    r.Append("(?<![0-9a-z])(?:" + string.Join("|", ns.Select(n => n < 10 ? n.ToString() : "0x" + n.ToString("x"))) + ")(?![0-9a-z])");
                    continue;
                }
                if (i != w.Length && !Fixed.Contains(w) && !open && name?.Invoke(part.Trim().Substring(Math.Max(0, part.Trim().IndexOf(w, StringComparison.OrdinalIgnoreCase)), w.Length)) is long at && at != 0)
                {
                    r.Append("0x" + at.ToString("x"));
                    continue;
                }
                r.Append(behind ? "" : @"(?<![0-9a-z_])").Append(Regex.Escape(w)).Append(open ? "" : @"(?![0-9a-z_])");
            }
            return new(new Regex(r.ToString(), RegexOptions.CultureInvariant), known && Enum.TryParse<Mnemonic>(first, true, out var m) ? m : Mnemonic.INVALID);
        }
        /// <summary>What a number without 0x may mean: people write offsets as 1C and as 28.</summary>
        static ulong[] Numbers(string w)
        {
            var o = new List<ulong>();
            bool hex = w.StartsWith("0x"), h = w.EndsWith('h');
            if (!hex && !h && ulong.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var d))
                o.Add(d);
            if (ulong.TryParse(hex ? w[2..] : h ? w[..^1] : w, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var x))
                o.Add(x);
            return o.Distinct().ToArray();
        }

        static List<Hit> Read(Analysis a, string text, Func<string, long> name, CancellationToken stop)
        {
            bool sizes = Regex.IsMatch(text, @"\bptr\b", RegexOptions.IgnoreCase);
            var want = text.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x.Trim() != "").Select(x => Make(x, sizes, name)).ToArray();
            if (want.Length == 0)
                throw new ArgumentException("Type what to look for.");
            return Walk(a, stop, () =>
            {
                var f = Code.Writer();
                f.Options.SpaceAfterOperandSeparator = false;
                f.Options.UppercaseHex = false;
                f.Options.ShowBranchSize = false;
                if (!sizes)
                    f.Options.MemorySizeOptions = MemorySizeOptions.Never; /* written as Plain would leave it */
                var s = new StringOutput();
                string Of(in Instruction i)
                {
                    f.Format(i, s);
                    return s.ToStringAndReset();
                }
                bool Is(Line l, in Instruction i) => (l.Only == Mnemonic.INVALID || l.Only == i.Mnemonic) && l.Is.IsMatch(Of(i));
                var last = new Instruction[want.Length];
                int have = 0;
                return (Instruction i, List<Hit> o) =>
                {
                    if (want.Length == 1)
                    {
                        if (Is(want[0], i))
                            o.Add(new((long)i.IP, ""));
                        return;
                    }
                    if (have > 0 && last[have - 1].NextIP != i.IP)
                        have = 0;
                    if (have == want.Length)
                    {
                        Array.Copy(last, 1, last, 0, have - 1);
                        have--;
                    }
                    last[have++] = i;
                    if (have < want.Length)
                        return;
                    for (int k = want.Length - 1; k >= 0; k--)
                        if (!Is(want[k], last[k]))
                            return;
                    o.Add(new((long)last[0].IP, ""));
                };
            });
        }

        // ---- a number ----

        static List<Hit> Number(Analysis a, string text, CancellationToken stop)
        {
            if (text.Length > 2 && text[0] == '"' && text[^1] == '"') // a name: every number that is made from names like that
            {
                var name = text[1..^1];
                var by = new Dictionary<(ulong, int), string>();
                foreach (var w in Hashed.Ways)
                    by.TryAdd((Hashed.Value(w, name), w.Size), w.Name);
                return Walk(a, stop, () => (Instruction i, List<Hit> o) => { for (int k = 0; k < i.OpCount; k++) { var kind = i.GetOpKind(k); if (kind is OpKind.Immediate64 && by.TryGetValue((i.Immediate64, 8), out var way) || kind is OpKind.Immediate32 or OpKind.Immediate32to64 && by.TryGetValue((i.Immediate32, 4), out way) || kind is OpKind.Immediate64 && i.Immediate64 <= uint.MaxValue && by.TryGetValue((i.Immediate64, 4), out way)) { o.Add(new((long)i.IP, way)); return; } } });
            }
            var t = text.Replace("_", "").ToLowerInvariant();
            bool neg = t.StartsWith('-');
            if (neg)
                t = t[1..];
            bool dec = false;
            double real = 0;
            ulong whole = 0;
            bool can = t.StartsWith("0x") ? ulong.TryParse(t[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out whole) : ulong.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out whole);
            if (can)
                real = whole;
            else if (double.TryParse(t.EndsWith('f') ? t[..^1] : t, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out real) && double.IsFinite(real))
                dec = true;
            else if (ulong.TryParse(t.EndsWith('h') ? t[..^1] : t, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out whole))
                real = whole;
            else
                throw new ArgumentException("Type a number: 100, 0x64 or 1.5. Or a name in quotes, for games that keep names as numbers: \"PlayerHealth\".");
            if (neg)
            {
                real = -real;
                whole = 0 - whole;
            }
            bool ints = !dec;
            uint single = BitConverter.SingleToUInt32Bits((float)real);
            ulong twice = BitConverter.DoubleToUInt64Bits(real);
            bool floats = real != 0 && float.IsFinite((float)real);
            uint low = (uint)whole;
            bool small = whole <= uint.MaxValue || neg && (long)whole >= int.MinValue;
            var img = a.Image;
            var fixedParts = a.Sections.Where(s => !s.write).ToArray();
            return Walk(a, stop, () => (Instruction i, List<Hit> o) =>
            {
                string how = null;
                for (int k = 0; k < i.OpCount && how == null; k++)
                {
                    var kind = i.GetOpKind(k);
                    if (kind is >= OpKind.Immediate8 and <= OpKind.Immediate32to64)
                    {
                        ulong v = i.GetImmediate(k);
                        bool eight = kind is OpKind.Immediate64 or OpKind.Immediate32to64 or OpKind.Immediate8to64;
                        if (ints && (v == whole || small && (eight ? v == whole : kind switch
                        {
                            OpKind.Immediate8 => (byte)v == whole || neg && (sbyte)v == (long)whole,
                            OpKind.Immediate16 or OpKind.Immediate8to16 => (ushort)v == (ushort)whole && (whole <= 0xFFFF || neg && (long)whole >= short.MinValue),
                            _ => (uint)v == low
                        })))
                            how = "number";
                        else if (floats && kind is OpKind.Immediate32 && (uint)v == single || floats && kind is OpKind.Immediate64 && v == twice)
                            how = "decimal number";
                        continue;
                    }
                    if (kind != OpKind.Memory)
                        continue;
                    bool set = i.IsIPRelativeMemoryOperand || i.MemoryBase == Register.None && i.MemoryIndex == Register.None;
                    if (!set)
                    {
                        long off = i.MemoryDisplSize == 0 ? 0 : a.Is64 ? (long)i.MemoryDisplacement64 : (int)i.MemoryDisplacement32;
                        if (ints && whole != 0 && off == (long)whole)
                            how = i.MemoryBase is Register.RSP or Register.ESP or Register.RBP or Register.EBP ? "place on the stack" : "field";
                        continue;
                    }
                    long r = (a.Is64 ? (long)i.MemoryDisplacement64 : i.MemoryDisplacement32) - a.Base;
                    if (i.Mnemonic == Mnemonic.Lea || r < 0 || r + 8 > img.Length || !fixedParts.Any(s => r >= s.at && r < s.at + s.size))
                        continue;
                    int at = (int)r; // a constant the compiler put beside the code
                    switch (i.MemorySize)
                    {
                        case MemorySize.Float32:
                        case MemorySize.Packed128_Float32:
                            if (floats && BitConverter.ToUInt32(img, at) == single)
                                how = "constant";
                            break;
                        case MemorySize.Float64:
                        case MemorySize.Packed128_Float64:
                            if (floats && BitConverter.ToUInt64(img, at) == twice)
                                how = "constant";
                            break;
                        case MemorySize.UInt32:
                        case MemorySize.Int32:
                            if (ints && small && whole != 0 && BitConverter.ToUInt32(img, at) == low)
                                how = "constant";
                            break;
                        case MemorySize.UInt64:
                        case MemorySize.Int64:
                            if (ints && whole != 0 && BitConverter.ToUInt64(img, at) == whole)
                                how = "constant";
                            break;
                    }
                }
                if (how != null)
                    o.Add(new((long)i.IP, how));
            });
        }

        // ---- bytes ----

        static List<Hit> Raw(Analysis a, string text, CancellationToken stop)
        {
            var t = Regex.Replace(text, @"0x|\\x|[\s,]", "", RegexOptions.IgnoreCase);
            if (t.Contains('*'))
                t = t.Replace("*", "??");
            if (t.Length % 2 != 0 || !Regex.IsMatch(t, "^(?:[0-9A-Fa-f]{2}|\\?\\?)+$"))
                throw new ArgumentException("Type bytes as 48 8B ?? 05: two signs each, ?? for any.");
            int n = t.Length / 2;
            var b = new byte[n];
            var m = new bool[n];
            for (int i = 0; i < n; i++)
                if (t[i * 2] != '?')
                {
                    b[i] = Convert.ToByte(t.Substring(i * 2, 2), 16);
                    m[i] = true;
                }
            int from = 0, len = 0;
            for (int i = 0; i < n;)
            {
                if (!m[i])
                {
                    i++;
                    continue;
                }
                int e = i;
                while (e < n && m[e])
                    e++;
                if (e - i > len)
                {
                    from = i;
                    len = e - i;
                }
                i = e;
            }
            if (len == 0)
                throw new ArgumentException("At least one byte must be known.");
            var o = new List<Hit>();
            var img = a.Image;
            var key = b.AsSpan(from, len).ToArray(); // the longest known piece is looked for first
            foreach (var s in a.Sections)
                for (int at = s.at; at + n <= Math.Min(s.at + s.size, img.Length);)
                {
                    int k = img.AsSpan(at + from, Math.Min(s.at + s.size, img.Length) - at - from).IndexOf(key);
                    if (k < 0)
                        break;
                    at += k;
                    if (at + n > Math.Min(s.at + s.size, img.Length))
                        break;
                    bool ok = true;
                    for (int i = 0; i < n && ok; i++)
                        ok = !m[i] || img[at + i] == b[i];
                    if (ok)
                    {
                        o.Add(new(a.Base + at, s.code ? "" : s.name));
                        if (o.Count > Most)
                            return o;
                    }
                    at++;
                    if ((o.Count & 255) == 0)
                        stop.ThrowIfCancellationRequested();
                }
            return o;
        }

        // ---- every instruction ----

        static List<Hit> Walk(Analysis a, CancellationToken stop, Func<Action<Instruction, List<Hit>>> make)
        {
            var parts = a.Parts();
            var bag = new ConcurrentBag<List<Hit>>();
            Parallel.ForEach(Partitioner.Create(0, Math.Max(1, parts.Count), 512), new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, range =>
            {
                var o = new List<Hit>();
                var see = make();
                for (int k = range.Item1; k < Math.Min(range.Item2, parts.Count); k++)
                {
                    var (s, e) = parts[k];
                    var d = Decoder.Create(a.Is64 ? 64 : 32, new ByteArrayCodeReader(a.Image, s, e - s), (ulong)(a.Base + s));
                    while ((long)d.IP < a.Base + e)
                    {
                        d.Decode(out var i);
                        if (i.Length == 0)
                            break;
                        if (!i.IsInvalid)
                            see(i, o);
                    }
                }
                if (o.Count > 0)
                    bag.Add(o);
            });
            return bag.SelectMany(x => x).OrderBy(x => x.At).ToList();
        }
    }
}
