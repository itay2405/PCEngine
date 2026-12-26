using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>Makes a function written in Lua, GDScript or JavaScript answer one thing always: a line at its start that answers before the rest is reached. The mark behind it says whose line it is.</summary>
    public static class Early
    {
        const string Mark = "PCEngine"; public static bool Can(IEngine e) => e?.Tongue is "Lua" or "GDScript" or "JavaScript" or "REDscript" or "Blueprint";
        public static string Always(IEngine e, GameMethod m, string value, bool undo)
        {
            if (!Can(e))
                return m.Name + " is written in the game's script language: change it in Source.";
            var c = e.Script(m.Owner) ?? e.Classes().FirstOrDefault(x => x.Name == m.Owner);
            if (c == null || e.Source(c.Id) is not { } t)
                return e.SourceWhy ?? $"{m.Owner} has no script text.";
            int line = e.LineOf(m);
            // the engine says the line; once the script was changed it may be wrong or missing: then the name has to do, when only one function has it
            int from = 0, no = 1;
            var all = t.Split('\n').Select(l => { var x = (line: no++, at: Start(t, from, m.Name, e.Tongue)); from += l.Length + 1; return x; }).Where(x => x.at >= 0).ToList();
            var its = Mine(all.Where(x => Marked(x.at) == undo).ToList()) ?? Mine(all);
            (int line, int at)? Mine(List<(int line, int at)> l) => l.Any(x => x.line == line) ? l.First(x => x.line == line) : l.Count == 1 || undo && l.Count > 0 && l.All(x => Marked(x.at)) ? l.MinBy(x => Math.Abs(x.line - line)) : null;
            int at = its?.at ?? -1;
            bool Marked(int i) => Told(t, i, e.Tongue).Success;
            if (at < 0)
                return $"The start of {m.Name} can't be read. Change it in Source.";
            var there = Told(t, at, e.Tongue);
            if (undo)
                return there.Success ? e.Rewrite(c.Id, t.Remove(at, there.Length)) : null;
            if (there.Success)
                return m.Name + " always answers the same now. Put that back first.";
            var say = Say(value, m, e.Tongue);
            var indent = Regex.Match(t[at..], @"\A(?:[ \t]*(?:#[^\n]*)?\n)*([ \t]+)").Groups[1].Value;
            return e.Rewrite(c.Id, t.Insert(at, e.Tongue switch
            {
                "Lua" => $" do return {say}end --[[{Mark}]]",
                "GDScript" => $"{indent}return {say}# {Mark}\n",
                _ => $" return {say.TrimEnd()}; /*{Mark}*/".Replace("return ;", "return;")
            }));
        }
        static System.Text.RegularExpressions.Match Told(string t, int at, string tongue) => Regex.Match(t[at..Math.Min(t.Length, at + 2000)], tongue switch { "Lua" => @"\A do return [^\n]*?end --\[\[PCEngine\]\]", "GDScript" => @"\A[ \t]*return[^\n]*# PCEngine\n", _ => @"\A return[^\n]*?; /\*PCEngine\*/" });
        /// <summary>Numbers, true and false and quoted texts as they are, other words as a text.</summary>
        static string Say(string v, GameMethod m, string tongue)
        {
            if (v == null)
                return tongue != "GDScript" ? "" : m.Returns switch
                {
                    "int" or "System.Int32" or "System.Int64" => "0 ",
                    "float" or "System.Single" or "System.Double" => "0.0 ",
                    "bool" or "System.Boolean" => "false ",
                    "String" or "System.String" => "\"\" ",
                    _ => ""
                };
            v = v.Trim();
            if (Regex.IsMatch(v, @"^(-?\d+(\.\d+)?([eE][-+]?\d+)?|true|false|""[^""\n]*""|'[^'\n]*')$"))
                return v + " ";
            if (v is "nil" or "null" or "")
                return tongue == "Lua" ? "nil " : "null ";
            return "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\" ";
        }
        /// <summary>Where the first thing a function does would stand, -1 when it isn't written in the usual way.</summary>
        static int Start(string t, int from, string name, string tongue)
        {
            var n = Regex.Escape(name);
            var head = new Regex(tongue switch
            {
                "Lua" => $@"function[ \t]*(?:[\w.]+[.:])?{n}[ \t]*\(|\b{n}\b['""\]]*[ \t]*=[ \t]*function[ \t]*\(|function[ \t]*[\w.:]*[ \t]*\(",
                "GDScript" => $@"func[ \t]+{n}[ \t]*\(",
                _ => $@"(?<![\w$.]){n}[ \t]*(?:[:=][ \t]*)?(?:async[ \t]+)?(?:function\b[ \t]*\*?[ \t]*[\w$]*[ \t]*)?\(|(?<![\w$]){n}[ \t]*[:=][ \t]*(?:async[ \t]+)?[\w$]+[ \t]*(?==>)"
            }).Match(t, from);
            int stop = t.IndexOf('\n', from);
            if (!head.Success || stop >= 0 && head.Index > stop)
                return -1;
            int i = head.Index + head.Length;
            if (t[i - 1] == '(')
            {
                int deep = 1;
                char said = '\0';
                for (; i < t.Length && deep > 0; i++)
                {
                    char c = t[i];
                    if (said != 0)
                    {
                        if (c == '\\')
                            i++;
                        else if (c == said)
                            said = '\0';
                    }
                    else if (c is '"' or '\'')
                        said = c;
                    else if (c == '(')
                        deep++;
                    else if (c == ')')
                        deep--;
                }
                if (deep > 0)
                    return -1;
            }
            if (tongue == "Lua")
                return i;
            var rest = Regex.Match(t[i..], tongue == "GDScript" ? @"\A[ \t]*(->[ \t]*[\w.\[\], ]+?)?[ \t]*:[ \t]*(#[^\n]*)?\n" : @"\A\s*(=>)?\s*\{");
            return rest.Success ? i + rest.Length : -1;
        }
    }
}
