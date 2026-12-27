using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>Tasks in games that know their own names. Asking those can take a moment, so it never happens on the window's thread.</summary>
    public partial class LearnPage
    {
        /// <summary>What was there when the question was asked: values with a lasting address (their way without the @), the cheats that are on, the functions that were changed.</summary>
        internal sealed record Seen(IEngine E, Proc P, (long at, string way, bool held)[] Kept, string[] On, GameMethod[] Changed)
        {
            public long To(string way) => S.Tools.Road(way);
            public bool Keeps(string start, string end = "") => Kept.Any(k => k.way.StartsWith(start) && k.way.EndsWith(end) && k.at != 0);
            /// <summary>The class of the object a value belongs to, when it is that field of it.</summary>
            public bool Of(long at, string cls, string field) => E.Classes().FirstOrDefault(c => c.Name == cls) is { } c && E.Get(c.Id).Fields.FirstOrDefault(f => f.Name == field && !f.Static) is { } f && E.ClassAt(at - f.Offset) == c.Id;
        }
        const string Hero = "DaggerfallWorkshop.Game.Entity.PlayerEntity", Foe = "DaggerfallWorkshop.Game.Entity.EnemyEntity";
        internal static readonly Dictionary<string, Func<Seen, bool>> Named = new()
        {
            ["which-engine-is-it"] = s => s.E is not CppView,
            ["a-dungeon-of-your-own"] = s => s.To(Hero + ".maxHealth") is var at and not 0 && s.P.I32(at) > 0,
            ["health-by-its-name"] = s => s.Keeps(Hero, ".currentHealth"),
            ["one-plan-many-monsters"] = s => s.On.Any(t => t.Contains("EnemyEntity") && t.Contains("currentHealth")) && s.Kept.Any(k => k.at != 0 && s.Of(k.at, Foe, "currentHealth") && s.P.I32(k.at) <= 1),
            ["what-the-makers-left-behind"] = s => s.To(Hero + ".godMode") is var at and not 0 && s.P.U8(at) == 1,
            ["a-weapon-out-of-nothing"] = Daedric,
            ["whose-function-is-it"] = s => s.Changed.Any(m => m.Name == "SetHealth" && m.Owner is Hero or "PlayerEntity"),
            ["names-in-a-locked-box"] = s => s.E is UnityView && s.E.Title.Contains("IL2CPP") && s.Kept.Any(k => k.way.Contains('.') && k.at != 0),
            ["from-the-world-to-you"] = s => s.E is UnrealView && s.Keeps("me."),
            ["a-list-instead-of-a-field"] = s => s.Kept.Any(k => k.at != 0 && System.Text.RegularExpressions.Regex.IsMatch(k.way, @"\[[^\]\d][^\]]*\]")),
            ["drawn-not-written"] = s => s.E is UnrealView { Edited: true },
            ["a-tree-of-nodes"] = s => s.E is GodotView && s.Kept.Any(k => k.held && k.at != 0 && s.Of(k.at, "health", "life")),
            ["objects-that-walk-away"] = s => s.Keeps("GameWorld", "PlayerSpecies.Population"),
            ["everything-is-a-table"] = s => s.E is LuaView && s.Kept.Any(k => k.way == "_G.gold" && k.at != 0 && BitConverter.ToDouble(s.P.Read(k.at, 8), 0) >= 100),
            ["a-game-that-is-a-web-page"] = s => s.E is JsView && s.E.Classes().FirstOrDefault(c => c.Name == "Outside") is { } c && s.E.Original(c.Id) is { } first && s.E.Source(c.Id) != first,
        };
        /// <summary>The bag of the player has a thing of the best material in it.</summary>
        static bool Daedric(Seen s)
        {
            long all = s.To(Hero + ".items.items._objectsArray"), kind = s.E.Classes().FirstOrDefault(c => c.Name == "DaggerfallWorkshop.Game.Items.DaggerfallUnityItem")?.Id ?? 0;
            if (all == 0 || kind == 0)
                return false;
            long list = s.P.ReadPtr(all), items = s.P.ReadPtr(list + s.E.Get(s.E.ClassAt(list)).Fields.First(f => f.Name == "_items").Offset), n = 4 * s.P.PtrSize;
            int count = Math.Clamp(s.P.I32(items + n - s.P.PtrSize), 0, 500), stuff = s.E.Get(kind).Fields.First(f => f.Name == "nativeMaterialValue").Offset;
            for (int i = 0; i < count; i++)
                if (s.P.ReadPtr(items + n + i * s.P.PtrSize) is var entry and not 0 && s.P.ReadPtr(entry + 3 * s.P.PtrSize) is var item and not 0 && s.E.ClassAt(item) == kind && s.P.I32(item + stuff) == 9)
                    return true;
            return false;
        }
        System.Threading.Tasks.Task looking = System.Threading.Tasks.Task.CompletedTask;
        /// <summary>Asks about the lessons that aren't done, one round at a time, and comes back to the window with those that are.</summary>
        void Look()
        {
            if (!looking.IsCompleted || S.Shapes?.Engine is not { } e)
                return;
            var open = Course.All.Where(l => !progress[l].Done && Named.ContainsKey(l.Id)).ToList();
            if (open.Count == 0)
                return;
            var game = S.Game;
            var seen = new Seen(e, game, S.Kept.Where(k => k.Address?.Named == true || k.At != 0).Select(k => (k.At, k.Address?.Named == true ? k.Address.Module[1..] : "", k.Held)).ToArray(), S.Scripts.Where(x => x.On).Select(x => x.Text).ToArray(), S.Changes.Where(c => c.Method != null).Select(c => c.Method).ToArray());
            looking = System.Threading.Tasks.Task.Run(() =>
            {
                var done = open.Where(l =>
                {
                    try
                    {
                        return Named[l.Id](seen);
                    }
                    catch (Exception x) when (x is BadAddress or InvalidOperationException or ArgumentException or TimeoutException or System.IO.IOException or NotSupportedException) { return false; } // the game is just loading, or closing
                }).ToList();
                if (done.Count > 0)
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (S.Game == game)
                            foreach (var l in done)
                                Tick(l);
                    });
            });
        }
    }
}
