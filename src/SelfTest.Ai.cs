using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>PCEngine as an AI meets it: started with --mcp like any AI program would, asked in its protocol, on the practice games.</summary>
        static void AiTest(bool x64)
        {
            var data = Path.Combine(Path.GetTempPath(), "pcengine-ai-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "agreed.txt"), "");
            var dir = AppContext.BaseDirectory;
            Process Run(string exe, string args, string at = null) => Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = at ?? dir, RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = new System.Text.UTF8Encoding(false), StandardInputEncoding = new System.Text.UTF8Encoding(false) });
            using var ai = Run(Environment.ProcessPath, $"--mcp --data \"{data}\"");
            Process win = null;
            int n = 0;
            long told = 0;
            JsonNode Send(string method, JsonObject with)
            {
                ai.StandardInput.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++n, ["method"] = method, ["params"] = with }.ToJsonString());
                ai.StandardInput.Flush();
                var l = ai.StandardOutput.ReadLine();
                told += l?.Length ?? 0;
                var o = JsonNode.Parse(l);
                if ((int?)o["id"] != n)
                    throw new Exception("answers another question: " + l);
                return o;
            }
            (string text, bool bad) Any(string tool, params string[] with)
            {
                var a = new JsonObject();
                foreach (var w in with)
                    a[w[..w.IndexOf('=')]] = w[(w.IndexOf('=') + 1)..];
                var r = Send("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = a })["result"];
                return ((string)r["content"][0]["text"], (bool)r["isError"]);
            }
            string Do(string tool, params string[] with)
            {
                var (t, bad) = Any(tool, with);
                return bad ? "ERROR " + t : t;
            }
            bool Until(Func<bool> f, int ms = 4000)
            {
                var c = Stopwatch.StartNew();
                while (!f())
                {
                    if (c.ElapsedMilliseconds > ms)
                        return false;
                    Thread.Sleep(20);
                }
                return true;
            }
            void Is(string what, string said, params string[] has) => Check(what, !said.StartsWith("ERROR") && has.All(h => Regex.IsMatch(said, h)), said.Length > 700 ? said[..700] : said);
            void Wrong(string what, string has, string tool, params string[] with)
            {
                var (t, bad) = Any(tool, with);
                Check(what, bad && Regex.IsMatch(t, has), t);
            }
            try
            {
                var hi = Send("initialize", new JsonObject { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonObject(), ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" } })["result"];
                Check("it introduces itself", (string)hi["serverInfo"]["name"] == "pcengine" && (string)hi["protocolVersion"] == "2025-06-18" && ((string)hi["instructions"]).Length > 200);
                ai.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
                var tools = Send("tools/list", new JsonObject())["result"]["tools"].AsArray();
                Check("its tools", tools.Count == AiTools.All.Length && tools.All(t => (string)t["inputSchema"]["type"] == "object" && ((string)t["description"]).Length > 20), $"{tools.Count}, {tools.ToJsonString().Length} characters");
                Check("an unknown method is refused", (int)Send("resources/list", new JsonObject())["error"]["code"] == -32601);
                Check("an unknown tool too", Send("tools/call", new JsonObject { ["name"] = "fly" })["error"] != null);
                Wrong("nothing works without a game", "No game is attached", "search", "value=5");
                Is("programs are listed", Do("games", "find=" + Process.GetCurrentProcess().ProcessName), "PCEngine");
                Wrong("a stray word is told", "doesn't take \"nam\"", "class", "nam=x");

                using (var g = Run(Path.Combine(dir, x64 ? "Practice64.exe" : "Practice32.exe"), "--quiet"))
                    try
                    {
                        string[] now = g.StandardOutput.ReadLine().Split(' ');
                        void Play(string c)
                        {
                            g.StandardInput.WriteLine(c);
                            g.StandardInput.Flush();
                            now = g.StandardOutput.ReadLine().Split(' ');
                        }
                        var pl = now[1].ToUpperInvariant();
                        string Off(int a, int b) => pl + "+" + (x64 ? a : b).ToString("X");
                        var hp = Off(12, 8);
                        Is("a game opens", Do("attach", "game=" + g.Id), x64 ? "64-bit" : "32-bit", @"Engine: C\+\+");
                        Is("a search", Do("search", "value=100"), "places");
                        Play("h18");
                        Is("and again, narrower", Do("search", "value=82"), $"{pl[^4..]}|{(Convert.ToInt64(pl, 16) + (x64 ? 12 : 8)):X}", "float  82");
                        Is("a step back", Do("search", "step=undo"), "places");
                        Is("cleared", Do("search", "step=clear"), "cleared");
                        string cur = x64 ? "float_C" : "float_8", most = x64 ? "float_10" : "float_C";
                        string way = @"hold\(""Practice\d\d.exe\+[0-9A-F]+ > [48] > 0"", ";
                        Is("which one is you, and your health by what it does", Do("cheats", "again=true", "find=stays full"), $@"Stay alive: You: [\d.]+ of 100 at \+[0-9A-F]+ stays full   {way}""{cur}"", ""{most}""\)");
                        Is("the others' too", Do("cheats", "find=capped"), $@"limit\(""Entity"", ""{cur}"", 1, ""others""\)");
                        var mine = Regex.Match(Do("cheats", "find=stays full"), @"""(Practice[^""]+)""").Groups[1].Value;
                        Is("held by its place", Do("cheats", "do=make", "name=Shape", $"line=hold(\"{mine}\", \"{cur}\", \"{most}\")"), "Shape is on");
                        Play("h30");
                        Thread.Sleep(400);
                        Is("and full again", Do("read", "at=" + hp, "type=float"), "^100$");
                        Do("cheats", "do=remove", "name=Shape");
                        Do("write", "at=" + hp, "type=float", "value=82");
                        Play("g83");
                        Is("one search finds what is yours", Do("search", "step=new", "value=" + now[4], "type=int"), $@"places, .*\n[0-9A-F]+  int  {now[4]}  Player \+[0-9A-F]+  yours: Practice");
                        Do("search", "step=clear");
                        string foe = Regex.Match(Do("lua", "text=print(hex(objects('Enemy')[1].at))"), "[0-9A-F]+").Value, its = foe + "+" + (x64 ? "C" : "8");
                        Is("others are capped, you are not", Do("cheats", "do=make", "name=Weak", $"line=limit(\"Entity\", \"{cur}\", 1, \"others\")") + Do("lua", $"text=sleep(400) print(read('{its}','float'), read('{hp}','float'))"), @"^Weak is on\.\s*1\t82");
                        Do("cheats", "do=remove", "name=Weak");
                        Do("write", "at=" + its, "type=float", "value=50");
                        Do("cheats", "do=make", "name=Hard", $"line=harm(\"Entity\", \"{cur}\", 3, 0.5)");
                        Is("what others lose counts three times, what you lose half", Do("lua", $"text=sleep(400) write('{its}',45,'float') write('{hp}',72,'float') sleep(200) print(read('{its}','float'), read('{hp}','float'))"), @"^35\t77");
                        Do("cheats", "do=remove", "name=Hard");
                        Do("write", "at=" + hp, "type=float", "value=82");
                        string at = Regex.Match(Do("cheats", "find=stood"), @"back\(""[^""]+"", ""float_([0-9A-F]+)""").Groups[1].Value;
                        Check("where you stand is found", at == (x64 ? "14" : "10"), at);
                        Do("cheats", "do=make", "name=Spot", $"line=spot(\"{mine}\", \"float_{at}\")");
                        Is("you are raised", Do("cheats", "do=make", "name=Up", $"line=add(\"{mine}\", \"float_{at}\", 3)") + Do("read", $"at={pl}+{at}", "type=float"), @"^Up is done\.123$");
                        Do("cheats", "do=make", "name=Up", $"line=add(\"{mine}\", \"float_{at}\", 3)");
                        Is("again, and back", Do("read", $"at={pl}+{at}", "type=float") + " " + Do("cheats", "do=make", "name=Back", $"line=back(\"{mine}\", \"float_{at}\")") + " " + Do("read", $"at={pl}+{at}", "type=float"), @"^126 Back is done\. 120$");
                        foreach (var nm in new[] { "Spot", "Up", "Back" })
                            Do("cheats", "do=remove", "name=" + nm);
                        {
                            var lore = Lore.Parse("# x\ngame A B\nexe ab\nclass C::D\n1C int Health\n20 int MaxHealth\nswitches S\nat 80 3D ?? 00 | 2 | 7\nF bool Fly");
                            Check("a known game is read", lore.Count == 1 && lore[0].Exes.Single() == "ab" && lore[0].Parts.Count == 2 && lore[0].Parts[0].Fields[0] is { Offset: 0x1C, Kind: Kind.Int32, Name: "Health" } && lore[0].Parts[1] is { Fixed: true, At: 2, Length: 7 });
                            bool bad = false;
                            try
                            {
                                Lore.Parse("game A\nclass B\nzz int X");
                            }
                            catch (FormatException) { bad = true; }
                            Check("and a slip in one is told", bad);
                            Check("those that come with PCEngine are whole", Lore.All.Count >= 4 && Lore.All.All(l => l.Exes.Length > 0 && l.Parts.Count + l.Deeds.Count > 0 && l.Parts.All(q => q.Fields.Count > 0 && q.Sign != "") && l.Deeds.All(d => AiTools.LuaCheck(d.Line) == null)) && Lore.Of("EldenRing.exe") != null);
                        }
                        Is("a value is read", Do("read", "at=" + hp, "type=float"), "^82$");
                        Is("bytes are shown", Do("read", "at=" + pl), "([0-9A-F]{2} ){8}");
                        Is("a value is written", Do("write", "at=" + hp, "type=float", "value=64"), "82 -> 64");
                        Is("taken back", Do("values", "do=undo"), "before the change");
                        Is("it is what it was", Do("read", "at=" + hp, "type=float"), "^82$");
                        Is("written again", Do("values", "do=redo"), "after the change");
                        Is("nothing left to redo", Do("values", "do=redo"), "nothing to do again");
                        Do("memory", "do=mark");
                        Play("b32");
                        Is("new memory", Do("memory", "do=new"), "3\\d(\\.\\d)? MB new", "32 MB  Heap");
                        Do("memory", "do=mark");
                        Play("b0");
                        Is("given back", Do("memory", "do=new"), "3\\d(\\.\\d)? MB given back");
                        Until(() => Do("memory", "do=usage") != "Not measured yet.", 5000);
                        Is("over time", Do("memory", "do=usage"), "MB|KB");
                        Is("cameras", Do("camera", "do=find"), "world to screen, camera at 120, 150, 60");
                        Play("y75");
                        Is("after turning", Do("camera", "do=turned"), "world to screen, camera at 120, 150, 60");
                        Is("on the screen", Do("camera", "do=screen", "place=130, 190, 45"), "% across");
                        Play("y30");
                        Is("known code", Do("known_code"), "Random: .*C library", "C's rand\\(\\)");
                        Is("notes are written", Do("notes", "add=health is at 1A20"), "Written");
                        Is("and read", Do("notes"), "health is at 1A20");
                        Check("and saved", Until(() => Directory.Exists(Path.Combine(data, "games")) && Directory.GetFiles(Path.Combine(data, "games"), "*.notes.txt").Length == 1, 5000));
                        Do("values", "do=keep", "at=" + hp, "type=float", "name=Hp");
                        Thread.Sleep(200);
                        Play("h3");
                        Thread.Sleep(200);
                        Is("its timeline", Do("timeline", "name=Hp"), "Hp: 61 now, 61 to 64, 2 changes: .*: 64, .*: 61");
                        Play("h-3");
                        Do("values", "do=drop", "name=Hp");
                        Play("h0");
                        Check("and the game has it", now[2] == "64", now[2]);
                        Wrong("without a type it asks", "type", "write", "at=" + hp, "value=1");
                        Wrong("nonsense isn't written", "isn't a value", "write", "at=" + hp, "type=float", "value=many");
                        Is("a value is kept", Do("values", "do=keep", "at=" + hp, "type=float", "name=Health", "hold=true"), "Health = 64, held");
                        Play("h9");
                        Thread.Sleep(150);
                        Play("h0");
                        Check("and held", now[2] == "64", now[2]);
                        Is("it is listed", Do("values"), "Health = 64  HELD");
                        Check("and gets an address that lasts", Until(() => Regex.IsMatch(Do("values"), @"Health = 64.*Practice\d\d.exe\+[0-9A-F]+ > ")), Do("values"));
                        Do("values", "do=release", "name=Health");
                        Play("h4");
                        Is("and let go", Do("read", "at=Health", "type=float"), "^60$");
                        Is("the object", Do("object", "at=" + pl), "^Player @", "60  \\(float\\)", "\"Hero\"");
                        Is("the living ones", Do("objects", "class=Enemy"), "(?s)(Enemy|[0-9A-F]{6,}).*\n.*\n.*\n");
                        using (var quit = new CancellationTokenSource())
                        {
                            var play = Task.Run(() => { while (!quit.IsCancellationRequested) { Play("h1"); Thread.Sleep(20); } });
                            var seen = Do("watch", "at=" + hp, "ms=700");
                            quit.Cancel();
                            play.Wait();
                            Is("who writes it", seen, "HurtEntity", @"\d+x");
                        }
                        // from a number to a cheat, with nothing known about the game
                        using (var quit = new CancellationTokenSource())
                        {
                            Do("values", "do=release", "name=Health");
                            var gate = new object();
                            void Now(string c)
                            {
                                lock (gate)
                                    Play(c);
                            }
                            string Busy(string what, params string[] with)
                            {
                                using var stop = new CancellationTokenSource();
                                var play = Task.Run(() => { while (!stop.IsCancellationRequested) { Now(what); Thread.Sleep(25); } });
                                var o = Do("cheats", with);
                                stop.Cancel();
                                play.Wait();
                                return o;
                            }
                            Do("write", "at=" + hp, "type=float", "value=100");
                            Wrong("nothing to do", "Say what should change", "cheats", "do=steer", "name=Q", "at=" + hp, "type=float");
                            Wrong("nothing happens", "Nothing changed it in 1 seconds", "cheats", "do=steer", "name=Q", "at=" + hp, "type=float", "lose=0", "seconds=1");
                            Is("a cheat from the place of a number", Busy("h1", "do=steer", "name=Iron", "at=" + hp, "type=float", "lose=0", "others_lose=10", "seconds=5"), "Iron is on. It sits in 1 place", @"steer\{""Iron value"", lose=0, others_lose=10, at=\{", "HurtEntity");
                            Do("write", "at=" + hp, "type=float", "value=100");
                            Now("h30");
                            Check("you lose nothing", now[2] == "100", now[2]);
                            Now("h-10");
                            Check("you may gain", now[2] == "110", now[2]);
                            string All(string then) => Do("lua", "text=local n=0 for _,e in ipairs(objects('Enemy')) do " + then.Replace("HP", "e.at+" + (x64 ? 12 : 8) + ",'float'") + " end print(n)").Trim();
                            All("write(e.at+" + (x64 ? 12 : 8) + ",1000,'float')");
                            Now("k72");
                            Check("H hurts you, not them", All("n=n+read(HP)") == "4000");
                            Now("k32");
                            var left = All("n=n+read(HP)");
                            Check("one shot counts ten times for them", left == "3880", left);
                            Wrong("two can't decide about one number", "Another cheat already decides", "cheats", "do=make", "name=Two", "line=steer{\"Iron value\", gain=2}");
                            Wrong("a wrong word", "steer has no loose", "cheats", "do=make", "name=Two", "line=steer{\"Iron value\", loose=2}");
                            Do("cheats", "do=off", "name=Iron");
                            Now("h30");
                            Check("off, all is as ever", now[2] == "80", now[2]);
                            Is("on again, it finds its place by itself", Do("cheats", "do=on", "name=Iron"), "Iron is on");
                            Now("h30");
                            Check("and works", now[2] == "80", now[2]);
                            Do("cheats", "do=remove", "name=Iron");
                            Is("without the code", Do("cheats", "do=steer", "name=Half", "at=Iron value", "lose=0.5", "seconds=0"), "Half is on. It looks at the number");
                            Thread.Sleep(150);
                            Now("h40");
                            Thread.Sleep(250);
                            Now("h0");
                            Check("half is given back", now[2] == "60", now[2]);
                            Do("cheats", "do=remove", "name=Half");
                            Wrong("others need the code", "only the code", "cheats", "do=steer", "name=Q", "at=Iron value", "others_lose=5", "seconds=0");
                            Do("values", "do=drop", "name=Iron value");
                            All("write(e.at+" + (x64 ? 12 : 8) + ",60,'float')");
                            Do("write", "at=" + hp, "type=float", "value=64");
                            Now("h0");
                        }
                        Is("a function by name", Do("functions", "find=hurt"), "HurtEntity");
                        Is("as pseudocode", Do("pseudocode", "at=HurtEntity"), "HurtEntity", "\\{");
                        Is("as instructions", Do("code", "at=HurtEntity"), "ret|jmp");
                        Is("who calls it", Do("refs", "at=HurtEntity"), "[1-9]\\d* uses", "call|jmp");
                        Is("the call graph", Do("calls", "at=HurtEntity"), "callers", "calls \\d+");
                        Is("the way between two functions", Do("calls", "at=HurtEntity", "to=HurtEntity"), ".");
                        Is("a line of code", Do("find_code", "text=[*+0xC]", "max=5"), "\\d+ places", "0xC");
                        Is("a number in the code", Do("find_code", "number=30"), "places");
                        Wrong("a wrong pattern", "two signs", "find_code", "bytes=4");
                        Is("imports", Do("imports", "find=memory"), "VirtualAlloc.*Memory", "\\.text");
                        Is("a text", Do("strings", "find=Health %d"), "\"Health %d\"");
                        Is("a pattern", Do("signature", "at=HurtEntity"), "^[0-9A-F? ]+$");
                        Play("h0");
                        var before = now[2];
                        Is("a function does nothing", Do("patch", "at=HurtEntity", "code=ret"), "ret");
                        Play("h5");
                        Check("and the game feels it", now[2] == before, now[2] + " " + before);
                        Is("the change is known", Do("status"), "Code changed: AI change");
                        Is("and undone", Do("patch", "do=undo", "at=HurtEntity"), "1 put back");
                        Play("h5");
                        Check("and works again", now[2] != before, now[2]);
                        Do("patch", "at=HurtEntity", "code=ret");
                        Is("the last change is taken back, code as well", Do("values", "do=undo"), "code is as it was");
                        Is("and is really gone", Do("patch", "do=undo", "at=HurtEntity"), "0 put back|[Nn]othing");
                        Is("made again", Do("values", "do=redo"), "Changed again");
                        Is("and put back by hand", Do("patch", "do=undo", "at=HurtEntity"), "1 put back");
                        Is("is not taken back twice", Do("values", "do=undo"), "^(?!.*code is as it was)");
                        Do("values", "do=redo"); // that was an older value
                        Play("h0");
                        Wrong("bad assembler is told", ".", "patch", "at=HurtEntity", "code=jump over");
                        // a change of code kept as a cheat, and a game with facts of its own in a file
                        Is("a change made", Do("patch", "at=HurtEntity", "code=ret"), "ret");
                        Is("becomes a cheat of one line", Do("patch", "do=cheat", "at=HurtEntity", "name=Unhurt"), "Unhurt is a cheat now, and on: patch\\(\"[0-9A-F? ]+\", \"C3[ 90]*\"\\)");
                        Thread.Sleep(300);
                        before = now[2];
                        Play("h5");
                        Check("which works", now[2] == before, now[2] + " " + before);
                        Is("it goes off", Do("cheats", "do=off", "name=Unhurt"), "off");
                        before = now[2];
                        Play("h1");
                        Check("and the game is itself again", now[2] != before, now[2]);
                        Is("and on again: it finds its place", Do("cheats", "do=on", "name=Unhurt"), "on");
                        before = now[2];
                        Play("h1");
                        Check("and works again", now[2] == before, now[2]);
                        Do("cheats", "do=remove", "name=Unhurt");
                        Play("h1");
                        Check("until it is gone", now[2] != before, now[2]);
                        Wrong("code the game hasn't", "no such code", "cheats", "do=make", "name=F", "line=patch(\"DE AD BE EF 01 02 03 04 05\", \"90\")");
                        Wrong("a place without bytes in a game PCEngine doesn't know", "Other code is there", "cheats", "do=make", "name=F", "line=patch(\"+1000\", \"90\")");
                        Wrong("no bytes at all", "look like", "cheats", "do=make", "name=F", "line=patch(\"hello\", \"90\")");
                        if (x64)
                        {
                            Play("h0");
                            var shots = now[3];
                            Is("a setting left from the making of the game", Do("cheats", "do=make", "name=Free", "line=setting(\"g_countShots\", 0)"), "Free is on");
                            Play("f");
                            Check("is used by it", now[3] == shots, now[3]);
                            Do("cheats", "do=remove", "name=Free");
                            Play("f");
                            Check("and goes back", now[3] != shots, now[3]);
                            Wrong("one it hasn't", "no setting g_x", "cheats", "do=make", "name=Free", "line=setting(\"g_x\", 1)");
                        }
                        var main = Convert.ToInt64(Regex.Match(Do("status"), " at ([0-9A-F]+)").Groups[1].Value, 16);
                        string Far(string hex) => (Convert.ToInt64(hex, 16) - main).ToString("X");
                        var pe = File.ReadAllBytes(Path.Combine(dir, x64 ? "Practice64.exe" : "Practice32.exe"));
                        var stamp = BitConverter.ToUInt32(pe, BitConverter.ToInt32(pe, 0x3C) + 8).ToString("X");
                        string hurt = Regex.Match(Do("lua", "text=print(hex('HurtEntity'))"), "[0-9A-F]+").Value, purse = Regex.Match(Do("search", "step=new", "value=" + now[4], "type=int"), @"Player \+([0-9A-F]+)").Groups[1].Value;
                        Directory.CreateDirectory(Path.Combine(data, "known"));
                        var file = Path.Combine(data, "known", "practice.txt");
                        string Facts(string st) => $"game Practice\nexe Other | Practice{(x64 ? 64 : 32)}\nstamp {st}\nobject You\nat +{Far(now[0])}\nway {(x64 ? 8 : 4)} > 0\n{(x64 ? "C" : "8")} float Health\n{(x64 ? "10" : "C")} float MaxHealth\n{purse} int Gold\n{(x64 ? "20" : "1C")}:0 bool Odd\ncheat Stay alive | Nothing hurts | patch(\"+{Far(hurt)}\", \"C3\") | The function that hurts ends at once.\ncheat Never run out | Gold in line | hold(\"{{You}}\", \"Gold\", 777) | Kept.\ncheat Never run out | Not here | patch(\"DE AD BE EF 01 02 03 04 05\", \"90\") | Another version.";
                        Do("detach");
                        File.WriteAllText(file, Facts(stamp));
                        Do("attach", "game=" + g.Id);
                        var known = Do("cheats", "max=99");
                        Is("what a file says about a game is offered", known, $"Nothing hurts   patch", $"Gold in line   hold\\(\"Practice\\d+.exe\\+{Far(now[0])} > {(x64 ? 8 : 4)} > 0\", \"Gold\", 777\\)", "Health stays full", "5\u00D7 the gold", "More gold", "Odd");
                        Check("what isn't in this version is not", !known.Contains("Not here"));
                        Is("a patch at a known place", Do("cheats", "do=make", "name=N", $"line=patch(\"+{Far(hurt)}\", \"C3\")"), "N is on");
                        before = now[2];
                        Play("h1");
                        Check("works", now[2] == before, now[2]);
                        Do("cheats", "do=remove", "name=N");
                        // the same, checked: with the game coming by and without
                        Is("a patch the game doesn't run waits", Do("cheats", "do=prove", $"line=patch(\"+{Far(hurt)}\", \"C3\")", "seconds=1"), "^Waiting for the game: ", "code is as it was");
                        string Hurting(string line)
                        {
                            bool stop = false;
                            var game = System.Threading.Tasks.Task.Run(() =>
                            {
                                while (!Volatile.Read(ref stop))
                                {
                                    Play("h1");
                                    Thread.Sleep(40);
                                }
                            });
                            try
                            {
                                return Do("cheats", "do=prove", "line=" + line);
                            }
                            finally { Volatile.Write(ref stop, true); game.Wait(); }
                        }
                        Is("a patch the game runs works", Hurting($"patch(\"+{Far(hurt)}\", \"C3\")"), "^Works: ", "The changed code ran ", "code is as it was");
                        before = now[2];
                        Play("h1");
                        Check("and is gone again", now[2] != before, now[2]);
                        Do("write", "at=" + now[1] + "+" + (x64 ? "C" : "8"), "type=float", "value=100");
                        Is("health held in a game without names", Hurting($"hold(\"{Regex.Match(known, "(Practice\\d+.exe[^\"]+)\", \"Health\"").Groups[1].Value}\", \"Health\", 100)"), "^Works: ", "changed it");
                        using (var here = Proc.Open(g))
                        {
                            // one that doesn't go back must be told, whoever is to blame
                            var pr = new Proof();
                            var hf = new Field { Name = "Health", Kind = Kind.Float };
                            long there = Convert.ToInt64(now[1], 16) + (x64 ? 12 : 8);
                            here.Write(there, 55f);
                            pr.Turn();
                            pr.May(there, hf, 80, 55, false);
                            pr.Returned(there, 80);
                            Check("a number that stays though it should go back", pr.Left(here) == (0, 0, 1), pr.Left(here).ToString());
                            here.Write(there, 80f);
                            Check("and one that went back", pr.Left(here) == (1, 0, 0), pr.Left(here).ToString());
                        }
                        var had = now[4];
                        Do("cheats", "do=make", "name=N", "line=" + Regex.Match(known, "hold\\(\"[^\"]+\", \"Gold\", 777\\)").Value);
                        Thread.Sleep(300);
                        Play("h0");
                        Check("and a value on the way to you", now[4] == "777", now[4]);
                        Do("cheats", "do=remove", "name=N");
                        Thread.Sleep(200);
                        Play("h0");
                        Check("the game never touched it, so it goes back", now[4] == had, $"{had} {now[4]}");
                        Do("write", $"at={now[1]}+{purse}", "type=int", "value=777");
                        Is("the object has its names", Do("object", "at=" + now[1]), "Health", "Gold");
                        Is("and the search says so", Do("search", "step=new", "value=777", "type=int"), "yours");
                        Do("search", "step=clear");
                        Do("detach");
                        File.WriteAllText(file, Facts("1"));
                        Do("attach", "game=" + g.Id);
                        Check("facts about another version are left alone", !Do("cheats", "max=99").Contains("Nothing hurts"));
                        Do("detach");
                        File.WriteAllText(file, "game X\nnonsense");
                        Is("a file with a slip in it does no harm", Do("attach", "game=" + g.Id), "Engine: C");
                        File.Delete(file);
                        // Lua
                        Play("h0");
                        int O(int a, int b) => x64 ? a : b;
                        string T(string s) => "text=" + s.Replace("PL", "0x" + pl).Replace("HP", O(12, 8) + "");
                        Is("Lua counts", Do("lua", "text=local n=0 for i=1,1000 do n=n+i end print(n, hex(255), #objects('Enemy'))"), @"^500500\tFF\t4$");
                        Is("reads and writes", Do("lua", T("local p=object(PL) print(p.class, p.at==PL, p==object('g_world') or objects('Player')[1]==p) write(PL+HP,55.5,'float') print(read(PL+HP,'float'), read('Health'))")), @"^Player\ttrue\ttrue\s+55.5\t55.5$");
                        Is("and uses the other tools", Do("lua", "text=local t=pc.functions{find='hurt'} print(t:match('HurtEntity'))"), "^HurtEntity$");
                        Wrong("a mistake has its line", "Line 2: .*g_nowhere", "lua", "text=print(1)\nread('g_nowhere')");
                        Wrong("one of grammar too", "^Line 1: ", "lua", "text=for x do");
                        Is("and can be caught", Do("lua", "text=local ok,e=pcall(read, 'g_nowhere') print(ok, #e>5)"), @"^false\ttrue$");
                        Wrong("a number that doesn't fit is refused", "doesn't fit", "lua", T("write(PL+HP,300,'byte')"));
                        var spent = Stopwatch.StartNew();
                        Wrong("one without end is stopped", "Stopped after 1 seconds", "lua", "seconds=1", "text=while true do end");
                        Check("in time", spent.ElapsedMilliseconds < 2500, spent.ElapsedMilliseconds + " ms");
                        Is("no files, no programs", Do("lua", "text=print(io, os.execute, os.remove, loadfile, dofile, require)"), @"^nil(\tnil){5}$");
                        Is("one keeps running", Do("script", "do=write", "name=Heal", "lua=true", "on=true", T("text=function off() write(PL+HP,41,'float') print('bye') end\nprint('here')\nevery(20, function() if read(PL+HP,'float')<90 then write(PL+HP,100,'float') end end)").Replace("text=text=", "text=")), "Heal runs");
                        Play("h30");
                        Thread.Sleep(150);
                        Play("h0");
                        Check("and heals", now[2] == "100", now[2]);
                        Is("it is listed as on", Do("script"), @"Heal  \(on\)");
                        Is("what it printed", Do("script", "do=output", "name=Heal"), "^here$");
                        Is("switched off", Do("script", "do=off", "name=Heal"), "off");
                        Check("it cleans up after itself", Until(() => Do("script", "do=output", "name=Heal").Contains("bye")));
                        Play("h1");
                        Thread.Sleep(80);
                        Play("h0");
                        Check("and is gone", now[2] == "40", now[2]);
                        Wrong("its mistakes are told", "Line 1", "script", "do=write", "name=Bad", "lua=true", "text=x = = 1");
                        Do("script", "do=remove", "name=Heal");
                        Do("write", "at=" + hp, "type=float", "value=90");
                        Play("h0");
                        Is("a script", Do("script", "do=write", "name=God", "on=true", "text=[ENABLE]\ndefine(H,HurtEntity)\nH:\n  ret\n[DISABLE]\n"), "God is on");
                        before = now[2];
                        Play("h5");
                        Check("it works", now[2] == before, now[2]);
                        Is("off again", Do("script", "do=off", "name=God"), "off");
                        Is("a hook is written", Do("script", "do=hook", "at=HurtEntity"), "alloc\\(newmem", "// your code here");
                        Is("a name", Do("name", "at=HurtEntity", "name=Ouch", "comment=takes life"), "Ouch", "takes life");
                        Is("is used", Do("code", "at=Ouch", "count=2"), "; takes life");
                        var hit = Task.Run(() => { Thread.Sleep(300); Play("h1"); });
                        Is("it stops", Do("debug", "do=stop", "at=Ouch"), "PAUSED at .*Ouch", x64 ? "(?i)rcx=" : "(?i)esp=");
                        Is("a step", Do("debug", "do=over"), "PAUSED at .*Ouch\\+");
                        Is("where it came from", Do("debug", "do=stack"), "\n");
                        Is("it goes on", Do("debug", "do=run"), "Running");
                        Check("and so does the game", hit.Wait(3000));
                        Is("no breakpoints left", Do("debug", "do=remove"), "1 removed");
                        Play("h1");
                        Is("ways that last", Do("pointer_paths", "at=" + hp, "depth=2"), "g_world|Practice");
                        Is("it lets go", Do("detach"), "Let go");
                        Play("h1");
                    }
                    finally { try { g.Kill(); } catch (InvalidOperationException) { } }

                using (var g = Run(Path.GetFullPath(Path.Combine(dir, "..", "practice", "net8.0" + (x64 ? "-x64" : "-x86"), "PracticeNet.exe")), ""))
                    try
                    {
                        g.StandardOutput.ReadLine();
                        string Play(string c)
                        {
                            g.StandardInput.WriteLine(c);
                            g.StandardInput.Flush();
                            return g.StandardOutput.ReadLine();
                        }
                        Is("a .NET game opens", Do("attach", "game=" + g.Id), "Engine: .*NET", "classes");
                        Is("its classes", Do("classes", "find=arena"), "Arena.Player : Arena.Body");
                        Is("one of them", Do("class", "name=Arena.Player"), "Gold: .*(double|Double)", "static Deaths.* = 2", "Hurt\\(int amount, float weak\\)");
                        Is("fields by name", Do("read", "at=Arena.Player.Current.Target.Name"), "Slime");
                        Is("an object by name", Do("object", "at=Arena.Player.Current"), "Health = 100", "Mood = Calm", "Target = ");
                        Is("a field is named by its name", Do("name", "at=Arena.Player.Current.Gold", "name=Purse"), "Purse");
                        Is("written by name", Do("write", "at=Arena.Player.Current.Mood", "value=Asleep"), "Calm -> Asleep");
                        // what lies in lists is found again by what it is called there, whatever the order
                        var lists = new[] { ("64101", "weapons[Sword].ammo"), ("64102", "weapons[Bow].ammo"), ("64103", "slots[Rope].count"), ("64104", "slots[Bow].count"), ("64105", "mixed[Potion].left"), ("64106", "mixed[2].nails"), ("64107", "many[Rope]") };
                        foreach (var (num, way) in lists)
                        {
                            var at = Do("search", "step=new", "value=" + num, "type=int").Split('\n').Select(l => Regex.Match(l, @"^\s*([0-9A-F]{6,}).*\b" + num)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
                            Do("values", "do=keep", "at=" + at, "type=int", "name=L" + num);
                            Check("in a list: " + way, Until(() => Do("values").Contains("@Arena.Backpack.Mine." + way)), Do("values"));
                        }
                        Play("shuffle");
                        Check("each found again in another order", Until(() => lists.Where(l => l.Item1 != "64106").All(l => Do("read", "at=Arena.Backpack.Mine." + l.Item2).Contains("= " + l.Item1) && Do("values").Contains($"L{l.Item1} = {l.Item1} "))), Do("values"));
                        foreach (var (num, _) in lists)
                            Do("values", "do=drop", "name=L" + num);
                        Is("a function is called", Do("call", "function=Arena.Player.Hurt", "with=20;1.5"), "^27$");
                        Is("read as pseudocode", Do("pseudocode", "at=Arena.Player.Hurt"), "Hurt", "Shielded");
                        Is("fields, yes and no, texts", Do("lua", "text=local p = object('Arena.Player.Current') p.Shielded = true print(p:Hurt(20, 1.5), p.Shielded) p.Shielded = false p.Health = 80 print(p:Hurt(20, 1.5), p.Health, p.Name, p.Target.Name) for _, e in ipairs(objects('Arena.Enemy')) do e.Health = 5 end print(p.Target.Health)"), @"^0\ttrue\s+27\t53\tHero\tSlime\s+5$");
                        Wrong("a wrong field in Lua", "Line 1: .*no field Helth", "lua", "text=print(object('Arena.Player.Current').Helth)");
                        Do("write", "at=Arena.Player.Current.Health", "value=100");
                        Is("properties read like fields", Do("lua", "text=local p=object('Arena.Player.Current') print(p.Depth, p.Rival, p.Rival.Name, p.Motto, p:ToString()) p.Depth=70 print(p.Depth, p.layers) p.Depth=40"), @"^40\tArena.Enemy [0-9A-F]+\tSlime\ton Hero\tArena.Player\s+70\t7$");
                        Wrong("one that can't be set says so", "Rival", "lua", "text=object('Arena.Player.Current').Rival=nil");
                        Wrong("and one there isn't", "has no field Nope", "lua", "text=print(object('Arena.Player.Current').Nope)");
                        Is("ready cheats", Do("cheats"), "always\\(\"Arena.Player.Hurt\", 0\\)", "hold\\(\"Arena.Player\", \"Health\"\\)   \\(1 now\\)", "gain\\(\"Arena.Player\", \"Gold\", 5\\)", "limit\\(\"Arena.RangeStat\\[id=Health without Flasks\\]\", \"current\", 1\\)");
                        Is("and other ways to do the same", Do("cheats", "find=health"), "limit\\(\"Arena.Enemy\", \"Health\", 1\\)", "hold\\(\"Arena.Body\", \"Health\"\\)   \\([2-9]");
                        string Now(string s) => Do("lua", "text=local p = object('Arena.Player.Current') " + s);
                        Now("p.Health = 90");
                        Do("write", "at=Arena.Player.Current.Shielded", "value=0");
                        Do("cheats", "do=make", "name=Shield", "line=hold(\"Arena.Player\", \"Shielded\", true)");
                        Is("a switch is held on", Now("sleep(200) print(p.Shielded)"), "^(1|true)");
                        Now("p.Mood = 1");
                        Do("cheats", "do=make", "name=Pick", "line=hold(\"Arena.Player\", \"Mood\", \"angry\")");
                        Is("a choice is held by its name", Now("sleep(200) print(p.Mood)"), "^(7|Angry)");
                        Do("cheats", "do=off", "name=Pick");
                        Do("cheats", "do=remove", "name=Pick");
                        Is("and goes back as well", Now("sleep(100) print(p.Mood)"), "^(1|Calm)");
                        Wrong("what it can't be is told", "Calm, Angry, Asleep", "cheats", "do=make", "name=Pick", "line=hold(\"Arena.Player\", \"Mood\", \"Bored\")");
                        Do("cheats", "do=off", "name=Shield");
                        Do("cheats", "do=remove", "name=Shield");
                        Is("and goes back", Now("sleep(100) print(p.Shielded)"), "^(0|false)");
                        Is("a class stands for its first object", Do("object", "at=Arena.Player"), "Health");
                        foreach (var (nm, l) in new[] { ("A", "hold(\"Arena.Player\", \"Health\", 100)"), ("B", "gain(\"Arena.Player\", \"Gold\", 5)"), ("C", "limit(\"Arena.Enemy\", \"Health\", 1)"), ("D", "times(\"Arena.Player\", \"Speed\", 2)"), ("E", "always(\"Arena.Player.Hurt\", 0)") })
                            Is("cheat " + l, Do("cheats", "do=make", "name=" + nm, "line=" + l), nm + " is on");
                        Is("they do it", Now("p.Gold = 100 sleep(300) p.Gold = 110 p.Health = 40 sleep(400) print(p.Health, p.Gold, p.Target.Health, p.Speed, p:Hurt(20, 1.5))"), @"^100\s+(150|\d+)\s+1\s+9\s+0");
                        foreach (var nm in "ABCDE")
                            Do("cheats", "do=remove", "name=" + nm);
                        Is("and are gone again", Now("sleep(200) p.Health = 80 sleep(200) print(p.Health, p.Speed, p:Hurt(20, 1.5))"), @"^80\s+4.5\s+27");
                        // whether a cheat really does something: a script plays the game meanwhile
                        void Foe(string what) => Do("script", "do=write", "name=Game", "lua=true", "on=true", "text=local p = object('Arena.Player.Current')\nevery(60, function() " + what + " end)");
                        void Rest() => Do("cheats", "do=remove", "name=Game");
                        Now("p.Health = 100 p.Speed = 4.5 p.Shielded = false");
                        Is("changed code nobody comes by waits", Do("cheats", "do=prove", "line=always(\"Arena.Player.Hurt\", 0)", "seconds=1"), "^Waiting for the game: This line", "code is as it was");
                        Is("a switch is set, and goes back", Do("cheats", "do=prove", "line=hold(\"Arena.Player\", \"Shielded\", true)", "seconds=1"), "^Set: ", "the number went back");
                        Is("nobody to work on", Do("cheats", "do=prove", "line=hold(\"Arena.Boss\", \"Health\", 1)", "seconds=1"), "^Nothing there yet: ");
                        Foe("p:Hurt(1, 5)");
                        Is("changed code that runs works", Do("cheats", "do=prove", "line=always(\"Arena.Player.Hurt\", 0)"), "^Works: .*\\n.*asked \\w+.*code is as it was");
                        if (x64)
                            Is("so does more damage", Do("cheats", "do=prove", "line=damage(\"Arena.Player.Hurt\", 0)"), "^Works: .*\\n.*was hit.*code is as it was");
                        Is("and health that is held", Do("cheats", "do=prove", "line=hold(\"Arena.Player\", \"Health\", 100)"), "^Works: .*\\n.*changed it.*keeps what it has now");
                        Is("nothing of it is kept", Do("script"), "^(?!.*This line)");
                        Do("cheats", "do=make", "name=Full", "line=hold(\"Arena.Player\", \"Health\", 100)");
                        Is("a saved one by its name", Do("cheats", "do=prove", "name=Full"), "^Works: Full");
                        Is("is on again afterwards", Do("script"), "Full.*on");
                        Is("or all of them", Do("cheats", "do=prove"), "Works: Full");
                        Do("cheats", "do=remove", "name=Full");
                        Is("ready ones by a word", Do("cheats", "do=prove", "find=health", "seconds=1"), "^[1-9] of [2-8] work", "Works: ");
                        Rest();
                        Foe("p:GetMoveSpeed(false)");
                        Is("a number the game only reads is in use", Do("cheats", "do=prove", "line=times(\"Arena.Player\", \"Speed\", 2)"), "^In use: .*\\n.*has read it.*went back");
                        Is("an answer that is multiplied", Do("cheats", "do=prove", "line=times(\"Arena.Player.GetMoveSpeed\", 2)"), "^Works: .*\\n.*got your number.*code is as it was");
                        Rest();
                        Do("script", "do=write", "name=Game", "lua=true", "on=true", "text=local p = object('Arena.Player.Current')\nwhile true do p.Speed = 4.5 sleep(1) end");
                        Is("a number the game writes anew all the time is only a copy", Do("cheats", "do=prove", "line=times(\"Arena.Player\", \"Speed\", 2)"), "^Only a copy: ");
                        Rest();
                        Is("the player is as before", Now("p.Health = 80 sleep(200) print(p.Health, p.Speed, p.Shielded, p:Hurt(20, 1.5))"), @"^80\s+4.5\s+(0|false)\s+27");
                        Wrong("a check of one there isn't", "no cheat Nope", "cheats", "do=prove", "name=Nope");
                        Is("one that can't start is told", Do("cheats", "do=prove", "line=hold(\"Arena.Player\", \"Nope\")"), "^Can't start: .*\\n.*no field Nope");
                        Now("p.Health = 80");
                        Wrong("one that can't start says why", "no field Nope", "cheats", "do=make", "name=F", "line=hold(\"Arena.Player\", \"Nope\")");
                        Is("and isn't kept", Do("script"), "No scripts");
                        Now("p.Gold = 98765.25");
                        Is("a search says whose it is", Do("search", "step=new", "value=98765.25", "type=double"), @"places, .*\n[0-9A-F]+  double  98765.25  Player\.Gold");
                        Do("search", "step=clear");
                        Is("a list by number", Do("read", "at=Arena.Player.Current.Bag[1]"), "^\\W*5|= 5|: 5");
                        Is("a dictionary by name", Do("read", "at=Arena.Player.Current.Stats[Angry]"), "\\b3\\b");
                        Is("a structure in an array", Do("read", "at=Arena.Player.Current.Way[1].Room"), "\\b8\\b");
                        Is("on through an object in one", Do("read", "at=Arena.Player.Current.Pack[1].Name"), "Bat");
                        Wrong("a place that isn't there", "It goes from 0 to 1", "read", "at=Arena.Player.Current.Bag[9]");
                        Wrong("a name that isn't there", "It has Calm, Angry", "read", "at=Arena.Player.Current.Stats[Sad]");
                        Is("all it holds", Do("object", "at=Arena.Player.Current.Stats"), "It holds 2", "\\[Calm\\] 1.5", "\\[Angry\\] 3");
                        Is("an array's places by number", Do("object", "at=Arena.Player.Current.Way"), "Length = 2", "\\[0\\].X = 1", "\\[1\\].Room = 8");
                        Is("lists in Lua", Now("p.Bag[0] = 4 p.Stats.Calm = 2 print(#p.Bag, p.Bag[0], p.Bag[1], p.Stats.Calm, p.Stats.Angry, p.Pack[1].Name)"), @"^2\s+4\s+5\s+2\s+3\s+Bat");
                        Is("a cheat for a stat in a dictionary", Do("cheats", "do=make", "name=Stat", "line=hold(\"Arena.Player\", \"Stats[Calm]\", 9)"), "Stat is on");
                        Is("holds it", Now("sleep(200) print(p.Stats.Calm)"), "^9");
                        Do("cheats", "do=remove", "name=Stat");
                        Is("shared values are found", Do("cheats", "find=wallet"), "gain\\(\"Arena.Wallet\", \"coinsRef._value\", 5\\)", "act\\(\"Arena.Wallet.creditsRef.Increase\", 1000\\)", "hold\\(\"Arena.Wallet\", \"modGiant\", true\\)", "times\\(\"Arena.Wallet\", \"modPlayerSize\", 2\\)");
                        string Purse() => Do("read", "at=Arena.Wallet.Mine.coinsRef._value") + " " + Do("read", "at=Arena.Wallet.Mine.creditsRef._value.Off");
                        Do("cheats", "do=make", "name=W1", "line=add(\"Arena.Wallet\", \"coinsRef._value\", 1000)");
                        Do("cheats", "do=make", "name=W2", "line=act(\"Arena.Wallet.creditsRef.Increase\", 1000)");
                        Is("and changed where they are kept", Purse(), "1020", (0x5A5A ^ 1030) + "");
                        Wrong("a function they haven't", "no function Nothing", "cheats", "do=make", "name=W3", "line=act(\"Arena.Wallet.creditsRef.Nothing\", 1)");
                        foreach (var nm in new[] { "W1", "W2", "W3" })
                            if (Do("cheats").Contains(nm + " "))
                                Do("cheats", "do=remove", "name=" + nm);
                        Is("stats of one class by what they are", Do("cheats", "find=stat"), "hold\\(\"Arena.RangeStat\\[id=Fervour\\]\", \"current\", \"max\"\\)", "No guilt   hold\\(\"Arena.RangeStat\\[id=Guilt\\]\", \"current\", 0\\)", "Health stays full   hold\\(\"Arena.RangeStat\\[id=Health with Flasks\\]\", \"current\", \"max\"\\)", "die from one hit   limit\\(\"Arena.RangeStat\\[id=Health without Flasks\\]\", \"current\", 1\\)", "Every RangeStat stays full");
                        Do("cheats", "do=make", "name=He", "line=hold(\"Arena.RangeStat[id=Health with Flasks]\", \"current\", \"max\")");
                        Do("cheats", "do=make", "name=Hl", "line=limit(\"Arena.RangeStat[id=Health without Flasks]\", \"current\", 1)");
                        Do("cheats", "do=make", "name=Fv", "line=hold(\"Arena.RangeStat[id=Fervour]\", \"current\", \"max\")");
                        Do("cheats", "do=make", "name=Gu", "line=hold(\"Arena.RangeStat[id=Guilt]\", \"current\", 0)");
                        Is("each alone", Do("lua", "text=sleep(400) for _, s in ipairs(objects('Arena.RangeStat')) do print(s.id.Key, s.current) end"), "Fervour\\s+60", "Guilt\\s+0", "Flasks\\s+1", "Health\\s+100\\s+Health\\s+1$");
                        Do("cheats", "do=remove", "name=He");
                        Do("cheats", "do=remove", "name=Hl");
                        Do("cheats", "do=remove", "name=Fv");
                        Do("cheats", "do=remove", "name=Gu");
                        Wrong("a stat by a field it hasn't", "has no field nope", "cheats", "do=make", "name=F", "line=hold(\"Arena.RangeStat[nope=1]\", \"current\", 0)");
                        Is("one for all there is", Do("cheats", "find=unlock"), "act\\(\"Arena.Player.UnlockMood\", \"every\"\\)");
                        Do("cheats", "do=make", "name=Moods", "line=act(\"Arena.Player.UnlockMood\", \"every\")");
                        Is("each is done once", Do("read", "at=" + Do("lua", "text=print(hex(object([[Arena.Player.Current]]).at))").Trim() + ".Known._size", "type=int"), "^3$");
                        Is("a cheat that acts once is offered", Do("cheats", "find=add gold"), "act\\(\"Arena.Player.AddGold\", 1000, \"you\"\\)");
                        Now("p.Gold = 5");
                        Is("it acts", Do("cheats", "do=make", "name=Once", "line=act(\"Arena.Player.AddGold\", 70, \"you\")"), "Once is done");
                        Is("once", Now("sleep(300) print(p.Gold)"), @"^75");
                        Do("cheats", "do=remove", "name=Once");
                        Is("more of what you own, at a press", Do("cheats", "find=more gold"), "More gold   add\\(\"Arena.Player\", \"Gold\", 1000\\)");
                        Now("p.Gold = 5");
                        foreach (var _ in "12")
                            Do("cheats", "do=make", "name=Rich", "line=add(\"Arena.Player\", \"Gold\", 1000)");
                        Is("and again at the next", Now("print(p.Gold)"), "^2005");
                        Do("cheats", "do=remove", "name=Rich");
                        Do("cheats", "do=make", "name=Mode", "line=mode(\"Arena.Player.SetGodMode\")");
                        Is("a mode is on", Now("print(p.Shielded)"), "^(1|true)");
                        Do("cheats", "do=remove", "name=Mode");
                        Is("and off", Now("sleep(200) print(p.Shielded)"), "^(0|false)");
                        Do("cheats", "do=make", "name=Learn", "line=act(\"Arena.Player.UnlockMood\", \"asleep\")");
                        Is("one of a list by its name", Do("object", "at=Arena.Player.Current.Known"), "Asleep");
                        string Four() => Now("print(p:GetMoveSpeed(true), p:GetMoveSpeed(false), p:CalcLuck(-1), p:CalcLuck(3), p:GetMaxHealth(0), p:GetMaxHealth(2), p:GetMaxHealth(9), p:CountScore(1))");
                        Now("p.Speed = 4 p.Health = 100");
                        var plain = Four();
                        Is("what functions answer", plain, @"^2\s+8\s+-1.5\s+1\s+100\s+210\s+390\s+5000000001");
                        foreach (var (nm, fn, by) in new[] { ("W", "GetMoveSpeed", "3"), ("X", "CalcLuck", "2"), ("Y", "GetMaxHealth", "0.5") })
                            Is(fn + " is multiplied", Do("cheats", "do=make", "name=" + nm, $"line=times(\"Arena.Player.{fn}\", {by})"), nm + " is on");
                        Is("at every end", Four(), @"^6\s+24\s+-3\s+2\s+50\s+105\s+195\s+5000000001");
                        if (x64)
                        {
                            Do("cheats", "do=make", "name=Z", "line=times(\"Arena.Player.CountScore\", 2)");
                            Is("big numbers too", Now("print(p:CountScore(1), p:CountScore(0))"), @"^10000000002\s+0");
                            Do("cheats", "do=remove", "name=Z");
                        }
                        foreach (var nm in "WXY")
                            Do("cheats", "do=remove", "name=" + nm);
                        Is("and as it was", Four(), Regex.Escape(plain.Trim()));
                        Wrong("not when it answers nothing", "answers no number", "cheats", "do=make", "name=W", "line=times(\"Arena.Player.Die\", 2)");
                        Is("numbers that are worked out are offered", Do("cheats", "find=move speed"), "times\\(\"Arena.Player.GetMoveSpeed\", 1.5\\)");
                        Now("p.Speed = 4.5");
                        if (x64)
                        {
                            Is("damage times three", Do("cheats", "do=make", "name=H", "line=damage(\"Arena.Player.Hurt\", 3)"), "H is on");
                            Is("hurts three times", Now("p.Health = 100 print(p:Hurt(20, 1.5))"), "^87");
                            Do("cheats", "do=remove", "name=H");
                            Is("and once again", Now("p.Health = 100 print(p:Hurt(20, 1.5))"), "^27");
                            Wrong("you and others only in Unreal", "Only in Unreal", "cheats", "do=make", "name=H", "line=damage(\"Arena.Player.Hurt\", 0, 5)");
                        }
                        Do("values", "do=keep", "name=Purse now", "at=Arena.Player.Current.Gold");
                        Do("cheats", "do=make", "name=G", "line=gain(\"Purse now\", 3)");
                        Is("one for a saved value", Now("sleep(200) local g = p.Gold p.Gold = g + 7 sleep(300) print(p.Gold - g)"), "^21");
                        Do("cheats", "do=remove", "name=G");
                        Play("rest");
                        Is("a function always answers", Do("always", "function=Arena.Player.Rest", "answer=77"), "always answers 77");
                        var rests = Play("rest");
                        Check("and the game hears it", rests.StartsWith("rest 77"), rests);
                        Wrong("a misspelled class gets help", "Close: Arena.Player", "class", "name=Playe");
                        Wrong("a wrong field too", "no field Helth", "read", "at=Arena.Player.Current.Helth");
                        Do("detach");
                    }
                    finally { try { g.Kill(); } catch (InvalidOperationException) { } }

                // opened the moment it starts, before it has loaded what makes it a .NET game
                using (var g = Run(Path.GetFullPath(Path.Combine(dir, "..", "practice", "net8.0" + (x64 ? "-x64" : "-x86"), "PracticeNet.exe")), ""))
                    try
                    {
                        string first = "", now_ = "";
                        Until(() => !(first = Do("attach", "game=" + g.Id)).StartsWith("Couldn't"), 3000);
                        Check("a game opened too early is read again", Until(() => (now_ = Do("status")).Contains("NET"), 15000), first.Split('\n').FirstOrDefault(l => l.StartsWith("Engine")) + " at first; " + now_.Split('\n').FirstOrDefault(l => l.StartsWith("Engine")));
                        Do("detach");
                    }
                    finally { try { g.Kill(); } catch (InvalidOperationException) { } }

                var lua = Path.GetFullPath(Path.Combine(dir, "..", "lua", $"Luasrc-5.4.8-{(x64 ? 64 : 32)}.exe"));
                if (!File.Exists(lua))
                    Console.WriteLine("left out: a Lua game (no build/lua here)");
                else
                    using (var g = Run(lua, "", Path.GetDirectoryName(lua)))
                        try
                        {
                            var last = "";
                            g.OutputDataReceived += (s, e) => last = e.Data ?? last;
                            g.BeginOutputReadLine();
                            Until(() => last.EndsWith(" 5"), 8000);
                            Is("a Lua game opens", Do("attach", "game=" + g.Id), "Lua 5.4", "scripts in Lua");
                            Is("its script", Do("source", "class=Player", "find=takeHit"), "\\d+: .*takeHit");
                            Is("the console", Do("console", "code=G.player.gold = 777; return G.player.gold"), "777");
                            Check("reaches the game", Until(() => last.Contains(" 777 ")), last);
                            Is("the script is changed", Do("change_source", "class=Player", "old=self.health - real", "new=self.health + real"), "runs your version");
                            Is("and played", Do("console", "code=G.player:takeHit(5, 1); return G.player.health"), "105.5");
                            Is("and put back", Do("change_source", "class=Player", "restore=true"), "own version");
                            Do("detach");
                        }
                        finally { try { g.Kill(); } catch (InvalidOperationException) { } }

                // the game is updated: another build of it, with everything in its file moved
                Twins then = null;
                {
                    string Of(string v) => Path.GetFullPath(Path.Combine(dir, "..", "practice", v, x64 ? "Practice64.exe" : "Practice32.exe"));
                    then = new Twins(Whole(Of("next")), Whole(Of("later")), false);
                }
                var shot = then.All.First(q => q.Is == Twins.State.Changed && then.What(q).Contains("dec"));
                long line = (long)then.Side(shot).First(r => !r.Same).Then.IP - then.Then.Base;
                long moved = 0;
                foreach (var version in new[] { "", "next" })
                    using (var g = Run(Path.Combine(dir, version == "" ? "" : @"..\practice\next", x64 ? "Practice64.exe" : "Practice32.exe"), "--quiet"))
                        try
                        {
                            var now = g.StandardOutput.ReadLine().Split(' ');
                            long hurt, world, leads;
                            string file = x64 ? "Practice64.exe" : "Practice32.exe";
                            using (var p = Proc.Open(Process.GetProcessById(g.Id)))
                            {
                                hurt = p.Export(p.Main, "HurtEntity") - p.Main.Base;
                                world = p.Export(p.Main, "g_world") - p.Main.Base;
                                leads = p.ReadPtr(p.Main.Base + world);
                            }
                            Is("the game " + (version == "" ? "before" : "after") + " its update", Do("attach", "game=" + g.Id), "Engine: C");
                            if (version == "")
                            {
                                Do("name", $"at={file}+{hurt:X}", "name=Ouch", "comment=all damage goes through here");
                                Do("name", $"at={file}+{world:X}", "name=TheWorld");
                                if (Do("values").Contains("Health = "))
                                    Do("values", "do=drop", "name=Health");
                                Is("a lasting value", Do("values", "do=keep", $"at={file}+{world:X} > {(x64 ? "8 > C" : "4 > 8")}", "type=float", "name=Lasting"), "Lasting = 100");
                                moved = hurt;
                                bool Known(string f)
                                {
                                    try
                                    {
                                        return Regex.Matches(File.ReadAllText(f), "\"Sign\": \"").Count >= (f.Contains("notes") ? 2 : 1);
                                    }
                                    catch (IOException) { return false; }
                                }
                                var games = Path.Combine(data, "games", file[..^4]);
                                Check("what finds them again is saved", Until(() => Known(games + ".notes.json") && Known(games + ".json"), 15000), File.ReadAllText(games + ".notes.json") + File.ReadAllText(games + ".json"));
                            }
                            else
                            {
                                Check("the file really moved", hurt != moved, $"{moved:X} {hurt:X}");
                                Check("names move with the game", Until(() => Do("code", "at=Ouch", "count=1").Contains(hurt.ToString("X")[^4..]), 15000), Do("code", "at=Ouch", "count=1"));
                                Is("data too", Do("read", "at=TheWorld", "type=pointer"), leads.ToString("X"));
                                Is("and values", Do("values"), "Lasting = 100");
                                Do("name", $"at={file}+{line:X}", "name=ShotCost");
                                Thread.Sleep(1500);
                            }
                            Do("detach");
                        }
                        finally { try { g.Kill(); } catch (InvalidOperationException) { } }
                // the line itself is another one after the next update: only comparing both versions can tell where it went
                using (var g = Run(Path.GetFullPath(Path.Combine(dir, "..", "practice", "later", x64 ? "Practice64.exe" : "Practice32.exe")), "--quiet"))
                    try
                    {
                        g.StandardOutput.ReadLine();
                        Do("attach", "game=" + g.Id);
                        Thread.Sleep(800);
                        Wrong("a changed line isn't guessed", "ShotCost", "code", "at=ShotCost", "count=1");
                        var old = Path.GetFullPath(Path.Combine(dir, "..", "practice", "next", x64 ? "Practice64.exe" : "Practice32.exe"));
                        Is("two versions are compared", Do("compare", "file=" + old), "1 of your names and values were lost", "2 changed, 0 new, 1 gone", "1.5 \u2192 2.25", "dec \u2192 add -3");
                        Is("and the name is there again", Do("code", "at=ShotCost", "count=1"), "add");
                        Is("one function, as pseudocode", Do("compare", "find=1.5") + Do("compare", "pseudo=true", "at=" + Regex.Match(Do("compare", "find=1.5"), @"\n([0-9A-F]{6,}) ").Groups[1].Value), @"- .*1\.5", @"\+ .*2\.25");
                        Is("a place of the old one", Do("compare", $"at=+{line:X}"), "That line is now at");
                        Is("what is gone", Do("compare", "of=gone"), "Season");
                        Do("detach");
                    }
                    finally { try { g.Kill(); } catch (InvalidOperationException) { } }
                if (x64)
                    using (var g = Run(Path.Combine(Built, "practice", "Unreal64.exe"), ""))
                        try
                        { // lists, maps and texts that are kept inside the object itself, as Unreal does it
                            g.StandardOutput.ReadLine();
                            Is("a game laid out like Unreal's opens", Do("attach", "game=" + g.Id), "Unreal");
                            var o = Regex.Match(Do("objects", "class=PracticeHero"), "[0-9A-F]{9,}").Value;
                            string Now(string t) => Do("lua", $"text=local h = object('{o}') {t}");
                            Is("a text of its own", Do("read", $"at={o}.Title"), "\"Knight\"");
                            Is("is written", Do("write", $"at={o}.Title", "value=Sir Text"), "\"Knight\" -> \"Sir Text\"");
                            Wrong("not over what follows", "room for 31 letters", "write", $"at={o}.Title", "value=" + new string('x', 40));
                            Is("taken back in one step", Do("values", "do=undo") + Do("read", $"at={o}.Title"), "The text is as it was before", "\"Knight\"");
                            Is("a list inside the object", Do("object", $"at={o}.Words"), "It holds 2", "\\[1\\] \"right\"");
                            Is("a map of texts", Do("object", $"at={o}.Prices"), "\\[Shield\\] 75");
                            Is("one structure of a list", Do("object", $"at={o}.Way[1]"), "X = 4", "Z = 6");
                            Is("all of it in Lua", Now("print(h.Title, h.Label, #h.Words, h.Words[1], h.Prices.Sword, h.Way[1].Y, h.Stats.E_HEALTH_MAX)"), @"^Knight\s+The brave\s+2\s+right\s+120\s+5\s+100");
                            Is("changed in Lua", Now("h.Title = 'Lua' h.Words[0] = 'up' h.Prices.Sword = 1 h.Way[1].Y = 7 h.Bag[0] = 9 print(h.Title, h.Words[0], h.Prices.Sword, h.Way[1].Y, h.Bag[0])"), @"^Lua\s+up\s+1\s+7\s+9");
                            var foe = Regex.Match(Do("objects", "class=PracticeHero"), @"\n([0-9A-F]{9,})").Groups[1].Value;
                            string Stat(string who, string s) => Regex.Match(Do("read", $"at={who}.Sheet[{s}].Value"), @"= (\d+)").Groups[1].Value;
                            Is("an entry of a list by what it says", Do("read", $"at={o}.Sheet[E_HEALTH_CURRENT].Value"), "= 50");
                            Is("me is your own body", Do("read", "at=me.Sheet[E_HEALTH_CURRENT].Value") + Do("object", "at=me"), "= 50", "PracticeHero", o);
                            Is("with what it is built on", Do("object", $"at={o}.Sheet"), "StatType E_STAMINA_CURRENT, Value 33");
                            var offers = Do("cheats", "max=300");
                            var made = Regex.Match(offers, @"Stamina stays full   (hold\(.PlayerController., .Pawn\.Sheet\[E_STAMINA_CURRENT\]\.Value., .Pawn\.Sheet\[E_STAMINA_MAX\]\.Value.\))").Groups[1].Value;
                            Check("offered for the player alone", made != "" && !offers.Contains("Pawn.Sheet[E_POISON"), offers.Length > 3000 ? offers[..3000] : offers);
                            Do("cheats", "do=make", "name=Full", "line=" + made);
                            Check("the player's is filled, the enemy's isn't", Until(() => Stat(o, "E_STAMINA_CURRENT") == "80", 4000) && Stat(foe, "E_STAMINA_CURRENT") == "22", made + " " + Stat(o, "E_STAMINA_CURRENT") + " " + Stat(foe, "E_STAMINA_CURRENT"));
                            Do("cheats", "do=remove", "name=Full");
                            Is("a Blueprint through the tools", Do("source", "class=PracticeHero.Reward"), "if \\(Kills > 3\\)", "Coins = Kills \\* 2");
                            Do("change_source", "class=PracticeHero.Reward", "old=Kills * 2", "new=Kills * 6");
                            Is("runs changed", Do("call", "function=PracticeHero.Reward", "with=10"), "Coins = 60");
                            Do("change_source", "class=PracticeHero.Reward", "restore=yes");
                            Is("and as it was", Do("call", "function=PracticeHero.Reward", "with=10"), "Coins = 20");
                            Is("Unreal's console", Do("console", "code=PracticeLibrary.Add(4, 5)"), "17");
                            Do("detach");
                        }
                        finally { try { g.Kill(); } catch (InvalidOperationException) { } }
                if (x64)
                    using (var g = Run(Path.Combine(dir, "Practice64.exe"), "--quiet"))
                        try
                        { // with a window open, the AI works in that one
                            var pl = g.StandardOutput.ReadLine().Split(' ')[1];
                            ai.StandardInput.Close();
                            ai.WaitForExit(5000);
                            win = Run(Environment.ProcessPath, $"--unseen --data \"{data}\"");
                            string W(string tool, params string[] with)
                            {
                                using var a = Run(Environment.ProcessPath, $"--ask {tool} {string.Join(" ", with.Select(x => $"\"{x}\""))} --data \"{data}\"");
                                return a.StandardOutput.ReadToEnd().Trim();
                            }
                            Check("the window answers", Until(() => { Thread.Sleep(300); return W("window").StartsWith("Window "); }, 15000));
                            Is("a game opens in it", W("attach", "game=" + g.Id), "Engine: C\\+\\+");
                            Is("the window as text", W("window"), "== search", "== make", "== inspect", "== values", "Practice");
                            Is("a layout", W("window", "do=open", "target=Dissect"), "Dissect is open");
                            Is("its code is readable", W("window", "do=go", "target=Ouch", "panel=code"), "window shows");
                            Is("an object is shown", W("window", "do=go", "target=" + pl, "panel=inspect"), "shows");
                            Is("with its fields", W("window", "panel=inspect"), "Player", "vtable", "120");
                            Is("as text", W("window", "panel=code"), "Ouch", "ret|movss");
                            W("window", "do=open", "panel=strings");
                            Is("a panel is typed into", W("window", "do=type", "panel=strings", "text=Health"), "Typed");
                            Is("and answers", W("window", "panel=strings"), "Health %d");
                            Is("a button is pressed", W("window", "do=press", "target=Every panel"), "Pressed");
                            Is("a problem list", W("window", "do=check"), ".");
                            foreach (var layout in MainWindow.LayoutNames)
                            {
                                W("window", "do=open", "target=" + layout);
                                var bad = W("window", "do=check");
                                Check(layout + " has nothing cut off", bad.StartsWith("Nothing is"), bad.Length > 1500 ? bad[..1500] : bad);
                            }
                            // ended without a chance to put anything back: the next one does it
                            using var look = Proc.Open(g);
                            long code = look.Main.Base + 0x1000;
                            var clean = look.Read(code, 2);
                            W("patch", $"at={code:X}", "code=90 90");
                            Check("the code is changed", look.Read(code, 2) is [0x90, 0x90]);
                            long hp = Convert.ToInt64(pl, 16) + 12;
                            using var eye = Run(Environment.ProcessPath, $"--ask watch at={hp:X} ms=30000 --data \"{data}\"");
                            Check("it watches", Until(() => Directory.GetFiles(Path.Combine(data, "changes")).Any(x => { using var r = new StreamReader(new FileStream(x, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return r.ReadToEnd().Contains("\nwatch"); }), 8000));
                            win.Kill();
                            win.WaitForExit(3000);
                            Check("a killed PCEngine leaves that behind", look.Read(code, 2) is [0x90, 0x90]);
                            var mind = Path.Combine(data, "settings.json");
                            File.WriteAllText(mind, File.Exists(mind) ? File.ReadAllText(mind).Replace("\"Large\": false", "\"Large\": true") : "{\"Large\":true}"); /* the last visit ended maximized: it has to open all the same */
                            win = Run(Environment.ProcessPath, $"--unseen --data \"{data}\"");
                            Until(() => { Thread.Sleep(300); return W("window").StartsWith("Window "); }, 15000);
                            W("attach", "game=" + g.Id);
                            Check("the next one puts it back", look.Read(code, 2).SequenceEqual(clean));
                            g.StandardInput.WriteLine("h3");
                            g.StandardInput.Flush();
                            Thread.Sleep(300);
                            Check("and the watchpoints: the game lives on when the number changes", !g.HasExited);
                            var kept = Directory.GetFiles(Path.Combine(data, "changes"));
                            Check("and forgets about it", kept.Length == 0, $"game {g.Id}, window {win.Id}: " + string.Join(" / ", kept.Select(x => { using var r = new StreamReader(new FileStream(x, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return Path.GetFileName(x) + ": " + r.ReadToEnd().Replace("\r\n", " | "); })));
                        }
                        finally { try { g.Kill(); } catch (InvalidOperationException) { } }
                log.WriteLine($"{n} questions, {told:N0} characters of answers");
            }
            finally
            {
                try
                {
                    ai.Kill();
                }
                catch (InvalidOperationException) { }
                try
                {
                    win?.Kill();
                }
                catch (InvalidOperationException) { }
                Log.Folder = data;
                if (Environment.GetEnvironmentVariable("KEEP") is { } keep)
                    foreach (var x in Directory.GetFiles(data, "log.txt", SearchOption.AllDirectories))
                        File.Copy(x, keep, true);
                AiLink.EndHost();
                try
                {
                    Directory.Delete(data, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
