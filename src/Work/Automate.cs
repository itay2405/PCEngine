using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using Moon = MoonSharp.Interpreter;

namespace PCEngine
{
    /// <summary>
    /// Automation: Lua over everything PCEngine can do. Scripts read and write by address, name or field, treat the game's objects like tables, call its functions,
    /// and reach every tool an AI has as pc.name{...}. They can't touch files or start programs, so one from a stranger can only do things to the game.
    /// </summary>
    public sealed partial class AiTools
    {
        static AiTools() => Moon.UserData.RegisterType<Obj>();
        internal static bool Known(Exception e) => e is ArgumentException or BadAddress or AsmError or ScriptError or Win32Exception or InvalidOperationException or NotSupportedException or TimeoutException or FormatException or IOException or MissingMethodException;

        /// <summary>An object of the game as a script sees it: its fields can be read and set, its functions called.</summary>
        sealed class Obj : Moon.Interop.IUserDataType
        {
            readonly AiTools t; public readonly long At; /* a list or a structure that has no class of its own, by the field that holds it */ readonly Field of; public Obj(AiTools t, long at, Field of = null)
            {
                this.t = t;
                At = at;
                this.of = of;
            }
            string Class => of != null ? of.Type : t.S.Shapes?.ObjectName(At) ?? "object"; string Part(Moon.DynValue key) => key.Type != Moon.DataType.Number && of.Parts != null ? key.CastToString() : "[" + Plain(key) + "]";
            Held List()
            {
                try
                {
                    return t.S.Shapes?.Engine?.Holds(At, of);
                }
                catch (BadAddress) { return null; }
            }
            Moon.DynValue At_(string key)
            {
                var (at, f) = t.Walk(At, of, new[] { key });
                return t.Got(at, f.Kind, f);
            }
            public Moon.DynValue Index(Moon.Script l, Moon.DynValue key, bool direct)
            {
                if (of != null && !(key.Type == Moon.DataType.String && key.String is "at" or "class"))
                    return Safe(() => At_(Part(key)));
                if (key.Type == Moon.DataType.Number)
                    return Safe(() => List() != null ? At_("[" + (long)key.Number + "]") : t.Got(At + (long)key.Number, Kind.Int32, null));
                var name = key.CastToString();
                if (name == "at")
                    return Moon.DynValue.NewNumber(At);
                if (name == "class")
                    return Moon.DynValue.NewString(t.On(() => Class));
                try
                {
                    return Safe(() => { var (at, f) = t.FieldOf(At, name); return t.Got(at, f.Kind, f); });
                }
                catch (Moon.ScriptRuntimeException) when (List() is { Key: not null } d && d.Find(name) >= 0) { return Safe(() => At_("[" + name + "]")); }
                catch (Moon.ScriptRuntimeException) when (t.Fun(At, name) != null) { return Moon.DynValue.NewCallback((c, a) => Safe(() => { int skip = a.Count > 0 && a[0].UserData?.Object is Obj ? 1 : 0; var with = Enumerable.Range(skip, a.Count - skip).Select(i => Plain(a[i])).ToArray(); var m = t.Fun(At, name, with.Length) ?? throw new ArgumentException("The game has thrown this object away."); if (m.Bare) throw new NotSupportedException("C++ doesn't say what a function takes, so it can't be called."); if (m.Takes.Count != with.Length && m.Asks != with.Length) throw new ArgumentException(m.Wants); return t.Back(l, m, t.E.Invoke(m, At, t.Worded(m, with))); })); }
                catch (Moon.ScriptRuntimeException) when (t.Property(At, "get_" + name, 0) is { } get) { return Safe(() => t.Back(l, get, t.E.Invoke(get, At, Array.Empty<string>()))); }
            }
            public bool SetIndex(Moon.Script l, Moon.DynValue key, Moon.DynValue v, bool direct)
            {
                Safe(() => { if (of != null) { var (to, g) = t.Walk(At, of, new[] { Part(key) }); t.Put(to, g.Kind, g, v); return Moon.DynValue.Nil; } var name = key.CastToString(); if (key.Type == Moon.DataType.String && !t.HasField(At, name) && t.Property(At, "set_" + name, 1) is { } set) { t.E.Invoke(set, At, new[] { Plain(v) }); return Moon.DynValue.Nil; } var list = List(); if (key.Type == Moon.DataType.Number && list == null) { t.Put(At + (long)key.Number, Kind.Int32, null, v); return Moon.DynValue.Nil; } var (at, f) = list != null && list.Find(name) >= 0 ? t.Walk(At, null, new[] { "[" + name + "]" }) : t.FieldOf(At, name); t.Put(at, f.Kind, f, v); return Moon.DynValue.Nil; });
                return true;
            }
            public Moon.DynValue MetaIndex(Moon.Script l, string name) => name == "__tostring" ? Moon.DynValue.NewCallback((c, a) => Moon.DynValue.NewString(ToString())) : name == "__len" && List() is { } all ? Moon.DynValue.NewCallback((c, a) => Moon.DynValue.NewNumber(all.Count)) : null;
            public override string ToString() => t.On(() => Class) + " " + Hex(At); public override bool Equals(object o) => o is Obj x && x.At == At && x.of?.Type == of?.Type; public override int GetHashCode() => At.GetHashCode();
        }

        /// <summary>What goes wrong in PCEngine becomes an error of the script, with its line; pcall can catch it.</summary>
        static Moon.DynValue Safe(Func<Moon.DynValue> f)
        {
            try
            {
                return f();
            }
            catch (Exception e) when (Known(e)) { throw new Moon.ScriptRuntimeException(e.Message); }
        }
        static string Plain(Moon.DynValue v) => v.Type switch { Moon.DataType.Nil or Moon.DataType.Void => "null", Moon.DataType.Boolean => v.Boolean ? "true" : "false", Moon.DataType.Number => v.Number == Math.Floor(v.Number) && Math.Abs(v.Number) < 1e15 ? ((long)v.Number).ToString() : v.Number.ToString("R", CultureInfo.InvariantCulture), Moon.DataType.UserData when v.UserData.Object is Obj o => Hex(o.At), Moon.DataType.Table when new[] { "x", "r" }.FirstOrDefault(k => v.Table.Get(k).IsNotNil()) is { } first => string.Join(", ", (first == "x" ? "xyzw" : "rgba").Select(k => v.Table.Get(k.ToString())).TakeWhile(x => x.IsNotNil()).Select(Plain)), _ => v.CastToString() ?? throw new ArgumentException($"A {v.Type.ToString().ToLowerInvariant()} can't be used here.") };
        static Moon.DynValue Answer(string s) => s is "true" or "false" ? Moon.DynValue.NewBoolean(s == "true") : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? Moon.DynValue.NewNumber(n) : s == null ? Moon.DynValue.Nil : Moon.DynValue.NewString(s);
        GameMethod Fun(long at, string name, int given = -1)
        {
            if (S.Shapes?.Engine is not { } e || e.ClassAt(at) is not (not 0 and var id))
                return null;
            GameMethod any = null;
            for (int i = 0; id != 0 && i < 32; i++)
            {
                var l = e.Methods(id).Where(m => m.Name == name && !m.Generic).ToList();
                if (l.FirstOrDefault(m => given < 0 || m.Takes.Count == given) is { } fits)
                    return fits;
                any ??= l.FirstOrDefault();
                var c = e.Get(id);
                var up = c == null ? null : c.Up != 0 ? e.Classes().FirstOrDefault(x => x.Id == c.Up) : c.Parent == null ? null : ClassOf(c.Parent);
                if (up == null || up.Id == id)
                    break;
                id = up.Id; /* what the engine's own classes give it */
            }
            return any;
        }
        /// <summary>What a function answered: an object stays one, a text is a text, and a place is a table with x, y and z.</summary>
        Moon.DynValue Back(Moon.Script l, GameMethod m, string s)
        {
            if (m.Gives == Kind.Pointer && m.Returns != "System.String" && long.TryParse(s, NumberStyles.HexNumber, null, out var o))
                return Thing(o);
            if (s == "null")
                return Moon.DynValue.Nil;
            if (s?.Length > 1 && s[0] == '"' && s[^1] == '"')
                return Moon.DynValue.NewString(s[1..^1]);
            if (s?.EndsWith("(as decimals)") != true)
                return Answer(s);
            var t = new Moon.Table(l);
            var v = s[..s.IndexOf("  (")].Split(", ");
            int n = m.Returns.EndsWith("Vector2") ? 2 : m.Returns.EndsWith("Vector3") ? 3 : v.Length;
            var names = m.Returns.EndsWith("Color") ? "rgba" : "xyzw";
            for (int i = 0; i < n; i++)
                t[names[i].ToString()] = double.TryParse(v[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;
            var meta = new Moon.Table(l);
            meta["__tostring"] = Moon.DynValue.NewCallback((c, a) => Moon.DynValue.NewString(string.Join(", ", names.Take(n).Select(k => a[0].Table.Get(k.ToString()).CastToString()))));
            t.MetaTable = meta;
            return Moon.DynValue.NewTable(t);
        }

        /// <summary>A property of C#, which is a pair of functions that reads like a field.</summary>
        GameMethod Property(long at, string name, int given) => E.Sharp && Fun(at, name, given) is { Static: false } m && m.Takes.Count == given ? m : null; bool HasField(long at, string name)
        {
            try
            {
                FieldOf(at, name);
                return true;
            }
            catch (ArgumentException) { return false; }
        }
        static bool Truth(Field f) => f?.Type is "bool" or "System.Boolean" or "boolean";
        /// <summary>A value as Lua has it. Objects stay objects, a null is nil, and a yes or no isn't a number, because 0 counts as true in Lua.</summary>
        Moon.DynValue Got(long at, Kind k, Field f)
        {
            if (f?.Parts != null || k == Kind.Auto && Listed(at, f))
                return Moon.UserData.Create(new Obj(this, at, f));
            if (k == Kind.Text)
            {
                var b = new byte[512];
                int n = G.ReadSome(at, b, b.Length);
                if (n == 0)
                    throw new BadAddress(at);
                int end = Array.IndexOf(b, (byte)0, 0, n);
                return Moon.DynValue.NewString(Encoding.UTF8.GetString(b, 0, end < 0 ? n : end));
            }
            if (k == Kind.Pointer)
            {
                long to = G.ReadPtr(at);
                if (f == null)
                    return Moon.DynValue.NewNumber(to);
                to = S.Shapes?.Engine?.Plain(to) ?? to;
                if (to == 0)
                    return Moon.DynValue.Nil;
                var said = S.Shapes.Show(f, G.Read(at, G.PtrSize));
                if (said?.Length > 1 && said[0] == '"' && said[^1] == '"')
                    return Moon.DynValue.NewString(said[1..^1]);
                return Thing(S.Shapes.Engine?.Home(to) ?? to);
            }
            if (f?.Bit >= 0)
                return Moon.DynValue.NewBoolean(S.Shapes.Said(at, f) == "true");
            if (k == Kind.Bytes && S.Shapes?.Engine?.Said(at, f) is { } own)
                return own.Length > 1 && own[0] == '"' && own[^1] == '"' ? Moon.DynValue.NewString(own[1..^1]) : Answer(own);
            int size = Values.Size(k, G.PtrSize);
            if (size == 0)
                return Answer(S.Shapes.Show(f, G.Read(at, Math.Max(4, f?.Length ?? 4))));
            var v = Values.Number(k, G.Read(at, size));
            return Truth(f) ? Moon.DynValue.NewBoolean(v != 0) : Moon.DynValue.NewNumber(v);
        }
        Moon.DynValue Thing(long at) => at == 0 ? Moon.DynValue.Nil : Moon.UserData.Create(new Obj(this, at));
        void Put(long at, Kind k, Field f, Moon.DynValue v)
        {
            if ((f?.Bit >= 0 || k == Kind.Bytes && f is { Prop: not 0 }) && S.Shapes?.Spell(at, f, v.Type == Moon.DataType.Boolean ? v.Boolean ? "1" : "0" : Plain(v)) is { } l)
            {
                foreach (var (to, now) in l)
                    G.Write(to, now);
                return;
            }
            var s = v.Type == Moon.DataType.Boolean && k != Kind.Text ? v.Boolean ? "1" : "0" : Plain(v);
            if (k == Kind.Pointer && v.Type == Moon.DataType.Number)
                s = Hex((long)v.Number);
            if (k == Kind.Pointer && s == "null")
                s = "0";
            if (k is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 && v.Type == Moon.DataType.Number)
                s = ((long)Math.Round(v.Number)).ToString();
            var b = Values.Parse(k, s, G.PtrSize) ?? throw new ArgumentException($"{s} doesn't fit there: it is a {Word(k)}.");
            if (k == Kind.Text)
                b = b.Append((byte)0).ToArray();
            G.Write(at, b);
        }

        /// <summary>Runs a Lua script until it ends or is stopped. Null when all went well, otherwise what is wrong and where.</summary>
        public string Lua(string text, Action<string> print, CancellationToken stop, Action ready = null, Action<Proof> proof = null)
        {
            var l = new Moon.Script(Moon.CoreModules.Preset_SoftSandbox) { Options = { DebugPrint = print } };
            Moon.DynValue nil = Moon.DynValue.Nil;
            var token = stop;
            void Fn(string name, Func<Moon.CallbackArguments, Moon.DynValue> f) => l.Globals[name] = Moon.DynValue.NewCallback((c, a) => { token.ThrowIfCancellationRequested(); return Safe(() => f(a)); });
            Moon.DynValue Need(Moon.CallbackArguments a, int i, string what) => i < a.Count && a[i].IsNotNil() ? a[i] : throw new ArgumentException(what + " is missing.");
            string Opt(Moon.CallbackArguments a, int i) => i < a.Count && a[i].IsNotNil() ? a[i].CastToString() : null;
            (long at, Kind k, Field f) Spot(Moon.DynValue v, string type)
            {
                if (v.UserData?.Object is Obj o)
                    return (o.At, KindOf(type, Kind.Int32), null);
                if (v.Type == Moon.DataType.Number)
                    return ((long)v.Number, KindOf(type, Kind.Int32), null);
                var s = v.CastToString() ?? throw new ArgumentException("A place is an address, a name or a field.");
                var (at, f) = Place(s);
                if (type != null)
                    return (at, KindOf(type, Kind.Int32), null);
                var kept = f == null ? On(() => S.Kept.FirstOrDefault(k => k.Name == s)) : null;
                return (at, f?.Kind ?? kept?.Kind ?? Kind.Int32, f);
            }
            Fn("read", a => { var (at, k, f) = Spot(Need(a, 0, "The place"), Opt(a, 1)); return Got(at, k == Kind.Auto ? Kind.Int32 : k, f); });
            Fn("write", a => { var v = Need(a, 1, "The value"); var (at, k, f) = Spot(a[0], Opt(a, 2)); Put(at, k, f, v); return nil; });
            Fn("address", a => Moon.DynValue.NewNumber(Spot(Need(a, 0, "The place"), "int").at));
            Fn("hex", a => Moon.DynValue.NewString(Hex(Spot(Need(a, 0, "The number"), "int").at)));
            Fn("object", a => { var v = Need(a, 0, "The place"); if (v.Type == Moon.DataType.Number) return Thing((long)v.Number); if (v.UserData != null) return v; return Thing(Object(v.CastToString())); });
            Fn("objects", a => Moon.DynValue.NewTable(l, E.Instances(Class(Need(a, 0, "The class").CastToString()).Id, (int)(Opt(a, 1) is { } n ? double.Parse(n, CultureInfo.InvariantCulture) : 500)).Select(Thing).ToArray()));
            Fn("scan", a => { var m = Opt(a, 1) is { } n ? G.Mod(n) ?? throw new ArgumentException($"No module {n}.") : G.Main; return Moon.DynValue.NewTable(l, G.ScanAll(m, Need(a, 0, "The pattern").CastToString(), 1000).Select(x => Moon.DynValue.NewNumber(x)).ToArray()); });
            Fn("sleep", a => { stopWait(token, (int)Math.Clamp(Need(a, 0, "How many milliseconds").Number, 0, int.MaxValue)); return nil; });
            static void stopWait(CancellationToken t, int ms)
            {
                if (t.WaitHandle.WaitOne(ms))
                    throw new OperationCanceledException();
            }
            Fn("key", a => { var c = Keymap.Codes(Need(a, 0, "The key").CastToString()); if (c.Count == 0) throw new ArgumentException("There is no such key."); return Moon.DynValue.NewBoolean(G.Alive && On(() => c.All(S.Pressing))); });
            Fn("say", a => { var s = Plain(Need(a, 0, "The text")); On(() => S.Say(s)); return nil; });
            Fn("alive", a => Moon.DynValue.NewBoolean(S.Game?.Alive == true));
            var jobs = CheatWords(l, Fn);
            proof?.Invoke(jobs.Proof);
            var pc = new Moon.Table(l);
            l.Globals["pc"] = pc;
            foreach (var t in All.Where(t => t.Name != "lua"))
                pc[t.Name] = Moon.DynValue.NewCallback((c, a) =>
            {
                token.ThrowIfCancellationRequested();
                var with = new JsonObject();
                if (a.Count > 0 && a[0].Type == Moon.DataType.Table)
                    foreach (var p in a[0].Table.Pairs)
                        with[p.Key.CastToString()] = p.Value.Type == Moon.DataType.Table ? new JsonArray(p.Value.Table.Values.Select(x => (JsonNode)Plain(x)).ToArray()) : Plain(p.Value);
                var (said, bad) = Run(t.Name, with);
                return bad ? throw new Moon.ScriptRuntimeException(said) : Moon.DynValue.NewString(said);
            });
            pc["help"] = string.Join("\n", All.Where(t => t.Name != "lua").Select(t => $"pc.{t.Name}{{{string.Join(", ", t.Takes.Select(x => x.Name + "=" + (x.Must ? "" : "?")))}}}  {t.Says}"));
            // it hands control back every so often, so that one that never ends can still be stopped
            string Go(Moon.DynValue f)
            {
                try
                {
                    var co = l.CreateCoroutine(f).Coroutine;
                    co.AutoYieldCounter = 20000;
                    while (co.State != Moon.CoroutineState.Dead)
                    {
                        token.ThrowIfCancellationRequested();
                        co.Resume();
                    }
                    return null;
                }
                catch (Moon.InterpreterException e) { return Where(e); }
                catch (OperationCanceledException) { return null; }
                catch (Exception e) when (Known(e) || e is NullReferenceException or ObjectDisposedException) { return S.Game == null ? "The game was closed." : e.Message; }
            }
            Moon.DynValue main;
            try
            {
                l.DoString("function every(ms, f) while alive() do f() sleep(ms) end end");
                main = l.LoadString(text, null, "script");
            }
            catch (Moon.InterpreterException e) { return Where(e); }
            var wrong = Go(main);
            if (wrong == null && jobs.Any)
                wrong = Stay(jobs, stop, ready);
            jobs.End();
            if (l.Globals.Get("off") is { Type: Moon.DataType.Function } off && G_(out _))
            {
                using var last = new CancellationTokenSource(2000);
                token = last.Token;
                wrong ??= Go(off);
            }
            return wrong;
        }
        /// <summary>A script that made cheats stays on until it is switched off: its cheats are what it does.</summary>
        string Stay(Jobs jobs, CancellationToken stop, Action ready)
        {
            try
            {
                jobs.Tick();
                ready?.Invoke();
                do
                    jobs.Tick();
                while (!stop.WaitHandle.WaitOne(50) && G_(out _));
                return null;
            }
            catch (Exception e) when (Known(e)) { return S.Game == null || stop.IsCancellationRequested ? null : e.Message; }
        }
        bool G_(out Proc p)
        {
            p = S.Game;
            return p?.Alive == true;
        }
        static string Where(Moon.InterpreterException e)
        {
            var s = e.DecoratedMessage ?? e.Message;
            var m = Regex.Match(s, @"^\w+:\((\d+)[^)]*\):\s*(.*)$", RegexOptions.Singleline);
            return m.Success ? $"Line {m.Groups[1].Value}: {m.Groups[2].Value}" : s;
        }
        /// <summary>What is wrong with a script before it runs; null when nothing is.</summary>
        public static string LuaCheck(string text)
        {
            try
            {
                new Moon.Script(Moon.CoreModules.None).LoadString(text, null, "script");
                return null;
            }
            catch (Moon.InterpreterException e) { return Where(e); }
        }

        string LuaNow(Args a)
        {
            var o = new StringBuilder();
            int s = Math.Clamp(a.Int("seconds", 10), 1, 120);
            using var stop = new CancellationTokenSource(s * 1000);
            var bad = Lua(a.Must("text"), t => { if (o.Length < 60000) o.AppendLine(t); }, stop.Token);
            if (bad == null && stop.IsCancellationRequested)
                bad = $"Stopped after {s} seconds.";
            var said = o.ToString().TrimEnd();
            return bad == null ? said == "" ? "Done." : said : throw new InvalidOperationException((said == "" ? "" : said + "\n") + bad);
        }
    }
}
