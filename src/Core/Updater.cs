using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PCEngine
{
    /// <summary>
    /// Keeps PCEngine current from its GitHub releases, as PMod does. Downloads a newer exe next to this one, checks its SHA-256, size and
    /// version, starts it once to see that it runs on this PC, and only then swaps it in.
    /// </summary>
    public static class Updater
    {
        public enum Step
        {
            Idle, Checking, Downloading, Newest, Ready, Failed
        }
        public sealed class Release
        {
            public Version Version; public string Url, Sha256; public long Size;
        }

        const string App = "PCEngine"; /// <summary>What this copy is and where newer ones are; tests point them elsewhere.</summary>
        public static string Feed = "https://api.github.com/repos/itay2405/PCEngine/releases/latest", Exe = Setup.Exe; public static Version Mine = typeof(Updater).Assembly.GetName().Version is var v ? new Version(v.Major, v.Minor, v.Build) : null;
        public static Step Now
        {
            get; private set;
        }
        public static Release Newer
        {
            get; private set;
        }
        static string why; static DateTime at; static int busy; /// <summary>Raised on a background thread.</summary>
        public static event Action Changed;
        static string Folder => Path.Combine(Path.GetDirectoryName(Exe), "update"); static string Staged => Path.Combine(Folder, App + ".exe");
        static void Tell(Step s, string reason = null)
        {
            Now = s;
            why = reason;
            Changed?.Invoke();
        }

        /// <summary>One line for the settings, and what its button does.</summary>
        public static string Line => Now switch { Step.Checking => "Looking for a newer version\u2026", Step.Downloading => $"Downloading {Newer.Version}\u2026", Step.Ready => $"{Newer.Version} is ready. It takes a second to restart.", Step.Failed => why, Step.Newest => "You have the newest version. Checked at " + at.ToString("HH:mm") + ".", _ => "Not checked yet." };
        public static string Button => Now == Step.Ready ? "Restart now" : Now == Step.Failed ? "Try again" : "Check now"; public static bool Working => Now is Step.Checking or Step.Downloading;

        /// <summary>Looks for a newer release and gets it ready. Never throws: what went wrong is in <see cref="Line"/>.</summary>
        public static Task Check() => Task.Run(async () =>
        {
            if (Now == Step.Ready || Interlocked.Exchange(ref busy, 1) == 1)
                return;
            try
            {
                Tell(Step.Checking);
                using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                web.DefaultRequestHeaders.UserAgent.ParseAdd("Updater/1.0"); // GitHub wants some name; nothing about the user goes along
                var r = Read(await web.GetStringAsync(Feed));
                at = DateTime.Now;
                if (r.Version <= Mine)
                {
                    Tell(Step.Newest);
                    return;
                }
                Newer = r;
                Tell(Step.Downloading);
                await Fetch(web, r);
                Log.Write($"update {r.Version} is ready");
                Tell(Step.Ready);
            }
            catch (HttpRequestException e) { Log.Write("update: " + e.Message); Tell(Step.Failed, e.StatusCode == HttpStatusCode.NotFound ? "No published version to compare with yet." : e.StatusCode is { } c ? $"GitHub didn't answer as expected ({(int)c}). PCEngine tries again later." : "Couldn't reach GitHub. Check your connection."); }
            catch (Exception e) { Log.Write("update: " + e); Tell(Step.Failed, e is InvalidDataException ? e.Message : e is TaskCanceledException ? "GitHub took too long to answer." : "The update couldn't be prepared: " + e.Message); }
            finally { busy = 0; }
        });

        /// <summary>The release in GitHub's answer. Refuses one without a checksum, or that isn't served by GitHub over HTTPS.</summary>
        public static Release Read(string json)
        {
            JsonElement all;
            try
            {
                all = JsonDocument.Parse(json).RootElement;
            }
            catch (JsonException) { throw new InvalidDataException("GitHub's answer couldn't be read."); }
            string Of(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
            if (!Version.TryParse((Of(all, "tag_name") ?? "").TrimStart('v', 'V'), out var t))
                throw new InvalidDataException("The newest release has no version number.");
            var r = new Release { Version = new Version(t.Major, t.Minor, Math.Max(0, t.Build)) };
            if (r.Version <= Mine)
                return r;
            var file = all.TryGetProperty("assets", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().FirstOrDefault(a => string.Equals(Of(a, "name"), App + ".exe", StringComparison.OrdinalIgnoreCase)) : default;
            if (file.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"Version {r.Version} is out, but its file isn't there yet.");
            r.Url = Of(file, "browser_download_url");
            r.Size = file.TryGetProperty("size", out var n) && n.TryGetInt64(out var size) ? size : 0;
            var sum = Of(file, "digest") ?? "";
            if (!sum.StartsWith("sha256:") || sum.Length != 71 || r.Size is <= 0 or > 1L << 30)
                throw new InvalidDataException($"Version {r.Version} has no checksum, so PCEngine won't install it by itself.");
            r.Sha256 = sum[7..];
            var test = new Uri(Feed).IsLoopback;
            if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var u) || !(test ? u.IsLoopback : u.Scheme == "https" && u.Host == "github.com"))
                throw new InvalidDataException($"Version {r.Version} isn't on GitHub, so PCEngine won't install it.");
            return r;
        }
        static bool Same(string file, Release r)
        {
            using var f = File.OpenRead(file);
            return f.Length == r.Size && Convert.ToHexString(SHA256.HashData(f)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        static async Task Fetch(HttpClient web, Release r)
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(Staged) || !Same(Staged, r))
            {
                var part = Staged + ".part";
                using (var a = await web.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
                {
                    a.EnsureSuccessStatusCode();
                    using var from = await a.Content.ReadAsStreamAsync();
                    using var to = File.Create(part);
                    var b = new byte[81920];
                    long got = 0;
                    for (int n; (n = await from.ReadAsync(b)) > 0;)
                    {
                        to.Write(b, 0, n);
                        if ((got += n) > r.Size)
                            break;
                    }
                } // more than announced: the check below refuses it
                if (!Same(part, r))
                {
                    File.Delete(part);
                    throw new InvalidDataException("The download was damaged, so it wasn't used.");
                }
                File.Move(part, Staged, true);
            }
            using var held = File.OpenRead(Staged); // nobody can change it between this check and its first start
            if (!Same(Staged, r))
                throw new InvalidDataException("The update changed after it was downloaded, so it wasn't used.");
            var i = FileVersionInfo.GetVersionInfo(Staged);
            if (new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart) != r.Version)
                throw new InvalidDataException($"The file in release {r.Version} is another version, so it wasn't used."); // an older build would update forever
            using var p = Process.Start(new ProcessStartInfo(Staged, "--hello") { UseShellExecute = false, CreateNoWindow = true });
            if (!p.WaitForExit(60000))
            {
                p.Kill();
                throw new InvalidDataException($"Version {r.Version} doesn't start on this PC, so PCEngine stays as it is.");
            }
            if (p.ExitCode != 0)
                throw new InvalidDataException($"Version {r.Version} doesn't start on this PC, so PCEngine stays as it is.");
        }
        /// <summary>Puts the new exe in this one's place; the running ones keep working. The one before stays beside it until the next start.</summary>
        public static bool Swap()
        {
            if (Now != Step.Ready)
                return false;
            try
            {
                if (!Same(Staged, Newer))
                    throw new InvalidDataException("the update changed after it was checked");
                File.Replace(Staged, Exe, $"{Exe}.{DateTime.Now.Ticks}.old", true);
                Log.Write($"updated {Mine} to {Newer.Version}");
                Now = Step.Idle;
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Log.Write("update not installed: " + e); Tell(Step.Failed, "The update couldn't be installed: " + e.Message); return false; }
        }
        /// <summary>Every packed version unpacks itself into a folder of its own, 140 MB each. A folder that something still runs from can't be renamed, so it is left alone; so is one from the last hour, which may be filling up right now.</summary>
        public static void SweepUnpacked(string root, string mine)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(root))
                    if (!d.Equals(Path.TrimEndingDirectorySeparator(mine), StringComparison.OrdinalIgnoreCase) && (d.EndsWith(".gone") || Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddHours(-1)))
                        try
                        {
                            var g = d.EndsWith(".gone") ? d : d + ".gone";
                            if (g != d)
                                Directory.Move(d, g);
                            Directory.Delete(g, true);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            catch (DirectoryNotFoundException) { }
        }
        /// <summary>Earlier versions that nobody runs any more.</summary>
        public static void Sweep()
        {
            if (Setup.Packed && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)) is { } root && Path.GetFileName(root) == App)
                SweepUnpacked(root, AppContext.BaseDirectory);
            try
            {
                foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Exe), App + ".exe.*.old"))
                    try
                    {
                        File.Delete(f);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            catch (DirectoryNotFoundException) { }
        }
    }

    /// <summary>The download is one exe. Opened the first time, it puts itself where programs of one user belong, with an entry in the Start menu.</summary>
    public static class Setup
    {
        public static string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\PCEngine\PCEngine.exe"); public static string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PCEngine.lnk");
        /// <summary>The published single file, not a build folder.</summary>
        public static bool Packed => !Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(Path.GetDirectoryName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase); public static bool Installed => Environment.ProcessPath.Equals(Exe, StringComparison.OrdinalIgnoreCase);
        public static string Desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PCEngine.lnk"), Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PCEngine"; static Version Of(string f)
        {
            var i = FileVersionInfo.GetVersionInfo(f);
            return new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart);
        }
        /// <summary>The version that is installed, null when none is.</summary>
        public static Version There => File.Exists(Exe) ? Of(Exe) : null;
        /// <summary>Copies this exe to its place, unless a newer one is there already: that one updated itself since the download.</summary>
        public static void Put()
        {
            if (There is { } t && t > Of(Environment.ProcessPath))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(Exe));
            if (File.Exists(Exe))
                File.Move(Exe, $"{Exe}.{DateTime.Now.Ticks}.old");
            File.Copy(Environment.ProcessPath, Exe, true);
        }
        public static void Links(bool menu, bool desk)
        {
            Link(Shortcut, menu);
            Link(Desktop, desk);
        }
        public static void Link(string at, bool on)
        {
            if (!on)
            {
                File.Delete(at);
                return;
            }
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var l = shell.CreateShortcut(at);
            l.TargetPath = Exe;
            l.WorkingDirectory = Path.GetDirectoryName(Exe);
            l.Description = "Game memory laboratory";
            l.Save();
        }
        /// <summary>The line in Windows' list of installed apps, where people look to remove a program.</summary>
        public static void Register()
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
            k.SetValue("DisplayName", "PCEngine");
            k.SetValue("DisplayVersion", There.ToString());
            k.SetValue("Publisher", "itay2405");
            k.SetValue("DisplayIcon", Exe);
            k.SetValue("InstallLocation", Path.GetDirectoryName(Exe));
            k.SetValue("UninstallString", $"\"{Exe}\" --remove");
            k.SetValue("URLInfoAbout", "https://github.com/itay2405/PCEngine");
            k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024));
            k.SetValue("NoModify", 1);
            k.SetValue("NoRepair", 1);
        }
        /// <summary>Takes PCEngine off this PC once it has closed. Saved names, values and scripts stay.</summary>
        public static void Remove()
        {
            File.Delete(Shortcut);
            File.Delete(Desktop);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            if (Installed)
                Wipe();
        }
        /// <summary>Deletes the exe as soon as it isn't running any more, and its folder if nothing else is in it.</summary>
        public static void Wipe()
        {
            var d = Path.GetDirectoryName(Exe);
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"(for /l %i in (1,1,600) do @if exist \"{Exe}\" (ping -n 2 127.0.0.1 >nul & del \"{Exe}\")) 2>nul & del \"{Exe}.*.old\" 2>nul & rmdir /s /q \"{d}\\update\" 2>nul & rmdir \"{d}\"\"") { CreateNoWindow = true, UseShellExecute = false });
        }
    }
}
