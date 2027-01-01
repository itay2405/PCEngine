using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>The text of a Lua game's scripts, and changing one function at a time while the game runs.</summary>
    public sealed partial class LuaView
    {
        readonly Dictionary<string, string> texts = new(), originals = new(); /* functions keep the line they had at first; how many lines each got longer since */ readonly Dictionary<string, SortedDictionary<int, int>> longer = new(); public string SourceWhy
        {
            get; private set;
        }

        /// <summary>The script a class was written in: the one most of its functions come from.</summary>
        string FileOf(Def d) => d == null ? null : d.File ?? (d.Class != 0 && byTable.TryGetValue(d.Class, out var c) ? c : d).Functions.Select(f => M.Read(f.f.To, f.f.Kind)).Where(f => f is { Script: true }).GroupBy(f => f.Source).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        public string Source(long id)
        {
            SourceWhy = null;
            var f = FileOf(ById(id));
            if (f == null)
            {
                SourceWhy = "This table has no functions written in Lua, so no script belongs to it.";
                return null;
            }
            if (texts.TryGetValue(f, out var t))
                return t;
            t = Find(f)?.Replace("\r", "").TrimStart('\uFEFF');
            if (t == null || t.StartsWith('\x1b'))
            {
                SourceWhy = t == null ? $"{Nice(f)} isn't in the game's folder and the game doesn't hand it out, so its text can't be shown." : $"{Nice(f)} was shipped compiled, without its text.";
                return null;
            }
            return texts[f] = t;
        }
        string Find(string source)
        {
            if (source == "" || source[0] is not ('@' or '='))
                return source;
            if (!Disk.Here(source[1..]))
                return null; // the game isn't asked to open it either
            var name = source[1..].Replace('/', '\\').TrimStart('.', '\\');
            if (source[1..] is var whole && Path.IsPathRooted(whole) && File.Exists(whole))
                return File.ReadAllText(whole);
            try
            {
                var dir = Path.GetDirectoryName(p.PathOf(p.Main));
                for (int up = 0; dir != null && up < 3; up++, dir = Path.GetDirectoryName(dir))
                    if (Path.Combine(dir, name) is var f && File.Exists(f))
                        return File.ReadAllText(f);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
            var n = Quote(source[1..]);
            foreach (var how in new[] { $"local t=love and love.filesystem and love.filesystem.read({n}) return #(t or \"\"), t", $"local f=io and io.open and io.open({n},\"rb\") local t=f and f:read(\"*a\") if f then f:close() end return #(t or \"\"), t" })
                try
                {
                    var r = Runner.Run(how);
                    int cut = r.IndexOf('\t');
                    if (cut > 0 && int.Parse(r[..cut]) is > 0 and var size)
                    {
                        var t = r[(cut + 1)..];
                        for (int at = 100000; at < size; at += 100000)
                        { /* longer than one answer */
                            if (at == 100000)
                                t = Part(how, 1);
                            t += Part(how, at + 1);
                        }
                        return t;
                    }
                }
                catch (Exception e) when (e is FormatException or TimeoutException or NotSupportedException) { Log.Write("source: " + e.Message); }
            return null;
            string Part(string h, int from) => Runner.Run("local n,t=(function() " + h + $" end)() return t:sub({from},{from + 99999})");
        }
        public int LineOf(GameMethod m)
        {
            var f = fns[(int)m.Id - 1].F;
            return f.Script ? f.First + Shift(f.Source, f.First) : 0;
        }
        int Shift(string file, int line) => longer.TryGetValue(file, out var l) ? l.Where(x => x.Key < line).Sum(x => x.Value) : 0;
        public string Original(long id) => FileOf(ById(id)) is { } f ? originals.GetValueOrDefault(f) : null;

        /// <summary>Where a function that starts at a place ends: right after its own "end". -1 when it never does.</summary>
        static int End(string s, int i)
        {
            int deep = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '-' && i + 1 < s.Length && s[i + 1] == '-')
                {
                    i += 2;
                    int l = Long(s, i);
                    if (l > 0)
                    {
                        i = l;
                        continue;
                    } while (i < s.Length && s[i] != '\n')
                        i++;
                    continue;
                }
                if (c == '[' && Long(s, i) is > 0 and var e)
                {
                    i = e;
                    continue;
                }
                if (c is '"' or '\'')
                {
                    i++;
                    while (i < s.Length && s[i] != c && s[i] != '\n')
                        i += s[i] == '\\' ? 2 : 1;
                    i++;
                    continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int from = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_'))
                        i++;
                    if (s[from..i] is var w && w is "function" or "do" or "if" or "repeat")
                        deep++;
                    else if (w is "end" or "until" && --deep == 0)
                        return i;
                    continue;
                }
                i++;
            }
            return -1;
        }
        static int Long(string s, int i)
        {
            if (i >= s.Length || s[i] != '[')
                return 0;
            int k = i + 1;
            while (k < s.Length && s[k] == '=')
                k++;
            if (k >= s.Length || s[k] != '[')
                return 0;
            int e = s.IndexOf("]" + new string('=', k - i - 1) + "]", k, StringComparison.Ordinal);
            return e < 0 ? s.Length : e + k - i + 1;
        }
        static int LineStart(string s, int line)
        {
            int i = 0;
            for (int n = 1; n < line; n++)
            {
                i = s.IndexOf('\n', i);
                if (i < 0)
                    return -1;
                i++;
            }
            return i;
        }
        static int LineAt(string s, int i) => s.AsSpan(0, Math.Min(i, s.Length)).Count('\n') + 1;

        /// <summary>
        /// Compiles the functions whose text changed and puts them in the place of the ones that run, everywhere the game keeps them. They go on using the same local variables of the script.
        /// Everything outside functions already ran when the game started, so a change there is refused instead of silently doing nothing.
        /// </summary>
        public string Rewrite(long id, string text)
        {
            var file = FileOf(ById(id));
            var was = Source(id);
            if (was == null)
                return SourceWhy;
            text = text.Replace("\r", "");
            if (text == was)
                return null;
            Walk();
            var funcs = new Dictionary<int, LuaMemory.Function>();
            foreach (var v in byTable.Values.Concat(byFile.Values).SelectMany(d => d.Functions).Select(x => x.f))
                if (M.Read(v.To, v.Kind) is { Script: true } f && f.Source == file)
                    funcs.TryAdd(f.First, f);
            var order = funcs.Values.OrderBy(f => f.First).ThenByDescending(f => f.Last).ToList();
            var changed = new List<(LuaMemory.Function f, string old, string now, int grew)>();
            int a = 0, b = 0; // how far both texts were gone through
            string Outside(int at) => $"Line {LineAt(text, at)}: only what is inside a function can change while the game runs. The rest of a script runs once, when it is loaded.";
            foreach (var f in order)
            {
                int line = LineStart(was, f.First + Shift(file, f.First));
                if (line < a)
                    continue; /* inside one that was handled */
                int from = line, end = -1, stop = was.IndexOf('\n', line);
                if (stop < 0)
                    stop = was.Length;
                int lastLine = f.Last + Shift(file, f.First);
                while (from >= 0 && from < stop)
                {
                    from = was.IndexOf("function", from, stop - from, StringComparison.Ordinal);
                    if (from < 0)
                        break;
                    end = End(was, from);
                    if (end > 0 && LineAt(was, end) == lastLine)
                        break;
                    end = -1;
                    from += 8;
                }
                if (end < 0)
                    continue;
                int gap = from - a;
                if (b + gap > text.Length || string.CompareOrdinal(was, a, text, b, gap) != 0)
                {
                    int k = 0;
                    while (k < gap && b + k < text.Length && was[a + k] == text[b + k])
                        k++;
                    return Outside(b + k);
                }
                int start = b + gap;
                if (string.CompareOrdinal(text, start, "function", 0, 8) != 0)
                    return Outside(start);
                int stop2 = End(text, start);
                if (stop2 < 0)
                    return $"Line {LineAt(text, start)}: this function has no end.";
                var o = was[from..end];
                var n = text[start..stop2];
                if (o != n)
                    changed.Add((f, o, n, n.Count(c => c == '\n') - o.Count(c => c == '\n')));
                a = end;
                b = stop2;
            }
            if (was[a..] != text[b..])
            {
                int k = 0;
                while (a + k < was.Length && b + k < text.Length && was[a + k] == text[b + k])
                    k++;
                return Outside(b + k);
            }
            var made = new List<(LuaMemory.Function f, string code)>();
            foreach (var (f, o, n, _) in changed)
            {
                var m = Regex.Match(n, @"^function\s*([\w.]*)(:\w+)?\s*\(");
                if (!m.Success)
                    return $"Line {f.First + Shift(file, f.First)}: this function's first line can't be read.";
                var body = "function(" + (m.Groups[2].Success ? "self" + (Regex.IsMatch(n[m.Length..], @"^\s*\)") ? "" : ",") : "") + n[m.Length..];
                var own = f.Shared.Select(s => s.name).Where(x => x != null && x != "_ENV").ToHashSet();
                var names = own.Concat(byFile.GetValueOrDefault(Nice(file))?.Shared.Values.Select(s => s.name).Where(x => !own.Contains(x) && !Regex.IsMatch(o, $@"\b{Regex.Escape(x)}\b")) ?? Array.Empty<string>()).Where(x => Regex.IsMatch(n, $@"\b{Regex.Escape(x)}\b")).Distinct().Take(180).ToList();
                made.Add((f, (names.Count > 0 ? "local " + string.Join(",", names) + " " : "") + new string('\n', f.First - 1) + "return " + body));
            }
            // everything is compiled before anything is replaced
            try
            {
                foreach (var (f, code) in made)
                    if (Runner.Run($"local f,e=(loadstring or load)({Quote(code)},{Quote(file)}) return f and \"\" or e") is { Length: > 0 } e)
                        return Told(e, file, f.First);
                foreach (var (f, code) in made)
                    if (Swap(file, f.First, code) is { } why)
                        return why;
            }
            catch (Exception e) when (e is TimeoutException or FormatException or NotSupportedException) { return e.Message; }
            if (!longer.TryGetValue(file, out var l))
                longer[file] = l = new();
            foreach (var (f, _, _, grew) in changed)
                if (grew != 0)
                    l[f.First] = l.GetValueOrDefault(f.First) + grew;
            originals.TryAdd(file, was);
            if (originals[file] == text)
                originals.Remove(file);
            texts[file] = text;
            Walk();
            return null;
        }
        string Told(string e, string file, int first) => Regex.Match(e, @"^.*?:(\d+): (.*)$", RegexOptions.Singleline) is { Success: true } m ? $"Line {int.Parse(m.Groups[1].Value) + Shift(file, first)}: {m.Groups[2].Value}" : e;
        const string Exchange = """
            local it=... local d=debug if not (d and d.getupvalue and d.setupvalue and d.getinfo and d.getregistry and d.getmetatable) then return "The game took Lua's debug functions away, and changing a function needs them." end
            local code,name,first=CODE local seen,todo,tabs,funs,olds,have={},{},{},{},{},{} local function see(v) local t=type(v) if (t=="table" or t=="function" or t=="userdata") and not seen[v] then seen[v]=true todo[#todo+1]=v end end
            seen[seen],seen[todo],seen[tabs],seen[funs],seen[olds],seen[have]=true,true,true,true,true,true see(d.getregistry()) see(_G)
            while #todo>0 do local v=todo[#todo] todo[#todo]=nil see(d.getmetatable(v)) local t=type(v)
            if t=="table" then tabs[#tabs+1]=v for k,x in next,v do see(k) see(x) end
            elseif t=="function" then funs[#funs+1]=v local i=1 while true do local n,x=d.getupvalue(v,i) if not n then break end see(x) i=i+1 end
            local s=d.getinfo(v,"S") if s.source==name then if s.linedefined==first then olds[#olds+1]=v end for k=1,i-1 do local n=d.getupvalue(v,k) if n and not have[n] then have[n]={v,k} end end end end end
            if #olds==0 then return "The game doesn't use this function any more." end local swap,out={},{} for _,old in ipairs(olds) do local new=(loadstring or load)(code,name)() local own={} local i=1 while true do local n=d.getupvalue(old,i) if not n then break end own[n]={old,i} i=i+1 end
            if d.getfenv and d.setfenv then d.setfenv(new,d.getfenv(old)) end i=1 while true do local n=d.getupvalue(new,i) if not n then break end local h=own[n] or have[n] if h then if d.upvaluejoin then d.upvaluejoin(new,i,h[1],h[2]) else out[#out+1]=tostring(new).." "..i.." "..tostring(h[1]).." "..h[2] end end i=i+1 end swap[old]=new end
            if #out>0 then d.getregistry().PCEngine=swap return "join\n"..table.concat(out,"\n") end
            """;
        const string Replace = """
            for _,t in ipairs(tabs) do for k,x in next,t do local n=type(x)=="function" and swap[x] if n then rawset(t,k,n) end end end
            for _,f in ipairs(funs) do local i=1 while true do local n,x=d.getupvalue(f,i) if not n then break end if type(x)=="function" and swap[x] then d.setupvalue(f,i,swap[x]) end i=i+1 end end return ""
            """;
        string Swap(string file, int first, string code)
        {
            var find = Exchange.Replace("CODE", $"{Quote(code)},{Quote(file)},{first}");
            var r = Runner.Run(find + "\n" + Replace);
            if (r == "")
                return null;
            if (!r.StartsWith("join\n"))
                return r;
            // plain 5.1 has no way to share a variable between functions afterwards, so the new functions are pointed at the old ones' variables from here, before anything uses them
            foreach (var l in r.Split('\n').Skip(1))
            {
                var w = Regex.Match(l, @"function: (?:0x)?(\w+) (\d+) function: (?:0x)?(\w+) (\d+)");
                long To(int g, int n) => Convert.ToInt64(w.Groups[g].Value, 16) + M.Shape.Upvalues + (int.Parse(w.Groups[n].Value) - 1) * p.PtrSize;
                p.WritePtr(To(1, 2), p.ReadPtr(To(3, 4)));
            }
            r = Runner.Run("local swap=debug.getregistry().PCEngine debug.getregistry().PCEngine=nil " + Regex.Replace(find, @"if #olds==0.*$", "", RegexOptions.Singleline) + "\n" + Replace);
            return r == "" ? null : r;
        }
    }
}
