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
        public PageBase() { LayoutTransform = Skin.Scale; }
        protected static MainWindow W => MainWindow.Now; protected static Session S => W.Session;
        /// <summary>The panel follows the shared cursor; off, it stays where it is.</summary>
        public bool Linked { get; set; } = true;
        /// <summary>The shared cursor moved. "jump" is a real move, not just a click: bring it into view.</summary>
        public virtual void Follow(long at, bool jump) { }
        /// <summary>Whether this panel has something to show for an address.</summary>
        public virtual bool Shows(long at) => false;
        /// <summary>The page came on screen.</summary>
        public virtual void Shown() { }
        /// <summary>The game was opened, closed, or its engine is ready.</summary>
        public virtual void Reset() { }
        /// <summary>Twenty times a second while on screen.</summary>
        public virtual void Beat() { }
        protected static T Under<T>(object source) where T : class { for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null) if (d is FrameworkElement { DataContext: T t }) return t; return null; }
        protected static bool OnRow(object source) { for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null) if (d is ListBoxItem) return true; return false; }
        protected static bool InBox(object source) { for (var d = source as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null) if (d is TextBox { IsReadOnly: false }) return true; return false; }
    }

    public partial class HomePage : PageBase
    {
        public class Item { public Process P; public string Title { get; set; } public string Exe { get; set; } public string Size { get; set; } public ImageSource Icon { get; set; } }
        List<Item> all = new();
        public HomePage() { InitializeComponent(); }
        public override void Shown() => Reload(null, null);

        [DllImport("user32")] static extern bool EnumWindows(WindowSeen f, IntPtr l); delegate bool WindowSeen(IntPtr h, IntPtr l);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        static readonly Dictionary<string, ImageSource> icons = new();

        async void Reload(object s, RoutedEventArgs e)
        {
            bool bg = All.IsChecked == true; var titles = new Dictionary<int, string>();
            EnumWindows((h, _) => { if (IsWindowVisible(h)) { var t = new StringBuilder(200); GetWindowText(h, t, 200); GetWindowThreadProcessId(h, out var pid); if (t.Length > 0) titles.TryAdd(pid, t.ToString()); } return true; }, IntPtr.Zero);
            all = await System.Threading.Tasks.Task.Run(() =>
            {
                var o = new List<(long mem, Item i)>();
                foreach (var p in Process.GetProcesses())
                {
                    if (p.Id is 0 or 4 || p.Id == Environment.ProcessId || !titles.TryGetValue(p.Id, out var t) && !bg) continue; string path = null; long mem = 0;
                    try { mem = p.WorkingSet64; path = p.MainModule?.FileName; } catch (Exception x) when (x is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                    var dir = path == null ? "" : Path.GetDirectoryName(path); if (!bg && path != null && dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
                    o.Add((mem, new Item { P = p, Title = t ?? p.ProcessName, Exe = p.ProcessName + ".exe" + (path == null ? "   needs administrator rights" : ""), Size = $"{mem >> 20:N0} MB", Icon = Icon(path) }));
                }
                // games first: nothing else keeps this much in memory next to a graphics library
                var known = Prefs.Now.Recent.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase); return o.OrderByDescending(x => known.Contains(x.i.P.ProcessName + ".exe")).ThenByDescending(x => Likely(x.i.P, x.mem)).ThenByDescending(x => x.mem).Select(x => x.i).ToList();
            });
            FilterChanged(null, null);
        }
        static bool Likely(Process p, long mem) { try { var f = p.MainModule.FileName; return p.ProcessName.StartsWith("Practice") || new[] { @"\steamapps\", @"\XboxGames\", @"\Epic Games\", @"\GOG Games\", @"\Games\", "-Win64-Shipping" }.Any(x => f.Contains(x, StringComparison.OrdinalIgnoreCase)) && mem > 40 << 20; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } }
        static ImageSource Icon(string path)
        {
            if (path == null) return null; lock (icons) if (icons.TryGetValue(path, out var i)) return i; ImageSource o = null;
            var info = new ShInfo(); if (SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<ShInfo>(), 0x100) != IntPtr.Zero && info.Icon != IntPtr.Zero) { o = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); o.Freeze(); DestroyIcon(info.Icon); }
            lock (icons) return icons[path] = o;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ShInfo { public IntPtr Icon; public int I; public uint A; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string N; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string T; }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint a, ref ShInfo i, int n, uint f);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);

        void FilterChanged(object s, TextChangedEventArgs e) { var q = Filter.Text.Trim(); List.ItemsSource = all.Where(i => q == "" || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Exe.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList(); Empty.Visibility = List.Items.Count == 0 && all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; }
        void OpenRow(object s, MouseButtonEventArgs e) { if (OnRow(e.OriginalSource) && List.SelectedItem is Item i) W.OpenGame(i.P); }
        void RowKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter && List.SelectedItem is Item i) W.OpenGame(i.P); }
        void PracticeClick(object s, RoutedEventArgs e) => W.OpenPractice(); void FileClick(object s, RoutedEventArgs e) => W.OpenFile();
    }
}
