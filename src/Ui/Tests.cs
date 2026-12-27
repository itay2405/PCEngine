using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;

namespace PCEngine
{
    /// <summary>How PCEngine knows that a task of the course is done: it looks at the game and at what was kept, never at which button was pressed.</summary>
    public partial class LearnPage
    {
        /// <summary>One of these for each lesson with a task of its own; the one for the game it is played in. Rooms of the workshop judge themselves.</summary>
        sealed record Test(Func<Truth, bool> Practice = null, Func<Arena, bool> Arena = null);
        readonly Dictionary<string, Test> tests;
        static bool Kept_(long at) => S.Kept.Any(k => k.At == at);

        Dictionary<string, Test> Tests() => new()
        {
            // the practice game
            ["find-your-health"] = new(t => Kept_(t.Health)),
            ["never-run-out"] = new(t => S.Kept.Any(k => k.At == t.Ammo && k.Held)),
            ["make-it-a-cheat"] = new(t => S.Scripts.Any(x => x.Lua && x.On && (x.Text.StartsWith("gain(") || x.Text.StartsWith("steer{"))) && Kept_(t.Gold)),
            ["find-where-you-stand"] = new(t => Kept_(t.X)),
            ["make-your-weapon-stronger"] = new(t => S.Game.TryRead(t.Damage, 4, out var b) && BitConverter.ToInt32(b, 0) >= 50),
            ["survive-a-new-world"] = new(t =>
            {
                var k = S.Kept.FirstOrDefault(k => k.Stable && k.At == t.Ammo && k.Address.Steps.Length > 0);
                if (k != null && lasting == null)
                    (lasting, firstPlayer) = (k.Address, t.Player);
                return k != null && firstPlayer != t.Player && firstPlayer != 0;
            }),
            ["turn-damage-off"] = new(t => S.Changes.Any(c => Code.Function(S.Game, c.At).start is var f && f != 0 && f == hurt)),
            ["see-what-belongs-together"] = new(t => new[] { t.Ammo, t.Gold }.All(a => S.Kept.Any(k => k.At == a && k.Track.Count > 2))),
            ["find-code-without-a-value"] = new(t => S.Rounds >= 2 && S.Left <= 20 && S.LeftNow.Contains(hurt)),
            ["find-the-camera"] = new(t => S.ShotRounds > 0 && S.Shots is { Count: > 0 and <= 6 } l && l.Any(c => Math.Abs(c.Eye.x - 120) < .1 && Math.Abs(c.Eye.y - 150) < .1 && Math.Abs(c.Eye.z - 60) < .1)),
            ["open-the-chest"] = new(t => t.Open && t.Tried != Right),
            ["work-out-the-code"] = new(t => t.Open && t.Tried == Right),
            ["the-key-nobody-mentions"] = new(t => t.Found),
            ["a-number-that-hides"] = new(t => Kept_(t.Gems)),
            ["only-you-are-safe"] = new(Safe),
            // AssaultCube, against bots
            ["play-against-bots"] = new(Arena: a => a.Bots.Count > 0),
            ["health-in-a-real-game"] = new(Arena: a => Kept_(a.Health)),
            ["find-it-after-a-restart"] = new(Arena: Again),
            ["everything-that-is-you"] = new(Arena: a => S.Game.I32(a.Armour) is > 100 and <= 9999),
            ["only-one-of-them-is-you"] = new(Arena: a => Kept_(a.Feet)),
            ["fire-as-fast-as-you-like"] = new(Arena: a => S.Kept.Any(k => k.Held && k.At >= a.Waits && k.At < a.Waits + 36 && (k.At - a.Waits) % 4 == 0)),
            ["look-inside-a-bot"] = new(Arena: a => a.Bots.Any(b => Kept_(b + 0xEC))),
            ["you-cant-die-they-can"] = new(Arena: a => Kept_(a.Health) && S.Scripts.Any(x => x.Lua && x.On && x.Text.Contains("others_lose"))),
            ["the-eye-of-the-game"] = new(Arena: a => S.ShotRounds > 0 && S.Shots is { Count: > 0 and <= 12 } l && l.Any(c => c.At == a.Camera)),
        };

        // ---- the workshop: a program with a room for each idea ----
        static bool Workshop => S.Game?.Name.StartsWith("Workshop", StringComparison.OrdinalIgnoreCase) == true && S.Game.File_ == null;
        /// <summary>Its rooms, as it exports them: a name of 24 letters, and whether the riddle in it is solved.</summary>
        static IEnumerable<(int number, string id, bool done)> Rooms()
        {
            var p = S.Game;
            long at = p.Export(p.Main, "g_rooms"), count = p.Export(p.Main, "g_count");
            if (at == 0 || count == 0)
                yield break;
            int n = Math.Clamp(p.I32(count), 0, 100);
            for (int i = 0; i < n; i++)
            {
                var b = p.Read(at + i * 28, 28);
                yield return (i, Encoding.ASCII.GetString(b, 0, 24).TrimEnd('\0'), BitConverter.ToInt32(b, 24) != 0);
            }
        }
        /// <summary>The workshop shows the room of the lesson that is open.</summary>
        void Enter(Lesson l)
        {
            if (l?.Room == null || !Workshop)
                return;
            try
            {
                var there = Rooms().Where(r => r.id == l.Room).Select(r => (int?)r.number).FirstOrDefault();
                if (there is { } n && S.Game.Export(S.Game.Main, "g_room") is var at and not 0)
                    S.Game.Write(at, n);
            }
            catch (BadAddress) { }
        }

        public override void Shown() => Reset();
        public override void Reset()
        {
            bool learns = Practice || Workshop || Arena.Runs(S.Game);
            if (!chosen)
                Tab(!learns && S.Game != null);
            else if (Asks.Visibility == Visibility.Visible)
                FillAsks();
            firstPlayer = 0;
            lasting = null;
            hurt = Practice ? S.Game.Export(S.Game.Main, "HurtEntity") : 0;
            if (task != null && shown != null)
                Task(shown);
            Enter(shown);
        }
        /// <summary>Runs on every page: tasks are done elsewhere in the app.</summary>
        public void Check()
        {
            if (S.Game == null || ++beat % 10 != 0)
                return;
            bool arena = Arena.Runs(S.Game), practice = Practice, workshop = Workshop;
            Truth t = null;
            Arena a = null;
            var solved = new HashSet<string>();
            try
            {
                if (arena)
                    a = Arena.Read(S);
                else if (practice)
                    t = Read();
                else if (workshop)
                    solved = Rooms().Where(r => r.done).Select(r => r.id).ToHashSet();
            }
            catch (BadAddress) { return; }
            if (hurt == 0 && practice)
                Reset();
            bool Passed(Lesson l)
            {
                try
                {
                    if (l.Room != null)
                        return solved.Contains(l.Room);
                    return tests.TryGetValue(l.Id, out var x) && (t != null && x.Practice?.Invoke(t) == true || a != null && x.Arena?.Invoke(a) == true);
                }
                catch (BadAddress) { return false; } // a new match has just begun
            }
            foreach (var l in Course.All)
                if (!progress[l].Done && Passed(l))
                    Tick(l);
            if (!practice && !workshop && !arena)
                Look();
        }
        void Tick(Lesson l)
        {
            if (progress[l].Done)
                return;
            Finish(l);
            if (IsVisible || shown == l || W.Practising || Arena.Runs(S.Game))
                S.Say($"Done: {l.Title}" + (char.IsPunctuation(l.Title[^1]) ? "" : ".") + (l.Questions.Count > 0 && !progress[l].Answered ? " One question is left in Learn." : ""));
        }
        internal IEnumerable<string> Untested => tests.Keys.Concat(Named.Keys).Where(id => Course.Find(id) == null).Concat(Course.All.Where(l => l.Room == null && !tests.ContainsKey(l.Id) && !Named.ContainsKey(l.Id) && (l.Game is "practice" or "workshop" || l.Part == 3)).Select(l => l.Id));
    }
}
