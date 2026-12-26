# Working on PCEngine

Welcome. This is for people; AIs read [AGENTS.md](AGENTS.md) as well. The question behind every change: *can a newcomer make a cheat in a game PCEngine has never seen, fast?*

## Set up

You need Windows 10 or 11, Git, the .NET 8 SDK, and Visual Studio 2022 (or its Build Tools) with *Desktop development with C++*.

```bat
git clone https://github.com/itay2405/PCEngine
cd PCEngine
practice\build.cmd            rem the practice programs, once
bash tools/build.sh           rem the .NET helper and the .NET practice game, once
bash tools/test.sh            rem builds PCEngine and tests everything
build\dev\PCEngine.exe        rem your PCEngine
```

On another Windows or compiler than the maintainer's, the tests `asm`, `analysis` and `file` may fail before you changed anything: they take apart your own Windows files ([T-43](docs/ROADMAP.md#working-together)).

If `bash` isn't found, use the *Git Bash* window. To keep your own installed PCEngine's saved games apart, start yours with `--data some\folder`.

## One change, from start to end

1. **Take a task** from the [roadmap](docs/ROADMAP.md) or the [issues](https://github.com/itay2405/PCEngine/issues). Write *"I'm on this"* in its issue, or open one. That is how two people, or two AIs, don't build the same thing.
2. **Branch** from the newest `main`: `git switch main && git pull && git switch -c t-04-unity-lists`.
3. **Work small.** One idea per branch; best merged within a day or two.
4. **Before you push:** `bash tools/format.sh`, then `bash tools/test.sh`, or at least the tests of what you touched.
5. **Stay close to `main`:** `git fetch && git rebase origin/main` before every push.
6. **Open a pull request.** Say what a user notices, how you tested it, and what you didn't test. Tick the task off in the roadmap in the same request.
7. Another person looks at it, then it is merged with *Squash and merge*.

Nobody pushes to `main` directly, and nobody force-pushes a branch someone else works on.

**Files many tasks touch** are `AiTools.cs`, `Cheats.cs`, `SelfTest.cs` and `MainWindow.xaml.cs`. Keep changes there small and merge them early. New things go into files of their own.

## How the code is written

- One statement a line, laid out by `tools/format.sh`. Windows line endings for C# and XAML.
- Every type begins with a `<summary>` that says in a plain sentence what it is for. Comments say why, not what.
- Names are plain words: `Owners`, `Ways`, `Steer`. Search before you add a type; many short names are taken.
- Texts for users are plain English a player understands, without unexplained terms, and say what to do next.
- Something new for users also gets a tool for AIs (`AiTools.cs`) and a line in `docs/AI.md`.
- **A check comes with it.** New logic gets a self-test with a known answer, and new steps in the window a place in the walk (`Shots*.cs`). Never weaken a test to make it pass.
- Libraries only when there is no reasonable way without, and with an entry in `THIRD-PARTY-NOTICES.txt`.

## Rules that don't bend

- **No getting around the anti-cheat of a real game, and no cheats against other people.** The course teaches protections on a guard of our own in the practice game. Try online features only on servers of your own or against bots.
- **Never test on a game somebody is playing,** and back up its saves first.
- **Don't copy code** from Cheat Engine, PINCE, Cutter, x64dbg, IDA or Ghidra, and nothing from a game's files goes into this repository.
- **No passwords, keys, names or paths of real people** in code, tests, pictures or commits. GitHub can [hide your mail address](https://github.com/settings/emails) in commits.
- **Every change to a game can be undone,** also after a crash.

## Releases

Made by the maintainer: raise `<Version>` in `src/PCEngine.csproj`, add to `CHANGELOG.md`, run all tests, `bash tools/pack.sh`, test the packed exe, tag `vX.Y.Z` and upload `PCEngine.exe`. Every installed PCEngine updates itself from that release, so nothing half-done goes in.
