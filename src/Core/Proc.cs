using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PCEngine
{
    /// <summary>A module (exe or dll) loaded in the game.</summary>
    public class Module
    {
        public string Name; public long Base; public int Size;
    }

    /// <summary>
    /// The game's memory, from outside: read, write, find code by its bytes, patch code, run a function of the game.
    /// Everything PCEngine changes is put back when the cheat is turned off or PCEngine lets go of the game.
    /// </summary>
    public sealed class Proc : IDisposable
    {
        public readonly Process Process; /// <summary>What is changed in its code right now, kept on disk in case PCEngine ends without putting it back.</summary>
        public readonly Journal Journal;
        readonly IntPtr h;
        public readonly bool Is64;
        readonly Dictionary<string, byte[]> images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly List<long> allocations = new List<long>();
        readonly List<Action> releases = new List<Action>();
        /// <summary>Run when PCEngine lets go of the game, newest first: code patches put back before their memory is freed.</summary>
        public void OnRelease(Action a)
        {
            lock (releases)
                releases.Add(a);
        }

        /// <summary>The program's file name, without ".exe".</summary>
        public readonly string Name;
        Proc(Process p)
        {
            Process = p;
            if (p.HasExited)
                throw new InvalidOperationException("it has just closed.");
            Name = p.ProcessName; // Windows forgets the name when the game closes
            h = N.OpenProcess(N.Access, false, p.Id);
            if (h == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "PCEngine can't open " + p.ProcessName + ". If the game runs as administrator, run PCEngine as administrator too.");
            Is64 = Environment.Is64BitOperatingSystem && N.IsWow64Process(h, out var wow) && !wow;
            Journal = new Journal(this);
        }

        /// <summary>The file this was read from when nothing runs; there is no process then.</summary>
        public readonly Still File_;
        /// <summary>Opens a program or library from disk, without running it.</summary>
        public Proc(Still f)
        {
            File_ = f;
            Is64 = f.Is64;
            Name = System.IO.Path.GetFileNameWithoutExtension(f.Path);
            Journal = new Journal(this);
        }
        public const string NotRunning = "This is a file, so nothing in it runs. Open the game itself for that.";
        // every read and write of the game's memory comes through these
        bool Get(long a, byte[] b, int n, out long got)
        {
            if (File_ != null)
            {
                got = File_.Read(a, b.AsSpan(0, n));
                return got == n;
            }
            bool ok = N.ReadProcessMemory(h, (IntPtr)a, b, n, out var g);
            got = (long)g;
            return ok;
        }
        unsafe bool Get(long a, byte* b, int n, out long got)
        {
            if (File_ != null)
            {
                got = File_.Read(a, new Span<byte>(b, n));
                return got == n;
            }
            bool ok = N.ReadProcessMemory(h, (IntPtr)a, b, n, out var g);
            got = (long)g;
            return ok;
        }

        /// <summary>Asked for names that aren't modules: what scripts registered.</summary>
        public Func<string, long?> Lookup;
        public static Proc Open(Process p) => new Proc(p);
        public bool Alive
        {
            get
            {
                try
                {
                    return File_ != null || !Process.HasExited;
                }
                catch { return false; }
            }
        }
        public int PtrSize => Is64 ? 8 : 4;

        // ---- modules ----

        List<Module> known; long knownAt = long.MinValue;
        /// <summary>The loaded modules; asked of Windows at most twice a second, since every address shown on screen needs them.</summary>
        public List<Module> Modules()
        {
            var k = known;
            long now = Environment.TickCount64;
            if (k == null || now - knownAt > 500 || k.Count == 0)
            {
                k = ListModules();
                known = k;
                knownAt = now;
            }
            return k;
        }
        /// <summary>While a game is loading its files, Windows can't always say which ones it has: it fails, leaves a name out, or lists only its own loader before the game, whose exe always comes first. That passes, so it is asked again; a list it gave before is better than none.</summary>
        List<Module> ListModules()
        {
            if (File_ != null)
                return new() { File_.Module };
            for (int again = 0; ; again++)
            {
                var list = ListOnce(out bool whole);
                if (whole || again == 200 || Process.HasExited)
                    return list.Count > 0 || known == null ? list : known;
                System.Threading.Thread.Sleep(10);
            }
        }
        List<Module> ListOnce(out bool whole)
        {
            whole = false;
            var list = new List<Module>();
            var mods = new IntPtr[1024];
            if (!N.EnumProcessModulesEx(h, mods, mods.Length * IntPtr.Size, out var need, 3))
                return list;
            whole = need > 0;
            for (int i = 0; i < Math.Min(need / IntPtr.Size, mods.Length); i++)
            {
                var sb = new StringBuilder(260);
                if (N.GetModuleBaseName(h, mods[i], sb, sb.Capacity) == 0 | !N.GetModuleInformation(h, mods[i], out var info, Marshal.SizeOf<N.ModuleInfo>()) || info.Size == 0)
                {
                    whole = false;
                    continue;
                }
                list.Add(new Module { Name = sb.ToString(), Base = (long)info.Base, Size = (int)info.Size });
            }
            if (list.Count > 0 && list[0].Name.Equals("ntdll.dll", StringComparison.OrdinalIgnoreCase))
                whole = false;
            return list;
        }

        public Module Main => Modules().FirstOrDefault();
        public Module Mod(string name) => Modules().FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        // ---- read and write ----

        public byte[] Read(long a, int n)
        {
            var b = new byte[n];
            Mirror?.Touched(a);
            if (a == 0 || !Get(a, b, n, out var got) || got != n)
                throw new BadAddress(a);
            Cover(a, b, n);
            return b;
        }

        /// <summary>Asked for the function around an address outside any module.</summary>
        public Func<long, (long start, long end)> Bounds;
        /// <summary>Where the files that belong to Windows are loaded.</summary>
        public HashSet<long> OfWindows()
        {
            if (File_ != null)
                return new();
            try
            {
                Process.Refresh();
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
                return Process.Modules.Cast<ProcessModule>().Where(m => (long)m.BaseAddress != Main?.Base && m.FileName?.StartsWith(win, StringComparison.OrdinalIgnoreCase) == true).Select(m => (long)m.BaseAddress).ToHashSet();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return new(); }
        }
        /// <summary>Where a module's file is.</summary>
        public string PathOf(Module m)
        {
            if (File_ != null)
                return File_.Path;
            Process.Refresh();
            foreach (ProcessModule x in Process.Modules)
                if ((long)x.BaseAddress == m.Base)
                    return x.FileName;
            return null;
        }
        internal bool Query(long a, out N.MemInfo m) => File_ != null ? File_.Query(a, out m) : N.VirtualQueryEx(h, (IntPtr)a, out m, (IntPtr)Marshal.SizeOf<N.MemInfo>()) != IntPtr.Zero;

        /// <summary>Reads as much of len bytes as can be read from at on, stopping at the first page that can't; returns how much.</summary>
        public unsafe int ReadSome(long at, byte[] buf, int len)
        {
            Mirror?.Touched(at);
            fixed (byte* b = buf)
            {
                if (Get(at, b, len, out var got) && got == len)
                {
                    Cover(at, buf, len);
                    return len;
                }
                int n = 0;
                while (n < len)
                {
                    int part = (int)Math.Min(len - n, 0x1000 - ((at + n) & 0xFFF));
                    if (!Get(at + n, b + n, part, out got) || got != part)
                        break;
                    n += part;
                }
                Cover(at, buf, n);
                return n;
            }
        }

        public bool TryRead(long a, int n, out byte[] b)
        {
            b = new byte[n];
            Mirror?.Touched(a);
            if (a <= 0x10000 || !Get(a, b, n, out var got) || got != n)
                return false;
            Cover(a, b, n);
            return true;
        }

        // breakpoints written into the code: readers see the real byte, writers change the real byte, the breakpoint stays
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, byte> masks = new();
        internal volatile Traps Traps; /// <summary>A read that sees the breakpoints too.</summary>
        internal bool Bare(long a, byte[] b) => Get(a, b, b.Length, out var got) && got == b.Length;
        void Cover(long at, byte[] b, int n)
        {
            Traps?.Cover(at, b, n);
            if (!masks.IsEmpty)
                foreach (var (a, v) in masks)
                    if (a >= at && a < at + n)
                        b[a - at] = v;
        }
        internal void Mask(long at)
        {
            if (!masks.ContainsKey(at))
                masks[at] = Read(at, 1)[0];
            Journal.Did(at, new[] { masks[at] }, new byte[] { 0xCC });
            Raw(at, new byte[] { 0xCC });
        }
        internal void Unmask(long at, bool keep = false)
        {
            if (!masks.TryGetValue(at, out var v))
                return;
            if (Alive)
                try
                {
                    Raw(at, new[] { v });
                    Journal.Undid(at);
                }
                catch (BadAddress) { }
            if (!keep)
                masks.TryRemove(at, out _);
        }

        public T Read<T>(long a) where T : struct
        {
            var b = Read(a, Marshal.SizeOf<T>());
            var gc = GCHandle.Alloc(b, GCHandleType.Pinned);
            try
            {
                return Marshal.PtrToStructure<T>(gc.AddrOfPinnedObject());
            }
            finally { gc.Free(); }
        }

        public long ReadPtr(long a) => Is64 ? BitConverter.ToInt64(Read(a, 8), 0) : BitConverter.ToUInt32(Read(a, 4), 0);
        public int I32(long a) => BitConverter.ToInt32(Read(a, 4), 0);
        public float F32(long a) => BitConverter.ToSingle(Read(a, 4), 0);
        public byte U8(long a) => Read(a, 1)[0];
        public double F64(long a) => BitConverter.ToDouble(Read(a, 8), 0);
        public long I64(long a) => BitConverter.ToInt64(Read(a, 8), 0);

        public void Write(long a, byte[] b)
        {
            if (!masks.IsEmpty)
                foreach (var m in masks.Keys)
                    if (m >= a && m < a + b.Length)
                    {
                        b = (byte[])b.Clone();
                        masks[m] = b[m - a];
                        b[m - a] = 0xCC;
                    }
            Raw(a, Traps?.Under(a, b) ?? b);
            Mirror?.Wrote(a, b.Length);
        }
        /// <summary>Looks after memory that stands for something else: a JavaScript game's objects.</summary>
        public IMirror Mirror;
        internal void Raw(long a, byte[] b)
        {
            if (a == 0)
                throw new BadAddress(a);
            if (File_ != null)
            {
                File_.Write(a, b);
                return;
            }
            if (N.WriteProcessMemory(h, (IntPtr)a, b, b.Length, out var put) && (int)put == b.Length)
                return;
            // code pages are read-only: open them for the write and close them again
            if (!N.VirtualProtectEx(h, (IntPtr)a, (IntPtr)b.Length, 0x40, out var old))
                throw new BadAddress(a);
            try
            {
                if (!N.WriteProcessMemory(h, (IntPtr)a, b, b.Length, out put) || (int)put != b.Length)
                    throw new BadAddress(a);
            }
            finally { N.VirtualProtectEx(h, (IntPtr)a, (IntPtr)b.Length, old, out _); N.FlushInstructionCache(h, (IntPtr)a, (IntPtr)b.Length); }
        }

        public void Write(long a, int v) => Write(a, BitConverter.GetBytes(v));
        public void Write(long a, uint v) => Write(a, BitConverter.GetBytes(v));
        public void Write(long a, float v) => Write(a, BitConverter.GetBytes(v));
        public void Write(long a, long v) => Write(a, BitConverter.GetBytes(v));
        public void Write(long a, double v) => Write(a, BitConverter.GetBytes(v));
        public void Write(long a, byte v) => Write(a, new[] { v });
        public void Write(long a, short v) => Write(a, BitConverter.GetBytes(v));
        /// <summary>A pointer, as wide as the game's (8 bytes, or 4 in a 32-bit game).</summary>
        public void WritePtr(long a, long v)
        {
            if (Is64)
                Write(a, v);
            else
                Write(a, unchecked((int)v));
        }

        /// <summary>Follows a pointer path: [[base]+o1]+o2 ... The last offset is added, not read. 0 when a link is empty.</summary>
        public long Ptr(long a, params int[] offs)
        {
            foreach (var o in offs)
            {
                if (!TryRead(a, PtrSize, out var b))
                    return 0;
                var p = Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0);
                if (p < 0x10000)
                    return 0;
                a = p + o;
            }
            return a;
        }

        /// <summary>Every place in the game's code a Patch or Hook changes, with its original bytes.</summary>
        public readonly List<(long at, byte[] orig)> Sites = new List<(long, byte[])>();

        /// <summary>The page holds code (executable).</summary>
        public bool IsCode(long a) => Query(a, out var mbi) && mbi.State == 0x1000 && (mbi.Protect & 0xF0) != 0;

        /// <summary>Committed readable memory regions (base, size), optionally only private writable ones (the heap).</summary>
        public List<(long at, long size)> Regions(bool privateWritable)
        {
            var r = new List<(long, long)>();
            long a = 0x10000;
            while (Query(a, out var mbi))
            {
                long b = (long)mbi.Base, n = (long)mbi.RegionSize;
                bool ok = mbi.State == 0x1000 && (mbi.Protect & 0x100) == 0 && (mbi.Protect & (privateWritable ? 0x44 : 0x66)) != 0; // not guard; RW / (RO, RW, RX/RWX)
                if (ok && (!privateWritable || mbi.Type == 0x20000))
                    r.Add((b, n));
                if (n <= 0)
                    break;
                a = b + n;
                if (!Is64 && a > 0xFFFFFFFFL)
                    break;
            }
            return r;
        }

        // ---- finding code ----

        /// <summary>The module's bytes as they are in memory now, read once per attach.</summary>
        public byte[] Image(Module m)
        {
            lock (images)
            {
                if (!images.TryGetValue(m.Name, out var img))
                    images[m.Name] = img = Copy(m);
                return img;
            }
        }
        /// <summary>The same, read fresh and not kept.</summary>
        public byte[] Copy(Module m)
        {
            var img = new byte[m.Size];
            for (long a = m.Base; a < m.Base + m.Size;)
            {
                if (!Query(a, out var mbi))
                    break;
                long start = (long)mbi.Base, end = Math.Min(start + (long)mbi.RegionSize, m.Base + m.Size);
                if (mbi.State == 0x1000 && (mbi.Protect & 0x101) == 0) // committed and not a guard / no-access page
                {
                    var from = Math.Max(start, m.Base);
                    var chunk = new byte[end - from];
                    if (Get(from, chunk, chunk.Length, out var got))
                        Buffer.BlockCopy(chunk, 0, img, (int)(from - m.Base), (int)got);
                }
                a = end > a ? end : a + 0x1000;
            }
            return img;
        }

        /// <summary>Every place the pattern matches ("48 8B ?? ?? 05", ?? any byte).</summary>
        public List<long> ScanAll(Module m, string pattern, int max = 64)
        {
            int cut = pattern.IndexOf('|'), into = cut < 0 ? 0 : Sig.Parse(pattern[..cut]).Item1.Length; /* what is looked for starts behind the | */
            if (cut >= 0)
                pattern = pattern[..cut] + pattern[(cut + 1)..];
            var (bytes, mask) = Sig.Parse(pattern);
            var img = Image(m);
            var hits = new List<long>();
            int first = Array.IndexOf(mask, true);
            for (int i = 0; i + bytes.Length <= img.Length && hits.Count < max; i++)
            {
                if (first >= 0)
                {
                    i = Array.IndexOf(img, bytes[first], i + first) - first;
                    if (i < 0 || i + bytes.Length > img.Length)
                        break;
                }
                int k = 0;
                while (k < bytes.Length && (!mask[k] || img[i + k] == bytes[k]))
                    k++;
                if (k == bytes.Length)
                    hits.Add(m.Base + i + into);
            }
            return hits;
        }

        /// <summary>The one place the pattern matches, or 0 when it matches nowhere (a game update moved it).</summary>
        public long Scan(Module m, string pattern) => ScanAll(m, pattern, 1).FirstOrDefault();

        /// <summary>The address a RIP-relative instruction at hit points at (its 32-bit offset at dispAt, length len).</summary>
        public long Rip(long hit, int dispAt, int len) => hit == 0 ? 0 : hit + len + I32(hit + dispAt);

        // ---- code ----

        /// <summary>Memory for code PCEngine adds, within 2 GB of near so a 5-byte jump reaches it.</summary>
        /// <summary>Makes a page unreadable, for tests.</summary>
        internal void Shut(long at, int size) => N.VirtualProtectEx(h, (IntPtr)at, (IntPtr)size, 1, out _);
        /* data: nothing in it is ever run, so nobody takes it for code */
        public long Alloc(int size, long near = 0, bool data = false)
        {
            HasLife();
            if (near != 0 && Is64)
                for (long d = 0x10000; d < 0x7FF00000; d += 0x10000)
                    foreach (var a in new[] { near - d, near + d })
                    {
                        var at = a & ~0xFFFFL;
                        if (at <= 0x10000)
                            continue;
                        var p = (long)N.VirtualAllocEx(h, (IntPtr)at, (IntPtr)size, 0x3000, 0x40);
                        if (p != 0)
                        {
                            allocations.Add(p);
                            return p;
                        }
                    }
            var q = (long)N.VirtualAllocEx(h, IntPtr.Zero, (IntPtr)size, 0x3000, data ? 4u : 0x40u);
            if (q == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "no memory in the game for the cheat");
            allocations.Add(q);
            return q;
        }

        /// <summary>Memory PCEngine never frees: for code the game may still be running after PCEngine lets go (SpeedHack's timers).</summary>
        public long AllocKept(int size, long near = 0)
        {
            if (File_ != null)
                throw new InvalidOperationException(NotRunning);
            if (near != 0)
                for (long d = 0x100000; d < 0x7FE00000; d += 0x10000)
                    foreach (var a in new[] { near + d, near - d })
                        if ((a & ~0xFFFFL) is var to and > 0x10000 && (long)N.VirtualAllocEx(h, (IntPtr)to, (IntPtr)size, 0x3000, 4) is var got and not 0)
                            return got;
            var q = (long)N.VirtualAllocEx(h, IntPtr.Zero, (IntPtr)size, 0x3000, 0x40);
            if (q == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "no memory in the game for the cheat");
            return q;
        }

        /// <summary>Forgets the copy of a module's bytes, for games that unpack their code while starting.</summary>
        public void Forget(Module m)
        {
            lock (images)
                images.Remove(m.Name);
        }

        /// <summary>All of the game stands still: nothing in it can be called, but everything can be read and written.</summary>
        public bool Frozen
        {
            get; private set;
        }
        public void Freeze(bool on)
        {
            if (on == Frozen)
                return;
            HasLife();
            int e = on ? N.NtSuspendProcess(h) : N.NtResumeProcess(h);
            if (e < 0)
                throw new InvalidOperationException($"Windows didn't let the game be {(on ? "paused" : "continued")} (0x{e:X}).");
            Frozen = on;
            if (on)
                AppDomain.CurrentDomain.ProcessExit += Thaw;
            else
                AppDomain.CurrentDomain.ProcessExit -= Thaw;
        }
        void Thaw(object s, EventArgs e)
        {
            if (Frozen)
                N.NtResumeProcess(h);
        } // a game never stays frozen because PCEngine went away
        void HasLife()
        {
            if (File_ != null)
                throw new InvalidOperationException(NotRunning);
        }
        void MustRun()
        {
            HasLife();
            if (Frozen)
                throw new InvalidOperationException("The game is paused, so nothing in it can run. Let it go on first.");
        }

        /// <summary>Starts a thread of the game's at an address; waits for it when asked.</summary>
        public void Start(long at, int waitMs = 0)
        {
            MustRun();
            var t = N.CreateRemoteThread(h, IntPtr.Zero, IntPtr.Zero, (IntPtr)at, IntPtr.Zero, 0, out _);
            if (t == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if (waitMs > 0 && N.WaitForSingleObject(t, (uint)waitMs) != 0)
                    throw new InvalidOperationException("The code didn't finish in time.");
            }
            finally { N.CloseHandle(t); }
        }

        /// <summary>
        /// Changes code while every thread of the game stands still, and only when none of them is in the middle of the bytes being replaced:
        /// a thread that wakes up inside a half-new instruction crashes the game.
        /// </summary>
        public unsafe void Swap(IReadOnlyList<(long at, byte[] now)> changes)
        {
            if (File_ != null)
            {
                foreach (var c in changes)
                    Write(c.at, c.now);
                return;
            }
            var raw = new byte[1232 + 64];
            fixed (byte* r = raw)
            {
                byte* c = (byte*)(((long)r + 63) & ~63L);
                for (int attempt = 0; ; attempt++)
                {
                    var held = new List<IntPtr>();
                    bool busy = false;
                    try
                    {
                        Process.Refresh();
                        foreach (System.Diagnostics.ProcessThread t in Process.Threads)
                        {
                            var th = N.OpenThread(0x5A, false, t.Id);
                            if (th == IntPtr.Zero)
                                continue;
                            if (N.SuspendThread(th) == uint.MaxValue)
                            {
                                N.CloseHandle(th);
                                continue;
                            }
                            held.Add(th);
                            new Span<byte>(c, 1232).Clear();
                            long ip;
                            if (Is64)
                            {
                                *(uint*)(c + 0x30) = 0x100001;
                                if (!N.GetThreadContext(th, c))
                                    continue;
                                ip = *(long*)(c + 0xF8);
                            }
                            else
                            {
                                *(uint*)c = 0x10001;
                                if (!N.Wow64GetThreadContext(th, c))
                                    continue;
                                ip = *(uint*)(c + 0xB8);
                            }
                            if (changes.Any(x => ip > x.at && ip < x.at + x.now.Length))
                            {
                                busy = true;
                                break;
                            }
                        }
                        if (!busy)
                        {
                            foreach (var (at, now) in changes)
                                Write(at, now);
                            return;
                        }
                    }
                    finally { foreach (var th in held) { N.ResumeThread(th); N.CloseHandle(th); } }
                    if (attempt == 200)
                        throw new InvalidOperationException("The game never left the code being changed. Try again, or pick another instruction.");
                    System.Threading.Thread.Sleep(1);
                }
            }
        }

        public void Free(long a)
        {
            if (allocations.Remove(a))
                N.VirtualFreeEx(h, (IntPtr)a, IntPtr.Zero, 0x8000);
        }

        /// <summary>
        /// Runs fn(args) on a new thread in the game and returns RAX/EAX (up to 4 arguments; 32-bit games: cdecl or stdcall, up to 8).
        /// Only for functions that are safe to call from any thread, as the cheat tables do it.
        /// </summary>
        public long Call(long fn, params long[] args) => Calls(new[] { (fn, args) })[0];

        /// <summary>An argument that is the result of an earlier call k in the same Calls batch.</summary>
        public static long Result(int k) => long.MinValue + k;

        /// <summary>Runs the calls one after another in one thread of the game (each at most 8 arguments) and returns each RAX.</summary>
        public long[] Calls(IReadOnlyList<(long fn, long[] args)> calls, int timeoutMs = 30000)
        {
            if (calls.Count == 0)
                return new long[0];
            MustRun();
            int size = 0x40 + calls.Count * 8 + calls.Count * 200;
            var mem = Alloc(size);
            long results = mem + 0x20, code = results + calls.Count * 8;
            var c = Is64 ? new Asm() : Calls32(calls, results);
            if (Is64)
            {
                c.Raw(0x48, 0x83, 0xEC, 0x58); // sub rsp,58h (shadow space, arguments 5 to 8, aligned)
                byte[][] mov = { new byte[] { 0x48, 0xB9 }, new byte[] { 0x48, 0xBA }, new byte[] { 0x49, 0xB8 }, new byte[] { 0x49, 0xB9 } };
                for (int k = 0; k < calls.Count; k++)
                {
                    var (fn, args) = calls[k];
                    if (args.Length > 8)
                        throw new NotSupportedException("at most 8 arguments");
                    byte[][] load = { new byte[] { 0x48, 0x8B, 0x08 }, new byte[] { 0x48, 0x8B, 0x10 }, new byte[] { 0x4C, 0x8B, 0x00 }, new byte[] { 0x4C, 0x8B, 0x08 } };
                    for (int i = 4; i < args.Length; i++) // mov rax,arg (or the result it stands for); mov [rsp+20h+...],rax
                    {
                        if (args[i] >= long.MinValue && args[i] < long.MinValue + k)
                            c.Raw(0x48, 0xA1).Q(results + (args[i] - long.MinValue) * 8);
                        else
                            c.Raw(0x48, 0xB8).Q(args[i]);
                        c.Raw(0x48, 0x89, 0x44, 0x24, (byte)(i * 8));
                    }
                    for (int i = 0; i < Math.Min(args.Length, 4); i++)
                        if (args[i] >= long.MinValue && args[i] < long.MinValue + k)
                        {
                            c.Raw(0x48, 0xB8);
                            c.Q(results + (args[i] - long.MinValue) * 8);
                            c.Raw(load[i]);
                        } // mov rax,&result; mov reg,[rax]
                        else
                        {
                            c.Raw(mov[i]);
                            c.Q(args[i]);
                        }
                    c.Raw(0x48, 0xB8);
                    c.Q(fn);
                    c.Raw(0xFF, 0xD0); // mov rax,fn; call rax
                    c.Raw(0x48, 0xA3);
                    c.Q(results + k * 8); // mov [result k],rax
                }
                c.Raw(0x48, 0x83, 0xC4, 0x58, 0xC3);
            }
            bool late = false;
            try
            {
                Write(code, c.Bytes(code));
                var t = N.CreateRemoteThread(h, IntPtr.Zero, IntPtr.Zero, (IntPtr)code, IntPtr.Zero, 0, out _);
                if (t == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    if (N.WaitForSingleObject(t, (uint)timeoutMs) != 0)
                    {
                        late = true;
                        throw new TimeoutException("The game didn't finish the call.");
                    }
                }
                finally { N.CloseHandle(t); }
                var r = Read(results, calls.Count * 8);
                var o = new long[calls.Count];
                for (int k = 0; k < o.Length; k++)
                    o[k] = BitConverter.ToInt64(r, k * 8);
                return o;
            }
            finally { if (!late) Free(mem); } // still running: taking its code away would crash the game
        }

        /// <summary>The calls as x86 code. The stack pointer is restored after each, so it doesn't matter who pops the arguments.</summary>
        static Asm Calls32(IReadOnlyList<(long fn, long[] args)> calls, long results)
        {
            var c = new Asm().Raw(0x55, 0x8B, 0xEC);                                    // push ebp; mov ebp,esp
            for (int k = 0; k < calls.Count; k++)
            {
                var (fn, args) = calls[k];
                if (args.Length > 8)
                    throw new NotSupportedException("at most 8 arguments");
                foreach (var v in args.Reverse())
                    if (v >= long.MinValue && v < long.MinValue + k)
                        c.Raw(0xFF, 0x35).D(unchecked((int)(results + (v - long.MinValue) * 8))); // push [result]
                    else
                        c.Raw(0x68).D(unchecked((int)v));                              // push value
                c.Raw(0xB8).D(unchecked((int)fn)).Raw(0xFF, 0xD0, 0xA3).D(unchecked((int)(results + k * 8))).Raw(0x8B, 0xE5); // call fn; [result k] = eax; mov esp,ebp
            }
            return c.Raw(0x5D, 0xC2, 0x04, 0x00);                                       // pop ebp; ret 4
        }

        /// <summary>The address of a function a module exports, from its export table (0 when it doesn't).</summary>
        public long Export(Module m, string name)
        {
            if (m == null)
                return 0;
            int pe = I32(m.Base + 0x3C), dir = I32(m.Base + pe + 24 + (Is64 ? 112 : 96));
            if (dir == 0)
                return 0;
            var e = Read(m.Base + dir, 40);
            int count = BitConverter.ToInt32(e, 24), funcs = BitConverter.ToInt32(e, 28), names = BitConverter.ToInt32(e, 32), ords = BitConverter.ToInt32(e, 36);
            var nameRvas = Read(m.Base + names, count * 4);
            for (int i = 0; i < count; i++)
                if (Str(m.Base + BitConverter.ToInt32(nameRvas, i * 4), name.Length + 1) == name)
                {
                    int ord = BitConverter.ToUInt16(Read(m.Base + ords + i * 2, 2), 0);
                    return m.Base + I32(m.Base + funcs + ord * 4);
                }
            return 0;
        }

        /// <summary>A zero-ended UTF-8 string in the game.</summary>
        public string Str(long a, int max = 256)
        {
            if (a == 0)
                return null;
            var bytes = new List<byte>();
            while (bytes.Count < max)
            {
                int n = (int)Math.Min(max - bytes.Count, 0x1000 - (a & 0xFFF)); // never read across a page that may not exist
                var b = Read(a, n);
                int end = Array.IndexOf(b, (byte)0);
                bytes.AddRange(end < 0 ? b : b.Take(end));
                if (end >= 0)
                    break;
                a += n;
            }
            return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
        }

        public void Dispose()
        {
            List<Action> undo;
            lock (releases)
            {
                undo = releases.AsEnumerable().Reverse().ToList();
                releases.Clear();
            }
            foreach (var u in undo)
                try
                {
                    if (Alive)
                        u();
                }
                catch (Exception e) { Log.Write("undo on release: " + e.Message); }
            if (Alive)
                foreach (var a in allocations.ToList())
                    Free(a); // a game that closed took its memory with it
            Journal.Close(!Alive);
            if (File_ == null)
                N.CloseHandle(h);
        }
    }

    public class BadAddress : Exception
    {
        public BadAddress(long a) : base($"address {a:X} can't be read or written (the game moved it or isn't loaded)") { }
        public BadAddress(string why) : base(why) { }
    }

    public static class Sig
    {
        public static (byte[], bool[]) Parse(string pattern)
        {
            var parts = pattern.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var b = new byte[parts.Length];
            var m = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!parts[i].StartsWith("?"))
                {
                    b[i] = Convert.ToByte(parts[i], 16);
                    m[i] = true;
                }
            return (b, m);
        }
    }

    /// <summary>A small machine-code builder: raw bytes, 64-bit values, and jumps fixed up once the address is known.</summary>
    public class Asm
    {
        readonly List<byte> b = new List<byte>();
        readonly List<(int at, long target)> rel = new List<(int, long)>();
        public int Length => b.Count;
        public void Set(int at, byte v) => b[at] = v;
        public Asm Raw(params byte[] x)
        {
            b.AddRange(x);
            return this;
        }
        public Asm Q(long v)
        {
            b.AddRange(BitConverter.GetBytes(v));
            return this;
        }
        public Asm D(int v)
        {
            b.AddRange(BitConverter.GetBytes(v));
            return this;
        }
        public Asm F(float v)
        {
            b.AddRange(BitConverter.GetBytes(v));
            return this;
        }
        /// <summary>jmp to an absolute address, any distance (FF 25 + address, 14 bytes).</summary>
        public Asm JmpAbs(long target)
        {
            Raw(0xFF, 0x25, 0, 0, 0, 0);
            return Q(target);
        }
        /// <summary>jmp rel32 (5 bytes); the target must be within 2 GB.</summary>
        public Asm Jmp(long target)
        {
            Raw(0xE9);
            rel.Add((b.Count, target));
            return D(0);
        }
        public Asm Call(long target)
        {
            Raw(0xE8);
            rel.Add((b.Count, target));
            return D(0);
        }
        /// <summary>An instruction whose last 4 bytes are a RIP-relative address (e.g. F3 0F 59 3D = mulss xmm7,[target]).</summary>
        public Asm Rel(long target, params byte[] op)
        {
            Raw(op);
            rel.Add((b.Count, target));
            return D(0);
        }
        /// <summary>Code with jumps to its own marks: written twice, the second time with the places the marks got the first time.</summary>
        public static Asm Marked(long at, Action<Asm, Func<string, long>, Action<string>> write)
        {
            var marks = new Dictionary<string, long>();
            Asm a = null;
            for (int pass = 0; pass < 2; pass++)
            {
                a = new Asm();
                var now = a;
                write(a, n => marks.TryGetValue(n, out var m) ? m : at, n => marks[n] = at + now.Length);
            }
            return a;
        }
        public byte[] Bytes(long at)
        {
            var o = b.ToArray();
            foreach (var (i, t) in rel)
            {
                var d = t - (at + i + 4);
                if ((at >> 32) == 0 && (t >> 32) == 0)
                    d = unchecked((int)d);           // a 32-bit game: addresses wrap around 4 GB
                if (d < int.MinValue || d > int.MaxValue)
                    throw new InvalidOperationException("jump too far");
                BitConverter.GetBytes((int)d).CopyTo(o, i);
            }
            return o;
        }
    }

    /// <summary>Bytes replaced in the game's code, put back on Undo.</summary>
    public class Patch
    {
        readonly Proc p; readonly long at; readonly byte[] orig, now;
        public bool On
        {
            get; private set;
        }
        public long At => at; public byte[] Now => now;
        public Patch(Proc p, long at, byte[] now)
        {
            this.p = p;
            this.at = at;
            this.now = now;
            orig = p.Read(at, now.Length);
            p.Sites.Add((at, orig));
            p.OnRelease(Undo);
        }
        public void Apply()
        {
            if (!On)
            {
                p.Journal.Did(at, orig, now);
                p.Write(at, now);
                On = true;
            }
        }
        public void Undo()
        {
            if (On)
            {
                p.Write(at, orig);
                p.Journal.Undid(at);
                On = false;
            }
        }
        public void Set(bool on)
        {
            if (on)
                Apply();
            else
                Undo();
        }
    }

    /// <summary>
    /// A detour: the instruction(s) at site (len bytes, at least 5) jump to new code, which ends by running the
    /// original bytes (unless the new code replaces them) and jumping back.
    /// </summary>
    public class Hook
    {
        readonly Proc p; readonly long site; readonly int len; readonly byte[] orig;
        long cave;
        public bool On
        {
            get; private set;
        }
        public long Site => site;
        public readonly long Data; // 0x100 bytes next to the code for the cheat's values

        readonly bool far;
        /// <param name="far">jump with mov rax,code; jmp rax (12 bytes, any distance; rax must be free at the site, as at a function's start)</param>
        public Hook(Proc p, long site, int len, Func<long, Asm> body, bool keepOriginal = true, bool far = false)
        {
            this.p = p;
            this.site = site;
            this.len = len;
            this.far = far;
            if (far && len < 12)
                throw new ArgumentException("a far hook needs 12 bytes");
            orig = p.Read(site, len);
            p.Sites.Add((site, orig));
            cave = far ? p.Alloc(0x1000) : p.Alloc(0x1000, site);
            Data = cave + 0x800;
            var code = body(Data);
            if (keepOriginal && Leads(p, site, orig) is var on and not 0)
            {
                if (p.Is64)
                    code.JmpAbs(on);
                else
                    code.Jmp(on);
            }
            else if (keepOriginal)
                code.Raw(orig);
            if (p.Is64)
                code.JmpAbs(site + len);
            else
                code.Jmp(site + len);
            p.Write(cave, code.Bytes(cave));
            p.OnRelease(Undo);
        }

        /// <summary>Where a jump goes that somebody else put at the start of a function, a mod for example: that one runs after ours, as if it had been there alone. 0 when there is none.</summary>
        internal static long Leads(Proc p, long at, byte[] b) => b[0] == 0xE9 ? at + 5 + BitConverter.ToInt32(b, 1) : p.Is64 && b.Length > 5 && b[0] == 0xFF && b[1] == 0x25 ? p.ReadPtr(at + 6 + BitConverter.ToInt32(b, 2)) : 0;
        public void Apply()
        {
            if (On)
                return;
            var j = far ? new Asm().Raw(0x48, 0xB8).Q(cave).Raw(0xFF, 0xE0) : new Asm().Jmp(cave);
            while (j.Length < len)
                j.Raw(0x90);
            try
            {
                p.Journal.Did(site, orig, j.Bytes(site));
                p.Write(site, j.Bytes(site));
            }
            catch (InvalidOperationException e) { throw new InvalidOperationException($"{e.Message}: hook at {site:X}, its code at {cave:X}"); }
            On = true;
        }

        public void Undo()
        {
            if (On)
            {
                p.Write(site, orig);
                p.Journal.Undid(site);
                On = false;
            }
        }
        public void Set(bool on)
        {
            if (on)
                Apply();
            else
                Undo();
        }
    }

    static partial class N
    {
        public const int Access = (0x0010 | 0x0020 | 0x0008 | 0x0400 | 0x0002) | 0x800; // read, write, operation, query, create thread

        [StructLayout(LayoutKind.Sequential)]
        public struct ModuleInfo
        {
            public IntPtr Base; public uint Size; public IntPtr Entry;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct MemInfo
        {
            public IntPtr Base, AllocBase; public uint AllocProtect; public IntPtr RegionSize; public uint State, Protect, Type;
        }

        [DllImport("kernel32", SetLastError = true)] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32", SetLastError = true)] public static extern bool IsWow64Process(IntPtr h, out bool wow);
        [DllImport("kernel32", SetLastError = true)] public static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, int n, out IntPtr got);
        [DllImport("kernel32", SetLastError = true)] public static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] b, int n, out IntPtr put);
        [DllImport("kernel32", SetLastError = true)] public static extern bool VirtualProtectEx(IntPtr h, IntPtr a, IntPtr n, uint prot, out uint old);
        [DllImport("kernel32")] public static extern bool FlushInstructionCache(IntPtr h, IntPtr a, IntPtr n);
        [DllImport("kernel32", SetLastError = true)] public static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr a, IntPtr n, uint type, uint prot);
        [DllImport("kernel32")] public static extern bool VirtualFreeEx(IntPtr h, IntPtr a, IntPtr n, uint type);
        [DllImport("kernel32")] public static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MemInfo m, IntPtr n);
        [DllImport("kernel32", SetLastError = true)] public static extern IntPtr CreateRemoteThread(IntPtr h, IntPtr attr, IntPtr stack, IntPtr start, IntPtr arg, uint flags, out uint id);
        [DllImport("kernel32")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("psapi", SetLastError = true)] public static extern bool EnumProcessModulesEx(IntPtr h, [Out] IntPtr[] mods, int cb, out int need, uint filter);
        [DllImport("psapi", CharSet = CharSet.Unicode)] public static extern uint GetModuleBaseName(IntPtr h, IntPtr mod, StringBuilder name, int n);
        [DllImport("psapi")] public static extern bool GetModuleInformation(IntPtr h, IntPtr mod, out ModuleInfo info, int cb);
    }
}
