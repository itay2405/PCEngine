using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>Moving the player's body: the arithmetic with known answers and, with a running Unity or Unreal game's number, the body itself.</summary>
        static void BodyTest(string pid)
        {
            string S(float[] v) => v == null ? "nowhere" : string.Join(" ", v.Select(x => (MathF.Round(x, 3) + 0f).ToString(CultureInfo.InvariantCulture)));
            Func<int, bool> Keys(params int[] k) => k.Contains;
            float h = MathF.Sqrt(0.5f);
            void Is(string what, float[] v, string want) => Check(what, S(v) == want, S(v));
            var north = Flight.Turned(0f, 0, 0, 1);
            var east = Flight.Turned(0, h, 0, h);
            var down = Flight.Turned(h, 0, 0, h);
            var roll = Flight.Turned(0f, 0, h, h);
            Is("no key, no way", Flight.Step(Keys(), () => throw new Exception("looked for nothing"), 10, 1), "nowhere");
            Is("ahead", Flight.Step(Keys(0x57), () => north, 10, 0.5f), "0 0 5");
            Is("turned right, ahead is x", Flight.Step(Keys(0x57), () => east, 10, 0.5f), "5 0 0");
            Is("looking down, ahead is down", Flight.Step(Keys(0x57), () => down, 10, 0.5f), "0 -5 0");
            Is("left", Flight.Step(Keys(0x41), () => north, 10, 1), "-10 0 0");
            Is("right after a turn", Flight.Step(Keys(0x44), () => east, 10, 1), "0 0 -10");
            Is("up", Flight.Step(Keys(0x20), () => north, 10, 1), "0 10 0");
            Is("rolled, up is aside", Flight.Step(Keys(0x20), () => roll, 10, 1), "-10 0 0");
            Is("arrows do the same, faster with Shift", Flight.Step(Keys(0x26, 0x10), () => north, 10, 1), "0 0 40");
            Is("two ways at once aren't faster", Flight.Step(Keys(0x57, 0x44), () => north, 10, 1), "7.071 0 7.071");
            Is("against each other is nowhere", Flight.Step(Keys(0x57, 0x53), () => north, 10, 1), "nowhere");
            Is("Unreal: ahead", Flight.Step(Keys(0x57), () => Flight.Turned(0.0, 0.0), 10, 1), "10 0 0");
            Is("turned right", Flight.Step(Keys(0x57), () => Flight.Turned(0.0, 90.0), 10, 1), "0 10 0");
            Is("looking up", Flight.Step(Keys(0x57), () => Flight.Turned(90.0, 0.0), 10, 1), "0 0 10");
            Is("its right", Flight.Step(Keys(0x44), () => Flight.Turned(0.0, 0.0), 10, 1), "0 10 0");
            Check("numbers as functions take them", Flight.Say(1.5f, -0.25f, 12345.678f) == "1.5, -0.25, 12345.678", Flight.Say(1.5f, -0.25f, 12345.678f));
            if (!int.TryParse(pid, out var id) || id < 100)
                return;
            using var q = Process.GetProcessById(id);
            using var p = Proc.Open(q);
            var e = Engines.For(p, out var said);
            Check("an engine with bodies", e is UnityView or UnrealView, e?.Title + " " + said);
            IBody Body() => e is UnityView u ? u.Body() : ((UnrealView)e).Body();
            if (e is UnrealView v && v.Me() == 0)
            { // a title screen has nobody: the engine makes its plain walking body, and we take it
                string Do(string f, long on, params string[] with)
                {
                    var r = v.Invoke(v.MethodNamed(f), on, with);
                    log.WriteLine($"     {f}: {r}");
                    return r;
                }
                long pc = v.U.Controller(), world = v.U.World();
                const string at0 = "Rotation.W=1, Translation.X=100, Translation.Y=200, Translation.Z=9000, Scale3D.X=1, Scale3D.Y=1, Scale3D.Z=1";
                var made = Do("GameplayStatics.BeginDeferredActorSpawnFromClass", 0, world.ToString("X"), v.U.FindClass("Character").ToString("X"), at0, "1", "null");
                Do("GameplayStatics.FinishSpawningActor", 0, made, at0);
                Do("Controller.Possess", pc, made);
                Thread.Sleep(500);
            }
            var c = Stopwatch.StartNew();
            var b = Body();
            var at = b.Stand();
            log.WriteLine($"     {b.Name} at {S(at)}, found in {c.ElapsedMilliseconds} ms");
            c.Restart();
            for (int i = 0; i < 20; i++)
                b.Stand();
            log.WriteLine($"     one look takes {c.ElapsedMilliseconds / 20.0} ms");
            float Off(float[] x, float[] y) => MathF.Sqrt(x.Zip(y, (r, s) => (r - s) * (r - s)).Sum()) / b.Metre;
            int upward = e is UnityView ? 1 : 2;
            float[] Up(float n)
            {
                var o = at.ToArray();
                o[upward] += n * b.Metre;
                return o;
            }
            var l = b.Look();
            Check("the view has three directions", l.All(v => Math.Abs(MathF.Sqrt(v.Sum(x => x * x)) - 1) < 0.01f) && Math.Abs(l[0].Zip(l[1], (x, y) => x * y).Sum()) < 0.01f, string.Join(" / ", l.Select(S)));
            b.Ghost(true);
            c.Restart();
            for (int i = 0; i < 60; i++)
            {
                var see = b.Move(at);
                if (i == 30)
                    Check("both at once say the same", see.Zip(l, (x, y) => Off(x, y) * b.Metre).Max() < 0.02f, S(see[0]));
            }
            log.WriteLine($"     moving and looking takes {c.ElapsedMilliseconds / 60.0} ms");
            b.Put(Up(5));
            Thread.Sleep(1200);
            var there = b.Stand();
            Check("it stays in the air", Off(there, Up(5)) < 0.1f, S(there) + " for " + S(Up(5)));
            b.Ghost(false);
            b.Put(at);
            Thread.Sleep(300);
            there = b.Stand();
            var slid = b.Stand();
            Thread.Sleep(300);
            float drift = Off(slid, b.Stand()); /* on a slope it slides by itself */
            Check("and comes back", Off(there, at) < 0.6f + 2 * drift && there[upward] < at[upward] + b.Metre, $"{S(there)}, sliding {drift:0.0}");
            b.Ghost(true);
            b.Ghost(false);
            b.Put(Up(3));
            Thread.Sleep(40);
            var soon = b.Stand();
            Thread.Sleep(1500);
            there = b.Stand();
            log.WriteLine($"     let go 3 up: {S(soon)}, later {S(there)}");
            b.Put(at);
            Check("alive", b.Alive);
        }
    }
}
