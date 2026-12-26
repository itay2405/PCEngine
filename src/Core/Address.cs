using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCEngine
{
    /// <summary>A way to an address that works after a restart: a place in a module, then pointers to follow. Written "game.exe+1A20 > 10 > 58".</summary>
    public class Address
    {
        public string Module; public long Offset; public int[] Steps = Array.Empty<int>();
        public bool Stable => Module != null; /// <summary>It starts with names from the game itself: @me.Stats.Health.</summary>
        public bool Named => Module?.StartsWith('@') == true;

        public long Resolve(Proc p)
        {
            long a = Offset;
            if (Module != null)
            {
                var m = (Named ? null : p.Mod(Module)?.Base) ?? p.Lookup?.Invoke(Module);
                if (m is null or 0)
                    return 0;
                a += m.Value;
            }
            return p.Ptr(a, Steps);
        }

        public static Address Of(Proc p, long at)
        {
            var m = p.Modules().FirstOrDefault(x => at >= x.Base && at < x.Base + x.Size);
            return m == null ? new Address { Offset = at } : new Address { Module = m.Name, Offset = at - m.Base };
        }

        static string Hex(long v) => v < 0 ? "-" + (-v).ToString("X") : v.ToString("X");
        public override string ToString() => (Module == null ? Hex(Offset) : Named && Offset == 0 ? Module : $"{Module}+{Hex(Offset)}") + string.Concat(Steps.Select(s => " > " + Hex(s)));

        /// <summary>Null when the text isn't an address. Names: words such as those a script registers count too.</summary>
        public static Address Parse(string s, bool names = false)
        {
            var parts = (s ?? "").Split('>').Select(x => x.Trim()).ToArray();
            if (parts[0] == "")
                return null;
            long? H(string x)
            {
                bool neg = x.StartsWith("-");
                x = x.TrimStart('-', '+').Trim();
                if (x.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    x = x.Substring(2);
                return long.TryParse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? neg ? -v : v : null;
            }
            var a = new Address();
            int plus = parts[0].LastIndexOf('+');
            long? off;
            if (plus > 0 && H(parts[0].Substring(0, plus)) is long l)
                off = l + H(parts[0].Substring(plus + 1)); // plain sums work too
            else if (plus > 0)
            {
                a.Module = parts[0].Substring(0, plus).Trim();
                off = H(parts[0].Substring(plus + 1));
            }
            else
            {
                off = H(parts[0]);
                if (off == null && (parts[0].Contains('.') || names && parts[0].All(c => char.IsLetterOrDigit(c) || c == '_')))
                {
                    a.Module = parts[0];
                    off = 0;
                }
            }
            var steps = parts.Skip(1).Select(H).ToArray();
            if (off == null || steps.Any(x => x is null or > int.MaxValue or < -int.MaxValue))
                return null;
            a.Offset = off.Value;
            a.Steps = steps.Select(x => (int)x.Value).ToArray();
            return a;
        }
    }
}
