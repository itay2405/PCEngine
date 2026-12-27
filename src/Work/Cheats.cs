using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    /// <summary>A cheat this game could have: one line of Lua, and what made PCEngine think of it.</summary>
    public sealed class Idea
    {
        public string Group
        {
            get; init;
        }
        public string Title
        {
            get; init;
        }
        public string Line
        {
            get; set;
        }
        public string Why
        {
            get; init;
        }
        public ClassInfo Class; public string Member
        {
            get; init;
        }
        public string Of
        {
            get; init;
        }
        public int Living
        {
            get; set;
        }
        public double Score; /* one of the best of its group; the others are found by typing */ public bool Best = true; /* this and everything else that could do the same, likeliest first; only the first of them has it */ public List<Idea> Ways; /* the names to pick one from, when the line has one of them in it */ public List<string> Options; /* takes something from the player that nobody gives back */ public bool Harms => Why?.Contains(" Careful: ") == true; public string Where => Member == null ? Of : Of + "." + Member;
    }

    /// <summary>
    /// Finds cheats by the words game makers use. Nearly every game calls its health health and its damage function TakeDamage, so the names an engine keeps
    /// say where most cheats are. What is offered is ranked: things of the player first, classes that have objects right now before those that don't.
    /// </summary>
    public static partial class Cheats
    {
        public static readonly string[] Groups = { "Stay alive", "Never run out", "Money and experience", "Stronger", "Movement", "Enemies", "Time and rounds", "Free and unlocked", "Left by the developers" };
        /* a class of its own: the word lists of the other files are made before this file's fields */
        static class Kept
        {
            internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>> Sets = new(); internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> Split = new();
        }
        static HashSet<string> W(string s) => Kept.Sets.GetOrAdd(s, x => x.Split(' ').ToHashSet()); /* never change one: it is shared */
        static readonly HashSet<string> player = W("fpcontroller fpctrl fpmotor player players hero heroes character protagonist avatar pawn local party survivor"), enemy = W("enemy enemies monster monsters boss bosses mob mobs foe foes zombie zombies creature creatures villain minion npc npcs"), health = W("health vital vitals hp hitpoint hitpoints life lives hearts healthpoints"),
            store = W("lungair rebreatherair stomach satiety satiation fullness hype ap stamina energy mana mp ammo ammunition bullets bullet shield armor armour oxygen fuel hunger thirst battery charges grenades bombs arrows rage fury magic endurance sanity durability revivals revives rerolls skips continues dashes dash banishes banish refreshes breath silk focus food water transfers strokes charge potions stims lockpicks super nitro keys keystones"), money = W("chips prestige orbs cookies zenny ore ores golds dollar dollars runes essence essences embers fragments medals gold coin coins money cash gem gems currency credits credit souls soul xp exp experience diamonds crystals scrap rupees gil tokens caps bucks wallet score geo shards shard silver rosaries tears blood"),
            god = W("invincible invincibility invulnerable invulnerability invul immortal godmode immune unkillable indestructible"), hurt = W("damage damaged dmg hit hurt attacked"), taking = W("take receive get got apply on add suffer handle process try"), die = W("die kill death died killed"), spend = W("spend decrement deplete remove consume use lose decrease subtract reduce pay deduct drain take waste expend"),
            ill = W("radiation rads fatigue exhaustion corruption toxicity infection insanity stress bleed bleeding frost frostbite suspicion wanted panic fear drunkenness tiredness wetness sickness overheat"), afflict = W("ailment ailments affliction afflictions debuff debuffs status curse curses poison stun stagger"), gear = W("jetpack glider doublejump dash hookshot grapple grappling walljump jump sprint glide swim flashlight map compass"), halt = W("paused pause frozen freeze stopped stop suspended disabled disable"),
            move = W("move movement walk walking run running sprint jump dash fly swim climb max base player"), afford = W("afford enough buy purchase affordable buyable purchasable"), wait = W("recast cooldown cooldowns reload reloading recharge"), price = W("cost price costs prices"), most = W("max maximum maximal full cap limit total"),
            dev = W("cheat cheats cheating debug godmode noclip onehit onehitkill oneshot instakill instantkill infinite unlimited freecam devmode"),
            noise = W("wbp camera projectile projectiles voice chat packet debugger graph store bullet ui view panel button text hud menu editor test tests tutorial achievement achievements analytics animation animator anim sound audio vfx sfx fx particle particles icon label tooltip bar popup window screen page slider localization serializer converter comparer attribute exception event events args message signal handler listener factory installer converter json save steam network debugger effect effects shader preview widget canvas display displayer indicator visual visuals template request response binding log logs results"),
            common = W("stats stat status manager controller motor data inventory unit component entity actor behaviour behavior base main current game level weapon receiver set movement system state states resource resources upgrade skill ability abilities attributes attribute properties property parameters local the instance global"),
            head = W("meter amount count points point left remaining charge current value num number quantity total now stock balance reserve"),
            side = W("hot input gamepad keyboard min regen regeneration rate old previous last prev default init initial start starting color colour text label icon bar delay time timer duration percent percentage normalized ratio threshold multiplier mult modifier bonus scale prefab index id type level offset width height size radius event sound anim animation ui display visual visible required needed cost price per chance drop regain reward value visualizer smooth target interval count counter flag changed change color flash effect fx speed active users user spent snapshot threshold treshold baseline since mirror restore calculate calculated decrease increase scroll scrollbar at killing amount adjust reset factor drain users window");
        /// <summary>Building blocks many games buy: what they call health isn't the player's.</summary>
        static readonly Regex Tools = new(@"^(System|Microsoft|Rewired|Discord|DG|TMPro|Steamworks|PlayFab|SuperTiled2Unity|Doozy|Com\.LuisPedroFonseca|DarkTonic|HutongGames|FMOD|Sirenix|Cinemachine|Photon|ExitGames|Zenject|BehaviorDesigner|Pathfinding|MoreMountains|Epic|Newtonsoft|Mono|Spine|AK|Fusion|Mirror|Beautify|SCPE|UnityWebSocketSharp|WebSocketSharp|Obi|UniRx|Cysharp|Coherence|Sentry|RootMotion|FIMSpace|FluffyUnderware|MeshCombineStudio|UnityMeshSimplifier|VolumetricFogAndMist|AmplifyImpostors|Ceto|Crest|UnityStandardAssets\.(ImageEffects|CinematicEffects|Water|Utility)|UnityEngine\.UI\.Extensions)\.|^(PostProcessing|EyeAdaptation|TouchStick|VertexJitter|VertexShake|VertexZoom|WarpTextExample|LTDescr|LeanTween|MatInterface|QFSW|IngameDebugConsole|SickDev|Zorro\.Core\.CLI|TextConsoleSimulator|UDW_|Ultra_Dynamic|PCG|Optimus)|Fluid2D|CameraShake|SplineData|CrowdFollowing|^Sentry(Subsystem|Unity)|^XStore|^rail\.|^XGaming|^Unity\.XGaming|Steam|^(WBP|UMG|ABP|AnimBP|NS|GC|M|MI|T|SK|SM)_|^IniParser\.|\.(Serialization|Save)\.(.*\.)?\w*(Data|_v\d+)$", RegexOptions.Compiled);
        /// <summary>"m_currentHP" is current, hp. The same names are asked about again and again, so the answer is kept; don't change it.</summary>
        public static string[] Words(string s)
        {
            if (string.IsNullOrEmpty(s))
                return Array.Empty<string>();
            if (Kept.Split.Count > 200000)
                Kept.Split.Clear();
            return Kept.Split.GetOrAdd(s, Splitting);
        }
        static string[] Splitting(string s)
        {
            if (s?.EndsWith("__DelegateSignature") == true)
                return Array.Empty<string>(); /* what Unreal calls the shape of an event: nothing runs */
            if (s?.Length > 17 && s[0] == '<' && s.EndsWith(">k__BackingField"))
                s = s[1..^16];
            var w = Regex.Matches(Regex.Replace(s ?? "", @"^_*((m|s|k|g|f|i|b|r|BPF|BPE|BPI|K2|RPC|Rpc|Cmd|SRV|Server)_|b(?=[A-Z][a-z]))", ""), "[A-Z]+(?![a-z])|[A-Z]?[a-z]+").Select(m => m.Value.ToLowerInvariant()).Select(x => x.Length == 4 && x.EndsWith("npc") ? "npc" /* LNPCCharacter: many studios put a letter of their own in front */ : x switch { "lai" => "ai", "modifer" or "modifyer" => "modifier", "ammount" => "amount", "reciever" => "receiver", "multipler" => "multiplier", "stamia" => "stamina", "decreace" => "decrease", "lvl" => "level", "amt" => "amount", "increace" => "increase", "duarbility" => "durability", "regene" => "regen", "nb" => "num", "amout" => "amount", "invicible" or "invinsible" or "invincable" => "invincible", "aquire" => "acquire", "cd" or "cds" => "cooldown", _ => x } /* spelled that way in games */).ToArray();
            for (int i = 0; i + 1 < w.Length; i++)
                if ((w[i], w[i + 1]) is ("god", "mode") or ("one", "hit") or ("one", "shot") or ("no", "clip") or ("insta" or "instant", "kill") or ("hit", "points") or ("hit", "point") or ("fire", "rate") or ("power", "up" or "ups") or ("orb", "count" or "num" or "comp" or "amount") or ("orbs", "count") or ("cool", "down" or "downs") or ("lung" or "rebreather", "air") or ("fp", "controller" or "ctrl" or "motor"))
                    w = w[..i].Append(w[i] is "orb" or "orbs" ? "orbs" : w[i] + w[i + 1]).Concat(w[(i + 2)..]).ToArray();
            return w;
        }
        static HashSet<string> hits_; static HashSet<string> hits => hits_ ??= new[] { health, store, money, god, hurt, die, afford, wait, dev, ill, afflict, W("achievement achievements points point spawn spawning spawns jetpack glider stagger reactions falling place build discover reveal"), W("speed jump gravity price cost"), fight, wobble, prize, rise, fill, W("rate unlock everything always infinite unlimited level skill perk talent movement acceleration warp teleport fov drag friction upgrades slots stones upgrade attack all starting has fall landing jumpscare jumpscares auto shots fire firing"), }.SelectMany(x => x).ToHashSet();
        /// <summary>Whether a line does something once instead of for as long as it is on.</summary>
        public static bool Once(string line) => line.StartsWith("act(") || line.StartsWith("add(") || line.StartsWith("spot(") || line.StartsWith("back(");
        /// <summary>"SaveParameter.Exp" is exp: where a value is kept only matters when it says whose it is.</summary>
        static string Bare(string n)
        {
            if (n.IndexOf('.') is > 0 && n[(n.LastIndexOf('.') + 1)..] is "Value" or "RawValue" or "value")
                n = n[..n.LastIndexOf('.')]; /* a number in a wrapper of its own */
            return n.LastIndexOf('.') is var dot and > 0 && Words(n[..dot]).All(kept.Contains) && Is(Words(n[(dot + 1)..]), hits) ? n[(dot + 1)..] : n;
        }
        static readonly HashSet<string> kept = W("character player playing progress save saved parameter parameters data info settings setting option options product create selected world status state base struct property properties default record");
        internal static string Last(string s) => s == null ? "" : s[(s.LastIndexOfAny(new[] { '.', '/', '+' }) + 1)..];
        /// <summary>"Properties" alone says nothing: with the class it is written in, "PlayerMotor.Properties", it does.</summary>
        static string Short(string full)
        {
            var l = Last(full);
            if (l.Length == full.Length || !Words(l).All(common.Contains))
                return l;
            var up = Last(full[..(full.Length - l.Length - 1)]);
            return up == "" ? l : up + "." + l;
        }
        /// <summary>DamagePlayerOnTouch, ChasePlayer: named after the player, but it is what's after you.</summary>
        static bool Against(string[] cw)
        {
            for (int i = 0; i + 1 < cw.Length; i++)
                if (cw[i + 1] == "player" && cw[i] is "damage" or "damages" or "attack" or "hurt" or "hit" or "harm" or "kill" or "chase" or "follow")
                    return true;
            return false;
        }
        static bool Is(string[] w, HashSet<string> of) => w.Any(of.Contains);
        static readonly HashSet<string> limbs = W("jump jumping jumps dash dashing dodge dodging walk walking slide sliding grounded climb climbing run running roll"), hands = W("input inputs crouch crouching sprint sprinting stamina camera cam mouse checkpoint controls look");
        /// <summary>The player by what it has, whatever it is called: health of its own, ways to move, and something only a person at the controls needs.</summary>
        static bool Bodily(IEnumerable<string[]> fields)
        {
            bool life = false, held = false;
            var ways = new HashSet<string>();
            foreach (var w in fields)
            {
                if (w.Length is 0 or > 4)
                    continue;
                life |= w.Length < 3 && Is(w, health);
                foreach (var x in w)
                {
                    if (limbs.Contains(x))
                        ways.Add(x[..3]);
                    held |= hands.Contains(x);
                }
            }
            return life && held && ways.Count > 2;
        }
        static bool Foe(string[] cw) => cw.Contains("npc") && !cw.Contains("player") || Is(cw, enemy) && !Is(cw, player) || cw.Length is > 1 and < 6 && cw.Any(x => x is "ai" or "bot" or "bots" or "opponent" or "rival") && !Is(cw, player.Except(W("character characters pawn")).ToHashSet());
        static string Say(string[] w)
        {
            if (w.Length > 1 && w[0] == "stat")
                w = w[1..];
            var s = string.Join(" ", w.Where(x => x.Length > 1 && x is not ("current" or "curr" or "get" or "set" or "is" or "the" or "cur" or "value"))).Replace("godmode", "god mode").Replace("onehit", "one hit").Replace("oneshot", "one shot").Replace("noclip", "no clip").Replace("instakill", "insta kill").Replace("instantkill", "instant kill").Replace("firerate", "fire rate");
            if (s.StartsWith("in god"))
                s = s[3..];
            s = Regex.Replace(s, @"\b(hp|mp|fp|sp|xp|ap|ui|npcs?|ai)\b", m => m.Value.ToUpperInvariant().Replace("NPCS", "NPCs"));
            s = Regex.Replace(s, @"\b(don|can|won|doesn|isn)t\b", "$1't");
            return s == "" ? "It" : char.ToUpperInvariant(s[0]) + s[1..];
        }

        /// <summary>What a person would call a field: E_HEALTH_POINT_CURRENT is Health, goldInt is Gold.</summary>
        internal static string Nice(string field)
        {
            field = Regex.Replace(field, @"(?<=[^.])\.(m_?)?(raw_?|current_?)?value$", "", RegexOptions.IgnoreCase); /* HP.Value: a number type of the game's own */
            var w = Words(Last(Regex.Replace(field, @"\[\d*\]", ""))).Where((x, i) => i == 0 || x is not ("int" or "float" or "runtime" or "amount")).ToList();
            for (int i = w.Count - 1; i > 0; i--)
                if (w[i] is "point" or "points" && w[i - 1] is "health" or "life" or "stamina" or "mana" or "magic" or "armor" or "shield" or "guard")
                    w.RemoveAt(i);
            var s = Say(w.ToArray());
            return s == "It" ? field : s;
        }
        /// <summary>The same in the middle of a sentence: gold, HP.</summary>
        static string Low(string said) => said.Length > 1 && char.IsUpper(said[1]) ? said : char.ToLowerInvariant(said[0]) + said[1..];

        /// <summary>The cheats a game's own names suggest, best first.</summary>
        public static List<Idea> Find(IEngine e, int most_ = 500, CancellationToken stop = default, bool x64 = true, Tagger tags = null, Roader roads = null, Func<string, string, bool> there = null, /* whether an answer of this function can be multiplied */ Func<GameMethod, bool> fits = null)
        {
            if (e is OsirisView or RedView)
                return (e is RedView red ? Every(red) : Every((OsirisView)e)).Select(x => { x.Ways = new() { x }; return x; }).OrderBy(x => Array.IndexOf(Groups, x.Group)).ThenByDescending(x => x.Score).ToList();
            var begun = System.Diagnostics.Stopwatch.StartNew();
            var engines = e.Unreal ? e.Classes().Where(c => e.Foreign(c.Module)).Select(c => Last(c.Name)).ToHashSet() : null;
            var by = new Dictionary<long, (ClassInfo c, double score)>();
            var word = new Dictionary<string, string[]>();
            string[] Split(string n) => word.TryGetValue(n, out var w) ? w : word[n] = Words(n);
            var parents = e.Unreal ? e.Classes().GroupBy(c => c.Name ?? "").ToDictionary(g => g.Key, g => g.First().Parent) : null;
            bool Drawn(string n)
            {
                for (int i = 0; parents != null && n != null && i < 24; i++)
                {
                    if (n is "Widget" or "AnimInstance" or "HUD")
                        return true;
                    n = parents.GetValueOrDefault(n);
                }
                return false;
            } /* what is on the screen shows a number, it isn't the number */
            foreach (var g in e.Names().GroupBy(x => x.c.Id))
            {
                stop.ThrowIfCancellationRequested();
                var c = g.First().c;
                var name = Last(c.Name);
                if (name == "" || name.Contains("_003C") || name.Length > 3 && name.EndsWith("ID") && char.IsLower(name[^3]) /* ItemID: numbers that stand for things */ || name.Contains('<') || name.Contains('`') || c.Name.Contains("<") || c.Record || c.Parent == "System.Enum" || g.Any(x => x.name == "value__") /* a list of names */ || engines?.Contains(name) == true)
                    continue;
                if (Tools.IsMatch(c.Name) || Drawn(c.Name))
                    continue;
                var w = Split(Short(c.Name));
                if (Is(w, W("gui logger credits selector animations hash hashes")))
                    continue;
                double s = !e.Unreal || Is(w, noise) ? 0 : g.Count(x => !x.code && Section(x.name) is { } y && Tabled(Split(y)) && Split(x.name[(y.Length + 1)..]) is var r && (Is(r, ruled) || r.Length > 1 && r.Contains("rate"))) > 5 ? 7 : 0; /* the rules of the world, kept whole inside another object */
                bool within = s > 0;
                if (!within)
                    s = Tabled(w) && g.Count(x => !x.code && (Is(Split(x.name), ruled) || Split(x.name) is var r && r.Length > 1 && r.Contains("rate"))) > 2 ? 1 : Is(w, W("config settings info definition options")) ? -3 : Is(w, W("data save saves")) ? -1 : 0;
                bool stats = e.Unreal && name.EndsWith("AttributeSet");
                if (stats)
                {
                    s += 6;
                    w = w.Where(x => x != "attribute").ToArray();
                }
                if (Is(w, player))
                    s += 5;
                else if (!Is(w, enemy) && !Is(w, noise) && Bodily(g.Where(x => !x.code).Select(x => Split(x.name))))
                    s += 7;
                if (c.Parent?.Contains("Singleton") == true)
                    s += 1;
                if (c.Name.Length > name.Length && Is(Split(c.Name[..^name.Length]), W("player hero character")) && !Is(w, enemy))
                    s += 1.5; /* snow.player.WireGauge */
                if (c.Name.Split('.') is { Length: > 1 } path && Is(Split(path[^2]), player) && !Is(w, noise))
                    s += 3; /* PlayerBase.HunterWireGauge: a part of the player */
                if (Wallet(w) && g.Any(x => !x.code && Split(x.name) is ["point" or "points" or "value" or "amount"]))
                    s += 5; /* there is one of it: the game, not a thing in it */
                if (Is(w, enemy))
                    s += 4;
                if (Is(w, health) || Is(w, hurt) || Is(w, store) || Is(w, money))
                    s += 3;
                if (Is(w, dev))
                    s += 2;
                int n = g.Select(x => x.name).Distinct().Count(x => Hit(Split(x)));
                if (within)
                    n = Math.Max(n, 1);
                if (Is(w, noise))
                    s -= n > 5 && !Is(w.Where(x => x != "save").ToArray(), noise) ? 0 /* where the whole run is kept, not what writes files */ : 5;
                s -= 0.9 * w.Count(x => !common.Contains(x) && !player.Contains(x) && !enemy.Contains(x) && !hits.Contains(x)) + 0.2 * w.Length;
                if (Backdoor(e, c))
                    s += 14;
                if (n == 0 && (Is(w, player) || Is(w, sheet)) && !Is(w, noise) && g.Any(x => !x.code && Split(x.name) is var y && y.Length < 4 && Is(y, sheet)))
                    n = 1; /* stats filed under names in a dictionary: the names are only known once it is looked at */
                if (w.Length < 4 && Gauged(w) && !Is(w, noise) && g.Any(x => !x.code && Split(x.name) is var y && Filled(y) && Is(y, W("current cur"))))
                {
                    n = Math.Max(n, 1);
                    s += 6;
                } /* one class for health, mana and the rest */
                else if (w.Length < 5 && Piled(w) && g.Any(x => !x.code && Amount(Split(x.name))) && (Things(w) || g.Any(x => !x.code && Tagging(x.name))))
                {
                    n = Math.Max(n, 1);
                    s += 3;
                }
                s += Math.Min(5, 1.5 * g.Where(x => x.code).Select(x => x.name).Distinct().Count(x => Split(x) is var y && y.Length is > 1 and < 5 && (give.Contains(y[0]) || y[0] is "set" or "unlock") && Is(y, prize) && !Is(y, noise)));
                if (g.Any(x => x.code && Split(x.name) is var y && y.Length is > 1 and < 5 && y[0] is "unlock" or "discover" or "reveal" && y.Contains("all")))
                    s += 3;
                if (n == 0 && Is(w, W("mode match round wave")) && !Is(w, noise) && g.Any(x => !x.code && Split(x.name) is ["timer"]))
                    n = 1;
                if (n > 0 || s > 10)
                    by[c.Id] = (c, s + Math.Min(3, Math.Sqrt(n)));
            }
            // a hero or enemy whose health sits in a class both are built on is worth a cheat of its own: one that leaves the others alone
            var all = e.Classes();
            var first = all.GroupBy(c => Last(c.Name)).ToDictionary(g => g.Key, g => g.First());
            foreach (var c in all)
            {
                var n = Last(c.Name);
                if (by.ContainsKey(c.Id) || c.Parent == null || e.Foreign(c.Module) || n.Contains('<') || n.Contains('`') || Tools.IsMatch(c.Name) || Split(n) is var w && (!Is(w, player) && !Is(w, enemy) || Is(w, noise)))
                    continue;
                var up = c;
                for (int i = 0; i < 12 && up?.Parent != null; i++)
                {
                    up = first.GetValueOrDefault(Last(up.Parent));
                    if (up != null && by.ContainsKey(up.Id))
                    {
                        by[c.Id] = (c, 4 - 0.4 * Math.Max(0, w.Length - 1));
                        break;
                    }
                }
            }
            // one kind of enemy or character matters less than the class all of them are built on
            var named = by.Values.GroupBy(x => Last(x.c.Name)).ToDictionary(g => g.Key, g => g.First());
            foreach (var (id, (c, s)) in by.ToList())
                if (c.Parent != null && Last(c.Parent) is var up && up != Last(c.Name) && named.ContainsKey(up) && !Sided(up, Last(c.Name)))
                    by[id] = (c, s - 4);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string T()
            {
                var t = $"{clock.Elapsed.TotalSeconds:0.0} s";
                clock.Restart();
                return t;
            }
            var told = $"{by.Count} classes, names {begun.Elapsed.TotalSeconds:0.0} s";
            // whether objects of a class exist is worth more than its name: a class nobody uses changes nothing
            var likely = by.Values.OrderByDescending(x => x.score).Take(1200).ToList();
            Dictionary<long, int> live;
            try
            {
                live = e.Living(likely.Take(e is UnityView or NetView or UnrealView ? 1200 : 200).Select(x => x.c.Id).ToList());
            }
            catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write("living: " + x.Message); live = new(); }
            told += $", living {T()}";
            double Alive(long id) => live.GetValueOrDefault(id) switch
            {
                0 => 0,
                <= 8 => 5,
                <= 1000 => 3,
                <= 20000 => 1,
                _ => -3 /* things that lie around by the thousand */
            };
            var o = new List<Idea>();
            var chosen = likely.OrderByDescending(x => x.score + Alive(x.c.Id)).Take(most_).ToList();
            var did = chosen.Select(x => x.c.Id).ToHashSet();
            var doors = chosen.Where(x => Backdoor(e, x.c)).Select(x => x.c.Id).ToHashSet();
            var functions = e.Functions(chosen.Select(x => x.c).ToList(), n => Split(n) is var w && (Hit(w) || w.Contains("cheat"))).Concat(e.Functions(chosen.Where(x => doors.Contains(x.c.Id)).Select(x => x.c).ToList(), n => true)).ToLookup(x => x.c.Id, x => x.m);
            told += $", functions {T()}";
            e.Load(chosen.Select(x => x.c.Id));
            if (e is UnityView) // and what their fields hold: asked for one by one, each costs a trip into the game
                e.Load(chosen.SelectMany(x => e.Get(x.c.Id).Fields).Where(f => f.Type != null).Select(f => Row(f.Type) ?? (Regex.Match(f.Type, @",\s*([\w.+]+)>$") is { Success: true } m ? m.Groups[1].Value : f.Type)).Distinct().Select(n => ByName(e, n)).Where(c => c != null && !e.Foreign(c.Module)).Select(c => c.Id).ToList());
            (e as UnityView)?.Ready(chosen.Select(x => x.c.Id));
            told += $", loaded {T()}";
            // where there is a most of it, fatigue is strength that is left, as in the Elder Scrolls
            bool tires = e.Names().Any(x => x.name.Contains("atigue") && Split(x.name) is var w && w.Contains("fatigue") && Is(w, most));
            int sure = Math.Min(260, chosen.Count), wide = chosen.Count;
            for (int i = 0; i < chosen.Count; i++)
            {
                var (c, s) = chosen[i];
                stop.ThrowIfCancellationRequested();
                try
                {
                    // what a class has from its parent is the parent's cheat: there it covers everyone
                    bool Mine(string owner, bool fields)
                    {
                        var n = Last(owner);
                        if (engines?.Contains(n) == true)
                            return false;
                        if (n == "" || n == Last(c.Name) || !named.TryGetValue(n, out var up))
                            return true;
                        if (fields && Sided(n, Last(c.Name)))
                            return true;
                        if (did.Add(up.c.Id) && chosen.Count < most_ * 2)
                            chosen.Add(up);
                        return false;
                    }
                    var ms = functions.Contains(c.Id) ? functions[c.Id] : e.Functions(new[] { c }, n => Hit(Split(n))).Select(x => x.m);
                    o.AddRange(Of(e, x64, c, s + Alive(c.Id), live.GetValueOrDefault(c.Id), ms.Where(m => Mine(m.Owner, false)).ToList(), (n, shared) => Mine(n, !shared), live.GetValueOrDefault(c.Id) > 1 ? tags : null, fits, tires).Where(x => i < sure || i >= wide || x.Score > -3) /* of what is less likely only what is good */);
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write($"cheats of {c.Name}: {x.Message}"); }
            }
            told += $", fields {T()}";
            try // things the game invented itself
            {
                var had = o.Select(x => (x.Class?.Id, x.Member)).ToHashSet();
                foreach (var (c, f, w, add, take) in Coined(e, e.Names().Where(x => !e.Foreign(x.c.Module))).Take(60))
                {
                    if (had.Contains((c.Id, f.Name)) || Foe(Words(Last(c.Name))) || Is(w, passing) || Is(w, side))
                        continue;
                    var said = Say(w);
                    int living = live.GetValueOrDefault(c.Id);
                    string at = $"{Q(c.Name)}, {Q(f.Name)}", why = $"The game's own code adds to it and takes from it: {add.Name}{(take != null && take != add ? ", " + take.Name : "")}. ";
                    bool bad = Is(w, harmful) || Is(w, ill);
                    Idea New(string group, string title, string line, string text, string member, double plus) => new()
                    {
                        Group = group,
                        Title = title,
                        Line = line,
                        Why = why + text,
                        Class = c,
                        Member = member,
                        Of = Short(c.Name),
                        Living = living,
                        Score = 5 + Alive(c.Id) + plus + (Is(Words(Last(c.Name)), player) ? 4 : 0)
                    };
                    if (bad)
                    {
                        o.Add(New("Stay alive", "No " + Low(said), $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, 1));
                        continue;
                    }
                    o.Add(New("Money and experience", "More " + Low(said), $"add({at}, 100)", "Added once, each time you press it.", f.Name + " once", 1));
                    o.Add(New("Never run out", said + " never goes down", $"hold({at})", "It may rise, but what is lost comes back.", f.Name, 1));
                    o.Add(New("Money and experience", $"5\u00D7 {Low(said)}", $"gain({at}, 5)", "Whenever it rises, it rises five times as much.", f.Name + " gain", 0));
                }
            }
            catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write("coined: " + x.Message); }
            told += $", its own words {T()}";
            if (e is UnrealView ue)
                try
                {
                    o.AddRange(Every(ue));
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException) { Log.Write("cheats of the engine: " + x.Message); }
            if (e is UnityView un)
                try
                {
                    o.AddRange(Every(un));
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException) { Log.Write("cheats of the engine: " + x.Message); }
            if (e is CppView cpp)
                try
                {
                    o.AddRange(Shaped(cpp));
                }
                catch (BadAddress x) { Log.Write("cheats by shape: " + x.Message); }
            told += $", its engine's {T()}";
            if (roads != null)
                try
                {
                    Yours(o, roads, there, e, by.Values.Where(x => live.GetValueOrDefault(x.c.Id) == 1 && Person(x.c.Name) == 4).OrderByDescending(x => x.score).Select(x => x.c.Id).Take(12).ToList());
                }
                catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write("yours: " + x.Message); }
            if (e is CppView own)
                foreach (var x in o.Where(x => x.Class != null && x.Line.Contains("(" + Q(x.Class.Name) + ",")))
                    if (x.Class.Fields?.Any(f => f.Static) != true && own.Get(x.Class.Id).Fields.All(f => !f.Static) && !x.Line.Contains("\"others\"") && !x.Line.StartsWith("harm(") && own.Mine(x.Class.Id) is { } w)
                        x.Line = x.Line.Replace("(" + Q(x.Class.Name) + ",", "(" + Q(w.Place) + ",");
            Log.Write($"cheats: {told}, yours {T()}");
            // the same member seen from a class and from those built on it is one cheat: the one where most is alive, then the plainest name
            var set = o.Where(x => x.Line.StartsWith("hold(")).Select(x => (x.Class.Id, string.Join(" ", Split(x.Member)))).ToHashSet();
            o.RemoveAll(x => x.Member?.StartsWith("get_") == true && x.Line.EndsWith(", true)") && set.Contains((x.Class.Id, string.Join(" ", Split(x.Member[4..])))));
            return o.GroupBy(x => (x.Of, x.Member, x.Group)).Select(g => g.OrderByDescending(x => x.Score).First()).GroupBy(x => x.Line).Select(g => g.First()).OrderByDescending(x => x.Score).GroupBy(x => x.Group).SelectMany(g => { var l = g.GroupBy(x => x.Title).Select(t => t.Take(5).ToList()).OrderByDescending(t => t[0].Score).Take(g.Key == Groups[^1] ? 400 /* what the makers left is worth finding by typing, all of it */ : 150).ToList(); for (int i = 0; i < l.Count; i++) { l[i][0].Ways = l[i]; foreach (var x in l[i]) x.Best = i < (g.Key == Groups[^1] ? 40 : 16) && x == l[i][0]; } return l.SelectMany(t => t); }).OrderBy(x => Array.IndexOf(Groups, x.Group)).ThenByDescending(x => x.Score).ToList();
        }

        /// <summary>What every Unreal game has, whatever its makers called their own things, and the refills the player's own parts offer.</summary>
        static IEnumerable<Idea> Every(UnrealView e)
        {
            var all = e.Classes().GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());
            var built = all.Values.Where(x => e.Foreign(x.Module)).Select(x => x.Name).ToHashSet();
            const string Me = "PlayerController.Pawn";
            long me = e.Me();
            if (me == 0)
                yield break;
            var c = e.Get(e.ClassAt(me));
            var move = c.Fields.FirstOrDefault(f => f.Name == "CharacterMovement") is { } m && e.ClassAt(e.U.At(me, "CharacterMovement") is var a ? e.Ptr(a) : 0) is var k and not 0 ? e.Get(k) : null;
            Idea Make(string group, string title, string line, string why, string member, double score) => new()
            {
                Group = group,
                Title = title,
                Line = line,
                Why = why,
                Class = c,
                Member = member,
                Of = Me,
                Living = 1,
                Score = score
            };
            bool Has(string f) => c.Fields.Any(x => x.Name == f);
            bool Moves(string f) => move?.Fields.Any(x => x.Name == f) == true;
            foreach (var x in Moved(c))
                yield return x;
            if (e.MethodNamed("PlayerController.FOV") != null)
                yield return Make("Movement", "Wider view", "view(1.3)", "The camera shows 1.3 times as much, and still zooms when you aim. 0.5 is a zoom.", "FOV", 12.5);
            if (e.MethodNamed("Widget.SetRenderOpacity") != null)
                yield return Make("Free and unlocked", "Hide everything written on the screen", "hud(false)", "Bars, buttons and texts are gone, for pictures. Menus too: they still work, unseen.", "HUD", 6);
            if (Has("bCanBeDamaged"))
                yield return Make("Stay alive", "The engine leaves you unharmed", $"hold({Q(Me + ".bCanBeDamaged")}, false)", "Every Unreal game has this switch. Games that work out damage themselves ignore it.", "bCanBeDamaged", 8);
            if (Has("CustomTimeDilation"))
            {
                yield return Make("Movement", "You are faster than the world", $"times({Q(Me + ".CustomTimeDilation")}, 1.5)", "Your own clock runs half as fast again: walking, attacking, everything.", "CustomTimeDilation", 14);
                yield return Make("Enemies", "Everyone else stands still", "others(\"Pawn\", \"CustomTimeDilation\", 0)", "The clock of everyone but you stops. The world goes on.", "CustomTimeDilation of others", 14);
            }
            if (Moves("MaxWalkSpeed"))
                yield return Make("Movement", "Faster on foot", $"times({Q(Me + ".CharacterMovement.MaxWalkSpeed")}, 1.5)", "The most you can walk or run. Some games set it anew all the time.", "MaxWalkSpeed", 12);
            if (Moves("AirControl"))
                yield return Make("Movement", "Steer in the air", $"hold({Q(Me + ".CharacterMovement.AirControl")}, 1)", "How well you can change direction during a jump.", "AirControl", 10);
            if (Moves("JumpZVelocity"))
                yield return Make("Movement", "Jump higher", $"times({Q(Me + ".CharacterMovement.JumpZVelocity")}, 1.5)", "How hard you push off the ground.", "JumpZVelocity", 12);
            if (Has("JumpMaxCount"))
                yield return Make("Movement", "Jump again in the air", $"times({Q(Me + ".JumpMaxCount")}, 99)", "How many jumps before you have to land. Does nothing in a game without jumping.", "JumpMaxCount", 11);
            if (Moves("GravityScale"))
                yield return Make("Movement", "Fall slowly", $"times({Q(Me + ".CharacterMovement.GravityScale")}, 0.4)", "Gravity pulls you less.", "GravityScale", 11);
            // a game that keeps all its stats in one list has no health field to hold, but nearly always a function that fills it
            foreach (var part in c.Fields.Where(f => !f.Static && f.Kind == Kind.Pointer && !f.Name.Contains('.')).Take(200))
            {
                long at = e.Ptr(me + part.Offset), kind = at == 0 ? 0 : e.ClassAt(at);
                if (kind == 0 || at == me || e.Get(kind) is not { } p || all.GetValueOrDefault(kind) is not { } info || e.Foreign(info.Module))
                    continue;
                var place = Me + "." + part.Name;
                foreach (var f in e.Methods(kind))
                {
                    var w = Words(f.Name);
                    if (f.Static || w.Length is 0 or > 5 || !fill.Contains(w[0]) || Is(w, W("start end stop delay on can is get time rate amount effect")) || built.Contains(f.Owner))
                        continue;
                    if (f.Takes.Count == 0 && (Is(w, health) || Is(w, store) || w[0] is "heal"))
                        yield return Make(Is(w, store) ? "Never run out" : "Stay alive", Say(w) + ", over and over", $"keep({Q(place)}, {Q(f.Name)})", $"The game's own {f.Name}, called a few times a second.", part.Name + "." + f.Name, 13);
                    else if (f.Takes.Count == 1 && Is(w, most) && e.Choices(f, 0) is { } list && list.Values.Where(n => Is(Words(n), most)).ToList() is var tops)
                        foreach (var (name, x) in list.Values.Select(n => (n, Gauge(n, tops))).Where(x => x.Item2 != null).Take(12))
                        {
                            yield return Make(Is(x, health) ? "Stay alive" : "Never run out", Say(x) + " stays full", $"keep({Q(place)}, {Q(f.Name)}, {Q(name)})", $"The game's own {f.Name}, called for you a few times a second. Look whether it really fills it: some games use it to start anew.", part.Name + " " + name, 6 - 0.5 * x.Length);
                        }
                }
            }
        }
        /// <summary>Whether a name stands for a number the player watches: health, ammunition, money and the like.</summary>
        internal static bool Watched(string name) => Words(name) is var w && (Is(w, health) || Is(w, store) || Is(w, money));
        /// <summary>How much a class sounds like someone who can be hurt.</summary>
        internal static double Person(string cls)
        {
            var n = Last(cls.Replace("::", "."));
            var w = Words(n);
            if (w.Length < 3)
                foreach (var x in new[] { "player", "enemy", "monster", "character", "creature", "npc" })
                    if (n.StartsWith(x, StringComparison.OrdinalIgnoreCase) && w[0] != x && !Is(w, noise))
                        w = w.Append(x).ToArray(); /* playerent */
            return Is(w, noise) || Is(w, W("render mesh texture task thread buffer resource ui gui tmp font glyph")) ? -3 : Is(w, player) ? 4 : Is(w, enemy) || Is(w, health) ? 3 : Is(w, W("chr character actor entity unit npc human creature living combatant vehicle ent")) ? 2 : Is(w, W("stats stat status param data module")) ? 1 : 0;
        }
        /// <summary>The object that is most likely meant when only its class is named: of what builds on that class, the player rather than an enemy. And how many there are to choose from, 1 when there is no doubt.</summary>
        internal static (long at, int among) One(IEngine e, long id)
        {
            var l = e.Instances(id, 60);
            if (l.Count < 2)
                return (l.FirstOrDefault(), l.Count);
            var kinds = l.GroupBy(e.ClassAt).Where(g => g.Key != 0).Select(g => (first: g.First(), n: g.Count(), like: Person(e.Get(g.Key)?.Name ?? ""))).OrderByDescending(x => x.like).ToList();
            return kinds.Count > 1 && kinds[0].like >= 4 && kinds[0].like > kinds[1].like && kinds[0].n == 1 ? (kinds[0].first, 1) : (l[0], l.Count);
        }
        /// <summary>For a game PCEngine knows by heart: every number and switch it has a name for.</summary>
        static IEnumerable<Idea> Taught(CppView e)
        {
            int order = 0;
            foreach (var d in e.Deeds)
                yield return new()
                {
                    Group = d.Group,
                    Title = d.Title,
                    Line = d.Line,
                    Why = d.Why,
                    Class = e.Classes().FirstOrDefault() ?? new ClassInfo { Name = e.Told },
                    Member = d.Title,
                    Of = e.Told,
                    Living = 1,
                    Score = 45 - 0.1 * order++
                };
            foreach (var (c, part) in e.Learned())
            {
                var place = part.Fixed ? c.Name : e.Road(c.Id) ?? e.Mine(c.Id)?.Place;
                if (place == null)
                    continue;
                bool alone = part.Sign != null;
                string way = Q(place), cls = Q(c.Name);
                int living = part.Fixed ? 1 : e.Living(new[] { c.Id })[c.Id];
                Idea Make(string group, string title, string line, string why, string member) => new()
                {
                    Group = group,
                    Title = title,
                    Line = line,
                    Why = why,
                    Class = c,
                    Member = member + " " + title,
                    Of = c.Name,
                    Living = living,
                    Score = 40 - 0.1 * order++
                };
                foreach (var f in part.Fields)
                {
                    var w = Words(f.Name);
                    var said = Say(w);
                    var field = Q(f.Name);
                    if (f.Name.StartsWith("Max") || f.Name.StartsWith("Position") || f.Name == "Height")
                        continue;
                    if (f.Target?.StartsWith("bool") == true)
                    {
                        yield return Make(w[0] is "enemies" or "onehit" || w.Contains("battle") ? "Enemies" : w[0] is "unlimited" or "items" or "weapons" ? "Never run out" : w.Contains("gravity") ? "Movement" : "Stay alive", said, $"hold({way}, {field}, true)", part.Fixed ? "The game's own switch, from when it was made." : "Goes back when you switch it off.", f.Name);
                        continue;
                    }
                    if (part.Fields.Any(m => m.Name == "Max" + f.Name))
                    {
                        bool life = Is(w, health);
                        yield return Make(life ? "Stay alive" : "Never run out", said + " stays full", $"hold({way}, {field}, {Q("Max" + f.Name)})", "Yours only. It is filled up as soon as it falls.", f.Name);
                        if (!life || alone)
                            continue;
                        yield return Make("Stay alive", "Hits take half as much", $"harm({cls}, {field}, 1, 0.5)", "You lose half of what you would.", f.Name);
                        yield return Make("Enemies", "You hit 3\u00D7 as hard", $"harm({cls}, {field}, 3)", "Whatever anyone else loses, they lose three times.", f.Name);
                        yield return Make("Enemies", "One hit is enough", $"limit({cls}, {field}, 1, \"others\")", "Everyone else never has more than 1. People you need are among them.", f.Name);
                        continue;
                    }
                    if (w.Contains("speed"))
                    {
                        yield return Make("Movement", said, $"times({way}, {field}, 1.5)", "Half as fast again. Change the number to what you like.", f.Name);
                        continue;
                    }
                    if (Is(w, money) || Is(w, W("runes souls sen points")))
                    {
                        yield return Make("Money and experience", $"5\u00D7 the {Low(said)}", $"gain({way}, {field}, 5)", "Whatever you earn is earned five times.", f.Name);
                        yield return Make("Money and experience", $"More {Low(said)}", $"add({way}, {field}, {(w.Contains("points") ? 5 : 10000)})", "Added once, each time you press it.", f.Name);
                        yield return Make("Money and experience", $"{said} never go down", $"hold({way}, {field})", "What you spend or lose comes back.", f.Name);
                        continue;
                    }
                    if (Is(w, health) || Is(w, store) || w[^1] is "bombs" or "keys")
                    {
                        bool life = Is(w, health);
                        yield return Make(life ? "Stay alive" : "Never run out", $"{said} never {(said.EndsWith("s") ? "go" : "goes")} down", $"hold({way}, {field})", "It may rise, but what is lost comes back.", f.Name);
                        yield return Make(life ? "Stay alive" : "Never run out", $"More {Low(said)}", $"add({way}, {field}, {(f.Kind is Kind.Float or Kind.Double ? 100 : 10)})", "Added once, each time you press it.", f.Name + " once");
                        continue;
                    }
                    if (f.Kind is Kind.Float or Kind.Double)
                    {
                        yield return Make("Stronger", $"{said} \u00D72", $"times({way}, {field}, 2)", "Twice as much. Change the number to what you like.", f.Name);
                        continue;
                    }
                    yield return Make("Stronger", $"Raise {Low(said)}", $"add({way}, {field}, {(f.Kind == Kind.Byte ? 1 : 5)})", "Added once, each time you press it. Some games show it only after a rest or a load.", f.Name);
                }
            }
        }
        /// <summary>For games that keep no names of what is in their objects: what empties and fills, told by how it behaves.</summary>
        static IEnumerable<Idea> Shaped(CppView e)
        {
            string Called(ClassInfo c, int at) => at < 0 ? null : e.Get(c.Id).Fields.FirstOrDefault(f => f.Offset == at && !f.Static)?.Name;
            var gauges = e.Told != null ? new() : e.Gauges(60);
            if (e.Told != null || e.Me() != null)
            {
                Idea Move(CppView.Way w, string title, string line, string why, double score, int at) => new()
                {
                    Group = "Movement",
                    Title = title,
                    Line = line,
                    Why = why,
                    Class = e.Classes().First(c => c.Id == w.Class),
                    Member = $"{title} +{at:X}",
                    Of = Last(e.Get(w.Class).Name.Replace("::", ".")),
                    Living = 1,
                    Score = score
                };
                var places = e.Spots(gauges);
                if (places.Count > 0 && places[0].score > 18)
                    places = places.Take(1).ToList();
                foreach (var s in places)
                {
                    string up = Q(Called(s.c, s.at + s.up) ?? CppView.Label(Kind.Float, s.at + s.up)), first = Q(Called(s.c, s.at) ?? CppView.Label(Kind.Float, s.at)), way = Q(s.way.Place);
                    string from = s.score > 18 ? "" : "Nobody named these numbers: three in a row that are different for everybody, as the place somebody stands at is. ";
                    yield return Move(s.way, "Walk on air: you never fall", (e.Get(s.c.Id).Fields.Any(f => f.Name == "NoGravity") ? $"hold({way}, \"NoGravity\", true) " : "") + $"hold({way}, {up})", from + "Your height may rise, never fall.", 8 + s.score, s.at);
                    yield return Move(s.way, "Raise yourself", $"add({way}, {up}, 3)", from + "Lifts you once. With Walk on air on, you stay up there.", 7 + s.score, s.at);
                    yield return Move(s.way, "Remember where you stand", $"spot({way}, {first})", from + "Come back with Go back to where you stood.", 6.5 + s.score, s.at);
                    yield return Move(s.way, "Go back to where you stood", $"back({way}, {first})", from + "Remember a place first.", 6.4 + s.score, s.at);
                }
            }
            int sides = 0;
            foreach (var x in Taught(e))
                yield return x;
            if (e.Told != null)
                yield break; /* what is known makes guesses needless */
            foreach (var g in gauges.OrderByDescending(g => g.Score + Sheet(g)))
            {
                var cw = Words(Last(g.Class.Name.Replace("::", ".")));
                bool foe = Foe(cw);
                var name = Last(g.Class.Name.Replace("::", "."));
                string why = $"Nobody named this number. In {(g.Seen == 1 ? "the one" : $"all {g.Seen}")} {name} there {(g.Seen == 1 ? "is" : "are")} it {(g.Most < 0 ? $"starts at {g.Round:0.##} and is never more" : "never passes the number after it")}, as health, stamina and the like do. See if it is what you want, then name it in Object.";
                Idea Make(ClassInfo c, string group, string title, string line, double plus) => new()
                {
                    Group = group,
                    Title = title,
                    Line = line,
                    Why = why,
                    Class = c,
                    Member = g.Name + ", a guess",
                    Of = Last(c.Name),
                    Living = g.Seen,
                    Score = g.Score + plus + Sheet(g)
                };
                if (!foe && e.Mine(g.Class.Id) is { } mine)
                {
                    if (!e.Suits(g, mine.At))
                        continue;
                    if (Called(g.Class, g.At) is { } real)
                    {
                        var said = Say(Words(real));
                        var full = Q(Called(g.Class, g.Most) ?? (g.Most < 0 ? "" : CppView.Label(g.Kind, g.Most)));
                        if (g.Most < 0)
                            full = g.Top;
                        bool life = Is(Words(real), health);
                        Idea Sure(string group, string title, string line, string text, double plus) => new()
                        {
                            Group = group,
                            Title = title,
                            Line = line,
                            Why = text,
                            Class = g.Class,
                            Member = real + " " + title,
                            Of = Last(g.Class.Name),
                            Living = g.Seen,
                            Score = 20 + plus
                        };
                        yield return Sure(life ? "Stay alive" : "Never run out", said + " stays full", $"hold({Q(mine.Place)}, {Q(real)}, {full})", $"Yours only: {e.Shown(g, mine.At)} now.", 0);
                        if (life)
                        {
                            yield return Sure("Enemies", "One hit is enough", $"limit({Q(g.Class.Name)}, {Q(real)}, 1, \"others\")", "Everyone else never has more than 1. People you need are among them.", 0);
                            yield return Sure("Enemies", "You hit 3\u00D7 as hard", $"harm({Q(g.Class.Name)}, {Q(real)}, 3)", "Whatever anyone else loses, they lose three times.", 1);
                            yield return Sure("Stay alive", "Hits take half as much", $"harm({Q(g.Class.Name)}, {Q(real)}, 1, 0.5)", "You lose half of what you would.", -1);
                        }
                        continue;
                    }
                    yield return Make(g.Class, "Stay alive", $"You: {e.Shown(g, mine.At)} at +{g.At:X} stays full", $"hold({Q(mine.Place)}, {Q(g.Name)}, {g.Top})", 4);
                    if (g.Seen > 1 && sides++ < 4)
                        yield return Make(g.Class, "Enemies", $"Everyone else capped at 1, +{g.At:X}", $"limit({Q(g.Class.Name)}, {Q(g.Name)}, 1, \"others\")", 4);
                    if (g.Seen > 1 && sides <= 2)
                        yield return Make(g.Class, "Enemies", $"You hit 3\u00D7 as hard, +{g.At:X}", $"harm({Q(g.Class.Name)}, {Q(g.Name)}, 3)", 3.5);
                    continue;
                }
                if (!foe)
                    yield return Make(g.Class, "Stay alive", $"{name}: {g.Shown} at +{g.At:X} stays full", $"hold({Q(g.Class.Name)}, {Q(g.Name)}, {g.Top})", 0);
                else
                    yield return Make(g.Class, "Enemies", $"{name}: {g.Shown} at +{g.At:X} capped at 1", $"limit({Q(g.Class.Name)}, {Q(g.Name)}, 1)", 0);
                // what everyone has is worth more when it is only the player's, or only the others'
                if (!foe && !Is(cw, player))
                    foreach (var c in e.Built(g.Class.Id).Where(c => Words(Last(c.Name.Replace("::", "."))) is var w && (Is(w, player) || Is(w, enemy))).Take(6))
                    {
                        var n = Last(c.Name.Replace("::", "."));
                        yield return Is(Words(n), player) ? Make(c, "Stay alive", $"{n}: {g.Shown} at +{g.At:X} stays full", $"hold({Q(c.Name)}, {Q(g.Name)}, {g.Top})", 3) : Make(c, "Enemies", $"{n}: {g.Shown} at +{g.At:X} capped at 1", $"limit({Q(c.Name)}, {Q(g.Name)}, 1)", 3);
                    }
            }
        }
        /// <summary>Health sits in what is called data, stats or status sooner than in what moves or draws somebody.</summary>
        static double Sheet(Gauge g)
        {
            var w = Words(Last(g.Class.Name.Replace("::", ".")));
            return Is(w, health) || Is(w, W("data stat stats status vital vitals attribute attributes")) ? 1.5 : Is(w, W("resist resistance physics action flag ctrl control ai anim model param res asm sound map")) ? -1.5 : 0;
        }
        static readonly HashSet<string> dealt = W("deal deals dealt text number numbers popup sound effect vfx anim flash source type info ratio");
        static readonly HashSet<string> fill = W("recover recovery restore refill fill heal replenish full regain");
        /// <summary>What a stat fills, null when it is no gauge: E_HEALTH_POINT_CURRENT beside E_HEALTH_POINT_MAX is health. Gauges of harm, which nobody wants full, don't count. Tops: the names of the list that speak of a most.</summary>
        static string[] Gauge(string name, IEnumerable<string> tops)
        {
            string[] Bare(string n) => Words(n).Where(y => y.Length > 1 && y is not ("point" or "points" or "current" or "cur" or "value" or "stat")).ToArray();
            var w = Bare(name);
            if (w.Length is 0 or > 3 || Is(w, side) || Is(w, most) || Is(w, W("paralyze groggy poison burn abnormal stun freeze frost bleed curse debuff stagger shock tough poise rot break corruption fatigue weight load burden consume decrease reduce")))
                return null;
            return health.Contains(w[^1]) || store.Contains(w[^1]) || tops.Any(n => n != name && Bare(n).Where(y => !most.Contains(y)).SequenceEqual(w)) ? w : null;
        }

        /// <summary>Whether a class is the player's or the enemies' while the one it is built on is everyone's.</summary>
        static bool Sided(string up, string name)
        {
            var u = Words(up);
            var n = Words(name);
            return !Is(u, player) && !Is(u, enemy) && (Is(n, player) || Is(n, enemy));
        }
        static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        /// <summary>What a name is about stands last: spreadBullets are bullets, bulletDamage is not.</summary>
        static bool Ends(string[] w, HashSet<string> of) => of.Contains(w[^1]) || head.Contains(w[^1]) && w.Length > 1 && w[..^1].Any(of.Contains);
        /// <summary>Water and focus are things to run out of only where a name says nothing else: waterOffset is not.</summary>
        static bool Stored(string[] w)
        {
            if (w.Any(x => store.Contains(x) && !loose.Contains(x)))
                return true;
            var bare = w.Where(x => x is not ("current" or "cur") && !most.Contains(x) && !head.Contains(x) && !fill.Contains(x) && !give.Contains(x) && x is not ("set" or "to" or "all")).ToArray();
            return bare.Length == 1;
        }
        static readonly HashSet<string> loose = W("water food focus breath transfers strokes charge continues dash dashes keys magic super"), trifle = W("text ui marker transition percent animate animated animation anim delay wait timer offset test testing counter camera default step delta yaw effects quietly temp target pending visual smoothing rotation bias console message tutorial window suggestion description format select help typing scroll append auto complete toggle check depth num bar color colour icon render renderer sfx audio sound row freeze cached linear angular parts display hide show score scene before after min fx material indicator script layer heart raycast invert spins prev"), through = W("ignore ignores ignoring bypass bypasses pierce pierces penetrate disable disables cancel cancels break breaks without against"), /* gets past what protects, it doesn't protect */ told_ = W("listener listeners callback callbacks delegate indicator indicators successful successfully success"); // who hears of something, not the thing itself
        static bool Counts(Kind k) => k is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double;
        static bool Truth(Field f) => f.Type is "System.Boolean" or "Boolean" or "boolean" or "yes or no" || f.Type?.StartsWith("bool") == true;

        static readonly HashSet<string> filed = W("stats stat attributes attribute modifiers modifier resource resources currency currencies vitals vital parameters parameter params param properties property");
        static readonly HashSet<string> sheet = W("stats stat attributes");
        /// <summary>What a stat in a dictionary is about is the name it is filed under: "stats[MaxHealth]" is max, health.</summary>
        static string Core(string name)
        {
            int a = name.IndexOf('['), b = name.IndexOf(']');
            return a >= 0 && b > a + 1 ? name[(a + 1)..b] : name;
        }
        /// <summary>Stats kept in dictionaries whose names come from a list, as if each were a field of its own.</summary>
        static IEnumerable<Field> Listed(IEngine e, List<Field> fs)
        {
            foreach (var f in fs.ToList())
            {
                if (f.Kind != Kind.Pointer || f.Type?.Contains("Dictionary") != true || Regex.Match(f.Type, @"Dictionary(?:`2)?<([\w.+]+),\s*([\w.+]+)>$") is not { Success: true } m || ByName(e, m.Groups[1].Value) is not { Parent: "Enum" or "System.Enum" } list || e.Listed(list.Id) is not { Count: > 0 and < 400 } names || Is(Words(f.Name), W("ratio ratios category categories weight weights price prices")) || Is(Words(Last(f.Owner ?? "")), W("achieve achieves achievement achievements")) || !Is(Words(f.Name), filed) && !Is(Words(Last(list.Name)), filed) /* how many of each item there are is no stat */)
                    continue;
                string tail = "", type = m.Groups[2].Value;
                Kind Plain(string t) => t switch
                {
                    "System.Single" or "float" => Kind.Float,
                    "System.Double" or "double" => Kind.Double,
                    "System.Int32" or "int" => Kind.Int32,
                    "System.Int64" or "long" => Kind.Int64,
                    _ => Kind.Auto
                };
                var kind = Plain(type);
                if (kind == Kind.Auto)
                {
                    if (ByName(e, type) is not { } c || e.Get(c.Id)?.Fields is not { } own)
                        continue;
                    var one = own.Where(x => !x.Static && Counts(x.Kind) && x.Names == 0 && Words(x.Name) is { Length: > 0 } w && w.All(y => y is "value" or "current" or "amount" or "base" or "val" or "cur")).ToList();
                    if (one.Count == 0)
                        continue;
                    var pick = one.OrderBy(x => Words(x.Name).Contains("base")).First();
                    tail = "." + pick.Name;
                    kind = pick.Kind;
                    type = pick.Type;
                }
                foreach (var n in names.Values)
                    if (Is(Words(n), hits) || Is(Words(Last(list.Name)), sheet) && Words(n) is { Length: > 0 and < 5 } y && !Is(y, trifle) && y[0] is not ("none" or "null" or "undefined" or "unknown" or "count" or "invalid" or "max"))
                        yield return new Field { Name = $"{f.Name}[{n}]{tail}", Kind = kind, Type = type, Owner = f.Owner, Offset = f.Offset, Static = f.Static, At = f.At };
            }
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IEngine, Dictionary<string, ClassInfo>> byName = new();
        static ClassInfo ByName(IEngine e, string n)
        {
            var d = byName.GetValue(e, x => { var o = new Dictionary<string, ClassInfo>(); foreach (var c in x.Classes()) if (c.Name != null) o.TryAdd(c.Name, c); return o; });
            return d.GetValueOrDefault(n) ?? d.GetValueOrDefault(n.Replace('+', '.'));
        }

        internal static readonly HashSet<string> wrap = W("value current runtime amount count"), hand = W("ref reference variable var so data value asset holder");
        /// <summary>Gold that isn't a number here but a thing of its own, which holds the number: many games share their values between scripts that way. Null when the field is no such thing.</summary>
        static List<Idea> Holder(IEngine e, ClassInfo c, Field f, Func<string, string> at, Func<string, string, string, string, string, string, double, Idea> make, string of, bool foe)
        {
            if (foe || Counts(f.Kind) || f.Type == null || f.Names != 0)
                return null;
            var w = Words(f.Name).Where(x => !hand.Contains(x)).ToArray();
            if (w.Length is 0 or > 3 || Is(w, side) || Is(w, most) || !(Is(w, money) && Ends(w, money) || Is(w, health) && Ends(w, health) || Is(w, store) && Stored(w) && Ends(w, store)))
                return null;
            if (ByName(e, f.Type) is not { } t || e.Get(t.Id)?.Fields is not { } fs)
                return null;
            var own = fs.Where(x => !x.Static && x.Name != null).ToList();
            if (own.Count is 0 or > 6)
                return null; // a small thing that holds one number, not the player's whole wallet
            var it = own.FirstOrDefault(x => Words(x.Name) is { Length: > 0 } y && y.All(wrap.Contains));
            var said = Say(w);
            var o = new List<Idea>();
            bool pay = Is(w, money);
            if (it != null && Counts(it.Kind))
            {
                var way = at(f.Name + "." + it.Name);
                if (pay)
                {
                    o.Add(make("Money and experience", $"5\u00D7 {Low(said)}", $"gain({way}, 5)", $"Whenever {it.Name} in {f.Name} rises, it rises five times as much.", f.Name, of, 1));
                    o.Add(make("Money and experience", $"More {Low(said)}", $"add({way}, 1000)", "Added once, each time you press it.", f.Name + " once", of, 0));
                }
                else
                    o.Add(make(Is(w, health) ? "Stay alive" : "Never run out", said + " never goes down", $"hold({way})", $"{it.Name} in {f.Name} may rise, but what is lost comes back.", f.Name, of, 1));
                return o;
            }
            var more = e.Methods(t.Id).FirstOrDefault(m => !m.Static && !m.Generic && m.Takes.Count == 1 && Counts(m.Takes[0].kind) && Words(m.Name) is { Length: 1 or 2 } y && y[0] is "increase" or "add" or "gain" && y.Skip(1).All(wrap.Contains));
            if (it == null || more == null)
                return null; // the number is scrambled: the thing's own function changes it
            o.Add(make(pay ? "Money and experience" : Is(w, health) ? "Stay alive" : "Never run out", $"More {Low(said)}", $"act({Q(c.Name + "." + f.Name + "." + more.Name)}, {(pay ? 1000 : 10)})", $"{f.Name}'s own {more.Name}, called once with the number you choose.", f.Name, of, 2));
            return o;
        }
        static IEnumerable<Idea> Of(IEngine e, bool x64, ClassInfo c, double score, int living, List<GameMethod> ms, Func<string, bool, bool> own, Tagger tags, Func<GameMethod, bool> fits, bool tires)
        {
            var name = Short(c.Name);
            var cw = Words(name);
            bool foe = Foe(cw) || c.Name.Length > name.Length && !Is(cw, player.Except(W("character")).ToHashSet()) && Is(Words(c.Name[..^name.Length]), W("enemy enemies monster monsters boss bosses")) /* snow.enemy.Em082Character */, mine = Is(cw, player) && !Against(cw) && !Is(cw, W("ui view widget")), told = Is(cw, W("config settings setting")); /* what is laid down there doesn't change while one plays */
            var k = e.Get(c.Id);
            var fs = (k?.Fields ?? new()).Where(f => f.Name != null && (!f.Static || f.At != 0) && !(e.Unreal && f.Name.StartsWith("Out ")) /* what a function gave back last */).ToList();
            if (!mine && !foe && !Is(cw, noise) && Bodily(fs.Select(f => Words(f.Name))))
                mine = true;
            // Unreal's stats hold two numbers each, what they are and what they are right now: a cheat takes both
            if (e.Unreal)
            {
                var whole = fs.Where(f => f.Name.EndsWith(".BaseValue")).Select(f => f.Name[..^10]).ToHashSet();
                fs = fs.Where(f => !f.Name.EndsWith(".BaseValue")).Select(f => f.Name.EndsWith(".CurrentValue") && whole.Contains(f.Name[..^13]) ? new Field { Name = f.Name[..^13], Kind = f.Kind, Type = f.Type, Offset = f.Offset, Owner = f.Owner } : f).ToList();
            }
            foreach (var x in Entries(e, c, fs.Where(f => own(f.Owner, f.Static)), score, living))
                yield return x;
            fs.AddRange(Listed(e, fs));
            string both = foe || mine ? "" : living > 1 ? " Whoever has a " + name + " gets it, enemies too." : "";
            Idea Make(string group, string title, string line, string why, string member, string of, double plus) => new()
            {
                Group = group,
                Title = title,
                Line = line,
                Why = why,
                Class = c,
                Member = member,
                Of = Sided(of ?? name, name) ? name : of ?? name,
                Living = living,
                Score = score + plus - 2.5 * (member == null ? 0 : Words(member).Count(trifle.Contains))
            };
            string Owner(string o) => string.IsNullOrEmpty(o) || Last(o) == Last(c.Name) ? name : Last(o);
            string At(string m) => $"{Q(c.Name)}, {Q(m)}";
            bool door = Backdoor(e, c), laws = Tabled(cw);
            bool mods = fs.Count(f => Words(f.Name) is { Length: > 1 } x && x[0] == "mod") > 3;
            var named = fs.Select(f => f.Name).ToHashSet();
            foreach (var f in fs)
            {
                if (f.Name.Length > 2 && f.Name[^1] == 'S' && !char.IsUpper(f.Name[^2]) && named.Contains(f.Name[..^1]))
                    continue; /* "speedS" beside "speed" is what was kept of it */
                if (f.Name.StartsWith("Id_"))
                    continue; /* the number a shader knows it by */
                var w = Words(Core(Bare(f.Name)));
                var part = e.Unreal ? Section(f.Name) : null;
                if (part != null && !Tabled(Words(part)))
                    part = null;
                if (part != null && Is(Words(part), W("cache cached new default preset previous last old")))
                    continue; /* a copy of the rules */
                if (w.Length > 6 && part == null || !own(f.Owner, f.Static))
                    continue;
                if (Counts(f.Kind) && f.Names == 0 && !f.Static && f.Name != "value__" && (Gauged(cw) && Filled(w) || !foe && Piled(cw) && Amount(w) && Things(cw) | fs.Any(x => !x.Static && Tagging(x.Name) && (x.Names != 0 || x.Kind == Kind.Pointer))))
                { // a class for any stat: its objects are health, mana and the rest; or for any thing one carries
                    var full = Filled(w) ? fs.FirstOrDefault(x => x != f && x.Kind == f.Kind && Words(x.Name) is var y && Is(y, most) && y.All(z => most.Contains(z) || z is "value" or "cached" or "amount" or "current" or "final")) : null;
                    foreach (var x in Sorts(c, f, full, name, !Gauged(cw), tags, Make, Owner(f.Owner)))
                        yield return x;
                    continue;
                }
                if (Holder(e, c, f, k => At(k), Make, Owner(f.Owner), foe) is { } held)
                {
                    foreach (var x in held)
                        yield return x;
                    continue;
                }
                if (mods && w[0] == "mod" && w.Length > 1 && (Truth(f) || f.Kind is Kind.Float or Kind.Double) && f.Names == 0)
                {
                    var said = Say(w[1..]);
                    yield return Truth(f) ? Make("Left by the developers", said + " is on", $"hold({At(f.Name)}, true)", "One of the switches this game has for changing its own rules.", f.Name, Owner(f.Owner), 3) : Make("Stronger", "2\u00D7 " + Low(said), $"times({At(f.Name)}, 2)", $"{f.Name} is one of the numbers this game has for changing its own rules. 0.5 would be half.", f.Name, Owner(f.Owner), 2);
                    continue;
                }
                if (Common(e, f, w, cw, foe, mine, door, At(f.Name), fs, Make, Owner(f.Owner), name) is { } usual)
                {
                    yield return usual;
                    continue;
                }
                if ((laws || part != null) && Rule(f, part != null ? Words(f.Name[(part.Length + 1)..]) : w, At(f.Name), Make, Owner(f.Owner), name) is { } law)
                {
                    yield return law;
                    continue;
                }
                if (w.Length > 6)
                    continue;
                if (f.Name.Contains('[') && f.Name.EndsWith("]") && !Hit(w) && Counts(f.Kind))
                {
                    yield return Make("Stronger", "More " + Low(Say(w)), $"times({At(f.Name)}, 2)", $"{Core(f.Name)} is one of the stats this game keeps by name. It is doubled." + both, f.Name, Owner(f.Owner), -0.5 * w.Length);
                    continue;
                }
                if (!foe && !Hit(w) && !told && Owned_(cw) && Tally(f, w) && !Is(w, shown_))
                {
                    yield return Make("Money and experience", "More " + Low(Say(w[^1] == "num" ? w[..^1] : w)), $"add({At(f.Name)}, 1)", "One more, each time you press it. It may be written into your save.", f.Name, Owner(f.Owner), -2 - 0.7 * w.Length);
                    continue;
                }
                if (!Hit(w))
                    continue;
                double plain = -0.7 * w.Count(x => !health.Contains(x) && !store.Contains(x) && !money.Contains(x) && x is not ("current" or "cur"));
                var of = Owner(f.Owner);
                if (Truth(f))
                {
                    if (Is(w, god) && !Is(w, through) && !Is(w, side) && !foe && !Is(w, enemy) && !Is(w, W("missile missiles projectile projectiles single non resistances")))
                        yield return Make("Stay alive", Say(w) + " is always on", $"hold({At(f.Name)}, true)", "A switch the game itself has." + both, f.Name, of, plain + 3);
                    else if (Is(w, dev) && !Is(w, side) && !Is(w, W("draw dump info message messages log line lines hierarchy range show display gizmo gizmos print")) && Does(w, cw))
                        yield return Make("Left by the developers", Say(w.Length > 2 && w[0] is "debug" or "cheat" ? w[1..] : w) + " is on", $"hold({At(f.Name)}, true)", "A switch from when the game was made.", f.Name, of, plain);
                    else if (!foe && w.Length is > 1 and < 6 && (w[0] is "always" or "infinite" or "unlimited" && !Is(w, noise) && !Is(w, W("show display hide scroll scrollbar tick visible spawn load send simulate multicast replicate relevant update localize localise present know log")) || w[0] is "no" && Is(w, W("cooldown recoil spread damage cost reload fall"))))
                        yield return Make("Stronger", Say(w), $"hold({At(f.Name)}, true)", "A switch the game itself has." + both, f.Name, of, plain + 2);
                    else if (Switch(f, w, foe, mine, At(f.Name), Make, of, plain, both, cw) is { } flip)
                        yield return flip;
                    continue;
                }
                if (!foe && f.Names == 0 && Clocked(f, w, cw, At(f.Name), Make, of, plain) is { } clock)
                {
                    yield return clock;
                    continue;
                }
                if (Counts(f.Kind) && !foe && f.Names == 0 && w.Length <= 3 && !(tires && w.Contains("fatigue")) && ill.Contains(w.Length > 1 && w[^1] is "amount" or "level" ? w[^2] : w[^1]) && !Is(w, side) && !Is(w, most) && (mine || Is(cw, carrier) || w.Length <= 2 && Is(cw, W("model state status survival condition set"))))
                {
                    yield return Make("Stay alive", "No " + Low(Say(w)), $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain + 2);
                    continue;
                }
                if (Counts(f.Kind) && !foe && Is(w, god) && f.Names == 0 && w.Length <= 5 && !Is(w, W("last count timer remaining left current layer type")))
                {
                    yield return Make("Stay alive", "Stay unharmed for longer", $"times({At(f.Name)}, 10)", $"{f.Name} is ten times as long." + both, f.Name, of, plain + 1);
                    continue;
                }
                if (Counts(f.Kind) && !foe && Is(cw, W("health vitals vital hp survival")) && Is(w, hurt) && !Is(w, passing) && !Is(w, W("cooldown over player flash")) && f.Names == 0)
                {
                    yield return Make("Stay alive", "Hits hurt less", $"times({At(f.Name)}, 0)", $"{f.Name} is 0. 0.5 would be half." + both, f.Name, of, plain + 1);
                    continue;
                }
                if (Counts(f.Kind) && (foe || Against(cw)) && (w[^1] == "damage" || w.Contains("damage") && w.Contains("per")) && !Is(cw, health) && w.Length <= 4 && f.Names == 0 && !Is(w, W("stun fatigue accum accumulated impact stagger poise heal")) && !Is(w, passing) && !Is(w, W("resistance resist reduction armor cooldown immunity to on received last threshold multiplier")))
                {
                    yield return Make("Stay alive", "Hits hurt less", $"times({At(f.Name)}, 0)", $"{f.Name} of every {name} is 0. 0.5 would be half.", f.Name, of, plain + 1);
                    continue;
                }
                if (!Counts(f.Kind) || f.Names != 0 || f.Offset < 0 && !f.Static)
                    continue;
                if (Begun(w, cw, foe) is { } from)
                {
                    yield return Make("Money and experience", "Start with more " + from, $"times({At(f.Name)}, 2)", $"{f.Name} is doubled. It counts from the next start on.", f.Name, of, plain + 1);
                    continue;
                }
                if (!foe && Feel(w, cw, mine) is { } feel)
                {
                    yield return Make(feel.group, feel.title, feel.to < 0 ? $"hold({At(f.Name)}, 0)" : $"times({At(f.Name)}, {feel.to.ToString(CultureInfo.InvariantCulture)})", (feel.to < 0 ? $"{f.Name} stays 0." : $"{f.Name} is {feel.to.ToString(CultureInfo.InvariantCulture)} times what it was.") + both, f.Name, of, plain + 1);
                    continue;
                }
                bool top = Is(w, most), vital = Is(w, health), strength = tires && w[^1] == "fatigue", kept = strength || Is(w, store) && Stored(w);
                if (!top && w.Length > 1 && (vital || kept) && Is(w, W("use uses reduce reduces consume consumes consumption spend sub decrease expend lost lose loss drain bleeding")))
                {
                    if (!foe && !Is(w, side) && !Is(w, W("time timer correction lost lose bleeding")))
                        yield return Make(vital ? "Stay alive" : "Never run out", "Costs nothing: " + Low(Say(w)), $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0.", f.Name, of, plain);
                    continue;
                } /* what is taken, not what is left */
                if ((vital || kept) && !top && !Is(w, side) && !told && !(vital && Is(cw, W("shop product vendor preview"))) && (strength || Ends(w[^1] == "level" && w.Length > 1 && f.Kind is Kind.Float or Kind.Double ? w[..^1] : w, vital ? health : store))) /* a fuel level in decimals is how much there is */
                {
                    var bare = w.Where(x => x is not ("current" or "cur")).ToArray();
                    bool Fits(string n)
                    {
                        var x = Words(Core(Bare(n))).Where(y => y != "get").ToArray();
                        return Is(x, most) && !Is(x, side) && x.Where(y => !most.Contains(y)).SequenceEqual(bare) || w.Length > bare.Length && x.Length == bare.Length + 1 && x.Contains("base") && x.Where(y => y != "base").SequenceEqual(bare);
                    }
                    if (foe)
                    {
                        if (vital)
                            yield return Make("Enemies", "Enemies die from one hit", $"limit({At(f.Name)}, 1)", $"{f.Name} of every {name} never goes above 1.", f.Name, of, plain + 3);
                        continue;
                    }
                    var max = fs.FirstOrDefault(x => x != f && Counts(x.Kind) && Fits(x.Name))?.Name ?? ms.FirstOrDefault(m => m.Takes.Count == 0 && !m.Generic && !m.Written && !m.Bare && Counts(m.Gives) && Fits(m.Name))?.Name;
                    var it = Say(w);
                    yield return Make(vital ? "Stay alive" : "Never run out", max != null ? it + " stays full" : it + " never goes down", max != null ? $"hold({At(f.Name)}, {Q(max)})" : $"hold({At(f.Name)})", (max != null ? $"{f.Name} is filled up to {max}." : $"{f.Name} may rise, but what is lost comes back.") + both, f.Name, of, plain + (max != null ? 2 : 0));
                }
                else if (!foe && top && vital && (mine || Is(cw, carrier)) && !Is(w, side) && Ends(w, health))
                    yield return Make("Stronger", "More " + Low(Say(w)), $"times({At(f.Name)}, 2)", $"{f.Name} is doubled.", f.Name, of, plain + 1);
                else if (!foe && top && kept && w.Length <= 3 && !Is(cw, W("bar widget ui exporter")) && (mine || Is(cw, carrier) || Owned_(cw)) && !Is(w, side) && Ends(w, store))
                    yield return Make("Stronger", "More " + Low(Say(w)), $"times({At(f.Name)}, 2)", $"{f.Name} is doubled.", f.Name, of, plain);
                else if (w[^1] == "used" && kept && !foe)
                    yield return Make("Never run out", Say(w[..^1]) + " never counts as used", $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain + 1);
                else if (!foe && !top && Is(w, money) && Is(w, W("multiplier mult modifier bonus gain rate")) && !Is(w, W("text ui label color time")))
                    yield return Make("Money and experience", "More " + string.Join(" ", w.Where(money.Contains)), $"times({At(f.Name)}, 2)", $"{f.Name} is doubled. Change the 2 to what you like.", f.Name, of, plain + 1);
                else if (!foe && !told && (w[^1] == "points" && Pointed(w) || w[^1] == "point" && Wallet(w) && f.Kind is Kind.Int32 or Kind.Int64 or Kind.Int16 || Is(w, money) && !top && !Is(w, side) && Ends(w, money)))
                {
                    bool few = w[^1] is "points" or "point";
                    yield return Make("Money and experience", $"5\u00D7 {Low(Say(w))}", $"gain({At(f.Name)}, 5)", $"Whenever {f.Name} rises, it rises five times as much.", f.Name, of, plain + (few ? 1 : 0));
                    yield return Make("Money and experience", $"More {Low(Say(w))}", $"add({At(f.Name)}, {(few ? 5 : 1000)})", "Added once, each time you press it.", f.Name + " once", of, plain - 1.5);
                }
                else if (Is(w, wait) && Is(w, hurt) && (mine || Is(cw, health)))
                {
                    if (!foe && !Is(w, W("last timer")))
                        yield return Make("Stay alive", "Stay unharmed for longer", $"times({At(f.Name)}, 10)", $"{f.Name}, the time after a hit in which nothing else hurts, is ten times as long." + both, f.Name, of, plain + 1);
                }
                else if (Is(w, wait) && !foe && !Is(w, enemy) /* theirs: they would never stop */ && !Is(w, W("dialogue bark voice line sound max multiplier reduction bonus rate speed percentage percent refill end ammo until")))
                    yield return Make("Never run out", Say(w) + " is over at once", $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain - 1);
                else if ((w.Contains("speed") || w.Contains("jump") && Is(w, W("force height power velocity strength impulse")) || w.Contains("movement") && Is(w, W("modifier multiplier acceleration mult")) || w.SequenceEqual(new[] { "air", "control" })) && !Is(w, W("animation anim rotation rotate turn camera bullet projectile text fade scroll attack last time normalized ratio cached input interp net internet lan engine exposure cloud weather wind snow rain fog sky threshold estimated motion equip curr current min lerp blend angular zoom debuff fall step stream")))
                {
                    bool jump = w.Contains("jump");
                    bool them = foe || Against(cw) || Is(w, enemy) && !Is(w, player);
                    if (!them && Strong(c, f, w, mine, cw, At(f.Name), Make, of, plain) is { } quick)
                        yield return quick;
                    else if (Is(cw, W("animation animator anim screen lantern pointer compass light lighting renderer camera cinemachine boulder")) || Is(w, W("volume light decay correction damp damping acc blending growing old prev previous cached saved check offset noise alpha")))
                        continue;
                    else if (them && Is(cw.Concat(w).ToArray(), W("weapon equip equipment bullet projectile recoil gun item")))
                        continue;
                    else
                        yield return them ? Make("Enemies", "Enemies stand still", $"times({At(f.Name)}, 0)", $"{f.Name} of every {name} is 0.", f.Name, of, plain) : Make("Movement", jump ? "Jump higher" : "Faster: " + Low(Say(w)), $"times({At(f.Name)}, 1.5)", $"{f.Name} is half as much again. Change the 1.5 to what you like." + both, f.Name, of, plain + (Is(w, move) ? 2 : 0));
                }
                else if (!foe && Strong(c, f, w, mine, cw, At(f.Name), Make, of, plain) is { } more)
                    yield return more;
                else if (!foe && Owned_(cw) && Tally(f, w))
                    yield return Make("Money and experience", "More " + Low(Say(w[^1] == "num" ? w[..^1] : w)), $"add({At(f.Name)}, 1)", "One more, each time you press it. It may be written into your save.", f.Name, of, plain - 2);
            }
            var told2 = new HashSet<string>();
            foreach (var x in Deeds(e, c, door, foe, ms, Make, Owner))
            {
                told2.Add(x.Member);
                yield return x;
            }
            if (!foe)
            {
                foreach (var x in Statues(e, c, fs, cw, Make, Owner))
                    yield return x;
                if (!door)
                    foreach (var x in Pairs(e, c, e.Methods(c.Id).Where(m => own(m.Owner, false)).ToList(), cw, mine, told2, Make, Owner))
                        yield return x;
            }
            if (door)
                yield break;
            HashSet<string> worded = null;
            foreach (var m in ms)
            {
                if (m.Generic || m.Abstract || m.Bare || m.Wrapper || m.Written && !e.Unreal || m.Name.StartsWith(".") || m.Name.Contains('<'))
                    continue;
                var w = Words(m.Name[(m.Name.LastIndexOf('.') + 1)..]);
                if (w.Length == 0 || m.Name.StartsWith("OnRep_") || e.Unreal && m.Name == "ReceiveHit" /* two things touched, nobody was hurt */ || w.Length > 5 || w[0] == "remove" && m.Name.StartsWith("remove_") || m.Name.StartsWith("add_") || Is(w, told_))
                    continue;
                bool nothing = m.Returns is "System.Void" or "void", yes = m.Returns is "System.Boolean" or "bool" or "Boolean";
                double plain = -0.6 * (w.Length - 1);
                var of = Owner(m.Owner);
                var full = c.Name + "." + m.Name;
                if (Plain(m, w, cw, foe, full, Make, of) is { } usual)
                {
                    yield return usual;
                    continue;
                }
                if (Worked(e, m, w, cw, foe, mine, worded ??= fs.Select(f => string.Join(" ", Words(f.Name))).ToHashSet(), full, Make, of, fits) is { } worked)
                {
                    yield return worked;
                    continue;
                }
                string Never() => $"always({Q(full)})";
                string Says(string v) => $"always({Q(full)}, {v})";
                bool setter = w[0] == "set", over = Is(w, W("finished finish over ready done complete completed elapsed expired ended off"));
                if (yes && Is(w, god) && !Is(w, through) && !foe && m.Takes.Count == 0 && !setter)
                    yield return Make("Stay alive", Say(w) + ": always yes", Says("true"), "The game asks this before it hurts someone." + both, m.Name, of, plain + 3);
                else if (!setter && Is(w, hurt) && (Is(w, taking) || w.Length == 1) && !Is(w, dealt) && (foe && !(w[0] == "get" && !nothing) /* what it deals, not what it takes */ || e.Unreal) && Hits.Of(e, x64, m) is { } amount)
                {
                    bool both_ = e.Unreal && !foe, own_ = cw.Contains("player"); /* only you have one */
                    string of_ = $"{m.Name} is what a hit calls, and {amount.Name} is how much it hurts.";
                    if (both_)
                        yield return Make("Stay alive", "Hits do nothing to you", $"damage({Q(full)}, 0, 1)", of_ + " Yours becomes 0; 0.5 would be half.", m.Name, of, plain + 6);
                    if (!own_)
                        yield return Make("Enemies", "One hit is enough", $"damage({Q(full)}, {(both_ ? "1, 1000" : "1000")})", of_ + " Everyone else gets 1000 times as much; 3 would be three times.", m.Name, of, plain + 6);
                }
                else if (!foe && !setter && !Is(w, enemy) && !w.Contains("collider") && Is(w, hurt) && (Is(w, taking) || w.Length == 1 && w[0] is "hurt" or "damage") && !w.Contains("get") | (nothing && w.Contains("damaged")) && !Is(w, dealt) && (nothing || yes || Counts(m.Gives)))
                    yield return Make("Stay alive", nothing ? "Hits do nothing" : "Hits count for nothing", nothing ? Never() : Says(yes ? "false" : "0"), $"{m.Sign} is what a hit calls." + both, m.Name, of, plain + 3);
                else if (mine && nothing && w.Length is > 1 and < 5 && w[0] is "apply" or "add" or "inflict" or "receive" && Is(w, afflict) && !Is(w, W("self remove clear enemy ui icon")) && !Is(cw, W("ui view")))
                    yield return Make("Stay alive", "Nothing ails you", Never(), $"{m.Sign} never runs. If good effects come this way too, they stay away as well.", m.Name, of, plain + 2);
                else if (yes && Sees(w) && (foe || Is(cw, W("ai sensor vision perception sight detection aggro senses")) && !mine))
                    yield return Make("Enemies", w.Contains("attack") ? "Enemies can't attack" : "Enemies don't notice you", Says("false"), $"{m.Name} always says no.", m.Name, of, plain + 2);
                else if (nothing && w.Length is 2 or 3 && w[0] == "spawn" && w[1..].All(x => enemy.Contains(x) || x is "wave" or "horde" or "random" or "next" or "new") && Is(w, enemy) && !Is(cw, W("debug cheat editor")))
                    yield return Make("Enemies", "Nothing new appears", Never(), $"{m.Sign} never runs. A game that waits for them to die may wait forever.", m.Name, of, plain + 1);
                else if (nothing && w.Length is > 1 and < 5 && w[0] is "award" or "unlock" or "give" or "grant" or "complete" or "trigger" or "earn" && Is(w, W("achievement achievements trophy")) && !Is(cw, W("ui view panel popup notification debug cheat test")) && Is(cw, W("achievement achievements manager handler game platform steam player trophy")))
                    yield return Make("Free and unlocked", "No achievements are given", Never(), $"{m.Sign} never runs: what you do with cheats on earns none.", m.Name, of, plain);
                else if (!foe && !setter && Counts(m.Gives) && Refund(w))
                    yield return Make("Money and experience", "Sell for the full price", Says(m.Gives is Kind.Float or Kind.Double && !Is(w, W("percent percentage")) ? "1" : "100"), $"{m.Name} always answers with the whole.", m.Name, of, plain + 1);
                else if (mine && nothing && w.Length <= 2 && Is(w, die) && !w.Contains("on"))
                    yield return Make("Stay alive", "Can't die", Never(), $"{m.Sign} never runs. Health can still reach zero.", m.Name, of, plain + 1);
                else if (nothing && !foe && w.Length > 1 && spend.Contains(w[0]) && (Is(w, store) && Stored(w[1..]) || Is(w, money) || Is(w, health) && mine))
                    yield return Make(Is(w, money) ? "Money and experience" : "Never run out", string.Join(" ", w[1..]) is var what ? char.ToUpperInvariant(what[0]) + what[1..] + " is never spent" : "", Never(), $"{m.Sign} does nothing." + both, m.Name, of, plain + 2);
                else if (yes && !foe && w.Length is > 1 and < 5 && w[0] is "can" && w[1] is "place" or "build")
                    yield return Make("Free and unlocked", "Build anywhere", Says("true"), $"{m.Name} always says yes.", m.Name, of, plain + 1);
                else if (yes && !foe && Is(w, afford) && Is(w, W("can has have is able")) && !Is(w, W("far close near old long big large time fast slow space room")))
                    yield return Make("Free and unlocked", "You can always afford it", Says("true"), $"{m.Name} always says yes.", m.Name, of, plain + 1);
                else if (!nothing && !yes && !foe && Counts(m.Gives) && !setter && Is(w, price) && !Is(w, W("sell sells selling sold refund resell")) && !Is(w, side.Except(price).ToHashSet()))
                    yield return Make("Free and unlocked", Say(w) + " is 0", Says("0"), $"{m.Name} always answers 0.", m.Name, of, plain);
                else if (yes && !foe && m.Takes.Count <= 1 && !setter && Is(w, W("unlocked owned")) && !Is(w, W("not achievement achievements seen notification popup")))
                    yield return Make("Free and unlocked", Say(w) + ": always yes", Says("true"), "What asks sees it unlocked. Some games write that down in the save.", m.Name, of, plain - 1);
                else if (yes && !foe && !setter && Is(w, wait) && Is(w, hurt) && (mine || Is(cw, health)) && m.Takes.Count == 0)
                    yield return Make("Stay alive", Say(w) + ": always yes", Says("true"), "As if you had just been hit: nothing else hurts for now." + both, m.Name, of, plain + 2);
                else if (!foe && !setter && Is(w, wait) && !(Is(w, hurt) && (mine || Is(cw, health))) && !Is(w, enemy) && !(yes && w[0] is "reload" or "recharge" or "can" or "should" or "has" or "try" && !over) && !Is(w, W("start set reset begin on update")) && (yes || Counts(m.Gives)))
                    yield return Make("Never run out", Say(w) + (yes ? over ? ": always yes" : ": always no" : " is 0"), Says(yes ? over ? "true" : "false" : "0"), $"{m.Name} always answers {(yes ? over ? "yes" : "no" : "0")}." + both, m.Name, of, plain - 1);
            }
        }
    }

    public sealed partial class AiTools
    {
        /// <summary>What a script does to the game for as long as it is on. Everything is put back when it ends.</summary>
        sealed class Jobs
        {
            readonly AiTools t; readonly Session S; public Jobs(AiTools t, Session s)
            {
                this.t = t;
                S = s;
            }
            /* what it has been seen doing */
            public readonly Proof Proof = new(); readonly List<Action> each = new(), back = new(); public bool Any => each.Count + back.Count > 0;
            public void Undo(Action a) => back.Add(a); public void Each(Action a) => each.Add(a);
            /// <summary>Also done when the game is let go while the cheat is on.</summary>
            public void Restore(Action a)
            {
                t.On(() => S.Leaving.Add(a));
                Undo(() => { a(); t.On(() => S.Leaving.Remove(a)); });
            }
            public void Tick()
            {
                Proof.Turn();
                foreach (var a in each)
                    a();
            } /* what was asked for now, and never again */
            public void Once()
            {
                Tick();
                each.Clear();
            }
            public void End()
            {
                foreach (var a in Enumerable.Reverse(back)) /* the last first: a later one may stand on an earlier */
                    try
                    {
                        a();
                    }
                    catch (Exception e) when (AiTools.Known(e)) { Log.Write("cheat put back: " + e.Message); }
            }

            sealed class Crowd
            {
                public ClassInfo C; public List<long> L = new(); public DateTime Next;
            }
            readonly Dictionary<(long, string), Crowd> crowds = new();
            /// <summary>The living objects of a class. Looking through the whole game takes a moment, so it is done again only every so often.</summary>
            List<long> All(ClassInfo c, string tag = null, Func<long, bool> only = null)
            {
                if (!crowds.TryGetValue((c.Id, tag), out var w))
                    crowds[(c.Id, tag)] = w = new()
                    {
                        C = c
                    };
                if (DateTime.UtcNow >= w.Next)
                {
                    var from = DateTime.UtcNow;
                    w.L = t.E.Instances(c.Id, 5000);
                    if (only != null)
                        w.L = w.L.Where(only).ToList();
                    var took = DateTime.UtcNow - from;
                    w.Next = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Max(1500, took.TotalMilliseconds * 8));
                }
                return w.L;
            }
            public List<long> Of(string cls)
            {
                var (name, only) = t.Told(cls);
                return All(t.Class(name), only == null ? null : cls, only);
            }
            /// <summary>Does something with one field of every living object, or with the one a class keeps.</summary>
            public void Each(string cls, string field, Action<long, long, Field> what, bool part = false)
            {
                Proof.Fields();
                if (cls.Contains(" > "))
                {
                    Along(cls, field, what);
                    return;
                }
                var e = t.E;
                var whole = cls;
                (cls, var only) = t.Told(cls);
                var c = t.Class(cls);
                if (field.IndexOfAny(new[] { '[', '.' }) > 0 && e.Get(c.Id).Fields?.Any(f => f.Name == field) != true)
                {
                    Through(c, field, what, whole, only);
                    return;
                }
                if (!part && e.Get(c.Id).Fields?.Any(f => f.Name == field + ".BaseValue") == true)
                    Each(whole, field + ".BaseValue", what, true); /* an Unreal stat is two numbers */
                var own = e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name == field) ?? (part ? null : e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name == field + ".CurrentValue")) ?? e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name.Equals(field, StringComparison.OrdinalIgnoreCase)) ?? e.Unnamed(field) ?? throw new ArgumentException($"{c.Name} has no field {field}.");
                if (own.Static && own.At == 0)
                    throw new InvalidOperationException($"The game hasn't used {c.Name} yet.");
                var kind = new Dictionary<long, long>();
                var native = e is UnityView ? e.Get(c.Id).Fields.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) : null;
                bool moves = e is not (UnityView or UnrealView or ReView or RedView or NetView or CppView);
                each.Add(() =>
                {
                    if (own.Static)
                    {
                        what(0, own.At, own);
                        return;
                    }
                    foreach (var o in All(c, only == null ? null : whole, only))
                        try
                        {
                            // the place may belong to something else by now, or to an object the engine has already destroyed
                            var k = e.ClassAt(o);
                            if (k == 0 || kind.TryGetValue(o, out var was) && was != k)
                                continue;
                            kind[o] = k;
                            if (native != null && t.G.ReadPtr(o + native.Offset) == 0)
                                continue;
                            var (at, f) = moves ? t.FieldOf(o, field) : (own.In(t.G, o), own);
                            what(o, at, f);
                        }
                        catch (BadAddress) { }
                });
            }
            /// <summary>One object, by the way that leads to it from the game's file.</summary>
            void Along(string way, string field, Action<long, long, Field> what)
            {
                var a = Address.Parse(way) ?? throw new ArgumentException($"{way} is no way to an object. One looks like game.exe+1A20 > 10 > 0.");
                if (a.Resolve(t.G) == 0)
                    throw new InvalidOperationException($"Nothing is at {way} right now. Try again once you play.");
                each.Add(() => { try { long o = a.Resolve(t.G); if (o == 0 || t.E.ClassAt(o) == 0) return; var (at, f) = t.FieldOf(o, field); what(o, at, f); } catch (BadAddress) { } });
            }
            /// <summary>What lies behind a field: in the structure, list or dictionary there. It is walked to anew each time, because the list may have been remade.</summary>
            void Through(ClassInfo c, string path, Action<long, long, Field> what, string tag, Func<long, bool> only)
            {
                var parts = Regex.Matches(path, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
                if (!t.S.Shapes.Fields(c.Id).Any(f => f.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith(parts[0] + ".", StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"{c.Name} has no field {parts[0]}.");
                var still = t.S.Shapes.Fields(c.Id).FirstOrDefault(f => f.Static && f.At != 0 && f.Name == parts[0]);
                each.Add(() => { foreach (var o in still != null ? new List<long> { 0 } : All(c, tag, only)) try { if (o != 0 && t.E.ClassAt(o) == 0) continue; var (at, f) = still != null ? t.Walk(still.At, still, parts, 1) : t.Walk(o, null, parts); if (Values.Size(f.Kind, t.G.PtrSize) is 0 || f.Kind == Kind.Pointer) throw new NotSupportedException($"{path} is a {f.Type}, not a number."); what(o, at, f); } catch (Exception x) when (x is BadAddress or InvalidOperationException or ArgumentException) { /* this one has no such thing right now */ } });
            }
            /// <summary>The same for one place: a saved value or an address. It is looked up anew each time, because what leads to it may lead elsewhere by now.</summary>
            public void Each(string place, Action<long, long, Field> what)
            {
                Proof.Fields();
                Kept Of() => t.On(() => S.Kept.FirstOrDefault(k => k.Name == place));
                if (Of() is { Code: not null })
                    throw new ArgumentException($"{place} is stored scrambled. Its lock in Values can hold it.");
                if (Of() == null)
                    Lead(place);
                each.Add(() => { long at; Field f; if (Of() is { } k) { at = k.At; f = new Field { Name = place, Kind = k.Kind }; } else try { (at, f) = Lead(place); } catch (Exception x) when (x is InvalidOperationException or BadAddress) { return; /* not there right now: a level is loading, or the player is gone */ } if (at == 0) return; try { what(at, at, f ?? new Field { Name = place, Kind = Kind.Int32 }); } catch (BadAddress) { } });
            }
            readonly Dictionary<string, (long at, long kind, DateTime when)> firsts = new();
            /// <summary>Where a place written as names leads right now. Its first object is remembered for a moment, because finding it means looking through the whole game.</summary>
            public (long at, Field f) Lead(string place)
            {
                var e = t.S.Shapes?.Engine;
                if (e is not UnrealView || t.On(() => S.Kept.Any(k => k.Name == place)) || place.IndexOf('.') is var dot && dot < 1 || Regex.IsMatch(place, "^(0x)?[0-9A-Fa-f]{4,16}\\b"))
                    return t.Place(place);
                var root = place[..dot];
                if (!firsts.TryGetValue(root, out var x) || DateTime.UtcNow - x.when > TimeSpan.FromSeconds(2) || e.ClassAt(x.at) != x.kind)
                {
                    if (t.ClassOf(root) is not { } c || e.Get(c.Id).Fields.Any(f => f.Static))
                        return t.Place(place);
                    long at = c.Name == "PlayerController" ? ((UnrealView)e).U.Controller() : 0;
                    if (at == 0)
                        at = Cheats.One(e, c.Id).at;
                    if (at == 0)
                        throw new InvalidOperationException($"No {c.Name} exists right now.");
                    firsts[root] = x = (at, e.ClassAt(at), DateTime.UtcNow);
                }
                return t.Place(x.at.ToString("X") + place[dot..]);
            }
            public double Get(long at, Field f)
            {
                Proof.Look(at);
                return Bit(f) is var b and >= 0 ? t.G.U8(at) >> b & 1 : Values.Number(f.Kind, t.G.Read(at, Values.Size(f.Kind, t.G.PtrSize)));
            }
            /// <summary>Writes a number while the cheat is on. What it finds there, and how often, is the proof that the cheat does something.</summary>
            /// <param name="answer">the game has just changed it, and this follows from that</param>
            public void Set(long at, Field f, double v, bool answer = false)
            {
                if (Proof.May(at, f, Get(at, f), Rounded(f, v), answer))
                    Write(at, f, v);
            }
            /// <summary>The same without counting: what puts things back.</summary>
            public void Back(long at, Field f, double v)
            {
                Proof.Returned(at, Rounded(f, v));
                Write(at, f, v);
            }
            void Write(long at, Field f, double v)
            {
                if (Bit(f) is var b and >= 0)
                {
                    int was = t.G.U8(at), now = v != 0 ? was | 1 << b : was & ~(1 << b);
                    if (now != was)
                        t.G.Write(at, new[] { (byte)now });
                    return;
                }
                var s = f.Kind is Kind.Float or Kind.Double ? v.ToString("R", CultureInfo.InvariantCulture) : ((long)Math.Round(v)).ToString();
                t.G.Write(at, Values.Parse(f.Kind, s, t.G.PtrSize) ?? throw new ArgumentException($"{s} doesn't fit {f.Name}."));
            }
            /// <summary>Unreal keeps up to eight switches in one byte.</summary>
            static int Bit(Field f) => f.Bit;
            public static double Rounded(Field f, double v) => f.Kind switch { Kind.Float => (float)v, Kind.Double => v, _ => Math.Round(v) };
        }

        List<Idea> ideas; IEngine ideasOf; int ideasFrom; readonly object looking = new();
        /// <summary>The cheats this game's names suggest; looked for once, and again when asked.</summary>
        public List<Idea> Ideas(bool again = false)
        {
            var e = E;
            // these load their scripts as the game goes on: a fight or a level brings new classes
            int own = e is GodotView or LuaView or JsView ? e.Classes().Count(c => c.Module == "game") : 0;
            lock (looking)
            {
                if (again || ideas == null || ideasOf != e || ideasFrom != own)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    ideas = PCEngine.Cheats.Find(e, x64: G.Is64, tags: Tags, roads: Roads, there: There(), fits: m => m.Code == 0 || Answers.Problem(G, m.Code, m.Gives) == null);
                    ideasOf = e;
                    ideasFrom = own;
                    Log.Write($"cheats: {ideas.Count} in {clock.Elapsed.TotalSeconds:0.0} s");
                }
                return ideas;
            }
        }
        string CheatsOf(Args a)
        {
            _ = G;
            var act = a.Str("do", "find");
            if (act == "find")
            {
                var l = Ideas(a.Yes("again")).Where(i => a.Str("find") is not { } w ? i.Best : Has(i.Title, w) || Has(i.Where, w) || Has(i.Group, w)).ToList();
                return Lines(l.Select((i, n) => $"{i.Group}: {i.Title}   {i.Line}   ({(i.Living == 0 ? "none exist now" : i.Living + " now")}) {i.Why}"), a.Int("max", 60), "Nothing in this game's names suggests a cheat. search finds values without names.");
            }
            if (act == "prove")
                return ProveOf(a);
            var name = a.Must("name");
            var it = On(() => S.Scripts.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (act == "steer")
                return SteerNow(a, name);
            if (act == "make")
            {
                var t = a.Must("line");
                if (LuaCheck(t) is { } bad)
                    throw new ArgumentException(bad);
                if (it != null && it.Text.Trim() != t.Trim())
                    throw new ArgumentException($"There is already a script named {name}.");
                if (it == null)
                    On(() => { it = new SavedScript(S, name, t) { Lua = true, Group = "Cheats" }; S.Scripts.Add(it); S.SaveScripts(); });
                act = "on";
            }
            if (it == null)
                throw new ArgumentException($"There is no cheat {name}. do=make makes one.");
            switch (act)
            {
                case "on":
                    On(() => { it.Problem = null; it.On = true; });
                    bool once = PCEngine.Cheats.Once(it.Text);
                    for (int n = 0; n < (once ? 500 : 1500) && it.On && !it.Ready; n++)
                        System.Threading.Thread.Sleep(10);
                    if (it.Problem is { } why)
                    {
                        if (a.Str("do") == "make")
                            On(() => { S.Scripts.Remove(it); S.SaveScripts(); });
                        throw new InvalidOperationException(why);
                    }
                    return name + (once ? it.On ? " is still at it." : " is done." : " is on.");
                case "submit":
                    var (title, body) = On(() => Submit.Text(S, new[] { it }));
                    var (url, whole) = Submit.Url(title, body);
                    return $"Nothing was sent. The user can read it over and send it here, with a GitHub account:\n{url}\n{(whole ? "" : "It is too long for the address, so it has to be pasted there. ")}The text:\n\n{title}\n\n{body}";
                case "off":
                    On(() => it.On = false);
                    Task.WaitAny(it.Ended, Task.Delay(3000));
                    return name + " is off.";
                case "remove":
                    On(() => { it.On = false; S.Scripts.Remove(it); S.SaveScripts(); });
                    Task.WaitAny(it.Ended, Task.Delay(3000));
                    return name + " is gone.";
                default:
                    throw new ArgumentException("do: find, make, steer, prove, on, off, remove or submit.");
            }
        }

        /// <summary>What is wrong with a pattern of bytes; null when nothing is.</summary>
        static string Sig(string s) => Regex.IsMatch(Regex.Replace(s.Trim(), @"^([^+|]*[^+|\s]) \| (?=\w)", "$1 "), @"^(\+[0-9A-Fa-f]+(\s+|$))?(([0-9A-Fa-f]{2}|\?\??)(\s+|$))*$") && s.Trim() != "" && (s.StartsWith("+") || !s.TrimStart().StartsWith("?")) ? null : "The bytes to look for look like 48 8B ?? 05, or +1A20 48 8B for a fixed place.";
        /// <summary>A change to the code as a cheat of one line that finds its place again. The change is taken back; the cheat makes it from now on.</summary>
        public string CheatOf(Session.Change c, string name)
        {
            if (c.Method != null)
                throw new InvalidOperationException("Use always(...) for a function with a name.");
            var m = S.ModuleAt(c.At) ?? throw new InvalidOperationException("This code isn't in one of the game's files, so it can't be found again.");
            var now = c.Patch.Now;
            if (S.Scripts.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"There is already a script named {name}.");
            S.PutBack(c);
            if (Code.Signature(G, m, c.At) is not { } sign)
            {
                S.Replace(c.At, now, c.Name);
                throw new InvalidOperationException("No pattern of up to 96 bytes finds only this place.");
            }
            var line = $"patch(\"{sign}\", \"{string.Join(" ", now.Select(b => b.ToString("X2")))}\"{(m.Base == G.Main.Base ? "" : $", 0, \"{m.Name}\"")})";
            var it = new SavedScript(S, name, line) { Lua = true, Group = "Cheats" };
            S.Scripts.Add(it);
            S.SaveScripts();
            it.On = true;
            return line;
        }

        /// <summary>The function a text names, when it is one that answers a number and no field is called that.</summary>
        GameMethod Answering(string s)
        {
            int dot = s.LastIndexOf('.');
            if (dot < 1 || S.Shapes?.Engine == null || ClassOf(s[..dot]) is not { } c || E.Get(c.Id)?.Fields?.Any(f => f.Name == s[(dot + 1)..]) == true)
                return null;
            GameMethod m;
            try
            {
                m = Method(s);
            }
            catch (ArgumentException) { return null; }
            return Answers.Can(E, m) ? m : throw new NotSupportedException($"{m.Sign} answers no number that can be multiplied here.");
        }
        readonly Dictionary<string, byte[]> spots = new();
        /// <summary>The lines cheats are made of: always, hold, limit, gain and times.</summary>
        Jobs CheatWords(Moon.Script l, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            var j = new Jobs(this, S);
            var nil = Moon.DynValue.Nil;
            string Text(Moon.CallbackArguments a, int i, string what) => i < a.Count && a[i].Type == Moon.DataType.String ? a[i].String : throw new ArgumentException(what + " is missing.");
            double Number(Moon.CallbackArguments a, int i, string what) => i < a.Count && a[i].Type == Moon.DataType.Number ? a[i].Number : throw new ArgumentException(what + " is missing.");
            // "Class", "field" and a number, or one place and a number
            bool Pair(Moon.CallbackArguments a) => a.Count > 1 && a[1].Type == Moon.DataType.String;
            void Each(Moon.CallbackArguments a, Action<long, long, Field> what)
            {
                if (Pair(a))
                    j.Each(a[0].CastToString(), a[1].String, what);
                else
                    j.Each(Text(a, 0, "The class and field, or the place"), what);
            }
            double By(Moon.CallbackArguments a, string what) => Number(a, Pair(a) ? 2 : 1, what);
            SteerWord(j, fn);
            fn("always", a =>
            {
                var m = Method(Text(a, 0, "The function"));
                var v = a.Count > 1 && a[1].IsNotNil() ? Plain(a[1]) : null;
                if (m.Written)
                {
                    var e = E;
                    var g = G;
                    foreach (var x in Same(m))
                    {
                        if (e.Always(x, v) is { } not)
                            throw new InvalidOperationException(not);
                        j.Undo(() => { if (g.Alive && S.Speaker == e) e.Always(x, null, true); });
                    }
                    return nil;
                }
                long at = CodeOf(m);
                Session.Change made = null;
                var p = G;
                if (On(() => { if (S.Changes.Any(c => at < c.At + c.Length && c.At <= at)) return $"{m.Owner}.{m.Name} is already changed. Put that back first."; var bad = S.Always(m, at, v); if (bad == null) made = S.Changes[^1]; return bad; }) is { } why)
                    throw new InvalidOperationException(why);
                if (made.Runs != 0)
                    j.Proof.Code("The game asked {0}, and got your answer.", () => p.TryRead(made.Runs, 4, out var n) ? BitConverter.ToInt32(n) : 0);
                j.Undo(() => On(() => { if (S.Game == p && S.Changes.Contains(made)) S.PutBack(made); }));
                return nil;
            });
            // a line of the game's own scripts: rewrite("Player.Hurt", "health -= amount", "health -= 0")
            fn("rewrite", a =>
            {
                string name = Text(a, 0, "The script"), old = Text(a, 1, "What it says now").Replace("\r", ""), put = Text(a, 2, "What it should say").Replace("\r", "");
                var e = Speaker;
                var c = Scripted(name);
                int Many(string t, string x) => t.Split(x).Length - 1;
                string Swap(string t, string x, string y)
                {
                    int i = t.IndexOf(x, StringComparison.Ordinal);
                    return t[..i] + y + t[(i + x.Length)..];
                }
                var now = e.Source(c.Id) ?? throw new InvalidOperationException(e.SourceWhy ?? $"{name} has no script text.");
                if (Many(now, old) is var n && n != 1)
                    throw new InvalidOperationException(n == 0 ? $"{name} doesn't say that: this is another version of the game, or it is changed already." : $"{name} says that {n} times. Take more of what is around it.");
                if (e.Rewrite(c.Id, Swap(now, old, put)) is { } why)
                    throw new InvalidOperationException(why.StartsWith("Line ") ? $"{name}, l{why[1..]}" : why);
                var g = G;
                int before = put == "" ? 0 : Many(now[..now.IndexOf(old, StringComparison.Ordinal)], put), after = put == "" ? 0 : Many(e.Source(c.Id) ?? "", put); // the new text may stand elsewhere too: this one is known by how many come before it
                j.Undo(() => { if (!g.Alive || S.Speaker != e) return; var t = e.Source(c.Id); if (t == null) return; int at = -1; if (put != "" && Many(t, put) == after) for (int k = 0; k <= before; k++) at = t.IndexOf(put, at + (k == 0 ? 1 : put.Length), StringComparison.Ordinal); var bad = at < 0 ? "it was changed again since then. Put back in Source returns to the game's own version." : e.Rewrite(c.Id, t[..at] + old + t[(at + put.Length)..]); if (bad != null) On(() => S.Say($"{name}: {bad}")); });
                return nil;
            });
            // the lines of a script that have a text do nothing: skip("CraftingSystem.CraftItem", "RemoveItem")
            fn("skip", a =>
            {
                string name = Text(a, 0, "The script"), has = Text(a, 1, "What the line says");
                if (has.Trim() == "")
                    throw new ArgumentException("What the line says is missing.");
                var e = Speaker;
                var c = Scripted(name);
                var now = e.Source(c.Id) ?? throw new InvalidOperationException(e.SourceWhy ?? $"{name} has no script text.");
                string off = e.Tongue switch
                {
                    "Lua" => "-- ",
                    "GDScript" => "# ",
                    _ => "// "
                };
                var l = now.Split('\n');
                var hit = Enumerable.Range(0, l.Length).Where(i => l[i].Contains(has, StringComparison.Ordinal) && !l[i].TrimStart().StartsWith(off.Trim())).ToList();
                if (hit.Count == 0)
                    throw new InvalidOperationException(l.Any(x => x.Contains(has)) ? $"{name} skips that already." : $"{name} has no line with that: this is another version of the game, or it is changed already.");
                var was = hit.Select(i => l[i]).ToList();
                foreach (int i in hit)
                {
                    int at = l[i].Length - l[i].TrimStart().Length;
                    l[i] = l[i][..at] + off + l[i][at..];
                }
                if (e.Rewrite(c.Id, string.Join('\n', l)) is { } why)
                    throw new InvalidOperationException(why.StartsWith("Line ") ? $"{name}, l{why[1..]}" : why);
                var put = hit.Select(i => (text: l[i], before: l.Take(i).Count(x => x == l[i]))).ToList();
                var g = G;
                j.Undo(() => { if (!g.Alive || S.Speaker != e || e.Source(c.Id) is not { } t) return; var n = t.Split('\n'); var back = put.Select(x => Enumerable.Range(0, n.Length).Where(i => n[i] == x.text).Skip(x.before).DefaultIfEmpty(-1).First()).ToList(); var bad = back.Contains(-1) ? "it was changed again since then. Put back in Source returns to the game's own version." : null; if (bad == null) { for (int k = 0; k < back.Count; k++) n[back[k]] = was[k]; bad = e.Rewrite(c.Id, string.Join('\n', n)); } if (bad != null) On(() => S.Say($"{name}: {bad}")); });
                return nil;
            });
            // patch("48 8B ?? 05", "90 90 90"[, how far in[, "file.dll"]])
            fn("patch", a =>
            {
                string sign = Text(a, 0, "The bytes to look for"), put = Text(a, 1, "The bytes to put there");
                if (Sig(sign) is { } bad)
                    throw new ArgumentException(bad);
                if (!Regex.IsMatch(put, @"^\s*[0-9A-Fa-f]{2}(\s*[0-9A-Fa-f]{2})*\s*$"))
                    throw new ArgumentException("The bytes to put there look like 90 90 90.");
                var b = Convert.FromHexString(Regex.Replace(put, @"\s", ""));
                int into = a.Count > 2 && a[2].IsNotNil() ? (int)Number(a, 2, "How far in") : 0;
                var p = G;
                string file = a.Count > 3 ? a[3].CastToString() : null;
                var m = file == null ? p.Main : p.Mod(file) ?? throw new ArgumentException($"The game has no file {file}.");
                long at = Lore.Find(p, m, sign);
                if (at == 0)
                    throw new InvalidOperationException(sign.StartsWith("+") ? "Other code is there: this is another version of the game, or it is changed already." : p.ScanAll(m, sign, 2).Count == 0 ? "The game has no such code: this is another version of it, or it is changed already." : "The game has code like that in more than one place.");
                at += into;
                Session.Change made = null;
                if (On(() => { if (S.Changes.Any(c => at < c.At + c.Length && c.At < at + b.Length)) return "This code is already changed. Put that back first."; S.Replace(at, b, S.Scripts.FirstOrDefault(x => x.On && x.Text.Contains(sign))?.Name ?? "Cheat"); made = S.Changes[^1]; MainWindow.Now?.ShowChanges(); return null; }) is { } why)
                    throw new InvalidOperationException(why);
                j.Undo(() => On(() => { if (S.Game == p && S.Changes.Contains(made)) { S.PutBack(made); MainWindow.Now?.ShowChanges(); } }));
                return nil;
            });
            // the settings id Tech games keep from their making: setting("g_infiniteAmmo", 1)
            fn("setting", a =>
            {
                var name = Text(a, 0, "The setting");
                double v = Number(a, 1, "Its value");
                var p = G;
                if (!IdSettings.Of(p).TryGetValue(name, out long at))
                    throw new ArgumentException(IdSettings.Of(p).Count == 0 ? "This game keeps no settings PCEngine can find." : $"The game has no setting {name}.");
                var was = p.Read(at, 8);
                var now = BitConverter.GetBytes((int)v).Concat(BitConverter.GetBytes((float)v)).ToArray();
                void Put()
                {
                    try
                    {
                        if (!p.Read(at, 8).SequenceEqual(now))
                            p.Write(at, now);
                    }
                    catch (BadAddress) { }
                }
                Put();
                j.Each(Put); /* loading a level puts some back */
                j.Restore(() => { try { if (p.Alive) p.Write(at, was); } catch (BadAddress) { } });
                return nil;
            });
            fn("hold", a =>
            {
                string cls = Text(a, 0, "The class and field, or the place"), field = Pair(a) ? a[1].String : null;
                int n = field == null ? 1 : 2;
                var to = a.Count > n ? a[n] : nil;
                bool picked = false;
                if (to.Type == Moon.DataType.String && field != null && !cls.Contains(" > ") && E.Get(Class(Told(cls).cls).Id).Fields?.FirstOrDefault(f => f.Name == field) is { Names: not 0 } pick)
                {
                    picked = true;
                    to = double.TryParse(S.Shapes.Typed(pick.Names, to.String, Values.Size(pick.Kind, G.PtrSize)), NumberStyles.Float, CultureInfo.InvariantCulture, out var chosen) ? Moon.DynValue.NewNumber(chosen) : throw new ArgumentException($"{field} is never {to.String}. It can be: {Cheats.Choices(E, pick.Names)}.");
                } // a choice by its name
                if (to.Type == Moon.DataType.Boolean || to.Type == Moon.DataType.Number)
                {
                    double v = to.Type == Moon.DataType.Boolean ? to.Boolean ? 1 : 0 : to.Number;
                    var was = new Dictionary<(long o, long at), (Field f, double v, long k)>();
                    Each(a, (o, at, f) => { var now = j.Get(at, f); if (now == Jobs.Rounded(f, v)) return; was.TryAdd((o, at), (f, now, o == 0 || o == at ? 0 : E.ClassAt(o))); j.Set(at, f, v); });
                    // a switch goes back to how the game had it, and so does a number the game itself never changed, like a price; one it uses stays as it is now
                    j.Restore(() => { foreach (var ((o, at), x) in was) try { if ((picked || to.Type == Moon.DataType.Boolean || j.Proof.Untouched(at)) && (x.k == 0 || E.ClassAt(o) == x.k) && j.Get(at, x.f) == Jobs.Rounded(x.f, v)) j.Back(at, x.f, x.v); } catch (BadAddress) { } });
                    return nil;
                }
                if (to.Type == Moon.DataType.String) // filled up to what another field or function of the same object says
                {
                    if (cls.Contains(" > "))
                    {
                        j.Each(cls, field, (o, at, f) => { var (there, g) = FieldOf(o, to.String); double top = j.Get(there, g); if (double.IsFinite(top) && j.Get(at, f) < Jobs.Rounded(f, top)) j.Set(at, f, top); });
                        return nil;
                    }
                    var c = Class(Told(cls).cls);
                    var name = to.String;
                    if (name.IndexOf('[') > 0 || name.Contains('.') && E.Get(c.Id).Fields?.Any(f => f.Name == name) != true)
                    {
                        var way = Regex.Matches(name, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray();
                        j.Each(cls, field, (o, at, f) => { var (there, g) = Walk(o, null, way); double most = j.Get(there, g); if (double.IsFinite(most) && j.Get(at, f) < Jobs.Rounded(f, most)) j.Set(at, f, most); });
                        return nil;
                    }
                    var other = E.Get(c.Id).Fields.FirstOrDefault(f => f.Name == name) ?? E.Unnamed(name) ?? E.Get(c.Id).Fields.FirstOrDefault(f => f.Name == name + ".CurrentValue");
                    var ask = other == null ? E.Methods(c.Id).FirstOrDefault(m => m.Name == name && m.Takes.Count == 0) ?? throw new ArgumentException($"{c.Name} has no field or function {name}.") : null;
                    var told = new Dictionary<long, (DateTime at, double v)>();
                    double Most(long o)
                    {
                        if (other != null)
                            return j.Get(other.Static ? other.At : other.In(G, o), other);
                        if (told.TryGetValue(o, out var t) && DateTime.UtcNow - t.at < TimeSpan.FromSeconds(3))
                            return t.v;
                        double.TryParse(E.Invoke(ask, o, Array.Empty<string>()), NumberStyles.Float, CultureInfo.InvariantCulture, out var v);
                        told[o] = (DateTime.UtcNow, v);
                        return v;
                    }
                    j.Each(cls, field, (o, at, f) => { double v = j.Get(at, f); if (ask != null && v <= 0) return; /* not in play: its functions may not be ready */ double most = Most(o); if (double.IsFinite(most) && v < Jobs.Rounded(f, most)) j.Set(at, f, most); });
                    return nil;
                }
                var best = new Dictionary<long, double>();
                Each(a, (o, at, f) => { double v = j.Get(at, f); if (!best.TryGetValue(at, out var b) || v > b) best[at] = v; else if (v < b) j.Set(at, f, b); });
                return nil;
            });
            // damage("Class.Function", everyone) or damage("Class.Function", you, others)
            fn("damage", a =>
            {
                var m = Method(Text(a, 0, "The function"));
                double you = Number(a, 1, "How many times as much it hurts"), others = a.Count > 2 && a[2].IsNotNil() ? Number(a, 2, "How many times as much it hurts everyone else") : you;
                var p = G;
                if (you < 0 || others < 0)
                    throw new ArgumentException("Less than nothing would heal. 0 is no damage.");
                var u = E as UnrealView;
                if (you != others && u == null)
                    throw new NotSupportedException("Only in Unreal games does the engine say which body is yours. Take the function of the player's class or the enemies' class, with one number.");
                var what = Hits.Of(E, p.Is64, m) ?? throw new NotSupportedException($"{m.Sign} takes no damage that can be made more or less. always(...) can stop it altogether.");
                Hits h = null;
                long at = 0, me = -1;
                void Put()
                {
                    long now = CodeOf(m);
                    if (now == at)
                        return;
                    if (On(() => S.Calls.TryGetValue(now, out var n) && n.StartsWith("Shared")))
                        throw new InvalidOperationException("Other functions share this code, so changing it would change them too.");
                    if (On(() => S.Changes.Any(c => now < c.At + c.Length && c.At <= now)))
                        throw new InvalidOperationException($"{m.Owner}.{m.Name} is already changed. Put that back first.");
                    h?.Set(false);
                    h = new Hits(p, now, what, you, others);
                    at = now;
                    me = -1;
                }
                // the function may be the body's own, or that of a part of it
                void Who()
                {
                    if (you == others)
                        return;
                    long body = u.Me(), k = body == 0 ? 0 : u.ClassAt(body);
                    long cls = Class(m.Owner).Id, mine = body == 0 ? 0 : u.U.IsA(k, cls) ? body : j.Of(m.Owner).FirstOrDefault(o => u.U.OuterOf(o) == body);
                    if (mine != me)
                    {
                        h.Player(me = mine);
                        h.Set(mine != 0);
                    }
                }
                Put();
                j.Proof.Code("Somebody was hit {0}, and the cheat decided how much it hurt.", () => h.Ran);
                Who();
                if (you == others)
                    h.Set(true);
                else if (me == 0)
                    throw new InvalidOperationException($"You have no body with {m.Owner} right now. Try again while you play.");
                var next = DateTime.UtcNow.AddSeconds(1);
                j.Each(() => { if (DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddSeconds(0.5); try { if (E.Moves) Put(); Who(); if (you == others) h.Set(true); } catch (BadAddress) { } });
                j.Restore(() => h.Set(false));
                return nil;
            });
            // everyone but the player
            fn("others", a =>
            {
                if (E is not UnrealView u)
                    throw new NotSupportedException("others works in Unreal games, where the engine knows which body is yours.");
                double v = Number(a, 2, "The value");
                var was = new Dictionary<long, (long o, long k, Field f, double v)>();
                long me = 0;
                int turn = 0;
                j.Each(Text(a, 0, "The class"), Text(a, 1, "The field"), (o, at, f) => { if (turn++ % 64 == 0 || me == 0) me = u.Me(); if (me == 0 || o == me || o == 0) return; var now = j.Get(at, f); if (now == Jobs.Rounded(f, v)) return; was.TryAdd(at, (o, E.ClassAt(o), f, now)); j.Set(at, f, v); });
                j.Restore(() => { foreach (var (at, x) in was) try { if (E.ClassAt(x.o) == x.k && j.Get(at, x.f) == Jobs.Rounded(x.f, v)) j.Back(at, x.f, x.v); } catch (BadAddress) { } });
                return nil;
            });
            // calls a function of one object again and again
            fn("keep", a =>
            {
                string place = Text(a, 0, "The object"), name = Text(a, 1, "The function");
                var given = Enumerable.Range(2, Math.Max(0, a.Count - 2)).Select(i => Plain(a[i])).ToArray();
                var next = DateTime.MinValue;
                long kind = 0;
                GameMethod m = null;
                bool told = false;
                void Go()
                {
                    var (at, f) = j.Lead(place);
                    long o = f != null ? E.Plain(G.ReadPtr(at)) : at, k = o == 0 ? 0 : E.ClassAt(o);
                    if (k == 0)
                        throw new InvalidOperationException($"{place} is no object right now.");
                    if (k != kind)
                    {
                        m = E.Methods(k).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && x.Takes.Count == given.Length) ?? throw new ArgumentException($"{E.Get(k).Name} has no function {name} that takes {GameMethod.Count(given.Length)}.");
                        kind = k;
                    }
                    E.Invoke(m, o, given);
                    j.Proof.Did(1);
                }
                Go();
                j.Each(() => { if (DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddMilliseconds(250); try { Go(); } catch (Exception x) when (AiTools.Known(x)) { if (!told) Log.Write($"keep {place}.{name}: {x.Message}"); told = true; } });
                return nil;
            });
            fn("limit", a => { double v = By(a, "The most it may be"); var was = new Dictionary<(long o, long at), (Field f, double v, long k)>(); long me = 0; int turn = 0; bool not = a.Count > 3 && a[3].CastToString() == "others"; if (not && E is not CppView) throw new NotSupportedException("Only for games in C++. Elsewhere name the class of the others."); var kind = not ? Class(a[0].CastToString()).Id : 0; if (not && ((CppView)E).Mine(kind) == null) throw new InvalidOperationException("PCEngine can't tell yet which one is you. Try again once you play."); Each(a, (o, at, f) => { if (not) { if (turn++ % 64 == 0 || me == 0) me = ((CppView)E).Mine(kind)?.At ?? 0; if (me == 0 || o == me) return; } if (j.Get(at, f) is var now && now > Jobs.Rounded(f, v)) { was.TryAdd((o, at), (f, now, o == 0 || o == at ? 0 : E.ClassAt(o))); j.Set(at, f, v); } }); j.Restore(() => { foreach (var ((o, at), x) in was) try { if (j.Proof.Untouched(at) && (x.k == 0 || E.ClassAt(o) == x.k) && j.Get(at, x.f) == Jobs.Rounded(x.f, v)) j.Back(at, x.f, x.v); } catch (BadAddress) { } }); return nil; });
            // what others lose, and what you lose, counts this many times
            fn("harm", a =>
            {
                if (E is not CppView v)
                    throw new NotSupportedException("harm is for games in C++. Elsewhere damage(...) changes the function that hurts.");
                var c = Class(Text(a, 0, "The class"));
                double others = Number(a, 2, "How many times as much others lose"), you = a.Count > 3 ? Number(a, 3, "How many times as much you lose") : 1;
                if (v.Mine(c.Id) == null)
                    throw new InvalidOperationException("PCEngine can't tell yet which one is you. Try again once you play.");
                var last = new Dictionary<long, double>();
                long me = 0;
                int turn = 0;
                // never quite to nothing: games look at who falls only when they are hit, so the next hit does it
                j.Each(c.Name, Text(a, 1, "The field"), (o, at, f) => { if (turn++ % 64 == 0 || me == 0) me = v.Mine(c.Id)?.At ?? 0; if (me == 0) return; double now = j.Get(at, f), by = o == me ? you : others; if (last.TryGetValue(at, out var was) && now < was && now > 0 && was > 0 && by != 1) { now = Jobs.Rounded(f, Math.Max(1, was - (was - now) * by)); j.Set(at, f, now, true); } last[at] = now; });
                return nil;
            });
            fn("add", a => { double n = By(a, "How much"); int done = 0; Each(a, (o, at, f) => { j.Set(at, f, j.Get(at, f) + n); done++; }); j.Once(); return done > 0 ? nil : throw new InvalidOperationException("There is nothing to add to right now."); });
            fn("spot", a => { if (a.Count == 0) spots[G.Name] = Body().Stand().SelectMany(BitConverter.GetBytes).ToArray(); else Each(a, (o, at, f) => spots[G.Name] = G.Read(at, 12)); j.Once(); return spots.ContainsKey(G.Name) ? nil : throw new InvalidOperationException("You stand nowhere right now."); });
            fn("back", a => { if (!spots.TryGetValue(G.Name, out var where)) throw new InvalidOperationException("Remember a place first."); if (a.Count == 0) Body().Put(Enumerable.Range(0, 3).Select(i => BitConverter.ToSingle(where, 4 * i)).ToArray()); else Each(a, (o, at, f) => G.Write(at, where)); j.Once(); return nil; });
            fn("gain", a =>
            {
                double by = By(a, "How many times as much");
                var last = new Dictionary<long, double>();
                Each(a, (o, at, f) =>
                {
                    // shortcut: a rise from nothing to over 100 is taken for a save being loaded; ask for the biggest real gain if a game hands out that much at once
                    double v = j.Get(at, f);
                    if (last.TryGetValue(at, out var was) && v > was && !(was == 0 && v > 100))
                    {
                        v = Jobs.Rounded(f, was + (v - was) * by);
                        j.Set(at, f, v, true);
                    }
                    last[at] = v;
                });
                return nil;
            });
            fn("times", a =>
            {
                if (!Pair(a) && Answering(Text(a, 0, "The class and field, or the function")) is { } m)
                {
                    double much = Number(a, 1, "How many times as much");
                    if (much < 0)
                        throw new ArgumentException("0 is the least.");
                    var g = G;
                    Answers h = null;
                    long at = 0;
                    void Put()
                    {
                        long now = CodeOf(m);
                        if (now == at)
                            return;
                        if (On(() => S.Calls.TryGetValue(now, out var n) && n.StartsWith("Shared")))
                            throw new InvalidOperationException("Other functions share this code, so changing it would change them too.");
                        var fresh = new Answers(g, now, m.Gives, much);
                        if (On(() => S.Changes.Any(c => fresh.Meets(c.At, c.Length))))
                            throw new InvalidOperationException($"{m.Owner}.{m.Name} is already changed. Put that back first.");
                        h?.Set(false);
                        h = fresh;
                        at = now;
                        h.Set(true);
                    }
                    Put();
                    j.Proof.Code("The game asked for it {0}, and got your number.", () => h.Ran);
                    var next = DateTime.UtcNow.AddSeconds(1);
                    j.Each(() => { if (!E.Moves || DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddSeconds(0.5); try { Put(); } catch (BadAddress) { } });
                    j.Restore(() => h.Set(false));
                    return nil;
                }
                double by = By(a, "How many times as much");
                var was = new Dictionary<long, (double from, double to, Field f)>();
                var p = G;
                Each(a, (o, at, f) =>
                {
                    // when the game sets it anew that counts as the real value, unless it grew out of ours
                    double v = j.Get(at, f);
                    if (was.TryGetValue(at, out var x) && (v == x.to || Math.Abs(v) > Math.Abs(x.from) * 1.001))
                        return;
                    double to = Jobs.Rounded(f, v * by);
                    if (to != v)
                        j.Set(at, f, to);
                    was[at] = (v, to, f);
                });
                void Back()
                {
                    foreach (var (at, x) in was)
                        try
                        {
                            if (p.Alive && j.Get(at, x.f) == x.to)
                                j.Back(at, x.f, x.from);
                        }
                        catch (BadAddress) { }
                }
                j.Restore(Back);
                return nil;
            });
            DeedWords(j, fn);
            BodyWords(j, fn);
            RedWords(j, fn);
            StoryWords(l, j, fn);
            return j;
        }
    }
}
