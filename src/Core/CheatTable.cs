using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PCEngine
{
    public enum Press
    {
        Toggle, On, Off, Set, Add, Take
    }

    /// <summary>Keys that do something to a value or script while the game is in front. Keys are Windows key numbers, the last one is the one that fires.</summary>
    public sealed class Shortcut
    {
        public List<int> Keys { get; set; } = new(); public Press Do
        {
            get; set;
        }
        public string By { get; set; } = ""; [JsonIgnore] public bool Was;
        static readonly (int, string)[] named = { (0x11, "Ctrl"), (0x10, "Shift"), (0x12, "Alt"), (0x20, "Space"), (0x09, "Tab"), (0x08, "Backspace"), (0x2D, "Insert"), (0x2E, "Delete"), (0x24, "Home"), (0x23, "End"), (0x21, "PageUp"), (0x22, "PageDown"), (0x25, "Left"), (0x26, "Up"), (0x27, "Right"), (0x28, "Down"), (0x6A, "Num*"), (0x6B, "NumPlus"), (0x6D, "Num-"), (0x6E, "Num."), (0x6F, "Num/"), (0x13, "Pause"), (0x91, "ScrollLock"), (0x04, "MiddleMouse"), (0x05, "Mouse4"), (0x06, "Mouse5"), (0xC0, "`"), (0xBD, "-"), (0xBB, "="), (0xDB, "["), (0xDD, "]"), (0xDC, "\\"), (0xBA, ";"), (0xDE, "'"), (0xBC, ","), (0xBE, "."), (0xBF, "/") };
        public static string Name(int k) => k is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A ? ((char)k).ToString() : k is >= 0x60 and <= 0x69 ? "Num" + (k - 0x60) : k is >= 0x70 and <= 0x87 ? "F" + (k - 0x6F) : named.FirstOrDefault(n => n.Item1 == k).Item2 ?? "Key" + k;
        public static bool IsModifier(int k) => k is 0x10 or 0x11 or 0x12;
        public string Text => string.Join("+", Keys.OrderBy(k => !IsModifier(k)).Select(Name));
        /// <summary>"Ctrl+F5" as key numbers; null when a word isn't a key or there is no key besides Ctrl, Shift and Alt.</summary>
        public static List<int> Parse(string s)
        {
            var o = new List<int>();
            foreach (var w in (s ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int k = Enumerable.Range(1, 254).FirstOrDefault(k => Name(k).Equals(w, StringComparison.OrdinalIgnoreCase));
                if (k == 0)
                    return null;
                if (!o.Contains(k))
                    o.Add(k);
            }
            return o.Any(k => !IsModifier(k)) ? o.OrderBy(k => !IsModifier(k)).ToList() : null;
        }
        public string Says => Text + (Do switch { Press.Toggle => " switches it", Press.On => " switches it on", Press.Off => " switches it off", Press.Set => " sets " + By, Press.Add => " adds " + By, _ => " takes " + By });
    }

    /// <summary>One line of a table: a value, or a script when Script isn't null. Group is the path of headings above it.</summary>
    public sealed class Entry
    {
        public const string Sep = " \u203A "; public string Name, Group = "", Script; public Kind Kind = Kind.Int32; public int Length; public Address Address; public bool Hex; public List<string[]> Choices = new(); public List<Shortcut> Keys = new();
        public static string Join(string group, string name) => group == "" ? name : group + Sep + name;
    }

    /// <summary>Cheat Engine tables (.CT), read and written. What can't be carried over is said, never dropped in silence.</summary>
    public static class CheatTable
    {
        static readonly (Kind kind, string name)[] types = { (Kind.Byte, "Byte"), (Kind.Int16, "2 Bytes"), (Kind.Int32, "4 Bytes"), (Kind.Int64, "8 Bytes"), (Kind.Float, "Float"), (Kind.Double, "Double"), (Kind.Text, "String"), (Kind.Bytes, "Array of byte") };

        public static (List<Entry> entries, List<string> notes) Read(string xml)
        {
            XElement root;
            try
            {
                using var r = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, CheckCharacters = false });
                root = XDocument.Load(r).Root;
            }
            catch (XmlException e) { throw new FormatException("This file isn't a Cheat Engine table: " + e.Message); }
            if (root.Name.LocalName != "CheatTable")
                throw new FormatException("This file isn't a Cheat Engine table.");
            var o = new List<Entry>();
            var notes = new List<string>();
            if (root.Element("CheatEntries") is { } all)
                foreach (var e in all.Elements("CheatEntry"))
                    One(e, "", null, o, notes);
            if (!string.IsNullOrWhiteSpace(root.Element("LuaScript")?.Value))
                notes.Add("The table has a Lua script, which PCEngine doesn't run. Entries that depend on it may not work.");
            if (root.Element("UserdefinedSymbols")?.HasElements == true)
                notes.Add("The table names addresses of its own; those names weren't carried over.");
            return (o, notes);
        }
        static void One(XElement e, string group, Address above, List<Entry> o, List<string> notes)
        {
            string T(string n) => e.Element(n)?.Value;
            var name = (T("Description") ?? "").Trim();
            if (name.Length > 1 && name[0] == '"' && name[^1] == '"')
                name = name[1..^1];
            name = name.Replace(Entry.Sep, " > ").Trim();
            if (name == "")
                name = "No description";
            var type = T("VariableType");
            var at = above;
            var x = new Entry { Name = name, Group = group, Hex = T("ShowAsHex") == "1" };
            bool take = false;
            if (T("AssemblerScript") is { } script)
            {
                x.Script = script.Replace("\r\n", "\n").Replace("\n", "\r\n");
                take = true;
                if (Regex.IsMatch(script, @"\{\$(lua|c|ccode)\b", RegexOptions.IgnoreCase))
                    notes.Add($"{name}: uses Lua or C inside the script, which won't switch on here.");
            }
            else if (T("Address") is { } place && T("GroupHeader") != "1")
            {
                x.Address = at = Place(place, e.Element("Offsets")?.Elements("Offset").Select(f => f.Value).Reverse().ToList(), above);
                int k = Array.FindIndex(types, t => t.name.Equals(type, StringComparison.OrdinalIgnoreCase));
                x.Kind = k >= 0 ? types[k].kind : type == "Pointer" ? Kind.Pointer : Kind.Auto;
                int.TryParse(T("Length"), out var len);
                int.TryParse(T("ByteLength"), out var blen);
                x.Length = x.Kind == Kind.Text ? len : x.Kind == Kind.Bytes ? blen : 0;
                if (x.Kind is Kind.Text or Kind.Bytes && x.Length is < 1 or > 4096)
                    x.Length = 16;
                if (x.Kind == Kind.Text && T("Unicode") == "1")
                {
                    notes.Add($"{name}: two-byte text is shown as bytes.");
                    x.Kind = Kind.Bytes;
                    x.Length = Math.Min(4096, x.Length * 2);
                }
                if (x.Kind == Kind.Auto)
                    notes.Add($"{name}: the type {type} isn't known here.");
                else if (x.Address == null)
                    notes.Add($"{name}: the address {place} couldn't be read.");
                else
                    take = true;
            }
            if (T("DropDownList") is { } drop)
                foreach (var l in drop.Split('\n', StringSplitOptions.TrimEntries))
                    if (l.IndexOf(':') is > 0 and var c)
                        x.Choices.Add(new[] { l[..c].Trim(), l[(c + 1)..].Trim() });
            foreach (var h in e.Element("Hotkeys")?.Elements("Hotkey") ?? Enumerable.Empty<XElement>())
            {
                var keys = h.Element("Keys")?.Elements("Key").Select(q => int.TryParse(q.Value, out var v) ? v : 0).Where(v => v is > 0 and < 256).ToList() ?? new();
                Press? act = h.Element("Action")?.Value switch
                {
                    "Toggle Activation" => Press.Toggle,
                    "Activate" => Press.On,
                    "Deactivate" => Press.Off,
                    "Set Value" => Press.Set,
                    "Increase Value" => Press.Add,
                    "Decrease Value" => Press.Take,
                    _ => null
                };
                if (keys.Count == 0 || act == null)
                    notes.Add($"{name}: one of its hotkeys wasn't understood.");
                else
                    x.Keys.Add(new Shortcut { Keys = keys.OrderBy(q => !Shortcut.IsModifier(q)).ToList(), Do = act.Value, By = h.Element("Value")?.Value ?? "" });
            }
            if (take)
                o.Add(x);
            foreach (var c in e.Element("CheatEntries")?.Elements("CheatEntry") ?? Enumerable.Empty<XElement>())
                One(c, Entry.Join(group, name), at, o, notes);
        }

        static readonly Regex form = new(@"^(?<n>""[^""]+""|[^+""]+?\.(exe|dll|asi|bin)|[\w.:!$@?]+)(?<r>([+-](0x)?[0-9A-F]+)*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static long? Num(string s)
        {
            bool neg = s.StartsWith('-');
            s = s.TrimStart('+', '-');
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                s = s[2..];
            return long.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? neg ? -v : v : null;
        }
        static long? Sum(string s)
        {
            long t = 0;
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(s, "[+-][^+-]*"))
                if (Num(m.Value.Replace(" ", "")) is { } v)
                    t += v;
                else
                    return null;
            return t;
        }
        /// <summary>An address as Cheat Engine writes it: "game.exe"+1A0, player+10, [[game.exe+8]+10]+C, or +18 counted from the entry above. Null when it isn't one.</summary>
        public static Address Place(string s, List<string> offsets = null, Address above = null)
        {
            s = s.Trim();
            Address a;
            if (s.StartsWith('['))
            {
                int d = 0, i = 0;
                for (; i < s.Length; i++)
                {
                    if (s[i] == '[')
                        d++;
                    else if (s[i] == ']' && --d == 0)
                        break;
                }
                if (i == s.Length || Place(s[1..i]) is not { } inner || (s[(i + 1)..].Trim() is var rest && rest != "" && rest[0] is not ('+' or '-')) || Sum(rest) is not { } add || add is > int.MaxValue or < -int.MaxValue)
                    return null;
                a = new Address { Module = inner.Module, Offset = inner.Offset, Steps = inner.Steps.Append((int)add).ToArray() };
            }
            else if (s.StartsWith('+') || s.StartsWith('-'))
            {
                if (above == null || Sum(s) is not { } add || add is > int.MaxValue or < -int.MaxValue)
                    return null;
                a = above.Steps.Length == 0 ? new Address { Module = above.Module, Offset = above.Offset + add } : new Address { Module = above.Module, Offset = above.Offset, Steps = above.Steps.Take(above.Steps.Length - 1).Append(above.Steps[^1] + (int)add).ToArray() };
            }
            else
            {
                var m = form.Match(Regex.Replace(s, @"\s*([+-])\s*", "$1"));
                if (!m.Success)
                    return null;
                var n = m.Groups["n"].Value;
                long off = Sum(m.Groups["r"].Value) ?? 0;
                a = n[0] != '"' && Num(n) is { } plain ? new Address { Offset = plain + off } : new Address { Module = n.Trim('"'), Offset = off };
            }
            if (offsets != null)
            {
                var l = offsets.Select(f => Num(f.Trim())).ToList();
                if (l.Any(v => v is null or > int.MaxValue or < -int.MaxValue))
                    return null;
                a.Steps = a.Steps.Concat(l.Select(v => (int)v.Value)).ToArray();
            }
            return a;
        }

        public static string Write(IEnumerable<Entry> entries, bool x64)
        {
            int id = 0;
            var all = entries.ToList();
            static string H(long v) => v < 0 ? "-" + (-v).ToString("X") : v.ToString("X");
            XElement Body(Entry x, IEnumerable<XElement> under)
            {
                var e = new XElement("CheatEntry", new XElement("ID", id++), new XElement("Description", $"\"{x.Name}\""));
                if (x.Hex)
                    e.Add(new XElement("ShowAsHex", 1));
                if (x.Script != null)
                    e.Add(new XElement("VariableType", "Auto Assembler Script"), new XElement("AssemblerScript", x.Script));
                else if (x.Address != null)
                {
                    var k = x.Kind == Kind.Pointer ? x64 ? Kind.Int64 : Kind.Int32 : x.Kind;
                    e.Add(new XElement("VariableType", types.First(t => t.kind == k).name));
                    if (k == Kind.Text)
                        e.Add(new XElement("Length", x.Length), new XElement("Unicode", 0), new XElement("ZeroTerminate", 1));
                    if (k == Kind.Bytes)
                        e.Add(new XElement("ByteLength", x.Length));
                    var a = x.Address;
                    e.Add(new XElement("Address", a.Module == null ? H(a.Offset) : (a.Module.Contains('.') ? $"\"{a.Module}\"" : a.Module) + (a.Offset < 0 ? H(a.Offset) : a.Offset == 0 && a.Steps.Length > 0 ? "" : "+" + H(a.Offset))));
                    if (a.Steps.Length > 0)
                        e.Add(new XElement("Offsets", a.Steps.Reverse().Select(s => new XElement("Offset", H(s)))));
                }
                else
                    e.Add(new XElement("GroupHeader", 1));
                if (x.Choices.Count > 0)
                    e.Add(new XElement("DropDownList", new XAttribute("DisplayValueAsItem", 1), string.Join("\n", x.Choices.Select(c => c[0] + ":" + c[1]))));
                if (x.Keys.Count > 0)
                    e.Add(new XElement("Hotkeys", x.Keys.Select((k, i) => { var h = new XElement("Hotkey", new XElement("Action", k.Do switch { Press.Toggle => "Toggle Activation", Press.On => "Activate", Press.Off => "Deactivate", Press.Set => "Set Value", Press.Add => "Increase Value", _ => "Decrease Value" }), new XElement("Keys", k.Keys.Select(q => new XElement("Key", q)))); if (k.By != "") h.Add(new XElement("Value", k.By)); h.Add(new XElement("ID", i)); return h; })));
                var u = under.ToList();
                if (u.Count > 0)
                    e.Add(new XElement("CheatEntries", u));
                return e;
            }
            IEnumerable<XElement> Level(string path)
            {
                var heads = all.Where(x => path == "" ? x.Group != "" : x.Group.StartsWith(path + Entry.Sep)).Select(x => x.Group[(path == "" ? 0 : path.Length + Entry.Sep.Length)..].Split(Entry.Sep)[0]).Distinct().ToList();
                foreach (var x in all.Where(x => x.Group == path))
                    yield return Body(x, heads.Remove(x.Name) ? Level(Entry.Join(path, x.Name)) : Enumerable.Empty<XElement>()); // a heading that is itself an entry
                foreach (var h in heads.ToList())
                    yield return Body(new Entry { Name = h }, Level(Entry.Join(path, h)));
            }
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + new XElement("CheatTable", new XAttribute("CheatEngineTableVersion", 45), new XElement("CheatEntries", Level(""))) + "\n";
        }
    }
}
