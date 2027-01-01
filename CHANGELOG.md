# Changes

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
