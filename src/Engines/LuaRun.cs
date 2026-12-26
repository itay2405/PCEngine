using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCEngine
{
    /// <summary>
    /// Runs Lua inside the game. Lua can call a function of the program's every so many instructions (its "hook"), and may be told to at any moment from outside:
    /// that is a point where the right thread stands between two instructions of a script. There PCEngine calls two functions every Lua has among its globals, load and pcall,
    /// so it needs no other names from the game. LuaJIT's hook works differently, so there the program's own functions that scripts call every frame lead through PCEngine instead.
    /// </summary>
    public sealed class LuaRun
    {
        const int Load = 0x100, Args = 0x180, Empty = 0x1E0, Kit = 0x400, Asked = 0x2000, Room = 0x30000, Out = Asked + Room + 0x100, OutRoom = 0x20000;
        const string Around = """
            local c,it,fn,x=... local f,e=(loadstring or load)(c,"=console") if not f then error(e,0) end
            local function pack(...) return select("#",...),{...} end local n,r=pack(f(it,fn,x)) local o={} for i=1,n do o[i]=tostring(r[i]) end return table.concat(o,"\t")
            """;
        readonly LuaMemory m; readonly Proc p; readonly LuaShape s; readonly long data; readonly object gate = new(); readonly List<long> states = new(); readonly Of at; readonly long code;
        /// <summary>Where a running Lua keeps the things the hook needs, by version.</summary>
        sealed record Of(int Top, int Global, int Call, int Stack, int Deep, int Hook, int Mask, int Count, int EachCount, int Base = -1);
        static Of Layout(int version, bool x) => version switch { 51 => x ? new(16, 32, 40, 64, -1, 112, 100, 108, 104, 24) : new(8, 16, 20, 32, -1, 68, 56, 64, 60, 12), 52 => x ? new(16, 24, 32, 56, 68, 88, 72, 80, 76) : new(8, 12, 16, 28, 36, 52, 40, 48, 44), 53 => x ? new(16, 24, 32, 56, 196, 168, 200, 192, 188) : new(12, 16, 20, 32, 108, 88, 112, 104, 100), 54 => x ? new(16, 24, 32, 48, 176, 160, 192, 188, 184) : new(12, 16, 20, 28, 96, 88, 112, 108, 104), _ => x ? new(16, 24, 32, 48, 176, 160, 196, 192, 188) : new(8, 12, 16, 24, 92, 84, 112, 108, 104) };

        public LuaRun(LuaMemory m, IEnumerable<long> native)
        {
            this.m = m;
            p = m.P;
            s = m.Shape;
            data = p.Alloc(Out + OutRoom + 0x1000 + (s.Jit != 0 ? 0x20000 : 0));
            code = data + 0x600;
            if (s.Jit != 0)
            {
                Detours(native.Distinct().Take(4000).ToList());
                return;
            }
            at = Layout(s.Version, s.Is64);
            long Native(params string[] names)
            {
                var g = m.Read(m.Globals);
                foreach (var n in names)
                    if (m.Field(g, n) is { Kind: LuaKind.Function or LuaKind.Native } v && m.Read(v.To, v.Kind) is { Native: > 0 } f)
                        return f.Native;
                throw new NotSupportedException($"This game took {names[0]} away from its scripts, and PCEngine needs it to run Lua.");
            }
            Write(Native(s.Version == 51 ? "loadstring" : "load"), Native("pcall"));
            for (int again = 0; again < 6 && states.Count == 0; again++, Thread.Sleep(states.Count == 0 ? 20 : 0))
                foreach (var (hit, _) in m.Pointing(m.Globals))
                {   // the first thread: 5.1 keeps the globals in it, later ones keep both side by side
                    long l = 0;
                    if (s.Version == 51)
                    {
                        if (IsState(hit - (s.Is64 ? 120 : 72)))
                            l = hit - (s.Is64 ? 120 : 72);
                    }
                    else
                        foreach (int d in s.Version == 55 ? new[] { -8, 8 } : new[] { -s.Cell, s.Cell })
                            if (p.TryRead(hit + d, p.PtrSize, out var b) && IsState(Ptr(b)))
                                l = Ptr(b);
                    if (l == 0)
                        continue;
                    foreach (var (h2, _) in m.Pointing(p.ReadPtr(l + at.Global)))
                        if (IsState(h2 - at.Global) && !states.Contains(h2 - at.Global))
                            states.Add(h2 - at.Global);
                    if (states.Count > 0)
                        break;
                }
            if (states.Count == 0)
                throw new NotSupportedException("The game's running scripts weren't found.");
            p.OnRelease(() => { foreach (var l in states) Off(l); Thread.Sleep(50); });
        }
        long Ptr(byte[] b) => b.Length == 8 ? BitConverter.ToInt64(b) : BitConverter.ToUInt32(b);
        /// <summary>Lua moves its stack now and then, and for that instant a good state looks broken: so a second look.</summary>
        bool IsState(long l)
        {
            for (int i = 0; i < 20; i++)
            {
                if (Looks(l))
                    return true;
                if (l <= 0x10000 || !p.TryRead(l + s.Head, 1, out var k) || !s.IsHead(k[0], LuaKind.Thread))
                    return false;
                Thread.Yield();
            }
            return false;
        }
        bool Looks(long l) => l > 0x10000 && p.TryRead(l, 0x80, out var h) && s.IsHead(h[s.Head], LuaKind.Thread) && (s.Is64 ? BitConverter.ToInt64(h, at.Stack) : BitConverter.ToUInt32(h, at.Stack)) is var from && (s.Is64 ? BitConverter.ToInt64(h, at.Top) : BitConverter.ToUInt32(h, at.Top)) is var top && top >= from && top - from < 1 << 26 && from > 0x10000
            && (l & p.PtrSize - 1) == 0 && p.TryRead(s.Is64 ? BitConverter.ToInt64(h, at.Call) : BitConverter.ToUInt32(h, at.Call), 16, out var c) && (s.Is64 ? BitConverter.ToInt64(c, s.Version == 51 ? 8 : 0) : BitConverter.ToUInt32(c, s.Version == 51 ? 4 : 0)) is var func && func >= from && func <= top; // the function it runs lies on its own stack: nothing else in memory looks like that
        void Mask(long l, int v)
        {
            if (s.Version <= 52)
                p.Write(l + at.Mask, (byte)v);
            else
                p.Write(l + at.Mask, v);
        }
        void Off(long l)
        {
            try
            {
                for (int i = 0; i < 10 && !IsState(l); i++)
                    Thread.Sleep(5);
                if (IsState(l) && p.ReadPtr(l + at.Hook) == code)
                {
                    Mask(l, 0);
                    p.WritePtr(l + at.Hook, 0);
                }
            }
            catch (BadAddress) { }
        }

        // ---- the code in the game ----

        /// <summary>Assembler for both kinds of game: "xax" is rax or eax.</summary>
        void Put(long where, string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\bx(ax|bx|cx|dx|si|di|sp)\b", s.Is64 ? "r$1" : "e$1").Replace("ptr ", "");
            var labels = System.Text.RegularExpressions.Regex.Matches(text, @"(?m)^(\w+):").Select(x => x.Groups[1].Value).Distinct().ToList();
            new Script(p, new Symbols(p), "[ENABLE]\n" + string.Join("\n", labels.Select(l => $"label({l})")) + $"\n{where:X}:\n" + text + "\n[DISABLE]\n").Enable();
        }
        string Call(long f, params string[] args)
        {   // the first argument is always the Lua state, in xbx
            var o = new StringBuilder();
            if (s.Is64)
            {
                var regs = new[] { "rcx", "rdx", "r8", "r9" };
                for (int i = 0; i < args.Length; i++)
                    o.AppendLine(args[i].StartsWith("&") ? $"lea {regs[i]},[{args[i][1..]}]" : $"mov {regs[i]},{args[i]}");
                o.AppendLine($"mov rax,{f:X}\ncall rax");
            }
            else
            {
                foreach (var a in args.Reverse())
                    o.AppendLine(a.StartsWith("&") ? $"lea eax,[{a[1..]}]\npush eax" : $"push {a}");
                o.AppendLine($"mov eax,{f:X}\ncall eax\nadd esp,{args.Length * 4:X}");
            }
            return o.ToString();
        }
        string Copy(string to, int toAt, string from, int fromAt, int bytes)
        {
            var o = new StringBuilder();
            for (int i = 0; i < bytes; i += p.PtrSize)
                o.AppendLine($"mov xax,[{from}{Far(fromAt + i)}]\nmov [{to}{Far(toAt + i)}],xax");
            return o.ToString();
        }
        static string Far(int d) => d < 0 ? $"-{-d:X}" : $"+{d:X}";
        string Answer => $"cmp xcx,{OutRoom - 1:X}\njbe fits\nmov ecx,{OutRoom - 1:X}\nfits:\nmov [xdi+10],xcx\npush xdi\nlea xdi,[xdi+{Out:X}]\ncld\nrep movsb\npop xdi\n";
        void Write(long load, long pcall)
        {
            int C = s.Cell;
            bool one = s.Version == 51;
            var u = s.Version is 52 or 53;
            var t = new StringBuilder();
            string size = s.Version <= 52 ? "byte" : "dword";
            string func = one ? $"mov xdx,[xbx+{at.Call:X}]\nlea xax,[xsi+{C:X}]\nmov [xbx+{at.Base:X}],xax\nmov [xdx],xax\n" : $"mov xdx,[xbx+{at.Call:X}]\nmov [xdx],xsi\n";
            t.AppendLine("push xbx\npush xsi\npush xdi").AppendLine(s.Is64 ? "sub rsp,20\nmov rbx,rcx" : "mov ebx,[esp+10]").AppendLine($"mov xdi,{data:X}\nmov eax,1\nmov ecx,2\nlock cmpxchg [xdi],ecx\njne leave");
            t.AppendLine($"mov {size} [xbx+{at.Mask:X}],0\nmov {(s.Is64 ? "qword" : "dword")} [xbx+{at.Hook:X}],0"); // once is enough
            t.AppendLine($"mov xax,[xbx+{at.Stack:X}]\nmov xsi,[xbx+{at.Top:X}]\nmov xcx,xsi\nsub xcx,xax\nmov [xdi+18],xcx\nmov xdx,[xbx+{at.Call:X}]\nmov xcx,[xdx]\nsub xcx,xax\nmov [xdi+20],xcx"); // places as distances: the stack may move meanwhile
            if (u)
                t.AppendLine($"movzx ecx,word [xbx+{at.Deep:X}]\nmov [xdi+28],ecx\nmov word [xbx+{at.Deep:X}],1");
            else if (!one)
                t.AppendLine($"mov ecx,[xbx+{at.Deep:X}]\nmov [xdi+28],ecx\nadd dword [xbx+{at.Deep:X}],10000"); // no pausing in the middle of this
            t.Append(Copy("xsi", 0, "xdi", Empty, C)).Append(Copy("xsi", C, "xdi", Load, 2 * C)).Append(func).AppendLine($"lea xax,[xsi+{3 * C:X}]\nmov [xbx+{at.Top:X}],xax\nmov dword [xdi+8],1").Append(Call(load, "xbx")).AppendLine($"mov xsi,[xbx+{at.Top:X}]\ncmp eax,1\njne text");
            t.AppendLine($"mov xcx,[xbx+{at.Stack:X}]\nadd xcx,[xdi+18]").Append(Copy("xcx", C, "xsi", -C, C)).Append(Copy("xcx", 2 * C, "xdi", Args, 4 * C)).AppendLine($"lea xax,[xcx+{6 * C:X}]\nmov [xbx+{at.Top:X}],xax").Append(Call(pcall, "xbx"));
            t.AppendLine($"mov xsi,[xbx+{at.Top:X}]\nimul eax,eax,{C:X}\nsub xsi,xax\nxor ecx,ecx\n" + (s.Version >= 54 ? "cmp byte [xsi+8],11\nsete cl" : "cmp dword [xsi],0\nsetne cl") + $"\nxor ecx,1\nlea ecx,[xcx+xcx]\nmov [xdi+8],ecx\nadd xsi,{2 * C:X}");
            t.AppendLine($"text:\nmovzx eax,byte [xsi-{C - m.KindAt:X}]\nand al,0F\nxor ecx,ecx\nmov [xdi+10],xcx\ncmp al,4\njne back\nmov xsi,[xsi-{C:X}]"); // its answer is a text: copy it before Lua throws it away
            if (s.ShortLen >= 0)
                t.AppendLine($"mov xcx,[xsi+{s.LenAt:X}]\ntest byte [xsi+{s.Head:X}],30\njnz long\nmovzx ecx,byte [xsi+{s.ShortLen:X}]\nadd xsi,{s.TextAt:X}\njmp have\nlong:\n" + (s.Version == 55 ? $"mov xsi,[xsi+{s.TextAt:X}]" : $"add xsi,{s.TextAt:X}") + "\nhave:");
            else
                t.AppendLine($"mov xcx,[xsi+{s.LenAt:X}]\nadd xsi,{s.TextAt:X}");
            t.Append(Answer).AppendLine($"back:\nmov xax,[xbx+{at.Stack:X}]\nmov xcx,[xdi+18]\nadd xcx,xax\nmov [xbx+{at.Top:X}],xcx\nmov xdx,[xbx+{at.Call:X}]\nmov xcx,[xdi+20]\nadd xcx,xax\nmov [xdx],xcx");
            if (one)
                t.AppendLine($"mov [xbx+{at.Base:X}],xcx");
            if (u)
                t.AppendLine($"mov ecx,[xdi+28]\nmov word [xbx+{at.Deep:X}],cx");
            else if (!one)
                t.AppendLine($"mov ecx,[xdi+28]\nmov [xbx+{at.Deep:X}],ecx");
            t.AppendLine("mov dword [xdi],3\nleave:\n" + (s.Is64 ? "add rsp,20\n" : "") + "pop xdi\npop xsi\npop xbx\nret");
            Put(code, t.ToString().Replace("leave", "done1").Replace("long", "long1"));
            var empty = new byte[C];
            if (s.Hidden)
                BitConverter.GetBytes(0x7FF7A500).CopyTo(empty, 4);
            p.Write(data + Empty, empty);
            p.Write(data + Load, Cells(Fake(Kit, Around), Fake(Kit + 0x1900, "=PCEngine")));
        }
        /// <summary>A text Lua can read that isn't Lua's: marked as already looked at, so its cleaner leaves it alone.</summary>
        LuaValue Fake(int place, string text)
        {
            var b = Encoding.UTF8.GetBytes(text);
            var h = new byte[s.TextAt + (s.Version == 55 ? s.Ptr * 3 : 0) + b.Length + 1];
            h[s.Head] = (byte)(s.Version == 51 ? 4 : 0x14);
            h[s.Head + 1] = (byte)(s.Version >= 54 ? 0x24 : s.Version == 51 ? 0x24 : 4);
            if (s.Version >= 52)
                h[s.Head + 2] = 1;
            if (s.Version >= 53)
                h[s.Head + 3] = 0xFF;
            if (s.Is64)
                BitConverter.GetBytes((long)b.Length).CopyTo(h, s.LenAt);
            else
                BitConverter.GetBytes(b.Length).CopyTo(h, s.LenAt);
            int from = s.TextAt;
            if (s.Version == 55)
            {
                from += s.Ptr * 3;
                if (s.Is64)
                    BitConverter.GetBytes(data + place + from).CopyTo(h, s.TextAt);
                else
                    BitConverter.GetBytes((int)(data + place + from)).CopyTo(h, s.TextAt);
            }
            b.CopyTo(h, from);
            p.Write(data + place, h);
            return new LuaValue { Kind = LuaKind.Text, To = data + place };
        }
        byte[] Cells(params LuaValue[] vs)
        {
            var o = new byte[vs.Length * s.Cell];
            for (int i = 0; i < vs.Length; i++)
            {
                var v = vs[i];
                int k = i * s.Cell;
                if (s.Jit != 0)
                {
                    long tag = v.Kind switch
                    {
                        LuaKind.Table => 11,
                        LuaKind.Function => 8,
                        LuaKind.Text => 4,
                        LuaKind.User => 12,
                        _ => 0
                    };
                    BitConverter.GetBytes(tag == 0 ? -1L : s.Jit == 64 ? v.To | ~tag << 47 : v.To | (long)(uint)~tag << 32).CopyTo(o, k);
                    continue;
                }
                int t = v.Kind == LuaKind.Nil ? 0 : v.Kind == LuaKind.Native ? 0x16 : p.Read(v.To + s.Head, 1)[0] | (s.Version >= 52 ? 0x40 : 0);
                if (s.Is64)
                    BitConverter.GetBytes(v.To).CopyTo(o, k);
                else
                    BitConverter.GetBytes((int)v.To).CopyTo(o, k);
                if (s.Hidden)
                    BitConverter.GetBytes(0x7FF7A500 | t).CopyTo(o, k + 4);
                else
                    o[k + 8] = (byte)t;
            }
            return o;
        }

        /// <summary>LuaJIT: every function of the program's that scripts can call goes through PCEngine's code first, which mostly just goes on.</summary>
        void Detours(List<long> native)
        {
            var lib = p.Modules().FirstOrDefault(x => { try { return p.Export(x, "luaL_loadbuffer") != 0; } catch (BadAddress) { return false; } }) ?? throw new NotSupportedException("This game has LuaJIT built in without names, so PCEngine can read its scripts but not run any.");
            long F(string n) => p.Export(lib, n);
            int top = s.Jit == 64 ? 40 : s.Is64 ? 24 : 20;
            var kit = Encoding.ASCII.GetBytes(Around + "\0");
            p.Write(data + Kit, kit);
            p.Write(data + Kit + 0x1900, Encoding.ASCII.GetBytes("=PCEngine\0"));
            long jumps = data + Out + OutRoom + 0x800;
            var t = new StringBuilder(s.Is64 ? $"mov rdx,{data:X}\ncmp dword [rdx],1\nje run\njmp rax\nrun:\npush rax\npush rbx\npush rsi\npush rdi\nsub rsp,28\nmov rbx,rcx\n" : $"cmp dword [{data:X}],1\nje run\njmp eax\nrun:\npush eax\npush ebx\npush esi\npush edi\nmov ebx,[esp+14]\n");
            t.AppendLine($"mov xdi,{data:X}\nmov eax,1\nmov ecx,2\nlock cmpxchg [xdi],ecx\njne skip");
            t.Append(Call(F("lua_gettop"), "xbx")).AppendLine("mov [xdi+18],eax\nmov dword [xdi+8],1").Append(Call(F("luaL_loadbuffer"), "xbx", $"&xdi+{Kit:X}", (kit.Length - 1).ToString("X"), $"&xdi+{Kit + 0x1900:X}")).AppendLine("test eax,eax\njnz text").Append(Call(F("lua_pushlstring"), "xbx", $"&xdi+{Asked:X}", s.Is64 ? "[xdi+38]" : "dword [xdi+38]"));
            t.AppendLine($"mov xsi,[xbx+{top:X}]");
            for (int i = 0; i < 24; i += p.PtrSize)
                t.AppendLine($"mov xax,[xdi+{Args + 8 + i:X}]\nmov [xsi+{i:X}],xax");
            t.AppendLine($"add xsi,18\nmov [xbx+{top:X}],xsi").Append(Call(F("lua_pcall"), "xbx", "4", "1", "0")).AppendLine("xor ecx,ecx\ntest eax,eax\nsetnz cl\nlea ecx,[xcx+xcx]\nmov [xdi+8],ecx\ntext:");
            t.Append(Call(F("lua_tolstring"), "xbx", s.Is64 ? "FFFFFFFFFFFFFFFF" : "FFFFFFFF", "&xdi+10")).AppendLine("mov xsi,xax\nmov xcx,[xdi+10]\ntest xax,xax\njnz copy\nxor ecx,ecx\ncopy:").Append(Answer).Append(Call(F("lua_settop"), "xbx", s.Is64 ? "[xdi+18]" : "dword [xdi+18]")).AppendLine("mov dword [xdi],3\nskip:\n" + (s.Is64 ? "mov rcx,rbx\nadd rsp,28\n" : "") + "pop xdi\npop xsi\npop xbx\npop xax\njmp xax");
            Put(code, t.ToString());
            int n = 0;
            var was = new List<(long at, long f)>();
            foreach (var f in native)
            {
                long place = f + s.Body, old = p.ReadPtr(place), jump = jumps + n++ * 24;
                p.Write(jump, (s.Is64 ? new Asm().Raw(0x48, 0xB8).Q(old).JmpAbs(code) : new Asm().Raw(0xB8).D((int)old).Jmp(code)).Bytes(jump));
                was.Add((place, old));
            }
            if (n == 0)
                throw new NotSupportedException("The game's scripts use none of the program's functions, so there is no place to run Lua from.");
            byte[] Cell(long v) => s.Is64 ? BitConverter.GetBytes(v) : BitConverter.GetBytes((int)v);
            for (int i = 0; i < n; i++)
            {
                p.Journal.Did(was[i].at, Cell(was[i].f), Cell(jumps + i * 24), true);
                p.WritePtr(was[i].at, jumps + i * 24);
            }
            p.OnRelease(() => { for (int i = 0; i < n; i++) if (p.TryRead(was[i].at, p.PtrSize, out var b) && Ptr(b) == jumps + i * 24) { p.WritePtr(was[i].at, was[i].f); p.Journal.Undid(was[i].at); } Thread.Sleep(100); });
        }

        /// <summary>Runs lines of Lua, which get an object and a function as "...", and gives back what they return as text. Mistakes come back as FormatException.</summary>
        public string Run(string lua, LuaValue it = default, LuaValue fn = default, LuaValue more = default)
        {
            var b = Encoding.UTF8.GetBytes(lua);
            if (b.Length > Room - 64)
                throw new NotSupportedException("That is too long.");
            lock (gate)
            {
                if (s.Jit != 0)
                {
                    p.Write(data + Asked, b);
                    p.Write(data + 0x38, (long)b.Length);
                    p.Write(data + Args, Cells(default, it, fn, more));
                }
                else
                    p.Write(data + Args, Cells(Fake(Asked, lua), it, fn, more));
                p.Write(data + 0x10, 0L);
                p.Write(data, 1);
                /* each one only once: Lua looks at the running function when a call returns to a thread with a hook, and that one is swapped out while ours runs */
                var asked = new HashSet<long>();
                void Ask()
                {
                    foreach (var l in states)
                        if (!asked.Contains(l) && IsState(l) && p.ReadPtr(l + at.Hook) == 0)
                        {
                            asked.Add(l);
                            p.Write(l + at.EachCount, 1);
                            p.Write(l + at.Count, 1);
                            p.WritePtr(l + at.Hook, code);
                            Mask(l, 8);
                        }
                }
                if (s.Jit == 0)
                    Ask();
                var c = Stopwatch.StartNew();
                int now;
                while ((now = p.I32(data)) != 3)
                {
                    if (c.ElapsedMilliseconds > (now == 1 ? 3000 : 20000))
                    {
                        if (now == 1 && p.I32(data) == 1)
                            p.Write(data, 0);
                        throw new TimeoutException(now == 1 ? "No script of the game ran. It may be paused or loading." : "The game is still busy with it.");
                    }
                    Thread.Sleep(1);
                    if (now == 1 && s.Jit == 0)
                        Ask();
                }
                if (s.Jit == 0)
                    foreach (var l in states)
                        Off(l);
                int status = p.I32(data + 8), n = (int)p.ReadPtr(data + 0x10);
                var said = n == 0 ? "" : Encoding.UTF8.GetString(p.Read(data + Out, n));
                return status == 0 ? said : throw new FormatException(said == "" ? "It failed without saying why." : System.Text.RegularExpressions.Regex.Replace(said, @"^console:(\d+): ", "Line $1: "));
            }
        }
    }
}
