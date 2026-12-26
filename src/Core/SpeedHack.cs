using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCEngine
{
    /// <summary>
    /// Game speed for any native game: the game's imports of QueryPerformanceCounter, GetTickCount64 and timeGetTime
    /// are pointed at small routines that scale the time since the last speed change. Time never jumps: a new speed
    /// starts from the time the game last saw. The routines stay in place (at speed 1) after PCEngine lets go, because
    /// handing the game the real clock back could move its time backwards.
    /// </summary>
    public sealed class SpeedHack
    {
        // each timer's data: +0 speed asked (double), +8 speed in use, +0x10 real time at the last change,
        // +0x18 game time at the last change (double), +0x20 lock, +0x28 the real function, +0x30 Mark
        const int Block = 0x100;
        const long Mark = 0x31445053444F4D50; // "PMODSPD1": a timer hooked before (PMod or PCEngine restarted, the game didn't); the same mark, so the two never stack
        readonly Proc p;
        readonly List<long> data = new List<long>();
        public int Hooked => data.Count; /// <summary>The routine that answers for QueryPerformanceCounter.</summary>
        public long Counter
        {
            get; private set;
        }

        internal enum Clock
        {
            Counter, Ticks64, Ticks32
        }
        static readonly (string dll, string fn, Clock kind)[] Timers =
        {
            ("kernel32.dll", "QueryPerformanceCounter", Clock.Counter),
            ("kernel32.dll", "GetTickCount64", Clock.Ticks64),
            ("winmm.dll", "timeGetTime", Clock.Ticks32),
            ("kernel32.dll", "GetTickCount", Clock.Ticks32), // last: only looked for in 32-bit games
        };
        /// <summary>Newer compilers import the same functions through Windows' "api-ms-win" names.</summary>
        static bool Carries(string dll) => dll.StartsWith("api-ms-win-", StringComparison.OrdinalIgnoreCase) || dll.StartsWith("kernel", StringComparison.OrdinalIgnoreCase) || dll.StartsWith("winmm", StringComparison.OrdinalIgnoreCase);
        (string dll, string fn, Clock kind)[] Wanted => p.Is64 ? Timers.Take(3).ToArray() : Timers;

        /// <summary>Hooks the timers imported by the given modules (the game's exe and its own DLLs, not Windows').</summary>
        public SpeedHack(Proc p, IEnumerable<Module> modules)
        {
            this.p = p;
            var mods = modules.ToList();
            var slots = mods.SelectMany(m => Imports(m)).Where(s => Wanted.Any(t => t.fn == s.fn)).ToList();
            if (slots.Count == 0 && mods.Count > 0)
                slots = Resolved(mods[0]);
            // reuse our own routines rather than wrap them again (speeds would multiply)
            foreach (var s in slots.ToList())
            {
                long d = p.ReadPtr(s.slot) - 0x40;
                if (p.TryRead(d + 0x30, 8, out var m) && BitConverter.ToInt64(m, 0) == Mark)
                {
                    data.Add(d);
                    slots.Remove(s);
                    if (s.fn == "QueryPerformanceCounter")
                        Counter = d + 0x40;
                }
            }
            if (slots.Count == 0)
                return;
            long mem = p.AllocKept(Block * slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                long d = mem + i * Block, code = d + 0x40;
                var kind = Timers.First(t => t.fn == slots[i].fn).kind;
                long real = p.ReadPtr(slots[i].slot);
                var init = new byte[0x38];
                BitConverter.GetBytes(1.0).CopyTo(init, 0);
                BitConverter.GetBytes(1.0).CopyTo(init, 8);
                BitConverter.GetBytes(real).CopyTo(init, 0x28);
                BitConverter.GetBytes(Mark).CopyTo(init, 0x30);
                p.Write(d, init);
                p.Write(code, (p.Is64 ? Routine(kind, d) : Routine32(kind, d)).Bytes(code));
                p.WritePtr(slots[i].slot, code);
                data.Add(d);
                if (kind == Clock.Counter)
                    Counter = code;
            }
        }

        public void Set(double speed)
        {
            foreach (var d in data)
                p.Write(d, speed);
        }

        static Asm Routine(Clock kind, long d)
        {
            // everything after reading the real time; for QueryPerformanceCounter a failed call skips it
            var rest = new Asm();
            if (kind == Clock.Counter)
                rest.Raw(0x4C, 0x8B, 0x03);                         // mov r8,[rbx]
            else
            {
                if (kind == Clock.Ticks32)
                    rest.Raw(0x89, 0xC0);
                rest.Raw(0x49, 0x89, 0xC0);
            } // (mov eax,eax;) mov r8,rax
            rest.Raw(0x48, 0xBA).Q(d);                                                    // mov rdx,data
            rest.Raw(0xF0, 0x0F, 0xBA, 0x6A, 0x20, 0x00, 0x73, 0x04, 0xF3, 0x90, 0xEB, 0xF4); // spin: lock bts [rdx+20h],0; jnc +4; pause; jmp spin
            rest.Raw(0x4C, 0x89, 0xC0, 0x48, 0x2B, 0x42, 0x10);                           // mov rax,r8; sub rax,[rdx+10h]
            rest.Raw(0xF2, 0x48, 0x0F, 0x2A, 0xC0, 0xF2, 0x0F, 0x59, 0x42, 0x08);         // cvtsi2sd xmm0,rax; mulsd xmm0,[rdx+8]
            rest.Raw(0xF2, 0x0F, 0x58, 0x42, 0x18);                                       // addsd xmm0,[rdx+18h]: the game's time now
            rest.Raw(0xF2, 0x0F, 0x10, 0x0A, 0x66, 0x0F, 0x2E, 0x4A, 0x08, 0x74, 0x0E);   // movsd xmm1,[rdx]; ucomisd xmm1,[rdx+8]; je keep
            rest.Raw(0xF2, 0x0F, 0x11, 0x42, 0x18, 0x4C, 0x89, 0x42, 0x10, 0xF2, 0x0F, 0x11, 0x4A, 0x08); // new speed: restart from now
            rest.Raw(0xF2, 0x48, 0x0F, 0x2C, 0xC0, 0xC7, 0x42, 0x20, 0, 0, 0, 0);         // keep: cvttsd2si rax,xmm0; unlock
            if (kind == Clock.Counter)
                rest.Raw(0x48, 0x89, 0x03, 0xB8, 1, 0, 0, 0);       // mov [rbx],rax; mov eax,1

            var a = new Asm().Raw(0x53, 0x48, 0x83, 0xEC, 0x20);                          // push rbx; sub rsp,20h
            if (kind == Clock.Counter)
                a.Raw(0x48, 0x89, 0xCB);                            // mov rbx,rcx (the LARGE_INTEGER*)
            a.Rel(d + 0x28, 0xFF, 0x15);                                                   // call [real]
            if (kind == Clock.Counter)
                a.Raw(0x85, 0xC0, 0x74, (byte)rest.Length);         // test eax,eax; jz done
            a.Raw(rest.Bytes(0));
            return a.Raw(0x48, 0x83, 0xC4, 0x20, 0x5B, 0xC3);                             // done: add rsp,20h; pop rbx; ret
        }

        /// <summary>The same in x86, on the FPU at full precision (Direct3D 9 games leave it at single, too coarse for a timer).</summary>
        internal static Asm Routine32(Clock kind, long d)
        {
            int A(long x) => unchecked((int)x);
            var rest = new Asm();                                                          // to edx:eax = the real time
            if (kind == Clock.Counter)
                rest.Raw(0x8B, 0x03, 0x8B, 0x53, 0x04);
            else if (kind == Clock.Ticks32)
                rest.Raw(0x31, 0xD2);
            rest.Raw(0xB9).D(A(d));                                                        // mov ecx,data
            rest.Raw(0xF0, 0x0F, 0xBA, 0x69, 0x20, 0x00, 0x73, 0x04, 0xF3, 0x90, 0xEB, 0xF4); // spin: lock bts [ecx+20h],0; jnc +4; pause; jmp spin
            rest.Raw(0x83, 0xEC, 0x10, 0xD9, 0x3C, 0x24, 0x66, 0xC7, 0x44, 0x24, 0x02, 0x7F, 0x03, 0xD9, 0x6C, 0x24, 0x02); // sub esp,10h; fnstcw [esp]; fldcw 37Fh
            rest.Raw(0x89, 0x44, 0x24, 0x08, 0x89, 0x54, 0x24, 0x0C, 0xDF, 0x6C, 0x24, 0x08); // [esp+8] = now; fild it
            rest.Raw(0xDF, 0x69, 0x10, 0xDE, 0xE9, 0xDC, 0x49, 0x08, 0xDC, 0x41, 0x18);    // - [ecx+10h]; * [ecx+8]; + [ecx+18h]: the game's time now
            var change = new Asm().Raw(0xDD, 0x51, 0x18, 0x8B, 0x44, 0x24, 0x08, 0x89, 0x41, 0x10, 0x8B, 0x44, 0x24, 0x0C, 0x89, 0x41, 0x14) // new speed: restart from now
                .Raw(0x8B, 0x01, 0x89, 0x41, 0x08, 0x8B, 0x41, 0x04, 0x89, 0x41, 0x0C).Bytes(0);
            rest.Raw(0x8B, 0x01, 0x3B, 0x41, 0x08, 0x75, 0x08, 0x8B, 0x41, 0x04, 0x3B, 0x41, 0x0C, 0x74, (byte)change.Length).Raw(change); // the speed asked for = in use: skip
            rest.Raw(0xDF, 0x7C, 0x24, 0x08, 0xC7, 0x41, 0x20, 0, 0, 0, 0, 0xD9, 0x2C, 0x24); // fistp [esp+8]; unlock; the FPU as it was
            rest.Raw(0x8B, 0x44, 0x24, 0x08, 0x8B, 0x54, 0x24, 0x0C, 0x83, 0xC4, 0x10);    // edx:eax = result
            if (kind == Clock.Counter)
                rest.Raw(0x89, 0x03, 0x89, 0x53, 0x04, 0xB8, 1, 0, 0, 0); // mov [ebx],eax; mov [ebx+4],edx; mov eax,1

            var a = new Asm().Raw(0x53);                                                   // push ebx
            if (kind == Clock.Counter)
                a.Raw(0x8B, 0x5C, 0x24, 0x08, 0x53);                 // mov ebx,[esp+8]; push ebx
            a.Raw(0xFF, 0x15).D(A(d + 0x28));                                              // call [real]
            if (kind == Clock.Counter)
                a.Raw(0x85, 0xC0, 0x0F, 0x84).D(rest.Length);        // test eax,eax; jz done
            a.Raw(rest.Bytes(0)).Raw(0x5B);
            return kind == Clock.Counter ? a.Raw(0xC2, 0x04, 0x00) : a.Raw(0xC3);           // done: pop ebx; ret
        }

        [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr LoadLibraryW(string name);
        [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string name);

        /// <summary>
        /// For an exe without an import table (packed or protected, e.g. Monster Hunter Rise): the pointers to the timers
        /// that the game resolved itself and keeps in its data. Windows' DLLs sit at the same address in every process.
        /// </summary>
        List<(string dll, string fn, long slot)> Resolved(Module m)
        {
            var want = new Dictionary<long, (string dll, string fn)>();
            foreach (var t in Timers)
            {
                if (!p.Is64)
                {
                    var x = p.Export(p.Mod(t.dll), t.fn);
                    if (x != 0)
                        want[x] = (t.dll, t.fn);
                    continue;
                }
                if (t.fn == "GetTickCount")
                    continue;
                var h = LoadLibraryW(t.dll);
                var f = h == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(h, t.fn);
                if (f != IntPtr.Zero)
                    want[f.ToInt64()] = (t.dll, t.fn);
            }
            var list = new List<(string, string, long)>();
            var ours = new Dictionary<long, List<long>>(); // slots that may already hold one of our routines (restarted since)
            const int step = 0x100000;
            for (long off = 0; off < m.Size; off += step)
            {
                if (!p.TryRead(m.Base + off, (int)Math.Min(step, m.Size - off), out var blk))
                    continue;
                for (int i = 0; i + p.PtrSize <= blk.Length; i += p.PtrSize)
                {
                    long v = p.Is64 ? BitConverter.ToInt64(blk, i) : BitConverter.ToUInt32(blk, i);
                    if (want.TryGetValue(v, out var w))
                        list.Add((w.dll, w.fn, m.Base + off + i));
                    else if ((v & 0xFF) == 0x40 && v > 0x10000 && v < 0x7FFFFFFFFFFF && (v < m.Base || v >= m.Base + m.Size))
                    {
                        if (!ours.TryGetValue(v, out var l))
                            ours[v] = l = new List<long>();
                        l.Add(m.Base + off + i);
                    }
                }
            }
            foreach (var kv in ours)
                if (p.TryRead(kv.Key - 0x40 + 0x30, 8, out var mk) && BitConverter.ToInt64(mk, 0) == Mark)
                    foreach (var slot in kv.Value)
                        list.Add(("", "", slot)); // the constructor reuses these (it reads the Mark)
            return list;
        }

        /// <summary>The module's import slots: (dll, function, address of the slot holding the function's address).</summary>
        IEnumerable<(string dll, string fn, long slot)> Imports(Module m)
        {
            var list = new List<(string, string, long)>();
            try
            {
                long b = m.Base, pe = b + p.I32(b + 0x3C);
                int dir = p.I32(pe + 24 + (p.Is64 ? 112 : 96) + 8); // optional header data directory 1: imports
                if (dir == 0)
                    return list;
                for (long desc = b + dir; ; desc += 20)
                {
                    int oft = p.I32(desc), name = p.I32(desc + 12), ft = p.I32(desc + 16);
                    if (name == 0)
                        break;
                    var dll = p.Str(b + name, 64);
                    if (!Carries(dll))
                        continue;
                    for (int k = 0; ; k++)
                    {
                        long e = p.Is64 ? p.I64(b + (oft != 0 ? oft : ft) + 8L * k) : p.I32(b + (oft != 0 ? oft : ft) + 4L * k);
                        if (e == 0)
                            break;
                        if (e < 0)
                            continue; // by ordinal
                        list.Add((dll, p.Str(b + (e & 0x7FFFFFFF) + 2, 64), b + ft + (long)p.PtrSize * k));
                    }
                }
            }
            catch (BadAddress) { }
            return list;
        }
    }
}
