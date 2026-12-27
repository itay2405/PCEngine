# Roadmap and to-do list

The shared list. Take something from it, say so in an [issue](https://github.com/itay2405/PCEngine/issues), and tick it off in the pull request that finishes it. The numbers stay the same, so issues and branches can name them (`T-04`).

Size: **S** an evening, **M** some days, **L** weeks. ⭐ is a good place to start.

## Milestones

What it is all for: [the vision](VISION.md). Why these, and in this order: [where PCEngine stands](ASSESSMENT.md). A milestone is done when every line under *Done when* was seen, not when the code is written.

### M1: Proof

*A cheat says whether it works.* Needs nothing before it.

| | Task | Size | Where |
|---|---|:-:|---|
| T-50 | ✅ *Check it*: watch what a cheat touches, switch it on, compare, switch it off, compare again. One of four answers: works, runs but changed nothing yet, never ran, didn't go back | M | new, `Cheats.cs`, `CheatsPanel.cs` |
| T-51 | ✅ The same for AIs: `cheats do=prove`, for one or for all | S | `AiTools.cs` |
| T-52 | ✅ A script anyone can run on a game they have: starts it without window or sound, copies its saves, proves its cheats, puts everything back, and writes the line for the table | M | `tools`, `matrix.txt` |
| T-01 | Try *Make a cheat* in more real games, and fix what stops a newcomer: Godot, .NET, plain C++ | M | `MakePage.cs`, `Owners.cs` |

**Done when** the check gives the right answer for cheats that work, that do nothing and that don't go back, in the practice programs of C++, Unity, Unreal, Godot and Lua · at least 20 of PMod's games are proven live (15 today, 7 of them with effects seen) · no game crashed in those runs.

### M2: From a wish to a cheat, and an interface AIs can rely on

Needs M1: without proof, "it works" would be a guess.

| | Task | Size | Where |
|---|---|:-:|---|
| T-53 | *I want…*: endless health, ammunition, money, one-hit kills, speed, in words. Candidates with reasons, tried in order, the proven one kept. When names don't help it goes on with the search, step by step | L | new, `MakePage.cs` |
| T-54 | `goal`: the same for AIs, in one call, with evidence and what it is still unsure of | M | `AiTools.cs` |
| T-55 | Structured results beside the text, and kinds of errors (`not-attached`, `game-closed`, `not-found`, `ambiguous`, `refused`, `needs-consent`) | M | `AiLink.cs`, `AiTools.cs` |
| T-56 | Progress of long work, and stopping it; `ping` answers while something runs | M | `AiLink.cs` |
| T-57 | Points to go back to: name one, do ten things, take all of them back | M | `Journal.cs` |
| T-58 | *Only while alone*: a cheat that switches itself off when somebody else is in the game | M | `Cheats.cs` |

**Done when** "endless health" ends in a proven cheat, without another word, in at least 6 of 8 games it wasn't written for, in under a minute each · every tool's result can be read without taking a sentence apart · stopping a search answers within a second.

### M3: A memory for each game

| | Task | Size | Where |
|---|---|:-:|---|
| T-60 | What is known about a game in one place: engine, version, where you are, names, cheats and their proof, what failed. Each fact says where it comes from: seen, proven, given by the user, guessed, outdated | L | new, `Lore.cs`, `Versions.cs` |
| T-61 | Shown when you attach: a page for people, a short answer for AIs | M | |
| T-62 | As a file to share, and read back; `known.txt` moves into it | M | `Lore.cs` |
| T-42 | ⭐ Known games: write down what you find | S each | `src/Library/known.txt`, [how](known-games.md) |

**Done when** a game closed yesterday and updated today shows which facts still hold, by itself · a file made on one computer gives the same cheats on another.

### M4: The course

The plan is in [COURSE.md](COURSE.md). 65 lessons exist, the plan has 106 topics. It has to be good enough to be sold: [the bar](COURSE.md#the-bar) says what a finished lesson needs.

| | Task | Size | Where |
|---|---|:-:|---|
| T-16 | ✅ The page: parts and order, what a lesson needs, hints in three steps, questions, search, notes, skip | M | `LearnPage.xaml.cs` |
| T-17 | ✅ Parts 1 and 2 complete | M | |
| T-13 | ✅ Part 3: Unity, Unreal, Godot, .NET, Lua and JavaScript, in real games | L | `Tests.Names.cs` |
| T-18 | ✅ Parts 4 and 5: reading and changing code | L | |
| T-15 | Marks over the game for things in the world, in any game whose camera is found: names and boxes, also behind walls | M | `Cameras.cs` |
| T-11 | Part 6 with AssaultCube: marks, an aim helper against bots, an own trainer | L | `Arena.cs` |
| T-63 | The guard: a small anti-cheat of our own inside the practice game, in layers that can be switched on one by one: doubled numbers, checksums over its code, debugger flags, time, foreign files. With its source as a lesson | M | `practice`, new |
| T-64 | ✅ Pictures that move: bytes, a chain of pointers, the stack, a list that grows, the camera. Drawn by the program, in every theme | M | new, `LearnPage.xaml.cs` |
| T-65 | Part 7: taking a program apart | L | |
| T-66 | Part 8: cheats that last, scripts, the way to PMod | M | |
| T-67 | Part 9: writing your own tools, with a finished project for each lesson that builds | L | `labs` |
| T-68 | Part 10: the guard's lessons (needs T-63) | M | |
| T-69 | ⭐ Parts 11 and 12: one lesson each, they don't depend on each other | S each | |
| T-12 | ⭐ Play the missions there are and write down every sentence that wasn't clear | S | |

**Done when** every lesson has a goal, hints, an explanation and a question, and its check has a test · one person who never did this finishes part 1 without help.

### M5: Every kind of game

| | Task | Size | Where |
|---|---|:-:|---|
| T-32 | RE Engine: call functions | M | `Re.cs` |
| T-31 | More engines: GameMaker, Source, FromSoftware's tables, Flash | L each | `src/Engines` |
| T-59 | Give me this thing: items, buffs and cards by name, in every engine that has names | L | `Deeds.cs` |
| T-33 | JavaScript: more than the main frame | M | `JsView.cs` |
| T-34 | Compiled Lua scripts as text | L | `LuaSource.cs` |
| T-35 | Make a trainer of its own from a game's cheats, as one file | L | new |
| T-30 | Pseudocode: merge nested conditions, better `goto`s, the sign of `strcmp` | M | `Shape.cs`, `Tidy.cs`, `Loops.cs` |

**Done when** each engine in [the table](ASSESSMENT.md#d-engines) was tried in a real game, or says that it wasn't.

## The window

| | Task | Size | Where |
|---|---|:-:|---|
| T-20 | ⭐ Look at every panel in every theme as a newcomer: small icons, hidden buttons, unclear words | M | `src/Ui`, `src/Work` |
| T-24 | More comfort: ideas are welcome as issues | | |

## Working together

| | Task | Size | Where |
|---|---|:-:|---|
| T-40 | Tests for Unity, Godot, Lua and JavaScript that anyone can run: scripts that fetch the free runtimes | M | `tools`, `practice` |
| T-44 | Places that swallow an exception without a word (110): say in the log what wasn't expected | M | everywhere |
| T-45 | ⭐ A test that fails when `src/Core` or `src/Engines` names the window or the session | S | `SelfTest.cs` |
| T-41 | The long expressions that are left: split them where you work anyway, not everywhere at once | | |
| T-43 | The tests `asm`, `analysis` and `file` pass on Windows 11 with Visual Studio 17.10, but not on GitHub's Windows Server 2022: a few instructions, switches and library functions are read wrongly there. The output is kept with every automatic test | M | `Assembler.cs`, `Analysis.cs`, `Library.cs` |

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
