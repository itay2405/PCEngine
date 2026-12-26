using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>
    /// Recognises well-known code by the numbers it can't do without: a random generator has its multiplier, a checksum its table.
    /// They tell what an unnamed function does before a line of it is read.
    /// </summary>
    public static class Finds
    {
        public sealed record Find(string Sort, string What, string Why, long At, string Text = null);
        /// <summary>Numbers inside instructions. All of a row must be in one function.</summary>
        static readonly (string sort, string what, string why, ulong[] of)[] InCode =
        {
            ("Random", "C's rand()", "The plain random generator of Microsoft's C library. Loot, critical hits and enemy choices often start here: its callers are worth a look.", new ulong[] { 0x343FDul, 0x269EC3 }),
            ("Random", "Mersenne Twister", "A random generator. This part refills its 624 numbers.", new ulong[] { 0x9908B0DFul }),
            ("Random", "Seeding a random generator", "Spreads a seed over a generator's numbers, for the Mersenne Twister and for Unity's Random. Whoever calls it decides the seed: the same seed gives the same dungeon or loot.", new ulong[] { 0x6C078965ul }),
            ("Random", "Unreal's random stream", "FRandomStream and FMath::SRand. A fixed seed makes everything it decides the same each time.", new ulong[] { 0xBB38435ul, 0x3619636B }),
            ("Random", "PCG", "A small modern random generator.", new ulong[] { 0x5851F42D4C957F2Dul }), ("Random", "SplitMix64", "A random generator, mostly used to seed others.", new ulong[] { 0xBF58476D1CE4E5B9ul }), ("Random", "Java's Random", "The generator of java.util.Random, as Minecraft uses it for its worlds.", new ulong[] { 0x5DEECE66Dul }),
            ("Hash", "FNV-1a, 32 bits", "Turns a name into a number. Games look up items, events and files by it, so the names themselves may be missing from memory.", new ulong[] { 0x811C9DC5ul, 0x1000193 }), ("Hash", "FNV-1a, 64 bits", "Turns a name into a number. Games look up items, events and files by it, so the names themselves may be missing from memory.", new ulong[] { 0xCBF29CE484222325ul, 0x100000001B3 }),
            ("Hash", "MurmurHash3", "A fast hash, for tables and names.", new ulong[] { 0xCC9E2D51ul, 0x1B873593 }), ("Hash", "MurmurHash2", "A fast hash, for tables and names.", new ulong[] { 0x5BD1E995ul }), ("Hash", "xxHash, 32 bits", "A fast hash, often over whole files or save games.", new ulong[] { 0x9E3779B1ul, 0x85EBCA77 }), ("Hash", "xxHash, 64 bits", "A fast hash, often over whole files or save games.", new ulong[] { 0x9E3779B185EBCA87ul }),
            ("Checksum", "CRC-32", "A checksum. If a changed save game is refused, the check is near this.", new ulong[] { 0xEDB88320ul }), ("Checksum", "MD5", "A checksum of 16 bytes. If a changed save game is refused, the check is near this.", new ulong[] { 0xD76AA478ul }), ("Checksum", "SHA-1", "A checksum of 20 bytes, for files and signatures.", new ulong[] { 0xCA62C1D6ul, 0x5A827999 }), ("Checksum", "SHA-256", "A checksum of 32 bytes, for files and signatures.", new ulong[] { 0x428A2F98ul }),
            ("Cipher", "TEA or a hash mixer", "The golden ratio as a number. The small ciphers TEA and XTEA use it to hide save games; hash tables use it to mix.", new ulong[] { 0x9E3779B9ul }), ("Math", "Fast inverse square root", "The trick from Quake III for the length of a vector.", new ulong[] { 0x5F3759DFul }),
        };
        /// <summary>Tables outside the code.</summary>
        static readonly (string sort, string what, string why, string bytes)[] InData =
        {
            ("Checksum", "CRC-32 table", "A checksum works with this table. If a changed save game is refused, the check is in the code that reads it.", "00000000963007772C610EEE"), ("Checksum", "SHA-256 table", "The constants of SHA-256, a checksum of 32 bytes.", "982F8A4291443771"), ("Checksum", "MD5 table", "The constants of MD5, a checksum of 16 bytes.", "78A46AD756B7C7E8"),
            ("Cipher", "AES, encrypting", "The table of the AES cipher. Save games and network messages are hidden with it; the key is passed to the code that uses this.", "637C777BF26B6FC5"), ("Cipher", "AES, decrypting", "The reverse table of the AES cipher. The code that uses it opens what was hidden: after it runs, the plain text is in memory.", "52096AD53036A538"), ("Cipher", "Blowfish", "The table of the Blowfish cipher, found in older games.", "886A3F24D308A385"),
            ("Packing", "Base64 alphabet", "Turns bytes into letters. Save games and server answers are often kept this way.", Convert.ToHexString(Encoding.ASCII.GetBytes("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/"))), ("Packing", "zlib, unpacking", "Unpacks files. What it writes is the plain content of the game's archives.", Convert.ToHexString(Encoding.ASCII.GetBytes(" inflate 1."))), ("Packing", "zlib, packing", "Packs files and save games.", Convert.ToHexString(Encoding.ASCII.GetBytes(" deflate 1."))),
        };
        static readonly (string what, string why, uint bits)[] Numbers =
        {
            ("Degrees to radians", "Code that uses this number turns angles: cameras, aiming and rotating objects.", 0x3C8EFA35), ("Radians to degrees", "Code that uses this number works out angles, often where something looks or aims.", 0x42652EE1), ("Gravity, 9.81", "The pull of gravity in metres. Where it is used, falling and jumping are worked out.", 0x411CF5C3), ("Gravity, 980", "The pull of gravity in centimetres, as Unreal has it.", 0x44750000), ("Gravity, -980", "The pull of gravity in centimetres, as Unreal has it.", 0xC4750000),
        };
        static readonly Regex Left = new(@"(?<![a-z])(cheats?|cheat_?\w+|god_?mode|no_?clip|debug_?(menu|mode|cam(era)?|console|draw)|dev_?(menu|mode|console|cheats?)|infinite_?(ammo|health|mana|stamina|money)|unlock_?all|invincib\w+|invulnerab\w+|free_?cam|give_?(all|item|weapon|money|gold)|kill_?all|one_?hit_?kill|skip_?level|spawn_?(enemy|item|boss))(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Guard = new(@"EasyAntiCheat|BattlEye|nProtect|XIGNCODE|\bVMProtect|\bThemida|\bDenuvo|\bEQU8\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>Whether a text looks like something the developers left in for themselves: "god mode", "noclip", "debug menu".</summary>
        public static bool IsLeftover(string s) => s.Length < 200 && Left.IsMatch(Regex.Replace(s, "(?<=[a-z])(?=[A-Z])| ", "_"));

        public static List<Find> Of(Analysis a)
        {
            var o = new List<Find>();
            var img = a.Image;
            var seen = new HashSet<(string, long)>();
            foreach (var (sort, what, why, of) in InCode)
                foreach (var f in Holding(a, of[0]))
                {
                    if (!seen.Add((what, f)))
                        continue;
                    if (of.Skip(1).All(v => Holding(a, v).Contains(f)))
                        o.Add(new(sort, what, why, f));
                }
            foreach (var (sort, what, why, bytes) in InData)
            {
                var b = Convert.FromHexString(bytes);
                foreach (var s in a.Sections.Where(s => !s.code))
                    for (int at = s.at, end = Math.Min(img.Length, s.at + s.size); at < end;)
                    {
                        int i = img.AsSpan(at, end - at).IndexOf(b);
                        if (i < 0)
                            break;
                        o.Add(new(sort, what, why, a.Base + at + i));
                        at += i + b.Length;
                    }
            }
            foreach (var (what, why, bits) in Numbers)
                foreach (var s in a.Sections.Where(s => !s.code && !s.write))
                    for (int at = s.at + 3 & ~3, end = Math.Min(img.Length, s.at + s.size) - 4; at <= end; at += 4)
                        if (BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(at)) == bits && a.RefsTo(a.Base + at).Any(r => r.kind != RefKind.Data))
                            o.Add(new("Math", what, why, a.Base + at));
            foreach (var s in a.Strings)
                if (IsLeftover(s.Text))
                    o.Add(new("Left in", s.Text, "A text about cheating or testing. If the code that uses it is still there, the developers' own switch may be too.", a.Base + s.At, s.Text));
                else if (s.Text.Length < 200 && Guard.IsMatch(s.Text))
                    o.Add(new("Protection", s.Text, "Names a program that protects games. Changing a game that runs one can get you banned.", a.Base + s.At, s.Text));
            return o;
        }
        /// <summary>The functions with an instruction that holds a number. The bytes are looked for first, then the instruction is read to be sure they aren't there by chance.</summary>
        static HashSet<long> Holding(Analysis a, ulong v)
        {
            var o = new HashSet<long>();
            var b = BitConverter.GetBytes(v);
            if (v <= uint.MaxValue)
                b = b[..4];
            else if (!a.Is64)
                return o;
            var img = a.Image;
            foreach (var s in a.Sections.Where(s => s.code))
                for (int at = s.at, end = Math.Min(img.Length, s.at + s.size); at < end;)
                {
                    int i = img.AsSpan(at, end - at).IndexOf(b);
                    if (i < 0)
                        break;
                    at += i;
                    var (start, stop) = a.Function(a.Base + at);
                    if (start != 0 && !o.Contains(start))
                    {
                        int f = (int)(start - a.Base), n = (int)Math.Min(stop - start, img.Length - f);
                        var d = Iced.Intel.Decoder.Create(a.Is64 ? 64 : 32, new ByteArrayCodeReader(img, f, n), (ulong)start);
                        while (d.IP < (ulong)stop && d.IP <= (ulong)(a.Base + at))
                        {
                            d.Decode(out var x);
                            if (x.IsInvalid)
                                break;
                            if (x.NextIP > (ulong)(a.Base + at) && Has(x, v))
                                o.Add(a.Owner(start) is var w and not 0 ? w : start);
                        }
                    }
                    at++;
                }
            return o;
        }
        static bool Has(in Instruction x, ulong v)
        {
            for (int k = 0; k < x.OpCount; k++)
                if (x.GetOpKind(k) is >= OpKind.Immediate8 and <= OpKind.Immediate32to64 && (x.GetImmediate(k) == v || v <= uint.MaxValue && (uint)x.GetImmediate(k) == v))
                    return true;
            return (x.MemoryDisplacement64 == v || (uint)x.MemoryDisplacement64 == v) && !x.IsIPRelativeMemoryOperand && x.Mnemonic == Mnemonic.Lea;
        }
    }
}
