# Where PCEngine stands

Written 2026-12-26 from the source of PCEngine and of all 90 trainers in [PMod](https://github.com/itay2405/PMod), and from measurements. It is meant to be critical: a statement without evidence says so. The plan that follows from it is in [ROADMAP.md](ROADMAP.md).

## A. What the product is

**Making a cheat in a game PCEngine has never seen should take minutes, for a person who never did it and for an AI, and nothing should be missing for somebody who does it for a living.**

The way is always the same: know the game → find the number → see whose it is → understand the code that changes it → decide there → try it → keep it → find it again after an update. PCEngine is good when that way is short, and when each step says *why* it worked.

Three things follow, and they decide what is built first:

1. **A cheat that was offered isn't a cheat that works.** Today PCEngine offers many and proves few.
2. **People and AIs use the same engine and the same session.** What one finds, the other sees.
3. **Learning is part of the way,** not a page beside it.

## B. The program itself

80,000 lines of C# and XAML, about 9,000 of them tests.

| Strong | Evidence |
|---|---|
| Core and engine readers (45,000 lines, 95 files) don't know the window | none of those files names `Session`, `MainWindow` or WPF |
| Fast | a Unity game with 14,349 classes: attached in 2 s, its whole memory searched in 1.5 s, all cheats listed in 2.5 s (Megabonk, 580 MB) |
| Everything goes back | code changes are kept in a file as well, and repaired when you attach again after a crash; tested |
| One set of tools | the window, Lua and AIs call the same functions, so features can be tested as text |
| Tested against known answers | 76 test runs in 32 and 64 bit and through the real window |

| Weak | Why it matters | What to do |
|---|---|---|
| **No proof after switching a cheat on.** Nothing checks whether the number stays or the function is still called | people don't know whether it was the cheat or luck, AIs guess | M1 |
| Most live tests were made by hand, from scripts that aren't in the repository | nobody else can repeat them, and only 15 of 90 benchmark games were ever opened | M1 |
| The rules that offer cheats were written with the benchmark in view: 84% there, 61% on games nobody had looked at | the high number flatters | measure on new games only |
| 110 places swallow an exception without a word | a real fault can look like "nothing found" | go through them, log what isn't expected (T-44) |
| 1,267 lines are longer than 240 characters | hard to review, for people and AIs | split where one works anyway (T-41) |
| One assembly, one namespace: the good boundary between core and window is a habit, not a rule | one careless line breaks it | a test that fails when `Core` or `Engines` names the window (T-45) |
| No way to add an engine or a panel from outside | everything has to be merged here | later, once `IEngine` has been stable for a while |
| Automatic tests at GitHub cover plain C++ and Unreal's practice program, not Unity, .NET, Godot, Lua or JavaScript | a change can break an engine unseen | T-40 |

**Verdict:** the foundation carries. Nothing needs rewriting. What is missing is proof, memory between sessions, and guidance.

## C. PMod's games

The whole table is in [COMPATIBILITY.md](COMPATIBILITY.md). In short:

- **4 games:** a cheat made from the number on the screen, and its effect seen. **3 more:** offered cheats whose effect was seen. **5 more:** switched on and off without harm. **3 more:** read while running. **36:** only names were compared. **39:** nothing measured.
- By engine, Unity and Unreal (62 of 90 games) are where PCEngine is strong. FromSoftware, id Tech, LEGO and other C++ games depend on facts brought along in `known.txt`.
- Four trainers use something PCEngine can't read at all: Castle Crashers (ActionScript), Steelrising (a table of named properties), Shadow of Mordor (the developers' console commands), NINJA GAIDEN 4 (services by type name). In two more, Devil May Cry 5 and Monster Hunter Rise, functions can't be called.

What the 90 trainers are made of tells what PCEngine has to make easy:

| In how many of the 87 source files | What | PCEngine today |
|--:|---|---|
| 87 | write a field | `hold`, `limit`, `gain`, `times`, `add` |
| 84 | go through lists and dictionaries | read and written by name |
| 76 | call the game's own functions | `act`, `keep`, `mode`; not in RE Engine |
| 56 | do that on the game's main thread | by itself |
| 46 | bytes or code of their own | `patch`, `steer`, `always`, scripts |
| 29 | places: teleport, saved position | `spot`, `back`, `fly` |
| 26 | find all objects of a class | by itself |
| 25 | make sure nobody else is in the game | **missing:** PCEngine warns, but a cheat has no "only while alone" |

(Counted by searching the sources for the helpers' names, so the numbers are close, not exact.)

The 192 cheats PCEngine doesn't offer fall into few groups: **give me this thing** (items, buffs, cards), **a stat inside a list or a buff system** (Unreal games with their own stat components), **go to a place in the level**, and **numbers of an engine's physics body** (size, bounce, gravity of one object).

## D. Engines

*Live* means a real game, not a practice program.

| Engine | Found by itself | Listed | Changed | Doesn't work | Tried on |
|---|:-:|---|---|---|---|
| Unity Mono | ✓ | classes, fields, functions, objects | fields, functions, calls, method code | games with renamed members show the renamed names | live: 7 games |
| Unity IL2CPP | ✓ | the same | the same; functions that share code are refused | runtimes with encrypted metadata | live: 3 games; 17 installed runtimes compared |
| Unreal 4 and 5 | ✓ | classes, fields, functions, objects, Blueprints as text | the same, Blueprints in place | functions written in C++ have names but no source; GameplayAbilities stats need their list opened | live: 2 games |
| Godot 3 and 4 | ✓ | scene, scripts as text | fields, scripts, calls | scripts in C# weren't tried | practice games only |
| .NET Framework, .NET | ✓ | classes, fields, functions | fields, functions, calls | no calls in single-file programs | live: Terraria read |
| Lua 5.1–5.5, LuaJIT | ✓ | tables, functions, source | all of it | LuaJIT built in without names: read only; compiled scripts: no text | practice programs; Cyberpunk through REDengine |
| JavaScript | ✓ | classes, objects, source | all of it | only the main frame | eight browsers, no real game |
| RE Engine | ✓ | classes, fields, objects | fields | **functions can't be called** | names of one game |
| REDengine 4 | ✓ | classes, scripts, game data | all of it | only Cyberpunk 2077 | live |
| Larian (Osiris) | ✓ | rules, databases | numbers, texts, calls | rules can't be added | live: Baldur's Gate 3 |
| id Tech 7 | ✓ | settings by name | settings | one engine version | a practice list |
| Other C++ | ✓ | classes by RTTI | numbers by behaviour, code | fields have no names | live: AssaultCube, Elden Ring |
| GameMaker, Source, Flash | – | | | not read; they work as plain C++ | |

## E. PCEngine for AIs

43 tools over MCP and a command line. What an AI does shows up in the open window. That is a good base, but the vision asks for more:

| Asked for | Today |
|---|---|
| Tools for whole tasks | the tools are steps. *"I want endless health"* takes an AI 5 to 15 calls and knowledge of the order |
| Structured results | only text. Short and readable, but an AI has to pick addresses out of sentences |
| Typed errors | `isError` and a sentence. No kind of error, so "game closed" and "wrong name" look alike |
| Evidence and confidence | guesses are called guesses in words; nothing measures |
| State of the investigation | kept values, names and notes are saved per game, but nobody says what was tried and failed |
| Long work with progress, and stopping it | neither. One request at a time: while a search runs, even `ping` waits |
| Go back to a point | the last write, one change, or everything. No named point in between |
| Consent before consequences | the warning about online games has to be confirmed; everything else is allowed |

## F. Learning

65 lessons with pictures, hints, questions and a task each, which PCEngine checks in the running program; parts 1 to 5 are complete. Part 3 goes through every engine in free, real games, and each of its tasks was done once by following its last hint. What is missing: most of the world in three dimensions, taking whole programs apart, and one's own tools. No person who is new to this has played it yet. The plan is [COURSE.md](COURSE.md).

## G. Compared with others

From their documentation and use, not from a benchmark. ● good, ◐ partly, ○ missing.

| | PCEngine | Cheat Engine | IDA | Ghidra | Cutter | x64dbg |
|---|:-:|:-:|:-:|:-:|:-:|:-:|
| Find a value by searching | ● | ● | ○ | ○ | ○ | ◐ |
| Pointer paths | ● | ● | ○ | ○ | ○ | ○ |
| Unity classes by name, live | ● | ● | ◐ plugins | ◐ scripts | ○ | ○ |
| Unreal, Godot, Lua, JavaScript, RE Engine, live | ● | ◐ others' scripts | ◐ plugins | ◐ scripts | ○ | ○ |
| A cheat without writing code | ● | ◐ freeze | ○ | ○ | ○ | ○ |
| You and enemies told apart by itself | ◐ | ○ by hand | ○ | ○ | ○ | ○ |
| Script language | ● Lua | ● Lua, assembler, C | ● | ● | ● | ● |
| Pseudocode | ◐ | ○ | ● | ● | ● | ◐ plugin |
| Processors | x86, x64 | x86, x64, ARM | dozens | dozens | many | x86, x64 |
| Types and libraries known | ◐ | ○ | ● | ● | ◐ | ◐ |
| Debugger | ● | ● also in the kernel | ● many targets | ◐ | ◐ | ● |
| Long recordings of what ran | ○ | ◐ | ● | ◐ | ○ | ● |
| Comparing two versions | ● | ○ | ◐ plugins | ● | ◐ | ○ |
| A trainer as its own file | ○ | ● | ○ | ○ | ○ | ○ |
| Plugins | ○ | ● | ● | ● | ● | ● |
| Used by an AI | ● built in | ◐ others' work | ◐ others' work | ◐ others' work | ◐ | ◐ others' work |
| Lessons that check themselves | ● | ◐ a tutorial program | ○ | ○ | ○ | ○ |
| Years of use, community, ready tables | ○ | ● | ● | ● | ◐ | ● |

**So:** for the way from a game to a cheat PCEngine has the most in one place. For reading a program that isn't a game, IDA and Ghidra are far ahead and stay so. Cheat Engine has twenty years of use, its community and trainers as files. The quality of PCEngine's pseudocode was never measured against theirs.

## I. The five improvements that matter most

Sorted by what they give people, against what they cost and risk.

1. **Proof.** Every cheat can be checked: PCEngine watches what it touches, switches it on, says what changed, switches it off, and says whether all is as before. In the window as a sign on the cheat, for AIs as evidence, for us as a table that fills itself. *(M1)*
2. **From a wish to a cheat.** *"Endless health"* in one box or one call: candidates with reasons, tried one after the other, the first proven one kept. *(M2)*
3. **An interface AIs can rely on.** Structured results, kinds of errors, progress, stopping, named points to go back to. *(M2)*
4. **A memory for each game.** What is known, what was seen, what was guessed and what failed, tied to the version, shown when you attach, and shareable as a file. *(M3)*
5. **The course.** From zero to an own trainer, with order, hints, questions and real games in every engine. *(M4)*
