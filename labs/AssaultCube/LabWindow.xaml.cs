using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using PCEngine;

namespace ACLab
{
    public partial class LabWindow : Window
    {
        [DllImport("user32")] static extern short GetAsyncKeyState(int k); [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        readonly Cheats cheats; readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) }; readonly bool[] down = new bool[12];
        public LabWindow(Cheats c)
        {
            cheats = c;
            InitializeComponent();
            string group = null;
            foreach (var x in c.All)
            {
                if (x.Group != group)
                    List.Children.Add(new TextBlock { Text = group = x.Group, Style = (Style)FindResource("Section"), Margin = new Thickness(12, List.Children.Count == 0 ? 0 : 14, 0, 4) });
                var on = new CheckBox { Style = (Style)FindResource("Switch"), VerticalAlignment = VerticalAlignment.Center, Tag = x };
                System.Windows.Automation.AutomationProperties.SetName(on, x.Name);
                on.Click += (s, e) => { x.On = on.IsChecked == true; Pick(x); };
                var row = new DockPanel { Margin = new Thickness(12, 7, 10, 7), LastChildFill = true };
                DockPanel.SetDock(on, Dock.Right);
                row.Children.Add(on);
                var key = new TextBlock { Text = x.Key, Foreground = Ui.Brush("Faint"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), FontSize = 12 };
                DockPanel.SetDock(key, Dock.Right);
                row.Children.Add(key);
                row.Children.Add(new TextBlock { Text = x.Name, Foreground = Ui.Brush("Text"), VerticalAlignment = VerticalAlignment.Center });
                var b = new RadioButton { Style = (Style)FindResource("Pick"), Content = row, GroupName = "c", Tag = x };
                b.Checked += (s, e) => Pick(x);
                List.Children.Add(b);
            }
            Pick(c.All[0]);
            Seen.Click += (s, e) => c.SeenOnly = Seen.IsChecked == true;
            timer.Tick += (s, e) => Beat();
            timer.Start();
            Beat();
            SourceInitialized += (s, e) => { int dark = 1; DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4); };
        }
        public void Pick(Cheat x)
        {
            CheatName.Text = x.Name;
            What.Text = x.What;
            How.Text = x.How;
            Find.Text = x.Find;
            AimMore.Visibility = x.Name == "Aimbot" ? Visibility.Visible : Visibility.Collapsed;
            foreach (var r in List.Children.OfType<RadioButton>())
                if (r.Tag == x)
                    r.IsChecked = true;
        }
        void Beat()
        {
            State.Text = cheats.Status ?? "In a match with bots. Switch cheats here, or on the number pad while you play.";
            for (int i = 0; i < cheats.All.Count; i++)
            {
                bool now = GetAsyncKeyState(i < 9 ? 0x61 + i : i == 9 ? 0x60 : 0x6E) < 0;
                if (now && !down[i] && Playing)
                    cheats.All[i].On = !cheats.All[i].On;
                down[i] = now;
            }
            foreach (var r in List.Children.OfType<RadioButton>())
                if (((DockPanel)r.Content).Children[0] is CheckBox c)
                    c.IsChecked = ((Cheat)r.Tag).On;
        }
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        /// <summary>The keys only count while the game or this window is in front, so typing a number elsewhere stays typing.</summary>
        bool Playing
        {
            get
            {
                var f = GetForegroundWindow();
                try
                {
                    return IsActive || cheats.Match?.P.Process.MainWindowHandle == f;
                }
                catch (InvalidOperationException) { return false; }
            }
        }
    }
}
