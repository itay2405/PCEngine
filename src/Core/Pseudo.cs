using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PCEngine
{
    /// <summary>What the pseudocode needs to know about the game to use names in place of numbers. Anything may be left out.</summary>
    public sealed class Known
    {
        public Func<long, string> Name = _ => null, Text = _ => null; /// <summary>A field of a class: its name and the class it leads to.</summary>
        public Func<string, int, int, (string name, string target)?> Field = (_, _, _) => null; /// <summary>The class of the object a global leads to.</summary>
        public Func<long, string> Global = _ => null; /// <summary>The class a function belongs to: its first parameter is one of those.</summary>
        public bool Hints = true; public string This; public Func<string, string> Renamed = _ => null; /// <summary>What the user says a variable leads to; a class's virtual function by its number.</summary>
        public Func<string, string> Typed = _ => null; public Func<string, int, long> Virtual = (_, _) => 0; /// <summary>The text a global leads to; the parameters by their place, with what they lead to.</summary>
        public Func<long, string> Literal = _ => null; public List<(string name, string cls, string type)?> Takes; public string Gives; /// <summary>C# made into machine code: checks the compiler adds everywhere are left out.</summary>
        public bool Sharp; /// <summary>How a function takes its values; what a fixed number leads to.</summary>
        public Func<long, List<(int size, bool real)>> Sign = _ => null; public Func<long, (string name, string text)?> Handle = _ => null; /// <summary>The class of what a function gives back; the name a value has in a field that holds one of a list.</summary>
        public Func<long, long> Through = _ => 0; /// <summary>The function a class's record leads to in two steps.</summary>
        public Func<string, long, long, long> Slot = (_, _, _) => 0; public bool Fast; /* the name of one bit in a field that holds several */ public Func<string, int, long, string> Bit = (_, _, _) => null; public int? Brought; public Func<long, string> Answer = _ => null; public Func<string, int, long, int, string> Word = (_, _, _, _) => null;
    }

    /// <summary>A function as readable code.</summary>
    public sealed class Pseudo
    {
        public enum Tone : byte { Plain, Word, Type, Number, Real, Text, Name, Variable, Field, Hint }
        public readonly record struct Bit(string T, Tone C, long To = 0, string Id = null);
        public sealed class Line { public long At; public int In; public List<Bit> T = new(); public override string ToString() => new string(' ', In * 4) + string.Concat(T.Select(b => b.T)); }
        public List<Line> Lines = new(); public List<Node> Body; public long Start; public string Why; /// <summary>Some instructions could only be named.</summary>
        public bool Fuzzy; public TimeSpan Took; /// <summary>The parameters in order, for running it.</summary>
        public List<(Va v, int place)> Takes = new(); public int Return;
        public override string ToString() => string.Join("\n", Lines);

        /// <summary>The function that holds an address. Never throws for odd code: Why says what stood in the way.</summary>
        public static Pseudo Of(Proc p, Analysis a, long at, Known known = null, Dictionary<long, Shape1> shapes = null)
        {
            var o = new Pseudo(); var clock = System.Diagnostics.Stopwatch.StartNew(); var t = new System.Threading.Thread(() => // deep functions need a deep stack
            {
                try
                {
                    var f = new Lifter(p, a, at, shapes); if (known != null) { f.Sign = known.Sign; f.Through = known.Through; f.Fast = known.Fast; f.Brought = known.Brought; f.Told = known.Gives switch { null => null, "void" => Lifter.Gives.Nothing, "float" or "double" => Lifter.Gives.Real, _ => Lifter.Gives.Whole }; } o.Start = f.Start; if (f.Flow == null) { o.Why = a == null ? "The game's runtime made this code for itself, and it isn't laid out like a function." : "This line isn't in a function PCEngine knows."; return; } if (f.Flow.Cut || f.Flow.Blocks.Count > 3000) { o.Why = "This function is too large to turn into pseudocode."; return; }
                    if (!f.Run()) { o.Why = "This function uses the stack in a way PCEngine can't follow."; return; } new Tidy(f, p.PtrSize).Run(); o.Fuzzy = f.Fuzzy; o.Body = new Structure(f.Parts).Run(); if (known?.Sharp == true) { Plain(o.Body, known); Unread(o.Body); Straight(o.Body, known); } if (known?.Gives == "void") foreach (var n in o.Body.SelectMany(n => n.All())) if (n.K == Node.Is.Return && n.C?.Impure == false) n.C = null; if (known?.Gives == "void" && o.Body.Count > 0 && o.Body[^1] is { K: Node.Is.Return, C: null }) o.Body.RemoveAt(o.Body.Count - 1); new Writer(o, f, p, a, known ?? new Known()).Run();
                }
                catch (Exception e) when (e is not OutOfMemoryException) { o.Why = "This function couldn't be turned into pseudocode: " + e.Message; o.Body = null; o.Lines.Clear(); o.Error = e; }
            }, 256 << 20); t.Start(); t.Join(); o.Took = clock.Elapsed; return o;
        }
        public Exception Error;
        /// <summary>A global that leads to a class stays the same, so it is written where it is used.</summary>
        static void Straight(List<Node> body, Known k)
        {
            var all = body.SelectMany(n => n.All()).ToList(); var by = new Dictionary<Va, Ex>(); foreach (var g in all.Where(n => n.S?.Kind == Step1.K.Set).GroupBy(n => n.S.V.Root)) if (!g.Key.Entry && g.All(n => n.S.E.Is(O.Load) && n.S.E.A[0].IsNum && n.S.E.Same(g.First().S.E)) && k.Global((long)(ulong)g.First().S.E.A[0].N)?.StartsWith("class ") == true) by[g.Key] = g.First().S.E; if (by.Count == 0) return;
            Ex S(Ex e) { if (e == null) return null; if (e.Is(O.Var)) return by.TryGetValue(e.V.Root, out var x) && x.Size == e.Size ? x : e; return e.A.Length == 0 ? e : e.With(e.A.Select(S).ToArray()); }
            void Do(List<Node> l) { l.RemoveAll(n => n.K == Node.Is.Step && n.S.V != null && by.ContainsKey(n.S.V.Root)); foreach (var n in l) { n.C = S(n.C); foreach (var m in new[] { n, n.Init, n.Next }) if (m?.S != null) { m.S.E = S(m.S.E); m.S.At_ = S(m.S.At_); } foreach (var s in n.Lists()) Do(s); } } Do(body);
        }
        /// <summary>What was only read for a check that is gone goes too.</summary>
        static void Unread(List<Node> body)
        {
            for (bool more = true; more;)
            {
                more = false; var read = new HashSet<Va>(); void R(Ex e) { if (e != null) foreach (var x in e.All()) if (x.Is(O.Var)) read.Add(x.V.Root); } foreach (var n in body.SelectMany(n => n.All())) { R(n.C); R(n.S?.E); R(n.S?.At_); foreach (var m in new[] { n.Init, n.Next }) { R(m?.S?.E); R(m?.S?.At_); R(m?.C); } }
                void D(List<Node> l) { if (l.RemoveAll(n => n.K == Node.Is.Step && n.S.Kind == Step1.K.Set && !n.S.E.Impure && !read.Contains(n.S.V.Root)) > 0) more = true; foreach (var n in l) foreach (var s in n.Lists()) D(s); } D(body);
            }
        }
        /// <summary>IL2CPP looks up a function's names the first time it runs, and starts a class before it is used. Both say nothing about the game.</summary>
        static void Plain(List<Node> l, Known k)
        {
            for (int i = l.Count - 1; i >= 0; i--)
            {
                var n = l[i]; foreach (var s in n.Lists()) Plain(s, k); bool Table(Ex x) => x.IsNum && k.Handle((long)(ulong)x.N)?.name?.StartsWith("table ") == true; bool Asm(Node x, string w) => x.S?.E is { } e && e.Any(y => y.Is(O.Asm) && y.Name == w);
                if (n.K == Node.Is.Step && n.S.Kind == Step1.K.Do && n.S.E.Is(O.Call) && n.S.E.A.Length == 2 && n.S.E.A[0].IsNum && k.Name((long)(ulong)n.S.E.A[0].N) == null && Table(n.S.E.A[1])) { l.RemoveAt(i); continue; } // Mono starts a class before it is used
                if (n.K == Node.Is.If && n.B.Count == 0 && n.A.Any(x => x.K == Node.Is.DoWhile && x.A.Any(y => Asm(y, "__cmpxchg")) && x.A.Any(y => Asm(y, "__bts"))) && n.A.All(x => x.K == Node.Is.DoWhile || x.K == Node.Is.Step && x.S.Kind == Step1.K.Set && !x.S.E.Impure)) { l.RemoveAt(i); continue; } // tells the garbage collector that a field changed
                if (n.K != Node.Is.If || n.B.Count > 0 || !n.C.Is(O.Eq) || !n.C.A[1].IsNum || n.C.A[1].N != 0) continue; var c = n.C.A[0]; while (c.Op is O.Low or O.Zext) c = c.A[0]; if (n.A.Count == 0) { l.RemoveAt(i); continue; }
                bool Named(Node x, string w) => x.S?.E is { } e && e.All().Any(y => y.Is(O.Call) && y.A[0].IsNum && k.Name((long)(ulong)y.A[0].N)?.EndsWith(w) == true);
                bool looks = c.Is(O.Load) && c.Size == 1 && c.A[0].IsNum && n.A.All(x => x.K == Node.Is.Step && (x.S.Kind == Step1.K.Do && x.S.E.Is(O.Call) || x.S.Kind == Step1.K.Store && x.S.At_.Same(c.A[0]) && x.S.E.IsNum || x.S.Kind == Step1.K.Set && x.S.E.Is(O.Undef))) && n.A.Any(x => x.S.Kind == Step1.K.Store);
                bool begins = c.Is(O.Load) && c.Size == 4 && Named(n.A[0], "il2cpp_runtime_class_init") && n.A.Skip(1).All(x => x.K == Node.Is.Step && x.S.Kind == Step1.K.Set && !x.S.E.Impure); if (!begins && n.A.Count > 0 && n.A[0].S?.E is { } first && first.All().FirstOrDefault(y => y.Is(O.Call)) is { } go && go.A.Length == 2) begins = c.Is(O.Load) && c.Size == 4 && c.A[0].Is(O.Add) && c.A[0].A[1].IsNum && c.A[0].A[1].I > 0x80 && c.A[0].A[0].Reads(go.A[1]) && n.A.Skip(1).All(x => x.K == Node.Is.Step && x.S.Kind == Step1.K.Set && !x.S.E.Impure) || c.Is(O.And) && c.A[1].IsNum && c.A[0].Any(x => x.IsNum && go.A[1].IsNum && (long)(ulong)x.N - (long)(ulong)go.A[1].N is > 0 and < 0x100) && Table(go.A[1]); if (looks || begins) l.RemoveAt(i);
            }
        }

        sealed class Writer
        {
            readonly Pseudo o; readonly Lifter f; readonly Proc p; readonly Analysis a; readonly Known k; readonly int ptr; readonly Dictionary<Va, string> cls = new(), names = new(); readonly Dictionary<Va, int> wide = new(); readonly HashSet<Va> pointer = new(), declared = new(), many = new(); readonly Dictionary<Va, Step1> only = new(); readonly HashSet<long> locals = new(); readonly Dictionary<long, int> arrays = new(); Line line; int depth;
            public Writer(Pseudo o, Lifter f, Proc p, Analysis a, Known k) { this.o = o; this.f = f; this.p = p; this.a = a; this.k = k; ptr = p.PtrSize; }

            public void Run()
            {
                var steps = o.Body.SelectMany(n => n.All()).ToList(); var ex = new List<Ex>(); var sets = new Dictionary<Va, int>();
                foreach (var n in steps.SelectMany(n => new[] { n, n.Init, n.Next }).Where(n => n != null)) { if (n.C != null) ex.Add(n.C); if (n.S == null) continue; if (n.S.At_ != null) ex.Add(n.S.At_); if (n.S.E != null) ex.Add(n.S.E); if (n.S.V != null) { var r = n.S.V.Root; sets[r] = sets.GetValueOrDefault(r) + 1; only[r] = n.S; } }
                foreach (var (v, n) in sets) if (n > 1 || v.Entry) { many.Add(v); only.Remove(v); } Kinds(ex); foreach (var x in ex.SelectMany(e => e.All())) if (x.Is(O.Frame)) locals.Add(x.Slot); void Array(Ex at, int size) { var (b, i, off) = Split(at); if (!b.Is(O.Frame) || i == null) return; long c = b.Slot + off; locals.Add(c); int unit = i.Is(O.Mul) && i.A[1].IsNum ? (int)i.A[1].I : 1; arrays[c] = arrays.TryGetValue(c, out var was) && was != Math.Min(unit, 8) ? 1 : unit is 1 or 2 or 4 or 8 ? unit : 1; } foreach (var x in ex.SelectMany(e => e.All())) if (x.Is(O.Load)) Array(x.A[0], x.Size); foreach (var n in steps) if (n.S?.Kind == Step1.K.Store) Array(n.S.At_, n.S.Size);
                // parameters: what comes in and is used
                var used = ex.SelectMany(e => e.All()).Where(x => x.Is(O.Var)).Select(x => x.V.Root).ToHashSet(); var takes = new List<(Va v, int place)>(); foreach (var (key, v) in f.Entry) { if (!used.Contains(v.Root)) continue; int place = Place(key); if (place >= 0) takes.Add((v, place)); }
                o.Takes = takes = takes.OrderBy(t => t.place).ToList(); int most = takes.Count == 0 ? 0 : takes[^1].place + 1; var args = new List<Va>(); for (int i = 0; i < most; i++) { var v = takes.FirstOrDefault(t => t.place == i).v?.Root; if (v == null && p.Is64) { args.Add(null); continue; } if (v == null) continue; args.Add(v); if (k.This != null && i == 0) { cls[v] = k.This; pointer.Add(v); } if (k.Takes != null && i < k.Takes.Count && k.Takes[i] is { } told) { names[v] = names.Values.Contains(told.name) ? "a" + (i + 1) : told.name; if (told.cls != null) { cls[v] = told.cls; pointer.Add(v); } else if (told.type != null) told_[v] = told.type; continue; } names[v] = k.This != null && i == 0 ? "this" : "a" + (p.Is64 ? i + 1 : args.Count); }
                var ret = steps.FirstOrDefault(n => n.K == Node.Is.Return && n.C != null)?.C; o.Return = ret?.Size ?? 0; Begin(o.Start); Put("void", Tone.Type); var head = line; Put(" "); Put(k.Name(o.Start) ?? "sub_" + (o.Start - (a?.Base ?? 0)).ToString("X"), Tone.Name, o.Start); Put("("); for (int i = 0; i < args.Count; i++) { if (i > 0) Put(", "); if (args[i] == null) { var un = k.Takes != null && i < k.Takes.Count ? k.Takes[i] : null; Put(un?.type ?? (un?.cls is { } uc ? Short(uc) + "*" : "int"), Tone.Type); Put(" "); Put(un?.name ?? "a" + (i + 1), Tone.Variable); continue; } Declare(args[i]); declared.Add(args[i]); } Put(")"); Begin(o.Start); Put("{"); depth++;
                Loops(o.Body, 0); foreach (var c in locals.OrderBy(c => c)) if (c < 0 || !p.Is64) { Begin(o.Start); int size = Direct(ex, c); long edge = c < -Lifter.Far / 2 ? -Lifter.Far : 0, next = locals.Where(x => x > c && x <= edge).DefaultIfEmpty(edge).Min(); if (arrays.TryGetValue(c, out var unit)) { Put(Int(unit), Tone.Type); Put(" "); Put(Local(c), Tone.Variable); Put("["); Put(Math.Max(1, (next - c) / unit).ToString(), Tone.Number); Put("];"); } else if (size > 0) { o.Lines.RemoveAt(o.Lines.Count - 1); Group(size == 16 ? "vec4" : Int(size)); Put(Local(c), Tone.Variable); Put(";"); } else { Put("byte", Tone.Type); Put(" "); Put(Local(c), Tone.Variable); Put("["); Put(Math.Max(1, next - c).ToString(), Tone.Number); Put("];"); } }
                foreach (var g in steps.Where(n => n.S?.V != null).Select(n => n.S.V.Root).Distinct().Where(v => many.Contains(v) && !declared.Contains(v) && !looped.Contains(v)).ToList()) { Group(Type(g)); Var(g); Put(";"); declared.Add(g); }
                if (o.Lines.Count > 2) Begin(o.Start); List(o.Body); if (k.Gives != null) head.T[0] = new(k.Gives, Tone.Type); else if (ret != null) head.T[0] = new(ret.Size == 16 ? "int" : Type(ret), Tone.Type); depth--; Begin(0); Put("}"); if (line.At == 0) line.At = o.Start;
            }
            /// <summary>Declarations of one kind share a line.</summary>
            void Group(string type) { var l = o.Lines.FindLast(x => x.T.Count > 0 && x.In == depth && x.T[0].T == type && x.T[^1].T == ";" && x.T.Count < 24); if (l == null) { Begin(o.Start); Put(type, Tone.Type); Put(" "); } else { line = l; l.T.RemoveAt(l.T.Count - 1); Put(", "); } }
            int Place(int key) { if (p.Is64) { if (key is 1 or 2) return key - 1; if (key is 8 or 9) return key - 6; if (key is >= 32 and < 36) return key - 32; if (key >= Lifter.SLOT + 0x28) return 4 + (key - Lifter.SLOT - 0x28) / 8; return -1; } if (key is 1 or 2) return key - 1; return key >= Lifter.SLOT + 4 ? 2 + (key - Lifter.SLOT - 4) / 4 : -1; }
            int Direct(List<Ex> ex, long c) { int n = 0; foreach (var s in o.Body.SelectMany(q => q.All())) if (s.S?.Kind == Step1.K.Store && s.S.At_.Is(O.Frame) && s.S.At_.Slot == c) n = Math.Max(n, s.S.Size); foreach (var e in ex) foreach (var x in e.All()) if (x.Is(O.Load) && x.A[0].Is(O.Frame) && x.A[0].Slot == c) n = Math.Max(n, x.Size); return n; }
            readonly HashSet<Va> looped = new(); void Loops(List<Node> l, int deep) { foreach (var n in l) { if (n.K == Node.Is.For && n.Init.S.V.Root is var v && !names.ContainsKey(v) && deep < 6) { names[v] = "ijklmn"[deep].ToString() is var s && names.Values.Count(x => x == s || x.StartsWith(s + "_")) is var c && c > 0 ? s + "_" + (c + 1) : s; if (!v.Entry) looped.Add(v); } foreach (var s2 in n.Lists()) Loops(s2, deep + (n.K == Node.Is.For ? 1 : 0)); } }

            // ---- what kind of value each variable holds ----

            void Kinds(List<Ex> ex)
            {
                foreach (var r in only.Keys.Concat(many)) if (r.Key is >= 20 and < 48 && r.Size is 4 or 8) r.Real = true; foreach (var e in f.Entry) if (e.Key is >= 32 and < 48) e.Value.Root.Real = true; var whole = new HashSet<Va>(); var all = o.Body.SelectMany(n => n.All()).ToList();
                bool Set(Ex e, bool real) { while (e.Op is O.Low or O.Zext or O.Sext) e = e.A[0]; if (!e.Is(O.Var)) return false; var r = e.V.Root; if (real) { if (r.Real) return false; if (whole.Contains(r) || r.Size < 4) return false; return r.Real = true; } if (r.Key is >= 20 and < 48) return false; return whole.Add(r); }
                foreach (var x in ex.SelectMany(e => e.All())) { if (x.Is(O.Low) && x.A[0].Is(O.Var)) wide[x.A[0].V.Root] = Math.Max(wide.GetValueOrDefault(x.A[0].V.Root), x.Size); if (x.Op is O.Add or O.Sub or O.Mul or O.Shl or O.Shr or O.Sar or O.Not or O.Neg or O.Div or O.Mod or >= O.Eq and <= O.UGe) foreach (var y in x.A) Set(y, false); if (x.Is(O.Load) || x.Is(O.I2F)) Set(x.A[0], false); if (x.Is(O.Load)) { var (b, _, _) = Split(x.A[0]); if (b.Is(O.Var)) pointer.Add(b.V.Root); } } foreach (var n in o.Body.SelectMany(n => n.All())) if (n.S?.At_ is { } at) { Set(at, false); var (b, _, _) = Split(at); if (b.Is(O.Var)) pointer.Add(b.V.Root); }
                for (bool more = true; more;) { more = false; foreach (var x in ex.SelectMany(e => e.All())) if (x.Op is >= O.FAdd and <= O.FAbs or O.F2I or O.F2IR or O.F2F or >= O.FEq and <= O.FNan) foreach (var y in x.A) more |= Set(y, true); foreach (var (v, s) in only) if (!v.Real && Real(s.E) && !whole.Contains(v)) more = v.Real = true; foreach (var n in all) if (n.S is { Kind: Step1.K.Set } c && c.E.Is(O.Var) && c.V.Root.Real) more |= Set(c.E, true); }
            }
            bool Real(Ex e) => e.Op switch { >= O.FAdd and <= O.FAbs or O.I2F or O.F2F => true, O.Load => e.F && e.Size is 4 or 8, O.Var => e.V.Root.Real, O.Low => e.A[0].Is(O.Var) && e.A[0].V.Root.Real && e.Size >= 4 || e.Is(O.Low) && e.A[0].Is(O.Pack), O.Zext => Real(e.A[0]) && e.A[0].Size >= 4, O.Sel => Real(e.A[1]) || Real(e.A[2]), O.Xor => false, _ => false };
            string Int(int size) => size switch { 1 => "byte", 2 => "short", 4 => "int", 8 => p.Is64 ? "long" : "double", _ => "vec4" }; string Type(Ex e) { if (Real(e)) return e.Size == 8 ? "double" : "float"; if (e.Is(O.Var)) return Type(e.V); if (Class(e) is { } c) return Short(c) + "*"; return Ex.Truth(e) ? "bool" : Int(e.Is(O.Zext) ? e.A[0].Size : e.Size); }
            readonly Dictionary<Va, string> told_ = new(); static string Short(string c) => (c.StartsWith("class ") ? c[6..] + "_class" : c.StartsWith("statics ") ? c[8..] + "_statics" : c.StartsWith("table ") ? c[6..] + "_table" : c) is var s && s.LastIndexOf('.') is var d && d > 0 ? s[(d + 1)..] : s;
            string Type(Va v) { v = v.Root; if (told_.TryGetValue(v, out var known)) return known; if (Class(Ex.Of(v)) is { } c) return Short(c) + "*"; if (v.Real) return (wide.TryGetValue(v, out var rw) ? rw : v.Size) switch { 8 => "double", 4 => "float", _ => "vec4" }; if (v.Size == 16 && only.TryGetValue(v, out var cs) && cs.E?.Is(O.Call) == true) return pointer.Contains(v) ? "ptr" : Int(wide.GetValueOrDefault(v, 4)); if (only.TryGetValue(v, out var s) && s.E != null && Ex.Truth(s.E)) return "bool"; return pointer.Contains(v) && v.Size == ptr ? "ptr" : Int(v.Size); }
            string Class(Ex e)
            {
                if (e.Is(O.Var)) { var r = e.V.Root; if (names.TryGetValue(r, out var called) && k.Typed(called) is { } said) return said; if (cls.TryGetValue(r, out var c)) return c; if (!only.TryGetValue(r, out var s) || s.E == null) return null; cls[r] = null; return cls[r] = Class(s.E); }
                if (e.Is(O.Low) && e.Size == ptr) e = e.A[0]; if (e.Is(O.Var) && e.V.Size == 16) return Class(e); if (e.Is(O.Call) && e.A[0].IsNum) { long to = (long)(ulong)e.A[0].N; if (New(e) is { } made) return made; return k.Answer(to); } if (!e.Is(O.Load) || e.Size != ptr) return null; var (b, i, off) = Split(e.A[0]); if (b.IsNum && i == null) return k.Global((long)(ulong)b.N + off); if (i != null || Class(b) is not { } own) return null; return k.Field(own, (int)off, ptr)?.target;
            }
            /// <summary>The class a call makes a new object of: the runtime's own function for it is handed the class, and has no name of its own in Mono.</summary>
            string New(Ex e)
            {
                if (!k.Sharp || e.A.Length < 2 || !e.A[0].IsNum) return null; var n = k.Name((long)(ulong)e.A[0].N); if (n == "il2cpp_new") return Class(e.A[1]) is { } c && c.StartsWith("class ") ? c[6..] : null; return n == null && e.A[1].IsNum && e.A[1].Size == ptr && k.Handle((long)(ulong)e.A[1].N)?.name is { } h && h.StartsWith("table ") && e.A.Length == 2 ? h[6..] : null;
            }
            /// <summary>A number compared with or put in a field that holds one of a list of names.</summary>
            string Listed(Ex side, Ex num)
            {
                if (!num.IsNum) return null; while (side.Op is O.Zext or O.Sext or O.Low) side = side.A[0]; if (side.Is(O.Var)) { if (!only.TryGetValue(side.V.Root, out var s) || s.E == null) return null; side = s.E; while (side.Op is O.Zext or O.Sext or O.Low) side = side.A[0]; } if (!side.Is(O.Load)) return null; var (b, i, off) = Split(side.A[0]); return i == null && !b.IsNum && Class(b) is { } c ? k.Word(c, (int)off, (long)(ulong)num.N, num.Size) : null;
            }
            /// <summary>An address as an object, an index, and a distance.</summary>
            (Ex b, Ex i, long off) Split(Ex e)
            {
                var r = Split1(e); if (r.b.Is(O.Low) && r.b.A[0].Is(O.Var)) r.b = r.b.A[0]; return r;
            }
            (Ex b, Ex i, long off) Split1(Ex e)
            {
                long off = 0; if (e.IsNum) return (e, null, 0); if (e.Is(O.Add) && e.A[1].IsNum) { off = e.A[1].I; e = e.A[0]; if (off > 0x100000 && a != null && off >= a.Base && off < a.Base + a.Module.Size) return (Ex.Num(off, ptr), e, 0); } if (!e.Is(O.Add)) return e.Is(O.Mul) && off != 0 ? (Ex.Num(off, ptr), e, 0) : (e, null, off);
                Ex x = e.A[0], y = e.A[1]; bool Index(Ex q) => q.Is(O.Mul) || q.Op is O.Sext or O.Zext; bool Good(Ex q) => q.Is(O.Load) && q.Size == ptr || q.Is(O.Var) && pointer.Contains(q.V.Root) || q.Is(O.Frame) || q.IsNum; if (Index(x) && !Index(y) || Good(y) && !Good(x)) (x, y) = (y, x); return (x, y, off);
            }

            // ---- words ----

            void Begin(long at) { line = new Line { At = at, In = depth }; o.Lines.Add(line); } void Put(string t, Tone c = Tone.Plain, long to = 0, string id = null) => line.T.Add(new(t, c, to, id));
            string Name(Va v) { v = v.Root; if (!names.TryGetValue(v, out var n)) { if (v.Entry) n = Unset(v); else { int i = names.Values.Count(x => x.StartsWith("v")) + 1; n = "v" + i; } names[v] = n; } return n; }
            string Unset(Va v) => v.Key switch { < 16 => new[] { "eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15" }[v.Key] is var r && p.Is64 && r[0] == 'e' ? "r" + r[1..] : new[] { "eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15" }[v.Key], 16 => "flags", < 32 => "st" + (v.Key - 20), < 64 => "xmm" + (v.Key - 32), _ => "stack_" + (v.Key - Lifter.SLOT).ToString("X").Replace("FFFF", "") };
            void Var(Va v) { var n = Name(v); Put(k.Renamed(n) ?? n, n == "this" ? Tone.Word : Tone.Variable, 0, n); } void Declare(Va v) { Put(Type(v), Tone.Type); Put(" "); Var(v); }
            string Local(long c) => c < -Lifter.Far / 2 && c > -Lifter.Far * 3 / 2 ? Local(c + Lifter.Far) : c > 0 ? "arg_" + c.ToString("X") : "local_" + (-c).ToString("X");

            void List(List<Node> l) { foreach (var n in l) Write(n); }
            void Block(List<Node> l) { Begin(l.Count > 0 ? l[0].At : line.At); Put("{"); depth++; List(l); depth--; Begin(l.Count > 0 ? l[^1].At : line.At); Put("}"); }
            void Inner(List<Node> l) { if (l.Count == 1 && l[0].K is not (Node.Is.If or Node.Is.Loop or Node.Is.While or Node.Is.DoWhile or Node.Is.For or Node.Is.Switch or Node.Is.Label)) { depth++; Write(l[0]); depth--; } else Block(l); }
            void Write(Node n)
            {
                switch (n.K)
                {
                    case Node.Is.Step: Begin(n.At); Step(n.S); if (n.S.Kind == Step1.K.Set && string.Concat(line.T.Select(t => t.T)).Split(" = ") is [var into, var from] && into == from) { o.Lines.RemoveAt(o.Lines.Count - 1); break; } /* the same value in another register */ Put(";"); break; case Node.Is.Return: Begin(n.At); Put("return", Tone.Word); if (n.C != null) { Put(" "); E(n.C, 0, Real(n.C)); } Put(";"); break; case Node.Is.Break: Begin(n.At); Put("break", Tone.Word); Put(";"); break; case Node.Is.Continue: Begin(n.At); Put("continue", Tone.Word); Put(";"); break; case Node.Is.Goto: Begin(n.At); Put("goto", Tone.Word); Put(" "); Put("L" + n.Id, Tone.Name, f.Parts[n.Id].At); Put(";"); break;
                    case Node.Is.Label: depth--; Begin(f.Parts[n.Id].At); Put("L" + n.Id, Tone.Name); Put(":"); depth++; break; case Node.Is.If: Begin(n.At); If(n); break;
                    case Node.Is.Loop: Begin(n.At); Put("while", Tone.Word); Put(" ("); Put("true", Tone.Word); Put(")"); Inner(n.A); break; case Node.Is.While: Begin(n.At); Put("while", Tone.Word); Put(" ("); E(n.C, 0); Put(")"); if (n.A.Count == 0) Put(";"); else Inner(n.A); break; case Node.Is.DoWhile: Begin(n.At); Put("do", Tone.Word); Block(n.A); Begin(n.A.Count > 0 ? n.A[^1].At : n.At); Put("while", Tone.Word); Put(" ("); E(n.C, 0); Put(");"); break;
                    case Node.Is.For: Begin(n.At); Put("for", Tone.Word); Put(" ("); if (looped.Contains(n.Init.S.V.Root) && declared.Add(n.Init.S.V.Root)) { Put(Type(n.Init.S.V), Tone.Type); Put(" "); } Step(n.Init.S); Put("; "); E(n.C, 0); Put("; "); Step(n.Next.S); Put(")"); Inner(n.A); break;
                    case Node.Is.Switch: Begin(n.At); Put("switch", Tone.Word); Put(" ("); { var e = n.C; long add = 0; if (e.Is(O.Add) && e.A[1].IsNum && e.A[1].I is > -100000 and < 100000) { add = -e.A[1].I; e = e.A[0]; } E(e, 0); Put(")"); Begin(n.At); Put("{"); depth++; foreach (var (values, body) in n.Cases) { if (body.Count == 0) continue; Begin(body.Count > 0 ? body[0].At : n.At); for (int i = 0; i < values.Count; i++) { if (i > 0) { Put(" "); if (line.T.Count > 40) Begin(line.At); } int j = i; while (j + 1 < values.Count && values[j + 1] == values[j] + 1) j++; Put("case", Tone.Word); Put(" "); Case(values[i] + add); if (j > i + 1) { Put(" .. "); Case(values[j] + add); i = j; } Put(":"); } depth++; List(body); if (body.Count == 0 || !body[^1].Ends) { Begin(body.Count > 0 ? body[^1].At : n.At); Put("break", Tone.Word); Put(";"); } depth--; } depth--; Begin(n.At); Put("}"); } break;
                }
            }
            void Case(long v) => Put(v is >= 32 and < 127 ? $"{v} '{((char)v == '\'' ? "\\'" : ((char)v).ToString())}'" : v.ToString(), Tone.Number);
            void If(Node n) { Put("if", Tone.Word); Put(" ("); E(n.C, 0); Put(")"); Inner(n.A); if (n.B.Count == 0) return; Begin(n.B[0].At); Put("else", Tone.Word); if (n.B.Count == 1 && n.B[0].K == Node.Is.If) { Put(" "); If(n.B[0]); } else Inner(n.B); }

            bool table; void Step(Step1 s)
            {
                table = s.Kind == Step1.K.Store && s.E.IsNum && s.Size == ptr && a != null && (p.Is64 ? s.E.I : (long)(uint)s.E.N) is var vt && vt >= a.Base && vt < a.Base + a.Module.Size && f.Fixed(vt) && p.TryRead(vt, ptr, out var vf) && a.IsCode((int)((p.Is64 ? BitConverter.ToInt64(vf) : BitConverter.ToUInt32(vf)) - a.Base));
                if (s.Kind == Step1.K.Do) { E(s.E, 0); return; } bool real = s.Kind == Step1.K.Store ? Real(s.E) || s.E.IsNum && StoresReal(s) : s.V.Root.Real; Action left = s.Kind == Step1.K.Store ? () => Place(s.At_, s.Size, real) : () => Var(s.V); bool Me(Ex e) => s.Kind == Step1.K.Store ? e.Is(O.Load) && e.Size == s.Size && e.A[0].Same(s.At_) : e.Is(O.Var) && e.V.Root == s.V.Root;
                if (s.V != null && !many.Contains(s.V.Root) && declared.Add(s.V.Root)) { var ty = Type(s.V); Put(ty, Tone.Type); Put(" "); left(); Put(" = "); E(s.E.Is(O.Ins) && ty == "float" ? s.E.A[1] : s.E, 0, real || ty == "float"); return; }
                var op = s.E.Op switch { O.Add => "+", O.Sub => "-", O.Mul => "*", O.And => "&", O.Or => "|", O.Xor => "^", O.Shl => "<<", O.Sar => ">>", O.FAdd => "+", O.FSub => "-", O.FMul => "*", O.FDiv => "/", O.Div => "/", _ => null }; if (op == "^" && real) op = null; if (op != null && Me(s.E.A[0]) && !s.At_.HasCall()) { var y = s.E.A[1]; if (s.E.Is(O.Add) && y.IsNum && y.I < 0) { op = "-"; y = Ex.Num((UInt128)0 - y.N, y.Size); } left(); if (y.IsNum && y.I == 1 && s.E.Op is O.Add) { Put(op + op); return; } Put($" {op}= "); E(y, 0, real); return; }
                if (s.V != null && s.E.Is(O.Ins) && Type(s.V) == "float") { left(); Put(" = "); E(s.E.A[1], 0, true); return; }
                left(); table = false; Put(" = "); if (s.Kind == Step1.K.Store && Listed(Ex.Load(s.At_, s.Size), s.E) is { } word) Put(word, Tone.Number); else E(s.E, 0, real);
            }
            /// <summary>A plain zero says nothing about its kind; what else is read from or written to the same place does.</summary>
            bool StoresReal(Step1 s) { reals ??= o.Body.SelectMany(n => n.All()).SelectMany(n => new[] { n.S?.E, n.C, n.S?.Kind == Step1.K.Store && Real(n.S.E) ? Ex.Load(n.S.At_, n.S.Size, true) : null }).Where(e => e != null).SelectMany(e => e.All()).Where(e => e.Is(O.Load) && e.F).Select(e => (e.A[0], e.Size)).ToList(); return reals.Any(r => r.Size == s.Size && r.at.Same(s.At_)); }
            List<(Ex at, int Size)> reals;

            /// <summary>A place in memory, written the way a programmer would have reached it.</summary>
            void Place(Ex at, int size, bool real)
            {
                if (at.Is(O.Frame)) { Put(Local(at.Slot), Tone.Variable); if (arrays.ContainsKey(at.Slot)) Put("[0]"); return; } var (b, i, off) = Split(at); string kind = real ? size == 8 ? "double" : "float" : size switch { 1 => "byte", 2 => "short", 4 => "int", 8 => "ptr", _ => "vec" };
                if (b.IsNum) { Global((long)(ulong)b.N + off); if (i != null) { Put("["); Index(i, size); Put("]"); } return; } int scale = 0; scale = i == null ? 0 : i.Is(O.Mul) && i.A[1].IsNum ? (int)i.A[1].I : 1;
                if (b.Is(O.Frame)) { Put(Local(b.Slot + off), Tone.Variable); if (i != null) { int unit = arrays.GetValueOrDefault(b.Slot + off, 1); Put("["); if (scale == unit) Index(i, unit); else E(i, 0); Put("]"); } return; } if (i != null && scale != size) { Put("("); E(b, 11); Put(" + "); E(i, 11); Put(")"); if (off == 0) { Put("->"); Put(kind + "_0", Tone.Field); return; } } else if (i != null && off == 0) { E(b, 15); Put("["); Index(i, size); Put("]"); return; } else E(b, 15);
                var c = i == null ? Class(b) : null; var known = c != null ? k.Field(c, (int)off, size) : null; var id = i != null ? null : c ?? (b.Is(O.Var) ? "?" + Name(b.V) : null); if (id != null) id += $">{off}>{size}{(real ? "r" : "")}"; Put("->"); Put(known?.name ?? (off == 0 && table ? "vtable" : kind + "_" + (off < 0 ? "m" + (-off).ToString("X") : off.ToString("X"))), Tone.Field, 0, id); if (i != null && scale == size) { Put("["); Index(i, size); Put("]"); }
            }
            void Index(Ex i, int size) { if (i.Is(O.Mul) && i.A[1].IsNum && i.A[1].I == size) i = i.A[0]; while (i.Op is O.Sext or O.Zext) i = i.A[0]; E(i, 0); }
            void Global(long at) { var n = k.Name(at); Put(n?.Split('!')[^1] ?? (a == null || at < a.Base || at >= a.Base + a.Module.Size ? "*0x" + at.ToString("X") : (a.IsCode((int)(at - a.Base)) ? "sub_" : "data_") + (at - a.Base).ToString("X")), Tone.Name, at); }

            void E(Ex e, int prec, bool real = false)
            {
                void Two(string op, int pr, bool r = false, bool u = false) { bool par = pr < prec; if (par) Put("("); if (u && !Big(e.A[0])) Put("(uint)"); E(e.A[0], u ? 14 : pr, r); Put($" {op} "); if (pr == 8 && Listed(e.A[0], e.A[1]) is { } word) { Put(word, Tone.Number); if (par) Put(")"); return; } E(e.A[1], pr + 1, r); if (par) Put(")"); } static bool Big(Ex x) => x.IsNum || x.Is(O.Zext);
                void Fn(string name, params Ex[] a) { Put(name, Tone.Name); Put("("); for (int i = 0; i < a.Length; i++) { if (i > 0) Put(", "); E(a[i], 0); } Put(")"); } void Cast(string t, Ex x, bool r = false) { bool par = prec > 14; if (par) Put("("); Put("("); Put(t, Tone.Type); Put(")"); E(x, 14, r); if (par) Put(")"); } void One(string op, bool r = false) { bool par = prec > 14; if (par) Put("("); Put(op); E(e.A[0], 14, r); if (par) Put(")"); }
                switch (e.Op)
                {
                    case O.Num: Number(e, real); return; case O.Var: if (!real && e.V.Root.Real && e.Size <= 8 && prec > 0 && prec < 15) { } Var(e.V); return; case O.Frame: Put("&"); Put(Local(e.Slot), Tone.Variable); return; case O.Undef: Put("unknown", Tone.Word); return;
                    case O.Load: { if (e.A[0].IsNum && Constant(e, real || e.F)) return; if (e.A[0].IsNum && e.Size == ptr && k.Literal((long)(ulong)e.A[0].N) is { } words) { Quote2(words, (long)(ulong)e.A[0].N); return; } Place(e.A[0], e.Size, real || e.F && e.Size <= 8); return; }
                    case O.Low: if (real && e.A[0].Op is O.Var or O.Call) { E(e.A[0], prec, true); return; } if (e.A[0].Is(O.Var) && e.A[0].V.Size == 16 && only.TryGetValue(e.A[0].V.Root, out var d) && d.E != null && d.E.Impure || e.A[0].Is(O.Call)) { E(e.A[0], prec, real); return; } if (real && e.A[0].Is(O.Load)) { E(e.A[0], prec, true); return; } Cast(real ? e.Size == 8 ? "double" : "float" : Int(e.Size), e.A[0]); return;
                    case O.Zext: case O.Sext: E(e.A[0], prec, real); return; case O.Ins: Fn("insert" + e.A[1].Size * 8, e.A); return; case O.Not: One("~"); return; case O.Neg: One("-"); return; case O.LNot: One("!"); return; case O.FNeg: One("-", true); return;
                    case O.Add: if (e.A[1].IsNum && e.A[1].I < 0 && e.A[1].I > int.MinValue) { bool par = 11 < prec; if (par) Put("("); E(e.A[0], 11); Put(" - "); Number(Ex.Num((UInt128)0 - e.A[1].N, e.Size), false); if (par) Put(")"); return; } Two("+", 11); return; case O.Sub: Two("-", 11); return; case O.Mul: Two("*", 12); return; case O.Div: Two("/", 12); return; case O.Mod: Two("%", 12); return; case O.UDiv: Two("/", 12, false, true); return; case O.UMod: Two("%", 12, false, true); return;
                    case O.And when e.A[1].IsNum && e.A[0].Is(O.Load) && e.A[1].N is var bit && System.Numerics.BitOperations.PopCount((ulong)bit) == 1 && Split(e.A[0].A[0]) is var (bo, bi, bat) && bi == null && Class(bo) is { } bc && k.Bit(bc, (int)bat, (long)(ulong)bit) is { } flag: E(bo, 15); Put("->"); Put(flag, Tone.Field); return;
                    case O.And: Two("&", 7); return; case O.Or: Two("|", 5); return; case O.Xor: if (real && e.A[1].IsNum && e.A[1].N == UInt128.One << e.Size * 8 - 1) { bool par = prec > 14; if (par) Put("("); Put("-"); E(e.A[0], 14, true); if (par) Put(")"); return; } Two("^", 6); return; case O.Shl: Two("<<", 10); return; case O.Shr: Two(">>", 10, false, true); return; case O.Sar: Two(">>", 10); return;
                    case O.FAdd: Two("+", 11, true); return; case O.FSub: Two("-", 11, true); return; case O.FMul: Two("*", 12, true); return; case O.FDiv: Two("/", 12, true); return; case O.FMin: FnR("min"); return; case O.FMax: FnR("max"); return; case O.FSqrt: FnR("sqrt"); return; case O.FAbs: FnR("abs"); return; case O.FNan: FnR("isnan"); return;
                    case O.I2F: Cast(e.Size == 8 ? "double" : "float", e.A[0]); return; case O.F2F: if (e.Size == 8 && e.A[0].Is(O.Load)) { E(e.A[0], prec, true); return; } Cast(e.Size == 8 ? "double" : "float", e.A[0], true); return; case O.F2I: Cast(Int(e.Size), e.A[0], true); return; case O.F2IR: FnR("round"); return;
                    case O.Eq: Two("==", 8, Real(e.A[0])); return; case O.Ne: if (e.A[1].IsNum && e.A[1].N == 0 && prec <= 3 && (e.A[0].Is(O.Call) || e.A[0].Is(O.Low) && e.A[0].A[0].Is(O.Call))) { E(e.A[0], prec); return; } Two("!=", 8, Real(e.A[0])); return; case O.Lt: Two("<", 9); return; case O.Le: Two("<=", 9); return; case O.Gt: Two(">", 9); return; case O.Ge: Two(">=", 9); return;
                    case O.ULt: Two("<", 9, false, true); return; case O.ULe: Two("<=", 9, false, true); return; case O.UGt: Two(">", 9, false, true); return; case O.UGe: Two(">=", 9, false, true); return; case O.FEq: Two("==", 8, true); return; case O.FNe: Two("!=", 8, true); return; case O.FLt: Two("<", 9, true); return; case O.FLe: Two("<=", 9, true); return; case O.FGt: Two(">", 9, true); return; case O.FGe: Two(">=", 9, true); return;
                    case O.LAnd: Two("&&", 3); return; case O.LOr: Two("||", 2); return; case O.Sel: { bool par = prec > 1; if (par) Put("("); E(e.A[0], 2); Put(" ? "); E(e.A[1], 2, real); Put(" : "); E(e.A[2], 2, real); if (par) Put(")"); return; }
                    case O.MulHi: case O.UMulHi: Fn("mulhigh", e.A); return; case O.Rol: Fn("rotl", e.A); return; case O.Ror: Fn("rotr", e.A); return; case O.IDiv: case O.UDiv2: Fn("div" + e.Size * 16, e.A); return; case O.IMod: case O.UMod2: Fn("mod" + e.Size * 16, e.A); return;
                    case O.Cond: Fn("flag_" + (Cc)(int)e.N, e.A); return; case O.Flags: Fn("flags_" + e.Name, e.A); return; case O.Pack: if (e.N != 0 || e.Name is "shufps" or "pshufd") Fn(e.Name, e.A.Append(Ex.Num(e.N, 4)).ToArray()); else Fn(e.Name, e.A); return; case O.Cookie: Put("cookie", Tone.Word); return;
                    case O.Asm: if (e.A.Length == 0) Put(e.Name, Tone.Name); else Fn(e.Name, e.A); return; case O.Call: Call(e); return;
                }
                void FnR(string name) { Put(name, Tone.Name); Put("("); for (int i = 0; i < e.A.Length; i++) { if (i > 0) Put(", "); E(e.A[i], 0, true); } Put(")"); }
                Fn(e.Op.ToString(), e.A);
            }
            void Call(Ex e)
            {
                var to = e.A[0]; if (New(e) is { } made) { Put("new", Tone.Word); Put(" "); Put(Short(made), Tone.Type); Put("()"); return; }
                if (to.Is(O.Load) && Split(to.A[0]) is var (dg, di, doff) && di == null && Class(dg) is { } dc && k.Field(dc, (int)doff, ptr)?.name == "invoke_impl") // a delegate: what it carries for itself goes along, but isn't anything the game passes
                {
                    bool Part(Ex x, string n) => x.Is(O.Load) && Split(x.A[0]) is var (q, qi, qo) && qi == null && q.Same(dg) && k.Field(dc, (int)qo, ptr)?.name == n; var give = e.A.Skip(1).ToList(); int cut = give.FindIndex(x => Part(x, "method")); if (cut < 0) cut = give.FindIndex(x => x.Same(dg)) is var self and > 0 ? self : give.Count; E(dg, 15); Put("("); for (int i = 1; i < cut; i++) { if (i > 1) Put(", "); E(give[i], 0, Real(give[i])); } Put(")"); return;
                }
                if (k.Sharp && to.Is(O.Load) && Split(to.A[0]) is var (s2, si2, o2) && si2 == null && (s2.Is(O.Var) && only.TryGetValue(s2.V.Root, out var sd) && sd.E != null ? sd.E : s2) is var row && row.Is(O.Load) && Split(row.A[0]) is var (s1, si1, o1) && si1 == null && Class(s1) is { } rec && rec.StartsWith("class ") && k.Slot(rec[6..], o1, o2) is var hit and not 0 && k.Name(hit) is { } sn && e.A.Length > 1)
                {
                    int count = k.Sign(hit)?.Count ?? e.A.Length - 1; E(e.A[1], 15); Put("->"); Put(sn[(sn.LastIndexOf('.') + 1)..], Tone.Name, hit); Put("("); for (int i = 2; i < e.A.Length && i <= count; i++) { if (i > 2) Put(", "); E(e.A[i], 0, Real(e.A[i])); } Put(")"); return;
                }
                if (k.Sharp && to.IsNum && k.Name((long)(ulong)to.N) is var plain && (plain == null || plain.StartsWith("Shared"))) { int by = Array.FindLastIndex(e.A, x => x.Is(O.Load) && x.A[0].IsNum && k.Name((long)(ulong)x.A[0].N)?.EndsWith("_method") == true); if (by > 0) { Put(k.Name((long)(ulong)e.A[by].A[0].N)[..^7], Tone.Name, (long)(ulong)to.N); Put("("); for (int i = 1; i < by; i++) { if (i > 1) Put(", "); E(e.A[i], 0, Real(e.A[i])); } Put(")"); return; } } // code shared by many types is told which one it works for
                if (to.IsNum) { long there = (long)(ulong)to.N; if (k.Name(there) == null && a?.Holds(there) != true) Put("sub_" + there.ToString("X"), Tone.Name, there); else Global(there); } else if (to.Is(O.Load) && to.A[0].IsNum) Global((long)(ulong)to.A[0].N);
                else if (to.Is(O.Load) && Split(to.A[0]) is var (b0, i, off) && i == null && (b0.Is(O.Var) && only.TryGetValue(b0.V.Root, out var vd) && vd.E != null ? vd.E : b0) is var b && b.Is(O.Load) && Split(b.A[0]) is var (own, i2, zero) && i2 == null && zero == 0 && !own.IsNum) { E(own, 15); Put("->"); long real = Class(own) is { } oc ? k.Virtual(oc, (int)(off / ptr)) : 0; Put((real == 0 ? null : k.Name(real)) ?? "vfunc_" + off / ptr, real == 0 ? Tone.Field : Tone.Name, real); } else { Put("("); E(to, 14); Put(")"); }
                long code = to.IsNum ? (long)(ulong)to.N : to.Is(O.Load) && to.A[0].IsNum ? (long)(ulong)to.A[0].N : 0; var called = code != 0 && k.Hints && (a == null || a.Imports.ContainsKey((int)(code - a.Base)) || a.IsLibrary(code) || !a.Holds(code)) ? k.Name(code) : null; var takes = PCEngine.Takes.Of(called); int n = e.A.Length; if (takes != null && p.Is64 && !takes.Contains("...") && n - 1 > takes.Length) n = takes.Length + 1; // leftovers in registers look like more
                Put("("); for (int i = 1; i < n; i++)
                {
                    if (i > 1) Put(", "); int was = line.T.Count; E(e.A[i], 0, Real(e.A[i])); if (takes == null || i > takes.Length || takes[i - 1] is "" or "...") continue; var put = line.T.Skip(was).ToList(); if (!put.All(b => b.C is Tone.Plain or Tone.Number or Tone.Real) || !put.Any(b => b.C != Tone.Plain)) continue; // only a bare number needs saying what it is
                    if (e.A[i].IsNum && PCEngine.Takes.Number(called, takes[i - 1], (long)(ulong)e.A[i].N) is { } word) { line.T.RemoveRange(was, line.T.Count - was); Put(word, Tone.Number); } else if (takes.Length > 1 && e.A[i].IsNum) line.T.Insert(was, new(takes[i - 1] + ": ", Tone.Hint));
                }
                Put(")");
            }
            bool Constant(Ex e, bool real)
            {
                long at = (long)(ulong)e.A[0].N; if (a == null) { if (e.Size is not (4 or 8) || !f.Fixed(at) || !p.TryRead(at, e.Size, out var j)) return false; Number(Ex.Num(e.Size == 8 ? BitConverter.ToUInt64(j) : BitConverter.ToUInt32(j), e.Size), real); return true; } if (at < a.Base || at >= a.Base + a.Module.Size) return false; if (a.Imports.TryGetValue((int)(at - a.Base), out var n)) { Put(n.Split('!')[^1], Tone.Name, at); return true; } if (!f.Fixed(at) || !p.TryRead(at, e.Size, out var b)) return false; if (e.Size == 16) { Number(Ex.Num(new UInt128(BitConverter.ToUInt64(b, 8), BitConverter.ToUInt64(b, 0)), 16), false); return true; } if (e.Size > 8) return false; Number(Ex.Num(b.Length == 8 ? BitConverter.ToUInt64(b) : b.Length == 4 ? BitConverter.ToUInt32(b) : b.Length == 2 ? BitConverter.ToUInt16(b) : b[0], e.Size), real); return true;
            }
            void Quote2(string str, long at) => Put("\"" + (str.Length > 60 ? str[..59] + "\u2026" : str).Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"", Tone.Text, at);
            void Number(Ex e, bool real)
            {
                if (real && e.Size is 4 or 8) { var d = Sums.Real(e.N, e.Size); Put(e.Size == 4 ? ((float)d).ToString("R", CultureInfo.InvariantCulture) is var s && (s.Contains('.') || s.Contains('E') || !float.IsFinite((float)d)) ? s + "f" : s + ".0f" : d.ToString("R", CultureInfo.InvariantCulture) is var t && (t.Contains('.') || t.Contains('E') || !double.IsFinite(d)) ? t : t + ".0", Tone.Real); return; }
                long v = e.I, at = p.Is64 ? v : (long)(ulong)e.N; if (e.Size == ptr && at > 0x10000 && (a == null || !a.Holds(at)) && k.Handle(at) is { } h) { if (h.text != null) Quote2(h.text, at); else Put(Short(h.name), Tone.Type, at); return; } if (e.Size == ptr && a != null && at >= a.Base + 0x1000 && at < a.Base + a.Module.Size) { if (k.Text(at) is { } str) { Put("\"" + (str.Length > 60 ? str[..59] + "\u2026" : str).Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"", Tone.Text, at); return; } if (!a.IsCode((int)(at - a.Base))) Put("&"); Global(at); return; }
                if (e.Size > 8) { Put(e.N == 0 ? "0" : "0x" + e.N.ToString("X"), Tone.Number); return; } if (e.Size == 4 && v is > 0x10000 or < -0x10000 && BitConverter.UInt32BitsToSingle((uint)e.N) is var asReal && Math.Abs(asReal) is > 0.0009f and < 1e7f && asReal.ToString("R", CultureInfo.InvariantCulture).Length <= 7) { Put(asReal.ToString("R", CultureInfo.InvariantCulture) is var rs && rs.Contains('.') ? rs + "f" : rs + ".0f", Tone.Real); return; } Put(v is > -65536 and < 65536 ? v.ToString() : "0x" + ((ulong)e.N).ToString("X"), Tone.Number);
            }
        }
    }
    static class MoreEx { public static bool HasCall(this Ex e) => e != null && e.Impure; }
}
