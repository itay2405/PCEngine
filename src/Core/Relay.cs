using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace PCEngine
{
    public sealed unsafe partial class Debugger
    {
        /* A thread can hide from debuggers, and some copy protections do that to a game's main thread. Windows then gives its breakpoints to the game
           instead of the debugger, and the game crashes. So a small piece of code in the game takes them, says so in a table and waits there until the
           debugger has answered. What the debugger reads and changes of such a thread is the record it goes on with. */
        const int Hiders = 16, Row = 0x20, First = 0x10, Slow = 0x4000, Clock = 0x7FFE0320 /* Windows' clock, readable in every program: 64 ticks a second */, Patience = 10 * 64;
        long table, handler; int shy; readonly Dictionary<int, long> rows = new(); readonly HashSet<int> deaf = new(); readonly Dictionary<IntPtr, (long record, long row)> held = new(); long busy;
        [DllImport("ntdll")] static extern int NtQueryInformationThread(IntPtr h, int what, byte* data, int size, IntPtr got);
        static bool Hides(IntPtr thread)
        {
            byte b = 0;
            return NtQueryInformationThread(thread, 17, &b, 1, IntPtr.Zero) == 0 && b != 0;
        }
        /// <summary>How many of the game's threads hide from debuggers, and are listened to in another way.</summary>
        public int Hidden => shy;

        /// <summary>Before the debugger enters: with it inside, a call into the game would wait for the debugger itself.</summary>
        void Listen()
        {
            try
            {
                using var g = Process.GetProcessById(p.Process.Id);
                foreach (ProcessThread t in g.Threads)
                {
                    var h = N.OpenThread(0x40, false, t.Id);
                    if (h == IntPtr.Zero)
                        continue;
                    if (Hides(h))
                        shy++;
                    N.CloseHandle(h);
                }
                if (shy == 0)
                    return;
                var k = p.Mod("kernel32.dll");
                long sleep = p.Export(k, "Sleep"), add = p.Export(p.Mod("ntdll.dll"), "RtlAddVectoredExceptionHandler");
                long at = p.Alloc(0x1000), code = at + 0x400;
                p.Write(code, Catch(at, code, sleep).Bytes(code));
                if ((handler = p.Calls(new[] { (add, new[] { 1L, code }) }, 5000)[0]) == 0)
                    return;
                table = at;
                Log.Write($"{shy} threads of this game hide from debuggers: listening inside");
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress or TimeoutException or ArgumentException or NullReferenceException) { Log.Write("can't listen to hidden threads: " + e.Message); }
        }
        void Unlisten()
        {
            if (table == 0)
                return;
            table = 0;
            rows.Clear();
            try
            {
                p.Calls(new[] { (p.Export(p.Mod("ntdll.dll"), "RtlRemoveVectoredExceptionHandler"), new[] { handler }) }, 5000);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress or TimeoutException) { Log.Write("the listener stays in the game: " + e.Message); }
        }

        /// <summary>The code in the game. When nobody has answered for a long time, PCEngine is gone: then it takes the breakpoints out itself and lets the game go on.</summary>
        Asm Catch(long table, long at, long sleep) => Asm.Marked(at, (c, to, mark) =>
        {
            bool x = p.Is64;
            string A = x ? "rax" : "eax", B = x ? "rbx" : "ebx", S = x ? "rsi" : "esi", D = x ? "rdi" : "edi", ptr = x ? "qword ptr" : "dword ptr";
            void I(string line) => c.Raw(Assembler.Line(line, 0, x));
            void If(byte cc, string name) => c.Rel(to(name), 0x0F, cc);
            const byte Same = 0x84, Other = 0x85, Below = 0x82, NotBelow = 0x83;
            I("push " + B);
            I("push " + S);
            I("push " + D);
            I(x ? "sub rsp, 0x20" : "mov esi, dword ptr [esp+0x10]");
            if (x)
                I("mov rsi, rcx");
            I($"mov {A}, {ptr} [{S}]");
            I($"mov edx, dword ptr [{A}]");
            I("cmp edx, 0x80000004");
            If(Same, "ours");
            I("cmp edx, 0x80000003");
            If(Other, "pass");
            mark("ours");
            I(x ? "mov eax, dword ptr gs:[0x48]" : "mov eax, dword ptr fs:[0x24]");
            I($"mov {B}, 0x{table + First:X}");
            I($"mov ecx, 0x{Hiders:X}");
            mark("find");
            I($"cmp dword ptr [{B}], eax");
            If(Same, "found");
            I($"add {B}, 0x{Row:X}");
            I("dec ecx");
            If(Other, "find");
            mark("pass");
            I("xor eax, eax");
            c.Jmp(to("out"));
            mark("found");
            I($"mov dword ptr [{B}+0x10], edx");
            I($"mov {A}, {ptr} [{S}]");
            I($"mov {A}, {ptr} [{A}+0x{(x ? 0x10 : 0xC):X}]");
            I($"mov {ptr} [{B}+0x18], {A}");
            I($"mov {A}, {ptr} [{S}+0x{p.PtrSize:X}]");
            I($"mov {ptr} [{B}+0x8], {A}");
            I($"mov {A}, 0x{table:X}");
            I($"mov esi, dword ptr [{A}]");
            I("xor edi, edi");
            I($"mov {A}, 0x{Clock:X}");
            I($"mov eax, dword ptr [{A}]");
            I($"mov dword ptr [{B}+0x14], eax");
            I($"mov dword ptr [{B}+0x4], 0x1");
            mark("wait");
            I($"mov eax, dword ptr [{B}+0x4]");
            I("cmp eax, 0x1");
            If(Other, "answered");
            I($"cmp edi, 0x{Slow:X}");
            If(NotBelow, "sleep");
            I("inc edi");
            I("pause");
            c.Jmp(to("wait"));
            mark("sleep");
            I(x ? "mov ecx, 0x1" : "push 0x1");
            I($"mov {A}, 0x{sleep:X}");
            I("call " + A);
            I($"mov {A}, 0x{table:X}");
            I($"mov eax, dword ptr [{A}]");
            I("cmp eax, esi");
            If(Same, "silence");
            I("mov esi, eax");
            I($"mov {A}, 0x{Clock:X}");
            I($"mov eax, dword ptr [{A}]");
            I($"mov dword ptr [{B}+0x14], eax");
            c.Jmp(to("wait"));
            mark("silence");
            I($"mov {A}, 0x{Clock:X}");
            I($"mov eax, dword ptr [{A}]");
            I($"sub eax, dword ptr [{B}+0x14]");
            I($"cmp eax, 0x{Patience:X}");
            If(Below, "wait");
            I($"mov {A}, {ptr} [{B}+0x8]");
            I($"mov dword ptr [{A}+0x{(x ? 0x70 : 0x18):X}], 0x0");
            I($"and dword ptr [{A}+0x{(x ? 0x44 : 0xC0):X}], 0xFFFFFEFF");
            I("mov eax, 0x2");
            mark("answered");
            I($"mov dword ptr [{B}+0x4], 0x0");
            I("cmp eax, 0x2");
            I("mov eax, 0x0");
            If(Other, "out");
            I("mov eax, 0xFFFFFFFF");
            mark("out");
            if (x)
                I("add rsp, 0x20");
            I("pop " + D);
            I("pop " + S);
            I("pop " + B);
            if (x)
                I("ret");
            else
                c.Raw(0xC2, 4, 0);
        });

        /// <summary>A hidden thread gets a row in the table, or no breakpoints at all when nobody listens in the game.</summary>
        bool Heard(int tid, IntPtr h)
        {
            if (rows.ContainsKey(tid))
                return true;
            if (!Hides(h))
                return true;
            if (table == 0 || rows.Count == Hiders)
            {
                if (deaf.Add(tid))
                    Log.Write($"thread {tid} hides from debuggers, and nobody listens there");
                return false;
            }
            long row = table + First + rows.Count * Row;
            try
            {
                p.Write(row, BitConverter.GetBytes(tid));
            }
            catch (BadAddress) { return false; } // the game is gone
            rows[tid] = row;
            return true;
        }

        /// <summary>A breakpoint in the code itself is met by every thread, also by one that couldn't hand it on.</summary>
        void AllHeard()
        {
            foreach (var (tid, h) in threads)
                if (!Heard(tid, h))
                    throw new InvalidOperationException("A thread of this game hides from debuggers, and a breakpoint in the code would crash it there.");
        }

        void Beat()
        {
            if (table != 0)
                try
                {
                    p.Write(table, BitConverter.GetBytes((int)Environment.TickCount64));
                }
                catch (BadAddress) { }
        }
        /// <summary>Answers the hidden threads that wait at a breakpoint.</summary>
        bool Hear()
        {
            if (table == 0)
                return false;
            Beat();
            if (!p.TryRead(table + First, Hiders * Row, out var all))
                return false;
            bool any = false;
            foreach (var (tid, row) in rows.ToList())
            {
                int o = (int)(row - table - First);
                if (BitConverter.ToInt32(all, o + 4) != 1)
                    continue;
                any = true;
                bool ours = true;
                if (threads.TryGetValue(tid, out var h))
                {
                    held[h] = (p.Is64 ? BitConverter.ToInt64(all, o + 8) : BitConverter.ToUInt32(all, o + 8), row);
                    try
                    {
                        ours = BitConverter.ToUInt32(all, o + 0x10) == 0x80000003 ? Break(tid, p.Is64 ? BitConverter.ToInt64(all, o + 0x18) : BitConverter.ToUInt32(all, o + 0x18)) : Trap(tid);
                    }
                    finally { held.Remove(h); }
                }
                try
                {
                    if (p.I32(row + 4) == 1)
                        p.Write(row + 4, BitConverter.GetBytes(ours ? 2 : 3));
                }
                catch (BadAddress) { }
            }
            if (any)
                busy = Environment.TickCount64;
            return any;
        }
        /// <summary>How long to wait for Windows' next message: hardly at all while hidden threads keep asking.</summary>
        uint Doze()
        {
            if (table == 0)
                return 15;
            if (Environment.TickCount64 - busy > 100)
                return 1;
            Thread.Yield();
            return 0;
        }

        /// <summary>The whole game stands still at a breakpoint of its own, but not at one of a hidden thread: then the others are held.</summary>
        // shortcut: if PCEngine is killed in the middle of such a stop, the others stay held. Windows 11 can tie that to a handle (NtChangeThreadState)
        List<IntPtr> Hush(int tid)
        {
            var o = new List<IntPtr>();
            if (threads.TryGetValue(tid, out var mine) && held.ContainsKey(mine))
                foreach (var h in threads.Values)
                    if (h != mine && N.SuspendThread(h) != uint.MaxValue)
                        o.Add(h);
            return o;
        }

        const int Record64 = 0x4D0, Record32 = 0x2CC;
        bool FromRecord(IntPtr h)
        {
            if (!held.TryGetValue(h, out var at) || !p.TryRead(at.record, p.Is64 ? Record64 : Record32, out var b))
                return false;
            b.CopyTo(new Span<byte>(ctx, CtxSize));
            return true;
        }
        bool ToRecord(IntPtr h, byte* c)
        {
            if (!held.TryGetValue(h, out var at))
                return false;
            if (!p.TryRead(at.row + 4, 4, out var state) || BitConverter.ToInt32(state) != 1)
                return true; // PCEngine was away for so long that the game went on by itself
            *(uint*)(c + (p.Is64 ? 0x30 : 0)) |= 0x10; // with its breakpoints
            try
            {
                p.Write(at.record, new Span<byte>(c, p.Is64 ? Record64 : Record32).ToArray());
            }
            catch (BadAddress) { }
            return true;
        }
    }
}
