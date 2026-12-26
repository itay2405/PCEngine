using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Iced.Intel;

namespace PCEngine
{
    /// <summary>A thread of the game, seen from outside.</summary>
    public sealed class ThreadRow
    {
        public int Id; public string Name; public long Start, Ip, Low, High; public double Cpu; public bool Held;
    }

    /// <summary>Threads, and the exact way back up a 64-bit call stack using the tables every 64-bit program carries.</summary>
    public static unsafe class Threads
    {
        [DllImport("ntdll")] static extern int NtQueryInformationThread(IntPtr h, int what, long* data, int size, IntPtr got);
        [DllImport("kernel32")] static extern int GetThreadDescription(IntPtr h, out IntPtr name); [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr p);
        static readonly HashSet<(int pid, int tid)> held = new();

        public static List<ThreadRow> AllThreads(this Proc p)
        {
            var o = new List<ThreadRow>();
            if (p.File_ != null)
                return o;
            ProcessThreadCollection all;
            try
            {
                p.Process.Refresh();
                all = p.Process.Threads;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return o; }
            var d = stackalloc long[6];
            var c = (byte*)NativeMemory.AlignedAlloc(1232 + 64, 64);
            try
            {
                foreach (ProcessThread t in all)
                {
                    var r = new ThreadRow { Id = t.Id, Held = held.Contains((p.Process.Id, t.Id)) };
                    o.Add(r);
                    try
                    {
                        r.Cpu = t.TotalProcessorTime.TotalMilliseconds;
                    }
                    catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                    var h = N.OpenThread(0x4A, false, t.Id);
                    if (h == IntPtr.Zero)
                        continue;
                    long start = 0;
                    if (NtQueryInformationThread(h, 9, &start, 8, IntPtr.Zero) == 0)
                        r.Start = start;
                    if (GetThreadDescription(h, out var name) >= 0 && name != IntPtr.Zero)
                    {
                        r.Name = Marshal.PtrToStringUni(name);
                        LocalFree(name);
                    }
                    if (NtQueryInformationThread(h, 0, d, 48, IntPtr.Zero) == 0 && d[1] != 0)
                    {
                        if (p.Is64)
                        {
                            if (p.TryRead(d[1] + 8, 16, out var b))
                                (r.High, r.Low) = (BitConverter.ToInt64(b, 0), BitConverter.ToInt64(b, 8));
                        }
                        else if (p.TryRead(d[1] + 0x2004, 8, out var b2))
                            (r.High, r.Low) = (BitConverter.ToUInt32(b2, 0), BitConverter.ToUInt32(b2, 4));
                    }
                    if (N.SuspendThread(h) != uint.MaxValue)
                    {
                        new Span<byte>(c, 1232).Clear();
                        if (p.Is64)
                        {
                            *(uint*)(c + 0x30) = 0x100001;
                            if (N.GetThreadContext(h, c))
                                r.Ip = *(long*)(c + 0xF8);
                        }
                        else
                        {
                            *(uint*)c = 0x10001;
                            if (N.Wow64GetThreadContext(h, c))
                                r.Ip = *(uint*)(c + 0xB8);
                        }
                        N.ResumeThread(h);
                    }
                    N.CloseHandle(h);
                }
            }
            finally { NativeMemory.AlignedFree(c); }
            return o;
        }
        /// <summary>A thread's registers at this moment. Null when it can't be read.</summary>
        public static Registers RegistersOf(this Proc p, int tid)
        {
            if (!p.Is64)
                return null;
            var h = N.OpenThread(0x4A, false, tid);
            if (h == IntPtr.Zero)
                return null;
            var c = (byte*)NativeMemory.AlignedAlloc(1232 + 64, 64);
            try
            {
                if (N.SuspendThread(h) == uint.MaxValue)
                    return null;
                new Span<byte>(c, 1232).Clear();
                *(uint*)(c + 0x30) = 0x100003;
                bool ok = N.GetThreadContext(h, c);
                N.ResumeThread(h);
                if (!ok)
                    return null;
                var r = new Registers { Is64 = true, Ip = *(long*)(c + 0xF8), Flags = *(uint*)(c + 0x44) };
                for (int i = 0; i < 16; i++)
                    r.R[i] = *(long*)(c + 0x78 + i * 8);
                return r;
            }
            finally { NativeMemory.AlignedFree(c); N.CloseHandle(h); }
        }
        /// <summary>Holds a thread still, or lets it go. Everything still held is let go when PCEngine leaves the game.</summary>
        public static bool Hold(this Proc p, int tid, bool on)
        {
            var h = N.OpenThread(2, false, tid);
            if (h == IntPtr.Zero)
                return false;
            var key = (p.Process.Id, tid);
            lock (held)
            {
                if (on && held.Add(key))
                {
                    N.SuspendThread(h);
                    if (held.Count(k => k.pid == key.Item1) == 1)
                        p.OnRelease(() => { foreach (var k in held.Where(k => k.pid == key.Item1).ToList()) p.Hold(k.tid, false); });
                }
                else if (!on && held.Remove(key))
                    N.ResumeThread(h);
            }
            N.CloseHandle(h);
            return true;
        }

        // ---- the call stack ----

        /// <summary>The caller's registers, from this function's own description of how it saved them. Null when the code has none (made while running).</summary>
        public static Registers Caller(Proc p, Registers r)
        {
            if (!p.Is64)
                return null;
            var m = p.Modules().FirstOrDefault(m => r.Ip >= m.Base && r.Ip < m.Base + m.Size);
            if (m == null)
                return null;
            var u = new Registers { Is64 = true, R = (long[])r.R.Clone(), Ip = r.Ip, Flags = r.Flags };
            try
            {
                if (!Epilogue(p, u))
                {
                    if (Code.Unwind(p, m, r.Ip) is { } e)
                        Undo(p, m, u, e);
                    u.Ip = p.ReadPtr(u.R[4]);
                    u.R[4] += 8;
                }
            }
            catch (BadAddress) { return null; }
            return u;
        }
        /// <summary>When the function is already tidying up (add rsp, pops, ret), doing the rest by hand is the only right answer.</summary>
        static bool Epilogue(Proc p, Registers u)
        {
            var l = new List<Instruction>();
            foreach (var i in Code.Decode(p, u.Ip, 12))
            {
                bool tidy = i.Mnemonic == Mnemonic.Pop && i.Op0Kind == OpKind.Register || l.Count == 0 && i.Mnemonic == Mnemonic.Add && i.Op0Register == Register.RSP && i.Op1Kind != OpKind.Register;
                if (tidy)
                {
                    l.Add(i);
                    continue;
                }
                if (i.Mnemonic != Mnemonic.Ret)
                    return false;
                l.Add(i);
                break;
            }
            if (l.Count == 0 || l[^1].Mnemonic != Mnemonic.Ret)
                return false;
            foreach (var i in l)
                if (i.Mnemonic == Mnemonic.Add)
                    u.R[4] += (long)i.GetImmediate(1);
                else
                {
                    long v = p.ReadPtr(u.R[4]);
                    u.R[4] += 8;
                    if (i.Mnemonic == Mnemonic.Pop)
                        u.R[i.Op0Register - Register.RAX] = v;
                    else
                        u.Ip = v;
                }
            return true;
        }
        static void Undo(Proc p, Module m, Registers u, (int start, int end, int info) e)
        {
            int into = (int)(u.Ip - m.Base) - e.start;
            for (int chain = 0; chain < 32; chain++)
            {
                var h = p.Read(m.Base + e.info, 4);
                int flags = h[0] >> 3, prolog = h[1], n = h[2], freg = h[3] & 15, foff = (h[3] >> 4) * 16;
                var c = p.Read(m.Base + e.info + 4, Math.Max(2, ((n + 1) & ~1) * 2));
                bool all = chain > 0 || into >= prolog;
                int U16(int i) => c[i * 2] | c[i * 2 + 1] << 8;
                int Slots(int i) => (c[i * 2 + 1] & 15) switch
                {
                    1 => c[i * 2 + 1] >> 4 == 0 ? 2 : 3,
                    4 or 8 => 2,
                    5 or 9 => 3,
                    6 => (h[0] & 7) == 2 ? 1 : 2,
                    _ => 1
                };
                bool framed = false;
                for (int i = 0; i < n; i += Slots(i))
                    if ((c[i * 2 + 1] & 15) == 3 && (all || into >= c[i * 2]))
                        framed = true;
                long frame = freg != 0 && (framed || flags == 4) ? u.R[freg] - foff : u.R[4]; // where saved registers are counted from
                for (int i = 0; i < n; i += Slots(i))
                {
                    if (!all && into < c[i * 2])
                        continue;
                    int op = c[i * 2 + 1] & 15, x = c[i * 2 + 1] >> 4;
                    switch (op)
                    {
                        case 0:
                            u.R[x] = p.ReadPtr(u.R[4]);
                            u.R[4] += 8;
                            break;
                        case 1:
                            u.R[4] += x == 0 ? U16(i + 1) * 8 : (uint)(U16(i + 1) | U16(i + 2) << 16);
                            break;
                        case 2:
                            u.R[4] += x * 8 + 8;
                            break;
                        case 3:
                            u.R[4] = u.R[freg] - foff;
                            break;
                        case 4:
                            u.R[x] = p.ReadPtr(frame + U16(i + 1) * 8);
                            break;
                        case 5:
                            u.R[x] = p.ReadPtr(frame + (uint)(U16(i + 1) | U16(i + 2) << 16));
                            break;
                        case 10:
                            {
                                long at = u.R[4] + (x != 0 ? 8 : 0);
                                u.R[4] = p.ReadPtr(at + 24);
                                u.R[4] -= 8;
                                p.ReadPtr(at);
                                break;
                            }
                    }
                }
                if ((flags & 4) == 0)
                    return;
                var next = p.Read(m.Base + e.info + 4 + ((n + 1) & ~1) * 2, 12);
                e = (BitConverter.ToInt32(next, 0), BitConverter.ToInt32(next, 4), BitConverter.ToInt32(next, 8));
            }
        }
    }
}
