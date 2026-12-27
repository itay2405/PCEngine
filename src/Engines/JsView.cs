using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCEngine
{
    /// <summary>Hears what is read and written in the memory it looks after.</summary>
    public interface IMirror
    {
        void Touched(long at); void Wrote(long at, int length);
    }

    /// <summary>
    /// A JavaScript game as classes and objects. Its browser moves objects around all the time, so no address of one stays right. PCEngine keeps a copy of every object somebody looks at in memory of its own
    /// inside the game, 16 bytes for each value, and carries changes both ways: everything that works on memory works on JavaScript too.
    /// </summary>
    public sealed partial class JsView : IEngine, IMirror
    {
        struct Cell
        {
            public string Name, Text; public char Type; public long To; public double Number; public long Hot;
        }
        sealed class Held
        {
            public int Id, Room; public long At; public string Name; public Cell[] Cells; public byte[] Was; public ClassInfo Info; public long Seen; public bool Dead;
        }
        sealed class Page
        {
            public long From; public readonly List<Held> All = new();
        }
        sealed class Text
        {
            public string Id, Name, Url; public int Line, Length;
        }
        const long Tag = 0x1B0000000000, File = 0x1B8000000000, Listed = 1L << 32; /* the same object as an entry of the list of classes, where its values are shown at fixed places */ const int Cell16 = 16, Piece = 1 << 20;
        readonly Proc p; JsLink link; string helper; readonly object gate = new(), talking = new(); ConcurrentDictionary<int, Held> held = new(); volatile Page[] pages = Array.Empty<Page>(); long free, end; readonly List<Text> scripts = new(); List<ClassInfo> all; readonly ConcurrentDictionary<long, List<Field>> samples = new(); readonly ConcurrentDictionary<int, (string script, int line)> places = new(); [ThreadStatic] static bool own; volatile bool over; int chrome = 100;

        JsView(Proc p)
        {
            this.p = p;
        }
        public static JsView For(Proc p)
        {
            if (!JsLink.Is(p))
                return null;
            var v = new JsView(p);
            v.link = JsLink.For(p);
            v.link.Told += v.Told;
            p.OnRelease(v.End);
            v.link.Send("Runtime.enable");
            v.link.Send("Debugger.enable");
            v.link.Send("Debugger.setSkipAllPauses", new
            {
                skip = true
            });
            v.Settle();
            if (Regex.Match(v.link.Send("Runtime.evaluate", new { expression = "navigator.userAgent" }).ToString(), @"Chrome/(\d+)") is { Success: true } m)
                v.chrome = int.Parse(m.Groups[1].Value);
            p.Mirror = v;
            new Thread(v.Carry) { IsBackground = true, Name = "JavaScript mirror" }.Start();
            return v;
        }
        void End()
        {
            over = true;
            p.Mirror = null;
            foreach (var (id, text) in originals.ToList())
                try
                {
                    link.Send("Debugger.setScriptSource", new
                    {
                        scriptId = id,
                        scriptSource = text
                    }, 3000);
                }
                catch (NotSupportedException e) when (e.Message.Contains("no longer available")) { Log.Write("js: " + ((laid.GetValueOrDefault(id) is { } read && firsts.TryGetValue(id, out var first) ? Swap(id, texts[id], text, read.To(first), true, at => first.LineAt(at) + 1) : Swap(id, texts[id], text, Hunks(texts[id], text), false, at => 0)) ?? "put back")); }
                catch (Exception e) when (Usual(e)) { Log.Write("js: " + e.Message); }
            try
            {
                link.Send("Debugger.disable", null, 1000);
            }
            catch (Exception e) when (Usual(e)) { }
            link.Dispose();
        }
        static bool Usual(Exception e) => e is TimeoutException or NotSupportedException or BadAddress or FormatException;
        public string Title => link.Title; public string Tongue => "JavaScript"; public bool Interprets => true; public bool Foreign(string module) => module != "game";

        // ---- talking to the page ----

        void Settle()
        {
            helper = link.Send("Runtime.evaluate", new
            {
                expression = Helper
            }).GetProperty("result").GetProperty("objectId").GetString();
        }
        void Told(string what, JsonElement with)
        {
            if (what == "Runtime.executionContextsCleared")
            {
                lock (scripts)
                    scripts.Clear();
                helper = null;
                return;
            }
            if (what != "Debugger.scriptParsed")
                return;
            string url = with.GetProperty("url").GetString();
            int length = with.TryGetProperty("length", out var l) ? l.GetInt32() : 1;
            if (length == 0 || url == "" || url.StartsWith("extensions::") || url.StartsWith("node:") || url.StartsWith("electron/") || url.StartsWith("internal/"))
                return;
            var name = Uri.UnescapeDataString(url.Split('?')[0].TrimEnd('/'));
            name = name[(name.LastIndexOf('/') + 1)..];
            int line = with.TryGetProperty("startLine", out var s) ? s.GetInt32() : 0;
            lock (scripts)
            {
                var id = with.GetProperty("scriptId").GetString();
                if (scripts.All(x => x.Id != id))
                    scripts.Add(new Text { Id = id, Url = url, Name = line > 0 ? $"{name}:{line + 1}" : name, Line = line, Length = length });
                all = null;
            }
        }
        static JsonElement Good(JsonElement r)
        {
            if (!r.TryGetProperty("exceptionDetails", out var x))
                return r.GetProperty("result");
            string said = x.TryGetProperty("exception", out var e) && e.TryGetProperty("description", out var d) ? d.GetString().Split('\n')[0] : e.ValueKind == JsonValueKind.Object && e.TryGetProperty("value", out var v) ? v.ToString() : x.GetProperty("text").GetString();
            throw new FormatException($"Line {(x.TryGetProperty("lineNumber", out var l) ? l.GetInt32() + 1 : 1)}: {said}");
        }
        /// <summary>One of the helper's functions, with plain values or the debugger's own names of objects.</summary>
        JsonElement Do(string name, bool byValue, params object[] args)
        {
            object Arg(object a) => a is JsonElement e ? e.TryGetProperty("objectId", out var o) ? new
            {
                objectId = o.GetString()
            } : e.TryGetProperty("unserializableValue", out var u) ? new
            {
                unserializableValue = u.GetString()
            } : e.TryGetProperty("value", out var v) ? new
            {
                value = v
            } : new
            {
            } : new
            {
                value = a
            };
            for (int again = 0; ; again++)
            {
                if (helper == null)
                {
                    lock (gate)
                        if (helper == null)
                        {
                            held = new();
                            all = null;
                            samples.Clear();
                            places.Clear();
                            Settle();
                        }
                }
                try
                {
                    return Good(link.Send("Runtime.callFunctionOn", new
                    {
                        objectId = helper,
                        functionDeclaration = $"function(){{return this.{name}.apply(this,arguments)}}",
                        arguments = args.Select(Arg).ToArray(),
                        returnByValue = byValue
                    }));
                }
                catch (NotSupportedException e) when (again == 0 && link.Alive && (e.Message.Contains("context") || e.Message.Contains("Could not find object"))) { helper = null; } // the page was loaded again
            }
        }
        JsonElement Ask(string name, params object[] args)
        {
            var r = Do(name, true, args);
            return r.TryGetProperty("value", out var v) ? v : default;
        }

        // ---- the mirror ----

        Held Hold(int id, string name, int size)
        {
            if (held.TryGetValue(id, out var h))
            {
                if (name != null)
                    h.Name = name;
                return h;
            }
            lock (gate)
            {
                if (held.TryGetValue(id, out h))
                    return h;
                h = new Held { Id = id, Name = name };
                Place(h, size);
                held[id] = h;
                return h;
            }
        }
        void Place(Held h, int size)
        {
            lock (gate)
            {
                h.Room = Math.Clamp(size + Math.Max(8, size / 2), 12, 1008);
                long need = h.Room * Cell16;
                if (free + need > end)
                {
                    free = p.Alloc(Piece, 0, true);
                    end = free + Piece;
                    pages = pages.Append(new Page { From = free }).ToArray();
                }
                h.At = free;
                free += need;
                var page = pages[^1];
                lock (page)
                    page.All.Add(h);
                h.Was = null;
            }
        }
        Held Around(long at)
        {
            foreach (var g in pages)
                if (at >= g.From && at < g.From + Piece)
                    lock (g)
                    {
                        int lo = 0, hi = g.All.Count - 1;
                        while (lo < hi)
                        {
                            int mid = (lo + hi + 1) / 2;
                            if (Start(g, mid) <= at)
                                lo = mid;
                            else
                                hi = mid - 1;
                        }
                        return hi >= 0 && Start(g, lo) <= at ? g.All[lo] : null;
                    }
            return null;
        }
        static long Start(Page g, int i) => g.All[i].At >= g.From && g.All[i].At < g.From + Piece ? g.All[i].At : g.From; // shortcut: an object that outgrew its place leaves its old one behind, which then counts as nothing's
        public void Touched(long at)
        {
            if (own || Around(at) is not { } h)
                return;
            bool first = h.Cells == null;
            h.Seen = Environment.TickCount64;
            if (first)
                try
                {
                    Fetch(new[] { h });
                }
                catch (Exception e) when (Usual(e)) { }
        }
        void Fetch(IReadOnlyList<Held> l)
        {
            var r = Ask("look", l.Select(h => h.Id).ToArray());
            for (int i = 0; i < l.Count; i++)
                Take(l[i], r[i]);
        }
        void Take(Held h, JsonElement r)
        {
            if (r.ValueKind != JsonValueKind.Array)
            {
                h.Dead = true;
                h.Cells ??= Array.Empty<Cell>();
                return;
            }
            lock (h)
            {
                int n = r.GetArrayLength();
                if (n > h.Room && h.Room < 1008)
                    Place(h, n);
                n = Math.Min(n, h.Room);
                var c = new Cell[n];
                var b = new byte[n * Cell16];
                long now = Environment.TickCount64;
                bool same = h.Cells?.Length == n;
                int i = 0;
                foreach (var e in r.EnumerateArray())
                {
                    if (i >= n)
                        break;
                    var x = new Cell { Name = e[0].GetString(), Type = e[1].GetString()[0] };
                    if (h.Cells != null && i < h.Cells.Length && h.Cells[i].Hot > now)
                        x = h.Cells[i]; // just written: the page has it in a moment
                    else
                        switch (x.Type)
                        {
                            case 'n':
                                x.Number = e[2].ValueKind == JsonValueKind.Number ? e[2].GetDouble() : double.Parse(e[2].GetString().Replace("Infinity", "∞"), Numbers);
                                break;
                            case 'b':
                                x.Number = e[2].GetInt32();
                                break;
                            case 'o':
                            case 'f':
                                x.To = Hold(e[2].GetInt32(), e[3].GetString(), x.Type == 'o' ? e[4].GetInt32() : 0).At;
                                x.Text = e[3].GetString();
                                break;
                            case 'u':
                            case 'l':
                                break;
                            default:
                                x.Text = e[2].GetString();
                                break;
                        }
                    c[i] = x;
                    Bytes(h, i, x).CopyTo(b, i * Cell16);
                    if (same && (h.Cells[i].Type != x.Type || h.Cells[i].Name != x.Name || h.Cells[i].Text != x.Text && x.Type == 'o'))
                        same = false;
                    i++;
                }
                h.Cells = c;
                if (!same)
                    h.Info = null;
                if (h.Was != null && h.Was.AsSpan().SequenceEqual(b))
                    return;
                own = true;
                try
                {
                    if (b.Length > 0)
                        p.Write(h.At, b);
                }
                finally { own = false; }
                h.Was = b;
            }
        }
        static readonly NumberFormatInfo Numbers = new() { PositiveInfinitySymbol = "∞", NegativeInfinitySymbol = "-∞", NaNSymbol = "NaN" };
        byte[] Bytes(Held h, int i, Cell x) => x.Type switch { 'n' => BitConverter.GetBytes(x.Number), 'b' => new[] { (byte)x.Number }, 'u' or 'l' => new byte[8], 'o' => p.Is64 ? BitConverter.GetBytes(x.To) : BitConverter.GetBytes((int)x.To), _ => p.Is64 ? BitConverter.GetBytes(h.At + i * Cell16 + 8) : BitConverter.GetBytes((int)(h.At + i * Cell16 + 8)) }; // texts and functions point at their own second half
        public void Wrote(long at, int length)
        {
            if (own || Around(at) is not { Cells: not null } h)
                return;
            for (int i = (int)((at - h.At) / Cell16); i < h.Cells.Length && h.At + i * Cell16 < at + length; i++)
            {
                object v;
                lock (h)
                {
                    var x = h.Cells[i];
                    long place = h.At + i * Cell16;
                    own = true;
                    try
                    {
                        switch (x.Type)
                        {
                            case 'n':
                                x.Number = p.F64(place);
                                v = new object[] { "n", double.IsFinite(x.Number) ? x.Number : x.Number.ToString(CultureInfo.InvariantCulture) };
                                break;
                            case 'b':
                                x.Number = p.U8(place) != 0 ? 1 : 0;
                                v = new object[] { "b", x.Number };
                                break;
                            case 'o':
                            case 'l':
                            case 'u':
                                x.To = p.ReadPtr(place);
                                if (x.To == 0)
                                {
                                    v = new object[] { "l" };
                                    x.Type = 'l';
                                    break;
                                }
                                if (Around(x.To) is not { } o || o.At != x.To)
                                    return;
                                v = new object[] { "o", o.Id };
                                x.Type = 'o';
                                x.Text = o.Name;
                                h.Info = null;
                                break;
                            default:
                                return;
                        }
                    }
                    finally { own = false; }
                    x.Hot = Environment.TickCount64 + 150;
                    h.Cells[i] = x;
                    h.Was = null;
                }
                try
                {
                    link.Post("Runtime.callFunctionOn", new
                    {
                        objectId = helper,
                        functionDeclaration = "function(i,n,v){this.set(i,n,v)}",
                        arguments = new[] { new { value = (object)h.Id }, new { value = (object)i }, new { value = v } }
                    });
                }
                catch (NotSupportedException) { }
            }
        }
        /// <summary>Keeps what somebody looked at lately up to date.</summary>
        void Carry()
        {
            while (!over && link.Alive)
            {
                Thread.Sleep(50);
                long now = Environment.TickCount64;
                var l = held.Values.Where(h => h.Cells != null && !h.Dead && now - h.Seen < 1500).Take(200).ToList();
                if (l.Count > 0)
                    try
                    {
                        Fetch(l);
                    }
                    catch (Exception e) when (Usual(e) || e is InvalidOperationException) { if (!over) Thread.Sleep(300); }
            }
        }

        // ---- classes and objects ----

        public List<ClassInfo> Classes()
        {
            var have = all;
            if (have != null)
                return have;
            var o = new List<ClassInfo>();
            lock (talking)
            {
                var lex = Lexical();
                void Add(JsonElement l, string home)
                {
                    foreach (var e in l.EnumerateArray())
                        o.Add(new ClassInfo { Id = Tag + Listed + e[0].GetInt32(), Name = e[1].GetString(), Parent = e[3].GetString() is { Length: > 0 } up ? up : null, Module = e[4].GetString() is { Length: > 0 } lib ? lib : home });
                }
                Add(Ask("classes", lex), "game");
                try
                {
                    var fp = Good(link.Send("Runtime.evaluate", new
                    {
                        expression = "Function.prototype"
                    }));
                    var every = link.Send("Runtime.queryObjects", new
                    {
                        prototypeObjectId = fp.GetProperty("objectId").GetString()
                    }, 20000).GetProperty("objects");
                    Add(Ask("more", every), "game");
                    Drop(every);
                }
                catch (Exception e) when (e is NotSupportedException or TimeoutException) { Log.Write("js classes: " + e.Message); } // those sealed inside a bundle
            }
            lock (scripts)
                for (int i = 0; i < scripts.Count; i++)
                    if (!scripts[i].Url.Contains("/_generated"))
                        o.Add(new ClassInfo { Id = File + i, Name = scripts[i].Name, Module = "script" });
            return all = o;
        }
        void Drop(JsonElement o)
        {
            if (o.TryGetProperty("objectId", out var id))
                try
                {
                    link.Post("Runtime.releaseObject", new
                    {
                        objectId = id.GetString()
                    });
                }
                catch (NotSupportedException) { }
        }
        static int IdOf(long id) => (int)(id & 0xFFFFFFFF); static bool IsFile(long id) => id >= File && id < File + 0x100000;
        Field Of(Held h, int i, bool fixedPlace)
        {
            var x = h.Cells[i];
            var f = new Field { Name = x.Name, Owner = h.Name, Offset = i * Cell16, Static = fixedPlace, At = fixedPlace ? h.At + i * Cell16 : 0, Kind = x.Type switch { 'n' => Kind.Double, 'b' => Kind.Byte, _ => Kind.Pointer }, Type = x.Type switch { 'n' => "number", 'b' => "yes or no", 's' => "text", 'f' => "function", 'o' => x.Text, 'u' => "undefined", 'l' => "nothing", 'g' => "big number", 'e' => "can't be read", _ => "symbol" } };
            if (x.Type == 'b')
                f.Names = 1;
            return f;
        }
        public string Word(long names, long value, int size) => names != 1 ? null : value == 0 ? "false" : value == 1 ? "true" : null;
        /// <summary>The page's own variables that aren't window's: made with let, const and class.</summary>
        JsonElement Lexical()
        {
            var names = Array.Empty<string>();
            try
            {
                names = link.Send("Runtime.globalLexicalScopeNames").GetProperty("names").EnumerateArray().Select(x => x.GetString()).Where(x => Regex.IsMatch(x, @"^[\w$]+$")).ToArray();
            }
            catch (NotSupportedException) { }
            return Good(link.Send("Runtime.evaluate", new
            {
                expression = "[" + string.Join(",", names.Select(n => $"(function(){{try{{return ['{n}',{n}]}}catch(e){{return ['',0]}}}})()")) + "]"
            }));
        }
        const string Name = @"[A-Za-z_$][\w$]*", Entry = @"\[(?:\d+|""(?:[^""\\]|\\.)*"")\]"; readonly ConcurrentDictionary<string, (long at, long when)> cells = new();
        /// <summary>The way by names to a value of the mirror, from one of the page's variables: Game.player.health. Null when only something without a name leads there.</summary>
        internal string Way(long at)
        {
            if (Around(at) is not { Dead: false } h || Info(h).Fields.FirstOrDefault(f => h.At + f.Offset == at) is not { } f)
                return null;
            JsonElement road;
            lock (talking)
            {
                var lex = Lexical();
                road = Ask("road", h.Id, lex);
                Drop(lex);
            }
            if (road.GetString() is not { Length: > 0 } to)
                return null;
            var way = to + (Regex.IsMatch(f.Name, "^" + Name + "$") ? "." + f.Name : f.Name[0] == '[' ? f.Name : "[" + JsonSerializer.Serialize(f.Name) + "]");
            if (Find(way) != at)
                return null;
            cells[way] = (at, Environment.TickCount64);
            return way;
        }
        /// <summary>Where such a way leads right now. It is read again about once a second, aside: the page may be busy, and whoever asks may be the window.</summary>
        internal long Reach(string way)
        {
            var has = cells.TryGetValue(way, out var c);
            if (!has || Environment.TickCount64 - c.when > 1000)
            {
                cells[way] = (c.at, Environment.TickCount64);
                System.Threading.Tasks.Task.Run(() =>
                {
                    long now = 0;
                    try
                    {
                        now = Find(way);
                    }
                    catch (Exception e) when (e is FormatException or NotSupportedException or InvalidOperationException or TimeoutException or BadAddress) { }
                    cells[way] = (now, Environment.TickCount64);
                });
            }
            return c.at;
        }
        /// <summary>Only names, points and entries: a way from somebody else's table can't run anything in the game.</summary>
        long Find(string way)
        {
            if (Regex.Match(way, $@"^({Name}(?:\.{Name}|{Entry})*?)(?:\.({Name})|({Entry}))$") is not { Success: true } m || Meant(Talk(m.Groups[1].Value, 0)) is not (var o and not 0) || Around(o) is not { } h)
                return 0;
            Fetch(new[] { h });
            var last = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
            var word = last[0] == '[' && last[1] == '"' ? JsonSerializer.Deserialize<string>(last[1..^1]) : last;
            return Info(h).Fields.FirstOrDefault(f => f.Name == word || f.Name == last) is { } f ? h.At + f.Offset : 0;
        }
        ClassInfo Info(Held h)
        {
            if (h.Cells == null)
                Fetch(new[] { h });
            lock (h)
            {
                if (h.Info is { } have)
                    return have;
                var c = new ClassInfo { Id = Tag + h.Id, Name = h.Name ?? "Object", Module = "game", Fields = new(), Skip = new() };
                for (int i = 0; i < h.Cells.Length; i++)
                {
                    var f = Of(h, i, false);
                    c.Fields.Add(f);
                    int n = Values.Size(f.Kind, p.PtrSize);
                    c.Skip.Add((f.Offset + n, Cell16 - n));
                }
                c.Skip.Add((h.Cells.Length * Cell16, 1 << 16));
                return h.Info = c;
            }
        }
        public ClassInfo Get(long id)
        {
            var listed = all?.FirstOrDefault(c => c.Id == id);
            if (IsFile(id))
                return new ClassInfo { Id = id, Name = listed?.Name, Module = "script", Fields = new() };
            if (held.TryGetValue(IdOf(id), out var h) && listed == null)
                return Info(h);
            if (h == null)
            {
                var n = Ask("names", new[] { IdOf(id) })[0];
                if (n.ValueKind != JsonValueKind.Array)
                    return null;
                h = Hold(IdOf(id), n[0].GetString(), n[1].GetInt32());
            }
            var c0 = Info(h);
            if (listed == null)
                return c0;
            var c = new ClassInfo { Id = id, Name = listed.Name, Parent = listed.Parent, Module = listed.Module, Fields = new(), Skip = c0.Skip };
            if (h.Cells.Length > 0)
                lock (h)
                    for (int i = 0; i < h.Cells.Length; i++)
                        c.Fields.Add(Of(h, i, true));
            if (!samples.TryGetValue(id, out var s))
            {
                s = new();
                if (Instances(id, 1).FirstOrDefault() is var one and not 0 && one != h.At && Around(one) is { } x)
                    s = Info(x).Fields;
                samples[id] = s;
            }
            c.Fields.InsertRange(0, s);
            return c;
        }
        public long ClassAt(long at)
        {
            var h = Around(at);
            return h != null && h.At == at ? Tag + h.Id : 0;
        }
        public string NameAt(long at) => Around(at) is { } h && h.At == at ? h.Name : null;
        public (Look look, string text)? Shown(long v)
        {
            if (Around(v) is not { Cells: { } c } h || h.At == v || (v - h.At) % Cell16 != 8)
                return null;
            int i = (int)((v - h.At) / Cell16);
            if (i >= c.Length)
                return null;
            var x = c[i];
            return x.Type switch
            {
                's' => (Look.Text, "\"" + (x.Text.Length > 200 ? x.Text[..200] + "\u2026" : x.Text).Replace("\n", "\\n") + "\""),
                'f' => (Look.Code, x.Text),
                _ => (Look.Text, x.Text)
            };
        }
        public List<long> Instances(long id, int max)
        {
            if (IsFile(id))
                return new();
            var proto = Do("proto", false, IdOf(id));
            if (!proto.TryGetProperty("objectId", out var pid))
            {
                var n = Ask("names", new[] { IdOf(id) })[0];
                return n.ValueKind == JsonValueKind.Array ? new() { Hold(IdOf(id), n[0].GetString(), n[1].GetInt32()).At } : new();
            }
            var every = link.Send("Runtime.queryObjects", new
            {
                prototypeObjectId = pid.GetString()
            }, 20000).GetProperty("objects");
            var l = Ask("ids", every, max).EnumerateArray().Select(e => Hold(e[0].GetInt32(), e[1].GetString(), e[2].GetInt32()).At).ToList();
            Drop(every);
            return l;
        }
        public List<(string name, long at)> Roots() => Classes().Where(c => c.Module == "game" && !IsFile(c.Id) && !c.Name.Contains('.') && !c.Name.Contains('[') && c.Name != "window").Take(400).Select(c => (c, n: Ask("names", new[] { IdOf(c.Id) })[0], fn: Do("proto", false, IdOf(c.Id)).TryGetProperty("objectId", out _))).Where(x => !x.fn && x.n.ValueKind == JsonValueKind.Array && x.n[1].GetInt32() > 0).OrderByDescending(x => x.n[1].GetInt32()).Take(10).Select(x => (x.c.Name, Hold(IdOf(x.c.Id), x.n[0].GetString(), x.n[1].GetInt32()).At)).ToList();

        // ---- functions, lines, scripts ----

        public List<GameMethod> Methods(long id) => IsFile(id) ? new() : Ask("methods", IdOf(id)).EnumerateArray().Select(e => new GameMethod { Id = e[0].GetInt32(), Name = e[1].GetString(), Owner = e[2].GetString(), Returns = "", Static = e[4].GetInt32() == 1, Written = e[5].GetInt32() == 0, Takes = e[3].EnumerateArray().Select(a => (a.GetString(), (string)null, Kind.Auto)).ToList() }).ToList();
        public GameMethod MethodNamed(string full)
        {
            int cut = full.LastIndexOf('.');
            if (cut <= 0)
                return null;
            var c = Classes().FirstOrDefault(x => x.Name == full[..cut]);
            return c == null ? null : Methods(c.Id).FirstOrDefault(m => m.Name == full[(cut + 1)..]);
        }
        public bool Loose => true;
        public string Invoke(GameMethod m, long self, IReadOnlyList<string> given)
        {
            int it = 0;
            if (!m.Static)
            {
                it = Around(self) is { } h && h.At == self ? h.Id : 0;
                if (it == 0)
                    throw new NotSupportedException("There is no object of that kind any more.");
            }
            try
            {
                var f = Good(link.Send("Runtime.evaluate", new
                {
                    expression = $"(function(it,fn){{return fn.call(it{string.Concat(given.Select(g => "," + (g.Trim() == "" ? "undefined" : IEngine.Bare(g) ? $"(function(){{try{{var v={g};if(v!==undefined)return v}}catch(e){{}}return '{g.Trim()}'}})()" : g)))})}})"
                }));
                var r = Do("run", false, f, it, (int)m.Id);
                return Tell(r);
            }
            catch (FormatException e) { throw new NotSupportedException(e.Message); }
        }
        string Tell(JsonElement r)
        {
            if (r.GetProperty("type").GetString() == "undefined")
                return "Done.";
            if (r.TryGetProperty("unserializableValue", out var u))
                return u.GetString();
            var s = Ask("tell", r).GetString();
            Drop(r);
            return s;
        }
        /// <summary>The object a variable of the page holds under any name it has there: $SM is StateManager. 0 when it is none.</summary>
        internal long Variable(string name)
        {
            try
            {
                return Regex.IsMatch(name, @"^[A-Za-z_$][\w$]*$") ? Meant(Talk(name, 0)) : 0;
            }
            catch (FormatException) { return 0; }
        }
        public string Talk(string code, long it)
        {
            lock (talking)
            {
                var h = Around(it);
                Ask("speak", h != null && h.At == it ? h.Id : 0);
                try
                {
                    return Tell(Good(link.Send("Runtime.evaluate", new
                    {
                        expression = code,
                        replMode = true,
                        awaitPromise = true,
                        userGesture = true
                    })));
                }
                finally { Ask("hush"); }
            }
        }
        public long Meant(string said)
        {
            if (Regex.Match(said ?? "", @"^[^""{]*? #(\d+)( \{|\(|$)") is not { Success: true } m)
                return 0;
            int id = int.Parse(m.Groups[1].Value);
            var n = Ask("names", new[] { id })[0];
            return n.ValueKind == JsonValueKind.Array ? Hold(id, n[0].GetString(), n[1].GetInt32()).At : 0;
        }

        readonly Dictionary<string, string> originals = new(), texts = new(); readonly Dictionary<string, Laid> laid = new(), firsts = new(); /* scripts nobody could read as they are, and how they were at first */ public string SourceWhy
        {
            get; private set;
        }
        /// <summary>The script a function is written in, and its line there.</summary>
        (string script, int line) PlaceOf(int fn)
        {
            if (places.TryGetValue(fn, out var have))
                return have;
            var (o1, o2, _) = Written(fn);
            var o = (o1, o2);
            lock (scripts)
                if (scripts.Any(x => x.Id == o.Item1))
                    return places[fn] = o;
            var mine = Ask("text", fn).GetString();
            lock (texts)
                foreach (var (s, t) in texts)
                    if (mine != "" && t.IndexOf(mine, StringComparison.Ordinal) is >= 0 and var i)
                    {
                        int from;
                        lock (scripts)
                            from = scripts.FirstOrDefault(x => x.Id == s)?.Line ?? 0;
                        return places[fn] = (s, from + t.AsSpan(0, i).Count('\n'));
                    }
            return places[fn] = o; // one PCEngine put there
        }
        (string script, int line, int column) Written(int fn)
        {
            var f = Do("at", false, fn);
            if (!f.TryGetProperty("objectId", out var id))
                return default;
            var r = link.Send("Runtime.getProperties", new
            {
                objectId = id.GetString(),
                ownProperties = true
            });
            (string, int, int) o = default;
            if (r.TryGetProperty("internalProperties", out var l))
                foreach (var x in l.EnumerateArray())
                    if (x.GetProperty("name").GetString() == "[[FunctionLocation]]" && x.TryGetProperty("value", out var v) && v.TryGetProperty("value", out var w))
                        o = (w.GetProperty("scriptId").GetString(), w.GetProperty("lineNumber").GetInt32(), w.TryGetProperty("columnNumber", out var c) ? c.GetInt32() : 0);
            Drop(f);
            return o;
        }
        public int LineOf(GameMethod m)
        {
            var (s, line) = PlaceOf((int)m.Id);
            if (s == null)
                return 0;
            Laid read;
            lock (texts)
                read = laid.GetValueOrDefault(s);
            if (read != null)
            {
                var (_, l0, column) = Written((int)m.Id);
                int from;
                lock (scripts)
                    from = scripts.FirstOrDefault(x => x.Id == s)?.Line ?? 0;
                int near = Place(read.Raw, Math.Max(0, l0 - from), column), best = -1;
                var its = Ask("text", (int)m.Id).GetString();
                if (!string.IsNullOrEmpty(its))
                    for (int k = read.Raw.IndexOf(its, StringComparison.Ordinal); k >= 0; k = read.Raw.IndexOf(its, k + 1, StringComparison.Ordinal))
                        if (best < 0 || Math.Abs(k - near) < Math.Abs(best - near))
                            best = k;
                return read.LineAt(best < 0 ? near : best) + 1;
            }
            lock (texts)
                if (chrome >= 140 && originals.TryGetValue(s, out var first) && scripts.Any(x => x.Id == s) && Ask("text", (int)m.Id).GetString() is { Length: > 0 } mine && first.IndexOf(mine, StringComparison.Ordinal) is >= 0 and var i)
                    line += Hunks(first, texts[s]).Where(h => h.aEnd <= i).Sum(h => texts[s].AsSpan(h.b, h.bEnd - h.b).Count('\n') - first.AsSpan(h.a, h.aEnd - h.a).Count('\n') + (h.a == h.aEnd ? 1 : h.b == h.bEnd ? -1 : 0)); /* what wasn't swapped still counts by the first text */
            lock (scripts)
                return line - (scripts.FirstOrDefault(x => x.Id == s)?.Line ?? 0) + 1;
        }
        string ScriptOf(long id)
        {
            if (IsFile(id))
                lock (scripts)
                    return id - File < scripts.Count ? scripts[(int)(id - File)].Id : null;
            var f = Do("any", false, IdOf(id));
            if (!f.TryGetProperty("objectId", out _))
                return null;
            int n = Ask("kinId", f).GetInt32();
            Drop(f);
            return PlaceOf(n).script;
        }
        public string Source(long id)
        {
            SourceWhy = null;
            var s = ScriptOf(id);
            if (s == null)
            {
                SourceWhy = "Nothing in this object is written in the game's scripts.";
                return null;
            }
            var t = RawOf(s);
            lock (texts)
            {
                if (!laid.TryGetValue(s, out var l) && Laid.Needed(t))
                    l = laid[s] = Laid.Js(t);
                return l?.Text ?? t;
            }
        }
        /// <summary>A script as the game has it now.</summary>
        string RawOf(string s)
        {
            lock (texts)
                if (texts.TryGetValue(s, out var t))
                    return t;
            var got = link.Send("Debugger.getScriptSource", new
            {
                scriptId = s
            }).GetProperty("scriptSource").GetString().Replace("\r\n", "\n");
            lock (texts)
                return texts[s] = got;
        }
        public string Original(long id) => ScriptOf(id) is { } s ? firsts.GetValueOrDefault(s)?.Text ?? originals.GetValueOrDefault(s) : null;
        public string Rewrite(long id, string text)
        {
            var s = ScriptOf(id);
            var was = Source(id);
            if (was == null)
                return SourceWhy;
            text = text.Replace("\r", "");
            if (text == was)
                return null;
            Laid read, now = null;
            lock (texts)
                read = laid.GetValueOrDefault(s);
            if (read != null)
            {
                was = read.Raw;
                now = firsts.GetValueOrDefault(s) is { } first && first.Text == text ? first : read.With(text);
                text = now.Raw;
            }
            var hunks = read == null ? Hunks(was, text) : read.To(now);
            int Shown(int at) => now != null ? now.LineAt(at) + 1 : text.AsSpan(0, Math.Min(at, text.Length)).Count('\n') + 1;
            int from;
            lock (scripts)
                from = scripts.FirstOrDefault(x => x.Id == s)?.Line ?? 0;
            JsonElement r;
            var before = chrome >= 140 ? null : Changing(was, text, hunks);
            try
            {
                r = Edit(s, from, text);
            }
            catch (NotSupportedException e) when (e.Message.Contains("no longer available")) { return Swap(s, was, text, hunks, read != null, Shown) ?? Kept(); }
            catch (NotSupportedException e) { return e.Message; }
            if (Refused(r, from, (line, column) => Shown(Place(text, line, column))) is { } bad)
                return bad;
            string Kept()
            {
                if (read != null)
                    lock (texts)
                    {
                        firsts.TryAdd(s, read);
                        if (firsts[s].Raw == now.Raw)
                            firsts.Remove(s);
                        laid[s] = now;
                    }
                return null;
            }
            // functions the edit passed by still belong to the browser's own copy of the old script: that is edited too, until none is left
            for (int round = 0; before != null && round < 4; round++)
            {
                var left = Left(before);
                if (left.Count == 0)
                    break;
                Log.Write($"js: {left.Count} functions kept the old text");
                var copies = left.Select(Home).Where(x => x != null && (x != s || round > 0)).Distinct().ToList();
                if (round == 3)
                {
                    Changed(s, was, text);
                    Kept();
                    return "Part of the game still runs the old version of this function. Put it back and try once more.";
                }
                foreach (var c in copies)
                    try
                    {
                        Edit(c, from, text);
                    }
                    catch (NotSupportedException e) { Log.Write("js: copy " + c + ": " + e.Message); }
            }
            Changed(s, was, text);
            return Kept();
        }
        JsonElement Edit(string id, int from, string text)
        {
            try
            {
                if (chrome < 140)
                    link.Send("Debugger.getPossibleBreakpoints", new
                    {
                        start = new
                        {
                            scriptId = id,
                            lineNumber = from,
                            columnNumber = 0
                        }
                    }, 30000);
            }
            catch (Exception e) when (e is NotSupportedException or TimeoutException) { Log.Write("js: " + e.Message); } // makes the browser compile every function of it: one that never ran yet would keep its old text
            return link.Send("Debugger.setScriptSource", new
            {
                scriptId = id,
                scriptSource = text,
                allowTopFrameEditing = true
            }, 20000);
        }
        string Refused(JsonElement r, int from, Func<int, int, int> shown)
        {
            if (r.TryGetProperty("exceptionDetails", out var x))
                return $"Line {shown(x.GetProperty("lineNumber").GetInt32() - from - (chrome < 69 ? 1 : 0), x.GetProperty("columnNumber").GetInt32())}: {(x.TryGetProperty("exception", out var e2) && e2.TryGetProperty("description", out var d) ? d.GetString().Split('\n')[0] : x.GetProperty("text").GetString())}";
            if (r.TryGetProperty("status", out var st) && st.GetString() != "Ok")
                return st.GetString() switch
                {
                    "BlockedByActiveGenerator" or "BlockedByActiveFunction" => "A function you changed is running right now. Try again in a moment.",
                    "BlockedByTopLevelEsModuleChange" => "Outside its functions, this script can't change while the game runs.",
                    var o => o
                };
            return null;
        }
        /// <summary>The functions an edit is about, by their old text.</summary>
        List<string> Changing(string was, string text, List<(int a, int aEnd, int b, int bEnd)> hunks)
        {
            var spots = hunks.Select(h => { int a = h.a, e = h.aEnd; while (a < e && char.IsWhiteSpace(was[a])) a++; while (e > a && char.IsWhiteSpace(was[e - 1])) e--; return new[] { a, e }; }).ToArray();
            var all = Every("Function");
            try
            {
                return Ask("around", all, was, spots).EnumerateArray().Where(w => w.ValueKind == JsonValueKind.Array && w[2].GetInt32() == 0).Select(w => was.Substring(w[0].GetInt32(), w[1].GetInt32())).Where(t => !text.Contains(t)).Distinct().ToList();
            }
            finally { Drop(all); }
        }
        List<int> Left(List<string> before)
        {
            if (before.Count == 0)
                return new();
            var all = Every("Function");
            try
            {
                return before.SelectMany(t => Ask("same", all, t).EnumerateArray().Select(e => e.GetInt32())).ToList();
            }
            finally { Drop(all); }
        }
        /// <summary>The script the browser itself says a function is from.</summary>
        string Home(int fn) => Written(fn).script;
        void Changed(string s, string was, string text)
        {
            lock (texts)
            {
                originals.TryAdd(s, was);
                if (originals[s] == text)
                    originals.Remove(s);
                texts[s] = text;
            }
            places.Clear();
        }
    }
}
