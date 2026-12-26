using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using PCEngine;

namespace ACLab
{
    /// <summary>One cheat: what it does, how it works, and how to find it yourself. Tick runs a few hundred times a second while it's on.</summary>
    public class Cheat
    {
        public string Name
        {
            get; init;
        }
        public string What
        {
            get; init;
        }
        public string How
        {
            get; init;
        }
        public string Find
        {
            get; init;
        }
        public string Key
        {
            get; init;
        }
        public string Group
        {
            get; init;
        }
        public Action<Match, Body> Tick, Off; public volatile bool On; internal bool Was;
    }

    public class Cheats : IDisposable
    {
        public readonly List<Cheat> All; public Match Match
        {
            get; private set;
        }
        public string Status { get; private set; } = "Start AssaultCube and a bot match."; public bool Testing; volatile bool stop; readonly Thread loop; readonly object gate = new();
        public bool SeenOnly = true; public Cheat this[string name] => All.First(c => c.Name == name);
        const int Vk = 0x02; // right mouse button

        // weapon copies: the game's shared table of gun numbers is also what the bots use, so only the player's guns get a changed copy
        readonly Dictionary<long, (long old, long copy)> guns = new(); const int Info = 0xC, Shots = 0x1C, InfoSize = 0x68;
        Vec? saved;

        public Cheats()
        {
            All = new()
            {
                new() { Group = "See", Key = "Num 1", Name = "Wallhack", What = "Boxes, names and health through walls.", How = "The game already knows where every enemy is: it has to, to draw them. The lab reads each bot's position and multiplies it by the game's own view matrix, the 16 numbers that turn a place in the world into a place on your screen. Then it draws on a see-through window over the game.", Find = "Classes: botent, Find live objects, open one. The three decimals at 4, 8 and C change as the bot walks: its position. The matrix sits in static data and changes only when you look around." },
                new() { Group = "See", Key = "Num 2", Name = "Radar", What = "Everyone around you, seen from above.", How = "The same positions, turned by your own yaw so that up is always where you look.", Find = "Open yourself (playerent) in Inspect and turn around: the decimal at 34 runs from 0 to 360. That's yaw." },
                new() { Group = "Aim", Key = "Num 3", Name = "Aimbot", What = "Hold the right mouse button: aims at the closest enemy you could hit.", How = "Aiming is geometry. The direction from your eyes to theirs becomes two angles: yaw = atan2(dy, dx) + 90 and pitch = atan2(dz, distance). The lab writes them over yours. To skip enemies behind walls it walks through the map's own grid of cubes from you to them.", Find = "Search: Position or height. Look up, narrow with Went up; look down, Went down. That's pitch, at 38, right after yaw.", Tick = (m, me) => { if (Testing || Held(Vk)) Aim(m, me); } },
                new() { Group = "Aim", Key = "Num 4", Name = "Triggerbot", What = "Shoots by itself when an enemy is in your sights.", How = "If the line you look along passes through an enemy's body and no wall is in the way, the lab sets the game's own \u201cfire is held\u201d flag.", Find = "Keep firing and look for a byte that is 1 while you shoot and 0 when you don't. It's at 204, just before your name.", Tick = Trigger, Off = (m, me) => m.P.Write(me.At + Body.Attacking, (byte)0) },
                new() { Group = "Aim", Key = "Num 5", Name = "No recoil or spread", What = "Every bullet lands where you aim.", How = "Each gun points to a line in a table with its spread and recoil. Changing the table would help the bots too, because they share it. So the lab makes its own copy, zeroes the numbers there, and points only your guns at the copy.", Find = "From yourself follow 364 to your gun, then C to its numbers. The gun's name is right there as text.", Tick = (m, me) => Guns(m, me), Off = (m, me) => Guns(m, me) },
                new() { Group = "Aim", Key = "Num 6", Name = "Rapid fire", What = "Every gun fires fast, and keeps firing while held.", How = "The delay between shots is another number in the same table (48), and whether a gun is automatic is a byte at its end (66). Both change in your copy only.", Find = "Compare two guns' tables in Inspect. The numbers that differ are what makes them feel different.", Tick = (m, me) => Guns(m, me), Off = (m, me) => Guns(m, me) },
                new() { Group = "Survive", Key = "Num 7", Name = "Endless health", What = "Health and armour stay full.", How = "The simplest cheat there is: write the number back faster than the bots can lower it. This only works because a bot match runs on your PC. On a real server, health is kept by the server, and changing your copy changes nothing but your screen.", Find = "Search for the health you see, get hit, search again. Or turn off the instruction that writes it, and see why that makes the bots immortal too.", Tick = (m, me) => { if (me.Alive) { if (me.HealthNow < 1000) m.P.Write(me.At + Body.Health, 1000); m.P.Write(me.At + Body.Armour, 100); } }, Off = (m, me) => { if (me.HealthNow > 100) m.P.Write(me.At + Body.Health, 100); } },
                new() { Group = "Survive", Key = "Num 8", Name = "Endless ammo", What = "Magazines never run dry.", How = "Ammo is a row of whole numbers, one per gun: bullets in the magazine at 128, spares at 104. The lab keeps the magazines at 20.", Find = "Search for the ammo you see, shoot, search again. The neighbours are your other guns.", Tick = (m, me) => { for (int g = 1; g < 9; g++) m.P.Write(me.At + Body.Mag + g * 4, 20); } },
                new() { Group = "Survive", Key = "Num 9", Name = "One-hit kills", What = "Any hit finishes an enemy.", How = "Keeps every bot's health at 1.", Find = "Bots are built on the same class as you, so what you learned about your own health is true for theirs: it's at EC.", Tick = (m, me) => { foreach (var b in m.Bots()) if (b.Alive && b.HealthNow > 1) { m.P.Write(b.At + Body.Health, 1); m.P.Write(b.At + Body.Armour, 0); } } },
                new() { Group = "Move", Key = "Num 0", Name = "Fast run", What = "Runs more than twice as fast.", How = "The obvious way is a trap. Your top speed is a decimal at 44, normally 16, but the game checks it: above 16.5 it breaks one of its own pointers on purpose and crashes. So the lab leaves it alone and raises what comes after the check: your velocity, at 10. While you hold a movement key it is kept at 2.4 instead of 1.", Find = "Set the value at 44 to 20 and take a step: the game closes. Then look in Code at what reads it. A compare with 0.5 followed by an odd large add is the trap.", Tick = Run },
                new() { Group = "Move", Key = "Num .", Name = "Blink", What = "Remembers this spot. Turn off to jump back to it.", How = "Moving anywhere is three writes, but only in the right place. The position at 4 is a copy for drawing: write there and the game puts you straight back. The one it really moves is at 28, and its height is your feet, not your eyes.", Find = "Search for your position and you end up with two sets. Change one of each: only one moves you. That's how you tell the real value from a copy.", Tick = (m, me) => saved ??= me.O, Off = (m, me) => { if (saved is { } v) { m.Move(me, v); Put(m, me.At + Body.Vel, default); } saved = null; } },
            };
            loop = new Thread(Loop) { IsBackground = true, Name = "cheats" };
            timeBeginPeriod(1);
            loop.Start();
        }
        [DllImport("winmm")] static extern uint timeBeginPeriod(uint ms); [DllImport("user32")] static extern short GetAsyncKeyState(int k); static bool Held(int k) => GetAsyncKeyState(k) < 0;
        static void Put(Match m, long at, Vec v)
        {
            var b = new byte[12];
            BitConverter.GetBytes(v.X).CopyTo(b, 0);
            BitConverter.GetBytes(v.Y).CopyTo(b, 4);
            BitConverter.GetBytes(v.Z).CopyTo(b, 8);
            m.P.Write(at, b);
        } // in one go, so the game never sees half a move

        void Loop()
        {
            while (!stop)
            {
                try
                {
                    if (Match == null)
                    {
                        var g = System.Diagnostics.Process.GetProcessesByName("ac_client").FirstOrDefault();
                        if (g == null)
                        {
                            Status = "Start AssaultCube and a bot match.";
                            Thread.Sleep(500);
                            continue;
                        }
                        var x = new Match(g);
                        lock (gate)
                            Match = x;
                    }
                    var m = Match;
                    if (!m.P.Alive)
                    {
                        Drop();
                        continue;
                    }
                    if (!m.Ready())
                    {
                        Status = m.Blocked;
                        Thread.Sleep(100);
                        continue;
                    }
                    var me = m.Self;
                    if (me == null)
                    {
                        Thread.Sleep(20);
                        continue;
                    }
                    Status = null;
                    foreach (var c in All)
                    {
                        bool on = c.On;
                        if (on)
                            c.Tick?.Invoke(m, me);
                        else if (c.Was)
                            c.Off?.Invoke(m, me);
                        c.Was = on;
                    }
                }
                catch (BadAddress) { Thread.Sleep(20); }   // the match is being torn down or rebuilt
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { Status = e.Message; Drop(); Thread.Sleep(1000); }
                Thread.Sleep(2);
            }
        }
        void Drop()
        {
            lock (gate)
            {
                Match?.Dispose();
                Match = null;
            }
            guns.Clear();
            foreach (var c in All)
                c.Was = false;
            saved = null;
        }

        /// <summary>The enemy closest to where the player already looks, that could be hit from here.</summary>
        void Aim(Match m, Body me)
        {
            Body best = null;
            float turn = 360, yaw = 0, pitch = 0;
            foreach (var b in m.Bots())
            {
                if (!b.Alive)
                    continue;
                var (y, p) = Angles(me.O, Chest(b));
                float t = MathF.Abs(Wrap(y - me.YawNow)) + MathF.Abs(p - me.PitchNow);
                if (t < turn && (!SeenOnly || m.Sees(me.O, Chest(b))))
                {
                    best = b;
                    turn = t;
                    yaw = y;
                    pitch = p;
                }
            }
            if (best == null)
                return;
            m.P.Write(me.At + Body.Yaw, yaw);
            m.P.Write(me.At + Body.Pitch, pitch);
            m.P.Write(me.At + Body.PitchVel, 0f);
        }
        static Vec Chest(Body b) => b.O with { Z = b.O.Z - 0.9f };
        public static (float yaw, float pitch) Angles(Vec from, Vec to)
        {
            var d = to - from;
            float y = MathF.Atan2(d.Y, d.X) * 180 / MathF.PI + 90;
            return (y < 0 ? y + 360 : y, MathF.Atan2(d.Z, MathF.Sqrt(d.X * d.X + d.Y * d.Y)) * 180 / MathF.PI);
        }
        static float Wrap(float a) => a > 180 ? a - 360 : a < -180 ? a + 360 : a;

        static void Run(Match m, Body me)
        {
            var b = m.P.Read(me.At + Body.Move, 2);
            int move = (sbyte)b[0], strafe = (sbyte)b[1];
            if (move == 0 && strafe == 0 || !me.Alive)
                return;
            float a = (me.YawNow - 90) * MathF.PI / 180, r = (me.YawNow - 180) * MathF.PI / 180, x = move * MathF.Cos(a) + strafe * MathF.Cos(r), y = move * MathF.Sin(a) + strafe * MathF.Sin(r), n = MathF.Sqrt(x * x + y * y) / 2.4f; // the same sum the game does with your keys
            var v = new byte[8];
            BitConverter.GetBytes(x / n).CopyTo(v, 0);
            BitConverter.GetBytes(y / n).CopyTo(v, 4);
            m.P.Write(me.At + Body.Vel, v);
        }

        bool pressed;
        void Trigger(Match m, Body me)
        {
            var d = Match.Ahead(me.YawNow, me.PitchNow);
            bool hit = me.Alive && m.Bots().Any(b =>
            {
                if (!b.Alive)
                    return false;
                float flat = d.X * d.X + d.Y * d.Y;
                if (flat < 1e-4f)
                    return false;
                float t = ((b.O.X - me.O.X) * d.X + (b.O.Y - me.O.Y) * d.Y) / flat;
                if (t < 0)
                    return false; // where the line passes closest to the bot, seen from above
                var q = me.O + d * t;
                float dx = q.X - b.O.X, dy = q.Y - b.O.Y;
                return dx * dx + dy * dy < 1 && q.Z > b.O.Z - b.EyeHeight && q.Z < b.O.Z + 0.7f && m.Sees(me.O, q);
            });
            if (hit || pressed)
                m.P.Write(me.At + Body.Attacking, (byte)(hit ? 1 : 0));
            pressed = hit;
        }

        /// <summary>Points each of the player's guns at a changed copy of its numbers, or back at the game's own.</summary>
        void Guns(Match m, Body me)
        {
            bool steady = this["No recoil or spread"].On, fast = this["Rapid fire"].On;
            for (int i = 1; i < 9; i++)
            {
                if (i == 7)
                    continue;
                long w = m.P.ReadPtr(me.At + 0x33C + i * 4), now = m.P.ReadPtr(w + Info); // 7 is grenades
                if (!guns.TryGetValue(w, out var g))
                {
                    if (!steady && !fast)
                        continue;
                    g = (now, m.P.AllocKept(InfoSize));
                    guns[w] = g;
                }
                if (!steady && !fast)
                {
                    if (now == g.copy)
                        m.P.WritePtr(w + Info, g.old);
                    continue;
                }
                var b = m.P.Read(g.old, InfoSize);
                void S(int at, short v) => BitConverter.GetBytes(v).CopyTo(b, at);
                if (steady)
                {
                    S(0x52, 1);
                    S(0x54, 0);
                    S(0x5E, 0);
                    S(0x60, 0);
                    if (m.P.I32(w + Shots) > 0)
                        m.P.Write(w + Shots, 0);
                } // some guns spread more after a few shots in a row, so that count stays at 0
                if (fast)
                {
                    S(0x48, 60);
                    b[0x66] = 1;
                }
                if (!m.P.Read(g.copy, InfoSize).AsSpan().SequenceEqual(b))
                    m.P.Write(g.copy, b);
                if (now != g.copy)
                    m.P.WritePtr(w + Info, g.copy);
            }
        }

        public void Dispose()
        {
            foreach (var c in All)
                c.On = false;
            var t = Environment.TickCount64;
            while (Match != null && Status == null && All.Any(c => c.Was) && Environment.TickCount64 - t < 500)
                Thread.Sleep(5); // let each one undo itself
            stop = true;
            loop.Join(1000);
            lock (gate)
            {
                Match?.Dispose();
                Match = null;
            }
        }
    }
}
