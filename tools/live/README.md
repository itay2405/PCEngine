# Real games, checked unattended

`python tools/live.py megabonk` starts the game without a window, copies its saves, plays a little by script, lets PCEngine prove its cheats, closes the game and puts the saves back. It ends with the line for `tools/matrix.txt`.

You need Windows, Python 3.10 or newer, the game, and PCEngine in `build/dev`. Results, copies of the saves and what the test wrote are in `build/live/NAME`. If it was cut off, its next start puts the saves back first.

Only games one plays alone. Nothing here starts a game with an anti-cheat, joins others or opens a shop.

## One file for each game

| Word | |
|---|---|
| `game` | its class in PMod, as in `tools/matrix.txt` |
| `folder`, `exe` | its folder in Steam (or a full path), and the program in it |
| `steam` | its number in Steam, so that it doesn't start Steam's own window |
| `args` | how it starts; without it `-batchmode -nographics`, which Unity games understand |
| `saves` | a folder with saves. More than one line is fine. Look carefully: whatever isn't named here isn't protected |
| `registry` | a key where it keeps settings |
| `wait`, `settle` | seconds until its menu is there, and until the level is |
| `start` | Lua that begins a game. Tried again until it goes through |
| `play` | Lua that plays: hits, purchases, shots. It runs while the cheats are checked, because a cheat nobody needs can't show that it works |
| `prove` | one cheat, as a line |
| `find` | a word: the likeliest offered cheats with it are checked, at most `most` |
| `seconds` | how long to wait for the game to come by |
