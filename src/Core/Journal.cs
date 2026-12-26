using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace PCEngine
{
    /// <summary>
    /// What is changed in a game's code right now, on disk, so that a PCEngine that was ended or crashed doesn't leave its hooks in the game: the next one to open
    /// that same game puts them back. A line "+address before after" is written before each change, "-address" once it is undone; "watch" and "unwatch" when the debugger sets watchpoints and when none is left.
    /// </summary>
    public sealed class Journal
    {
        readonly string file; StreamWriter o; readonly Dictionary<long, byte[]> open = new(); static string Folder => Path.Combine(Log.Folder, "changes");
        /// <summary>The same process, not a later one Windows gave the same number.</summary>
        static string Key(Process g)
        {
            try
            {
                return $"{g.Id}-{g.StartTime.ToUniversalTime().Ticks:X}";
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
        }
        public Journal(Proc p)
        {
            file = p.File_ == null && Key(p.Process) is { } k ? Path.Combine(Folder, $"{k}.{Environment.ProcessId}-{Guid.NewGuid():N}.txt") : null;
        }

        readonly HashSet<long> lasting = new();
        /// <param name="lasts">PCEngine's own door into the game, which stays until it lets go; no cheat takes it back</param>
        public void Did(long at, byte[] before, byte[] after, bool lasts = false)
        {
            if (file == null)
                return;
            lock (open)
                try
                {
                    if (lasts)
                        lasting.Add(at);
                    if (open.TryGetValue(at, out var first) && after.AsSpan().SequenceEqual(first))
                    {
                        Undid(at);
                        return;
                    }
                    Start();
                    o.WriteLine($"+{at:X} {Convert.ToHexString(before)} {Convert.ToHexString(after)}");
                    open.TryAdd(at, before);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("journal: " + e.Message); }
        }
        /// <summary>What is changed in the game right now, and what was there before. PCEngine's own doors aren't among it.</summary>
        public Dictionary<long, byte[]> Open
        {
            get
            {
                lock (open)
                    return open.Where(x => !lasting.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
            }
        }
        void Start()
        {
            if (o != null)
                return;
            Directory.CreateDirectory(Folder);
            o = new StreamWriter(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
            using var me = Process.GetCurrentProcess();
            o.WriteLine(Key(me));
        }
        bool watching; public void Watching(bool on)
        {
            if (file == null || on == watching)
                return;
            lock (open)
                try
                {
                    Start();
                    o.WriteLine(on ? "watch" : "unwatch");
                    watching = on;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException) { Log.Write("journal: " + e.Message); }
        }
        public void Undid(long at)
        {
            lock (open)
                if (open.Remove(at))
                    try
                    {
                        o.WriteLine($"-{at:X}");
                    }
                    catch (IOException) { }
        }
        /// <summary>Everything was put back, or the game is gone. What couldn't be put back stays on file.</summary>
        public void Close(bool gone)
        {
            lock (open)
            {
                if (o == null)
                    return;
                try
                {
                    o.Dispose();
                    if (gone || open.Count == 0 && !watching)
                        File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                o = null;
            }
        }

        /// <summary>Puts back what a PCEngine that is no longer running left in this game, newest first, but only where its bytes are still there. Says how many places that were.</summary>
        public static int Heal(Proc p)
        {
            int n = 0;
            if (Key(p.Process) is not { } key || !Directory.Exists(Folder))
                return 0;
            foreach (var f in Directory.GetFiles(Folder, "*.txt"))
                try
                {
                    var name = Path.GetFileName(f);
                    if (!name.StartsWith(key + "."))
                    {
                        if (!Runs(name.Split('.')[0]))
                            File.Delete(f);
                        continue;
                    } // that game has closed
                    string[] l;
                    using (var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                        l = r.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    if (l.Length == 0 || Runs(l[0]))
                        continue;
                    var left = new List<(long at, byte[] was, byte[] now)>();
                    if (l.LastOrDefault(x => x is "watch" or "unwatch") == "watch")
                    {
                        Debugger.Unwatch(p);
                        n++;
                        Log.Write($"took watchpoints out that an earlier PCEngine left in {p.Name}");
                    }
                    foreach (var x in l.Skip(1).Where(x => !x.EndsWith("watch")))
                        try
                        {
                            if (x[0] == '-')
                            {
                                long at = Convert.ToInt64(x[1..], 16);
                                int i = left.FindLastIndex(y => y.at == at);
                                if (i >= 0)
                                    left.RemoveAt(i);
                            }
                            else
                            {
                                var w = x[1..].Split(' ');
                                left.Add((Convert.ToInt64(w[0], 16), Convert.FromHexString(w[1]), Convert.FromHexString(w[2])));
                            }
                        }
                        catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { } // the line it died on
                    for (int i = left.Count - 1; i >= 0; i--)
                        if (p.TryRead(left[i].at, left[i].now.Length, out var b) && b.AsSpan().SequenceEqual(left[i].now))
                        {
                            p.Write(left[i].at, left[i].was);
                            n++;
                        }
                    File.Delete(f);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadAddress) { Log.Write("journal: " + e.Message); }
            if (n > 0)
                Log.Write($"put back {n} changes an earlier PCEngine left in {p.Name}");
            return n;
        }
        static bool Runs(string who)
        {
            if (!int.TryParse(who.Split('-')[0], out var id))
                return false;
            try
            {
                using var q = Process.GetProcessById(id);
                return Key(q) is not { } k || k == who;
            }
            catch (ArgumentException) { return false; }
        }
    }
}
