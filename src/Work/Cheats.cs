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
    public sealed class Idea { public string Group { get; init; } public string Title { get; init; } public string Line { get; init; } public string Why { get; init; } public ClassInfo Class; public string Member { get; init; } public string Of { get; init; } public int Living { get; set; } public double Score; /* one of the best of its group; the others are found by typing */ public bool Best = true; /* this and everything else that could do the same, likeliest first; only the first of them has it */ public List<Idea> Ways; public string Where => Member == null ? Of : Of + "." + Member; }

    /// <summary>
    /// Finds cheats by the words game makers use. Nearly every game calls its health health and its damage function TakeDamage, so the names an engine keeps
    /// say where most cheats are. What is offered is ranked: things of the player first, classes that have objects right now before those that don't.
    /// </summary>
    public static partial class Cheats
    {
        public static readonly string[] Groups = { "Stay alive", "Never run out", "Money and experience", "Stronger", "Movement", "Enemies", "Free and unlocked", "Left by the developers" };
        static HashSet<string> W(string s) => s.Split(' ').ToHashSet();
        static readonly HashSet<string> player = W("player players hero heroes character protagonist avatar pawn local party survivor"), enemy = W("enemy enemies monster monsters boss bosses mob mobs foe foes zombie zombies creature creatures villain minion"), health = W("health hp hitpoint hitpoints life lives hearts healthpoints"),
            store = W("stamina energy mana mp ammo ammunition bullets bullet shield armor armour oxygen fuel hunger thirst battery charges grenades bombs arrows rage fury magic endurance sanity durability revivals revives rerolls skips continues dashes dash banishes banish refreshes breath silk focus food water transfers strokes charge potions stims lockpicks super nitro keys keystones"), money = W("gold coin coins money cash gem gems currency credits credit souls xp exp experience diamonds crystals scrap rupees gil tokens caps bucks wallet score geo shards shard silver rosaries tears blood"),
            god = W("invincible invincibility invulnerable invulnerability invul immortal godmode immune unkillable indestructible"), hurt = W("damage damaged hit hurt attacked"), taking = W("take receive get got apply on add suffer handle process try"), die = W("die kill death died killed"), spend = W("spend remove consume use lose decrease subtract reduce pay deduct drain take waste expend"),
            ill = W("radiation rads fatigue exhaustion corruption toxicity infection insanity stress bleed bleeding frost frostbite suspicion wanted panic fear drunkenness tiredness wetness sickness overheat"), afflict = W("ailment ailments affliction afflictions debuff debuffs status curse curses poison stun stagger"), gear = W("jetpack glider doublejump dash hookshot grapple grappling walljump jump sprint glide swim flashlight map compass"), halt = W("paused pause frozen freeze stopped stop suspended disabled disable"),
            move = W("move movement walk walking run running sprint jump dash fly swim climb max base player"), afford = W("afford enough buy purchase affordable buyable purchasable"), wait = W("cooldown cooldowns reload reloading recharge"), price = W("cost price costs prices"), most = W("max maximum maximal full cap limit total"),
            dev = W("cheat cheats cheating debug godmode noclip onehit onehitkill oneshot infinite unlimited freecam devmode"),
            noise = W("camera projectile projectiles voice chat packet debugger graph store bullet ui view panel button text hud menu editor test tests tutorial achievement achievements analytics animation animator anim sound audio vfx sfx fx particle particles icon label tooltip bar popup window screen page slider localization serializer converter comparer attribute exception event events args message signal handler listener factory installer converter json save steam network debugger effect effects shader preview widget canvas display displayer indicator visual visuals template request response binding log logs results"),
            common = W("stats stat status manager controller motor data inventory unit component entity actor behaviour behavior base main current game level weapon receiver set movement system state states resource resources upgrade skill ability abilities attributes attribute properties property parameters local the instance global"),
            head = W("meter amount count points point left remaining charge current value num number quantity total now stock balance reserve"),
            side = W("hot input gamepad keyboard min regen regeneration rate old previous last prev default initial start starting color colour text label icon bar delay time timer duration percent percentage normalized ratio threshold multiplier mult modifier bonus scale prefab index id type level offset width height size radius event sound anim animation ui display visual visible required needed cost price per chance drop reward value visualizer smooth target interval count counter flag changed change color flash effect fx speed active users user spent snapshot threshold treshold baseline at killing amount adjust reset factor drain users window");
        /// <summary>Building blocks many games buy: what they call health isn't the player's.</summary>
        static readonly Regex Tools = new(@"^(Rewired|Discord|DG|TMPro|Steamworks|PlayFab|SuperTiled2Unity|Doozy|Com\.LuisPedroFonseca|DarkTonic|HutongGames|FMOD|Sirenix|Cinemachine|Photon|ExitGames|Zenject|BehaviorDesigner|Pathfinding|MoreMountains|Epic|Newtonsoft|Mono|Spine|AK|Fusion|Mirror|Beautify|Obi|UniRx|Cysharp)\.|^XStore|Steam", RegexOptions.Compiled);
        /// <summary>"m_currentHP" is current, hp.</summary>
        public static string[] Words(string s)
        {
            if (s?.Length > 17 && s[0] == '<' && s.EndsWith(">k__BackingField")) s = s[1..^16]; var w = Regex.Matches(Regex.Replace(s ?? "", @"^((m|s|k|g|f|i|b)_|b(?=[A-Z][a-z]))", ""), "[A-Z]+(?![a-z])|[A-Z]?[a-z]+").Select(m => m.Value.ToLowerInvariant()).ToArray();
            for (int i = 0; i + 1 < w.Length; i++) if ((w[i], w[i + 1]) is ("god", "mode") or ("one", "hit") or ("one", "shot") or ("no", "clip") or ("hit", "points") or ("hit", "point") or ("fire", "rate")) w = w[..i].Append(w[i] + w[i + 1]).Concat(w[(i + 2)..]).ToArray(); return w;
        }
        static HashSet<string> hits_; static HashSet<string> hits => hits_ ??= new[] { health, store, money, god, hurt, die, afford, wait, dev, ill, afflict, W("points point spawn spawning spawns jetpack glider stagger reactions falling place build discover reveal"), W("speed jump gravity price cost"), fight, wobble, prize, rise, fill, W("rate unlock everything always infinite unlimited level skill perk talent movement acceleration warp teleport") }.SelectMany(x => x).ToHashSet();
        static string Last(string s) => s == null ? "" : s[(s.LastIndexOfAny(new[] { '.', '/', '+' }) + 1)..];
        /// <summary>"Properties" alone says nothing: with the class it is written in, "PlayerMotor.Properties", it does.</summary>
        static string Short(string full) { var l = Last(full); if (l.Length == full.Length || !Words(l).All(common.Contains)) return l; var up = Last(full[..(full.Length - l.Length - 1)]); return up == "" ? l : up + "." + l; }
        static bool Is(string[] w, HashSet<string> of) => w.Any(of.Contains);
        static string Say(string[] w) { var s = string.Join(" ", w.Where(x => x.Length > 1 && x is not ("current" or "curr" or "get" or "set" or "is" or "the" or "cur" or "value"))).Replace("godmode", "god mode").Replace("onehit", "one hit").Replace("oneshot", "one shot").Replace("noclip", "no clip").Replace("firerate", "fire rate"); if (s.StartsWith("in god")) s = s[3..]; return s == "" ? "It" : char.ToUpperInvariant(s[0]) + s[1..]; }

        /// <summary>The cheats a game's own names suggest, best first.</summary>
        public static List<Idea> Find(IEngine e, int most_ = 260, CancellationToken stop = default, bool x64 = true)
        {
            var begun = System.Diagnostics.Stopwatch.StartNew(); var engines = e.Unreal ? e.Classes().Where(c => e.Foreign(c.Module)).Select(c => Last(c.Name)).ToHashSet() : null; var by = new Dictionary<long, (ClassInfo c, double score)>(); var word = new Dictionary<string, string[]>(); string[] Split(string n) => word.TryGetValue(n, out var w) ? w : word[n] = Words(n);
            foreach (var g in e.Names().GroupBy(x => x.c.Id))
            {
                stop.ThrowIfCancellationRequested(); var c = g.First().c; var name = Last(c.Name); if (name == "" || name.Contains('<') || name.Contains('`') || c.Name.Contains("<") || c.Record || engines?.Contains(name) == true) continue; if (Tools.IsMatch(c.Name)) continue; var w = Split(Short(c.Name)); double s = Is(w, W("config settings info definition options")) ? -3 : Is(w, W("data save saves")) ? -1 : 0; bool stats = e.Unreal && name.EndsWith("AttributeSet"); if (stats) { s += 6; w = w.Where(x => x != "attribute").ToArray(); } if (Is(w, player)) s += 5; if (Is(w, enemy)) s += 4; if (Is(w, health) || Is(w, hurt) || Is(w, store) || Is(w, money)) s += 3; if (Is(w, dev)) s += 2; if (Is(w, noise)) s -= 5; s -= 0.9 * w.Count(x => !common.Contains(x) && !player.Contains(x) && !enemy.Contains(x) && !hits.Contains(x)) + 0.2 * w.Length;
                if (Backdoor(e, c)) s += 14; int n = g.Select(x => x.name).Distinct().Count(x => Split(x).Any(hits.Contains)); if (n == 0 && (Is(w, player) || Is(w, sheet)) && !Is(w, noise) && g.Any(x => !x.code && Split(x.name) is var y && y.Length < 4 && Is(y, sheet))) n = 1; /* stats filed under names in a dictionary: the names are only known once it is looked at */ s += Math.Min(5, 1.5 * g.Where(x => x.code).Select(x => x.name).Distinct().Count(x => Split(x) is var y && y.Length is > 1 and < 5 && (give.Contains(y[0]) || y[0] is "set" or "unlock") && Is(y, prize) && !Is(y, noise))); if (g.Any(x => x.code && Split(x.name) is var y && y.Length is > 1 and < 5 && y[0] is "unlock" or "discover" or "reveal" && y.Contains("all"))) s += 3; if (n > 0 || s > 10) by[c.Id] = (c, s + Math.Min(3, Math.Sqrt(n)));
            }
            // a hero or enemy whose health sits in a class both are built on is worth a cheat of its own: one that leaves the others alone
            var all = e.Classes(); var first = all.GroupBy(c => Last(c.Name)).ToDictionary(g => g.Key, g => g.First()); foreach (var c in all)
            {
                var n = Last(c.Name); if (by.ContainsKey(c.Id) || c.Parent == null || e.Foreign(c.Module) || n.Contains('<') || n.Contains('`') || Tools.IsMatch(c.Name) || Split(n) is var w && (!Is(w, player) && !Is(w, enemy) || Is(w, noise))) continue; var up = c; for (int i = 0; i < 12 && up?.Parent != null; i++) { up = first.GetValueOrDefault(Last(up.Parent)); if (up != null && by.ContainsKey(up.Id)) { by[c.Id] = (c, 4 - 0.4 * Math.Max(0, w.Length - 1)); break; } }
            }
            // one kind of enemy or character matters less than the class all of them are built on
            var named = by.Values.GroupBy(x => Last(x.c.Name)).ToDictionary(g => g.Key, g => g.First()); foreach (var (id, (c, s)) in by.ToList()) if (c.Parent != null && Last(c.Parent) is var up && up != Last(c.Name) && named.ContainsKey(up) && !Sided(up, Last(c.Name))) by[id] = (c, s - 4);
            var clock = System.Diagnostics.Stopwatch.StartNew(); string T() { var t = $"{clock.Elapsed.TotalSeconds:0.0} s"; clock.Restart(); return t; } var told = $"{by.Count} classes, names {begun.Elapsed.TotalSeconds:0.0} s";
            // whether objects of a class exist is worth more than its name: a class nobody uses changes nothing
            var likely = by.Values.OrderByDescending(x => x.score).Take(1200).ToList(); Dictionary<long, int> live; try { live = e.Living(likely.Take(e is UnityView ? 1200 : 200).Select(x => x.c.Id).ToList()); } catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write("living: " + x.Message); live = new(); }
            told += $", living {T()}"; double Alive(long id) => live.GetValueOrDefault(id) switch { 0 => 0, <= 8 => 5, <= 1000 => 3, _ => 1 }; var o = new List<Idea>(); var chosen = likely.OrderByDescending(x => x.score + Alive(x.c.Id)).Take(most_).ToList();
            var did = chosen.Select(x => x.c.Id).ToHashSet(); var doors = chosen.Where(x => Backdoor(e, x.c)).Select(x => x.c.Id).ToHashSet(); var functions = e.Functions(chosen.Select(x => x.c).ToList(), n => Split(n) is var w && (w.Any(hits.Contains) || w.Contains("cheat"))).Concat(e.Functions(chosen.Where(x => doors.Contains(x.c.Id)).Select(x => x.c).ToList(), n => true)).ToLookup(x => x.c.Id, x => x.m); told += $", functions {T()}"; e.Load(chosen.Select(x => x.c.Id));
            for (int i = 0; i < chosen.Count; i++)
            {
                var (c, s) = chosen[i]; stop.ThrowIfCancellationRequested(); try
                {
                    // what a class has from its parent is the parent's cheat: there it covers everyone
                    bool Mine(string owner, bool fields) { var n = Last(owner); if (engines?.Contains(n) == true) return false; if (n == "" || n == Last(c.Name) || !named.TryGetValue(n, out var up)) return true; if (fields && Sided(n, Last(c.Name))) return true; if (did.Add(up.c.Id) && chosen.Count < most_ * 2) chosen.Add(up); return false; }
                    var ms = functions.Contains(c.Id) ? functions[c.Id] : e.Functions(new[] { c }, n => Split(n).Any(hits.Contains)).Select(x => x.m); o.AddRange(Of(e, x64, c, s + Alive(c.Id), live.GetValueOrDefault(c.Id), ms.Where(m => Mine(m.Owner, false)).ToList(), (n, shared) => Mine(n, !shared)));
                } catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException or TimeoutException) { Log.Write($"cheats of {c.Name}: {x.Message}"); }
            }
            if (e is UnrealView ue) try { o.AddRange(Every(ue)); } catch (Exception x) when (x is BadAddress or InvalidOperationException or NotSupportedException) { Log.Write("cheats of the engine: " + x.Message); }
            if (e is CppView cpp) try { o.AddRange(Shaped(cpp)); } catch (BadAddress x) { Log.Write("cheats by shape: " + x.Message); }
            Log.Write($"cheats: {told}, fields {T()}");
            // the same member seen from a class and from those built on it is one cheat: the one where most is alive, then the plainest name
            var set = o.Where(x => x.Line.StartsWith("hold(")).Select(x => (x.Class.Id, string.Join(" ", Split(x.Member)))).ToHashSet(); o.RemoveAll(x => x.Member?.StartsWith("get_") == true && x.Line.EndsWith(", true)") && set.Contains((x.Class.Id, string.Join(" ", Split(x.Member[4..])))));
            return o.GroupBy(x => (x.Of, x.Member, x.Group)).Select(g => g.OrderByDescending(x => x.Score).First()).GroupBy(x => x.Line).Select(g => g.First()).OrderByDescending(x => x.Score).GroupBy(x => x.Group).SelectMany(g => { var l = g.GroupBy(x => x.Title).Select(t => t.Take(5).ToList()).OrderByDescending(t => t[0].Score).Take(150).ToList(); for (int i = 0; i < l.Count; i++) { l[i][0].Ways = l[i]; foreach (var x in l[i]) x.Best = i < (g.Key == Groups[^1] ? 40 : 16) && x == l[i][0]; } return l.SelectMany(t => t); }).OrderBy(x => Array.IndexOf(Groups, x.Group)).ThenByDescending(x => x.Score).ToList();
        }

        /// <summary>What every Unreal game has, whatever its makers called their own things, and the refills the player's own parts offer.</summary>
        static IEnumerable<Idea> Every(UnrealView e)
        {
            var all = e.Classes().GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First()); var built = all.Values.Where(x => e.Foreign(x.Module)).Select(x => x.Name).ToHashSet(); const string Me = "PlayerController.Pawn"; long me = e.Me(); if (me == 0) yield break; var c = e.Get(e.ClassAt(me)); var move = c.Fields.FirstOrDefault(f => f.Name == "CharacterMovement") is { } m && e.ClassAt(e.U.At(me, "CharacterMovement") is var a ? e.Ptr(a) : 0) is var k and not 0 ? e.Get(k) : null;
            Idea Make(string group, string title, string line, string why, string member, double score) => new() { Group = group, Title = title, Line = line, Why = why, Class = c, Member = member, Of = Me, Living = 1, Score = score }; bool Has(string f) => c.Fields.Any(x => x.Name == f); bool Moves(string f) => move?.Fields.Any(x => x.Name == f) == true;
            if (Has("bCanBeDamaged")) yield return Make("Stay alive", "The engine leaves you unharmed", $"hold({Q(Me + ".bCanBeDamaged")}, false)", "Every Unreal game has this switch. Games that work out damage themselves ignore it.", "bCanBeDamaged", 8);
            if (Has("CustomTimeDilation")) { yield return Make("Movement", "You are faster than the world", $"times({Q(Me + ".CustomTimeDilation")}, 1.5)", "Your own clock runs half as fast again: walking, attacking, everything.", "CustomTimeDilation", 14); yield return Make("Enemies", "Everyone else stands still", "others(\"Pawn\", \"CustomTimeDilation\", 0)", "The clock of everyone but you stops. The world goes on.", "CustomTimeDilation of others", 14); }
            if (Moves("MaxWalkSpeed")) yield return Make("Movement", "Faster on foot", $"times({Q(Me + ".CharacterMovement.MaxWalkSpeed")}, 1.5)", "The most you can walk or run. Some games set it anew all the time.", "MaxWalkSpeed", 12);
            if (Moves("AirControl")) yield return Make("Movement", "Steer in the air", $"hold({Q(Me + ".CharacterMovement.AirControl")}, 1)", "How well you can change direction during a jump.", "AirControl", 10);
            if (Moves("JumpZVelocity")) yield return Make("Movement", "Jump higher", $"times({Q(Me + ".CharacterMovement.JumpZVelocity")}, 1.5)", "How hard you push off the ground.", "JumpZVelocity", 12);
            if (Has("JumpMaxCount")) yield return Make("Movement", "Jump again in the air", $"times({Q(Me + ".JumpMaxCount")}, 99)", "How many jumps before you have to land. Does nothing in a game without jumping.", "JumpMaxCount", 11);
            if (Moves("GravityScale")) yield return Make("Movement", "Fall slowly", $"times({Q(Me + ".CharacterMovement.GravityScale")}, 0.4)", "Gravity pulls you less.", "GravityScale", 11);
            // a game that keeps all its stats in one list has no health field to hold, but nearly always a function that fills it
            foreach (var part in c.Fields.Where(f => !f.Static && f.Kind == Kind.Pointer && !f.Name.Contains('.')).Take(200))
            {
                long at = e.Ptr(me + part.Offset), kind = at == 0 ? 0 : e.ClassAt(at); if (kind == 0 || at == me || e.Get(kind) is not { } p || all.GetValueOrDefault(kind) is not { } info || e.Foreign(info.Module)) continue; var place = Me + "." + part.Name;
                foreach (var f in e.Methods(kind))
                {
                    var w = Words(f.Name); if (f.Static || w.Length is 0 or > 5 || !fill.Contains(w[0]) || Is(w, W("start end stop delay on can is get time rate amount effect")) || built.Contains(f.Owner)) continue;
                    if (f.Takes.Count == 0 && (Is(w, health) || Is(w, store) || w[0] is "heal")) yield return Make(Is(w, store) ? "Never run out" : "Stay alive", Say(w) + ", over and over", $"keep({Q(place)}, {Q(f.Name)})", $"The game's own {f.Name}, called a few times a second.", part.Name + "." + f.Name, 13);
                    else if (f.Takes.Count == 1 && Is(w, most) && e.Choices(f, 0) is { } list) foreach (var (name, x) in list.Values.Select(n => (n, Gauge(n, list.Values))).Where(x => x.Item2 != null).Take(12)) { yield return Make(Is(x, health) ? "Stay alive" : "Never run out", Say(x) + " stays full", $"keep({Q(place)}, {Q(f.Name)}, {Q(name)})", $"The game's own {f.Name}, called for you a few times a second.", part.Name + " " + name, 15 - 0.5 * x.Length); }
                }
            }
        }
        /// <summary>How much a class sounds like someone who can be hurt.</summary>
        internal static double Person(string cls) { var n = Last(cls.Replace("::", ".")); var w = Words(n); if (w.Length < 3) foreach (var x in new[] { "player", "enemy", "monster", "character", "creature", "npc" }) if (n.StartsWith(x, StringComparison.OrdinalIgnoreCase) && w[0] != x && !Is(w, noise)) w = w.Append(x).ToArray(); /* playerent */ return Is(w, noise) || Is(w, W("render mesh texture task thread buffer resource ui gui")) ? -3 : Is(w, player) ? 4 : Is(w, enemy) || Is(w, health) ? 3 : Is(w, W("chr character actor entity unit npc human creature living combatant vehicle ent")) ? 2 : Is(w, W("stats stat status param data module")) ? 1 : 0; }
        /// <summary>For games that keep no names of what is in their objects: what empties and fills, told by how it behaves.</summary>
        static IEnumerable<Idea> Shaped(CppView e)
        {
            foreach (var g in e.Gauges())
            {
                var cw = Words(Last(g.Class.Name.Replace("::", "."))); bool foe = Is(cw, enemy) && !Is(cw, player); var name = Last(g.Class.Name.Replace("::", ".")); string why = $"Nobody named this number. In {(g.Seen == 1 ? "the one" : $"all {g.Seen}")} {name} there {(g.Seen == 1 ? "is" : "are")} it {(g.Most < 0 ? $"starts at {g.Round:0.##} and is never more" : "never passes the number after it")}, as health, stamina and the like do. See if it is what you want, then name it in Object.";
                Idea Make(ClassInfo c, string group, string title, string line, double plus) => new() { Group = group, Title = title, Line = line, Why = why, Class = c, Member = g.Name + ", a guess", Of = Last(c.Name), Living = g.Seen, Score = g.Score + plus };
                if (!foe && e.Mine(g.Class.Id) is { } mine)
                {
                    yield return Make(g.Class, "Stay alive", $"You: {e.Shown(g, mine.At)} at +{g.At:X} stays full", $"hold({Q(mine.Place)}, {Q(g.Name)}, {g.Top})", 4); if (g.Seen > 1) yield return Make(g.Class, "Enemies", $"Everyone else capped at 1, +{g.At:X}", $"limit({Q(g.Class.Name)}, {Q(g.Name)}, 1, \"others\")", 4); continue;
                }
                if (!foe) yield return Make(g.Class, "Stay alive", $"{name}: {g.Shown} at +{g.At:X} stays full", $"hold({Q(g.Class.Name)}, {Q(g.Name)}, {g.Top})", 0); else yield return Make(g.Class, "Enemies", $"{name}: {g.Shown} at +{g.At:X} capped at 1", $"limit({Q(g.Class.Name)}, {Q(g.Name)}, 1)", 0);
                // what everyone has is worth more when it is only the player's, or only the others'
                if (!foe && !Is(cw, player)) foreach (var c in e.Built(g.Class.Id).Where(c => Words(Last(c.Name.Replace("::", "."))) is var w && (Is(w, player) || Is(w, enemy))).Take(6)) { var n = Last(c.Name.Replace("::", ".")); yield return Is(Words(n), player) ? Make(c, "Stay alive", $"{n}: {g.Shown} at +{g.At:X} stays full", $"hold({Q(c.Name)}, {Q(g.Name)}, {g.Top})", 3) : Make(c, "Enemies", $"{n}: {g.Shown} at +{g.At:X} capped at 1", $"limit({Q(c.Name)}, {Q(g.Name)}, 1)", 3); }
            }
        }
        static readonly HashSet<string> dealt = W("deal deals dealt text number numbers popup sound effect vfx anim flash source type info ratio");
        static readonly HashSet<string> fill = W("recover recovery restore refill fill heal replenish full regain");
        /// <summary>What a stat fills, null when it is no gauge: E_HEALTH_POINT_CURRENT beside E_HEALTH_POINT_MAX is health. Gauges of harm, which nobody wants full, don't count.</summary>
        static string[] Gauge(string name, IEnumerable<string> all)
        {
            string[] Bare(string n) => Words(n).Where(y => y.Length > 1 && y is not ("point" or "points" or "current" or "cur" or "value" or "stat")).ToArray(); var w = Bare(name); if (w.Length is 0 or > 3 || Is(w, side) || Is(w, most) || Is(w, W("paralyze groggy poison burn abnormal stun freeze frost bleed curse debuff stagger shock tough poise rot break corruption fatigue weight load burden consume decrease reduce")) ) return null;
            return health.Contains(w[^1]) || store.Contains(w[^1]) || all.Any(n => n != name && Is(Words(n), most) && Bare(n).Where(y => !most.Contains(y)).SequenceEqual(w)) ? w : null;
        }

        /// <summary>Whether a class is the player's or the enemies' while the one it is built on is everyone's.</summary>
        static bool Sided(string up, string name) { var u = Words(up); var n = Words(name); return !Is(u, player) && !Is(u, enemy) && (Is(n, player) || Is(n, enemy)); }
        static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        /// <summary>What a name is about stands last: spreadBullets are bullets, bulletDamage is not.</summary>
        static bool Ends(string[] w, HashSet<string> of) => of.Contains(w[^1]) || head.Contains(w[^1]) && w.Length > 1 && w[..^1].Any(of.Contains);
        /// <summary>Water and focus are things to run out of only where a name says nothing else: waterOffset is not.</summary>
        static bool Stored(string[] w) { if (w.Any(x => store.Contains(x) && !loose.Contains(x))) return true; var bare = w.Where(x => x is not ("current" or "cur") && !most.Contains(x) && !head.Contains(x) && !fill.Contains(x) && !give.Contains(x) && x is not ("set" or "to" or "all")).ToArray(); return bare.Length == 1; }
        static readonly HashSet<string> loose = W("water food focus breath transfers strokes charge continues dash dashes keys magic super"), trifle = W("text ui marker transition percent animate animated animation anim delay wait timer offset test testing counter camera default step delta yaw effects quietly temp target pending visual smoothing rotation bias console message tutorial window suggestion description format select help typing scroll append auto complete toggle check depth num bar color colour icon render renderer sfx audio sound row freeze cached linear angular parts display hide show score scene before after min fx material");
        static bool Counts(Kind k) => k is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double;
        static bool Truth(Field f) => f.Type is "System.Boolean" or "Boolean" or "boolean" or "yes or no" || f.Type?.StartsWith("bool") == true;

        static readonly HashSet<string> filed = W("stats stat attributes attribute modifiers modifier resource resources currency currencies vitals vital parameters parameter params param properties property");
        static readonly HashSet<string> sheet = W("stats stat attributes");
        /// <summary>What a stat in a dictionary is about is the name it is filed under: "stats[MaxHealth]" is max, health.</summary>
        static string Core(string name) { int a = name.IndexOf('['), b = name.IndexOf(']'); return a >= 0 && b > a + 1 ? name[(a + 1)..b] : name; }
        /// <summary>Stats kept in dictionaries whose names come from a list, as if each were a field of its own.</summary>
        static IEnumerable<Field> Listed(IEngine e, List<Field> fs)
        {
            foreach (var f in fs.ToList())
            {
                if (f.Kind != Kind.Pointer || f.Type?.Contains("Dictionary") != true || Regex.Match(f.Type, @"Dictionary(?:`2)?<([\w.+]+),\s*([\w.+]+)>$") is not { Success: true } m || ByName(e, m.Groups[1].Value) is not { Parent: "Enum" or "System.Enum" } list || e.Listed(list.Id) is not { Count: > 0 and < 400 } names || !Is(Words(f.Name), filed) && !Is(Words(Last(list.Name)), filed) /* how many of each item there are is no stat */) continue; string tail = "", type = m.Groups[2].Value;
                Kind Plain(string t) => t switch { "System.Single" or "float" => Kind.Float, "System.Double" or "double" => Kind.Double, "System.Int32" or "int" => Kind.Int32, "System.Int64" or "long" => Kind.Int64, _ => Kind.Auto }; var kind = Plain(type);
                if (kind == Kind.Auto) { if (ByName(e, type) is not { } c || e.Get(c.Id)?.Fields is not { } own) continue; var one = own.Where(x => !x.Static && Counts(x.Kind) && x.Names == 0 && Words(x.Name) is { Length: > 0 } w && w.All(y => y is "value" or "current" or "amount" or "base" or "val" or "cur")).ToList(); if (one.Count == 0) continue; var pick = one.OrderBy(x => Words(x.Name).Contains("base")).First(); tail = "." + pick.Name; kind = pick.Kind; type = pick.Type; }
                foreach (var n in names.Values) if (Is(Words(n), hits)) yield return new Field { Name = $"{f.Name}[{n}]{tail}", Kind = kind, Type = type, Owner = f.Owner, Offset = f.Offset, Static = f.Static, At = f.At };
            }
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IEngine, Dictionary<string, ClassInfo>> byName = new();
        static ClassInfo ByName(IEngine e, string n) { var d = byName.GetValue(e, x => { var o = new Dictionary<string, ClassInfo>(); foreach (var c in x.Classes()) if (c.Name != null) o.TryAdd(c.Name, c); return o; }); return d.GetValueOrDefault(n) ?? d.GetValueOrDefault(n.Replace('+', '.')); }

        static IEnumerable<Idea> Of(IEngine e, bool x64, ClassInfo c, double score, int living, List<GameMethod> ms, Func<string, bool, bool> own)
        {
            var name = Short(c.Name); var cw = Words(name); bool foe = Is(cw, enemy) && !Is(cw, player), mine = Is(cw, player); var k = e.Get(c.Id); var fs = (k?.Fields ?? new()).Where(f => f.Name != null && (!f.Static || f.At != 0)).ToList();
            // Unreal's stats hold two numbers each, what they are and what they are right now: a cheat takes both
            if (e.Unreal) { var whole = fs.Where(f => f.Name.EndsWith(".BaseValue")).Select(f => f.Name[..^10]).ToHashSet(); fs = fs.Where(f => !f.Name.EndsWith(".BaseValue")).Select(f => f.Name.EndsWith(".CurrentValue") && whole.Contains(f.Name[..^13]) ? new Field { Name = f.Name[..^13], Kind = f.Kind, Type = f.Type, Offset = f.Offset, Owner = f.Owner } : f).ToList(); }
            fs.AddRange(Listed(e, fs)); string both = foe || mine ? "" : living > 1 ? " Whoever has a " + name + " gets it, enemies too." : "";
            Idea Make(string group, string title, string line, string why, string member, string of, double plus) => new() { Group = group, Title = title, Line = line, Why = why, Class = c, Member = member, Of = Sided(of ?? name, name) ? name : of ?? name, Living = living, Score = score + plus - 2.5 * (member == null ? 0 : Words(member).Count(trifle.Contains)) };
            string Owner(string o) => string.IsNullOrEmpty(o) || Last(o) == Last(c.Name) ? name : Last(o); string At(string m) => $"{Q(c.Name)}, {Q(m)}";
            foreach (var f in fs)
            {
                var w = Words(Core(f.Name)); if (w.Length > 6 || !own(f.Owner, f.Static)) continue;
                if (Counts(f.Kind) && f.Names == 0 && w.Length <= 3 && Is(cw, W("stat stats range gauge vital resource meter attribute")) && w.All(x => x is "current" or "value" or "cur" or "amount" or "actual") && Is(w, W("current cur value actual")))
                { // a class for any stat: its objects are health, mana and the rest
                    var full = fs.FirstOrDefault(x => x != f && x.Kind == f.Kind && Words(x.Name) is var y && Is(y, most) && y.All(z => most.Contains(z) || z is "value" or "cached" or "amount" or "current" or "final")); yield return full != null ? Make("Stay alive", $"Every {name} stays full", $"hold({At(f.Name)}, {Q(full.Name)})", $"{f.Name} is filled up to {full.Name} in every {name} there is, whatever it counts and whoever it belongs to.", f.Name, Owner(f.Owner), 1) : Make("Never run out", $"Every {name} never goes down", $"hold({At(f.Name)})", $"{f.Name} may rise but not fall in every {name} there is, whatever it counts and whoever it belongs to.", f.Name, Owner(f.Owner), 0); continue;
                }
                if (!Is(w, hits)) continue; double plain = -0.7 * w.Count(x => !health.Contains(x) && !store.Contains(x) && !money.Contains(x) && x is not ("current" or "cur")); var of = Owner(f.Owner);
                if (Truth(f)) { if (Is(w, god) && !Is(w, side) && !foe) yield return Make("Stay alive", Say(w) + " is always on", $"hold({At(f.Name)}, true)", "A switch the game itself has." + both, f.Name, of, plain + 3); else if (Is(w, dev) && !Is(w, side) && !Is(w, W("draw dump info message messages log line lines hierarchy range show display gizmo gizmos print"))) yield return Make("Left by the developers", Say(w) + " is on", $"hold({At(f.Name)}, true)", "A switch from when the game was made.", f.Name, of, plain); else if (!foe && w.Length is > 1 and < 6 && (w[0] is "always" or "infinite" or "unlimited" || w[0] is "no" && Is(w, W("cooldown recoil spread damage cost reload fall")))) yield return Make("Stronger", Say(w), $"hold({At(f.Name)}, true)", "A switch the game itself has." + both, f.Name, of, plain + 2); else if (Switch(f, w, foe, mine, At(f.Name), Make, of, plain, both) is { } flip) yield return flip; continue; }
                if (Counts(f.Kind) && !foe && f.Names == 0 && w.Length <= 3 && ill.Contains(w[^1]) && !Is(w, side) && !Is(w, most) && (mine || Is(cw, carrier) || w.Length <= 2 && Is(cw, W("model state status survival condition set")))) { yield return Make("Stay alive", "No " + Say(w).ToLowerInvariant(), $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain + 2); continue; }
                if (Counts(f.Kind) && !foe && Is(w, god) && f.Names == 0 && w.Length <= 5 && !Is(w, W("last count timer remaining left current layer type"))) { yield return Make("Stay alive", "Stay unharmed for longer", $"times({At(f.Name)}, 10)", $"{f.Name} is ten times as long." + both, f.Name, of, plain + 1); continue; }
                if (Counts(f.Kind) && !foe && Is(cw, W("health vitals vital hp survival")) && Is(w, hurt) && !Is(w, passing) && !Is(w, W("cooldown over player")) && f.Names == 0) { yield return Make("Stay alive", "Hits hurt less", $"times({At(f.Name)}, 0)", $"{f.Name} is 0. 0.5 would be half." + both, f.Name, of, plain + 1); continue; }
                if (!Counts(f.Kind) || f.Names != 0 || f.Offset < 0 && !f.Static) continue; bool top = Is(w, most), vital = Is(w, health), kept = Is(w, store) && Stored(w);
                if ((vital || kept) && !top && !Is(w, side) && Ends(w, vital ? health : store))
                {
                    var bare = w.Where(x => x is not ("current" or "cur")).ToArray(); bool Fits(string n) { var x = Words(Core(n)).Where(y => y != "get").ToArray(); return Is(x, most) && !Is(x, side) && x.Where(y => !most.Contains(y)).SequenceEqual(bare); }
                    if (foe) { if (vital) yield return Make("Enemies", "Enemies die from one hit", $"limit({At(f.Name)}, 1)", $"{f.Name} of every {name} never goes above 1.", f.Name, of, plain + 3); continue; }
                    var max = fs.FirstOrDefault(x => x != f && Counts(x.Kind) && Fits(x.Name))?.Name ?? ms.FirstOrDefault(m => m.Takes.Count == 0 && !m.Generic && !m.Written && !m.Bare && Counts(m.Gives) && Fits(m.Name))?.Name; var it = Say(w);
                    yield return Make(vital ? "Stay alive" : "Never run out", max != null ? it + " stays full" : it + " never goes down", max != null ? $"hold({At(f.Name)}, {Q(max)})" : $"hold({At(f.Name)})", (max != null ? $"{f.Name} is filled up to {max}." : $"{f.Name} may rise, but what is lost comes back.") + both, f.Name, of, plain + (max != null ? 2 : 0));
                }
                else if (!foe && top && vital && (mine || Is(cw, carrier)) && !Is(w, side) && Ends(w, health)) yield return Make("Stronger", "More " + Say(w).ToLowerInvariant(), $"times({At(f.Name)}, 2)", $"{f.Name} is doubled.", f.Name, of, plain + 1);
                else if (w[^1] == "used" && kept && !foe) yield return Make("Never run out", Say(w[..^1]) + " never counts as used", $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain + 1);
                else if (!foe && !top && Is(w, money) && Is(w, W("multiplier mult modifier bonus gain rate")) && !Is(w, W("text ui label color time"))) yield return Make("Money and experience", "More " + string.Join(" ", w.Where(money.Contains)), $"times({At(f.Name)}, 2)", $"{f.Name} is doubled. Change the 2 to what you like.", f.Name, of, plain + 1);
                else if (!foe && w[^1] == "points" && Pointed(w)) yield return Make("Money and experience", $"5\u00D7 {Say(w).ToLowerInvariant()}", $"gain({At(f.Name)}, 5)", $"Whenever {f.Name} rises, it rises five times as much.", f.Name, of, plain + 1);
                else if (Is(w, money) && !top && !Is(w, side) && !foe && Ends(w, money)) yield return Make("Money and experience", $"5\u00D7 {Say(w).ToLowerInvariant()}", $"gain({At(f.Name)}, 5)", $"Whenever {f.Name} rises, it rises five times as much.", f.Name, of, plain);
                else if (Is(w, wait) && !foe && !Is(w, W("max multiplier reduction bonus rate speed percentage percent refill end ammo until"))) yield return Make("Never run out", Say(w) + " is over at once", $"hold({At(f.Name)}, 0)", $"{f.Name} stays 0." + both, f.Name, of, plain - 1);
                else if ((w.Contains("speed") || w.Contains("jump") && Is(w, W("force height power velocity strength impulse")) || w.Contains("movement") && Is(w, W("modifier multiplier acceleration mult")) || w.SequenceEqual(new[] { "air", "control" })) && !Is(w, W("animation anim rotation rotate turn camera bullet projectile text fade scroll attack last time normalized ratio cached input interp net internet lan engine exposure cloud weather wind snow rain fog sky threshold estimated motion equip curr current min lerp blend angular zoom")))
                { bool jump = w.Contains("jump"); bool them = foe || Is(w, enemy) && !Is(w, player); if (!them && Strong(c, f, w, mine, cw, At(f.Name), Make, of, plain) is { } quick) yield return quick; else yield return them ? Make("Enemies", "Enemies stand still", $"times({At(f.Name)}, 0)", $"{f.Name} of every {name} is 0.", f.Name, of, plain) : Make("Movement", jump ? "Jump higher" : "Faster: " + Say(w).ToLowerInvariant(), $"times({At(f.Name)}, 1.5)", $"{f.Name} is half as much again. Change the 1.5 to what you like." + both, f.Name, of, plain + (Is(w, move) ? 2 : 0)); }
                else if (!foe && Strong(c, f, w, mine, cw, At(f.Name), Make, of, plain) is { } more) yield return more;
            }
            foreach (var x in Deeds(e, c, Backdoor(e, c), foe, ms, Make, Owner)) yield return x; if (Backdoor(e, c)) yield break;
            foreach (var m in ms)
            {
                if (m.Generic || m.Abstract || m.Bare || m.Wrapper || m.Written || m.Name.StartsWith(".") || m.Name.Contains('<')) continue; var w = Words(m.Name[(m.Name.LastIndexOf('.') + 1)..]); if (w.Length == 0 || m.Name.StartsWith("OnRep_") || e.Unreal && m.Name == "ReceiveHit" /* two things touched, nobody was hurt */ || w.Length > 5 || w[0] == "remove" && m.Name.StartsWith("remove_") || m.Name.StartsWith("add_")) continue; bool nothing = m.Returns is "System.Void" or "void", yes = m.Returns is "System.Boolean" or "bool" or "Boolean"; double plain = -0.6 * (w.Length - 1); var of = Owner(m.Owner); var full = c.Name + "." + m.Name;
                string Never() => $"always({Q(full)})"; string Says(string v) => $"always({Q(full)}, {v})"; bool setter = w[0] == "set";
                if (yes && Is(w, god) && !foe && m.Takes.Count == 0 && !setter) yield return Make("Stay alive", Say(w) + ": always yes", Says("true"), "The game asks this before it hurts someone." + both, m.Name, of, plain + 3);
                else if (!setter && Is(w, hurt) && (Is(w, taking) || w.Length == 1) && !Is(w, dealt) && (foe || e.Unreal) && Hits.Of(e, x64, m) is { } amount)
                {
                    bool both_ = e.Unreal && !foe; string of_ = $"{m.Name} is what a hit calls, and {amount.Name} is how much it hurts."; if (both_) yield return Make("Stay alive", "Hits do nothing to you", $"damage({Q(full)}, 0, 1)", of_ + " Yours becomes 0; 0.5 would be half.", m.Name, of, plain + 6);
                    yield return Make("Enemies", "One hit is enough", $"damage({Q(full)}, {(both_ ? "1, 1000" : "1000")})", of_ + " Everyone else gets 1000 times as much; 3 would be three times.", m.Name, of, plain + 6);
                }
                else if (!foe && !setter && Is(w, hurt) && (Is(w, taking) || w.Length == 1 && w[0] is "hurt" or "damage") && !w.Contains("get") | (nothing && w.Contains("damaged")) && !Is(w, dealt) && (nothing || yes || Counts(m.Gives))) yield return Make("Stay alive", nothing ? "Hits do nothing" : "Hits count for nothing", nothing ? Never() : Says(yes ? "false" : "0"), $"{m.Sign} is what a hit calls." + both, m.Name, of, plain + 3);
                else if (mine && nothing && w.Length <= 2 && Is(w, die) && !w.Contains("on")) yield return Make("Stay alive", "Can't die", Never(), $"{m.Sign} never runs. Health can still reach zero.", m.Name, of, plain + 1);
                else if (nothing && !foe && w.Length > 1 && spend.Contains(w[0]) && (Is(w, store) && Stored(w[1..]) || Is(w, money) || Is(w, health) && mine)) yield return Make(Is(w, money) ? "Money and experience" : "Never run out", string.Join(" ", w[1..]) is var what ? char.ToUpperInvariant(what[0]) + what[1..] + " is never spent" : "", Never(), $"{m.Sign} does nothing." + both, m.Name, of, plain + 2);
                else if (yes && !foe && w.Length is > 1 and < 5 && w[0] is "can" && w[1] is "place" or "build") yield return Make("Free and unlocked", "Build anywhere", Says("true"), $"{m.Name} always says yes.", m.Name, of, plain + 1);
                else if (yes && !foe && Is(w, afford) && Is(w, W("can has have is able"))) yield return Make("Free and unlocked", "You can always afford it", Says("true"), $"{m.Name} always says yes.", m.Name, of, plain + 1);
                else if (!nothing && !yes && !foe && Counts(m.Gives) && !setter && Is(w, price) && !Is(w, side.Except(price).ToHashSet())) yield return Make("Free and unlocked", Say(w) + " is 0", Says("0"), $"{m.Name} always answers 0.", m.Name, of, plain);
                else if (yes && !foe && m.Takes.Count <= 1 && !setter && Is(w, W("unlocked owned")) && !w.Contains("not")) yield return Make("Free and unlocked", Say(w) + ": always yes", Says("true"), "What asks sees it unlocked. Some games write that down in the save.", m.Name, of, plain - 1);
                else if (!foe && !setter && Is(w, wait) && !Is(w, W("start set reset begin on update")) && (yes || Counts(m.Gives))) yield return Make("Never run out", Say(w) + (yes ? ": always no" : " is 0"), Says(yes ? "false" : "0"), $"{m.Name} always answers {(yes ? "no" : "0")}." + both, m.Name, of, plain - 1);
            }
        }
    }

    public sealed partial class AiTools
    {
        /// <summary>What a script does to the game for as long as it is on. Everything is put back when it ends.</summary>
        sealed class Jobs
        {
            readonly AiTools t; readonly Session S; public Jobs(AiTools t, Session s) { this.t = t; S = s; } readonly List<Action> each = new(), back = new(); public bool Any => each.Count + back.Count > 0;
            public void Undo(Action a) => back.Add(a); public void Each(Action a) => each.Add(a);
            /// <summary>Also done when the game is let go while the cheat is on.</summary>
            public void Restore(Action a) { t.On(() => S.Leaving.Add(a)); Undo(() => { a(); t.On(() => S.Leaving.Remove(a)); }); }
            public void Tick() { foreach (var a in each) a(); }
            public void End() { foreach (var a in back) try { a(); } catch (Exception e) when (AiTools.Known(e)) { Log.Write("cheat put back: " + e.Message); } }

            sealed class Crowd { public ClassInfo C; public List<long> L = new(); public DateTime Next; }
            readonly Dictionary<long, Crowd> crowds = new();
            /// <summary>The living objects of a class. Looking through the whole game takes a moment, so it is done again only every so often.</summary>
            List<long> All(ClassInfo c)
            {
                if (!crowds.TryGetValue(c.Id, out var w)) crowds[c.Id] = w = new() { C = c }; if (DateTime.UtcNow >= w.Next) { var from = DateTime.UtcNow; w.L = t.E.Instances(c.Id, 5000); var took = DateTime.UtcNow - from; w.Next = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Max(1500, took.TotalMilliseconds * 8)); }
                return w.L;
            }
            public List<long> Of(string cls) => All(t.Class(cls));
            /// <summary>Does something with one field of every living object, or with the one a class keeps.</summary>
            public void Each(string cls, string field, Action<long, long, Field> what, bool part = false)
            {
                if (cls.Contains(" > ")) { Along(cls, field, what); return; } var e = t.E; var c = t.Class(cls); if (field.IndexOfAny(new[] { '[', '.' }) > 0 && e.Get(c.Id).Fields?.Any(f => f.Name == field) != true) { Through(c, field, what); return; } if (!part && e.Get(c.Id).Fields?.Any(f => f.Name == field + ".BaseValue") == true) Each(cls, field + ".BaseValue", what, true); /* an Unreal stat is two numbers */ var own = e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name == field) ?? (part ? null : e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name == field + ".CurrentValue")) ?? e.Get(c.Id).Fields?.FirstOrDefault(f => f.Name.Equals(field, StringComparison.OrdinalIgnoreCase)) ?? e.Unnamed(field) ?? throw new ArgumentException($"{c.Name} has no field {field}."); if (own.Static && own.At == 0) throw new InvalidOperationException($"The game hasn't used {c.Name} yet.");
                var kind = new Dictionary<long, long>(); var native = e is UnityView ? e.Get(c.Id).Fields.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) : null; bool moves = e is not (UnityView or UnrealView or ReView or NetView or CppView);
                each.Add(() =>
                {
                    if (own.Static) { what(0, own.At, own); return; }
                    foreach (var o in All(c)) try
                    {
                        // the place may belong to something else by now, or to an object the engine has already destroyed
                        var k = e.ClassAt(o); if (k == 0 || kind.TryGetValue(o, out var was) && was != k) continue; kind[o] = k; if (native != null && t.G.ReadPtr(o + native.Offset) == 0) continue; var (at, f) = moves ? t.FieldOf(o, field) : (o + own.Offset, own); what(o, at, f);
                    }
                    catch (BadAddress) { }
                });
            }
            /// <summary>One object, by the way that leads to it from the game's file.</summary>
            void Along(string way, string field, Action<long, long, Field> what)
            {
                var a = Address.Parse(way) ?? throw new ArgumentException($"{way} is no way to an object. One looks like game.exe+1A20 > 10 > 0."); if (a.Resolve(t.G) == 0) throw new InvalidOperationException($"Nothing is at {way} right now. Try again once you play.");
                each.Add(() => { try { long o = a.Resolve(t.G); if (o == 0 || t.E.ClassAt(o) == 0) return; var (at, f) = t.FieldOf(o, field); what(o, at, f); } catch (BadAddress) { } });
            }
            /// <summary>What lies behind a field: in the structure, list or dictionary there. It is walked to anew each time, because the list may have been remade.</summary>
            void Through(ClassInfo c, string path, Action<long, long, Field> what)
            {
                var parts = Regex.Matches(path, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray(); if (!t.S.Shapes.Fields(c.Id).Any(f => f.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith(parts[0] + ".", StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"{c.Name} has no field {parts[0]}."); var still = t.S.Shapes.Fields(c.Id).FirstOrDefault(f => f.Static && f.At != 0 && f.Name == parts[0]);
                each.Add(() => { foreach (var o in still != null ? new List<long> { 0 } : All(c)) try { if (o != 0 && t.E.ClassAt(o) == 0) continue; var (at, f) = still != null ? t.Walk(still.At, still, parts, 1) : t.Walk(o, null, parts); if (Values.Size(f.Kind, t.G.PtrSize) is 0 || f.Kind == Kind.Pointer) throw new NotSupportedException($"{path} is a {f.Type}, not a number."); what(o, at, f); } catch (Exception x) when (x is BadAddress or InvalidOperationException or ArgumentException) { /* this one has no such thing right now */ } });
            }
            /// <summary>The same for one place: a saved value or an address. It is looked up anew each time, because what leads to it may lead elsewhere by now.</summary>
            public void Each(string place, Action<long, long, Field> what)
            {
                Kept Of() => t.On(() => S.Kept.FirstOrDefault(k => k.Name == place)); if (Of() is { Code: not null }) throw new ArgumentException($"{place} is stored scrambled. Its lock in Values can hold it."); if (Of() == null) Lead(place);
                each.Add(() => { long at; Field f; if (Of() is { } k) { at = k.At; f = new Field { Name = place, Kind = k.Kind }; } else try { (at, f) = Lead(place); } catch (Exception x) when (x is InvalidOperationException or BadAddress) { return; /* not there right now: a level is loading, or the player is gone */ } if (at == 0) return; try { what(at, at, f ?? new Field { Name = place, Kind = Kind.Int32 }); } catch (BadAddress) { } });
            }
            readonly Dictionary<string, (long at, long kind, DateTime when)> firsts = new();
            /// <summary>Where a place written as names leads right now. Its first object is remembered for a moment, because finding it means looking through the whole game.</summary>
            public (long at, Field f) Lead(string place)
            {
                var e = t.S.Shapes?.Engine; if (e is not UnrealView || t.On(() => S.Kept.Any(k => k.Name == place)) || place.IndexOf('.') is var dot && dot < 1 || Regex.IsMatch(place, "^(0x)?[0-9A-Fa-f]{4,16}\\b")) return t.Place(place);
                var root = place[..dot]; if (!firsts.TryGetValue(root, out var x) || DateTime.UtcNow - x.when > TimeSpan.FromSeconds(2) || e.ClassAt(x.at) != x.kind) { if (t.ClassOf(root) is not { } c || e.Get(c.Id).Fields.Any(f => f.Static)) return t.Place(place); long at = c.Name == "PlayerController" ? ((UnrealView)e).U.Controller() : 0; if (at == 0) at = e.Instances(c.Id, 1).FirstOrDefault(); if (at == 0) throw new InvalidOperationException($"No {c.Name} exists right now."); firsts[root] = x = (at, e.ClassAt(at), DateTime.UtcNow); }
                return t.Place(x.at.ToString("X") + place[dot..]);
            }
            public double Get(long at, Field f) => Bit(f) is var b and >= 0 ? t.G.U8(at) >> b & 1 : Values.Number(f.Kind, t.G.Read(at, Values.Size(f.Kind, t.G.PtrSize)));
            public void Set(long at, Field f, double v)
            {
                if (Bit(f) is var b and >= 0) { int was = t.G.U8(at), now = v != 0 ? was | 1 << b : was & ~(1 << b); if (now != was) t.G.Write(at, new[] { (byte)now }); return; }
                var s = f.Kind is Kind.Float or Kind.Double ? v.ToString("R", CultureInfo.InvariantCulture) : ((long)Math.Round(v)).ToString(); t.G.Write(at, Values.Parse(f.Kind, s, t.G.PtrSize) ?? throw new ArgumentException($"{s} doesn't fit {f.Name}."));
            }
            /// <summary>Unreal keeps up to eight switches in one byte.</summary>
            static int Bit(Field f) => f.Type != null && f.Type.StartsWith("bool, bit ") ? int.Parse(f.Type[10..]) : -1;
            public static double Rounded(Field f, double v) => f.Kind switch { Kind.Float => (float)v, Kind.Double => v, _ => Math.Round(v) };
        }

        List<Idea> ideas; IEngine ideasOf; readonly object looking = new();
        /// <summary>The cheats this game's names suggest; looked for once, and again when asked.</summary>
        public List<Idea> Ideas(bool again = false) { var e = E; lock (looking) { if (again || ideas == null || ideasOf != e) { var clock = System.Diagnostics.Stopwatch.StartNew(); ideas = PCEngine.Cheats.Find(e, x64: G.Is64); ideasOf = e; Log.Write($"cheats: {ideas.Count} in {clock.Elapsed.TotalSeconds:0.0} s"); } return ideas; } }
        string CheatsOf(Args a)
        {
            _ = G; var act = a.Str("do", "find"); if (act == "find") { var l = Ideas(a.Yes("again")).Where(i => a.Str("find") is not { } w ? i.Best : Has(i.Title, w) || Has(i.Where, w) || Has(i.Group, w)).ToList(); return Lines(l.Select((i, n) => $"{i.Group}: {i.Title}   {i.Line}   ({(i.Living == 0 ? "none exist now" : i.Living + " now")}) {i.Why}"), a.Int("max", 60), "Nothing in this game's names suggests a cheat. search finds values without names."); }
            var name = a.Must("name"); var it = On(() => S.Scripts.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (act == "make") { var t = a.Must("line"); if (LuaCheck(t) is { } bad) throw new ArgumentException(bad); if (it != null) throw new ArgumentException($"There is already a script named {name}."); On(() => { it = new SavedScript(S, name, t) { Lua = true, Group = "Cheats" }; S.Scripts.Add(it); S.SaveScripts(); }); act = "on"; }
            if (it == null) throw new ArgumentException($"There is no cheat {name}. do=make makes one."); switch (act) { case "on": On(() => { it.Problem = null; it.On = true; }); bool once = it.Text.StartsWith("act("); for (int n = 0; n < (once ? 500 : 1500) && it.On && !it.Ready; n++) System.Threading.Thread.Sleep(10); if (it.Problem is { } why) { if (a.Str("do") == "make") On(() => { S.Scripts.Remove(it); S.SaveScripts(); }); throw new InvalidOperationException(why); } return name + (once ? it.On ? " is still at it." : " is done." : " is on."); case "off": On(() => it.On = false); Task.WaitAny(it.Ended, Task.Delay(3000)); return name + " is off."; case "remove": On(() => { it.On = false; S.Scripts.Remove(it); S.SaveScripts(); }); Task.WaitAny(it.Ended, Task.Delay(3000)); return name + " is gone."; default: throw new ArgumentException("do: find, make, on, off or remove."); }
        }

        /// <summary>The lines cheats are made of: always, hold, limit, gain and times.</summary>
        Jobs CheatWords(Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            var j = new Jobs(this, S); var nil = Moon.DynValue.Nil; string Text(Moon.CallbackArguments a, int i, string what) => i < a.Count && a[i].Type == Moon.DataType.String ? a[i].String : throw new ArgumentException(what + " is missing."); double Number(Moon.CallbackArguments a, int i, string what) => i < a.Count && a[i].Type == Moon.DataType.Number ? a[i].Number : throw new ArgumentException(what + " is missing.");
            // "Class", "field" and a number, or one place and a number
            bool Pair(Moon.CallbackArguments a) => a.Count > 1 && a[1].Type == Moon.DataType.String; void Each(Moon.CallbackArguments a, Action<long, long, Field> what) { if (Pair(a)) j.Each(a[0].CastToString(), a[1].String, what); else j.Each(Text(a, 0, "The class and field, or the place"), what); } double By(Moon.CallbackArguments a, string what) => Number(a, Pair(a) ? 2 : 1, what);
            fn("always", a =>
            {
                var m = Method(Text(a, 0, "The function")); long at = CodeOf(m); var v = a.Count > 1 && a[1].IsNotNil() ? Plain(a[1]) : null; Session.Change made = null; var p = G; if (On(() => { if (S.Changes.Any(c => at < c.At + c.Length && c.At <= at)) return $"{m.Owner}.{m.Name} is already changed. Put that back first."; var bad = S.Always(m, at, v); if (bad == null) made = S.Changes[^1]; return bad; }) is { } why) throw new InvalidOperationException(why);
                j.Undo(() => On(() => { if (S.Game == p && S.Changes.Contains(made)) S.PutBack(made); })); return nil;
            });
            fn("hold", a =>
            {
                string cls = Text(a, 0, "The class and field, or the place"), field = Pair(a) ? a[1].String : null; int n = field == null ? 1 : 2; var to = a.Count > n ? a[n] : nil; if (to.Type == Moon.DataType.Boolean || to.Type == Moon.DataType.Number) { double v = to.Type == Moon.DataType.Boolean ? to.Boolean ? 1 : 0 : to.Number; var was = new Dictionary<(long o, long at), (Field f, double v, long k)>(); Each(a, (o, at, f) => { var now = j.Get(at, f); if (now == Jobs.Rounded(f, v)) return; if (to.Type == Moon.DataType.Boolean) was.TryAdd((o, at), (f, now, o == 0 || o == at ? 0 : E.ClassAt(o))); j.Set(at, f, v); });
                    // a switch goes back to how the game had it; a number stays, the game changes it anyway
                    j.Restore(() => { foreach (var ((o, at), x) in was) try { if ((x.k == 0 || E.ClassAt(o) == x.k) && j.Get(at, x.f) == v) j.Set(at, x.f, x.v); } catch (BadAddress) { } }); return nil; }
                if (to.Type == Moon.DataType.String) // filled up to what another field or function of the same object says
                {
                    if (cls.Contains(" > ")) { j.Each(cls, field, (o, at, f) => { var (there, g) = FieldOf(o, to.String); double top = j.Get(there, g); if (double.IsFinite(top) && j.Get(at, f) < Jobs.Rounded(f, top)) j.Set(at, f, top); }); return nil; }
                    var c = Class(cls); var name = to.String; if (name.IndexOf('[') > 0) { var way = Regex.Matches(name, @"[^.\[\]]+|\[[^\]]*\]").Select(m => m.Value).ToArray(); j.Each(cls, field, (o, at, f) => { var (there, g) = Walk(o, null, way); double most = j.Get(there, g); if (double.IsFinite(most) && j.Get(at, f) < Jobs.Rounded(f, most)) j.Set(at, f, most); }); return nil; }
                    var other = E.Get(c.Id).Fields.FirstOrDefault(f => f.Name == name) ?? E.Unnamed(name) ?? E.Get(c.Id).Fields.FirstOrDefault(f => f.Name == name + ".CurrentValue"); var ask = other == null ? E.Methods(c.Id).FirstOrDefault(m => m.Name == name && m.Takes.Count == 0) ?? throw new ArgumentException($"{c.Name} has no field or function {name}.") : null; var told = new Dictionary<long, (DateTime at, double v)>();
                    double Most(long o) { if (other != null) return j.Get(other.Static ? other.At : o + other.Offset, other); if (told.TryGetValue(o, out var t) && DateTime.UtcNow - t.at < TimeSpan.FromSeconds(3)) return t.v; double.TryParse(E.Invoke(ask, o, Array.Empty<string>()), NumberStyles.Float, CultureInfo.InvariantCulture, out var v); told[o] = (DateTime.UtcNow, v); return v; }
                    j.Each(cls, field, (o, at, f) => { double v = j.Get(at, f); if (ask != null && v <= 0) return; /* not in play: its functions may not be ready */ double most = Most(o); if (double.IsFinite(most) && v < Jobs.Rounded(f, most)) j.Set(at, f, most); }); return nil;
                }
                var best = new Dictionary<long, double>(); Each(a, (o, at, f) => { double v = j.Get(at, f); if (!best.TryGetValue(at, out var b) || v > b) best[at] = v; else if (v < b) j.Set(at, f, b); }); return nil;
            });
            // damage("Class.Function", everyone) or damage("Class.Function", you, others)
            fn("damage", a =>
            {
                var m = Method(Text(a, 0, "The function")); double you = Number(a, 1, "How many times as much it hurts"), others = a.Count > 2 && a[2].IsNotNil() ? Number(a, 2, "How many times as much it hurts everyone else") : you; var p = G; if (you < 0 || others < 0) throw new ArgumentException("Less than nothing would heal. 0 is no damage.");
                var u = E as UnrealView; if (you != others && u == null) throw new NotSupportedException("Only in Unreal games does the engine say which body is yours. Take the function of the player's class or the enemies' class, with one number."); var what = Hits.Of(E, p.Is64, m) ?? throw new NotSupportedException($"{m.Sign} takes no damage that can be made more or less. always(...) can stop it altogether.");
                Hits h = null; long at = 0, me = -1; void Put() { long now = CodeOf(m); if (now == at) return; if (On(() => S.Calls.TryGetValue(now, out var n) && n.StartsWith("Shared"))) throw new InvalidOperationException("Other functions share this code, so changing it would change them too."); if (On(() => S.Changes.Any(c => now < c.At + c.Length && c.At <= now))) throw new InvalidOperationException($"{m.Owner}.{m.Name} is already changed. Put that back first."); h?.Set(false); h = new Hits(p, now, what, you, others); at = now; me = -1; }
                // the function may be the body's own, or that of a part of it
                void Who() { if (you == others) return; long body = u.Me(), k = body == 0 ? 0 : u.ClassAt(body); long cls = Class(m.Owner).Id, mine = body == 0 ? 0 : u.U.IsA(k, cls) ? body : j.Of(m.Owner).FirstOrDefault(o => u.U.OuterOf(o) == body); if (mine != me) { h.Player(me = mine); h.Set(mine != 0); } }
                Put(); Who(); if (you == others) h.Set(true); else if (me == 0) throw new InvalidOperationException($"You have no body with {m.Owner} right now. Try again while you play."); var next = DateTime.UtcNow.AddSeconds(1);
                j.Each(() => { if (DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddSeconds(0.5); try { if (E.Moves) Put(); Who(); if (you == others) h.Set(true); } catch (BadAddress) { } }); j.Restore(() => h.Set(false)); return nil;
            });
            // everyone but the player
            fn("others", a =>
            {
                if (E is not UnrealView u) throw new NotSupportedException("others works in Unreal games, where the engine knows which body is yours."); double v = Number(a, 2, "The value"); var was = new Dictionary<long, (long o, long k, Field f, double v)>(); long me = 0; int turn = 0;
                j.Each(Text(a, 0, "The class"), Text(a, 1, "The field"), (o, at, f) => { if (turn++ % 64 == 0 || me == 0) me = u.Me(); if (me == 0 || o == me || o == 0) return; var now = j.Get(at, f); if (now == Jobs.Rounded(f, v)) return; was.TryAdd(at, (o, E.ClassAt(o), f, now)); j.Set(at, f, v); });
                j.Restore(() => { foreach (var (at, x) in was) try { if (E.ClassAt(x.o) == x.k && j.Get(at, x.f) == Jobs.Rounded(x.f, v)) j.Set(at, x.f, x.v); } catch (BadAddress) { } }); return nil;
            });
            // calls a function of one object again and again
            fn("keep", a =>
            {
                string place = Text(a, 0, "The object"), name = Text(a, 1, "The function"); var given = Enumerable.Range(2, Math.Max(0, a.Count - 2)).Select(i => Plain(a[i])).ToArray(); var next = DateTime.MinValue; long kind = 0; GameMethod m = null; bool told = false;
                void Go() { var (at, f) = j.Lead(place); long o = f != null ? E.Plain(G.ReadPtr(at)) : at, k = o == 0 ? 0 : E.ClassAt(o); if (k == 0) throw new InvalidOperationException($"{place} is no object right now."); if (k != kind) { m = E.Methods(k).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && x.Takes.Count == given.Length) ?? throw new ArgumentException($"{E.Get(k).Name} has no function {name} that takes {given.Length} values."); kind = k; } E.Invoke(m, o, given); }
                Go(); j.Each(() => { if (DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddMilliseconds(250); try { Go(); } catch (Exception x) when (AiTools.Known(x)) { if (!told) Log.Write($"keep {place}.{name}: {x.Message}"); told = true; } }); return nil;
            });
            fn("limit", a => { double v = By(a, "The most it may be"); long me = 0; int turn = 0; bool not = a.Count > 3 && a[3].CastToString() == "others"; if (not && E is not CppView) throw new NotSupportedException("Only for games in C++. Elsewhere name the class of the others."); var kind = not ? Class(a[0].CastToString()).Id : 0; if (not && ((CppView)E).Mine(kind) == null) throw new InvalidOperationException("PCEngine can't tell yet which one is you. Try again once you play."); Each(a, (o, at, f) => { if (not) { if (turn++ % 64 == 0 || me == 0) me = ((CppView)E).Mine(kind)?.At ?? 0; if (me == 0 || o == me) return; } if (j.Get(at, f) > Jobs.Rounded(f, v)) j.Set(at, f, v); }); return nil; });
            fn("gain", a =>
            {
                double by = By(a, "How many times as much"); var last = new Dictionary<long, double>(); Each(a, (o, at, f) =>
                {
                    // shortcut: a rise from nothing to over 100 is taken for a save being loaded; ask for the biggest real gain if a game hands out that much at once
                    double v = j.Get(at, f); if (last.TryGetValue(at, out var was) && v > was && !(was == 0 && v > 100)) { v = Jobs.Rounded(f, was + (v - was) * by); j.Set(at, f, v); } last[at] = v;
                }); return nil;
            });
            fn("times", a =>
            {
                double by = By(a, "How many times as much"); var was = new Dictionary<long, (double from, double to, Field f)>(); var p = G; Each(a, (o, at, f) =>
                {
                    // when the game sets it anew that counts as the real value, unless it grew out of ours
                    double v = j.Get(at, f); if (was.TryGetValue(at, out var x) && (v == x.to || Math.Abs(v) > Math.Abs(x.from) * 1.001)) return; double to = Jobs.Rounded(f, v * by); if (to != v) j.Set(at, f, to); was[at] = (v, to, f);
                });
                void Back() { foreach (var (at, x) in was) try { if (p.Alive && j.Get(at, x.f) == x.to) j.Set(at, x.f, x.from); } catch (BadAddress) { } } j.Restore(Back); return nil;
            });
            DeedWords(j, fn); return j;
        }
    }
}
