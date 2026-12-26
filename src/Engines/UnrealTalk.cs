using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    public sealed partial class UnrealView
    {
        /// <summary>The console: functions and fields by name, and everything else goes to Unreal's own console, which most games hide but few take out.</summary>
        public string Talk(string code, long it) => string.Join("\n", code.Replace("\r", "").Split('\n').Select(l => l.Trim().TrimEnd(';').Trim()).Where(l => l != "" && !l.StartsWith("//")).Select(l => Say(l, it)));
        string Say(string line, long it)
        {
            if (Regex.Match(line, @"^([\w`]+)\.(`[^`]+`|\w+)\s*\((.*)\)$") is { Success: true } call)
            {
                var name = call.Groups[2].Value.Trim('`');
                var given = Given(call.Groups[3].Value);
                var (cls, at) = Who(call.Groups[1].Value, it);
                var l = Methods(cls).Where(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (l.Count == 0)
                    throw new NotSupportedException($"{U.NameOf(cls)} has no function {name}.");
                var m = l.FirstOrDefault(x => x.Asks == given.Count || x.Takes.Count == given.Count) ?? l[0];
                if (!m.Static && at == 0)
                    at = Instances(cls, 2) is { Count: 1 } one ? one[0] : throw new NotSupportedException($"{m.Name} works on an object, and there isn't exactly one {U.NameOf(cls)}. Open one in Object: here it is called it.");
                return Invoke(m, at, given);
            }
            if (Regex.Match(line, @"^(\w+)\.([\w`. ]+?)\s*(?:=\s*(.+))?$") is { Success: true } f && (f.Groups[1].Value is "it" or "me" || Classes().Any(c => c.Name == f.Groups[1].Value)))
            {
                var (cls, at) = Who(f.Groups[1].Value, it);
                if (at == 0)
                    at = Instances(cls, 2) is { Count: 1 } one ? one[0] : throw new NotSupportedException($"There isn't exactly one {U.NameOf(cls)}. Open one in Object: here it is called it.");
                var name = f.Groups[2].Value.Trim('`');
                var field = Get(cls).Fields.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new NotSupportedException($"{U.NameOf(cls)} has no field {name}.");
                long to = at + field.Offset;
                if (field.Kind is Kind.Auto or Kind.Pointer or Kind.Bytes && Said(to, field) == null)
                    return field.Kind == Kind.Pointer ? p.ReadPtr(to) is var o && o == 0 ? "null" : o.ToString("X") : throw new NotSupportedException($"{field.Name} holds more than a number. Look at it in Object.");
                int size = Values.Size(field.Kind, 8);
                string Told() => Said(to, field) ?? (field.Bit is >= 0 and var b ? (p.U8(to) >> b & 1) != 0 ? "true" : "false" : field.Names != 0 && Word(field.Names, Low(p.Read(to, size)), size) is { } w ? w : Values.Show(field.Kind, p.Read(to, size)));
                if (!f.Groups[3].Success)
                    return Told();
                var now = f.Groups[3].Value.Trim();
                if (field.Bit is >= 0 and var bit)
                {
                    var yes = Values.Yes(now) ?? throw new NotSupportedException("true or false goes here.");
                    byte had = p.U8(to);
                    p.Write(to, new[] { (byte)(yes ? had | 1 << bit : had & ~(1 << bit)) });
                }
                else if (Spell(to, field, now.Trim('"')) is { } parts)
                    foreach (var (x, b) in parts)
                        p.Write(x, b);
                else
                    p.Write(to, Values.Parse(field.Kind, field.Names != 0 && Valued(field.Names, now) is { } v ? v.ToString() : now, 8) ?? throw new NotSupportedException($"{now} doesn't fit {field.Name}."));
                return Told();
            }
            long lib = U.FindClass("KismetSystemLibrary"), me = lib == 0 ? 0 : U.Default(lib);
            if (me == 0)
                throw new NotSupportedException("The game isn't far enough yet to be talked to.");
            var word = line.Split(' ')[0];
            double Now() => word.Contains('.') ? U.Call(me, "GetConsoleVariableFloatValue", Words_(word)) : 0;
            if (word != line)
                U.Call(me, "ExecuteConsoleCommand", U.World(), Words_(line), U.Controller());
            else if (Now() is var v and not 0)
                return $"{word} = {v:0.######}";
            else
                U.Call(me, "ExecuteConsoleCommand", U.World(), Words_(line), U.Controller());
            return Now() is var after and not 0 ? $"{word} = {after:0.######}" : "Sent to Unreal's own console. It doesn't say what came of it.";
        }
        static long Low(byte[] b)
        {
            long v = 0;
            for (int i = b.Length - 1; i >= 0; i--)
                v = v << 8 | b[i];
            return v;
        }
        (long cls, long at) Who(string n, long it)
        {
            if (n == "it")
                return it != 0 && ClassAt(it) is var c and not 0 ? (c, it) : throw new NotSupportedException("Open an object first: here it is called it.");
            if (n == "me")
                return Me() is var me and not 0 ? (ClassAt(me), me) : throw new NotSupportedException("You have no body in the game right now.");
            return Classes().FirstOrDefault(c => c.Name == n.Trim('`')) is { } k ? (k.Id, 0) : throw new NotSupportedException($"There is no class {n}. it is the object that is open, me is your own body.");
        }
        long said; int saidNo; byte[] Words_(string t)
        {
            if (t.Length > 250)
                throw new NotSupportedException("At most 250 letters.");
            if (said == 0)
                said = p.Alloc(0x1000, 0, true);
            long at = said + saidNo++ % 8 * 0x200;
            p.Write(at, Encoding.Unicode.GetBytes(t + "\0"));
            return BitConverter.GetBytes(at).Concat(BitConverter.GetBytes(t.Length + 1)).Concat(BitConverter.GetBytes(t.Length + 1)).ToArray();
        }
        static List<string> Given(string s)
        {
            var o = new List<string>();
            int deep = 0, from = 0;
            bool said = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '"')
                    said = !said;
                else if (!said && s[i] is '(' or '[')
                    deep++;
                else if (!said && s[i] is ')' or ']')
                    deep--;
                else if (s[i] == ',' && deep == 0 && !said)
                {
                    o.Add(s[from..i].Trim());
                    from = i + 1;
                }
            }
            if (s[from..].Trim() is { Length: > 0 } last)
                o.Add(last);
            return o;
        }
        public long Meant(string answer)
        {
            var a = Regex.Match(answer ?? "", @"(?:^|\n)([0-9A-F]{6,16})$");
            try
            {
                return a.Success && Convert.ToInt64(a.Groups[1].Value, 16) is var at && ClassAt(at) != 0 ? at : 0;
            }
            catch (BadAddress) { return 0; }
        }
    }
}
