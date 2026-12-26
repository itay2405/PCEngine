using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    /// <summary>
    /// The player's party in a game with Larian's story engine. Bonuses are boosts, the texts its items and spells are made of: "AC(5)", "Invulnerable()". The game writes boosts into saves, so what PCEngine
    /// gave a character is written on that character too, in a variable of the story: whatever save is loaded, what is there and what is wanted now are compared, and the difference is added or taken away.
    /// </summary>
    public sealed class Party
    {
        const string Source = "PCEngine", Mark = "PCEngine_Boosts"; readonly OsirisView e; readonly List<string> want = new(); DateTime next; public Party(OsirisView e) => this.e = e;
        public string Do(string name, params string[] given) => e.Invoke(e.Taking(name, given.Length) is { } m && m.Takes.Count == given.Length ? m : throw new NotSupportedException($"This game has no {name}."), 0, given);
        string Text(string name, params string[] given) => Do(name, given) is var s && s is null or "null" ? null : s.Trim('"');
        public List<string> All()
        {
            var l = e.Rows("DB_PartOfTheTeam/1").Select(r => OsirisView.Id(r[0])).Where(g => g.Length == 36).Distinct().ToList();
            return l.Count > 0 ? l : throw new InvalidOperationException("There is no party yet. Load a save, then try again.");
        }
        public string Host()
        {
            All();
            return OsirisView.Id(Text("GetHostCharacter")) ?? throw new InvalidOperationException("There is no party yet. Load a save, then try again.");
        }
        /// <summary>The character the player controls right now.</summary>
        public string You()
        {
            var host = Host();
            var user = Text("GetReservedUserID", host);
            return user == null ? host : OsirisView.Id(Text("GetCurrentCharacter", user)) is { Length: 36 } now ? now : host;
        }
        public List<string> Friends()
        {
            var host = Host();
            var party = All();
            return e.Rows("DB_Origins/1").Select(r => OsirisView.Id(r[0])).Where(c => c != host && party.Contains(c)).Distinct().ToList();
        }
        /// <summary>Whoever fights against the party in the battle that is on.</summary>
        public List<string> Enemies()
        {
            var party = All();
            var fights = e.Rows("DB_Is_InCombat/2").Select(r => (who: OsirisView.Id(r[0]), which: r[1])).ToList();
            var mine = fights.Where(f => party.Contains(f.who)).Select(f => f.which).ToHashSet();
            return fights.Where(f => mine.Contains(f.which) && !party.Contains(f.who) && Do("IsEnemy", party[0], f.who) == "1").Select(f => f.who).ToList();
        }
        /// <summary>Who a word stands for; null when it is no such word.</summary>
        public List<string> Who(string word) => word switch { "you" => new() { You() }, "party" => All(), "friends" => Friends(), "enemies" => Enemies(), _ => null };

        public void Want(string boost, bool on)
        {
            lock (want)
                if (on)
                    want.Add(boost);
                else
                    want.Remove(boost);
        }
        /// <summary>Makes what every member has what is wanted: also for somebody who just joined, and after another save was loaded.</summary>
        public void Even(bool now = false)
        {
            lock (want)
            {
                if (!now && DateTime.UtcNow < next)
                    return;
                next = DateTime.UtcNow.AddSeconds(2);
                var to = want.Distinct().ToList();
                foreach (var c in All())
                {
                    var on = (Text("GetVarString", c, Mark) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
                    if (on.SequenceEqual(to))
                        continue;
                    foreach (var b in to.Except(on))
                        Switch(c, b, true);
                    foreach (var b in on.Except(to))
                        Switch(c, b, false);
                    Do("SetVarString", c, Mark, string.Join("|", to));
                }
            }
        }
        void Switch(string who, string boost, bool on)
        {   // two that aren't boosts, but stay in a save as well
            if (boost == "immortal")
                Do("SetImmortal", who, on ? "1" : "0");
            else if (boost == "nocrime")
                Do(on ? "CharacterDisableAllCrimes" : "CharacterEnableAllCrimes", who);
            else if (on)
                Do("AddBoosts", who, boost, Source, OsirisView.Nobody);
            else
                Do("RemoveBoosts", who, boost, "0", Source, OsirisView.Nobody);
        }
    }

    public static partial class Cheats
    {
        /// <summary>For games that hand their party to the story engine: made of its own functions and boosts, for everyone in the party.</summary>
        static IEnumerable<Idea> Every(OsirisView e)
        {
            var c = e.Classes()[0];
            double left = 100;
            Idea Make(string group, string title, string line, string why) => new()
            {
                Group = group,
                Title = title,
                Line = line,
                Why = why,
                Class = c,
                Of = line,
                Living = 1,
                Score = left -= 0.1
            };
            bool Has(params string[] names) => names.All(e.Has);
            if (!Has("AddBoosts", "RemoveBoosts", "SetVarString", "GetVarString", "GetHostCharacter"))
                yield break;
            string A(string f, params string[] with) => $"act({Q("Osi." + f)}{string.Concat(with.Select(w => ", " + (double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? w : Q(w))))})";
            string B(params string[] boosts) => $"boost({string.Join(", ", boosts.Select(Q))})";
            string Free(params string[] what) => B(what.Select(w => $"ActionResourceConsumeMultiplier({w})").ToArray());
            const string life = "Stay alive", never = "Never run out", money = "Money and experience", more = "Stronger", move = "Movement", foes = "Enemies", open = "Free and unlocked", change = " Change the number to what you like.";
            yield return Make(life, "Nothing hurts your party", B("Invulnerable()"), "Everyone in your party is invulnerable, by a bonus the game's own spells use.");
            yield return Make(life, "Nobody in your party dies", B("immortal"), "They still take damage, but nobody dies or goes down.");
            yield return Make(life, "Heal the party", A("SetHitpointsPercentage", "party", "100", "Guaranteed"), "Everyone's health is full.");
            yield return Make(life, "As after a long rest", A("RestoreParty", "you"), "Health, spell slots and everything else a rest gives back, without the rest.");
            yield return Make(life, "Raise the dead", A("Resurrect", "party", OsirisView.Nobody, "0"), "Everyone in your party who is dead stands up again.");
            yield return Make(life, "Bad conditions are gone", A("RemoveHarmfulStatuses", "party"), "Burning, poisoned, asleep and the like.");
            yield return Make(life, "Attacks on you always miss", B("CriticalHit(AttackTarget,Failure,Always)"), "Every attack roll against your party is a critical miss. Spells that ask for a saving throw still work on you.");
            yield return Make(life, "More armour class", B("AC(10)"), "10 more for everyone." + change);
            yield return Make(life, "More health", B("IncreaseMaxHP(100)"), "Everyone's most goes up by 100." + change);
            yield return Make(life, "Falling does no damage", B("FallDamageMultiplier(0)"), "From any height.");
            yield return Make(life, "Saving throws succeed more", B("RollBonus(SavingThrow,20)", "RollBonus(DeathSavingThrow,20)"), "20 is added to each." + change);
            yield return Make(never, "Actions cost nothing", Free("ActionPoint,0,0", "BonusActionPoint,0,0", "ReactionActionPoint,0,0"), "Actions, bonus actions and reactions, as many as you like in a turn.");
            yield return Make(never, "Spell slots are never used up", Free(Enumerable.Range(1, 9).Select(i => $"SpellSlot,0,{i}").Concat(Enumerable.Range(1, 5).Select(i => $"WarlockSpellSlot,0,{i}")).ToArray()), "Of every level.");
            yield return Make(never, "Class powers are never used up", Free("Rage KiPoint SorceryPoint BardicInspiration SuperiorityDie ChannelDivinity ChannelOath LayOnHandsCharge WildShape NaturalRecoveryPoint ArcaneRecoveryPoint WarPriestActionPoint FungalInfestationCharge LuckPoint SneakAttack_Charge TidesOfChaos".Split(' ').Select(r => r + ",0,0").ToArray()), "Rage, ki, sorcery points, bardic inspiration and so on.");
            yield return Make(never, "Everything is ready again", A("ResetCooldowns", "party"), "What works once per turn, fight or rest.");
            yield return Make(money, "More gold", A("PartyAddGold", "you", "5000"), "5,000 gold, shared out among your party." + change);
            yield return Make(money, "More experience", A("AddExplorationExperience", "party", "1000"), "1,000 for everyone in the party." + change);
            yield return Make(money, "More inspiration", A("PartyIncreaseActionResourceValue", "you", "InspirationPoint", "4"), "Four, the most there can be.");
            yield return Make(money, "Traders ask almost nothing", A("SetGlobalPriceModifier", "0.1"), "A tenth of every price. 1 is the usual one: run it with 1 to go back.");
            yield return Make(money, "Camp supplies", A("TemplateAddTo", "efcb70b7-868b-4214-968a-e23f6ad586bc", "you", "1", "1"), "A pack worth 40, enough for a long rest.");
            yield return Make(money, "Five healing potions", A("TemplateAddTo", "d47006e9-8a51-453d-b200-9e0d42e9bbab", "you", "5", "1"), "For the character you control. Any item can be had this way, by the number of its template.");
            yield return Make(more, "Every hit is a critical hit", B("CriticalHit(AttackRoll,Success,Always)"), "Every attack of your party hits, and hits critically.");
            yield return Make(more, "More damage", B("DamageBonus(20)"), "20 are added to every hit of a weapon or spell." + change);
            yield return Make(more, "Attacks hit more often", B("RollBonus(Attack,10)"), "10 are added to every attack roll." + change);
            yield return Make(more, "Your spells are harder to resist", B("SpellSaveDC(10)"), "By 10." + change);
            yield return Make(more, "Roll at least 20 on every check", B("MinimumRollResult(SkillCheck,20)", "MinimumRollResult(RawAbility,20)"), "Picking locks, persuading, noticing.");
            yield return Make(more, "Advantage on everything", B("Advantage(AttackRoll)", "Advantage(AllSavingThrows)", "Advantage(AllAbilities)", "Advantage(AllSkills)"), "Every roll is made twice, and the better one counts.");
            foreach (var a in new[] { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" })
                yield return Make(more, "More " + a.ToLowerInvariant(), B($"Ability({a},6)"), "6 more for everyone." + change);
            yield return Make(more, "More actions in a turn", B("ActionResource(ActionPoint,2,0)"), "Two more for everyone." + change);
            yield return Make(more, "Your party acts first", B("Initiative(30)"), "30 are added when a fight begins.");
            yield return Make(move, "Walk as far as you like", Free("Movement,0,0"), "Moving costs nothing in your turn. One path can still only be as long as your movement.");
            yield return Make(move, "Three times the movement", B("ActionResourceMultiplier(Movement,300,0)"), "In every turn." + change);
            yield return Make(move, "Jump farther", B("JumpMaxDistanceMultiplier(3)"), "Three times as far." + change);
            yield return Make(move, "Remember where you stand", "spot()", "For \"Go back there\".");
            yield return Make(move, "Go back there", "back()", "The character you control stands where it was when you remembered the place.");
            yield return Make(move, "Carry more", B("CarryCapacityMultiplier(20)"), "Twenty times as much." + change);
            yield return Make(foes, "Everyone you fight dies", A("Die", "enemies", "0", "you", "1", "0"), "All enemies in the battle that is on. They leave what they carry.");
            yield return Make(foes, "Crimes go unnoticed", B("nocrime"), "Nobody reacts when your party steals, trespasses or attacks.");
            yield return Make(open, "Companions like you more", A("ChangeApprovalRating", "friends", "you", "0", "10"), "10 points from every companion in your party.");
            yield return Make(open, "Choose your class anew", A("StartRespec", "you"), "The game's own screen for it, free of charge, for the character you control.");
            yield return Make(open, "One more mind flayer power", A("AddTadpole", "you", "1"), "A parasite for the character you control.");
            yield return Make(open, "A larger party", A("SetMaxPartySizeOverride", "8"), "Up to eight. The usual limit is 4: run it with 4 before you go on without cheats.");
            yield return Make(open, "Use any weapon and armour", B("SimpleWeapons MartialWeapons LightArmor MediumArmor HeavyArmor Shields".Split(' ').Select(x => $"Proficiency({x})").ToArray()), "Your party is proficient with all of them.");
            yield return Make(open, "See in the dark", B("DarkvisionRangeMin(50)"), "50 metres, for everyone.");
        }
    }

    public sealed partial class AiTools
    {
        Party party; OsirisView partyOf; Party Mine(OsirisView e)
        {
            if (partyOf != e)
            {
                partyOf = e;
                party = new(e);
            }
            return party;
        }
        /// <summary>A function of the story, where "you", "party", "friends" and "enemies" stand for those characters. Answers how often it was called.</summary>
        int Deed(OsirisView e, string full, IReadOnlyList<string> given)
        {
            var m = e.MethodNamed(full) ?? throw new ArgumentException($"The story has no function {full}.");
            m = e.Taking(m.Name, given.Count) is { } n && m.Name is not ("Add" or "Remove") ? n : m;
            if (m.Takes.Count != given.Count)
                throw new ArgumentException(m.Wants);
            var ways = new List<string[]> { given.ToArray() };
            for (int i = 0; i < given.Count; i++)
                if (m.Takes[i].type != "text" && Mine(e).Who(given[i]) is { } who)
                    ways = ways.SelectMany(w => who.Select(x => { var y = w.ToArray(); y[i] = x; return y; })).ToList();
            if (ways.Count == 0)
                throw new InvalidOperationException(given.Contains("enemies") ? "Nobody fights against you right now." : "Nobody like that is there right now.");
            Exception bad = null;
            int done = 0;
            foreach (var w in ways)
                try
                {
                    e.Invoke(m, 0, w);
                    done++;
                }
                catch (InvalidOperationException x) { bad = x; }
            return done > 0 ? done : throw bad;
        }
        /// <summary>The story as scripts for these games write it: Osi.GetHitpoints(who), Osi.DB_Players:Get(nil), Osi.DB_Players(who).</summary>
        void StoryWords(Moon.Script l, Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            fn("boost", a =>
            {
                var e = E as OsirisView ?? throw new NotSupportedException("boost works in games with Larian's story engine.");
                var all = Enumerable.Range(0, a.Count).Select(i => a[i].Type == Moon.DataType.String ? a[i].String : throw new ArgumentException("A boost is a text, like \"AC(5)\".")).ToList();
                if (all.Count == 0)
                    throw new ArgumentException("The boost is missing, like \"AC(5)\".");
                if (all.FirstOrDefault(b => b.Contains('|')) is { } odd)
                    throw new ArgumentException($"{odd} is no boost.");
                var with = Mine(e);
                foreach (var b in all)
                    with.Want(b, true);
                try
                {
                    with.Even(true);
                }
                catch { foreach (var b in all) with.Want(b, false); throw; }
                j.Each(() => { try { with.Even(); } catch (Exception x) when (x is InvalidOperationException or TimeoutException or BadAddress) { } /* between two saves there is no party */ });
                j.Restore(() => { foreach (var b in all) with.Want(b, false); if (G_(out _)) with.Even(true); });
                return Moon.DynValue.Nil;
            });
            if (S.Shapes?.Engine is not OsirisView v)
                return;
            Moon.DynValue Fn(Func<Moon.CallbackArguments, Moon.DynValue> f) => Moon.DynValue.NewCallback((c, a) => Safe(() => f(a)));
            Moon.DynValue One((Kind k, string s) x) => x.k == Kind.Pointer ? Moon.DynValue.NewString(x.s) : Answer(x.s);
            List<string> Given(Moon.CallbackArguments a, int from) => Enumerable.Range(from, Math.Max(0, a.Count - from)).Select(i => Plain(a[i])).ToList();
            var osi = new Moon.Table(l);
            var meta = new Moon.Table(l);
            osi.MetaTable = meta;
            l.Globals["Osi"] = osi;
            meta["__index"] = Fn(a =>
            {
                var name = a[1].CastToString();
                if (!v.Has(name))
                    throw new ArgumentException($"The story has no {name}.");
                if (!v.IsFacts(name))
                    return Fn(b => { var given = Given(b, 0); var m = v.Taking(name, given.Count) ?? throw new NotSupportedException(name + " belongs to the engine and can't be called."); var o = new List<(Kind, string)>(); var said = v.Do(m, given, o); return o.Count > 0 ? o.Count == 1 ? One(o[0]) : Moon.DynValue.NewTuple(o.Select(One).ToArray()) : m.Returns == "System.Void" || said == "null" ? Moon.DynValue.Nil : Answer(said); });
                var db = new Moon.Table(l);
                var how = new Moon.Table(l);
                db.MetaTable = how;
                string Sized(int n) => v.Has($"{name}/{n}") ? $"{name}/{n}" : throw new ArgumentException($"There is no {name} with {n} values.");
                how["__call"] = Fn(b => { var g = Given(b, 1); v.Do(v.MethodNamed(Sized(g.Count) + ".Add"), g, null); return Moon.DynValue.Nil; });
                db["Delete"] = Fn(b => { var g = Given(b, 1); v.Do(v.MethodNamed(Sized(g.Count) + ".Remove"), g, null); return Moon.DynValue.Nil; });
                db["Get"] = Fn(b => { var g = Given(b, 1); return Moon.DynValue.NewTable(l, v.Rows(g.Count == 0 ? name : Sized(g.Count)).Where(r => g.Select((x, i) => b[i + 1].IsNil() || OsirisView.Id(x) == OsirisView.Id(r[i])).All(x => x)).Select(r => Moon.DynValue.NewTable(l, r.Select(x => OsirisView.Id(x) != x ? Moon.DynValue.NewString(x) : Answer(x)).ToArray())).ToArray()); });
                return Moon.DynValue.NewTable(db);
            });
        }
        sealed class StoryBody : IBody
        {
            readonly Party q; readonly string who; public StoryBody(Party q)
            {
                this.q = q;
                who = q.You();
            }
            public string Name => who; public bool Alive => true; public float Metre => 1;
            public float[] Stand() => q.Do("GetPosition", who).Split(", ").Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); public void Put(float[] at) => q.Do("TeleportToPosition", new[] { who }.Concat(at.Select(x => x.ToString("R", CultureInfo.InvariantCulture))).Concat(new[] { "", "0", "0", "0", "0", "1" }).ToArray());
            public float[][] Look() => throw new NotSupportedException("The story engine doesn't say where you look, so there is no flying here."); public void Ghost(bool on)
            {
                if (on)
                    Look();
            }
        }
    }
}
