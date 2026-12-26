using System;
using System.Windows;

namespace ACLab
{
    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/PCEngine;component/Ui/Theme.xaml") });
            using var cheats = new Cheats();
            if (a.Length > 1 && a[0] == "--test")
                return Test.Run(cheats, a[1]);
            var w = new LabWindow(cheats);
            app.MainWindow = w;
            w.Loaded += (s, e) => new Overlay(cheats) { Owner = null }.Show();
            return app.Run(w);
        }
    }
}
