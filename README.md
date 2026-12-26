<p align="center"><img src="assets/icon-256.png" width="112" alt=""></p>
<h1 align="center">PCEngine</h1>
<p align="center"><b>A memory laboratory for games.</b><br>Find any number, see the object around it, read and change the code behind it, and turn it into a cheat.<br>Learn how games work along the way.</p>

<p align="center">
<a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/itay2405/PCEngine?style=for-the-badge&color=b3173d&label=download" alt="Download"></a>
<img src="https://img.shields.io/badge/Windows-10%20%7C%2011-2d2327?style=for-the-badge" alt="Windows 10 and 11">
<img src="https://img.shields.io/badge/games-32%20%26%2064%20bit-2d2327?style=for-the-badge" alt="32 and 64 bit games">
<a href="docs/AI.md"><img src="https://img.shields.io/badge/MCP-ready%20for%20AIs-2d2327?style=for-the-badge" alt="MCP server"></a>
<a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-2d2327?style=for-the-badge" alt="MIT licence"></a>
</p>

<p align="center">
<a href="#get-it">Get it</a> · <a href="#your-first-cheat">Your first cheat</a> · <a href="#what-it-can-do">What it can do</a> · <a href="#why-another-tool">Why another tool</a> · <a href="#how-it-works">How it works</a> · <a href="#join-in">Join in</a>
</p>

<p align="center"><img src="docs/make.png" width="900" alt="Make a cheat: find the number, say what should happen to it, let it change once"></p>

> [!WARNING]
> **For single-player games, games meant for this, and your own software.** Online games and anti-cheats can ban you for using a tool like this. PCEngine warns you. It doesn't stop you, and it doesn't hide from anti-cheats.

## Get it

1. Download **PCEngine.exe** from [Releases](../../releases/latest) and run it.
2. It asks whether you want a desktop shortcut and installs for your user only, without admin rights.
3. Windows may say the file is unrecognised, because it isn't code-signed: *More info → Run anyway*.

It needs 64-bit Windows 10 or 11 and opens 32-bit and 64-bit games. To remove it, use Windows' *Installed apps*. It updates itself from this page's releases, and only with a file whose SHA-256 matches. Nothing else is sent anywhere.

## Your first cheat

**Make a cheat** works in any game, also one PCEngine has never seen, and needs no knowledge of memory.

| | You | PCEngine |
|---|---|---|
| **1. Find it** | Type the number the game shows. Let it change, type the new one. | Keeps the places that fit. Puts yours first when the game's names say whose they are. |
| **2. Say what should happen** | *Never goes down*, *half as fast*, *rises five times as fast*, or numbers of your own. Enemies can lose ten times as much. | Knows which changes are yours and which are theirs. |
| **3. Let it change once** | Take a hit, spend a coin. | Catches the code that changes the number and decides there, before the game sees the result. |

You get a switch, a key and a count of what it did. It also says whether the cheat will still work after a restart.

**When the number can't be found the simple way:**

- **Only a bar, no number?** Say whether it went up or down.
- **It stands nowhere?** The page says so and looks for it *hidden*: scrambled, or counted in thousandths.
- **It moves by itself?** Hold the game still while you type.
- **Sixty copies of it?** Test them in halves.
- **Nothing to begin with?** Press *Open the practice game* and learn in a small game that comes along. The course under *Learn* begins there, from your first number to your own code: [what it teaches](docs/COURSE.md).

## What it can do

<p align="center"><img src="docs/dissect.png" width="900" alt="Functions, code as a graph, pseudocode, references and the player object side by side"></p>

<details open>
<summary><b>Games by name</b></summary>

PCEngine reads the names a game's makers gave their classes, fields and functions. You see `Player.Health`, not `1F0A3C58`.

| Engine | Classes and objects | Call functions | Read the scripts | Change them while running |
|---|:-:|:-:|:-:|:-:|
| Unity (IL2CPP, Mono) | ✅ | ✅ | | code |
| Unreal 4 and 5 | ✅ | ✅ | Blueprints | ✅ |
| Godot 3 and 4 | ✅ | ✅ | GDScript | ✅ |
| .NET Framework, .NET 5+ | ✅ | ✅ | | code |
| RE Engine | ✅ | | | code |
| REDengine 4 (Cyberpunk 2077) | ✅ | ✅ | REDscript | ✅ |
| Larian (Baldur's Gate 3, Divinity) | ✅ | ✅ | the whole story | ✅ |
| Lua 5.1 to 5.5, LuaJIT | ✅ | ✅ | ✅ | ✅ |
| JavaScript (Electron, NW.js) | ✅ | ✅ | ✅ | ✅ |
| Other C++ games | class names, guessed fields | | | code |

What reads and works in each engine, and where it stops, is in the [roadmap](docs/ROADMAP.md#known-limits).
</details>

<details>
<summary><b>Ready cheats</b></summary>

From those names comes a list of ready cheats: health stays full, one hit is enough, five times the coins. Each is one line of Lua you can open and change:

```lua
damage("LCharacter.ReceiveDamage", 0, 3)      -- none for you, three times for everyone else
hold("PlayerStatsManager", "Health", "HealthMax")
gain("Player", "Gold", 5)
times("PlayerStats", "stats[MaxHealth]", 2)   -- stats kept in lists go by name too
fly(12)                                       -- through walls, in Unity, Unreal and Cyberpunk 2077
```

It is a list of guesses, best first. Some won't do what their name says: names lie. All words are in [docs/AI.md](docs/AI.md#cheats). Some games are [known by heart](docs/known-games.md), and you can write down what you found out about others.

<p align="center"><img src="docs/cheats.png" width="900" alt="Ready cheats beside the code and classes they come from"></p>
</details>

<details>
<summary><b>Search</b></summary>

Values, changes, ranges, groups, text, bytes, scrambled numbers. Starts for health, positions, timers and bars. Pointer paths, and ways by the game's own names, lead back to a value after a restart. Names and values are found again after a game update.
</details>

<details>
<summary><b>Code</b></summary>

- Graph and list, pseudocode with named arguments, references both ways, call graph, the shortest way between two functions, imports, strings, signatures, an assembler.
- Functions of Microsoft's compiler are recognised and dimmed, so only the game's own code stands out.
- Search the code by how a line reads (`movss *; addss *, [*+0x54]`), by a number in it, or by bytes.
- Many games keep `0x6ABB8D5EDE1364EA` instead of `"Climb_Vault"`. PCEngine finds out how the game makes such numbers and shows the names.
- **What did the update change?** Compare two versions of a game: changed functions are shown with how (`2.25 → 1.5`).
- Open an exe or dll without running it, change it, save the changed copy.
</details>

<details>
<summary><b>Debugger and tools for games</b></summary>

Breakpoints with conditions and logging, stepping, registers, stack, trace. Pause the game, slow it down, run one frame. *What ran* finds code by what happens on screen. Camera finder, a timeline of values, a live map of the memory.
</details>

<details>
<summary><b>Your desk</b></summary>

Every panel docks, splits, floats and follows one shared cursor. Layouts, a command palette, every key can be changed, 11 themes, your own colours and fonts. Lua scripts, Cheat Engine tables and scripts.
</details>

<details>
<summary><b>For AIs</b></summary>

PCEngine is an MCP server with more than 40 tools. Claude, Codex and others attach to a game, search, read classes, change code and make cheats through short text, in the same window you look at:

    claude mcp add pcengine --scope user -- "C:\path\to\PCEngine.exe" --mcp

More: [docs/AI.md](docs/AI.md).
</details>

**Everything goes back.** Changes to the game's code are undone when you switch them off, let go of the game or close PCEngine. If PCEngine was killed, the next start repairs the game.

## Why another tool

The tools people use for this are good, and PCEngine learned from all of them. They were made for other jobs: IDA for reading programs, Cheat Engine for scanning memory, x64dbg for debugging. To get from *"I see a number in my game"* to *"I understand it and changed it"* you need three of them, and years.

| | PCEngine | Cheat Engine | IDA | x64dbg |
|---|---|---|---|---|
| Find a value | guided, with whose it is | ✅ the classic | | basic |
| From value to cheat without code | ✅ three steps | by hand, or a script | | |
| Different for you and for enemies | one click | write a script | | |
| Names from game engines, built in | the ten kinds above | Mono, IL2CPP, .NET | through plugins | |
| Pseudocode | ✅ | | ✅ the best there is | through a plugin |
| Graph of a function | ✅ | basic | ✅ | ✅ |
| A game's scripts read back | ✅ | | | |
| AI access | ✅ built in | through add-ons | through plugins | through plugins |
| Works beyond Windows and x86 | | partly | ✅ many processors | |
| Years in use, plugins, community | brand new | 20+ | 30+ | 10+ |

**Where the others are better, honestly:** IDA's decompiler is far ahead on large, difficult functions. Cheat Engine has twenty years of tables and tutorials, and works in kernel mode. Both are proven by millions of hours. PCEngine is young; expect rough edges and [tell us](../../issues).

## How it works

```mermaid
flowchart LR
    G["The game<br>(another program)"] <-->|"reads and writes memory<br>from outside"| P[Proc]
    P --> S[Scanner<br>finds values]
    P --> E[Engines<br>names, objects, scripts]
    P --> A[Analysis<br>functions, references]
    A --> L[Lifter and Pseudo<br>pseudocode]
    S --> O[Owners and Ways<br>whose is it,<br>how to find it again]
    E --> O
    O --> C[Cheats and Steer<br>decide in the game's code]
    L --> C
    C --> UI[Window]
    C --> AI[AI tools<br>MCP]
```

PCEngine runs beside the game and reads it from outside. It finds out which engine made the game and asks that engine for its names. A cheat isn't a number written again and again: PCEngine places a few instructions at the spot where the game changes the number, and decides there how much of the change counts. That is why health doesn't flicker and one line can treat you and your enemies differently.

- 🧭 [**Vision**](docs/VISION.md): what PCEngine wants to become
- 📐 [**Design**](docs/DESIGN.md): what the project is, for whom, and why it's built this way
- ⚙️ [**How it works inside**](docs/ARCHITECTURE.md): every part, how it's implemented, a map of the code
- 🗺️ [**Roadmap and to-do list**](docs/ROADMAP.md): what's next, what's open, known limits
- 🔎 [**Where it stands**](docs/ASSESSMENT.md): strengths, weaknesses and a comparison with other tools, critically
- 🎮 [**PMod's 90 games**](docs/COMPATIBILITY.md): what is proven in each, and what isn't
- 🎓 [**The course**](docs/COURSE.md): the plan from zero to your own research
- 📜 [**Changes**](CHANGELOG.md)

## Join in

People and their AIs are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md); AIs read [AGENTS.md](AGENTS.md), which Claude Code and Codex load by themselves.

```bat
git clone https://github.com/itay2405/PCEngine
cd PCEngine
practice\build.cmd
bash tools/build.sh
bash tools/test.sh
```

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), Visual Studio 2022 or its Build Tools with *Desktop development with C++*, and Git (which brings `bash`). `build\dev\PCEngine.exe` is the program you built.

`labs/AssaultCube` is a set of cheats for the open-source shooter AssaultCube 1.3, each with how it works and how to find it yourself. It works in bot matches only and stops when another person is in the match.

## Thanks

Studied, not copied: Cheat Engine, IDA, Ghidra, x64dbg, Cutter, PINCE, ReClass.NET. Built with [Iced](https://github.com/icedland/iced), [AvalonDock](https://github.com/Dirkster99/AvalonDock), [AvalonEdit](https://github.com/icsharpcode/AvalonEdit), [MoonSharp](https://github.com/moonsharp-devs/moonsharp), [ClrMD](https://github.com/microsoft/clrmd) and the font [Inter](https://rsms.me/inter): [their licences](THIRD-PARTY-NOTICES.txt).

PCEngine is not affiliated with any game, store or engine. [MIT licence](LICENSE).
