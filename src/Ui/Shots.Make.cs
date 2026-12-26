using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PCEngine
{
    static partial class Shots
    {
        /// <summary>Someone who knows nothing about memory makes a cheat: only what stands on the buttons is used, and what the game shows.</summary>
        static async Task MakeWalk(MainWindow w, Action<string> Pic, Func<Func<bool>, int, Task<bool>> Until, Func<string, Task<string[]>> Play, Action<string> Fits)
        {
            var S = w.Session;
            var page = w.Panel<MakePage>("make");
            IEnumerable<DependencyObject> All(DependencyObject d)
            {
                yield return d;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                    foreach (var x in All(VisualTreeHelper.GetChild(d, i)))
                        yield return x;
            }
            ButtonBase Find(string text) => All(page).OfType<ButtonBase>().FirstOrDefault(b => b.IsVisible && (b.Content as string == text || AutomationProperties.GetName(b) == text));
            bool Can(string text) => Find(text)?.IsEnabled == true;
            string Seen()
            {
                w.UpdateLayout(); /* a button drawn just now has no text before */
                return string.Join(" | ", Drawn(page).Where(t => t.Length > 3));
            }
            bool Press(string text)
            {
                w.UpdateLayout();
                var b = Find(text);
                Check($"\u201C{text}\u201D is there", b?.IsEnabled == true, b == null ? Seen() : "");
                if (b?.IsEnabled != true)
                    return false;
                if (b is ToggleButton t)
                    t.IsChecked = b is RadioButton || t.IsChecked != true;
                b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                w.UpdateLayout();
                return true;
            }
            void Type(string box, string text)
            {
                w.UpdateLayout();
                var b = All(page).OfType<TextBox>().FirstOrDefault(b => AutomationProperties.GetName(b) == box);
                Check($"a box for \u201C{box}\u201D", b != null, b == null ? Seen() : "");
                if (b != null)
                    b.Text = text;
            }
            double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);
            w.SetLayout("Find");
            await Task.Delay(300);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            Check("the page is there without looking for it", w.OnScreen().Contains("make"), string.Join(" ", w.OnScreen()));
            w.UpdateLayout();
            Pic("make-1");
            Fits("making a cheat");

            // one of a few that are left: try them until the game shows the change
            async Task Choose(Func<string[], double> shows)
            {
                for (int i = 0; i < 9 && S.Kept.Count == 0; i++)
                {
                    if (!Can("Try it"))
                        break;
                    var was = shows(await Play("h0"));
                    Press("Try it");
                    await Task.Delay(550);
                    if (!Can("Yes"))
                        continue;
                    if (i == 0)
                        Pic("make-try");
                    Press(shows(await Play("h0")) != was ? "Yes" : "No");
                    await Task.Delay(100);
                }
            }
            await Play("n");
            var now = await Play("h13");
            Type("The number the game shows now", now[2]);
            Press("Find it");
            await Until(() => S.Scanner.Started && Can("Narrow down") || Can("Try it"), 15000);
            w.UpdateLayout();
            Pic("make-many");
            for (int i = 0; i < 6 && !Can("Try it"); i++)
            {
                now = await Play("h" + (3 + i));
                Type("The number the game shows after it changed", now[2]);
                Press("Narrow down");
                await Task.Delay(60);
                await Until(() => Can("Try it") || Can("Narrow down"), 15000);
            }
            Check("a few are left", Can("Try it"), Seen());
            await Choose(n => Num(n[2]));
            Check("the real one is found", S.Kept.Count == 1 && (await Play("h0"))[2] == now[2], $"{S.Kept.Count} {Seen()}");
            if (S.Kept.Count == 0)
                return;
            var k = S.Kept[0];
            Check("it is the health itself, not a copy", k.At == Convert.ToInt64(now[1], 16) + 12 && k.Kind == Kind.Float, $"{k.At:X} {k.Kind} {k.Address} {k.Place} instead of {now[1]}");

            Press("Health");
            Check("it has a name", k.Name == "Health", k.Name);
            Press("Never goes down");
            Press("Loses 10\u00D7 as much");
            Pic("make-2");
            Fits("what should happen");
            Press("Next");
            Press("Watch it change");
            await Task.Delay(300);
            Pic("make-watch");
            for (int i = 0; i < 60 && !Can("Switch the cheat on"); i++)
            {
                await Play("h1");
                await Task.Delay(50);
            }
            Check("the code is caught", Seen().Contains("HurtEntity"), Seen() + $" / attached {S.Debugger?.Attached}, points {string.Join(", ", S.Debugger?.Points.Select(x => $"{x.At:X} {(x.Off ? "off" : "on")} {x.Hits} {x.Touches.Count}") ?? new[] { "none" })}, health {(await Play("h0"))[2]}, page seen {page.IsVisible}");
            Pic("make-3");
            Press("Switch the cheat on");
            await Until(() => S.Steering.Count == 1, 5000);
            await Task.Delay(300);
            var c = S.Scripts.FirstOrDefault(x => x.Name == "Health never goes down");
            Check("the cheat is on", c?.On == true && c.Problem == null, c?.Problem ?? Seen());
            double had = Num((await Play("h0"))[2]);
            await Play("h20");
            now = await Play("h20");
            Check("health stays", Num(now[2]) == had, now[2]);
            await Until(() => Seen().Contains("was about to change 2 times"), 3000);
            Check("it says what it has done", Seen().Contains("was about to change 2 times"), Seen());
            Pic("make-4");
            Fits("the finished cheat");
            now = await Play("h-3");
            Check("and may rise", Num(now[2]) == had + 3, now[2]);
            Check("it is a cheat of the user's", w.Session.OwnCheats.Contains(c));
            var (title, body) = Submit.Text(S, new[] { c });
            Check("it can be offered to PMod", Can("Submit to PMod") && title.EndsWith(": " + c.Name) && body.Contains(c.Text.Trim()) && body.Contains("Practice64.exe") && Submit.Url(title, body) is { whole: true } u && Uri.TryCreate(u.url, UriKind.Absolute, out var to) && to.Host == "github.com", title + "\n" + body);
            Check("without anything about this computer", !body.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !body.Contains(":\\"), body);
            Check("a long one goes without its text", Submit.Url(title, new string('\n', 4000)) is { whole: false, url.Length: < 7500 });
            Press("Health never goes down");
            await Task.Delay(300);
            now = await Play("h5");
            Check("switched off, it hurts again", Num(now[2]) == had - 2, now[2]);
            Press("Health never goes down");
            await Until(() => S.Steering.Count == 1, 5000);
            now = await Play("h5");
            Check("and on again", Num(now[2]) == had - 2, now[2]);
            Check("a way that lasts is found", await Until(() => k.Stable, 40000), k.Place);
            await Task.Delay(300);
            Check("and said", Seen().Contains("after a restart"), Seen());

            // thought better of it: the same code, another choice
            Press("Change");
            Press("Goes down half as fast");
            Press("Leave it as it is");
            Check("left as it is, nothing is different", S.Scripts.Contains(c) && c.On && Seen().Contains("Never goes down. "), Seen());
            c.Keys.Add(new Shortcut { Keys = Shortcut.Parse("F7"), Do = PCEngine.Press.Toggle });
            c.Keyed();
            Press("Change");
            Press("Goes down half as fast");
            Pic("make-change");
            Fits("choosing again");
            Press("Change it");
            await Until(() => S.Steering.Count == 1 && S.Scripts.Any(x => x.Name == "Health falls half as fast" && x.On), 5000);
            await Task.Delay(300);
            var c2 = S.Scripts.FirstOrDefault(x => x.Name == "Health falls half as fast");
            Check("the new choice took the old one's place", c2?.On == true && c2.Problem == null && !S.Scripts.Contains(c), c2?.Problem ?? Seen());
            Check("and its key", c2?.Keys.Count == 1 && c2.KeyText == "F7", c2?.KeyText);
            now = await Play("h10");
            Check("and works without watching again", Num(now[2]) == had - 7, now[2]);
            Press("Delete it");
            await Task.Delay(300);
            Check("deleted, it is gone", !S.Scripts.Contains(c2) && S.Steering.Count == 0);
            now = await Play("h5");
            Check("and the game is itself", Num(now[2]) == had - 12, now[2]);

            // without the code, and a number that rises
            Press("Start over");
            await Until(() => Can("Find it"), 3000);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            now = await Play("g37");
            Type("The number the game shows now", now[4]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Narrow down") || Can("Try it"), 15000);
            for (int i = 0; i < 6 && !Can("Try it"); i++)
            {
                now = await Play("g" + (5 + i));
                Type("The number the game shows after it changed", now[4]);
                Press("Narrow down");
                await Task.Delay(60);
                await Until(() => Can("Try it") || Can("Narrow down"), 15000);
            }
            await Choose(n => Num(n[4]));
            if (S.Kept.Count == 0)
            {
                Check("gold is found", false, Seen());
                return;
            }
            Press("Money");
            Press("Rises 5\u00D7 as fast");
            Press("Next");
            Press("Do without the code");
            await Until(() => S.Steering.Count == 1, 5000);
            await Task.Delay(200);
            had = Num((await Play("g0"))[4]);
            await Play("g10");
            await Task.Delay(300);
            now = await Play("g0");
            Check("gold rises five times as fast", Num(now[4]) == had + 50, $"{had} {now[4]}");
            Pic("make-5");
            Press("Make another");
            await Task.Delay(100);

            // a bar: only up and down
            foreach (var x in S.Scripts.ToList())
            {
                x.On = false;
                S.Scripts.Remove(x);
            }
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            await Play("n");
            Press("There is only a bar");
            w.UpdateLayout();
            Pic("make-bar");
            Press("Remember everything now");
            await Task.Delay(60);
            await Until(() => Can("It went down"), 20000);
            for (int i = 0; i < 14 && !Can("Try it"); i++)
            {
                bool same = i % 3 == 2, up = i % 3 == 1;
                await Play(same ? "h0" : up ? "h-4" : "h" + (7 + i));
                await Task.Delay(30);
                Press(same ? "It stayed the same" : up ? "It went up" : "It went down");
                await Task.Delay(60);
                await Until(() => Can("Try it") || Can("It went down"), 15000);
                if (i == 2)
                    Pic("make-bar2");
            }
            Check("a bar comes down to a few", Can("Try it"), Seen());
            await Choose(n => Num(n[2]));
            Check("and to the one", S.Kept.Count == 1 && S.Kept[0].Kind == Kind.Float, Seen());
            Press("Start over");

            // sixty copies that always change together: no number tells them apart, a change to half of them does
            await Until(() => Can("Find it") || Can("Remember everything now"), 3000);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            if (Can("I can see the number"))
                Press("I can see the number");
            now = await Play("m51739");
            Type("The number the game shows now", now[4]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Narrow down") || Can("Try it"), 15000);
            now = await Play("m411");
            Type("The number the game shows after it changed", now[4]);
            Press("Narrow down");
            await Task.Delay(60);
            await Until(() => Can("Narrow down"), 15000);
            Check("copies can be tested in halves", Can("Test half of them"), Seen());
            Pic("make-copies");
            var right = now[4];
            for (int i = 0; i < 6 && Can("Test half of them"); i++)
            {
                Press("Test half of them");
                await Task.Delay(500);
                if (i == 0)
                {
                    Pic("make-half");
                    Fits("testing half of them");
                }
                Press((await Play("m0"))[4] != right ? "Yes" : "No");
                await Task.Delay(60);
                Check("everything is put back", (await Play("m0"))[4] == right);
            }
            Check("sixty come down to a few", Can("Try it"), Seen());
            await Choose(n => Num(n[4]));
            Check("and the shown one is found", S.Kept.Count == 1 && S.Kept[0].At != 0 && S.Kept[0].Value == right, Seen());
            await Play("n");
            Press("Start over");

            // what the game shows is worked out from another number: the page finds that out and takes the real one
            await Until(() => Can("Find it"), 3000);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            now = await Play("w3127");
            Type("The number the game shows now", now[4]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Narrow down") || Can("Try it"), 15000);
            for (int i = 0; i < 4 && !Can("Try it"); i++)
            {
                now = await Play("w" + (13 + i * 8));
                Type("The number the game shows after it changed", now[4]);
                Press("Narrow down");
                await Task.Delay(60);
                await Until(() => Can("Try it") || Can("Narrow down"), 15000);
            }
            for (int i = 0; i < 6 && S.Kept.Count == 0 && Can("Try it"); i++)
            {
                Press("Try it");
                await Task.Delay(550);
                if (Can("Yes"))
                    Press((await Play("z"))[4] != now[4] ? "Yes" : "No");
                await Task.Delay(100);
            }
            Check("the shown one is chosen", S.Kept.Count == 1 && S.Kept[0].Kind == Kind.Int32, Seen());
            if (S.Kept.Count == 0)
                return;
            Press("Money");
            Press("Rises 5\u00D7 as fast");
            Press("Next");
            Press("Watch it change");
            await Task.Delay(300);
            await Play("w10");
            Check("a copy is noticed", await Until(() => Seen().Contains("only a copy"), 8000), Seen());
            Pic("make-copy");
            Fits("a copy is noticed");
            Check("the real one stands in for it", S.Kept.Count == 1 && S.Kept[0].Kind == Kind.Float && S.Kept[0].Name == "Money" && Seen().Contains("Rises 5"), string.Join(" ", S.Kept.Select(x => x.Name + " " + x.Kind)));
            await Task.Delay(300);
            await Play("w10");
            await Until(() => Can("Switch the cheat on"), 5000);
            Press("Switch the cheat on");
            await Until(() => S.Steering.Count == 1, 5000);
            await Task.Delay(300);
            had = Num((await Play("z"))[4]);
            now = await Play("w10");
            Check("what is shown rises five times as fast", Num(now[4]) == had + 50, $"{had} {now[4]}, {string.Join(" / ", S.Scripts.Select(x => $"{x.Text.Trim()} {x.On} {x.Problem}"))}, {string.Join(" ", S.Steering.Select(x => $"{x.Place} {x.At?.Seen} missed {x.Missed}"))}, {string.Join(" ", S.Kept.Select(x => $"{x.Name} {x.At:X} {x.Value}"))} {Seen()}");
            Press("Delete it");
            await Play("n");
            Press("Start over");

            // the shown number stands nowhere, because the game counts in thousandths: the page says so and leads on
            await Until(() => Can("Find it"), 3000);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            Type("The number the game shows now", "98765431.25");
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Look for it hidden"), 15000);
            Check("it is said that the number stands nowhere", Can("Look for it hidden") && Seen().Contains("98765431.25 stands nowhere"), Seen());
            Pic("make-nowhere");
            Fits("a number that is nowhere");
            Press("Type another number");
            await Until(() => Can("Find it"), 3000);
            now = await Play("u73519");
            Type("The number the game shows now", now[4]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Look for it hidden") || Can("Narrow down") || Can("Try it"), 15000);
            for (int i = 0; i < 9 && Can("Try it"); i++)
            {
                Press("Try it");
                await Task.Delay(550);
                Press("No");
                await Task.Delay(100);
            }
            Check("after some that were wrong too", Can("Look for it hidden"), Seen());
            Press("Look for it hidden");
            await Task.Delay(60);
            await Until(() => Can("Narrow down"), 20000);
            Pic("make-hidden");
            Fits("a hidden number");
            for (int i = 0; i < 5 && !Can("Try it"); i++)
            {
                now = await Play("u-" + (1100 + i * 733));
                Type("The number the game shows after it changed", now[4]);
                Press("Narrow down");
                await Task.Delay(60);
                await Until(() => Can("Try it") || Can("Narrow down"), 15000);
            }
            for (int i = 0; i < 6 && S.Kept.Count == 0 && Can("Try it"); i++)
            {
                Press("Try it");
                await Task.Delay(550);
                if (Can("Yes"))
                    Press((await Play("z"))[4] != now[4] ? "Yes" : "No");
                await Task.Delay(100);
            }
            Check("the hidden one is found", S.Kept.Count == 1 && S.Kept[0].Code is { Even: true, Key: 1000 }, $"{Seen()} {S.Kept.FirstOrDefault()?.Code}");
            if (S.Kept.Count == 0)
                return;
            Press("Ammo");
            Press("Goes down half as fast");
            Press("Next");
            Press("Watch it change");
            await Task.Delay(300);
            for (int i = 0; i < 40 && !Can("Switch the cheat on"); i++)
            {
                await Play("u-1");
                await Task.Delay(50);
            }
            Press("Switch the cheat on");
            await Until(() => S.Steering.Count == 1, 5000);
            await Task.Delay(300);
            had = Num((await Play("z"))[4]);
            now = await Play("u-100");
            Check("it goes down half as fast", Num(now[4]) == had - 50, $"{had} {now[4]}, {string.Join(" / ", S.Scripts.Select(x => $"{x.Text.Trim()} {x.On} {x.Problem}"))} {Seen()}");
            Press("Delete it");
            await Play("n");
            Press("Start over");

            // a number that moves by itself is typed while the game stands still
            await Until(() => Can("Find it"), 3000);
            now = await Play("n");
            Press("Hold the game still");
            await Task.Delay(100);
            Check("the game stands still", S.Frozen && Seen().Contains("stands still") && Can("Let the game go on"), Seen());
            Pic("make-still");
            Type("The number the game shows now", now[2]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => !S.Frozen && (Can("Narrow down") || Can("Try it")), 15000);
            Check("and goes on after the search", !S.Frozen, Seen());
            now = await Play("h9");
            Press("Hold the game still");
            Type("The number the game shows after it changed", now[2]);
            Press("Narrow down");
            await Task.Delay(60);
            await Until(() => !S.Frozen && (Can("Narrow down") || Can("Try it")), 15000);
            Check("narrowed while it stood still", S.Scanner.Count is > 0 and < 100 && !S.Frozen, S.Scanner.Count + "");
            Press("Start over");

            // the game is let go in the middle of a test
            await Until(() => Can("Find it"), 3000);
            foreach (var x in S.Kept.ToList())
                S.Drop(x);
            now = await Play("m41739");
            Type("The number the game shows now", now[4]);
            Press("Find it");
            await Task.Delay(60);
            await Until(() => Can("Narrow down"), 15000);
            now = await Play("m411");
            Type("The number the game shows after it changed", now[4]);
            Press("Narrow down");
            await Task.Delay(60);
            await Until(() => Can("Test half of them"), 15000);
            right = now[4];
            for (int i = 0; i < 6 && Can("Test half of them"); i++)
            {
                Press("Test half of them");
                await Task.Delay(500);
                if ((await Play("m0"))[4] != right)
                    break;
                Press("No");
                await Task.Delay(60);
            }
            var tried = (await Play("m0"))[4];
            S.Close();
            Check("letting go of the game puts a tried number back", tried != right && (await Play("m0"))[4] == right, $"{right}, tried {tried}, then {(await Play("m0"))[4]}");
        }
    }
}
