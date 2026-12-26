using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    public partial class Session
    {
        /// <summary>A field got a name, a kind or a target.</summary>
        public event Action FieldsChanged; Dictionary<string, long> byName; object byNameOf;
        long ClassNamed(string n)
        {
            if (Shapes?.Engine is not { } e)
                return 0;
            if (byNameOf != e)
            {
                var d = new Dictionary<string, long>();
                foreach (var c in e.Classes())
                    if (c.Name != null)
                        d.TryAdd(c.Name, c.Id);
                byName = d;
                byNameOf = e;
            }
            return byName.GetValueOrDefault(n);
        }
        public Field FieldOf(string cls, int offset)
        {
            if (cls == null || Shapes == null)
                return null;
            if (ClassNamed(cls) is var id and not 0 && Shapes.Engine.Get(id)?.Fields?.FirstOrDefault(f => !f.Static && f.Via == 0 && f.Offset == offset) is { } f1)
                return f1;
            return Own.Of(cls).FirstOrDefault(n => n.Offset == offset)?.ToField(cls);
        }
        /// <summary>The field at an offset, or the part of a structure that lies there: "Place.y".</summary>
        (string name, Field f)? PartOf(string cls, int off, int size, int deep = 0)
        {
            var f = FieldOf(cls, off);
            if (Shapes?.Engine is not { } e || cls == null || ClassNamed(cls) is not (var id and not 0) || Own.Of(cls).Any(n => n.Offset == off))
                return f == null ? null : (f.Name, f);
            if (deep < 4 && e.Get(id)?.Fields?.Where(x => !x.Static && x.Via == 0 && x.Offset <= off).MaxBy(x => x.Offset) is { Kind: Kind.Auto, Type: not null } s && ClassNamed(s.Type) is var inner and not 0 && e.Get(inner)?.Fields?.Where(x => !x.Static).ToList() is { Count: > 0 } parts)
            {   // some runtimes count a structure's own offsets as if it stood alone, with an object's two pointers in front
                int from = parts.Min(x => x.Offset);
                if (!e.Sharp || from != 2 * Game.PtrSize)
                    from = 0;
                int at = off - s.Offset + from;
                if (!(at == from && parts.Count > 1 && size > Math.Max(4, parts.Select(x => x.Offset).OrderBy(x => x).Skip(1).First() - from)) && PartOf(s.Type, at, size, deep + 1) is { } p)
                    return (s.Name + "." + p.name, p.f);
            }
            return f == null ? null : (f.Name, f);
        }
        /// <summary>Describes a field of a class by the class's name, without needing an object of it.</summary>
        public Field FieldNamed(string cls, string name) => cls == null ? null : Own.Of(cls).FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase))?.ToField(cls);
        public void NameFieldOf(string cls, int offset, Named n)
        {
            if (Shapes?.Engine is CppView c && ClassNamed(cls) is var id and not 0)
                c.Name(id, offset, n);
            else
                Own.Set(cls, offset, n);
            SaveNames();
        }

        /// <summary>What the user called a function's variables, and what they said those are.</summary>
        public string Var(long f, string v) => notes.TryGetValue(f, out var n) && n.Vars != null ? n.Vars.GetValueOrDefault(v) : null; public string VarType(long f, string v) => notes.TryGetValue(f, out var n) && n.Types != null ? n.Types.GetValueOrDefault(v) : null; public string TypeAt(long at) => notes.GetValueOrDefault(at)?.Type;
        public void SetVar(long f, string v, string name)
        {
            var n = NoteAt(f);
            (n.Vars ??= new())[v] = name;
            if (string.IsNullOrWhiteSpace(name))
                n.Vars.Remove(v);
            if (n.Vars.Count == 0)
                n.Vars = null;
            Tidy(f);
        }
        public void SetVarType(long f, string v, string cls)
        {
            var n = NoteAt(f);
            (n.Types ??= new())[v] = cls;
            if (string.IsNullOrWhiteSpace(cls))
                n.Types.Remove(v);
            if (n.Types.Count == 0)
                n.Types = null;
            Tidy(f);
        }
        public void SetTypeAt(long at, string cls)
        {
            NoteAt(at).Type = string.IsNullOrWhiteSpace(cls) ? null : cls.Trim();
            Tidy(at);
        }

        /// <summary>Everything the pseudocode can call by name, copied, so it can be written in the background while the user goes on.</summary>
        public Known Known(long start)
        {
            var own = notes.Where(n => n.Value.Name != null).ToDictionary(n => n.Key, n => n.Value.Name);
            var types = notes.Where(n => n.Value.Type != null).ToDictionary(n => n.Key, n => n.Value.Type);
            foreach (var (n, at) in Symbols.Own)
                own.TryAdd(at, n);
            var all = Studies.ToArray();
            var p = Game;
            var sh = Shapes;
            var me = notes.GetValueOrDefault(start);
            var vars = me?.Vars == null ? null : new Dictionary<string, string>(me.Vars);
            var kinds = me?.Types == null ? null : new Dictionary<string, string>(me.Types);
            ClassNamed("");
            var calls = this.calls;
            var en = sh.Engine;
            var sign = Quiet(() => en?.MethodAt(start));
            var takes = sign == null ? null : Places(sign);
            string Target(Field f) => f.Target ?? (f.Kind == Kind.Pointer && f.Type != null && Generic(f.Type) is { } ge && ClassNamed(ge) != 0 ? ge : null) ?? (f.Kind == Kind.Pointer && f.Type != null ? ClassNamed(f.Type) != 0 ? f.Type : byName.ContainsKey(f.Type[(f.Type.LastIndexOf('.') + 1)..]) ? f.Type[(f.Type.LastIndexOf('.') + 1)..] : null : null);
            return new Known
            {
                Hints = Prefs.Now.Hints,
                Brought = sign == null || Sizes(sign) is not { } mine ? null : mine.Take(4).Select((x, i) => x.Item2 ? 1 << 16 + i : 1 << i).Sum() + (en.Title == "Unity, IL2CPP" && mine.Count < 4 ? 1 << mine.Count : 0),
                Takes = takes,
                Answer = at => Quiet(() => en?.MethodAt(at)) is { Gives: Kind.Pointer } am ? Target(new Field { Kind = Kind.Pointer, Type = am.Returns }) : null,
                Word = (c, off, v, size) => Quiet(() => PartOf(c, off, size)?.f is { Names: not 0 } lf ? en?.Word(lf.Names, v, size) is { } w ? GameMethod.Short(lf.Type) + "." + w : null : null),
                Bit = (c, off, mask) => en is UnrealView && ClassNamed(c) is var bid and not 0 ? en.Get(bid)?.Fields?.FirstOrDefault(f => f.Type == "bool, bit " + System.Numerics.BitOperations.TrailingZeroCount(mask) % 8 && f.Offset == off + System.Numerics.BitOperations.TrailingZeroCount(mask) / 8)?.Name : null,
                Fast = en is NetView && !p.Is64,
                Through = at => en?.Makes == true && !all.Any(a => a.Holds(at)) ? en.Through(at) : 0,
                Slot = (c, x, y) => en != null && ClassNamed(c) is var sid and not 0 ? en.Slot(sid, x, y) : 0,
                Handle = v => { try { return en?.Handle(v); } catch (Exception e) when (e is BadAddress or TimeoutException or MissingMethodException or System.ComponentModel.Win32Exception) { return null; } },
                Sign = at => Quiet(() => en?.MethodAt(at)) is { } sg && (p.Is64 || sg.Takes.All(t => t.kind is not (Kind.Double or Kind.Int64))) ? Sizes(sg) : null,
                Gives = sign == null ? null : sign.Result.Split(' ')[^1] + (sign.Raw != null && sign.Gives is Kind.Auto or Kind.Pointer && sign.Returns != "System.Void" ? "*" : ""),
                Sharp = en?.Sharp == true,
                Literal = at => Quiet(() => en?.Literal(at)),
                Name = at => own.GetValueOrDefault(at) ?? calls.GetValueOrDefault(at) ?? (FunctionMade(at, true) is { } jit && jit.start == at ? jit.name : null) ?? (all.Any(a => a.Holds(at) && !a.IsCode((int)(at - a.Base))) && Quiet(() => en?.GlobalOf(at)) is { } gk ? gk[(gk.LastIndexOf('.') + 1)..] + "_class" : null) ?? (all.Any(a => a.Holds(at) && !a.IsCode((int)(at - a.Base))) && Quiet(() => en?.MethodOf(at)) is { } mk ? mk + "_method" : null) ?? (en != null && Quiet(() => en.StaticAt(at)) is { } sf ? GameMethod.Short(sf.Owner) + "." + sf.Name : null) ?? all.Select(a => a.Name(at)).FirstOrDefault(n => n != null),
                Text = at => all.Select(a => a.StringAt(at)?.Text).FirstOrDefault(t => t != null),
                Global = at => types.GetValueOrDefault(at) ?? (Quiet(() => en?.GlobalOf(at)) is { } gc ? "class " + gc : null) ?? (Quiet(() => en?.StaticAt(at)) is { } st ? Target(st) : null) ?? (p.TryRead(at, p.PtrSize, out var b) ? sh.ObjectName(p.Is64 ? BitConverter.ToInt64(b, 0) : BitConverter.ToUInt32(b, 0)) : null),
                Field = (c, off, size) => (Quiet(() => en?.Special(c, off)) is { } sf ? (sf.Name, sf) : PartOf(c, off, size)) is var (fname, f) ? (fname, Target(f)) : off == 0 && en?.Sharp == true && !c.Contains(' ') ? ("klass", "class " + c) : null,
                This = sh.Engine?.OwnerOf(start),
                Virtual = (c, n) => ClassNamed(c.StartsWith("class ") ? c[6..] : c) is var id and not 0 ? sh.Engine.Virtual(id, n) : 0,
                Renamed = v => vars?.GetValueOrDefault(v),
                Typed = v => kinds?.GetValueOrDefault(v)
            };
        }
        /// <summary>"System.Action&lt;System.Int32&gt;" is made from "System.Action`1".</summary>
        static string Generic(string t)
        {
            int a = t.IndexOf('<');
            if (a <= 0 || !t.EndsWith('>'))
                return null;
            int deep = 0, n = 1;
            for (int i = a; i < t.Length; i++)
            {
                if (t[i] == '<')
                    deep++;
                else if (t[i] == '>')
                    deep--;
                else if (t[i] == ',' && deep == 1)
                    n++;
            }
            return t[..a] + (t[..a].Contains('`') ? "" : "`" + n);
        }
        static T Quiet<T>(Func<T> f) where T : class
        {
            try
            {
                return f();
            }
            catch (Exception e) when (e is BadAddress or TimeoutException or MissingMethodException or System.ComponentModel.Win32Exception) { return null; }
        }
        /// <summary>The size of every value a function takes, in order.</summary>
        static List<(int, bool)> Sizes(GameMethod m)
        {
            if (m.Raw != null)
                return m.Raw.Select(r => (r.size, r.real)).ToList();
            static (int, bool)? One(string type, Kind k) => k switch
            {
                Kind.Byte => (1, false),
                Kind.Int16 => (2, false),
                Kind.Int32 => (4, false),
                Kind.Int64 or Kind.Pointer => (8, false),
                Kind.Float => (4, true),
                Kind.Double => (8, true),
                _ => Big(type) || type == "UnityEngine.Vector2" ? (8, false) : null
            };
            var o = new List<(int, bool)>();
            if (m.Gives == Kind.Auto && m.Returns != "System.Void")
            {
                if (Big(m.Returns))
                    o.Add((8, false));
                else if (m.Returns != "UnityEngine.Vector2")
                    return null;
            }
            if (!m.Static)
                o.Add((8, false)); // both are addresses, so their order says nothing here
            foreach (var (_, type, kind) in m.Takes)
                if (One(type, kind) is { } x)
                    o.Add(x);
                else
                    return null;
            return o;
        }
        static bool Big(string t) => t is "UnityEngine.Vector3" or "UnityEngine.Quaternion" or "UnityEngine.Vector4" or "UnityEngine.Color" or "UnityEngine.Rect" or "UnityEngine.Bounds" or "UnityEngine.Matrix4x4" or "UnityEngine.Ray";
        /// <summary>Which place each parameter comes in: the object first, and before everything a place for an answer too large for a register.</summary>
        List<(string, string, string)?> Places(GameMethod m)
        {
            if (m.Raw != null)
                return m.Raw.Select((r, i) => ((string, string, string)?)(GoodName(r.name) ? r.name : "a" + (i + 1), r.cls != null && ClassNamed(r.cls) != 0 ? r.cls : null, r.type)).ToList();
            var o = new List<(string, string, string)?>();
            if (m.Gives == Kind.Auto && m.Returns != "System.Void")
            {
                if (Big(m.Returns))
                    o.Add(("answer", null, null));
                else if (m.Returns != "UnityEngine.Vector2")
                    return null;
            }
            if (!m.Static)
                o.Add(("this", m.Owner, null));
            foreach (var (name, type, kind) in m.Takes)
                o.Add((GoodName(name) ? name : "a" + (o.Count + 1), kind == Kind.Pointer && ClassNamed(type) != 0 ? type : null, GameMethod.Short(type) + (kind == Kind.Pointer && type != "System.String" ? "*" : "")));
            if (Shapes.Engine is UnityView { Title: "Unity, IL2CPP" })
                o.Add(("method", null, null));
            return o;
        }
    }

    /// <summary>A function as readable code. Every word can be clicked: names lead somewhere, and the same variable lights up everywhere.</summary>
    public sealed class PseudoView : Canvas2
    {
        public Pseudo Code
        {
            get; private set;
        }
        public string Empty = ""; public readonly ScrollBar Bar = new() { Orientation = Orientation.Vertical, Width = 10 }; public event Action Changed; readonly Dictionary<int, string> notes = new();
        int top, over = -1; double left; public int From { get; private set; } = -1; public int To { get; private set; } = -1; public Pseudo.Bit? Word
        {
            get; private set;
        }
        Pseudo.Bit? under;
        const double Gutter = 34; const int Tab = 4; static readonly List<Pseudo.Line> none = new();
        /// <summary>The lines on screen: a folded block is one of them. Of every line of the function, which of these it is in.</summary>
        List<Pseudo.Line> Lines = none; int[] within = Array.Empty<int>(); readonly HashSet<Pseudo.Line> folded = new(); readonly Dictionary<Pseudo.Line, Pseudo.Line> stands = new(); public Pseudo.Line Line => From < 0 || From >= Lines.Count ? null : Lines[From]; public int Shown => Lines.Count;
        public PseudoView()
        {
            Bar.Scroll += (s, e) => { top = (int)e.NewValue; InvalidateVisual(); };
            SizeChanged += (s, e) => Fit();
            MouseLeave += (s, e) => { over = -1; under = null; InvalidateVisual(); };
        }

        /// <summary>Shows a function; the same one again keeps its place.</summary>
        public void Put(Pseudo c, long at, string why = null)
        {
            bool same = Code != null && c != null && Code.Start == c.Start;
            Code = c;
            Empty = why ?? c?.Why ?? "";
            if (!same)
            {
                top = 0;
                left = 0;
                Word = null;
                folded.Clear();
            }
            else
                folded.IntersectWith(c.Lines);
            Lay();
            under = null;
            Notes();
            From = To = -1;
            Fit();
            Show(at);
        }
        long Low => Code.Start; long High => S.Study(Code.Start)?.Function(Code.Start).end ?? Lines.Max(l => l.At) + 16;
        /// <summary>The last line of the block that opens after a line, or -1.</summary>
        int End(int i)
        {
            var l = Code.Lines;
            if (i <= 0 || i + 2 >= l.Count || l[i].T.Count == 0 || l[i + 1].T.Count != 1 || l[i + 1].T[0].T != "{")
                return -1;
            for (int k = i + 2; k < l.Count; k++)
                if (l[k].In == l[i + 1].In && l[k].T.Count > 0 && l[k].T[0].T.StartsWith('}'))
                    return k;
            return -1;
        }
        void Lay()
        {
            stands.Clear();
            if (Code == null)
            {
                Lines = none;
                return;
            }
            var o = new List<Pseudo.Line>();
            within = new int[Code.Lines.Count];
            for (int i = 0; i < Code.Lines.Count; i++)
            {
                var l = Code.Lines[i];
                within[i] = o.Count;
                if (!folded.Contains(l) || End(i) is not (> 0 and var e))
                {
                    stands[l] = l;
                    o.Add(l);
                    continue;
                }
                var one = new Pseudo.Line { At = l.At, In = l.In, T = l.T.Append(new($"  {{ {e - i - 2:N0} line{(e - i == 3 ? "" : "s")} ", Pseudo.Tone.Hint)).Concat(Code.Lines[e].T).ToList() };
                stands[one] = l;
                o.Add(one);
                for (; i < e; i++)
                    within[i + 1] = o.Count - 1;
            }
            Lines = o;
        }
        /// <summary>Folds the block that a line opens, or the one around it; or opens it again. False when there is none.</summary>
        public bool Fold(int line, bool? close = null)
        {
            if (Code == null || line < 0 || line >= Lines.Count)
                return false;
            int i = Code.Lines.IndexOf(stands[Lines[line]]);
            if (End(i) < 0)
            {
                if (close != true)
                    return false;
                int k = i - 1;
                while (k > 0 && !(End(k) >= i))
                    k--;
                if (k <= 0)
                    return false;
                i = k;
            }
            var l = Code.Lines[i];
            bool now = close ?? !folded.Contains(l);
            if (now == folded.Contains(l))
                return false;
            if (now)
                folded.Add(l);
            else
                folded.Remove(l);
            Again(i);
            return true;
        }
        public void FoldAll(bool close)
        {
            if (Code == null)
                return;
            int i = Line == null ? 0 : Code.Lines.IndexOf(stands[Line]);
            folded.Clear();
            if (close)
                for (int k = 1; k < Code.Lines.Count; k++)
                    if (Code.Lines[k].In == 1 && End(k) > 0)
                        folded.Add(Code.Lines[k]);
            Again(i);
        }
        void Again(int keep)
        {
            Lay();
            From = To = within[keep];
            under = null;
            Notes();
            Fit();
            Bring(From);
            Changed?.Invoke();
        }
        void Notes()
        {
            notes.Clear();
            if (Code != null && Code.Lines.Count > 0)
                foreach (var (a, n) in S.Notes)
                    if (n.Comment != null && a >= Low && a < High && LineOf(a) is var k and >= 0)
                        notes[k] = notes.TryGetValue(k, out var was) ? was + "  " + n.Comment : n.Comment;
        }
        void Fit()
        {
            Bar.Maximum = Math.Max(0, Lines.Count - Rows + 1);
            Bar.ViewportSize = Rows;
            Bar.LargeChange = Rows;
            Bar.SmallChange = 1;
            Bar.Visibility = Bar.Maximum > 0 ? Visibility.Visible : Visibility.Hidden;
            top = Math.Clamp(top, 0, (int)Bar.Maximum);
            Bar.Value = top;
            InvalidateVisual();
        }

        /// <summary>The line an instruction ended up in: what it worked out is used by the next line that does something.</summary>
        public int LineOf(long at)
        {
            var Lines = Code.Lines;
            if (Lines.Count == 0)
                return -1;
            int best = -1;
            for (int i = 0; i < Lines.Count; i++)
            {
                var l = Lines[i];
                if (l.At < at || l.T.All(b => b.T is "{" or "}"))
                    continue;
                if (best < 0 || l.At < Lines[best].At)
                    best = i;
            }
            if (best >= 0 && Lines[best].At == Code.Start && at != Code.Start)
                best = -1;
            if (best < 0)
                best = Lines.FindLastIndex(l => l.T.Any(b => b.T is not ("{" or "}")));
            return best < 0 ? -1 : within[best];
        }
        public void Show(long at)
        {
            if (Lines.Count == 0 || at == 0)
                return;
            int k = LineOf(at);
            if (at != Code.Start && From >= 0 && Lines[From].At == Lines[k].At)
                k = From;
            From = To = k;
            Bring(k);
            InvalidateVisual();
            Changed?.Invoke();
        }
        void Bring(int k)
        {
            if (k < top || k >= top + Rows - 1)
            {
                top = Math.Max(0, k - Rows / 3);
                Fit();
            }
        }
        public Rect LineRect() => new(Gutter + Lines.ElementAtOrDefault(Math.Max(0, From))?.In * Tab * Glyphs.Width - left ?? 0, Math.Max(0, From - top) * Glyphs.Row, 300, Glyphs.Row);
        public string Text(bool all) => string.Join("\r\n", (all || From < 0 ? Code?.Lines ?? none : Lines.Skip(Math.Min(From, To)).Take(Math.Abs(To - From) + 1)).Select(l => l.ToString()));

        internal static Brush Tone(Pseudo.Tone t) => B(t switch { Pseudo.Tone.Word => "DPointer", Pseudo.Tone.Type => "Muted", Pseudo.Tone.Number => "DNumber", Pseudo.Tone.Real => "DReal", Pseudo.Tone.Text => "DText", Pseudo.Tone.Name => "DCode", Pseudo.Tone.Field => "DReal", Pseudo.Tone.Variable => "Text", Pseudo.Tone.Hint => "Faint", _ => "Muted" });
        static bool Same(Pseudo.Bit a, Pseudo.Bit b) => a.C == b.C && (a.Id != null ? a.Id == b.Id : a.To != 0 ? a.To == b.To : a.T == b.T) && a.C is Pseudo.Tone.Variable or Pseudo.Tone.Name or Pseudo.Tone.Field or Pseudo.Tone.Word && a.T == b.T;
        protected override void OnRender(DrawingContext d)
        {
            Back(d);
            float dpi = Dpi;
            double w = ActualWidth;
            if (Lines.Count == 0)
            {
                var t = new FormattedText(Empty, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ui.Face, 12.5, B("Faint"), dpi) { MaxTextWidth = Math.Max(60, w - 40), TextAlignment = TextAlignment.Center };
                d.DrawText(t, new Point(20, Math.Max(10, ActualHeight / 2 - t.Height)));
                return;
            }
            var stops = S.Debugger?.Points.Where(q => q.Kind == Watch.Run && q.At >= Low && q.At < High).Select(q => (line: LineOf(q.At), q)).ToList();
            int ip = S.Debugger?.PausedAt is { } r && r.Ip >= Low && r.Ip < High ? LineOf(r.Ip) : -1;
            var guide = new Pen(B("Line"), 1);
            guide.Freeze();
            d.PushClip(new RectangleGeometry(new Rect(0, 0, w, ActualHeight)));
            for (int k = top; k < Lines.Count && (k - top) * Glyphs.Row < ActualHeight; k++)
            {
                var l = Lines[k];
                double y = (k - top) * Glyphs.Row, x = Gutter + l.In * Tab * Glyphs.Width - left;
                if (k >= Math.Min(From, To) && k <= Math.Max(From, To))
                    d.DrawRectangle(IsKeyboardFocused ? Pick : PickLine, null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                else if (k == over)
                    d.DrawRectangle(HoverRow, null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                if (k == ip)
                    d.DrawRectangle(B("Mark"), null, new Rect(Gutter - 6, y, w, Glyphs.Row));
                for (int i = 1; i < l.In; i++)
                {
                    double gx = Math.Round(Gutter + i * Tab * Glyphs.Width - left) + .5;
                    if (gx >= Gutter)
                        d.DrawLine(guide, new Point(gx, y), new Point(gx, y + Glyphs.Row));
                }
                foreach (var b in l.T)
                {
                    double end = x + b.T.Length * Glyphs.Width;
                    if (Word is { } q && Same(q, b))
                        d.DrawRoundedRectangle(Mark, null, new Rect(x - 1, y + 2, end - x + 2, Glyphs.Row - 4), 2, 2);
                    if (end > Gutter - 6 && x < w)
                        Glyphs.Draw(d, b.T, x, y, b.C == Pseudo.Tone.Name && b.To != 0 && S.Common(b.To) ? B("Muted") : Tone(b.C), dpi, b.C == Pseudo.Tone.Name && k == 0, w - 4);
                    if (k == over && under is { } u && b.Equals(u) && b.To != 0)
                    {
                        var pen = new Pen(Tone(b.C), 1);
                        d.DrawLine(pen, new Point(x, y + Glyphs.Row - 2.5), new Point(end, y + Glyphs.Row - 2.5));
                    }
                    x = end;
                }
                if (stands.TryGetValue(l, out var own) && (IsMouseOver || folded.Contains(own)) && End(Code.Lines.IndexOf(own)) > 0)
                    Chevron(d, 25, y + Glyphs.Row / 2, folded.Contains(own), B(k == over ? "Text" : "Faint"));
                if (notes.TryGetValue(k, out var n))
                    Glyphs.Draw(d, "// " + n, x + Glyphs.Width * 2, y, B("DText"), dpi, false, w - 6);
                d.DrawRectangle(B("Bg"), null, new Rect(0, y, 16, Glyphs.Row));
                if (stops?.FirstOrDefault(q => q.line == k) is { q: { } pt })
                    d.DrawEllipse(pt.Off ? null : B(pt.Pause ? "Accent" : "DText"), pt.Off ? new Pen(B("Accent"), 1.2) : null, new Point(8, y + Glyphs.Row / 2), 4.5, 4.5);
            }
            d.Pop();
        }
        static void Chevron(DrawingContext d, double x, double y, bool shut, Brush b)
        {
            var pen = new Pen(b, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (shut)
                {
                    c.BeginFigure(new Point(x - 1.5, y - 3.5), false, false);
                    c.LineTo(new Point(x + 2, y), true, true);
                    c.LineTo(new Point(x - 1.5, y + 3.5), true, true);
                }
                else
                {
                    c.BeginFigure(new Point(x - 3.5, y - 1.5), false, false);
                    c.LineTo(new Point(x, y + 2), true, true);
                    c.LineTo(new Point(x + 3.5, y - 1.5), true, true);
                }
            }
            g.Freeze();
            d.DrawGeometry(null, pen, g);
        }
        static Brush Mark => B("Same");

        // ---- hands ----

        (int line, Pseudo.Bit? bit) At(Point p)
        {
            int k = top + (int)(p.Y / Glyphs.Row);
            if (p.Y < 0 || k < 0 || k >= Lines.Count)
                return (-1, null);
            double x = Gutter + Lines[k].In * Tab * Glyphs.Width - left;
            foreach (var b in Lines[k].T)
            {
                double e = x + b.T.Length * Glyphs.Width;
                if (p.X >= x && p.X < e)
                    return (k, b);
                x = e;
            }
            return (k, null);
        }
        /// <summary>Marks a line and maybe a word on it.</summary>
        public void Choose(int k, Pseudo.Bit? b, bool more = false)
        {
            if (k < 0 || k >= Lines.Count)
                return;
            To = k;
            if (!more)
                From = k;
            if (b?.C != Pseudo.Tone.Plain)
                Word = b;
            S.Point(Lines[k].At, this);
            Bring(k);
            InvalidateVisual();
            Changed?.Invoke();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.ChangedButton == MouseButton.XButton1)
            {
                S.Back();
                return;
            }
            if (e.ChangedButton == MouseButton.XButton2)
            {
                S.Forward();
                return;
            }
            var p = e.GetPosition(this);
            var (k, b) = At(p);
            if (k < 0)
                return;
            if (e.ChangedButton == MouseButton.Left && p.X < Gutter - 6)
            {
                if (p.X > 16)
                {
                    Fold(k);
                    return;
                }
                MainWindow.Now.ToggleStop(Lines[k].At);
                InvalidateVisual();
                return;
            }
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
            {
                Enter();
                return;
            }
            Choose(k, b, Keyboard.Modifiers == ModifierKeys.Shift || e.ChangedButton == MouseButton.Right && k >= Math.Min(From, To) && k <= Math.Max(From, To) && From != To);
            if (e.ChangedButton == MouseButton.Left)
                CaptureMouse();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var (k, b) = At(e.GetPosition(this));
            if (IsMouseCaptured && k >= 0 && k != To)
            {
                To = k;
                InvalidateVisual();
                Changed?.Invoke();
            }
            if (k != over || !Equals(b, under))
            {
                over = k;
                under = b;
                Cursor = b?.To is { } to && to != 0 ? Cursors.Hand : null;
                InvalidateVisual();
            }
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift)
            {
                left = Math.Clamp(left - e.Delta / 2.0, 0, Math.Max(0, Lines.Select(l => (l.In * Tab + l.T.Sum(b => b.T.Length)) * Glyphs.Width).DefaultIfEmpty().Max() - ActualWidth + 60));
                InvalidateVisual();
            }
            else
            {
                top -= e.Delta / 40;
                Fit();
            }
            e.Handled = true;
        }
        /// <summary>Goes where the marked word leads.</summary>
        public void Enter()
        {
            if (Word is { To: not 0 } w)
                S.Go(w.To);
            else if (Word is not { C: Pseudo.Tone.Variable or Pseudo.Tone.Field } && From >= 0 && Lines[From].T.FirstOrDefault(b => b.To != 0) is { To: not 0 } f)
                S.Go(f.To);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Lines.Count == 0)
                return;
            var m = Keyboard.Modifiers;
            bool shift = m == ModifierKeys.Shift;
            if (m == ModifierKeys.Control && e.Key == Key.C)
            {
                Clipboard.SetText(Text(From == To));
                MainWindow.Now.Say(From == To ? "The whole function is copied." : "Copied.");
                e.Handled = true;
                return;
            }
            if (m is not (ModifierKeys.None or ModifierKeys.Shift))
                return;
            switch (e.Key)
            {
                case Key.Down:
                    Choose(To + 1, null, shift);
                    break;
                case Key.Up:
                    Choose(To - 1, null, shift);
                    break;
                case Key.PageDown:
                    Choose(Math.Min(Lines.Count - 1, To + Rows - 2), null, shift);
                    break;
                case Key.PageUp:
                    Choose(Math.Max(0, To - Rows + 2), null, shift);
                    break;
                case Key.Left:
                    if (!Fold(To, true))
                        return;
                    break;
                case Key.Right:
                    if (!Fold(To, false))
                        return;
                    break;
                case Key.Home:
                    Choose(0, null, shift);
                    break;
                case Key.End:
                    Choose(Lines.Count - 1, null, shift);
                    break;
                case Key.Enter:
                    Enter();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }
    }

    /// <summary>The function under the cursor as pseudocode, beside its instructions.</summary>
    public sealed class PseudoPanel : PageBase
    {
        public readonly PseudoView View = new(); readonly TextBlock where = Bits.Label("Muted", 12, true), says = Bits.Label(); readonly Dictionary<long, Pseudo> kept = new(); long at, wanted; int turn;
        public PseudoPanel()
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            tools.Children.Add(Bits.Tool("\uE8C8", "Copy the function  (Ctrl+C)", () => { if (View.Code != null) Clipboard.SetText(View.Text(true)); }));
            tools.Children.Add(Bits.Switch("\uE71B", "Follow the shared cursor", true, on => Linked = on));
            Content = Bits.Dock((Bits.Strip(Bits.Dock((tools, Dock.Right), (where, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (View.Bar, Dock.Right), (View, Dock.Left));
            View.Changed += Tell;
            View.MouseRightButtonUp += (s, e) => { Ui.Menu(View, Menu()); e.Handled = true; };
            View.KeyDown += (s, e) => { if (Keyboard.Modifiers != ModifierKeys.None) return; if (e.Key == Key.Apps) Ui.Menu(View, Menu()); else return; e.Handled = true; };
            IsVisibleChanged += (s, e) => { if (IsVisible && S.Game != null) Dispatcher.BeginInvoke(() => Load(false)); };
            S.Studied += a => Again();
            S.NamesChanged += Again;
            S.FieldsChanged += Again;
            S.EngineReady += Again;
            S.Changes.CollectionChanged += (s, e) => Again();
            S.Paused += () => { if (Linked && S.Debugger?.PausedAt is { } r) Follow(r.Ip, true); else View.InvalidateVisual(); };
        }
        public void Again()
        {
            kept.Clear();
            if (IsVisible)
                Load(true);
            else
                wanted = 0;
        }
        public override void Reset()
        {
            kept.Clear();
            at = wanted = 0;
            turn++;
            View.Put(null, 0, S.Game == null ? "" : "Click a line of code to read its function here.");
            where.Text = says.Text = "";
        }
        public override bool Shows(long a) => S.Shapes?.Region(a)?.Code == true; public override void Follow(long a, bool jump)
        {
            if (!Shows(a))
                return;
            at = a;
            if (IsVisible)
                Load(false);
        }
        public override void Shown()
        {
            if (at != 0)
                Load(false);
        }

        /// <summary>Works the function out in the background; the last one asked for wins.</summary>
        async void Load(bool again)
        {
            if (S.Game is not { } p || at == 0)
                return;
            long here = at;
            var a = S.Study(here);
            if (a == null && S.ModuleAt(here) is { } m && S.Studying != null)
            {
                View.Put(null, 0, $"Reading {m.Name} first\u2026");
                wanted = 0;
                return;
            }
            long f = a?.Function(here).start ?? 0;
            if (a != null && f != 0 && a.Owner(here) is var o and not 0)
                f = o;
            if (f == 0 && a == null)
                f = Code.Function(p, here).start;
            if (f == 0)
            {
                wanted = 0;
                View.Put(null, 0, "This line isn't in a function PCEngine knows.");
                where.Text = "";
                return;
            }
            if (!again && f == wanted)
            {
                if (View.Code?.Start == f)
                    View.Show(here);
                return;
            }
            wanted = f;
            int mine = ++turn;
            if (!kept.TryGetValue(f, out var c))
            {
                var known = S.Known(f);
                c = await Task.Run(() => Pseudo.Of(p, a, f, known));
                if (mine != turn || S.Game != p)
                    return;
                if (kept.Count > 60)
                    kept.Clear();
                kept[f] = c;
                if (c.Error != null)
                    Log.Write($"pseudocode of {f:X}: {c.Error}");
            }
            View.Put(c, at);
            where.Text = (S.Label(f) ?? f.ToString("X")) + (c.Fuzzy ? "   some instructions kept as they are" : "");
            Tell();
        }

        static readonly System.Text.RegularExpressions.Regex fieldId = new(@"^(.*)>(-?\d+)>(\d+)(r?)$"); (string cls, int off, int size, bool real)? FieldAt(Pseudo.Bit? b)
        {
            if (b is not { C: Pseudo.Tone.Field, Id: { } id })
                return null;
            var g = fieldId.Match(id);
            return g.Success ? (g.Groups[1].Value, int.Parse(g.Groups[2].Value), int.Parse(g.Groups[3].Value), g.Groups[4].Value != "") : null;
        }
        void Tell()
        {
            says.Text = "";
            says.ToolTip = null;
            if (S.Game is not { } g || View.Code == null)
                return;
            if (View.Word is not { } b)
            {
                says.Text = "Click a word for what it is.";
                says.ToolTip = "N names it, Y says what it is, double-click goes there.";
                return;
            }
            if (FieldAt(b) is { } f)
                says.Text = $"{Math.Abs(f.off):X} bytes {(f.off < 0 ? "before" : "into")} {(f.cls[0] == '?' ? f.cls[1..] : "a " + f.cls)}, {f.size} long. N names it everywhere.";
            else if (b.C == Pseudo.Tone.Field)
                says.Text = "To name this, first say what the pointer before it leads to: click that and press Y.";
            else if (b.C == Pseudo.Tone.Variable)
                says.Text = b.Id == null ? "Kept on the stack while the function runs." : (View.Code.Lines[0].T.Any(x => x.Id == b.Id) ? "Given by whoever calls this function." : "Worked out inside this function.") + " N renames it, Y says what it points to.";
            else if (b.To != 0)
            {
                var r = S.Shapes.Region(b.To);
                says.Text = r?.Code == true ? (S.Label(b.To) ?? b.T) + ": a function. Double-click to read it." : (S.Shapes.Place(b.To) ?? b.To.ToString("X")) + (S.Study(b.To)?.StringAt(b.To) is { } s ? "  \"" + s.Text + "\"" : g.TryRead(b.To, 8, out var v) ? Holds(v) : "");
            }
        }
        string Holds(byte[] v)
        {
            long to = S.Game.Is64 ? BitConverter.ToInt64(v, 0) : BitConverter.ToUInt32(v, 0);
            if (S.Shapes.ObjectName(to) is { } n)
                return "  leads to a " + n;
            if (S.Shapes.Region(to) != null)
                return "  leads to " + S.Short(to);
            return "  holds " + BitConverter.ToInt32(v, 0) + (BitConverter.ToSingle(v, 0) is var f && MathF.Abs(f) is > 1e-4f and < 1e7f ? ", or " + Values.Show(Kind.Float, v) : "");
        }

        // ---- naming ----

        /// <summary>Names the marked word: a variable for this function, a field for its class, anything else everywhere.</summary>
        public void Rename()
        {
            if (View.Code is not { } c || View.Word is not { } b)
            {
                W.AskName(S.Cursor);
                return;
            }
            long f = c.Start;
            if (FieldAt(b) is { } q)
            {
                var old = q.cls[0] == '?' ? null : S.FieldOf(q.cls, q.off);
                Ask($"Name for the field at {q.off:X}", b.T, t => { t = t.Trim(); if (t != "" && !Session.GoodName(t)) return Bad; var cls = q.cls; if (cls[0] == '?') { if (t == "") return null; cls = S.Own.Fresh(); S.SetVarType(f, q.cls[1..], cls); } S.NameFieldOf(cls, q.off, t == "" ? null : Of(t, q, old)); return null; });
            }
            else if (b.C == Pseudo.Tone.Field)
                W.Say("Say what the pointer before it leads to first: click that and press Y.");
            else if (b.C == Pseudo.Tone.Variable && b.Id != null)
                Ask("Name for " + b.Id, b.T, t => { t = t.Trim(); if (t != "" && !Session.GoodName(t)) return Bad; if (t != "" && t != b.T && c.Lines.Any(l => l.T.Any(x => x.C == Pseudo.Tone.Variable && x.T == t))) return $"{t} is already used in this function."; S.SetVar(f, b.Id, t == b.Id ? "" : t); return null; });
            else if (b.To != 0)
                W.AskName(b.To);
            else
                W.AskName(S.Cursor);
        }
        const string Bad = "A name starts with a letter and has no spaces."; void Ask(string title, string text, Func<string, string> answer) => W.Ask(title, text, View, View.LineRect(), answer);
        static Named Of(string name, (string cls, int off, int size, bool real) q, Field old) => new() { Name = name, Kind = old?.Kind ?? (q.size == S.Game.PtrSize && !q.real ? Kind.Pointer : q.real ? q.size == 8 ? Kind.Double : Kind.Float : q.size switch { 1 => Kind.Byte, 2 => Kind.Int16, 8 => Kind.Int64, 16 => Kind.Bytes, _ => Kind.Int32 }), Length = old?.Length ?? (q.size == 16 ? 16 : 0), Target = old?.Target };
        /// <summary>Says which class a variable, a field or a global leads to; its fields then show by name.</summary>
        public void SayType()
        {
            if (View.Code is not { } c || View.Word is not { } b)
                return;
            string Clean(string t, out string why)
            {
                t = t.Trim().TrimEnd('*').Trim();
                why = t == "" || Session.GoodName(t) ? null : Bad;
                return t;
            }
            const string title = "What does it lead to? A class name, new or known";
            if (FieldAt(b) is { } q)
            {
                if (q.size != S.Game.PtrSize)
                {
                    W.Say("This field is too small to hold a pointer.");
                    return;
                }
                var old = q.cls[0] == '?' ? null : S.FieldOf(q.cls, q.off);
                Ask(title, old?.Target ?? S.Own.Fresh(), t => { t = Clean(t, out var why); if (why != null) return why; var cls = q.cls; if (cls[0] == '?') { cls = S.Own.Fresh(); if (cls == t) cls += "Owner"; S.SetVarType(c.Start, q.cls[1..], cls); } var n = Of(old?.Name ?? b.T, q, old); n.Kind = Kind.Pointer; n.Target = t == "" ? null : t; S.NameFieldOf(cls, q.off, n); return null; });
            }
            else if (b.C == Pseudo.Tone.Variable && b.Id != null)
                Ask(title, S.VarType(c.Start, b.Id) ?? S.Own.Fresh(), t => { t = Clean(t, out var why); if (why == null) S.SetVarType(c.Start, b.Id, t); return why; });
            else if (b.To != 0 && S.Shapes.Region(b.To)?.Code != true)
                Ask(title, S.TypeAt(b.To) ?? S.Own.Fresh(), t => { t = Clean(t, out var why); if (why == null) S.SetTypeAt(b.To, t); return why; });
            else
                W.Say("Click a variable, a field or a global first.");
        }
        IEnumerable<Control> Menu()
        {
            var o = new List<Control>();
            if (View.Code == null || View.From < 0)
                return o;
            var w = View.Word;
            long line = View.Line?.At ?? 0;
            if (w is { To: not 0 })
            {
                o.Add(Acts.Do("Go to " + w.Value.T, "Enter", View.Enter));
                o.Add(Acts.Do("Show its references", "", () => { W.Open("refs"); S.Go(w.Value.To); }));
            }
            if (w is { C: Pseudo.Tone.Variable or Pseudo.Tone.Field or Pseudo.Tone.Name })
            {
                o.Add(Acts.Do($"Name {w.Value.T}\u2026", "@name", Rename));
                if (w.Value.C != Pseudo.Tone.Name || S.Shapes.Region(w.Value.To)?.Code != true)
                    o.Add(Acts.Do("Say what it leads to\u2026", "@type", SayType));
            }
            if (o.Count > 0)
                o.Add(new Separator());
            o.Add(Acts.Do("Fold or open this block", "Left, Right", () => { if (!View.Fold(View.From)) View.Fold(View.From, true); }));
            o.Add(Acts.Do("Fold every block", "", () => View.FoldAll(true)));
            o.Add(Acts.Do("Open every block", "", () => View.FoldAll(false)));
            o.Add(new Separator());
            o.Add(Acts.Do("Comment\u2026", "@comment", () => W.AskComment(line)));
            o.Add(Acts.Do("Show these instructions", "@pseudo", () => W.ShowCode(line)));
            o.Add(Acts.Do(S.Debugger?.Points.Any(q => q.Kind == Watch.Run && q.At == line) == true ? "Don't stop here" : "Stop the game here", "@stop", () => W.ToggleStop(line)));
            o.Add(Acts.Do("Run to here", "@runto", () => W.RunTo(line)));
            o.Add(new Separator());
            o.AddRange(Acts.Whole(View.Code.Start));
            o.Add(new Separator());
            if (View.From != View.To)
                o.Add(Acts.Do("Copy lines", "Ctrl+C", () => Clipboard.SetText(View.Text(false))));
            o.Add(Acts.Do("Copy the function", View.From == View.To ? "Ctrl+C" : "", () => Clipboard.SetText(View.Text(true))));
            return o;
        }
    }
}
