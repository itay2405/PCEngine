using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace PCEngine
{
    /// <summary>
    /// The debugger of a game that is a web page (Electron, NW.js), used from outside. A small script goes into the game and calls PCEngine back on this computer only (127.0.0.1, with a password made for this once);
    /// what it is asked, it hands to the debugger every such page has. When the connection ends, for whatever reason, the script lets go of the page by itself.
    /// </summary>
    public sealed class JsLink : IDisposable
    {
        readonly TcpListener door = new(IPAddress.Loopback, 0); TcpClient line; StreamWriter to; readonly object gate = new(); int last; readonly ConcurrentDictionary<int, BlockingCollection<JsonElement>> waiting = new(); readonly string word = "pce" + Guid.NewGuid().ToString("N"); volatile bool dead;
        /// <summary>What the page's debugger tells by itself: a script was loaded.</summary>
        public event Action<string, JsonElement> Told; public string Title { get; private set; } = "JavaScript"; public bool Alive => !dead;
        /// <summary>What lets a page that stands still go on, when only the page itself can say so. shortcut: the call it stood in then runs to its end, because NW.js never wakes up from a cancelled one or cancels something else; look again when a newer NW.js is out.</summary>
        public string Go => Title.StartsWith("NW.js") ? $"window['{word}'].go()" : null;
        /// <summary>Where the script keeps what it has in the page of an NW.js game.</summary>
        public string Mine => Title.StartsWith("NW.js") ? $"window['{word}']" : null;
        int Port => ((IPEndPoint)door.LocalEndpoint).Port;

        /// <summary>What both kinds of game share: the line to PCEngine. "send" runs a debugger command and answers with a promise.</summary>
        const string Bridge = """
            function talk(net,port,word,hello,send,stop){var s=net.connect(port,"127.0.0.1"),rest="",over=false;s.setEncoding("utf8");function say(o){if(!over)s.write(JSON.stringify(o)+"\n")}
            function end(){if(!over){over=true;try{stop()}catch(e){}s.destroy()}}s.on("connect",function(){s.write(word+"\n");say({hello:hello})});s.on("close",end);s.on("error",end);
            s.on("data",function(d){rest+=d;var l=rest.split("\n");rest=l.pop();l.forEach(function(x){if(!x)return;var q=JSON.parse(x);Promise.resolve().then(function(){return q.b?Promise.all(q.b.map(function(c){return Promise.resolve(send(c[0],c[1])).then(function(r){return r===undefined?null:r},function(e){return{x:String(e&&e.message||e)}})})):send(q.m,q.p)}).then(function(r){say({id:q.id,r:r===undefined?null:r})},function(e){say({id:q.id,x:String(e&&e.message||e)})})})});return say}
            """;
        const string InElectron = "(function(port,word){" + Bridge + """
            var req=typeof require=="function"?require:process.mainModule.require,el=req("electron"),old=+process.versions.electron.split(".")[0]<7;function area(w){var b=w.getBounds();return b.width*b.height+(w.isVisible()?1e9:0)}
            var w=el.BrowserWindow.getAllWindows().filter(function(w){return !w.isDestroyed()}).sort(function(a,b){return area(b)-area(a)})[0];if(!w)return "The game has no window yet.";var d=w.webContents.debugger,had=d.isAttached();
            if(!had)try{d.attach("1.3")}catch(e){return "Its developer tools are open. Close them first. ("+e.message+")"}
            function hear(e,m,p){if(m=="Debugger.scriptParsed"||m=="Runtime.executionContextsCleared")say({e:m,p:p})}d.on("message",hear);
            var say=talk(req("net"),port,word,"Electron "+process.versions.electron,function(m,p){return old?new Promise(function(ok,no){d.sendCommand(m,p||{},function(e,r){e&&e.message?no(e):ok(r)})}):d.sendCommand(m,p||{})},function(){d.removeListener("message",hear);if(!had&&!w.isDestroyed()&&d.isAttached())d.detach()});
            setTimeout(function(){try{req("inspector").close()}catch(e){}},300);return "ok"})
            """;
        const string InNw = "(function(port,word){if(typeof window=='undefined'||typeof nw=='undefined'||window.top!==window||/_generated_background/.test(location.href)||window[word])return;Object.defineProperty(window,word,{value:{},configurable:true});" + Bridge + """
            var req=typeof require=="function"?require:nw.require;chrome.debugger.getTargets(function(all){var t=all.filter(function(x){return x.url==location.href&&x.type!="background_page"})[0];if(!t)return;var me={targetId:t.id},v=["1.3","1.2","1.1"];function quiet(){chrome.runtime.lastError}window[word].go=function(){chrome.debugger.sendCommand(me,"Debugger.resume",{},quiet)};
            (function next(){var n=v.shift();chrome.debugger.attach(me,n,function(){var e=chrome.runtime.lastError;if(e){if(v.length&&/version/.test(e.message))return next();talk(req("net"),port,word,"!"+e.message,function(){},function(){});return}
            function hear(s,m,p){if(m=="Debugger.scriptParsed"||m=="Runtime.executionContextsCleared")say({e:m,p:p})}chrome.debugger.onEvent.addListener(hear);
            var say=talk(req("net"),port,word,"NW.js "+process.versions["node-webkit"],function(m,p){return new Promise(function(ok,no){chrome.debugger.sendCommand(me,m,p||{},function(r){var e=chrome.runtime.lastError;e?no(e):ok(r)})})},function(){chrome.debugger.onEvent.removeListener(hear);chrome.debugger.detach(me,function(){chrome.runtime.lastError});delete window[word]})})})()})})
            """;

        static MemoryMappedFile Handler(int pid)
        {
            try
            {
                return MemoryMappedFile.OpenExisting("node-debug-handler-" + pid, MemoryMappedFileRights.Read);
            }
            catch (FileNotFoundException) { return null; }
        }
        /// <summary>The one of a browser game's processes that the others belong to: in NW.js the one that started first.</summary>
        public static bool Leads(Process q)
        {
            using var h = Handler(q.Id);
            if (h != null)
                return true;
            try
            {
                return q.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals("nw.dll", StringComparison.OrdinalIgnoreCase)) && Process.GetProcessesByName(q.ProcessName).All(x => x.StartTime >= q.StartTime);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        }
        static bool Has(Proc p, string dll) => p.Mod(dll) != null;
        /// <summary>Whether the game is a web page PCEngine can talk to.</summary>
        public static bool Is(Proc p)
        {
            using var h = Handler(p.Process.Id);
            return h != null || Has(p, "nw.dll");
        }
        public static JsLink For(Proc p)
        {
            var l = new JsLink();
            l.door.Start(1);
            try
            {
                using var h = Handler(p.Process.Id);
                if (h != null)
                    l.Electron(p, h);
                else if (Has(p, "nw.dll"))
                    l.Nw(p);
                else
                    throw new NotSupportedException("This isn't a game made of web pages.");
                return l;
            }
            catch { l.Dispose(); throw; }
        }

        /// <summary>Node can be told to open its debugger while it runs: the address of the function that does it is published for exactly that. It is used for one line, then closed again.</summary>
        void Electron(Proc p, MemoryMappedFile handler)
        {
            long fn;
            using (var v = handler.CreateViewAccessor(0, 8, MemoryMappedFileAccess.Read))
                fn = p.Is64 ? v.ReadInt64(0) : v.ReadUInt32(0);
            p.Start(fn, 5000);
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2) };
            string why = null;
            var c = Stopwatch.StartNew();
            while (c.ElapsedMilliseconds < 6000)
            {
                try
                {
                    var all = JsonDocument.Parse(http.GetStringAsync("http://127.0.0.1:9229/json/list").Result).RootElement;
                    using var ws = new ClientWebSocket();
                    using var stop = new CancellationTokenSource(5000);
                    var at = new Uri(all[0].GetProperty("webSocketDebuggerUrl").GetString());
                    if (!at.IsLoopback)
                        break; // whoever answers on this port may name another computer
                    ws.ConnectAsync(at, stop.Token).Wait(stop.Token);
                    string Ask(string js)
                    {
                        var b = JsonSerializer.SerializeToUtf8Bytes(new
                        {
                            id = 1,
                            method = "Runtime.evaluate",
                            @params = new
                            {
                                expression = js,
                                includeCommandLineAPI = true,
                                returnByValue = true
                            }
                        });
                        ws.SendAsync(b, WebSocketMessageType.Text, true, stop.Token).Wait(stop.Token);
                        var got = new MemoryStream();
                        var part = new byte[1 << 16];
                        while (true)
                        {
                            got.SetLength(0);
                            ValueWebSocketReceiveResult r;
                            do
                            {
                                r = ws.ReceiveAsync((Memory<byte>)part, stop.Token).AsTask().Result;
                                got.Write(part, 0, r.Count);
                            } while (!r.EndOfMessage);
                            var o = JsonDocument.Parse(got.ToArray()).RootElement;
                            if (o.TryGetProperty("id", out _))
                                return o.GetProperty("result").GetProperty("result") is var x && x.TryGetProperty("value", out var val) ? val.ToString() : x.TryGetProperty("description", out var d) ? d.GetString() : "?";
                        }
                    }
                    if (Ask("String(process.pid)") != p.Process.Id.ToString())
                    {
                        why = "Another program on this computer uses the debugging port (9229). Close it and try again.";
                        break;
                    }
                    var said = Ask(InElectron + $"({Port},'{word}')");
                    if (said != "ok")
                    {
                        why = said;
                        if (said.StartsWith("The game has no window"))
                        {
                            Thread.Sleep(300);
                            continue;
                        }
                        break;
                    }
                    Answer(6000);
                    return;
                }
                catch (Exception e) when (e is AggregateException or HttpRequestException or WebSocketException or OperationCanceledException or KeyNotFoundException or JsonException) { why = null; Thread.Sleep(100); }
            }
            throw new NotSupportedException(why ?? "The game's debugger didn't open. Its makers may have switched it off.");
        }

        /// <summary>
        /// NW.js: the page lives in a second program of the same name, which exports the functions of its JavaScript engine. Whenever the page is about to run one of its functions,
        /// PCEngine's script runs first. The script says by itself whether it is in the right page, so this goes on until it calls back.
        /// </summary>
        void Nw(Proc p)
        {
            var name = p.Process.ProcessName;
            string dir = Path.GetDirectoryName(p.PathOf(p.Main));
            var tried = 0;
            // a page that is hidden or has nothing to do runs a function only now and then: ask again before giving up
            foreach (var q in Enumerable.Range(0, 5).SelectMany(round => round > 0 && tried == 0 ? Array.Empty<Process>() : Process.GetProcessesByName(name)))
                using (q)
                {
                    Proc r;
                    try
                    {
                        r = Proc.Open(q);
                    }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or BadAddress) { continue; }
                    using (r)
                    {
                        try
                        {
                            if (!Has(r, "node.dll") || !string.Equals(Path.GetDirectoryName(r.PathOf(r.Main)), dir, StringComparison.OrdinalIgnoreCase))
                                continue;
                            tried++;
                            if (Knock(r))
                                return;
                        }
                        catch (Exception e) when (e is BadAddress or System.ComponentModel.Win32Exception) { Log.Write("nw: " + e.Message); }
                    }
                }
            throw new NotSupportedException(tried == 0 ? "The part of the game its page runs in wasn't found." : "The game's page didn't answer.");
        }
        bool Knock(Proc r)
        {
            var dll = r.Mod("nw.dll");
            bool x = r.Is64;
            string P = x ? "PEAV" : "PAV", M = x ? "QEAA" : "QAE", H = x ? "HQEAV" : "HQAV";
            long E(string n) => r.Export(dll, n);
            long isolate = E("?GetCurrent@Isolate@v8@@SA" + P + "12@XZ"), text = E("?NewFromUtf8@String@v8@@SA?AV?$MaybeLocal@VString@v8@@@2@" + P + "Isolate@2@" + (x ? "PEBD" : "PBD") + "W4NewStringType@2@H@Z"), compile = E("?Compile@Script@v8@@SA?AV?$MaybeLocal@VScript@v8@@@2@V?$Local@VContext@v8@@@2@V?$Local@VString@v8@@@2@" + P + "ScriptOrigin@2@@Z"), run = E("?Run@Script@v8@@" + M + "?AV?$MaybeLocal@VValue@v8@@@2@V?$Local@VContext@v8@@@2@@Z");
            var calls = new[] { (E("?Call@Function@v8@@" + M + "?AV?$MaybeLocal@VValue@v8@@@2@V?$Local@VContext@v8@@@2@V?$Local@VValue@v8@@@2@" + H + "52@@Z"), false), (E("?Call@Function@v8@@" + M + "?AV?$MaybeLocal@VValue@v8@@@2@" + P + "Isolate@2@V?$Local@VContext@v8@@@2@V?$Local@VValue@v8@@@2@" + H + "62@@Z"), true) }.Where(c => c.Item1 != 0).ToList();
            if (isolate == 0 || text == 0 || compile == 0 || run == 0 || calls.Count == 0)
                throw new NotSupportedException("This version of NW.js keeps its JavaScript engine to itself.");
            var js = Encoding.ASCII.GetBytes(InNw + $"({Port},'{word}')");
            long data = r.Alloc(js.Length + 0x100);
            r.Write(data + 0x40, js);
            var hooks = new List<Hook>();
            foreach (var (at, own) in calls)
            {
                var b = r.Read(at, 40);
                int len = 0;
                while (len < 5)
                {
                    int n = MainThread.InsnLen(b, len, x);
                    if (n == 0)
                        break;
                    len += n;
                }
                if (len < 5)
                    continue;
                hooks.Add(new Hook(r, at, len, _ => x ? Stub64(data, js.Length, isolate, text, compile, run, own) : Stub32(data, js.Length, isolate, text, compile, run, own)));
            }
            if (hooks.Count == 0)
                throw new NotSupportedException("PCEngine can't get into this version of NW.js.");
            foreach (var h in hooks)
                h.Apply();
            try
            {
                var c = Stopwatch.StartNew();
                while (c.ElapsedMilliseconds < 4000)
                {
                    if (door.Pending())
                    {
                        Answer(3000);
                        return true;
                    }
                    r.Write(data, 1);
                    Thread.Sleep(4);
                }
                return false;
            }
            finally { foreach (var h in hooks) h.Undo(); r.Write(data, 0); Thread.Sleep(60); }
        }
        /// <summary>Before v8::Function::Call: takes the order (a 1 that becomes 0), makes the text, compiles it for this page and runs it. An empty answer in between ends it.</summary>
        static Asm Stub64(long data, int length, long isolate, long text, long compile, long run, bool own)
        {
            var a = new Asm().Raw(0x51, 0x52, 0x41, 0x50, 0x41, 0x51, 0x53, 0x56, 0x48, 0x83, 0xEC, 0x38); // push rcx rdx r8 r9 rbx rsi; sub rsp,38
            a.Raw(0x4C, 0x89, (byte)(own ? 0xCB : 0xC3)); // rbx = context (r8, or r9 after an isolate)
            a.Raw(0x48, 0xBE).Q(data).Raw(0xB8, 1, 0, 0, 0, 0x31, 0xC9, 0xF0, 0x0F, 0xB1, 0x0E, 0x75, 0);
            int skip = a.Length; // rsi = data; lock cmpxchg [rsi],ecx; jne out
            a.Raw(0x48, 0xB8).Q(isolate).Raw(0xFF, 0xD0, 0x48, 0x85, 0xC0, 0x74, 0);
            int s2 = a.Length;
            a.Raw(0x48, 0x89, 0xC2, 0x48, 0x8D, 0x4E, 0x10, 0x4C, 0x8D, 0x46, 0x40, 0x45, 0x31, 0xC9, 0xC7, 0x44, 0x24, 0x20).D(length).Raw(0x48, 0xB8).Q(text).Raw(0xFF, 0xD0); // NewFromUtf8(&[rsi+10], isolate, source, 0, length)
            a.Raw(0x4C, 0x8B, 0x46, 0x10, 0x4D, 0x85, 0xC0, 0x74, 0);
            int s3 = a.Length;
            a.Raw(0x48, 0x8D, 0x4E, 0x18, 0x48, 0x89, 0xDA, 0x45, 0x31, 0xC9, 0x48, 0xB8).Q(compile).Raw(0xFF, 0xD0); // Compile(&[rsi+18], context, text, null)
            a.Raw(0x48, 0x8B, 0x4E, 0x18, 0x48, 0x85, 0xC9, 0x74, 0);
            int s4 = a.Length;
            a.Raw(0x48, 0x8D, 0x56, 0x20, 0x49, 0x89, 0xD8, 0x48, 0xB8).Q(run).Raw(0xFF, 0xD0); // script->Run(&[rsi+20], context)
            foreach (int k in new[] { skip, s2, s3, s4 })
                a.Set(k - 1, (byte)(a.Length - k));
            return a.Raw(0x48, 0x83, 0xC4, 0x38, 0x5E, 0x5B, 0x41, 0x59, 0x41, 0x58, 0x5A, 0x59);
        }
        static Asm Stub32(long data, int length, long isolate, long text, long compile, long run, bool own)
        {
            var a = new Asm().Raw(0x60, 0x8B, 0x5C, 0x24, (byte)(own ? 0x2C : 0x28), 0xBE).D((int)data).Raw(0xB8, 1, 0, 0, 0, 0x31, 0xC9, 0xF0, 0x0F, 0xB1, 0x0E, 0x75, 0);
            int skip = a.Length; // pushad; ebx = context, after the return address and where the answer goes
            a.Raw(0xB8).D((int)isolate).Raw(0xFF, 0xD0, 0x85, 0xC0, 0x74, 0);
            int s2 = a.Length;
            a.Raw(0x68).D(length).Raw(0x6A, 0, 0x8D, 0x4E, 0x40, 0x51, 0x50, 0x8D, 0x4E, 0x10, 0x51, 0xB8).D((int)text).Raw(0xFF, 0xD0, 0x83, 0xC4, 0x14);
            a.Raw(0x8B, 0x46, 0x10, 0x85, 0xC0, 0x74, 0);
            int s3 = a.Length;
            a.Raw(0x6A, 0, 0x50, 0x53, 0x8D, 0x4E, 0x18, 0x51, 0xB8).D((int)compile).Raw(0xFF, 0xD0, 0x83, 0xC4, 0x10);
            a.Raw(0x8B, 0x4E, 0x18, 0x85, 0xC9, 0x74, 0);
            int s4 = a.Length;
            a.Raw(0x53, 0x8D, 0x46, 0x20, 0x50, 0xB8).D((int)run).Raw(0xFF, 0xD0); // thiscall: it takes its arguments off the stack
            foreach (int k in new[] { skip, s2, s3, s4 })
                a.Set(k - 1, (byte)(a.Length - k));
            return a.Raw(0x61);
        }

        /// <summary>The script calls back. Only the one that knows the password is let in.</summary>
        void Answer(int ms)
        {
            var c = Stopwatch.StartNew();
            while (c.ElapsedMilliseconds < ms)
            {
                if (!door.Pending())
                {
                    Thread.Sleep(2);
                    continue;
                }
                var t = door.AcceptTcpClient();
                t.NoDelay = true;
                t.ReceiveTimeout = 2000;
                var from = new StreamReader(t.GetStream(), new UTF8Encoding(false), false, 1 << 16);
                string first = null;
                try
                {
                    first = from.ReadLine();
                }
                catch (IOException) { }
                if (first != word)
                {
                    t.Dispose();
                    continue;
                }
                var hello = JsonDocument.Parse(from.ReadLine()).RootElement.GetProperty("hello").GetString();
                if (hello.StartsWith('!'))
                {
                    t.Dispose();
                    throw new NotSupportedException("The game's developer tools are open, or something else debugs it: " + hello[1..]);
                }
                t.ReceiveTimeout = 0;
                Title = hello;
                line = t;
                to = new StreamWriter(t.GetStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                door.Stop();
                new Thread(() => Listen(from)) { IsBackground = true, Name = "JavaScript" }.Start();
                return;
            }
            throw new TimeoutException("The game didn't call back.");
        }
        void Listen(StreamReader from)
        {
            try
            {
                while (from.ReadLine() is { } l)
                {
                    var o = JsonDocument.Parse(l).RootElement;
                    if (o.TryGetProperty("id", out var id))
                    {
                        if (waiting.TryRemove(id.GetInt32(), out var w))
                            w.Add(o);
                    }
                    else if (o.TryGetProperty("e", out var e))
                        try
                        {
                            Told?.Invoke(e.GetString(), o.GetProperty("p"));
                        }
                        catch (Exception x) when (x is KeyNotFoundException or InvalidOperationException) { Log.Write("js: " + x.Message); }
                }
            }
            catch (Exception e) when (e is IOException or JsonException or ObjectDisposedException) { if (!dead) Log.Write("js: " + e.Message); }
            dead = true;
            foreach (var w in waiting.Values)
                w.CompleteAdding();
        }

        /// <summary>One command of the page's debugger. Its refusal comes as NotSupportedException.</summary>
        public JsonElement Send(string method, object with = null, int ms = 10000)
        {
            using var w = new BlockingCollection<JsonElement>();
            int id = Interlocked.Increment(ref last);
            waiting[id] = w;
            try
            {
                Write(id, method, with);
                if (dead)
                    throw new BadAddress(0);
                if (!w.TryTake(out var o, ms))
                {
                    if (dead)
                        throw new NotSupportedException("The game's page is gone.");
                    throw new TimeoutException("The game's page is busy.");
                }
                if (o.TryGetProperty("x", out var x))
                    throw new NotSupportedException(Plain(x.GetString()));
                return o.GetProperty("r");
            }
            finally { waiting.TryRemove(id, out _); }
        }
        /// <summary>Several commands that are all on their way before the first one is done: the only way to steer a page that will stand still in between, when what talks to PCEngine lives in that page.</summary>
        public JsonElement Together(int ms, params (string method, object with)[] all) => Send(null, all.Select(c => new[] { c.method, c.with ?? new { } }).ToArray(), ms);
        /// <summary>The same without waiting for what comes of it.</summary>
        public void Post(string method, object with) => Write(0, method, with);
        static string Plain(string s)
        {
            try
            {
                return JsonDocument.Parse(s).RootElement.GetProperty("message").GetString();
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return s; }
        }
        void Write(int id, string method, object with)
        {
            var s = method == null ? JsonSerializer.Serialize(new
            {
                id,
                b = with
            }) : JsonSerializer.Serialize(new
            {
                id,
                m = method,
                p = with ?? new
                {
                }
            });
            try
            {
                lock (gate)
                    to.WriteLine(s);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { dead = true; throw new NotSupportedException("The game's page is gone."); }
        }
        public void Dispose()
        {
            dead = true;
            try
            {
                door.Stop();
                line?.Dispose();
            }
            catch (SocketException) { }
        }
    }
}
