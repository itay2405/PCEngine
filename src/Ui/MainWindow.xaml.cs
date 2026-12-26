using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock.Layout;

namespace PCEngine
{
    public partial class MainWindow : Window
    {
        public static MainWindow Now; public Session Session { get; } = new(); readonly DispatcherTimer toast = new() { Interval = TimeSpan.FromSeconds(6) }; Process practice; readonly HomePage home; internal HomePage Start => home; Session S => Session;
        internal static string Agreed => Path.Combine(Log.Folder, "agreed.txt");

        public MainWindow()
        {
            Now = this;
            InitializeComponent();
            AllowDrop = true;
            Dock.Theme = new HouseTheme();
            Skin.Changed += () => { Dock.Theme = new HouseTheme(); Resize_(); };
            home = new HomePage();
            Home.Child = home;
            SetUpKeys();
            SetUpPanels();
            SetUpRail();
            SetUpMenus();
            SetUpTime();
            Place();
            Keymap.Tip(GearB, "Settings", "settings");
            void Jump() => JumpKey.Text = Keymap.Label("palette");
            Jump();
            Keymap.Changed += Jump;
            S.Said += t => Say(t);
            S.Remade += ShowChanges;
            S.Opened += () => { offered = false; Home.Visibility = Visibility.Collapsed; Everyone(); };
            S.Closed += () => { Everyone(); ShowHome(); };
            S.EngineReady += () => { Header(); Suit(); Offer(); foreach (var p in Live) if (p is ExplorePage) p.Reset(); else if (p is SourcePanel sp) sp.Ready(); else if (p is ConsolePanel cp) cp.Ready(); else if (p is InspectPage { At: not 0 } ip) ip.Open(ip.At, false); if (S.Cursor != 0) Panel<InspectPage>("inspect")?.Follow(S.Cursor, false); };
            S.Tick += () => { if (S.Debugger?.Lines.IsEmpty == false || made.ContainsKey("log")) Panel<LogPanel>("log").Drain(); foreach (var id in OnScreen()) Panel<PageBase>(id).Beat(); if (made.TryGetValue("learn", out var l)) ((LearnPage)l).Check(); Status(); };
            S.Paused += PausedNow;
            S.Studied += a => Status();
            S.NamesChanged += () => { Status(); };
            S.Moved += CursorMoved;
            toast.Tick += (s, e) => { toast.Stop(); Toast.Visibility = Visibility.Collapsed; };
            Closing += (s, e) => { SaveLayout(); S.Close(); Leaving(); };
            StateChanged += (s, e) => { Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default; MaxB.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; };
            foreach (var (glyph, tip, id, act) in new (string, string, string, Action)[] { ("\uE768", "Run", "run", () => S.Debugger?.Run()), ("M7,0 V7 M4,4.5 L7,7.5 L10,4.5", "Step into", "into", () => S.Debugger?.StepInto()), ("M1.5,8 C2,1 11,1 12,7 M9,5 L12.2,7.6 L13.6,3.8", "Step over calls", "over", () => S.Debugger?.StepOver()), ("M7,8 V1 M4,3.7 L7,0.7 L10,3.7", "Run until this function returns", "out", StepOut) })
            {
                var tool = Keymap.Tip(Bits.Word(tip, tip, act), tip, id);
                var face = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph.Length > 1 ? Arrow(glyph) : new TextBlock { Text = glyph, FontFamily = (FontFamily)Bits.Res("Icons"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = id switch { "run" => "Run", "into" => "Step into", "over" => "Step over", _ => "Step out" }, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } } };
                tool.Content = face;
                System.Windows.Automation.AutomationProperties.SetName(tool, tip);
                steps.Add(tool);
                Run.Children.Add(tool);
            }
            Run.Children.Insert(0, why = new TextBlock { Text = "Paused", MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Ui.Brush("Warn"), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0) });
            Run.Children.Insert(1, Keymap.Tip(Bits.Word("Stop here", "Stop the game at the chosen line of code", () => ToggleStop(S.Cursor)), "Stop the game when it gets to the chosen line of code. Again: don't", "stop"));
            Run.Children.Add(leave = Bits.Word("Leave", "Detach the debugger; the game goes on without it", () => { S.StopDebug(); Steps(); Redraw(); }));
            PreviewKeyDown += Keys_;
            PreviewMouseDown += (s, e) => { if (S.Game == null || Settings.IsVisible) return; if (e.ChangedButton == MouseButton.XButton1) S.Back(); else if (e.ChangedButton == MouseButton.XButton2) S.Forward(); else return; e.Handled = true; };
            Everyone();
            ShowHome();
            if (!File.Exists(Agreed))
                Welcome.Visibility = Visibility.Visible;
        }

        void Everyone()
        {
            Header();
            foreach (var p in Live)
                p.Reset();
            bool on = S.Game != null;
            Modes.IsEnabled = JumpB.IsEnabled = Rail.IsEnabled = on;
            Modes.Opacity = Rail.Opacity = on ? 1 : 0.4;
            ShowChanges();
            Status();
        }
        void Header()
        {
            var g = S.Game;
            PickText.Text = S.Title ?? "Choose a game";
            PickMore.Text = g == null ? "" : (g.Is64 ? "64-bit" : "32-bit") + (g.File_ != null ? " file, not running" : "") + (S.Shapes.Engine != null ? "  \u00B7  " + S.Shapes.Engine.Title : "");
            Dot.Fill = Ui.Brush(g == null ? "Faint" : "DReal");
        }
        internal void ShowHome()
        {
            Home.Visibility = Visibility.Visible;
            home.Shown();
        }
        void Status()
        {
            Steps();
            AiB.Content = AiLink.Talking ? "AI connected" : "AI";
            AiB.Foreground = Ui.Brush(AiLink.Talking ? "Good" : "Faint");
            if (S.Game == null)
            {
                StatusText.Text = StatusRight.Text = "";
                return;
            }
            long at = S.Cursor;
            var r = at == 0 ? null : S.Shapes.Region(at);
            var named = at == 0 ? "" : S.InFunction(at) ?? S.Short(at);
            StatusText.Text = at == 0 ? "" : at.ToString("X") + (named == at.ToString("X") ? "" : "   " + named) + (r == null ? "   not in memory" : $"   {S.Shapes.Use(at)}, {r.Rights}");
            StatusRight.Text = S.Studying != null ? $"Reading {S.Studying}\u2026" : string.Join("   ", new[] { S.Debugger?.Attached == true ? S.Debugger.PausedAt != null ? "Paused" : "Debugger in the game" : S.Frozen ? "Game paused" : null, S.Studies.FirstOrDefault(a => a.Base == S.Game.Main?.Base) is { } m ? m.CommonCount == 0 ? $"{m.Starts.Length:N0} functions" : $"{m.Starts.Length - m.CommonCount:N0} functions and {m.CommonCount:N0} of libraries" : null }.Where(x => x != null));
        }

        /// <summary>The step signs every debugger uses: an arrow into, over or out of a dot, the call.</summary>
        static FrameworkElement Arrow(string lines)
        {
            var g = new Grid { Width = 15, Height = 15 };
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(lines), StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            var dot = new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5, 10.5, 0, 0) };
            var color = new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) };
            p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, color);
            dot.SetBinding(System.Windows.Shapes.Shape.FillProperty, color);
            g.Children.Add(p);
            g.Children.Add(dot);
            return g;
        }
        TextBlock why; Action undo;
        public void Say(string s, string button = null, Action act = null)
        {
            Panel<LogPanel>("log").Add(s, true);
            ToastText.Text = s;
            undo = act;
            ToastB.Content = button;
            ToastB.Visibility = act == null ? Visibility.Collapsed : Visibility.Visible;
            Toast.Visibility = Visibility.Visible;
            toast.Stop();
            toast.Start();
        }
        void ToastClick(object s, RoutedEventArgs e)
        {
            Toast.Visibility = Visibility.Collapsed;
            undo?.Invoke();
        }

        // ---- games ----

        public bool OpenGame(Process p)
        {
            try
            {
                S.Open(p);
                return true;
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 5) { if (Admin) Say("Windows won't let anyone open this program. It protects itself."); else Say(p.ProcessName + " runs as administrator, so PCEngine has to as well.", "Restart as administrator", () => { try { Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas" }); Close(); } catch (Win32Exception) { Say("PCEngine is still running without administrator rights."); } }); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException) { Say("This program can't be opened: " + e.Message); }
            return false;
        }
        /// <summary>Reads a program or library from disk; asks for one when none is given.</summary>
        public void OpenFile(string path = null)
        {
            if (path == null)
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "Open a program or library to read. It isn't run.", Filter = "Programs and libraries|*.exe;*.dll;*.sys;*.ocx;*.asi|All files|*.*" };
                if (d.ShowDialog(this) != true)
                    return;
                path = d.FileName;
            }
            try
            {
                S.OpenFile(path);
                SetLayout("Dissect");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Say("This file can't be opened: " + e.Message); }
        }
        /// <summary>A copy of the opened file with the changes made here.</summary>
        void SaveFile()
        {
            if (S.Game?.File_ is not { } f)
                return;
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Save the changed file under another name", InitialDirectory = Path.GetDirectoryName(f.Path), FileName = Path.GetFileNameWithoutExtension(f.Path) + " changed" + Path.GetExtension(f.Path), Filter = "All files|*.*" };
            if (d.ShowDialog(this) != true)
                return;
            try
            {
                int n = f.Save(d.FileName);
                Say(n == 0 ? "Saved. Nothing was changed yet, so it is the same as the original." : $"Saved with {n:N0} changed byte{(n == 1 ? "" : "s")}. The original is untouched. A signature it had no longer fits.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Say("It couldn't be saved: " + e.Message); }
        }
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            if (!e.Handled && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);
            if (!e.Handled && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } l)
            {
                e.Handled = true;
                OpenFile(l[0]);
            }
        }
        static bool Admin
        {
            get
            {
                using var i = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(i).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }
        public void OpenPractice(string which = "Practice64.exe")
        {
            if (practice is { HasExited: false } && practice.StartInfo.FileName.EndsWith(which))
            {
                if (S.Game?.Process?.Id != practice.Id)
                    OpenGame(practice);
                return;
            }
            var exe = Path.Combine(AppContext.BaseDirectory, which);
            if (!File.Exists(exe))
            {
                Say(which + " is missing. It belongs next to PCEngine.exe.");
                return;
            }
            try
            {
                practice = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = AppContext.BaseDirectory });
                practice.WaitForInputIdle(3000);
            }
            catch (Win32Exception e) { Say("The practice game didn't start: " + e.Message); return; }
            if (OpenGame(practice))
            {
                SetLayout("Learn");
                Open("learn");
            }
        }
        /// <summary>The practice game was opened from here, so its missions are being played.</summary>
        public bool Practising => practice is { HasExited: false } && S.Game?.Process?.Id == practice.Id;
        void PickClick(object s, RoutedEventArgs e)
        {
            if (Home.Visibility == Visibility.Visible && S.Game != null)
                Home.Visibility = Visibility.Collapsed;
            else
                ShowHome();
        }

        // ---- doing things with addresses, from any panel ----

        void CursorMoved(long at, object by, bool jump)
        {
            foreach (var p in Live.ToList())
            {
                bool mine = by == p || p is CodePanel c && by == c.View || p is HexPanel h && by == h.View || p is PseudoPanel ps && by == ps.View;
                if (mine && !jump)
                    continue;
                if (p.Linked || mine)
                    p.Follow(at, jump);
            }
            if (jump)
            {
                bool code = S.Shapes.Region(at)?.Code == true;
                var seen = OnScreen().ToList();
                if (code ? !seen.Contains("code") : !seen.Contains("hex") && !seen.Contains("inspect"))
                    Open(code ? "code" : S.Shapes.ObjectName(at) != null ? "inspect" : "hex", false);
            }
            Status();
        }
        public void Redraw()
        {
            if (made.TryGetValue("code", out var c))
                ((CodePanel)c).Here.InvalidateVisual();
            if (made.TryGetValue("pseudo", out var q))
                ((PseudoPanel)q).View.InvalidateVisual();
        }
        public void Inspect(long at, bool exact = false)
        {
            if (at == 0)
                return;
            if (!exact && S.Shapes?.Engine is { } en)
                at = en.Home(at);
            Open("inspect");
            route = null;
            var i = Panel<InspectPage>("inspect");
            if (exact)
                i.Open(at);
            else
                i.OpenAround(at);
            S.Go(at, i);
        }
        public void ShowCode(long at)
        {
            Open("code");
            S.Go(at);
        }
        (long at, Address path)? route;
        /// <summary>The lasting route to an object that was opened from a kept value with one, so its neighbours can be kept the same way.</summary>
        public Address PathOf(long at) => route is { } r && r.path.Steps.Length > 0 && S.Game != null && r.path.Resolve(S.Game) is var a && a != 0 && Math.Abs(a - at) < 0x4000 ? new Address { Module = r.path.Module, Offset = r.path.Offset, Steps = r.path.Steps.Take(r.path.Steps.Length - 1).Append(r.path.Steps[^1] + (int)(at - a)).ToArray() } : null;
        public void OpenKept(Kept k)
        {
            if (k.At == 0)
            {
                Say(k.Hint);
                return;
            }
            Inspect(k.At);
            S.Point(k.At, this);
            if (k.Stable)
                route = (k.At, k.Address);
        }
        public void FindPaths(Kept k)
        {
            Open("paths");
            Panel<PathsPage>("paths").Open(k);
        }

        bool Debugging(Action a)
        {
            try
            {
                a();
                return true;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { Say(e.Message); return false; }
        }
        /// <summary>Goes to the page that makes a cheat, with this number as the one it is about.</summary>
        public void MakeOf(Kept k)
        {
            if (k.Kind is Kind.Text or Kind.Bytes or Kind.Pointer)
            {
                Say("Only numbers can go up and down. Hold this one with its lock instead.");
                return;
            }
            Open("make");
            Panel<MakePage>("make").Take(k);
        }
        public void MakeOf(long at, Kind kind, int length, string name = null, Address by = null) => MakeOf(S.Keep(at, kind, length, name, by));
        public void Watch(long at, int size, Watch kind)
        {
            if (!Debugging(() => { foreach (var p in S.Debug().Points.Where(p => !p.Pause).ToList()) S.Debugger.Remove(p); S.Debugger.Add(at, size, kind); }))
                return;
            Open("access");
            Panel<AccessPanel>("access").Start((kind == PCEngine.Watch.Write ? "Writes to " : "Reads and writes of ") + (S.Kept.FirstOrDefault(k => k.At == at)?.Name ?? S.Short(at)));
        }
        public void WatchLine(long at)
        {
            if (Debugging(() => S.Debug().Add(at, 1, PCEngine.Watch.Run)))
            {
                Open("access");
                Panel<AccessPanel>("access").Start("Runs of " + S.Short(at));
            }
        }
        public void ToggleStop(long at)
        {
            if (S.Game == null || at == 0)
                return;
            if (S.Shapes.Region(at)?.Code != true)
            {
                Say("The game can only stop on a line of code. For a value, use \"What writes this?\".");
                return;
            }
            Debugging(() => { var d = S.Debug(); if (d.Points.FirstOrDefault(p => p.Kind == PCEngine.Watch.Run && p.At == at) is { } p0) d.Remove(p0); else d.Add(at, 1, PCEngine.Watch.Run, true); });
            Redraw();
            Status();
        }
        public void RunTo(long at)
        {
            if (at == 0 || S.Shapes.Region(at)?.Code != true)
            {
                Say("Put the cursor on a line of code first.");
                return;
            }
            Debugging(() => S.Debug().RunTo(at));
        }
        void StepOut() => Debugging(() => S.Debugger?.StepOut());
        readonly List<Button> steps = new();
        /// <summary>Running step by step: there whenever the game stands still, and in the Debug layout always, so that it is known before it is needed.</summary>
        void Steps()
        {
            if (why == null)
                return; /* the window is still being built */
            bool on = S.Debugger?.PausedAt != null;
            Run.Visibility = on || Mode == "Debug" && S.Game != null ? Visibility.Visible : Visibility.Collapsed;
            why.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            foreach (var b in steps)
                b.IsEnabled = on;
            leave.Visibility = S.Debugger?.Attached == true ? Visibility.Visible : Visibility.Collapsed;
        }
        Button leave;
        void PausedNow()
        {
            bool on = S.Debugger?.PausedAt != null;
            why.Text = on && S.Debugger.Why is { } reason ? reason : "Paused";
            why.ToolTip = on ? S.Debugger.Why : null;
            Steps();
            if (on)
            {
                var seen = OnScreen().ToList();
                if (!seen.Contains("registers"))
                    SetLayout("Debug");
                else
                    Open("code");
                S.Go(S.Debugger.PausedAt.Ip);
            }
            Redraw();
            Status();
        }
        public void HookScript(long at)
        {
            if (at == 0 || S.Shapes.Region(at)?.Code != true)
            {
                Say("Put the cursor on a line of code first.");
                return;
            }
            var text = S.HookText(at);
            Open("script");
            Panel<ScriptPanel>("script").Add("Hook " + (S.InFunction(at) ?? S.Short(at)), text);
        }
        public void CopyPattern(long at)
        {
            var m = S.ModuleAt(at);
            var sig = m == null ? null : Code.Signature(S.Game, m, at);
            if (sig == null)
            {
                Say("No pattern of up to 96 bytes finds only this place.");
                return;
            }
            Clipboard.SetText(sig);
            int cut = sig.IndexOf('|');
            Say("Copied. It finds this place and no other, and leaves out the bytes an update is likely to move." + (cut < 0 ? "" : $" The | marks where this line begins, {sig[..cut].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} bytes in; other tools don't know it."));
        }

        /// <summary>Code that was changed, with a way back, in the status bar.</summary>
        public void ShowChanges()
        {
            int n = S.Changes.Count;
            ChangesB.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
            ChangesB.Content = n == 1 ? "1 change to the code" : n + " changes to the code";
            ChangesB.Foreground = Ui.Brush("DPointer");
        }
        void ChangesClick(object s, RoutedEventArgs e)
        {
            var o = new List<Control>();
            foreach (var c in S.Changes.ToList())
            {
                var m = new MenuItem { Header = c.Name + "   " + c.Place };
                m.Items.Add(Ui.Item("Show", () => ShowCode(c.At)));
                m.Items.Add(Ui.Item("Put back", () => { S.PutBack(c); ShowChanges(); }));
                if (c.Method == null && !S.Scripts.Any(x => x.On && x.Name == c.Name))
                    m.Items.Add(Ui.Item("Make a cheat of it\u2026", () => MakeCheat(c, ChangesB)));
                o.Add(m);
            }
            o.Add(new Separator());
            o.Add(Ui.Item("Put everything back", () => { foreach (var c in S.Changes.ToList()) S.PutBack(c); ShowChanges(); }));
            Ui.Menu(ChangesB, o);
        }

        /// <summary>Turns a change of code into a cheat that is kept with the game and finds its place after an update.</summary>
        public void MakeCheat(Session.Change c, FrameworkElement by) => Ask("What does it do?", "", by, new Rect(0, 0, 0, 0), t => { if (string.IsNullOrWhiteSpace(t)) return "Give it a name, such as No recoil."; try { S.Tools.CheatOf(c, t.Trim()); ShowChanges(); Say(t.Trim() + " is in Cheats now, switched on."); return null; } catch (Exception e) when (AiTools.Known(e)) { return e.Message; } });

        void AiClick(object s, RoutedEventArgs e) => OpenSettings("AI");
        /// <summary>Restarts with the version that was downloaded.</summary>
        public void Renew()
        {
            if (!Updater.Swap())
            {
                Say(Updater.Line);
                return;
            }
            Close();
            Process.Start(new ProcessStartInfo(Updater.Exe) { UseShellExecute = true });
        }

        // ---- asking for a line of text in place ----

        Func<string, string> answer;
        /// <summary>answer gets the text and returns null when it took it, or what is wrong with it.</summary>
        public void Ask(string title, string text, FrameworkElement by, Rect at, Func<string, string> answer, bool keys = false)
        {
            this.answer = answer;
            pressing = keys;
            AskText.IsReadOnly = keys;
            AskTitle.Text = title;
            AskText.Text = text;
            AskSays.Visibility = Visibility.Collapsed;
            Asker.PlacementTarget = by;
            Asker.HorizontalOffset = at.X;
            Asker.VerticalOffset = at.Bottom + 2;
            Asker.IsOpen = true;
            Dispatcher.BeginInvoke(() => { AskText.Focus(); AskText.SelectAll(); }, DispatcherPriority.Input);
        }
        bool pressing;
        void AskKey(object s, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (pressing && key is not (Key.Escape or Key.Enter))
            {
                int k = KeyInterop.VirtualKeyFromKey(key);
                e.Handled = true;
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
                    return;
                var m = Keyboard.Modifiers;
                AskText.Text = (m.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (m.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + Shortcut.Name(k);
                return;
            }
            if (e.Key == Key.Escape)
            {
                Asker.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                Answer();
                e.Handled = true;
            }
        }
        public bool Answer()
        {
            var bad = answer?.Invoke(AskText.Text);
            if (bad == null)
            {
                Asker.IsOpen = false;
                Back_();
                return true;
            }
            AskSays.Text = bad;
            AskSays.Visibility = Visibility.Visible;
            return false;
        }
        void Back_() => (Asker.PlacementTarget as UIElement)?.Focus();
        (FrameworkElement by, Rect at) Near(long at)
        {
            if (Keyboard.FocusedElement is PseudoView v)
                return (v, v.LineRect());
            if (OnScreen().Contains("code") && Panel<CodePanel>("code") is { } c && c.View.IsVisible && c.Shows(at))
                return (c.View, c.View.RowRect(at));
            return (Dock, new Rect(Dock.ActualWidth / 2 - 240, 80, 0, 0));
        }
        public void AskName(long at)
        {
            if (at == 0)
                return;
            var (by, r) = Near(at);
            Ask("Name for " + (S.Shapes.Place(at) ?? at.ToString("X")), S.Named(at) ?? "", by, r, t => S.SetName(at, t));
        }
        public void AskComment(long at)
        {
            if (at == 0)
                return;
            var (by, r) = Near(at);
            Ask("Comment", S.Comment(at) ?? "", by, r, t => { S.SetComment(at, t); return null; });
        }

        // ---- go to or do anything ----

        public sealed class Hit
        {
            public string Name
            {
                get; set;
            }
            public string Kind
            {
                get; set;
            }
            public string Key { get; set; } = ""; public Action Do; public long At;
        }
        Peek pick;
        public void OpenPalette()
        {
            Palette.Visibility = Visibility.Visible;
            PText.Text = "";
            Typed();
            PText.Focus();
        }
        void ClosePalette()
        {
            Palette.Visibility = Visibility.Collapsed;
            Dock.Focus();
        }
        void PaletteOut(object s, MouseButtonEventArgs e) => ClosePalette(); void Swallow(object s, MouseButtonEventArgs e) => e.Handled = true; void PaletteTyped(object s, TextChangedEventArgs e) => Typed(); void JumpClick(object s, RoutedEventArgs e) => OpenPalette();
        IEnumerable<Hit> Commands()
        {
            foreach (var c in Keymap.All.Where(c => c.Id is not ("palette" or "go") && (c.Panel == null || made.TryGetValue(c.Panel, out var p) && p.IsVisible)))
                yield return new Hit { Name = c.Panel == null && c.Id.StartsWith("panel.") ? c.Name[5..] : c.Name, Kind = c.Group switch { "Panels" => "Panel", "Layouts" => "Layout", _ => "Do" }, Key = string.Join("  ", Keymap.Split(Keymap.KeysOf(c))), Do = c.Do };
        }
        void Typed()
        {
            var q = PText.Text.Trim();
            var o = new List<Hit>();
            if (q != "")
            {
                long at = S.Find(q, out var why);
                if (at != 0)
                    o.Add(new Hit { Name = q + (S.Short(at) is var n && n != q ? "   " + n : ""), Kind = "Go to", Key = "Enter", At = at, Do = () => S.Go(at) });
                PSays.Text = at == 0 ? why : "";
            }
            else
                PSays.Text = "Try  game.exe+1234,  a function name,  [rsp-style sums like name+10],  or  hex.";
            bool Has(string t) => q == "" || q.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => t.Contains(w, StringComparison.OrdinalIgnoreCase));
            o.AddRange(Commands().Where(c => Has(c.Name)));
            o.AddRange(Guides.All.Where(g => q.Length > 2 && Has(g.Ask + " " + g.Also)).Select(g => new Hit { Name = g.Ask, Kind = "How do I", Do = () => { Open("learn"); Panel<LearnPage>("learn").Ask(g); } }));
            if (q.Length > 1)
            {
                o.AddRange(S.Symbols.Own.Where(x => Has(x.Key)).Take(20).Select(x => new Hit { Name = x.Key, Kind = "Name", At = x.Value, Do = () => S.Go(x.Value) }));
                if (S.Shapes.Engine is { } en)
                    o.AddRange(en.Classes().Where(c => Has(c.Name)).OrderBy(c => c.Name.Length).Take(20).Select(c => new Hit { Name = c.Name, Kind = "Class", Do = () => { Open("classes"); Panel<ExplorePage>("classes").Filter.Text = c.Name; } }));
                foreach (var a in S.Studies)
                {
                    void Some(IEnumerable<KeyValuePair<int, string>> of, string kind) => o.AddRange(of.Where(x => Has(x.Value)).OrderBy(x => x.Value.Length).Take(15).Select(x => new Hit { Name = x.Value, Kind = kind, At = a.Base + x.Key, Do = () => S.Go(a.Base + x.Key) }));
                    Some(a.Debug, "Function");
                    Some(a.Exports, "Export");
                    Some(a.Imports, "Import");
                    Some(a.Types, "Type");
                }
                o.AddRange(S.Calls.Where(x => Has(x.Value)).OrderBy(x => x.Value.Length).Take(15).Select(x => new Hit { Name = x.Value, Kind = "Function", At = x.Key, Do = () => S.Go(x.Key) }));
                if (q.Length > 2)
                    foreach (var a in S.Studies)
                        o.AddRange(a.Strings.Where(x => Has(x.Text)).OrderBy(x => x.Uses == 0).ThenBy(x => x.Text.Length).Take(15).Select(x => new Hit { Name = "\u201C" + x.Text.ReplaceLineEndings(" ") + "\u201D", Kind = "Text", At = a.Base + x.At, Key = x.Uses == 0 ? "" : x.Uses == 1 ? "1 use" : $"{x.Uses:N0} uses", Do = () => { S.Go(a.Base + x.At); if (x.Uses > 0) Open("refs"); } }));
            }
            PList.ItemsSource = o.Take(80).ToList();
            PList.SelectedIndex = 0;
            if (o.Count > 0)
                PSays.Text = "";
            PSays.Visibility = PSays.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        void PaletteAt(object s, SelectionChangedEventArgs e) => (pick ??= new Peek(PList, PPeek)).Put((PList.SelectedItem as Hit)?.At ?? 0, 8);
        void PaletteKey(object s, KeyEventArgs e)
        {
            int n = PList.Items.Count;
            if (e.Key == Key.Down && n > 0)
                PList.SelectedIndex = (PList.SelectedIndex + 1) % n;
            else if (e.Key == Key.Up && n > 0)
                PList.SelectedIndex = (PList.SelectedIndex + n - 1) % n;
            else if (e.Key == Key.Enter)
            {
                DoHit();
                e.Handled = true;
                return;
            }
            else
                return;
            PList.ScrollIntoView(PList.SelectedItem);
            e.Handled = true;
        }
        void PaletteClick(object s, MouseButtonEventArgs e)
        {
            if (PList.SelectedItem != null)
                DoHit();
        }
        public void DoHit()
        {
            var h = PList.SelectedItem as Hit;
            if (h == null)
                return;
            ClosePalette();
            h.Do();
        }

        void WelcomeClick(object s, RoutedEventArgs e)
        {
            Welcome.Visibility = Visibility.Collapsed;
            try
            {
                Directory.CreateDirectory(Log.Folder);
                File.WriteAllText(Agreed, DateTime.Now.ToString("s"));
            }
            catch (IOException x) { Log.Write(x.Message); }
        }
        void MinClick(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized; void MaxClick(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; void CloseClick(object s, RoutedEventArgs e) => Close();
    }
}
