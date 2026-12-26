# How it works inside

The parts of PCEngine, how they are implemented, and what to know before you change them. Why it is built this way is in [DESIGN.md](DESIGN.md).

```mermaid
flowchart TB
    subgraph Window
      UI["src/Ui: shell, search, make a cheat, settings"]
      WK["src/Work: docked panels, cheats, scripts"]
    end
    AI["src/Ai: MCP server and tools"]
    SE["Session: the open game and everything kept for it"]
    subgraph Core["src/Core: no window, no engine"]
      PR["Proc: memory, modules, calls"]
      SC[Scanner]
      AN["Analysis, Lifter, Pseudo"]
      DB[Debugger]
      ST["Steer, Journal"]
    end
    EN["src/Engines: IEngine for each engine"]
    UI --> SE
    WK --> SE
    AI --> SE
    SE --> EN
    SE --> SC
    SE --> AN
    SE --> DB
    WK --> ST
    EN --> PR
    SC --> PR
    AN --> PR
    DB --> PR
    ST --> PR
```

Everything is one project, `src/PCEngine.csproj`. `Core` knows nothing about windows, and engines are reached through one interface, `IEngine` in `src/Core/Shapes.cs`.

## Reaching the game: `Proc`

`src/Core/Proc.cs` opens another program and reads and writes its memory with Windows' own functions. It keeps a map of the memory, the list of modules, and can run a function in the game on a thread of its own (`Batch` runs many in one go, because each trip costs time). `Still` is a `Proc` for a file that isn't running: the exe is laid out as Windows would load it, so everything that reads code works on files too.

## Finding a value: `Scanner`

The first search reads all writable memory in blocks on every core. A result is a list of blocks: sparse ones keep offsets and values, dense ones keep a copy of the block, and very large ones lie on disk. That makes *unknown value* and *hidden number* possible in games with many gigabytes.

- **Hidden numbers** (`Coder.cs`): from what was stored and what the game showed, before and after, one rule must explain both: xor, plus, from, times, or thousandths with a rest.
- **Whose is it** (`Owners.cs`): for up to 100,000 hits the object around each is looked up. `Worth` scores by class name (a player?), field name (health, or only its limit?) and kind.
- **What belongs to you** (`Belongings.cs`, Unreal): from your body along its fields and lists, four steps deep.

## Finding it again

| | File | How |
|---|---|---|
| Ways by names | `Ways.cs`, `Belongings.cs` | From the object backwards over whoever points at it, until something has a fixed name: a static field, a node in Godot's scene, the only object of its class. What lies in a list is told by what it is called there (`Nametags.cs`): its own name, a field like `id` or `item`, or its class when it is the only one. Written `@Arena.Player.Current.Health`. |
| Pointer paths | `Paths.cs` | The same backwards search with bare addresses, ending in a module. |
| Signatures | `Code.cs`, `Anchor.cs` | The bytes of an instruction, with what changes between builds left open. When the same code exists twice, what stands before it is taken in; `\|` marks where the instruction itself begins. |
| After an update | `Twins.cs` | Pairs the functions of two versions: identical ones first, then along calls. |

## Reading engines: `src/Engines`

`Engines.All` tries every reader and puts the most telling first. Each answers the same questions: which classes, which fields, which class is this object, which objects of a class are alive, call this function.

| Engine | How it is read |
|---|---|
| **Unity** | The runtime (`GameAssembly.dll` or Mono) exports functions that list classes and fields; they are called in the game. Objects are told by the pointer to their class. |
| **Unreal** | The tables of names and objects are found by their shape, then everything is read from outside. Blueprints are bytecode that reads back as text (`UnrealSource.cs`) and is changed in place (`UnrealEdit.cs`). |
| **Godot** | The engine's extension interface is found in the exe; a small script in the game answers questions. Script variables lie in blocks of 24 bytes each; what arrays and dictionaries hold is read from memory too (`GodotLists.cs`), because games keep whole characters in them. |
| **.NET** | A small helper (`tools/NetRead`, built on ClrMD) reads the runtime's own records. .NET moves objects, so only static fields count as a fixed start. |
| **RE Engine, REDengine, Larian** | Their type databases, compiled scripts and stories are read from memory and written back as script. |
| **Lua, JavaScript** | Lua is asked through its hook; JavaScript through the browser's own debugger, on this computer only. |
| **Other C++** | Microsoft's compiler leaves class names (RTTI). Fields are guessed from behaviour (`Vitals.cs`): a number that never passes the one beside it is a gauge. |

## Understanding code

`Analysis` walks a module: functions, references both ways, strings, imports. `Library` recognises the compiler's own functions. Then, for one function:

    Flow (blocks) → Lifter (each instruction as simple steps) → Tidy (drop what isn't used) → Shape (if, while, switch) → Pseudo (names, text)

`Machine.cs` can *run* pseudocode. The tests use that: the same inputs go through the real function and through its pseudocode, and both must answer alike.

## Changing the game

- **`Steer`** decides how much of each change to a number stays. The breakpoint in step 3 tells which instructions write it. At each, the code jumps to a few added instructions: note the old value, let the game write, compare the address with yours, put back a part of the difference. A register that holds the new number is corrected too, because games often ask that one whether somebody died. Where an interpreter writes every number with the same code (`IEngine.Interprets`), only the same number of others (`Same`) counts as theirs.
- **`Hits`, `Answers`, `always`** change what a function is given, answers, or does.
- **`Lasting`, `Journal`:** every change to code is written to disk with the old bytes *before* it is made. If PCEngine is killed, the next one to open that game puts everything back.
- **`Debugger`** uses the processor's four watchpoints and one-byte breakpoints. A thread can hide from debuggers; Windows then gives its breakpoints to the game, which crashes. For those, `Relay` puts a handler into the game before the debugger enters: it notes the breakpoint in a table and waits for the answer, or goes on by itself when PCEngine is gone.

## Cheats

A cheat is one line of Lua (`src/Work/Cheats.cs`, `Deeds.cs`, `Steering.cs`), kept with the game's other scripts. The words are listed in [AI.md](AI.md#cheats). `Cheats.Find` makes the list: names are split into words (`maxHealth` → max, health), classes are scored by how much they sound like a player, and rules turn fields and functions into lines. `Rules.cs` adds what words can't say, such as tables a game keeps its rules in.

## The window

`Session` (`src/Ui/Session.cs`) is the open game with everything kept for it. `MainWindow` and `Shell.cs` hold menu, bar and docking; every panel is a `PageBase` listed in `Docking.cs`. Code, graph and hex views draw their text themselves (`Draw.cs`), because WPF is too slow for thousands of moving words. Themes come from `Skin.cs`.

## AIs

`PCEngine.exe --mcp` speaks MCP on its input and output and passes everything through a named pipe only the same Windows user can open. It reaches the open window, or a session without one. The tools are at the end of `AiTools.cs`. `AiScreen.cs` gives the window as text: `window do=check` finds texts that are cut off or overlap.

## Tests

| Command | What |
|---|---|
| `bash tools/test.sh` | builds, walks the app, runs the self-tests in 64 and 32 bit |
| `bash tools/test.sh steer code` | only these |
| `build\dev\PCEngine.exe --selftest NAME [32]` | one, with its whole output |
| `build\dev\PCEngine.exe --shots DIR` | walks the app off screen and saves pictures; `looks-a` to `looks-e` as a further argument for themes, panels, menus, sizes, making a cheat |

`practice/` holds the programs they run against: `practice.cpp` (the practice game), `sums.cpp` (functions for the pseudocode), and stand-ins laid out like Unreal, RE Engine, REDengine and Larian's games. Tests for Unity, Godot, Lua and JavaScript need runtimes that aren't in this repository, so `test.sh` leaves them out; see the [roadmap](ROADMAP.md).

## Traps

Each of these cost somebody hours:

- **Numbers in assembler text are hex.** Write `+0x10`.
- **A window's thread never waits for the game.** Looking around memory goes into a task.
- **Killing PCEngine while it watches an address can crash the game,** because watchpoints stay set in its threads until PCEngine opens it again. Let go of the game first.
- **Two walks on one PC disturb each other:** they register global keys.
- **The practice programs are kinder than real games.** Texts that are only lent, objects half loaded, freed memory that still looks alive: an engine isn't done before a real game ran with it.
- **A test that fails once in a hundred runs** has nearly always been a real bug. Repeat it under load before calling it chance.
- **A function called on a dead object ends the game.** Check that it lives (`Lives`, `Alive`) first.

## Map of the code

| Folder | Read this first |
|---|---|
| `src/Core` | `Proc.cs`, `Scanner.cs`, `Shapes.cs` (`IEngine`), `Steer.cs` |
| `src/Engines` | `Views.cs` (`Engines.All`), then the engine you need |
| `src/Work` | `Cheats.cs`, `Docking.cs` (the list of panels) |
| `src/Ui` | `Session.cs`, `MakePage.cs`, `Shell.cs` |
| `src/Ai` | `AiTools.cs` (the list of tools is at its end) |
| `src/Library` | data: known games, compiler functions, parameter names |
| `src/SelfTest*.cs` | the tests |
| `practice`, `labs`, `tools` | practice programs, the AssaultCube example, helpers and scripts |

Every type starts with a sentence that says what it is for. Names are plain words, chosen to be read aloud: `Owners`, `Ways`, `Steer`.
