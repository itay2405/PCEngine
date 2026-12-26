using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    public static partial class Cheats
    {
        /// <summary>For games on REDengine: what its own systems do when they are asked, and the switches its makers used while testing.</summary>
        static IEnumerable<Idea> Every(RedView e)
        {
            var c = e.Classes().First(x => x.Name == "PlayerPuppet");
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
            const string life = "Stay alive", never = "Never run out", money = "Money and experience", more = "Stronger", move = "Movement", foes = "Enemies", open = "Free and unlocked", change = " Change the number to what you like.";
            string item = "TransactionSystem.GiveItemByTDBID";
            string God(string kind) => $"during(\"GodModeSystem.AddGodMode\", \"GodModeSystem.RemoveGodMode\", \"you\", {Q(kind)}, \"PCEngine\")";
            string Full(string pool) => $"keep(\"StatPoolsSystem\", \"RequestSettingStatPoolMaxValue\", \"you\", {Q(pool)}, \"you\")";
            string Items(params (string name, int n)[] l) => string.Join("; ", l.Select(x => $"act({Q(item)}, \"you\", {Q(x.name)}, {x.n})"));
            yield return Make(life, "Nothing hurts you", God("Invulnerable"), "What the game itself does with people the story needs.");
            yield return Make(life, "You never die", God("Immortal"), "You still take damage, but your health never reaches 0.");
            yield return Make(life, "Health stays full", Full("Health"), "Filled up a few times a second. One very hard hit can still kill.");
            yield return Make(life, "More health", "stat(\"Health\", 500)", "Your most goes up by 500." + change);
            yield return Make(life, "More armour", "stat(\"Armor\", 1000)", "1,000 more." + change);
            yield return Make(life, "Falls do no damage", "stat(\"FallDamageReduction\", 1)", "All of it is taken away.");
            yield return Make(life, "Breathe under water", Full("Oxygen"), "Your air is filled up all the time.");
            yield return Make(never, "More ammunition", Items(("Ammo.HandgunAmmo", 500), ("Ammo.RifleAmmo", 700), ("Ammo.ShotgunAmmo", 200), ("Ammo.SniperRifleAmmo", 100)), "For every kind of gun, as much as you can carry." + change);
            yield return Make(never, "Magazines that hardly end", "stat(\"MagazineCapacity\", 100, \"times\", \"weapon\")", "A hundred times as much, for the weapon you hold. Reload once, and all your ammunition goes in.");
            yield return Make(never, "Stamina stays full", Full("Stamina"), "Run, dodge and swing for as long as you like.");
            yield return Make(never, "RAM stays full", Full("Memory"), "As many quickhacks as you like.");
            yield return Make(never, "Grenades are always ready", Full("GrenadesCharges"), "The charges are filled up at once.");
            yield return Make(never, "Healing is always ready", Full("HealingItemsCharges"), "MaxDocs and Bounce Backs are filled up at once.");
            yield return Make(never, "The projectile launcher is always loaded", Full("ProjectileLauncherCharges"), "For the arm cyberware.");
            yield return Make(never, "Cyberware is ready again at once", "stat(\"CyberwareCooldownReduction\", 1)", "Its waiting time goes down.");
            yield return Make(money, "More money", Items(("Items.money", 50000)), "50,000 eurodollars." + change);
            yield return Make(money, "Crafting parts", Items(new[] { "Common", "Uncommon", "Rare", "Epic", "Legendary" }.Select(q => ($"Items.{q}Material1", 500)).ToArray()), "500 of each of the five tiers." + change);
            yield return Make(money, "Quickhack parts", Items(new[] { "Uncommon", "Rare", "Epic", "Legendary" }.Select(q => ($"Items.QuickHack{q}Material1", 200)).ToArray()), "200 of each of the four tiers." + change);
            yield return Make(money, "Two levels up", "act(\"PlayerDevelopmentData.AddLevels\", \"Level\", 1)", "With the points they bring. The game always adds one more than the number. It goes into your save.");
            yield return Make(money, "More street cred", "act(\"PlayerDevelopmentData.AddLevels\", \"StreetCred\", 4)", "Five levels: the game always adds one more than the number. It goes into your save." + change);
            yield return Make(money, "More attribute points", "act(\"PlayerDevelopmentData.AddDevelopmentPoints\", 5, \"Attribute\")", "Five to spend. It goes into your save." + change);
            yield return Make(money, "More perk points", "act(\"PlayerDevelopmentData.AddDevelopmentPoints\", 5, \"Primary\")", "Five to spend. It goes into your save." + change);
            yield return Make(money, "More relic points", "act(\"PlayerDevelopmentData.AddDevelopmentPoints\", 3, \"Espionage\")", "For the skills of Phantom Liberty. It goes into your save." + change);
            foreach (var (skill, named) in new[] { ("CoolSkill", "Headhunter"), ("IntelligenceSkill", "Netrunner"), ("ReflexesSkill", "Shinobi"), ("StrengthSkill", "Solo"), ("TechnicalAbilitySkill", "Engineer") })
                yield return Make(money, $"{named} goes up", $"act(\"PlayerDevelopmentData.AddLevels\", {Q(skill)}, 4)", "Five levels of the skill: the game always adds one more than the number. It goes into your save." + change);
            if (e.Script("CraftingSystem.CraftItem") != null && e.Script("CraftingSystem.UpgradeItem") != null)
                yield return Make(money, "Crafting and upgrades cost nothing", "skip(\"CraftingSystem.CraftItem\", \"RemoveItemByTDBID\"); skip(\"CraftingSystem.UpgradeItem\", \"RemoveItemByTDBID\"); always(\"CraftingSystem.HasIngredients\", true)", "The lines of the game's script that take the parts away are skipped, and it always thinks you have enough.");
            if (e.Script("Vendor.GetPriceMultiplier") != null)
                yield return Make(money, "Shops ask for nothing", "always(\"Vendor.GetPriceMultiplier\", 0)", "Every price is multiplied by this number: 0.5 is half price. What you sell isn't changed.");
            string Arm(double by, params string[] l) => string.Join("; ", l.Select(x => $"stat({Q(x)}, {by.ToString(CultureInfo.InvariantCulture)}, \"times\", \"weapon\")"));
            yield return Make(more, "Shots go where you aim", Arm(0, "SpreadDefaultX", "SpreadDefaultY", "SpreadMaxX", "SpreadMaxY", "SpreadAdsDefaultX", "SpreadAdsDefaultY", "SpreadAdsMaxX", "SpreadAdsMaxY", "SwaySideMaximumAngleDistance", "SwayCenterMaximumAngleOffset"), "No spread and no swaying, for the weapon you hold.");
            yield return Make(more, "Reload in no time", Arm(0.1, "ReloadTime", "EmptyReloadTime", "ReloadEndTime", "EmptyReloadEndTime"), "A tenth of the time, for the weapon you hold.");
            yield return Make(more, "Shoot twice as fast", Arm(0.5, "CycleTime"), "Half the time from one shot to the next, for the weapon you hold.");
            yield return Make(more, "Critical hits every time", "stat(\"CritChance\", 100)", "The chance goes up by 100.");
            yield return Make(more, "Harder critical hits", "stat(\"CritDamage\", 200)", "200 more." + change);
            yield return Make(more, "Hits do more damage", "stat(\"AllDamageDonePercentBonus\", 2)", "Three times as much from everything you use." + change);
            yield return Make(more, "Weapons don't kick", "stat(\"RecoilKickMin\", 0, \"times\", \"weapon\"); stat(\"RecoilKickMax\", 0, \"times\", \"weapon\")", "The one you hold stays where you aim.");
            yield return Make(more, "More cyberware fits", "stat(\"Humanity\", 200)", "200 more capacity." + change);
            yield return Make(move, "Fly through walls", "fly(20)", "W A S D where you look, Space up, C down, Shift faster. Land where you can stand.");
            yield return Make(move, "Remember where you stand", "spot()", "For \"Go back there\".");
            yield return Make(move, "Go back there", "back()", "Puts you where you were when you remembered the place.");
            yield return Make(move, "Faster on foot", "stat(\"MaxSpeed\", 1.5, \"times\")", "Half as fast again." + change);
            yield return Make(move, "Carry more", "stat(\"CarryCapacity\", 5000)", "5,000 more." + change);
            yield return Make(move, "Jump again in the air", "stat(\"HasDoubleJump\", 1)", "As with the double jump legs.");
            yield return Make(foes, "Nobody sees you", "during(\"PlayerPuppet.SetInvisible\", true)", "Enemies and cameras look past you.");
            yield return Make(foes, "No police", "act(\"PreventionSystem.TogglePreventionSystem\", false)", "Nobody comes, whatever you do. Run it with true to go back.");
            yield return Make(foes, "The world runs slowly, you don't", "during(\"TimeSystem.SetIgnoreTimeDilationOnLocalPlayerZero\", true); during(\"TimeSystem.SetTimeDilation\", \"TimeSystem.UnsetTimeDilation\", \"PCEngine\", 0.25, 999999)", "A quarter of the usual speed." + change);
            yield return Make(open, "All vehicles are yours", "act(\"VehicleSystem.EnableAllPlayerVehicles\")", "Every car and motorcycle that can be bought or found. It goes into your save.");
            yield return Make(open, "Make it noon", "act(\"TimeSystem.SetGameTimeByHMS\", 12, 0, 0)", "Hours, minutes, seconds: any time of day.");
            yield return Make(open, "Any item by its name", Items(("Items.Preset_Ajax_Default", 1)), "An assault rifle. The name you read in the game works too, such as \"M251s Ajax\". If several things are called that, Classes lists them all.");
            yield return Make(open, "A new weapon in your hand", "act(\"RPGManager.ForceEquipItemOnPlayer\", \"you\", \"Items.Preset_Ajax_Default\", true)", "Given to you and drawn at once. Put any weapon there, by its entry or by the name you read in the game.");
        }
    }

    public sealed partial class AiTools
    {
        /// <summary>The player of a REDengine game, moved by the system the game itself uses for lifts and loading.</summary>
        internal sealed class RedBody : IBody
        {
            readonly RedView e; readonly long at, move, eyes; readonly GameMethod stand, yaw, put, ahead, right, up; readonly string name;
            public RedBody(RedView e)
            {
                this.e = e;
                at = e.You();
                if (at == 0)
                    throw new InvalidOperationException("You aren't in the game yet. Load a save, then try again.");
                name = e.NameAt(at);
                GameMethod Of(string n) => e.MethodNamed(n) ?? throw new NotSupportedException($"This version of the game has no {n}.");
                long One(string c) => e.Roots().FirstOrDefault(r => r.name == c).at is var o and not 0 ? o : throw new InvalidOperationException("The game hasn't started yet.");
                stand = Of("Entity.GetWorldPosition");
                yaw = Of("Entity.GetWorldYaw");
                put = Of("TeleportationFacility.Teleport");
                ahead = Of("CameraSystem.GetActiveCameraForward");
                right = Of("CameraSystem.GetActiveCameraRight");
                up = Of("CameraSystem.GetActiveCameraUp");
                move = One("TeleportationFacility");
                eyes = One("CameraSystem");
                turn = Turn();
            }
            string turn; string Turn() => e.Together((yaw, at, Array.Empty<string>()))[0].said; float[] Three(long a)
            {
                var b = e.Read3(a);
                return b;
            }
            public string Name => name; public bool Alive => e.You() == at; public float Metre => 1; public float[] Stand() => Three(e.Together((stand, at, Array.Empty<string>()))[0].at);
            string[] There(float[] w) => new[] { at.ToString("X"), $"({Flight.Say(w)}, 1)", $"(0, 0, {turn})" };
            public void Put(float[] w)
            {
                turn = Turn();
                e.Together((put, move, There(w)));
            }
            public float[][] Look() => e.Together((ahead, eyes, Array.Empty<string>()), (right, eyes, Array.Empty<string>()), (up, eyes, Array.Empty<string>())).Select(x => Three(x.at)).ToArray();
            public float[][] Move(float[] w)
            {
                var l = e.Together((put, move, There(w)), (yaw, at, Array.Empty<string>()), (ahead, eyes, Array.Empty<string>()), (right, eyes, Array.Empty<string>()), (up, eyes, Array.Empty<string>()));
                turn = l[1].said;
                return l.Skip(2).Select(x => Three(x.at)).ToArray();
            }
            public void Ghost(bool on)
            {
            } // put somewhere anew each frame, nothing holds the body or pulls it down
        }
        /// <summary>during: calls a function, and its opposite when the cheat is switched off. stat: more or less of one of the numbers of the player, or of the weapon in hand. After a save was loaded both are done again.</summary>
        void RedWords(Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            RedView Red(string what) => E as RedView ?? throw new NotSupportedException($"{what} works in games on REDengine.");
            void Whoever(RedView e, Action on, Action off, Func<long> who = null)
            {
                who ??= e.You;
                long me = who();
                if (me == 0)
                    throw new InvalidOperationException("You aren't in the game yet, or hold no weapon. Try again while you play.");
                on();
                var next = DateTime.UtcNow.AddSeconds(2);
                var p = G;
                j.Each(() => { if (DateTime.UtcNow < next) return; next = DateTime.UtcNow.AddSeconds(2); try { long now = who(); if (now == me) return; me = 0; if (now == 0) return; on(); me = now; } catch (Exception x) when (Known(x)) { Log.Write("again: " + x.Message); } });
                j.Restore(() => { if (me != 0 && p.Alive && who() == me) off(); });
            }
            fn("during", a =>
            {
                var e = Red("during");
                if (a.Count < 1 || a[0].Type != Moon.DataType.String)
                    throw new ArgumentException("The function is missing, like \"DebugCheatsSystem.EnableCheat\".");
                bool two = a.Count > 1 && a[1].Type == Moon.DataType.String && a[1].String.Contains('.') && e.MethodNamed(a[1].String) != null;
                var given = Enumerable.Range(two ? 2 : 1, a.Count - (two ? 2 : 1)).Select(i => Plain(a[i])).ToList();
                string name = a[0].String, back = two ? a[1].String : name;
                int last = given.FindLastIndex(x => x is "true" or "false");
                if (!two && last < 0)
                    throw new ArgumentException("What puts it back is missing: name a second function, or give true or false.");
                void Sure(string n, List<string> w)
                {
                    var m = e.MethodNamed(n);
                    if (m?.Returns != "System.Boolean" || m.Static)
                    {
                        Do(j, n, w);
                        return;
                    }
                    var l = j.Of(n[..n.LastIndexOf('.')]);
                    if (l.Count == 0)
                        throw new InvalidOperationException("The game hasn't started yet.");
                    if (l.Select(o => e.Invoke(m, o, w)).ToList().All(x => x == "false"))
                        throw new InvalidOperationException($"The game's own {n} said no.");
                }
                var undo = two ? given.Take(e.Must(e.MethodNamed(back))).ToList() : given.Select((x, i) => i != last ? x : x == "true" ? "false" : "true").ToList();
                Whoever(e, () => Sure(name, given), () => Do(j, back, undo));
                return Moon.DynValue.Nil;
            });
            fn("stat", a =>
            {
                var e = Red("stat");
                if (a.Count < 2 || a[0].Type != Moon.DataType.String || a[1].Type != Moon.DataType.Number)
                    throw new ArgumentException("It goes like this: stat(\"Health\", 500), or stat(\"MaxSpeed\", 1.5, \"times\"). With \"weapon\" at the end it is about the one you hold.");
                bool times = a.Count > 2 && a[2].CastToString() == "times", arm = a.Count > 2 && a[a.Count - 1].CastToString() == "weapon";
                string kind = a[0].String, by = Plain(a[1]), held = null;
                GameMethod Of(string n) => e.MethodNamed(n) ?? throw new NotSupportedException($"This version of the game has no {n}.");
                var make = Of("RPGManager.CreateStatModifier");
                var add = Of("StatsSystem.AddModifier");
                var drop = Of("StatsSystem.RemoveModifier");
                long stats = e.Roots().First(r => r.name == "StatsSystem").at;
                long Arm()
                {
                    var f = Of("ScriptedPuppet.GetActiveWeapon");
                    return long.TryParse(e.Invoke(f, 0, new[] { "you" }), NumberStyles.HexNumber, null, out var w) ? w : 0;
                }
                string Whose()
                {
                    if (!arm)
                        return "you";
                    var data = e.Invoke(Of("WeaponObject.GetItemData"), Arm(), Array.Empty<string>());
                    return e.Together((Of("gameItemData.GetStatsObjectID"), long.Parse(data, NumberStyles.HexNumber), Array.Empty<string>()))[0].at.ToString("X");
                }
                Whoever(e, () => { var m = e.Together((make, 0, new[] { kind, times ? "Multiplier" : "Additive", by }))[0]; if (e.Invoke(add, stats, new[] { Whose(), m.said }) != "true") throw new InvalidOperationException($"The game took no more or less {kind}."); held = m.said; e.Own_(m.at); }, () => e.Invoke(drop, stats, new[] { Whose(), held }), arm ? Arm : null);
                return Moon.DynValue.Nil;
            });
        }
    }
}
