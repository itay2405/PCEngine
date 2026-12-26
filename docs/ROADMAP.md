# Roadmap and to-do list

The shared list. Take something from it, say so in an [issue](https://github.com/itay2405/PCEngine/issues), and tick it off in the pull request that finishes it. The numbers stay the same, so issues and branches can name them (`T-04`).

Size: **S** an evening, **M** some days, **L** weeks. ⭐ is a good place to start.

## Next: the way from a number to a cheat, in every engine

| | Task | Size | Where |
|---|---|:-:|---|
| T-01 | Try *Make a cheat* in more real games, and fix what stops a newcomer: Unreal 5, Godot, plain C++ | M | `MakePage.cs`, `Owners.cs` |

## A course: from zero to hero

About 40 short lessons, each checked by PCEngine while you play. Today there are 15 missions, all in the practice game. That game stays small: it is for the first steps. Everything after them is taught in real games that are free and best open source. PCEngine links to their own pages and never ships their files.

| | Task | Size | Where |
|---|---|:-:|---|
| T-10 | Lessons can belong to a game: a chapter says which game it needs, where to get it, and reads the right answers from it | M | `LearnPage.xaml.cs` |
| T-11 | The chapter in AssaultCube (C++, offline bots): values, pointers, code, only you, seeing through walls, an aim helper against bots | L | `LearnPage.xaml.cs` |
| T-13 | Chapters in a Unity and a Godot game | M each | |
| T-14 | The last chapter: any game you have, with checks that know nothing about it | M | |
| T-15 | Marks over the game for things in the world, in any game whose camera is found: names and boxes through walls | M | `Cameras.cs` |
| T-12 | ⭐ Play the missions there are and write down every sentence that wasn't clear | S | |

## The window

| | Task | Size | Where |
|---|---|:-:|---|
| T-20 | ⭐ Look at every panel in every theme as a newcomer: small icons, hidden buttons, unclear words | M | `src/Ui`, `src/Work` |
| T-24 | More comfort: ideas are welcome as issues | | |

## Code and engines

| | Task | Size | Where |
|---|---|:-:|---|
| T-30 | Pseudocode: merge nested conditions, better `goto`s, the sign of `strcmp` | M | `Shape.cs`, `Tidy.cs`, `Loops.cs` |
| T-31 | More engines: GameMaker, Source, FromSoftware's tables | L each | `src/Engines` |
| T-32 | RE Engine: call functions | M | `Re.cs` |
| T-33 | JavaScript: more than the main frame | M | `JsView.cs` |
| T-34 | Compiled Lua scripts as text | L | `LuaSource.cs` |
| T-35 | Make a trainer of its own from a game's cheats, as one file | L | new |

## Working together

| | Task | Size | Where |
|---|---|:-:|---|
| T-40 | Tests for Unity, Godot, Lua and JavaScript that anyone can run: scripts that fetch the free runtimes | M | `tools`, `practice` |
| T-41 | The long expressions that are left: split them where you work anyway, not everywhere at once | | |
| T-43 | The tests `asm`, `analysis` and `file` pass on Windows 11 with Visual Studio 17.10, but not on GitHub's Windows Server 2022: a few instructions, switches and library functions are read wrongly there. The output is kept with every automatic test | M | `Assembler.cs`, `Analysis.cs`, `Library.cs` |
| T-42 | ⭐ Known games: write down what you find | S each | `src/Library/known.txt`, [how](known-games.md) |

## Known limits

- **Unreal:** functions written in C++ are found by name, but shown as machine code or pseudocode.
- **.NET:** the runtime moves objects, so a value is found again after a restart only through a static field. Games packed as one file can be read, but their functions can't be called.
- **RE Engine:** functions can't be called.
- **Other C++ games:** fields have no names. *Cheats* lists guesses from behaviour.
- **Lua:** LuaJIT built into an exe without names can be read, but no code runs in it. Scripts shipped compiled have no text.
- **JavaScript:** only the main frame.
- **`steer`:** instructions that write several numbers at once on the stack, or through `fs` and `gs`, are refused; then the number is held instead. If a game decides about death from a copy made earlier, holding health doesn't help.
- **`view()`** gives up in Unity games that set the view themselves in every frame.
- **Unity runtimes** behave the same in 17 installed games that were checked, but only seven of those games were played through with cheats on and off.
- Entries in `known.txt` that say so were taken from tested trainers and not tried in PCEngine itself.

## Done

What each version brought is in the [changes](../CHANGELOG.md).
