using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    public static partial class SelfTest
    {
        static IEnumerable<(string, Action<Proc, Practice>)> More() => new (string, Action<Proc, Practice>)[] { ("shapes", Shape), ("layouts", LayoutTest), ("table", TableTest), ("paths", PathTest), ("debug", Debug), ("hides", Hides), ("stops", Stops), ("code", CodeTest), ("flow", FlowTest), ("pseudo", PseudoTest), ("pseudoall", PseudoAll), ("together", Together) };

        /// <summary>Several calls on the game's own thread between two frames, and one alone: what they answer, and that the game goes on as before.</summary>
        static void Together(Proc p, Practice g)
        {
            var main = new MainThread(p, p.Export(p.Main, "HurtEntity"));
            long F(string n) => p.Export(p.Mod("kernel32.dll"), n);
            T While<T>(Func<T> f)
            {
                var t = System.Threading.Tasks.Task.Run(f);
                for (int i = 0; i < 400 && !t.IsCompleted; i++)
                {
                    g.Do("h1");
                    Thread.Sleep(2);
                }
                return t.Result;
            }
            double before = g.Health;
            long low = 0xFFFFFFFF;
            var one = While(() => main.Run(F("MulDiv"), 3000, 6, 7, 2));
            Check("one call", (one & low) == 21, one.ToString());
            var all = While(() => main.RunAll(new[] { (F("MulDiv"), new long[] { 10, 10, 4 }), (F("GetCurrentProcessId"), Array.Empty<long>()), (F("MulDiv"), new long[] { 1000, 3, 1 }), (F("SetLastError"), new long[] { 77 }), (F("GetLastError"), Array.Empty<long>()) }));
            Check("several, each with its own answer", all.Length == 5 && (all[0] & low) == 25 && (all[1] & low) == g.P.Id && (all[2] & low) == 3000 && (all[4] & low) == 77, string.Join(" ", all.Select(x => x & low)));
            before = g.Health;
            g.Do("h1");
            Check("the game's own call still counts", g.Health < before && g.Health >= before - 1, $"{before} > {g.Health}");
            bool no = false;
            try
            {
                main.RunAll(Enumerable.Repeat((F("GetLastError"), Array.Empty<long>()), 9).ToList());
            }
            catch (NotSupportedException) { no = true; }
            Check("too many are refused", no);
            main.Remove();
        }

        /// <summary>Every function as blocks and ways, and drawn: nothing overlaps and no line runs through a block.</summary>
        static void FlowTest(Proc p, Practice g)
        {
            var a = Analysis.Run(p, p.Main);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int n = 0, blocks = 0, switches = 0, cut = 0;
            double worst = 0;
            long slow = 0;
            var wrong = new List<string>();
            void No(string s)
            {
                if (wrong.Count < 6)
                    wrong.Add(s);
            }
            foreach (var s in a.Starts)
            {
                double t0 = clock.Elapsed.TotalMilliseconds;
                var f = Flow.Of(p, a, a.Base + s);
                if (f == null)
                    continue;
                n++;
                blocks += f.Blocks.Count;
                if (f.Cut)
                {
                    cut++;
                    continue;
                }
                if (f.Edges.Any(e => e.Way == Way.Switch))
                    switches++;
                string at = (a.Base + s).ToString("X");
                if (f.Blocks.Count == 0)
                {
                    No(at + " empty");
                    continue;
                }
                var all = f.Blocks.SelectMany(b => b.Lines).Select(i => (long)i.IP).ToList();
                if (all.Distinct().Count() != all.Count)
                    No(at + " a line in two blocks");
                foreach (var b in f.Blocks)
                    for (int i = 1; i < b.Lines.Count; i++)
                        if (b.Lines[i].IP != b.Lines[i - 1].NextIP)
                            No(at + " a hole in a block");
                foreach (var b in f.Blocks)
                {
                    var l = b.Lines[^1];
                    int o = f.Edges.Count(e => e.From == b.Index);
                    if (l.FlowControl == Iced.Intel.FlowControl.Return && o != 0)
                        No(at + " goes on after its end");
                    if (l.IsJccShortOrNear && o > 2)
                        No(at + " too many ways");
                }
                var pg = f.Lay(b => (180 + b.Lines.Count % 7 * 20, (b.Lines.Count + 1) * 19 + 8));
                double ms = clock.Elapsed.TotalMilliseconds - t0;
                if (ms > worst)
                {
                    worst = ms;
                    slow = f.Blocks.Count;
                }
                if (f.Blocks.Count > 400)
                    continue;
                for (int i = 0; i < pg.Box.Length; i++)
                    for (int j = 0; j < i; j++)
                    {
                        var x = pg.Box[i];
                        var y = pg.Box[j];
                        if (x.x < y.x + y.w && y.x < x.x + x.w && x.y < y.y + y.h && y.y < x.y + x.h)
                            No(at + " blocks overlap");
                    }
                foreach (var (e, l) in pg.Lines)
                    for (int i = 1; i < l.Count; i++)
                        foreach (var b in pg.Box)
                        {
                            var (x1, x2, y1, y2) = (Math.Min(l[i - 1].x, l[i].x), Math.Max(l[i - 1].x, l[i].x), Math.Min(l[i - 1].y, l[i].y), Math.Max(l[i - 1].y, l[i].y));
                            if (x2 > b.x + 1 && x1 < b.x + b.w - 1 && y2 > b.y + 1 && y1 < b.y + b.h - 1)
                            {
                                No($"{at} a line through a block ({e.From} to {e.To})");
                                break;
                            }
                        }
            }
            Check("every function drawn", n > 100 && wrong.Count == 0, string.Join("; ", wrong));
            Check("switches followed", switches > 0);
            Check("fast enough", worst < 1500, $"{worst:0} ms for {slow} blocks");
            Console.WriteLine($"{n} functions, {blocks} blocks, {switches} with switches, {cut} cut, slowest {worst:0} ms with {slow} blocks, all in {clock.ElapsedMilliseconds} ms");
        }

        static void Shape(Proc p, Practice g)
        {
            var s = new Shapes(p, null);
            Check("player named", s.ObjectName(g.Player) == "Player", s.ObjectName(g.Player));
            var l = s.Read(g.Player, 0x60);
            Check("vtable first", l[0].Look == Look.Class && l[0].Value == "Player");
            Check("health is a real number", l.Any(x => x.Look == Look.Real && x.Value == "100"));
            Check("weapon named", l.Any(x => x.Look == Look.Object && x.Value == "Rifle"));
            Check("name is text", l.Any(x => x.Look == Look.Text && x.Value == "\"Hero\""));
            Check("gold is a whole number", l.Any(x => x.Look == Look.Number && x.Value == "250"));
            for (int i = 1; i < l.Count; i++)
                if (l[i].Offset != l[i - 1].Offset + l[i - 1].Size)
                    Check("no gaps", false);
            long holds = p.Alloc(0x1000);
            s.Read(holds, 8);
            _ = s.Map;
            long young = p.Alloc(0x1000);
            p.Write(holds, p.Is64 ? BitConverter.GetBytes(young) : BitConverter.GetBytes((int)young));
            Check("memory made a moment ago is pointed to", s.Read(holds, 8)[0].Target == young);
            p.Free(young);
            p.Free(holds);
            foreach (var t in new[] { "game.exe+1A20 > 10 > 58", "7FF712340000", "a.dll+0 > -8" })
                Check("address text " + t, PCEngine.Address.Parse(t).ToString() == t, PCEngine.Address.Parse(t).ToString());
            Check("bad address refused", PCEngine.Address.Parse("hello") == null && PCEngine.Address.Parse("") == null && PCEngine.Address.Parse("a.exe+zz") == null);
        }

        /// <summary>Structures the user works out himself: World has no class name, so everything about it comes from what is said here.</summary>
        static void LayoutTest(Proc p, Practice g)
        {
            long world = p.ReadPtr(g.World);
            var own = new Layouts();
            var s = new Shapes(p, CppView.For(p), own);
            int n = p.PtrSize;
            int gun = p.Is64 ? 0x30 : 0x24;
            Check("no name at first", s.ObjectName(world) == null);
            {
                var v = CppView.For(p);
                ClassInfo C(string x) => v.Classes().First(c => c.Name == x);
                var en = v.Methods(C("Entity").Id);
                var pl0 = v.Methods(C("Player").Id);
                long hurt = en.Count > 1 ? en[1].Code : 0;
                var cn = v.CodeNames();
                Check("a class's virtual functions", en.Count == 2 && pl0.Count == 2 && pl0[1].Code == hurt && pl0[1].Owner == "Entity" && pl0[0].Code != en[0].Code && hurt == v.Virtual(C("Enemy").Id, 1), string.Join(" ", en.Concat(pl0).Select(m => $"{m.Owner}.{m.Sign}={m.Code:X}")));
                Check("they have names by their place", cn.GetValueOrDefault(hurt) == "Entity.virtual_1" && v.MethodNamed("player.VIRTUAL_1")?.Code == hurt && v.MethodNamed("Entity.virtual_9") == null, cn.GetValueOrDefault(hurt));
                Check("one shared by strangers belongs to nobody", v.Methods(C("Weapon").Id)[0].Code is var wd && (en[0].Code != wd || v.OwnerOf(wd) == null));
            }
            own.Given[world] = "World";
            Check("named by hand", s.ObjectName(world) == "World");
            own.Set("World", 0, new Named { Name = "level", Kind = Kind.Int32 });
            own.Set("World", n, new Named { Name = "player", Kind = Kind.Pointer });
            own.Set("World", n * 2, new Named { Name = "entities", Kind = Kind.Bytes, Length = n * 16, Target = "List" });
            var l = s.Read(world, 0x100);
            var pl = l.First(x => x.Offset == n);
            Check("fields named", l[0].Name == "level" && pl.Name == "player" && pl.Target == g.Player && pl.Value == "Player", string.Join(", ", l.Take(4).Select(x => $"{x.Offset:X} {x.Name} {x.Value}")));
            var inside = l.First(x => x.Name == "entities");
            Check("a structure inside", inside.Inside && inside.Target == world + n * 2 && inside.Size == n * 16 && s.ObjectName(inside.Target) == "List");
            Check("and reading goes on after it", l.Any(x => x.Offset == n * 18));
            own.Rename("World", "Level");
            Check("renamed everywhere", s.ObjectName(world) == "Level" && s.Read(world, 8)[0].Name == "level" && own.Known().Contains("Level") && !own.Known().Contains("World") && own.Fresh() == "Struct1");
            own.Set("Level", 0, null);
            Check("forgotten", s.Read(world, 8)[0].Name == null);
            var again = System.Text.Json.JsonSerializer.Deserialize<List<Named>>(System.Text.Json.JsonSerializer.Serialize(own.Names));
            Check("saved and read back", again.Count == 2 && again.Any(x => x.Target == "List" && x.Length == n * 16));
        }

        /// <summary>A Cheat Engine table with everything in it, read, written and read again.</summary>
        static void TableTest(Proc p, Practice g)
        {
            const string ct = """
                <?xml version="1.0" encoding="utf-8"?>
                <CheatTable CheatEngineTableVersion="45"><CheatEntries>
                <CheatEntry><ID>1</ID><Description>"Player"</Description><Options moHideChildren="1"/><GroupHeader>1</GroupHeader><CheatEntries>
                  <CheatEntry><ID>2</ID><Description>"Health"</Description><VariableType>Float</VariableType><Address>"My-Game.exe"+1A0</Address><Offsets><Offset>C</Offset><Offset>-8</Offset></Offsets>
                    <Hotkeys><Hotkey><Action>Set Value</Action><Keys><Key>17</Key><Key>116</Key></Keys><Value>100</Value><ID>0</ID></Hotkey></Hotkeys><CheatEntries><CheatEntry><ID>3</ID><Description>"Max"</Description><VariableType>Float</VariableType><Address>+4</Address></CheatEntry></CheatEntries></CheatEntry>
                  <CheatEntry><ID>4</ID><Description>"Item"</Description><DropDownList DisplayValueAsItem="1">0:None
                1:Potion</DropDownList><ShowAsHex>1</ShowAsHex><VariableType>2 Bytes</VariableType><Address>[[game.exe+8]+10]+C</Address></CheatEntry></CheatEntries></CheatEntry>
                <CheatEntry><ID>5</ID><Description>"Hook"</Description><VariableType>Auto Assembler Script</VariableType><AssemblerScript>[ENABLE]
                registersymbol(pl) // a &lt; b
                [DISABLE]</AssemblerScript><CheatEntries><CheatEntry><ID>6</ID><Description>"Gold"</Description><VariableType>4 Bytes</VariableType><Address>pl+18</Address></CheatEntry></CheatEntries></CheatEntry>
                <CheatEntry><ID>7</ID><Description>"Odd"</Description><VariableType>Custom</VariableType><Address>123</Address></CheatEntry></CheatEntries><LuaScript>print(1)</LuaScript></CheatTable>
                """;
            var (l, notes) = CheatTable.Read(ct);
            string All(List<Entry> q) => string.Join("\n", q.Select(x => $"{x.Group}|{x.Name}|{(x.Script != null ? "script" : x.Kind + " " + x.Address)}|{x.Hex}|{string.Join(",", x.Choices.Select(c => c[0] + c[1]))}|{string.Join(",", x.Keys.Select(k => k.Says))}"));
            Check("read", All(l) == "Player|Health|Float My-Game.exe+1A0 > -8 > C|False||Ctrl+F5 sets 100\nPlayer \u203A Health|Max|Float My-Game.exe+1A0 > -8 > 10|False||\nPlayer|Item|Int16 game.exe+8 > 10 > C|True|0None,1Potion|\n|Hook|script|False||\nHook|Gold|Int32 pl+18|False||", All(l));
            Check("what is left out is said", notes.Count == 2 && notes[0].StartsWith("Odd"), string.Join(" / ", notes));
            var back = CheatTable.Read(CheatTable.Write(l, p.Is64));
            Check("written and read again", All(back.entries.OrderBy(x => x.Name).ToList()) == All(l.OrderBy(x => x.Name).ToList()) && back.entries.First(x => x.Script != null).Script == l.First(x => x.Script != null).Script, All(back.entries));
            Check("not a table", new[] { "hello", "<a/>", "<!DOCTYPE a [<!ENTITY b 'c'>]><CheatTable>&b;</CheatTable>" }.All(t => { try { CheatTable.Read(t); return false; } catch (FormatException) { return true; } }));
            Check("bad places refused", new[] { "", "+4", "[a", "a b", "[a]b" }.All(t => CheatTable.Place(t) == null));
            Check("keys", Shortcut.Parse("f5+Ctrl").SequenceEqual(new[] { 17, 116 }) && Shortcut.Parse("Ctrl") == null && Shortcut.Parse("nokey") == null);
            var s = new Symbols(p);
            p.Lookup = n => s.Value(n);
            s.Set("pl", g.Player);
            Check("a script's name as an address", CheatTable.Place("pl+C").Resolve(p) == g.Player + 12 && PCEngine.Address.Parse("pl+C", true).Resolve(p) == g.Player + 12 && CheatTable.Place("gone+C").Resolve(p) == 0);
        }

        static void PathTest(Proc p, Practice g)
        {
            var l = Paths.Find(p, g.AmmoAt);
            Check("paths to ammo", l.Count > 0, $"{l.Count}, best {l.FirstOrDefault()}");
            Check("all lead there", l.All(a => a.Resolve(p) == g.AmmoAt));
            var old = g.AmmoAt;
            // objects that lie close together: the first pointer already points near the target, and so does a neighbour of the right one. Both are chance, the way of the game must be there too
            var data = p.Map().First(r => r.Writable && r.Module == p.Main);
            long root = 0;
            int z = p.PtrSize;
            var bytes = new byte[data.Size];
            int got = p.ReadSome(data.Base, bytes, bytes.Length);
            for (int i = got - 0x40 & ~15; i > 0 && root == 0; i -= 16)
                if (bytes.AsSpan(i, 0x40).IndexOfAnyExcept((byte)0) < 0)
                    root = data.Base + i;
            Check("a free place in the program", root != 0);
            if (root != 0)
            {
                long m = p.Alloc(0x2000), a = m + 0x100, b = m + 0x200, c = m + 0x900, end = c + 8;
                p.WritePtr(root, a);
                p.WritePtr(a + 8, b);
                p.WritePtr(b + 0x10, end - 0x40);
                p.WritePtr(b + 0x28, c);
                try
                {
                    var near = Paths.Find(p, end);
                    bool Way(params int[] s) => near.Any(x => x.Module == p.Main.Name && x.Offset == root - p.Main.Base && x.Steps.SequenceEqual(s));
                    Check("no short cut hides the way", Way(8, 0x28, 8) && Way(8, 0x10, 0x40) && Way(8, 0x708), string.Join(" / ", near.Take(12)));
                    Check("nothing twice", near.Select(x => x.ToString()).Distinct().Count() == near.Count);
                    Check("all of these lead there", near.All(x => x.Resolve(p) == end));
                }
                finally { p.WritePtr(root, 0); p.Free(m); }
            }
            using var g2 = new Practice(p.Is64 ? "Practice64.exe" : "Practice32.exe");
            using var p2 = Proc.Open(g2.P);
            var kept = Paths.Keep(p2, l, g2.AmmoAt);
            Check("a path survives a restart", kept.Any(a => a.Steps.Length == 3), $"{kept.Count} of {l.Count}; ammo moved {old:X} > {g2.AmmoAt:X}; {kept.FirstOrDefault()}");
        }

        /// <summary>The same with a game whose thread hides from debuggers, as some copy protections do. Its breakpoints would go to the game and crash it.</summary>
        static void Hides(Proc p, Practice g)
        {
            g.Do("i");
            using (var d = new Debugger(p))
            {
                var w = d.Add(g.AmmoAt, 4, Watch.Write);
                Check("the thread is known to hide", d.Hidden == 1, $"{d.Hidden}");
                var c = Stopwatch.StartNew();
                for (int i = 0; i < 10; i++)
                    g.Do("f");
                Check("and is heard, each time", w.Hits == 10 && p.Alive, $"{w.Hits} in {c.ElapsedMilliseconds} ms");
            }
            Debug(p, g);
            Stops(p, g);
            HuntTest(p, g);
        }
        static void Debug(Proc p, Practice g)
        {
            using (var d = new Debugger(p))
            {
                var w = d.Add(g.AmmoAt, 4, Watch.Write);
                g.Do("f");
                g.Do("f");
                g.Do("f");
                Thread.Sleep(50);
                var t = w.Touches.Values.OrderByDescending(x => x.Count).FirstOrDefault();
                Check("shots seen", t?.Count == 3, $"{w.Touches.Count} places, {t?.Count}");
                var i = t == null ? default : Code.Before(p, t.Ip, t.Last, g.AmmoAt);
                Check("the instruction that takes ammo", i.Length > 0 && Code.Address(i, t.Last) == g.AmmoAt, i.Length > 0 ? Code.Text(i) : "");
                d.Remove(w);
                int before = w.Touches.Values.Sum(x => x.Count);
                g.Do("f");
                Check("removed point is quiet", w.Touches.Values.Sum(x => x.Count) == before);

                var (start, _) = Code.Function(p, (long)i.IP);
                var b = d.Add(start != 0 ? start : (long)i.IP, 1, Watch.Run, true);
                var worker = System.Threading.Tasks.Task.Run(() => g.Do("f"));
                bool Wait(Func<bool> f)
                {
                    for (int k = 0; k < 300 && !f(); k++)
                        Thread.Sleep(10);
                    return f();
                }
                Check("stops at a breakpoint", Wait(() => d.PausedAt != null) && d.PausedAt.Ip == b.At, $"{d.PausedAt?.Ip:X}");
                if (d.PausedAt != null)
                {
                    Check("caller known", Code.Stack(p, d.PausedAt).Count > 1);
                    var at = d.PausedAt;
                    d.StepInto();
                    Check("steps one line", Wait(() => d.PausedAt != null && d.PausedAt != at) && d.PausedAt.Ip != at.Ip, Code.Text(Code.Decode(p, at.Ip, 1)[0]));
                    at = d.PausedAt;
                    d.StepOver();
                    Check("steps over", Wait(() => d.PausedAt != null && d.PausedAt != at));
                    d.Remove(b);
                    d.Run();
                }
                Check("runs on", worker.Wait(3000));
                d.Add(g.AmmoAt, 4, Watch.Access);
                g.Do("f");
            }
            g.Do("f");
            g.Do("h1");
            Check("game lives after letting go", p.Alive);
        }

        /// <summary>Conditions, log lines, breakpoints beyond the processor's four, registers changed while paused, traces, the exact stack, a crash.</summary>
        static void Stops(Proc p, Practice g)
        {
            long hurt = p.Export(p.Main, "HurtEntity");
            var names = new Symbols(p);
            bool Wait(Func<bool> f)
            {
                for (int k = 0; k < 400 && !f(); k++)
                    Thread.Sleep(5);
                return f();
            }
            string arg = p.Is64 ? "edx" : "int[esp+8]";
            Expr.V Ev(string t, Registers r = null) => Expr.Parse(t, p.Is64).Run(new Expr.At { P = p, Names = names, R = r, Hits = 7 });
            bool Bad(string t)
            {
                try
                {
                    Ev(t);
                    return false;
                }
                catch (AsmError) { return true; }
            }
            Check("sums", Ev("10+#4*2").L == 24 && Ev("(1+2)*3-1").L == 8 && Ev("1.5*2").D == 3 && Ev("-1 < 0").True && Ev("hits == 7 && !(1 > 2)").True && Ev("F0 & 3C").L == 0x30);
            Check("memory in a sum", Ev($"int[{g.AmmoAt:X}]").L == g.Ammo && Ev($"int[{g.AmmoAt:X}] >= #1 || 0").True && Ev($"ptr[{(p.Is64 ? "" : "")}{p.Export(p.Main, "g_world"):X}]").L == p.ReadPtr(p.Export(p.Main, "g_world")));
            Check("nonsense in a sum", Bad("1 +") && Bad("(1") && Bad("[1") && Bad("foo[1]") && Bad("nothere") && Bad("1 2"));
            using (var d = new Debugger(p) { Names = names })
            {
                var c = d.Add(hurt, 1, Watch.Run, true);
                d.SetCondition(c, arg + " == 3");
                d.SetLog(c, "hit for {" + arg + "}");
                g.Do("h1");
                g.Do("h2");
                Check("the condition lets others pass", d.PausedAt == null && c.Hits == 2 && d.Lines.IsEmpty, c.Hits + "");
                var w = System.Threading.Tasks.Task.Run(() => g.Do("h3"));
                Check("and stops the right one", Wait(() => d.PausedAt != null));
                Check("with its line written", d.Lines.TryDequeue(out var line) && line == "hit for 3", line);
                double before = g.Health;
                if (p.Is64)
                {
                    d.SetRegister(2, 20);
                    d.Run();
                    Check("a changed register counts", w.Wait(3000) && Math.Abs(before - g.Health - 20) < 0.01, $"{before} > {g.Health}");
                }
                else
                {
                    d.Run();
                    w.Wait(3000);
                }
                d.Remove(c);

                // more than four
                var i = Code.Decode(p, hurt, 6);
                var many = i.Select(x => d.Add((long)x.IP, 1, Watch.Run)).ToList();
                Check("six at once, two in the code", many.Count(x => x.Soft) == 2);
                Check("the code reads as before", Code.Decode(p, hurt, 6).Select(x => x.Length).SequenceEqual(i.Select(x => x.Length)) && p.ScanAll(p.Main, "CC").Count > 0);
                for (int k = 0; k < 25; k++)
                    g.Do("h1");
                Check("all counted", many.All(x => x.Hits == 25), string.Join(" ", many.Select(x => x.Hits)));
                var raw = p.Read(hurt, 64);
                foreach (var x in many)
                    d.Remove(x);
                Check("removed without a trace", p.Read(hurt, 64).SequenceEqual(raw));
                g.Do("h1");
                var four = Enumerable.Range(0, 4).Select(k => d.Add(g.AmmoAt + 0x100 + k * 4, 4, Watch.Write)).ToList();
                var sb = d.Add(hurt, 1, Watch.Run, true);
                Check("a fifth is a byte in the code", sb.Soft);
                w = System.Threading.Tasks.Task.Run(() => g.Do("h1"));
                Check("it stops", Wait(() => d.PausedAt?.Ip == hurt));
                var at = d.PausedAt;
                d.StepInto();
                Check("steps off it", Wait(() => d.PausedAt != null && d.PausedAt != at) && d.PausedAt.Ip == (long)i[1].IP, $"{d.PausedAt?.Ip:X}");
                d.Run();
                Check("and runs on", w.Wait(3000));
                w = System.Threading.Tasks.Task.Run(() => g.Do("h1"));
                Check("stops again the next time", Wait(() => d.PausedAt?.Ip == hurt));

                // the stack, by the program's own tables
                var st = Code.Stack(p, d.PausedAt);
                Check("the whole stack is known", p.Is64 ? st.Count > 3 && st.All(x => !x.guess) : st.Count > 1, string.Join(" ", st.Select(x => $"{x.ip:X}{(x.guess ? "?" : "")}")));
                long back = st[1].ip;
                d.StepOut();
                Check("runs to the caller", Wait(() => d.PausedAt != null && d.PausedAt.Ip == back), $"{d.PausedAt?.Ip:X} for {back:X}");
                d.Run();
                w.Wait(3000);
                d.Remove(sb);
                foreach (var x in four)
                    d.Remove(x);

                for (int k = 0; k < 40; k++)
                    d.Remove(d.Add(hurt, 1, Watch.Run));
                var late = Stopwatch.StartNew();
                System.Threading.Tasks.Task.Run(() => late.Stop()).Wait();
                Check("breakpoints leave no thread waiting", ThreadPool.PendingWorkItemCount < 5 && late.ElapsedMilliseconds < 400, $"{ThreadPool.PendingWorkItemCount} waiting, {late.ElapsedMilliseconds} ms to start another");
                // a trace of the function
                sb = d.Add(hurt, 1, Watch.Run, true);
                w = System.Threading.Tasks.Task.Run(() => g.Do("h2"));
                Check("it stops for the trace", Wait(() => d.PausedAt != null), d.State);
                at = d.PausedAt;
                d.Trace(5000);
                Check("trace until the return", Wait(() => d.PausedAt != null && d.PausedAt != at && d.Steps.Count > 4) && d.TraceEnd == "The function returned.", $"{d.Steps.Count} lines, {d.TraceEnd}; {d.State}; game answered: {w.IsCompleted}");
                Check("it saw the health written", d.Steps.Any(x => x.Value?.Length >= 4 && Math.Abs(BitConverter.ToSingle(x.Value, 0) - (g.Health - 2)) < 0.01), string.Join(" ", d.Steps.Where(x => x.Value != null).Select(x => $"{x.Wrote:X}")));
                d.Run();
                w.Wait(3000);
                d.Remove(sb);
                var t = p.AllThreads();
                Check("threads listed", t.Count > 0 && t.All(x => x.Ip != 0 && x.High > x.Low), string.Join(" ", t.Select(x => $"{x.Id} {x.Ip:X}")));
            }
            g.Do("h1");
            g.Do("f");
            Check("game lives after letting go", p.Alive);
            // a busy game never falls silent: it is let go all the same, and can be watched again
            g.Do("o1");
            var took = Stopwatch.StartNew();
            var twice = new List<string>();
            for (int i = 0; i < 3; i++)
                try
                {
                    using var d = new Debugger(p);
                    var w = d.Add(g.AmmoAt, 4, Watch.Write);
                    g.Do("f");
                    twice.Add(Wait(() => w.Touches.Count == 1) ? "seen" : "missed");
                }
                catch (InvalidOperationException e) { twice.Add(e.Message); }
            Check("a busy game can be watched again and again", string.Join(" ", twice) == "seen seen seen" && took.ElapsedMilliseconds < 6000 && p.Alive, $"{string.Join(" ", twice)}, {took.ElapsedMilliseconds} ms");
            g.Do("o0");
            using (var d = new Debugger(p))
            {
                if (d.Hidden > 0)
                    return; /* its crashes go to the game alone */
                var w = System.Threading.Tasks.Task.Run(() => { try { g.Do("x"); } catch (Exception) { } });
                Check("a crash is caught where it happens", Wait(() => d.PausedAt != null) && d.Why?.Contains("write 10,") == true, d.Why);
                d.Run();
            }
        }

        /// <summary>One number is typed: the player's own has to come first, and with a way by names that leads there again.</summary>
        static void Likely(Proc p, IEngine e, string n, string who, Action<string, bool, string> Check)
        {
            using var sc = new Scanner(p);
            sc.First(Kind.Auto, Match.Exact, n, "", null, default);
            var c = Stopwatch.StartNew();
            var s = new Shapes(p, e);
            var l = Owners.Sort(s, p, sc, 300);
            long took = c.ElapsedMilliseconds;
            Check("one number names whose it is", l.Count > 0 && l[0].own?.Name == who, $"{sc.Count} places, {took} ms: " + string.Join(" | ", l.Take(4).Select(x => $"{x.own?.Name} {x.own?.Score:0.0}")));
            if (l.Count == 0)
                return;
            long at = l[0].hit.At;
            c.Restart();
            var way = Ways.To(s, p, at);
            took = c.ElapsedMilliseconds;
            var parts = way == null ? null : System.Text.RegularExpressions.Regex.Matches(way.Module[1..], @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
            var b = parts == null ? default : Ways.Begin(s, p, parts);
            long to = b.at;
            var f = b.f;
            for (int i = b.used; to != 0 && i < parts.Length; i++)
            {
                if (parts[i][0] == '[')
                {
                    if (f == null || e.Holds(to, f) is not { } h)
                        break;
                    long nth = h.Find(parts[i][1..^1]);
                    if (nth < 0 && (nth = s.Tags.Find(h, parts[i][1..^1])) < 0)
                        break;
                    to = h.At(nth);
                    f = h.Plain ? h.Part(to) : i + 1 < parts.Length ? h.Parts.FirstOrDefault(x => x.Name == parts[i + 1]) : null;
                    if (!h.Plain)
                        i++;
                    to = f == null ? 0 : to + f.Offset;
                    continue;
                }
                if (f != null)
                    to = p.ReadPtr(to);
                to = e.Home(to);
                f = s.Fields(e.ClassAt(to)).FirstOrDefault(x => !x.Static && x.Name == parts[i]);
                to = f == null ? 0 : f.In(p, to);
            }
            Check("a way by names that lasts", to == at, $"{way} in {took} ms, leads to {to:X}, wanted {at:X}");
        }

        static void CodeTest(Proc p, Practice g)
        {
            long hit;
            using (var d = new Debugger(p))
            {
                var w = d.Add(g.AmmoAt, 4, Watch.Write);
                g.Do("f");
                Thread.Sleep(50);
                var t = w.Touches.Values.First();
                hit = (long)Code.Before(p, t.Ip, t.Last, g.AmmoAt).IP;
            }
            // a function with unreadable memory a little before it, and readable memory before that
            long room = p.Alloc(0x3000);
            p.Write(room + 0x2000, new byte[] { 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0xCC, 0x90, 0x90, 0x90, 0xC3, 0xCC, 0xCC, 0xCC });
            p.Shut(room + 0x1000, 0x1000);
            var (hs, he) = Code.Function(p, room + 0x2012);
            Check("a hole in memory before it doesn't matter", hs == room + 0x2010 && he == room + 0x2014, $"{hs - room:X} to {he - room:X}");
            var (s, e) = Code.Function(p, hit);
            Check("function around it", s > 0 && s <= hit && e > hit && e - s < 0x200, $"{e - s} bytes");
            { // the same code twice: only what stands before it tells them apart
                long at = p.Alloc(0x1000, 0, true);
                byte[] Twin(byte how) => new byte[] { 0x55, 0x33, how, 0x89, 0x47, 0x0C }.Concat(Enumerable.Repeat((byte)0x90, 120)).Append((byte)0xC3).ToArray();
                p.Write(at, Enumerable.Repeat((byte)0xCC, 0x1000).ToArray());
                p.Write(at + 0x100, Twin(0xC0));
                p.Write(at + 0x200, Twin(0xC9));
                p.Write(at + 0x300, Twin(0xC9));
                var file = new Module { Name = "twins", Base = at, Size = 0x1000 };
                var one = Code.Signature(p, file, at + 0x103);
                Check("code that is there three times is told apart by what stands before it", one != null && one.Contains('|') && p.ScanAll(file, one).SequenceEqual(new[] { at + 0x103 }), one ?? "none");
                Check("what can't be told apart isn't", Code.Signature(p, file, at + 0x203) == null, Code.Signature(p, file, at + 0x203) ?? "");
                p.Free(at);
            }
            var sig = Code.Signature(p, p.Main, hit);
            Check("signature finds it", sig != null && p.ScanAll(p.Main, sig).SequenceEqual(new[] { hit }), sig ?? "none");
            var len = Code.Decode(p, hit, 1)[0].Length;
            var patch = new Patch(p, hit, Enumerable.Repeat((byte)0x90, len).ToArray());
            int ammo = g.Ammo;
            patch.Apply();
            g.Do("f");
            Check("without that instruction ammo stays", g.Ammo == ammo);
            patch.Undo();
            g.Do("f");
            Check("put back, it falls again", g.Ammo == ammo - 1);
        }
    }
}
