using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace PCEngine
{
    /// <summary>
    /// Offers cheats to PMod, the trainer app: opens a filled-in issue on its page. PCEngine sends nothing itself. The user reads the
    /// text in the browser and decides, so nothing about them or their computer goes into it.
    /// </summary>
    static class Submit
    {
        const string Page = "https://github.com/itay2405/PMod/issues/new";
        /// <summary>GitHub refuses addresses above about 8,000 characters.</summary>
        const int Longest = 7500;

        public static (string title, string body) Text(Session s, IReadOnlyList<SavedScript> cheats)
        {
            var g = s.Game;
            var of = s.Shapes?.Engine?.Title;
            string version = null;
            try
            {
                version = FileVersionInfo.GetVersionInfo(g.PathOf(g.Main)).FileVersion?.Trim();
            }
            catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or Win32Exception) { }
            var o = new StringBuilder();
            o.Append($"**Game:** {s.Title}\n");
            o.Append($"**Program:** `{g.Main?.Name ?? g.Name}`, {(g.Is64 ? 64 : 32)}-bit{(string.IsNullOrEmpty(version) ? "" : ", version " + version)}\n");
            if (of != null)
                o.Append($"**Engine:** {of}\n");
            o.Append($"**Made with:** PCEngine {Updater.Mine}\n");
            foreach (var x in cheats)
                o.Append($"\n### {x.Name}\n```lua\n{x.Text.Trim()}\n```\n");
            o.Append("\n### Tried in the game\n- [ ] It does what its name says\n- [ ] Switched off, the game is as before\n\nStore and game version, and anything to know:\n");
            return ($"{s.Title}: {(cheats.Count == 1 ? cheats[0].Name : cheats.Count + " cheats")}", o.ToString());
        }
        /// <summary>The page with the text filled in, or without it when it is too long for an address.</summary>
        public static (string url, bool whole) Url(string title, string body)
        {
            var to = $"{Page}?title={Uri.EscapeDataString(title)}";
            var all = $"{to}&body={Uri.EscapeDataString(body)}";
            return all.Length <= Longest ? (all, true) : (to, false);
        }
        public static void Open(Session s, IReadOnlyList<SavedScript> cheats)
        {
            var w = MainWindow.Now;
            if (s.Game == null || cheats.Count == 0)
            {
                w.Say("Make a cheat first, then submit it.");
                return;
            }
            if (s.Game.Name.StartsWith("Practice"))
            {
                w.Say("This is the practice game. Submit cheats you made for a real one.");
                return;
            }
            var (title, body) = Text(s, cheats);
            var (url, whole) = Url(title, body);
            try
            {
                if (!whole)
                    Clipboard.SetText(body);
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                w.Say(whole ? "Read it over in your browser. It is sent only when you press Create there." : "It is long, so it was copied: paste it in your browser. It is sent only when you press Create there.");
            }
            catch (Exception e) when (e is Win32Exception or System.Runtime.InteropServices.ExternalException) { w.Say("The page couldn't be opened: " + e.Message); }
        }
    }
}
