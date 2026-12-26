using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace PCEngine
{
    /// <summary>What Windows' and C's own functions call their parameters, and the names of numbers given to them: 0x20 for vKey is VK_SPACE. Made by tools/takes.py.</summary>
    public static class Takes
    {
        static readonly Lazy<(Dictionary<string, string[]> of, Dictionary<string, Dictionary<long, string>> numbers)> all = new(() =>
        {
            var of = new Dictionary<string, string[]>();
            var numbers = new Dictionary<string, Dictionary<long, string>>();
            using var f = typeof(Takes).Assembly.GetManifestResourceStream("takes");
            if (f == null)
                return (of, numbers);
            using var r = new StreamReader(new GZipStream(f, CompressionMode.Decompress));
            bool second = false;
            while (r.ReadLine() is { } l)
            {
                if (l == "=")
                {
                    second = true;
                    continue;
                }
                int c = l.IndexOf(second ? '=' : ':');
                if (!second)
                {
                    of[l[..c]] = l[(c + 1)..].Split(',');
                    continue;
                }
                var kind = Kinds.First(k => l.StartsWith(k));
                if (!numbers.TryGetValue(kind, out var d))
                    numbers[kind] = d = new();
                d.TryAdd(long.Parse(l[(c + 1)..]), l[..c]);
            }
            return (of, numbers);
        });
        static readonly string[] Kinds = { "VK_", "PAGE_", "MEM_", "GENERIC_", "FILE_SHARE_", "WM_", "SW_", "SM_", "PROCESS_" };
        /// <summary>The names of a function's parameters, "..." for any number of more. Null when it isn't known. A name may have its file in front.</summary>
        public static string[] Of(string function) => Raw(function) is { } r ? Plain(r).Select(x => x.TrimStart('%', '#')).ToArray() : null;
        static string[] Raw(string function) => function == null ? null : all.Value.of.GetValueOrDefault(function[(function.LastIndexOf('!') + 1)..]); static IEnumerable<string> Plain(string[] r)
        {
            var first = Lead(r[0]).rest;
            return r.Length == 1 && first == "" ? Array.Empty<string>() : r.Skip(1).Prepend(first);
        }
        /// <summary>Before the first parameter: ; for C's way of calling, where the caller cleans up, and ~ for an answer that is a decimal number.</summary>
        static (bool c, bool real, string rest) Lead(string s)
        {
            bool c = s.StartsWith(';'), real = s.StartsWith(c ? ";~" : "~");
            return (c, real, s[((c ? 1 : 0) + (real ? 1 : 0))..]);
        }
        /// <summary>How such a function takes its values. Null when it isn't known or takes any number of them.</summary>
        public static Shape1 Shape(string function, bool x64)
        {
            if (Raw(function) is not { } r)
                return null;
            var (c, real, _) = Lead(r[0]);
            var l = Plain(r).ToList();
            if (l.Contains("..."))
                return null;
            var s = new Shape1 { Known = true, Fpu = real && !x64 };
            if (!x64)
            {
                s.Stack = l.Sum(x => x.TrimStart('%').StartsWith('#') ? 2 : 1);
                s.Pops = c ? 0 : s.Stack * 4;
                return s;
            }
            for (int i = 0; i < Math.Min(4, l.Count); i++)
                if (l[i].StartsWith('%'))
                    s.Real |= 1 << i;
                else
                    s.Whole |= 1 << i;
            s.Stack = Math.Max(0, l.Count - 4);
            return s;
        }
        /// <summary>A number as the headers of Windows call it: one name, or several that are added up.</summary>
        public static string Number(string function, string takes, long v)
        {
            function = function[(function.LastIndexOf('!') + 1)..];
            var (kind, sum) = takes switch
            {
                "vKey" or "nVirtKey" => ("VK_", false),
                "flProtect" or "flNewProtect" => ("PAGE_", true),
                "flAllocationType" or "dwFreeType" => ("MEM_", true),
                "dwShareMode" => ("FILE_SHARE_", true),
                "Msg" or "wMsg" or "uMsg" or "message" => ("WM_", false),
                "nCmdShow" => ("SW_", false),
                "nIndex" when function.StartsWith("GetSystemMetrics") => ("SM_", false),
                "dwDesiredAccess" when function.StartsWith("CreateFile") => ("GENERIC_", true),
                "dwDesiredAccess" when function == "OpenProcess" => ("PROCESS_", true),
                _ => (null, false)
            };
            if (kind == null || !all.Value.numbers.TryGetValue(kind, out var d))
                return null;
            v &= 0xFFFFFFFF;
            if (d.TryGetValue(v, out var one))
                return one;
            if (!sum || v == 0)
                return null;
            var o = new List<string>();
            foreach (var (bit, n) in d.Where(x => x.Key != 0 && (x.Key & (x.Key - 1)) == 0).OrderBy(x => x.Key))
                if ((v & bit) != 0)
                {
                    o.Add(n);
                    v &= ~bit;
                }
            return v == 0 ? string.Join(" | ", o) : null;
        }
    }
}
