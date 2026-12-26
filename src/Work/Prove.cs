using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>What came out when a cheat was switched on, watched and switched off again.</summary>
    public sealed record Checked(string Name, string Line, Proof.Is State, string Text, string Problem, int Returned, int Kept, int Code, int Stuck)
    {
        public bool Works => Problem == null && Stuck == 0 && State is (Proof.Is.Works or Proof.Is.Used);
        public string Word => Problem != null ? "Can't start" : Stuck > 0 ? "Doesn't go back" : Proof.Word(State);
        /// <summary>What was left behind, for a person.</summary>
        public string After
        {
            get
            {
                if (Problem != null)
                    return "";
                if (Stuck > 0)
                    return $"Switched off, {Stuck} of its changes stayed in the game. Restart the game to be safe.";
                var o = new List<string>();
                if (Code > 0)
                    o.Add("the game's code is as it was");
                if (Returned > 0)
                    o.Add(Returned == 1 ? "the number went back" : $"{Returned} numbers went back");
                if (Kept > 0)
                    o.Add(Kept == 1 ? "the number keeps what it has now" : $"{Kept} numbers keep what they have now");
                return o.Count == 0 ? "" : "Switched off, " + string.Join(", and ", o) + ".";
            }
        }
        public string Whole => Problem ?? $"{Text} {After}".Trim();
    }

    public partial class Session
    {
        /// <summary>The last check of each cheat since the game was opened, by its line.</summary>
        public readonly System.Collections.Concurrent.ConcurrentDictionary<string, Checked> Checks = new();
    }

    public sealed partial class AiTools
    {
        readonly object proving = new(); /* one after the other: the debugger stays until the last */ bool several;
        /// <summary>Switches a cheat on, watches whether the game comes by, switches it off and looks whether everything is as it was. On again afterwards if it was on. Never on the window's thread.</summary>
        public Checked Prove(SavedScript it, double seconds, CancellationToken stop = default)
        {
            lock (proving)
            {
                var p = G;
                var line = it.Text.Trim();
                bool was = On(() => it.On);
                void Off()
                {
                    On(() => it.On = false);
                    if (!it.Ended.Wait(5000))
                        throw new TimeoutException(it.Name + " doesn't stop.");
                }
                if (was)
                    Off();
                var before = p.Journal.Open;
                On(() => it.On = true);
                for (int n = 0; n < 1500 && On(() => it.On) && !it.Ready; n++)
                    Thread.Sleep(10);
                if (it.Problem is { } bad)
                    return S.Checks[line] = new(it.Name, line, Proof.Is.Unseen, "", bad, 0, 0, 0, 0);
                var proof = it.Proof;
                var code = p.Journal.Open.Where(x => !before.ContainsKey(x.Key)).ToList();
                var points = new List<Debugger.Point>();
                bool had = S.Debugger?.Attached == true;
                try
                {
                    // bytes changed without a counter of their own: the processor can tell whether they run
                    if (code.Count > 0 && !proof.Counts)
                        try
                        {
                            var d = On(S.Debug);
                            foreach (var x in code.Take(4))
                                points.Add(d.Add(x.Key, 1, Watch.Run));
                            proof.Code("The changed code ran {0}.", () => points.Sum(x => x.Touches.Values.Sum(t => t.Count)));
                        }
                        catch (Exception e) when (Known(e)) { Log.Write("prove: " + e.Message); }
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    double until = seconds;
                    bool met = false;
                    while (clock.Elapsed.TotalSeconds < until && !stop.IsCancellationRequested && On(() => it.On))
                    {
                        var now = proof.Now().state;
                        if (now is Proof.Is.Copy or Proof.Is.Used || now == Proof.Is.Works && proof.Ran)
                            break;
                        if (now == Proof.Is.Stays && proof.Reads == null && clock.Elapsed.TotalSeconds > Math.Min(1, seconds / 3))
                            try
                            {
                                // nobody changes it: does anybody read it? What PCEngine reads from outside doesn't count here
                                var d = On(S.Debug);
                                var seen = proof.Some(4, p.PtrSize).Where(x => x.size is 1 or 2 or 4 or 8).Select(x => d.Add(x.at, x.size, Watch.Access)).ToList();
                                points.AddRange(seen);
                                proof.Reads = () => seen.Sum(x => x.Touches.Values.Sum(t => t.Count));
                            }
                            catch (Exception e) when (Known(e)) { proof.Reads = () => 0; Log.Write("prove: " + e.Message); }
                        if (now == Proof.Is.Works && !met) /* a number that changed once may be one the game writes all the time: that shows a moment later */
                        {
                            met = true;
                            until = clock.Elapsed.TotalSeconds + 2;
                        }
                        Thread.Sleep(50);
                    }
                    var (state, text) = proof.Now();
                    foreach (var x in points)
                        S.Debugger?.Remove(x);
                    points.Clear();
                    if (On(() => it.On))
                        Off();
                    var (back, kept, stuck) = proof.Left(p);
                    stuck += code.Count(x => !p.TryRead(x.Key, x.Value.Length, out var now) || !now.SequenceEqual(x.Value));
                    return S.Checks[line] = new(it.Name, line, state, text, null, back, kept, code.Count, stuck);
                }
                finally
                {
                    foreach (var x in points)
                        S.Debugger?.Remove(x);
                    if (!had && !several && S.Debugger?.Attached == true)
                        On(S.StopDebug);
                    if (was && p.Alive)
                        On(() => it.On = true);
                }
            }
        }
        /// <summary>A line that isn't among the saved scripts, tried without keeping it.</summary>
        public Checked Prove(string name, string line, double seconds, CancellationToken stop = default) => Prove(On(() => S.CheatOf(line.Trim()) ?? new SavedScript(S, name, line) { Lua = true }), seconds, stop);

        string ProveOf(Args a)
        {
            double seconds = Math.Clamp(a.Int("seconds", 5), 1, 60);
            var o = new List<Checked>();
            bool had = On(() => S.Debugger?.Attached == true);
            several = true;
            try
            {
                if (a.Str("line") is { } line)
                {
                    if (LuaCheck(line) is { } bad)
                        throw new ArgumentException(bad);
                    o.Add(Prove(a.Str("name", "This line"), line, seconds));
                }
                else if (a.Str("find") is { } w)
                {
                    // what acts once can't be taken back, so it is only done when asked for by its line
                    var l = Ideas().Where(i => !PCEngine.Cheats.Once(i.Line) && (Has(i.Title, w) || Has(i.Where, w) || Has(i.Group, w))).OrderByDescending(i => i.Best).ThenByDescending(i => i.Living > 0).Take(Math.Clamp(a.Int("max", 8), 1, 40)).ToList();
                    if (l.Count == 0)
                        throw new ArgumentException($"No ready cheat has {w} in its name.");
                    foreach (var i in l)
                        o.Add(Prove(i.Title, i.Line, seconds));
                }
                else
                {
                    var name = a.Str("name");
                    var l = On(() => S.Scripts.Where(x => x.Lua && (name == null ? x.Group == "Cheats" && !PCEngine.Cheats.Once(x.Text.Trim()) : x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList());
                    if (l.Count == 0)
                        throw new ArgumentException(name == null ? "There are no saved cheats. Give a line, or find=health to check ready ones." : $"There is no cheat {name}.");
                    foreach (var x in l)
                        o.Add(Prove(x, seconds));
                }
            }
            finally
            {
                several = false;
                if (!had && S.Debugger?.Attached == true)
                    On(S.StopDebug);
            }
            var sum = o.Count == 1 ? "" : $"{o.Count(c => c.Works)} of {o.Count} work.\n";
            return sum + string.Join("\n", o.Select(c => $"{c.Word}: {c.Name}   {c.Line}\n  {c.Whole}"));
        }
    }
}
