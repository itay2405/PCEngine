# PCEngine for AIs

PCEngine is an MCP server, so an AI can use it directly: attach to a game, search, read classes and objects by name, read and change code, debug, call functions. Answers are short text; no pictures are needed.

## Connect

In PCEngine, click **AI** at the bottom right and copy the command. By hand:

    claude mcp add pcengine --scope user -- "C:\path\to\PCEngine.exe" --mcp
    codex mcp add pcengine -- "C:\path\to\PCEngine.exe" --mcp

Other programs take the same as settings: command `PCEngine.exe`, arguments `["--mcp"]`.

## Without MCP

    PCEngine.exe --ask                               lists the tools
    PCEngine.exe --ask attach game=Cuphead
    PCEngine.exe --ask attach "file=C:\path\to\program.exe"    reads a file without running it
    PCEngine.exe --ask read at=Player.instance.health
    PCEngine.exe --ask search "{\"value\":\"100\",\"type\":\"int\"}"

The session stays between calls.

## How it works

- If PCEngine's window is open, the AI works in that window's session, and the user sees what it does (the log panel lists every change).
- Otherwise a PCEngine without a window starts, and ends ten minutes after the last AI has left.
- The line is a named pipe only the same Windows user can open. When PCEngine runs as administrator, only programs that do too can.
- `detach`, closing the game or ending PCEngine puts every code change back.
- `--data DIR` uses another folder for saved lists, and a line of its own: for tests.
- `PCEngine.exe --unseen` runs the real window off screen, so `window` can look at it as text; `window do=check` lists text that is cut off or overlaps.

## Cheats

`cheats` lists what the game's own names suggest, each as one line of Lua; `find=` shows more than the best. In C++ games without field names it lists guesses by what the numbers do (`int_EC` is the whole number at +EC): try them, most of the lower ones are wrong. `cheats do=make name=... line=...` keeps one and switches it on; off or detach puts everything back.

| Line | What it does |
|---|---|
| `damage("Class.TakeDamage", 0.5)` | hits count half; 0 is none, 1000 kills |
| `damage("Class.TakeDamage", 0, 3)` | none for you, three times for everyone else (Unreal) |
| `hold("Class", "field")` | may rise, never falls; with a number, `true`/`false` or `"maxField"` it stays there |
| `gain("Class", "gold", 5)` | what is earned counts five times |
| `times("Class", "speed", 1.5)`, `limit("Class", "health", 1)` | half as much again; never above |
| `always("Class.Function"[, answer])` | does nothing, or always answers this |
| `act("Class.Function"[, values])`, `mode("Class.Function")` | calls it once on every living object; true while on, false when off. `"you"` stands for the player |
| `hold("game.exe+17E254 > 0", "int_EC", 100)` | one object, by the way that leads to it from the game's file |
| `limit("Class", "int_EC", 1, "others")` | everyone but you (C++) |
| `keep("place", "Function"[, values])` | calls a function a few times a second |
| `others("Pawn", "CustomTimeDilation", 0)` | sets it for everyone but you (Unreal) |

Arrays, lists and dictionaries are read by number and by name wherever a place is written: `Player.Current.Bag[1]`, `PlayerStats.stats[MaxHealth]`, `Way[0].X`; in Lua `p.stats.MaxHealth`, `p.Bag[0]`, `#p.Bag`. `object` on one shows all it holds.

In Unreal games `call` takes a record by the names that matter: `with=Damage=50`.

## Tools for whole questions

- `ran`: which code does something. start, play without it, `not`; do it once, `happened`; repeat until a few functions are left.
- `timeline`: every change of the kept values with its moment: what changes together.
- `camera`: find, turn, `turned`; then `screen` says where on the screen a place in the world is.
- `calls`: who calls a function and what it calls, several steps deep; with `to`, the shortest ways between two functions.
- `find_code`: lines by how they read (`text=movss *; addss *, [*+0x54]`), by a number in them or beside them, or by bytes.
- `imports`: what a program takes from Windows, with what it is for: `find=input`, `find=time`.
- `known_code`: random generators, hashes, ciphers and leftover cheat texts in the game's files.
- `memory do=mark`, then `do=new`: what the game asked for in between.
- `time`: speed, pause, one frame. `notes`: the user's page about the game. `values do=undo`: takes back the last write.
- `window do=key target=F5`, `do=settings target=Look`: the window's keys and settings.

## Many steps in one call: Lua

`lua` runs a script and answers what it printed. Cheaper than one call per step:

    for _, e in ipairs(objects("Enemy")) do print(e, e.Health) e.Health = 1 end
    local p = object("Player.Current")
    print(p:Hurt(20, 1.5), read("game.exe+1A20", "float"))
    print(pc.functions{find="hurt"})

`script do=write lua=true` keeps one running beside the game; `do=output` shows what it printed. `print(pc.help)` lists the tools.

## Code

`src/Ai/AiLink.cs` the pipe, the protocol and the command line; `src/Ai/AiTools.cs` the tools (the list is at its end); `src/Ai/AiScreen.cs` the window as text. Test: `PCEngine.exe --selftest ai`.
