using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>The names a game's engine gives to code: all of them at once where the engine keeps a list, one function at a time where code is made while the game runs.</summary>
    public partial class Session
    {
        Dictionary<long, string> calls = new(); Dictionary<string, long> byCall = new(StringComparer.OrdinalIgnoreCase); bool callsRead;
        /// <summary>Functions the engine knows by name.</summary>
        public IReadOnlyDictionary<long, string> Calls => calls; public IReadOnlyDictionary<string, long> ByCall => byCall;
        readonly ConcurrentDictionary<long, (long start, long end, string name)?> made = new(); readonly ConcurrentQueue<long> asked = new(); /* asked for, not answered yet: no name for now isn't the same as no name */ readonly ConcurrentDictionary<long, bool> open = new(); int asking;

        void ReadCalls()
        {
            calls = new();
            byCall = new(StringComparer.OrdinalIgnoreCase);
            callsRead = false;
            made.Clear();
            open.Clear();
            var p = Game;
            if (Shapes?.Engine is not { } e)
                return;
            p.Bounds = at => FunctionMade(at, true) is { } f ? (f.start, f.end) : (0, 0);
            Task.Run(() => { var l = e.CodeNames(); var back = new Dictionary<string, long>(l.Count, StringComparer.OrdinalIgnoreCase); foreach (var (at, n) in l) back.TryAdd(n, at); return (l, back); }).ContinueWith(t => ui.BeginInvoke(() =>
            {
                if (Game != p)
                    return;
                if (t.IsFaulted)
                    Log.Write("functions by name: " + t.Exception.InnerException);
                else
                    (calls, byCall) = t.Result;
                callsRead = true;
                NamesChanged?.Invoke();
            }));
        }

        /// <summary>The function around an address in code that was made while the game runs. Asks in the background unless told to wait; null while nothing is known.</summary>
        public (long start, long end, string name)? FunctionMade(long at, bool wait = false)
        {
            if (Shapes?.Engine is not { Makes: true } e || Game is not { } p)
                return null;
            if (made.TryGetValue(at, out var have) && !(wait && open.ContainsKey(at)))
                return have;
            if (at < 0x10000 || p.Modules().Any(m => at >= m.Base && at < m.Base + m.Size))
                return null;
            if (wait)
            {
                have = made[at] = Ask(e, at);
                open.TryRemove(at, out _);
                return have;
            }
            open[at] = true;
            made.TryAdd(at, null);
            asked.Enqueue(at);
            if (System.Threading.Interlocked.Exchange(ref asking, 1) == 0)
                Task.Run(async () => { await Task.Delay(30); System.Threading.Interlocked.Exchange(ref asking, 0); bool any = false; while (asked.TryDequeue(out var a)) if (Game == p) { if ((made[a] = Ask(e, a)) != null) any = true; open.TryRemove(a, out _); } if (any) _ = ui.BeginInvoke(() => { if (Game == p) NamesChanged?.Invoke(); }); });
            return null;
        }
        /// <summary>Whether a function made while the game runs is known to begin here.</summary>
        public bool MadeAt(long at) => calls.ContainsKey(at) || made.TryGetValue(at, out var f) && f?.start == at;
        static (long, long, string)? Ask(IEngine e, long at)
        {
            try
            {
                return e.CodeAt(at);
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or MissingMethodException or System.ComponentModel.Win32Exception) { return null; }
        }

        /// <summary>The address of a function by its name in the engine: "PlayerHealth.TakeDamage". Mono makes the code now if it has to.</summary>
        long? CallNamed(string n)
        {
            bool moves = Shapes?.Engine is { Moves: true };
            if (byCall.TryGetValue(n, out var at) && !moves)
                return at;
            if (!callsRead && !moves || Shapes?.Engine is not { } e || n.IndexOfAny(new[] { '.', ':' }) <= 0)
                return null;
            try
            {
                return e.MethodNamed(n) is { } m && e.Compile(m) is var c and not 0 ? c : at != 0 ? at : null;
            }
            catch (Exception x) when (x is BadAddress or TimeoutException or MissingMethodException or System.ComponentModel.Win32Exception) { return null; }
        }

        /// <summary>A name for a function that is still right after the game is started again or updated.</summary>
        public string LastingName(long start) => /* a place in a table moves when the class gets another function */ Shapes?.Engine is CppView ? null : calls.TryGetValue(start, out var n) ? n.StartsWith("Shared") || n.Contains('~') ? null : n : FunctionMade(start) is { } f && f.start == start && CallNamed(f.name) == start ? f.name : null;
    }
}
