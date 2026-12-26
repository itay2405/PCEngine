using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCEngine
{
    /// <summary>Finds lines of code by how they read, by a number in them, or by their bytes.</summary>
    public sealed class LookupPanel : PageBase
    {
        public sealed class R
        {
            public Analysis A; public CodeSearch.Hit H; string line, from; public long At => H.At; public string From => from ??= S.InFunction(At) ?? S.Short(At); public string How => H.How; public string Line => line ??= A.IsCode((int)(At - A.Base)) ? Code.Text(Code.Decode(S.Game, At, 1).FirstOrDefault(), a => S.Label(a)) : BitConverter.ToString(A.Image, (int)(At - A.Base), (int)Math.Min(16, A.Image.Length - (At - A.Base))).Replace('-', ' '); public void Renamed() => line = from = null;
        }
        static readonly (Seek how, string name, string hint, string help)[] Ways =
        {
            (Seek.Text, "Lines", "mov [*+0x54], *", "How a line reads. * is anything, and ; joins lines that follow each other:  movss *; addss *; movss *"),
            (Seek.Number, "Number", "100, 0x64, 1.5 or \"a name\"", "A number in the code: written in a line, an offset of a field, or a constant beside the code. 100 finds 100.0 too. A name in quotes finds where the game uses the number it made from that name."),
            (Seek.Bytes, "Bytes", "48 8B ?? 05", "Bytes anywhere in the program's files. ?? is any byte.")
        };
        readonly Table<R> t = new("lines", "Filter what was found", r => r.From + " " + r.How + " " + r.Line, new() { Head = "In", Path = "From", Mono = true, Width = 170, Tone = "DCode", Key = r => r.At }, new() { Head = "Line", Path = "Line", Mono = true, Key = r => r.Line }, new() { Head = "As", Path = "How", Width = 120, Tone = "Muted", Key = r => r.How });
        public readonly TextBox Box = new() { Style = (Style)Bits.Res("FilterBox"), MinWidth = 120 }; readonly TextBlock says = Bits.Label(); readonly Dictionary<Seek, RadioButton> buttons = new(); readonly Dictionary<Seek, string> typed = new(); readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(450) }; CancellationTokenSource stop; Seek how; string done;
        public Table<R> Rows => t; public string Said => says.Text; public bool Busy => stop != null || wait.IsEnabled;

        public LookupPanel()
        {
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var w in Ways)
            {
                var b = new RadioButton { Content = w.name, Style = (Style)Bits.Res("Seg"), Height = 20, FontSize = 11.5, ToolTip = w.help };
                b.Click += (s, e) => Choose(w.how);
                buttons[w.how] = b;
                seg.Children.Add(b);
            }
            var ways = new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush("Surface2"), Height = 22, Padding = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), Child = seg };
            Content = Bits.Dock((Bits.Strip(Bits.Dock((ways, Dock.Left), (Box, Dock.Left)), true), Dock.Top), (Bits.Strip(says, false), Dock.Bottom), (t, Dock.Left));
            System.Windows.Automation.AutomationProperties.SetName(Box, "What to find in the code");
            t.Open += r => S.Go(r.At, this);
            t.Picked += r => S.Point(r.At, this);
            t.Menu = r => Acts.Address(r.At, r.A.IsCode((int)(r.At - r.A.Base)));
            wait.Tick += (s, e) => { wait.Stop(); _ = Run(); };
            Box.TextChanged += (s, e) => { typed[how] = Box.Text; wait.Stop(); wait.Start(); };
            Box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; wait.Stop(); if (done == how + Box.Text && t.List.Items.Count > 0) t.List.Focus(); else _ = Run(); } else if (e.Key == Key.Down && t.List.Items.Count > 0) { t.List.SelectedIndex = Math.Max(0, t.List.SelectedIndex); (t.List.ItemContainerGenerator.ContainerFromIndex(t.List.SelectedIndex) as UIElement)?.Focus(); e.Handled = true; } else if (e.Key == Key.Escape) { if (stop != null) stop.Cancel(); else Box.Text = ""; e.Handled = true; } };
            S.NamesChanged += () => { foreach (var r in t.All) r.Renamed(); t.List.Items.Refresh(); };
            S.Studied += a => { if (IsVisible && Box.Text.Trim() != "") { done = null; _ = Run(); } };
            Choose(Seek.Text);
        }
        /// <summary>Goes to one way of searching, with something to look for or what was typed there before.</summary>
        public void Choose(Seek k, string text = null)
        {
            how = k;
            buttons[k].IsChecked = true;
            var w = Ways.First(w => w.how == k);
            Box.Tag = w.hint;
            t.Empty = w.help;
            if (text != null)
                typed[k] = text;
            Box.Text = typed.GetValueOrDefault(k, "");
            wait.Stop();
            Box.SelectAll();
            _ = Run();
        }
        public override void Reset()
        {
            stop?.Cancel();
            done = null;
            t.Set(new());
            says.Text = "";
            if (S.Game != null && Box.Text != "")
                _ = Run();
        }
        async Task Run()
        {
            var text = Box.Text;
            var key = how + text;
            if (key == done)
                return;
            stop?.Cancel();
            done = key;
            if (text.Trim() == "" || S.Game == null)
            {
                stop = null;
                t.Set(new());
                says.Text = "";
                t.Empty = Ways.First(w => w.how == how).help;
                return;
            }
            var mine = stop = new CancellationTokenSource();
            var of = S.Studies.OrderBy(a => a.Module.Name != S.Game.Main?.Name).ToList();
            if (of.Count == 0)
            {
                stop = null;
                done = null;
                says.Text = S.Studying != null ? "Waiting for the code to be read\u2026" : "No code could be read in this game.";
                return;
            }
            says.Text = "Searching\u2026";
            var way = how;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                long Named(string n) => Dispatcher.Invoke(() => S.Game == null ? 0 : S.Find(n, out _));
                var (rows, cut) = await Task.Run(() => { var o = new List<R>(); bool more = false; foreach (var a in of) { o.AddRange(CodeSearch.Find(a, way, text, out var c, Named, mine.Token).Select(h => new R { A = a, H = h })); more |= c; } return (o, more); });
                if (stop != mine)
                    return;
                stop = null;
                t.Set(rows);
                t.Empty = "Nothing found.";
                says.Text = (cut ? $"The first {rows.Count:N0}" : rows.Count == 1 ? "1 place" : $"{rows.Count:N0} places") + (of.Count > 1 ? $" in {of.Count} files" : "") + $", {clock.Elapsed.TotalSeconds:0.0} s" + (cut ? ".  Say more to narrow it down" : "");
            }
            catch (ArgumentException e) { if (stop == mine) { stop = null; t.Set(new()); t.Empty = Ways.First(w => w.how == way).help; says.Text = e.Message; } }
            catch (Exception e) when (e is OperationCanceledException or AggregateException { InnerException: OperationCanceledException }) { if (stop == mine) { stop = null; done = null; says.Text = "Stopped."; } }
        }
    }

    /// <summary>What a program takes from other files, what it offers them, and the parts it is made of.</summary>
    public sealed class ImportsPanel : PageBase
    {
        public sealed class R
        {
            public Analysis A; public long At, Bytes; public int Used; public string Name
            {
                get; init;
            }
            public string Of
            {
                get; init;
            }
            public string About { get; init; } = ""; public string Place => "+" + (At - A.Base).ToString("X"); public string Uses => Used == 0 ? "" : Used.ToString("N0");
        }
        readonly Table<R> t = new("imports", "Filter", r => r.Name + " " + r.Of + " " + r.About, new() { Head = "Name", Path = "Name", Mono = true, Tone = "DCode", Key = r => r.Name }, new() { Head = "About", Path = "About", Width = 76, Tone = "DText", Key = r => r.About }, new() { Head = "From", Path = "Of", Width = 84, Tone = "Muted", Key = r => r.Of }, new() { Head = "Address", Path = "Place", Width = 80, Mono = true, Tone = "Faint", Key = r => r.At }, new() { Head = "Uses", Path = "Uses", Width = 48, Tone = "Muted", Right = true, Key = r => r.Used });
        readonly RadioButton[] tabs; int tab; public Table<R> Rows => t;
        /// <summary>What a function of Windows is for, by its name: where to begin when you wonder how a game does something.</summary>
        static readonly (string about, string[] names)[] Kinds =
        {
            ("Protection", new[] { "IsDebuggerPresent", "CheckRemoteDebugger", "NtQueryInformationProcess", "NtSetInformationThread", "OutputDebugString" }), ("Input", new[] { "GetAsyncKeyState", "GetKeyState", "GetKeyboardState", "XInput", "RawInput", "GetCursorPos", "SetCursor", "ClipCursor", "DirectInput", "joyGet", "MapVirtualKey" }),
            ("Time", new[] { "QueryPerformance", "GetTickCount", "timeGetTime", "timeBeginPeriod", "Sleep", "SystemTime", "SetTimer", "KillTimer", "WaitableTimer", "LocalTime" }), ("Files", new[] { "CreateFile", "ReadFile", "WriteFile", "FindFirstFile", "FindNextFile", "GetFile", "SetFile", "DeleteFile", "MoveFile", "CopyFile", "MapViewOfFile", "CreateDirectory", "SHGetFolder", "SHGetKnownFolder", "fopen", "fread", "fwrite" }),
            ("Network", new[] { "WSA", "WinHttp", "Internet", "getaddrinfo", "gethostby", "recvfrom", "sendto" }), ("Graphics", new[] { "D3D", "CreateDXGI", "DXGI", "wgl", "Direct3D", "BitBlt", "SwapBuffers", "ChoosePixelFormat", "vk" }), ("Sound", new[] { "DirectSound", "waveOut", "XAudio", "PlaySound", "mmio", "X3DAudio" }),
            ("Memory", new[] { "Heap", "VirtualAlloc", "VirtualFree", "VirtualProtect", "VirtualQuery", "malloc", "calloc", "realloc", "free", "GlobalAlloc", "LocalAlloc" }), ("Threads", new[] { "CreateThread", "CriticalSection", "SRWLock", "WaitFor", "CreateEvent", "SetEvent", "Mutex", "Semaphore", "Fls", "Tls", "ConditionVariable", "Fiber" }), ("Settings", new[] { "RegOpen", "RegQuery", "RegGet", "RegSet", "RegCreate", "RegEnum", "PrivateProfile" }),
            ("Window", new[] { "Window", "RegisterClass", "Paint", "FillRect", "InvalidateRect", "ClientRect", "DpiAware", "Message", "Dialog", "MessageBox", "Monitor", "DisplaySettings", "Cursor", "Icon", "Clipboard" }), ("Code", new[] { "LoadLibrary", "GetProcAddress", "GetModule", "FreeLibrary" }), ("Random", new[] { "BCryptGenRandom", "CryptGenRandom", "SystemFunction036", "rand" })
        };
        static readonly (string about, string[] files)[] Files = { ("Network", new[] { "WS2_32", "WSOCK32", "WINHTTP", "WININET" }), ("Graphics", new[] { "d3d", "dxgi", "OPENGL32", "vulkan", "GDI32" }), ("Sound", new[] { "XAudio", "DSOUND", "fmod", "AkSound" }), ("Input", new[] { "XINPUT", "DINPUT", "HID" }), ("Shop", new[] { "steam_api", "EOSSDK", "Galaxy" }) };
        public static string About(string file, string name)
        {
            foreach (var (a, l) in Files)
                if (l.Any(f => file.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
                    return a;
            foreach (var (a, l) in Kinds)
                if (l.Any(k => k.Length < 4 || char.IsLower(k[0]) ? name.StartsWith(k, StringComparison.Ordinal) : name.Contains(k, StringComparison.Ordinal)))
                    return a;
            return "";
        }

        public ImportsPanel()
        {
            var seg = new StackPanel { Orientation = Orientation.Horizontal };
            tabs = new[] { ("Imports", "Functions the program takes from Windows and other files"), ("Exports", "What it offers to other programs by name"), ("Types", "Types the game gives numbers, like the parts its characters are made of. Who uses one shows the code that deals with it."), ("Sections", "The parts of the file: code, constants, data") }.Select((x, i) => { var b = new RadioButton { Content = x.Item1, ToolTip = x.Item2, Style = (Style)Bits.Res("Seg"), Height = 20, FontSize = 11.5, IsChecked = i == 0 }; b.Click += (s, e) => Pick(i); seg.Children.Add(b); return b; }).ToArray();
            Content = Bits.Dock((Bits.Strip(new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush("Surface2"), Height = 22, Padding = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Child = seg }, true), Dock.Top), (t, Dock.Left));
            t.Least = 160;
            t.Open += r => { if (tab is 1 or 3) { S.Go(r.At, this); return; } var u = S.RefsTo(r.At).Where(x => x.kind != RefKind.Data).ToList(); if (u.Count == 1) S.Go(u[0].from, this); else { S.Go(r.At, this); W.Open("refs"); } };
            t.Menu = r => Acts.Address(r.At, r.A.IsCode((int)(r.At - r.A.Base)));
            S.Studied += a => Reset();
        }
        public void Pick(int i)
        {
            tab = i;
            tabs[i].IsChecked = true;
            Reset();
        }
        public override void Reset()
        {
            t.Empty = S.Game == null ? "" : S.Studying != null ? "Reading the game's code\u2026" : tab == 1 ? "It offers nothing by name." : tab == 2 ? "This game doesn't number its types, or doesn't say how they are called." : "Nothing here.";
            var many = S.Studies.Count() > 1;
            t.Set(S.Studies.OrderBy(a => a.Module.Name != S.Game?.Main?.Name).SelectMany(a => tab switch
            {
                0 => a.Imports.Select(x => { int cut = x.Value.IndexOf('!'); var file = cut > 0 ? x.Value[..cut] : ""; var n = cut > 0 ? x.Value[(cut + 1)..] : x.Value; return new R { A = a, At = a.Base + x.Key, Name = n, Of = file, About = About(file, n), Used = a.CountTo(a.Base + x.Key) }; }),
                1 => a.Exports.Select(x => new R { A = a, At = a.Base + x.Key, Name = x.Value, Of = a.Module.Name, About = a.IsCode(x.Key) ? "Function" : "Value", Used = a.CountTo(a.Base + x.Key) }),
                2 => a.Types.Select(x => new R { A = a, At = a.Base + x.Key, Name = x.Value, Of = a.Module.Name, About = "Type", Used = a.CountTo(a.Base + x.Key) }),
                _ => a.Sections.Select(x => new R { A = a, At = a.Base + x.at, Name = x.name, Of = many ? a.Module.Name : $"{(x.size + 1023) >> 10:N0} KB", About = x.code ? "Code" : x.write ? "Data" : "Constants" })
            }).ToList());
        }
    }
}
