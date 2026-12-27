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

## How a place is written

Wherever a tool takes `at`:

| | |
|---|---|
| `1F00A0`, `game.exe+4A10`, `[game.exe+4A10]+8` | addresses, hex |
| `Health` | a kept value, a label or a function by its name |
| `Player.instance.health`, `1F00A0.health` | fields, from a static one or from an object |
| `Player.health` | on the first object of that class |
| `me.Stats.Health` | your body in the game (Unreal, C++) |
| `/root/Main/Player.health` | Godot: a place in the scene |
| `gold`, `main.current.shop` | Lua: globals, by their name alone |
| `State.stores.wood`, `$SM` | JavaScript: any variable of the page and what hangs from it |
| `...bag[3].count`, `...stats[hp]` | what lists and dictionaries hold |

Ways that last, which PCEngine shows with an `@` in front, can be used as they are. `values do=keep` with a way by names keeps that way, not the place it led to at that moment.

## Cheats

`cheats` lists what the game's own names suggest, each as one line of Lua; `find=` shows more than the best. In C++ games without field names it lists guesses by what the numbers do (`int_EC` is the whole number at +EC): try them, most of the lower ones are wrong. `cheats do=steer name=Health at=<address> type=float lose=0 others_lose=10` makes one from any number, with nothing known about the game: it waits until the game changes the number (`seconds=`), so let it change meanwhile. `cheats do=make name=... line=...` keeps one and switches it on; off or detach puts everything back. `cheats do=submit name=...` answers with a link that offers the cheat to [PMod](https://github.com/itay2405/PMod); it sends nothing, the user does that in the browser.

**A cheat that is on is not yet a cheat that works.** `cheats do=prove` switches it on, watches, switches it off and looks whether everything went back: with `name=` for a saved one, `line=` for one that isn't kept, `find=health max=8` for ready ones, or nothing for all saved ones. Something has to happen in the game meanwhile (`seconds=`), so ask the player, or let a script play. The answer begins with one word:

| Answer | Means |
|---|---|
| `Works` | the game wanted it otherwise and the cheat decided, or the changed code ran |
| `In use` | the number was set and the game reads it |
| `Set` | the number was set; the game neither changed nor read it meanwhile |
| `Waiting for the game` | in place, but the game didn't come by |
| `Nothing there yet` | no object it could work on exists now |
| `Only a copy` | the game writes its own number back all the time: take another way |
| `Can't start`, `Doesn't go back` | with the reason, or how much stayed changed |

Don't tell the user that a cheat works when the answer is only `Set` or `Waiting`.

| Line | What it does |
|---|---|
| `damage("Class.TakeDamage", 0.5)` | hits count half; 0 is none, 1000 kills |
| `damage("Class.TakeDamage", 0, 3)` | none for you, three times for everyone else (Unreal) |
| `act("Inventory.AddItem", "Sword", 1)` | Unity: a thing by the name its makers gave it, `"every"` for each one there is; a wrong name answers with the list |
| `times("Class.Function", 2)` | what the function answers is multiplied, for numbers a game works out each time |
| `hold("Class", "field")` | may rise, never falls; with a number, `true`/`false` or `"maxField"` it stays there; a choice takes its name: `hold("PlayerLoadout", "weapon", "bow")` |
| `steer{"Health", lose=0, gain=1, others_lose=10, others_gain=1, at={...}}` | any kept number in any game, decided in the code that changes it: how much of each loss and gain counts, for you and for everyone who shares that code. A place in `at` may be `{"bytes", into, up=0, from={"bytes"}}`: only changes made by those callers count |
| `gain("Class", "gold", 5)` | what is earned counts five times |
| `times("Class", "speed", 1.5)`, `limit("Class", "health", 1)` | half as much again; never above |
| `always("Class.Function"[, answer])` | does nothing, or always answers this |
| `skip("Class.Function", "text")` | the lines of the game's script that say so do nothing (Lua, Godot, JavaScript, REDengine, Larian) |
| `rewrite("Class.Function", "old text", "new text")` | a piece of the game's script says something else |
| `act("Class.Function"[, values])`, `mode("Class.Function")` | calls it once on every living object; true while on, false when off. `"you"` stands for the player |
| `hold("game.exe+17E254 > 0", "int_EC", 100)` | one object, by the way that leads to it from the game's file |
| `limit("Class", "int_EC", 1, "others")` | everyone but you (C++) |
| `harm("Class", "int_EC", 3, 0.5)` | what others lose counts three times, what you lose half (C++) |
| `add("Class", "gold", 1000)` | once, each time it is switched on |
| `fly(12)` | you fly through walls: W A S D where you look, Space up, C down, Shift faster (Unity, Unreal, REDengine) |
| `spot()`, `back()` | remembers where you stand; puts you there again (Unity, Unreal, REDengine, Larian) |
| `view(1.3)`, `hud(false)` | the camera shows more; bars and texts are gone (Unity, Unreal) |
| `gravity(0.4)` | everything falls slower (Unity) |
| `spot("game.exe+17E254 > 0", "float_70")`, `back(...)` | remembers three numbers in a row, such as where you stand; puts them back |
| `patch("48 8B 43 ?? FF C8", "90 90", 4[, "file.dll"])` | other bytes over the code this pattern finds, 4 bytes in; `patch do=cheat at=... name=...` writes such a line from a change you made |
| `boost("AC(5)", "Invulnerable()")`, `boost("immortal")` | a bonus for the whole party while it is on (Baldur's Gate 3) |
| `act("Osi.SetHitpointsPercentage", "party", 100, "Guaranteed")` | any function of the story, for `"you"`, `"party"`, `"friends"` or `"enemies"` (Larian) |
| `stat("Health", 500)`, `stat("MaxSpeed", 1.5, "times")`, `stat("ReloadTime", 0.1, "times", "weapon")` | one of your numbers, or of the weapon you hold; again after loading a save (REDengine) |
| `during("GodModeSystem.AddGodMode", "GodModeSystem.RemoveGodMode", "you", "Immortal", "PCEngine")` | calls a function, and its opposite when switched off (REDengine) |
| `setting("g_infiniteAmmo", 1)` | a setting left from the making of the game (id Tech 7) |
| `keep("place", "Function"[, values])` | calls a function a few times a second |
| `others("Pawn", "CustomTimeDilation", 0)` | sets it for everyone but you (Unreal) |

`search` says whose each hit is and puts yours first: `Player +6C  yours: game.exe+17E254 > 0 > 6C`. That way lasts, so keep it by that. Some games are known by heart, and you can teach PCEngine more: [known games](known-games.md).

Arrays, lists and dictionaries are read by number and by name wherever a place is written: `Player.Current.Bag[1]`, `PlayerStats.stats[MaxHealth]`, `Way[0].X`; in Lua `p.stats.MaxHealth`, `p.Bag[0]`, `#p.Bag`. `object` on one shows all it holds.

`call` and `always` work without names too: `call function=game.exe+1F0A0 with="3;1.5"` reads from the code what the function takes and gives, and runs it on the window's thread. It refuses the wrong number of values; in Lua and JavaScript there may be fewer, and a word without quotes is a text.

In Unreal games `call` takes a record by the names that matter: `with=Damage=50`.

## Tools for whole questions

- `ran`: which code does something. start, play without it, `not`; do it once, `happened`; repeat until a few functions are left.
- `timeline`: every change of the kept values with its moment: what changes together.
- `camera`: find, turn, `turned`; then `screen` says where on the screen a place in the world is.
- `compare`: what an update did to the code. `file` is an older copy of the exe or dll (`keep=true` keeps one of the version running now). Lists changed functions with old and new numbers; `at` shows one then and now, with `pseudo=true` as pseudocode; `at=+1A20` finds an address of the older version in this one.
- `calls`: who calls a function and what it calls, several steps deep; with `to`, the shortest ways between two functions.
- `find_code`: lines by how they read (`text=movss *; addss *, [*+0x54]`), by a number in them or beside them, or by bytes.
- `imports`: what a program takes from Windows, with what it is for: `find=input`, `find=time`.
- `known_code`: random generators, hashes, ciphers and leftover cheat texts in the game's files.
- `memory do=mark`, then `do=new`: what the game asked for in between.
- `time`: speed, pause, one frame. `notes`: the user's page about the game. `values do=undo`: takes back the last write.
- `window do=menu panel=values target=Ammo`: what a right click offers; with `text="What writes this?"` it is chosen. Without `target` it is the menu of what the panel shows, such as the marked line in `code`.
- `window do=answer text=yes`: when an entry ends in "…", the window asks something; `menu` then says what it asks.
- `window do=key target=F5`, `do=settings target=Look`: the window's keys and settings.

## Many steps in one call: Lua

`lua` runs a script and answers what it printed. Cheaper than one call per step:

    for _, e in ipairs(objects("Enemy")) do print(e, e.Health) e.Health = 1 end
    local p = object("Player.Current")
    print(p:Hurt(20, 1.5), read("game.exe+1A20", "float"))
    print(pc.functions{find="hurt"})
    local t = object("PlayerController").transform  t.position = {x=0, y=50, z=0}   -- Unity and .NET: properties read and set like fields (a field of that name goes first)

`script do=write lua=true` keeps one running beside the game; `do=output` shows what it printed. `print(pc.help)` lists the tools.

## Unreal's Blueprints

What was drawn in Blueprints is compiled into small instructions. `source` reads them back as text, with loops, conditions and every event under its own name, and a change runs at once:

    source class=UIW_TitleScreen_C.StartGame        one function; class=UIW_TitleScreen_C shows all of them
    source class="?ConsumeStamina"                  every function that says so
    change_source class=BP_Door_C.CanOpen "old=if (HasKey)" "new=if (true)"

Numbers, texts, names (`'Continue'`), true and false, entries of lists (`EState.Idle`), comparisons and arithmetic can change, a condition can become `true` or `false`, and `//` in front of a line that does something skips it. The rest is refused with the line and the reason. `always` works on them as on any function. When a level loads the class anew it is changed again, and `detach` puts everything back.

`console` calls functions and reads fields (`me.K2_GetActorLocation()`, `it.Health = 500`; `me` is your body, `it` the object given as `it=`), and hands everything else to the engine's own console: `t.MaxFPS` answers, `t.MaxFPS 60` sets it.

A stat kept in a list goes by what its entry says: `read at=PlayerController.Pawn.Stats.List[HEALTH].Value`.

## REDengine: Cyberpunk 2077

The game brings its scripts along compiled. `source` reads them back as REDscript, and a change runs at once:

    source class=CraftingSystem.CraftItem            one function; class=CraftingSystem shows all of them
    source class="?RemoveItemByTDBID"                every function that says so
    change_source class=CraftingSystem.HasIngredients "old=return false;" "new=return true;"

Numbers, texts, names (`n"Ammo"`), entries (`t"Items.money"`), comparisons and arithmetic can change, and `//` in front of a line skips it. The rest is refused with the line and the reason. `always` works on them as on any function, and `detach` puts everything back.

`console` takes expressions: `you.GetWorldPosition().Z`, `MarketSystem.Money()`, `StatsSystem.GetStatValue(you.GetEntityID(), gamedataStatType.Health)`, `it.level = 5`; `you` is the player, `it` the object given as `it=`. A function that wants the game itself gets it by leaving it out: `GetPlayer()`.

The game's data (TweakDB) goes by name: `classes "find=M251s Ajax"` lists entries by what the player reads or by their own names (few of the 213,000 still have one; the others go by checksum, `<TDBID:855C4455:15>`, which works everywhere a name does), `object at=Items.Preset_Ajax_Default` shows one, `write at=Items.Preset_Ajax_Default.price value=1` changes it for that entry only.

## Larian's story: Baldur's Gate 3, Divinity: Original Sin 2

These games run on rules kept in databases. Once a save is loaded, `source` gives them back as script:

- `source class=GLO_Camp`: one goal; `class=DB_PartOfTheTeam` or `class=ApplyDamage`: every rule that has to do with this database or function, those that define it first; `class=* find="AddGold("`: search all of them; `class=?AddGold(`: the whole rules it finds.
- A rule only runs while its goal is active. The text says so where one doesn't.
- `change_source` changes numbers, texts (no longer than they were) and comparisons, in conditions and in actions, and `//` in front of an action switches it off. Rules that begin alike share their conditions in memory: when others change along with yours, the answer says how many. `restore=true` or detaching puts it back.
- `console code='DB_Players(_)'` asks a database, `DB_X("a", 1);` adds a fact, `NOT DB_X("a", 1);` takes one away, `PartyAddGold("id", 500);` calls the game, `PROC_X(...)` a procedure.
- In `lua`: `Osi.GetHitpoints(who)`, `Osi.DB_Players:Get(nil)`, `Osi.DB_X(...)`, `Osi.DB_X:Delete(...)`, as mods for these games write it.

## Code

`src/Ai/AiLink.cs` the pipe, the protocol and the command line; `src/Ai/AiTools.cs` the tools (the list is at its end); `src/Ai/AiScreen.cs` the window as text. Test: `PCEngine.exe --selftest ai`.
