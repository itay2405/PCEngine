# Design

What PCEngine is, for whom, and why it is built this way. How the parts work is in [ARCHITECTURE.md](ARCHITECTURE.md); what comes next is in [ROADMAP.md](ROADMAP.md).

## The project in short

**Game Memory Laboratory:** a desktop program for exploring how games use memory. It finds values, shows the objects they belong to, reads and changes the code that uses them, and explains what it shows. It is a memory scanner, a debugger and a reverse-engineering tool in one, made for one kind of program: video games.

**The question every change is judged by:** *can a newcomer make a cheat in a game PCEngine has never seen, fast?* Ready cheats, engine readers and names are there to serve that. They are nice; they aren't the point.

## Who it is for

| | Wants | Gets |
|---|---|---|
| **A player** who never saw memory | infinite health, tonight | *Make a cheat*: three steps in plain words |
| **A tinkerer** who knows Cheat Engine | to stop writing the same scripts again | names from the engine, one-line cheats, code that is found again after an update |
| **A reverse engineer** | to understand how a game does something | graph, pseudocode, references, scripts read back, comparison of versions |
| **An AI** | the same without looking at pictures | more than 40 tools that answer in short text |

Low floor, very high ceiling: the first cheat needs no knowledge, and nothing is hidden from those who have it.

## Principles

1. **Any game, not known games.** What only works in one game belongs in `known.txt`, not in the code. A rule that helps ten games nobody looked at is worth more than a perfect one for a famous game.
2. **Say what it is, and say when it's a guess.** Every list is sorted best first, and guesses are called guesses. A dead end is never silent: the page says what happened and offers the next thing to try.
3. **Everything goes back.** Nothing is changed in a way that can't be undone: not by switching off, not by closing, not by a crash.
4. **Warn, don't block.** The person decides what to do with their own computer. PCEngine says clearly that online games can ban, and it contains nothing to hide from an anti-cheat.
5. **One desk.** Panels dock side by side and follow one shared cursor. Switching pages to see two things that belong together is a design mistake.
6. **Private.** Nothing about the user or their games leaves the computer. The only connection is the update check at GitHub.
7. **Proven, not believed.** A feature is done when it was tested against known answers, and an engine when it was tried in a real game.

## Decisions, and why

| Decision | Why | What it costs |
|---|---|---|
| **A program beside the game**, not a file loaded into it | One PCEngine for every game, engine and bitness. A mistake crashes PCEngine, not the game. | Reading is slower than from inside, so it reads in large blocks and on many threads. |
| **Windows' own functions, no driver** | No admin rights, no risk to the system, nothing that looks like malware. | Games protected by an anti-cheat driver can't be opened. That is intended. |
| **Ask the engine for its names** | Names are what makes memory readable. Unity, Unreal, Godot and others carry them along. | One reader per engine, each a small project. |
| **A cheat sits in the game's code** (`steer`), not in a loop that writes the number | No flicker, no missed hit. The code knows whose number it is, so enemies can be treated differently. | It has to understand the instructions it stands on. When it can't, holding the number is the fallback. |
| **A cheat is one line of Lua** | It can be read, changed, shared and learned from. The button and the expert's script are the same thing. | |
| **Ways by names** (`@/root/Main/Player.health`) before pointer paths | They say what they mean and survive updates that move everything. | Only where the engine keeps names; pointer paths stay for the rest. |
| **C# and WPF** | One language from the window to the machine code, strong libraries for x86 and docking, fast enough with blocks and threads. | Windows only. |
| **One exe with everything inside** | Download, run, done. | About 70 MB. |
| **The same tools for people and AIs** | Whatever an AI does appears in the window, and every feature is testable as text. | Each feature needs a tool as well as a button. |
| **Studied, not copied** | Cheat Engine, PINCE, Cutter and x64dbg have licences that don't fit MIT. Their ideas are free, their code isn't. | |

## The interface

- **A panel is easy to find:** a labelled bar on the left, the *View* menu, the command palette (Ctrl+P), and links from where you need it.
- **Buttons look like buttons.** A filled one is the next step; there is one of it. Icons fill their space, and an icon stands beside a word unless everyone knows it.
- **Words before terms.** *Never goes down*, not *freeze*. A term is explained where it first appears; longer help waits behind a **?**.
- **Compact, not cramped.** Rows are low because people read a lot of them; text sizes and fonts are the user's to choose.
- **Colour has a meaning:** red accent for the next step, one colour for each kind of data. Themes are mixed from a few real colours (`Skin.cs`), so contrast stays right in all of them.
- **Keyboard for everything,** and every key can be changed.

## Not planned

- Getting around the anti-cheat of a real game, or cheats for games against other people. (The course has a guard of its own, made to be beaten.)
- Drivers, or anything that needs admin rights to work.
- Collecting usage data.
- Being a general disassembler for every processor. IDA and Ghidra do that well.

## How we know it is good

- **Self-tests with known answers:** small practice programs whose memory and code are known exactly, in 32 and 64 bit.
- **Walks through the real window,** off screen: they press the buttons a person would press, read what the page says, and find text that is cut off.
- **An exam:** what a set of finished trainers for 80 games changes is compared with what PCEngine offers from the class names alone. On 2026-12-26 its offers touched 83.5% of those members (1,023 of 1,225). Those games were used to write the rules, so the number says little about unseen games; the last honest measure of those was 60.6%.
- **Real games.** *Make a cheat* was proven from the first number to a working switch in AssaultCube (C++), Megabonk (Unity IL2CPP), Slime Rancher (Unity Mono) and Lies of P (Unreal), the last one also after a full restart.
