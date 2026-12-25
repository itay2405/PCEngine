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
            if (a.Length > 1 && a[0] == "--analyze") return SelfTest.Analyze(a[1]);
            if (a.Length > 1 && a[0] == "--look") return LookCommand.Run(a[1], a.Length > 2 ? a[2] : null);
            if (a.Length == 0 && Setup.Packed && !Setup.Installed && !System.Diagnostics.Debugger.IsAttached) { Setup.Install(); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // the window starts background work before Run sets this
            foreach (var f in new[] { "Ui/Theme", "Ui/Pages", "Work/Work" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/PCEngine;component/{f}.xaml") });
            Skin.Apply(); if (a.Length > 0 && a[0] == "--hello") { new MainWindow(); return 0; } // an update shows that it can start here before it is put in place
            app.DispatcherUnhandledException += (s, e) => { Log.Write(e.Exception.ToString()); e.Handled = MainWindow.Now?.IsLoaded == true; MainWindow.Now?.Say("Something went wrong: " + e.Exception.Message); };
            if (a.Length > 1 && a[0] == "--shots") { if (a.Length > 2) Shots.Only = a[2]; return Shots.Run(app, a[1]); }
            var w = new MainWindow(); if (a.Length > 0 && a[0] == "--unseen") { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = w.Top = -6000; w.ShowActivated = w.ShowInTaskbar = false; w.Welcome.Visibility = Visibility.Collapsed; } // the real window, off screen, for AIs and tests that look at it as text
            if (Setup.Installed) System.Threading.Tasks.Task.Run(Updater.Sweep); AiLink.Serve(w.Session, true); return app.Run(w);
        }
    }
}
