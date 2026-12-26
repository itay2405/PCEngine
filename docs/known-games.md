# Games known by heart

Many games made in C++ keep names for nothing but their classes, some not even for those. For a few of them PCEngine brings the facts along: which number of which object is what, how to get to you, and which piece of code to change. Then `Cheats` shows names instead of guesses.

They are in [`src/Library/known.txt`](../src/Library/known.txt). Write your own for any game: a text file in the folder `known` beside PCEngine's data (`%LocalAppData%\PCEngine\known`). It is read when you open the game and comes before what PCEngine brings.

    game My Game
    exe mygame
    object Player
    at 48 8B 0D ?? ?? ?? ?? 48 85 C9 74 1F | 3 | 7
    way 1AF8 > 0
    138 int Health
    13C int MaxHealth
    1D3:2 bool GodMode
    cheat Never run out | Items stay | patch("48 8B 43 10 FF C8 89 43 10", "90 90", 4) | The line that counts them down does nothing.

| Word | Meaning |
|---|---|
| `game`, `exe` | its name, and the name of its exe without `.exe`; several are separated by a bar |
| `stamp`, `needs` | which build this is about: the link time in the exe's header (hex), or code it has to have. Leave them out when signatures alone are enough |
| `class` | a class PCEngine finds by its name |
| `object`, `at`, `way` | something found from a place in the game's file: the code that names it, where in that code the address stands, how long the instruction is; then the pointers to follow. `at +1A20` is a fixed place and needs `stamp` or `needs` |
| `switches` | the same without a way: numbers that lie in the game's file itself |
| `138 int Health` | offset in hex, kind (`int`, `float`, `byte`, `bool`, `short`, `long`, `double`), name. A name with another that begins with `Max` is kept full. `1D3:2` is one bit |
| `cheat` | heading, title, the line of Lua, why it works. `{Player}` is the way to that object |

A fact that can't be true, such as more health than the most, takes the names of its class with it. Code that isn't there takes its cheat with it. Elden Ring was tried in the game; the entries below the remark in the file come from PMod, which was tested on those versions.
