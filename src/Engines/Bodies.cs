using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCEngine
{
    /// <summary>The body the player moves, found through the engine and not by a game's own names, so it works in any game made with that engine.</summary>
    public interface IBody
    {
        /// <summary>What it is, for the user.</summary>
        string Name
        {
            get;
        }
        /// <summary>False when the game has thrown it away: a new level, a new life.</summary>
        bool Alive
        {
            get;
        }
        float[] Stand(); void Put(float[] at);
        /// <summary>Puts it there and says where it looks, both in one frame if the engine can: flying has to keep up with the game.</summary>
        float[][] Move(float[] at)
        {
            Put(at);
            return Look();
        }
        /// <summary>The directions ahead, right and up on the screen.</summary>
        float[][] Look();
        /// <summary>Nothing stops it or pulls it down. Off puts everything back as it was.</summary>
        void Ghost(bool on);
        /// <summary>How many of the engine's units a metre is.</summary>
        float Metre
        {
            get;
        }
    }

    /// <summary>Moving a body by hand.</summary>
    public static class Flight
    {
        /// <summary>The keys: W A S D or the arrows, Space up, C or Ctrl down, Shift faster. How far to go in this time, or null for nowhere.</summary>
        public static float[] Step(Func<int, bool> key, Func<float[][]> see, float speed, float seconds)
        {
            float ahead = Of(0x57, 0x26) - Of(0x53, 0x28), right = Of(0x44, 0x27) - Of(0x41, 0x25), up = Of(0x20, 0x20) - Of(0x43, 0x11);
            if (ahead == 0 && right == 0 && up == 0)
                return null;
            if (key(0x10))
                speed *= 4;
            var look = see();
            int Of(int a, int b) => key(a) || key(b) ? 1 : 0;
            float n = MathF.Sqrt(ahead * ahead + right * right + up * up);
            return Enumerable.Range(0, 3).Select(i => (look[0][i] * ahead + look[1][i] * right + look[2][i] * up) / n * speed * seconds).ToArray();
        }
        /// <summary>Unity's turn, four numbers, as directions.</summary>
        public static float[][] Turned(float x, float y, float z, float w) => new[] { new[] { 2 * (x * z + w * y), 2 * (y * z - w * x), 1 - 2 * (x * x + y * y) }, new[] { 1 - 2 * (y * y + z * z), 2 * (x * y + w * z), 2 * (x * z - w * y) }, new[] { 2 * (x * y - w * z), 1 - 2 * (x * x + z * z), 2 * (y * z + w * x) } };
        /// <summary>Unreal's: degrees up and around. Up is always the world's, as its games fly.</summary>
        public static float[][] Turned(double pitch, double yaw)
        {
            double p = pitch * Math.PI / 180, y = yaw * Math.PI / 180;
            return new[] { new[] { (float)(Math.Cos(p) * Math.Cos(y)), (float)(Math.Cos(p) * Math.Sin(y)), (float)Math.Sin(p) }, new[] { (float)-Math.Sin(y), (float)Math.Cos(y), 0f }, new[] { 0f, 0f, 1f } };
        }
        /// <summary>Numbers as a function takes them.</summary>
        public static string Say(params float[] v) => string.Join(", ", v.Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
    }

    public sealed partial class UnityView
    {
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, GameMethod> engine = new();
        /// <summary>One of Unity's own functions, or null when the game was built without it. The types tell apart those with the same name.</summary>
        internal GameMethod Own(string cls, string name, params string[] takes)
        {
            var key = cls + "." + name + "(" + string.Join(",", takes);
            if (engine.TryGetValue(key, out var m))
                return m;
            var c = OwnClass(cls);
            if (c != null)
                m = Methods(c.Id).FirstOrDefault(x => x.Name == name && !x.Generic && x.Takes.Count == takes.Length && x.Takes.Select(t => t.type).SequenceEqual(takes));
            return engine[key] = m;
        }
        internal ClassInfo OwnClass(string cls) => Classes().FirstOrDefault(c => c.Name == "UnityEngine." + cls && c.Module.StartsWith("UnityEngine"));
        internal long Send(GameMethod m, long self, params string[] given) => m == null ? 0 : Raw(m, self, given);
        internal float[] Numbers(GameMethod m, long self, int n)
        {
            if (m == null)
                return null;
            for (int i = 0; ; i++)
                if (Boxed(m, Raw(m, self, Array.Empty<string>()), n) is { } v)
                    return v;
                else if (i > 3)
                    throw new InvalidOperationException($"{m.Name} gave no answer.");
        }
        /// <summary>The numbers in a box, or null when the game has already cleared it away: nobody but us holds on to it.</summary>
        float[] Boxed(GameMethod m, long box, int n)
        {
            if (box == 0)
                return null;
            int head = 2 * p.PtrSize;
            var b = p.Read(box, head + 4 * n);
            long k = ClassAt(box);
            if (k == 0 || Get(k).Name != m.Returns)
                return null;
            return Enumerable.Range(0, n).Select(i => BitConverter.ToSingle(b, head + 4 * i)).ToArray();
        }
        internal bool Says(GameMethod m, long self) => Send(m, self) is var b and not 0 && p.U8(b + 2 * p.PtrSize) != 0;
        /// <summary>Whether an object is still in the scene: the engine clears its own half when it throws one away.</summary>
        internal bool There(long o)
        {
            if (o == 0)
                return false;
            if (half == 0)
                half = Get(OwnClass("Object").Id).Fields.FirstOrDefault(f => f.Name == "m_CachedPtr")?.Offset ?? -1;
            try
            {
                return ClassAt(o) != 0 && (half < 0 || p.ReadPtr(o + half) != 0);
            }
            catch (BadAddress) { return false; }
        }
        int half;
        internal static string Hex(long a) => a.ToString("X");
        internal List<long> Listed(long array, int most)
        {
            if (array == 0)
                return new();
            int w = p.PtrSize;
            long n = p.ReadPtr(array + 3 * w) & 0xFFFFFFFF;
            return Enumerable.Range(0, (int)Math.Min(n, most)).Select(i => p.ReadPtr(array + (4 + i) * w)).Where(o => o != 0).ToList();
        }
        /// <summary>The camera that draws the world.</summary>
        internal long Eye()
        {
            long c = Send(Own("Camera", "get_main"), 0);
            if (There(c))
                return c;
            return Listed(Send(Own("Camera", "get_allCameras"), 0), 16).FirstOrDefault(There);
        }
        internal long TypeOf(string cls) => OwnClass(cls) is { } c ? u.TypeObject(c.Id) : 0;

        static readonly Regex Hero = new("(Player|Hero|FirstPerson|ThirdPerson)(?!Pref|Data|Save|Input|Stat|UI|Camera|Audio|Sound|Anim|Spawn|Info|List|Icon)", RegexOptions.Compiled);
        /// <summary>The player's body: what the camera sits in, or what is marked or named as the player and closest to the camera. In a game with several players that is you.</summary>
        public IBody Body()
        {
            var here = Own("Component", "get_transform");
            var place = Own("Transform", "get_position");
            if (here == null || place == null || Own("Transform", "set_position", "UnityEngine.Vector3") == null)
                throw new NotSupportedException("This game was built without the function that moves things.");
            long eye = Eye(), eyes = eye == 0 ? 0 : Send(here, eye);
            var from = eyes == 0 ? null : Numbers(place, eyes, 3);
            var above = Own("Component", "GetComponentInParent", "System.Type");
            var solid = new[] { "CharacterController", "Rigidbody", "Rigidbody2D" }.Select(n => (n, t: TypeOf(n))).Where(x => x.t != 0).ToList();
            // what physics moves is the body, not the hat on it
            UnityBody Of(long part)
            {
                if (!There(part) || above == null)
                    return null;
                foreach (var (n, t) in solid)
                {
                    long c = Send(above, part, Hex(t));
                    if (There(c) && Send(here, c) is var tf && tf != eyes)
                        return new UnityBody(this, c, tf, n);
                }
                return null;
            }
            bool Free(UnityBody b) => b != null && !b.Led; // one that only scripts move is more likely a door, or a hand
            var near = eye == 0 ? null : Of(eye);
            if (Free(near))
                return near;
            var found = new List<(long part, UnityBody body)>();
            long root = 0;
            try
            {
                foreach (var go in Listed(Send(Own("GameObject", "FindGameObjectsWithTag", "System.String"), 0, "Player"), 32))
                {
                    long tf = Send(Own("GameObject", "get_transform"), go);
                    if (There(tf) && tf != eyes)
                        found.Add((tf, Of(tf)));
                }
            }
            catch (InvalidOperationException) { /* a game without that mark */ }
            if (!found.Any(x => Free(x.body)))
            {
                if (OwnClass("Component") is { } part)
                    root = part.Id;
                var by = Classes().ToDictionary(c => c.Id);
                bool Part(ClassInfo c)
                {
                    for (int i = 0; i < 20 && c != null; i++)
                    {
                        if (c.Id == root)
                            return true;
                        c = by.GetValueOrDefault(c.Up);
                    }
                    return false;
                }
                var named = Classes().Where(c => !Library(c.Module) && Hero.IsMatch(Cheats.Last(c.Name)) && Part(c)).OrderBy(c => c.Name.Length).Take(60).ToList();
                var alive = Living(named.Select(c => c.Id).ToList());
                foreach (var c in named.Where(c => alive.GetValueOrDefault(c.Id) is > 0 and < 9).Take(12))
                    foreach (var o in Instances(c.Id, 8).Where(There))
                    {
                        long tf = Send(here, o);
                        if (There(tf) && tf != eyes && !found.Any(x => x.part == tf))
                            found.Add((tf, Of(tf)));
                    }
            }
            float Far(long tf)
            {
                if (from == null)
                    return 0;
                var at = Numbers(place, tf, 3);
                return at == null ? float.MaxValue : at.Zip(from, (a, b) => (a - b) * (a - b)).Sum();
            }
            if (near != null)
                found.Insert(0, (near.At, near));
            var best = found.OrderBy(x => Free(x.body) ? 0 : x.body != null ? 1 : 2).ThenBy(x => Far(x.part)).FirstOrDefault();
            if (best.part == 0)
                throw new InvalidOperationException("PCEngine can't find you in the scene. Try again once you play.");
            return best.body ?? new UnityBody(this, 0, best.part, null);
        }

        sealed class UnityBody : IBody
        {
            readonly UnityView v; readonly long solid, tf; readonly string kind; readonly GameMethod get, put, turn; float[][] last; readonly List<Action> back = new(); long eyes; DateTime looked; bool flat;
            public UnityBody(UnityView v, long solid, long tf, string kind)
            {
                this.v = v;
                this.solid = solid;
                this.tf = tf;
                this.kind = kind;
                get = v.Own("Transform", "get_position");
                put = v.Own("Transform", "set_position", "UnityEngine.Vector3");
                turn = v.Own("Transform", "get_rotation");
                flat = kind == "Rigidbody2D";
            }
            /// <summary>Whether only the game's own code moves it, not physics.</summary>
            public bool Led => led ??= kind == "Rigidbody" ? v.Says(v.Own(kind, "get_isKinematic"), solid) : kind == "Rigidbody2D" && v.Says(v.Own(kind, "get_isKinematic"), solid); bool? led; public long At => tf;
            public string Name => v.Said(v.Send(v.Own("Object", "get_name"), tf)) ?? "the player"; public bool Alive => v.There(tf); public float Metre => 1;
            public float[] Stand() => v.Numbers(get, tf, 3) ?? throw new InvalidOperationException("You stand nowhere right now.");
            /// <summary>The scene's place and that of physics: with only the first, physics may draw it back.</summary>
            (GameMethod, long, IReadOnlyList<string>)[] Moves(float[] at)
            {
                var scene = (put, tf, (IReadOnlyList<string>)new[] { Flight.Say(at) });
                var body = kind is "Rigidbody" or "Rigidbody2D" ? v.Own(kind, "set_position", flat ? "UnityEngine.Vector2" : "UnityEngine.Vector3") : null;
                return body == null ? new[] { scene } : new[] { scene, (body, solid, new[] { Flight.Say(at[..(flat ? 2 : 3)]) }) };
            }
            public void Put(float[] at)
            {
                // a character controller puts back whoever is moved while it is on
                var on = v.Own("Collider", "set_enabled", "System.Boolean");
                bool was = kind == "CharacterController" && back.Count == 0 && on != null && v.Says(v.Own("Collider", "get_enabled"), solid);
                if (was)
                    v.Send(on, solid, "false");
                try
                {
                    v.Together(Moves(at));
                }
                finally { if (was) v.Send(on, solid, "true"); }
                if (back.Count == 0 && kind is "Rigidbody" or "Rigidbody2D")
                {
                    var type = flat ? "UnityEngine.Vector2" : "UnityEngine.Vector3";
                    v.Send(v.Own(kind, "set_velocity", type) ?? v.Own(kind, "set_linearVelocity", type), solid, flat ? "0, 0" : "0, 0, 0");
                }
            }
            public float[][] Move(float[] at)
            {
                if (flat || turn == null || back.Count == 0 || DateTime.UtcNow - looked > TimeSpan.FromSeconds(5) || !v.There(eyes))
                {
                    Put(at);
                    return Look();
                }
                var o = v.Together(Moves(at).Append((turn, eyes, Array.Empty<string>())).ToArray());
                if (v.Boxed(turn, o[^1], 4) is { } q)
                    last = Flight.Turned(q[0], q[1], q[2], q[3]);
                return last;
            }
            public float[][] Look()
            {
                if (flat)
                    return new[] { new[] { 0f, 1, 0 }, new[] { 1f, 0, 0 }, new[] { 0f, 1, 0 } };
                if (DateTime.UtcNow - looked > TimeSpan.FromSeconds(5) || !v.There(eyes))
                {
                    looked = DateTime.UtcNow;
                    long eye = v.Eye();
                    eyes = eye == 0 ? tf : v.Send(v.Own("Component", "get_transform"), eye);
                }
                var q = v.Numbers(turn, eyes, 4) ?? new[] { 0f, 0, 0, 1 };
                return last = Flight.Turned(q[0], q[1], q[2], q[3]);
            }
            public void Ghost(bool on)
            {
                if (!on)
                {
                    if (Alive && (solid == 0 || v.There(solid)))
                        foreach (var a in back)
                            a();
                    back.Clear();
                    return;
                }
                if (back.Count > 0)
                    return;
                void Switch(string cls, string what, bool to)
                {
                    var set = v.Own(cls, "set_" + what, "System.Boolean");
                    var now = v.Own(cls, "get_" + what);
                    if (set == null)
                        return;
                    bool was = now == null ? !to : v.Says(now, solid);
                    if (was == to)
                        return;
                    v.Send(set, solid, to ? "true" : "false");
                    back.Add(() => v.Send(set, solid, was ? "true" : "false"));
                }
                if (kind == "CharacterController")
                    Switch("Collider", "enabled", false);
                else if (kind == "Rigidbody")
                {
                    Switch(kind, "detectCollisions", false);
                    Switch(kind, "isKinematic", true);
                }
                else if (kind == "Rigidbody2D")
                    Switch(kind, "simulated", false);
                back.Add(() => { });
            }
        }
    }

    public sealed partial class UnrealView
    {
        /// <summary>The pawn you control.</summary>
        public IBody Body()
        {
            long me = Me();
            return me != 0 ? new UnrealBody(this, me) : throw new InvalidOperationException("You have no body right now. Try again once you play.");
        }

        sealed class UnrealBody : IBody
        {
            readonly UnrealView v; readonly long me; readonly List<Action> back = new(); public UnrealBody(UnrealView v, long me)
            {
                this.v = v;
                this.me = me;
            }
            public string Name
            {
                get
                {
                    try
                    {
                        return v.U.NameOf(v.ClassAt(me));
                    }
                    catch (BadAddress) { return "the player"; }
                }
            }
            public bool Alive
            {
                get
                {
                    try
                    {
                        return v.Me() == me;
                    }
                    catch (BadAddress) { return false; }
                }
            }
            public float Metre => 100;
            string Ask(long o, string fn, params string[] given) => v.Methods(v.ClassAt(o)).FirstOrDefault(m => m.Name == fn && m.Takes.Count == given.Length) is { } f ? v.Invoke(f, o, given) : throw new NotSupportedException($"This game has no {fn}.");
            static float[] Three(string s) => Regex.Matches(s, @"-?\d+(\.\d+)?(E[+-]?\d+)?").Select(m => float.Parse(m.Value, CultureInfo.InvariantCulture)).Take(3).ToArray() is { Length: 3 } o ? o : throw new InvalidOperationException("You stand nowhere right now.");
            public float[] Stand() => Three(Ask(me, "K2_GetActorLocation")); /* a free place near there when that one is taken; while nothing stops it, exactly there */
            public void Put(float[] at)
            {
                if (back.Count > 0)
                    Ask(me, "K2_SetActorLocation", Flight.Say(at), "false", "Time=1", "true");
                else
                    Ask(me, "K2_TeleportTo", Flight.Say(at), Flight.Say(Three(Ask(me, "K2_GetActorRotation"))));
            }
            public float[][] Look()
            {
                long pc = v.U.Controller();
                double? One(string n)
                {
                    var f = v.Get(v.ClassAt(pc)).Fields.FirstOrDefault(x => x.Name == "ControlRotation." + n);
                    return f == null ? null : Values.Number(f.Kind, v.p.Read(pc + f.Offset, Values.Size(f.Kind, 8)));
                }
                if (pc != 0 && One("Pitch") is { } pitch && One("Yaw") is { } yaw)
                    return Flight.Turned(pitch, yaw);
                var r = Three(Ask(me, "GetControlRotation"));
                return Flight.Turned(r[0], r[1]);
            }
            public void Ghost(bool on)
            {
                if (!on)
                {
                    if (Alive)
                        foreach (var a in back)
                            a();
                    back.Clear();
                    return;
                }
                if (back.Count > 0)
                    return;
                Ask(me, "SetActorEnableCollision", "false");
                back.Add(() => Ask(me, "SetActorEnableCollision", "true"));
                long move = v.U.Obj(me, "CharacterMovement");
                if (move != 0)
                {
                    Ask(move, "StopMovementImmediately");
                    Ask(move, "SetComponentTickEnabled", "false");
                    back.Add(() => Ask(move, "SetComponentTickEnabled", "true"));
                }
            }
        }
    }
}
