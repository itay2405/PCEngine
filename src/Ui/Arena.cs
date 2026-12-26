using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEngine
{
    public partial class LearnPage
    {
        /// <summary>Where things really are in AssaultCube 1.3, so that lessons there can be ticked off. Only matches against bots count.</summary>
        sealed class Arena
        {
            const int Player = 0x18AC00, List = 0x18AC04, Count = 0x18AC0C, Matrix = 0x17DFD0;
            public long Me, Camera; public List<long> Bots = new();
            public long Health => Me + 0xEC; public long Armour => Me + 0xF0; public long Feet => Me + 0x28; public long Seen => Me + 4;
            /// <summary>How long each of the nine weapons still has to wait.</summary>
            public long Waits => Me + 0x14C;
            public static bool Runs(Proc p) => p?.Name.Equals("ac_client", StringComparison.OrdinalIgnoreCase) == true && p.File_ == null;
            /// <summary>Null in a menu, in another version, and as soon as another person is in the match.</summary>
            public static Arena Read(Session s)
            {
                var p = s.Game;
                if (!Runs(p) || p.Is64 || s.Shapes?.Engine is not CppView cpp || p.Main is not { } m || m.Size < List)
                    return null;
                var a = new Arena { Me = p.ReadPtr(m.Base + Player), Camera = m.Base + Matrix };
                IEngine e = cpp;
                int n = p.I32(m.Base + Count);
                if (a.Me == 0 || e.NameAt(a.Me) != "playerent" || n is < 0 or > 64)
                    return null;
                long l = p.ReadPtr(m.Base + List);
                for (int i = 0; i < n; i++)
                    if (p.ReadPtr(l + i * 4) is var x and not 0 && x != a.Me)
                    {
                        if (e.NameAt(x) != "botent")
                            return null;
                        a.Bots.Add(x);
                    }
                return a;
            }
        }
        /// <summary>The game was closed since the health was kept, and the kept health is right again.</summary>
        int keptIn;
        bool Again(Arena t)
        {
            int now = S.Game.Process.Id;
            if (!S.Kept.Any(k => k.Stable && k.At == t.Health))
                return false;
            if (keptIn == 0)
                keptIn = now;
            return keptIn != now;
        }
        static bool Has(long at) => S.Kept.Any(k => k.At == at);
        IEnumerable<Mission> Shooter() => new[]
        {
            new Mission { Name = "Play against bots", Why = "AssaultCube is a real shooter, free and open source. A match against bots runs on your computer alone, so nobody is cheated. Never use this chapter in its online matches: other people play there, and you would be banned.", Steps = new[] { "Get the game from [its own page|web:https://assault.cubers.net] and start it.", "In its menu, switch off *Settings*, *Video*, *Fullscreen*, so that both windows fit on the screen.", "Then *Singleplayer*, *Bot Deathmatch*, how good and how many they are, and a map.", "Choose it here under [Choose a game|games]. Escape in the game gives you the mouse back." }, In = t => t.Bots.Count > 0 },
            new Mission { Name = "Your health in a real game", Why = "It works as in the practice game, only with far more memory. Most numbers you see are kept as whole numbers, exactly as they are shown.", Steps = new[] { "In [Search|search], look for the health you see at the bottom left.", "Let a bot hit you and search for the new number. If you died, wait until you are back.", "Keep the one that is left. Is there more than one? Change it, and see which one the game believes." }, In = t => Has(t.Health) },
            new Mission { Name = "Find it after a restart", Why = "Addresses are different every time a game starts. PCEngine looks for a way from a fixed place in the game's file to your value, and goes that way again next time.", Steps = new[] { "Look at your health in [Values|values]. Once a way is found, its place starts with *ac_client.exe*.", "Close AssaultCube, start it again, and start a new match.", "Open it here again. Your health is still in the list, and right." }, In = Again },
            new Mission { Name = "Everything that is you", Why = "Your health doesn't stand alone. The game keeps all about you in one object, and the numbers next to each other belong together. That is why one find leads to twenty.", Steps = new[] { "Double-click your health in [Values|values]. It stands in an object called *playerent*: that is you.", "Armour is right after your health, 4 bytes further on.", "Type 250 over it and look at the game. It never gives more than 100 by itself." }, In = t => S.Game.I32(t.Armour) is > 100 and <= 9999 },
            new Mission { Name = "Only one of them is you", Why = "Games often keep a number twice: the real one, and a copy for drawing. Change the copy and the game puts it straight back.", Steps = new[] { "Open yourself in [Object|inspect]. The three decimals at 4 are where you are, but they are the copy: type over one and nothing happens.", "Walk around and look further down for three that go along with them. The third differs, because it is the height of your feet, not your eyes.", "Keep the first of them. Add 10 to it, and you stand somewhere else. If you end up in a wall, take it back." }, In = t => Has(t.Feet) },
            new Mission { Name = "Fire as fast as you like", Why = "After a shot your gun waits. That wait is a number that counts down to 0, one for every gun, and gone in a blink. So stop the game while it runs: *Ctrl+Alt+P* pauses any game, and searching goes on.", Steps = new[] { "Don't shoot. In [Search|search], start a new one for a whole number that is exactly 0.", "Hold the fire button and press *Ctrl+Alt+P*: the game stands still. Search for *Is bigger than* 0. Press the keys again and let go of the button.", "Now it is 0 again. Repeat both until one that is yours stands at the top.", "Keep it, make it 0 and press the lock. Then hold the fire button." }, In = t => S.Kept.Any(k => k.Held && k.At >= t.Waits && k.At < t.Waits + 36 && (k.At - t.Waits) % 4 == 0) },
            new Mission { Name = "Look inside a bot", Why = "Bots are built from the same plan as you. What you learned about your own object is true for every one of theirs, at the same distance.", Steps = new[] { "Type *botent* in [Classes|classes], pick it, and press *Find live objects*: those are the bots in this match.", "Double-click one to open it. Your health was at EC, so theirs is too.", "Keep it, and give it a name." }, In = t => t.Bots.Any(b => Has(b + 0xEC)) },
            new Mission { Name = "You can't die, they can", Why = "The same code takes health from you and from them. Turned off, nobody dies any more. A cheat that looks at whose health it is, does what you want.", Steps = new[] { "In [Make a cheat|make], type your health, get hit, and type the new number.", "Choose *Never goes down* and *Everyone else loses 10\u00D7 as much*, then *Watch it change* and get hit once more.", "*Switch the cheat on*. Shoot a bot, and let them shoot you." }, In = t => Has(t.Health) && S.Scripts.Any(x => x.Lua && x.On && x.Text.Contains("others_lose")) },
            new Mission { Name = "The eye of the game", Why = "To draw a bot on your screen, the game multiplies its place in the world by 16 numbers: the camera. Whoever has them can do the same sum.", Steps = new[] { "Open [Camera|camera], look somewhere slanted in the match, and press *Find the camera*.", "Turn around in the game, then press *I turned*. Again, until few are left.", "Type the address of a bot's place, its object + 4, at the bottom of the panel: it says where on your screen that bot is, even behind a wall." }, In = t => S.ShotRounds > 0 && S.Shots is { Count: > 0 and <= 12 } l && l.Any(c => c.At == t.Camera) },
        };
    }
}
