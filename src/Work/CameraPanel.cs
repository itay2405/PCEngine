using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCEngine
{
    public partial class Session
    {
        /// <summary>What may be the camera; null before a search.</summary>
        public List<Cameras.Shot> Shots
        {
            get; private set;
        }
        CancellationTokenSource shooting; public int ShotRounds
        {
            get; private set;
        }
        public event Action ShotsChanged; public bool Shooting => shooting != null;
        public async Task<string> FindCamera(IProgress<double> progress = null)
        {
            if (Game is not { } p)
                return "Choose a game first.";
            if (shooting != null)
                return "The search is still running.";
            var c = shooting = new();
            ShotsChanged?.Invoke();
            try
            {
                var l = await Task.Run(() => Cameras.Find(p, progress, c.Token));
                if (Game != p)
                    return null;
                Shots = l;
                ShotRounds = 0;
                return l.Count == 0 ? "No camera was found. Be in the game itself, not in a menu, and look somewhere slanted." : null;
            }
            catch (OperationCanceledException) { return null; }
            finally { shooting = null; ShotsChanged?.Invoke(); }
        }
        public async Task<string> NextCamera(bool turned)
        {
            if (Game is not { } p || Shots == null)
                return "Search first.";
            if (shooting != null)
                return "The search is still running.";
            var c = shooting = new();
            try
            {
                var old = Shots;
                var l = await Task.Run(() => Cameras.Next(p, old, turned));
                if (Game != p)
                    return null;
                if (l.Count == 0)
                {
                    return turned ? "None of them turned, so the list stays as it was. Turn the camera in the game, then press this." : "All of them moved, so the list stays as it was.";
                }
                Shots = l;
                ShotRounds++;
                return null;
            }
            finally { shooting = null; ShotsChanged?.Invoke(); }
        }
        public void StopCamera() => shooting?.Cancel(); void ForgetCamera()
        {
            shooting?.Cancel();
            Shots = null;
            ShotRounds = 0;
        }
    }

    /// <summary>Finds the camera, says where it is and looks, and where on the screen any place in the world is.</summary>
    public sealed class CameraPanel : PageBase
    {
        public static string Say((double x, double y, double z) v, string f = "0.##") => string.Join(", ", new[] { v.x, v.y, v.z }.Select(n => Math.Abs(n) < .005 ? "0" : n.ToString(f, CultureInfo.InvariantCulture)));
        public sealed class R : INotifyPropertyChanged
        {
            public Cameras.Shot C; public string What => C.Sort == Cameras.Sort.Screen ? "World to screen" : "View or object"; public string Eye => Say(C.Eye); public string Looks => Say(C.Looks); public string Angle => C.Sort == Cameras.Sort.Screen ? C.Angle.ToString("0", CultureInfo.InvariantCulture) + "\u00B0" : ""; public string Place => S.Shapes?.Place(C.At) ?? C.At.ToString("X");
            public event PropertyChangedEventHandler PropertyChanged; public void Tell() => PropertyChanged?.Invoke(this, new(null));
        }
        readonly Table<R> t = new("matrices", "Filter by address or kind", r => r.Place + " " + r.What, new() { Head = "What", Path = "What", Width = 104, Key = r => (int)r.C.Sort }, new() { Head = "Camera is at", Path = "Eye", Mono = true, Tone = "DReal", Key = r => r.C.Eye.x }, new() { Head = "Looks along", Path = "Looks", Width = 170, Mono = true, Tone = "DReal", Key = r => r.C.Looks.x }, new() { Head = "Angle", Path = "Angle", Width = 48, Tone = "Muted", Right = true, Key = r => r.C.Angle }, new() { Head = "Address", Path = "Place", Width = 150, Mono = true, Tone = "Faint", Key = r => r.C.At });
        readonly TextBlock says = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 2) }, sees = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) }; readonly TextBox place = new() { Width = 170, Tag = "x, y, z or an address" }; readonly Button start, turned, still; int beat; const int Show = 2000; R picked; List<R> rows = new();
        public CameraPanel()
        {
            Button B(string text, string tip, Func<Task<string>> a, string style)
            {
                var b = new Button { Content = text, ToolTip = tip, Style = (Style)Bits.Res(style), Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 6) };
                b.Click += async (s, e) => { if (await a() is { } bad) W.Say(bad); };
                return b;
            }
            start = B("Find the camera", "Search the game's memory for camera matrices", () => S.FindCamera(), "Primary");
            turned = B("I turned", "Keep only what turned since your last answer", () => S.NextCamera(true), "Primary");
            still = B("I stood still", "Drop what turned since your last answer", () => S.NextCamera(false), "Ghost");
            var row = new WrapPanel { Margin = new Thickness(10, 6, 10, 0) };
            foreach (var b in new[] { turned, still, start })
                row.Children.Add(b);
            says.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            sees.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            place.Style = (Style)Bits.Res("FilterBox");
            System.Windows.Automation.AutomationProperties.SetName(place, "Place in the world");
            place.ToolTip = "A place in the world as three numbers, or the address of three floats in a row, like an enemy's position";
            place.TextChanged += (s, e) => See();
            var foot = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8, 4, 4, 4), Child = Bits.Dock((new TextBlock { Text = "On screen:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, System.Windows.Controls.Dock.Left), (place, System.Windows.Controls.Dock.Left), (sees, System.Windows.Controls.Dock.Left)) };
            foot.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = Bits.Dock((new StackPanel { Children = { says, row } }, System.Windows.Controls.Dock.Top), (foot, System.Windows.Controls.Dock.Bottom), (t, System.Windows.Controls.Dock.Left));
            t.Picked += r => { picked = r; S.Point(r.C.At, this); See(); };
            t.Open += r => { W.Open("hex"); S.Go(r.C.At, this); };
            t.Menu = r => Acts.Address(r.C.At, false).Prepend(Acts.Do("Keep its 16 numbers", "", () => Keep(r.C)));
            S.ShotsChanged += Fill;
            Fill();
        }
        static void Keep(Cameras.Shot c)
        {
            for (int i = 0; i < 16; i++)
                S.Keep(c.At + i * 4, Kind.Float, 0, $"Camera {i / 4 + 1}.{i % 4 + 1}");
        }
        public override void Reset()
        {
            place.Text = "";
            Fill();
        }
        void Fill()
        {
            bool any = S.Shots?.Count > 0, busy = S.Shooting;
            start.Content = any ? "Start over" : "Find the camera";
            start.Style = (Style)Bits.Res(any ? "Ghost" : "Primary");
            start.IsEnabled = S.Game != null && !busy;
            turned.Visibility = still.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            turned.IsEnabled = still.IsEnabled = !busy;
            picked = null;
            says.Text = busy ? "Looking through the game's memory\u2026" : !any ? "The camera turns places in the world into places on the screen. With it you know where the player looks, and can draw over enemies or move the view. Look somewhere slanted in the game, then start." : S.Shots.Count == 1 ? "One is left." : $"{S.Shots.Count:N0} may be it. Turn the camera in the game and press \"I turned\", or wait a moment and press \"I stood still\"." + (S.Shots.Any(x => x.Sort == Cameras.Sort.Screen) ? " \"World to screen\" is the one for drawing over the game." : "");
            rows = any && S.Shots.Count <= Show ? S.Shots.Select(c => new R { C = c }).ToList() : new();
            t.Set(rows);
            t.Empty = any ? $"The list appears at {Show:N0}." : "";
            See();
        }
        void See()
        {
            var c = picked?.C ?? S.Shots?.FirstOrDefault(x => x.Sort == Cameras.Sort.Screen);
            if (place.Text.Trim() == "")
            {
                sees.Text = "Where a place in the world is on the screen.";
                return;
            }
            if (c == null || c.Sort != Cameras.Sort.Screen)
            {
                sees.Text = "This needs a \"World to screen\" matrix.";
                return;
            }
            if (Point(S, place.Text) is not { } q)
            {
                sees.Text = "Type three numbers, or an address of three floats.";
                return;
            }
            sees.Text = c.See(q.x, q.y, q.z) is not { } o ? "Behind the camera." : $"{o.x * 100:0} % across, {o.y * 100:0} % down{(o.x is < 0 or > 1 || o.y is < 0 or > 1 ? " (outside the picture)" : "")}, {o.away:0.#} away";
        }
        /// <summary>Three numbers, or the three floats at an address.</summary>
        public static (double x, double y, double z)? Point(Session s, string text)
        {
            var n = text.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (n.Length == 3 && n.All(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                var v = n.Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                return (v[0], v[1], v[2]);
            }
            long at = s.Game == null ? 0 : s.Find(text.Trim(), out _);
            return at != 0 && s.Game.TryRead(at, 12, out var b) ? (BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4), BitConverter.ToSingle(b, 8)) : null;
        }
        public override void Beat()
        {
            if (beat++ % 4 != 0 || S.Game is not { } p || S.Shooting)
                return;
            foreach (var r in rows.Take(200))
            {
                var old = r.C.M;
                if (Cameras.Read(p, r.C) && !old.AsSpan().SequenceEqual(r.C.M))
                    r.Tell();
            }
            if (place.Text != "")
                See();
        }
    }

    public sealed partial class AiTools
    {
        string Camera(Args a)
        {
            _ = G;
            string bad = null;
            switch (a.Str("do", "list"))
            {
                case "find":
                    bad = On(() => S.FindCamera()).Result;
                    break;
                case "turned":
                    bad = On(() => S.NextCamera(true)).Result;
                    break;
                case "still":
                    bad = On(() => S.NextCamera(false)).Result;
                    break;
                case "list":
                case "screen":
                    break;
                default:
                    throw new ArgumentException("do: find, turned, still, list or screen.");
            }
            if (bad != null)
                throw new InvalidOperationException(bad);
            var l = On(() => S.Shots) ?? throw new InvalidOperationException("Search first (do=find).");
            foreach (var c in l.Take(200))
                Cameras.Read(G, c);
            if (a.Str("do") == "screen")
            {
                var q = On(() => CameraPanel.Point(S, a.Must("place"))) ?? throw new ArgumentException("place: three numbers, or the address of three floats.");
                var c = l.FirstOrDefault(x => x.Sort == Cameras.Sort.Screen) ?? throw new InvalidOperationException("None of them holds the projection.");
                return c.See(q.x, q.y, q.z) is { } o ? $"{o.x * 100:0.0} % across, {o.y * 100:0.0} % down, {o.away:0.##} away" : "Behind the camera.";
            }
            return Lines(l.Select(c => $"{Hex(c.At)}  {(c.Sort == Cameras.Sort.Screen ? $"world to screen, camera at {CameraPanel.Say(c.Eye)}, looks along {CameraPanel.Say(c.Looks)}, {c.Angle:0} degrees high" : $"turn: as a view, camera at {CameraPanel.Say(c.Eye)}; as an object, it stands at {CameraPanel.Say(c.Place)}")}, {(c.Turned ? "rows stored as columns" : "rows stored as rows")}"), a.Int("max", 30), "None.");
        }
    }
}
