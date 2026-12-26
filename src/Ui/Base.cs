using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCEngine
{
    /// <summary>A page of the main window.</summary>
    public class PageBase : UserControl
    {
        public PageBase()
        {
            LayoutTransform = Skin.Scale;
        }
        protected static MainWindow W => MainWindow.Now; protected static Session S => W.Session;
        /// <summary>The panel follows the shared cursor; off, it stays where it is.</summary>
        public bool Linked { get; set; } = true;
        /// <summary>The shared cursor moved. "jump" is a real move, not just a click: bring it into view.</summary>
        public virtual void Follow(long at, bool jump)
        {
        }
        /// <summary>Whether this panel has something to show for an address.</summary>
        public virtual bool Shows(long at) => false;
        /// <summary>The page came on screen.</summary>
        public virtual void Shown()
        {
        }
        /// <summary>The game was opened, closed, or its engine is ready.</summary>
        public virtual void Reset()
        {
        }
        /// <summary>Twenty times a second while on screen.</summary>
        public virtual void Beat()
        {
        }
        protected static T Under<T>(object source) where T : class
        {
            for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
                if (d is FrameworkElement { DataContext: T t })
                    return t;
            return null;
        }
        protected static bool OnRow(object source)
        {
            for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
                if (d is ListBoxItem)
                    return true;
            return false;
        }
        protected static bool InBox(object source)
        {
            for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
                if (d is TextBox { IsReadOnly: false })
                    return true;
            return false;
        }
    }

    public partial class HomePage : PageBase
    {
        public class Item
        {
            public Process P; public string Title
            {
                get; set;
            }
            public string Exe
            {
                get; set;
            }
            public string Size
            {
                get; set;
            }
            public ImageSource Icon
            {
                get; set;
            }
            public bool Game; public string Path;
        }
        /// <summary>A game that is on this PC.</summary>
        public sealed class InstalledItem : Row
        {
            public Installed G
            {
                get; init;
            }
            public string Title => G.Name; public string About => string.Join(" \u00B7 ", new[] { G.Engine, G.Store }.Where(x => x != "")); public ImageSource Icon
            {
                get; init;
            }
            public bool Guarded => G.Guard != null; public string GuardTip => $"This game comes with {G.Guard}. It may keep PCEngine out, and changing an online game can get you banned.";
            bool waits; public bool Waits
            {
                get => waits; set
                {
                    waits = value;
                    Tell(nameof(Act));
                    Tell(nameof(ActTip));
                    Tell(nameof(ActName));
                }
            }
            public string Act => waits ? "Waiting\u2026" : "Start"; public string ActTip => waits ? "PCEngine opens it as soon as its window is there. Press to stop waiting" : "Start it and open it here"; public string ActName => (waits ? "Stop waiting for " : "Start ") + Title;
        }
        List<Item> all = new(); List<InstalledItem> shelf; string seen; int turn; bool busy;
        public HomePage()
        {
            InitializeComponent();
        }
        public override void Shown()
        {
            Reload(null, null);
            if (shelf == null)
                FindShelf();
        }
        public bool Looked
        {
            get; private set;
        }
        async void FindShelf()
        {
            shelf = new();
            var l = await System.Threading.Tasks.Task.Run(() => Installed.Find().Select(g => new InstalledItem { G = g, Icon = Icon(g.Exe) }).ToList());
            shelf = l;
            Looked = true;
            seen = null;
            Reload(null, null); /* what runs from their folders is a game */
        }
        /// <summary>Every two seconds while this page is on screen: what started or ended meanwhile.</summary>
        public void Renew()
        {
            if (!busy)
                Reload(null, null);
        }

        [DllImport("user32")] static extern bool EnumWindows(WindowSeen f, IntPtr l); delegate bool WindowSeen(IntPtr h, IntPtr l);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        static readonly Dictionary<string, ImageSource> icons = new();

        /// <summary>The programs that show a window, and what it is called.</summary>
        public static Dictionary<int, string> Titles()
        {
            var o = new Dictionary<int, string>();
            EnumWindows((h, _) => { if (IsWindowVisible(h)) { var t = new StringBuilder(200); GetWindowText(h, t, 200); GetWindowThreadProcessId(h, out var pid); if (t.Length > 0) o.TryAdd(pid, t.ToString()); } return true; }, IntPtr.Zero);
            return o;
        }

        async void Reload(object s, RoutedEventArgs e)
        {
            bool bg = All.IsChecked == true;
            int mine = ++turn;
            busy = true;
            var dirs = shelf ?? new();
            var titles = Titles();
            var now = await System.Threading.Tasks.Task.Run(() =>
            {
                var o = new List<(long mem, Item i)>();
                foreach (var p in Process.GetProcesses())
                {
                    if (p.Id is 0 or 4 || p.Id == Environment.ProcessId || !titles.TryGetValue(p.Id, out var t) && !bg)
                        continue;
                    string path = null;
                    long mem = 0;
                    try
                    {
                        mem = p.WorkingSet64;
                        path = p.MainModule?.FileName;
                    }
                    catch (Exception x) when (x is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                    var dir = path == null ? "" : Path.GetDirectoryName(path);
                    if (!bg && path != null && dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase))
                        continue;
                    o.Add((mem, new Item { P = p, Title = t ?? p.ProcessName, Exe = p.ProcessName + ".exe" + (path == null ? "   needs administrator rights" : ""), Size = $"{mem >> 20:N0} MB", Icon = Icon(path), Path = path ?? Installed.PathOf(p.Id) }));
                }
                foreach (var (mem, i) in o)
                    i.Game = i.P.ProcessName.StartsWith("Practice") || i.Path != null && !Installed.Helps(i.Path) && (dirs.Any(g => g.G.Is(i.Path)) || Usual.Any(x => i.Path.Contains(x, StringComparison.OrdinalIgnoreCase)));
                var known = Prefs.Now.Recent.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return o.OrderByDescending(x => known.Contains(x.i.P.ProcessName + ".exe")).ThenByDescending(x => x.mem).Select(x => x.i).ToList();
            });
            if (mine != turn)
                return;
            busy = false;
            all = now;
            var s1 = string.Join("|", now.Select(i => (i.P.Id, i.Title, i.Game)).OrderBy(x => x.Id)) + dirs.Count;
            if (s == null && s1 == seen)
                return;
            seen = s1;
            FilterChanged(null, null);
        }
        static readonly string[] Usual = { @"\steamapps\common\", @"\XboxGames\", @"\Epic Games\", @"\GOG Games\", @"\Games\", "-Win64-Shipping" };
        static ImageSource Icon(string path)
        {
            if (path == null)
                return null;
            lock (icons)
                if (icons.TryGetValue(path, out var i))
                    return i;
            ImageSource o = null;
            var info = new ShInfo();
            if (SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<ShInfo>(), 0x100) != IntPtr.Zero && info.Icon != IntPtr.Zero)
            {
                o = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                o.Freeze();
                DestroyIcon(info.Icon);
            }
            lock (icons)
                return icons[path] = o;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShInfo
        {
            public IntPtr Icon; public int I; public uint A; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string N; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string T;
        }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint a, ref ShInfo i, int n, uint f);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);

        void FilterChanged(object s, TextChangedEventArgs e)
        {
            var q = Filter.Text.Trim();
            bool Fits(params string[] t) => q == "" || t.Any(x => x?.Contains(q, StringComparison.OrdinalIgnoreCase) == true);
            var l = all.Where(i => Fits(i.Title, i.Exe)).ToList();
            void Fill<T>(ListBox b, List<T> items, Func<T, object> who)
            {
                var at = b.SelectedItem is T t ? who(t) : null;
                b.ItemsSource = items;
                if (at != null)
                    b.SelectedItem = items.FirstOrDefault(i => at.Equals(who(i)));
            }
            Fill(Games, l.Where(i => i.Game).ToList(), i => i.P.Id);
            Fill(List, l.Where(i => !i.Game).ToList(), i => i.P.Id);
            var on = (shelf ?? new()).Where(g => Fits(g.Title, g.About) && !all.Any(i => i.Game && g.G.Is(i.Path))).ToList();
            Fill(Shelf, on, g => g.G.Folder);
            Visibility See(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
            NoGame.Text = all.Any(i => i.Game) ? "Nothing matches." : "None right now. It shows up here when you start one.";
            NoGame.Visibility = See(Games.Items.Count == 0);
            Empty.Visibility = See(List.Items.Count == 0 && all.Count > 0);
            Count.Text = on.Count == 0 ? "" : on.Count.ToString();
            if (seen != null)
                NoShelf.Text = q != "" ? "Nothing matches." : "None were found. Start yours the usual way and pick it on the left.";
            NoShelf.Visibility = See(on.Count == 0);
        }
        void OpenRow(object s, MouseButtonEventArgs e)
        {
            if (OnRow(e.OriginalSource) && ((ListBox)s).SelectedItem is Item i)
                W.OpenGame(i.P);
        }
        void RowKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && ((ListBox)s).SelectedItem is Item i)
                W.OpenGame(i.P);
        }

        // ---- games that don't run yet ----

        void Start(InstalledItem i)
        {
            bool on = !i.Waits;
            foreach (var g in shelf)
                g.Waits = false;
            W.Expect(null);
            if (on && W.StartGame(i.G))
                i.Waits = true;
        }
        /// <summary>The game came, or PCEngine gave up waiting for it.</summary>
        public void Came()
        {
            foreach (var g in shelf ?? new())
                if (g.Waits)
                    g.Waits = false;
        }
        void StartClick(object s, RoutedEventArgs e)
        {
            if (((FrameworkElement)s).DataContext is InstalledItem i)
                Start(i);
        }
        void ShelfOpen(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && OnRow(e.OriginalSource) && !InButton(e.OriginalSource) && Shelf.SelectedItem is InstalledItem { Waits: false } i)
                Start(i);
        }
        static bool InButton(object source)
        {
            for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
                if (d is Button)
                    return true;
            return false;
        }
        void ShelfKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && e.OriginalSource is not Button && Shelf.SelectedItem is InstalledItem i)
                Start(i);
            else if (e.Key == Key.Apps)
                Menu();
            else
                return;
            e.Handled = true;
        }
        void ShelfMenu(object s, MouseButtonEventArgs e)
        {
            if (OnRow(e.OriginalSource))
                Menu();
        }
        void Menu()
        {
            if (Shelf.SelectedItem is not InstalledItem i)
                return;
            Ui.Menu(Shelf, new Control[] { Acts.Do(i.Waits ? "Stop waiting" : "Start it and open it here", "Enter", () => Start(i)), new Separator(), Acts.Do("Read its program without running it", "", () => W.OpenFile(i.G.Exe), i.G.Exe != null), Acts.Do("Open its folder", "", () => { try { Process.Start(new ProcessStartInfo(i.G.Folder) { UseShellExecute = true })?.Dispose(); } catch (Exception x) when (x is System.ComponentModel.Win32Exception or IOException) { W.Say(x.Message); } }) });
        }
        void PracticeClick(object s, RoutedEventArgs e) => W.OpenPractice(); void FileClick(object s, RoutedEventArgs e) => W.OpenFile();
    }
}
