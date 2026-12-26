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
    /// <summary>One path, and what it leads to at the moment.</summary>
    public class PathItem : Row
    {
        string now = ""; public Address A;
        public string Now
        {
            get => now; set => Set(ref now, value);
        }
        public override string ToString() => A.ToString();
    }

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
            Note.Text = paths.Count > 0 ? $"{paths.Count:N0} paths from before. If the game restarted since, press Keep the ones that still work, and type what it shows." : "Takes a few seconds in a big game.";
            if (paths.Count == 0 && stop == null)
                FindClick(null, null); // whoever comes here wants them
        }
        void Fill()
        {
            List.ItemsSource = paths.Take(500).Select(a => new PathItem { A = a }).ToList();
            CheckB.IsEnabled = paths.Count > 0;
            Look();
        }
        /// <summary>What a path leads to now, as the value itself would be shown; null when it leads nowhere.</summary>
        string Now(Address a) => a.Resolve(S.Game) is var at && at != 0 && S.Game.TryRead(at, k.Length, out var b) ? k.Show(b) : null;
        void Look()
        {
            if (k != null && S.Game != null && List.ItemsSource is List<PathItem> l)
                foreach (var i in l)
                    i.Now = Now(i.A) ?? "nowhere";
        }
        int beat;
        public override void Beat()
        {
            if (++beat % 10 == 0 && stop == null)
                Look();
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
                Note.Text = l.Count == 0 ? "No path found. The value may sit deeper, or be reached in a way that isn't a plain pointer." : $"{l.Count:N0} paths, the most likely first. Some only work by luck. To tell which: load another level or restart the game, press Keep the ones that still work, and type what {k.Name} is then.";
            }
            catch (OperationCanceledException) { Note.Text = "Stopped."; }
            finally { stop = null; FindB.Content = "Find paths"; }
        }
        void CheckClick(object s, RoutedEventArgs e) => W.Ask($"{k.Name} in the game now", "", CheckB, new Rect(CheckB.RenderSize), Keep);
        /// <summary>Keeps the paths that lead to what the game shows now. That is quicker than to find the value again, and after a restart just as telling. Says what is wrong, or null.</summary>
        public string Keep(string shown)
        {
            shown = shown.Trim();
            bool number = double.TryParse(shown, System.Globalization.CultureInfo.InvariantCulture, out var want);
            if (shown == "" || !number && k.Kind is not (Kind.Text or Kind.Bytes))
                return "Type what the game shows now.";
            var (lo, hi) = number ? Values.Around(shown) : default;
            int n = paths.Count;
            var l = paths.Where(a => Now(a) is { } now && (now == shown || number && double.TryParse(now, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= lo && v <= hi)).ToList();
            if (l.Count == 0)
                return $"None of them shows {shown}, so nothing was removed.";
            paths = l;
            Fill();
            Save();
            Note.Text = n == l.Count ? $"All {n:N0} show it. If nothing has moved since you found them, load another level or restart the game, and try again." : $"{l.Count:N0} of {n:N0} still work. Use the first one, or restart once more to be sure.";
            return null;
        }
        void Picked(object s, SelectionChangedEventArgs e) => UseB.IsEnabled = List.SelectedItem != null;
        void UseClick(object s, RoutedEventArgs e)
        {
            if (List.SelectedItem is PathItem { A: var a } && k != null)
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
