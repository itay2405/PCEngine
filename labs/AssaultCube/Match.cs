using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using PCEngine;

namespace ACLab
{
    /// <summary>A player or bot as it is this moment. Offsets are AssaultCube 1.3's playerent, found with PCEngine's Inspect.</summary>
    public class Body
    {
        public const int Pos = 0x4, Vel = 0x10, Feet = 0x28, Yaw = 0x34, Pitch = 0x38, PitchVel = 0x40, Eye = 0x50, Move = 0x74, State = 0x76, Health = 0xEC, Armour = 0xF0, Ammo = 0x104, Mag = 0x128, Wait = 0x14C, Frags = 0x1DC, Deaths = 0x1E4, Attacking = 0x204, NameAt = 0x205, Spectate = 0x318, Weapon = 0x364, Head = 0x390, Size = 0x3A0;
        public long At; public Vec O; public float YawNow, PitchNow, EyeHeight; public int HealthNow, FragsNow; public bool Alive; public string Name;
        public Body(long at, byte[] b)
        {
            At = at;
            O = new(F(b, Pos), F(b, Pos + 4), F(b, Pos + 8));
            YawNow = F(b, Yaw);
            PitchNow = F(b, Pitch);
            EyeHeight = F(b, Eye);
            HealthNow = BitConverter.ToInt32(b, Health);
            FragsNow = BitConverter.ToInt32(b, Frags);
            Alive = b[State] == 0 && HealthNow > 0;
            int n = Array.IndexOf(b, (byte)0, NameAt);
            Name = Encoding.ASCII.GetString(b, NameAt, Math.Clamp((n < 0 ? Size : n) - NameAt, 0, 20));
        }
        static float F(byte[] b, int i) => BitConverter.ToSingle(b, i);
    }

    public readonly record struct Vec(float X, float Y, float Z)
    {
        public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z); public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z); public static Vec operator *(Vec a, float k) => new(a.X * k, a.Y * k, a.Z * k);
        public float Length => MathF.Sqrt(X * X + Y * Y + Z * Z);
    }

    /// <summary>
    /// The running match: finds everything it needs in memory, by class name or by what the data must look like, never by a fixed address.
    /// Works against bots only. It refuses to do anything while another person is in the match.
    /// </summary>
    public class Match : IDisposable
    {
        public readonly Proc P; readonly CppView cpp; readonly long player, bot; public long Me; long[] bots = Array.Empty<long>(); DateTime scanned; long matrix, world; int factor; byte[] cubes; readonly byte[] statics; readonly Module main;
        public string Blocked { get; private set; } = "Looking for a match\u2026";
        public Match(System.Diagnostics.Process g)
        {
            P = Proc.Open(g);
            main = P.Main ?? throw new InvalidOperationException("AssaultCube is closing.");
            cpp = CppView.For(P);
            statics = new byte[main.Size];
            long Id(string n) => cpp?.Classes().FirstOrDefault(c => c.Name == n && c.Module == main.Name)?.Id ?? 0;
            player = Id("playerent");
            bot = Id("botent");
            if (player == 0 || bot == 0)
                throw new InvalidOperationException("This isn't AssaultCube 1.3.");
        }
        public void Dispose() => P.Dispose();

        /// <summary>Looks for people and bots again, once a second. True when it's safe to play around: you, bots, nobody else.</summary>
        public bool Ready()
        {
            if ((DateTime.UtcNow - scanned).TotalSeconds < 1)
                return Blocked == null;
            scanned = DateTime.UtcNow;
            var people = cpp.Instances(player, 40).Where(Real).ToList();
            bots = cpp.Instances(bot, 64).Where(Real).ToArray();
            Blocked = people.Count > 1 ? "Someone else is in this match. The lab only works against bots." : people.Count == 0 ? "Looking for you in the game\u2026" : bots.Length == 0 ? "No bots here. Start a bot match: Singleplayer, Bot deathmatch." : null;
            Me = Blocked == null ? people[0] : 0;
            if (Blocked == null && matrix == 0)
                FindMatrix(); // it is static data, so once found it stays there
            if (Blocked == null)
                FindWorld();
            return Blocked == null;
        }
        /// <summary>A deleted player can leave its bytes behind; a live one still owns its nine weapons, and they point back at it.</summary>
        bool Real(long a)
        {
            try
            {
                for (int i = 0; i < 9; i++)
                    if (P.ReadPtr(P.ReadPtr(a + 0x33C + i * 4) + 8) != a)
                        return false;
                return true;
            }
            catch (BadAddress) { return false; }
        }

        public Body Read(long a) => a != 0 && P.TryRead(a, Body.Size, out var b) ? new Body(a, b) : null;
        /// <summary>Moves a player so the eyes are at a place. Written in one go, so the game never sees half a move.</summary>
        public void Move(Body b, Vec eyes)
        {
            var x = new byte[12];
            Buffer.BlockCopy(new[] { eyes.X, eyes.Y, eyes.Z - b.EyeHeight }, 0, x, 0, 12);
            P.Write(b.At + Body.Feet, x);
        }
        public Body Self => Read(Me);
        public List<Body> Bots() => bots.Select(Read).Where(b => b != null).ToList();

        // ---- the view matrix: turns a place in the world into a place on the screen ----

        /// <summary>
        /// The camera itself is the giveaway: a view-projection matrix sends the eye to x = 0, y = 0, w = 0, and a point one step ahead
        /// of the eye to x = 0, y = 0, w = 1. A point to the right must also come out to the right. Among all static data, only that matrix does all three.
        /// </summary>
        void FindMatrix()
        {
            matrix = 0;
            var me = Self;
            if (me == null)
                return;
            P.ReadSome(main.Base, statics, statics.Length);
            var regions = P.Map().Where(r => r.Module?.Base == main.Base && r.Writable).ToList();
            foreach (var r in regions)
                for (long a = r.Base; a + 64 <= r.Base + r.Size; a += 4)
                    if (Fits(statics, (int)(a - main.Base), me))
                    {
                        matrix = a;
                        return;
                    }
        }
        static bool Fits(byte[] b, int i, Body me)
        {
            if (Math.Abs(BitConverter.ToSingle(b, i)) is not (> 1e-4f and < 10))
            {
                if (Math.Abs(BitConverter.ToSingle(b, i + 16)) is not (> 1e-4f and < 10))
                    return false;
            }
            Span<float> m = stackalloc float[16];
            for (int k = 0; k < 16; k++)
            {
                m[k] = BitConverter.ToSingle(b, i + k * 4);
                if (!float.IsFinite(m[k]) || Math.Abs(m[k]) > 1e5f)
                    return false;
            }
            var (x, y, w) = Put(m, me.O);
            if (Math.Abs(w) > 0.6 || Math.Abs(x) > 0.6 || Math.Abs(y) > 0.6)
                return false; // a little loose: the player moves between the two reads
            (x, y, w) = Put(m, me.O + Ahead(me.YawNow, me.PitchNow) * 100);
            if (Math.Abs(w - 100) > 3 || Math.Abs(x) > 12 || Math.Abs(y) > 12)
                return false;
            var side = Put(m, me.O + Ahead(me.YawNow + 30, 0) * 100);
            var up = Put(m, me.O + Ahead(me.YawNow, Math.Min(me.PitchNow + 30, 89)) * 100);
            return side.x > 15 && up.y > 15; // to the right must come out to the right, and higher must come out higher
        }
        static (float x, float y, float w) Put(ReadOnlySpan<float> m, Vec v) => (m[0] * v.X + m[4] * v.Y + m[8] * v.Z + m[12], m[1] * v.X + m[5] * v.Y + m[9] * v.Z + m[13], m[3] * v.X + m[7] * v.Y + m[11] * v.Z + m[15]);
        public static Vec Ahead(float yaw, float pitch)
        {
            float a = (yaw - 90) * MathF.PI / 180, b = pitch * MathF.PI / 180;
            return new(MathF.Cos(a) * MathF.Cos(b), MathF.Sin(a) * MathF.Cos(b), MathF.Sin(b));
        }
        public bool HasMatrix => matrix != 0;

        public float[] View()
        {
            if (matrix == 0 || !P.TryRead(matrix, 64, out var b))
                return null;
            var m = new float[16];
            Buffer.BlockCopy(b, 0, m, 0, 64);
            return m;
        }
        /// <summary>Where a world position is on a screen of this size; null when it's behind the camera.</summary>
        public static Point? OnScreen(float[] m, Vec v, double w, double h)
        {
            var (x, y, d) = Put(m, v);
            return d < 0.1f ? null : new Point((x / d + 1) * w / 2, (1 - y / d) * h / 2);
        }

        // ---- the map: so the aimbot doesn't shoot at walls ----

        /// <summary>The map is a grid of 16-byte cubes: kind, floor, ceiling. The right grid is the one where everybody stands on a floor and under a ceiling.</summary>
        void FindWorld()
        {
            var all = Bots().Where(b => b.Alive).Append(Self).Where(b => b != null).ToList();
            if (all.Count < 3 || world != 0 && Stands(cubes, factor, all))
                return;
            world = 0;
            cubes = null;
            P.ReadSome(main.Base, statics, statics.Length);
            foreach (var r in P.Map().Where(r => r.Module?.Base == main.Base && r.Writable))
                for (long a = r.Base; a + 4 <= r.Base + r.Size; a += 4)
                {
                    long g = BitConverter.ToUInt32(statics, (int)(a - main.Base));
                    if (g < 0x10000 || g % 4 != 0)
                        continue;
                    if (P.Map0(g) is not { } room)
                        continue;
                    for (int f = 6; f <= 11; f++)
                    {
                        int size = 16 << (2 * f);
                        if (size > room || !all.All(b => P.TryRead(g + 16 * (((long)b.O.Y << f) + (long)b.O.X), 16, out var c) && Under(c, 0, b)))
                            continue;
                        var grid = P.Read(g, size);
                        if (Stands(grid, f, all))
                        {
                            world = g;
                            factor = f;
                            cubes = grid;
                            return;
                        }
                    }
                }
        }
        static bool Under(byte[] c, int i, Body b)
        {
            float feet = b.O.Z - b.EyeHeight;
            sbyte floor = (sbyte)c[i + 1], ceil = (sbyte)c[i + 2];
            return c[i] is > 0 and < 8 && floor < ceil && feet > floor - 1.5f && feet < floor + 12 && b.O.Z < ceil + 1.5f;
        }
        static bool Stands(byte[] g, int f, List<Body> all) => g != null && all.All(b => { long i = 16 * (((long)b.O.Y << f) + (long)b.O.X); return i >= 0 && i + 16 <= g.Length && Under(g, (int)i, b); });
        public bool HasWorld => cubes != null;
        /// <summary>True when no wall, floor or ceiling is between two points. shortcut: slopes count as flat, crates and other models as air; read them too if shots get wasted.</summary>
        public bool Sees(Vec a, Vec b)
        {
            if (cubes == null)
                return true;
            var d = b - a;
            int n = Math.Max(1, (int)(d.Length * 4));
            for (int k = 1; k < n; k++)
            {
                var q = a + d * ((float)k / n);
                int x = (int)q.X, y = (int)q.Y;
                long i = 16 * (((long)y << factor) + x);
                if (x < 0 || y < 0 || x >= 1 << factor || i + 16 > cubes.Length)
                    return false;
                if (cubes[i] == 0 || q.Z < (sbyte)cubes[i + 1] || q.Z > (sbyte)cubes[i + 2])
                    return false;
            }
            return true;
        }
    }

    static class More
    {
        /// <summary>How many readable bytes follow an address, null when none do.</summary>
        public static long? Map0(this Proc p, long a)
        {
            if (cache.game != p || (DateTime.UtcNow - cache.at).TotalSeconds > 2)
                cache = (p, DateTime.UtcNow, p.Map());
            var r = cache.map.At(a);
            return r == null ? null : r.Base + r.Size - a;
        }
        static (Proc game, DateTime at, List<Region> map) cache;
    }
}
