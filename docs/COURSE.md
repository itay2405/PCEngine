# The course

From somebody who never opened a memory editor to somebody who takes apart a game nobody has written about. This is the plan; what is finished is ticked.

## Where the topics come from

From work, not from another course. PMod's 90 trainers were read, and everything one has to know to write each of them by hand was put in the order in which one thing needs the other. A topic no cheat needs isn't here. Explanations are written from scratch; facts come from the makers' own documents: Microsoft (Windows, .NET), Intel (instructions), Unity, Epic, Godot, Lua, and the source of open games.

The plan was then held against what others teach, to see which subjects were missing. Nothing is copied: no text, no order, no pictures. Where a lesson owes an idea to one of these, it says so and links there.

| Learned from | What it is | Terms |
|---|---|---|
| [Game Hacking Academy](https://gamehacking.academy) | a free book: from a first number to one's own debugger, in open games | CC BY-NC 4.0, its code Apache 2.0 |
| [Reverse Engineering for Beginners](https://beginners.re), Dennis Yurichev | how compilers turn C into instructions, by hundreds of small examples | CC BY-SA 4.0 |
| [x86 Disassembly](https://en.wikibooks.org/wiki/X86_Disassembly) | calling conventions, stack frames, structures | CC BY-SA |

Good, and only linked to, because their terms or their form allow no more: OpenSecurityTraining2, Nick Cano's book *Game Hacking*, and videos on public channels.

## The bar

It has to be as good as a course people pay for, and it stands beside a professional tool. Whoever finishes it can open a game nobody has written about and make a cheat that lasts, and can say why it works. That means:

- **Clear.** One new idea in a lesson. A word is explained before it is used. Somebody who has never programmed reads it once and can do the task.
- **Complete.** Every subject one needs is taught here, not "look it up". The table at the end says where.
- **Real.** After the first steps everything happens in real games, and the check looks at the game, not at the click.
- **Seen.** Whatever moves or lies somewhere is drawn: bytes, pointers, the stack, a list, the camera.
- **Honest.** A lesson says when a method fails and what to do then.

A lesson is finished when: it has every part below · its check has a test, for the right way and for a wrong one · all three hints were followed word by word and lead to the end · somebody who didn't write it played it · its pictures work in every theme.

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

- [x] Find a number and change it; find one you can't see; decimal numbers
- [x] Keep it: a kept value, never below
- [x] Find it again after a restart: ways
- [x] *Make a cheat* from the number to a switch
- [x] A real game: health and ammunition in AssaultCube
- [x] Is it really the number? Copies for the screen, and how to tell
- [x] What can go wrong: crashes, saves, online games. Making a copy of your save

## Part 2: How a game keeps things

*Afterwards you can look at bytes and say what they are.*

- [x] Whole numbers, decimals, bytes; hex
- [x] Objects: numbers that belong together
- [x] Yes and no: switches and single bits
- [x] Numbers in disguise: fixed point, ×1000, percent, seconds left or a point in time
- [x] Text: one or two bytes a letter, how its length is kept
- [x] Pointers, drawn: from a fixed place to you
- [x] Lists of players
- [x] Lists that grow, dictionaries, and why their places move
- [ ] Hidden numbers: scrambled, doubled, checked. Letting the game itself write them
- [x] The memory of a program: files, heap, stack, what may be written
- [x] Numbers in files: settings and saves, finding yours by comparing two, and the checksum that refuses an edited one

## Part 3: Games that tell you their names

One chapter for each engine, in a free game where there is one: Daggerfall Unity, Godot's role-playing demo, Thrive, SNKRX and A Dark Room. IL2CPP and Unreal in a game the learner has. *Afterwards you find `Player.Health` without searching.*

- [x] What an engine is, and how to see which one a game uses
- [x] Unity with Mono: classes, objects, properties, functions
- [x] Unity with IL2CPP: what is the same, what is gone, functions that share code
- [x] Unreal: the player's chain, components, names and lists, Blueprints
- [x] Unreal: abilities and stats kept in lists
- [x] Godot: the scene as a tree, scripts as text
- [x] .NET: why objects move
- [x] Lua: everything is a table
- [x] JavaScript: games that are web pages
- [x] Leftovers of the makers: consoles, cheat managers, debug switches

## Part 4: Reading code

*Afterwards you know what the instructions around a number do.*

- [x] Which code writes it?
- [x] Registers and moving things: `mov`, `lea`
- [x] Counting: `add`, `sub`, `inc`; decimal numbers: `movss`, `addss`, `mulss`
- [x] Deciding: `cmp`, `test`, jumps
- [x] Functions: call, return, where the arguments are, in 32 and 64 bit
- [x] The stack, with a picture that moves
- [x] Stop, step, look: the debugger on a running game
- [x] From assembler to pseudocode, and where pseudocode lies
- [x] Finding a function by a text, by what it calls, by what happens in the game

## Part 5: Changing code

*Afterwards you write cheats that treat you and your enemies differently.*

- [x] Do nothing: skip a loss
- [x] Always answer yes
- [x] You, not them
- [x] Your own code in between: room, jump, back
- [x] Twice the damage, half the wait, five times the gold
- [x] Calling the game's own functions, and why the right thread matters
- [x] Give me this thing: items by name
- [x] Putting everything back, also after a crash

## Part 6: The world

*Afterwards you find your way through three dimensions.* Only alone or against bots.

- [x] Where am I? Places; where do I look? Angles
- [x] The camera: from the world to the screen
- [ ] Go there: teleport, saved places, flying
- [ ] Marks over the game: names, boxes, distance
- [ ] The angle to a point: turning towards a bot, smoothly, and only when nothing is in between
- [ ] A radar: everybody around you on a small map
- [ ] Recoil and spread: two different things
- [ ] Physics: speed, gravity, jumping
- [ ] Time: slower, paused, one picture at a time
- [ ] Seen from above: fog, maps and what the other side owns, in a strategy game against the computer
- [ ] How a picture is made: what the game hands to the graphics card, and why something can be drawn through a wall

## Part 7: Taking a program apart

*Afterwards you understand a function nobody explained to you.*

- [ ] A program's file: parts, imports, exports, and what they give away
- [ ] The graph: loops and decisions seen
- [ ] Working out a structure, field by field; comparing two objects
- [ ] C++: classes, inheritance, tables of functions, the names that stay
- [ ] Library code: knowing what not to read
- [ ] C++'s own lists, texts and maps in memory, and how to recognise each
- [ ] Files whose code looks like noise: what packing is, and why the running game shows more than its file
- [ ] A calculation from beginning to end: damage in a real game
- [ ] Compilers: why the code looks odd
- [ ] Two versions of one game: what did the update do?

## Part 8: Cheats that last

*Afterwards you give your cheat to somebody else.*

- [ ] Signatures: finding code by its shape
- [ ] Good and bad signatures; what survives an update
- [ ] Lua: conditions, keys, several things at once
- [ ] Trying it properly: before, during, after, with and without
- [ ] Repairing a cheat an update broke
- [ ] A script that plays: look, decide, act. A helper for a strategy or farming game, alone
- [ ] Your own trainer
- [ ] Handing it in to PMod

## Part 9: Without PCEngine

What PCEngine did for you all along, built by hand. For those who want to write tools of their own. *Afterwards nothing in PCEngine is magic.*

- [ ] Just enough C# and C++: values, pointers, structures
- [ ] A program that reads and writes a number in another one
- [ ] A small scanner; a small finder of signatures
- [ ] Code inside the game: a library that is loaded, and how it leaves again
- [ ] Hooks: at a function's start, in a table of functions, in the import table, by a breakpoint. When to take which
- [ ] Your own marks over a game
- [ ] A small debugger: attach, stop, look, go on
- [ ] Mod loaders for Unity and Unreal: when a mod is the better cheat
- [ ] What a game says to its server, watched between two programs on your own computer

## Part 10: The other side

How games defend themselves, learned the way locks are learned: on locks made for it. The practice game has a **guard**, a small anti-cheat of our own in layers, with its source beside it. Each lesson shows one layer from the inside, lets you get past it, and then asks how the defender would answer. After that come programs others wrote to be broken. *Afterwards you know what a protection can and can't do.*

- [ ] Why cheating online harms people, and what happens to those who do
- [ ] A server that decides: why some numbers can't be changed at all
- [ ] The guard, first layer: doubled and scrambled numbers. Who writes the copy?
- [ ] Second: checksums over its own code. Find what reads the code, and what it does with the answer
- [ ] Third: it notices a debugger. The flags Windows keeps, and who asks for them
- [ ] Fourth: time. Why stopping gives you away
- [ ] Fifth: foreign code. What a list of loaded files shows, and what it doesn't
- [ ] All layers at once, and one that watches the others
- [ ] Now defend: change the guard's source so that your own cheat is noticed
- [ ] Programs made to be broken: open crackmes, by yourself
- [ ] What today's anti-cheats look at, and why PCEngine keeps out of the games that have one

The guard and such programs are the only targets. There is nothing here against the protection of a real game, old or new: what works on an old version is often still in use somewhere, and other people play there.

## Part 11: Your own research

- [ ] Any game you have, with checks that know nothing about it
- [ ] An engine nobody has written a reader for: finding out how it keeps its names
- [ ] Writing down what you found so that others can use it

## Part 12: Other worlds

The same ideas where games are built differently. Each stands alone. *Afterwards a strange kind of game doesn't stop you.*

- [ ] Games in the browser: reading and changing their JavaScript, functions of your own around theirs
- [ ] WebAssembly: memory in one block, and searching it
- [ ] Java games: classes with names, and an agent that changes them
- [ ] Old games: fixed addresses, no names, 16 and 32 bit, reading them as history
- [ ] Emulators: a console's memory inside another program's
- [ ] Python and Frida: quick experiments from outside
- [ ] Linux and Steam Deck: Windows games under Proton, and what is different
- [ ] Phones: how an Android game is packed, seen in an emulator with a game of your own
- [ ] Where to go from here: security, analysing malware, protections that translate code, finding errors in programs. What each is, and the best free courses for it

## Where each subject is taught

| Subject | Part |
|---|---|
| Searching: exact, unknown, decimals, texts; copies; tables of cheats | 1, 2 |
| Hex and binary, whole numbers and decimals, texts, structures, memory of a program | 2 |
| Pointers, chains, pointer search, lists, dictionaries | 1, 2 |
| Position, speed, view angles | 6 |
| Assembler, calls and conventions, stack, floating point registers | 4 |
| Debugger, breakpoints of every kind, traces | 4, 7, 9 |
| Injected code, endless health, one-hit kills, multipliers, shared code | 5 |
| Working out classes, C++ tables of functions and type names, containers | 7 |
| Reading a program at rest: file format, graph, pseudocode, comparing versions | 7 |
| Signatures, repairing after updates | 8 |
| Unity (Mono and IL2CPP), Unreal, Godot, .NET, Lua, JavaScript | 3 |
| Camera, world to screen, marks, radar, turning to a point, visibility, recoil | 6 |
| Drawing, hooks into the graphics | 6, 9 |
| Own programs: from outside, from inside, loaders, hooks, overlay, scanner, debugger | 9 |
| Saves and data files, checksums | 2, 7 |
| Scripts that play, input, macros | 8 |
| Networks: what is sent, who decides | 9, 10 |
| Protections: scrambling, checksums, debugger checks, timing, packing | 2, 7, 10 |
| Browser, Java, old games, consoles, phones, Linux, Python | 12 |

Not taught: getting past the protection of a real game, hiding from it, cheats against other people, selling cheats.

## Building order

First the page itself: parts and order, hints, questions, search, progress, notes, skip. Then parts 1 and 2 complete, part 3 for Unity and Unreal, parts 4 and 5. Those are what most cheats need: every trainer writes fields, 84 of 87 files go through lists, 76 call functions, 46 bring code of their own.
