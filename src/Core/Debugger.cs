using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using Iced.Intel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    public enum Watch
    {
        Run = 0, Write = 1, Access = 3
    }

    /// <summary>The CPU's registers at one moment.</summary>
    public class Registers
    {
        public static readonly string[] Names64 = { "RAX", "RCX", "RDX", "RBX", "RSP", "RBP", "RSI", "RDI", "R8", "R9", "R10", "R11", "R12", "R13", "R14", "R15" };
        public static readonly string[] Names32 = { "EAX", "ECX", "EDX", "EBX", "ESP", "EBP", "ESI", "EDI" };
        public long[] R = new long[16]; public long Ip; public uint Flags; public bool Is64; public float[] Xmm = new float[16]; /// <summary>The other three parts of each vector register.</summary>
        public float[] XmmRest = new float[48];
        public string[] Names => Is64 ? Names64 : Names32;
        public long Sp => R[4];
    }

    /// <summary>One instruction that touched a watched address (or reached a breakpoint).</summary>
    public class Touch
    {
        public long Ip; public int Count; public Registers Last; public int Thread;
        /// <summary>For a write by a small piece of code that serves many: how far up the stack its caller stands (-1: it isn't such code), and who called.</summary>
        public int? Up; public readonly ConcurrentDictionary<long, bool> From = new();
    }

    /// <summary>
    /// A debugger that uses the CPU's four hardware breakpoints first, because they change nothing in the game, and patched
    /// ones (int3) when those are taken. All debug calls must come
    /// from the thread that attached, so everything runs through one loop. Letting go clears the breakpoints and handles
    /// the ones already on their way before detaching: a breakpoint the game got alone would crash it.
    /// </summary>
    public sealed unsafe partial class Debugger : IDisposable
    {
        public class Point
        {
            public int Slot; public long At; public int Size; public Watch Kind; public bool Pause; public readonly ConcurrentDictionary<long, Touch> Touches = new(); internal int OnlyThread; internal bool Temporary; internal long MinSp;
            /// <summary>The processor had no room, so the breakpoint is a byte in the code. Reads through Proc still show the real byte.</summary>
            public bool Soft; public long Hits; public bool Off;
            /// <summary>Only counts when this holds. / Written each time. / Stops only after this many hits.</summary>
            public Expr If; public string LogText; internal Func<Expr.At, string> Line; public int After;
        }
        public INames Names; public readonly ConcurrentQueue<string> Lines = new(), /* the same for an AI, which looks beside the window */ ForAi = new();
        /// <summary>Why the game is frozen, when it isn't a breakpoint or a step.</summary>
        public string Why
        {
            get; private set;
        }

        const uint Continue = 0x10002, NotHandled = 0x80010001;
        const int CtxSize = 1232;
        readonly Proc p; readonly Thread loop; readonly BlockingCollection<Action> work = new(); readonly Dictionary<int, IntPtr> threads = new(); readonly Point[] slots = new Point[4];
        volatile bool stop; Exception failed; readonly ManualResetEventSlim ready = new(), ended = new(); int stepping; uint resume;
        readonly AutoResetEvent go = new(false);

        /// <summary>Set while the game is frozen at a breakpoint.</summary>
        public Registers PausedAt
        {
            get; private set;
        }
        public int PausedThread
        {
            get; private set;
        }
        /// <summary>Raised on the debugger's thread when the game freezes or runs again.</summary>
        public event Action Changed;
        public bool Attached => !ended.IsSet;
        /// <summary>The breakpoints in place now, without the ones stepping uses.</summary>
        public IEnumerable<Point> Points
        {
            get
            {
                lock (soft)
                    return slots.Where(s => s != null && !s.Temporary).Concat(soft.Values.Where(s => !s.Temporary)).Concat(off).ToList();
            }
        }
        readonly Dictionary<long, Point> soft = new(); readonly HashSet<long> gone = new(); readonly List<Point> off = new();

        public Debugger(Proc p)
        {
            if (p.File_ != null)
                throw new InvalidOperationException(Proc.NotRunning);
            this.p = p;
            loop = new Thread(Loop) { IsBackground = true, Name = "debugger" };
            loop.Start();
            ready.Wait();
            if (failed != null)
                throw failed;
        }

        // ---- what the app asks for ----

        public Point Add(long at, int size, Watch kind, bool pause = false)
        {
            if (kind == Watch.Run)
                size = 1;
            else if (size is not (1 or 2 or 4 or 8) || size == 8 && !p.Is64)
                size = 4;
            if (at % size != 0)
                size = 1;
            return Ask(() => Place(new Point { At = at, Size = size, Kind = kind, Pause = pause }));
        }
        public void Remove(Point x)
        {
            if (Attached)
                Ask(() => { lock (soft) if (!off.Remove(x)) Free(x); return 0; });
        }
        /// <summary>Switches a breakpoint off without losing it, and on again.</summary>
        public void Switch(Point x, bool on)
        {
            if (Attached)
                Ask(() => { if (on == !x.Off) return 0; if (on) { Place(x); x.Off = false; lock (soft) off.Remove(x); } else { Free(x); x.Off = true; lock (soft) off.Add(x); } return 0; });
        }
        /// <summary>Runs until the marked line, from a pause or while the game runs.</summary>
        public void RunTo(long at)
        {
            if (PausedAt != null)
                Until(at, 0, false);
            else
                Ask(() => Place(new Point { At = at, Size = 1, Kind = Watch.Run, Pause = true, Temporary = true }));
        }

        /// <summary>Changes a register of the frozen thread: R0 to R15 by index, 16 the instruction pointer, 17 the flags.</summary>
        public void SetRegister(int i, long v) => Ask(() =>
        {
            if (PausedAt == null || !threads.TryGetValue(PausedThread, out var h))
                throw new InvalidOperationException("Registers can only be changed while the game is paused.");
            uint what = p.Is64 ? 0x1Fu : 0x3Fu;
            var c = Ctx(h, what);
            if (p.Is64)
            {
                if (i < 16)
                    *(long*)(c + 0x78 + i * 8) = v;
                else if (i == 16)
                    *(long*)(c + 0xF8) = v;
                else
                    *(uint*)(c + 0x44) = (uint)v;
            }
            else
                *(uint*)(c + (i < 8 ? at32[i] : i == 16 ? 0xB8 : 0xC0)) = (uint)v;
            Put(h, c);
            PausedAt = Read(Ctx(h, what));
            return 0;
        });
        /// <summary>Changes the first part of a vector register.</summary>
        public void SetXmm(int i, float v) => Ask(() => { if (PausedAt == null || !threads.TryGetValue(PausedThread, out var h)) throw new InvalidOperationException("Registers can only be changed while the game is paused."); uint what = p.Is64 ? 0x1Fu : 0x3Fu; var c = Ctx(h, what); *(float*)(c + (p.Is64 ? 0x1A0 : 0xCC + 0xA0) + i * 16) = v; Put(h, c); PausedAt = Read(Ctx(h, what)); return 0; });
        static readonly int[] at32 = { 0xB0, 0xAC, 0xA8, 0xA4, 0xC4, 0xB4, 0xA0, 0x9C };

        // ---- trace: every instruction, recorded ----

        public sealed class Step
        {
            public Iced.Intel.Instruction I; public Registers R; public long Wrote; public byte[] Value; public int Depth;
        }
        sealed class Tracing
        {
            public List<Step> Steps = new(); public int Max; public Module Stay; public long Sp; public bool ToReturn; public volatile bool Stop; public readonly Dictionary<long, Iced.Intel.Instruction> Known = new();
        }
        Tracing trace; /// <summary>The last recording.</summary>
        public IReadOnlyList<Step> Steps { get; private set; } = Array.Empty<Step>(); public string TraceEnd
        {
            get; private set;
        }
        /// <summary>Records from the paused line on: until this function returns, or the given number of lines. Calls into other modules run in full.</summary>
        public void Trace(int max, bool toReturn = true)
        {
            var r = PausedAt;
            if (r == null)
                return;
            trace = new Tracing { Max = max, Sp = r.Sp, ToReturn = toReturn, Stay = p.Modules().FirstOrDefault(m => r.Ip >= m.Base && r.Ip < m.Base + m.Size) };
            Note(trace, r);
            stepping = PausedThread;
            Resume(0x100);
        }
        public void StopTrace()
        {
            if (trace is { } t)
                t.Stop = true;
        }

        void Note(Tracing t, Registers r)
        {
            if (!t.Known.TryGetValue(r.Ip, out var i))
                t.Known[r.Ip] = i = Code.Decode(p, r.Ip, 1).FirstOrDefault();
            t.Steps.Add(new Step { I = i, R = r });
        }
        /// <summary>After one step of a trace. True: go on; false: the trace is over.</summary>
        bool Record(int tid, Registers r)
        {
            var t = trace;
            var last = t.Steps[^1];
            var i = last.I;
            if (i.OpCount > 0 && i.Op0Kind == Iced.Intel.OpKind.Memory && i.MemorySize != Iced.Intel.MemorySize.Unknown && Writes(i))
            {
                long at = Code.Address(i, last.R);
                if (p.TryRead(at, Math.Clamp(i.MemorySize.GetSize(), 1, 32), out var b))
                {
                    last.Wrote = at;
                    last.Value = b;
                }
            }
            string end = t.Stop ? "Stopped." : t.ToReturn && r.Sp > t.Sp ? "The function returned." : t.Steps.Count >= t.Max ? $"{t.Max:N0} lines recorded." : null;
            if (end != null)
            {
                Finish(end);
                return false;
            }
            if (t.Stay != null && (r.Ip < t.Stay.Base || r.Ip >= t.Stay.Base + t.Stay.Size) && p.TryRead(r.Sp, p.PtrSize, out var top))
            {
                long back = p.Is64 ? BitConverter.ToInt64(top, 0) : BitConverter.ToUInt32(top, 0);
                if (back >= t.Stay.Base && back < t.Stay.Base + t.Stay.Size)
                {
                    Place(new Point { At = back, Size = 1, Kind = Watch.Run, Pause = true, Temporary = true, OnlyThread = tid, MinSp = r.Sp + 1 });
                    return true;
                } // a call out: run it
            }
            Note(t, r);
            return true;
        }
        static bool Writes(Iced.Intel.Instruction i) => i.Mnemonic is not (Iced.Intel.Mnemonic.Cmp or Iced.Intel.Mnemonic.Test or Iced.Intel.Mnemonic.Push or Iced.Intel.Mnemonic.Ucomiss or Iced.Intel.Mnemonic.Comiss or Iced.Intel.Mnemonic.Bt) && i.FlowControl == Iced.Intel.FlowControl.Next;
        void Finish(string end)
        {
            Steps = trace.Steps;
            TraceEnd = end;
            trace = null;
        }

        public void Run() => Resume(0);
        public void StepInto()
        {
            stepping = PausedThread;
            Resume(0x100);
        }
        /// <summary>To the next line, running any call on this one in full.</summary>
        public void StepOver()
        {
            var r = PausedAt;
            if (r == null)
                return;
            var i = Code.Decode(p, r.Ip, 1).FirstOrDefault();
            if (i.Length == 0 || i.FlowControl is not (Iced.Intel.FlowControl.Call or Iced.Intel.FlowControl.IndirectCall))
            {
                StepInto();
                return;
            }
            Until((long)i.NextIP, r.Sp, true);
        }
        /// <summary>Until the current function returns to its caller.</summary>
        public void StepOut()
        {
            var r = PausedAt;
            if (r == null)
                return;
            var back = Code.Stack(p, r).Skip(1).FirstOrDefault();
            if (back.ip == 0)
                throw new InvalidOperationException("The caller can't be told from here. Step a few lines and try again.");
            Until(back.ip, r.Sp + 1, true);
        }
        void Until(long at, long minSp, bool mine)
        {
            var t = mine ? PausedThread : 0;
            pending = new Point { At = at, Size = 1, Kind = Watch.Run, Pause = true, Temporary = true, OnlyThread = t, MinSp = minSp };
            Resume(0);
        }
        Point pending;
        void Resume(uint flags)
        {
            if (PausedAt == null)
                return;
            resume = flags;
            go.Set();
        }

        T Ask<T>(Func<T> f)
        {
            if (Thread.CurrentThread == loop)
                return f();
            if (PausedAt != null)
            {
                lock (work)
                    return f();
            } // the loop waits in Pause: the game is frozen, so it is safe here
            var t = new TaskCompletionSource<T>();
            work.Add(() => { try { t.SetResult(f()); } catch (Exception e) { t.SetException(e); } });
            // no thread may be left waiting for the end: dozens of breakpoints would use up the pool
            var one = new Task[] { t.Task };
            while (Task.WaitAny(one, 50) < 0)
                if (ended.IsSet && Task.WaitAny(one, 200) < 0)
                    throw new InvalidOperationException("The game closed.");
            return t.Task.GetAwaiter().GetResult();
        }

        Point Place(Point x)
        {
            x.Slot = Array.IndexOf(slots, null);
            if (x.Slot >= 0)
            {
                slots[x.Slot] = x;
                Arm();
                return x;
            }
            if (x.Kind != Watch.Run)
                throw new InvalidOperationException("The processor can watch four addresses at a time and all are in use. Stop one first.");
            lock (soft)
            {
                if (soft.TryGetValue(x.At, out var o))
                {
                    if (x.Temporary)
                    {
                        o.Pause = true;
                        return o;
                    }
                    throw new InvalidOperationException("There's already a breakpoint on this line.");
                }
                if (!p.TryRead(x.At, 1, out _))
                    throw new BadAddress(x.At);
                AllHeard();
                x.Soft = true;
                soft[x.At] = x;
                gone.Remove(x.At);
                p.Mask(x.At);
            }
            return x;
        }
        void Free(Point x)
        {
            if (x.Soft)
            {
                lock (soft)
                    if (soft.Remove(x.At))
                    {
                        p.Unmask(x.At);
                        gone.Add(x.At);
                    }
                x.Soft = false;
                return;
            }
            if (x.Slot >= 0 && slots[x.Slot] == x)
            {
                slots[x.Slot] = null;
                Arm();
            }
        }

        // ---- the loop ----

        void Loop()
        {
            Listen();
            if (!N.DebugActiveProcess(p.Process.Id))
            {
                Unlisten();
                var e = Marshal.GetLastWin32Error();
                failed = new InvalidOperationException(e == 5 || e == 87 ? "Windows didn't let the debugger in. Another debugger may be attached, or the game protects itself." : new Win32Exception(e).Message);
                ended.Set();
                ready.Set();
                return;
            }
            N.DebugSetProcessKillOnExit(false);
            var ev = stackalloc byte[256];
            bool alive = true, first = true;
            while (!stop && alive)
            {
                while (work.TryTake(out var w))
                    w();
                if (N.WaitForDebugEvent(ev, Doze()))
                    alive = Handle(ev);
                Hear();
                if (first && threads.Count > 0)
                {
                    first = false;
                    ready.Set();
                }
            }
            ready.Set();
            if (alive)
            {
                lock (soft)
                    foreach (var s in soft.Values.ToList())
                        Free(s);
                if (traps != null)
                {
                    traps.Clear(p);
                    p.Traps = null;
                }
                Array.Clear(slots);
                stepping = 0;
                trace = null;
                Arm();
                // breakpoints that were hit before they were taken out are still on their way; a busy game's own threads and messages never end, so they don't count
                for (long began = Environment.TickCount64, calm = began; alive && Environment.TickCount64 - calm < 90 && Environment.TickCount64 - began < 2000;)
                {
                    if (Hear())
                        calm = Environment.TickCount64;
                    if (N.WaitForDebugEvent(ev, table == 0 ? 30u : 1))
                    {
                        if (*(uint*)ev == 1 && *(uint*)(ev + 16) is 0x80000003 or 0x80000004 or 0x4000001E or 0x4000001F)
                            calm = Environment.TickCount64;
                        alive = Handle(ev);
                    }
                }
                if (alive && !N.DebugActiveProcessStop(p.Process.Id))
                    Log.Write("the debugger couldn't let go: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                if (alive)
                    Unlisten();
            }
            foreach (var t in threads.Values)
                N.CloseHandle(t);
            PausedAt = null;
            ended.Set();
            while (work.TryTake(out var w))
                w();
            Changed?.Invoke();
        }

        bool Handle(byte* ev)
        {
            uint code = *(uint*)ev;
            int pid = *(int*)(ev + 4), tid = *(int*)(ev + 8);
            uint answer = Continue;
            bool alive = true;
            switch (code)
            {
                case 3:
                    CloseFile(*(IntPtr*)(ev + 16));
                    Join(tid);
                    break;       // process
                case 2:
                    Join(tid);
                    break;                                       // thread
                case 4:
                    if (threads.Remove(tid, out var h))
                        N.CloseHandle(h);
                    break;
                case 5:
                    alive = false;
                    break;
                case 6:
                    CloseFile(*(IntPtr*)(ev + 16));
                    break;                  // dll
                case 1:
                    uint x = *(uint*)(ev + 16);
                    if (x is 0x80000004 or 0x4000001E)
                        answer = Trap(tid) ? Continue : NotHandled;
                    else if (x is 0x80000003 or 0x4000001F && Break(tid, *(long*)(ev + 32)))
                        answer = Continue;
                    else if (x is 0x80000003 or 0x4000001F)
                        answer = seen++ < (p.Is64 ? 1 : 2) ? Continue : NotHandled; // Windows' own break-in on attach
                    else
                    {
                        answer = NotHandled; // the game's own; if nobody took it the first time, this is a crash
                        if (*(uint*)(ev + 168) == 0 && !stop)
                        {
                            Join(tid);
                            if (threads.TryGetValue(tid, out var th))
                            {
                                var r = Read(Ctx(th, p.Is64 ? 0x1Fu : 0x3Fu));
                                long bad = *(long*)(ev + 56);
                                Finish2();
                                Why = x == 0xC0000005 ? $"The game crashed: it tried to {(*(long*)(ev + 48) switch { 0 => "read", 1 => "write", _ => "run" })} {bad:X}, which isn't there." : x == 0xC0000094 ? "The game crashed: it divided by zero." : x == 0xC000001D ? "The game crashed: this isn't an instruction." : $"The game crashed (error {x:X8}).";
                                Pause(tid, r);
                                Why = null;
                            }
                        }
                    }
                    break;
            }
            N.ContinueDebugEvent(pid, tid, answer);
            return alive;
        }
        int seen; /// <summary>What the debugger is doing, for the log when something doesn't happen.</summary>
        public string State => $"{(Attached ? "attached" : "let go")}, {(PausedAt is { } r ? $"paused at {r.Ip:X} in {PausedThread}" : "running")}, stepping {stepping}, over {over}, trace {trace?.Steps.Count.ToString() ?? "none"}, slots {string.Join(" ", slots.Select(s => s == null ? "-" : s.At.ToString("X")))}, {soft.Count} soft, {threads.Count} threads";
        static void CloseFile(IntPtr f)
        {
            if (f != IntPtr.Zero)
                N.CloseHandle(f);
        }

        void Join(int tid)
        {
            if (threads.ContainsKey(tid))
                return;
            var h = N.OpenThread(0x5A, false, tid);
            if (h == IntPtr.Zero)
                return; // suspend, get and set context, query
            threads[tid] = h;
            if (slots.Any(s => s != null))
                Arm(tid, h);
        }

        /// <summary>Takes watchpoints out of a game whose debugger was ended in the middle: nobody answers them any more, and the next one that is touched would crash the game.</summary>
        internal static void Unwatch(Proc p)
        {
            var c = (byte*)NativeMemory.AlignedAlloc(CtxSize + 64, 64);
            try
            {
                foreach (System.Diagnostics.ProcessThread t in System.Diagnostics.Process.GetProcessById(p.Process.Id).Threads)
                {
                    var h = N.OpenThread(0x5A, false, t.Id);
                    if (h == IntPtr.Zero)
                        continue;
                    N.SuspendThread(h);
                    try
                    {
                        new Span<byte>(c, CtxSize).Clear();
                        if (p.Is64)
                        {
                            *(uint*)(c + 0x30) = 0x100010;
                            if (!N.GetThreadContext(h, c) || *(long*)(c + 0x70) == 0)
                                continue;
                            *(uint*)(c + 0x30) = 0x100010;
                            new Span<byte>(c + 0x48, 0x30).Clear();
                            N.SetThreadContext(h, c);
                        }
                        else
                        {
                            *(uint*)c = 0x10010;
                            if (!N.Wow64GetThreadContext(h, c) || *(uint*)(c + 0x18) == 0)
                                continue;
                            *(uint*)c = 0x10010;
                            new Span<byte>(c + 4, 0x18).Clear();
                            N.Wow64SetThreadContext(h, c);
                        }
                    }
                    finally { N.ResumeThread(h); N.CloseHandle(h); }
                }
            }
            finally { NativeMemory.AlignedFree(c); }
        }
        void Arm()
        {
            p.Journal.Watching(slots.Any(s => s != null));
            foreach (var (tid, h) in threads)
                Arm(tid, h);
        }
        void Arm(int tid, IntPtr h)
        {
            if (!Heard(tid, h))
                return;
            N.SuspendThread(h);
            try
            {
                var c = Ctx(h, 0x10);
                ulong dr7 = 0;
                for (int i = 0; i < 4; i++)
                {
                    var s = slots[i];
                    bool on = s != null && (s.OnlyThread == 0 || s.OnlyThread == tid);
                    long at = on ? s.At : 0;
                    if (p.Is64)
                        *(long*)(c + 0x48 + i * 8) = at;
                    else
                        *(uint*)(c + 4 + i * 4) = (uint)at;
                    if (!on)
                        continue;
                    int len = s.Size switch
                    {
                        1 => 0,
                        2 => 1,
                        8 => 2,
                        _ => 3
                    };
                    dr7 |= 1UL << (i * 2) | (ulong)((int)s.Kind | len << 2) << (16 + i * 4);
                }
                if (p.Is64)
                {
                    *(long*)(c + 0x68) = 0;
                    *(ulong*)(c + 0x70) = dr7;
                }
                else
                {
                    *(uint*)(c + 0x14) = 0;
                    *(uint*)(c + 0x18) = (uint)dr7;
                }
                Put(h, c);
            }
            finally { N.ResumeThread(h); }
        }

        readonly byte* ctx = (byte*)NativeMemory.AlignedAlloc(CtxSize + 64, 64);
        byte* Ctx(IntPtr h, uint what)
        {
            new Span<byte>(ctx, CtxSize).Clear();
            if (FromRecord(h))
                return ctx;
            if (p.Is64)
            {
                *(uint*)(ctx + 0x30) = 0x100000 | what;
                N.GetThreadContext(h, ctx);
                *(uint*)(ctx + 0x30) = 0x100000 | what;
            }
            else
            {
                *(uint*)ctx = 0x10000 | what;
                N.Wow64GetThreadContext(h, ctx);
                *(uint*)ctx = 0x10000 | what;
            }
            return ctx;
        }
        void Put(IntPtr h, byte* c)
        {
            if (ToRecord(h, c))
                return;
            if (p.Is64)
                N.SetThreadContext(h, c);
            else
                N.Wow64SetThreadContext(h, c);
        }

        Registers Read(byte* c)
        {
            var r = new Registers { Is64 = p.Is64 };
            if (p.Is64)
            {
                for (int i = 0; i < 16; i++)
                {
                    r.R[i] = *(long*)(c + 0x78 + i * 8);
                    r.Xmm[i] = *(float*)(c + 0x1A0 + i * 16);
                }
                r.Ip = *(long*)(c + 0xF8);
                r.Flags = *(uint*)(c + 0x44);
            }
            else
            {
                for (int i = 0; i < 8; i++)
                {
                    r.R[i] = *(uint*)(c + at32[i]);
                    r.Xmm[i] = *(float*)(c + 0xCC + 0xA0 + i * 16);
                }
                r.Ip = *(uint*)(c + 0xB8);
                r.Flags = *(uint*)(c + 0xC0);
            }
            int v = p.Is64 ? 0x1A0 : 0xCC + 0xA0;
            for (int i = 0; i < (p.Is64 ? 16 : 8); i++)
                for (int k = 0; k < 3; k++)
                    r.XmmRest[i * 3 + k] = *(float*)(c + v + i * 16 + 4 + k * 4);
            return r;
        }

        /// <summary>A breakpoint was reached: counts it, checks its condition, writes its line. True when the game should stop.</summary>
        bool Hit(Point s, Registers r, int tid)
        {
            s.Hits++;
            if (s.If != null || s.Line != null)
            {
                var at = new Expr.At { R = r, P = p, Names = Names, Hits = s.Hits, Thread = tid };
                try
                {
                    if (s.If != null && !s.If.Run(at).True)
                        return false;
                }
                catch (Exception e) when (e is BadAddress or AsmError) { return false; }
                if (s.Line != null && s.Hits > s.After)
                {
                    var said = s.Line(at);
                    if (Lines.Count < 20000)
                        Lines.Enqueue(said);
                    ForAi.Enqueue(said);
                    if (ForAi.Count > 5000)
                        ForAi.TryDequeue(out _);
                }
            }
            if (!s.Touches.TryGetValue(r.Ip, out var t))
                t = new Touch { Ip = r.Ip };
            t.Count++;
            t.Last = r;
            t.Thread = tid;
            if (s.Kind == Watch.Write && (t.Up ??= Steer.Through(p, r, s.At)) is >= 0 and var up && t.From.Count < 8 && p.TryRead(r.Sp + up, p.PtrSize, out var by))
                t.From.TryAdd(p.Is64 ? BitConverter.ToInt64(by) : BitConverter.ToUInt32(by), true);
            s.Touches[r.Ip] = t; /* only now: others read it at once */
            return s.Pause && s.Hits > s.After;
        }
        public void SetCondition(Point s, string text) => s.If = string.IsNullOrWhiteSpace(text) ? null : Expr.Parse(text, p.Is64);
        public void SetLog(Point s, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                s.LogText = null;
                s.Line = null;
            }
            else
            {
                s.Line = Expr.Line(text, p.Is64);
                s.LogText = text;
            }
        }

        // ---- breakpoints that are a byte in the code ----

        int over; long overAt; bool overStep; readonly List<IntPtr> still = new();
        bool Break(int tid, long at)
        {
            Point s;
            lock (soft)
                soft.TryGetValue(at, out s);
            if (s == null && Trapped(tid, at))
                return true;
            lock (soft)
                if (s == null && !gone.Contains(at))
                    return false;
            if (!threads.TryGetValue(tid, out var h))
            {
                Join(tid);
                if (!threads.TryGetValue(tid, out h))
                    return true;
            }
            uint what = p.Is64 ? 0x1Fu : 0x3Fu;
            var c = Ctx(h, what);
            if (p.Is64)
                *(long*)(c + 0xF8) = at;
            else
                *(uint*)(c + 0xB8) = (uint)at;
            Put(h, c);
            if (s == null)
                return true; // removed while this one was on its way: the real instruction runs now
            var r = Read(c);
            bool pause;
            if (s.Temporary)
            {
                pause = (s.OnlyThread == 0 || s.OnlyThread == tid) && r.Sp >= s.MinSp;
                if (pause)
                {
                    Free(s);
                    if (trace != null)
                    {
                        stepping = tid;
                        bool more = Record2(tid, r);
                        c = Ctx(h, what);
                        if (more)
                        {
                            Leave(tid, h, c, 0x100);
                            return true;
                        }
                    }
                }
            }
            else
                pause = Hit(s, r, tid);
            uint add = 0;
            if (pause && !stop)
            {
                Finish2();
                add = Pause(tid, r);
                c = Ctx(h, what);
            }
            else if (trace != null && stepping == tid)
                add = 0x100;
            Leave(tid, h, c, add);
            return true;
        }
        void Finish2()
        {
            if (trace != null)
                Finish("A breakpoint was reached.");
        }
        bool Record2(int tid, Registers r)
        {
            Note(trace, r);
            return true;
        } // back from a call that ran in full
        /// <summary>Lets a thread go on from a line whose first byte is a breakpoint: the real byte for one step, with every other thread held.</summary>
        void Leave(int tid, IntPtr h, byte* c, uint add)
        {
            long ip = p.Is64 ? *(long*)(c + 0xF8) : *(uint*)(c + 0xB8);
            bool on;
            lock (soft)
                on = soft.ContainsKey(ip);
            uint* fl = (uint*)(c + (p.Is64 ? 0x44 : 0xC0));
            *fl = *fl & ~0x100u | add | 0x10000;
            if (on)
            {
                p.Unmask(ip, true);
                over = tid;
                overAt = ip;
                overStep = add != 0;
                *fl |= 0x100;
                foreach (var (id, t) in threads)
                    if (id != tid && N.SuspendThread(t) != uint.MaxValue)
                        still.Add(t);
            }
            if (p.Is64)
                *(long*)(c + 0x68) = 0;
            else
                *(uint*)(c + 0x14) = 0;
            Put(h, c);
        }
        void Landed()
        {
            lock (soft)
                if (soft.ContainsKey(overAt))
                    p.Mask(overAt);
            over = 0;
            foreach (var t in still)
                N.ResumeThread(t);
            still.Clear();
        }

        bool Trap(int tid)
        {
            if (!threads.TryGetValue(tid, out var h))
            {
                Join(tid);
                if (!threads.TryGetValue(tid, out h))
                    return true;
            }
            uint what = p.Is64 ? 0x1Fu : 0x3Fu;
            var c = Ctx(h, what);
            var r = Read(c);
            uint dr6 = p.Is64 ? *(uint*)(c + 0x68) : *(uint*)(c + 0x14);
            bool step = (dr6 & 0x4000) != 0, mine = step && stepping == tid, pause = false, code = false;
            uint add = 0;
            if (step && over == tid)
            {
                Landed();
                mine = true;
                if (!overStep)
                {
                    step = false;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                if ((dr6 & 1u << i) == 0)
                    continue;
                mine = true;
                var s = slots[i];
                if (s == null)
                    continue; // removed while this one was on its way
                if (s.Kind == Watch.Run)
                    code = true;
                if (s.Temporary)
                {
                    if (r.Sp < s.MinSp)
                        continue;
                    Free(s);
                    c = Ctx(h, what);
                    if (trace != null)
                    {
                        stepping = tid;
                        Record2(tid, r);
                        add = 0x100;
                        step = false;
                    }
                    else
                        pause = true;
                    continue;
                }
                pause |= Hit(s, r, tid);
            }
            if (step && stepping == tid)
            {
                if (trace != null && !pause)
                {
                    int slotsBefore = trace.Steps.Count;
                    if (Record(tid, r))
                    {
                        c = Ctx(h, what);
                        add = trace.Steps.Count > slotsBefore ? 0x100u : 0;
                    }
                    else
                    {
                        stepping = 0;
                        pause = true;
                        c = Ctx(h, what);
                    }
                }
                else
                {
                    stepping = 0;
                    pause = true;
                }
            }
            if (!mine)
                return dr6 == 0; // a trap of the game's own goes to the game
            if (pause && !stop)
            {
                Finish2();
                add = Pause(tid, r);
                c = Ctx(h, what);
                Leave(tid, h, c, add);
                return true;
            }
            uint* fl = (uint*)(c + (p.Is64 ? 0x44 : 0xC0));
            *fl = *fl & ~0x100u | add;
            if (code || pause)
                *fl |= 0x10000; // resume flag: don't stop again on the same instruction
            if (p.Is64)
                *(long*)(c + 0x68) = 0;
            else
                *(uint*)(c + 0x14) = 0;
            Put(h, c);
            return true;
        }

        uint Pause(int tid, Registers r)
        {
            PausedThread = tid;
            resume = 0;
            go.Reset();
            PausedAt = r; /* last: whoever sees it may answer at once */
            Changed?.Invoke();
            var others = Hush(tid);
            while (!go.WaitOne(50) && !stop)
                Beat();
            foreach (var h in others)
                N.ResumeThread(h);
            lock (work)
            {
                PausedAt = null;
                if (pending != null)
                {
                    try
                    {
                        Place(pending);
                    }
                    catch (InvalidOperationException e) { Log.Write(e.Message); }
                    pending = null;
                }
            }
            Changed?.Invoke();
            return stop ? 0 : resume;
        }

        public void Dispose()
        {
            stop = true;
            go.Set();
            if (Thread.CurrentThread != loop)
                loop.Join(5000);
        }
    }
}
