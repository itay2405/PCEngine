<p align="center"><img src="assets/icon-256.png" width="96" alt=""></p>
<h1 align="center">PCEngine</h1>
<p align="center"><b>A memory laboratory for games.</b><br>Find values, see the objects around them, read and change the code behind them, and learn how games work along the way.</p>

<p align="center"><img src="docs/dissect.png" width="900" alt="PCEngine: functions, code, pseudocode, references and the player object side by side"></p>

> **For single-player games, games meant for this, and your own software.** Online games and anti-cheats can ban you for using a tool like this. PCEngine warns you. It doesn't stop you, and it doesn't hide.

## Get it

Download **PCEngine.exe** from [Releases](../../releases/latest) and run it. It asks whether you want a desktop shortcut and installs for your user only, without admin rights. To remove it, use Windows' *Installed apps*. Windows may warn that the file is unrecognised, since it isn't code-signed: choose *More info → Run anyway*. Needs 64-bit Windows 10 or 11; opens 32-bit and 64-bit games.

## Cheats in one click

PCEngine reads the names a game's makers gave their classes, fields and functions, and turns them into a list of ready cheats: health stays full, hits do nothing to you, one hit is enough, five times the coins, nothing costs anything. Flip a switch, give it a key, or open the line of Lua behind it and change it:

    damage("LCharacter.ReceiveDamage", 0, 3)      -- none for you, three times for everyone else
    hold("PlayerStatsManager", "Health", "HealthMax")
    gain("Player", "Gold", 5)

Stats kept in lists and dictionaries are reached by name as well: `times("PlayerStats", "stats[MaxHealth]", 2)`. Some cheats act once (`act("Player.AddGold", 1000)`).

Games written in C++ keep no names of their numbers. There PCEngine looks at what the numbers do: one that never passes the one beside it, in every living character, is likely health or stamina, and a fixed place in the game's file tells which character is you. These are guesses, best first, and each says so. Any other value is found by searching, and the same cheats are made of it. Everything goes back when you switch it off, close PCEngine, or even if it crashed: the next start repairs the game.

## What's inside

- **Engines by name.** Unity (IL2CPP and Mono), Unreal, Godot, .NET, RE Engine, Lua, JavaScript (Electron, NW.js) and C++ class names: classes, living objects, fields, and functions you can call.
- **Search** for values, changes, ranges, groups and text, with starts for health, positions, timers and bars. Pointer paths survive a restart, names and values are found again after a game update.
- **Code.** Graph and list views, pseudocode with named arguments (`VirtualAlloc(0, size, MEM_COMMIT, PAGE_READWRITE)`), references both ways, a call graph and the shortest way of calls between two functions, imports, strings, signatures, an assembler, and Cheat Engine scripts and tables.
- **Only the game's code.** Functions of Microsoft's compiler are recognised, named and dimmed, so `strstr` and `malloc` don't look like something the game wrote. Names from a `.pdb` next to the program are used too.
- **Search the code** by how a line reads (`movss *; addss *, [*+0x54]`), by a number in it, or by bytes.
- **Files.** Open an exe or dll without running it, change it, and save the changed copy under another name.
- **Debugger.** Breakpoints with conditions and logging, stepping, registers, stack, trace. Pause the game, slow it down, or run one frame.
- **For games.** What ran (find code by what happens on screen), camera finder, timeline of values, and a live map of the memory.
- **Your desk.** Every panel docks, splits, floats and follows one shared cursor. Layouts, a command palette, every key can be changed, 11 themes, your own colours and fonts.
- **Learn.** Short missions in a small practice game, and explanations where you work.
- **For AIs.** PCEngine is an MCP server, so Claude, Codex and others can use it directly: [docs/AI.md](docs/AI.md).

<p align="center"><img src="docs/cheats.png" width="900" alt="PCEngine: ready cheats beside the code and classes they come from"></p>

It updates itself from this page's releases, and only with a file whose SHA-256 matches. Nothing else is sent anywhere.

## Build

Needs the .NET 8 SDK and Visual Studio's C++ tools (for the practice game).

    practice\build.cmd
    bash tools/build.sh
    dotnet build src -c Release -o build/dev
    build\dev\PCEngine.exe --selftest              every part, against known answers
    build\dev\PCEngine.exe --shots DIR             walks through the app off screen and saves pictures

`labs/AssaultCube` is a set of cheats for the open-source shooter AssaultCube 1.3, each with how it works and how to find it yourself. It works in bot matches only and stops when another person is in the match.

## Thanks

Studied, not copied: Cheat Engine, IDA, x64dbg, Cutter, PINCE, ReClass.NET. Built with [Iced](https://github.com/icedland/iced), [AvalonDock](https://github.com/Dirkster99/AvalonDock), [AvalonEdit](https://github.com/icsharpcode/AvalonEdit), [MoonSharp](https://github.com/moonsharp-devs/moonsharp), [ClrMD](https://github.com/microsoft/clrmd) and the font [Inter](https://rsms.me/inter): [their licences](THIRD-PARTY-NOTICES.txt).

PCEngine is not affiliated with any game, store or engine. [MIT licence](LICENSE).
