using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// Finds a game's camera by its geometry. What turns places in the world into places on the screen is a table of 16 floats, whose
    /// directions stand square to each other. Hardly anything else in memory does, so nothing has to be known about the game.
    /// </summary>
    public static class Cameras
    {
        public enum Sort
        { /// <summary>View and projection in one: the screen follows from it alone.</summary>
            Screen, /// <summary>Turn and place only: a view, or how some object stands.</summary>
            Turn
        }
        /// <summary>Four rows that a place is multiplied with: across the screen, up the screen, depth, and distance.</summary>
        public sealed class Shot
        {
            public long At; public Sort Sort; /// <summary>The rows are stored as columns, as Direct3D's own maths and OpenGL do.</summary>
            public bool Turned; public float[] M; /// <summary>As it was at the last answer; M follows the game.</summary>
            public float[] Was;
            public (double x, double y, double z, double w) Row(int r) => Turned ? (M[r], M[4 + r], M[8 + r], M[12 + r]) : (M[r * 4], M[r * 4 + 1], M[r * 4 + 2], M[r * 4 + 3]);
            /// <summary>Where the camera is: the place that is nought across, nought up and nought away.</summary>
            public (double x, double y, double z) Eye
            {
                get
                {
                    double x = 0, y = 0, z = 0;
                    foreach (int r in Sort == Sort.Screen ? new[] { 0, 1, 3 } : new[] { 0, 1, 2 })
                    {
                        var (a, b, c, d) = Row(r);
                        double n = a * a + b * b + c * c;
                        x -= a * d / n;
                        y -= b * d / n;
                        z -= c * d / n;
                    }
                    return (x, y, z);
                }
            }
            /// <summary>Where the object stands when this is not a view but an object's own matrix.</summary>
            public (double x, double y, double z) Place => (Row(0).w, Row(1).w, Row(2).w);
            public (double x, double y, double z) Looks
            {
                get
                {
                    var (a, b, c, _) = Row(Sort == Sort.Screen ? 3 : 2);
                    return (a, b, c);
                }
            }
            /// <summary>How much is seen from top to bottom, in degrees.</summary>
            public double Angle
            {
                get
                {
                    var (a, b, c, _) = Row(1);
                    return 2 * Math.Atan(1 / Math.Sqrt(a * a + b * b + c * c)) * 180 / Math.PI;
                }
            }
            /// <summary>Where a place in the world is on the screen, from 0 to 1 across and down; null when it is behind the camera.</summary>
            public (double x, double y, double away)? See(double x, double y, double z)
            {
                double D(int r)
                {
                    var (a, b, c, d) = Row(r);
                    return a * x + b * y + c * z + d;
                }
                double w = D(3);
                return Sort != Sort.Screen || w <= 1e-6 ? null : ((D(0) / w + 1) / 2, (1 - D(1) / w) / 2, w);
            }
        }

        const int Chunk = 1 << 20, Tail = 64; const int Max = 400_000;
        public static List<Shot> Find(Proc p, IProgress<double> progress = null, CancellationToken stop = default)
        {
            var jobs = new List<(long at, int len)>();
            foreach (var r in p.Map().Where(r => r.Writable && r.Type != 0x40000 | r.Module != null))
                for (long a = 0; a < r.Size; a += Chunk)
                    jobs.Add((r.Base + a, (int)Math.Min(Chunk, r.Size - a)));
            var all = new List<Shot>();
            int done = 0;
            Parallel.For(0, jobs.Count, new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, () => new byte[Chunk + Tail], (i, _, buf) =>
            {
                var (at, len) = jobs[i];
                int got = p.ReadSome(at, buf, len + Tail);
                if (got >= 64)
                {
                    var l = new List<Shot>();
                    Scan(MemoryMarshal.Cast<byte, float>(buf.AsSpan(0, got)), len / 4, at, l);
                    if (l.Count > 0)
                        lock (all)
                            if (all.Count < Max)
                                all.AddRange(l);
                }
                int n = Interlocked.Increment(ref done);
                if (n % 32 == 0)
                    progress?.Report((double)n / jobs.Count);
                return buf;
            }, _ => { });
            return all.OrderBy(s => s.Sort).ThenBy(s => s.At).ToList();
        }
        static void Scan(ReadOnlySpan<float> f, int limit, long at, List<Shot> l)
        {
            for (int i = 0; i < limit && i + 16 <= f.Length; i++)
            {
                var m = f.Slice(i, 16);
                float a = m[3] * m[3] + m[7] * m[7] + m[11] * m[11], b = m[12] * m[12] + m[13] * m[13] + m[14] * m[14];
                bool unitA = a is > .997f and < 1.003f, unitB = b is > .997f and < 1.003f, rigid = m[15] == 1 && (a == 0 || b == 0);
                if (!unitA && !unitB && !rigid)
                    continue;
                if (Is(m) is var (sort, turned))
                {
                    l.Add(new Shot { At = at + i * 4, Sort = sort, Turned = turned, M = m.ToArray(), Was = m.ToArray() });
                    i += 15;
                }
            }
        }
        static (Sort, bool)? Is(ReadOnlySpan<float> m)
        {
            foreach (var x in m)
                if (!float.IsFinite(x))
                    return null;
            foreach (bool turned in stackalloc[] { true, false })
            {
                if (Seen(m, turned))
                    return (Sort.Screen, turned);
                if (Rigid(m, turned))
                    return (Sort.Turn, turned);
            }
            return null;
        }
        static (float x, float y, float z) V(ReadOnlySpan<float> m, bool turned, int r) => turned ? (m[r], m[4 + r], m[8 + r]) : (m[r * 4], m[r * 4 + 1], m[r * 4 + 2]); static float Dot((float x, float y, float z) a, (float x, float y, float z) b) => a.x * b.x + a.y * b.y + a.z * b.z; static float W(ReadOnlySpan<float> m, bool turned, int r) => turned ? m[12 + r] : m[r * 4 + 3];
        /// <summary>View and projection in one: distance has length one, across and up stand square on it, and depth points the same way.</summary>
        static bool Seen(ReadOnlySpan<float> m, bool t)
        {
            var w = V(m, t, 3);
            float n = Dot(w, w);
            if (!(n is > .997f and < 1.003f))
                return false;
            var x = V(m, t, 0);
            var y = V(m, t, 1);
            var z = V(m, t, 2);
            float xx = Dot(x, x), yy = Dot(y, y), zz = Dot(z, z);
            if (!(xx is > .01f and < 900 && yy is > .01f and < 900))
                return false;
            float xl = MathF.Sqrt(xx), yl = MathF.Sqrt(yy);
            if (MathF.Abs(Dot(x, y)) > .004f * xl * yl || MathF.Abs(Dot(x, w)) > .006f * xl || MathF.Abs(Dot(y, w)) > .006f * yl)
                return false;
            if (zz > 1e-6f && MathF.Abs(MathF.Abs(Dot(z, w)) - MathF.Sqrt(zz)) > .01f * MathF.Sqrt(zz))
                return false;
            // the projection alone has no place and looks along an axis: it never says where the camera is
            return !(W(m, t, 0) == 0 && W(m, t, 1) == 0 && W(m, t, 3) == 0 && MathF.Abs(w.z) > .9999f);
        }
        static bool Rigid(ReadOnlySpan<float> m, bool t)
        {
            var w = V(m, t, 3);
            if (w.x != 0 || w.y != 0 || w.z != 0 || W(m, t, 3) != 1)
                return false;
            var x = V(m, t, 0);
            var y = V(m, t, 1);
            var z = V(m, t, 2);
            bool One(float v) => MathF.Abs(v - 1) < .002f;
            if (!One(Dot(x, x)) || !One(Dot(y, y)) || !One(Dot(z, z)) || MathF.Abs(Dot(x, y)) > .002f || MathF.Abs(Dot(x, z)) > .002f || MathF.Abs(Dot(y, z)) > .002f)
                return false;
            return !(x.x == 1 && y.y == 1 && z.z == 1);
        }
        public static bool Read(Proc p, Shot s)
        {
            if (!p.TryRead(s.At, 64, out var b))
                return false;
            var m = MemoryMarshal.Cast<byte, float>(b).ToArray();
            if (Is(m) is not var (sort, turned) || sort != s.Sort)
                return false;
            s.M = m;
            s.Turned = turned;
            return true;
        }
        /// <summary>Keeps those that turned, or those that didn't. A little trembling counts as standing still: many games shift each picture by a part of a pixel.</summary>
        public static List<Shot> Next(Proc p, List<Shot> l, bool turned) => l.AsParallel().AsOrdered().Where(s => { var old = s.Was; if (!Read(p, s)) return false; s.Was = s.M; double most = 0; for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) most = Math.Max(most, Math.Abs(old[r * 4 + c] - s.M[r * 4 + c])); return turned ? most > .01 : most < .004; }).ToList();
    }
}
