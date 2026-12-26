using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>A piece of a lesson: a paragraph, a numbered step, a picture, lines of code, or a remark.</summary>
    record Passage(Passage.Is Kind, string Text, string Tongue = null, string Alt = null)
    {
        public enum Is
        {
            Text,
            Step,
            Point,
            Picture,
            Code,
            Note,
            Table
        }
    }
    /// <summary>Something to think about. With choices, or with an answer to type.</summary>
    record Question(string Text, IReadOnlyList<(string text, bool right, string because)> Choices, IReadOnlyList<string> Typed, string Because)
    {
        public bool Right(string said) => Typed.Any(t => Plain(t) == Plain(said) || Number(t) is { } a && Number(said) == a);
        static string Plain(string s) => Regex.Replace(s.Trim().ToLowerInvariant(), @"\s+|[""'().;]$", " ").Trim();
        /// <summary>12, 0xC and Ch are the same answer.</summary>
        static double? Number(string s)
        {
            s = s.Trim().Replace(" ", "").ToLowerInvariant();
            if (s.StartsWith("0x") && long.TryParse(s[2..], System.Globalization.NumberStyles.HexNumber, null, out var h) || s.EndsWith('h') && long.TryParse(s[..^1], System.Globalization.NumberStyles.HexNumber, null, out h))
                return h;
            return double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
        }
    }
    /// <summary>One lesson, as it is written in course/PART/NUMBER-id.md. The id stays when a lesson moves: progress is kept by it.</summary>
    sealed class Lesson
    {
        public string Id, Title, Goal, Game = "any", Room; public int Part, Minutes = 5, Place; public string[] Needs = { };
        public readonly Dictionary<string, List<Passage>> Sections = new(); public readonly List<Question> Questions = new();
        public IReadOnlyList<Passage> this[string section] => Sections.TryGetValue(section, out var b) ? b : Array.Empty<Passage>();
        /// <summary>The sections a lesson can have, in the order they are read.</summary>
        public static readonly string[] Known = { "Why", "Do", "Hints", "What happened", "Question", "On your own", "More" };

        /// <summary>Every link in it, as it is written.</summary>
        public IEnumerable<string> Links => Sections.Values.SelectMany(x => x).Where(b => b.Kind != Passage.Is.Code && b.Kind != Passage.Is.Picture).SelectMany(b => Course.Links(b.Text));

        public static Lesson Read(string id, int part, int place, string text)
        {
            var l = new Lesson { Id = id, Part = part, Place = place };
            var lines = text.Replace("\r\n", "\n").Split('\n');
            string section = null;
            var ask = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                var x = lines[i];
                if (x.StartsWith("# ") && l.Title == null)
                    l.Title = x[2..].Trim();
                else if (x.StartsWith("## "))
                    l.Sections[section = x[3..].Trim()] = new();
                else if (section == null)
                {
                    if (Regex.Match(x, @"^- \*\*(\w+):\*\* (.+)$") is { Success: true } m)
                        l.Head(m.Groups[1].Value, m.Groups[2].Value.Trim());
                    else if (x.Trim() != "")
                        throw new FormatException($"{id}: \"{x}\" stands before the first part");
                }
                else if (section == "Question")
                    ask.Add(x);
                else if (x.StartsWith("```") && x.Length > 3)
                {
                    int end = Array.IndexOf(lines, "```", i + 1);
                    if (end < 0)
                        throw new FormatException($"{id}: ``` without an end");
                    var tongue = x[3..].Trim();
                    var body = string.Join("\n", lines[(i + 1)..end]);
                    l.Sections[section].Add(Picture.Draws(tongue) ? new(Passage.Is.Picture, body, tongue) : new(Passage.Is.Code, body, tongue));
                    i = end;
                }
                else if (x.Trim() == "")
                    l.Sections[section].Add(null);
                else if (x.StartsWith('|'))
                {
                    int end = i;
                    while (end + 1 < lines.Length && lines[end + 1].StartsWith('|'))
                        end++;
                    l.Sections[section].Add(new(Passage.Is.Table, string.Join("\n", lines[i..(end + 1)].Where(t => t.Trim('|', '-', ' ', ':') != "" || t.Contains("  ")))));
                    i = end;
                }
                else
                {
                    var to = l.Sections[section];
                    var (kind, rest) = Regex.Match(x, @"^\d+\. (.+)$") is { Success: true } n ? (Passage.Is.Step, n.Groups[1].Value) : x.StartsWith("- ") ? (Passage.Is.Point, x[2..]) : x.StartsWith("> ") ? (Passage.Is.Note, x[2..]) : (Passage.Is.Text, x);
                    // a line that goes on belongs to the one before it
                    if (kind == Passage.Is.Text && to.LastOrDefault() is { Kind: not Passage.Is.Picture and not Passage.Is.Code } last || kind == Passage.Is.Note && to.LastOrDefault() is { Kind: Passage.Is.Note } && (last = to[^1]) != null)
                        to[^1] = last with
                        {
                            Text = last.Text + " " + rest.Trim()
                        };
                    else
                        to.Add(new(kind, rest.Trim()));
                }
            }
            foreach (var s in l.Sections.Values)
                s.RemoveAll(b => b == null);
            l.Ask(ask);
            return l;
        }
        void Head(string key, string value)
        {
            switch (key)
            {
                case "Goal":
                    Goal = value;
                    break;
                case "Needs":
                    Needs = value.Split(',').Select(x => x.Trim()).ToArray();
                    break;
                case "Game":
                    Game = value;
                    break;
                case "Room":
                    Room = value;
                    break;
                case "Minutes":
                    Minutes = int.Parse(value);
                    break;
                default:
                    throw new FormatException($"{Id}: there is no word {key}");
            }
        }
        /// <summary>A question is some text and then "- [ ] answer: because", or "= answer | the same said otherwise" and a line that says why.</summary>
        void Ask(List<string> lines)
        {
            string text = "", because = "";
            var choices = new List<(string, bool, string)>();
            var typed = new List<string>();
            void Done()
            {
                if (choices.Count > 0 || typed.Count > 0)
                    Questions.Add(new(text.Trim(), choices.ToArray(), typed.ToArray(), because.Trim()));
                (text, because) = ("", "");
                choices.Clear();
                typed.Clear();
            }
            foreach (var x in lines)
                if (Regex.Match(x, @"^- \[([ x])\] (.+?)(?: \u2192 (.+))?$") is { Success: true } m)
                    choices.Add((m.Groups[2].Value.Trim(), m.Groups[1].Value == "x", m.Groups[3].Value.Trim()));
                else if (x.StartsWith("= "))
                    typed.AddRange(x[2..].Split('|').Select(y => y.Trim()));
                else if (x.Trim() == "")
                {
                    if (choices.Count > 0 || typed.Count > 0 && because != "")
                        Done();
                }
                else if (typed.Count > 0)
                    because += " " + x.Trim();
                else
                    text += " " + x.Trim();
            Done();
        }
    }
    /// <summary>All lessons, which come inside PCEngine as the files of the folder "course".</summary>
    static class Course
    {
        public sealed record Chapter(int Number, string Name, string Then, IReadOnlyList<Lesson> Lessons);
        static IReadOnlyList<Chapter> parts;
        public static IReadOnlyList<Chapter> Parts => parts ??= Load();
        public static IEnumerable<Lesson> All => Parts.SelectMany(p => p.Lessons);
        public static Lesson Find(string id) => All.FirstOrDefault(l => l.Id == id);

        static string Text(string name)
        {
            using var r = new StreamReader(typeof(Course).Assembly.GetManifestResourceStream(name));
            return r.ReadToEnd();
        }
        static IReadOnlyList<Chapter> Load()
        {
            var names = typeof(Course).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("course/") && n.EndsWith(".md")).ToList();
            var o = new List<Chapter>();
            foreach (var line in Text("course/parts.txt").Split('\n').Select(x => x.Trim()).Where(x => x != ""))
            {
                var f = line.Split('|').Select(x => x.Trim()).ToArray();
                int part = int.Parse(f[0]);
                var mine = names.Select(n => (n, m: Regex.Match(n, @"^course/(\d+)[^/\\]*[/\\](\d+)-([a-z0-9-]+)\.md$"))).Where(x => x.m.Success && int.Parse(x.m.Groups[1].Value) == part)
                    .OrderBy(x => int.Parse(x.m.Groups[2].Value)).Select(x => Lesson.Read(x.m.Groups[3].Value, part, int.Parse(x.m.Groups[2].Value), Text(x.n))).ToList();
                o.Add(new(part, f[1], f[2], mine));
            }
            return o;
        }

        /// <summary>[words](where): pce:search leads to a panel, lesson:id to a lesson, https: to a page.</summary>
        public static readonly Regex Link = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);
        public static IEnumerable<string> Links(string text) => Link.Matches(text).Select(m => m.Groups[2].Value);

        /// <summary>What is wrong with the lessons: links to nothing, missing parts, questions without a right answer.</summary>
        public static IEnumerable<string> Slips(Func<string, bool> panel)
        {
            foreach (var twice in All.GroupBy(l => l.Id).Where(g => g.Count() > 1))
                yield return $"two lessons are called {twice.Key}";
            foreach (var l in All)
            {
                if (l.Title == null || l.Goal == null)
                    yield return $"{l.Id}: no title or no goal";
                foreach (var s in l.Sections.Keys.Where(s => !Lesson.Known.Contains(s)))
                    yield return $"{l.Id}: there is no part called \"{s}\"";
                foreach (var s in new[] { "Why", "Do", "What happened" }.Where(s => l[s].Count == 0))
                    yield return $"{l.Id}: \"{s}\" is missing";
                if (l["Hints"].Count(b => b.Kind == Passage.Is.Step) != 3)
                    yield return $"{l.Id}: three hints, please";
                if (l.Questions.Count == 0)
                    yield return $"{l.Id}: no question";
                foreach (var q in l.Questions.Where(q => q.Typed.Count == 0 && q.Choices.Count(c => c.right) != 1 || q.Choices.Any(c => c.because == "") || q.Text == ""))
                    yield return $"{l.Id}: a question without exactly one right answer, or without a reason for each: {q.Text}";
                foreach (var n in l.Needs.Where(n => Find(n) == null))
                    yield return $"{l.Id}: needs {n}, which doesn't exist";
                foreach (var to in l.Links)
                    if (to.StartsWith("lesson:") ? Find(to[7..]) == null : to.StartsWith("pce:") ? !panel(to[4..].Split(':')[0]) : !to.StartsWith("https://"))
                        yield return $"{l.Id}: {to} leads nowhere";
                foreach (var b in l.Sections.Values.SelectMany(x => x).Where(b => b.Kind == Passage.Is.Picture))
                    if (Picture.Slip(b.Tongue, b.Text) is { } slip)
                        yield return $"{l.Id}: {slip}";
            }
        }
    }
    /// <summary>How far somebody is: kept in learn.txt, a line for each lesson. Before there were ids, a line was the title of a finished mission.</summary>
    sealed class Progress
    {
        public sealed class Of
        {
            public bool Done, Answered, Marked, Skipped; public string Note = "";
            internal bool Empty => !Done && !Answered && !Marked && !Skipped && Note == "";
        }
        readonly string file; readonly Dictionary<string, Of> all = new(); readonly List<string> strange = new(); public string Last;
        public Progress(string file)
        {
            this.file = file;
            foreach (var x in File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>())
            {
                var f = x.Split('\t');
                if (x.StartsWith("@last\t"))
                    Last = f[1];
                else if (f.Length == 3)
                    all[f[0]] = new()
                    {
                        Done = f[1].Contains('d'),
                        Answered = f[1].Contains('a'),
                        Marked = f[1].Contains('m'),
                        Skipped = f[1].Contains('s'),
                        Note = Regex.Replace(f[2], @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var c => c })
                    };
                else if (Course.All.FirstOrDefault(l => l.Title == x) is { } old)
                    this[old].Done = true;
                else if (x != "")
                    strange.Add(x);
            }
        }
        public Of this[Lesson l] => all.TryGetValue(l.Id, out var o) ? o : all[l.Id] = new();
        /// <summary>Finished: its task was seen done, and its questions answered. Or somebody knew it already.</summary>
        public bool Is(Lesson l) => this[l] is var o && (o.Skipped || o.Done && (o.Answered || l.Questions.Count == 0));
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var lines = all.Where(x => !x.Value.Empty).Select(x => $"{x.Key}\t{(x.Value.Done ? "d" : "")}{(x.Value.Answered ? "a" : "")}{(x.Value.Marked ? "m" : "")}{(x.Value.Skipped ? "s" : "")}\t{x.Value.Note.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t")}");
                File.WriteAllLines(file + ".new", strange.Concat(lines).Append("@last\t" + Last));
                File.Move(file + ".new", file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("progress not saved: " + e.Message); }
        }
    }
}
