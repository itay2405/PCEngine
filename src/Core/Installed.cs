using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace PCEngine
{
    /// <summary>A game that is on this PC, whether it runs or not: where it is, what it was made with, how to start it.</summary>
    public sealed class Installed
    {
        public string Name, Folder, Store, /* what Windows is asked to open; null starts Exe */ Start, Exe, Engine = "", Guard; public DateTime Played;

        // no game's own program: tools, helpers, and what only starts something else
        static readonly Regex Helper = new(@"crash|redist|setup|install|unins|launch|helper|report|updat|cleanup|anti_?cheat|battleye|beservice|dotnetfx|directx|dxwebsetup|busybox|server|webview|subprocess|ffmpeg|7z|quicksfv|config|benchmark|editor|modengine", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly (string mark, string name)[] Guards = { ("EasyAntiCheat", "Easy Anti-Cheat"), ("BattlEye", "BattlEye"), ("AntiCheatExpert", "Anti-Cheat Expert"), ("GameGuard", "nProtect GameGuard"), ("XignCode", "XIGNCODE") };
        public static bool Helps(string exe) => Helper.IsMatch(Path.GetFileNameWithoutExtension(exe));

        /// <summary>Every game the stores and the usual folders know of, the last played first. One store that can't be read never hides the others.</summary>
        public static List<Installed> Find()
        {
            var all = new List<Installed>();
            foreach (var read in new Func<IEnumerable<Installed>>[] { () => Steam(SteamFolder()), Epic, Gog, Ubisoft, () => Drives().SelectMany(d => Xbox(Path.Combine(d, "XboxGames"))), () => Drives().SelectMany(d => new[] { "Games", "GOG Games", "Epic Games", @"Program Files\Epic Games", @"Program Files\EA Games" }.SelectMany(n => Loose(Path.Combine(d, n)))) })
                try
                {
                    all.AddRange(read());
                }
                catch (Exception e) when (Bad(e)) { Log.Write("installed games: " + e.Message); }
            return Sort(all);
        }
        static bool Bad(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException or XmlException or ArgumentException or FormatException or NotSupportedException;
        public static List<Installed> Sort(IEnumerable<Installed> all) => all.Where(g => !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Folder) && Directory.Exists(g.Folder)).GroupBy(g => Path.GetFullPath(g.Folder).TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).AsParallel().Where(g => { try { return g.Look(); } catch (Exception e) when (Bad(e)) { return false; } }).ToList().OrderByDescending(g => g.Played).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
        static IEnumerable<string> Drives() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName);

        static string SteamFolder() => (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null)) as string;
        static string Told(string text, string key) => Regex.Match(text, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase) is { Success: true } m ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : null;
        public static IEnumerable<Installed> Steam(string steam)
        {
            if (steam == null || !Directory.Exists(steam))
                yield break;
            var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(list))
                foreach (System.Text.RegularExpressions.Match m in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\""))
                    libs.Add(Path.GetFullPath(Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1")));
            libs.Add(Path.GetFullPath(steam));
            foreach (var apps in libs.Select(l => Path.Combine(l, "steamapps")).Where(Directory.Exists))
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    var t = File.ReadAllText(f);
                    if (Told(t, "installdir") is not { } dir || Told(t, "appid") is not { } id || !id.All(char.IsAsciiDigit) || id == "228980" /* parts the games share */)
                        continue;
                    yield return new Installed { Store = "Steam", Name = Told(t, "name"), Folder = Path.Combine(apps, "common", dir), Start = "steam://rungameid/" + id, Played = long.TryParse(Told(t, "LastPlayed"), out var s) && s > 0 ? DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime : default };
                }
        }
        static IEnumerable<Installed> Epic()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir))
                yield break;
            foreach (var f in Directory.GetFiles(dir, "*.item"))
            {
                using var d = JsonDocument.Parse(File.ReadAllText(f));
                string S(string k) => d.RootElement.TryGetProperty(k, out var v) ? v.GetString() : null;
                yield return new Installed { Store = "Epic", Name = S("DisplayName"), Folder = S("InstallLocation"), Start = S("AppName") is { } a ? $"com.epicgames.launcher://apps/{Uri.EscapeDataString(a)}?action=launch&silent=true" : null };
            }
        }
        static IEnumerable<Installed> Keys(string path, Func<string, RegistryKey, Installed> read)
        {
            using var k = Registry.LocalMachine.OpenSubKey(path);
            if (k != null)
                foreach (var n in k.GetSubKeyNames())
                {
                    using var s = k.OpenSubKey(n);
                    if (s != null)
                        yield return read(n, s);
                }
        }
        static IEnumerable<Installed> Gog() => Keys(@"SOFTWARE\WOW6432Node\GOG.com\Games", (id, k) => new Installed { Store = "GOG", Name = k.GetValue("gameName") as string, Folder = k.GetValue("path") as string });
        static IEnumerable<Installed> Ubisoft() => Keys(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", (id, k) => { var dir = (k.GetValue("InstallDir") as string)?.Replace('/', '\\').TrimEnd('\\'); return new Installed { Store = "Ubisoft", Name = dir == null ? null : Path.GetFileName(dir), Folder = dir, Start = id.All(char.IsAsciiDigit) ? $"uplay://launch/{id}/0" : null }; });
        public static IEnumerable<Installed> Xbox(string root)
        {
            if (!Directory.Exists(root))
                yield break;
            foreach (var g in Directory.GetDirectories(root))
            {
                var dir = Path.Combine(g, "Content");
                var f = Path.Combine(dir, "appxmanifest.xml");
                if (!File.Exists(f))
                    continue;
                XElement x;
                try
                {
                    using var r = XmlReader.Create(f, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                    x = XDocument.Load(r).Root;
                }
                catch (Exception e) when (Bad(e)) { continue; }
                XElement At(string n) => x.Descendants().FirstOrDefault(e => e.Name.LocalName == n);
                var name = At("DisplayName")?.Value;
                if (string.IsNullOrEmpty(name) || name.StartsWith("ms-resource"))
                    name = Path.GetFileName(g);
                string who = (string)At("Identity")?.Attribute("Name"), maker = (string)At("Identity")?.Attribute("Publisher"), app = (string)At("Application")?.Attribute("Id");
                static bool Word(string s) => s != null && Regex.IsMatch(s, @"^[A-Za-z0-9.\-]+\z"); // Windows is asked to open it: nothing that leads elsewhere
                yield return new Installed { Store = "Xbox", Name = name, Folder = dir, Start = Word(who) && Word(app) && maker != null ? $@"shell:AppsFolder\{who}_{Maker(maker)}!{app}" : null };
            }
        }
        /// <summary>The thirteen letters Windows makes of a publisher's name, which end the name of every package of theirs.</summary>
        public static string Maker(string publisher)
        {
            var h = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
            var bits = string.Concat(h.Take(8).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))) + "0";
            return string.Concat(Enumerable.Range(0, 13).Select(i => "0123456789abcdefghjkmnpqrstvwxyz"[Convert.ToInt32(bits.Substring(i * 5, 5), 2)]));
        }
        static IEnumerable<Installed> Loose(string root) => !Directory.Exists(root) ? Array.Empty<Installed>() : Directory.GetDirectories(root).Where(d => !Regex.IsMatch(Path.GetFileName(d), "^(UE_|Launcher$|DirectXRedist$)")).Select(d => new Installed { Store = "", Name = Path.GetFileName(d), Folder = d });

        /// <summary>Goes through the folder for the game's own program, its engine and its anti-cheat. False when there is nothing to start.</summary>
        bool Look()
        {
            var o = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
            var files = new List<FileInfo>();
            foreach (var i in new DirectoryInfo(Folder).EnumerateFileSystemInfos("*", o))
            {
                Guard ??= Guards.FirstOrDefault(g => i.Name.StartsWith(g.mark, StringComparison.OrdinalIgnoreCase)).name;
                if (i is FileInfo f && f.Extension.ToLowerInvariant() is ".exe" or ".pck" or ".win" or ".asar" || i.Name is "UnityPlayer.dll" or "GameAssembly.dll" or "nw.dll" || i.Name.StartsWith("re_chunk_000", StringComparison.OrdinalIgnoreCase) || i.Name.EndsWith(".runtimeconfig.json"))
                    if (i is FileInfo k)
                        files.Add(k);
            }
            static string Bare(FileInfo f) => Path.GetFileNameWithoutExtension(f.Name);
            static bool Unity(FileInfo f) => Directory.Exists(Path.Combine(f.DirectoryName, Bare(f) + "_Data"));
            static bool Unreal(FileInfo f) => f.Name.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase);
            bool Has(Func<FileInfo, bool> what) => files.Any(what);
            var main = files.Where(f => f.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && (Unity(f) || Unreal(f) || !Helps(f.Name))).OrderByDescending(f => Unity(f) || Unreal(f)).ThenBy(f => Unity(f) ? f.FullName.Length : 0).ThenByDescending(f => f.Length).FirstOrDefault();
            Exe = main?.FullName;
            bool net = Has(f => f.Name.EndsWith(".runtimeconfig.json") && f.DirectoryName.Equals(Path.GetFullPath(Folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (main == null)
            {
                Engine = ".NET";
                return net && Start != null;
            }
            Engine = Unity(main) ? Has(f => f.Name == "GameAssembly.dll" && f.DirectoryName == main.DirectoryName) ? "Unity, IL2CPP" : "Unity, Mono" : Unreal(main) || Directory.Exists(Path.Combine(Folder, "Engine", "Binaries")) ? "Unreal Engine" : Has(f => f.Name.StartsWith("re_chunk_000", StringComparison.OrdinalIgnoreCase)) ? "RE Engine" : Directory.Exists(Path.Combine(Folder, "r6", "scripts")) || Directory.Exists(Path.Combine(Folder, "r6", "cache")) ? "REDengine" : Has(f => f.Extension.Equals(".pck", StringComparison.OrdinalIgnoreCase) && Bare(f) == Bare(main)) ? "Godot" : Has(f => f.Name == "data.win") ? "GameMaker" : Has(f => f.Extension == ".asar" || f.Name == "nw.dll") ? "JavaScript" : net || Managed(main.FullName) ? ".NET" : "";
            return true;
        }
        static bool Managed(string exe)
        {
            try
            {
                using var s = File.OpenRead(exe);
                using var p = new PEReader(s);
                return p.HasMetadata;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException) { return false; }
        }

        /// <summary>Starts it the way its store does. Null, or what went wrong.</summary>
        public string Run()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Start ?? Exe) { UseShellExecute = true, WorkingDirectory = Start == null ? Path.GetDirectoryName(Exe) : "" })?.Dispose();
                return null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return $"{Name} didn't start: {e.Message}"; }
        }
        /// <summary>Whether a program belongs to this game and is the game itself, not its launcher.</summary>
        public bool Is(string exe) => exe != null && exe.StartsWith(Path.GetFullPath(Folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && (exe.Equals(Exe, StringComparison.OrdinalIgnoreCase) || !Helps(exe));

        [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr p, uint flags, StringBuilder path, ref int n);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        /// <summary>Where a program runs from. Windows tells this even about programs that can't be opened.</summary>
        public static string PathOf(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero)
                return null;
            var t = new StringBuilder(1024);
            int n = 1024;
            var ok = QueryFullProcessImageName(h, 0, t, ref n);
            CloseHandle(h);
            return ok ? t.ToString() : null;
        }
    }
}
