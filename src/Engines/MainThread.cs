using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    /// <summary>
    /// Runs game functions on the game's main thread (where Unity lets game code touch the scene), between two frames.
    /// The engine calls a static method every frame (Canvas.SendWillRenderCanvases in any game with UI); its pointer in
    /// the method's MethodInfo is swapped for a stub that runs the queued call first. Swapping a pointer instead of
    /// patching code means no instructions to move, and putting the pointer back undoes it completely.
    /// </summary>
    public class MainThread
    {
        readonly Proc p;
        readonly long data;
        readonly Hook hook;
        /// <summary>Takes a detour runner out again (one whose method turned out not to run every frame).</summary>
        public void Remove()
        {
            hook?.Undo();
        }
        readonly object gate = new object();
        // data: +0 fn, +8 args[4], +28 result, +30 calls done, +38 original code, +40 frames seen, +48 float result, +50 5th arg
        public MainThread(Proc p, Il2Cpp il, string assembly = "UnityEngine.UIModule", string cls = "UnityEngine.Canvas", string method = "SendWillRenderCanvases")
        {
            this.p = p;
            var k = il.Class(cls, assembly);
            var mi = k == 0 ? 0 : il.Call("il2cpp_class_get_method_from_name", k, il.Text(method), 0);
            if (mi == 0)
                throw new MissingMethodException(cls, method);
            var orig = p.ReadPtr(mi);
            var mem = p.Alloc(0x1000);
            data = mem + 0x800;
            p.Write(data, new byte[0x50]);
            p.Write(data + 0x38, orig);
            long code = mem;
            var a = Stub(data);
            a.Raw(0x48, 0xB8).Q(data + 0x38).Raw(0xFF, 0x20);                          // jmp [original]
            p.Write(code, a.Bytes(code));
            bool virt = p.ReadPtr(mi + 8) == orig;
            p.Journal.Did(mi, BitConverter.GetBytes(orig), BitConverter.GetBytes(code), true);
            p.Write(mi, code);
            if (virt)
            {
                p.Journal.Did(mi + 8, BitConverter.GetBytes(orig), BitConverter.GetBytes(code), true);
                p.Write(mi + 8, code);
            }
            p.OnRelease(() => { p.Write(mi, orig); p.Journal.Undid(mi); if (virt) { p.Write(mi + 8, orig); p.Journal.Undid(mi + 8); } Thread.Sleep(100); }); // let a frame inside the stub finish before its memory goes
        }

        /// <summary>The stub's code up to where the frame's own call continues: count the frame, run a queued call if any.</summary>
        static Asm Stub(long data)
        {
            var a = new Asm();
            a.Raw(0x48, 0xB8).Q(data + 0x40).Raw(0xF0, 0x48, 0xFF, 0x00);              // lock inc qword [frames]
            a.Raw(0x48, 0xB8).Q(data).Raw(0x48, 0x83, 0x38, 0x00);                     // cmp qword [fn],0
            var body = new Asm()
                .Raw(0x51, 0x52, 0x41, 0x50, 0x41, 0x51)                                // push rcx,rdx,r8,r9 (the frame call's own arguments)
                .Raw(0x48, 0x83, 0xEC, 0x78)                                            // sub rsp,78h: shadow space, a 5th argument, xmm0-3, aligned
                .Raw(0xF3, 0x0F, 0x7F, 0x44, 0x24, 0x30, 0xF3, 0x0F, 0x7F, 0x4C, 0x24, 0x40, 0xF3, 0x0F, 0x7F, 0x54, 0x24, 0x50, 0xF3, 0x0F, 0x7F, 0x5C, 0x24, 0x60)
                .Raw(0x48, 0xB8).Q(data)
                .Raw(0x4C, 0x8B, 0x50, 0x50, 0x4C, 0x89, 0x54, 0x24, 0x20)              // [rsp+20h] = 5th argument (data+50h)
                .Raw(0x48, 0x8B, 0x48, 0x08, 0x48, 0x8B, 0x50, 0x10, 0x4C, 0x8B, 0x40, 0x18, 0x4C, 0x8B, 0x48, 0x20) // rcx,rdx,r8,r9 = args
                .Raw(0x66, 0x48, 0x0F, 0x6E, 0xC1, 0x66, 0x48, 0x0F, 0x6E, 0xCA, 0x66, 0x49, 0x0F, 0x6E, 0xD0, 0x66, 0x49, 0x0F, 0x6E, 0xD9) // and xmm0-3 too, for float arguments
                .Raw(0x4C, 0x8B, 0x10, 0x48, 0xC7, 0x00, 0, 0, 0, 0, 0x41, 0xFF, 0xD2)  // take fn, clear it, call it: what it does may come through here again
                .Raw(0x48, 0xB9).Q(data)
                .Raw(0x48, 0x89, 0x41, 0x28)                                            // result = rax
                .Raw(0x66, 0x0F, 0xD6, 0x41, 0x48)                                      // float result = xmm0
                .Raw(0xF0, 0x48, 0xFF, 0x41, 0x30)                                      // lock inc [done]
                .Raw(0xF3, 0x0F, 0x6F, 0x44, 0x24, 0x30, 0xF3, 0x0F, 0x6F, 0x4C, 0x24, 0x40, 0xF3, 0x0F, 0x6F, 0x54, 0x24, 0x50, 0xF3, 0x0F, 0x6F, 0x5C, 0x24, 0x60)
                .Raw(0x48, 0x83, 0xC4, 0x78, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59);
            var bodyBytes = body.Bytes(0);
            a.Raw(0x0F, 0x84).D(bodyBytes.Length);                                     // je past the call
            a.Raw(bodyBytes);
            return a;
        }

        /// <summary>
        /// For runtimes without a method pointer to swap (Mono's JIT): a detour at the start of the per-frame method's
        /// native code. The whole instructions it covers are moved into the stub; anything it can't move safely refuses.
        /// </summary>
        public MainThread(Proc p, long code, Convention convention = Convention.Stack)
        {
            this.p = p;
            this.convention = convention;
            var head = p.Read(code, 32);
            int len = 0, need = p.Is64 ? 12 : 5;
            while (len < need)
            {
                int n = InsnLen(head, len, p.Is64);
                if (len == 0 && Hook.Leads(p, code, head) != 0)
                {
                    len = head[0] == 0xE9 ? 5 : 6;
                    break;
                }
                if (n <= 0 && len >= 5)
                    break;                                          // room for a near jump only: its stub goes within 2 GB
                if (n <= 0)
                    throw new NotSupportedException($"can't move the instruction at {code + len:X} ({head[len]:X2})");
                len += n;
            }
            hook = p.Is64 ? new Hook(p, code, len, d => { p.Write(d, new byte[0x60]); return Stub(d); }, far: len >= 12)
                          : new Hook(p, code, len, d => { p.Write(d, new byte[0x60]); return Stub32(d); });
            data = hook.Data;
            hook.Apply();
            p.OnRelease(() => Thread.Sleep(100)); // after the hook is undone, let a frame inside the stub finish
        }

        /// <summary>How a 32-bit function takes its arguments (64-bit Windows has one way for all).</summary>
        public enum Convention
        {
            /// <summary>All on the stack: C functions, Mono's compiled methods, stdcall.</summary>
            Stack,
            /// <summary>The object in ecx, the rest on the stack: C++ methods.</summary>
            This,
            /// <summary>The first two in ecx and edx, the rest pushed left to right: Microsoft's .NET.</summary>
            Clr,
        }
        readonly Convention convention;

        /// <summary>x86: count the frame, run the queued call (the code Thunk32 wrote) if any. Same data layout as x64, in the low halves.</summary>
        static Asm Stub32(long data)
        {
            int A(long x) => unchecked((int)x);
            var body = new Asm().Raw(0x60, 0x9C)                                        // pushad; pushfd
                .Raw(0x83, 0xEC, 0x40, 0x0F, 0x11, 0x04, 0x24, 0x0F, 0x11, 0x4C, 0x24, 0x10, 0x0F, 0x11, 0x54, 0x24, 0x20, 0x0F, 0x11, 0x5C, 0x24, 0x30) // keep xmm0-3 (float arguments)
                .Raw(0xA1).D(A(data)).Raw(0xC7, 0x05).D(A(data)).D(0).Raw(0xFF, 0xD0)   // take fn, clear it, call it
                .Raw(0xF0, 0xFF, 0x05).D(A(data + 0x30))                                // lock inc [done]
                .Raw(0x0F, 0x10, 0x04, 0x24, 0x0F, 0x10, 0x4C, 0x24, 0x10, 0x0F, 0x10, 0x54, 0x24, 0x20, 0x0F, 0x10, 0x5C, 0x24, 0x30, 0x83, 0xC4, 0x40)
                .Raw(0x9D, 0x61).Bytes(0);                                              // popfd; popad
            return new Asm().Raw(0xFF, 0x05).D(A(data + 0x40))                          // inc dword [frames]
                .Raw(0x83, 0x3D).D(A(data)).Raw(0x00)                                   // cmp dword [fn],0
                .Raw(0x0F, 0x84).D(body.Length).Raw(body);                              // je past the call
        }

        /// <summary>x86: one call with its arguments, written before each run. The stack pointer is restored after it, whoever pops.</summary>
        static Asm Thunk32(long data, long fn, long[] args, Convention how, bool isFloat)
        {
            int A(long x) => unchecked((int)x);
            int regs = how == Convention.Clr ? Math.Min(2, args.Length) : how == Convention.This ? Math.Min(1, args.Length) : 0;
            var push = args.Skip(regs);
            if (how != Convention.Clr)
                push = push.Reverse();
            var a = new Asm().Raw(0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0);                  // push ebp; mov ebp,esp; and esp,-16
            int pad = -4 * (args.Length - regs) & 15;
            if (pad != 0)
                a.Raw(0x83, 0xEC, (byte)pad); // aligned at the call, as compilers expect
            foreach (var v in push)
                a.Raw(0x68).D(A(v));
            if (regs > 0)
                a.Raw(0xB9).D(A(args[0]));                                    // ecx
            if (regs > 1)
                a.Raw(0xBA).D(A(args[1]));                                    // edx
            a.Raw(0xB8).D(A(fn)).Raw(0xFF, 0xD0, 0xA3).D(A(data + 0x28));               // call fn; result = eax
            if (isFloat)
                a.Raw(0xD9, 0x1D).D(A(data + 0x48));                           // float result = st0
            return a.Raw(0x8B, 0xE5, 0x5D, 0xC3);                                       // mov esp,ebp; pop ebp; ret
        }

        /// <summary>Length of an instruction that works the same anywhere, or 0 when it can't be moved: jumps, calls, and what is reached by distance.</summary>
        public static int InsnLen(byte[] b, int at, bool is64 = true)
        {
            var i = Iced.Intel.Decoder.Create(is64 ? 64 : 32, new Iced.Intel.ByteArrayCodeReader(b, at, b.Length - at)).Decode();
            return i.IsInvalid || i.FlowControl != Iced.Intel.FlowControl.Next || i.IsIPRelativeMemoryOperand ? 0 : i.Length;
        }

        /// <summary>Wakes the thread when it sleeps until something happens. Called again and again while a call waits.</summary>
        public Action Nudge;
        /// <summary>Frames the stub has seen (to know it's live).</summary>
        public long Frames => p.ReadPtr(data + 0x40);

        /// <summary>Like Run, for a function that returns a float.</summary>
        public float RunFloat(long fn, params long[] args)
        {
            Run(fn, 3000, args, true);
            return BitConverter.ToSingle(p.Read(data + 0x48, 4), 0);
        }

        /// <summary>Like Run, for a function that returns a double (64-bit games).</summary>
        public double RunDouble(long fn, params long[] args)
        {
            Run(fn, 3000, args, true);
            return BitConverter.ToDouble(p.Read(data + 0x48, 8), 0);
        }

        long several; const int Most = 8;
        /// <summary>Several calls between the same two frames, one after the other, with up to four arguments each.</summary>
        public long[] RunAll(IReadOnlyList<(long fn, long[] args)> calls, int timeoutMs = 3000)
        {
            if (calls.Count == 1)
                return new[] { Run(calls[0].fn, timeoutMs, calls[0].args) };
            if (calls.Count > Most || calls.Any(c => c.args.Length > 4))
                throw new NotSupportedException("too many calls at once");
            lock (gate)
            {
                if (several == 0)
                    several = p.Alloc(0x2000);
                long at = several, results = several + 0x1800;
                var a = new Asm();
                if (p.Is64)
                {
                    a.Raw(0x48, 0x83, 0xEC, 0x28);
                    for (int i = 0; i < calls.Count; i++)
                    { // rcx, rdx, r8, r9; call; keep rax
                        var x = calls[i].args;
                        long X(int k) => k < x.Length ? x[k] : 0;
                        a.Raw(0x48, 0xB9).Q(X(0)).Raw(0x48, 0xBA).Q(X(1)).Raw(0x49, 0xB8).Q(X(2)).Raw(0x49, 0xB9).Q(X(3)).Raw(0x48, 0xB8).Q(calls[i].fn).Raw(0xFF, 0xD0).Raw(0x48, 0xB9).Q(results + 8 * i).Raw(0x48, 0x89, 0x01);
                    }
                    a.Raw(0x48, 0x83, 0xC4, 0x28, 0xC3);
                    p.Write(at, a.Bytes(at));
                }
                else
                {
                    for (int i = 0; i < calls.Count; i++)
                    {
                        long one = several + 0x200 + i * 0x200;
                        p.Write(one, Thunk32(results + 8 * i - 0x28, calls[i].fn, calls[i].args, convention, false).Bytes(one));
                        a.Raw(0xB8).D(unchecked((int)one)).Raw(0xFF, 0xD0);
                    }
                    a.Raw(0xC3);
                    p.Write(at, a.Bytes(at));
                }
                Run(at, timeoutMs);
                return Enumerable.Range(0, calls.Count).Select(i => p.ReadPtr(results + 8 * i)).ToArray();
            }
        }

        /// <summary>Calls fn(args) on the main thread at the next frame and returns RAX; throws if no frame comes within the timeout.</summary>
        public long Run(long fn, int timeoutMs = 3000, params long[] args) => Run(fn, timeoutMs, args, false);

        long Run(long fn, int timeoutMs, long[] args, bool isFloat)
        {
            if (args.Length > (p.Is64 ? 5 : 12))
                throw new NotSupportedException("too many arguments");
            lock (gate)
            {
                var done = p.ReadPtr(data + 0x30);
                if (p.Is64)
                {
                    for (int i = 0; i < 4; i++)
                        p.Write(data + 8 + i * 8, i < args.Length ? args[i] : 0L);
                    p.Write(data + 0x50, args.Length > 4 ? args[4] : 0L);
                }
                else
                {
                    long thunk = data + 0x100;
                    p.Write(thunk, Thunk32(data, fn, args, convention, isFloat).Bytes(thunk));
                    fn = thunk;
                }
                p.Write(data, fn); // last: the stub takes the call once fn is set
                var until = Environment.TickCount + timeoutMs;
                while (p.ReadPtr(data + 0x30) == done)
                {
                    if (Environment.TickCount > until)
                    {
                        p.Write(data, 0L);
                        if (p.ReadPtr(data + 0x30) == done)
                            throw new TimeoutException("the game isn't drawing frames (minimized or loading?)");
                        break;
                    }
                    Nudge?.Invoke();
                    Thread.Sleep(5);
                }
                return p.ReadPtr(data + 0x28);
            }
        }
    }
}
