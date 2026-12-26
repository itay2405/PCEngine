using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    public static partial class Cheats
    {
        /// <summary>Verbs that hand something out, and what is worth being handed.</summary>
        static readonly HashSet<string> give = W("add give gain earn grant award increase obtain acquire"), prize = W("gold coin coins money cash gem gems currency credits credit souls xp exp experience diamonds crystals scrap points point level levels tokens dna shards score lives life health ammo energy stamina keys resources resource silk ichor focus transfers geo silver ore perk talent skill reroll rerolls clones blueprint blueprints recipe recipes"),
            up = W("level levels rank"), rise = W("revive resurrect respawn"), idle = W("on update awake start init initialize draw register unregister subscribe unsubscribe dump log print tick receive ctor cctor dispose serialize deserialize get is has can late fixed validate find create rep server client multicast try internal execute parse send bind handle notify"),
            fight = W("damage crit critical critchance luck accuracy cooldownrate range radius pickup magnet knockback pierce piercing penetration area duration projectiles bounces lifesteal evasion dodge armor attack firerate bounce size accuracy strength defense defence recovery regen regeneration acceleration mult multiplier multishot reach"), wobble = W("spread recoil scatter bloom sway inaccuracy kickback"),
            carrier = W("stats stat weapon weapons gun guns modifiers modifier attributes attribute ability abilities skill skills upgrades upgrade motor movement controller body shooting shooter attacker combat inventory loadout data"),
            passing = W("since queue pool padding overlay mass last time timer id index type color colour sound name anim animation text icon ui layer tag prefab curve force event done taken dealt received min start end begin source target offset position direction hash count total color ratio percentage threshold interval angle fade show display camera falloff freeze wait delay down up smoothing party collider steer");
        static readonly HashSet<string> drawn = W("blend tween ease easing vignette exposure tonemap fog shadow occlusion streaming skeletal mesh cloth directional ending perch capsule socket bone weather cloud snow rain fluid"); /* how a thing looks, whatever else its name says */
        static bool Hit(string[] w) => !(Is(w, drawn) || w.Contains("post") && w.Contains("process")) && Named(w); static bool Named(string[] w) => w.Any(hits.Contains) || Timed(w) || Rounds(w) || Sees(w) || Refund(w) || Slowed(w) || (w.Contains("kills") || Is(w, W("invisible orbs jumps grounded deaths decrease lose reduce chance stopwatch sprint climb glide unspent disaster heretic war disease tutorial locked")) || w.Length > 1 && w[^1] is "num" or "limit") && w.Length < 4 || Odd(w) || w.Length is > 1 and < 7 && w[0] is "set" or "reset" or "kill" or "make" or "recolt" or "harvest" or "collect" && (w.Contains("stopwatch") || w[^1] is "done" or "adult" or "cultivations" or "interests" or "crops" or "farms" || w[0] == "reset" && Is(w, W("death deaths")) || w[0] == "set" && Is(w, W("time hour")) && Is(w, W("game day hour world clock")));
        /// <summary>Whole names that say it, though none of their words does.</summary>
        static readonly HashSet<string> arrive = W("scheduling schedule spawning spawn spawns spawner departures departure arrivals arrival waves wave trains customers");
        static bool Odd(string[] w) => w is ["crash"] || w.Length is > 1 and < 5 && (give.Contains(w[0]) || w[0] is "learn" or "collect" or "receive") && thing_.Contains(w[^1]) || w.Length is > 1 and < 7 && (Autos(w) || w.Length > 2 && w[0] is "did" or "has" or "already" && w[^1] == "today" || w[0] == "cure" && w[^1] is "requirements" or "percent" or "progress" || w[0] == "is" && w[^1] == "locked" || w[0] == "deplete" || w[0] is "kill" && w[1] is "if" or "on" or "when" || w[^1] == "crash" && w.Length < 4 || w[0] == "pause" && Is(w, arrive) || w[0] is "record" or "track" or "count" && w[^1] == "time" && w.Contains("play") || w.Length < 4 && w[^1] == "locked" && Is(w, W("status statuses affliction afflictions")) || Is(w, W("answer answers")) && Is(w, W("check checking is validate correct right")) || w[0] is "delivered" or "crashed" || w[^1] is "delivered" or "crashed" || w[0] == "cost" || w is [("set" or "add" or "give"), "player", _] or [("set" or "add" or "give"), "player", _, _] || w[0] is "reduce" or "decrease" or "consume" or "use" or "remove" && Is(w, W("stock charge charges uses")) || w.Length < 4 && w[0] == "has" && w[^1] is "upgrade" or "ability" or "skill" or "perk" or "key" or "keycard" or "license" or "blueprint" or "recipe" || Again(w) || w.Length == 2 && Is(w[..1], level_) && w[1] is "completed" or "complete" || w[^1] is "routine" or "event" && Is(w, plague));
        static readonly HashSet<string> level_ = W("hole level stage mission quest objective puzzle lap");
        /// <summary>Back to where you last were safe: ResetToLastShot, TeleportToCheckpoint.</summary>
        static bool Again(string[] w) => w.Length is > 2 and < 6 && w[0] is "reset" or "return" or "teleport" or "respawn" or "warp" or "go" && w.Contains("to") && !Is(w, W("screen menu")) && Is(w, W("last checkpoint safe spawn start")) && Is(w, W("shot checkpoint ground grounded position spawn point spawnpoint safe start location"));
        static readonly HashSet<string> clock = W("time timer countdown clock"), round = W("round level match game mission wave day night turn run stage battle race hole session quest world floor chapter fight encounter island dungeon"), rest = W("left remaining limit countdown max total allowed current cur"),
            seen_ = W("see sees seen sight detect detected detects notice noticed notices aggro aggroed spot spotted hear heard"), again = W("restart retry rewind skip win complete finish end advance");
        /// <summary>What the game counts down: roundTimeLeft, timeLimit. A burning effect's time left is none of it.</summary>
        static bool Timed(string[] w) => w.Length is 2 or 3 or 4 && (Is(w, clock) && Is(w, rest) && w.All(x => clock.Contains(x) || round.Contains(x) || rest.Contains(x) || x is "of" or "the" or "in" or "seconds") || w.Contains("time") && (Is(w, halt) || w.Contains("day") && w[0] is "set" or "change" or "skip"));
        /// <summary>RestartLevel, SkipWave, WinBattle.</summary>
        static bool Rounds(string[] w) => w.Length is 2 or 3 or 4 && again.Contains(w[0]) && !(w[0] is "end" or "finish" or "complete" && w[^1] is "session" or "game" or "level" or "mission" or "quest" or "world") && round.Contains(w[^1]) && w[1..^1].All(x => round.Contains(x) || x is "current" or "this" or "the" or "to" or "next" or "last" or "previous" or "one" or "whole");
        static bool Sees(string[] w) => w.Length is > 1 and < 6 && w[0] is "can" or "is" or "has" or "in" or "could" && (Is(w, seen_) && !Is(w, W("own ui text ground wall been ever")) || w[0] == "can" && w[1] == "attack" && w.Length < 4) && !Is(w, W("anim sound effect"));
        static bool Refund(string[] w) => w.Length is > 1 and < 5 && Is(w, W("refund resell resale sell")) && Is(w, W("rate ratio percent percentage multiplier mult factor modifier"));
        /// <summary>What bullet time is paid with.</summary>
        static bool Slowed(string[] w) => w.Length is > 1 and < 6 && head.Contains(w[^1]) && w[^1] != "value" && (w.Contains("slowmo") || w.Contains("slow") && w.Contains("motion") || w.Contains("slow") && w.Contains("mo") || w.Contains("bullet") && w.Contains("time")) && !Is(w, W("speed scale fade min target"));
        /// <summary>A class of which health, mana and the rest are objects, and the number in it that goes down.</summary>
        static bool Gauged(string[] cw) => Is(cw, W("stat stats range gauge vital resource meter attribute")) && !Is(cw, W("comparison result ratio change reference category mod modifier multiplier requirement condition")); static bool Filled(string[] w) => w.Length is > 0 and < 4 && w.All(x => x is "current" or "value" or "cur" or "amount" or "actual") && Is(w, W("current cur value actual"));
        /// <summary>Clocks that run against the player, bullet time, and what the game counts about a run.</summary>
        static Idea Clocked(Field f, string[] w, string[] cw, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, double plain)
        {
            if (!Counts(f.Kind))
                return null;
            if (Slowed(w))
                return Is(w, most) ? null : make("Never run out", "Slow motion never runs out", $"hold({at})", $"{f.Name} may rise, but what is used comes back.", f.Name, of, plain + 3);
            if (Is(cw, hurt) || Is(cw, W("camera cinemachine invite notification process ui view panel hud text effect effects buff debuff tween loading load analytics network ad ads tutorial cutscene audio sound music animation projectile spawner spawn cooldown settings save voice chat lobby matchmaking connection session")))
                return null;
            if (Timed(w) && !Is(w, halt) && !(w[0] is "set" or "change" or "skip") && !Is(w, W("clock")) && (Is(w, round) || Is(cw, round) || Is(cw, player) || Is(cw, clock)) && (Is(w, W("left remaining limit countdown allowed")) || Is(w, clock) && w.Contains("max") && Is(w, round)))
                return Is(w, W("left remaining countdown")) && !Is(w, W("max total")) ? make("Time and rounds", "The clock stands still", $"hold({at})", $"{f.Name} may rise, but never runs down.", f.Name, of, plain + 3) : make("Time and rounds", "Ten times as much time", $"times({at}, 10)", $"{f.Name} is ten times as long. It may count only from the next start on.", f.Name, of, plain + 3);
            if ((w.Contains("jumps") || w.Contains("jump") && Is(w, W("count num number amount counter"))) && w.Length is 2 or 3 && !Is(cw, enemy) && (Is(cw, player) || Is(cw, carrier)) && w.All(x => x is "base" or "jump" or "jumps" or "max" or "maximum" or "extra" or "air" or "additional" or "num" or "number" or "of" or "count" or "left" or "remaining" or "available" or "allowed" or "current" or "amount" or "total" or "used" or "performed" or "counter" or "normal" or "done" or "multi"))
                return Is(w, W("base max maximum extra additional left remaining available allowed")) || w.Contains("air") && w.Contains("jumps") || Is(cw, W("attribute attributes stats stat")) ? make("Movement", "Jump again in the air", $"hold({at}, 99)", $"{f.Name} stays 99: jump as often as you like before you land.", f.Name, of, plain + 3) : Is(w, W("count counter used performed done")) ? make("Movement", "Jump again in the air", $"hold({at}, 0)", $"{f.Name} stays 0: the game thinks you haven't jumped yet.", f.Name, of, plain + 2) : null;
            return w.Contains("kills") && Is(cw, player.Concat(W("stat stats score run game manager data tracker group save progress")).ToHashSet()) && w.All(x => x is "kills" or "total" or "enemy" or "player" or "current" or "count" or "num") && f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16 && !Is(cw, W("achievement quest objective weapon required rank")) ? make("Time and rounds", "Every kill counts five times", $"gain({at}, 5)", $"Whenever {f.Name} rises, it rises five times as much.", f.Name, of, plain - 1) : null;
        }
        /// <summary>What a tool of the makers does for the player: 2 a clear advantage, 1 something, 0 only keeps the tool itself running, -1 takes something away or starts it anew.</summary>
        internal static int Use(string[] w)
        {
            bool At(string s) => Is(w, W(s));
            if (At("cooldown cooldowns debuff debuffs curse curses status poison ailment ailments fatigue wanted heat") && At("reset remove clear"))
                return 2;
            if (At("die suicide quit crash lose fail") || w[0] is "kill" && (w.Length == 1 || At("player players me self myself")) || w[0] is "damage" or "hurt" or "hit" && w.Length == 1 || At("take") && At("damage"))
                return -1;
            if (w[0] is "remove" or "delete" or "lose" or "lock" or "wipe" or "drain" or "erase" || At("delete wipe erase") || w[0] is "reset" or "clear" && (Is(w, prize) || At("achievement achievements progress progression save saves prefs profile unlocks inventory everything all game data talents stats level run")) || w[^1] is "clear" or "reset" && At("prefs save saves progress"))
                return At("enemies enemy monsters limit limits") ? 2 : -1;
            if (At("getter clicked pressed ready subscribed entry refresh rebuild render generate resolve update ui icon icons button gamepad combo combos bind binds setup cleanup cancel close show hide windows window fps frame framerate log notify history text parameter settings overlay invoke panel matchmake matchmaker rejoin join clone resize shift discard pending models runtime listener notification font console cvar profiler gc shader shaders pso particles automation prefs editor network lobby server"))
                return 0;
            return At("god godmode infinite infinity unlimited invincible invulnerable immortal noclip clip fly ghost ammo money heal revive unlock unlocked win complete kill onehit oneshot onepunch punch shot speed fast") || Is(w, prize) || At("full max maximum all") ? 2 : 1;
        }
        /// <summary>A class its makers wrote to cheat with while they tested the game.</summary>
        internal static bool Backdoor(IEngine e, ClassInfo c)
        {
            var n = Last(c.Name);
            if (n.Contains('<') || n.Contains('`') || n.Contains("_003C") || Tools.IsMatch(c.Name))
                return false;
            if (e.Unreal)
                return n == "CheatManager" || c.Parent?.EndsWith("CheatManager") == true || n.Contains("CheatManager") && !n.Contains("Extension") && !n.Contains("Settings") && !n.Contains("Helper");
            var w = Words(n);
            if (w.Length == 0 || Is(w, W("input completion execution undo buffer anti detector buffer sheet attribute signal data hider log entry ui xbox settings page button text popup platform")))
                return false;
            return Is(w, W("cheat cheats godmode devtools")) || w[0] == "cheating" || w.Contains("debug") && Is(w, W("menu commands command tools functions actions manager")) && !Is(w, W("base suggestion suggestions")) || (Is(w, W("commands console")) && Is(w, W("handler commands controller manager command")) && w.Length <= 3 || w.Contains("command") && w.Length > 1 && w.All(x => x is "command" or "handler" or "controller" or "manager" or "game" or "player" or "chat" or "text" or "implementation")) /* a command alone is also what a soldier is given */ || w.Contains("dev") && Is(w, W("commands command menu tools console"));
        }
        /// <summary>What to hand a function, when it only takes numbers, yes or no, and the player; null when it wants more. Switch: it takes nothing but yes or no.</summary>
        /// <summary>Which of an enum's values means the player: of the teams Neutral, Player and Monster the second.</summary>
        static string You(IEngine e, long id)
        {
            try
            {
                for (int v = 0; v < 12; v++)
                    if (e.Word(id, v, 4) is { } s && Words(s) is ["player" or "players" or "hero" or "friendly" or "ally"] or ["player", "one" or "team"])
                        return v.ToString();
            }
            catch (Exception x) when (x is BadAddress or NotSupportedException or InvalidOperationException) { }
            return "0";
        }
        /* what a console can do besides cheating: nobody wants the game closed, or a file written */
        static readonly HashSet<string> dull = W("exit quit file files scan parser parsers failed clicked error errors output tester string prefs unload fps vsync resolution quality profiler gc assert exception screenshot console");
        static readonly HashSet<string> thing_ = W("item items weapon weapons card cards relic relics perk spell skill ability tool tools recipe artifact powerup upgrade charm equipment trinket gear blueprint crest badge trait talent resource resources material ingredient consumable potion rune buff ammo collectable collectible loot seed cosmetic skin outfit");
        /// <summary>Whether a function takes something the game's makers made and named: an item, a card, a spell.</summary>
        static bool Made(IEngine e, string type)
        {
            if (type == null || !Is(Words(Last(type)), thing_) || Is(Words(Last(type)), W("ui view slot button panel pickup drop icon list manager handler event args")))
                return false;
            var c = ByName(e, type);
            for (int i = 0; i < 8 && c != null; i++)
            {
                if (Last(c.Name) == "ScriptableObject" || Last(c.Parent ?? "") == "ScriptableObject")
                    return true;
                c = c.Parent == null ? null : ByName(e, c.Parent);
            }
            return false;
        }
        /// <summary>One thing out of many that a function hands over, perhaps with how many of it.</summary>
        static (string name, string type, Kind kind)? Handed(IEngine e, GameMethod m) => m.Takes.Count is 1 or 2 or 3 && m.Takes.Where(t => ByName(e, t.type) is { Parent: "Enum" or "System.Enum" } ? Is(Words(Last(t.type)), thing_) : t.kind == Kind.Pointer && Made(e, t.type)).ToList() is { Count: 1 } l && m.Takes.All(t => t.name == l[0].name && t.type == l[0].type || t.kind is Kind.Int32 or Kind.Int64 or Kind.Int16 or Kind.Float || t.type is "System.Boolean" or "bool") ? l[0] : null;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IEngine, Dictionary<string, List<string>>> called_ = new();
        /// <summary>What the game has of such things right now, by name.</summary>
        static List<string> Names_(IEngine e, string type)
        {
            var d = called_.GetOrCreateValue(e);
            lock (d)
            {
                if (d.TryGetValue(type, out var l) && l.Count > 0)
                    return l;
                try
                {
                    l = ByName(e, type) is { } c ? e.Assets(c.Id, 2000)?.Select(x => x.name).Distinct().OrderBy(x => x).ToList() ?? new() : new();
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException) { l = new(); }
                return d[type] = l;
            }
        }
        static string Given(IEngine e, GameMethod m, string[] w, bool Backdoor_, out bool onoff)
        {
            onoff = m.Takes.Count == 1 && m.Takes[0].type is "System.Boolean" or "bool";
            if (m.Takes.Count > 4)
                return null;
            var o = new List<string>();
            foreach (var (name, type, kind) in m.Takes)
            {
                var n = Words(name);
                if (ByName(e, type) is { Parent: "Enum" or "System.Enum" })
                    o.Add(W("unlock discover reveal learn gain acquire obtain give").Contains(w[0]) && Lists(e, m) || Handed(e, m)?.name == name && give.Contains(w[0] == "cheat" || w[0] == "debug" ? w[^1] : w[0]) ? "\"every\"" : You(e, ByName(e, type).Id));
                else if (kind == Kind.Pointer && Handed(e, m)?.name == name)
                    o.Add(Names_(e, type) is { Count: > 0 } l ? Q(l[0]) : "\"every\"");
                else if (type is "System.Boolean" or "bool")
                    o.Add(Is(n, W("silent skip hide show popup notify effects save from")) ? "false" : "true");
                else if (kind == Kind.Byte)
                    o.Add("0");
                else if (kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double)
                    o.Add(o.Any(x => x is not ("true" or "false" or "\"you\"")) && !(Is(n, W("amount money gold experience xp")) && m.Takes.Count == 2) ? "1" : Is(w, up) ? w.Contains("set") ? "50" : "1" : Is(w, W("points point perk talent skill lives life keys clones reroll rerolls")) ? "5" : Is(w, most) && !Is(w, W("speed size")) ? "1000" : w[0] == "heal" ? "1000" : Is(w, W("health hp energy stamina speed size scale multiplier mult fov")) ? Is(w, W("speed size scale multiplier mult")) ? "2" : "100" : Is(w, money) || Is(w, prize) ? "1000" : "1");
                else if (kind == Kind.Pointer && Is(Words(Last(type)), player))
                    o.Add("\"you\"");
                else if (e.Unreal && kind == Kind.Pointer && (Last(type) is "Actor" or "Object" or "PlayerController" or "Pawn" && Is(n, W("target context actor owner player world"))))
                    o.Add("\"you\"");
                else if ((Backdoor_ || die.Contains(w[0]) && Is(n, W("source reason cause why by from killer"))) && type is "System.String" or "StrProperty")
                    o.Add("\"\"");
                else
                    return null;
            }
            return string.Concat(o.Select(x => ", " + x));
        }
        /// <summary>Whether a function takes one thing out of a list the game has, and perhaps yes or no.</summary>
        static bool Lists(IEngine e, GameMethod m) => m.Takes.Count is 1 or 2 && m.Takes.Count(t => t.type is not ("System.Boolean" or "bool") && ByName(e, t.type) is { Parent: "Enum" or "System.Enum" }) == 1 && m.Takes.All(t => t.type is "System.Boolean" or "bool" || ByName(e, t.type) is { Parent: "Enum" or "System.Enum" });
        /// <summary>A class that keeps what the player has: PlayerData, SaveManager, Inventory.</summary>
        static bool Owned_(string[] cw) => cw.Length < 5 && !Is(cw, enemy) && !Is(cw, W("ui view screen panel slot item button editor settings file files system async cloud migration converter serializer icon")) && (cw.Contains("inventory") || Is(cw, W("player save profile progress progression statistics")) && Is(cw, W("data stats profile progress progression inventory manager mgr state save status character")));
        /// <summary>How many of something the player has.</summary>
        static bool Tally(Field f, string[] w) => f.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64 && !f.Static && w.Length is > 0 and < 4 && (w[^1].Length > 3 && w[^1][^1] == 's' && w[^1][^2] is not ('s' or 'u' or 'i') || w[^1] is "level" or "upgrade" || w[^1] == "num" && w.Length is 2 or 3) && !Is(w[^1] is "level" or "upgrade" ? w[..^1] : w, side) && !Is(w.Where(x => x != "num").ToArray(), trifle) && !Is(w, passing) && !Is(w, W("days hours minutes seconds ticks frames deaths death kill count counts times kills runs wins losses settings flags stats bits pixels lines version versions reference encounters visits attempts failures defeats hits uses props enemies bosses seen pos"));
        /// <summary>startingGold, startOfTurnEnergy: what one begins with. Null when it is something else.</summary>
        static string Begun(string[] w, string[] cw, bool foe)
        {
            if (foe || Is(cw, W("debug test action shield generator")) || w.Length is < 2 or > 5 || Is(w, enemy) || !Is(w, W("starting start initial begin")) || Is(w, W("time delay max min index id pos position offset speed cost price color level wave")))
                return null;
            var what = w.Where(x => x is not ("starting" or "start" or "initial" or "begin" or "of" or "turn" or "game" or "run" or "amount" or "base" or "player" or "default" or "with" or "count" or "current" or "battle" or "round")).ToArray();
            return what.Length is 1 or 2 && (Is(what, money) && Ends(what, money) || Is(what, store) && Stored(what) && Ends(what, store) || Is(what, health) || Is(what, W("cards resources"))) ? Low(Say(what)) : null;
        }
        /// <summary>A debug switch that does something to the game, not one that only shows its makers more.</summary>
        static bool Does(string[] w, string[] cw) => !(Is(w, enemy) && Is(w, W("immunity immune invincible invulnerable god godmode"))) && (w.Contains("debug") && !Is(w, W("cheat cheats infinite unlimited")) ? !Is(cw, W("anim ik helper volume configurations settings editor navigation movement")) && !Is(w, W("text output trace nav along infos info validations sphere angle details loop map route")) && Is(w.Where(x => x != "debug").ToArray(), useful) || Is(cw, W("debug cheat cheats")) && Is(w.Where(x => x != "debug").ToArray(), useful) : !Is(cw, W("anim")));
        static readonly HashSet<string> useful = player.Concat(enemy).Concat(health).Concat(store).Concat(money).Concat(god).Concat(hurt).Concat(die).Concat(W("ai all hide ui skip level levels unlock unlocked fly flying invisible fast kill free move speed jump attack defense spawn weapon weapons items item win lose pause time enemies drop drops loot")).ToHashSet();
        /// <summary>Numbers that decide how it feels to move, to look and to charge.</summary>
        static (string group, string title, double to)? Feel(string[] w, string[] cw, bool mine)
        {
            if (w.Length > 6 || Is(cw, W("projectile projectiles minion pet bullet weapon gun revolver body radar debug spectator editor cutscene")) || Is(w, W("sound audio anim animation ui camera shake particle effect color colour index id last cached timer remaining elapsed counter")))
                return null;
            bool me = mine || Is(cw, W("movement motor locomotion"));
            if ((w.Contains("fov") || w.Contains("field") && w.Contains("view")) && w.Length < 5 && !Is(w, W("target speed time zoom zoomed aim scope min max lerp smooth kick add bonus current delta scale recoil spawn half radius focus dash sprint run angle rate multiplier mult")))
                return ("Movement", "Wider view", 1.3);
            if (!me)
                return null;
            if (Is(w, W("fall falling landing land")) && Is(w, W("hard big heavy long")) && Is(w, W("time threshold height distance velocity speed duration")))
                return ("Movement", "No hard landings", 100);
            if (Is(w, W("fall falling")) && Is(w, W("velocity speed max")) && !Is(w, W("time min threshold damage")))
                return ("Movement", "Fall slowly", 0.4);
            if (w.Contains("gravity") && w.Length < 4 && !Is(w, W("no zero swim direction prev previous last old")) && (w[^1] is "gravity" or "scale" or "multiplier" or "mult" or "modifier" or "force"))
                return ("Movement", "Fall slowly", 0.5);
            if (Is(w, W("charge charging")) && Is(w, W("time duration")) && !Is(w, W("max current start begin end after before between min cooldown")))
                return ("Stronger", "Charge faster", 0.3);
            if (w[^1] is "drag" or "friction" && w.Length is 2 or 3 && Is(w, W("sand mud glue water snow slow web oil ice swamp")))
                return ("Movement", "No " + Low(Say(w)), -1);
            return null;
        }
        /// <summary>What a class can be asked to do once, or to do until told otherwise.</summary>
        static IEnumerable<Idea> Deeds(IEngine e, ClassInfo c, bool dev, bool foe, List<GameMethod> ms, Func<string, string, string, string, string, string, double, Idea> make, Func<string, string> owner)
        {
            var cw_ = Words(Last(c.Name));
            bool Worth(string[] w) => Is(w, prize.Except(up).Except(W("points point")).ToHashSet()) && (!Is(w, store) || Stored(w)) || w.Length > 1 && w[^1] is "points" or "point" && (w.Length == 2 && first_(w) || Pointed(w[1..])) || w[^1] is "level" or "levels" or "rank" && (w.Length == 2 || Is(w, player) && w.Length <= 3 || Is(w, W("skill xp exp")));
            static bool first_(string[] w) => w[0] is not ("set" or "change" or "adjust");
            var seen = new HashSet<string>();
            foreach (var m in ms)
            {
                if (m.Generic || m.Abstract || m.Bare || m.Wrapper || m.Written && !e.Unreal || m.Name.StartsWith(".") || m.Name.Contains('<') || m.Name.Contains('.') || m.Name.StartsWith("add_") || m.Name.StartsWith("remove_") || m.Name.StartsWith("OnRep_") || !seen.Add(m.Name))
                    continue;
                var w = Words(m.Name);
                if (w.Length is 0 or > 9)
                    continue;
                var first = w[0];
                var own = dev || Is(new[] { first }, W("cheat cheats debug dev c")) && w.Length > 1;
                if (!own && (w.Length > 5 || Is(w, told_)))
                    continue;
                string group = null, title = null, why = null;
                List<string> options = null;
                double plus = -0.4 * (w.Length - 1);
                int numbers = m.Takes.Count(t => t.kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double);
                if (own)
                {
                    var rest = w.SkipWhile(x => x is "cheat" or "cheats" or "debug" or "dev" or "c" or "r" or "use" or "command" or "cmd" or "rpc" || x.Length < 4 && cw_.Length > 1 && x == cw_[0]).ToArray();
                    if (rest.Length == 0 || idle.Contains(rest[0]) || Is(rest, dull) || rest[0] is "process" or "prettify" or "list" or "to" or "check" or "validate" || m.Name.StartsWith("set_") && m.Takes.Any(t => t.type is "System.String") || Is(rest, W("log dump print draw gizmos gui hud menu window tooltip input keyboard")))
                        continue;
                    group = "Left by the developers";
                    title = Say(rest);
                    if (rest[^1] is "command" or "cheat")
                        title = Say(rest[..^1]);
                    int use = Use(rest);
                    why = $"{m.Sign} is a tool the makers of the game left in it." + (use < 0 ? " Careful: by its name it takes something from you or starts it anew, and PCEngine can't undo that." : "");
                    plus += use switch
                    {
                        2 => 6,
                        1 => Is(rest, hits) ? 4 : 2,
                        0 => -6,
                        _ => -10
                    };
                }
                else if (first is "clear" or "remove" or "cure" or "reset" && Is(w, afflict) && !(first == "reset" && w[^1] == "status") && w.Length <= 5 && !Is(w, W("icon icons tint ui text effect particle visual visuals bar hud page")) && !foe)
                {
                    group = "Stay alive";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once: what ails you is gone.";
                    plus += 3;
                }
                else if (idle.Contains(first) || Is(w, W("ui text animation anim sound icon listener callback event effect vfx sfx display popup visual particle hud prefab state routine coroutine")))
                    continue;
                else if (Rounds(w) && !foe && m.Takes.Count <= 2 && m.Returns is "System.Void" or "void" or "System.Boolean" or "bool" or "" or null && !Is(cw_, W("ui view panel button analytics tutorial editor test network achievement logger")))
                {
                    group = "Time and rounds";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once.";
                    plus += first is "skip" or "win" or "restart" or "retry" or "rewind" ? 4 : 1;
                }
                else if (w.Length <= 4 && w.Contains("time") && w.Contains("day") && first is "set" or "change" && numbers == 1 && m.Takes.Count == 1)
                {
                    group = "Time and rounds";
                    title = "Set the time of day";
                    why = $"The game's own {m.Name}, called once with the time you choose. Some games count in hours, some from 0 to 1.";
                    plus += 4;
                }
                else if (first == "max" && w.Length == 2 && m.Takes.Count == 0 && m.Returns is "System.Void" or "void" && (Is(w, store) || Is(w, health)))
                {
                    group = Is(w, health) ? "Stay alive" : "Never run out";
                    title = "Full " + Low(Say(w[1..])) + " now";
                    why = $"The game's own {m.Name}, called once.";
                    plus += 3;
                }
                else if (first == "reset" && !foe && m.Takes.Count <= 1 && w.Length is 3 or 4 && w[^1] is "count" or "uses" or "used" or "usage" && Is(w, W("usage use uses used heal regeneration revive revival potion flask reroll skill")))
                {
                    group = "Never run out";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once: as if none had been used.";
                    plus += 2;
                }
                else if (w.Contains("all") && Is(w, W("kill destroy defeat")) && (Is(w, enemy) || w.Length == 2 && (Is(cw_, enemy) || Is(cw_, W("spawn spawner wave waves battle combat")))))
                {
                    group = "Enemies";
                    title = "Kill them all";
                    why = $"The game's own {m.Name}, called once.";
                    plus += 4;
                }
                else if (foe && (w.Length == 1 && die.Contains(first) || w.Length == 2 && (first is "die" or "kill" && (enemy.Contains(w[1]) || w[1] is "now" or "self" or "me" or "instantly" or "immediately" or "immediate" or "instant") || first is "instant" or "insta" or "force" && w[1] is "kill" or "die" or "death")) && m.Takes.Count <= 1 && !Is(cw_, W("receiver listener event events voice animation anim sound ui")))
                {
                    group = "Enemies";
                    title = "Every enemy dies now";
                    why = $"{m.Name} is called once for each that is there.";
                    plus += 1;
                }
                else if (foe)
                    continue;
                else if (Is(w, W("unlock acquire complete finish open reveal discover activate collect")) && Is(w, W("all everything every entire")) && !Is(w, W("asset assets accordian accordion group groups tab tabs widget widgets compilation force recast")))
                {
                    group = "Free and unlocked";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once. It may be written into your save.";
                    plus += 4;
                }
                else if (numbers >= 1 && give.Contains(first) && Worth(w) && !Is(w, W("max listener modifier multiplier")))
                {
                    bool pay = Is(w, money) || Is(w, up) || Is(w, W("points point score resources geo silver shards dna"));
                    group = pay ? "Money and experience" : Is(w, health) ? "Stay alive" : "Never run out";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once with the number you choose.";
                    plus += 4;
                }
                else if (first is "set" or "change" or "adjust" && !Is(w, W("start initial default mode slot index type ever")) && numbers == 1 && (Is(w, health) || Is(w, store) && Stored(w) || Is(w, money) || Worth(w)))
                {
                    group = Is(w, health) ? "Stay alive" : Is(w, money) || Is(w, up) || Is(w, W("points point score")) ? "Money and experience" : "Never run out";
                    title = Say(w) is var t && first == "set" ? "Set " + Low(t) : t;
                    why = $"The game's own {m.Name}, called once with the number you choose.";
                    plus += 2;
                }
                else if (!Is(cw_, W("ui view panel shop store vendor merchant enemy npc drop spawner pool database library button screen menu")) && (give.Contains(first) || first is "learn" or "unlock" or "collect" or "receive") && w.Length < 5 && !Is(w, W("listener random temp temporary remove modifier effect icon visual notification")) && m.Returns?.Contains("Task") != true && Handed(e, m) is { } one && (one.kind == Kind.Pointer || m.Takes.Count > 1 && numbers > 0))
                {
                    var what = Low(Say(Words(Last(one.type)).Where(x => x is not ("data" or "so" or "definition" or "def" or "config" or "info" or "object" or "scriptable" or "asset" or "type" or "id" or "kind" or "base")).ToArray()));
                    var has = one.kind == Kind.Pointer ? Names_(e, one.type) : null;
                    bool all = one.kind != Kind.Pointer || has.Count == 0;
                    options = (one.kind == Kind.Pointer ? has : ByName(e, one.type) is { } k_ ? Listing(e, k_.Id) : new()).Prepend("every").ToList();
                    if (options.Count == 1)
                        options = null;
                    group = "Free and unlocked";
                    title = all ? "Give yourself every " + what : "Give yourself: " + what;
                    why = $"The game's own {m.Name}, called once" + (all ? " for each one there is. It may be written into your save." : $". Write another name for something else, or \"every\" for all. There are: {string.Join(", ", has.Take(24))}{(has.Count > 24 ? $" and {has.Count - 24} more" : "")}.");
                    plus += Is(cw_, player) || Is(cw_, W("inventory backpack bag deck collection loadout")) ? 3 : 0;
                }
                else if (m.Takes.Count <= 1 && (w.SequenceEqual(new[] { "level", "up" }) || w.Length == 2 && first is "gain" or "add" && Is(w, up)))
                {
                    group = "Money and experience";
                    title = "Level up";
                    why = $"The game's own {m.Name}, called once.";
                    plus += 4;
                }
                else if (m.Takes.Count == 0 && first is "warp" or "teleport" && w.Length > 1 && !foe)
                {
                    group = "Movement";
                    title = Say(w);
                    why = $"The game's own {m.Name}, called once.";
                    plus += 2;
                }
                else if (m.Takes.Count <= 2 && (fill.Contains(first) || rise.Contains(first) || give.Contains(first) && Is(w, W("full max")) && Is(w, store)) && w.Length <= 5 && !Is(w, W("start end stop delay time rate amount before after ui")) && (rise.Contains(first) && w.Length <= 3 || first == "heal" || w.Length == 1 || Is(w, health) || Is(w, store) || Is(w, W("all full max everything")) || w.Length == 2 && first is "refill" or "replenish"))
                {
                    group = rise.Contains(first) || first == "heal" || Is(w, health) ? "Stay alive" : "Never run out";
                    title = Say(w) + " now";
                    why = $"The game's own {m.Name}, called once.";
                    plus += 3;
                }
                else if (first is "unlock" or "discover" or "reveal" or "learn" or "gain" or "acquire" or "obtain" or "give" && w.Length is 2 or 3 && Lists(e, m) && !Is(w, W("achievement achievements trophy next random")))
                {
                    group = "Free and unlocked";
                    title = Say(w[..1]) + " every " + string.Join(" ", w[1..]);
                    why = $"The game's own {m.Name}, called for each one there is. It may be written into your save.";
                    plus += 4;
                }
                else if (first is "adjust" or "add" or "set" && numbers == 1 && m.Takes.Count == 1 && w.Length is 2 or 3 && Owned_(cw_) && (cw_.Contains("save") || !Is(cw_, W("manager mgr"))) && !Is(w, passing) && !Is(w, side))
                {
                    group = Is(w, fight) ? "Stronger" : Is(w, ill) ? "Stay alive" : "Money and experience";
                    title = Say(w) is var t && first == "set" ? "Set " + Low(t) : t;
                    why = $"The game's own {m.Name}, called once with the number you choose.";
                    plus -= 1;
                }
                else
                    continue;
                if (Given(e, m, w, own, out bool onoff) is not { } given)
                    continue;
                var full = Q(c.Name + "." + m.Name);
                var deed = make(group, title, onoff && !die.Contains(w[0]) ? $"mode({full})" : $"act({full}{given})", why, m.Name, owner(m.Owner), plus);
                deed.Options = options;
                yield return deed;
            }
        }
        /// <summary>Points one collects: not places on a map, and not what a hit is made of.</summary>
        static bool Pointed(string[] w) => w.Length is > 1 and < 4 && w[^1] is "points" or "point" && !Is(w, W("hit way check spawn path patrol view control mid end start attack attach fire muzzle anchor target grab pivot contact collision look ground nav save drop exit entry aim shoot raycast weak pressure exclamation interest snap mount hold max min per cost required needed total last old previous text ui label resting starting start current set breath bonus num number all of"));
        /// <summary>Yes-or-no things with a side that helps: what may be kept from happening, and what one can have.</summary>
        static Idea Switch(Field f, string[] w, bool foe, bool mine, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, double plain, string both, string[] cw)
        {
            if (f.Static && w.Length is > 1 and < 6 && w[0] is "debug" or "cheat" or "deactivate" && !Is(cw, noise) && !Is(w, W("log logs draw info message print gizmos line lines verbose assert break rects cvar editor destination")))
                return make("Left by the developers", Say(w[0] is "debug" or "cheat" ? w[1..] : w) + " is on", $"hold({at}, true)", "A switch from when the game was made.", f.Name, of, plain);
            if (Owned_(cw) && !Is(w, side) && !Is(w, W("achievement achievements tutorial seen shown played dead died killed defeated failed")) && (w.Contains("all") && w.Length is 2 or 3 && Is(w, W("map maps unlocked unlock"))))
                return make("Free and unlocked", Say(w), $"hold({at}, true)", "A switch the game itself has. It may be written into your save.", f.Name, of, plain + 1);
            if (w.Length > 6 || Is(w, W("was seen first after if once old last prev previous ui text icon sound anim animation event editor debug")))
                return null;
            bool no = Is(w, W("cannot cant no disable disabled ignore prevent block"));
            string on = $"hold({at}, true)", off = $"hold({at}, false)", why = "A switch the game itself has.";
            if (Is(w, W("spawn spawning spawns")) && Is(w, halt) && w.Length <= 4 && !Is(w, W("collision collisions while on protection")))
                return make("Enemies", "Nothing new appears", on, why, f.Name, of, plain + 2);
            if (Is(w, W("kill")) && Is(w, W("all everyone everything")) && w.Length <= 4 && !Is(w, W("achievement quest objective require required must ignore immune")))
                return make("Enemies", "Kill them all", on, why, f.Name, of, plain + 2);
            if (w.Contains("time") && Is(w, halt) && w.Length <= 4 && !Is(w, W("scale until timer allow cinematic")))
                return make("Time and rounds", "Time stands still", on, why, f.Name, of, plain + 1);
            if (foe)
                return null;
            if (Is(w, W("jumpscare jumpscares jumpscared")) && !no && w[0] is "can" or "enable" or "should" or "allow" or "has")
                return make("Stay alive", "No jumpscares", off, why, f.Name, of, plain + 1);
            if (w.Length is 2 or 3 && w.Contains("full") && w.Contains("auto") && (mine || Is(cw, W("weapon gun rifle pistol tool shooter"))))
                return make("Stronger", "Fires for as long as you hold it", on, why + both, f.Name, of, plain + 2);
            if (Is(w, W("fall falling")) && (Is(w, hurt) || no) || no && Is(w, W("stagger reactions knockback knockdown ragdoll stun flinch")))
                return make("Stay alive", no ? Say(w) : "No " + Say(w.Where(x => x is not ("has" or "take" or "takes" or "can" or "should" or "enable" or "enabled" or "use")).ToArray()).ToLowerInvariant(), no ? on : off, why + both, f.Name, of, plain + 2);
            if (w[0] is "should" or "can" or "use" or "enable" && Is(w, W("lower drain consume deplete lose decrease spend")) && (Is(w, store) || Is(w, health)))
                return make("Never run out", Say(w[1..].Where(x => !W("lower drain consume deplete lose decrease spend").Contains(x)).ToArray()) + " doesn't drain", off, why + both, f.Name, of, plain + 2);
            return (w.Length is > 1 and <= 4 || w.Length < 7 && w.Contains("unlocked")) && w[0] is "has" or "have" or "unlocked" && (mine && Is(w, gear) || Owned_(cw) && (w.Length < 4 || w.Contains("unlocked")) && !Is(w, side) && !Is(w, W("been save data met visited heard told entered finished completed changed any new pending error active seen loaded played trash initialized migrated selected notified used public corpse token"))) ? make("Free and unlocked", "You have " + string.Join(" ", w[1..]), on, why + " It may be written into your save.", f.Name, of, plain + (Is(w, gear) ? 1 : -1)) : null;
        }
        static readonly HashSet<string> suffered = W("taken received incoming suffered");
        /// <summary>Numbers that make the player stronger: how hard, how fast, how far.</summary>
        static Idea Strong(ClassInfo c, Field f, string[] w, bool mine, string[] cw, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, double plain)
        {
            if (w.Length > 5 || !mine && !Is(cw, carrier))
                return null;
            if (Is(w, store) && Is(w, W("usage consumption consume drain decay depletion")) && !Is(w, W("time delay reduction resist resistance")))
                return make("Never run out", "No " + Low(Say(w.Where(x => x is not ("mult" or "multiplier" or "rate" or "speed" or "factor" or "modifier")).ToArray())), $"hold({at}, 0)", $"{f.Name} stays 0: nothing is used up.", f.Name, of, plain + 2);
            if (Is(w, wobble) && !Is(w, W("time speed index")))
                return make("Stronger", "No " + string.Join(" ", w.Where(x => x is not ("current" or "max" or "min" or "base"))), $"hold({at}, 0)", $"{f.Name} stays 0: shots go where you aim.", f.Name, of, plain + 1);
            if (Is(w, price) && Is(w, W("mult multiplier")))
                return make("Free and unlocked", Say(w[..^1]) + " is 0", $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, plain);
            if (Is(w, wait) && !Is(w, W("reduction speed rate recovery")))
                return null; /* twice the wait helps nobody */
            if (Is(w, wait) && !wait.Contains(w[^1]) && Is(w, W("speed rate recovery reduction")) && !Is(w, W("max min time timer")) && !Is(w, passing.Except(W("down")).ToHashSet()))
                return make("Never run out", "Cooldowns end sooner", $"times({at}, 2)", $"{f.Name} is doubled. If it goes the wrong way in this game, 0.5 is the other one.", f.Name, of, plain + 2);
            if (w.Contains("time") && Is(w, W("shots shot attacks fire firing")) && Is(w, W("between per")) && !Is(w, W("next until last timer remaining left current since")) && w.Length <= 4)
                return make("Stronger", "Shoot faster", $"times({at}, 0.4)", $"{f.Name} is 0.4 times what it was: less time from one shot to the next.", f.Name, of, plain + 2);
            bool rate = w.Contains("rate") && Is(w, W("fire attack shot shoot")) || w.Contains("speed") && Is(w, W("attack fire reload cast shoot swing"));
            if (!rate && !Is(w, fight) || Is(w, passing) || Is(w, enemy))
                return null;
            if (!rate && w.All(x => x is "mult" or "multiplier" or "range" or "size" or "duration" or "radius" or "attack" or "strength" or "area") && w.Length == 1 && !mine && !Is(cw, W("stats stat attributes weapon")))
                return null;
            /* what you suffer isn't raised */
            if ((Is(w, suffered) || Is(cw, suffered)) && !Is(w, W("reduction reduce resist resistance dealt")))
                return Is(w, hurt) || Is(cw, hurt) && Is(w, W("mult multiplier modifier factor")) ? make("Stay alive", "Hits hurt less", $"times({at}, 0)", $"{f.Name} is 0. 0.5 would be half.", f.Name, of, plain + 1) : null;
            if (Is(w, W("fall from stuck flag cost cant penalty cull culling pupil eye eyes expression fade fadeout notification cutscene page deadzone preview montage alpha blend")))
                return null;
            return make("Stronger", "More " + Say(w).ToLowerInvariant(), $"times({at}, 2)", $"{f.Name} is doubled. Change the 2 to what you like.", f.Name, of, plain + (Is(w, W("damage crit critical")) || rate ? 2 : 0));
        }
    }

    public sealed partial class UnrealView
    {
        /// <summary>The object that carries a game's cheat functions. Finished games come without one: then it is made, as the engine itself does when cheats are allowed.</summary>
        public long Cheater(long cls)
        {
            long pc = U.Controller();
            if (pc == 0 && U.FindClass("PlayerController") is var pk and not 0)
                pc = U.Instances(pk, 8).FirstOrDefault(o => U.Obj(o, "Pawn") != 0);
            if (pc == 0)
                throw new InvalidOperationException("There is no player yet. Try again once you play.");
            long has = U.Obj(pc, "CheatManager");
            if (has != 0 && U.IsA(U.ClassOf(has), cls))
                return has;
            var spawn = Methods(U.FindClass("GameplayStatics")).FirstOrDefault(m => m.Name == "SpawnObject") ?? throw new NotSupportedException("This version of the engine can't make the object that cheats.");
            if (!long.TryParse(Invoke(spawn, 0, new[] { cls.ToString("X"), pc.ToString("X") }), NumberStyles.HexNumber, null, out var made) || !U.IsObject(made))
                throw new InvalidOperationException("The game didn't make the object that cheats.");
            p.Write(U.At(pc, "CheatManager"), made);
            if (Methods(cls).FirstOrDefault(m => m.Name == "ReceiveInitCheatManager") is { } init)
                Invoke(init, made, Array.Empty<string>());
            return made;
        }
    }

    public sealed partial class AiTools
    {
        /// <summary>Calls a function on whatever it belongs to: the class itself, the object that cheats, or every living object of its class. Answers how many that were.</summary>
        int Do(Jobs j, string full, IReadOnlyList<string> given)
        {
            if (E is OsirisView story)
                return Deed(story, full, given);
            if (given.Contains("every"))
            { // once for each entry of the list the function takes from
                var f = Method(full, given.Count);
                int at = given.ToList().IndexOf("every");
                var kind = E.Classes().FirstOrDefault(c => c.Name == f.Takes[at].type || c.Name == f.Takes[at].type.Replace('+', '.'));
                if (kind != null && f.Takes[at].kind == Kind.Pointer)
                {
                    if (E.Assets(kind.Id, 5000) is not { Count: > 0 } things)
                        throw new InvalidOperationException($"No {kind.Name} is loaded right now. Try again while you play.");
                    int gave = 0;
                    Exception no = null;
                    foreach (var x in things.DistinctBy(x => x.name))
                        try
                        {
                            gave += Do(j, full, given.Select((g, i) => i == at ? x.at.ToString("X") : g).ToList());
                        }
                        catch (Exception bad_) when (bad_ is InvalidOperationException or BadAddress) { no = bad_; }
                    return gave > 0 ? gave : throw no;
                }
                if (kind == null || E.Listed(kind.Id) is not { Count: > 0 } all)
                    throw new ArgumentException($"{f.Takes[at].type} is no list, so \"every\" says nothing here.");
                int called = 0;
                Exception last = null;
                foreach (var (v, name) in all.OrderBy(x => x.Key))
                {
                    if (Regex.IsMatch(name, "(?i)^(none|null|invalid|undefined|unknown|unset|count|max|num|length|total|all|any|random|test|end|size)$|^_|Count$|^Max[A-Z]|^Num[A-Z]"))
                        continue;
                    try
                    {
                        called += Do(j, full, given.Select((g, i) => i == at ? v.ToString(CultureInfo.InvariantCulture) : g).ToList());
                    }
                    catch (Exception x) when (x is InvalidOperationException or BadAddress) { last = x; }
                }
                return called > 0 ? called : throw last ?? new InvalidOperationException($"{full} did nothing.");
            }
            given = Named_(full, given);
            if (Reached(j, full) is { } there)
            {
                if (there.Count == 0)
                    throw new InvalidOperationException("Nothing is there right now. Try again while you play.");
                foreach (var (o, fn) in there)
                    E.Invoke(fn, o, given);
                return there.Count;
            }
            var e = E;
            var m = Method(full, given.Count);
            var u = e as UnrealView;
            var with = given.Select((g, i) => g != "you" || e is RedView || m.Takes[i].type is "System.String" or "StrProperty" ? g : u == null ? Only(j, m.Takes[i].type) : Your(u, m.Takes[i].type)).ToList();
            if (m.Static)
            {
                e.Invoke(m, 0, with);
                return 1;
            }
            var cls = full[..full.LastIndexOf('.')];
            var c = Class(cls);
            if (u != null && u.U.FindClass("CheatManager") is var root and not 0 && u.U.IsA(c.Id, root))
            {
                e.Invoke(m, u.Cheater(c.Id), with);
                return 1;
            }
            var native = e is UnityView ? e.Get(c.Id).Fields.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) : null;
            int done = 0;
            Exception bad = null;
            foreach (var o in j.Of(cls).Take(500))
                try
                {
                    if (native != null && G.ReadPtr(o + native.Offset) == 0)
                        continue;
                    e.Invoke(m, o, with);
                    done++;
                }
                catch (Exception x) when (x is InvalidOperationException or BadAddress) { bad = x; }
            return done > 0 ? done : throw bad ?? new InvalidOperationException($"No {c.Name} exists right now. Try again while you play.");
        }
        /// <summary>Things by the name their makers gave them, as the objects that have those names: act("Inventory.AddItem", "Sword", 1).</summary>
        IReadOnlyList<string> Named_(string full, IReadOnlyList<string> given)
        {
            GameMethod m;
            try
            {
                m = Method(full, given.Count);
            }
            catch (ArgumentException) { return given; }
            return Worded(m, given);
        }
        /// <summary>The words a value of this type can be, when the game's makers gave it a list. Null otherwise.</summary>
        internal IReadOnlyDictionary<long, string> WordsOf(string type) => type != null && E is UnityView or NetView && ClassOf(type) is { Parent: "Enum" or "System.Enum" } names && E.Listed(names.Id) is { Count: > 0 } l ? l : null;
        /// <summary>What a call is given, in the game's own terms: a word from a list becomes its number, the name of a thing its address.</summary>
        internal IReadOnlyList<string> Worded(GameMethod m, IReadOnlyList<string> given)
        {
            var u = E as UnityView;
            if (E is not (UnityView or NetView) || m.Takes.Count != given.Count || given.All(g => g is "you" or "null" or "true" or "false" || double.TryParse(g, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
                return given;
            return given.Select((g, i) =>
            {
                g = g.Trim();
                if (m.Takes[i] is { kind: not Kind.Pointer, name: var called } && !double.TryParse(g, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && WordsOf(m.Takes[i].type) is { } words)
                    return words.Where(x => x.Value.Equals(g, StringComparison.OrdinalIgnoreCase)).Select(x => (long?)x.Key).FirstOrDefault()?.ToString(CultureInfo.InvariantCulture) ?? throw new ArgumentException($"\"{g}\" doesn't fit {called}. It can be {string.Join(", ", words.Values.OrderByDescending(x => x.Contains(g, StringComparison.OrdinalIgnoreCase)).Take(30))}{(words.Count > 30 ? $" and {words.Count - 30} more: class name={m.Takes[i].type} lists them" : "")}.");
                if (m.Takes[i] is not { kind: Kind.Pointer, type: { } type } || u == null || type == "System.String" || g is "you" or "null" || long.TryParse(g, NumberStyles.HexNumber, null, out var at) && u.ClassAt(at) != 0 || ClassOf(type) is not { } c || u.Assets(c.Id, 5000) is not { } all)
                    return g;
                var hit = all.Where(x => x.name.Equals(g, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hit.Count > 0)
                    return hit[0].at.ToString("X");
                var near = all.Select(x => x.name).Distinct().OrderByDescending(x => x.Contains(g, StringComparison.OrdinalIgnoreCase)).ThenBy(x => x).ToList();
                throw new ArgumentException(near.Count == 0 ? $"No {type} is loaded right now. Try again while you play." : $"No {type} is called {g}. There are: {string.Join(", ", near.Take(40))}{(near.Count > 40 ? $" and {near.Count - 40} more" : "")}.");
            }).ToList();
        }
        /// <summary>A function of something an object holds, like Level.goldRef.Increase: whatever is there, for each living Level. Null when what stands before the function is a class.</summary>
        List<(long, GameMethod)> Reached(Jobs j, string full)
        {
            int end = full.LastIndexOf('.');
            if (end <= 0 || ClassOf(full[..end]) != null)
                return null;
            ClassInfo c = null;
            int cut = end;
            while (c == null && (cut = full.LastIndexOf('.', cut - 1)) > 0)
                c = ClassOf(full[..cut]);
            if (c == null)
                return null;
            var parts = full[(cut + 1)..end].Split('.');
            var fn = full[(end + 1)..];
            var o = new List<(long, GameMethod)>();
            var seen = new HashSet<long>();
            foreach (var one in j.Of(c.Name).Take(500))
                try
                {
                    var (at, _) = Walk(one, null, parts);
                    long it = G.ReadPtr(at);
                    if (it == 0 || !seen.Add(it) || E.Get(E.ClassAt(it)) is not { } k)
                        continue;
                    o.Add((it, Method(k.Name + "." + fn)));
                }
                catch (BadAddress) { }
            return o;
        }
        /// <summary>In other engines you are known only while you are the only one of your kind.</summary>
        string Only(Jobs j, string type) => j.Of(type) is { Count: 1 } l ? l[0].ToString("X") : throw new InvalidOperationException($"There is no way to tell which {type} is you.");
        static string Your(UnrealView u, string type)
        {
            type = type.Split('.', '/')[^1];
            long body = u.Me(), pc = u.U.Controller(), k = u.U.FindClass(type);
            foreach (var o in new[] { pc, body })
                if (o != 0 && (k == 0 || u.U.IsA(u.U.ClassOf(o), k)))
                    return o.ToString("X");
            throw new InvalidOperationException("There is no player yet. Try again once you play.");
        }
        void DeedWords(Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            string Name(Moon.CallbackArguments a) => a.Count > 0 && a[0].Type == Moon.DataType.String ? a[0].String : throw new ArgumentException("The function is missing, like \"Player.AddGold\".");
            List<string> Rest(Moon.CallbackArguments a) => Enumerable.Range(1, a.Count - 1).Select(i => Plain(a[i])).ToList();
            fn("act", a => { int n = Do(j, Name(a), Rest(a)); j.Proof.Did(n); return Moon.DynValue.NewNumber(n); });
            fn("mode", a => { var n = Name(a); j.Proof.Did(Do(j, n, new[] { "true" })); j.Restore(() => { try { Do(j, n, new[] { "false" }); } catch (Exception x) when (Known(x)) { Log.Write($"mode {n}: {x.Message}"); } }); j.Each(() => { }); return Moon.DynValue.Nil; });
        }
    }
}
