using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>
    /// A Godot game's own scripts as text. Shipped games often keep them as tokens: every word and value, with the line it was on, but without comments.
    /// That is enough to write the source again. The game itself unpacks the values, so they come out in its own spelling.
    /// </summary>
    public sealed partial class GodotView
    {
        const string New = "\n"; // where a word stands for a new line
        static readonly string[] Four = ("Empty|@|id|value|<|<=|>|>=|==|!=|and|or|not|&&|" + "\u01C1" + "|!|&|" + "\u01C0" + "|~|^|<<|>>|+|-|*|**|/|%|=|+=|-=|*=|**=|/=|%=|<<=|>>=|&=|" + "\u01C0" + "=|^=|if|elif|else|for|while|break|continue|pass|return|match|when|as|assert|await|breakpoint|class|class_name|const|enum|extends|func|in|is|namespace|preload|self|signal|static|super|trait|var|void|yield|[|]|{|}|(|)|,|;|.|..|...|:|$|->|_|\n|Indent|Dedent|PI|TAU|INF|NAN|<<<<<<<|`|?|Error|End").Split('|').Select(Bars).ToArray();
        static readonly string[] Three = ("Empty|id|value|self|type|call|in|==|!=|<|<=|>|>=|and|or|not|+|-|*|/|%|<<|>>|=|+=|-=|*=|/=|%=|<<=|>>=|&=|" + "\u01C0" + "=|^=|&|" + "\u01C0" + "|^|~|if|elif|else|for|while|break|continue|pass|return|match|func|class|class_name|extends|is|onready|tool|static|export|setget|const|var|as|void|enum|preload|assert|yield|signal|breakpoint|rpc|sync|master|puppet|slave|remotesync|mastersync|puppetsync|[|]|{|}|(|)|,|;|.|?|:|$|->|\n|PI|TAU|_|INF|NAN|Error|End|Cursor").Split('|').Select(Bars).ToArray();
        static string Bars(string s) => s.Replace("\u01C1", "||").Replace("\u01C0", "|");
        static readonly string[] Calls3 = "sin cos tan sinh cosh tanh asin acos atan atan2 sqrt fmod fposmod posmod floor ceil round abs sign pow log exp is_nan is_inf is_equal_approx is_zero_approx ease decimals step_decimals stepify lerp lerp_angle inverse_lerp range_lerp smoothstep move_toward dectime randomize randi randf rand_range seed rand_seed deg2rad rad2deg linear2db db2linear polar2cartesian cartesian2polar wrapi wrapf max min clamp nearest_po2 weakref funcref convert typeof type_exists char ord str print printt prints printerr printraw print_debug push_error push_warning var2str str2var var2bytes bytes2var range load inst2dict dict2inst validate_json parse_json to_json hash Color8 ColorN print_stack get_stack instance_from_id len is_instance_valid deep_equal".Split(' ');
        readonly Dictionary<Def, string> texts = new(), first = new(); /// <summary>Why the last script couldn't be shown.</summary>
        public string SourceWhy
        {
            get; private set;
        }
        public string Tongue => "GDScript";

        Def Whole1(Def d)
        {
            while (d.Path == "" && d.Name.LastIndexOf('.') is > 0 and var cut && byName.TryGetValue(d.Name[..cut], out var o))
                d = o;
            return d;
        }
        public string Source(long id)
        {
            lock (gate)
            {
                var d = ById(id & ~Whole);
                SourceWhy = null;
                if (d == null || !d.Script)
                    return null;
                d = Whole1(d);
                if (texts.TryGetValue(d, out var t))
                    return t;
                if (!d.Read)
                    Load(d);
                t = G.Eval($"return instance_from_id({d.Id}).source_code");
                if (t == "")
                    t = Unpack(d);
                return t == null ? null : texts[d] = t.Replace("\r", "");
            }
        }
        string Unpack(Def d)
        {
            var path = Quote(d.Path.EndsWith(".gd") ? d.Path + "c" : d.Path);
            string get = three ? $"var f = File.new()\nif f.open({path}, 1) != OK: return ''\nvar b = f.get_buffer(f.get_len())\n" : $"var b = FileAccess.get_file_as_bytes({path})\nif b.size() < 12: return ''\nvar h = b\nvar n = b.decode_u32(8)\nb = b.slice(12)\nif n > 0: b = b.decompress(n, 2)\n";
            var raw = G.Eval(get + (three ? "return Marshalls.raw_to_base64(b)" : "return str(h.decode_u32(4)) + ' ' + Marshalls.raw_to_base64(b)"));
            if (raw == "")
            {
                SourceWhy = "The game keeps this script in a way PCEngine can't open.";
                return null;
            }
            int version = 0;
            if (!three)
            {
                int s = raw.IndexOf(' ');
                version = int.Parse(raw[..s]);
                raw = raw[(s + 1)..];
            }
            var c = Convert.FromBase64String(raw);
            int at = 0;
            int U()
            {
                int v = BitConverter.ToInt32(c, at);
                at += 4;
                return v;
            }
            if (three)
            {
                if (c.Length < 24 || U() != 0x43534447)
                {
                    SourceWhy = "This script is locked with the game's own key.";
                    return null;
                }
                version = U();
            }
            if (three ? version != 13 : version is not (100 or 101))
            {
                SourceWhy = $"This script was packed by a Godot version PCEngine doesn't know ({version}).";
                return null;
            }
            int ids = U(), values = U(), lines = U();
            if (version == 100)
                U();
            int tokens = U();
            var name = new string[ids];
            for (int i = 0; i < ids; i++)
            {
                int len = U() * (three ? 1 : 4);
                var b = new byte[len];
                for (int k = 0; k < len; k++)
                    b[k] = (byte)(c[at + k] ^ 0xB6);
                at += len;
                name[i] = three ? Encoding.UTF8.GetString(b, 0, Math.Max(0, Array.FindIndex(b, x => x == 0 || x == 0xB6) is var z && z >= 0 ? z : len)).TrimEnd('\0') : Encoding.UTF32.GetString(b);
            }
            var said = G.Json(get + (three ? $"var at = {at}\nvar o = []\nfor i in range({values}):\n\tvar v = bytes2var(b.subarray(at, b.size() - 1))\n\to.append(var2str(v))\n\tat += var2bytes(v).size()\no.append(at)\nreturn JSON.stringify(o)" : $"var at := {at}\nvar o := []\nfor i in {values}:\n\tvar v = bytes_to_var(b.slice(at))\n\to.append(var_to_str(v))\n\tat += var_to_bytes(v).size()\no.append(at)\nreturn JSON.stringify(o)"));
            var value = said.EnumerateArray().Take(values).Select(v => v.GetString()).ToArray();
            at = (int)said[values].GetDouble();
            var line = new Dictionary<int, int>();
            var column = new Dictionary<int, int>();
            for (int i = 0; i < lines; i++)
            {
                int t = U(), l = U();
                if (three)
                {
                    line[t] = l & 0xFFFFFF;
                    column[t] = l >> 24 & 0xFF;
                }
                else
                    line[t] = l;
            }
            if (!three)
                for (int i = 0; i < lines; i++)
                {
                    int t = U();
                    column[t] = U();
                }
            var words = three ? Three : version == 100 ? Four.Where(w => w != "...").ToArray() : Four;
            var w = new Writer();
            int unit = 0, deep = 0, row = 0;
            bool fresh = true;
            var seen = new List<(string word, bool name, int line, int indent)>();
            for (int i = 0; i < tokens; i++)
            {
                uint t;
                if ((c[at] & 0x80) != 0)
                {
                    t = BitConverter.ToUInt32(c, at) & ~0x80u;
                    at += 4;
                }
                else
                    t = c[at++];
                int now = 0;
                if (!three)
                {
                    now = BitConverter.ToInt32(c, at);
                    at += 4;
                }
                int kind = (int)(t & 0x7F), index = (int)(t >> 8);
                if (kind >= words.Length)
                {
                    SourceWhy = "This script holds something PCEngine doesn't know.";
                    return null;
                }
                var word = words[kind];
                if (word is "End" or "Indent" or "Dedent" or "Empty" or "Cursor")
                    continue;
                if (three && line.TryGetValue(i, out var ln))
                    row = ln; /* mostly known for the word that ends the line before */
                if (three && word == New)
                {
                    fresh = true;
                    deep = index;
                    continue;
                }
                if (three)
                    now = row;
                int indent = -1;
                if (three ? fresh : line.ContainsKey(i))
                {
                    indent = three ? deep : column.GetValueOrDefault(i, 1) - 1;
                    if (indent > 0)
                        unit = unit == 0 ? indent : Gcd(unit, indent);
                }
                fresh = false;
                bool called = word is "id" or "@" or "type" or "call";
                seen.Add((word switch
                {
                    "id" or "@" => name[index],
                    "value" => OneLine(value[index]),
                    "type" => Types3[index],
                    "call" => Calls3[index],
                    _ => word
                }, called || word == "value", now, indent));
            }
            foreach (var (word, called, now, indent) in seen)
            {
                if (indent >= 0)
                    w.Line(now, unit == 0 ? 0 : indent / unit);
                w.Put(word, called);
            }
            return w.ToString();
        }
        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
        static string OneLine(string v) => v.StartsWith("NodePath(") ? "^" + v[9..^1] : v.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

        /// <summary>Puts words next to each other the way people write GDScript.</summary>
        sealed class Writer
        {
            readonly StringBuilder o = new(); int at = 1; string last = New; bool lastName, path, tight; readonly Stack<string> open = new();
            /// <summary>Starts a line. Lines keep their numbers, so what the game reports about them fits.</summary>
            public void Line(int n, int indent)
            {
                if (o.Length > 0)
                {
                    o.Append('\n');
                    at++;
                } while (at < n)
                {
                    o.Append('\n');
                    at++;
                }
                o.Append('\t', Math.Max(0, open.Count > 0 && indent == 0 ? 0 : indent));
                last = New;
                lastName = path = tight = false;
            }
            public void Put(string w, bool name)
            {
                bool ends = lastName || last is ")" or "]" or "}" or "self" or "super" or "PI" or "TAU" or "INF" or "NAN" or "_";
                bool space = last != New && !tight && !(last is "(" or "[" or "{" or "." or "$" or "~" or "!" or "`");
                switch (w)
                {
                    case ")":
                    case "]":
                    case "}":
                    case ",":
                    case ";":
                    case ".":
                        space = false;
                        break;
                    case ":":
                        space = false;
                        break;
                    case "=" when last == ":":
                        space = false;
                        break;
                    case "(":
                        if (ends || last is "preload" or "func" or "yield" or "assert" or "signal")
                            space = false;
                        break;
                    case "[":
                        if (ends)
                            space = false;
                        break;
                }
                if (last == "$" || path && (w is "/" or "%" || last is "/" or "%"))
                    space = false;
                bool sign = w is "-" or "+" or "%" or "&" && !ends;
                if (w == "=" && last == ":")
                {
                    o.Length--;
                    o.Append(" :");
                }
                if (space)
                    o.Append(' ');
                o.Append(w);
                path = last == "$" || w == "$" || path && (w is "/" or "%" || last is "/" or "%");
                tight = sign;
                if (w is "(" or "[" or "{")
                    open.Push(w);
                else if (w is ")" or "]" or "}" && open.Count > 0)
                    open.Pop();
                last = w;
                lastName = name;
            }
            public override string ToString() => o.ToString().TrimEnd() + "\n";
        }

        /// <summary>Hands a longer text to the game, in pieces it can take.</summary>
        void Hand(string text)
        {
            G.Eval("bridge.mem['text'] = ''\nreturn 0");
            for (int i = 0; i < text.Length;)
            {
                int n = Math.Min(6000, text.Length - i);
                if (i + n < text.Length && char.IsHighSurrogate(text[i + n - 1]))
                    n--;
                G.Eval($"bridge.mem['text'] += {Quote(text.Substring(i, n)).Replace("\t", "\\t")}\nreturn 0");
                i += n;
            }
        }
        static string Nameless(string text) => Regex.Replace(text, @"(?m)^(\s*(?:@\w+\s+)*)class_name\s+\w+\s*(?:,\s*""[^""]*"")?", "$1");
        const string Try = @"var t = bridge.mem['text']
var c = GDScript.new()
var said := ''
var ear = null
if ClassDB.class_exists('Logger') and OS.has_method('add_logger'):
	var l = GDScript.new()
	l.source_code = 'extends Logger\nvar said := """"\nfunc _log_error(f, file, line, code, why, e, kind, b):\n\tif said == """": said = ""Line %d: %s"" % [line, code if why == """" else why]\nfunc _log_message(m, e):\n\tpass\n'
	if l.reload() == OK:
		ear = l.new()
		OS.call('add_logger', ear)
c.source_code = t
var r = c.reload()
if ear != null:
	OS.call('remove_logger', ear)
	said = ear.said
if r != OK: return 'no ' + said
if 'ID' == '0': return 'yes'
var a := []
for v in c.get_script_property_list():
	if v.usage & 4096: a.append(v.name)
var b := []
for v in instance_from_id(ID).get_script_property_list():
	if v.usage & 4096: b.append(v.name)
return 'yes' if a == b else 'vars'";
        /// <summary>
        /// Replaces a script while the game runs. Null when it was done, otherwise why not. It is compiled on a copy first, because a script that fails would leave every object of it without functions;
        /// and its variables have to stay the same, because the living objects already have theirs.
        /// </summary>
        public string Rewrite(long id, string text)
        {
            lock (gate)
            {
                var d = ById(id & ~Whole);
                if (d is not { Script: true })
                    return "Only the game's scripts can be changed.";
                d = Whole1(d);
                var was = Source(Tag + d.Index);
                if (was == null)
                    return SourceWhy;
                text = text.Replace("\r", "");
                try
                {
                    // a copy can't have the same global name; the line stays, so lines keep their numbers
                    Hand(Nameless(text));
                    var r = G.Eval((three ? Try.Replace("& 4096", "& 8192") : Try).Replace("ID", d.Id));
                    if (r == "vars")
                        return "Variables can't be added, removed or reordered while the game runs: its objects already have theirs. Functions can.";
                    if (r != "yes")
                        return r.Length > 3 ? Regex.Replace(r[3..], "(Parse|Compile) Error: ", "") : "The game couldn't compile that, so nothing was changed. Look for a missing colon, bracket or a misspelled name.";
                    Hand(three ? Nameless(text) : text); /* 3 takes a packed script for another one with the same name */
                    var keep = d.Statics.Count == 0 ? "" : string.Join("\n", d.Statics.Select(v => $"bridge.mem['static {v.name}'] = s.get({Quote(v.name)})")) + "\n";
                    G.Eval($"var s = instance_from_id({d.Id})\n{keep}s.source_code = bridge.mem['text']\nreturn 0");
                    // a packed script would be read from its tokens again: without them it is read from the text
                    if (!three)
                    {
                        if (d.At == 0)
                            d.At = G.Pointers(new[] { d.Id })[0];
                        var own = new byte[0x800];
                        int n = p.ReadSome(d.At, own, own.Length);
                        for (int i = 0x40; i + 8 <= n; i += 8)
                            if (BitConverter.ToInt64(own, i) is var q && q > 0x10000 && (q & 7) == 0 && p.TryRead(q, 8, out var b) && BitConverter.ToInt32(b) == 0x43534447)
                                p.Write(d.At + i, 0L);
                    }
                    var back = string.Join("\n", d.Statics.Select(v => $"s.set({Quote(v.name)}, bridge.mem['static {v.name}'])"));
                    r = G.Eval($"var s = instance_from_id({d.Id})\nvar r = s.reload(true)\n{back}\nreturn r");
                    if (r != "0")
                        return "The game refused the new script (" + r + ").";
                    first.TryAdd(d, was);
                    if (first[d] == text)
                        first.Remove(d);
                    texts[d] = text;
                    foreach (var k in defs)
                        if (k.Script)
                            k.Info = null;
                    Look(true); // an editor's Godot gives every object of the script new variables
                    return null;
                }
                catch (Exception e) when (e is TimeoutException or FormatException) { return e.Message; }
            }
        }
        public int LineOf(GameMethod m)
        {
            lock (gate)
            {
                if (!byName.TryGetValue(m.Owner, out var d) || Source(Tag + d.Index) is not { } t)
                    return 0;
                var x = Regex.Match(t, $@"(?m)^[ \t]*(static[ \t]+)?func[ \t]+{Regex.Escape(m.Name)}[ \t]*\(");
                return x.Success ? t.AsSpan(0, x.Index).Count('\n') + 1 : 0;
            }
        }
        /// <summary>The script as it was before it was changed, or null when it wasn't.</summary>
        public string Original(long id)
        {
            lock (gate)
                return ById(id & ~Whole) is { } d ? first.GetValueOrDefault(Whole1(d)) : null;
        }
        void PutBack()
        {
            foreach (var (d, t) in first.ToList())
                try
                {
                    Rewrite(Tag + d.Index, t);
                }
                catch (Exception e) when (e is BadAddress or NotSupportedException or System.ComponentModel.Win32Exception) { Log.Write("script not put back: " + e.Message); }
        }
        /// <summary>Runs lines in the game's own language and says what came back.</summary>
        public string Talk(string code, long it)
        {
            lock (gate)
            {
                code = code.Replace("\r", "").Trim('\n');
                var o = it == 0 ? null : Find(it);
                var pre = o == null ? "" : $"var it = instance_from_id({o.Id})\n";
                var l = code.TrimEnd().Split('\n');
                var end = l[^1];
                string R(string s)
                {
                    var r = G.Eval(pre + s);
                    return r is "<null>" or "Null" ? "Done." : r;
                }
                // the answer of the last line is what one wants to see, when it has one
                if (end.Length > 0 && !char.IsWhiteSpace(end[0]) && !Regex.IsMatch(end, @"^(var|const|for|while|if|elif|else|match|return|pass)\b|(?<![=!<>])=(?!=)(?![^(]*\))"))
                    try
                    {
                        return R(string.Join("\n", l[..^1].Append("return " + end)));
                    }
                    catch (FormatException) { }
                try
                {
                    return R(code);
                }
                catch (FormatException) { Hand("extends Node\nfunc run(bridge, tree):\n" + string.Join("\n", (pre + code).Split('\n').Select(x => "\t" + x))); var why = G.Eval((three ? Try.Replace("& 4096", "& 8192") : Try).Replace("ID", "0")); int off = pre == "" ? 2 : 3; throw new FormatException(why.Length > 3 ? Regex.Replace(why[3..], @"^Line (\d+): (?:(?:Parse|Compile) Error: )?", m => l.Length == 1 ? "" : $"Line {int.Parse(m.Groups[1].Value) - off}: ") : "The game couldn't understand that. Write it the way GDScript does."); }
            }
        }
        public long Meant(string said)
        {
            var m = Regex.Match(said ?? "", three ? @":(\d+)\]$" : @"#(-?\d+)>\]?$");
            if (!m.Success)
                return 0;
            lock (gate)
                return Home(G.Pointers(new[] { m.Groups[1].Value })[0]);
        }
    }
}
