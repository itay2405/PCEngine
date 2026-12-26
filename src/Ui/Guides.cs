using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace PCEngine
{
    /// <summary>What people want in a game of their own, and the shortest way there. The steps fit the engine of the open game; [words|panel:what to look for] opens the panel, ready to go on.</summary>
    static class Guides
    {
        public sealed record Guide(string Ask, string Also, Func<Session, string[]> Steps);
        static bool Named(Session s) => s.Shapes?.Engine is { } e && e is not CppView; static bool Bodies(Session s) => s.Shapes?.Engine is UnityView or UnrealView; static bool Unreal(Session s) => s.Shapes?.Engine is UnrealView; static bool Cpp(Session s) => s.Shapes?.Engine is CppView;
        public static readonly Guide[] All =
        {
            new("Keep health, ammo or money from running out", "infinite god mode cheat lock freeze never lose", s => Named(s)
                ? new[] { "Open [Cheats|cheats:health] and type what you want: health, ammo, gold.", "Switch one on and try it in the game. If nothing happens, its \u201Cway 1 of 3\u201D tries another place for the same thing.", "Not in the list? [Make a cheat|make] makes one from any number you see: type it, let it change, and say what should happen." }
                : new[] { "Open [Make a cheat|make] and type the number the game shows. Change it in the game and type the new one, until it is found.", "Choose what should happen to it: never go down, never change, rise five times as fast.", "Press *Watch it change* and let it change once in the game. Then switch your cheat on." }),
            new("Find something that is only a bar, or not shown at all", "unknown value stamina stealth progress", s => new[] { "In [Make a cheat|make], choose *There is only a bar* and let PCEngine remember everything.", "Lose a little in the game and press *It went down*. Gain some, then *It went up*. While nothing happens, *It stayed the same*.", "When a few are left, *Try it* changes one of them a little, and you look at the bar. [Search|search:A bar without a number] can do the same with more choices." }),
            new("Find a number when my search finds nothing", "not found hidden scrambled encrypted obscured", s => new[] { "The game may round what it shows. Search with *Is between*, one below and one above.", "It may store it scrambled, which many games do with money. [Search for a hidden number|search:A number the game hides].", Named(s) ? "Or go by name: [Classes|classes] finds fields and functions the makers called gold or coins." : "It may work it out anew each time, from several others. Then find one of those, such as the base damage, instead." }),
            new("Stop a value from jumping back", "resets reverts overwritten changes back", s => new[] { "You have a copy that the game only draws, or one it works out anew. Keep it, then right-click it and choose *What writes this?*", "Go to the line that appears. [Pseudocode|pseudo] shows where the number comes from: that is the real place.", "In an online game the server may own the number. Then nothing on your side changes it." }),
            new("Find it again after a restart", "pointer path lost gone address moved", s => Named(s)
                ? new[] { "What you keep from [Classes|classes] or by a field's name is looked up by name each time. So are the lines in [Cheats|cheats].", "For any other value, right-click it in [Values|values] and choose *Find pointer paths*.", "Use the first path, restart the game, and choose *Keep the ones that still work*." }
                : new[] { "Right-click the kept value in [Values|values] and choose *Find pointer paths*.", "Use the first path. It leads from a fixed place in the game's file to the value.", "Restart the game, and in [Pointer paths|paths] choose *Keep the ones that still work*." }),
            new("Change what the game's own scripts do", "quest story rule event script lua gdscript javascript osiris redscript goal mod craft shop price skip line", s => s.Speaker is OsirisView
                ? new[] { "Pick a goal, a database or a function in [Classes|classes]. [Source|source] shows every rule that has to do with it.", "Ctrl+click a name to follow it, or search every rule at once with the box at the top.", "Change a number, a text or a comparison, or write // in front of an action, and press *Apply*. *Put back* returns to the game's own version.", "Single lines go into the [Console|console]. This one lists the players: DB_Players(_)" }
                : s.Speaker is RedView ? new[] { "Search every script with the box in [Source|source]: a word from the game, like CraftItem or Price, leads to the functions that use it.", "Write // in front of a line to skip it, or change a number, a text or a comparison. *Apply* and try it in the game. *Put back* returns to the game's own version.", "It works? *Make a cheat of it* turns your change into a line in [Cheats|cheats], such as skip(\"CraftingSystem.CraftItem\", \"RemoveItem\").", "Try single lines in the [Console|console]: you.GetWorldPosition(), or any function by its class. There, it stands for the object open in [Object|inspect]." }
                : s.Speaker != null ? new[] { "Pick a class or a script in [Classes|classes]. [Source|source] shows how it is written.", "Change a function and press *Apply*: the game runs yours from then on. *Put back* returns to its own version.", "It works? *Make a cheat of it* turns your change into a line in [Cheats|cheats]. In [Classes|classes], right-click a function to make it always answer the same.", "Try single lines in the [Console|console]. There, it stands for the object open in [Object|inspect]." }
                : new[] { "This game doesn't carry its scripts as text, so its rules are in its code.", "Look for a function by name in [Functions|functions], or play and let [What ran|hunt] find it.", "Read it in [Pseudocode|pseudo], then turn off or change the line that decides." }),
            new("Make a cheat work for me, not for my enemies", "everyone enemies one hit kill damage only player", s => s.Shapes?.Engine is OsirisView
                ? new[] { "The story knows who is who, so a line in [Cheats|cheats] says who it is for: you, party, friends or enemies.", "Press that word beside a cheat to change it.", "A line of your own can take any function of the game: act(\"Osi.ApplyDamage\", \"enemies\", 50, \"Fire\", \"you\"). Every name is in [Classes|classes:Osi]." }
                : s.Shapes?.Engine is RedView
                ? new[] { "Most lines in [Cheats|cheats] say \"you\" and act on nobody else. Those that end in \"weapon\" change the one you hold.", "A line of your own can take any function of the game for you: act(\"TransactionSystem.GiveItemByTDBID\", \"you\", \"Items.money\", 1000).", "To see how the game tells people apart, open one in [Object|inspect] and press *Compare* with another beside it." }
                : Unreal(s) || Cpp(s)
                ? new[] { "You and your enemies often run the same code, so turning damage off protects everyone.", "[Make a cheat|make] asks what should happen to you and to everyone else apart. [Cheats|cheats:enemies] has lines with two numbers too.", "To see how the game tells you apart, open your player in [Object|inspect] and press *Compare* with an enemy beside it." }
                : new[] { "You and your enemies often run the same code, so turning damage off protects everyone.", "[Make a cheat|make] tells you apart by your own number: its second step asks what should happen to everyone else.", "Or pick a cheat whose class is only yours: PlayerHealth rather than Health. The class stands under each cheat's name.", "Else open your player in [Object|inspect], press *Compare* with an enemy beside it, and look for a field that only differs between you and them." }),
            new("Find the code behind something I do", "function what runs action jump shoot button event", s => new[] { "Open [What ran|hunt] and press *Start*.", "Play a little without doing it, then press *It didn't*.", "Do it once, then press *It happened*. Go on until only a few functions are left, and open them one by one." }),
            new("Fly, go back to a place, or see more", "noclip teleport position fov zoom hud camera walls", s => s.Shapes?.Engine is OsirisView
                ? new[] { "[Cheats|cheats:remember] keeps the place where your character stands and takes you back there.", "Right-click one and choose *Give it a key*, so it works while you play.", "Flying isn't possible here: the story decides where people are, not how they move." }
                : s.Shapes?.Engine is RedView
                ? new[] { "[Cheats for moving|cheats:movement] has flying through walls, remembering where you stand and going back there.", "Right-click one and choose *Give it a key*, so it works while you play.", "While you fly: W A S D where you look, Space up, C down, Shift faster. Land where you can stand." }
                : Bodies(s)
                ? new[] { "[Cheats for moving|cheats:movement] has flying through walls, remembering where you stand and a wider view. They ask the engine which body is yours.", "Right-click one and choose *Give it a key*, so it works while you play.", "While you fly: W A S D where you look, Space up, C down, Shift faster. Land where you can stand." }
                : new[] { "[Search for your height|search:Position or height]: climb, *Went up*. Step down, *Went down*.", "Where you stand is three numbers side by side. Keep the first one and name it Position.", "[Cheats|cheats:Position] then remembers a place and takes you back there. For the view, use [Camera|camera]." }),
            new("Slow the game down, stop it, or run one frame", "speed pause freeze time slow motion speedhack", s => new[] { "Next to the layouts at the top: pause, one frame, and 1\u00D7 for the speed.", "Their keys work while the game is in front. [Change them in Settings|settings:Keys].", "Paused, everything can still be read and changed." }),
            new("Understand what a function does", "read code assembly decompile reverse engineer", s => new[] { "Point at it in [Code|code]. Space changes between the list and the graph.", "[Pseudocode|pseudo] says the same the way a programmer would write it.", "Press X to see who uses it and N to name it. Each name makes the next function easier to read." }),
            new("Repair my cheat after an update", "patch version broken offsets signature changed", s => new[] { Named(s) ? "Cheats go by name, so most go on working. If one doesn't, look for its class or field in [Classes|classes]: it may have a new name." : "Changes to code are found again by their pattern, values by their path. What can't be found says so and changes nothing.", "[Compare versions|compare] sets the new file beside the copy PCEngine kept of the old one.", "Look at the functions that changed: new numbers and moved fields are written beside each." }),
            new("Use my cheat elsewhere, or give it to someone", "share export pmod cheat engine table trainer", s => new[] { "In [Values|values], *Copy the list as* makes a Cheat Engine table, or C# for a PMod trainer.", "A cheat is one line of Lua. Right-click it in [Cheats|cheats] and choose *Copy the line*.", "Several lines together make a script of your own, with keys: [Scripts|script].", "*Submit to PMod* in the same menu, or under Tools, offers it to everyone who uses PMod. Your browser opens with everything filled in, and nothing is sent until you press Create there." }),
        };

        /// <summary>A step as text, with the words that lead somewhere as links.</summary>
        public static TextBlock Text(string step, Action<string> go, double size = 12)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = size };
            int at = 0;
            void Plain(string x)
            {
                var parts = x.Split('`');
                bool bold = false; // a star inside code is a star
                for (int i = 0; i < parts.Length; i++)
                {
                    bool code = i % 2 == 1;
                    var words = code ? new[] { parts[i] } : parts[i].Split('*');
                    for (int k = 0; k < words.Length; k++)
                    {
                        if (k > 0)
                            bold = !bold;
                        var r = new Run(words[k]) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
                        if (code)
                            r.FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("MonoFont");
                        t.Inlines.Add(r);
                    }
                }
            } /* *what stands on a button or in a menu*, `what is code` */
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(step, @"\[([^|\]]+)\|([^\]]+)\]"))
            {
                Plain(step[at..m.Index]);
                at = m.Index + m.Length;
                var to = m.Groups[2].Value;
                t.Inlines.Add(Link(m.Groups[1].Value, () => go(to)));
            }
            Plain(step[at..]);
            return t;
        }
        public static Hyperlink Link(string text, Action go)
        {
            var l = new Hyperlink(new Run(text)) { TextDecorations = null, Cursor = Cursors.Hand };
            l.SetResourceReference(TextElement.ForegroundProperty, "AccentText");
            AutomationProperties.SetName(l, text);
            void Under(bool on) => l.TextDecorations = on ? TextDecorations.Underline : null;
            l.MouseEnter += (s, e) => Under(true);
            l.MouseLeave += (s, e) => Under(l.IsKeyboardFocused);
            l.GotKeyboardFocus += (s, e) => Under(true);
            l.LostKeyboardFocus += (s, e) => Under(false);
            l.Click += (s, e) => go();
            return l;
        }
        /// <summary>For places where people get stuck: leads to the guide with these words.</summary>
        public static Hyperlink Way(string text, string ask) => Link(text, () => { var g = All.First(x => x.Ask.StartsWith(ask)); MainWindow.Now.Open("learn"); MainWindow.Now.Panel<LearnPage>("learn").Ask(g); });
        public static IEnumerable<string> Links(string step) => Regex.Matches(step, @"\[[^|\]]+\|([^\]]+)\]").Select(m => m.Groups[1].Value);
    }
}
