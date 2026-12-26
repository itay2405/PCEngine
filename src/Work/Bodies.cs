using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    public static partial class Cheats
    {
        /// <summary>What works on the player's body, found through the engine: in every Unity and Unreal game, whatever its makers called their own things.</summary>
        static IEnumerable<Idea> Moved(ClassInfo c)
        {
            Idea Make(string title, string line, string why, double score) => new()
            {
                Group = "Movement",
                Title = title,
                Line = line,
                Why = why,
                Class = c,
                Member = line,
                Of = "the player",
                Living = 1,
                Score = score
            };
            yield return Make("Fly through walls", "fly(12)", "W A S D where you look, Space up, C down, Shift faster. Nothing stops you or pulls you down, so land where you can stand.", 15);
            yield return Make("Remember where you stand", "spot()", "For \"Go back there\".", 14.5);
            yield return Make("Go back there", "back()", "Puts you where you were when you remembered the place.", 14.4);
        }
        /// <summary>What every Unity game has.</summary>
        static IEnumerable<Idea> Every(UnityView e)
        {
            Idea Make(string group, string title, string line, string why, string cls, string member, double score) => new()
            {
                Group = group,
                Title = title,
                Line = line,
                Why = why,
                Class = e.OwnClass(cls),
                Member = member,
                Of = cls,
                Living = 1,
                Score = score
            };
            const string V3 = "UnityEngine.Vector3", V2 = "UnityEngine.Vector2";
            if (e.Own("Transform", "get_position") != null && e.Own("Transform", "set_position", V3) != null)
                foreach (var x in Moved(e.OwnClass("Transform")))
                    yield return x;
            if (e.Own("Camera", "set_fieldOfView", "System.Single") != null)
                yield return Make("Movement", "Wider view", "view(1.3)", "The camera shows 1.3 times as much. 0.5 is a zoom.", "Camera", "fieldOfView", 12);
            if (e.Own("Physics", "set_gravity", V3) != null || e.Own("Physics2D", "set_gravity", V2) != null)
                yield return Make("Movement", "Everything falls slowly", "gravity(0.4)", "The world pulls less, on you and on everything else. Games that work out falling themselves ignore it.", "Physics", "gravity", 9);
            if (e.Own("Behaviour", "set_enabled", "System.Boolean") != null && e.OwnClass("Canvas") != null)
                yield return Make("Free and unlocked", "Hide everything written on the screen", "hud(false)", "Bars, buttons and texts are gone, for pictures. Menus too, so turn it off again before you need one.", "Canvas", "enabled", 6);
        }
    }

    public sealed partial class AiTools
    {
        IBody Body() => E switch { UnityView u => u.Body(), UnrealView u => u.Body(), OsirisView o => new StoryBody(Mine(o)), RedView r => new RedBody(r), _ => throw new NotSupportedException("This game's engine doesn't say which body is yours. In games made with Unity, Unreal, REDengine or Larian's it does.") };
        static string Ask(UnrealView v, long o, string fn, params string[] given) => v.Methods(v.ClassAt(o)).FirstOrDefault(m => m.Name == fn && m.Takes.Count == given.Length) is { } f ? v.Invoke(f, o, given) : throw new NotSupportedException($"This game has no {fn}.");
        /// <summary>The engine can lock the view to an angle. What the game itself wants goes on underneath, so aiming still zooms.</summary>
        void Widen(Jobs j, UnrealView v, double by)
        {
            if (by <= 0)
                throw new ArgumentException("Nothing is seen at 0.");
            long held = 0, eye = 0;
            Field angle = null;
            float to = 0;
            var p = G;
            j.Each(() =>
            {
                long pc = v.U.Controller(), cam = pc == 0 ? 0 : v.U.Obj(pc, "PlayerCameraManager");
                if (cam == 0)
                    return;
                if (cam != eye)
                {
                    eye = cam;
                    to = 0;
                    angle = v.Get(v.ClassAt(cam)).Fields.FirstOrDefault(f => f.Name == "ViewTarget.POV.FOV") ?? throw new NotSupportedException("This game's camera can't be widened that way.");
                }
                float own = p.F32(cam + angle.Offset);
                if (own is not (> 1 and < 179))
                    return;
                float want = Math.Clamp((float)(own * by), 5, 170);
                if (Math.Abs(want - to) < 0.2f)
                    return;
                Ask(v, pc, "FOV", want.ToString("R", CultureInfo.InvariantCulture));
                held = pc;
                to = want;
            });
            j.Restore(() => { if (held != 0 && p.Alive && v.U.Controller() == held) Ask(v, held, "FOV", "0"); });
        }
        /// <summary>Every page of texts and bars the game has put on the screen. Those inside others go with them.</summary>
        void Blank(Jobs j, UnrealView v)
        {
            long kind = v.U.FindClass("UserWidget");
            if (kind == 0)
                throw new NotSupportedException("This game draws its texts another way.");
            var fields = v.Get(kind).Fields;
            var slot = fields.First(f => f.Name == "Slot");
            var was = new Dictionary<long, (long k, string how)>();
            var next = DateTime.MinValue;
            var p = G;
            j.Each(() =>
            {
                if (DateTime.UtcNow < next)
                    return;
                foreach (var o in v.Instances(kind, 20000))
                    try
                    {
                        if (p.ReadPtr(o + slot.Offset) != 0 || Ask(v, o, "IsInViewport") != "true")
                            continue;
                        var how = Ask(v, o, "GetRenderOpacity");
                        if (how == "0")
                            continue;
                        Ask(v, o, "SetRenderOpacity", "0");
                        was[o] = (v.ClassAt(o), how); /* see-through, because some pages refuse to be hidden */
                    }
                    catch (BadAddress) { }
                next = DateTime.UtcNow.AddSeconds(1.5);
            });
            j.Restore(() => { foreach (var (o, x) in was) try { if (p.Alive && v.U.IsObject(o) && v.ClassAt(o) == x.k) Ask(v, o, "SetRenderOpacity", x.how); } catch (Exception e) when (Known(e)) { } });
        }
        /// <summary>fly, spot and back without a place, view, gravity, hud: done with the engine's own functions.</summary>
        void BodyWords(Jobs j, Action<string, Func<Moon.CallbackArguments, Moon.DynValue>> fn)
        {
            var nil = Moon.DynValue.Nil;
            double By(Moon.CallbackArguments a, double or) => a.Count == 0 || a[0].IsNil() ? or : a[0].Type == Moon.DataType.Number && double.IsFinite(a[0].Number) && a[0].Number >= 0 ? a[0].Number : throw new ArgumentException("That has to be a number.");
            UnityView Unity(string what) => E as UnityView ?? throw new NotSupportedException($"{what} works in Unity games.");
            string N(double v) => ((float)v).ToString("R", CultureInfo.InvariantCulture);
            fn("fly", a =>
            {
                double speed = By(a, 12);
                var b = Body();
                var at = b.Stand();
                b.Ghost(true);
                var stop = new CancellationTokenSource();
                var p = G;
                var t = new Thread(() =>
                {
                    var clock = Stopwatch.StartNew();
                    long look = 0;
                    bool told = false;
                    var see = b.Look();
                    while (!stop.IsCancellationRequested && p.Alive)
                        try
                        {
                            if (Environment.TickCount64 - look > 1000)
                            { // another level or life has another body, and a door may have put this one elsewhere
                                look = Environment.TickCount64;
                                if (!b.Alive)
                                {
                                    b = Body();
                                    b.Ghost(true);
                                    at = b.Stand();
                                }
                                else if (b.Stand() is var now && now.Zip(at, (x, y) => (x - y) * (x - y)).Sum() > 25 * b.Metre * b.Metre)
                                    at = now;
                            }
                            float dt = (float)Math.Min(0.1, clock.Elapsed.TotalSeconds);
                            clock.Restart();
                            if (Flight.Step(S.Pressing, () => see, (float)speed * b.Metre, dt) is { } d)
                                for (int i = 0; i < 3; i++)
                                    at[i] += d[i];
                            see = b.Move(at);
                        }
                        catch (Exception x) when (Known(x)) { if (!told) Log.Write("fly: " + x.Message); told = true; stop.Token.WaitHandle.WaitOne(500); } // between two levels there is nobody to move
                })
                {
                    IsBackground = true,
                    Name = "fly"
                };
                t.Start();
                j.Restore(() => { stop.Cancel(); t.Join(6000); if (p.Alive) b.Ghost(false); });
                j.Each(() => { });
                return nil;
            });
            fn("view", a =>
            {
                double by = By(a, 1.3);
                if (E is UnrealView w)
                {
                    Widen(j, w, by);
                    return nil;
                }
                var u = Unity("view");
                var get = u.Own("Camera", "get_fieldOfView");
                var set = u.Own("Camera", "set_fieldOfView", "System.Single");
                if (get == null || set == null || by <= 0)
                    throw new NotSupportedException("This game's camera can't be widened that way.");
                var was = new Dictionary<long, (float from, float to)>();
                int fights = 0;
                long eye = 0, turn = 0;
                j.Each(() =>
                {
                    if (turn++ % 4 != 0)
                        return;
                    if (turn % 20 == 1 || !u.There(eye))
                        eye = u.Eye();
                    if (eye == 0)
                        return;
                    float now = u.Numbers(get, eye, 1)[0];
                    if (was.TryGetValue(eye, out var x) && Math.Abs(now - x.to) < 0.01f)
                    {
                        fights = 0;
                        return;
                    }
                    if (was.ContainsKey(eye) && ++fights > 12)
                        throw new InvalidOperationException("This game sets its view anew all the time. Look for its own number: type fov above the list.");
                    float to = Math.Clamp((float)(now * by), 1, 170);
                    u.Send(set, eye, N(to));
                    was[eye] = (now, to);
                });
                j.Restore(() => { foreach (var (c, x) in was) if (u.There(c) && Math.Abs(u.Numbers(get, c, 1)[0] - x.to) < 0.01f) u.Send(set, c, N(x.from)); });
                return nil;
            });
            fn("gravity", a =>
            {
                double by = By(a, 0.4);
                var u = Unity("gravity");
                var kinds = new[] { ("Physics", 3), ("Physics2D", 2) }.Select(k => (get: u.Own(k.Item1, "get_gravity"), set: u.Own(k.Item1, "set_gravity", "UnityEngine.Vector" + k.Item2), n: k.Item2)).Where(k => k.get != null && k.set != null).ToList();
                if (kinds.Count == 0)
                    throw new NotSupportedException("This game was built without a way to change the engine's gravity. Look for its own number: type gravity above the list.");
                var was = new float[2][];
                var to = new float[2][];
                long turn = 0;
                j.Each(() => { if (turn++ % 10 != 0) return; for (int i = 0; i < kinds.Count; i++) { var (get, set, n) = kinds[i]; var now = u.Numbers(get, 0, n); if (to[i]?.Zip(now, (x, y) => Math.Abs(x - y)).Max() < 0.001f) continue; was[i] = now; to[i] = now.Select(x => (float)(x * by)).ToArray(); u.Send(set, 0, Flight.Say(to[i])); } });
                j.Restore(() => { for (int i = 0; i < kinds.Count; i++) if (was[i] != null) u.Send(kinds[i].set, 0, Flight.Say(was[i])); });
                return nil;
            });
            fn("hud", a =>
            {
                if (a.Count > 0 && a[0].Type != Moon.DataType.Boolean)
                    throw new ArgumentException("hud(false) hides it.");
                if (a.Count > 0 && a[0].Boolean)
                    return nil;
                if (E is UnrealView w)
                {
                    Blank(j, w);
                    return nil;
                }
                var u = Unity("hud");
                var c = u.OwnClass("Canvas");
                var get = u.Own("Behaviour", "get_enabled");
                var set = u.Own("Behaviour", "set_enabled", "System.Boolean");
                if (c == null || get == null || set == null)
                    throw new NotSupportedException("This game draws its texts another way.");
                var off = new HashSet<long>();
                var next = DateTime.MinValue;
                j.Each(() => { if (DateTime.UtcNow < next) return; foreach (var o in u.Instances(c.Id, 500)) if (u.There(o) && u.Says(get, o)) { u.Send(set, o, "false"); off.Add(o); } next = DateTime.UtcNow.AddSeconds(1.5); });
                j.Restore(() => { foreach (var o in off) if (u.There(o)) u.Send(set, o, "true"); });
                return nil;
            });
        }
    }
}
