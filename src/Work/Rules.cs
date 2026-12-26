using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    /// <summary>What no list of words knows: things a game invented itself, told by how its own code treats them, and the tables its makers keep the rules in.</summary>
    public static partial class Cheats
    {
        static readonly HashSet<string> table = W("config configuration settings setting balance balancing rules constants tweakables tuning tunables globals gamesettings"), outside = W("graphics graphic audio sound video input controls control ui hud camera render rendering renderer quality display language localization editor build log logging network net photon steam server client platform plugin runtime shader light lighting post volume pool pooling analytics animation anim save cloud debug test animator physics navmesh path cinemachine text font screen window player_input rumble vibration accessibility addressables asset assets ads ad import export terrain occlusion streaming"),
            harmful = W("heat danger threat alert weight load noise stress suspicion anger hatred pollution rust dirt decay hazard aggro notoriety infamy crime detection"), more = W("add give gain earn grant increase obtain receive award refund"), less = W("spend remove use consume lose decrease subtract reduce pay deduct drain take"),
            plain_ = W("item items component components child children listener listeners force torque time frame frames event events index id ids offset position rotation velocity layer line lines row column node nodes object objects element elements entry entries data key bone vertex edge path state status effect effects modifier modifiers buff buffs reference ref references count value amount number size length width height scale alpha opacity volume progress page pages step steps speed delay priority weight usage requirement request requests order callback instance instances target targets sprite color handle texture mesh light camera score_text buffer bytes byte memory player players enemy enemies unit units actor actors user users"),
            /* what a rule is about when it is one of the game's, not of its engine */ ruled = W("carry population upgrade upgrades slots inventory backpack stack stock storage job jobs order orders car cars garage tower towers card cards deck hand draw relic relics charm charms perk perks building buildings village villager villagers worker workers house houses town towns city addon addons resource resources capacity crew squad companion companions follower followers pet pets travel repair repairs barn barns loot reward rewards harvest crop crops farm cultivation reproduction birthday hatch hatching egg eggs incubation hunger eat eating food thirst disease dispatch work research craft crafting construction construct credits lives retries revive revives gold money cash coins coin gems xp exp experience dodge dash jump jumps stamina energy mana ammo fuel health armor shield reroll rerolls skill skills talent talents hire training popups wheels wheel tax taxes penalty rail rails bridge tunnel respawn tickets heresy"),
            /* looks, sounds and places in a list also go up and down */ shown_ = W("red green blue alpha hue pitch saturation brightness contrast intensity lights light fog ambient zoom facing pose phase version station channel subtitles weapon zone stage difficulty tab view camera page animation music song track skin outfit language quality resolution gear lane floor room wave step sort filter selection cursor"),
            plague = W("disease diseases sickness war wars disaster disasters heretic heretics plague raid raids invasion earthquake flood storm tornado meteor breakdown malfunction accident infection infestation riot strike theft robbery bankruptcy ambush curse haunting jumpscare");

        /// <summary>A number the game's own code adds to and takes from, whatever it calls it: AddUmami, SpendUmami and a field umami.</summary>
        static IEnumerable<(ClassInfo c, Field f, string[] w, GameMethod add, GameMethod take)> Coined(IEngine e, IEnumerable<(ClassInfo c, string name, bool code)> names)
        {
            string[] Noun(string[] w) => w[1..].Where(x => x is not ("to" or "from" or "player" or "amount" or "current" or "the" or "all" or "some" or "server" or "rpc")).ToArray();
            foreach (var g in names.GroupBy(x => x.c.Id))
            {
                var c = g.First().c;
                if (Tools.IsMatch(c.Name ?? "") || c.Name == null || c.Name.Contains('<') || c.Name.Contains('`') || Is(Words(Last(c.Name)), noise))
                    continue;
                var verbs = new Dictionary<string, (bool up, bool down)>();
                foreach (var x in g)
                    if (x.code && Words(x.name) is { Length: > 1 and < 5 } w && (more.Contains(w[0]) || less.Contains(w[0]) || w[0] is "change" or "modify" or "adjust") && Noun(w) is { Length: > 0 and < 3 } n && !Is(n, plain_) && !Is(n, shown_))
                    {
                        var k = string.Join(" ", n);
                        var had = verbs.GetValueOrDefault(k);
                        bool both = w[0] is "change" or "modify" or "adjust";
                        verbs[k] = (had.up || both || more.Contains(w[0]), had.down || both || less.Contains(w[0]));
                    }
                var nouns = verbs.Where(x => x.Value.up && x.Value.down).Select(x => x.Key).ToHashSet();
                if (nouns.Count == 0 || !g.Any(x => !x.code && nouns.Contains(string.Join(" ", Own(Words(x.name))))))
                    continue;
                var fs = e.Get(c.Id)?.Fields;
                if (fs == null)
                    continue;
                List<GameMethod> ms = null;
                foreach (var f in fs)
                {
                    if (!Counts(f.Kind) || f.Names != 0 || f.Name == null || f.Static && f.At == 0)
                        continue;
                    var w = Own(Words(f.Name));
                    var k = string.Join(" ", w);
                    if (!nouns.Remove(k))
                        continue;
                    ms ??= e.Methods(c.Id);
                    GameMethod By(HashSet<string> verbs) => ms.FirstOrDefault(m => !m.Generic && Words(m.Name) is { Length: > 1 } y && (verbs.Contains(y[0]) || y[0] is "change" or "modify" or "adjust") && string.Join(" ", Noun(y)) == k && m.Takes.Count is > 0 and < 3 && Counts(m.Takes[0].kind));
                    if (By(more) is { } add && (By(less) is { } drop && drop != add || f.Kind is Kind.Float or Kind.Double))
                        yield return (c, f, w, add, By(less));
                }
            }
        }
        /// <summary>What a number is about, without the words that only say it is one.</summary>
        static string[] Own(string[] w) => w.Where(x => x is not ("current" or "cur" or "amount" or "value" or "total" or "num" or "count" or "internal" or "left" or "remaining")).ToArray();

        /// <summary>The table a game's rules are written in: how many are allowed, what things cost, how long they take.</summary>
        static bool Tabled(string[] cw) => Is(cw, table) && !Is(cw, outside) && cw.Length < 5;
        /// <summary>The rates of a world, as survival games let its owner set them: ExpRate, PlayerDamageRateDefense, StaminaDecreaseRate.</summary>
        static Idea Rate(Field f, string[] w, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, string name)
        {
            if (f.Kind is not (Kind.Float or Kind.Double) || f.Names != 0 || w.Length is < 2 or > 6 || !Is(w, W("rate multiplier mult")) || Is(w, W("frame frames sample tick refresh update net send bit baud burst fire fall gravity camera look mouse turn anim animation blend lerp fade particle emission sound pitch poll polling scan physics lod ui text stream server client damping friction")))
                return null;
            bool theirs = Is(Words(Last(name)), enemy), at_ = false;
            for (int i = 0; i + 1 < w.Length; i++)
                at_ |= w[i] == "to" && w[i + 1] is "player" or "players";
            var rest = Low(Say(w.Where(x => x is not ("rate" or "multiplier" or "mult" or "increase" or "attack" or "defense" or "defence")).ToArray()));
            string kept = $"One of the rates in {name}. Some games read them only when the world is loaded.";
            Idea Times(string group, string title, string by) => make(group, title, $"times({at}, {by})", kept + " Change the number to what you like.", f.Name, of, 2);
            bool foe = Is(w, enemy);
            if (Is(w, W("durability deterioration decay")))
                return make("Never run out", "No " + rest, $"hold({at}, 0)", kept, f.Name, of, 2);
            if (w.Contains("weight") && w.Length > 2 && !Is(w, W("carry max limit capacity threshold alert over")))
                return make("Stronger", "Weighs nothing: " + rest, $"hold({at}, 0)", kept, f.Name, of, 1);
            if (w.Contains("damage"))
                return theirs ? null : at_ ? make("Stay alive", "Nothing: " + rest, $"hold({at}, 0)", kept + " 0.5 would be half.", f.Name, of, 2) : Is(w, W("defense defence taken received incoming resist resistance")) ? foe ? Times("Enemies", "Enemies take more: " + rest, "5") : make("Stay alive", "Takes no " + rest, $"hold({at}, 0)", kept + " 0.5 would be half.", f.Name, of, 2) : foe ? make("Stay alive", "They do no " + rest, $"hold({at}, 0)", kept, f.Name, of, 2) : Times("Stronger", "More " + rest, "5");
            if (Is(w, W("decrease drain consumption consume cost hunger thirst decay deterioration loss penalty")))
                return make("Never run out", "No " + rest, $"hold({at}, 0)", kept, f.Name, of, 2);
            if ((foe || Is(w, W("spawn"))) && !Is(w, W("drop loot reward money gold exp xp")))
                return Times("Enemies", "Fewer: " + rest, "0.2");
            if (Is(w, W("exp xp experience money gold loot drop capture catch tame taming harvest harvesting gather gathering collection reward yield")))
                return Times("Money and experience", "More " + rest, "5");
            return theirs ? null : Is(w, W("time day night speed")) ? Is(w, W("day night time")) ? Times("Time and rounds", "Slower: " + rest, "0.2") : Times("Movement", "Faster: " + rest, "2") : Is(w, W("regen regene regeneration recovery heal healing hp health stamina weight work craft crafting build building")) ? Times("Stronger", "More " + rest, "3") : null;
        }
        /// <summary>The structure a field sits in, inside its object: OptionWorldSettings of OptionWorldSettings.ExpRate.</summary>
        static string Section(string field) => field.LastIndexOf('.') is > 0 and var i ? field[..i] : null;
        static Idea Rule(Field f, string[] w, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, string name)
        {
            if (Rate(f, w, at, make, of, name) is { } rate)
                return rate;
            if (w.Length is < 2 or > 6 || f.Name.StartsWith("k_") || !Is(w, ruled) || Is(w, W("frame frames sample metrics async cutscene enemy enemies hud recover freeze message narrative achievement achievements leaderboard ui text color colour icon anim animation sound camera fov screen button menu tooltip popup_text debug version id index seed port url editor fade alpha font layer mask log audio volume sensitivity")) || f.Names != 0)
                return null;
            string kept = $"One of the rules in {name}. Some games read them only when a level starts.";
            if (Truth(f))
            {
                if (Is(w, W("cost costs price tax fee penalty")))
                    return make("Free and unlocked", "No " + Low(Say(w.Where(x => x is not ("have" or "has" or "enable" or "enabled" or "use" or "is" or "with")).ToArray())), $"hold({at}, false)", kept, f.Name, of, 1);
                return w[0] is "can" or "allow" or "allowed" or "unrealistic" or "disable" or "free" or "unlimited" or "infinite" ? make("Left by the developers", Say(w) + ": you decide", $"hold({at}, {(w[0] is "can" && !Is(w, gear) && !Is(w, move) ? "false" : "true")})", kept + " True or false: change it to what you like.", f.Name, of, -1) : null;
            }
            if (!Counts(f.Kind))
                return null;
            var rest = w.Where(x => !most.Contains(x) && x is not ("base" or "default" or "of" or "in" or "amount" or "number" or "count" or "per")).ToArray();
            if (rest.Length == 0)
                return null;
            if (Is(w, W("cost costs price tax taxes fee penalty upkeep maintenance")))
                return make("Free and unlocked", "No " + Low(Say(rest)), $"hold({at}, 0)", kept, f.Name, of, 1);
            if (w[^1] is "delay" or "duration" or "time" or "interval" or "cooldown" && !Is(w, W("max min limit slow day night buff effect life")))
                return make("Time and rounds", "Sooner: " + Low(Say(rest.Where(x => x is not ("delay" or "duration" or "time" or "interval")).ToArray())), $"times({at}, 0.3)", kept + " 0.3 is about a third of the wait. If it goes the wrong way in this game, 3 is the other one.", f.Name, of, 0);
            if (Is(w, W("max maximum limit cap slots capacity")) && !Is(w, W("angle distance range speed height size radius fps enemy enemies monsters mobs depth force acceleration retries retry")))
                return make("Free and unlocked", "Higher limit: " + Low(Say(rest)), $"times({at}, 3)", kept, f.Name, of, 0);
            if (Is(w, W("carry chance bonus reward gain earned credits lives slots cards")) && !Is(w, W("enemy enemies")))
                return make("Stronger", "More " + Low(Say(rest)), $"times({at}, 2)", kept + " Doubled: change the 2 to what you like.", f.Name, of, 0);
            return null;
        }

        /// <summary>Numbers and switches that mean the same in every game, though they are neither health nor money.</summary>
        static Idea Common(IEngine e, Field f, string[] w, string[] cw, bool foe, bool mine, bool door, string at, List<Field> fs, Func<string, string, string, string, string, string, double, Idea> make, string of, string name)
        {
            if (f.Names != 0 && !foe && Choice(w, cw, mine))
            {
                var l = Listing(e, f.Names);
                var one = l.FirstOrDefault(x => Is(Words(x), W("easy easiest story casual beginner relaxed peaceful"))) ?? l.FirstOrDefault(x => !Is(Words(x), W("none default invalid unknown max count length num null undefined")));
                var pick = make("Free and unlocked", "Choose: " + Low(Say(w)), $"hold({at}, {(one != null ? Q(one) : "0")})", $"{f.Name} stays what you write here" + (l.Count > 0 ? ". It can be: " + Choices(e, f.Names) + "." : "."), f.Name, of, 0);
                if (one != null)
                    pick.Options = l;
                return pick;
            }
            if (f.Names != 0 || w.Length == 0)
                return null;
            double plain = -0.6 * w.Length;
            if (Truth(f))
            {
                if (door && w.Length < 7 && !Is(w, told_) && Use(w) is > 0 and var use && !Is(w, W("mute sound sounds music display fit layout load smoothing leaderboard timer grid rect text rotation achievement award log initialized initialised loaded ready visible open opened shown active enabled is was subscribed created loading dirty selected focused")))
                    return make("Left by the developers", Say(w) + " is on", $"hold({at}, true)", "A switch from when the game was made.", f.Name, of, use);
                if (!foe && w.All(x => x is "is" or "invisible" or "player" or "stay") && w.Contains("invisible") && (mine || door || Is(cw, W("stealth status overworld combatant"))))
                    return make("Enemies", "You are invisible", $"hold({at}, true)", $"{f.Name} stays on. In some games you are only not drawn any more.", f.Name, of, 2);
                if (!foe && Is(w, W("grounded")) && w.All(x => x is "grounded" or "is" or "on" or "player" or "m") && Walks(cw, mine))
                    return make("Movement", "The game thinks you stand on the ground", $"hold({at}, true)", $"{f.Name} stays on, so you can jump again in the air. You may look odd while you fall.", f.Name, of, plain);
                if (!foe && w.Length < 4 && w[^1] == "locked" && w.All(x => x is "is" or "locked" or "door" or "key" or "currently" or "still") && Is(cw, W("door doors lock gate drawer chest container interactable openable crate safe cabinet hatch elevator")))
                    return make("Free and unlocked", "Nothing is locked", $"hold({at}, false)", $"{f.Name} of every {name} stays off.", f.Name, of, plain + 3);
                if (!foe && w.Length is > 2 and < 7 && w[0] is "did" or "has" or "have" or "already" or "used" or "was" && (w[^1] == "today" || w[^2] == "this" && w[^1] is "day" or "turn" or "round" or "run" or "wave" or "night") && !Is(w, W("seen shown show ui tutorial damage damaged hit died dead logged login connected message greeted")))
                    return make("Free and unlocked", "Again and again: " + Low(Say(w.Where(x => x is not ("did" or "has" or "have" or "already" or "was" or "been" or "today" or "this" or "day" or "turn" or "round" or "run" or "wave" or "night")).ToArray())), $"hold({at}, false)", $"{f.Name} stays off, so the game lets you do it once more.", f.Name, of, 2);
                if (!foe && w.Length < 4 && w[^1] is "ethereal" or "intangible" or "incorporeal" or "piercing" && (mine || Is(cw, W("upgrade upgrades weapon projectile ball bullet stats modifier modifiers"))))
                    return make("Stronger", Say(w.Where(x => x != "is").ToArray()) + ": goes through things", $"hold({at}, true)", $"{f.Name} stays on.", f.Name, of, 1);
                if (f.Static && w.Length is > 1 and < 6 && (w[0] is "deactivate" or "disable" or "ignore" or "skip" && w[^1] != "cvar" && Is(w, W("mechanics light darkness fog damage death collision collisions enemy enemies ai limit limits cost costs cooldown cooldowns spawn spawns gravity hunger thirst timer timers intro cutscene cutscenes unlock unlocks requirements")) || w[^1] is "activated" && (Is(w, move) || Is(w, gear) || w.Contains("dash"))) && !Is(cw, noise))
                    return make("Left by the developers", Say(w) + ": you decide", $"hold({at}, true)", "A switch the whole game shares. True or false: change it to what you like.", f.Name, of, 0);
                if (!foe && w.Length is > 2 and < 6 && w[0] == "kill" && w[1] is "if" or "on" or "when")
                    return make("Stay alive", "You survive: " + Low(Say(w[2..])), $"hold({at}, false)", $"{f.Name} stays off.", f.Name, of, 2);
                if (!foe && Is(cw, W("fall fallen falling")) && w.Contains("damage") && w.Length < 4)
                    return make("Stay alive", "No fall damage", $"hold({at}, false)", $"{f.Name} of every {name} stays off.", f.Name, of, 4);
                if (!foe && w[^1] == "locked" && w.Length < 4 && mine && Is(w, W("status statuses affliction afflictions")))
                    return make("Stay alive", "Nothing ails you any more", $"hold({at}, true)", $"{f.Name} stays on: what you have now stays as it is, good and bad.", f.Name, of, 3);
                if (w[0] == "pause" && w.Length < 5 && Is(w, arrive) && !Is(cw, noise))
                    return make("Time and rounds", "Paused: " + Low(Say(w[1..])), $"hold({at}, true)", $"{f.Name} stays on.", f.Name, of, 3);
                if (w[0] is "record" or "track" or "count" && w[^1] == "time" && w.Contains("play") && w.Length < 5)
                    return make("Time and rounds", "Your play time stands still", $"hold({at}, false)", $"{f.Name} stays off.", f.Name, of, 2);
                if (Autos(w) && !Is(cw, noise))
                    return make("Free and unlocked", Say(w), $"hold({at}, true)", $"{f.Name} stays on.", f.Name, of, 1);
                return null;
            }
            if (!Counts(f.Kind) || foe)
                return null;
            bool whole = f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16;
            if (Autos(w) && whole && (mine || Is(cw, W("data save state upgrades stats"))) && !Is(cw, noise))
                return make("Free and unlocked", Say(w), $"hold({at}, 1)", $"{f.Name} stays 1, which means yes.", f.Name, of, 1);
            if (w.Length < 6 && (w[^1] == "age" && Is(w, W("death die max maximum")) || w[^1] is "lifespan" or "lifetime" && Is(w, W("max maximum natural")) || w.Contains("life") && w[^1] is "span" or "expectancy") && !Is(w, W("projectile bullet particle effect corpse")) && Is(cw, W("human villager citizen person people creature animal pet configuration config settings worker unit population colonist family")))
                return make("Stay alive", "Nobody dies of old age", $"times({at}, 100)", $"{f.Name} is a hundred times as much.", f.Name, of, 2);
            if (mine && w.Length is 3 or 4 && w[^2] == "time" && w[^1] is "max" or "min" && w[^3] is "charge" or "charging" or "cast" or "draw" or "aim" || mine && w.Length is 2 or 3 && w[^1] == "time" && w[^2] is "charge" or "charging" && w[0] is not ("max" or "min" or "current" or "last"))
                return make("Stronger", "Faster: " + Low(Say(w.Where(x => x is not ("time" or "max" or "min")).ToArray())), $"times({at}, 0.3)", $"{f.Name} is about a third of what it was.", f.Name, of, 1);
            if (whole && w.Length is 2 or 3 && Is(cw, W("game level mission session gameplay match run round")) && !Is(cw, noise) && !Is(w, enemy) && !Is(w, passing) && (w[0] is "delivered" or "collected" or "rescued" or "completed" or "solved" or "crashed" or "lost" or "missed" or "failed" || w[^1] is "delivered" or "collected" or "rescued" or "completed" or "solved" or "crashed" or "lost" or "missed" or "failed"))
                return Is(w, W("crashed lost missed failed")) ? make("Time and rounds", "None: " + Low(Say(w)), $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, 1) : make("Money and experience", "Count one more: " + Low(Say(w)), $"add({at}, 1)", "One more, each time you press it.", f.Name, of, 1);
            if (whole && w is ["kill" or "kills"] or ["kill", "count" or "counter"] or ["total" or "current", "kills"] && !Is(cw, noise) && (mine || Is(cw, W("game gameplay stats statistics controller run quest manager score session match level data save skills trial"))))
                return make("Money and experience", "Count more kills", $"add({at}, 10)", "Ten more, each time you press it.", f.Name, of, 0);
            if (w.Length > 1 && w[^1] == "heal" && !Is(w, most) && fs.FirstOrDefault(x => x != f && x.Kind == f.Kind && Words(x.Name) is var y && y.Length == w.Length + 1 && y.Contains("max") && y.Where(z => z != "max").SequenceEqual(w)) is { } most__)
                return make("Stay alive", "Health stays full", $"hold({at}, {Q(most__.Name)})", $"{f.Name} is filled up to {most__.Name}.", f.Name, of, 4);
            if (mine && !f.Static && w.Length is 2 or 3 && w[^1] == "cost" && !Is(w, most) && !Is(w, health))
                return make("Free and unlocked", "Costs nothing: " + Low(Say(w[..^1])), $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, 0);
            if (f.Static && w.Length is > 1 and < 7 && w[0] is "cost" or "price")
                return make("Free and unlocked", "Costs nothing: " + Low(Say(w[1..])), $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, 0);
            if (whole && w is ["base" or "max" or "maximum" or "bonus", "stock" or "charges" or "uses"] && Is(cw, W("skill ability equipment spell item")))
                return make("Stronger", "One more use before you wait", $"add({at}, 1)", "One more, each time you press it.", f.Name, of, 2);
            if (mine && f.Kind is Kind.Float or Kind.Double && w.Length is 2 or 3 && w[^1] == "level" && Is(w[..^1], W("fuel battery oxygen water charge energy power petrol gas")))
                return make("Never run out", Say(w[..^1]) + " never runs out", $"hold({at})", $"{f.Name} may rise, but never goes down.", f.Name, of, 3);
            if (w is ["gravity"] && f.Kind is Kind.Float or Kind.Double && Is(cw, W("physics world gravity environment settings manager")) && !Is(cw, noise))
                return make("Movement", "Everything falls slowly", $"times({at}, 0.4)", $"{f.Name} is 0.4 times what it was. 0 is no weight at all.", f.Name, of, 3);
            if (mine && w.Contains("fov") && w.Length is > 1 and < 6 && Is(w, W("zoom zoomed aim scope ads")) && !Is(w, W("speed time lerp smooth multiplier current last")))
                return make("Movement", "Zoom in closer", $"times({at}, 0.5)", $"{f.Name} is half of what it was: things look twice as near.", f.Name, of, 2);
            if (w is ["since", "fallen" or "ragdoll" or "knocked" or "stunned", ..] && f.Kind is Kind.Float or Kind.Double)
                return make("Stay alive", "Never knocked down", $"hold({at}, 10)", $"{f.Name} stays 10: the game thinks the last fall was long ago.", f.Name, of, 3);
            if (w.Length is 2 or 3 && w[^1] is "strength" or "force" or "power" or "magnitude" or "velocity" or "impulse" && w[0] is not ("max" or "min") && Is(w, W("grab grip hold carry throw punch kick push pull lift")) && !Is(w, enemy) && !Is(cw, W("ui view camera animation projectile")))
                return make("Stronger", "Stronger: " + Low(Say(w[..^1])), $"times({at}, 3)", $"{f.Name} is three times as much.", f.Name, of, 1);
            if (w is ["force", "multiplier"] && Is(cw, W("punch kick throw push swing hit")) && !Is(cw, noise))
                return make("Stronger", "Stronger: " + Low(Say(cw.Where(x => x != "force").ToArray())), $"times({at}, 3)", $"{f.Name} of {name} is three times as much.", f.Name, of, 2);
            if (w.Length is 2 or 3 && w[0] is "num" or "number" or "extra" or "bonus" or "additional" or "starting" && whole && (mine || Is(cw, W("upgrade upgrades loadout modifiers"))) && Is(w[1..], W("followers follower minions minion pets pet summons clones drones turrets allies projectiles bullets balls shots targets chains strikes hits swords orbs_ missiles arrows")) && !Is(w, W("index id type max")))
                return make("Stronger", "More " + Low(Say(w[1..])), $"add({at}, 1)", "One more, each time you press it.", f.Name, of, 1);
            if (w.Contains("cure") && w.Length < 5 && Is(w, W("complete percent progress research")) && !w.Contains("allocation"))
                return make("Enemies", "The cure makes no progress", $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, 3);
            if (mine && w is ["item" or "reuse", "time" or "timer"] or ["item" or "use" or "attack" or "reuse" or "swing", "delay"])
                return make("Stronger", "Use it again at once", $"hold({at}, 0)", $"{f.Name} stays 0: no waiting between two uses.", f.Name, of, 2);
            if (w is ["cure", "requirements" or "requirement" or "cost"])
                return make("Enemies", "The cure takes ten times as long", $"times({at}, 10)", $"{f.Name} is ten times as much.", f.Name, of, 3);
            if (whole && w[0] == "max" && w.Length is 3 or 4 && w[^1] is "amount" or "count" or "number" && Is(cw, W("game controller manager settings rules config configuration movement builder inventory player")) && Is(w, W("terrain water land tile tiles building buildings tower towers unit units villager villagers worker workers hit hits stroke strokes shot shots try tries attempt attempts item items trap traps turret turrets plant plants animal animals pet pets block blocks car cars house houses room rooms")) && !Is(w, enemy) && !Is(w, W("pool spawn per player players frame audio log ray raycast")))
                return make("Free and unlocked", "Higher limit: " + Low(Say(w[1..^1])), $"times({at}, 10)", $"{f.Name} is ten times as high. Very many of them can make the game slow.", f.Name, of, 1);
            if (whole && w.Length < 4 && (Is(w, W("stroke strokes")) && w.All(x => x is "stroke" or "strokes" or "count" or "counter" or "number" or "num" or "current" or "total" or "taken") || w[^1] is "counter" or "count" && w[0] is "hit" or "shot" or "mistake" or "mistakes" or "fail" or "error" or "attempt" or "try" && Is(cw, W("user player ball course hole golf"))))
                return make("Time and rounds", Say(w) + " stands still", $"hold({at})", $"{f.Name} stays what it is.", f.Name, of, 2);
            if (w is ["freecam" or "freecamera", "time" or "timer" or "duration"] or ["free", "cam" or "camera", "time" or "timer" or "duration"])
                return make("Never run out", "The free camera never runs out", $"hold({at})", $"{f.Name} may rise, but never runs down.", f.Name, of, 3);
            if (w.Length is 2 or 3 && w[^1] is "percentage" or "percent" or "intensity" or "impulse" or "power" && Is(w, W("splash knockback penetration pierce lifesteal stun slow_")) && !Is(cw, noise))
                return make("Stronger", "More " + Low(Say(w)), $"times({at}, 2)", $"{f.Name} is doubled.", f.Name, of, 0);
            if (Is(cw, W("day daytime clock sun weather calendar daynight")) && w.Contains("time") && Is(w, W("speed scale rate multiplier")) && w.Length < 5 && !Is(cw, noise))
                return make("Time and rounds", "The time of day stands still", $"hold({at}, 0)", $"{f.Name} stays 0. 3 would make the days pass three times as fast.", f.Name, of, 2);
            if (Is(w, W("since last")) && Is(w, W("grounded ground")) && !w.Contains("under") && w.Length < 5 && Walks(cw, mine) && f.Kind is Kind.Float or Kind.Double && w.Contains("since"))
                return make("Movement", "Jump again in the air", $"hold({at}, 0)", $"{f.Name} stays 0: the game thinks you have just left the ground.", f.Name, of, 3);
            if (w.Length is 2 or 3 && w[^1] is "left" or "remaining" or "available" && w[^2] is { Length: > 3 } many && many[^1] == 's' && many[^2] != 's' && !Is(w, enemy) && !Is(w, W("ladders concurrent waves seconds minutes days ticks frames lines bosses targets tiles steps bytes points hands_ blocks legs arms wheels")) && !Is(cw, noise) && f.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64 or Kind.Float or Kind.Double)
                return make("Never run out", Say(w[..^1]) + " never run out", $"hold({at})", $"{f.Name} may rise, but what is used comes back.", f.Name, of, 1);
            if (w.Length is 2 or 3 && w.Contains("respawn") && (mine || Is(cw, W("player match mode rules")) && !Is(cw, noise)) && Is(w, W("timer time delay countdown cooldown")) && !Is(cw, W("item pickup spawner weapon chest resource node tree plant prop vehicle")))
                return make("Stay alive", "Come back at once", $"hold({at}, 0)", $"{f.Name} stays 0: no waiting after you die.", f.Name, of, 2);
            if (Is(cw, W("item weapon gun tool")) && w is ["use", "time"] or ["use", "animation"] or ["attack", "time"] or ["swing", "time"] or ["use", "duration"] or ["attack", "duration"])
                return make("Stronger", "Use it faster", $"times({at}, 0.4)", $"{f.Name} is 0.4 times what it was. Whoever holds one is faster.", f.Name, of, 2);
            if (w is ["cps" or "gps" or "income"] || w.Length < 5 && w.Contains("per") && w[^1] is "second" or "sec" or "minute" or "click" or "tap" or "ps" && (Is(w, money) || Is(w, store) || Is(w, health) || Is(w, W("click tap output production generation regen recharge charge"))) && !Is(w, W("frames ticks bytes bits rounds damage max samples events requests messages calls packets units pixels degrees rotation rotations spawn spawns poison reduction cold heat hunger thirst angles angle updates status noise sound spin particles meters characters letters words words_ cost drain loss decay")))
                return make("Money and experience", "Twice as much " + Low(Say(w)), $"times({at}, 2)", $"{f.Name} is doubled. Some games work it out anew all the time.", f.Name, of, 2);
            if (w is ["timer"] && Is(cw, W("mode match round wave stage")) && !Is(cw, noise))
                return make("Time and rounds", "The clock stands still", $"hold({at})", $"{f.Name} may rise, but never runs down.", f.Name, of, 1);
            if (w.Length < 4 && w.Any(x => x is "wave" or "round" or "day" or "ante" or "floor") && w.All(x => x is "wave" or "round" or "day" or "ante" or "floor" or "current" or "number" or "num" or "counter" or "count" or "cur") && f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16 && !Is(cw, noise) && (Is(cw, round) || Is(cw, W("manager controller data state mode clock spawner"))))
                return make("Time and rounds", "One " + (w.FirstOrDefault(x => x is "wave" or "round" or "day" or "ante" or "floor")) + " further", $"add({at}, 1)", $"{f.Name} goes up by one, each time you press it. -1 goes back.", f.Name, of, 0);
            if (w.Length is > 1 and < 5 && Is(w, W("slot slots")) && !Is(w, W("index id current selected active used filled free empty ui save type size width height equipped hovered last next first which quick hotbar_ key")) && (mine || Is(cw, carrier) || Owned_(cw)) && f.Kind is Kind.Int32 or Kind.Int16 && w.All(x => x is not ("time" or "speed")))
                return make("Stronger", "More " + Low(Say(w.Where(x => x is not ("num" or "number" or "count" or "amount" or "max" or "of")).ToArray())), $"add({at}, 1)", "One more, each time you press it.", f.Name, of, 0);
            if (w is ["charge" or "progress"] or ["capture" or "charge" or "extraction" or "current", "progress"] && f.Kind is Kind.Float && Is(cw, W("holdout objective capture extraction teleporter generator")) && !Is(cw, noise) && !Is(cw, W("player weapon item skill quest view hud")))
                return make("Time and rounds", "The " + (cw.First(x => x is "holdout" or "objective" or "capture" or "extraction" or "teleporter" or "generator")) + " is nearly done at once", $"hold({at}, 0.99)", $"{f.Name} stays at 0.99, so the game itself finishes it. Games that count to 100 need 99.", f.Name, of, 3);
            if (cw is ["statistics" or "stats" or "statistic"] or ["player" or "game" or "save", "statistics" or "stats"] && !f.Static && f.Kind is Kind.Int32 or Kind.Int64 && w.Length < 4 && w.Any(x => x.Length > 4 && x.EndsWith("ed") || x is "sold" or "built" or "won"))
                return make("Money and experience", "Count more: " + Low(Say(w)), $"add({at}, 10)", "Ten more, each time you press it. Achievements and unlocks may count it.", f.Name, of, -4);
            if (w is ["dash", "time" or "duration" or "length" or "distance"] && (Walks(cw, mine) || cw.Contains("dash") && !foe) && !Is(cw, noise))
                return make("Movement", "Dash further", $"times({at}, 1.5)", $"{f.Name} is 1.5 times as much.", f.Name, of, 2);
            if (mine && w.Length is > 1 and < 6 && (w[^1] == "timer" && Is(w, W("buff powerup boost item up armor")) || w[^1] is "time" or "duration" && Is(w, W("buff powerup"))) && !Is(w, health) && !Is(w, wait) && !Is(w, passing.Except(w[^1..]).Except(new[] { "up" }).ToHashSet()) && !Is(w, W("debuff wait overheat animation anim fade ui delay pick pickup down interval last start stand get look")) && !Is(cw, W("ui view animation settings")))
                return w[^1] == "timer" ? make("Stronger", Say(w[..^1]) + " doesn't run out", $"hold({at})", $"{f.Name} may rise, but doesn't run down: once you have it, it stays.", f.Name, of, 1) : make("Stronger", Say(w[..^1]) + " lasts longer", $"times({at}, 10)", $"{f.Name} is ten times as long.", f.Name, of, 0);
            if (Wallet(cw) && !f.Static && w is ["point" or "points" or "value" or "amount"] && f.Name != "value__" && f.Kind is Kind.Int32 or Kind.Int64)
                return make("Money and experience", "More " + Low(Say(cw)), $"add({at}, 1000)", "Added once, each time you press it.", f.Name, of, 3);
            if (w.Contains("coyote") && Is(w, W("time duration window")) && !Is(w, W("timer counter current left last")) && Walks(cw, mine))
                return make("Movement", "Jump long after you left the ground", $"times({at}, 50)", $"{f.Name} is 50 times as long.", f.Name, of, 2);
            if (w.Length is 2 or 3 && w[^1] == "limit" && Is(w, W("block blocks unit units population building buildings item items tower towers part parts object objects car cars worker workers pet pets minion minions summon summons build")) && Is(cw, W("manager man controller game rules player spawn build builder building tech")) && f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16)
                return make("Free and unlocked", "Higher limit: " + Low(Say(w[..^1])), $"times({at}, 10)", $"{f.Name} is ten times as high. Very many of them can make the game slow.", f.Name, of, 1);
            if (w.Length is > 1 and < 7 && Is(w, W("perk perks skill skills talent talents ability stat status attribute upgrade")) && Is(w, W("available unspent free unused remaining left")) && Is(w, W("points point number num perks count available")) && !Is(w, W("time ui text max")) && f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16)
                return make("Money and experience", "More " + Low(Say(w.Where(x => x is not ("number" or "num" or "of" or "available" or "count" or "remaining" or "left")).ToArray())) + " to spend", $"add({at}, 5)", "Added once, each time you press it.", f.Name, of, 3);
            if (Is(w, W("death deaths")) && w.All(x => x is "death" or "deaths" or "count" or "counter" or "total" or "number" or "num" or "player" or "of") && f.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64 && !Is(cw, noise) && !Is(cw, enemy))
                return make("Time and rounds", "Your deaths don't count", $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, 1);
            if (w.Contains("remaining") && w.Length is 2 or 3 && Is(w, W("work build building craft crafting construction research upgrade training production")))
                return make("Time and rounds", "Work is done at once", $"hold({at}, 0)", $"{f.Name} stays 0: nothing is left to do.", f.Name, of, 2);
            if (!Hit(w) && w.Length < 4 && !Is(w.Length > 1 && mine ? w.Where(x => x != "time").ToArray() : w, side) && !Is(w, most) && !Is(w, trifle) && !Is(w.Length > 1 && mine ? w.Where(x => x != "time").ToArray() : w, passing) && !Is(w, shown_) && !Is(w, W("speed index frame angle x y z width height depth val ticks overshoot dead normal mini accumulated")) && !Is(cw, noise) && (mine || Is(cw, carrier) || Is(cw, W("status survival condition save data game manager"))) && fs.FirstOrDefault(x => x != f && x.Kind == f.Kind && Words(x.Name) is var y && y.Length == w.Length + 1 && Is(y, most) && y.Where(z => !most.Contains(z)).SequenceEqual(w)) is { } full)
                return Is(w, harmful) ? make("Stay alive", "No " + Low(Say(w)), $"hold({at}, 0)", $"{f.Name} stays 0. The game lets it rise to {full.Name}.", f.Name, of, plain) : make("Never run out", Say(w) + " stays full", $"hold({at}, {Q(full.Name)})", $"{f.Name} is filled up to {full.Name}. If that is a bad thing in this game, 0 is the other end.", f.Name, of, plain);
            return null;
        }

        /// <summary>One out of a list that the player would like to pick: the weapon, the difficulty, the weather.</summary>
        static bool Choice(string[] w, string[] cw, bool mine) => w.Length is > 0 and < 5 && w[^1] is "difficulty" or "weapon" or "charm" or "super" or "spell" or "weather" or "season" or "perk" or "talent" or "ability" or "relic" or "artifact" or "element" or "ammo" && !Is(w, W("last prev previous old next default target required unlock ui icon type hovered")) && !Is(cw, noise) && !Is(cw, enemy) && (mine || Is(cw, W("loadout loadouts save profile game run session match world weather season difficulty equipment"))) && !Is(cw, W("graphics sound input entry row card shop item definition reward"));
        /// <summary>The names a list of names has, as far as the engine tells them.</summary>
        static List<string> Listing(IEngine e, long names)
        {
            try
            {
                return e.Listed(names)?.OrderBy(x => x.Key).Select(x => x.Value).Where(x => !string.IsNullOrEmpty(x)).ToList() ?? new();
            }
            catch (Exception x) when (x is BadAddress or NotSupportedException or InvalidOperationException) { return new(); }
        }
        internal static string Choices(IEngine e, long names)
        {
            var l = Listing(e, names);
            return l.Count == 0 ? "a number" : string.Join(", ", l.Take(24)) + (l.Count > 24 ? $" and {l.Count - 24} more" : "");
        }
        /// <summary>Things that do themselves, when the switch for it is on.</summary>
        static bool Autos(string[] w) => w.Length is 2 or 3 or 4 && Is(w, W("auto automatic")) && Is(w, W("press autopress collect pop pickup loot click clicker harvest reload aim fire heal sell craft water_ feed repair build")) && !Is(w, W("time timer delay speed rate interval renderers cooldown ui cancel cost price range distance text")) || w.Length is 2 or 3 && w[^1] is "autopress" or "autocollect" or "autopickup" or "autoloot" or "autoclick" or "autofire" or "autoaim";
        /// <summary>A class for one kind of points the player saves up: VillagePoint, SkillPoints.</summary>
        static bool Wallet(string[] cw) => cw.Length is 2 or 3 && cw[^1] is "point" or "points" && (!Is(cw, enemy) || Is(cw, W("technology tech skill talent upgrade research"))) && !Is(cw, W("start end spawn way check hit target attach pivot contact nav anchor weak weakness drop save view focus entry exit key control grab path mid snap aim fire muzzle track trigger respawn teleport curve spline fast travel escape gather gathering damage attack effect camera mount health patrol cover interest look interaction interact ground jump land wall ray collision float data param set group list")) && !Is(cw, noise);
        /// <summary>Whether a class moves the player about.</summary>
        static bool Walks(string[] cw, bool mine) => (mine || Is(cw, W("movement motor locomotion")) && !Is(cw, W("vehicle car wheel ai projectile camera"))) && !Is(cw, enemy) && !Is(cw, W("camera following cinemachine foot ik animation anim sound audio effects"));

        static readonly HashSet<string> bonus = W("bonus base modifier upgrade upgrades permanent flat value add set increase raise");
        /// <summary>Stats that are objects of their own: EntityStats.Strength is an Attribute, and every Attribute has SetPermanentBonus.</summary>
        static IEnumerable<Idea> Statues(IEngine e, ClassInfo c, List<Field> fs, string[] cw, Func<string, string, string, string, string, string, double, Idea> make, Func<string, string> owner)
        {
            if (!Is(cw, sheet) || Is(cw, noise) || Is(cw, enemy))
                yield break;
            var ways = new Dictionary<long, GameMethod>();
            var nows = new Dictionary<long, Field>();
            int n = 0, k = 0;
            foreach (var f in fs)
            {
                if (f.Static || Counts(f.Kind) || f.Type == null || f.Name.Contains('.') || f.Name.Contains('[') || c.Name.Contains("PlayMaker") || ByName(e, f.Type) is not { } t)
                    continue;
                var w = Words(f.Name);
                if (w.Length is 0 or > 4 || Is(w, trifle))
                    continue;
                if (!nows.TryGetValue(t.Id, out var now))
                    nows[t.Id] = now = e.Get(t.Id)?.Fields.FirstOrDefault(x => !x.Static && Counts(x.Kind) && x.Names == 0 && x.Name != null && Words(x.Name) is { Length: < 4 } y && Is(y, W("current cur now")) && y.All(z => wrap.Contains(z) || z is "cur" or "now")); /* Fervour is a thing of its own, and holds what there is of it now */
                if (now != null && !Is(w, side) && !Is(w, passing) && !Is(w, health) && !(Is(w, store) && Stored(w)) && k++ < 20)
                {
                    string there = $"{Q(c.Name)}, {Q(f.Name + "." + now.Name)}";
                    bool bad = Is(w, harmful) || Is(w, ill);
                    if (bad)
                        yield return make("Stay alive", "No " + Low(Say(w)), $"hold({there}, 0)", $"{now.Name} of {f.Name} stays 0.", f.Name + " now", owner(f.Owner), 1);
                    else
                    {
                        yield return make("Never run out", Say(w) + " never goes down", $"hold({there})", $"{now.Name} of {f.Name} may rise, but what is lost comes back.", f.Name + " now", owner(f.Owner), 1);
                        yield return make("Money and experience", "More " + Low(Say(w)), $"add({there}, 100)", "Added once, each time you press it.", f.Name + " once", owner(f.Owner), 0);
                    }
                }
                if (!ways.TryGetValue(t.Id, out var way))
                    ways[t.Id] = way = e.Methods(t.Id).Where(m => !m.Static && !m.Generic && m.Takes.Count == 1 && Counts(m.Takes[0].kind) && Words(m.Name) is { Length: > 1 and < 5 } y && y[0] is "set" or "add" or "increase" && y.All(bonus.Contains)).OrderBy(m => m.Name.Contains("Permanent") ? 0 : m.Name.Contains("Bonus") ? 1 : 2).FirstOrDefault();
                if (way != null && n++ < 40)
                    yield return make(Is(w, health) ? "Stay alive" : Is(w, money) ? "Money and experience" : "Stronger", "Raise " + Low(Say(w)), $"act({Q(c.Name + "." + f.Name + "." + way.Name)}, 5)", $"{f.Name}'s own {way.Name}, called once with the number you choose.", f.Name, owner(f.Owner), 1 - 0.5 * w.Length);
            }
        }
        /// <summary>A number the class itself gives out and takes in: GetCharacterAge and SetCharacterAge.</summary>
        static IEnumerable<Idea> Pairs(IEngine e, ClassInfo c, List<GameMethod> all, string[] cw, bool mine, HashSet<string> had, Func<string, string, string, string, string, string, double, Idea> make, Func<string, string> owner)
        {
            bool own_ = mine || Is(cw, carrier) || Is(cw, W("team save progress run wallet bank profile"));
            if (!own_ && !(all.Count(x => x.Static) > 20) && !Is(cw, W("save progress team run game punmanager wallet bank profile")) || Is(cw, noise) || Is(cw, enemy) || Is(cw, W("prefs settings setting shared api playmaker local cache ragdoll pcg")))
                yield break;
            string Rest(string n, string verb)
            {
                int i = n.IndexOf(verb, StringComparison.Ordinal);
                return i < 0 || i > 8 ? null : n[..i] + n[(i + verb.Length)..];
            }
            var gets = all.Where(m => Counts(m.Gives) && !m.Name.StartsWith("get_") && Rest(m.Name, "Get") != null).GroupBy(m => Rest(m.Name, "Get")).ToDictionary(g => g.Key, g => g.First());
            int n = 0;
            foreach (var m in all)
            {
                if (n > 12 || m.Generic || m.Name.StartsWith("set_") || m.Takes.Count is 0 or > 3 || m.Takes.Count(t => Counts(t.kind)) != 1 || Rest(m.Name, "Set") is not { } rest || !gets.TryGetValue(rest, out var get) || had.Contains(m.Name))
                    continue;
                var w = Words(rest);
                if (w.Length is 0 or > 5 || !own_ && !Is(w, money) || Is(w, shown_) || Is(w, plain_.Except(W("count amount value")).ToHashSet()) || Is(w.Where(x => x != "num").ToArray(), trifle) || Is(w, W("int float double string long param params saved last level_index region domain override awareness steepness time date seed mode state type enemy volume sensitivity mass drag angle bounds cached network max min blend curve")) && !Is(w, health))
                    continue;
                if (Given(e, m, Words(m.Name), false, out _) is not { } given)
                    continue;
                var say = Low(Say(w.Where(x => x is not ("stat" or "num")).ToArray()));
                n++;
                yield return make(Is(w, health) ? "Stay alive" : Is(w, store) ? "Never run out" : Is(w, fight) ? "Stronger" : "Money and experience", "Set " + say, $"act({Q(c.Name + "." + m.Name)}{given})", $"The game's own {m.Name}, called once with the number you choose. {get.Name} says what it is now.", m.Name, owner(m.Owner), -0.4 * w.Length);
            }
        }

        /// <summary>Functions that mean the same in every game: switches for being invincible, ends of tutorials, bad things that begin.</summary>
        static Idea Plain(GameMethod m, string[] w, string[] cw, bool foe, string full, Func<string, string, string, string, string, string, double, Idea> make, string of)
        {
            if (w.Length is 0 or > 6 || foe)
                return null;
            bool nothing = m.Returns is "System.Void" or "void" or "" or null, yes = m.Returns is "System.Boolean" or "bool" or "BoolProperty";
            var turns = m.Takes.Count == 1 && m.Takes[0].type is "System.Boolean" or "bool" or "BoolProperty";
            bool strong = Is(w, god) || Is(w, W("infinite unlimited onehit onehitkill oneshot noclip"));
            if (nothing && strong && w[0] is "set" or "toggle" or "enable" or "activate" or "make" or "start" && !Is(w, W("not disable deactivate end stop ui text icon effect frames")))
            {
                if (turns)
                    return make(Is(w, god) ? "Stay alive" : "Left by the developers", Say(w[1..]), $"mode({Q(full)})", $"The game's own {m.Name}, on for as long as this is.", m.Name, of, 5);
                if (m.Takes.Count == 0)
                    return make(Is(w, god) ? "Stay alive" : "Left by the developers", Say(w), $"act({Q(full)})", $"The game's own {m.Name}, called once{(w[0] == "toggle" ? ": again switches it off" : "")}.", m.Name, of, 4);
            }
            if (nothing && strong && w[0] is "set" or "toggle" or "enable" or "make" && m.Takes.Count == 2 && m.Takes.All(t => t.type is "System.Boolean" or "bool" or "BoolProperty") && !Is(w, W("not ui text icon effect frames")))
                return make(Is(w, god) ? "Stay alive" : "Never run out", Say(w[1..]), $"act({Q(full)}, true, true)", $"The game's own {m.Name}, called once. False instead of true takes it back.", m.Name, of, 4);
            if (nothing && turns && w.Length < 6 && Is(w, W("timer clock stopwatch countdown")) && Is(w, W("paused pause stopped stop frozen freeze")) && !Is(cw, W("ui view audio animation")))
                return make("Time and rounds", "The clock stands still", $"mode({Q(full)})", $"The game's own {m.Name}, on for as long as this is.", m.Name, of, 3);
            if (nothing && m.Takes.All(t => t.kind == Kind.Pointer) && m.Takes.Count < 2 && w[0] is "reset" or "clear" && Is(w, W("death deaths")) && Is(w, W("counter count number")))
                return make("Time and rounds", "Forget your deaths", $"act({Q(full)}{(m.Takes.Count > 0 ? ", \"you\"" : "")})", $"The game's own {m.Name}, called once.", m.Name, of, 4);
            if (yes && w[0] == "can" && w.Length is 2 or 3 && !Is(cw, W("ai enemy state start end")) && Is(w, W("jump doublejump dash dodge sprint glide fly climb roll")) && !Is(w, W("from ladder wall ai gaps")) && m.Takes.Count == 0 && Walks(cw, false) | Is(cw, player))
                return make("Movement", "You can always " + Low(Say(w[1..])), $"always({Q(full)}, true)", $"{m.Name} always says yes.", m.Name, of, 3);
            if (!nothing && Counts(m.Gives) && w.Contains("chance") && Is(w, W("success fix repair craft crafting upgrade enhance catch capture tame steal hack pickpocket drop loot")) && !Is(w, W("fail failure enemy break")))
                return make("Stronger", Say(w.Where(x => x != "chance").ToArray()) + " always succeeds", $"always({Q(full)}, {(m.Gives is Kind.Float or Kind.Double ? "1" : "100")})", $"{m.Name} always answers with the most there is. Some games count to 1, others to 100.", m.Name, of, 2);
            if (yes && w[0] is "decrease" or "lose" or "reduce" && Is(w, health) && w.Length < 4)
                return make("Stay alive", "Hits count for nothing", $"always({Q(full)}, false)", $"{m.Sign} is what a hit calls. Whoever has a {Last(m.Owner ?? "")} gets it, enemies too.", m.Name, of, 4);
            if (nothing && m.Takes.Count == 0 && w.Length < 6 && w[0] is "reset" or "set" or "restore" or "fill" && w.Contains("to") && Is(w, W("max full maximum")) && (Is(w, health) || Is(w, store)))
                return make(Is(w, health) ? "Stay alive" : "Never run out", "Full " + Low(Say(w[1..].Where(x => x is not ("to" or "max" or "full" or "maximum")).ToArray())) + " now", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 5);
            if (nothing && w[0] is "add" or "increase" or "extend" && w.Contains("time") && w.Length < 5 && w.All(x => x is "add" or "increase" or "extend" or "time" or "limit" or "offset" or "extra" or "round" or "game" or "to" or "timer" or "level" or "bonus" or "remaining") && m.Takes.Count == 1 && Counts(m.Takes[0].kind) && !Is(cw, W("effect buff cooldown ui animation")))
                return make("Time and rounds", "More time", $"act({Q(full)}, 60)", $"The game's own {m.Name}, called once with the number you choose.", m.Name, of, 3);
            if (nothing && m.Takes.Count == 0 && w is ["pause" or "stop" or "freeze", "timer" or "clock" or "countdown" or "time"] && !Is(cw, W("ui view audio animation")))
                return make("Time and rounds", "Stop the clock", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 1);
            if (nothing && w is ["push" or "pushed" or "knock" or "knocked" or "launch", "back" or "by", ..] && w.Length < 5 && (Is(cw, player) || cw.Contains("pushed")) && !Is(cw, enemy))
                return make("Stronger", "Nothing pushes you about", $"always({Q(full)})", $"{m.Name} does nothing any more.", m.Name, of, 2);
            if (nothing && w[0] is "set" or "change" && w.Length < 6 && Is(w, W("time hour")) && Is(cw, W("time day daynight clock weather sky sun environment")) && m.Takes.Count == 1 && Counts(m.Takes[0].kind) && !Is(w, W("scale dilation speed rate limit delta multiplier left remaining out offset zone length played")))
                return make("Time and rounds", "Set the time of day", $"act({Q(full)}, 8)", $"The game's own {m.Name}, called once. 8 is the morning where hours are counted; other games count from 0 to 1.", m.Name, of, 3);
            if (nothing && w.Contains("tutorial") && w[0] is "skip" or "end" or "finish" or "complete" && w.Length < 4 && m.Takes.Count == 0)
                return make("Time and rounds", Say(w), $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 2);
            if (nothing && m.Takes.Count == 0 && w[0] is "set" or "mark" && w[^1] is "done" or "completed" or "unlocked" or "finished" && w.Length > 2 && !Is(w, W("animation anim load loading ui initialization init state tutorial task request setup save")))
                return make("Free and unlocked", Say(w[1..]), $"act({Q(full)})", $"The game's own {m.Name}, called once. It may be written into your save.", m.Name, of, 4);
            if (nothing && w.Length is 2 or 3 && w[0] is "start" or "create" or "trigger" or "begin" or "spawn" or "new" or "cause" or "launch" && plague.Contains(w[^1]) && !Is(cw, W("projectile weapon gun ui view effect vfx sound audio player spell skill")))
                return make("Enemies", "No new " + Low(Say(w[1..])), $"always({Q(full)})", $"{m.Sign} never runs. A game that waits for it may wait forever.", m.Name, of, 2);
            if (nothing && m.Takes.Count == 0 && w[0] is "force" or "instant" && w[1..].SequenceEqual(new[] { "level", "up" }))
                return make("Money and experience", "Level up", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 4);
            if (yes && w[0] == "is" && w[^1] == "locked" && w[^2] != "un" && w.Length < 7 && !Is(w, W("hidden when not cursor mouse camera screen target aim input thread frame rotation movement state")) && !Is(cw, W("cursor camera input thread physics")))
                return make("Free and unlocked", "Nothing is locked: " + Low(Say(w.Length > 2 ? w[1..^1] : cw)), $"always({Q(full)}, false)", $"{m.Name} always says no.", m.Name, of, 1);
            if (yes && w[0] == "has" && w.Length < 4 && w[^1] is "upgrade" or "ability" or "skill" or "perk" or "key" or "keycard" or "license" or "blueprint" or "recipe" && m.Takes.Count > 0 && !Is(cw, enemy) && !Is(cw, W("ui view button screen input keyboard prefs")))
                return make("Free and unlocked", "You have every " + w[^1], $"always({Q(full)}, true)", $"{m.Name} always says yes. Some games write that down in the save.", m.Name, of, 1);
            if (nothing && (w[0] == "deplete" || w.Length < 5 && w[0] is "reduce" or "decrease" or "consume" or "use" or "remove" && w[^1] is "stock" or "charge" or "charges" or "uses") && !Is(cw, noise) && !Is(w, W("health stamina ui")))
                return make("Never run out", "Never used up: " + Low(Say(w.Length > 1 ? w[1..] : cw)), $"always({Q(full)})", $"{m.Name} does nothing any more.", m.Name, of, 2);
            if (nothing && m.Takes.Count == 0 && Again(w) && !Is(cw, noise))
                return make("Movement", "Back to " + Low(Say(w[(Array.IndexOf(w, "to") + 1)..])), $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 3);
            if (nothing && m.Takes.Count == 0 && w.Length == 2 && level_.Contains(w[0]) && w[1] is "completed" or "complete" && !Is(cw, noise) && !Is(cw, W("analytics achievement ui view")))
                return make("Time and rounds", "Finish this " + w[0] + " now", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 1);
            if (nothing && m.Takes.Count == 0 && w[0] is "recolt" or "harvest" or "collect" && w.Length is 2 or 3 && w[^1] is "cultivations" or "interests" or "farms" or "crops" or "taxes" or "rent" or "income" or "rewards" or "all")
                return make("Money and experience", "Collect now: " + Low(Say(w[1..])), $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 3);
            if (nothing && m.Takes.Count == 0 && w[0] is "make" or "become" or "set" && w[^1] == "adult" && w.Length < 4)
                return make("Time and rounds", "Grow up now", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 3);
            if (nothing && m.Takes.Count == 0 && w is ["clear" or "remove" or "cure", "all"] && Is(cw, W("affliction afflictions status statuses debuff debuffs condition conditions ailment ailments")))
                return make("Stay alive", "Cured of everything", $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 4);
            if (yes && w.Length is 2 or 3 or 4 && Is(w, W("answer answers")) && Is(w, W("check checking is validate correct right")) && !Is(w, W("wrong incorrect empty selected")))
                return make("Time and rounds", "Every answer counts as right", $"always({Q(full)}, true)", $"{m.Name} always says yes.", m.Name, of, 4);
            if (nothing && m.Takes.Count == 0 && (w is ["discard", "all" or "hand"] || w is ["draw", "card" or "cards" or "hand"]) && Is(cw, W("card cards hand deck battle combat player")))
                return make("Time and rounds", Say(w), $"act({Q(full)})", $"The game's own {m.Name}, called once.", m.Name, of, 1);
            if (nothing && w[^1] == "crash" && w.Length < 4 && w[0] is not ("on" or "test" or "force" or "report" or "send" or "play") && Is(cw, W("train vagon wagon car vehicle truck bike plane ship boat driver racer kart")))
                return make("Stay alive", "No crashes", $"always({Q(full)})", $"{m.Sign} never runs.", m.Name, of, 3);
            if (yes && w.Length == 2 && plague.Contains(w[0]) && w[1] is "routine" or "event" && !Is(cw, W("ui view effect audio")))
                return make("Enemies", "No " + w[0] + "s", $"always({Q(full)}, false)", $"{m.Name} never does anything.", m.Name, of, 3);
            if (nothing && w[0] == "award" && w.Contains("achievement") && m.Takes.Count > 0)
                return make("Free and unlocked", "Earn no achievements", $"always({Q(full)})", $"{m.Sign} never runs, so cheating leaves no mark there.", m.Name, of, -1);
            if (yes && w[0] is "has" or "is" && Is(w, W("unlocked unlock owned purchased bought")) && m.Takes.Count is 2 or 3 && !Is(w, W("not achievement achievements seen")))
                return make("Free and unlocked", Say(w) + ": always yes", $"always({Q(full)}, true)", "What asks sees it unlocked. Some games write that down in the save.", m.Name, of, -1);
            return null;
        }
    }
}
