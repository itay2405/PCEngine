# The course

From somebody who never opened a memory editor to somebody who takes apart a game nobody has written about. This is the plan; what is finished is ticked.

## Where the topics come from

From work, not from another course. PMod's 90 trainers were read, and everything one has to know to write each of them by hand was put in the order in which one thing needs the other. A topic no cheat needs isn't here. Explanations are written from scratch; facts come from the makers' own documents: Microsoft (Windows, .NET), Intel (instructions), Unity, Epic, Godot, Lua, and the source of open games.

## What a lesson is

| Part | |
|---|---|
| **Goal** | one sentence: what you can do afterwards |
| **Needs** | the lessons before it, as links. Nothing is locked: who knows it already can skip |
| **Why** | the idea in plain words, with a picture where one helps. A new word is explained where it first stands |
| **Do** | a task in a running game. PCEngine sees by itself when it is done |
| **Hints** | three, one after the other: where to look, what to do, the answer |
| **What happened** | why it worked, and when it wouldn't |
| **Question** | one or two, about the idea and not about a word |
| **On your own** | the same thing in any game you have |
| **More** | the official documents, and good videos others made, as links |

Rules: a lesson takes 5 to 15 minutes. The practice game is only for first steps; real, free games come right after. A check looks at the game and not at which button was pressed, so every way that works counts. Each check has a test. All of it is played offline or against bots.

## Part 1: First evening

For anybody. Practice game and AssaultCube. *Afterwards you can make a cheat for a number you see.*

- [x] Find a number and change it; find one you can't see; numbers with a comma
- [x] Keep it: a kept value, never below
- [x] Find it again after a restart: ways
- [x] *Make a cheat* from the number to a switch
- [x] A real game: health and ammunition in AssaultCube
- [ ] Is it really the number? Copies for the screen, and how to tell
- [ ] What can go wrong: crashes, saves, online games. Making a copy of your save

## Part 2: How a game keeps things

*Afterwards you can look at bytes and say what they are.*

- [x] Whole numbers, commas, bytes; hex
- [x] Objects: numbers that belong together
- [ ] Yes and no: switches and single bits
- [ ] Numbers in disguise: fixed point, ×1000, percent, seconds left or a point in time
- [ ] Text: one or two bytes a letter, how its length is kept
- [ ] Pointers, drawn: from a fixed place to you
- [x] Lists of players
- [ ] Lists that grow, dictionaries, and why their places move
- [ ] Hidden numbers: scrambled, doubled, checked. Letting the game itself write them
- [ ] The memory of a program: files, heap, stack, what may be written

## Part 3: Games that tell you their names

One chapter for each engine, in a free game where there is one. *Afterwards you find `Player.Health` without searching.*

- [ ] What an engine is, and how to see which one a game uses
- [ ] Unity with Mono: classes, objects, properties, functions
- [ ] Unity with IL2CPP: what is the same, what is gone, functions that share code
- [ ] Unreal: the player's chain, components, names and lists, Blueprints
- [ ] Unreal: abilities and stats kept in lists
- [ ] Godot: the scene as a tree, scripts as text
- [ ] .NET: why objects move
- [ ] Lua: everything is a table
- [ ] JavaScript: games that are web pages
- [ ] Leftovers of the makers: consoles, cheat managers, debug switches

## Part 4: Reading code

*Afterwards you know what the instructions around a number do.*

- [x] Which code writes it?
- [ ] Registers and moving things: `mov`, `lea`
- [ ] Counting: `add`, `sub`, `inc`; numbers with a comma: `movss`, `addss`, `mulss`
- [ ] Deciding: `cmp`, `test`, jumps
- [ ] Functions: call, return, where the arguments are, in 32 and 64 bit
- [ ] The stack, with a picture that moves
- [ ] Stop, step, look: the debugger on a running game
- [ ] From assembler to pseudocode, and where pseudocode lies
- [ ] Finding a function by a text, by what it calls, by what happens in the game

## Part 5: Changing code

*Afterwards you write cheats that treat you and your enemies differently.*

- [x] Do nothing: skip a loss
- [ ] Always answer yes
- [x] You, not them
- [ ] Your own code in between: room, jump, back
- [ ] Twice the damage, half the wait, five times the gold
- [ ] Calling the game's own functions, and why the right thread matters
- [ ] Give me this thing: items by name
- [ ] Putting everything back, also after a crash

## Part 6: The world

*Afterwards you find your way through three dimensions.* Only alone or against bots.

- [x] Where am I? Places; where do I look? Angles
- [x] The camera: from the world to the screen
- [ ] Go there: teleport, saved places, flying
- [ ] Marks over the game: names, boxes, distance
- [ ] The angle to a point: turning towards a bot
- [ ] Physics: speed, gravity, jumping
- [ ] Time: slower, paused, one picture at a time

## Part 7: Taking a program apart

*Afterwards you understand a function nobody explained to you.*

- [ ] A program's file: parts, imports, exports, and what they give away
- [ ] The graph: loops and decisions seen
- [ ] Working out a structure, field by field; comparing two objects
- [ ] C++: classes, inheritance, tables of functions, the names that stay
- [ ] Library code: knowing what not to read
- [ ] A calculation from beginning to end: damage in a real game
- [ ] Compilers: why the code looks odd
- [ ] Two versions of one game: what did the update do?

## Part 8: Cheats that last

*Afterwards you give your cheat to somebody else.*

- [ ] Signatures: finding code by its shape
- [ ] Good and bad signatures; what survives an update
- [ ] Lua: conditions, keys, several things at once
- [ ] Trying it properly: before, during, after, with and without
- [ ] Your own trainer
- [ ] Handing it in to PMod

## Part 9: The other side

How games defend themselves, seen from the defender. *Afterwards you know what an anti-cheat does, and why PCEngine keeps out of those games.* Nothing here is about getting around one.

- [ ] Why cheating online harms people, and what happens to those who do
- [ ] A server that decides: why some numbers can't be changed at all
- [ ] Checks inside a game: doubled numbers, checksums. Write one for the practice game, then see it notice you
- [ ] What anti-cheats look at: open handles, foreign code, drivers
- [ ] Programs that notice a debugger, in the practice program

## Part 10: Your own research

- [ ] Any game you have, with checks that know nothing about it
- [ ] An engine nobody has written a reader for: finding out how it keeps its names
- [ ] Writing down what you found so that others can use it

## Building order

First the page itself: parts and order, hints, questions, search, progress, notes, skip. Then parts 1 and 2 complete, part 3 for Unity and Unreal, parts 4 and 5. Those are what most cheats need: every trainer writes fields, 84 of 87 files go through lists, 76 call functions, 46 bring code of their own.
