using System;
using System.Globalization;

namespace PCEngine
{
    /// <summary>How a game hides a 4-byte number: stored xor a key, plus a key, taken from a key, or times a key.</summary>
    public sealed class Coder
    {
        static readonly int[] parts = { 1000, 100, 10, 10000, 65536, 256, 1000000 };
        public enum Way
        {
            Xor, Plus, From, Times, FloatXor
        }
        public readonly Way How; public readonly int Key; public Coder(Way how, int key)
        {
            How = how;
            Key = key;
        }
        public double Decode(int raw) => How switch { Way.Xor => raw ^ Key, Way.Plus => unchecked(raw - Key), Way.From => unchecked(Key - raw), Way.Times => (double)raw / Key, _ => BitConverter.Int32BitsToSingle(raw ^ Key) };
        public int Encode(double v) => How switch { Way.Xor => (int)v ^ Key, Way.Plus => unchecked((int)v + Key), Way.From => unchecked(Key - (int)v), Way.Times => (int)Math.Round(v * Key), _ => BitConverter.SingleToInt32Bits((float)v) ^ Key };
        /// <summary>A change to what is stored is the same change to the number, only bigger: so a part of each change can count, whatever the number is.</summary>
        public bool Even => How is Way.Times or Way.Plus;
        public string Show(int raw) => Values.Show(Kind.Double, BitConverter.GetBytes(Math.Round(Decode(raw), 4)));
        public override string ToString() => How switch { Way.Xor => $"xor {Key:X}", Way.Plus => $"plus {Key}", Way.From => $"from {Key}", Way.Times => $"times {Key}", _ => $"float xor {Key:X}" };
        /// <summary>"xor 5A5A5A5A", "plus 100", "from 1000", "times 10" or "float xor 1234"; null when it is none of these.</summary>
        public static Coder Parse(string s)
        {
            var w = (s ?? "").Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 2)
                return null;
            bool f = w[0] == "float";
            if (f)
                w = w[1..];
            if (w.Length != 2)
                return null;
            if (w[0] == "xor")
                return uint.TryParse(w[1].StartsWith("0x") ? w[1][2..] : w[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var x) ? new Coder(f ? Way.FloatXor : Way.Xor, (int)x) : null;
            if (f || !int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var k))
                return null;
            return w[0] switch
            {
                "plus" => new(Way.Plus, k),
                "from" => new(Way.From, k),
                "times" when k != 0 => new(Way.Times, k),
                _ => null
            };
        }
        /// <summary>The way that explains both readings: raw1 while the game showed a, raw2 while it showed b. Null when none does. A plain number is "plus 0".</summary>
        public static Coder Of(int raw1, double a, int raw2, double b)
        {
            bool whole = a == Math.Floor(a) && b == Math.Floor(b) && Math.Abs(a) < 1 << 30 && Math.Abs(b) < 1 << 30;
            int x = whole ? (int)a : 0, y = whole ? (int)b : 0;
            if (whole)
            {
                if (raw1 == x && raw2 == y)
                    return new(Way.Plus, 0);
                if ((raw1 ^ x) == (raw2 ^ y))
                    return new(Way.Xor, raw1 ^ x);
                if (x != 0 && raw1 % x == 0 && raw1 / x is var k && Math.Abs((long)k) > 1 && (long)y * k == raw2)
                    return new(Way.Times, k);
                if (unchecked(raw1 - x) == unchecked(raw2 - y))
                    return new(Way.Plus, unchecked(raw1 - x));
                if (unchecked(raw1 + x) == unchecked(raw2 + y))
                    return new(Way.From, unchecked(raw1 + x));
                // counted in tenths, thousandths or 65536ths, with what is left over not shown
                if (x > 0 && y >= 0 && x != y && raw1 / 9 >= x)
                    foreach (int k2 in parts)
                        if (raw1 >= (long)x * k2 - k2 / 2 && raw1 < (x + 1L) * k2 && raw2 >= (long)y * k2 - k2 / 2 && raw2 < (y + 1L) * k2)
                            return new(Way.Times, k2);
            }
            int fa = BitConverter.SingleToInt32Bits((float)a), fb = BitConverter.SingleToInt32Bits((float)b);
            return (raw1 ^ fa) == (raw2 ^ fb) ? new(Way.FloatXor, raw1 ^ fa) : null;
        }
    }
}
