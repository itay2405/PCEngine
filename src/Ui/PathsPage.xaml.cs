using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCEngine
{
    public partial class PathsPage : PageBase
    {
        Kept k; List<Address> paths = new(); CancellationTokenSource stop;
        public PathsPage()
        {
            InitializeComponent();
        }
        string Store => System.IO.Path.Combine(Session.Folder, S.Game.Name + ".paths.json");
        public override void Reset()
        {
            stop?.Cancel();
            k = null;
            paths.Clear();
            List.ItemsSource = null;
            Note.Text = S.Game == null ? "Choose a game first." : "";
            FindB.IsEnabled = CheckB.IsEnabled = false;
        }
        /// <summary>For a value on the list. Paths found before (even in an earlier run of the game) come back, to be checked against it.</summary>
        public void Open(Kept x)
        {
            k = x;
            Title.Text = "Find paths to " + x.Name;
            paths = new();
            try
            {
                if (File.Exists(Store))
                    paths = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(Store)).GetValueOrDefault(x.Name)?.Select(t => Address.Parse(t)).Where(a => a != null).ToList() ?? new();
            }
            catch (Exception e) when (e is IOException or JsonException) { Log.Write("paths: " + e.Message); }
            Fill();
            FindB.IsEnabled = true;
            Note.Text = paths.Count > 0 ? $"{paths.Count:N0} paths from before. If the game restarted since, press Keep only the ones that still work." : "Takes a few seconds in a big game.";
        }
        void Fill()
        {
            List.ItemsSource = paths.Take(500).ToList();
            CheckB.IsEnabled = paths.Count > 0;
        }
        void Save()
        {
            try
            {
                var d = File.Exists(Store) ? JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(Store)) : new();
                d[k.Name] = paths.Take(2000).Select(a => a.ToString()).ToArray();
                Directory.CreateDirectory(Session.Folder);
                File.WriteAllText(Store, JsonSerializer.Serialize(d));
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("paths: " + e.Message); S.Say("The paths couldn't be saved for next time: " + e.Message); }
        }
        public async void FindClick(object s, RoutedEventArgs e)
        {
            if (stop != null)
            {
                stop.Cancel();
                return;
            }
            if (k == null || k.At == 0)
            {
                S.Say("This value is gone. Find it again first.");
                return;
            }
            var p = S.Game;
            long at = k.At;
            stop = new();
            FindB.Content = "Stop";
            try
            {
                var prog = new Progress<string>(t => Note.Text = t);
                var l = await Task.Run(() => Paths.Find(p, at, progress: prog, stop: stop.Token));
                if (S.Game != p)
                    return;
                paths = l;
                Fill();
                Save();
                Note.Text = l.Count == 0 ? "No path found. The value may sit deeper, or be reached in a way that isn't a plain pointer." : $"{l.Count:N0} paths, the most likely first. Some only work by luck. To tell which: restart the game, find {k.Name} again under the same name, come back here and press Keep only the ones that still work.";
            }
            catch (OperationCanceledException) { Note.Text = "Stopped."; }
            finally { stop = null; FindB.Content = "Find paths"; }
        }
        public void CheckClick(object s, RoutedEventArgs e)
        {
            if (k == null || k.At == 0)
            {
                S.Say("This value is gone. Find it again first.");
                return;
            }
            int n = paths.Count;
            var l = Paths.Keep(S.Game, paths, k.At);
            if (l.Count == 0)
            {
                S.Say("None of them lead to this value, so nothing was removed. Is it the right value?");
                return;
            }
            paths = l;
            Fill();
            Save();
            Note.Text = n == l.Count ? $"All {n:N0} still work. If the game hasn't restarted since you found them, restart it and try again." : $"{l.Count:N0} of {n:N0} still work. Use the first one, or restart once more to be sure.";
        }
        void Picked(object s, SelectionChangedEventArgs e) => UseB.IsEnabled = List.SelectedItem != null;
        void UseClick(object s, RoutedEventArgs e)
        {
            if (List.SelectedItem is Address a && k != null)
            {
                k.MoveTo(a);
                S.Say($"{k.Name} now follows {a} and is remembered for this game.");
            }
        }
        void UseDouble(object s, MouseButtonEventArgs e)
        {
            if (OnRow(e.OriginalSource))
                UseClick(null, null);
        }
    }
}
