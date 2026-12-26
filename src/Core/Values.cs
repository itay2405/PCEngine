using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PCEngine
{
    public enum Kind
    {
        Auto, Byte, Int16, Int32, Int64, Float, Double, Text, Bytes, Pointer
    }

    /// <summary>Values as text and as bytes. Numbers are always written with a dot, whatever the PC's language.</summary>
    public static class Values
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        /// <summary>What someone typed for yes or no; null when it is neither, so nonsense is never taken for a no.</summary>
        public static bool? Yes(string t) => t?.Trim().ToLowerInvariant() switch { "true" or "yes" or "1" or "on" => true, "false" or "no" or "0" or "off" => false, _ => null };
        public static int Size(Kind k, int ptr = 8) => k switch { Kind.Byte => 1, Kind.Int16 => 2, Kind.Int32 or Kind.Float => 4, Kind.Int64 or Kind.Double => 8, Kind.Pointer => ptr, _ => 0 };

        public static string Name(Kind k) => k switch
        {
            Kind.Auto => "Any number",
            Kind.Byte => "1-byte number",
            Kind.Int16 => "2-byte number",
            Kind.Int32 => "4-byte number",
            Kind.Int64 => "8-byte number",
            Kind.Float => "Float",
            Kind.Double => "Double",
            Kind.Text => "Text",
            Kind.Bytes => "Bytes",
            _ => "Pointer"
        };

        /// <summary>For narrow columns.</summary>
        public static string Short(Kind k) => Name(k).Replace("-byte number", k == Kind.Byte ? " byte" : " bytes");
        /// <summary>Whether a text takes two bytes a letter: then every second byte is small (0 for English), and in the other way of writing none is.</summary>
        // shortcut: Chinese, Japanese and Korean letters look like the other way, until a value remembers how it was found
        public static bool Wide(ReadOnlySpan<byte> b)
        {
            bool any = false;
            for (int i = 0; i + 1 < b.Length; i += 2)
            {
                if (b[i + 1] >= 0x20)
                    return false;
                any |= b[i] != 0;
            }
            return any && b.Length >= 2 && b.Length % 2 == 0;
        }

        public static string Show(Kind k, ReadOnlySpan<byte> b) => k switch
        {
            Kind.Byte => b[0].ToString(C),
            Kind.Int16 => BitConverter.ToInt16(b).ToString(C),
            Kind.Int32 => BitConverter.ToInt32(b).ToString(C),
            Kind.Int64 => BitConverter.ToInt64(b).ToString(C),
            Kind.Float => Real(BitConverter.ToSingle(b)),
            Kind.Double => Real(BitConverter.ToDouble(b)),
            Kind.Pointer => (b.Length == 8 ? BitConverter.ToInt64(b) : BitConverter.ToUInt32(b)).ToString("X"),
            Kind.Text => (Wide(b) ? Encoding.Unicode : Encoding.UTF8).GetString(b).TrimEnd('\0'),
            _ => string.Join(" ", b.ToArray().Select(x => x.ToString("X2")))
        };

        static string Real(double v) => double.IsFinite(v) && Math.Abs(v) is 0 or (>= 1e-4 and < 1e15) ? v.ToString(Math.Abs(v) >= 1000 ? "0.##" : "0.####", C) : v.ToString("G6", C);

        public static double Number(Kind k, ReadOnlySpan<byte> b) => k switch
        {
            Kind.Byte => b[0],
            Kind.Int16 => BitConverter.ToInt16(b),
            Kind.Int32 => BitConverter.ToInt32(b),
            Kind.Int64 => BitConverter.ToInt64(b),
            Kind.Float => BitConverter.ToSingle(b),
            Kind.Double => BitConverter.ToDouble(b),
            _ => double.NaN
        };

        /// <summary>The bytes to write for a typed value; null when the text isn't a value of that kind.</summary>
        public static byte[] Parse(Kind k, string s, int ptr = 8)
        {
            s = (s ?? "").Trim();
            bool hex = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            switch (k)
            {
                case Kind.Float:
                    return float.TryParse(s, NumberStyles.Float, C, out var f) ? BitConverter.GetBytes(f) : null;
                case Kind.Double:
                    return double.TryParse(s, NumberStyles.Float, C, out var d) ? BitConverter.GetBytes(d) : null;
                case Kind.Text:
                    return Encoding.UTF8.GetBytes(s);
                case Kind.Bytes:
                    try
                    {
                        var (b, m) = Sig.Parse(s);
                        return m.All(x => x) && b.Length > 0 ? b : null;
                    }
                    catch (FormatException) { return null; }
            }
            if (k == Kind.Pointer)
            {
                if (!long.TryParse(hex ? s.Substring(2) : s, NumberStyles.HexNumber, C, out var a))
                    return null;
                return ptr == 8 ? BitConverter.GetBytes(a) : BitConverter.GetBytes((uint)a);
            }
            if (k == Kind.Byte && bool.TryParse(s, out var yes))
                return new[] { (byte)(yes ? 1 : 0) };
            if (!(hex ? long.TryParse(s.AsSpan(2), NumberStyles.HexNumber, C, out var v) : long.TryParse(s, NumberStyles.Integer, C, out v) || k == Kind.Int64 && ulong.TryParse(s, NumberStyles.Integer, C, out var u) && (v = unchecked((long)u)) < 0))
                return null;
            return k switch
            {
                Kind.Byte => v is >= -128 and <= 255 ? new[] { (byte)v } : null,
                Kind.Int16 => v is >= short.MinValue and <= ushort.MaxValue ? BitConverter.GetBytes((short)v) : null,
                Kind.Int32 => v is >= int.MinValue and <= uint.MaxValue ? BitConverter.GetBytes((int)v) : null,
                Kind.Int64 => BitConverter.GetBytes(v),
                _ => null
            };
        }

        /// <summary>The spread of real values a number on screen can stand for: a bar that says 82 may hold 81.4 or 82.9.</summary>
        public static (double lo, double hi) Around(string s)
        {
            var v = double.Parse(s, NumberStyles.Float, C);
            int dot = s.IndexOf('.');
            double slack = dot < 0 ? (Math.Abs(v) >= 2 ? 0.9999 : 0) : Math.Pow(10, -(s.Length - dot - 1)) * 0.9999;
            return (v - slack, v + slack);
        }
    }
}
