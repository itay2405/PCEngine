using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PCEngine
{
    /// <summary>
    /// Calls a function of a game that says nothing about itself: how it takes its values is read out of its code. It runs on the thread
    /// that owns the game's window, between two of its messages, because most games only stand being touched from there.
    /// </summary>
    public static class NativeCall
    {
        [DllImport("user32")] static extern bool EnumWindows(EnumProc f, IntPtr x);
        delegate bool EnumProc(IntPtr h, IntPtr x);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

        /// <summary>What a function takes and answers, as its first line of pseudocode says it.</summary>
        public sealed class Shape
        {
            public string Head = "", Gives = "int"; public List<(string type, int place)> Takes; /* null: nobody knows */
        }
        public static Shape Of(Pseudo p)
        {
            var s = new Shape();
            var head = p?.Lines.FirstOrDefault()?.ToString().Trim();
            int open = head?.IndexOf('(') ?? -1, shut = head?.LastIndexOf(')') ?? -1;
            if (open < 0 || shut < open)
                return s;
            s.Head = head;
            s.Gives = head[..head.IndexOf(' ')];
            var l = head[(open + 1)..shut].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(x => x.LastIndexOf(' ') is > 0 and var c ? x[..c] : x).ToList();
            var places = p.Takes.Select(t => t.place).ToList();
            s.Takes = l.Select((t, i) => (t, places.Count == l.Count ? places[i] : i)).ToList();
            return s;
        }

        sealed class Way
        {
            public MainThread Main; public IntPtr Window; public int Thread; public bool Again; // worth another look next time
        }
        static readonly ConditionalWeakTable<Proc, Way> ways = new();
        /// <summary>The thread that owns the game's window, and a way onto it. Proven: something tiny has to arrive there first.</summary>
        static Way Find(Proc p)
        {
            var all = new List<(IntPtr h, int thread, bool shown)>();
            EnumWindows((h, _) =>
            {
                int thread = N.GetWindowThreadProcessId(h, out var pid);
                var name = new StringBuilder(100);
                GetClassName(h, name, 100);
                if (pid == p.Process.Id && name.ToString() is var n && n is not ("IME" or "MSCTFIME UI" or "ConsoleWindowClass"))
                    all.Add((h, thread, IsWindowVisible(h)));
                return true;
            }, IntPtr.Zero);
            var user = p.Modules().FirstOrDefault(m => m.Name.Equals("user32.dll", StringComparison.OrdinalIgnoreCase));
            var threads = all.OrderByDescending(x => x.shown).GroupBy(x => x.thread).Select(g => g.First()).Take(8).ToList();
            if (user == null || threads.Count == 0)
                return new Way();
            long mem = p.Alloc(0x100), code = mem + 0x40;
            p.Write(mem + 0x20, (byte)0xC3); // what is called: only "ret"
            foreach (var f in new[] { "PeekMessageW", "PeekMessageA", "GetMessageW", "GetMessageA" })
            {
                if (p.Export(user, f) is not (not 0 and var at))
                    continue;
                MainThread t;
                try
                {
                    t = new MainThread(p, at);
                }
                catch (NotSupportedException) { continue; }
                foreach (var (h, thread, _) in threads)
                {
                    var w = new Way { Main = t, Window = h, Thread = thread };
                    t.Nudge = () => PostMessage(h, 0, IntPtr.Zero, IntPtr.Zero);
                    p.Write(mem, new byte[0x20]);
                    p.Write(code, (p.Is64 ? Thunk64(mem + 0x20, Array.Empty<long>(), mem, thread) : Thunk32(mem + 0x20, Array.Empty<long>(), new Shape(), mem, thread)).Bytes(code));
                    for (int i = 0; i < 40 && p.I32(mem + 0x10) == 0; i++)
                        try
                        {
                            t.Run(code, 100);
                        }
                        catch (TimeoutException) { break; } // nobody comes by here
                    if (p.I32(mem + 0x10) != 0)
                        return w;
                }
                t.Remove();
            }
            // its memory stays: a thread may still be on its way through it
            if (threads.Any(x => x.shown))
                throw new TimeoutException("The game's window doesn't answer right now, so nothing was called. Is it loading?");
            return new Way { Again = true };
        }

        /// <summary>The bits a typed value has as a parameter of this type.</summary>
        static long Bits(Proc p, string type, string text, Func<string, long?> place)
        {
            var c = CultureInfo.InvariantCulture;
            text = text.Trim();
            if (text.Length > 1 && text[0] == '"' && text[^1] == '"')
            {
                var b = Encoding.UTF8.GetBytes(text[1..^1] + "\0");
                long at = p.AllocKept(b.Length); // the game may keep the text
                p.Write(at, b);
                return at;
            }
            bool real = double.TryParse(text, NumberStyles.Float, c, out var d);
            if (type == "double")
                return real ? BitConverter.DoubleToInt64Bits(d) : throw new ArgumentException($"{text} isn't a number.");
            if (type == "float" || real && text.Contains('.'))
                return real ? BitConverter.SingleToUInt32Bits((float)d) : throw new ArgumentException($"{text} isn't a number.");
            if (Values.Yes(text) is { } yes && !char.IsDigit(text[0]))
                return yes ? 1 : 0;
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(text.AsSpan(2), NumberStyles.HexNumber, c, out var h))
                return (long)h;
            if (long.TryParse(text, NumberStyles.Integer, c, out var n))
                return n;
            return place?.Invoke(text) ?? throw new ArgumentException($"{text} is neither a number nor a place.");
        }

        /// <summary>Calls it and says what it answered. Waits for the game, so never on the window's thread.</summary>
        public static string Run(Proc p, long at, Shape s, string[] given, Func<string, long?> place = null)
        {
            if (s.Takes != null && s.Takes.Count != given.Length)
                throw new ArgumentException($"It takes {s.Takes.Count}: {s.Head}");
            if (p.Frozen)
                throw new InvalidOperationException("The game is paused, so nothing in it can run. Let it go on first.");
            if (!p.Is64 && s.Takes?.Any(t => t.type == "double") == true)
                throw new NotSupportedException("Functions that take doubles can't be called in 32-bit games.");
            var v = given.Select((x, i) => Bits(p, s.Takes?[i].type ?? "", x, place)).ToArray();
            var w = To(p);
            long mem = p.Alloc(0x400 + v.Length * 32), res = mem, code = mem + 0x40;
            bool ran = false;
            try
            {
                p.Write(res, new byte[0x20]);
                p.Write(code, (p.Is64 ? Thunk64(at, v, res, w.Main == null ? 0 : w.Thread) : Thunk32(at, v, s, res, w.Main == null ? 0 : w.Thread)).Bytes(code));
                if (w.Main == null)
                    p.Start(code, 5000);
                else
                    Wait(p, w, code, res);
                ran = p.I32(res + 0x10) != 0;
                if (!ran)
                    throw new TimeoutException("The function didn't come back in time.");
                var b = p.Read(res, 16);
                long a = p.Is64 ? BitConverter.ToInt64(b) : BitConverter.ToInt32(b);
                var c = CultureInfo.InvariantCulture;
                return s.Gives switch
                {
                    "void" => "It ran.",
                    "float" => (p.Is64 ? BitConverter.ToSingle(b, 8) : (float)BitConverter.ToDouble(b, 8)).ToString("0.#####", c),
                    "double" => BitConverter.ToDouble(b, 8).ToString("0.#########", c),
                    "bool" => (byte)a != 0 ? "yes" : "no",
                    "byte" => ((byte)a).ToString(c),
                    "int" or "uint" => ((int)a).ToString(c) + ((uint)a > 0xFFFF && (byte)a <= 1 ? $" (or {((byte)a == 1 ? "yes" : "no")}, if it only answers that)" : ""), // C++ leaves the rest of the register as it was
                    "ptr" => (p.Is64 ? a : (uint)a).ToString("X"),
                    _ => $"{a} ({(p.Is64 ? a : (uint)a):X})"
                } + (w.Main == null ? "  (on a thread of its own: the game has no window)" : "");
            }
            finally
            {
                if (ran)
                    p.Free(mem);
            }
        }
        static Way To(Proc p)
        {
            lock (ways)
            {
                if (!ways.TryGetValue(p, out var w))
                {
                    w = Find(p);
                    if (!w.Again)
                        ways.Add(p, w);
                }
                return w;
            }
        }
        /// <summary>Has the window's thread run the code, and waits until it is through with it.</summary>
        static void Wait(Proc p, Way w, long code, long res)
        {
            for (int begin = Environment.TickCount; p.I32(res + 0x10) == 0;) // another thread may have come by first: it only looks, and leaves
            {
                bool began = p.I32(res + 0x14) != 0;
                if (Environment.TickCount - begin > (began ? 30000 : 3000))
                    throw new TimeoutException(began ? "The function didn't come back in time." : "The game's window didn't answer, so it wasn't called.");
                if (began) // a long one, such as loading a level: it must not be asked twice
                {
                    Thread.Sleep(10);
                    continue;
                }
                try
                {
                    w.Main.Run(code, 1000);
                }
                catch (TimeoutException) { }
            }
        }
        /// <summary>Calls a function that is known on the thread of the game's window. False when there is no window to go through; then nothing was called.</summary>
        public static bool OnWindow(Proc p, long fn, params long[] v)
        {
            if (To(p) is not { Main: not null } w)
                return false;
            long mem = p.Alloc(0x400), code = mem + 0x40;
            p.Write(mem, new byte[0x20]);
            p.Write(code, (p.Is64 ? Thunk64(fn, v, mem, w.Thread) : Thunk32(fn, v, new Shape { Gives = "int" }, mem, w.Thread)).Bytes(code));
            Wait(p, w, code, mem);
            p.Free(mem);
            return true;
        }
        static Asm Thunk64(long fn, long[] v, long res, int thread)
        {
            var a = new Asm();
            if (thread != 0)
                a.Raw(0x65, 0x48, 0x8B, 0x04, 0x25, 0x48, 0, 0, 0, 0x3D).D(thread).Raw(0x74, 0x01, 0xC3);   // mov rax,gs:[48h]; cmp eax,thread; je +1; ret
            a.Raw(0x48, 0xB8).Q(res).Raw(0xC7, 0x40, 0x14, 1, 0, 0, 0);                                   // begun
            int room = 0x28 + (Math.Max(0, v.Length - 4) + 1) / 2 * 16;
            a.Raw(0x48, 0x81, 0xEC).D(room);                                                              // sub rsp
            for (int i = 4; i < v.Length; i++)
                a.Raw(0x48, 0xB8).Q(v[i]).Raw(0x48, 0x89, 0x84, 0x24).D(i * 8);                           // mov [rsp+..],value
            byte[][] mov = { new byte[] { 0x48, 0xB9 }, new byte[] { 0x48, 0xBA }, new byte[] { 0x49, 0xB8 }, new byte[] { 0x49, 0xB9 } };
            byte[][] real = { new byte[] { 0x66, 0x48, 0x0F, 0x6E, 0xC1 }, new byte[] { 0x66, 0x48, 0x0F, 0x6E, 0xCA }, new byte[] { 0x66, 0x49, 0x0F, 0x6E, 0xD0 }, new byte[] { 0x66, 0x49, 0x0F, 0x6E, 0xD9 } };
            for (int i = 0; i < Math.Min(4, v.Length); i++)
                a.Raw(mov[i]).Q(v[i]).Raw(real[i]);                                                       // both kinds of registers: it takes the one it wants
            a.Raw(0x48, 0xB8).Q(fn).Raw(0xFF, 0xD0);                                                      // call
            a.Raw(0x48, 0xB9).Q(res).Raw(0x48, 0x89, 0x01, 0x66, 0x0F, 0xD6, 0x41, 0x08, 0xC7, 0x41, 0x10, 1, 0, 0, 0); // rax, xmm0, done
            return a.Raw(0x48, 0x81, 0xC4).D(room).Raw(0xC3);
        }
        static Asm Thunk32(long fn, long[] v, Shape s, long res, int thread)
        {
            int A(long x) => unchecked((int)x);
            var a = new Asm();
            if (thread != 0)
                a.Raw(0x64, 0xA1, 0x24, 0, 0, 0, 0x3D).D(thread).Raw(0x74, 0x01, 0xC3);                     // mov eax,fs:[24h]; ...
            a.Raw(0xC7, 0x05).D(A(res + 0x14)).D(1);                                                      // begun
            var at = v.Select((x, i) => (x, place: s.Takes?[i].place ?? i + 2)).ToList();                   // 0 ecx, 1 edx, from 2 on the stack
            var stack = at.Where(t => t.place >= 2).ToDictionary(t => t.place - 2, t => t.x);
            int n = stack.Count == 0 ? 0 : stack.Keys.Max() + 1;
            a.Raw(0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0);                                                     // push ebp; mov ebp,esp; and esp,-16
            if ((-4 * n & 15) is var pad and not 0)
                a.Raw(0x83, 0xEC, (byte)pad);
            for (int i = n - 1; i >= 0; i--)
                a.Raw(0x68).D(A(stack.GetValueOrDefault(i)));
            foreach (var (x, place) in at.Where(t => t.place < 2))
                a.Raw(place == 0 ? (byte)0xB9 : (byte)0xBA).D(A(x));
            a.Raw(0xB8).D(A(fn)).Raw(0xFF, 0xD0, 0xA3).D(A(res));
            if (s.Gives is "float" or "double")
                a.Raw(0xDD, 0x1D).D(A(res + 8));                                                           // fstp qword
            return a.Raw(0xC7, 0x05).D(A(res + 0x10)).D(1).Raw(0x8B, 0xE5, 0x5D, 0xC3);
        }
    }
}
