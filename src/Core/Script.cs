using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>Names the user and scripts gave to addresses, plus the game's modules and what they export.</summary>
    public sealed class Symbols : INames
    {
        readonly Proc p; readonly Dictionary<string, long> own = new(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, long> exports = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Asked for names nothing else knows (the engine's classes, say).</summary>
        public Func<string, long?> More;
        public event Action Changed;
        public Symbols(Proc p)
        {
            this.p = p;
        }
        public IReadOnlyDictionary<string, long> Own => own;
        public void Set(string name, long at)
        {
            own[name] = at;
            Changed?.Invoke();
        }
        public void Remove(string name)
        {
            if (own.Remove(name))
                Changed?.Invoke();
        }
        public string At(long at) => own.FirstOrDefault(x => x.Value == at).Key;

        public long? Value(string n)
        {
            if (own.TryGetValue(n, out var v))
                return v;
            var m = p.Mod(n);
            if (m != null)
                return m.Base;
            if (exports.TryGetValue(n, out v))
                return v;
            int dot = n.IndexOf('!');
            if (dot < 0)
                dot = n.LastIndexOf('.'); // kernel32.Sleep, game.dll!Update
            if (dot > 0 && dot < n.Length - 1 && (p.Mod(n[..dot]) ?? p.Mod(n[..dot] + ".dll")) is { } home && p.Export(home, n[(dot + 1)..]) is var e and not 0)
                return exports[n] = e;
            return More?.Invoke(n);
        }
        public int Known(string s, int i)
        {
            int best = 0;
            foreach (var n in p.Modules().Select(m => m.Name).Concat(own.Keys))
                if (n.Length > best && i + n.Length <= s.Length && string.Compare(s, i, n, 0, n.Length, StringComparison.OrdinalIgnoreCase) == 0 && (i + n.Length == s.Length || !(char.IsLetterOrDigit(s[i + n.Length]) || s[i + n.Length] is '_' or '.' or '!')))
                    best = n.Length;
            return best;
        }
    }

    public class ScriptError : Exception
    {
        public readonly int Line; public ScriptError(int line, string s) : base(line > 0 ? $"Line {line}: {s}" : s) { Line = line; }
    }

    /// <summary>
    /// Assembler scripts in the form Cheat Engine made common: [ENABLE] and [DISABLE], alloc, label, aobscanmodule, define, registersymbol, assert, db.
    /// Everything is worked out before the first byte is written, code is swapped while the game stands still, and what was there is remembered,
    /// so switching off puts the game back even when the script's own [DISABLE] forgets something.
    /// </summary>
    public sealed class Script
    {
        readonly Proc p; readonly Symbols symbols; public readonly string Text;
        readonly Dictionary<string, (long at, int size)> memory = new(StringComparer.OrdinalIgnoreCase); // kept while the game runs: a thread may still be in there after switching off
        readonly List<(long at, byte[] was, byte[] now)> written = new(); readonly List<string> registered = new(); readonly Dictionary<string, long> found = new(StringComparer.OrdinalIgnoreCase);
        public bool On
        {
            get; private set;
        }
        /// <summary>Things worth knowing that didn't stop the script.</summary>
        public List<string> Notes { get; } = new();
        /// <summary>Every place in the game this script changed, with the bytes before and after.</summary>
        public IReadOnlyList<(long at, byte[] was, byte[] now)> Written => written;

        public Script(Proc p, Symbols symbols, string text)
        {
            this.p = p;
            this.symbols = symbols;
            Text = text;
            p.OnRelease(() => { if (On) { try { Restore(); } finally { On = false; } } });
        }

        /// <summary>Finds mistakes without a change to the game: null when the script is fine.</summary>
        public static string Check(Proc p, Symbols s, string text)
        {
            try
            {
                new Script(p, s, text).Work(true, true);
                return null;
            }
            catch (Exception e) when (e is ScriptError or AsmError or BadAddress) { return e.Message; }
        }

        public void Enable()
        {
            if (On)
                return;
            Notes.Clear();
            written.Clear();
            Work(true, false);
            On = true;
        }
        public void Disable()
        {
            if (!On)
                return;
            string bad = null;
            try
            {
                if (Sections().ContainsKey("DISABLE"))
                    Work(false, false);
            }
            catch (Exception e) when (e is ScriptError or AsmError) { bad = e.Message; }
            Restore();
            foreach (var r in registered)
                symbols.Remove(r);
            registered.Clear();
            On = false;
            if (bad != null)
                throw new ScriptError(0, "Switched off, and the game's code is back as it was. The [DISABLE] part has a mistake: " + bad);
        }
        /// <summary>Puts back whatever is still ours.</summary>
        void Restore()
        {
            var back = new List<(long, byte[])>();
            foreach (var (at, was, now) in Enumerable.Reverse(written))
                if (p.TryRead(at, now.Length, out var is_) && is_.AsSpan().SequenceEqual(now))
                    back.Add((at, was));
            if (back.Count > 0)
                p.Swap(back);
            written.Clear();
        }

        // ---- the text ----

        Dictionary<string, List<(int n, string s)>> Sections()
        {
            var o = new Dictionary<string, List<(int, string)>>();
            var t = Regex.Replace(Text.Replace("\r", ""), @"/\*.*?\*/", m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
            if (Regex.Match(t, @"\{\$\s*(lua|c|ccode)\s*\}", RegexOptions.IgnoreCase) is { Success: true } other)
                throw new ScriptError(t[..other.Index].Count(c => c == '\n') + 1, $"This part is written in {(other.Groups[1].Value.ToLowerInvariant() == "lua" ? "Lua" : "C")}, which scripts here can't run yet.");
            t = Regex.Replace(t, @"\{.*?\}", m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
            string now = "ALL";
            int n = 0;
            o[now] = new();
            foreach (var raw in t.Split('\n'))
            {
                n++;
                var s = raw;
                int c = Comment(s);
                if (c >= 0)
                    s = s[..c];
                s = s.Trim();
                if (s == "")
                    continue;
                var u = s.ToUpperInvariant();
                if (u is "[ENABLE]" or "[DISABLE]")
                {
                    now = u.Trim('[', ']');
                    if (!o.TryAdd(now, new()))
                        throw new ScriptError(n, $"{u} appears twice.");
                    continue;
                }
                o[now].Add((n, s));
            }
            return o;
        }
        static int Comment(string s)
        {
            bool q = false;
            for (int i = 0; i + 1 < s.Length; i++)
            {
                if (s[i] is '"' or '\'')
                    q = !q;
                if (!q && s[i] == '/' && s[i + 1] == '/')
                    return i;
            }
            return -1;
        }

        sealed class Scope : INames
        {
            public readonly Dictionary<string, long> Names = new(StringComparer.OrdinalIgnoreCase); public Symbols Outer; public long Back, Forward; public HashSet<string> Waiting = new(StringComparer.OrdinalIgnoreCase); public long Here;
            public long? Value(string n) => n.ToLowerInvariant() switch { "@f" => Forward != 0 ? Forward : Here, "@b" => Back != 0 ? Back : Here, _ => Names.TryGetValue(n, out var v) ? v : Waiting.Contains(n) ? Here : Outer.Value(n) };
            public int Known(string s, int i)
            {
                int best = Outer.Known(s, i);
                foreach (var n in Names.Keys.Concat(Waiting))
                    if (n.Length > best && i + n.Length <= s.Length && string.Compare(s, i, n, 0, n.Length, StringComparison.OrdinalIgnoreCase) == 0 && (i + n.Length == s.Length || !(char.IsLetterOrDigit(s[i + n.Length]) || s[i + n.Length] is '_' or '.')))
                        best = n.Length;
                return best;
            }
        }
        sealed class Item
        {
            public int Line; public string Text; public string Label; public bool Anonymous; public long? Origin; public string OriginText; public int Size; public byte[] Bytes;
        }

        void Work(bool enable, bool dry)
        {
            var all = Sections();
            var part = all["ALL"].Concat(all.TryGetValue(enable ? "ENABLE" : "DISABLE", out var l) ? l : new()).ToList();
            if (!enable)
                part = all["ALL"].Where(x => Regex.IsMatch(x.s, @"^define\s*\(", RegexOptions.IgnoreCase)).Concat(l ?? new()).ToList();
            var scope = new Scope { Outer = symbols };
            var defines = new List<(string name, string value)>();
            var items = new List<Item>();
            var threads = new List<(int, string, bool)>();
            var register = new List<(int, string)>();
            var meant = new Dictionary<string, string>();
            var forget = new List<string>();
            var asserts = new List<(int, string, string)>();
            var fake = 0x10000L;
            var made = new List<long>();
            foreach (var (k, v) in memory)
                scope.Names[k] = v.at;
            if (!enable)
                foreach (var (k, v) in found)
                    scope.Names[k] = v; // [DISABLE] may use what [ENABLE] found
            try
            {
                foreach (var (n, line0) in part)
                {
                    var line = Defined(line0, defines);
                    var call = Regex.Match(line, @"^(\w+)\s*\((.*)\)$");
                    var a = call.Success ? Args(call.Groups[2].Value) : null;
                    string D(int i) => i < a.Length ? a[i] : throw new ScriptError(n, $"{call.Groups[1].Value} needs more in its brackets.");
                    try
                    {
                        switch (call.Success ? call.Groups[1].Value.ToLowerInvariant() : "")
                        {
                            case "define":
                                defines.Add((D(0), string.Join(",", a.Skip(1))));
                                continue;
                            case "label":
                                foreach (var x in a)
                                    scope.Waiting.Add(x);
                                continue;
                            case "aobscanmodule":
                                {
                                    var m = p.Mod(D(1).Trim('"')) ?? throw new ScriptError(n, $"{D(1)} isn't loaded in this game.");
                                    p.Forget(m);
                                    scope.Names[D(0)] = One(n, D(0), p.ScanAll(m, Pattern(D(2)), 5));
                                    continue;
                                }
                            case "aobscanregion":
                                scope.Names[D(0)] = One(n, D(0), Everywhere(Pattern(D(3)), Assembler.Value(D(1), scope), Assembler.Value(D(2), scope)));
                                continue;
                            case "aobscan":
                            case "aobscanex":
                                scope.Names[D(0)] = One(n, D(0), Everywhere(Pattern(D(1)), 0, long.MaxValue));
                                continue;
                            case "alloc":
                            case "allocnx":
                            case "allocxo":
                            case "globalalloc":
                                {
                                    if (memory.TryGetValue(D(0), out var have))
                                    {
                                        scope.Names[D(0)] = have.at;
                                        if (!dry)
                                            p.Write(have.at, new byte[have.size]);
                                        continue;
                                    }
                                    int size = (int)Math.Clamp(Assembler.Number(D(1), scope), 1, 64 << 20);
                                    long by = a.Length > 2 ? Assembler.Value(D(2), scope) : p.Main.Base;
                                    if (dry)
                                    {
                                        long low = (by >> 16) << 16;
                                        fake += (size + 0xFFFF) & ~0xFFFF;
                                        scope.Names[D(0)] = low < 0x10000000 ? low + 0x20000000 + fake : low - fake; /* some programs stand so low that nothing fits below them */
                                        continue;
                                    }
                                    var at = p.Alloc(size, by);
                                    made.Add(at);
                                    memory[D(0)] = (at, size);
                                    scope.Names[D(0)] = at;
                                    continue;
                                }
                            case "registersymbol":
                                {
                                    var own = Args(Regex.Match(line0, @"^(\w+)\s*\((.*)\)$").Groups[2].Value);
                                    for (int k = 0; k < a.Length; k++)
                                    {
                                        register.Add((n, own[k]));
                                        if (own[k] != a[k])
                                            meant[own[k]] = a[k];
                                    }
                                    continue;
                                } // a name given with define stands for an address too
                            case "unregistersymbol":
                                forget.AddRange(a);
                                continue;
                            case "dealloc":
                            case "fullaccess":
                                continue; // memory stays until PCEngine lets go of the game, and writing to read-only pages just works
                            case "assert":
                                asserts.Add((n, D(0), D(1)));
                                continue;
                            case "createthread":
                                threads.Add((n, D(0), false));
                                continue;
                            case "createthreadandwait":
                                threads.Add((n, D(0), true));
                                continue;
                            case "readmem":
                                {
                                    var src = Assembler.Value(D(0), scope);
                                    items.Add(new Item { Line = n, Bytes = p.Read(src, (int)Math.Clamp(Assembler.Number(D(1), scope), 1, 1 << 20)) });
                                    items[^1].Size = items[^1].Bytes.Length;
                                    continue;
                                }
                            case "reassemble":
                                {
                                    var src = Assembler.Value(D(0), scope);
                                    var i = Code.Decode(p, src, 1).FirstOrDefault();
                                    if (i.Length == 0 || i.IsInvalid)
                                        throw new ScriptError(n, "There's no instruction to copy there.");
                                    items.Add(new Item { Line = n, Text = Code.Text(i).Replace(" short ", " ") });
                                    continue;
                                }
                            case "loadlibrary":
                            case "include":
                            case "loadbinary":
                            case "struct":
                            case "luacall":
                                throw new ScriptError(n, $"{call.Groups[1].Value} isn't supported yet.");
                        }
                        if (line.EndsWith(':') && !line.Contains("::"))
                        {
                            var name = line[..^1].Trim();
                            if (name == "@@")
                                items.Add(new Item { Line = n, Anonymous = true });
                            else if (scope.Waiting.Contains(name))
                                items.Add(new Item { Line = n, Label = name });
                            else if (scope.Value(name.Trim('"')) == null && Regex.IsMatch(name, @"^[A-Za-z_.][\w.]*$") && !Regex.IsMatch(name, "^[0-9A-Fa-f]+$"))
                            {
                                scope.Waiting.Add(name);
                                items.Add(new Item { Line = n, Label = name });
                            } // a label nobody announced
                            else
                                items.Add(new Item { Line = n, OriginText = name });
                            continue;
                        }
                        items.Add(new Item { Line = n, Text = line });
                    }
                    catch (Exception e) when (e is AsmError or BadAddress) { throw new ScriptError(n, e.Message); }
                    catch (FormatException) { throw new ScriptError(n, "Bytes are pairs of hex digits, with ?? for any."); }
                }
                foreach (var (n, at, bytes) in asserts)
                {
                    try
                    {
                        var (want, mask) = Sig.Parse(Pattern(bytes));
                        var is_ = p.Read(Assembler.Value(at, scope), want.Length);
                        for (int i = 0; i < want.Length; i++)
                            if (mask[i] && is_[i] != want[i])
                                throw new ScriptError(n, $"The game's code at {at} isn't what this script expects: {BitConverter.ToString(is_).Replace('-', ' ')}. It was made for another version of the game.");
                    }
                    catch (Exception e) when (e is AsmError or BadAddress or FormatException) { throw new ScriptError(n, e.Message); }
                }
                var blocks = Lay(items, scope);
                var mine = memory.Values.ToList();
                foreach (var (n, x) in register)
                    if (meant.TryGetValue(x, out var text))
                        try
                        {
                            scope.Names[x] = Assembler.Value(text, scope);
                        }
                        catch (Exception e) when (e is AsmError or BadAddress) { throw new ScriptError(n, e.Message); }
                    else if (scope.Names.ContainsKey(x) is false)
                        throw new ScriptError(n, $"{x} has no address to register.");
                foreach (var (n, x, _) in threads)
                    Assembler.Value(x, scope);
                if (dry)
                    return;
                if (enable)
                {
                    found.Clear();
                    foreach (var (k, v) in scope.Names)
                        found[k] = v;
                }
                var code = new List<(long at, byte[] now)>();
                foreach (var (at, b) in blocks)
                    if (mine.Any(m => at >= m.at && at + b.Length <= m.at + m.size))
                        p.Write(at, b);
                    else
                        code.Add((at, b));
                var before = new List<(long, byte[], byte[])>();
                foreach (var (at, b) in code)
                    before.Add((at, p.Read(at, b.Length), b));
                foreach (var (at, was, b) in before)
                    p.Journal.Did(at, was, b);
                if (code.Count > 0)
                    p.Swap(code);
                if (enable)
                    written.AddRange(before);
                foreach (var (_, x) in register)
                {
                    symbols.Set(x, scope.Names[x]);
                    registered.Add(x);
                }
                foreach (var x in forget)
                    symbols.Remove(x);
                foreach (var (_, x, wait) in threads)
                    p.Start(Assembler.Value(x, scope), wait ? 10000 : 0);
            }
            catch { foreach (var at in made) p.Free(at); foreach (var k in memory.Where(m => made.Contains(m.Value.at)).Select(m => m.Key).ToList()) memory.Remove(k); throw; }
        }

        long One(int n, string name, List<long> hits)
        {
            if (hits.Count == 0)
                throw new ScriptError(n, $"The bytes for {name} aren't in the game. An update changed that code, or another cheat already did.");
            if (hits.Count > 1)
                Notes.Add($"{name} matches {(hits.Count >= 5 ? "5 or more" : hits.Count)} places; the first is used. A longer pattern is safer.");
            return hits[0];
        }
        /// <summary>"488B05*" and "48 8B ? *" as they are found in the wild, in one form.</summary>
        static string Pattern(string s)
        {
            s = s.Trim().Trim('"').Replace('*', '?');
            if (!s.Contains(' '))
                s = Regex.Replace(s, "..", "$0 ");
            return string.Join(" ", s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Contains('?') || x.Contains('x') ? "??" : x));
        }
        List<long> Everywhere(string pattern, long from, long to)
        {
            var (b, mask) = Sig.Parse(pattern);
            var o = new List<long>();
            int first = Array.IndexOf(mask, true);
            if (first < 0)
                return o;
            var buf = new byte[1 << 20];
            foreach (var (at, size) in p.Regions(false))
                for (long a = Math.Max(at, from); a < Math.Min(at + size, to) && o.Count < 5;)
                {
                    int n = p.ReadSome(a, buf, (int)Math.Min(buf.Length, Math.Min(at + size, to) - a));
                    if (n < b.Length)
                        break;
                    for (int i = 0; i + b.Length <= n && o.Count < 5; i++)
                    {
                        int j = Array.IndexOf(buf, b[first], i + first, n - i - first);
                        if (j < 0)
                            break;
                        i = j - first;
                        if (i + b.Length > n)
                            break;
                        int k = 0;
                        while (k < b.Length && (!mask[k] || buf[i + k] == b[k]))
                            k++;
                        if (k == b.Length)
                            o.Add(a + i);
                    }
                    if (n < buf.Length)
                        break;
                    a += n - b.Length + 1;
                }
            return o;
        }

        static string Defined(string s, List<(string name, string value)> d)
        {
            foreach (var (n, v) in d)
                s = Regex.Replace(s, $@"(?<![\w.]){Regex.Escape(n)}(?![\w.])", v.Replace("$", "$$"));
            return s;
        }
        static string[] Args(string s)
        {
            var o = new List<string>();
            bool q = false;
            int from = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i < s.Length && s[i] == '"')
                    q = !q;
                if (i == s.Length || s[i] == ',' && !q)
                {
                    var x = s[from..i].Trim();
                    if (x != "")
                        o.Add(x);
                    from = i + 1;
                }
            }
            return o.ToArray();
        }

        // ---- laying it out ----

        /// <summary>
        /// Addresses depend on how long the jumps are, and jumps on the addresses. Start with the shortest and let them grow until nothing moves.
        /// </summary>
        List<(long at, byte[] b)> Lay(List<Item> items, Scope scope)
        {
            for (int round = 0; ; round++)
            {
                long at = 0;
                bool moved = false;
                var anonymous = new List<long>();
                long a0 = 0;
                foreach (var i in items)
                {
                    if (i.OriginText != null)
                        a0 = i.Origin ?? 0;
                    else if (i.Anonymous)
                        anonymous.Add(a0);
                    a0 += i.Size;
                }
                int seen = 0;
                foreach (var i in items)
                {
                    try
                    {
                        scope.Here = at;
                        scope.Back = seen > 0 ? anonymous[seen - 1] : 0;
                        scope.Forward = seen < anonymous.Count ? anonymous[seen] : 0;
                        if (i.OriginText != null)
                        {
                            at = Assembler.Value(i.OriginText, scope);
                            if (i.Origin != at)
                                moved = true;
                            i.Origin = at;
                            continue;
                        }
                        if (i.Anonymous)
                        {
                            seen++;
                            continue;
                        }
                        if (i.Label != null)
                        {
                            if (!scope.Names.TryGetValue(i.Label, out var was) || was != at)
                                moved = true;
                            scope.Names[i.Label] = at;
                            continue;
                        }
                        if (at == 0)
                            throw new ScriptError(i.Line, "This code has no place yet. Say where it goes with a line like newmem: or game.exe+1234: before it.");
                        if (i.Text != null && Room(i.Text, at, scope) is { } room)
                        {
                            if (room.Length != i.Size)
                                moved = true;
                            i.Bytes = room;
                            i.Size = room.Length;
                            at += i.Size;
                            continue;
                        }
                        if (i.Text != null)
                        {
                            var b = Data(i.Text, scope) ?? Assembler.Line(i.Text, at, p.Is64, scope);
                            if (b.Length > i.Size)
                            {
                                i.Size = b.Length;
                                moved = true;
                            }
                            else if (b.Length < i.Size)
                                b = b.Concat(Enumerable.Repeat((byte)0x90, i.Size - b.Length)).ToArray();
                            i.Bytes = b;
                        }
                        at += i.Size;
                    }
                    catch (AsmError e) { throw new ScriptError(i.Line, e.Message); }
                }
                if (!moved)
                    break;
                if (round > 60)
                    throw new ScriptError(0, "The addresses in this script depend on each other in a circle.");
            }
            foreach (var w in scope.Waiting)
                if (!scope.Names.ContainsKey(w))
                    throw new ScriptError(0, $"The label {w} is announced but never placed. Add a line \"{w}:\" where it belongs.");
            var o = new List<(long, byte[])>();
            var now = new List<byte>();
            long start = 0;
            foreach (var i in items)
            {
                if (i.OriginText != null)
                {
                    if (now.Count > 0)
                        o.Add((start, now.ToArray()));
                    now.Clear();
                    start = i.Origin.Value;
                }
                else if (i.Bytes != null)
                    now.AddRange(i.Bytes);
            }
            if (now.Count > 0)
                o.Add((start, now.ToArray()));
            var order = o.OrderBy(x => x.Item1).ToList();
            for (int k = 1; k < order.Count; k++)
                if (order[k - 1].Item1 + order[k - 1].Item2.Length > order[k].Item1)
                    throw new ScriptError(0, $"Two parts of this script overlap at {order[k].Item1:X}. The first one needs more room.");
            return o;
        }

        /// <summary>align 10 [CC] goes on at the next such address, nop 5 is that many of them, resb/resw/resd/resq 4 leaves room. Null for any other line.</summary>
        static byte[] Room(string s, long at, INames names)
        {
            var m = Regex.Match(s, @"^(align|nop|resb|resw|resd|resq)\s+([^\s,]+)(?:[\s,]+([^\s,]+))?$", RegexOptions.IgnoreCase);
            if (!m.Success)
                return null;
            var what = m.Groups[1].Value.ToLowerInvariant();
            if (what == "nop" && !Regex.IsMatch(m.Groups[2].Value, "^[$#]?[0-9A-Fa-f]+$"))
                return null;
            long n = Assembler.Number(m.Groups[2].Value, names);
            if (n > 1 << 20 || n < (what == "align" ? 1 : 0))
                throw new AsmError($"{what} takes a number from {(what == "align" ? 1 : 0)} to 100000."); /* nop 0: nothing was left over */
            if (what == "align")
                n = (n - at % n) % n;
            else
                n *= what switch
                {
                    "resw" => 2,
                    "resd" => 4,
                    "resq" => 8,
                    _ => 1
                };
            var b = new byte[n];
            Array.Fill(b, what == "nop" ? (byte)0x90 : m.Groups[3].Success ? (byte)Assembler.Number(m.Groups[3].Value, names) : (byte)0);
            return b;
        }
        /// <summary>db 90 90, dd (float)1.5, dq newmem, db 'text'. Null when the line isn't data.</summary>
        static byte[] Data(string s, INames names)
        {
            var m = Regex.Match(s, @"^(db|dw|dd|dq)\s+(.+)$", RegexOptions.IgnoreCase);
            if (!m.Success)
                return null;
            int size = m.Groups[1].Value.ToLowerInvariant() switch
            {
                "db" => 1,
                "dw" => 2,
                "dd" => 4,
                _ => 8
            };
            var o = new List<byte>();
            foreach (System.Text.RegularExpressions.Match t in Regex.Matches(m.Groups[2].Value, @"'[^']*'|""[^""]*""|[^\s,]+"))
            {
                if (t.Value[0] is '\'' or '"' && size == 1)
                {
                    o.AddRange(System.Text.Encoding.UTF8.GetBytes(t.Value[1..^1]));
                    continue;
                }
                long v = Assembler.Value(t.Value, names);
                if (size < 8 && (v >= 1L << size * 8 || v < -(1L << size * 8 - 1)))
                    throw new AsmError($"{t.Value} doesn't fit in {m.Groups[1].Value.ToLowerInvariant()}.");
                o.AddRange(BitConverter.GetBytes(v).Take(size));
            }
            return o.ToArray();
        }
    }
}
