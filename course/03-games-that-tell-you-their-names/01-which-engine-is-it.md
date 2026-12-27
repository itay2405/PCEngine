# Which engine is it?

- **Goal:** You see within a minute what a game was built with, and what that tells you.
- **Needs:** what-belongs-to-you
- **Game:** any
- **Minutes:** 10

## Why

Until now you searched for numbers, and nobody told you what they were. "Is this 100 my health?" You had to try.

Most games are not written from nothing. Their makers start with an **engine**: a finished program that draws, plays sounds, loads levels and keeps the objects of the game. The makers only add what is special. *Unity*, *Unreal* and *Godot* are engines.

This is good news for you. To do its work, an engine has to know the objects of the game: what kinds there are, which numbers each kind has, and what they are **called**. In many engines these names are still there while you play. Then you don't search for 100 any more. You read `currentHealth`.

You see the engine from the outside, by the files that lie next to the game:

| What lies in the game's folder | Engine | What it tells you |
|---|---|---|
| `Something_Data` with `Managed` in it, and there `Assembly-CSharp.dll` | Unity (Mono) | All names, and code you can read |
| `GameAssembly.dll`, and `global-metadata.dat` further in | Unity (IL2CPP) | All names, the code only as machine code |
| a folder `Engine`, and an exe that ends in `-Win64-Shipping` | Unreal | Names of classes, values and Blueprints |
| one big `.exe`, often with a `.pck` | Godot | Names, the tree of the scene, often the scripts |
| many small `.dll`, among them `FNA` or `MonoGame` | .NET | All names, and code you can read |
| `love.dll`, `lua51.dll`, or files that end in `.lua` | Lua | Names, often the scripts |
| `nw.dll`, or `resources\app.asar` | a web page (JavaScript) | Names, and the scripts themselves |
| `re_chunk_000.pak` | RE Engine | Names of classes and values |
| none of these | the makers' own engine, mostly in C++ | Sometimes the names of classes. Otherwise parts 1, 2 and 4 of this course |

You don't have to learn the table by heart: PCEngine looks at the game and says it. But you should know what it means.

## Do

1. Open [Games](pce:games). For the games installed on this computer it says the engine in many cases. Look for one that has one.
2. Play alone in it, not online. Start it, and open it here.
3. Wait until PCEngine has read the names. [Classes](pce:classes) then shows the kinds of objects that this game knows.

## Hints

1. What was opened last stands at the top of the window, with the engine beside it. The first time takes a few seconds, in big games up to a minute.
2. The practice game has no engine: it is made to be simple. So this needs another one. Any game from the table will do, a small one as well.
3. If you have none, go on to [the next lesson](lesson:a-dungeon-of-your-own). It says where to get a big one for nothing, and when that is open here, this task is done as well.

## What happened

*Classes* is full of names that somebody typed when the game was made. Nobody meant them for you. They are there because the engine needs them itself: to load a level, it has to find the class "Door" by its name.

Not all names are the game's. Thousands belong to the engine or to things that were bought for it. Look for the ones that sound like this game.

> A name is no proof. Something called `health` may be a leftover of an old idea, and nothing uses it any more. The rule stays: change it, and look whether the game cares.

## Question

In the folder of a game you see `GameAssembly.dll`. Which engine is it?

- [ ] Unreal → That has a folder `Engine`, and an exe that ends in `-Win64-Shipping`.
- [x] Unity → Yes, and this file is the whole code of the game. It is called IL2CPP, more about it later.
- [ ] You can't know from that → You can: only this one makes a file of that name.

Two games were made with the same engine. What is the same in them?

- [ ] The place of the health → Each game has its own classes, and so its own places.
- [x] The way in which objects and names are kept → Right. Whoever can read them in one can read them in all. PCEngine knows these ways.
- [ ] Nothing at all → Then PCEngine would have to be made anew for each game.

## On your own

Look into the folders of three games you have, before you ask PCEngine. In Steam: right-click the game, *Manage*, *Browse local files*.
