using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>Names, comments and kept values that move with the game when it is updated, and writes that can be taken back.</summary>
    public partial class Session
    {
        readonly Dictionary<long, string> builds = new(); string BuildOf(Module m)
        {
            if (!builds.TryGetValue(m.Base, out var b))
                builds[m.Base] = b = Anchor.BuildOf(Game, m);
            return b;
        }
        bool Moved_(Module m, Anchor a) => a?.Build != null && BuildOf(m) is { } b && b != a.Build;
        readonly List<Note> late = new(); bool anchoring;
        /// <summary>Looks for everything whose file changed since it was saved. Until it is found nothing is shown at the old place.</summary>
        void FindMoved()
        {
            var p = Game;
            var names = late.ToList();
            late.Clear();
            var values = Kept.Where(k => k.Address.Module != null && Game.Mod(k.Address.Module) is { } m && Moved_(m, k.Anchor)).ToList();
            foreach (var k in values)
                k.Stale = true;
            if (names.Count + values.Count == 0)
                return;
            Task.Run(() => (names.Select(n => (n, at: n.Anchor.Find(p, p.Mod(n.Module)))).ToList(), values.Select(k => (k, at: k.Anchor.Find(p, p.Mod(k.Address.Module)))).ToList())).ContinueWith(t => ui.BeginInvoke(() =>
            {
                if (Game != p)
                    return;
                if (t.IsFaulted)
                {
                    Log.Write("after the update: " + t.Exception.InnerException);
                    homeless.AddRange(names);
                    return;
                }
                int found = 0;
                var (l, v) = t.Result;
                loading = true;
                foreach (var (n, at) in l)
                {
                    var m = p.Mod(n.Module);
                    if (at == 0 || notes.ContainsKey(at))
                    {
                        homeless.Add(n);
                        continue;
                    }
                    n.Offset = at - m.Base;
                    n.Anchor = null;
                    notes[at] = n;
                    if (n.Name != null)
                        Symbols.Set(n.Name, at);
                    found++;
                }
                foreach (var (k, at) in v)
                    if (at != 0)
                    {
                        var a = k.Address;
                        k.Anchor = null;
                        k.Stale = false;
                        k.MoveTo(new Address { Module = a.Module, Offset = at - p.Mod(a.Module).Base, Steps = a.Steps });
                        found++;
                    }
                loading = false;
                SaveNotes();
                Save();
                NamesChanged?.Invoke();
                AnchorSoon();
                int all = l.Count + v.Count;
                Say($"{Title} was updated. " + (found == all ? $"All {all} of your names and values were found at their new places." : $"{found} of {all} names and values were found at their new places. The others are kept, but need to be found again."));
            }));
        }
        /// <summary>Names and values of an older version that couldn't be found again by themselves are, once both versions have been compared. How many.</summary>
        public int Rehome(Twins t, Module m)
        {
            var build = Anchor.BuildOf(t.Then.Image);
            int found = 0;
            loading = true;
            foreach (var n in homeless.Where(n => n.Module == m.Name && n.Anchor?.Build == build).ToList())
                if (t.Place(t.Then.Base + n.Offset) is var at and not 0 && !notes.ContainsKey(at))
                {
                    homeless.Remove(n);
                    n.Offset = at - m.Base;
                    n.Anchor = null;
                    notes[at] = n;
                    if (n.Name != null)
                        Symbols.Set(n.Name, at);
                    found++;
                }
            foreach (var k in Kept.Where(k => k.Stale && k.Address.Module == m.Name && k.Anchor?.Build == build).ToList())
                if (t.Place(t.Then.Base + k.Address.Offset) is var at and not 0)
                {
                    k.Anchor = null;
                    k.Stale = false;
                    k.MoveTo(new Address { Module = m.Name, Offset = at - m.Base, Steps = k.Address.Steps });
                    found++;
                }
            loading = false;
            if (found > 0)
            {
                SaveNotes();
                Save();
                NamesChanged?.Invoke();
                AnchorSoon();
            }
            return found;
        }
        /// <summary>What the older version calls functions and variables that have no name here: it came with its names, or was built with them.</summary>
        public List<(long at, string name)> OldNames(Twins t) => t.All.Where(p => p.Sure && p.Now >= 0 && p.Then >= 0).Select(p => (at: t.Now.Base + p.Now, name: t.Then.Name(t.Then.Base + p.Then))).Where(x => x.name != null && !t.Now.IsLibrary(x.at) && Named(x.at) == null && GoodName(x.name) && !Symbols.Own.ContainsKey(x.name)).GroupBy(x => x.name).Where(g => g.Count() == 1).Select(g => g.First()).ToList();
        /// <summary>Gives many places their names at once, as if the user had.</summary>
        public void TakeNames(IEnumerable<(long at, string name)> l)
        {
            foreach (var (at, name) in l)
            {
                NoteAt(at).Name = name;
                Symbols.Set(name, at);
            }
            SaveNotes();
            AnchorSoon();
            NamesChanged?.Invoke();
        }
        /// <summary>Works out in the background what will find each name and value again.</summary>
        void AnchorSoon()
        {
            if (anchoring || Game == null)
                return;
            var p = Game;
            var know = Studies.ToDictionary(a => a.Base);
            var names = notes.Where(n => n.Value.Module != null && n.Value.Anchor == null && ModuleAt(n.Key) is { } m && know.ContainsKey(m.Base)).Select(n => (n.Key, n.Value)).ToList();
            var values = Kept.Where(k => k.Address.Module != null && k.Anchor == null && !k.Stale && p.Mod(k.Address.Module) is { } m && know.ContainsKey(m.Base)).ToList();
            if (names.Count + values.Count == 0)
                return;
            anchoring = true;
            Anchor Of(long at, Module m) => Anchor.Of(p, m, know[m.Base], at);
            Task.Run(() => (names.Select(n => Of(n.Key, p.Mod(n.Value.Module))).ToList(), values.Select(k => { var m = p.Mod(k.Address.Module); return Of(m.Base + k.Address.Offset, m); }).ToList())).ContinueWith(t => ui.BeginInvoke(() =>
            {
                anchoring = false;
                if (Game != p)
                    return;
                if (t.IsFaulted)
                {
                    Log.Write("anchors: " + t.Exception.InnerException?.Message);
                    return;
                }
                for (int i = 0; i < names.Count; i++)
                    names[i].Value.Anchor = t.Result.Item1[i];
                for (int i = 0; i < values.Count; i++)
                    values[i].Anchor = t.Result.Item2[i];
                SaveNotes();
                Save();
            }));
        }

        // ---- taking back what was written ----

        sealed record Wrote(long At, byte[] Was, byte[] Now, Wrote Too = null)
        {
            public Change Code; // changed code, which has its own way back
        }
        readonly Stack<Wrote> undo = new(), redo = new(); public bool CanUndo => undo.Count > 0; public bool CanRedo => redo.Count > 0;
        /// <summary>Writes something the user chose, so that it can be taken back.</summary>
        public void Put(long at, byte[] b)
        {
            Game.TryRead(at, b.Length, out var was);
            Game.Write(at, b);
            if (was == null || was.AsSpan().SequenceEqual(b))
                return;
            undo.Push(new(at, was, (byte[])b.Clone()));
            redo.Clear();
        }
        /// <summary>The same for a text the engine keeps in pieces: they go in together, and come back together. Null when it was done, otherwise why not.</summary>
        public string Spell(long at, Field f, string text)
        {
            try
            {
                if (Shapes?.Spell(at, f, text) is not { } l)
                    return "This can only be read.";
                Wrote all = null;
                foreach (var (to, b) in l)
                    all = new(to, Game.Read(to, b.Length), b, all);
                foreach (var (to, b) in l)
                    Game.Write(to, b);
                undo.Push(all);
                redo.Clear();
                return null;
            }
            catch (Exception e) when (e is ArgumentException or BadAddress) { return e.Message; }
        }
        public string Undo(bool again = false)
        {
            var from = again ? redo : undo;
            // code that was put back by hand meanwhile, or changed again
            while (from.TryPeek(out var old) && old.Code is { } gone && (again ? Changes.Any(c => c.At < gone.At + gone.Length && gone.At < c.At + c.Length) : !Changes.Contains(gone)))
                from.Pop();
            if (Game == null || from.Count == 0)
                return again ? "There is nothing to do again." : "There is nothing to take back.";
            var w = from.Pop();
            if (w.Code is { } code)
            {
                if (!again)
                    PutBack(code);
                else
                    try
                    {
                        code.Patch.Apply();
                        Changes.Add(code);
                    }
                    catch (BadAddress e) { return e.Message; }
                (again ? undo : redo).Push(w);
                return again ? $"Changed again: {code.Name}." : $"The code is as it was before the change: {code.Name}.";
            }
            var b = again ? w.Now : w.Was;
            try
            {
                for (var x = w; x != null; x = x.Too)
                    Game.Write(x.At, again ? x.Now : x.Was);
            }
            catch (BadAddress e) { return e.Message; }
            (again ? undo : redo).Push(w);
            foreach (var k in Kept)
                if (k.At == w.At && k.Length == b.Length)
                    k.Wrote(b);
            var kept = Kept.FirstOrDefault(k => k.At == w.At);
            kept?.Tick(Game);
            if (w.Too != null)
                return $"The text is as it was {(again ? "after" : "before")} the change.";
            return kept != null ? $"{kept.Name} is {kept.Value} again." : $"{Short(w.At)} is as it was {(again ? "after" : "before")} the change.";
        }
        void ForgetWrites()
        {
            undo.Clear();
            redo.Clear();
            builds.Clear();
            late.Clear();
            anchoring = false;
        }
    }
}
