using System;
using System.IO;
using System.Linq;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>Finding the games on a PC, on a made-up set of folders.</summary>
        static void InstalledTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "pcengine-games-" + Guid.NewGuid().ToString("N")[..8]);
            string second = Path.Combine(root, "second");
            void Make(string f, int size = 10)
            {
                f = Path.Combine(root, f);
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllBytes(f, new byte[size]);
            }
            void Note(string lib, string id, string name, string dir, string more = "")
            {
                var f = Path.Combine(root, lib, "steamapps", $"appmanifest_{id}.acf");
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"installdir\"\t\t\"{dir}\"\n{more}}}\n");
            }
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "steam", "steamapps"));
                File.WriteAllText(Path.Combine(root, "steam", "steamapps", "libraryfolders.vdf"), $"\"libraryfolders\"\n{{\n\t\"1\"\n\t{{\n\t\t\"path\"\t\t\"{second.Replace(@"\", @"\\")}\"\n\t}}\n}}\n");
                const string c = @"steam\steamapps\common\", d = @"second\steamapps\common\";
                Note("steam", "10", "Alpha \\\"Two\\\"", "Alpha", "\t\"LastPlayed\"\t\t\"1700000000\"\n");
                Make(c + @"Alpha\Alpha.exe");
                Make(c + @"Alpha\Alpha_Data\x.txt");
                Make(c + @"Alpha\GameAssembly.dll");
                Make(c + @"Alpha\UnityCrashHandler64.exe", 900);
                Note("second", "11", "Beta", "Beta", "\t\"LastPlayed\"\t\t\"1800000000\"\n");
                Make(d + @"Beta\Beta.exe", 50);
                Make(d + @"Beta\Beta\Binaries\Win64\Beta-Win64-Shipping.exe", 300);
                Make(d + @"Beta\Engine\Binaries\Win64\CrashReportClient.exe", 900);
                Make(d + @"Beta\EasyAntiCheat\EasyAntiCheat_Setup.exe", 900);
                Note("steam", "12", "Gone", "Gone");
                Note("steam", "13", "Only settings", "Only");
                Make(c + @"Only\settings.ini");
                Note("steam", "14", "Only a launcher", "Launch");
                Make(c + @"Launch\gamelaunchhelper.exe");
                Note("steam", "1x", "Odd number", "Alpha");
                Note("steam", "228980", "Shared", "Beta");
                Note("steam", "15", "Pack", "Pack");
                Make(c + @"Pack\Pack.exe", 100);
                Make(c + @"Pack\Pack.pck");
                Note("steam", "16", "Net", "Net");
                Make(c + @"Net\Net.runtimeconfig.json");
                Make(c + @"Net\dotnet\busybox64.exe");
                var l = Installed.Sort(Installed.Steam(Path.Combine(root, "steam")));
                Installed G(string n) => l.FirstOrDefault(g => g.Name.StartsWith(n));
                Check("installed: only what can be started, the last played first", string.Join(",", l.Select(g => g.Name)) == "Beta,Alpha \"Two\",Net,Pack", string.Join(",", l.Select(g => g.Name)));
                Check("installed: a Unity game", G("Alpha") is { Engine: "Unity, IL2CPP", Guard: null, Start: "steam://rungameid/10" } a && a.Exe.EndsWith("Alpha.exe"), G("Alpha")?.Engine + " " + G("Alpha")?.Exe);
                Check("installed: an Unreal game in another library, with its anti-cheat", G("Beta") is { Engine: "Unreal Engine", Guard: "Easy Anti-Cheat" } b && b.Exe.EndsWith("Shipping.exe"), G("Beta")?.Engine + " " + G("Beta")?.Guard + " " + G("Beta")?.Exe);
                Check("installed: Godot and .NET", G("Pack")?.Engine == "Godot" && G("Net") is { Engine: ".NET", Exe: null }, G("Pack")?.Engine + " " + G("Net")?.Engine);
                Check("installed: tells the game from its helpers", G("Beta").Is(G("Beta").Exe) && !G("Beta").Is(Path.Combine(G("Beta").Folder, "Engine", "Binaries", "Win64", "CrashReportClient.exe")) && !G("Beta").Is(G("Alpha").Exe) && !G("Beta").Is(G("Beta").Folder + "2\\x.exe") && !G("Beta").Is(null));
                Make(@"xbox\Gamma\Content\Gamma.exe");
                File.WriteAllText(Path.Combine(root, @"xbox\Gamma\Content\appxmanifest.xml"), "<Package xmlns=\"u:x\"><Identity Name=\"Some.Gamma\" Publisher=\"CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US\"/><Properties><DisplayName>Gamma Ray</DisplayName></Properties><Applications><Application Id=\"Game\"/></Applications></Package>");
                Make(@"xbox\Broken\Content\appxmanifest.xml");
                var x = Installed.Xbox(Path.Combine(root, "xbox")).ToList();
                Check("installed: an Xbox game starts by its package", x.Count == 1 && x[0].Name == "Gamma Ray" && x[0].Start == @"shell:AppsFolder\Some.Gamma_8wekyb3d8bbwe!Game", string.Join(",", x.Select(g => g.Start)));
                string Starts(string id, string app, string head = "")
                {
                    File.WriteAllText(Path.Combine(root, @"xbox\Gamma\Content\appxmanifest.xml"), head + $"<Package><Identity Name=\"{id}\" Publisher=\"CN=X\"/><Applications><Application Id=\"{app}\"/></Applications></Package>");
                    return Installed.Xbox(Path.Combine(root, "xbox")).Select(g => g.Start ?? "none").FirstOrDefault() ?? "unread";
                }
                Check("installed: a package that leads elsewhere isn't started, one with a DTD isn't read", Starts(@"..\..\x", "A") == "none" && Starts("A", "a b") == "none" && Starts("A", "B").EndsWith("!B") && Starts("A", "B", "<!DOCTYPE Package [<!ENTITY x \"y\">]>") == "unread");
                Check("only paths on this PC count as here", Disk.Here(@"C:\a\b.lua") && Disk.Here("scripts/a.lua") && !Disk.Here(@"\\other\share\a.lua") && !Disk.Here("//other/share/a.lua") && !Disk.Here(@"\\?\UNC\other\share\a") && !Disk.Here(@"\??\UNC\other\share\a") && !Disk.Here(@"/\other/a") && !Disk.Here(""));
                Check("installed: no Steam", !Installed.Steam(null).Any() && !Installed.Steam(Path.Combine(root, "nowhere")).Any());
                Check("installed: where a program runs from", Installed.PathOf(Environment.ProcessId)?.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) == true, Installed.PathOf(Environment.ProcessId));
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        }
    }
}
