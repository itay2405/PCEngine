using System;
using System.Linq;
using System.Windows;

namespace PCEngine
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] a)
        {
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            int di = Array.IndexOf(a, "--data"); if (di >= 0 && di + 1 < a.Length) { Log.Folder = System.IO.Path.GetFullPath(a[di + 1]); a = a.Take(di).Concat(a.Skip(di + 2)).ToArray(); }
            if (a.Length > 0 && a[0] == "--mcp") return AiLink.Mcp();
            if (a.Length > 0 && a[0] == "--ask") return AiLink.Ask(a.Skip(1).ToArray());
            if (a.Length > 0 && a[0] == "--host") return AiLink.Host();
            if (a.Length > 0 && a[0] == "--selftest") return SelfTest.Run(a.Length > 1 ? a[1] : null, a.Length > 2 ? a[2] : null);
            if (a.Length > 3 && a[0] == "--library") { var l = Library.Read(a.Skip(3), a[2] == "64", Pdb.Plain); l.Save(a[1]); return l.Whole.Count == 0 ? 1 : 0; }
            if (a.Length > 2 && a[0] == "--exam") return Paper.Exam(a[1], a[2]); if (a.Length > 2 && a[0] == "--paper") return Paper.Write(a[1], a[2]);
            if (a.Length > 1 && a[0] == "--analyze") return SelfTest.Analyze(a[1]);
            if (a.Length > 1 && a[0] == "--look") return LookCommand.Run(a[1], a.Length > 2 ? a[2] : null);
            if (a.Length == 1 && a[0] == "--remove") // from Windows' list of installed apps
            {
                if (MessageBox.Show("Remove PCEngine from this PC?\n\nYour names, values and scripts stay in " + Log.Folder, "PCEngine", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 1;
                try { Setup.Remove(); return 0; } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { MessageBox.Show("PCEngine couldn't be removed: " + e.Message, "PCEngine"); return 1; }
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // the window starts background work before Run sets this
            foreach (var f in new[] { "Ui/Theme", "Ui/Pages", "Work/Work" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/PCEngine;component/{f}.xaml") });
            Skin.Apply(); if (a.Length > 0 && a[0] == "--hello") { new MainWindow(); return 0; } // an update shows that it can start here before it is put in place
            app.DispatcherUnhandledException += (s, e) => { Log.Write(e.Exception.ToString()); e.Handled = MainWindow.Now?.IsLoaded == true; MainWindow.Now?.Say("Something went wrong: " + e.Exception.Message); };
            if (a.Length > 1 && a[0] == "--shots") { if (a.Length > 2) Shots.Only = a[2]; return Shots.Run(app, a[1]); }
            if (a.Length == 0 && Setup.Packed && !Setup.Installed && !System.Diagnostics.Debugger.IsAttached) return app.Run(new SetupWindow()); // the download
            var w = new MainWindow(); if (a.Length > 0 && a[0] == "--unseen") { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = -6000; w.ShowActivated = w.ShowInTaskbar = false; w.Welcome.Visibility = Visibility.Collapsed; } // the real window, off screen, for AIs and tests that look at it as text
            if (a.Length == 1 && System.IO.File.Exists(a[0])) w.Loaded += (s, e) => w.OpenFile(a[0]); // a file dropped on the exe
            if (Setup.Installed) System.Threading.Tasks.Task.Run(() => { Updater.Sweep(); try { Setup.Register(); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { Log.Write("installed apps: " + e.Message); } /* after an update its version is new */ }); AiLink.Serve(w.Session, true); return app.Run(w);
        }
    }
}
