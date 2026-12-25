using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>Names, comments and kept values that move with the game when it is updated, and writes that can be taken back.</summary>
    public partial class Session
    {
        readonly Dictionary<long, string> builds = new(); string BuildOf(Module m) { if (!builds.TryGetValue(m.Base, out var b)) builds[m.Base] = b = Anchor.BuildOf(Game, m); return b; } bool Moved_(Module m, Anchor a) => a?.Build != null && BuildOf(m) is { } b && b != a.Build;
        readonly List<Note> late = new(); bool anchoring;
        /// <summary>Looks for everything whose file changed since it was saved. Until it is found nothing is shown at the old place.</summary>
        void FindMoved()
        {
            var p = Game; var names = late.ToList(); late.Clear(); var values = Kept.Where(k => k.Address.Module != null && Game.Mod(k.Address.Module) is { } m && Moved_(m, k.Anchor)).ToList(); foreach (var k in values) k.Stale = true; if (names.Count + values.Count == 0) return;
            Task.Run(() => (names.Select(n => (n, at: n.Anchor.Find(p, p.Mod(n.Module)))).ToList(), values.Select(k => (k, at: k.Anchor.Find(p, p.Mod(k.Address.Module)))).ToList())).ContinueWith(t => ui.BeginInvoke(() =>
            {
                if (Game != p) return; if (t.IsFaulted) { Log.Write("after the update: " + t.Exception.InnerException); homeless.AddRange(names); return; } int found = 0; var (l, v) = t.Result; loading = true;
                foreach (var (n, at) in l) { var m = p.Mod(n.Module); if (at == 0 || notes.ContainsKey(at)) { homeless.Add(n); continue; } n.Offset = at - m.Base; n.Anchor = null; notes[at] = n; if (n.Name != null) Symbols.Set(n.Name, at); found++; } foreach (var (k, at) in v) if (at != 0) { var a = k.Address; k.Anchor = null; k.Stale = false; k.MoveTo(new Address { Module = a.Module, Offset = at - p.Mod(a.Module).Base, Steps = a.Steps }); found++; }
                loading = false; SaveNotes(); Save(); NamesChanged?.Invoke(); AnchorSoon(); int all = l.Count + v.Count; Say($"{Title} was updated. " + (found == all ? $"All {all} of your names and values were found at their new places." : $"{found} of {all} names and values were found at their new places. The others are kept, but need to be found again."));
            }));
        }
        /// <summary>Works out in the background what will find each name and value again.</summary>
        void AnchorSoon()
        {
            if (anchoring || Game == null) return; var p = Game; var know = Studies.ToDictionary(a => a.Base); var names = notes.Where(n => n.Value.Module != null && n.Value.Anchor == null && ModuleAt(n.Key) is { } m && know.ContainsKey(m.Base)).Select(n => (n.Key, n.Value)).ToList(); var values = Kept.Where(k => k.Address.Module != null && k.Anchor == null && !k.Stale && p.Mod(k.Address.Module) is { } m && know.ContainsKey(m.Base)).ToList(); if (names.Count + values.Count == 0) return; anchoring = true;
            Anchor Of(long at, Module m) => Anchor.Of(p, m, know[m.Base], at); Task.Run(() => (names.Select(n => Of(n.Key, p.Mod(n.Value.Module))).ToList(), values.Select(k => { var m = p.Mod(k.Address.Module); return Of(m.Base + k.Address.Offset, m); }).ToList())).ContinueWith(t => ui.BeginInvoke(() =>
            {
                anchoring = false; if (Game != p) return; if (t.IsFaulted) { Log.Write("anchors: " + t.Exception.InnerException?.Message); return; } for (int i = 0; i < names.Count; i++) names[i].Value.Anchor = t.Result.Item1[i]; for (int i = 0; i < values.Count; i++) values[i].Anchor = t.Result.Item2[i]; SaveNotes(); Save();
            }));
        }

        // ---- taking back what was written ----

        sealed record Wrote(long At, byte[] Was, byte[] Now); readonly Stack<Wrote> undo = new(), redo = new(); public bool CanUndo => undo.Count > 0; public bool CanRedo => redo.Count > 0;
        /// <summary>Writes something the user chose, so that it can be taken back.</summary>
        public void Put(long at, byte[] b) { Game.TryRead(at, b.Length, out var was); Game.Write(at, b); if (was == null || was.AsSpan().SequenceEqual(b)) return; undo.Push(new(at, was, (byte[])b.Clone())); redo.Clear(); }
        public string Undo(bool again = false)
        {
            var from = again ? redo : undo; if (Game == null || from.Count == 0) return again ? "There is nothing to do again." : "There is nothing to take back."; var w = from.Pop(); var b = again ? w.Now : w.Was; try { Game.Write(w.At, b); } catch (BadAddress e) { return e.Message; } (again ? undo : redo).Push(w); foreach (var k in Kept) if (k.At == w.At && k.Length == b.Length) k.Wrote(b); var kept = Kept.FirstOrDefault(k => k.At == w.At); kept?.Tick(Game); return kept != null ? $"{kept.Name} is {kept.Value} again." : $"{Short(w.At)} is as it was {(again ? "after" : "before")} the change.";
        }
        void ForgetWrites() { undo.Clear(); redo.Clear(); builds.Clear(); late.Clear(); anchoring = false; }
    }
}
