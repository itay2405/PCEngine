# Changes

## Next

- **The course goes through every engine.** Fifteen lessons in free, real games: find your health by its name, a cheat for every monster, the switches the makers left behind, a weapon made by the game's own function, Unity, Unreal and its Blueprints, Godot, .NET, Lua, JavaScript. PCEngine ticks the tasks off itself.
- **Live objects say who they are.** *Find live objects* listed addresses. Now it says "Skeletal Warrior, currentHealth 58" beside each, and keeps it up to date.
- **One cheat for all of them.** Right-click a field in *Classes*, *In all of them*: never above, always, or times a number, for every object of that class, also for those that come later.
- **Add an address** in *Values* (Ctrl+Shift+A): a number, a way or a name, with a type behind it if you like.
- **Calls ask on whom.** A function that works on one object was called on any of them when there were several. Now PCEngine shows them and waits for you. What a call made is filled in for the next call that wants one, and the game can't clear it away before you use it.
- **.NET games move their objects, and nothing is lost by it:** kept values follow, and so does *Object*, with everything open in it. Functions are called on the thread of the game's window.
- Unity (Mono): pseudocode names virtual functions, `this->SetHealth(...)` instead of `this->vfunc_20(...)`.
- Lua: globals can be written by their name alone, what is kept has a name and survives tables that grow, and new ones are seen.
- JavaScript: any variable's name leads to its object, kept values have lasting names, changing a function no longer runs the old one, hidden and quiet pages are found.
- Godot: games started from the editor can be read, and scripts that a scene loads later appear by themselves.
- **A real course.** *Learn* has lessons now instead of a list of missions: what a thing is in plain words, pictures that move, a task in a running game that PCEngine ticks off by itself, three hints up to the answer, what happened and when it fails, and questions. Lessons can be searched, marked, skipped, and take your notes. Parts 1, 2, 4 and 5 are complete: the first cheats, how a game keeps things, reading code, changing code. Others have begun. What you had done stays done.
- **The workshop**: a second practice program with a room for each idea, from four bytes to a save file that notices changes. Every room judges itself.
- **Call any function**, also where the game has no names: right-click it, *Call it…*. PCEngine reads from its code what it takes and gives, and runs it on the thread of the game's window. *Always answer…* and *Make it do nothing* are there for every function, too.
- **Ctrl+Z takes back changed code**, not only values.
- **Pointer paths** start by themselves and show what each path leads to now.
- A word typed into the search finds text without choosing *Text* first, and a two-byte text can be changed without spoiling it.
- *Write a script that hooks this*, asked twice, opens the same script instead of a second one of the same name.
- **A layout for learning** (Ctrl+5): the lesson, with everything it needs beside it.
- **Check it: a cheat says whether it works.** In *Cheats*, point at a cheat and press *Check it*: PCEngine switches it on, watches whether the game comes by, switches it off and looks whether everything went back. A sign beside the cheat keeps the answer: Works, In use, Set, Waiting for the game, Only a copy. While a cheat is on, the sign follows what it does. For AIs: `cheats do=prove`.
- **Switching off puts more back.** A number the game never changes itself, like a price or an enemy's health in its data, stayed changed when a cheat that held or limited it was switched off. It goes back now.
- Multipliers are no longer offered for functions they can't sit in.
- `tools/live.py` checks the cheats of a real game unattended and puts its saves back.
- **Lessons in a real game.** *Learn* has a third chapter, played in AssaultCube, a free open-source shooter, against bots on your own computer: from finding your health to a cheat that keeps you alive and not them, and the camera. PCEngine knows the right answers there too and ticks them off. More games follow.
- Lua games: every number in a table has its name now. When chance put a plain number first in the table, or the table was long, PCEngine didn't see whose number it was, and "everyone else loses 10×" was refused.
- **Submit a cheat to PMod.** When a cheat works, *Submit to PMod* opens PMod's page in your browser with the game, its version and the cheat filled in. PCEngine sends nothing itself: you read it over and press Create, or don't.
- **Things in lists have names.** A number in a bag, a purse or a list of weapons is found again by what it is called there, whatever the order: `slots[CARROT_VEGGIE].count`, `weapons[Sword].ammo`. The search says "Carrot veggie" instead of "? [0]". Unity, .NET and RE Engine.
- **Far fewer places after the second number.** When you type 18 and then 17, a place that didn't go down can't be it. In Slime Rancher that leaves 6 to 400 places instead of 150,000, and the one with a name in the game is offered at once: two numbers, and the cheat is made.
- Calls take the game's own words: `MaybeAddToSlot("CARROT_VEGGIE", null)`. A wrong word is answered with what it can be, and `class name=Identifiable.Id` lists them.
- **Godot: numbers in dictionaries and arrays** (`stats["hp"]`, `team[0].hp`) have names, are found first when you type them, and are found again after a restart (`@/root/Game.stats[hp]`). Godot 3.5 to 4.8.
- "Everyone else loses 10×" could change every number of a game whose scripts are run by an interpreter, because they are all written by the same code. In Godot and Lua it now means the same number of others, like the `hp` of every enemy; in JavaScript PCEngine can't tell and says so. Elsewhere it is watched: when the code turns out to change other numbers too, everyone else is left alone, and *Make a cheat* says so.
- Games that hide their threads from debuggers, as some copy protections do, crashed at *Watch it change* (Palworld). Watching, stopping, stepping, traces and *Find by doing* work there now.
- *Make a cheat* looks for a number the game counts in thousandths among everything that is yours, also when it stands in millions of places: typing 500 once in Palworld finds the health. Its rows say what a number is, "HP", before where it is, and places the game has used for something else meanwhile aren't offered.
- A cheat can sit in a small function that serves every number of a game: it looks at who called it, so health doesn't bring stamina along.
- *Cheats* opens three to five times faster in big games: 4 seconds instead of 14 to 24 in Slime Rancher, 4 instead of 11 to 22 in Megabonk, and 7 in Lies of P, where the names alone took 10.
- *Make a cheat*: a finished cheat can be changed with one click, without finding its code again. An older cheat for the same number is switched off by itself instead of blocking the new one.
- **Object** notices when the game threw the object away, for a new level or a new life, and opens the new one with a click.
- AIs: `debug do=lines` was empty while the window was open, because the window had taken the lines already.
- The class list stays where it is when a level brings new classes. The timeline shows which range is chosen.
- A copied signature says what its `|` means.
- .NET games: a call could fail for a moment while .NET was compiling the function anew.
- The practice game wipes the old world when a new one begins, as real games do.

## 1.3.1

**Security**

- A Lua game's script, or the debugging information inside a program, could name a file on another computer. PCEngine opened it, and Windows then sends your sign-in, scrambled, to that computer. Only drives of this PC are read now, also when an AI asks for a file.
- An AI's program makes sure that it talks to your PCEngine, not to one another user of this PC put in its place.
- An update can't be exchanged between its check and its first start.
- A JavaScript game's debugger is only used on this PC, and Xbox and Ubisoft games are started only by proper names.
- Windows' own libraries are loaded from Windows only, never from the folder PCEngine lies in.

## 1.3.0

**From a number to a cheat, in any game**

- New page *Make a cheat*: find the number, say what should happen, let it change once. The cheat sits in the game's own code and can treat you and everyone else differently.
- A number that stands nowhere isn't a dead end: PCEngine looks for it scrambled or counted in thousandths. Copies are tested in halves, and the game can be held still while you type.
- One typed number is often enough: hits say whose they are, and yours come first, in Unity, Unreal, Godot, .NET and RE Engine.
- Values are found again after a restart by the game's own names (`@/root/Main/Player.health`), and code that exists more than once is told apart by what stands before it.

**More games by name**

- Baldur's Gate 3 and Divinity: Original Sin 2: the whole story as script, searched and changed while you play.
- Cyberpunk 2077: scripts as REDscript, items by the name on the screen, a console.
- Unreal: Blueprints as text, changed while the game runs.
- Names behind hashed numbers, games known by heart, and flying, saved places and a wider view that work without any names.

**Code**

- Compare two versions of a game, conditional expressions, switches and loops in pseudocode, 15 missions, a clearer window.

**Fixed**

- Cheats on kept values, `always` and `patch` did nothing when *Cheats* was the first panel opened (1.2.0).
- Ending PCEngine while it watched an address could crash the game later. The next start now takes the watchpoints out.
- Some Unity games could crash when leftovers in memory were taken for objects.

**For developers**

- One statement a line, tests that run from a fresh copy, and documents: design, how it works inside, roadmap, contributing, and rules for AIs.

## 1.2.0

- Menu bar, labelled panels, options for looks and fonts, a graph with an overview, call graph, search in code, names for the compiler's own functions, files opened without running them.

## 1.0.0

- First version: search, engine readers, code, debugger, scripts, cheats from names, the AI tools, self-update.
