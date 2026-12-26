using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace PCEngine
{
    static partial class SelfTest
    {
        /// <summary>A PCEngine as an AI has it, asked over its own line, with a data folder that goes with it.</summary>
        sealed class Asked : IDisposable
        {
            readonly string data = Path.Combine(Path.GetTempPath(), "pcengine-ask-" + Guid.NewGuid().ToString("N")[..8]); readonly Process ai; int n;
            public Asked()
            {
                Directory.CreateDirectory(data);
                File.WriteAllText(Path.Combine(data, "agreed.txt"), "");
                var utf = new System.Text.UTF8Encoding(false);
                ai = Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"--mcp --data \"{data}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = utf, StandardInputEncoding = utf });
                Send("initialize", new()
                {
                    ["protocolVersion"] = "2025-06-18",
                    ["capabilities"] = new JsonObject(),
                    ["clientInfo"] = new JsonObject { ["name"] = "t", ["version"] = "1" }
                });
            }
            string Send(string method, JsonObject with)
            {
                ai.StandardInput.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++n, ["method"] = method, ["params"] = with }.ToJsonString());
                ai.StandardInput.Flush();
                return ai.StandardOutput.ReadLine();
            }
            public string Do(string tool, params string[] with)
            {
                var a = new JsonObject();
                foreach (var w in with)
                    a[w[..w.IndexOf('=')]] = w[(w.IndexOf('=') + 1)..];
                var r = JsonNode.Parse(Send("tools/call", new()
                {
                    ["name"] = tool,
                    ["arguments"] = a
                }))["result"];
                return ((bool)r["isError"] ? "ERROR " : "") + (string)r["content"][0]["text"];
            }
            public string Make(string line) => Do("cheats", "do=make", "name=c", "line=" + line); public void Off()
            {
                Do("cheats", "do=remove", "name=c");
                Thread.Sleep(150);
            }
            public void Dispose()
            {
                try
                {
                    ai.Kill();
                }
                catch (InvalidOperationException) { }
                ai.WaitForExit(3000);
                var mine = Log.Folder;
                Log.Folder = data;
                AiLink.EndHost();
                Log.Folder = mine;
                try
                {
                    Directory.Delete(data, true);
                }
                catch (IOException) { }
            }
        }
        /// <summary>The words of a cheat that change a game's own scripts, in games written in Lua and in Godot's language.</summary>
        static void WordsTest()
        {
            foreach (var (field, nice) in new[] { ("E_HEALTH_POINT_CURRENT", "Health"), ("goldInt", "Gold"), ("currHealth", "Health"), ("currency", "Currency"), ("SkillPoints", "Skill points"), ("PlayerHP", "Player HP"), ("maxAmmo", "Max ammo"), ("value", "value"), ("Stats[3]", "Stats"), ("Stamina", "Stamina"), ("SaveParameter.Hp.Value", "HP"), ("Health.CurrentValue", "Health") })
                Check($"{field} is called {nice}", Cheats.Nice(field) == nice, Cheats.Nice(field));
            var there = Path.GetFullPath(Built);
            var lua = Path.Combine(there, "lua");
            var godot = Path.Combine(there, "godot", "4.3");
            foreach (var (name, exe, args, dir, cls, hit, two, line, less, own) in new[] { ("Lua", Directory.Exists(lua) ? Directory.GetFiles(lua, "Luasrc-*-64.exe").OrderBy(f => f).LastOrDefault() : null, "", lua, "Player", "takeHit", "\"4\", \"2\"", "self.health = self.health - real", "self.health = self.health + 100", "-- "), ("Godot", Path.Combine(godot, "Practice.exe"), "--headless", godot, "Hero", "take_hit", "\"4\", \"2\"", "health -= real", "health += 100", "# ") })
            {
                if (exe == null || !File.Exists(exe))
                {
                    Check($"no {name} game here to test on", true);
                    continue;
                }
                void Is(string what, string said, params string[] has) => Check($"{name}: {what}", has.All(said.Contains), said.Length > 900 ? said[..900] : said);
                using var q = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                q.OutputDataReceived += (s, e) => { };
                q.BeginOutputReadLine();
                q.ErrorDataReceived += (s, e) => { };
                q.BeginErrorReadLine();
                try
                {
                    Thread.Sleep(1500);
                    using var ai = new Asked();
                    Is("attached", ai.Do("attach", "game=" + q.Id), "Engine: ");
                    string f = cls + "." + hit, health = name == "Lua" ? "G.player.health" : null;
                    long me = 0;
                    if (health == null)
                    {
                        me = Convert.ToInt64(ai.Do("objects", "class=" + cls).Split('\n').First(l => l.Contains("title=\"Knight")).Split(' ')[0], 16);
                        health = me.ToString("X") + ".health";
                    }
                    double Life()
                    {
                        var t = ai.Do("console", "code=" + (me == 0 ? health : "it.health"), me == 0 ? "find=" : "it=" + me.ToString("X"));
                        if (t.StartsWith("ERROR"))
                            t = ai.Do("console", "code=" + health);
                        return double.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN;
                    }
                    string Hit() => ai.Do("call", "function=" + f, "with=[" + two + "]", me == 0 ? "on=G.player" : "on=" + me.ToString("X"));
                    double a = Life();
                    var r = Hit();
                    double b = Life();
                    Check($"{name}: a hit takes 8", a - b == 8, $"{a} {b} {r}");
                    var on = ai.Make($"skip(\"{cls}\", \"{line}\")");
                    a = Life();
                    r = Hit();
                    Check($"{name}: not with that line skipped", Life() == a && on.Contains(" on"), $"{on} {a} {Life()} {r}");
                    Is("which stands there as a remark", ai.Do("source", "class=" + cls, "find=" + line), own + line);
                    ai.Off();
                    a = Life();
                    Hit();
                    Check($"{name}: and again after", a - Life() == 8, $"{a} {Life()}");
                    on = ai.Make($"rewrite(\"{cls}\", \"{line}\", \"{less}\")");
                    a = Life();
                    Hit();
                    Check($"{name}: a line says something else", Life() - a == 100, $"{on} {a} {Life()}");
                    ai.Off();
                    a = Life();
                    Hit();
                    Check($"{name}: and is itself again", a - Life() == 8, $"{a} {Life()}");
                    on = ai.Make($"always(\"{f}\", 0)");
                    a = Life();
                    r = Hit();
                    Check($"{name}: nothing happens at all", Life() == a && r.Trim() == "0", $"{on} {r}");
                    ai.Off();
                    a = Life();
                    Hit();
                    Check($"{name}: until it is off", a - Life() == 8, $"{a} {Life()}");
                    on = ai.Make($"skip(\"{cls}\", \"no such line\")");
                    Is("a line it doesn't have", on, "has no line with that");
                    ai.Off();
                    Is("nothing is left", ai.Do("change_source", "class=" + cls, "restore=true"), "own version already");
                }
                finally { try { q.Kill(); } catch (InvalidOperationException) { } }
            }
        }
    }
}
