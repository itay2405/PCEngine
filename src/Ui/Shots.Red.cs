using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace PCEngine
{
    static partial class Shots
    {
        /// <summary>The window with a REDengine game that runs already: --shots DIR "red|PROCESS ID|Class|Function". The game is let go of, not ended.</summary>
        static async Task RedWalk(MainWindow w, string what, Action<string> Pic, Func<Func<bool>, int, Task<bool>> Until)
        {
            var S = w.Session;
            var a = what.Split('|');
            var q = Process.GetProcessById(int.Parse(a[1]));
            string cls = a[2], fn = a[3];
            int n = 0;
            try
            {
                Check("it opens", w.OpenGame(q));
                Check("the engine is read", await Until(() => S.Shapes?.Engine is RedView, 20000), S.EngineNote);
                var e = (RedView)S.Shapes.Engine;
                w.SetLayout("Dissect");
                var ex = w.Panel<ExplorePage>("classes");
                var so = w.Panel<SourcePanel>("source");
                var co = w.Panel<ConsolePanel>("console");
                Check("classes listed", await Until(() => ex.List.Items.Count > 10, 15000));
                await Task.Delay(1500);
                Check("source stands in the middle", w.OnScreen().Contains("source") && w.OnScreen().Contains("console") && !w.OnScreen().Contains("pseudo"), string.Join(" ", w.OnScreen()));
                Pic($"r{++n}");
                ex.Filter.Text = cls;
                await Until(() => ex.List.Items.Cast<ClassInfo>().Any(x => x.Name == cls), 4000);
                ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First(x => x.Name == cls);
                Check("a class's script shows with it", await Until(() => so.Title == cls && so.Body.Contains("class " + cls), 15000), so.Title + " " + so.Status);
                await Until(() => ex.Fields.Items.OfType<ExplorePage.MethodItem>().Any(m => m.Name == fn), 5000);
                Pic($"r{++n}");
                ex.Show(ex.Fields.Items.OfType<ExplorePage.MethodItem>().First(m => m.Name == fn).M);
                Check("at one of its functions", await Until(() => so.Line > 1 && so.Body.Split('\n')[so.Line - 1].Contains("func " + fn), 5000), so.Line + "");
                Pic($"r{++n}");
                var was = so.Body;
                var line = was.Split('\n').Skip(so.Line).First(l => l.EndsWith(";") && l.Contains(" = "));
                so.Body = was.Replace(line, line.Replace(line.TrimStart(), "// " + line.TrimStart()));
                await so.Apply();
                Check("a line is switched off", so.Status.StartsWith("The game runs your") && e.Original(e.Classes().First(c => c.Name == cls).Id) != null, so.Status);
                Pic($"r{++n}");
                var made = SourcePanel.Changed(e, e.Classes().First(c => c.Name == cls));
                Check("and is a cheat's line", made?.Contains($"skip(\"{cls}.{fn}\"") == true, made);
                so.Body = so.Body.Replace("return ", "return  ");
                await so.Apply();
                Check("a second change is told apart from the first", so.Status.StartsWith("Line "), so.Status);
                await so.PutBack();
                Check("and it goes back", so.Body == was && e.Original(e.Classes().First(c => c.Name == cls).Id) == null, so.Status);
                so.Body = was.Replace("func " + fn, "func Other");
                await so.Apply();
                Check("what can't change is explained", so.Status.Contains("numbers, texts, names"), so.Status);
                so.Body = was;
                await so.Search("return");
                Check("every script is searched", so.Title.Contains("return") && so.Body.StartsWith("// "), so.Title);
                Pic($"r{++n}");
                await co.Run("1 + 2 * 3");
                Check("the console answers", co.Last == "7", co.Last);
                if (a.Length > 4)
                    foreach (var c in a[4].Split(';'))
                        await co.Run(c);
                await Task.Delay(400);
                Pic($"r{++n}");
                if (e.EntryAt("Items.Preset_Ajax_Default") != 0)
                {
                    ex.Filter.Text = "M251s Ajax";
                    Check("the game's data is found too", await Until(() => ex.List.Items.Cast<ClassInfo>().Any(x => x.Name == "Items.Preset_Ajax_Default"), 5000));
                    ex.List.SelectedItem = ex.List.Items.Cast<ClassInfo>().First(x => x.Name == "Items.Preset_Ajax_Default");
                    await Task.Delay(1500);
                    Pic($"r{++n}");
                }
                Check("the game goes on", !q.HasExited);
            }
            finally { S.Close(); }
        }
    }
}
