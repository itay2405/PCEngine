using System;
using System.Linq;

namespace PCEngine
{
    /// <summary>Scripts to begin with: small, working, and about the values already kept for this game.</summary>
    public static class Starters
    {
        public sealed record Starter(string Name, string Says, bool Lua, Func<string, string> Text);
        /// <summary>The kept value a script is about, as written between quotes: one that sounds like what it wants, otherwise the first number.</summary>
        public static string About(Session s, params string[] wanted)
        {
            var l = s.Kept.Where(k => k.Kind is Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double or Kind.Byte).ToList();
            return (l.FirstOrDefault(k => wanted.Any(w => k.Name.Contains(w, StringComparison.OrdinalIgnoreCase))) ?? l.FirstOrDefault())?.Name.Replace("\\", "\\\\").Replace("\"", "\\\"") ?? "Health";
        }
        public static readonly Starter[] All =
        {
            new("Refill it when it gets low", "Watches one of your kept values and fills it up again.", true, v => $"""
                -- "{v}" is a value kept in Values. Change the name or the numbers to fit.
                local low, full = 30, 100

                every(50, function()
                  if read("{v}") < low then
                    write("{v}", full)
                    print("Filled up at " .. os.date("%H:%M:%S"))
                  end
                end)
                """),
            new("A key that gives you more", "Press F6 in the game to add 100 to a kept value.", true, v => $"""
                -- "{v}" is a value kept in Values. Keys are written like "F6" or "Ctrl+Alt+P".
                local was = false

                every(20, function()
                  local down = key("F6")
                  if down and not was then
                    write("{v}", read("{v}") + 100)
                    print("Now", read("{v}"))
                  end
                  was = down
                end)
                """),
            new("Slow motion while you hold a key", "Half speed as long as V is down.", true, v => """
                local slow = false

                every(20, function()
                  if key("V") ~= slow then
                    slow = not slow
                    pc.time{["do"]="speed", speed=slow and 0.5 or 1}
                  end
                end)

                function off() pc.time{["do"]="speed", speed=1} end
                """),
            new("Write down every change", "Lists when a kept value changed, and by how much.", true, v => $"""
                -- Good for learning what a value does: play, then read the list below.
                local before = read("{v}")

                every(20, function()
                  local now = read("{v}")
                  if now ~= before then
                    print(os.date("%H:%M:%S"), before .. " -> " .. now, string.format("%+g", now - before))
                    before = now
                  end
                end)
                """),
        };
    }
}
