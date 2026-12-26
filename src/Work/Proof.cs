using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// What a cheat has been seen doing since it was switched on. Offering a cheat is a guess from names; this is the evidence: how often the game changed
    /// the number and it was put right, how often the changed code ran, and whether the number is only a copy that the game writes anew all the time.
    /// </summary>
    public sealed class Proof
    {
        public enum Is
        {
            /// <summary>Nothing can be watched: a script that says something else, or a change that only shows in the game.</summary>
            Unseen,
            /// <summary>No object it could work on exists right now.</summary>
            Nobody,
            /// <summary>It is in place, but the game hasn't come by yet.</summary>
            Waiting,
            /// <summary>The number was set and hasn't moved since.</summary>
            Stays,
            /// <summary>The number was set, and the game reads it: it counts with what the cheat put there.</summary>
            Used,
            /// <summary>The game wanted it otherwise, and the cheat decided.</summary>
            Works,
            /// <summary>The game puts its own number back all the time.</summary>
            Copy
        }

        /// <summary>One number of the game that the cheat writes.</summary>
        sealed class Spot
        {
            /* what it was before the cheat, and what it was put back to */
            public double Was; public double? Back_; public Field F; public double Put; public long At = long.MinValue; public int Row, Back, Quiet; public double Seen; public bool Moved, Judged, Copy;
        }
        /* so many changes in a row are one a tick: then the cheat holds still for a moment, to see whether the game's number goes on or only stands there */
        const int Suspicious = 20, Quiet = 3;
        readonly Dictionary<long, Spot> spots = new(); /* when each number was first looked at */ readonly Dictionary<long, long> met = new(); readonly List<(string text, Func<int> runs)> code = new(); long turn; bool fields, looked, here; int done; /* how often the game was seen reading a number the cheat set */ internal Func<int> Reads;

        /// <summary>A round of the cheat begins, 20 times a second.</summary>
        internal void Turn()
        {
            lock (spots)
            {
                turn++;
                here = looked;
                looked = false;
            }
        }
        /// <summary>It works on fields of objects, so there may be none.</summary>
        internal void Fields() => fields = true;
        internal void Look(long at)
        {
            looked = true;
            lock (spots)
                if (met.Count < 20000)
                    met.TryAdd(at, turn);
        }
        /// <summary>It called a function on so many objects.</summary>
        internal void Did(int n) => done += n;
        /// <summary>Code of the game was changed, and it counts how often it runs. {0} in the text is that number.</summary>
        internal void Code(string text, Func<int> runs)
        {
            lock (spots)
                code.Add((text, runs));
        }

        /// <summary>Whether the cheat may write this number now. Asked before each write, with what the game has there.</summary>
        /// <param name="answer">the write follows a change the game made, as with "five times as much"</param>
        internal bool May(long at, Field f, double now, double put, bool answer)
        {
            lock (spots)
            {
                if (!spots.TryGetValue(at, out var s))
                {
                    if (spots.Count > 5000)
                        spots.Clear(); /* objects come and go */
                    spots[at] = s = new()
                    {
                        Was = now,
                        F = f
                    };
                    if (answer || met.TryGetValue(at, out var since) && since < turn) /* it was right before, so the game changed it */
                        s.Back++;
                }
                else if (now != s.Put || answer)
                {
                    if (s.Quiet > 0)
                    {
                        s.Moved |= now != s.Seen;
                        if (--s.Quiet > 0)
                            return false;
                        s.Judged = true;
                        s.Copy = !s.Moved;
                    }
                    else
                    {
                        s.Row = turn == s.At + 1 ? s.Row + 1 : 1;
                        s.Back++;
                        if (s.Row >= Suspicious && !s.Judged && !answer)
                        {
                            s.Quiet = Quiet;
                            s.Seen = now;
                            s.Moved = false;
                            return false;
                        }
                    }
                }
                s.At = turn;
                s.Put = put;
                return true;
            }
        }

        internal void Returned(long at, double to)
        {
            lock (spots)
                if (spots.TryGetValue(at, out var s))
                    s.Back_ = to;
        }
        /// <summary>Some of the numbers it set, to watch whether the game reads them.</summary>
        internal List<(long at, int size)> Some(int most, int ptr)
        {
            lock (spots)
                return spots.Where(x => x.Value.F != null).Take(most).Select(x => (x.Key, Values.Size(x.Value.F.Kind, ptr))).ToList();
        }
        /// <summary>The cheat set this number and the game never touched it since: then switching off has to put it back, because nobody else will.</summary>
        internal bool Untouched(long at)
        {
            lock (spots)
                return spots.TryGetValue(at, out var s) && s.Back == 0;
        }
        /// <summary>It counts by itself how often the game comes by.</summary>
        internal bool Counts
        {
            get
            {
                lock (spots)
                    return code.Count > 0;
            }
        }
        /// <summary>Changed code of the game has run.</summary>
        internal bool Ran
        {
            get
            {
                lock (spots)
                    return code.Any(x => x.runs() > 0);
            }
        }
        /// <summary>After the cheat was switched off: how many numbers went back, how many keep what they have now, and how many should have gone back and didn't.</summary>
        internal (int back, int kept, int stuck) Left(Proc p)
        {
            int back = 0, kept = 0, stuck = 0;
            lock (spots)
                foreach (var (at, s) in spots)
                    if (s.Back_ is not { } to)
                        kept++;
                    else if (to != s.Put && p.TryRead(at, Values.Size(s.F.Kind, p.PtrSize), out var b) && (s.F.Bit >= 0 ? b[0] >> s.F.Bit & 1 : Values.Number(s.F.Kind, b)) == s.Put)
                        stuck++;
                    else
                        back++;
            return (back, kept, stuck);
        }

        static string Times(int n) => n == 1 ? "once" : n.ToString("N0", CultureInfo.InvariantCulture) + " times";
        /// <summary>What can be said right now, in a word and in a sentence.</summary>
        public (Is state, string text) Now()
        {
            lock (spots)
            {
                foreach (var (text, runs) in code)
                    if (runs() is > 0 and var n)
                        return (Is.Works, string.Format(text, Times(n)));
                int back = spots.Values.Where(s => !s.Copy).Sum(s => s.Back), copies = spots.Values.Count(s => s.Copy);
                if (copies > 0 && (back == 0 || copies * 2 > spots.Count))
                    return (Is.Copy, "The game puts its own number back all the time, so this is only a copy of the real one, or it has a limit. Try another way.");
                if (back > 0)
                    return (Is.Works, back == 1 ? "The game changed it once, and the cheat decided." : $"The game changed it {Times(back)}, and each time the cheat decided.");
                if (spots.Count > 0 && Reads?.Invoke() is > 0 and var read)
                    return (Is.Used, $"It is set, and the game has read it {Times(read)} since: it counts with this number now.");
                if (spots.Count > 0)
                    return (Is.Stays, "It is set, and the game leaves it so. Whether it does what you want shows in the game.");
                if (done > 0)
                    return (Is.Stays, $"Called {Times(done)}, without an error. Whether it does what you want shows in the game.");
                if (fields && !here && code.Count == 0)
                    return (Is.Nobody, "Nothing it could work on exists right now. It begins by itself once there is something.");
                if (fields && code.Count == 0)
                    return (Is.Waiting, "The number is there, and already as the cheat wants it. The cheat acts once the game changes it.");
                if (code.Count > 0)
                    return (Is.Waiting, "In place. The game hasn't come by yet: do in the game what it is for, and look again.");
                return (Is.Unseen, "It is on. What it does shows in the game.");
            }
        }
        /// <summary>For a sign beside the cheat.</summary>
        public static string Word(Is s) => s switch
        {
            Is.Works => "Works",
            Is.Used => "In use",
            Is.Copy => "Only a copy",
            Is.Stays => "Set",
            Is.Waiting => "Waiting for the game",
            Is.Nobody => "Nothing there yet",
            _ => "On"
        };
    }
}
