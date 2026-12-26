# PMod as a yardstick

[PMod](https://github.com/itay2405/PMod) is a finished collection of trainers. It tells what cheats people really want in real games, and what it takes to make them. This table says what PCEngine is **proven** to do with the same games. It is written by `tools/matrix.py`; what was tried by hand stands in `tools/matrix.txt`.

**90 games, 2927 cheats in PMod.**

| Proof | Meaning | Games |
|---|---|--:|
| cheat made | from a number the player sees to a switch, its effect seen in the running game | 4 |
| effects seen | cheats PCEngine offered were switched on and did what they say | 3 |
| switched | offered cheats went on and off in the running game: nothing broke, saves unchanged. Whether each did what it says wasn't looked at | 5 |
| read live | classes and objects of the running game | 3 |
| names only | PCEngine's offers were compared with the trainer over the game's own list of names. No game ran | 36 |
| nothing yet | the reader for its engine may exist, but nothing was measured with this game | 39 |

**Offered** says for how many of a trainer's cheats PCEngine offers one by itself that touches the same field or function: 1033 of 1225 in 49 games (84%). Three warnings: it compares names, not effects; the rules were written with these games in view, and the last honest measure on games nobody had looked at was 61%; and it leaves out cheats whose names couldn't be read from the trainer's source, so the numbers are smaller than PMod's own.

## By engine

| Engine | Games | Cheats in PMod | Proven live | Offered |
|---|--:|--:|--:|--:|
| Unity Mono | 33 | 877 | 7 | 87% in 27 |
| Unity IL2CPP | 11 | 379 | 3 | 73% in 6 |
| Unreal 4 | 9 | 291 | 1 | 83% in 6 |
| Unreal 5 | 9 | 250 | 1 | 86% in 8 |
| FromSoftware (C++) | 4 | 154 | 1 | – |
| Lua | 4 | 187 | 0 | – |
| .NET | 2 | 72 | 1 | 76% in 1 |
| RE Engine | 2 | 43 | 0 | 95% in 1 |
| TT Games | 2 | 63 | 0 | – |
| Flash player (C++, 32-bit) | 1 | 39 | 0 | – |
| Godot 3 | 1 | 57 | 0 | – |
| Godot 4 | 1 | 35 | 0 | – |
| JavaScript | 1 | 44 | 0 | – |
| Larian, Osiris | 1 | 55 | 1 | – |
| LithTech | 1 | 56 | 0 | – |
| Nicalis (C++, 32-bit) | 1 | 56 | 0 | – |
| PlatinumGames (C++) | 1 | 31 | 0 | – |
| PlatinumGames (C++, 32-bit) | 1 | 33 | 0 | – |
| Proxy Studios (C++, symbols) | 1 | 36 | 0 | – |
| Silk (C++) | 1 | 48 | 0 | – |
| Volition, Lua 5.1 | 1 | 42 | 0 | – |
| cocos2d-x | 1 | 27 | 0 | – |
| id Tech 7 | 1 | 52 | 0 | – |

## Game by game

| Game | Exe | Engine | PMod was tried on | Cheats | Offered | Proof | Remarks |
|---|---|---|---|--:|--:|---|---|
| Slime Rancher | `SlimeRancher` | Unity Mono | 1.4 | 20 | 20 of 20 | cheat made | Make a cheat, and found again by name after a restart of the game. `tools/live.py slimerancher`: 30 offered cheats checked, 12 seen working, 30 went back |
| Palworld | `Palworld-Win64-Shipping` | Unreal 5 | 1.1.0.106683 | 41 | 38 of 42 | cheat made | Make a cheat, in a new world. Crashed once through PCEngine, fixed |
| Megabonk | `Megabonk` | Unity IL2CPP | 6000.0 | 51 | 15 of 24 | cheat made | Make a cheat from the number to the switch; stats ×2: damage 1 → 2, most health 131 → 262, and back. One switch refused: other functions share it. `tools/live.py megabonk`: 28 offered cheats checked, 6 seen working, 28 went backs code |
| Lies of P | `LOP-Win64-Shipping` | Unreal 4 | 1.8.0.0 | 27 | 12 of 23 | cheat made | Make a cheat, also after a restart. No, half and 3× damage, full health, speed, frozen enemies; Blueprints read and changed |
| Cuphead | `Cuphead` | Unity Mono | 1.3.4 | 22 | 17 of 22 | effects seen | No damage, health, super meter, free EX, speed, 5× coins |
| Baldur's Gate 3 | `bg3` | Larian, Osiris | 4.1.1.3622274 | 55 | – | effects seen | Rules read back as script and changed, functions of the story called |
| Elden Ring | `eldenring` | FromSoftware (C++) | 2.7.2.0 | 40 | – | effects seen | Offline without its anti-cheat: classes by RTTI, names from known.txt |
| Another Crab's Treasure | `AnotherCrabsTreasure` | Unity Mono | 1.2 | 23 | 17 of 17 | switched |  |
| PEAK | `PEAK` | Unity Mono | 3.2.0 | 25 | 11 of 11 | switched | Alone, not in a lobby |
| Plague Inc: Evolved | `PlagueIncEvolved` | Unity Mono | 6000 | 20 | 18 of 20 | switched | Crashed once through PCEngine, fixed |
| R.E.P.O. | `REPO` | Unity Mono | 1.0 | 23 | 9 of 10 | switched | Alone, not in a lobby |
| Death Must Die | `Death Must Die` | Unity Mono | 2022.3 | 32 | 9 of 17 | switched |  |
| Vampire Survivors | `VampireSurvivors` | Unity IL2CPP | 6000.3.24.31643 | 33 | 13 of 13 | read live | Read during a run; freeze, speed and revivals not tried |
| Blasphemous 2 | `Blasphemous 2` | Unity IL2CPP | 1.2 | 21 | 13 of 16 | read live |  |
| Terraria | `Terraria` | .NET | 1.4.6.2 | 36 | 25 of 33 | read live | 17,700 classes, their living objects counted |
| Blasphemous | `Blasphemous` | Unity Mono | 4.0 | 24 | 20 of 20 | names only |  |
| Car Mechanic Simulator 2018 | `cms2018` | Unity Mono | 1.6 | 20 | 19 of 19 | names only |  |
| Deep Rock Galactic | `FSD-Win64-Shipping` | Unreal 4 | 1.40.172636 | 32 | 32 of 32 | names only |  |
| High On Life | `Oregon-Win64-Shipping` | Unreal 4 | Steam 2026-12 | 21 | 20 of 20 | names only |  |
| How to Fish | `How to Fish` | Unity Mono | build 25604825 | 24 | 24 of 24 | names only |  |
| Risk of Rain 2 | `Risk of Rain 2` | Unity Mono | 1.0 | 21 | 21 of 21 | names only |  |
| RV There Yet? | `Ride-Win64-Shipping` | Unreal 5 | 1.5.0 (Steam 2026-12) | 22 | 17 of 17 | names only |  |
| Serpent's Gaze | `NinjaGarden-Win64-Shipping` | Unreal 5 | Early Access 2026-12 | 24 | 17 of 17 | names only |  |
| Subnautica 2 | `Subnautica2-Win64-Shipping` | Unreal 5 | 0.2.0.2 (Steam 2026-12) | 25 | 24 of 24 | names only |  |
| Zomborg | `Zomborg` | Unity Mono | Steam 2026-12 | 21 | 21 of 21 | names only |  |
| Clone Drone in the Danger Zone | `Clone Drone in the Danger Zone` | Unity Mono | 1.6 | 22 | 21 of 22 | names only |  |
| Monster Hunter Rise | `MonsterHunterRise` | RE Engine | 16.0.2.0 (Steam 2026-12) | 22 | 20 of 21 | names only | Read, but functions can't be called: a gap |
| Artisan TD | `Artisan TD` | Unity Mono | 1.0 | 20 | 19 of 20 | names only |  |
| My Friend Pedro | `My Friend Pedro - Blood Bullets Bananas` | Unity Mono | 1.03 | 20 | 19 of 20 | names only |  |
| TerraTech | `TerraTechWin64` | Unity Mono | 1.0 | 22 | 15 of 16 | names only |  |
| Satisfactory | `FactoryGameSteam-Win64-Shipping` | Unreal 5 | 1.2.5.3 (CL 588266) | 31 | 29 of 31 | names only |  |
| Deisim | `Deisim` | Unity Mono | 1.58.570 | 37 | 34 of 37 | names only |  |
| Escape the Backrooms | `Backrooms-Win64-Shipping` | Unreal 5 | 1.6.0 (5424) | 22 | 20 of 22 | names only |  |
| Far Far West | `FarFarWest-Win64-Shipping` | Unreal 5 | 0.4.0.2 (Steam 2026-12) | 21 | 18 of 20 | names only |  |
| Furi | `Furi` | Unity Mono | 1.2 | 20 | 18 of 20 | names only |  |
| Ori and the Blind Forest: Definitive Edition | `oriDE` | Unity Mono |  | 45 | 22 of 25 | names only |  |
| Sifu | `Sifu-Win64-Shipping` | Unreal 4 | Steam build 18739835 | 30 | 20 of 23 | names only |  |
| Code Vein | `CodeVein-Win64-Shipping` | Unreal 4 |  | 39 | 31 of 36 | names only | Engine 4.18, older than any that was tried live |
| Train Valley | `train-valley` | Unity Mono | 1.0 | 20 | 17 of 20 | names only |  |
| Hollow Knight: Silksong | `Hollow Knight Silksong` | Unity Mono | 1.1.33404.0 | 56 | 42 of 50 | names only |  |
| Stick Fight: The Game | `StickFight` | Unity Mono |  | 42 | 35 of 42 | names only |  |
| Bloons TD 6 | `BloonsTD6` | Unity IL2CPP | 58.2 | 28 | 23 of 28 | names only |  |
| BALL x PIT | `BALL x PIT` | Unity IL2CPP | 1.0.308.0 | 67 | 50 of 61 | names only |  |
| Monster Train 2 | `MonsterTrain2` | Unity Mono | 1.0.17771.0 | 52 | 46 of 57 | names only |  |
| House Flipper | `HouseFlipper` | Unity Mono | 1.2 | 20 | 15 of 20 | names only |  |
| Muck | `Muck` | Unity Mono | 1.0 | 20 | 15 of 20 | names only |  |
| ULTRAKILL | `ULTRAKILL` | Unity Mono | 1.0 | 26 | 16 of 22 | names only |  |
| DRAGON BALL Z: KAKAROT | `AT-Win64-Shipping` | Unreal 4 | 2.30 (Steam 2026-12) | 36 | 10 of 16 | names only |  |
| Scene Investigators | `Scene Investigators` | Unity Mono | 2022.3.9.15351836 | 25 | 16 of 26 | names only |  |
| WUCHANG: Fallen Feathers | `Project_Plague-WinGDK-Shipping` | Unreal 5 | 1.13.2.0 | 44 | 17 of 36 | names only |  |
| Golf With Your Friends | `Golf With Your Friends` | Unity IL2CPP | 2021.3.28.2305625 | 36 | 13 of 31 | names only |  |
| Balatro | `Balatro` | Lua | 1.0.1o-FULL | 44 | – | nothing yet |  |
| Brotato | `Brotato` | Godot 3 | 1.1.15.4 | 57 | – | nothing yet | Reader proven on the practice game |
| Castle Crashers | `castle` | Flash player (C++, 32-bit) | Steam build 24095717 | 39 | – | nothing yet | Its ActionScript isn't read: a gap |
| Cookie Clicker | `Cookie Clicker` | JavaScript | 2.053 (Steam 2026-12), 11.5.0 | 44 | – | nothing yet | Reader proven on eight browsers, not in this game |
| Cult of the Lamb | `Cult Of The Lamb` | Unity Mono | 1.4 | 39 | – | nothing yet |  |
| Dark Souls III | `DarkSoulsIII` | FromSoftware (C++) | 1.15.2 | 45 | – | nothing yet | known.txt, classes by RTTI |
| Deathbulge: Battle of the Bands | `deathbulge` | Unity Mono | 2022.3.62.2463409 | 21 | – | nothing yet |  |
| Desta: The Memories Between | `Desta` | Unity IL2CPP | 1.0 | 20 | – | nothing yet |  |
| Devil May Cry 5 | `DevilMayCry5` | RE Engine | Steam 2026-12 | 21 | – | nothing yet | Read, but functions can't be called: a gap |
| Don't Starve Together | `dontstarve_steam_x64` | Lua | Steam 2026-12 (768999) | 44 | – | nothing yet |  |
| DOOM Eternal | `DOOMEternalx64vk` | id Tech 7 | Steam build of 6.66 Rev 2 and later (campaign) | 52 | – | nothing yet | Settings by name (`setting`), known.txt |
| Dwarven Realms | `ProjectAlpha-Win64-Shipping` | Unreal 5 | ++UE5+Release-5.8-CL-58902052 | 20 | – | nothing yet |  |
| Elden Ring Nightreign | `nightreign` | FromSoftware (C++) | 1.3.3.0 | 30 | – | nothing yet | known.txt, classes by RTTI |
| Gang Beasts | `Gang Beasts` | Unity IL2CPP | 2021.3.33.15620650 | 34 | – | nothing yet |  |
| Geometry Dash | `GeometryDash` | cocos2d-x | Steam 2026-12 | 27 | – | nothing yet | known.txt, for the build PMod names |
| Golf It! | `GolfIt-Win64-Shipping` | Unreal 4 | 1.2.0.3 | 28 | – | nothing yet |  |
| Hades | `Hades` | Lua | 1.38290 | 41 | – | nothing yet |  |
| Hades II | `Hades2` | Lua | 1.143476 | 58 | – | nothing yet |  |
| Halls of Torment | `HallsOfTorment` | Godot 4 | 2025-12-04 | 35 | – | nothing yet | Reader proven on the practice game. This copy starts as administrator, so it wasn't tried |
| Haste | `Haste` | Unity Mono | 1.11.c | 21 | – | nothing yet |  |
| Hollow Knight | `hollow_knight` | Unity Mono | 1.5 | 27 | – | nothing yet |  |
| Just Shapes & Beats | `JSB` | Unity IL2CPP | 2020.3.36.7469419 | 29 | – | nothing yet |  |
| LEGO DC Super-Villains | `LEGO DC Super-villains_DX11` | TT Games | Steam 2026-12 | 37 | – | nothing yet | known.txt; its named list of unlocks isn't read: a gap |
| LEGO Worlds | `LEGO_Worlds_DX11` | TT Games | Steam 2026-12 | 26 | – | nothing yet | known.txt, for the build PMod names |
| METAL GEAR RISING: REVENGEANCE | `METAL GEAR RISING REVENGEANCE` | PlatinumGames (C++, 32-bit) | Steam (Jan 2014) | 33 | – | nothing yet | known.txt |
| Middle-earth: Shadow of Mordor | `ShadowOfMordor` | LithTech | Steam 1.0.1951.29 (December 2020, the last version) | 56 | – | nothing yet | known.txt; its tables of commands and records aren't read: a gap |
| NGU IDLE | `NGUIdle` | Unity Mono | 1.0 | 21 | – | nothing yet |  |
| NINJA GAIDEN 4 | `NINJAGAIDEN4-WinGDK` | PlatinumGames (C++) | 1.0.4.0 | 31 | – | nothing yet | Its services by type name aren't read: a gap |
| Saints Row: The Third Remastered | `SRTTR` | Volition, Lua 5.1 | Steam 2026-12 | 42 | – | nothing yet | known.txt has its table of cheats |
| Schedule I | `Schedule I` | Unity IL2CPP | 0.4 | 27 | – | nothing yet |  |
| Sekiro: Shadows Die Twice | `sekiro` | FromSoftware (C++) | 1.06 | 39 | – | nothing yet | known.txt, classes by RTTI |
| Steelrising | `Steelrising` | Silk (C++) | Steam build of September 2023 (Cagliostro's Secrets) | 48 | – | nothing yet | Its table of properties with names isn't read: a gap |
| The Binding of Isaac: Rebirth | `isaac-ng` | Nicalis (C++, 32-bit) | Repentance 1.7.9b | 56 | – | nothing yet | known.txt, for the build PMod names |
| The First Berserker: Khazan | `BBQ-Win64-Shipping` | Unreal 4 | 2026-12 | 34 | – | nothing yet |  |
| The Forest | `TheForest` | Unity Mono | 1.12 | 26 | – | nothing yet |  |
| tModLoader | `dotnet` | .NET |  | 36 | – | nothing yet |  |
| Tony Hawk's Pro Skater 3 + 4 | `Base-WinGDK-Shipping` | Unreal 4 | 1.2.3.0 | 44 | – | nothing yet |  |
| Warhammer 40,000: Gladius | `Gladius` | Proxy Studios (C++, symbols) | 1.19.3 | 36 | – | nothing yet | known.txt; the exe names its functions, and PCEngine reads those |
| Warhammer Survivors | `WarhammerSurvivors` | Unity IL2CPP |  | 33 | – | nothing yet | Its list of classes is there, not scored by itself: PMod's trainer is Vampire Survivors' |
