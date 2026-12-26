using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;

namespace PCEngine
{
    /// <summary>
    /// Many games give their types (components above all) numbers, and ask the compiler for the type's name to do it: "GetTypeName&lt;struct eoc::HealthComponent&gt;(void)".
    /// The function with such a text stores a number, and everything that wants a HealthComponent reads that number. So the number gets the type's name.
    /// </summary>
    public static class TypeIds
    {
        /* as Microsoft's compiler writes it, then as GCC and Clang do */
        static readonly Regex ms = new(@"__(?:cdecl|thiscall|vectorcall|fastcall|stdcall|clrcall) [^<>()]*<(.+)>(?:::[^<>()]+)?\([^()]*\)", RegexOptions.Compiled), other = new(@"\[(?:with )?\w+ = ([^;\]]+)[;\]]", RegexOptions.Compiled), kinds = new(@"\b(?:struct|class|enum|union) ", RegexOptions.Compiled);

        /// <summary>The one type a compiler's text is about: "" when it is about more than one, null when it isn't such a text.</summary>
        public static string Of(string text)
        {
            var m = ms.Match(text);
            bool micro = m.Success;
            if (!micro && (!text.Contains(" = ") || !(m = other.Match(text)).Success))
                return null;
            var t = m.Groups[1].Value;
            if (micro && !kinds.IsMatch(t))
                return null;
            int deep = 0;
            foreach (char c in t)
            {
                if (c is '<' or '(' or '[')
                    deep++;
                else if (c is '>' or ')' or ']')
                    deep--;
                else if (c == ',' && deep == 0)
                    return "";
            }
            t = kinds.Replace(t, "").Trim();
            if (t.StartsWith("const "))
                t = t[6..];
            if (t.EndsWith(" const"))
                t = t[..^6];
            return t.Length > 100 || t.IndexOfAny(new[] { '*', '&', '(', '`', '{' }) >= 0 ? "" : t.Replace(" ", "");
        }

        /// <summary>Where the numbers are kept, and whose they are.</summary>
        public static Dictionary<int, string> In(Analysis a)
        {
            var about = new Dictionary<int, string>();
            foreach (var s in a.Strings)
                if (!s.Wide && Of(s.Text) is { } t)
                    foreach (var (from, kind) in a.RefsTo(a.Base + s.At))
                        if (kind != RefKind.Data && a.Function(from).start is not 0 and var f)
                        {
                            int at = (int)(f - a.Base);
                            about[at] = about.TryGetValue(at, out var was) && was != t ? "" : t;
                        }
            var o = new Dictionary<int, string>();
            var stores = new List<(long f, string t, HashSet<int> to)>();
            var by = new Dictionary<int, string>();
            var shared = new HashSet<int>(); /* a counter that every type takes its number from */
            var used = new Dictionary<string, int>();
            foreach (var (f, t) in about.OrderBy(x => x.Key))
            {
                var stored = new HashSet<int>();
                var (start, end) = a.Function(a.Base + f);
                if (end - start > 0x800)
                    continue;
                var d = Decoder.Create(a.Is64 ? 64 : 32, new ByteArrayCodeReader(a.Image, f, (int)(end - start)), (ulong)start);
                while ((long)d.IP < end)
                {
                    d.Decode(out var i);
                    if (i.IsInvalid)
                        break;
                    if (i.Mnemonic != Mnemonic.Mov || i.Op0Kind != OpKind.Memory || i.MemorySize is not (MemorySize.UInt32 or MemorySize.Int32) || !(i.IsIPRelativeMemoryOperand || i.MemoryBase == Register.None && i.MemoryIndex == Register.None))
                        continue;
                    long to = (long)i.MemoryDisplacement64;
                    if (to >= a.Base && to < a.Base + a.Module.Size)
                        stored.Add((int)(to - a.Base));
                }
                stores.Add((start, t, stored));
                foreach (int x in stored)
                    if (t == "" || !by.TryAdd(x, t) && by[x] != t)
                        shared.Add(x);
            }
            foreach (var (start, t, stored) in stores)
            {
                var read = stored.Where(x => !shared.Contains(x)).Where(x => a.RefsTo(a.Base + x).Any(r => r.kind == RefKind.Read && a.Function(r.from).start != start)).ToList();
                if (read.Count == 1)
                    o[read[0]] = t;
            }
            foreach (int x in o.Keys.OrderBy(x => x).ToList())
            {
                int n = used[o[x]] = used.GetValueOrDefault(o[x]) + 1;
                o[x] += n == 1 ? "::id" : "::id" + n;
            }
            return o;
        }
    }
}
