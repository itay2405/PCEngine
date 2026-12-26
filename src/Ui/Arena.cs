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
    }
}
