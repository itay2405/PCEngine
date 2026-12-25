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
        static readonly HashSet<string> give = W("add give gain earn grant award increase obtain acquire"), prize = W("gold coin coins money cash gem gems currency credits credit souls xp exp experience diamonds crystals scrap points point level levels tokens dna shards score lives life health ammo energy stamina keys resources resource silk ichor focus transfers geo silver ore perk talent skill reroll rerolls clones"),
            up = W("level levels rank"), rise = W("revive resurrect respawn"), idle = W("on update awake start init initialize draw register unregister subscribe unsubscribe dump log print tick receive ctor cctor dispose serialize deserialize get is has can late fixed validate find create rep server client multicast try internal execute parse send bind handle notify"),
            fight = W("damage crit critical critchance luck accuracy cooldownrate range radius pickup magnet knockback pierce piercing penetration area duration projectiles bounces lifesteal evasion dodge armor attack firerate bounce size accuracy strength defense defence recovery regen regeneration acceleration mult multiplier multishot reach"), wobble = W("spread recoil scatter bloom sway inaccuracy kickback"),
            carrier = W("stats stat weapon weapons gun guns modifiers modifier attributes attribute ability abilities skill skills upgrades upgrade motor movement controller body shooting shooter attacker combat inventory loadout data"),
            passing = W("last time timer id index type color colour sound name anim animation text icon ui layer tag prefab curve force event done taken dealt received min start end begin source target offset position direction hash count total color ratio percentage threshold interval angle fade show display camera falloff freeze wait delay down up smoothing party collider steer");
        /// <summary>A class its makers wrote to cheat with while they tested the game.</summary>
        internal static bool Backdoor(IEngine e, ClassInfo c)
        {
            var n = Last(c.Name); if (n.Contains('<') || n.Contains('`') || Tools.IsMatch(c.Name)) return false; if (e.Unreal) return n == "CheatManager" || c.Parent?.EndsWith("CheatManager") == true || n.Contains("CheatManager") && !n.Contains("Extension") && !n.Contains("Settings") && !n.Contains("Helper");
            var w = Words(n); if (Is(w, W("anti sheet attribute signal data hider log entry ui xbox settings page button text popup platform"))) return false; return Is(w, W("cheat cheats cheating godmode devtools")) || w.Contains("debug") && Is(w, W("menu commands command tools functions actions")) && !Is(w, W("base suggestion suggestions")) || Is(w, W("command commands console")) && Is(w, W("handler commands controller manager command")) && w.Length <= 3 || w.Contains("dev") && Is(w, W("commands command menu tools console"));
        }
        /// <summary>What to hand a function, when it only takes numbers, yes or no, and the player; null when it wants more. Switch: it takes nothing but yes or no.</summary>
        static string Given(IEngine e, GameMethod m, string[] w, bool Backdoor_, out bool onoff)
        {
            onoff = m.Takes.Count == 1 && m.Takes[0].type is "System.Boolean" or "bool"; if (m.Takes.Count > 4) return null; var o = new List<string>(); foreach (var (name, type, kind) in m.Takes)
            {
                var n = Words(name); if (type is "System.Boolean" or "bool") o.Add(Is(n, W("silent skip hide show popup notify effects save from")) ? "false" : "true"); else if (kind == Kind.Byte) o.Add("0"); else if (kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double) o.Add(o.Any(x => x is not ("true" or "false" or "\"you\"")) ? "1" : Is(w, up) ? w.Contains("set") ? "50" : "1" : Is(w, W("points point perk talent skill lives life keys clones reroll rerolls")) ? "5" : Is(w, most) && !Is(w, W("speed size")) ? "1000" : w[0] == "heal" ? "1000" : Is(w, W("health hp energy stamina speed size scale multiplier mult fov")) ? Is(w, W("speed size scale multiplier mult")) ? "2" : "100" : Is(w, money) || Is(w, prize) ? "1000" : "1");
                else if (kind == Kind.Pointer && Is(Words(Last(type)), player)) o.Add("\"you\""); else if (e.Unreal && kind == Kind.Pointer && (Last(type) is "Actor" or "Object" or "PlayerController" or "Pawn" && Is(n, W("target context actor owner player world")))) o.Add("\"you\""); else if (kind == Kind.Auto && ByName(e, type) is { Parent: "Enum" or "System.Enum" }) o.Add("0"); else if (Backdoor_ && (type is "System.String" or "StrProperty")) o.Add("\"\""); else return null;
            }
            return string.Concat(o.Select(x => ", " + x));
        }
        /// <summary>What a class can be asked to do once, or to do until told otherwise.</summary>
        static IEnumerable<Idea> Deeds(IEngine e, ClassInfo c, bool dev, bool foe, List<GameMethod> ms, Func<string, string, string, string, string, string, double, Idea> make, Func<string, string> owner)
        {
            bool Worth(string[] w) => Is(w, prize.Except(up).Except(W("points point")).ToHashSet()) && (!Is(w, store) || Stored(w)) || w.Length > 1 && w[^1] is "points" or "point" && (w.Length == 2 && first_(w) || Pointed(w[1..])) || w[^1] is "level" or "levels" or "rank" && (w.Length == 2 || Is(w, player) && w.Length <= 3 || Is(w, W("skill xp exp"))); static bool first_(string[] w) => w[0] is not ("set" or "change" or "adjust"); var seen = new HashSet<string>(); foreach (var m in ms)
            {
                if (m.Generic || m.Abstract || m.Bare || m.Wrapper || m.Written || m.Name.StartsWith(".") || m.Name.Contains('<') || m.Name.Contains('.') || m.Name.StartsWith("add_") || m.Name.StartsWith("remove_") || m.Name.StartsWith("OnRep_") || !seen.Add(m.Name)) continue; var w = Words(m.Name); if (w.Length is 0 or > 9) continue; var first = w[0]; var own = dev || Is(new[] { first }, W("cheat cheats debug dev c")) && w.Length > 1; if (!own && w.Length > 5) continue;
                string group = null, title = null, why = null; double plus = -0.4 * (w.Length - 1); int numbers = m.Takes.Count(t => t.kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double);
                if (own) { var rest = w.SkipWhile(x => x is "cheat" or "cheats" or "debug" or "dev" or "c" or "r" or "use").ToArray(); if (rest.Length == 0 || idle.Contains(rest[0]) || Is(rest, W("log dump print draw gizmos gui hud menu window tooltip input keyboard"))) continue; group = "Left by the developers"; title = Say(rest); if (rest[^1] is "command" or "cheat") title = Say(rest[..^1]); why = $"{m.Sign} is a tool the makers of the game left in it."; plus += Is(rest, hits) || Is(rest, prize) || Is(rest, W("unlock all kill god fly complete win")) ? 6 : 3; }
                else if (first is "clear" or "remove" or "cure" or "reset" && Is(w, afflict) && !(first == "reset" && w[^1] == "status") && w.Length <= 5 && !Is(w, W("icon icons tint ui text effect particle visual visuals bar hud page")) && !foe) { group = "Stay alive"; title = Say(w); why = $"The game's own {m.Name}, called once: what ails you is gone."; plus += 3; }
                else if (idle.Contains(first) || Is(w, W("ui text animation anim sound icon listener callback event effect vfx sfx display popup visual particle hud prefab state routine coroutine"))) continue;
                else if (w.Contains("all") && Is(w, W("kill destroy defeat")) && (Is(w, enemy) || Is(w, W("all")) && w.Length == 2)) { group = "Enemies"; title = "Kill them all"; why = $"The game's own {m.Name}, called once."; plus += 4; }
                else if (foe && Is(new[] { first }, die) && w.Length <= 2 && m.Takes.Count <= 1) { group = "Enemies"; title = "Every enemy dies now"; why = $"{m.Name} is called once for each that is there."; plus += 1; }
                else if (foe) continue;
                else if (Is(w, W("unlock acquire complete finish open reveal discover activate collect")) && Is(w, W("all everything every entire"))) { group = "Free and unlocked"; title = Say(w); why = $"The game's own {m.Name}, called once. It may be written into your save."; plus += 4; }
                else if (numbers >= 1 && give.Contains(first) && Worth(w) && !Is(w, W("max listener modifier multiplier"))) { bool pay = Is(w, money) || Is(w, up) || Is(w, W("points point score resources geo silver shards dna")); group = pay ? "Money and experience" : Is(w, health) ? "Stay alive" : "Never run out"; title = Say(w); why = $"The game's own {m.Name}, called once with the number you choose."; plus += 4; }
                else if (first is "set" or "change" or "adjust" && numbers == 1 && (Is(w, health) || Is(w, store) && Stored(w) || Is(w, money) || Worth(w))) { group = Is(w, health) ? "Stay alive" : Is(w, money) || Is(w, up) || Is(w, W("points point score")) ? "Money and experience" : "Never run out"; title = Say(w) is var t && first == "set" ? "Set " + char.ToLowerInvariant(t[0]) + t[1..] : t; why = $"The game's own {m.Name}, called once with the number you choose."; plus += 2; }
                else if (m.Takes.Count <= 1 && (w.SequenceEqual(new[] { "level", "up" }) || w.Length == 2 && first is "gain" or "add" && Is(w, up))) { group = "Money and experience"; title = "Level up"; why = $"The game's own {m.Name}, called once."; plus += 4; }
                else if (m.Takes.Count == 0 && first is "warp" or "teleport" && w.Length > 1 && !foe) { group = "Movement"; title = Say(w); why = $"The game's own {m.Name}, called once."; plus += 2; }
                else if (m.Takes.Count <= 2 && (fill.Contains(first) || rise.Contains(first) || give.Contains(first) && Is(w, W("full max")) && Is(w, store)) && w.Length <= 5 && !Is(w, W("start end stop delay time rate amount before after ui")) && (rise.Contains(first) && w.Length <= 3 || first == "heal" || w.Length == 1 || Is(w, health) || Is(w, store) || Is(w, W("all full max everything")) || w.Length == 2 && first is "refill" or "replenish")) { group = rise.Contains(first) || first == "heal" || Is(w, health) ? "Stay alive" : "Never run out"; title = Say(w) + " now"; why = $"The game's own {m.Name}, called once."; plus += 3; }
                else continue;
                if (Given(e, m, w, own, out bool onoff) is not { } given) continue; var full = Q(c.Name + "." + m.Name); yield return make(group, title, onoff ? $"mode({full})" : $"act({full}{given})", why, m.Name, owner(m.Owner), plus);
            }
        }
        /// <summary>Points one collects: not places on a map, and not what a hit is made of.</summary>
        static bool Pointed(string[] w) => w.Length is > 1 and < 4 && w[^1] is "points" or "point" && !Is(w, W("hit way check spawn path patrol view control mid end start attack attach fire muzzle anchor target grab pivot contact collision look ground nav save drop exit entry aim shoot raycast weak pressure exclamation interest snap mount hold max min per cost required needed total last old previous text ui label resting starting start current set breath bonus num number all of"));
        /// <summary>Yes-or-no things with a side that helps: what may be kept from happening, and what one can have.</summary>
        static Idea Switch(Field f, string[] w, bool foe, bool mine, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, double plain, string both)
        {
            if (w.Length > 6 || Is(w, W("was seen first after if once old last prev previous ui text icon sound anim animation event editor debug"))) return null; bool no = Is(w, W("cannot cant no disable disabled ignore prevent block")); string on = $"hold({at}, true)", off = $"hold({at}, false)", why = "A switch the game itself has.";
            if (Is(w, W("spawn spawning spawns")) && Is(w, halt) && w.Length <= 4) return make("Enemies", "Nothing new appears", on, why, f.Name, of, plain + 2);
            if (w.Contains("time") && Is(w, halt) && w.Length <= 4 && !Is(w, W("scale until timer"))) return make("Enemies", "Time stands still", on, why, f.Name, of, plain + 1);
            if (foe) return null; if (Is(w, W("fall falling")) && (Is(w, hurt) || no) || no && Is(w, W("stagger reactions knockback knockdown ragdoll stun flinch"))) return make("Stay alive", no ? Say(w) : "No " + Say(w.Where(x => x is not ("has" or "take" or "takes" or "can" or "should" or "enable" or "enabled" or "use")).ToArray()).ToLowerInvariant(), no ? on : off, why + both, f.Name, of, plain + 2);
            if (w[0] is "should" or "can" or "use" or "enable" && Is(w, W("lower drain consume deplete lose decrease spend")) && (Is(w, store) || Is(w, health))) return make("Never run out", Say(w[1..].Where(x => !W("lower drain consume deplete lose decrease spend").Contains(x)).ToArray()) + " doesn't drain", off, why + both, f.Name, of, plain + 2);
            return mine && w.Length <= 4 && w[0] is "has" or "have" or "unlocked" && Is(w, gear) ? make("Free and unlocked", "You have " + string.Join(" ", w[1..]), on, why + " It may be written into your save.", f.Name, of, plain + 1) : null;
        }
        /// <summary>Numbers that make the player stronger: how hard, how fast, how far.</summary>
        static Idea Strong(ClassInfo c, Field f, string[] w, bool mine, string[] cw, string at, Func<string, string, string, string, string, string, double, Idea> make, string of, double plain)
        {
            if (w.Length > 5 || !mine && !Is(cw, carrier)) return null; if (Is(w, wobble) && !Is(w, W("time speed index"))) return make("Stronger", "No " + string.Join(" ", w.Where(x => x is not ("current" or "max" or "min" or "base"))), $"hold({at}, 0)", $"{f.Name} stays 0: shots go where you aim.", f.Name, of, plain + 1);
            if (Is(w, price) && Is(w, W("mult multiplier"))) return make("Free and unlocked", Say(w[..^1]) + " is 0", $"hold({at}, 0)", $"{f.Name} stays 0.", f.Name, of, plain); if (Is(w, wait) && !Is(w, W("reduction speed rate recovery"))) return null; /* twice the wait helps nobody */
            bool rate = w.Contains("rate") && Is(w, W("fire attack shot shoot")) || w.Contains("speed") && Is(w, W("attack fire reload cast shoot swing")); if (!rate && !Is(w, fight) || Is(w, passing) || Is(w, enemy)) return null; if (!rate && w.All(x => x is "mult" or "multiplier" or "range" or "size" or "duration" or "radius" or "attack" or "strength" or "area") && w.Length == 1 && !mine && !Is(cw, W("stats stat attributes weapon"))) return null;
            return make("Stronger", "More " + Say(w).ToLowerInvariant(), $"times({at}, 2)", $"{f.Name} is doubled. Change the 2 to what you like.", f.Name, of, plain + (Is(w, W("damage crit critical")) || rate ? 2 : 0));
        }
    }

    public sealed partial class UnrealView
    {
        /// <summary>The object that carries a game's cheat functions. Finished games come without one: then it is made, as the engine itself does when cheats are allowed.</summary>
        public long Cheater(long cls)
        {
            long pc = U.Controller(); if (pc == 0 && U.FindClass("PlayerController") is var pk and not 0) pc = U.Instances(pk, 8).FirstOrDefault(o => U.Obj(o, "Pawn") != 0); if (pc == 0) throw new InvalidOperationException("There is no player yet. Try again once you play."); long has = U.Obj(pc, "CheatManager"); if (has != 0 && U.IsA(U.ClassOf(has), cls)) return has;
            var spawn = Methods(U.FindClass("GameplayStatics")).FirstOrDefault(m => m.Name == "SpawnObject") ?? throw new NotSupportedException("This version of the engine can't make the object that cheats."); if (!long.TryParse(Invoke(spawn, 0, new[] { cls.ToString("X"), pc.ToString("X") }), NumberStyles.HexNumber, null, out var made) || !U.IsObject(made)) throw new InvalidOperationException("The game didn't make the object that cheats.");
            p.Write(U.At(pc, "CheatManager"), made); if (Methods(cls).FirstOrDefault(m => m.Name == "ReceiveInitCheatManager") is { } init) Invoke(init, made, Array.Empty<string>()); return made;
        }
    }

    public sealed partial class AiTools
    {
        /// <summary>Calls a function on whatever it belongs to: the class itself, the object that cheats, or every living object of its class. Answers how many that were.</summary>
        int Do(Jobs j, string full, IReadOnlyList<string> given)
        {
            var e = E; var m = Method(full, given.Count); var u = e as UnrealView; var with = given.Select((g, i) => g != "you" || m.Takes[i].type is "System.String" or "StrProperty" ? g : u == null ? Only(j, m.Takes[i].type) : Your(u, m.Takes[i].type)).ToList(); if (m.Static) { e.Invoke(m, 0, with); return 1; }
            var cls = full[..full.LastIndexOf('.')]; var c = Class(cls); if (u != null && u.U.FindClass("CheatManager") is var root and not 0 && u.U.IsA(c.Id, root)) { e.Invoke(m, u.Cheater(c.Id), with); return 1; }
            var native = e is UnityView ? e.Get(c.Id).Fields.FirstOrDefault(f => f.Name == "m_CachedPtr" && !f.Static) : null; int done = 0; Exception bad = null; foreach (var o in j.Of(cls).Take(500)) try { if (native != null && G.ReadPtr(o + native.Offset) == 0) continue; e.Invoke(m, o, with); done++; } catch (Exception x) when (x is InvalidOperationException or BadAddress) { bad = x; }
            return done > 0 ? done : throw bad ?? new InvalidOperationException($"No {c.Name} exists right now. Try again while you play.");
        }
        /// <summary>In other engines you are known only while you are the only one of your kind.</summary>
        string Only(Jobs j, string type) => j.Of(type) is { Count: 1 } l ? l[0].ToString("X") : throw new InvalidOperationException($"There is no way to tell which {type} is you.");
        static string Your(UnrealView u, string type) { type = type.Split('.', '/')[^1]; long body = u.Me(), pc = u.U.Controller(), k = u.U.FindClass(type); foreach (var o in new[] { pc, body }) if (o != 0 && (k == 0 || u.U.IsA(u.U.ClassOf(o), k))) return o.ToString("X"); throw new InvalidOperationException("There is no player yet. Try again once you play."); }
        void DeedWords(Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            string Name(Moon.CallbackArguments a) => a.Count > 0 && a[0].Type == Moon.DataType.String ? a[0].String : throw new ArgumentException("The function is missing, like \"Player.AddGold\"."); List<string> Rest(Moon.CallbackArguments a) => Enumerable.Range(1, a.Count - 1).Select(i => Plain(a[i])).ToList();
            fn("act", a => Moon.DynValue.NewNumber(Do(j, Name(a), Rest(a))));
            fn("mode", a => { var n = Name(a); Do(j, n, new[] { "true" }); j.Restore(() => { try { Do(j, n, new[] { "false" }); } catch (Exception x) when (Known(x)) { Log.Write($"mode {n}: {x.Message}"); } }); j.Each(() => { }); return Moon.DynValue.Nil; });
        }
    }
}
