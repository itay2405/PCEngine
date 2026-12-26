using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PCEngine
{
    /// <summary>What is known about the insides of some games that keep no names: which number of which class is what, how to get to you, and the cheats that need the game's code changed.</summary>
    public sealed class Lore
    {
        /// <summary>A class, or with a Sign something found from a place in the game's own file: what lies right there, or with a Way the object pointers from there lead to.</summary>
        public sealed class Part
        {
            public string Name, Sign; public int At, Length; public int[] Way; public List<Named> Fields = new(); public bool Fixed => Sign != null && Way == null;
        }
        public sealed record Deed(string Group, string Title, string Line, string Why);
        public string Game; public string[] Exes = Array.Empty<string>(); public uint Stamp; public readonly List<string> Needs = new(); public readonly List<Part> Parts = new(); public readonly List<Deed> Deeds = new();
        static List<Lore> all;
        public static List<Lore> All
        {
            get
            {
                if (all == null)
                    using (var r = new StreamReader(typeof(Lore).Assembly.GetManifestResourceStream("known")))
                        all = Parse(r.ReadToEnd());
                return all;
            }
        }
        /// <summary>What is known about a program: first from files in the folder "known" beside PCEngine's own data, which anyone can write, then from what comes with it.</summary>
        public static Lore Of(string exe)
        {
            var name = Path.GetFileNameWithoutExtension(exe ?? "");
            var own = new List<Lore>();
            var folder = Path.Combine(Log.Folder, "known");
            if (Directory.Exists(folder))
                foreach (var f in Directory.GetFiles(folder, "*.txt"))
                    try
                    {
                        own.AddRange(Parse(File.ReadAllText(f)));
                    }
                    catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException or OverflowException) { Log.Write($"known: {Path.GetFileName(f)}, {e.Message}"); }
            return own.Concat(All).FirstOrDefault(k => k.Exes.Contains(name, StringComparer.OrdinalIgnoreCase));
        }

        public static List<Lore> Parse(string text)
        {
            var o = new List<Lore>();
            int line = 0;
            foreach (var raw in text.Split('\n'))
            {
                line++;
                var s = raw.Trim();
                if (s == "" || s[0] == '#')
                    continue;
                int cut = s.IndexOf(' ');
                var (word, rest) = cut < 0 ? (s, "") : (s[..cut], s[(cut + 1)..].Trim());
                FormatException Bad() => new($"line {line}: {s}");
                if (word != "game" && o.Count == 0)
                    throw Bad();
                var part = o.Count > 0 && o[^1].Parts.Count > 0 ? o[^1].Parts[^1] : null;
                var p = rest.Split('|', StringSplitOptions.TrimEntries);
                int Hex(string x) => int.TryParse(x, NumberStyles.HexNumber, null, out int v) ? v : x.StartsWith("-") && int.TryParse(x[1..], NumberStyles.HexNumber, null, out v) ? -v : throw Bad();
                switch (word)
                {
                    case "game":
                        o.Add(new()
                        {
                            Game = rest
                        });
                        break;
                    case "exe":
                        o[^1].Exes = p;
                        break;
                    case "stamp":
                        o[^1].Stamp = (uint)Hex(rest);
                        break;
                    case "needs":
                        o[^1].Needs.Add(rest);
                        break;
                    case "class":
                    case "switches":
                    case "object":
                        o[^1].Parts.Add(new()
                        {
                            Name = rest,
                            Sign = word == "class" ? null : ""
                        });
                        break;
                    case "at":
                        if (part?.Sign == null || p.Length != 3 && !(p.Length == 1 && rest.StartsWith("+")))
                            throw Bad();
                        part.Sign = p[0];
                        if (p.Length == 3)
                        {
                            part.At = int.Parse(p[1]);
                            part.Length = int.Parse(p[2]);
                        }
                        break;
                    case "way":
                        if (part?.Sign == null)
                            throw Bad();
                        part.Way = rest.Split('>').Select(x => Hex(x.Trim())).ToArray();
                        break;
                    case "cheat":
                        if (p.Length != 4 || !Cheats.Groups.Contains(p[0]))
                            throw Bad();
                        o[^1].Deeds.Add(new(p[0], p[1], p[2], p[3]));
                        break;
                    default:
                        var w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (part == null || w.Length != 3)
                            throw Bad();
                        var spot = w[0].Split(':');
                        int bit = spot.Length == 2 ? int.Parse(spot[1]) : -1;
                        if (spot.Length > 2 || bit is < -1 or > 7 || bit >= 0 && w[1] != "bool")
                            throw Bad();
                        part.Fields.Add(new()
                        {
                            Class = part.Name,
                            Offset = Hex(spot[0]),
                            Name = w[2],
                            Kind = w[1] switch
                            {
                                "int" => Kind.Int32,
                                "float" => Kind.Float,
                                "byte" or "bool" => Kind.Byte,
                                "short" => Kind.Int16,
                                "long" => Kind.Int64,
                                "double" => Kind.Double,
                                _ => throw Bad()
                            },
                            Target = w[1] != "bool" ? null : bit < 0 ? "bool" : "bool, bit " + bit
                        });
                        break;
                }
            }
            return o;
        }

        /// <summary>Whether this is the version of the game the facts are about, as far as they say.</summary>
        public bool Fits(Proc p) => (Stamp == 0 || (uint)p.I32(p.Main.Base + p.I32(p.Main.Base + 0x3C) + 8) == Stamp) && Needs.All(n => n.StartsWith("+") ? n.Contains(' ') && Find(p, p.Main, n) != 0 : p.ScanAll(p.Main, n, 1).Count > 0);
        /// <summary>
        /// Where a piece of code is: "48 8B ?? 05", which has to be there exactly once, or "+1A20 48 8B", which has to be right there.
        /// A place without bytes counts only in the one version of a game PCEngine knows it from. 0: not there.
        /// </summary>
        public static long Find(Proc p, Module m, string sign)
        {
            if (!sign.StartsWith("+"))
            {
                var l = p.ScanAll(m, sign, 2);
                if (l.Count > 1)
                    Log.Write($"known: {sign} is there more than once");
                return l.Count == 1 ? l[0] : 0;
            }
            int cut = sign.IndexOf(' ');
            if (!long.TryParse(cut < 0 ? sign[1..] : sign[1..cut], NumberStyles.HexNumber, null, out long off) || off < 0 || off >= m.Size)
                return 0;
            long at = m.Base + off;
            if (cut < 0)
                return Of(p.Main.Name) is { } k && (k.Stamp != 0 || k.Needs.Count > 0) && m.Base == p.Main.Base && k.Fits(p) ? at : 0;
            var want = sign[cut..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return p.TryRead(at, want.Length, out var b) && want.Zip(b).All(x => x.First.Contains('?') || Convert.ToByte(x.First, 16) == x.Second) ? at : 0;
        }
        /// <summary>The place in the game's own file a part starts from; 0 when its code isn't there.</summary>
        public static long Find(Proc p, Part x)
        {
            long at = Find(p, p.Main, x.Sign);
            if (at != 0 && x.Length > 0)
                at = p.Is64 ? at + x.Length + p.I32(at + x.At) : (uint)p.I32(at + x.At);
            return at >= p.Main.Base && at < p.Main.Base + p.Main.Size ? at : 0;
        }
    }
}
