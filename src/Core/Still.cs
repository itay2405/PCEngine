using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PCEngine
{
    /// <summary>A program or library read from disk and laid out in memory the way Windows would load it. Nothing in it runs. What is written changes this copy, never the file.</summary>
    public sealed class Still
    {
        public readonly string Path; public readonly Module Module; public readonly bool Is64, Managed; readonly byte[] file, img; readonly List<(int at, int size, int raw, int kept, uint rights)> parts = new(); readonly int head;
        public Still(string path)
        {
            Path = System.IO.Path.GetFullPath(path);
            if (new FileInfo(Path).Length > 1 << 30)
                throw new InvalidOperationException("This file is larger than 1 GB.");
            file = File.ReadAllBytes(Path);
            var no = new InvalidOperationException($"{System.IO.Path.GetFileName(Path)} isn't a Windows program or library.");
            int pe = I(0x3C);
            if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z' || pe < 0x40 || I(pe) != 0x4550)
                throw no;
            int machine = W(pe + 4), opt = pe + 24, magic = W(opt);
            if (machine is not (0x8664 or 0x14C))
                throw new InvalidOperationException("This file is made for another kind of processor.");
            Is64 = machine == 0x8664;
            if (magic != (Is64 ? 0x20B : 0x10B))
                throw no;
            int n = W(pe + 6), whole = I(opt + 56), table = opt + W(pe + 20);
            head = I(opt + 60);
            long at = Is64 ? (long)I(opt + 28) << 32 | (uint)I(opt + 24) : (uint)I(opt + 28);
            if (whole <= 0 || whole > (64L << 20) + 16L * file.Length || head <= 0 || head > whole || n > 512 || opt + 128 > file.Length || at <= 0x10000)
                throw no;
            img = new byte[whole];
            Array.Copy(file, img, Math.Min(head, file.Length));
            Managed = I(opt + (Is64 ? 112 : 96) + 14 * 8) > 0;
            for (int i = 0; i < n; i++)
            {
                int s = table + i * 40, size = Math.Max(I(s + 8), I(s + 16)), to = I(s + 12), kept = I(s + 16), raw = I(s + 20);
                if (to <= 0 || to >= whole || size <= 0)
                    continue;
                size = Math.Min(size, whole - to);
                kept = raw <= 0 || raw >= file.Length ? 0 : Math.Clamp(kept, 0, Math.Min(size, file.Length - raw));
                if (kept > 0)
                    Array.Copy(file, raw, img, to, kept);
                parts.Add((to, size, raw, kept, (uint)I(s + 36)));
            }
            parts.Sort();
            Module = new Module { Name = System.IO.Path.GetFileName(Path), Base = at, Size = whole };
        }
        int I(int at) => at >= 0 && at + 4 <= file.Length ? BitConverter.ToInt32(file, at) : 0; int W(int at) => at >= 0 && at + 2 <= file.Length ? BitConverter.ToUInt16(file, at) : 0;

        /// <summary>How many of n bytes can be read from an address on, copied to where it is told.</summary>
        public byte[] Image => (byte[])img.Clone(); /* the file as it lies in memory */
        public int Read(long a, Span<byte> to)
        {
            long r = a - Module.Base;
            if (r < 0 || r >= img.Length)
                return 0;
            int n = (int)Math.Min(to.Length, img.Length - r);
            img.AsSpan((int)r, n).CopyTo(to);
            return n;
        }
        public void Write(long a, byte[] b)
        {
            long r = a - Module.Base;
            if (r < 0 || r + b.Length > img.Length)
                throw new BadAddress(a);
            b.CopyTo(img, r);
        }

        /// <summary>The run of pages around an address, as Windows would tell it for a loaded file. False behind the end.</summary>
        internal bool Query(long a, out N.MemInfo m)
        {
            m = default;
            long r = a - Module.Base;
            if (r >= img.Length)
                return false;
            if (r < 0)
            {
                m.Base = (IntPtr)(a & ~0xFFFL);
                m.RegionSize = (IntPtr)(Module.Base - (a & ~0xFFFL));
                m.State = 0x10000;
                return true;
            }
            int i = parts.FindLastIndex(p => (p.at & ~0xFFF) <= r) /* by pages, so every answer reaches past a */, from = i < 0 ? 0 : parts[i].at & ~0xFFF, to = i + 1 < parts.Count ? parts[i + 1].at & ~0xFFF : img.Length;
            uint f = i < 0 ? 0 : parts[i].rights;
            bool run = (f & 0x20000000) != 0, write = (f & 0x80000000) != 0;
            m.Base = (IntPtr)(Module.Base + from);
            m.AllocBase = (IntPtr)Module.Base;
            m.RegionSize = (IntPtr)(to - from);
            m.State = 0x1000;
            m.Type = 0x1000000;
            m.Protect = run ? write ? 0x40u : 0x20u : write ? 4u : 2u;
            return true;
        }
        /// <summary>Writes a new file with everything that was changed here. The one it was read from is left alone.</summary>
        public int Save(string path)
        {
            if (System.IO.Path.GetFullPath(path).Equals(Path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose another name, so the original stays as it was.");
            var o = (byte[])file.Clone();
            int n = 0;
            foreach (var p in parts)
                for (int i = 0; i < p.kept; i++)
                    if (o[p.raw + i] != img[p.at + i])
                    {
                        o[p.raw + i] = img[p.at + i];
                        n++;
                    }
            File.WriteAllBytes(path, o);
            return n;
        }
    }

    /// <summary>The names in a .pdb file next to a program, read by Windows' own dbghelp. Only files on this PC: symbol servers are never asked.</summary>
    public static class Pdb
    {
        static readonly object one = new(); static long turn = 0x50434500; // dbghelp isn't made for two callers at once
        /// <summary>Offset, name, and whether it is a function.</summary>
        public static List<(int at, string name, bool code)> Read(string path, Module m)
        {
            var o = new List<(int, string, bool)>();
            if (path == null || !File.Exists(path))
                return o;
            lock (one)
            {
                var h = (IntPtr)(++turn);
                SymSetOptions(0x2 | 0x80 | 0x200 | 0x1000 | 0x10000 | 0x80000); /* plain names, no dialogs, not the _NT_SYMBOL_PATH servers, not the folder the program names itself: it can be on another computer */
                if (!SymInitializeW(h, System.IO.Path.GetDirectoryName(path), false))
                    return o;
                try
                {
                    if (SymLoadModuleExW(h, IntPtr.Zero, path, null, (ulong)m.Base, (uint)m.Size, IntPtr.Zero, 0) == 0)
                        return o;
                    var info = new byte[3264];
                    BitConverter.TryWriteBytes(info, info.Length);
                    if (!SymGetModuleInfoW64(h, (ulong)m.Base, info) || BitConverter.ToInt32(info, 32) != 3)
                        return o; // 3: from a pdb
                    Seen f = (s, _, _) => { long at = Marshal.ReadInt64(s, 56) - m.Base; int tag = Marshal.ReadInt32(s, 72), n = Marshal.ReadInt32(s, 76); if (at > 0 && at < m.Size && tag is 5 or 7 or 10 && n is > 0 and < 2000 && Marshal.PtrToStringUni(s + 84, n).TrimEnd('\0') is { Length: > 0 } name) o.Add(((int)at, name, tag == 5)); return true; };
                    SymEnumSymbolsW(h, (ulong)m.Base, "*", f, IntPtr.Zero);
                    GC.KeepAlive(f);
                }
                finally { SymCleanup(h); }
            }
            return o;
        }
        delegate bool Seen(IntPtr symbol, uint size, IntPtr context);
        /// <summary>The readable name of a C++ symbol: ?push_back@... is std::vector&lt;int&gt;::push_back.</summary>
        public static string Plain(string name)
        {
            lock (one)
            {
                var b = new char[2048];
                uint n = UnDecorateSymbolNameW(name, b, (uint)b.Length, 0x1000);
                return n == 0 ? name : new string(b, 0, (int)n);
            }
        }
        [DllImport("dbghelp", CharSet = CharSet.Unicode)] static extern uint UnDecorateSymbolNameW(string name, [Out] char[] to, uint max, uint flags); [DllImport("dbghelp")] static extern uint SymSetOptions(uint o); [DllImport("dbghelp", CharSet = CharSet.Unicode)] static extern bool SymInitializeW(IntPtr h, string path, bool all); [DllImport("dbghelp")] static extern bool SymCleanup(IntPtr h);
        [DllImport("dbghelp", CharSet = CharSet.Unicode)] static extern ulong SymLoadModuleExW(IntPtr h, IntPtr file, string image, string name, ulong at, uint size, IntPtr data, uint flags); [DllImport("dbghelp")] static extern bool SymGetModuleInfoW64(IntPtr h, ulong at, byte[] info);
        [DllImport("dbghelp", CharSet = CharSet.Unicode)] static extern bool SymEnumSymbolsW(IntPtr h, ulong at, string mask, Seen f, IntPtr context);
    }
}
