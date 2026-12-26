using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PCEngine
{
    /// <summary>A search through the game's functions by what makes them run, the way a value search narrows down addresses.</summary>
    public partial class Session
    {
        Traps ran; HashSet<long> left; public int Rounds
        {
            get; private set;
        }
        public int Left => left?.Count ?? 0; public bool Hunting => ran != null && Debugger?.Attached == true; /// <summary>How many of those left have run since the last answer.</summary>
        public int RanNow => ran?.Hits ?? 0; public IEnumerable<long> LeftNow => left ?? Enumerable.Empty<long>(); public bool RanSince(long at) => nowRan?.Contains(at) == true; HashSet<long> nowRan;
        /// <summary>The library a game's own code is in: Unity's compiled scripts, or the exe.</summary>
        public Analysis Own_ => Studies.FirstOrDefault(a => a.Module.Name is "GameAssembly.dll" or "client.dll") ?? Studies.FirstOrDefault(a => a.Base == Game?.Main?.Base);
        /// <summary>Starts with every function of a module; null when it began, otherwise why not.</summary>
        public string HuntStart(Analysis a = null)
        {
            a ??= Own_;
            if (a == null)
                return Studying != null ? "The game's code is still being read. Try again in a moment." : "No code could be read in this game.";
            if (Frozen || Debugger?.PausedAt != null)
                return "The game is paused. Let it go on first.";
            return HuntWith(a.Starts.Select(s => a.Base + s).Where(x => a.Owner(x) == 0));
        }
        string HuntWith(IEnumerable<long> places)
        {
            try
            {
                left = places.ToHashSet();
                nowRan = null;
                Rounds = 0;
                ran = Debug().Trap(left);
                return null;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or BadAddress) { left = null; ran = null; return e.Message; }
        }
        /// <summary>The answer to "did it happen since the last time?". What ran stays when it did, and goes when it didn't.</summary>
        public string HuntAnswer(bool happened)
        {
            if (!Hunting)
                return "Start first.";
            if (Debugger.PausedAt != null)
                return "The debugger has stopped the game. Let it go on first.";
            var r = ran.Ran.ToHashSet();
            if (happened && r.Count == 0)
                return "Nothing that is left has run since the last answer, so the list stays as it was. It may be done by code outside this module.";
            try
            {
                left = happened ? r : left.Where(x => !r.Contains(x)).ToHashSet();
                nowRan = happened ? r : null;
                Rounds++;
                ran = Debugger.Trap(left);
                return null;
            }
            catch (InvalidOperationException e) { return e.Message; }
        }
        public void HuntStop()
        {
            ran = null;
            if (Debugger?.Attached == true && Debugger.PausedAt == null)
            {
                Debugger.Trap(null);
                if (!Debugger.Points.Any())
                    StopDebug();
            }
        }
        void HuntEnd()
        {
            ran = null;
            left = null;
            nowRan = null;
            Rounds = 0;
        }
    }

    /// <summary>Finds the code behind something the user can do in the game.</summary>
    public sealed class HuntPanel : PageBase
    {
        public sealed class R
        {
            public long At; public Analysis A; public string Name => S.Label(At); public string Place => S.Shapes?.Place(At) ?? At.ToString("X"); public string Size => A == null ? "" : (A.Function(At) is var f ? f.end - f.start : 0).ToString("N0"); public string Uses => A?.CountTo(At).ToString("N0") ?? "";
        }
        readonly Table<R> t = new("functions", "Filter what is left", r => r.Name, new() { Head = "Function", Path = "Name", Mono = true, Tone = "DCode", Key = r => r.Name }, new() { Head = "Address", Path = "Place", Mono = true, Width = 190, Tone = "Faint", Key = r => r.At }, new() { Head = "Bytes", Path = "Size", Width = 54, Tone = "Muted", Right = true, Key = r => r.A?.Function(r.At) is { } f ? f.end - f.start : 0 }, new() { Head = "Uses", Path = "Uses", Width = 48, Tone = "Muted", Right = true, Key = r => r.A?.CountTo(r.At) ?? 0 });
        readonly TextBlock says = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 2) }; readonly Button start, did, not, stop; bool on; const int Show = 5000;
        public HuntPanel()
        {
            Button B(string text, string tip, Action a, string style = "Ghost")
            {
                var b = new Button { Content = text, ToolTip = tip, Style = (Style)Bits.Res(style), Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 6) };
                b.Click += (s, e) => a();
                return b;
            }
            start = B("Start", "Watch every function of the game's code, once each. The game may stutter for a moment.", () => { Tell(S.HuntStart()); Fill(); }, "Primary");
            did = B("It happened", "Keep only what ran since your last answer", () => Answer(true), "Primary");
            not = B("It didn't", "Drop everything that ran since your last answer", () => Answer(false));
            stop = B("Stop", "Take all of it out of the game again. The list stays.", () => { S.HuntStop(); Fill(); });
            says.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var row = new WrapPanel { Margin = new Thickness(10, 6, 10, 0) };
            foreach (var b in new[] { start, did, not, stop })
                row.Children.Add(b);
            var top = new StackPanel { Children = { says, row } };
            Content = Bits.Dock((top, Dock.Top), (t, Dock.Left));
            t.Open += r => S.Go(r.At, this);
            t.Picked += r => S.Point(r.At, this);
            t.Menu = r => Acts.Address(r.At, true);
            S.NamesChanged += () => t.List.Items.Refresh();
            Reset();
        }
        void Tell(string bad)
        {
            if (bad != null)
                W.Say(bad);
        }
        void Answer(bool did)
        {
            Tell(S.HuntAnswer(did));
            Fill();
        }
        public override void Reset()
        {
            t.Set(new());
            Fill();
        }
        void Fill()
        {
            on = S.Hunting;
            start.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            start.Content = S.Rounds > 0 ? "Start again" : "Start";
            did.Visibility = not.Visibility = stop.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Line();
            bool list = S.Rounds > 0 && S.Left <= Show;
            t.Set(list ? S.LeftNow.OrderBy(x => x).Select(x => new R { At = x, A = S.Studies.FirstOrDefault(a => a.Holds(x)) }).ToList() : new());
            t.Empty = !on && S.Rounds == 0 ? "" : S.Rounds == 0 ? "First play a little without doing it, then press \"It didn't\". That drops everything the game does anyway." : S.Left > Show ? $"{S.Left:N0} functions are left. Go on answering; the list appears at {Show:N0}." : "Nothing is left. Start again, and answer right after the thing happened.";
        }
        void Line() => says.Text = on ? $"{S.Left:N0} functions left, {S.RanNow:N0} ran since your last answer." : S.Rounds > 0 && S.Left > 0 ? $"Stopped with {S.Left:N0} functions left." : "Which code runs when you jump, buy or get hit? Do it in the game and answer here whether it happened. What is left is the code that does it.";
        public override void Beat()
        {
            if (on != S.Hunting)
                Fill();
            else if (on)
                Line();
        }
    }

    public sealed partial class AiTools
    {
        string Ran(Args a)
        {
            _ = G;
            string bad = null;
            switch (a.Str("do", "list"))
            {
                case "list":
                    break;
                case "start":
                    {
                        var m = a.Str("module");
                        var an = m == null ? null : S.Studies.FirstOrDefault(x => x.Module.Name.Equals(m, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{m} wasn't read. There is: {string.Join(", ", S.Studies.Select(x => x.Module.Name))}");
                        bad = On(() => S.HuntStart(an));
                        break;
                    }
                case "happened":
                    bad = On(() => S.HuntAnswer(true));
                    break;
                case "not":
                    bad = On(() => S.HuntAnswer(false));
                    break;
                case "stop":
                    On(S.HuntStop);
                    break;
                default:
                    throw new ArgumentException("do: start, happened, not, list or stop.");
            }
            if (bad != null)
                throw new InvalidOperationException(bad);
            return On(() => { var o = new StringBuilder($"{S.Left:N0} functions left after {S.Rounds} answers, {S.RanNow:N0} of them ran since the last one{(S.Hunting ? "" : "; not watching")}."); if (S.Rounds > 0) foreach (var x in S.LeftNow.OrderBy(x => x).Take(a.Int("max", 60))) o.Append($"\n{S.Label(x)}  {S.Shapes.Place(x)}"); return o.ToString(); });
        }
    }
}
