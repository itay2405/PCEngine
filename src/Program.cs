using System;
using System.Linq;
using System.Windows;

namespace PCEngine
{
    public static class Program
    {
        [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
        [STAThread]
        public static int Main(string[] a)
        {
            System.Text.RegularExpressions.Regex.CacheSize = 1000; // .NET keeps only 15 patterns and builds the others anew each time: finding cheats took ten times as long
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            int di = Array.IndexOf(a, "--data");
            if (di >= 0 && di + 1 < a.Length)
            {
                Log.Folder = System.IO.Path.GetFullPath(a[di + 1]);
                a = a.Take(di).Concat(a.Skip(di + 2)).ToArray();
            }
            if (a.Length > 0 && a[0] == "--mcp")
                return AiLink.Mcp();
            if (a.Length > 0 && a[0] == "--ask")
                return AiLink.Ask(a.Skip(1).ToArray());
            if (a.Length > 0 && a[0] == "--host")
                return AiLink.Host();
            if (a.Length > 0 && a[0] == "--selftest")
                return SelfTest.Run(a.Length > 1 ? a[1] : null, a.Length > 2 ? a[2] : null);
            if (a.Length > 3 && a[0] == "--library")
            {
                var l = Library.Read(a.Skip(3), a[2] == "64", Pdb.Plain);
                l.Save(a[1]);
                return l.Whole.Count == 0 ? 1 : 0;
            }
            if (a.Length > 2 && a[0] == "--blueprints")
                return Paper.Drawn(int.Parse(a[1]), a[2]);
            if (a.Length > 2 && a[0] == "--exam")
                return Paper.Exam(a[1], a[2]);
            if (a.Length > 2 && a[0] == "--pseudosteps")
                return SelfTest.PseudoSteps(a[1], Convert.ToInt64(a[2], 16));
            if (a.Length > 3 && a[0] == "--pseudostat")
                return SelfTest.PseudoStat(a[1], int.Parse(a[2]), a[3]);
            if (a.Length > 2 && a[0] == "--paper")
                return Paper.Write(a[1], a[2]);
            if (a.Length > 1 && a[0] == "--analyze")
                return SelfTest.Analyze(a[1]);
            if (a.Length > 1 && a[0] == "--look")
                return LookCommand.Run(a[1], a.Length > 2 ? a[2] : null);
            if (a.Length == 1 && a[0] == "--remove") // from Windows' list of installed apps
            {
                if (MessageBox.Show("Remove PCEngine from this PC?\n\nYour names, values and scripts stay in " + Log.Folder, "PCEngine", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return 1;
                try
                {
                    Setup.Remove();
                    return 0;
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { MessageBox.Show("PCEngine couldn't be removed: " + e.Message, "PCEngine"); return 1; }
            }
            if (a.Length > 0 && a[0].StartsWith("-") && a[0] is not ("--unseen" or "--hello" or "--shots"))
            {
                bool asked = a[0] is "--help" or "-h";
                (asked ? Console.Out : Console.Error).WriteLine((asked ? "" : $"PCEngine doesn't know \"{a[0]}\".\n\n") + "PCEngine.exe                              opens the window\nPCEngine.exe FILE                         opens it with a program or library, without running that\nPCEngine.exe --mcp                        serves its tools to an AI (docs/AI.md)\nPCEngine.exe --ask                        lists the tools\nPCEngine.exe --ask TOOL name=value ...    uses one of them\nPCEngine.exe --data FOLDER ...            keeps names, values and scripts in another folder");
                return asked ? 0 : 1;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // the window starts background work before Run sets this
            foreach (var f in new[] { "Ui/Theme", "Ui/Pages", "Work/Work" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/PCEngine;component/{f}.xaml") });
            if (a.Length > 1 && a[0] == "--shots")
                Log.Folder = Shots.Own(a[1]); // before anything reads the user's settings
            Skin.Apply();
            if (a.Length > 0 && a[0] == "--hello")
            {
                new MainWindow();
                return 0;
            } // an update shows that it can start here before it is put in place
            app.DispatcherUnhandledException += (s, e) => { Log.Write(e.Exception.ToString()); e.Handled = MainWindow.Now?.IsLoaded == true; MainWindow.Now?.Say("Something went wrong: " + e.Exception.Message); };
            if (a.Length > 1 && a[0] == "--shots")
            {
                if (a.Length > 2)
                    Shots.Only = a[2];
                return Shots.Run(app, a[1]);
            }
            if (a.Length == 0 && Setup.Packed && !Setup.Installed && !System.Diagnostics.Debugger.IsAttached)
                return app.Run(new SetupWindow()); // the download
            var w = new MainWindow();
            if (a.Length > 0 && a[0] == "--unseen")
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = w.Top = -6000;
                w.ShowActivated = w.ShowInTaskbar = false;
                w.WindowState = WindowState.Normal; /* the last visit may have ended maximized, and such a window can't open without taking the focus */
                w.Welcome.Visibility = Visibility.Collapsed;
            } // the real window, off screen, for AIs and tests that look at it as text
            if (a.Length == 1 && System.IO.File.Exists(a[0]))
                w.Loaded += (s, e) => w.OpenFile(a[0]); // a file dropped on the exe
            if (Setup.Installed)
                System.Threading.Tasks.Task.Run(() => { Updater.Sweep(); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); /* an update may have brought a new icon */ try { Setup.Register(); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { Log.Write("installed apps: " + e.Message); } /* after an update its version is new */ });
            AiLink.Serve(w.Session, true);
            return app.Run(w);
        }
    }
}
