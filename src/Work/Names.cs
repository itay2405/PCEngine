using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>What the whole workspace shares: one cursor with a history, names and comments, and the analysis of each module.</summary>
    public partial class Session
    {
        // ---- the cursor ----

        /// <summary>The address everything looks at. Every linked view that can show it follows.</summary>
        public long Cursor
        {
            get; private set;
        }
        /// <summary>The cursor moved: where, who moved it, and whether to bring it into view even if the view would rather stay.</summary>
        public event Action<long, object, bool> Moved;
        readonly List<long> trail = new(); int step = -1;
        /// <summary>The user clicked an address in a view.</summary>
        public void Point(long at, object by)
        {
            if (at == Cursor || Game == null)
                return;
            Cursor = at;
            if (step >= 0)
                trail[step] = at;
            Moved?.Invoke(at, by, false);
        }
        /// <summary>A jump to somewhere else; Back returns.</summary>
        public void Go(long at, object by = null)
        {
            if (Game == null)
                return;
            if (step < 0 || trail[step] != at)
            {
                if (step + 1 < trail.Count)
                    trail.RemoveRange(step + 1, trail.Count - step - 1);
                trail.Add(at);
                if (trail.Count > 500)
                    trail.RemoveAt(0);
                step = trail.Count - 1;
            }
            Cursor = at;
            Moved?.Invoke(at, by, true);
        }
        public bool CanBack => step > 0; public bool CanForward => step + 1 < trail.Count;
        public void Back()
        {
            if (CanBack)
            {
                Cursor = trail[--step];
                Moved?.Invoke(Cursor, null, true);
            }
        }
        public void Forward()
        {
            if (CanForward)
            {
                Cursor = trail[++step];
                Moved?.Invoke(Cursor, null, true);
            }
        }

        // ---- analysis, a module at a time, in the background ----

        readonly Dictionary<long, Analysis> studies = new(); readonly HashSet<long> studying = new(); CancellationTokenSource quit = new();
        /// <summary>A module has been analysed (or turned out not to be readable: null).</summary>
        public event Action<Analysis> Studied; public event Action NamesChanged;
        public string Studying
        {
            get; private set;
        }
        public Module ModuleAt(long at) => Game?.Modules().FirstOrDefault(m => at >= m.Base && at < m.Base + m.Size);
        public IEnumerable<Analysis> Studies => studies.Values.Where(a => a != null);
        /// <summary>What is known about the module around an address. Starts reading it when nothing is known yet; null until that is done.</summary>
        public Analysis Study(long at)
        {
            var m = ModuleAt(at);
            if (m == null)
                return null;
            if (studies.TryGetValue(m.Base, out var a))
                return a;
            if (!studying.Add(m.Base))
                return null;
            var p = Game;
            var stop = quit.Token;
            Studying = m.Name;
            Task.Run(() => Analysis.Run(p, m, null, stop), stop).ContinueWith(t => ui.BeginInvoke(() =>
            {
                if (Game != p)
                    return;
                studying.Remove(m.Base);
                if (studying.Count == 0)
                    Studying = null;
                if (t.IsFaulted)
                    Log.Write(m.Name + " not analysed: " + t.Exception.InnerException?.Message);
                studies[m.Base] = t.IsCompletedSuccessfully ? t.Result : null;
                AnchorSoon();
                Studied?.Invoke(studies[m.Base]);
                Settle();
            }));
            return null;
        }
        /// <summary>Reads a module again, for games that unpack or change their code after starting.</summary>
        public void StudyAgain(long at)
        {
            var m = ModuleAt(at);
            if (m != null)
            {
                studies.Remove(m.Base);
                Study(at);
            }
        }
        public List<(long from, RefKind kind)> RefsTo(long at) => Studies.SelectMany(a => a.RefsTo(at)).ToList();

        // ---- names and comments ----

        public class Note
        {
            public string Module
            {
                get; set;
            }
            public long Offset
            {
                get; set;
            }
            public string Name
            {
                get; set;
            }
            public string Comment
            {
                get; set;
            }
            public string Type
            {
                get; set;
            }
            public bool Mark
            {
                get; set;
            }
            public Anchor Anchor
            {
                get; set;
            }
            public Dictionary<string, string> Vars
            {
                get; set;
            }
            public Dictionary<string, string> Types
            {
                get; set;
            }
        }
        readonly Dictionary<long, Note> notes = new(); public Symbols Symbols
        {
            get; private set;
        }
        public IEnumerable<(long at, Note note)> Notes => notes.Select(n => (n.Key, n.Value));
        string NotesFile => Path.Combine(Folder, Game.Name + ".notes.json");

        void StartNames()
        {
            quit = new();
            Symbols = new Symbols(Game) { More = Generated };
            trail.Clear();
            step = -1;
            Cursor = 0;
            notes.Clear();
            studies.Clear();
            studying.Clear();
            try
            {
                if (File.Exists(NotesFile))
                    foreach (var n in JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(NotesFile)))
                        if (n?.Module == null)
                            continue;
                        else if (Game.Mod(n.Module) is not { } m)
                            homeless.Add(n);
                        else if (Moved_(m, n.Anchor))
                            late.Add(n);
                        else if (n.Offset >= 0 && n.Offset < m.Size)
                        {
                            notes[m.Base + n.Offset] = n;
                            if (n.Name != null)
                                Symbols.Set(n.Name, m.Base + n.Offset);
                        }
                        else
                            homeless.Add(n);
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("names unreadable: " + e.Message); try { File.Copy(NotesFile, NotesFile + ".bad", true); } catch (IOException) { } Say("Your names for this game couldn't be read. The file was kept as .bad."); }
            LoadPage();
            if (Game.Main is { } main)
            {
                Study(main.Base);
                foreach (var big in new[] { "GameAssembly.dll", "client.dll", "UnityPlayer.dll" })
                    if (Game.Mod(big) is { } b)
                        Study(b.Base);
            }
        }
        readonly List<Note> homeless = new(); // for modules that aren't loaded now: kept in the file
        void EndNames()
        {
            page = "";
            pageNew = false;
            PageRead?.Invoke();
            quit.Cancel();
            studies.Clear();
            studying.Clear();
            notes.Clear();
            homeless.Clear();
            Studying = null;
            Symbols = null;
            Cursor = 0;
            trail.Clear();
            step = -1;
        }
        void SaveNotes()
        {
            try
            {
                Disk.Save(NotesFile, JsonSerializer.Serialize(notes.Values.Where(n => n.Module != null).Concat(homeless).Concat(late), new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("names not saved: " + e.Message); Say("Your name couldn't be saved: " + e.Message); }
        }
        Note NoteAt(long at)
        {
            if (notes.TryGetValue(at, out var n))
                return n;
            var m = ModuleAt(at);
            return notes[at] = new Note { Module = m?.Name, Offset = m == null ? at : at - m.Base };
        }
        public static bool GoodName(string s) => Regex.IsMatch(s, @"^[A-Za-z_][\w:.@?$~<>]*$") && !Regex.IsMatch(s, "^[0-9A-Fa-f]+$") && !Assembler.IsRegister(s);
        /// <summary>Null when the name was taken over, otherwise why not.</summary>
        public string SetName(long at, string name)
        {
            name = name.Trim();
            if (name != "" && !GoodName(name))
                return "A name starts with a letter, has no spaces, and isn't a number or a register.";
            if (name != "" && Symbols.Own.TryGetValue(name, out var other) && other != at)
                return $"{name} is already at {Short(other)}.";
            var n = NoteAt(at);
            if (n.Name != null)
                Symbols.Remove(n.Name);
            n.Name = name == "" ? null : name;
            if (n.Name != null)
                Symbols.Set(n.Name, at);
            Tidy(at);
            return null;
        }
        public void SetComment(long at, string text)
        {
            NoteAt(at).Comment = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            Tidy(at);
        }
        void Tidy(long at)
        {
            if (notes[at] is { Name: null, Comment: null, Type: null, Vars: null, Types: null, Mark: false })
                notes.Remove(at);
            SaveNotes();
            AnchorSoon();
            NamesChanged?.Invoke();
        }
        public bool NamedByYou(long at) => notes.TryGetValue(at, out var n) && n.Name != null;
        public string Comment(long at) => notes.TryGetValue(at, out var n) ? n.Comment : null;

        /// <summary>The name of an address: the user's, a script's, or the program's own. Null when it has none.</summary>
        public string Named(long at)
        {
            if (notes.TryGetValue(at, out var n) && n.Name != null)
                return n.Name;
            if (Symbols?.At(at) is { } s)
                return s;
            if (calls.TryGetValue(at, out var call))
                return call;
            foreach (var a in studies.Values)
                if (a?.Name(at) is { } x)
                    return x;
            return FunctionMade(at) is { } f && f.start == at ? f.name : null;
        }

        /// <summary>Code that isn't the game's own: Windows, or a library the compiler put in. Shown dimmed.</summary>
        public bool Common(long at)
        {
            if (notes.TryGetValue(at, out var n) && n.Name != null)
                return false;
            foreach (var a in studies.Values)
                if (a != null && a.Holds(at))
                    return a.IsLibrary(at) || a.Imports.ContainsKey((int)(at - a.Base));
            return false;
        }

        /// <summary>What to call an address in code: its name, or one made from its place, the way IDA does (sub_ a function, loc_ a line, data_ a value).</summary>
        public string Label(long at, long seenFrom = 0)
        {
            if (Named(at) is { } n)
                return n;
            var m = ModuleAt(at);
            if (m == null)
                return null;
            studies.TryGetValue(m.Base, out var a);
            string pre = m.Base == Game.Main.Base ? "" : m.Name + "!", off = (at - m.Base).ToString("X");
            if (a == null)
                return pre == "" ? $"{m.Name}+{off}" : $"{m.Name}+{off}";
            var f = a.Function(at);
            if (f.start == at && a.Owner(at) == 0)
                return pre + "sub_" + off;
            if (f.start != 0 || a.IsCode((int)(at - m.Base)))
                return pre + "loc_" + off;
            return pre + "data_" + off;
        }
        /// <summary>A name the game's own files give away: one they export or import, with or without its file in front.</summary>
        long? Listed(string s)
        {
            int cut = s.IndexOf('!');
            var file = cut > 0 ? s[..cut] : null;
            if (cut > 0)
            {
                foreach (var a in Studies)
                    foreach (var (at, n) in a.Imports)
                        if (n.Equals(s, StringComparison.OrdinalIgnoreCase))
                            return a.Base + at;
                s = s[(cut + 1)..];
            }
            foreach (var how in new[] { StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase })
                foreach (var a in Studies)
                    if (file == null || a.Module.Name.Equals(file, StringComparison.OrdinalIgnoreCase))
                        foreach (var l in new[] { a.Exports, a.Imports, a.Debug, a.Library, a.Types })
                            foreach (var (at, n) in l)
                                if (n.Equals(s, how) || file == null && n.EndsWith(s, how) && n.Length > s.Length && n[^(s.Length + 1)] == '!')
                                    return a.Base + at;
            return null;
        }
        /// <summary>The names Label makes up, read back.</summary>
        long? Generated(string s)
        {
            if (CallNamed(s) is { } call)
                return call;
            var g = Regex.Match(s, @"^(?:(.+)!)?(?:sub|loc|data)_([0-9A-Fa-f]{1,8})$");
            if (!g.Success)
                return Listed(s);
            var m = g.Groups[1].Success ? Game.Mod(g.Groups[1].Value) : Game.Main;
            return m == null ? null : m.Base + Convert.ToInt64(g.Groups[2].Value, 16);
        }
        /// <summary>An address the short way: its name, game.exe+1234, or the bare number.</summary>
        public string Short(long at) => Named(at) ?? Shapes?.Place(at) ?? at.ToString("X");
        /// <summary>The function an address is in, by name, with how far into it.</summary>
        public string InFunction(long at)
        {
            if (FunctionMade(at) is { } q)
                return q.name + (at == q.start ? "" : "+" + (at - q.start).ToString("X"));
            var a = Study(at);
            var f = a?.Function(at) ?? default;
            if (f.start != 0 && a.Owner(at) is var o && o != 0)
                return Label(o) + ", far part" + (at == f.start ? "" : "+" + (at - f.start).ToString("X"));
            return f.start == 0 ? null : Label(f.start) + (at == f.start ? "" : "+" + (at - f.start).ToString("X"));
        }

        /// <summary>What the user typed as a place: a name, a sum, a module offset, a pointer path.</summary>
        public long Find(string text, out string why)
        {
            why = null;
            if (Game == null)
            {
                why = "Choose a game first.";
                return 0;
            }
            text = text.Trim();
            if (Shapes?.Engine is RedView red)
                try
                {
                    if (red.EntryAt(text) is var entry and not 0)
                        return entry;
                }
                catch (BadAddress) { }
            if (text.Contains('>'))
            {
                var a = Address.Parse(text);
                if (a == null)
                {
                    why = "A path looks like game.exe+1A20 > 10 > 58.";
                    return 0;
                }
                var at = a.Resolve(Game);
                if (at == 0)
                    why = "One of the pointers on the way is empty right now.";
                return at;
            }
            try
            {
                if (text.StartsWith('[') && text.EndsWith(']'))
                    return Game.ReadPtr(Find(text[1..^1], out why));
                return Assembler.Value(text, Symbols);
            }
            catch (AsmError e) { why = e.Message; return 0; }
            catch (BadAddress e) { why = e.Message; return 0; }
        }
    }
}
