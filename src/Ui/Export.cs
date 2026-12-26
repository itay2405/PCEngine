using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>The kept values in forms other tools read.</summary>
    static class Export
    {
        public static string CheatTable(Session s) => PCEngine.CheatTable.Write(s.Entries(), s.Game.Is64);
        /// <summary>Code to paste into a PMod trainer: a method per value that resolves its path, reads it and writes it.</summary>
        public static string PMod(Session s)
        {
            var o = new StringBuilder($"// {s.Title}, from PCEngine. P is the trainer's Proc.\n");
            var used = new HashSet<string>();
            foreach (var k in s.Kept)
            {
                var n = new string(k.Name.Where(char.IsLetterOrDigit).ToArray());
                if (n == "" || char.IsDigit(n[0]))
                    n = "Value" + n;
                while (!used.Add(n))
                    n += "_";
                var a = k.Address.Named ? new Address { Offset = k.At } : k.Address;
                var steps = string.Concat(a.Steps.Select(x => x < 0 ? $", -0x{-x:X}" : $", 0x{x:X}"));
                if (!a.Stable)
                    o.Append("// only until the game restarts: use Find paths first\n");
                o.Append($"long {n}At => P.Ptr({(a.Module == null ? "" : $"P.Mod(\"{a.Module}\").Base + ")}0x{a.Offset:X}{(a.Module == null ? "L" : "")}{steps});\n");
                var (t, read) = k.Kind switch
                {
                    Kind.Float => ("float", "F32"),
                    Kind.Double => ("double", "F64"),
                    Kind.Int64 => ("long", "I64"),
                    Kind.Byte => ("byte", "U8"),
                    Kind.Int16 => ("short", "Read<short>"),
                    Kind.Int32 => ("int", "I32"),
                    _ => (null, null)
                };
                if (t != null)
                    o.Append($"{t} {n} {{ get => P.{read}({n}At); set => P.Write({n}At, value); }}\n");
                else
                    o.Append($"byte[] {n} {{ get => P.Read({n}At, {k.Length}); set => P.Write({n}At, value); }}\n");
            }
            return o.ToString();
        }
    }
}
