using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;

namespace PCEngine
{
    /// <summary>What an AI can do with PCEngine. Every answer is short text: names where there are names, one thing a line, and what was left out is said.</summary>
    public sealed partial class AiTools
    {
        public sealed record Take(string Name, string Type, bool Must, string Says, string[] Of);
        public sealed record Tool(string Name, bool Reads, string Says, Take[] Takes, Func<AiTools, Args, string> Do)
        {
            public JsonObject Schema()
            {
                var props = new JsonObject();
                foreach (var t in Takes)
                {
                    var o = new JsonObject { ["type"] = t.Type, ["description"] = t.Says };
                    if (t.Type == "array")
                        o["items"] = new JsonObject { ["type"] = "string" };
                    if (t.Of != null)
                        o["enum"] = new JsonArray(t.Of.Select(x => (JsonNode)x).ToArray());
                    props[t.Name] = o;
                }
                return new JsonObject { ["name"] = Name, ["description"] = Says, ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = new JsonArray(Takes.Where(t => t.Must).Select(t => (JsonNode)t.Name).ToArray()) }, ["annotations"] = new JsonObject { ["readOnlyHint"] = Reads, ["destructiveHint"] = !Reads, ["openWorldHint"] = false } };
            }
        }
        /// <summary>What came with a call. Numbers and texts are taken for each other, because AIs and command lines mix them.</summary>
        public sealed class Args
        {
            readonly JsonObject o; public Args(JsonObject o) => this.o = o; public string Str(string n, string or = null) => o[n] is null ? or : o[n] is JsonValue v ? v.TryGetValue<string>(out var s) ? s : v.ToJsonString() : o[n].ToJsonString(); public string Must(string n) => Str(n) is { } s && s.Trim() != "" ? s : throw new ArgumentException($"\"{n}\" is missing.");
            public int Int(string n, int or) => Str(n) is not { } s ? or : int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : s.StartsWith("0x") && int.TryParse(s[2..], NumberStyles.HexNumber, null, out v) ? v : throw new ArgumentException($"\"{n}\" should be a whole number."); public bool Yes(string n) => Str(n)?.ToLowerInvariant() is "true" or "yes" or "1";
            /// <summary>A shell can only give text: a JSON list in it is a list too.</summary>
            static string[] Listed(string t)
            {
                if (!t.StartsWith('['))
                    return null;
                try
                {
                    return new Args(new JsonObject { ["x"] = JsonNode.Parse(t) }).List("x");
                }
                catch (System.Text.Json.JsonException) { return null; }
            }
            public string[] List(string n) => o[n] is JsonArray a ? a.Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s : x?.ToJsonString() ?? "null").ToArray() : Str(n) is { Length: > 0 } t ? Listed(t) ?? t.Split(';').Select(x => x.Trim()).ToArray() : Array.Empty<string>();
            public override string ToString() => string.Join(" ", o.Select(x => $"{x.Key}={(Str(x.Key) is { Length: > 60 } l ? l[..60] + "\u2026" : Str(x.Key))}")).Replace("\n", " ");
        }

        readonly Session S; readonly Dispatcher ui; readonly object one = new(); public AiTools(Session s)
        {
            S = s;
            ui = s.Ui; /* not the current thread's: the first to ask for the tools may be at work in the background */
        }
        T On<T>(Func<T> f) => ui.Invoke(f); void On(Action a) => ui.Invoke(a);
        public (string text, bool bad) Run(string name, JsonObject with)
        {
            var t = All.FirstOrDefault(x => x.Name == name);
            if (t == null)
                return ($"There is no tool \"{name}\". There are: {string.Join(", ", All.Select(x => x.Name))}.", true);
            var stray = with.Select(x => x.Key).Where(k => t.Takes.All(x => x.Name != k)).ToList();
            if (stray.Count > 0)
                return ($"{name} doesn't take \"{stray[0]}\". It takes: {string.Join(", ", t.Takes.Select(x => x.Name))}.", true);
            lock (one)
                try
                {
                    var a = new Args(with);
                    if (!t.Reads)
                        On(() => MainWindow.Now?.Panel<LogPanel>("log").Add($"AI: {name} {a}", true));
                    return (t.Do(this, a), false);
                }
                catch (Exception e) when (e is ArgumentException or BadAddress or AsmError or ScriptError or Win32Exception or InvalidOperationException or NotSupportedException or TimeoutException or FormatException or IOException or MissingMethodException or UnauthorizedAccessException or OperationCanceledException) { return (e.Message, true); }
                catch (Exception e) when (e is not OutOfMemoryException) { Log.Write("ai: " + e); return ($"PCEngine made a mistake here ({e.GetType().Name}: {e.Message}). Its log has the details.", true); }
        }

        // ---- small things all of them use ----

        Proc G => S.Game ?? throw new InvalidOperationException("No game is attached. Use games to see what runs, then attach."); IEngine E => (G, S.Shapes?.Engine).Item2 ?? throw new InvalidOperationException("PCEngine doesn't know this game's engine, so there are no classes: " + S.EngineNote + " Use search, code and watch.");
        /// <summary>Does something the session complains about aloud, and gives the complaint to the AI instead.</summary>
        void Tell(Func<bool> f)
        {
            string said = null;
            void Hear(string t) => said = t;
            var ok = On(() => { S.Said += Hear; try { return f(); } finally { S.Said -= Hear; } });
            if (!ok)
                throw new InvalidOperationException(said ?? "That didn't work.");
        }
        static string Hex(long a) => a.ToString("X"); string Name(long a) => On(() => S.InFunction(a) ?? S.Short(a)); string Where(long a) => Name(a) is var n && n == Hex(a) ? n : $"{Hex(a)} {n}";
        static Kind KindOf(string s, Kind or) => s?.Trim().ToLowerInvariant() switch { null or "" => or, "auto" or "any" => Kind.Auto, "byte" or "bool" or "u8" or "i8" => Kind.Byte, "short" or "int16" or "i16" or "u16" => Kind.Int16, "int" or "int32" or "i32" or "u32" => Kind.Int32, "long" or "int64" or "i64" or "u64" => Kind.Int64, "float" or "f32" => Kind.Float, "double" or "f64" => Kind.Double, "text" or "string" => Kind.Text, "bytes" => Kind.Bytes, "pointer" or "ptr" => Kind.Pointer, _ => throw new ArgumentException($"\"{s}\" isn't a type. Types: byte, short, int, long, float, double, pointer, text, bytes.") };
        static string Word(Kind k) => k switch { Kind.Int16 => "short", Kind.Int32 => "int", Kind.Int64 => "long", _ => k.ToString().ToLowerInvariant() }; static readonly string[] Types = { "auto", "byte", "short", "int", "long", "float", "double", "text", "bytes", "pointer" };
        string Lines(IEnumerable<string> l, int max, string none)
        {
            var a = l.Take(max + 1).ToList();
            if (a.Count == 0)
                return none;
            bool more = a.Count > max;
            if (more)
                a.RemoveAt(max);
            return string.Join("\n", a) + (more ? $"\n\u2026 more than {max}. Ask with a narrower find, or a higher max." : "");
        }
        bool Has(string text, string find) => string.IsNullOrWhiteSpace(find) || find.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => text?.Contains(w, StringComparison.OrdinalIgnoreCase) == true);
        ClassInfo ClassOf(string n)
        {
            var all = E.Classes();
            return all.FirstOrDefault(c => c.Name == n) ?? all.FirstOrDefault(c => string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(c => c.Name?.EndsWith("." + n, StringComparison.OrdinalIgnoreCase) == true) ?? (E is JsView js && js.Variable(n) is var held and not 0 ? all.FirstOrDefault(c => c.Name == js.NameAt(held)) : null);
        }
        ClassInfo Class(string n) => ClassOf(n) ?? throw new ArgumentException($"There is no class {n}." + (E.Classes().Where(c => Has(c.Name, n)).OrderBy(c => c.Name.Length).Take(6).Select(c => c.Name).ToList() is { Count: > 0 } l ? " Close: " + string.Join(", ", l) : ""));

        /// <summary>A place the way an AI writes it: an address, a name, game.exe+10, [a+10]+8, a saved value, me (your body, in Unreal and C++ games), or fields: Class.staticField.field, 1F00A0.field, Class.field on the first live object.</summary>
        /// <summary>What a person typed as an address, a type behind it if they like: "1F00A0 float", "game.exe+4A10 > 8", "Player.health".</summary>
        internal (long at, Kind kind, string name, Address by) Given(string text)
        {
            text = text.Trim();
            int cut = text.LastIndexOf(' ');
            var kind = Kind.Auto;
            if (cut > 0 && Types.Contains(text[(cut + 1)..].ToLowerInvariant()))
                (kind, text) = (KindOf(text[(cut + 1)..], Kind.Auto), text[..cut].Trim());
            var (at, f) = Place(text);
            if (!G.TryRead(at, 1, out _))
                throw new ArgumentException($"There is nothing at {Hex(at)} that could be read.");
            return (at, kind != Kind.Auto ? kind : f?.Kind ?? Kind.Int32, f?.Name, Way(text, at));
        }
        /// <summary>What was typed is itself an address that lasts, when it is a way: by pointers, or by names that lead to the same place.</summary>
        Address Way(string text, long at) => text.Contains('>') ? Address.Parse(text) : text.Trim().TrimStart('@') is var t && t.Contains('.') && !t.Contains('+') && Road(t) == at ? new Address { Module = "@" + t } : null;
        (long at, Field field) Place(string s)
        {
            s = s.Trim().TrimStart('@'); /* as ways that last are written */
            _ = G;
            if (Regex.IsMatch(s, "^0x[0-9A-Fa-f]+$"))
                return (Convert.ToInt64(s, 16), null);
            if (On(() => S.Kept.FirstOrDefault(k => k.Name == s && k.At != 0 && k.Code == null)) is { } own)
                return (own.At, new Field { Name = own.Name, Kind = own.Kind, Type = Values.Name(own.Kind) });
            var (at, why) = On(() => { var k = S.Kept.FirstOrDefault(k => k.Name == s); if (k != null) return (k.At, "That value is gone right now."); var a = S.Find(s, out var w); return (a, w); });
            if (at == 0 && Regex.IsMatch(s, @"^[A-Za-z_][\w@?$!.]*(\+|$)") && On(() => S.Studies.All(x => x.Base != G.Main.Base)))
            {
                Study(G.Main.Base);
                at = On(() => S.Find(s, out why));
            }
            if (at != 0)
                return (at, null); // names from the game's file are known once it was read
            var parts = Regex.Matches(s.Replace("->", "."), @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
            if (parts.Length > 0 && parts[0] == "me" && S.Shapes?.Engine is UnrealView or CppView)
            {
                long me = S.Shapes.Engine is UnrealView u ? u.Me() : ((CppView)S.Shapes.Engine).Me()?.At ?? 0;
                if (me == 0)
                    throw new InvalidOperationException("You have no body in the game right now.");
                return parts.Length == 1 ? (me, null) : Walk(me, null, parts, 1);
            }
            if (S.Shapes?.Engine is { } en && en.Classes().FirstOrDefault(x => x.Name == s) is { } whole)
                return (Cheats.One(en, whole.Id).at is var one and not 0 ? one : throw new InvalidOperationException($"No {whole.Name} exists right now."), null);
            if (parts.Length == 1 && S.Shapes?.Engine is JsView js && js.Variable(s) is var held and not 0)
                return (held, null);
            if (parts.Length > 0 && S.Shapes?.Engine is LuaView && Regex.IsMatch(parts[0], "^[A-Za-z_]\\w*$") && parts[0] != "_G" && S.Shapes.Engine.Classes().All(c => c.Name != parts[0]))
                return Place("_G." + s); // a global variable
            if (S.Shapes?.Engine is not { } e || parts.Length < 2 && s[0] != '/')
                throw new ArgumentException($"\"{s}\" leads nowhere: {why ?? "it is 0"}");
            long obj = 0;
            Field f = null;
            int i = 1;
            if (e is RedView red)
                for (int k = parts.Length - 1; k > 0 && obj == 0; k--)
                    if ((obj = red.EntryAt(string.Join(".", parts.Take(k)))) != 0)
                        i = k;
            if (parts[0][0] == '/' && e is GodotView scene && (obj = scene.Node(parts[0])) == 0)
                throw new InvalidOperationException($"Nothing stands at {parts[0]} in the scene right now.");
            if (obj != 0)
            {
            }
            else if (Regex.IsMatch(parts[0], "^(0x)?[0-9A-Fa-f]{4,16}$") && ClassOf(parts[0]) == null)
                obj = Convert.ToInt64(parts[0], 16);
            else
            {
                ClassInfo c = null;
                for (i = parts.Length - 1; i > 0; i--)
                    if (string.Join(".", parts.Take(i)) is var n && (e.Classes().FirstOrDefault(x => x.Name == n) ?? (i == 1 ? ClassOf(n) : null)) is { } x)
                    {
                        c = x;
                        break;
                    }
                if (c == null)
                    throw new ArgumentException($"\"{s}\" leads nowhere: there is no class or place named {parts[0]}.");
                f = e.Get(c.Id).Fields?.FirstOrDefault(x => x.Static && x.At != 0 && x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
                if (f != null)
                {
                    at = f.At;
                    i++;
                }
                else
                {
                    obj = Cheats.One(e, c.Id).at;
                    if (obj == 0)
                        throw new InvalidOperationException($"{c.Name} has no static field {parts[i]}, and no {c.Name} exists right now.");
                }
            }
            return Walk(f != null ? at : obj, f, parts, i);
        }
        /// <summary>Follows names from an object (f null) or from a field: "stats", "Health", "[3]" or "[MaxHealth]" for what lists and dictionaries hold.</summary>
        internal (long at, Field f) Walk(long at, Field f, string[] parts, int i = 0)
        {
            var e = S.Shapes.Engine;
            List<Field> inside = f?.Parts;
            bool start = f == null;
            while (i < parts.Length)
            {
                var name = parts[i];
                if (name[0] == '[')
                {
                    var h = inside != null ? null : e.Holds(at, f);
                    var key = name[1..^1];
                    if (h == null)
                        throw new ArgumentException($"{(f == null ? e.NameAt(at) ?? Hex(at) : f.Name)} is no list PCEngine can read" + (f?.Kind == Kind.Pointer && G.ReadPtr(at) == 0 ? ": it is null right now." : "."));
                    long n = h.Find(key);
                    if (n < 0)
                        n = S.Shapes.Tags.Find(h, key);
                    if (n < 0)
                        throw new ArgumentException($"There is no [{key}] {(f == null ? "" : "in " + f.Name + " ")}right now. " + (h.Count == 0 ? "It is empty." : h.Key == null ? $"It goes from 0 to {h.Count - 1}." : "It has " + string.Join(", ", h.All(40).Select(x => x.name)) + "."));
                    at = h.At(n);
                    i++;
                    start = false;
                    if (h.Plain)
                    {
                        f = Held.As(h.Part(at), name);
                        at += f.Offset;
                    }
                    else
                    {
                        inside = h.Parts;
                        f = new Field { Name = name, Kind = Kind.Auto, Type = "structure of " + string.Join(", ", inside.Select(x => x.Name)), Parts = inside };
                    }
                    continue;
                }
                // a structure's own fields go by both names: "Health.BaseValue"
                Field Of(Func<string, Field> look, out int used)
                {
                    var full = name;
                    for (used = 1; ; used++)
                    {
                        if (look(full) is { } x)
                            return x;
                        if (i + used >= parts.Length || parts[i + used][0] == '[' || used == 4)
                        {
                            used = 1;
                            return null;
                        }
                        full += "." + parts[i + used];
                    }
                }
                int took;
                if (inside != null)
                {
                    f = Of(n => inside.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)), out took) ?? throw new ArgumentException($"It has no {name}. It is made of {string.Join(", ", inside.Select(x => x.Name))}.");
                    at += f.Offset;
                    inside = null;
                    i += took;
                    continue;
                }
                if (!start)
                {
                    if (f.Kind != Kind.Pointer)
                        throw new ArgumentException($"{f.Name} is a {f.Type}, not an object.");
                    at = e.Plain(G.ReadPtr(at));
                    if (at == 0)
                        throw new InvalidOperationException($"{f.Name} is null right now.");
                }
                long obj = e.Home(at);
                start = false;
                f = Of(n => Own(obj, n), out took);
                if (f == null)
                    (at, f) = FieldOf(obj, name);
                else
                    at = f.In(G, obj);
                i += took;
            }
            return (at, f);
        }
        /// <summary>A field of the object at an address by its name, those of the structures inside it included.</summary>
        Field Own(long obj, string name)
        {
            if (S.Shapes?.Engine is not { } en || en.ClassAt(obj) is not (var id and not 0))
                return null;
            var fs = S.Shapes.Fields(id);
            return fs.FirstOrDefault(x => x.Name == name) ?? fs.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        (long at, Field f) FieldOf(long obj, string name)
        {
            var e = S.Shapes?.Engine;
            obj = e?.Home(obj) ?? obj;
            if (Own(obj, name) is { } own)
                return (own.In(G, obj), own);
            var cls = e?.ClassAt(obj) is { } id and not 0 ? e.Get(id) : null;
            var f = cls?.Fields?.FirstOrDefault(x => !x.Static && x.Name == name) ?? cls?.Fields?.FirstOrDefault(x => !x.Static && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? On(() => S.FieldNamed(S.Shapes.ObjectName(obj), name)) ?? e?.Unnamed(name);
            return f == null ? throw new ArgumentException($"{cls?.Name ?? Hex(obj)} has no field {name}.") : (f.In(G, obj), f);
        }
        long At(Args a, string n = "at") => Place(a.Must(n)).at;
        /// <summary>The address of an object: where a field points when a field was named.</summary>
        long Object(string s)
        {
            var (at, f) = Place(s);
            if (f is { Kind: Kind.Pointer })
                at = E.Plain(G.ReadPtr(at));
            if (at == 0)
                throw new InvalidOperationException($"{s} is null right now.");
            return S.Shapes?.Engine?.Home(at) ?? at;
        }

        /// <summary>Waits until the module around an address is understood.</summary>
        Analysis Study(long at)
        {
            for (int i = 0; i < 1200; i++)
            {
                var a = On(() => S.Study(at));
                if (a != null)
                    return a;
                if (On(() => S.ModuleAt(at) == null || S.Studying == null))
                    return null;
                Thread.Sleep(50);
            }
            throw new TimeoutException("Still reading the game's code. Ask again in a moment.");
        }
        GameMethod Method(string full, int given = -1)
        {
            full = Regex.Replace(full, @"\(.*$", "").Trim();
            int cut = full.LastIndexOf('.');
            if (cut <= 0)
                throw new ArgumentException("Write a function as Class.Name.");
            var c = Class(full[..cut]);
            var name = full[(cut + 1)..];
            if (name == "" && full.EndsWith("..ctor"))
            {
                name = ".ctor";
                c = Class(full[..^6]);
            }
            var l = E.Methods(c.Id).Where(m => m.Name == name).ToList();
            for (var up = c; l.Count == 0 && up?.Parent != null && (up = ClassOf(up.Parent)) != null;)
                l = E.Methods(up.Id).Where(m => m.Name == name).ToList();
            return (given < 0 ? null : l.FirstOrDefault(m => m.Asks == given || m.Takes.Count == given)) ?? l.FirstOrDefault() ?? throw new ArgumentException($"{c.Name} has no function {name}. See class {c.Name}.");
        }
        /// <summary>A function of the game's scripts with the others of its name that answer the same kind of thing: who only says the name means them all.</summary>
        List<GameMethod> Same(GameMethod m) => E.Methods((ClassOf(m.Owner) ?? Class(m.Owner)).Id).Where(x => x.Name == m.Name && x.Owner == m.Owner && x.Written && x.Returns == m.Returns).ToList() is { Count: > 0 } l ? l : new() { m };
        long CodeOf(GameMethod m)
        {
            long at = E.Compile(m);
            if (at == 0)
                throw new InvalidOperationException(m.Name + (m.Written ? " is written in the game's script language: read it with source." : " has no machine code of its own (abstract, visual scripting, or not used yet)."));
            return at;
        }
        /// <summary>A place in code: an address, or Class.Function.</summary>
        long CodeAt(string s)
        {
            try
            {
                var (at, f) = Place(s);
                if (f == null)
                    return at;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException && S.Shapes?.Engine != null && s.Contains('.')) { try { return CodeOf(Method(s)); } catch (ArgumentException) { throw e; } }
            return CodeOf(Method(s));
        }

        /// <summary>Data or code: a field named like one, else what CodeAt finds.</summary>
        long Spot(string s)
        {
            try
            {
                return Place(s).at;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return CodeAt(s); }
        }

        int SizeOf(long at) => S.Shapes.SizeOf(at) is var n and not 0 ? n : 0x100; // unknown: a first look
        string Slot(long obj, Slot x)
        {
            var v = x.Value;
            if (x.Look is Look.Object or Look.Class or Look.Pointer && x.Target != 0)
                v = v == Hex(x.Target) ? v : $"{v} @{Hex(x.Target)}";
            return $"+{x.Offset:X} {x.Name ?? "?"} = {v}" + (x.Type != null && x.Look is not (Look.Object or Look.Text) ? $"  ({x.Type})" : x.Name == null ? $"  ({Word(x.Kind)})" : "");
        }
        string Show(long at, Field f) => f.Prop != 0 && f.Kind == Kind.Auto && S.Shapes.Engine?.Holds(at, f) is { } h ? h.Key == null ? $"{h.Count:N0} in a row" : $"{h.All(100000).Count():N0} by name" : S.Shapes.Said(at, f) ?? S.Shapes.Show(f, G.Read(at, f.Kind == Kind.Auto ? 4 : Values.Size(f.Kind, G.PtrSize)));

        // ---- games ----

        [System.Runtime.InteropServices.DllImport("user32")] static extern bool EnumWindows(Seen f, IntPtr l); delegate bool Seen(IntPtr h, IntPtr l); [System.Runtime.InteropServices.DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        string Games(string find)
        {
            var titled = new HashSet<int>();
            EnumWindows((h, _) => { if (IsWindowVisible(h)) { N.GetWindowThreadProcessId(h, out var pid); titled.Add((int)pid); } return true; }, IntPtr.Zero);
            var o = new List<(long mem, string line)>();
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var p in Process.GetProcesses())
                using (p)
                    try
                    {
                        if (p.Id is 0 or 4 || p.Id == Environment.ProcessId)
                            continue;
                        string path = null;
                        try
                        {
                            path = p.MainModule?.FileName;
                        }
                        catch (Win32Exception) { }
                        if (find == null ? !titled.Contains(p.Id) || path?.StartsWith(win, StringComparison.OrdinalIgnoreCase) == true : !Has(p.ProcessName + " " + p.MainWindowTitle, find))
                            continue;
                        o.Add((p.WorkingSet64, $"{p.Id}  {p.ProcessName}.exe  {p.WorkingSet64 >> 20} MB  {p.MainWindowTitle}{(path == null ? "  (needs administrator rights)" : "")}"));
                    }
                    catch (InvalidOperationException) { }
            var here = Installed.Find().Where(g => find == null || Has(g.Name, find)).Select(g => $"{g.Name}{(g.Engine == "" ? "" : "  " + g.Engine)}{(g.Store == "" ? "" : "  " + g.Store)}{(g.Guard == null ? "" : "  WARNING: comes with " + g.Guard)}{(g.Exe == null ? "" : "  " + g.Exe)}").ToList();
            return Lines(o.OrderByDescending(x => x.mem).Select(x => x.line), 40, "Nothing like that runs.") + (here.Count == 0 ? "" : "\n\nInstalled on this PC:\n" + Lines(here, 60, ""));
        }
        string AttachFile(string path)
        {
            if (!Disk.Here(path))
                throw new ArgumentException("Only files on this PC can be read.");
            Tell(() => { try { S.OpenFile(path); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException(e.Message); } });
            for (int i = 0; i < 1200 && On(() => { S.Study(G.Main.Base); return S.Studying != null || S.EngineNote == "Reading the engine\u2026"; }); i++)
                Thread.Sleep(50);
            return Status();
        }
        string Attach(string game)
        {
            Process q;
            if (game.Equals("practice", StringComparison.OrdinalIgnoreCase))
            {
                var exe = Path.Combine(AppContext.BaseDirectory, "Practice64.exe");
                q = Process.GetProcessesByName("Practice64").FirstOrDefault() ?? Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = AppContext.BaseDirectory });
                q.WaitForInputIdle(3000);
            }
            else if (int.TryParse(game, out var pid))
                q = Process.GetProcessById(pid);
            else
                q = Process.GetProcessesByName(Regex.Replace(game, @"\.exe$", "", RegexOptions.IgnoreCase)).OrderByDescending(x => x.MainWindowHandle != IntPtr.Zero).ThenByDescending(x => JsLink.Leads(x)).ThenByDescending(x => x.WorkingSet64).FirstOrDefault() ?? throw new ArgumentException($"No {game} runs. Use games to see what does.");
            if (On(() => S.Game?.Process?.Id) != q.Id)
                Tell(() => { if (MainWindow.Now is { } w) return w.OpenGame(q) ? true : throw new InvalidOperationException(w.ToastText.Text); try { S.Open(q); return true; } catch (Win32Exception e) when (e.NativeErrorCode == 5) { throw new InvalidOperationException("Windows doesn't let PCEngine in. The game runs as administrator (then PCEngine and the AI's program have to as well), or it protects itself."); } });
            for (int i = 0; i < 600 && S.EngineNote == "Reading the engine\u2026"; i++)
                Thread.Sleep(50);
            return Status();
        }
        static readonly string[] Guards = { "EasyAntiCheat", "BEClient", "vgc", "EOSAC", "nProtect", "xigncode", "ACE-Base" };
        string Status()
        {
            if (S.Game == null)
                return "No game is attached.";
            var g = G;
            var o = new StringBuilder($"{(g.File_ != null ? $"The file {g.File_.Path}, not running" : $"{g.Name}.exe, process {g.Process.Id}")}, {(g.Is64 ? "64" : "32")}-bit. Main module {g.Main?.Name} at {Hex(g.Main?.Base ?? 0)}.\nEngine: {S.EngineNote}");
            var e = S.Shapes?.Engine;
            if (e != null)
            {
                o.Append($", {e.Classes().Count:N0} classes");
                if (S.Speaker is { } sp)
                    o.Append($", scripts in {sp.Tongue}");
            }
            if (g.Modules().FirstOrDefault(m => Guards.Any(x => m.Name.StartsWith(x, StringComparison.OrdinalIgnoreCase))) is { } guard)
                o.Append($"\nWARNING: this game runs an anti-cheat ({guard.Name}). Changing it can get the player banned. Ask them first.");
            try
            {
                if (e != null && RootsOf(e) is { Count: > 0 } r)
                    o.Append("\nGood places to start: " + string.Join(", ", r.Select(x => $"{x.name} @{Hex(x.at)}")));
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or NotSupportedException) { }
            On(() => { if (S.Kept.Count > 0) o.Append($"\nSaved values: {S.Kept.Count} (see values)"); if (S.Scripts.Count > 0) o.Append($"\nScripts: {string.Join(", ", S.Scripts.Select(x => x.Name + (x.On ? " (on)" : "")))}"); if (S.Changes.Count > 0) o.Append($"\nCode changed: {string.Join(", ", S.Changes.Select(c => c.Name))}"); if (S.Scanner.Started) o.Append($"\nSearch: {S.Scanner.Count:N0} places left"); if (S.Debugger?.PausedAt is { } p) o.Append($"\nPAUSED at {Where(p.Ip)}"); });
            return o.ToString();
        }
        static List<(string name, long at)> RootsOf(IEngine e) => e switch { UnrealView u => u.Roots(), GodotView g => g.Roots(), LuaView l => l.Roots(), JsView j => j.Roots(), ReView r => r.Roots(), RedView d => d.Roots().Take(40).ToList(), CppView c => c.Roots().Take(12).ToList(), _ => new() };

        // ---- values ----

        string Search(Args a)
        {
            var sc = (G, S.Scanner).Item2;
            var step = a.Str("step") ?? (sc.Started ? "narrow" : "new");
            var how = a.Str("match", "exact");
            var v = a.Str("value");
            var b = a.Str("to");
            var m = how switch
            {
                "exact" => Match.Exact,
                "bigger" => Match.Bigger,
                "smaller" => Match.Smaller,
                "between" => Match.Between,
                "unknown" => Match.Unknown,
                "changed" => Match.Changed,
                "unchanged" => Match.Unchanged,
                "increased" => b == null && v != null ? Match.IncreasedBy : Match.Increased,
                "decreased" => b == null && v != null ? Match.DecreasedBy : Match.Decreased,
                "hidden" => Match.Hidden,
                "group" => Match.Group,
                _ => throw new ArgumentException("match: exact, bigger, smaller, between, unknown, changed, unchanged, increased, decreased, hidden or group.")
            };
            int max = a.Int("max", 20);
            var t = Stopwatch.StartNew();
            if (step == "undo")
            {
                if (!sc.CanUndo)
                    throw new InvalidOperationException("There is no step to go back.");
                On(sc.Undo);
            }
            else if (step == "clear")
            {
                On(sc.Reset);
                return "Search cleared.";
            }
            else if (step != "list")
            {
                if (m is Match.Exact or Match.Bigger or Match.Smaller or Match.Between or Match.Hidden or Match.Group && string.IsNullOrWhiteSpace(v))
                    throw new ArgumentException("\"value\" is missing.");
                if (step == "new")
                    sc.First(KindOf(a.Str("type"), Kind.Auto), m, v, b, null, CancellationToken.None);
                else if (step == "narrow")
                    sc.Next(m, v, b, null, CancellationToken.None);
                else
                    throw new ArgumentException("step: new, narrow, undo, clear or list.");
            }
            long n = sc.Count;
            if (step == "new" && m is Match.Unknown or Match.Hidden && step == "new")
                return "Remembered all of the game's memory. Now let the value change in the game, then narrow with increased, decreased, changed or unchanged" + (m == Match.Hidden ? " (or hidden with the new number)." : ".");
            if (n == 0)
                return "0 places. " + (step == "new" ? "The game may keep it as another type, scaled (a bar often counts to 1.0), or scrambled (match hidden)." : "It was ruled out, or it moved. step=undo goes back.");
            var hits = Owners.Sort(S.Shapes, G, sc, max);
            return $"{n:N0} places, {t.Elapsed.TotalSeconds:0.0} s\n" + string.Join("\n", hits.Select(x => { var h = x.hit; var c = x.own?.Code ?? sc.How(h); if (c is { How: Coder.Way.Plus, Key: 0 }) c = null; string W(byte[] x) => c != null ? c.Show(BitConverter.ToInt32(x)) : Values.Show(h.Kind, x); return $"{(On(() => S.Shapes.Place(h.At)) is { } p ? p : Hex(h.At))}  {Word(h.Kind)}  {(G.TryRead(h.At, h.Before.Length, out var now) ? W(now) : "gone")}{(x.own is { } w ? $"  {w.Name}{(w.Way != null ? $"  yours: {w.Way}" : "")}" : "")}{(c != null ? "  hidden: " + c : "")}"; })) + (n > max ? $"\n\u2026 {n - max:N0} more" : "");
        }
        string ReadAt(Args a)
        {
            var (at, f) = Place(a.Must("at"));
            int n = Math.Clamp(a.Int("count", 1), 1, 4096);
            var k = KindOf(a.Str("type"), f == null ? Kind.Auto : f.Kind);
            if (f != null && a.Str("type") == null)
                return $"{Hex(at)} {f.Owner}.{f.Name} = {Show(at, f)}  ({f.Type})";
            if (k == Kind.Auto)
            {
                var b = new byte[Math.Max(16, n == 1 ? 64 : n)];
                int got = G.ReadSome(at, b, b.Length);
                if (got == 0)
                    throw new BadAddress(at);
                return string.Join("\n", Enumerable.Range(0, (got + 15) / 16).Select(i => { var r = b.AsSpan(i * 16, Math.Min(16, got - i * 16)).ToArray(); return $"{Hex(at + i * 16)}  {string.Join(" ", r.Select(x => x.ToString("X2"))),-47}  {new string(r.Select(x => x is >= 32 and < 127 ? (char)x : '.').ToArray())}"; }));
            }
            if (k is Kind.Text or Kind.Bytes)
            {
                var b = new byte[n == 1 ? 256 : n];
                int got = G.ReadSome(at, b, b.Length);
                if (got == 0)
                    throw new BadAddress(at);
                if (k == Kind.Bytes)
                    return Convert.ToHexString(b, 0, got);
                bool wide = got > 3 && b[0] != 0 && b[1] == 0 && b[2] != 0;
                var s = wide ? Encoding.Unicode.GetString(b, 0, got & ~1) : Encoding.UTF8.GetString(b, 0, got);
                int z = s.IndexOf('\0');
                return z < 0 ? s : s[..z];
            }
            int size = Values.Size(k, G.PtrSize);
            return string.Join("\n", Enumerable.Range(0, n).Select(i => { var b = G.Read(at + i * size, size); return $"{(n > 1 ? $"[{i}] {Hex(at + i * size)} = " : "")}{(k == Kind.Pointer ? Where(BitConverter.ToInt64(b.Concat(new byte[8]).Take(8).ToArray())) : Values.Show(k, b))}"; }));
        }
        string WriteAt(Args a)
        {
            var (at, f) = Place(a.Must("at"));
            var v = a.Must("value");
            var t = a.Str("type");
            var k = t != null ? KindOf(t, Kind.Auto) : f?.Kind ?? On(() => S.Kept.FirstOrDefault(x => x.At == at)?.Kind) ?? throw new ArgumentException("Say the type too: the place has no name that would tell.");
            if (t == null && (k == Kind.Bytes && f is { Prop: not 0 } || f?.Bit >= 0))
            {
                var had = Show(at, f);
                if (On(() => S.Spell(at, f, SlotItem.Bare(v))) is { } bad)
                    throw new ArgumentException(bad);
                return $"{Hex(at)}: {had} -> {Show(at, f)}";
            }
            if (k == Kind.Auto)
                throw new ArgumentException("This field holds several values. Read the object at its address, or give a type.");
            if (k == Kind.Pointer)
            {
                long to = v.Trim() is "null" or "0" ? 0 : Object(v);
                G.WritePtr(at, to);
                return $"{Hex(at)} leads to {(to == 0 ? "null" : Where(to))} now.";
            }
            if (f != null)
                v = S.Shapes.Typed(f.Names, v, Values.Size(k));
            byte[] was = null;
            int len = k is Kind.Text or Kind.Bytes ? Math.Max(1, Values.Parse(k, v)?.Length ?? 0) : Values.Size(k, G.PtrSize);
            if (k == Kind.Text && G.TryRead(at, 4, out var start) && Values.Wide(start))
                len = v.Trim().Length * 2;
            G.TryRead(at, len, out was);
            Tell(() => S.Write(at, k, v, len, out _));
            return $"{Hex(at)}: {(was == null ? "?" : f != null ? S.Shapes.Show(f, was) : Values.Show(k, was))} -> {(f != null ? Show(at, f) : Values.Show(k, G.Read(at, len)))}";
        }
        string Kept(Args a)
        {
            _ = G;
            var act = a.Str("do", "list");
            if (act == "list")
                return On(() => Lines(S.Kept.Select(k => { k.Tick(G); return $"{k.Name} = {k.Value}{(k.Held ? "  HELD" : "")}  {k.Place}  ({Word(k.Kind)}{(k.Stable ? "" : ", lost when the game restarts")})"; }), 200, "Nothing is saved yet. values do=keep saves one."));
            if (act is "undo" or "redo")
                return On(() => { var said = S.Undo(act == "redo"); MainWindow.Now?.ShowChanges(); return said; });
            if (act == "keep")
            {
                var text = a.Must("at");
                var (at, f) = Place(text);
                var k = KindOf(a.Str("type"), f?.Kind ?? Kind.Int32);
                var by = Way(text, at);
                var x = On(() => S.Keep(at, k, 0, a.Str("name") ?? (f == null ? null : f.Name), by));
                if (a.Yes("hold"))
                    On(() => x.Held = true);
                return $"Kept {x.Name} = {x.Value}{(x.Held ? ", held" : "")}.";
            }
            var name = a.Must("name");
            var it = On(() => S.Kept.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) ?? throw new ArgumentException($"No saved value is named {name}.");
            switch (act)
            {
                case "hold":
                    if (a.Str("value") is { } v0)
                        Tell(() => S.Write(it, v0));
                    On(() => { it.Held = false; it.Tick(G); it.Held = true; });
                    return it.Held ? $"{it.Name} stays {it.Value}." : throw new InvalidOperationException("It can't be read right now, so it can't be held.");
                case "release":
                    On(() => it.Held = false);
                    return $"{it.Name} is free again.";
                case "drop":
                    On(() => S.Drop(it));
                    return $"{it.Name} is off the list.";
                case "set":
                    {
                        var v = a.Must("value");
                        Tell(() => S.Write(it, v));
                        On(() => it.Tick(G));
                        return $"{it.Name} = {it.Value}";
                    }
                default:
                    throw new ArgumentException("do: list, keep, set, hold, release or drop.");
            }
        }

        // ---- classes and objects ----

        string Classes(Args a)
        {
            (E as GodotView)?.Renew();
            var l = E.Classes().Where(c => Has(c.Name, a.Str("find")) && Has(c.Module, a.Str("module")));
            if (a.Str("find") == null && a.Str("module") == null)
                l = l.Where(c => !E.Foreign(c.Module));
            var o = l.OrderBy(c => E.Foreign(c.Module)).ThenBy(c => a.Str("find") == null ? 0 : c.Name.Length).ThenBy(c => c.Name);
            return $"{o.Count():N0} classes\n" + Lines(o.Select(c => c.Name + (c.Parent == null ? "" : " : " + c.Parent) + (c.Module == null ? "" : $"  [{c.Module}]")), a.Int("max", 60), "None.") + (E is RedView r && a.Str("find") is { } w && a.Str("module") == null && r.EntriesNamed(w, a.Int("max", 60) + 1).Select(x => $"{x.name} : {x.cls}" + (x.title == null ? "" : $"  \"{x.title}\"")).ToList() is { Count: > 0 } named ? "\nEntries of the game's data (object at=NAME shows one, NAME.field is a place):\n" + Lines(named, a.Int("max", 60), "") : "");
        }
        string OneClass(Args a)
        {
            if (E is RedView r && ClassOf(a.Must("name")) == null && r.Choices(a.Must("name")) is { } all)
                return $"{a.Must("name")}: one of these, by name or number\n" + Lines(all.Where(x => Has(x.Value, a.Str("find"))).OrderBy(x => x.Key).Select(x => $"  {x.Key} {x.Value}"), a.Int("max", 120), "  none");
            var c = Class(a.Must("name"));
            var i = E.Get(c.Id);
            var find = a.Str("find");
            int max = a.Int("max", 120);
            var o = new StringBuilder(c.Name);
            if ((i.Parent ?? c.Parent) is { } up)
                o.Append(" : " + up);
            if (c.Module != null)
                o.Append($"  [{c.Module}]");
            if (c.Parent is "Enum" or "System.Enum" && E.Listed(c.Id) is { Count: > 0 } words)
                return o + "\n" + Lines(words.Where(x => Has(x.Value, find)).OrderBy(x => x.Key).Select(x => $"  {x.Key} {x.Value}"), max, "  none");
            var fs = (i.Fields ?? new()).Where(f => Has(f.Name, find)).ToList();
            string Now(Field f)
            {
                if (f.At == 0 || f.Kind == Kind.Auto)
                    return "";
                try
                {
                    return " = " + Show(f.At, f);
                }
                catch (BadAddress) { return ""; }
            }
            o.Append($"\nFields ({fs.Count}):\n" + Lines(fs.Select(f => f.Static ? $"  static {f.Name}: {f.Type}{Now(f)}{(f.At == 0 ? "" : "  @" + Hex(f.At))}" : $"  {(f.Via > 0 ? "scripts" : f.Via < 0 ? "data" : "")}+{f.Offset:X} {f.Name}: {f.Type}{(f.Owner != null && f.Owner != c.Name && !c.Name.EndsWith("." + f.Owner) ? "  (from " + f.Owner + ")" : "")}"), max, "  none"));
            var ms = E.Methods(c.Id).Where(m => Has(m.Name, find)).ToList();
            o.Append($"\nFunctions ({ms.Count}):\n" + Lines(ms.Select(m => $"  {(m.Result.Trim() == "" ? "" : m.Result.Trim() + " ")}{m.Sign}{(m.Owner != null && m.Owner != c.Name && !c.Name.EndsWith("." + m.Owner) ? "  (from " + m.Owner + ")" : "")}"), max, "  none"));
            return o.ToString();
        }
        string Objects(Args a)
        {
            var c = Class(a.Must("class"));
            int max = Math.Clamp(a.Int("max", 10), 1, 500);
            var l = E.Instances(c.Id, max + 1);
            if (l.Count == 0)
                return $"No {c.Name} exists right now.";
            var want = a.List("fields").SelectMany(x => x.Split(',')).Select(x => x.Trim()).ToArray();
            if (want.Except(E.Get(c.Id).Fields?.Select(f => f.Name) ?? want, StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } no && !no.Any(x => x.Contains('.') || x.StartsWith('+')))
                throw new ArgumentException($"{c.Name} has no field {string.Join(", ", no)}. class name={c.Name} lists them.");
            return Lines(l.Select(at => { string n = E.NameAt(at); var every = S.Shapes.Read(at, Math.Min(0x800, SizeOf(at))).Where(x => x.Name != "vtable").ToList(); var slots = every.Where(x => x.Name != null); if (want.Length == 0 && !slots.Any()) slots = every.Where(x => x.Look != Look.Empty); slots = want.Length > 0 ? slots.Where(x => want.Contains(x.Name, StringComparer.OrdinalIgnoreCase)) : slots.Take(6); return $"{Hex(at)}{(n == c.Name ? "" : " " + n)}  {string.Join("  ", slots.Select(x => $"{x.Name ?? $"+{x.Offset:X}"}={x.Value}"))}"; }), max, "");
        }
        string OneObject(Args a)
        {
            var sh = S.Shapes ?? throw new InvalidOperationException("No game is attached.");
            if (Place(a.Must("at")) is { field: { Kind: not Kind.Pointer } f } box && (f.Parts != null || Listed(box.at, f)))
                return $"{f.Name}: {f.Type} @{Hex(box.at)}" + (f.Parts != null ? "\n" + string.Join("\n", f.Parts.Select(x => $"+{x.Offset:X} {x.Name} = {Show(box.at + x.Offset, x)}  ({x.Type})")) : Contents(box.at, a.Str("find"), a.Int("max", 150), f));
            long at = Object(a.Must("at"));
            int size = a.Int("size", 0);
            if (size <= 0)
                size = SizeOf(at);
            var l = sh.Read(at, Math.Clamp(size, 8, 0x4000));
            var find = a.Str("find");
            bool all = a.Yes("all");
            var o = l.Where(x => (all || x.Look != Look.Empty || x.Name != null) && Has(x.Name ?? x.Value, find));
            return $"{sh.ObjectName(at) ?? "Unknown structure"} @{Hex(at)}{(sh.Engine is RedView red && red.TitleOf(at) is { } title ? $"  \"{title}\"" : "")}\n" + Lines(o.Select(x => Slot(at, x)), a.Int("max", 150), "Nothing but zeros.") + Contents(at, find, a.Int("max", 150));
        }
        /// <summary>What a list or dictionary holds, after its own fields.</summary>
        /// <summary>A list that is kept right here, not behind a pointer.</summary>
        bool Listed(long at, Field f)
        {
            try
            {
                return f is { Prop: not 0, Kind: not (Kind.Bytes or Kind.Pointer) } && S.Shapes?.Engine?.Holds(at, f) != null;
            }
            catch (BadAddress) { return false; }
        }
        string Contents(long at, string find, int max, Field of = null)
        {
            var e = S.Shapes?.Engine;
            Held h;
            try
            {
                h = e?.Holds(at, of);
            }
            catch (BadAddress) { return ""; }
            if (h == null || of == null && h.First >= at && h.First - at < 0x40)
                return "";
            var l = h.All(100000).ToList();
            var o = l.Where(x => Has(x.name, find) || find == null).Take(max).Select(x => $"[{x.name}] " + (h.Plain ? Show(x.at + h.Part(x.at).Offset, h.Part(x.at)) : string.Join(", ", h.Parts.Where(f => f.Kind != Kind.Auto).Select(f => f.Name + " " + Show(x.at + f.Offset, f)))) + $"  @{Hex(Own(x.at))}").ToList();
            long Own(long at)
            { /* a list of objects: the object itself, which can be asked for next, not the place in the list */
                try
                {
                    return h.Plain && h.Part(at) is { Kind: Kind.Pointer } f && e.Plain(G.ReadPtr(at + f.Offset)) is > 0x10000 and var to ? to : at;
                }
                catch (BadAddress) { return at; }
            }
            return $"\nIt holds {l.Count:N0}:\n" + string.Join("\n", o) + (o.Count < l.Count && find == null ? $"\nand {l.Count - o.Count:N0} more" : "");
        }
        string Call(Args a)
        {
            var with = a.List("with");
            if (Plain(a.Must("function")) is { } code)
            {
                var known = On(() => S.Known(code));
                return NativeCall.Run(G, code, Session.ShapeOf(G, Study(code), code, known), with, t => { try { return Spot(t); } catch (Exception e) when (Known(e)) { return null; } });
            }
            var m = Method(a.Must("function"), with.Length);
            if (m.Abstract || m.Generic)
                throw new InvalidOperationException(m.Name + " can't be called by itself.");
            if (with.Length != m.Takes.Count && with.Length != m.Asks && !(E.Loose && with.Length < m.Takes.Count) && E is not RedView /* knows which can be left out */)
                throw new ArgumentException(m.Wants);
            long on = 0;
            int among = 1;
            if (!m.Static)
            {
                on = a.Str("on") is { } s ? Object(s) : E is RedView r && r.YouAs(m) is var you and not 0 ? you : 0;
                if (on == 0)
                    (on, among) = Cheats.One(E, Class(a.Must("function")[..a.Must("function").Split('(')[0].LastIndexOf('.')]).Id);
                if (on == 0)
                    throw new InvalidOperationException($"No {m.Owner} exists right now, and this function works on one.");
            }
            var said = E.Invoke(m, on, Worded(m, with));
            return among > 1 ? $"{said}\nCalled on {Hex(on)}, one of {(among >= 60 ? "many" : among)} there are. on= says which: an address, or a way to it like Class.field." : said;
        }

        // ---- the game's own scripts ----

        IEngine Speaker => (G, S.Speaker).Item2 ?? throw new InvalidOperationException("This game has no script language PCEngine can talk to. Use pseudocode for its code and call for its functions."); ClassInfo Scripted(string n) => Speaker.Script(n) is { } named ? named : Speaker.Classes() is var l && (l.FirstOrDefault(c => c.Name == n) ?? l.FirstOrDefault(c => string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase))) is { } c ? c : throw new ArgumentException($"There is no class or script {n}.");
        string Source(Args a)
        {
            var c = Scripted(a.Must("class"));
            var t = Speaker.Source(c.Id) ?? throw new InvalidOperationException(Speaker.SourceWhy ?? $"{c.Name} has no script text.");
            var l = t.Split('\n');
            int from = Math.Max(1, a.Int("from", 1)), n = a.Int("lines", 200);
            if (a.Str("find") is { } f)
            {
                var at = l.Select((x, i) => (x, i)).Where(x => Has(x.x, f)).ToList();
                return $"{at.Count} of {l.Length} lines\n" + Lines(at.Select(x => $"{x.i + 1}: {(x.x.Length > 300 ? x.x[..300] + "\u2026" : x.x)}"), 80, "None.");
            }
            var part = string.Join("\n", l.Skip(from - 1).Take(n));
            if (part.Length > 40000)
                part = part[..40000] + "\n\u2026 cut: these lines are very long";
            return $"// {c.Name}, lines {from}-{Math.Min(l.Length, from + n - 1)} of {l.Length}\n{part}";
        }
        string ChangeSource(Args a)
        {
            var e = Speaker;
            var c = Scripted(a.Must("class"));
            string t;
            if (a.Yes("restore"))
            {
                t = e.Original(c.Id);
                if (t == null)
                    return "It is the game's own version already.";
            }
            else
            {
                var now = e.Source(c.Id) ?? throw new InvalidOperationException(e.SourceWhy ?? "It has no script text.");
                var old = a.Must("old").Replace("\r", "");
                int n = Regex.Matches(now, Regex.Escape(old)).Count;
                if (n != 1)
                    throw new ArgumentException(n == 0 ? "\"old\" isn't in this script. Copy it exactly, tabs included (see source)." : $"\"old\" is there {n} times. Take more of what is around it.");
                int i = now.IndexOf(old, StringComparison.Ordinal);
                t = now[..i] + (a.Str("new") ?? "").Replace("\r", "") + now[(i + old.Length)..];
            }
            return e.Rewrite(c.Id, t) is { } why ? throw new InvalidOperationException(why) : (e is OsirisView && e.SourceWhy is { } more ? more + " " : "") + (a.Yes("restore") ? "The game runs its own version again." : "The game runs your version now, until it is restored or you detach.");
        }
        /// <summary>A text as Lua writes it.</summary>
        internal static string Quoted(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
        string Console_(Args a) => Speaker.Talk(a.Must("code"), a.Str("it") is { } s ? Object(s) : 0);

        // ---- code ----

        string Listing(Args a)
        {
            long at = CodeAt(a.Must("at"));
            Study(at);
            int n = Math.Clamp(a.Int("count", 40), 1, 600);
            int bytes = 0;
            if (a.Str("count") == null && On(() => S.Study(at)?.Function(at)) is { start: not 0 } f)
            {
                at = f.start;
                bytes = (int)Math.Min(f.end - f.start, 4000);
                n = 300;
            }
            return $"{Where(at)}\n" + On(() =>
            {
                var o = new List<string>();
                long x = at, end = bytes > 0 ? at + bytes : long.MaxValue;
                var st = S.Study(at);
                while (o.Count < n && x < end)
                {
                    if (st?.TableAt(x) is { size: > 0 } t)
                    {
                        if (t.size == 4)
                        {
                            long to = st.Goes(x);
                            bool pick = st.Picks(x);
                            o.Add($"{Hex(x)}  {(pick ? "goes to" : "address")} {S.Label(to, x) ?? Hex(to)}{(pick ? "  ; " + st.Case(x) : "")}{(x == t.start ? pick ? $", the table of a switch, {(t.end - t.start) / 4} places" : $"  ; a list of {(t.end - t.start) / 4} addresses" : "")}");
                            x += 4;
                        }
                        else
                        {
                            int m = (int)Math.Min(16, t.end - x);
                            o.Add($"{Hex(x)}  {string.Join(" ", G.Read(x, m))}{(x == t.start ? "  ; which place each number takes" : "")}");
                            x += m;
                        }
                        continue;
                    }
                    var l = Code.Decode(G, x, n - o.Count, bytes > 0 ? (int)(end - x) : 0);
                    long was = x;
                    foreach (var i in l)
                    {
                        long y = (long)i.IP;
                        if (st?.TableAt(y).size > 0)
                            break;
                        o.Add($"{Hex(y)}  {Code.Text(i, z => S.Label(z, y))}{(S.Comment(y) is { } c ? "  ; " + c : "")}");
                        x = (long)i.NextIP;
                        if (st?.TableAt(x - 1) is { size: > 0 } q)
                        {
                            x = q.start;
                            break;
                        }
                    }
                    if (x == was)
                        break;
                }
                return string.Join("\n", o);
            });
        }
        string PseudoOf(Args a)
        {
            long at = CodeAt(a.Must("at"));
            var st = Study(at);
            long start = st?.Function(at).start is { } x and not 0 ? st.Owner(x) is var o and not 0 ? o : x : On(() => S.FunctionMade(at, true)?.start ?? at);
            var known = On(() => S.Known(start));
            var p = Pseudo.Of(G, st, start, known);
            if (p.Lines.Count == 0)
                throw new InvalidOperationException(p.Why ?? "This function can't be read.");
            return $"// {Where(start)}{(p.Why == null ? "" : "\n// " + p.Why)}\n{p}";
        }
        string CallGraph(Args a)
        {
            long at = Spot(a.Must("at"));
            var st = Study(at);
            long f = st?.Home(at) ?? 0;
            if (f == 0)
                throw new ArgumentException("No function there.");
            string N(long x) => On(() => S.Label(x));
            if (a.Str("to") is { } goal)
            {
                long t = st.Home(Spot(goal));
                if (t == 0)
                    throw new ArgumentException($"{goal} isn't in a function of {st.Module.Name}.");
                var w = st.Ways(f, t);
                bool back = w.Count == 0 && f != t;
                if (back)
                    w = st.Ways(t, f);
                if (w.Count == 0)
                    return $"No calls lead from {N(f)} to {N(t)} or back. It may go through a pointer; debug do=stop there shows who came.";
                return (back ? $"Only the other way round, from {N(t)} to {N(f)}:\n" : "") + string.Join("\n", w.Select(x => $"{N(x.from)} -> {N(x.to)}"));
            }
            int deep = Math.Clamp(a.Int("depth", 1), 1, 4), max = a.Int("max", 80), n = 0;
            var o = new StringBuilder();
            void Tree(long x, bool callers, int k, HashSet<long> seen)
            {
                foreach (var y in callers ? st.CallersOf(x) : st.CallsFrom(x))
                {
                    if (++n > max)
                        return;
                    bool again = !seen.Add(y);
                    o.Append(' ', k * 2).Append(N(y)).Append(again ? "  (see above)" : "").Append('\n');
                    if (!again && k < deep)
                        Tree(y, callers, k + 1, seen);
                }
            }
            foreach (var up in new[] { true, false })
            {
                n = 0;
                var l = up ? st.CallersOf(f) : st.CallsFrom(f);
                o.Append(up ? $"{N(f)}, {Hex(f)}\n{l.Count} callers{(l.Count == 0 ? " by name; maybe through a pointer" : "")}\n" : $"calls {l.Count}\n");
                Tree(f, up, 1, new() { f });
                if (n > max)
                    o.Append("  \u2026 (max shows more)\n");
            }
            return o.ToString().TrimEnd();
        }
        string FindCode(Args a)
        {
            var picks = new[] { (Seek.Text, "text"), (Seek.Number, "number"), (Seek.Bytes, "bytes") }.Where(x => a.Str(x.Item2) != null).ToList();
            if (picks.Count != 1)
                throw new ArgumentException("Give one of text, number and bytes.");
            var (how, key) = picks[0];
            long at = a.Str("module") is { } mod ? (G.Mod(mod) ?? throw new ArgumentException($"No module {mod}.")).Base : G.Main.Base;
            var st = Study(at) ?? throw new InvalidOperationException("This module can't be read.");
            var l = CodeSearch.Find(st, how, a.Str(key), out var cut, n => On(() => S.Find(n, out _)));
            return $"{(cut ? "More than " : "")}{l.Count} places in {st.Module.Name}\n" + On(() => Lines(l.Select(h => $"{Where(h.At)}  {(st.IsCode((int)(h.At - st.Base)) ? Code.Text(Code.Decode(G, h.At, 1).FirstOrDefault(), y => S.Label(y, h.At)) : "data")}{(h.How == "" ? "" : "  (" + h.How + ")")}"), a.Int("max", 60), "None."));
        }
        string ImportsOf(Args a)
        {
            long at = a.Str("module") is { } mod ? (G.Mod(mod) ?? throw new ArgumentException($"No module {mod}.")).Base : G.Main.Base;
            var st = Study(at) ?? throw new InvalidOperationException("This module can't be read.");
            var find = a.Str("find");
            var o = new StringBuilder();
            o.Append("Sections: ").AppendJoin(", ", st.Sections.Select(s => $"{s.name} +{s.at:X} {s.size >> 10} KB{(s.code ? " code" : s.write ? " data" : "")}")).Append('\n');
            var l = st.Imports.Select(x => (x.Key, x.Value, about: x.Value.IndexOf('!') is > 0 and var c ? ImportsPanel.About(x.Value[..c], x.Value[(c + 1)..]) : "")).Where(x => Has(x.Value + " " + x.about, find)).OrderByDescending(x => st.CountTo(st.Base + x.Key)).ToList();
            o.Append(l.Count).Append(" imports\n").Append(Lines(l.Select(x => $"{Hex(st.Base + x.Key)}  {x.Value}  {st.CountTo(st.Base + x.Key)} uses{(x.about == "" ? "" : "  " + x.about)}"), a.Int("max", 60), "None."));
            var e = st.Exports.Where(x => Has(x.Value, find)).ToList();
            o.Append('\n').Append(e.Count).Append(" exports\n").Append(Lines(e.Select(x => $"{Hex(st.Base + x.Key)}  {x.Value}"), a.Int("max", 60), "None."));
            var t = st.Types.Where(x => Has(x.Value, find)).OrderByDescending(x => st.CountTo(st.Base + x.Key)).ToList();
            if (st.Types.Count > 0)
                o.Append('\n').Append(t.Count).Append(" numbers of types\n").Append(Lines(t.Select(x => $"{Hex(st.Base + x.Key)}  {x.Value}  {st.CountTo(st.Base + x.Key)} uses"), a.Int("max", 60), "None."));
            return o.ToString();
        }
        string Refs(Args a)
        {
            long at = Spot(a.Must("at"));
            Study(at);
            var l = On(() => S.RefsTo(at));
            return $"{l.Count} uses of {Where(at)}\n" + Lines(l.Select(r => { var i = r.kind == RefKind.Data ? "" : S.Study(r.from)?.TableAt(r.from).size > 0 ? "a switch goes here" : Code.Decode(G, r.from, 1).Select(q => Code.Text(q, y => S.Label(y, r.from))).FirstOrDefault(); return $"{r.kind.ToString().ToLowerInvariant()}  {Where(r.from)}  {i}"; }), a.Int("max", 60), "None in the modules read so far.");
        }
        string Functions(Args a)
        {
            var find = a.Str("find");
            long at = a.Str("module") is { } mod ? (G.Mod(mod) ?? throw new ArgumentException($"No module {mod}.")).Base : G.Main.Base;
            var st = Study(at);
            if (st == null)
                throw new InvalidOperationException("This module can't be read.");
            var o = new List<string>();
            On(() => { foreach (var (k, v) in S.Calls.Where(c => Has(c.Value, find)).Take(400)) o.Add($"{Hex(k)}  {v}"); });
            foreach (var s in st.Starts)
            {
                long x = st.Base + s;
                if (find == null && st.IsLibrary(x))
                    continue;
                var n = On(() => S.Named(x));
                if (n != null && Has(n, find) && !S.Calls.ContainsKey(x))
                    o.Add($"{Hex(x)}  {n}");
                if (o.Count > 2000)
                    break;
            }
            return $"{st.Starts.Length:N0} functions in {st.Module.Name}{(st.CommonCount > 0 ? $", {st.CommonCount:N0} of them the compiler's libraries" : "")}. Named{(find == null ? "" : " like that")}:\n" + Lines(o, a.Int("max", 60), "None.");
        }
        string Strings(Args a)
        {
            long at = a.Str("module") is { } mod ? (G.Mod(mod) ?? throw new ArgumentException($"No module {mod}.")).Base : G.Main.Base;
            var st = Study(at) ?? throw new InvalidOperationException("This module can't be read.");
            var find = a.Must("find");
            return Lines(st.Strings.Where(s => Has(s.Text, find)).OrderByDescending(s => s.Uses > 0).ThenBy(s => s.Text.Length).Select(s => $"{Hex(st.Base + s.At)}  {s.Uses} uses  \"{(s.Text.Length > 160 ? s.Text[..160] + "\u2026" : s.Text)}\""), a.Int("max", 40), "No text like that.");
        }
        string Patch(Args a)
        {
            if (a.Str("do") == "cheat")
            {
                long c0 = CodeAt(a.Must("at"));
                var name = a.Must("name");
                return On(() => { var l = CheatOf(S.Changes.FirstOrDefault(c => c0 >= c.At && c0 < c.At + c.Length) ?? throw new ArgumentException("Nothing is changed there."), name); MainWindow.Now?.ShowChanges(); return $"{name} is a cheat now, and on: {l}"; });
            }
            if (a.Str("do") == "undo")
            {
                long u = a.Str("at") is { } s0 ? CodeAt(s0) : 0;
                int n = On(() => { var l = S.Changes.Where(c => u == 0 || u >= c.At && u < c.At + c.Length).ToList(); foreach (var c in l) S.PutBack(c); MainWindow.Now?.ShowChanges(); return l.Count; });
                return n == 0 ? "Nothing was changed there." : $"{n} put back.";
            }
            long at = CodeAt(a.Must("at"));
            var text = a.Must("code").Trim();
            byte[] b;
            var first = Code.Decode(G, at, 1).FirstOrDefault();
            if (first.Length == 0)
                throw new BadAddress(at);
            if (text.Equals("nothing", StringComparison.OrdinalIgnoreCase))
                b = Enumerable.Repeat((byte)0x90, first.Length).ToArray();
            else if (Regex.IsMatch(text, @"^([0-9A-Fa-f]{2}\s*)+$") && text.Length > 2)
                b = Convert.FromHexString(Regex.Replace(text, @"\s", ""));
            else
            {
                var o = new List<byte>();
                foreach (var line in text.Split('\n', ';').Select(x => x.Trim()).Where(x => x != ""))
                    o.AddRange(On(() => Assembler.Line(line, at + o.Count, G.Is64, S.Symbols)));
                b = o.ToArray();
            }
            int whole = 0;
            foreach (var i in Code.Decode(G, at, 64))
            {
                if (whole >= b.Length)
                    break;
                whole += i.Length;
            }
            int put = b.Length;
            b = b.Concat(Enumerable.Repeat((byte)0x90, Math.Max(0, whole - put))).ToArray();
            if (S.Shapes.Region(at)?.Code != true)
                throw new ArgumentException("That isn't code. Use write for values.");
            On(() => { S.Replace(at, b, a.Str("name") ?? "AI change"); MainWindow.Now?.ShowChanges(); });
            return $"Changed {put} bytes{(b.Length > put ? $" and filled {b.Length - put} left over with nop" : "")}:\n" + On(() => string.Join("\n", Code.Decode(G, at, 32, b.Length).Select(i => $"{Hex((long)i.IP)}  {Code.Text(i, y => S.Label(y, (long)i.IP))}")));
        }
        /// <summary>A function that is only machine code: an address or a name of the program itself. Null when it is a class's.</summary>
        long? Plain(string s)
        {
            GameMethod m = null;
            if (S.Shapes?.Engine != null)
                try
                {
                    m = Method(s);
                }
                catch (Exception e) when (Known(e)) { }
            if (m is { Bare: false })
                return null;
            long at = m?.Code ?? CodeAt(s), start = Study(at)?.Function(at).start ?? at;
            return start == at ? at : throw new ArgumentException($"{Where(at)} is in the middle of a function. It begins at {Hex(start)}.");
        }
        string Always(Args a)
        {
            if (Plain(a.Must("function")) is { } code)
                return On(() => S.Always(code, a.Str("answer"))) is { } bad ? throw new InvalidOperationException(bad) : $"{Where(code)} {(a.Str("answer") is { } x ? "always answers " + x : "does nothing")} now. patch do=undo at={Hex(code)} puts it back.";
            var m = Method(a.Must("function"));
            if (m.Written)
                return Same(m).Select(x => E.Always(x, a.Str("answer"))).FirstOrDefault(x => x != null) is { } not ? throw new InvalidOperationException(not) : $"{m.Owner}.{m.Name} {(a.Str("answer") is { } w ? "always answers " + w : "does nothing")} now. change_source with restore puts it back.";
            long at = CodeOf(m);
            return On(() => S.Always(m, at, a.Str("answer"))) is { } why ? throw new InvalidOperationException(why) : $"{m.Owner}.{m.Name} {(a.Str("answer") is { } v ? "always answers " + v : "does nothing")} now. patch do=undo puts it back.";
        }
        string Script(Args a)
        {
            _ = G;
            var act = a.Str("do", "list");
            if (act == "list")
                return On(() => Lines(S.Scripts.Select(x => $"{x.Name}{(x.On ? "  (on)" : "")}"), 200, "No scripts yet."));
            if (act == "hook")
            {
                long at = CodeAt(a.Must("at"));
                Study(at);
                return On(() => S.HookText(at));
            }
            var name = a.Must("name");
            var it = On(() => S.Scripts.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (act == "write")
            {
                var t = a.Must("text");
                bool lua = a.Yes("lua") || it?.Lua == true;
                if (it != null && it.Lua != lua)
                    throw new ArgumentException($"{name} is written in {(it.Lua ? "Lua" : "assembler")}. Take another name.");
                var bad = lua ? LuaCheck(t) : On(() => PCEngine.Script.Check(G, S.Symbols, t));
                if (bad != null)
                    throw new ArgumentException(bad);
                On(() => { if (it != null) { it.On = false; it.Text = t; } else { it = new SavedScript(S, name, t) { Lua = lua }; S.Scripts.Add(it); S.SaveScripts(); } });
                if (!a.Yes("on"))
                    return $"Saved {name}. script do=on runs it.";
                act = "on";
            }
            if (it == null)
                throw new ArgumentException($"There is no script {name}.");
            switch (act)
            {
                case "read":
                    return it.Text;
                case "output":
                    return On(() => it.Printed == "" ? "It printed nothing." : it.Printed.TrimEnd());
                case "remove":
                    On(() => { it.On = false; S.Scripts.Remove(it); S.SaveScripts(); });
                    return $"{name} is gone.";
                case "on":
                case "off":
                    On(() => { it.Problem = null; it.On = act == "on"; });
                    if (it.Lua && act == "on" && it.Problem == null)
                        return $"{name} runs. script do=output shows what it prints.";
                    if (it.On != (act == "on"))
                        throw new InvalidOperationException(it.Problem ?? "It didn't work.");
                    return $"{name} is {act}." + (it.On && !it.Lua && it.Live.Written.Count > 0 ? " It changed " + string.Join(", ", it.Live.Written.Select(w => Where(w.at))) + "." : "");
                default:
                    throw new ArgumentException("do: list, read, write, on, off, remove, hook or output.");
            }
        }
        string Signature(Args a)
        {
            long at = CodeAt(a.Must("at"));
            var m = S.ModuleAt(at) ?? throw new ArgumentException("That isn't in one of the game's files.");
            return Code.Signature(G, m, at) ?? throw new InvalidOperationException("No pattern of up to 96 bytes finds only this place.");
        }
        string PathsTo(Args a)
        {
            long at = At(a);
            using var stop = new CancellationTokenSource(Math.Clamp(a.Int("seconds", 40), 1, 300) * 1000);
            try
            {
                var l = Paths.Find(G, at, a.Int("depth", 5), stop: stop.Token);
                return $"{l.Count} ways to {Hex(at)} that should survive a restart. Restart the game and check which still lead there.\n" + Lines(l.OrderBy(x => x.Steps.Length).Select(x => x.ToString()), a.Int("max", 25), "None. Try a greater depth, or the start of the object instead of the field.");
            }
            catch (OperationCanceledException) { throw new TimeoutException("Too many ways to follow in that time. Lower the depth or give it more seconds."); }
        }
        string NameIt(Args a)
        {
            long at = Spot(a.Must("at"));
            if (a.Str("name") is { } n && On(() => S.SetName(at, n)) is { } why)
                throw new ArgumentException(why);
            if (a.Str("comment") is { } c)
                On(() => S.SetComment(at, c));
            return Where(at) + (On(() => S.Comment(at)) is { } t ? "  ; " + t : "");
        }
        string MemoryOver(string act)
        {
            var map = G.Map();
            if (act == "mark")
            {
                On(() => S.MarkMemory(map));
                return "Marked. Make the game do something (load a level, spawn an enemy), then ask with do=new.";
            }
            if (act == "usage")
                return On(() => S.Heap.Count == 0 ? "Not measured yet." : "Heap, seconds ago: size. " + string.Join(", ", S.Heap.Where((x, i) => i % Math.Max(1, S.Heap.Count / 40) == 0 || i == S.Heap.Count - 1).Select(x => $"{Session.Clock - x.t:0}: {MapDiff.Size((long)x.v)}")));
            if (act != "new")
                throw new ArgumentException("do: mark, new or usage.");
            var then = On(() => S.MemoryMark) ?? throw new InvalidOperationException("Mark a moment first (do=mark).");
            var l = MapDiff.Beyond(map, then);
            var gone = MapDiff.Beyond(then, map);
            return $"{MapDiff.Size(l.Sum(r => r.Size))} new, {MapDiff.Size(gone.Sum(r => r.Size))} given back since the mark.\n" + Lines(l.OrderByDescending(r => r.Size).Select(r => $"{Hex(r.Base)}  {MapDiff.Size(r.Size),9}  {r.Use}"), 40, "Nothing new.");
        }
        string Memory(Args a)
        {
            if (a.Str("do") is { } act)
                return MemoryOver(act);
            var find = a.Str("find");
            if (a.Str("at") is { } s)
            {
                long at = Place(s).at;
                var r = S.Shapes.Region(at) ?? throw new BadAddress(at);
                return $"{Where(at)}\n{Hex(r.Base)}-{Hex(r.Base + r.Size)}  {r.Use}, {r.Rights}";
            }
            return Lines(G.Modules().Where(m => Has(m.Name, find)).Select(m => $"{Hex(m.Base)}  {m.Size >> 10,8:N0} KB  {m.Name}"), 80, "None.");
        }

        // ---- watching and stopping ----

        string Watch_(Args a)
        {
            var text = a.Must("at");
            var kind = a.Str("for", "write");
            long at = kind == "run" ? CodeAt(text) : Place(text).at;
            int ms = Math.Clamp(a.Int("ms", 3000), 100, 60000), size = a.Int("size", 4);
            var k = kind switch
            {
                "write" => Watch.Write,
                "access" => Watch.Access,
                "run" => Watch.Run,
                _ => throw new ArgumentException("for: write, access or run.")
            };
            bool had = S.Debugger?.Attached == true;
            var d = On(S.Debug);
            var p = d.Add(at, size, k);
            try
            {
                Thread.Sleep(ms);
            }
            finally { d.Remove(p); if (!had) On(S.StopDebug); }
            var l = p.Touches.Values.OrderByDescending(x => x.Count).ToList();
            if (l.Count == 0)
                return $"Nothing {(k == Watch.Run ? "ran" : k == Watch.Write ? "wrote" : "touched")} it in {ms / 1000.0:0.0} s. Make it happen in the game while watching (a higher ms).";
            foreach (var t in l.Take(1))
                Study(t.Ip);
            return Lines(l.Select(t => { var i = k == Watch.Run ? Code.Decode(G, t.Ip, 1).FirstOrDefault() : Code.Before(G, t.Ip, t.Last, at); long x = i.Length == 0 ? t.Ip : (long)i.IP; return $"{t.Count}x  {Where(x)}  {(i.Length == 0 ? "" : On(() => Code.Text(i, y => S.Label(y, x))))}\n      {string.Join(" ", Regs(t.Last))}"; }), 12, "") + "\npseudocode at one of these explains the function around it.";
        }
        IEnumerable<string> Regs(Registers r) => r.Names.Select((n, i) => $"{n}={Hex(r.R[i])}{(S.Shapes?.ObjectName(r.R[i]) is { } o ? "(" + o + ")" : "")}");
        string Debug(Args a)
        {
            _ = G;
            var act = a.Must("do");
            var d = S.Debugger;
            string Now()
            {
                if (S.Debugger?.PausedAt is not { } r)
                    return "The game runs.";
                Study(r.Ip);
                var x = Enumerable.Range(0, 16).Where(i => r.Xmm != null && r.Xmm[i] != 0).Take(8).Select(i => $"xmm{i}={r.Xmm[i].ToString("0.###", CultureInfo.InvariantCulture)}");
                return $"PAUSED at {Where(r.Ip)}{(S.Debugger.Why is { } w ? " (" + w + ")" : "")}\n{string.Join("\n", On(() => Code.Decode(G, r.Ip, 6).Select((i, n) => (n == 0 ? "> " : "  ") + Hex((long)i.IP) + "  " + Code.Text(i, y => S.Label(y, (long)i.IP)))))}\n{string.Join(" ", Regs(r))}\n{string.Join(" ", x)}";
            }
            string Step(Action s)
            {
                if (d?.PausedAt is not { } was)
                    throw new InvalidOperationException("The game isn't paused. debug do=stop at=... first.");
                s();
                var c = Stopwatch.StartNew();
                while (c.ElapsedMilliseconds < 3000 && (d.PausedAt == null || ReferenceEquals(d.PausedAt, was)))
                    Thread.Sleep(5);
                return Now();
            }
            switch (act)
            {
                case "stop":
                    {
                        long at = CodeAt(a.Must("at"));
                        d = On(S.Debug);
                        var p = d.Points.FirstOrDefault(x => x.At == at && x.Kind == Watch.Run) ?? d.Add(at, 1, Watch.Run, a.Str("log") == null);
                        try
                        {
                            d.SetCondition(p, a.Str("if"));
                            d.SetLog(p, a.Str("log"));
                        }
                        catch (AsmError) { d.Remove(p); throw; }
                        On(() => MainWindow.Now?.Redraw());
                        if (a.Str("log") != null)
                            return $"Writes a line each time {Where(at)} runs. debug do=lines shows them.";
                        var c = Stopwatch.StartNew();
                        int ms = a.Int("ms", 3000);
                        while (d.PausedAt == null && c.ElapsedMilliseconds < ms)
                            Thread.Sleep(10);
                        return d.PausedAt != null ? Now() : $"Set. The game hasn't come by yet; debug do=state looks again.";
                    }
                case "remove":
                    {
                        if (d == null)
                            return "No breakpoints.";
                        long at = a.Str("at") is { } s ? CodeAt(s) : 0;
                        int n = 0;
                        foreach (var p in d.Points.Where(p => at == 0 || p.At == at).ToList())
                        {
                            d.Remove(p);
                            n++;
                        }
                        if (d.PausedAt != null)
                            d.Run();
                        if (at == 0)
                            On(S.StopDebug);
                        On(() => MainWindow.Now?.Redraw());
                        return $"{n} removed.";
                    }
                case "list":
                    return d == null ? "No breakpoints." : Lines(d.Points.Select(p => $"{Where(p.At)}  {p.Kind.ToString().ToLowerInvariant()}  {p.Hits} hits"), 100, "No breakpoints.");
                case "state":
                    return Now();
                case "run":
                    if (d?.PausedAt == null)
                        return "The game runs already.";
                    d.Run();
                    return "Running.";
                case "into":
                    return Step(() => d.StepInto());
                case "over":
                    return Step(() => d.StepOver());
                case "out":
                    return Step(() => d.StepOut());
                case "stack":
                    {
                        if (d?.PausedAt is not { } r)
                            throw new InvalidOperationException("The game isn't paused.");
                        return string.Join("\n", Code.Frames(G, r).Select(f => Where(f.R.Ip) + (f.Guess ? "  (likely)" : "")));
                    }
                case "lines":
                    {
                        if (d == null)
                            return "None.";
                        var o = new List<string>();
                        while (o.Count < 200 && d.ForAi.TryDequeue(out var l))
                            o.Add(l);
                        return o.Count == 0 ? "None since the last look." : string.Join("\n", o);
                    }
                default:
                    throw new ArgumentException("do: stop, remove, list, state, run, into, over, out, stack or lines.");
            }
        }

        // ---- the list ----

        static Take T(string name, string says, bool must = false, string type = "string", params string[] of) => new(name, type, must, says, of.Length == 0 ? null : of); static Take M(string name, string says) => T(name, says, true); static Take O(string name, string says) => T(name, says); static Take I(string name, string says) => T(name, says, false, "integer"); static Take B(string name, string says) => T(name, says, false, "boolean"); static Take L(string name, string says) => T(name, says, false, "array");
        const string AnyPlace = "Address (hex), name, game.exe+1A20, [base+10]+8, or fields by name: Class.staticField.field, 1F00A0.field, me.field (your body, in Unreal and C++ games)"; const string CodePlace = "Address, function name, or Class.Function";
        public static readonly Tool[] All =
        {
            new("games", true, "Lists running programs PCEngine could attach to, then the games installed on this PC with their engine and their program, which attach can read without running it.", new[] { T("find", "Part of a name; also finds programs without a window") }, (t, a) => t.Games(a.Str("find"))),
            new("attach", false, "Opens a running game and reads its engine. \"practice\" starts PCEngine's own practice game. With file instead: reads an .exe or .dll from disk without running it (code, strings, references, pseudocode, patch).", new[] { O("game", "Process name or number"), O("file", "Full path of a file to read") }, (t, a) => a.Str("file") is { } f ? t.AttachFile(f) : t.Attach(a.Must("game"))),
            new("detach", false, "Puts back every change and lets go of the game.", Array.Empty<Take>(), (t, a) => { t.On(() => t.S.Close()); return "Let go of the game."; }),
            new("status", true, "The attached game, its engine, good places to start, and what is changed right now.", Array.Empty<Take>(), (t, a) => t.Status()),
            new("search", true, "Finds where a value is kept. First search, change the value in the game, then search again to narrow; repeat until few are left.", new[] { T("value", "What to look for; for group several numbers like \"82 100 30\"; with increased or decreased: by how much"), T("type", "auto looks for int, float and double", false, "string", Types), T("match", "Default exact. unknown starts without a number; hidden finds scrambled numbers; group finds several numbers close together", false, "string", "exact", "bigger", "smaller", "between", "unknown", "changed", "unchanged", "increased", "decreased", "hidden", "group"), T("to", "Upper end for between"), T("step", "Default: narrow when a search is running, otherwise new", false, "string", "new", "narrow", "undo", "clear", "list"), I("max", "Results to show, default 20") }, (t, a) => t.Search(a)),
            new("read", true, "Reads memory: a named field as its value, otherwise the given type, otherwise a hex dump.", new[] { M("at", AnyPlace), T("type", "Type to read as", false, "string", Types), I("count", "How many values, or bytes for a dump, text or bytes") }, (t, a) => t.ReadAt(a)),
            new("write", false, "Writes a value into the game. Shows the old and the new one.", new[] { M("at", AnyPlace), M("value", "The new value; true/false and names of a list of choices work; for an object field another object's address or null"), T("type", "Needed when the place has no name", false, "string", Types) }, (t, a) => t.WriteAt(a)),
            new("values", false, "The saved values of this game: keep one, set it, hold it so the game can't change it. undo takes back the last value written or code changed, anywhere; redo writes it again.", new[] { T("do", "Default list", false, "string", "list", "keep", "set", "hold", "release", "drop", "undo", "redo"), T("name", "Which one, or the name for a new one"), T("at", "For keep: " + AnyPlace + ", or a path from pointer_paths"), T("type", "For keep", false, "string", Types), T("value", "For set and hold"), B("hold", "For keep: hold it at once") }, (t, a) => t.Kept(a)),
            new("pointer_paths", true, "Finds ways to an address that still work after the game restarts.", new[] { M("at", AnyPlace), I("depth", "Most pointers on the way, default 5"), I("seconds", "Longest time, default 40"), I("max", "Results, default 25") }, (t, a) => t.PathsTo(a)),
            new("classes", true, "Finds the game's classes by name. Without find: the game's own, without library code.", new[] { T("find", "Words that are all in the name"), T("module", "Part of the module's name"), I("max", "Default 60") }, (t, a) => t.Classes(a)),
            new("class", true, "One class: fields with offsets and types, static fields with their values, functions.", new[] { M("name", "Class name"), T("find", "Only fields and functions with these words"), I("max", "Lines of each kind, default 120") }, (t, a) => t.OneClass(a)),
            new("objects", true, "The living objects of a class, each with a few of its fields.", new[] { M("class", "Class name"), L("fields", "Which fields to show"), I("max", "Default 10") }, (t, a) => t.Objects(a)),
            new("object", true, "Everything in one object (or at any address) by name, with values and where pointers lead.", new[] { M("at", AnyPlace), T("find", "Only fields with these words"), I("size", "Bytes, when the object's size isn't known"), B("all", "Also empty unnamed places"), I("max", "Default 150") }, (t, a) => t.OneObject(a)),
            new("call", false, "Calls one of the game's functions and says what it answered.", new[] { M("function", "Class.Function, or the address or name of any function: how it takes its values is then read from its code"), T("on", "The object it works on; without it, the first living one"), L("with", "Its values in order") }, (t, a) => t.Call(a)),
            new("always", false, "Makes a function answer the same thing always, or do nothing.", new[] { M("function", "Class.Function, or the address or name of any function"), T("answer", "What to answer: yes, 5, or 5.0 for a float; leave out for: do nothing") }, (t, a) => t.Always(a)),
            new("source", true, "The game's own script text, in games that carry it (Lua, Godot, JavaScript), or read back from what was compiled (Unreal's Blueprints, REDengine, Larian).", new[] { M("class", "Class or script name; on Unreal and REDengine also Class.Function, or ?words for every function that says so. In Larian's story: a goal, a database or a function (every rule that has to do with it), or * for everything, with find"), T("find", "Only lines with these words"), I("from", "First line"), I("lines", "How many, default 200") }, (t, a) => t.Source(a)),
            new("change_source", false, "Replaces a piece of the game's script while it runs. On Unreal and REDengine: numbers, texts, names, comparisons, arithmetic, if (true), and // in front of a line to skip it.", new[] { M("class", "Class or script name"), T("old", "Text that is there exactly once"), T("new", "What to put there"), B("restore", "Instead: put the game's own version back") }, (t, a) => t.ChangeSource(a)),
            new("console", false, "Runs a line in the game's own script language and shows the answer. On REDengine: you.GetWorldPosition(), Class.Function(1, Items.money), it.field = 5; several with ;. On Unreal: me.Function(1), it.field = 5, or the engine's own console commands: t.MaxFPS 60", new[] { M("code", "The line"), T("it", "An object to be called \"it\" in the line") }, (t, a) => t.Console_(a)),
            new("functions", true, "Finds functions by name in the game's code.", new[] { T("find", "Words in the name"), T("module", "Default: the main one"), I("max", "Default 60") }, (t, a) => t.Functions(a)),
            new("strings", true, "Finds texts in the game's files and how often code uses them. refs on one leads to that code.", new[] { M("find", "Words"), T("module", "Default: the main one"), I("max", "Default 40") }, (t, a) => t.Strings(a)),
            new("pseudocode", true, "A function written the way a programmer would, with the names PCEngine knows.", new[] { M("at", CodePlace) }, (t, a) => t.PseudoOf(a)),
            new("code", true, "The instructions of a function, or a number of them from an address.", new[] { M("at", CodePlace), I("count", "Instructions from exactly there; without it, the whole function") }, (t, a) => t.Listing(a)),
            new("calls", true, "Call graph: who calls a function and what it calls, several steps deep; with to: the shortest ways of calls between two functions.", new[] { M("at", CodePlace), O("to", CodePlace), I("depth", "1 to 4, default 1"), I("max", "Default 80 to each side") }, (t, a) => t.CallGraph(a)),
            new("find_code", true, "Searches the code of a module. text: how a line reads, * for anything, ; between lines in a row, like \"movss *; addss *, [*+0x54]\". number: in a line, an offset, or a constant beside the code (100 finds 100.0 too); or a name in quotes, \"PlayerHealth\", for games that keep a number made from it (FNV, CRC32, murmur3, joaat and others). bytes: 48 8B ?? 05.", new[] { T("text", "Lines"), T("number", "100, 0x64, 1.5, \"a name\""), T("bytes", "Bytes, ?? for any"), T("module", "Default: the main one"), I("max", "Default 60") }, (t, a) => t.FindCode(a)),
            new("imports", true, "Functions a module takes from Windows and other files, with what they are for (Time, Input, Files, Network\u2026), its exports, sections and, where the game numbers its types (components), those by name. refs on one shows who uses it.", new[] { T("find", "Part of a name, or what for"), T("module", "Default: the main one"), I("max", "Default 60") }, (t, a) => t.ImportsOf(a)),
            new("refs", true, "Who calls a function or uses an address.", new[] { M("at", CodePlace), I("max", "Default 60") }, (t, a) => t.Refs(a)),
            new("watch", false, "Watches an address for a while and says which instructions write it, touch it or run there, with registers. The game goes on.", new[] { M("at", AnyPlace), T("for", "Default write", false, "string", "write", "access", "run"), I("size", "1, 2, 4 or 8 bytes, default 4"), I("ms", "How long, default 3000") }, (t, a) => t.Watch_(a)),
            new("camera", false, "Finds the game's camera matrices by their geometry: find, then make the camera turn and say turned, or leave it and say still, until few are left. list shows position, direction and angle; screen says where on the screen a place in the world is.", new[] { T("do", "Default list", false, "string", "find", "turned", "still", "list", "screen"), T("place", "For screen: \"x, y, z\" or the address of three floats"), I("max", "How many to list, default 30") }, (t, a) => t.Camera(a)),
            new("known_code", true, "Well-known code recognised in the game's files: random generators, hashes, checksums, ciphers, angle and gravity constants, cheat and debug texts the developers left in, protection.", new[] { T("find", "Only what has these words"), I("max", "How many, default 80") }, (t, a) => t.KnownCode(a)),
            new("notes", false, "The user's own page of notes about this game; add writes a line at its end.", new[] { T("add", "Text to add; without it the page is read") }, (t, a) => t.PageOf(a)),
            new("timeline", true, "How the kept values changed over the last seconds, with the moment of every change: shows what changes together.", new[] { T("name", "Only this value; default all"), I("seconds", "How far back, default 30"), I("max", "Changes listed for each, default 20") }, (t, a) => t.Timeline(a)),
            new("ran", false, "Finds the code behind something that happens in the game, by elimination: start watches every function; then say not after a while in which it didn't happen (drops all that ran) and happened right after it did (keeps only what ran). A few rounds leave the code that does it.", new[] { T("do", "Default list", false, "string", "start", "happened", "not", "list", "stop"), T("module", "For start: which file's code; default the game's own"), I("max", "How many to list, default 60") }, (t, a) => t.Ran(a)),
            new("debug", false, "Breakpoints and steps. A stop freezes the game until run.", new[] { T("do", "stop sets a breakpoint and waits for it", true, "string", "stop", "remove", "list", "state", "run", "into", "over", "out", "stack", "lines"), T("at", CodePlace), T("if", "Only stop when this holds, like rcx == 5 && [rax+10] < 3"), T("log", "Write a line instead of stopping, like health {[rcx+10]}"), I("ms", "How long to wait for a stop, default 3000") }, (t, a) => t.Debug(a)),
            new("time", false, "The game's clock: pause it, let it run for one frame, or change how fast it runs. A paused game can be read and written, but nothing in it can be called.", new[] { T("do", "Default state", false, "string", "state", "pause", "go", "step", "speed"), T("speed", "For speed: 0.5 is half as fast, 1 normal"), I("ms", "For step: how long it runs, default 17") }, (t, a) => t.Time(a)),
            new("patch", false, "Changes instructions in place: assembler lines, hex bytes, or \"nothing\" for nops. Remembers what was there.", new[] { T("at", CodePlace), T("code", "New instructions, a line each; hex bytes; or nothing"), T("name", "What to call the change"), T("do", "undo puts back the one at \"at\", or all; cheat makes a kept cheat of the one at \"at\" that finds its place after an update", false, "string", "undo", "cheat") }, (t, a) => t.Patch(a)),
            new("script", false, "Cheat scripts in Cheat Engine's assembler language ([ENABLE]/[DISABLE], alloc, aobscanmodule, labels). hook writes a ready one for a line of code.", new[] { T("do", "Default list", false, "string", "list", "read", "write", "on", "off", "remove", "hook", "output"), T("name", "Which script"), T("text", "For write"), B("on", "For write: switch it on at once"), B("lua", "For write: it is Lua (as the lua tool takes it) that keeps running beside the game"), T("at", "For hook: " + CodePlace) }, (t, a) => t.Script(a)),
            new("cheats", false, "The quickest way to a cheat. steer makes one from any number in any game, without names: it watches which code writes the number while you make it change, and decides there how much of each loss and gain counts, for the player and for others apart. find lists ready ones for this game, found by the names of its classes, fields and functions, each a line of Lua; make saves a line as a cheat and switches it on. The lines: always(\"Class.Function\"[, answer]) does nothing or always answers; hold(\"Class\", \"field\"[, value or \"maxField\"]) keeps it there, full, or from falling (\"Class[id=Health]\" takes only the objects whose field id says Health); limit(..., most); gain(..., times) multiplies what is earned; times(..., factor); damage(\"Class.Function\", factor[, others]) makes hits hurt more or less (0 none, 1000 kills), with two numbers you and everyone else (Unreal); others(\"Class\", \"field\", value) sets it for everyone but you (Unreal); keep(\"place\", \"Function\"[, values]) calls a function a few times a second; act(\"Class.Function\"[, values]) calls it once on every living object and is over, \"you\" stands for the player; mode(\"Class.Function\") calls it with true, and with false when switched off. In games whose scripts source shows: skip(\"Class.Function\", \"text\") skips the lines that say so, rewrite(\"Class.Function\", \"old\", \"new\") changes one. On REDengine (Cyberpunk 2077): stat(\"Health\", 500[, \"times\"][, \"weapon\"]) changes a number of yours or of the weapon you hold, during(\"Function\"[, \"its opposite\"], values) is on while the cheat is. In Larian's games (Baldur's Gate 3): act(\"Osi.Function\", ...) with \"you\", \"party\", \"friends\" or \"enemies\" for people, and boost(\"AC(5)\") for the party while it is on. Without any name: fly(speed), spot() and back() remember a place and return there (Unity, Unreal, REDengine), view(1.3) shows more, hud(false) hides texts and bars (Unity, Unreal), gravity(0.4) (Unity). They act on every living object of the class. prove says whether a cheat really does something: it switches it on, watches whether the game comes by, switches it off and looks whether everything went back; name one, or give a line that is not kept, or find=health for ready ones, or nothing for all saved ones. Let the player do in the game what the cheat is for meanwhile. submit gives a link that offers a cheat to PMod, a trainer app; it sends nothing.", new[] { T("do", "Default find", false, "string", "find", "make", "steer", "prove", "on", "off", "remove", "submit"), T("find", "Only what has these words; without it the likeliest are listed"), T("name", "The cheat's name"), T("line", "For make and prove: the Lua"), T("at", "For steer: the value, by its saved name or place"), T("type", "For steer: its type when the place has none"), T("lose", "For steer: how much of each loss counts. 0 never goes down, 0.5 half"), T("gain", "For steer: how much of each rise counts. 5 is five times as much"), T("others_lose", "For steer: the same for everyone else the same code serves, 10 for enemies that die fast"), T("others_gain", ""), B("everyone", "For steer: lose and gain count for everyone"), I("seconds", "For steer: how long to watch what changes it, default 10; 0 does without the code. For prove: how long to wait for the game to come by, default 5"), B("again", "Look again, for example once a level is loaded"), I("max", "Default 60") }, (t, a) => t.CheatsOf(a)),
            new("lua", false, "Runs a Lua script: many steps in one call. read(place[,type]), write(place,value[,type]), address(place), hex(n), objects(\"Class\"), object(place) (fields and functions by name: e.health = 1, e:Heal(5)), scan(\"48 8B ??\"[,module]), key(\"F5\"), sleep(ms), every(ms, f), say(text), print(...); every other tool as pc.name{argument=value}, which answers its text. No files, no programs.", new[] { M("text", "The script"), I("seconds", "Stopped after this long, default 10") }, (t, a) => t.LuaNow(a)),
            new("compare", false, "What an update did to the game's code. Compares it with an older copy of the same file: which functions changed (with old and new numbers and field offsets), came and went. Without anything it lists the versions that are kept. at shows one function then and now, line by line; an address of the older version, as +1A20, is found again in this one.", new[] { T("file", "Path of the older exe or dll. Once is enough: later calls remember it"), T("of", "changed (default), new, gone or same"), T("find", "Words in the name or the change"), T("at", "A function, or +offset in the older version"), B("whole", "All lines of it, not only those around changes"), B("pseudo", "With at: as pseudocode instead of instructions"), B("library", "Lists the compiler's own library functions too"), B("names", "Gives functions here the names they have in the older version, where they have none"), B("keep", "Keeps a copy of the game's file as it is now, to compare later versions with"), T("module", "Which of the game's files; default: the one with the same name"), I("max", "Default 60") }, (t, a) => t.Compare(a)),
            new("signature", true, "A byte pattern that finds this code again after an update. When the code alone exists more than once, what stands before it is taken in too, and | marks where the asked place begins: 48 8B 01 | F3 0F 11 begins 3 bytes into what is found. PCEngine's own search and scripts understand the |; for other tools leave it out and add those bytes.", new[] { M("at", CodePlace) }, (t, a) => t.Signature(a)),
            new("name", false, "Gives an address a name or a comment, remembered for this game and used everywhere.", new[] { M("at", CodePlace), T("name", "The name; empty removes it"), T("comment", "The comment") }, (t, a) => t.NameIt(a)),
            new("memory", true, "The game's modules, or what kind of memory an address is in. do=mark, then do=new: what the game asked for and gave back in between. do=usage: heap size over time.", new[] { T("do", "Instead of modules", false, "string", "mark", "new", "usage"), T("find", "Part of a module's name"), T("at", AnyPlace) }, (t, a) => t.Memory(a)),
            new("window", false, "PCEngine's own window as text: what each panel shows and where, and anything cut off, overlapping or off the edge. Also uses it: open a panel or layout, go to an address, press a button, type, pick a row, read or use the menu of a right click, answer what it asks.", new[] { T("do", "Default look", false, "string", "look", "check", "open", "go", "press", "type", "pick", "menu", "answer", "key", "settings", "size"), T("panel", "Only this panel (look), or the one to open"), T("target", "Text or tooltip of what to press, type into or pick; the address for go; 1280x800 for size"), T("text", "For type; open for pick; the choice for menu") }, (t, a) => t.Window(a)),
        };
    }
}
