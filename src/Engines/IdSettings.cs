using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// The settings ("cvars") of games made with id Tech 7, by name. The finished game still has them all, those of its developers too.
    /// Each lies in the game's own file: a pointer to itself + 8, its value at +10h as a whole number and at +14h as a decimal one, its name at +30h.
    /// </summary>
    public static class IdSettings
    {
        static Proc of; static Dictionary<string, long> all; static readonly object gate = new();
        /// <summary>Where the value of each is.</summary>
        public static Dictionary<string, long> Of(Proc p)
        {
            lock (gate)
            {
                if (of == p)
                    return all;
                var o = new Dictionary<string, long>();
                if (p.Is64)
                {
                    var b = p.Image(p.Main);
                    long at = p.Main.Base;
                    for (int i = 0; i + 0x38 <= b.Length; i += 8)
                    {
                        if (BitConverter.ToInt64(b, i) != at + i + 8)
                            continue;
                        long name = BitConverter.ToInt64(b, i + 0x30) - at;
                        if (name <= 0 || name >= b.Length)
                            continue;
                        int n = 0;
                        while (n < 64 && name + n < b.Length && (b[name + n] == '_' || b[name + n] < 128 && char.IsLetterOrDigit((char)b[name + n])))
                            n++;
                        if (n > 2 && n < 64 && name + n < b.Length && b[name + n] == 0)
                            o[Encoding.ASCII.GetString(b, (int)name, n)] = at + i + 0x10;
                    }
                }
                of = p;
                return all = o;
            }
        }
    }
}
