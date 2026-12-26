using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCEngine
{
    /// <summary>What the downloaded exe shows: where PCEngine goes, and the choices that come with it. Opened again later, it changes those choices or brings a newer version.</summary>
    public partial class SetupWindow : Window
    {
        public SetupWindow()
        {
            InitializeComponent();
            var there = Setup.There;
            bool old = there != null && there < Updater.Mine;
            Head.Text = there == null ? "Install PCEngine " + Updater.Mine : old ? $"Update PCEngine {there} to {Updater.Mine}" : $"PCEngine {there} is installed";
            Go.Content = there == null ? "Install" : old ? "Update" : "Save";
            Where.Text = there == null ? "For your user only. No admin rights needed." : "Your names, values and scripts stay as they are.";
            Where.ToolTip = Path.GetDirectoryName(Setup.Exe);
            Desk.IsChecked = there == null || File.Exists(Setup.Desktop);
            Menu.IsChecked = there == null || File.Exists(Setup.Shortcut);
            Fresh.IsChecked = Prefs.Now.Updates;
            foreach (var c in Choices.Children.OfType<CheckBox>().ToList())
            { // a switch at the end of its line, as in the settings; the whole line can be clicked
                int at = Choices.Children.IndexOf(c);
                Choices.Children.RemoveAt(at);
                var name = (string)c.Tag;
                System.Windows.Automation.AutomationProperties.SetName(c, name);
                var row = new DockPanel { Height = 38, Background = System.Windows.Media.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
                DockPanel.SetDock(c, Dock.Right);
                c.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(c);
                row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                row.MouseLeftButtonUp += (s, e) => { if (!c.IsMouseOver && c.IsEnabled) c.IsChecked = c.IsChecked != true; };
                Choices.Children.Insert(at, row);
            }
        }
        void CloseClick(object s, RoutedEventArgs e) => Close();
        async void GoClick(object s, RoutedEventArgs e) => await Do();
        public async Task Do()
        {
            Choices.IsEnabled = Go.IsEnabled = Cancel.IsEnabled = Shut.IsEnabled = false;
            var was = Go.Content;
            Go.Content = "Working\u2026";
            Says.Visibility = Visibility.Collapsed;
            try
            {
                await Task.Run(Setup.Put);
                Setup.Links(Menu.IsChecked == true, Desk.IsChecked == true);
                Setup.Register();
                Prefs.Now.Updates = Fresh.IsChecked == true;
                Prefs.Now.Save();
                Directory.CreateDirectory(Log.Folder);
                File.WriteAllText(MainWindow.Agreed, DateTime.Now.ToString("s")); // the warning was on this page
                if (Start.IsChecked == true)
                    Process.Start(new ProcessStartInfo(Setup.Exe) { UseShellExecute = true });
                Close();
                return;
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException) { Log.Write("setup: " + x); Says.Text = "That didn't work: " + x.Message; Says.Visibility = Visibility.Visible; }
            Choices.IsEnabled = Go.IsEnabled = Cancel.IsEnabled = Shut.IsEnabled = true;
            Go.Content = was;
        }
    }
}
