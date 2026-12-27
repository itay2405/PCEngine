using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCEngine
{
    public class Row : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Set<T>(ref T f, T v, [CallerMemberName] string n = null)
        {
            if (EqualityComparer<T>.Default.Equals(f, v))
                return;
            f = v;
            Tell(n);
        }
        protected void Tell(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    /// <summary>A value the user keeps: read live, can be held in place, remembered per game.</summary>
    public class Kept : Row
    {
        readonly Session s; string name, value = "", place, group = ""; bool held; byte[] hold; DateTime sampled;
        /// <summary>The headings above it, joined. / Shown in hex. / Names for values: 3 is "Potion". / Keys that act on it. / While held: 0 exactly, 1 may rise, 2 may fall.</summary>
        public string Group
        {
            get => group; set
            {
                group = value ?? "";
                s.Regroup();
            }
        }
        public bool Hex; public List<string[]> Choices = new(); public List<Shortcut> Keys = new(); public int Slack; Coder code; /// <summary>How the game hides it, for 4-byte numbers.</summary>
        public Coder Code
        {
            get => code; set
            {
                code = Length == 4 ? value : null;
                Tell(nameof(Hint));
                s.Save();
            }
        }
        public double Number(byte[] b) => code != null ? code.Decode(BitConverter.ToInt32(b)) : Values.Number(Kind, b);
        int level; public int Level
        {
            get => level; set
            {
                level = value;
                Tell(nameof(Indent));
            }
        }
        public System.Windows.Thickness Indent => new(level * 12, 0, 0, 0); public string KeyText => string.Join(", ", Keys.Select(k => k.Text)); public void Keyed()
        {
            Tell(nameof(KeyText));
            Tell(nameof(Hint));
            s.Save();
        }
        internal string Show(byte[] b)
        {
            if (code != null)
                return code.Show(BitConverter.ToInt32(b));
            if (Hex && Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64)
                return "0x" + Convert.ToHexString(b.Reverse().ToArray()).TrimStart('0').PadLeft(1, '0');
            var t = Values.Show(Kind, b);
            return Choices.FirstOrDefault(c => c[0] == t)?[1] ?? t;
        }
        public Kept(Session s, string name, Address a, Kind k, int length)
        {
            this.s = s;
            this.name = name;
            Address = a;
            Kind = k;
            Length = length;
            place = a.ToString();
        }
        public Address Address; public readonly Kind Kind; public readonly int Length; public long At
        {
            get; private set;
        }
        public List<double> History { get; } = new();
        public string Name
        {
            get => name; set
            {
                Set(ref name, string.IsNullOrWhiteSpace(value) ? "Unnamed" : value.Trim());
                s.Save();
            }
        }
        public string Place
        {
            get => place; private set => Set(ref place, value);
        }
        public string Shown => value;
        public bool Lost
        {
            get; private set;
        } /// <summary>What finds it again after an update of the game.</summary>
        public Anchor Anchor; bool stale; public bool Stale
        {
            get => stale; set
            {
                stale = value;
                Tell(nameof(Hint));
                Tell(nameof(Tone));
            }
        }
        public List<(double t, double v)> Track { get; } = new();
        public bool Stable => Address.Stable;
        public string Hint => (stale ? "The game was updated since this was saved, so this may be another value now. Find it again.\n" : "") + (Lost ? "This address is gone: the game moved the value. Find it again, then use Find paths to get an address that survives." : Stable ? "Survives a restart: " + place : "Works until the game restarts or moves it. Right-click and choose Find paths for one that lasts.") + (code == null ? "" : "\nStored scrambled: " + code) + string.Concat(Keys.Select(k => "\n" + k.Says));
        public Brush Tone => Ui.Brush(Lost || stale ? "Faint" : Kind is Kind.Float or Kind.Double ? "DReal" : Kind is Kind.Text or Kind.Bytes ? "DText" : "DNumber");
        /// <summary>What the box shows; typing here writes to the game.</summary>
        public string Value
        {
            get => value; set
            {
                if (!s.Write(this, Choices.FirstOrDefault(c => c[1].Equals(value.Trim(), StringComparison.OrdinalIgnoreCase))?[0] ?? value))
                    Tell(nameof(Value));
            }
        }
        public bool Held
        {
            get => held; set
            {
                if (value && (s.Game == null || !s.Game.TryRead(At, Length, out hold)))
                    value = false;
                Set(ref held, value);
            }
        }
        public void Wrote(byte[] b)
        {
            if (held)
                hold = b;
        }
        public void MoveTo(Address a)
        {
            if (a.Module != Address.Module || a.Offset != Address.Offset)
                Anchor = null;
            stale = false;
            Address = a;
            Place = a.ToString();
            Tell(nameof(Hint));
            Tell(nameof(Stable));
            s.Save();
            if (s.Game != null)
                Tick(s.Game);
        }

        public void Tick(Proc p)
        {
            At = p == null ? 0 : Address.Resolve(p);
            byte[] b = null;
            bool lost = At == 0 || !p.TryRead(At, Length, out b);
            if (lost != Lost)
            {
                Lost = lost;
                Tell(nameof(Lost));
                Tell(nameof(Hint));
                Tell(nameof(Tone));
                if (lost)
                    Set(ref held, false, nameof(Held));
            }
            if (lost)
            {
                if (Track.Count > 0 && !double.IsNaN(Track[^1].v))
                    Track.Add((Session.Clock, double.NaN));
                Set(ref value, "gone", nameof(Value));
                return;
            }
            if (held && Slack != 0 && Number(b) is var now && Number(hold) is var kept && (Slack == 1 ? now > kept : now < kept))
                hold = b;
            if (held && !b.AsSpan().SequenceEqual(hold))
            {
                try
                {
                    p.Write(At, hold);
                    b = hold;
                }
                catch (BadAddress) { return; }
            }
            Set(ref value, Show(b), nameof(Value));
            if (Number(b) is var exact && double.IsFinite(exact) && (Track.Count == 0 || Track[^1].v != exact))
            {
                Track.Add((Session.Clock, exact));
                if (Track.Count > 40000)
                    Track.RemoveRange(0, 10000);
            }
            if ((DateTime.UtcNow - sampled).TotalMilliseconds < 95)
                return;
            sampled = DateTime.UtcNow;
            var d = Number(b);
            if (double.IsFinite(d))
            {
                History.Add(d);
                if (History.Count > 240)
                    History.RemoveAt(0);
                Tell(nameof(History));
            }
        }
    }

    /// <summary>One game being looked at, and everything the user found in it.</summary>
    public partial class Session
    {
        public Proc Game
        {
            get; private set;
        }
        public Shapes Shapes
        {
            get; private set;
        }
        public Scanner Scanner
        {
            get; private set;
        }
        public Debugger Debugger
        {
            get; private set;
        }
        public string Title => Game == null ? null : Names.TryGetValue(Game.Name, out var n) ? n : Game.Name;
        static readonly Dictionary<string, string> Names = new() { ["Practice64"] = "Practice game", ["Practice32"] = "Practice game (32-bit)" };
        public string EngineNote
        {
            get; private set;
        }
        public ObservableCollection<Kept> Kept { get; } = new();
        /// <summary>Code the user turned off, with what was there.</summary>
        public ObservableCollection<Change> Changes { get; } = new();
        public event Action Opened, Closed, EngineReady, Tick, Paused;
        public event Action<string> Said, Quit;
        readonly DispatcherTimer timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) }; bool loading; readonly Dispatcher ui = Dispatcher.CurrentDispatcher; internal Dispatcher Ui => ui;

        public class Change
        {
            public string Name
            {
                get; set;
            } /* the function it changes from its start, when the engine named one */
            public GameMethod Method; /* where the changed code counts how often it ran; 0 when it had no room for that */ public long Runs; public long At; public int Length; public Patch Patch; public string Place
            {
                get; set;
            }
        }

        public Session()
        {
            timer.Tick += (s, e) => Beat();
            timer.Start();
        }
        public void Say(string s) => Said?.Invoke(s);

        void Beat()
        {
            if (Game != null && !Game.Alive)
            {
                string t = Title, n = Game.Name;
                Close();
                Say(t + " closed.");
                Quit?.Invoke(n);
                return;
            }
            foreach (var k in Kept)
                k.Tick(Game);
            if (Game != null)
                Pressed();
            Follow();
            SavePage(false);
            Measure();
            if (Game != null)
                Tick?.Invoke();
        }

        public void Open(System.Diagnostics.Process process)
        {
            var p = Proc.Open(process);
            Begin(p);
        }
        /// <summary>A program or library from disk. It isn't run; names given to it are there again in the running game.</summary>
        public void OpenFile(string path)
        {
            var p = new Proc(new Still(path));
            Begin(p);
            if (p.File_.Managed)
                Say("This is a .NET file. Its real code is made while the game runs, so open the running game for that.");
        }
        void Begin(Proc p)
        {
            Close();
            if (p.File_ == null && (Journal.Heal(p) is var healed && healed > 0))
                Say($"Put back {healed} change{(healed == 1 ? "" : "s")} an earlier PCEngine had left in this game.");
            Game = p;
            Scanner = new Scanner(p);
            Own = LoadNames();
            Shapes = new Shapes(p, null, Own);
            StartNames();
            p.Lookup = n => n.StartsWith('@') ? Tools.Road(n[1..]) : Symbols?.Value(n);
            EngineNote = "Reading the engine\u2026";
            Load();
            FindMoved();
            LoadScripts();
            Opened?.Invoke();
            ReadEngine(p, false);
        }
        /// <summary>A game that has only just started may not have loaded its engine yet, so for its first two minutes a plain C++ answer is asked again whenever more files were loaded.</summary>
        void ReadEngine(Proc p, bool again)
        {
            int files = p.Modules().Count;
            Task.Run(() => { var l = Engines.All(p, out var why); return (l, why); }).ContinueWith(t => ui.BeginInvoke(() =>
            {
                if (Game != p)
                    return;
                bool plain = t.IsFaulted || t.Result.l.All(e => e is CppView);
                if (plain && p.File_ == null)
                    LookAgain(p, files);
                if (plain && again)
                    return;
                EngineNote = t.IsFaulted ? "The engine couldn't be read." : t.Result.l.FirstOrDefault()?.Title ?? t.Result.why;
                if (t.IsFaulted)
                    Log.Write(t.Exception.ToString());
                if (OsirisView.Waits(p) && (t.IsFaulted || !t.Result.l.Any(v => v is OsirisView)))
                    AwaitStory(p);
                if (!t.IsFaulted && t.Result.l.Count > 0)
                {
                    Views = t.Result.l;
                    Use(Views[0]);
                    return;
                }
                ReadCalls();
                EngineReady?.Invoke();
            }));
        }
        /// <summary>Larian's games load their story with a save, so before that there is only the engine to look at.</summary>
        async void AwaitStory(Proc p)
        {
            Say("This game's story can be read once a save is loaded. It opens here by itself then.");
            try
            {
                while (Game == p && p.Alive)
                {
                    await Task.Delay(3000);
                    if (Game == p && await Task.Run(() => { try { return OsirisView.For(p) != null; } catch (NotSupportedException) { return false; } }))
                    {
                        Say("A save is loaded: its story can be read now.");
                        ReadEngine(p, true);
                        return;
                    }
                }
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress or ObjectDisposedException) { Log.Write("story not looked for again: " + e.Message); }
        }
        async void LookAgain(Proc p, int files)
        {
            try
            {
                while (Game == p && p.Alive && DateTime.Now - p.Process.StartTime < TimeSpan.FromMinutes(2))
                {
                    await Task.Delay(1500);
                    if (Game == p && await Task.Run(() => p.Alive ? p.Modules().Count : files) != files)
                    {
                        ReadEngine(p, true);
                        return;
                    }
                }
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress or ObjectDisposedException) { Log.Write("engine not looked for again: " + e.Message); }
        }
        /// <summary>What can read this game: usually one engine, two when a C++ or Unity game also runs scripts. And looking through another of them.</summary>
        public IReadOnlyList<IEngine> Views { get; private set; } = Array.Empty<IEngine>();
        /// <summary>What speaks the game's own script language, whichever view is open.</summary>
        public IEngine Speaker => Shapes?.Engine?.Tongue != null ? Shapes.Engine : Views.FirstOrDefault(v => v.Tongue != null);
        public void Use(IEngine e)
        {
            if (e is CppView c)
                c.Said = Own.Names;
            EngineNote = e.Title;
            Shapes = new Shapes(Game, e, Own);
            ReadCalls();
            EngineReady?.Invoke();
            Settle();
        }

        public void Close()
        {
            if (Game == null)
                return;
            Save();
            SavePage(true);
            StopClock();
            HuntEnd();
            ForgetWrites();
            ForgetUsage();
            Checks.Clear();
            ForgetCamera();
            Debugger?.Dispose();
            Debugger = null;
            foreach (var x in Scripts)
                if (x.Lua)
                    x.On = false;
            foreach (var a in Leaving.ToList())
                if (Game.Alive)
                    a();
            Leaving.Clear();
            foreach (var c in Changes)
                if (Game.Alive)
                    try
                    {
                        c.Patch.Undo();
                    }
                    catch (BadAddress e) { Log.Write("undo: " + e.Message); }
            Changes.Clear();
            EndNames();
            Scanner.Dispose();
            Game.Dispose();
            Game = null;
            Shapes = null;
            Views = Array.Empty<IEngine>();
            loading = true;
            Kept.Clear();
            loading = false;
            LoadScripts();
            Closed?.Invoke();
        }

        /// <summary>What still has to be put back in the game when PCEngine lets go of it.</summary>
        public readonly List<Action> Leaving = new();
        public Debugger Debug()
        {
            if (Debugger?.Attached == true)
                return Debugger;
            Debugger = new Debugger(Game) { Names = Symbols };
            Debugger.Changed += () => ui.BeginInvoke(() => Paused?.Invoke());
            return Debugger;
        }
        public void StopDebug()
        {
            Debugger?.Dispose();
            Debugger = null;
            Paused?.Invoke();
        }

        public Kept Keep(long at, Kind k, int length = 0, string name = null, Address by = null)
        {
            if (k == Kind.Auto)
                k = Kind.Int32;
            var a = by ?? Address.Of(Game, at);
            var have = Kept.FirstOrDefault(x => x.Address.ToString() == a.ToString() && x.Kind == k);
            if (have != null)
            {
                Say("Already in your list as " + have.Name + ".");
                return have;
            }
            var x2 = new Kept(this, name ?? "Value " + (Kept.Count + 1), a, k, length > 0 ? length : Math.Max(1, Values.Size(k, Game.PtrSize)));
            Kept.Add(x2);
            x2.Tick(Game);
            Save();
            if (by == null && !a.Stable)
                Lasting(x2, at);
            return x2;
        }
        /// <summary>What was kept before the engine was known or its code was read is looked at again.</summary>
        void Settle()
        {
            if (Game != null)
                foreach (var k in Kept.Where(k => !k.Stable && k.At != 0).ToList())
                    Lasting(k, k.At);
        }
        /// <summary>What hangs from the player is found again after a restart, so it gets that address instead of a bare one. Looking takes a moment, so it is done aside.</summary>
        void Lasting(Kept k, long at)
        {
            if (Shapes?.Engine is not (CppView or UnrealView or UnityView or NetView or ReView or GodotView or LuaView or JsView))
                return;
            var (g, looks) = (Game, Shapes);
            Task.Run(() => { try { return looks.Engine is CppView e ? e.Owner(at)?.Way : looks.Engine is UnrealView ? Belongings.Of(looks, g)?.At(at)?.Way : Ways.To(looks, g, at) ?? Ways.Follow(looks, g, at); } catch (Exception x) when (x is BadAddress or InvalidOperationException or TimeoutException or NotSupportedException) { return null; } }).ContinueWith(t => { if (t.Result is { } way) ui.BeginInvoke(() => { if (Game == g && Kept.Contains(k) && !k.Stable && k.At == at && way.Resolve(g) == at) k.MoveTo(way); }); });
        }
        public void Drop(Kept k)
        {
            Kept.Remove(k);
            Save();
        }

        public bool Write(Kept k, string text)
        {
            if (k.Code != null)
            {
                if (!double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v))
                {
                    Say($"\"{text}\" isn't a number.");
                    return false;
                }
                return Put(k.At, k.Code.Encode(v), k);
            }
            if (!Write(k.At, k.Kind, text, k.Length, out var b))
                return false;
            k.Wrote(b);
            return true;
        }
        public bool Put(long at, int raw, Kept k = null)
        {
            if (Game == null || at == 0)
                return false;
            try
            {
                Put(at, BitConverter.GetBytes(raw));
                k?.Wrote(BitConverter.GetBytes(raw));
                return true;
            }
            catch (BadAddress e) { Say(e.Message); return false; }
        }
        public bool Write(long at, Kind kind, string text, int length, out byte[] b)
        {
            b = Values.Parse(kind, text, Game?.PtrSize ?? 8);
            if (Game == null || at == 0)
                return false;
            if (b == null)
            {
                Say($"\"{text}\" isn't a value of this type ({Values.Name(kind)}).");
                return false;
            }
            if (kind is Kind.Text or Kind.Bytes)
            {
                bool wide = kind == Kind.Text && Game.TryRead(at, length, out var there) && Values.Wide(there);
                if (wide)
                    b = System.Text.Encoding.Unicode.GetBytes(text.Trim());
                if (b.Length > length)
                {
                    Say(kind == Kind.Text ? $"Only {(wide ? length / 2 : length)} letters fit here." : $"Only {length} bytes fit here.");
                    return false;
                }
                if (kind == Kind.Text)
                    Array.Resize(ref b, length);
            }
            try
            {
                Put(at, b);
                return true;
            }
            catch (BadAddress e) { Say(e.Message); return false; }
        }

        /// <summary>Replaces an instruction with "do nothing" bytes until it is put back (or PCEngine lets go of the game).</summary>
        public void TurnOff(long at, int length, string name)
        {
            Replace(at, Enumerable.Repeat((byte)0x90, length).ToArray(), name);
        }
        /// <summary>Puts other bytes over the game's code, remembering what was there.</summary>
        public void Replace(long at, byte[] now, string name)
        {
            if (Changes.FirstOrDefault(c => at < c.At + c.Length && c.At < at + now.Length) is { } old)
                PutBack(old);
            var x = new Patch(Game, at, now);
            x.Apply();
            var c = new Change { At = at, Length = now.Length, Name = name, Patch = x, Place = Shapes.Place(at) ?? at.ToString("X") };
            Changes.Add(c);
            undo.Push(new(at, null, null)
            {
                Code = c
            });
            redo.Clear();
        }
        public void PutBack(Change c)
        {
            try
            {
                c.Patch.Undo();
            }
            catch (BadAddress e) { Say(e.Message); }
            Changes.Remove(c);
        }

        /// <summary>The bytes that load an answer into where functions of its type leave theirs. Null when they were made, otherwise why not.</summary>
        public static string Answers(Proc g, GameMethod m, string value, out List<byte> o)
        {
            o = new();
            if (value == null)
                return null;
            bool x64 = g.Is64, yes = m.Returns == "System.Boolean";
            var kind = yes ? Kind.Byte : m.Gives;
            if (yes)
                value = Values.Yes(value) switch
                {
                    true => "1",
                    false => "0",
                    _ => "?"
                };
            if (kind is not (Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.Float or Kind.Double))
                return $"{m.Name} doesn't answer a number or yes/no.";
            var b = Values.Parse(kind, value, g.PtrSize);
            if (b == null)
                return yes ? "Type yes or no." : $"That isn't a {m.Result.Split(' ')[^1]}.";
            if (yes)
            {
                o.AddRange(new byte[] { 0xB0, b[0] });
                return null;
            }
            if (b.All(x => x == 0) && (x64 || kind is not (Kind.Float or Kind.Double or Kind.Int64)))
            {
                o.AddRange(kind is Kind.Float or Kind.Double ? new byte[] { 0x0F, 0x57, 0xC0 } : new byte[] { 0x31, 0xC0 });
                return null;
            }
            if (kind == Kind.Double && x64)
            {
                o.AddRange(new byte[] { 0x48, 0xB8 });
                o.AddRange(b);
                o.AddRange(new byte[] { 0x66, 0x48, 0x0F, 0x6E, 0xC0 });
            }
            else if (kind is Kind.Double or Kind.Int64 && !x64)
                return "Not in 32-bit games.";
            else if (kind == Kind.Int64)
            {
                o.AddRange(new byte[] { 0x48, 0xB8 });
                o.AddRange(b);
            }
            else
            {
                var four = new byte[4];
                b.CopyTo(four, 0);
                if (kind == Kind.Float && !x64)
                {
                    o.Add(0x68);
                    o.AddRange(four);
                    o.AddRange(new byte[] { 0xD9, 0x04, 0x24, 0x83, 0xC4, 0x04 });
                }
                else
                {
                    o.Add(0xB8);
                    o.AddRange(four);
                    if (kind == Kind.Float)
                        o.AddRange(new byte[] { 0x66, 0x0F, 0x6E, 0xC0 });
                }
            }
            return null;
        }
        /// <summary>The same for a function nobody told anything about: what it answers follows from what is typed. 5 is a whole number, 5.0 is a decimal number, yes is yes.</summary>
        public string Always(long at, string value)
        {
            value = value?.Trim();
            var c = System.Globalization.CultureInfo.InvariantCulture;
            bool yes = value != null && Values.Yes(value) != null && !char.IsDigit(value[0]), real = !yes && value?.Contains('.') == true;
            var (type, kind) = yes ? ("System.Boolean", Kind.Byte) : real ? ("System.Single", Kind.Float) : long.TryParse(value, c, out var n) && n is < int.MinValue or > uint.MaxValue ? ("System.Int64", Kind.Int64) : ("System.Int32", Kind.Int32);
            return Always(new GameMethod { Name = Short(at), Owner = ModuleAt(at)?.Name ?? "Code", Returns = value == null ? "System.Void" : type, Gives = kind, Bare = true }, at, value);
        }
        /// <summary>What a function takes and gives, read out of its code; for NativeCall. Takes a moment, so not on the window's thread.</summary>
        public static NativeCall.Shape ShapeOf(Proc g, Analysis a, long at, Known known) => NativeCall.Of(Pseudo.Of(g, a, at, known));
        /// <summary>Replaces the start of a function with "answer this and leave"; no value: only leave. Null when it was done, otherwise why not.</summary>
        public string Always(GameMethod m, long at, string value)
        {
            var g = Game;
            if (Answers(g, m, value, out var o) is { } bad)
                return bad;
            if (m.Wrapper)
                return m.Name + " is built into the code that unpacks calls to it, so cutting it short would confuse the game. Hook it, or change what it reads.";
            // 32-bit functions often take their own values off the stack, and the new end has to do the same
            var end = g.Is64 ? default : Code.Decode(g, at, 20000, (int)Math.Max(0, Code.Function(g, at).end - at)).FirstOrDefault(i => i.Mnemonic == Iced.Intel.Mnemonic.Ret);
            if (!g.Is64 && end.Length == 0)
                return "This function has no end of its own that could be copied, so it can't be cut short safely. Change it where it's called.";
            if (end.Length > 1)
                o.AddRange(new byte[] { 0xC2, (byte)end.Immediate16, (byte)(end.Immediate16 >> 8) });
            else
                o.Add(0xC3);
            if (Calls.TryGetValue(at, out var n) && n.StartsWith("Shared"))
                return $"{n[6..n.IndexOf('_')]} functions share this code, so changing it would change them all.";
            var f = Code.Function(g, at);
            long room = f.end - at;
            if (room < o.Count && g.TryRead(f.end, 16, out var rest))
                room += rest.TakeWhile(x => x == 0xCC).Count(); /* nothing runs between two functions */
            if (room < o.Count)
                return $"This function is only {f.end - at} bytes, too small for that. Change it where it's called.";
            // one more instruction, when there is room: it counts, so one can see whether the game ever comes by
            long count = 0;
            if (room >= o.Count + 6)
                try
                {
                    count = g.Alloc(0x1000, at, true);
                    long far = g.Is64 ? count - at - 6 : count;
                    if (g.Is64 && far != (int)far)
                        count = 0;
                    else
                        o.InsertRange(0, new byte[] { 0xFF, 0x05 }.Concat(BitConverter.GetBytes((int)far)));
                }
                catch (System.ComponentModel.Win32Exception) { count = 0; }
            try
            {
                Replace(at, o.ToArray(), m.Owner + "." + m.Name + (value == null ? " does nothing" : " always answers " + value));
                Changes[^1].Method = m;
                Changes[^1].Runs = count;
                return null;
            }
            catch (Exception e) when (e is BadAddress or InvalidOperationException) { return e.Message; }
        }

        // ---- groups, shortcut keys, tables ----

        public event Action Grouped; internal void Regroup()
        {
            if (loading || reading)
                return;
            Save();
            SaveScripts();
            Grouped?.Invoke();
        }
        /// <summary>Whether a key is down (or was tapped since the last look) while the game is in front. Tests put their own here.</summary>
        public Func<int, bool> Down; public bool Pressing(int k) => Down?.Invoke(k) ?? (Game != null && InFront(k)); AiTools tools; /// <summary>What scripts work with; the same things an AI has.</summary>
        public AiTools Tools => tools ??= new(this); bool InFront(int k)
        {
            int st = N.GetAsyncKeyState(k);
            N.GetWindowThreadProcessId(N.GetForegroundWindow(), out var pid);
            return pid == Game.Process?.Id && (st & (Shortcut.IsModifier(k) ? 0x8000 : 0x8001)) != 0;
        }
        void Pressed()
        {
            var down = Down ?? InFront;
            HotKeys(down);
            if (Game == null)
                return;
            void Look(List<Shortcut> keys, Action<Shortcut> act)
            {
                foreach (var k in keys)
                {
                    bool now = k.Keys.Count > 0;
                    foreach (var q in k.Keys)
                        now &= down(q);
                    if (now && !k.Was)
                        act(k);
                    k.Was = now;
                }
            }
            foreach (var x in Kept.ToList())
                if (x.Keys.Count > 0)
                    Look(x.Keys, k => Do(x, k));
            foreach (var x in Scripts.ToList())
                if (x.Keys.Count > 0)
                    Look(x.Keys, k => { bool on = k.Do == Press.Toggle ? !x.On : k.Do == Press.On; if (x.On != on) x.On = on; });
        }
        void Do(Kept x, Shortcut k)
        {
            if (k.Do <= Press.Off)
            {
                x.Held = k.Do == Press.Toggle ? !x.Held : k.Do == Press.On;
                return;
            }
            if (k.Do == Press.Set)
            {
                x.Value = k.By;
                return;
            }
            if (!Game.TryRead(x.At, x.Length, out var b) || x.Number(b) is var was && !double.IsFinite(was) || !double.TryParse(k.By, System.Globalization.CultureInfo.InvariantCulture, out var by))
                return;
            double to = was + (k.Do == Press.Add ? by : -by);
            Write(x, x.Code != null || x.Kind is Kind.Float or Kind.Double ? to.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : ((long)to).ToString());
        }
        public List<Entry> Entries() => Scripts.Where(x => !x.Lua).Select(x => new Entry { Name = x.Name, Group = x.Group, Script = x.Text, Keys = x.Keys }).Concat(Kept.Select(k => new Entry { Name = k.Name, Group = k.Group, Kind = k.Kind, Length = k.Length, Address = /* only PCEngine can follow names */ k.Address.Named ? new Address { Offset = k.At } : k.Address, Hex = k.Hex, Choices = k.Choices, Keys = k.Keys })).ToList();
        /// <summary>Adds a Cheat Engine table's values and scripts to the list. Returns what couldn't be carried over.</summary>
        public (int values, int scripts, List<string> notes) Import(string xml)
        {
            var (l, notes) = CheatTable.Read(xml);
            int v = 0, s = 0;
            loading = reading = true;
            try
            {
                foreach (var e in l)
                    if (e.Script != null)
                    {
                        Scripts.Add(new SavedScript(this, e.Name, e.Script) { Group = e.Group, Keys = e.Keys });
                        s++;
                    }
                    else
                    {
                        Kept.Add(new Kept(this, e.Name, e.Address, e.Kind, e.Length > 0 ? e.Length : Math.Max(1, Values.Size(e.Kind, Game.PtrSize))) { Group = e.Group, Hex = e.Hex, Choices = e.Choices, Keys = e.Keys });
                        v++;
                    }
            }
            finally { loading = reading = false; }
            Regroup();
            return (v, s, notes);
        }

        // ---- remembered per game ----

        public class Saved
        {
            public string Name
            {
                get; set;
            }
            public string Address
            {
                get; set;
            }
            public Kind Kind
            {
                get; set;
            }
            public int Length
            {
                get; set;
            }
            public string Group
            {
                get; set;
            }
            public bool Hex
            {
                get; set;
            }
            public int Slack
            {
                get; set;
            }
            public string Code
            {
                get; set;
            }
            public Anchor Anchor
            {
                get; set;
            }
            public List<string[]> Choices
            {
                get; set;
            }
            public List<Shortcut> Keys
            {
                get; set;
            }
        }
        public static string Folder => Path.Combine(Log.Folder, "games");
        string FileOf => Path.Combine(Folder, Game.Name + ".json");

        void Load()
        {
            loading = true;
            Kept.Clear();
            try
            {
                if (File.Exists(FileOf))
                    foreach (var x in JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(FileOf)))
                        if (Address.Parse(x.Address, true) is { } a && x.Length is > 0 and <= 4096)
                            Kept.Add(new Kept(this, x.Name, a, x.Kind, x.Length) { Hex = x.Hex, Slack = x.Slack, Code = Coder.Parse(x.Code), Choices = x.Choices ?? new(), Keys = x.Keys ?? new(), Group = x.Group, Anchor = x.Anchor });
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("saved values unreadable: " + e.Message); try { File.Copy(FileOf, FileOf + ".bad", true); } catch (IOException) { } Say("The saved list for this game couldn't be read. A copy was kept next to it."); }
            loading = false;
        }
        string NamesFile => Path.Combine(Folder, Game.Name + ".fields.json");
        /// <summary>The structures of this game as the user worked them out.</summary>
        public Layouts Own { get; private set; } = new();
        Layouts LoadNames()
        {
            var o = new Layouts();
            try
            {
                if (File.Exists(NamesFile))
                    o.Names.AddRange(JsonSerializer.Deserialize<List<Named>>(File.ReadAllText(NamesFile)).Where(f => f?.Class != null && f.Name != null && f.Offset >= 0 && f.Length is >= 0 and <= 0x10000));
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("field names unreadable: " + e.Message); try { File.Copy(NamesFile, NamesFile + ".bad", true); } catch (IOException) { } Say("Your field names for this game couldn't be read. A copy was kept next to them."); }
            return o;
        }
        /// <summary>Remembers what the user said about a field; null forgets it. Memory without a class name gets a structure name of its own, which is returned.</summary>
        public string NameField(long obj, int offset, Named n)
        {
            if (Shapes == null)
                return null;
            string cls;
            if (Shapes.Engine is CppView c && c.ClassAt(obj) is var id and not 0)
            {
                c.Name(id, offset, n);
                cls = Shapes.ObjectName(obj);
            }
            else
            {
                cls = Shapes.ObjectName(obj);
                if (cls == null)
                    Own.Given[obj] = cls = Own.Fresh();
                Own.Set(cls, offset, n);
            }
            SaveNames();
            return cls;
        }
        public void SaveNames()
        {
            try
            {
                Disk.Save(NamesFile, JsonSerializer.Serialize(Own.Names, new JsonSerializerOptions { WriteIndented = true }));
                FieldsChanged?.Invoke();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("names not saved: " + e.Message); Say("The name couldn't be saved: " + e.Message); }
        }
        /// <summary>Only addresses that survive a restart are worth remembering.</summary>
        static readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew(); /// <summary>Seconds on the clock that graphs are drawn against.</summary>
        public static double Clock => since.Elapsed.TotalSeconds;
        public void Save()
        {
            if (loading || Game == null)
                return;
            AnchorSoon();
            try
            {
                Disk.Save(FileOf, JsonSerializer.Serialize(Kept.Where(k => k.Stable).Select(k => new Saved { Name = k.Name, Address = k.Address.ToString(), Kind = k.Kind, Length = k.Length, Group = k.Group, Hex = k.Hex, Slack = k.Slack, Code = k.Code?.ToString(), Anchor = k.Anchor, Choices = k.Choices.Count > 0 ? k.Choices : null, Keys = k.Keys.Count > 0 ? k.Keys : null }), new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("not saved: " + e.Message); Say("Your list couldn't be saved: " + e.Message); }
        }
    }
}
