# Names in a locked box

- **Goal:** You keep a value by its name in a Unity game whose code was turned into machine code.
- **Needs:** health-by-its-name
- **Game:** any
- **Minutes:** 15

## Why

Look into the folder of a newer Unity game. Often there is no `Assembly-CSharp.dll`, but a `GameAssembly.dll` of a hundred megabytes. The same engine, but a different way of building:

```chain
C# > IL > !Mono: machine code while you play
C# > IL > C++ > !machine code before it is sold
= The makers write C#. IL is a language in between. Below is IL2CPP: "IL to C plus plus".
```

Makers do this because the game runs faster, and because some devices allow nothing else. For whoever wants to understand the game, something is lost and something stays:

| | Mono | IL2CPP |
|---|---|---|
| Names of classes, fields, functions | yes | **yes**, in the file `global-metadata.dat` |
| Where each field lies | yes | yes |
| Code as the makers wrote it | nearly | no, only machine code |
| Where a function lies | somewhere new after each start | always the same distance into `GameAssembly.dll` |

Why did the names stay? Because C# programs may ask about themselves while they run: *do you have a function called Update?* Unity does that all the time. So the names have to come along, in a file of their own: the **metadata**.

So for you hardly anything changes. *Classes* looks the same. Only *Pseudocode* has more to work out.

## Do

1. Open a Unity game that has a `GameAssembly.dll` in its folder, and play alone in it. [Games](pce:games) says *IL2CPP* beside it.
2. Get to where you have something to lose: health, money, ammunition.
3. Find the value by its name in [Classes](pce:classes), and keep it so that it survives a restart.

## Hints

1. Try the words that everybody uses: `player`, `health`, `hp`, `money`, `coin`, `currency`, `ammo`, `stamina`, `inventory`. Often a class has the title of the game or its shortened form in front.
2. Which one is alive? *Find live objects* says how many there are of a class right now. One is good: a player, a manager. None: it is a leftover, or you are in the wrong place of the game.
3. Search for the number you see in [Values](pce:values) instead, as in part 1. Where PCEngine knows the object, it writes the class and the field beside the hit. Then right-click that field in *Classes* and *Keep its value*: its address begins with `@`.

## What happened

You see what an engine is worth: the lesson with Daggerfall and this one are the same work, although the two games were built in different ways.

One thing is new, and it surprises people. Two functions that do exactly the same become **one** in the machine code. Every "always say no" and every "hand out the number at 18" of the whole game, a hundred of them with a hundred names, may be the same few bytes. If you change them for one, you change them for all, and the game goes mad in strange places. That is why PCEngine refuses *Always answer…* there and says how many share the code. Take a bigger function near it instead, or the one that asks.

Some makers want to prevent this. They give the names nonsense words (`a`, `b`, `aa`), or scramble the metadata file and unscramble it when the game starts. The first is called **obfuscation**. It takes away the words, but not the shape: a class with two floats, of which one is never above the other, and a function that takes from the first... you know what that is. Part 7 is about reading code without names.

> Functions lie at a fixed distance in the file. That is why cheats for such games are often written as *GameAssembly.dll+1A2B30*. After an update that number is worthless, the name isn't.

## Question

A game has `GameAssembly.dll`. What can you *not* get back?

- [ ] The names of the functions → They are in the metadata.
- [ ] Where the health lies in the player → That is known as well.
- [x] The C# as it was written → Right. It went through two translations. What you can get is a new text that does the same.

All names in a game are `a`, `b`, `c`. Which way still works?

- [x] Searching for the number you see → Yes. Memory doesn't care about names, and from the number you get to the object, and to the code.
- [ ] None → Then nobody could ever have changed a game without names.
- [ ] Waiting for the makers to give the names back → Kind, but no.

## On your own

If you have a Mono game and an IL2CPP one, open the same kind of function in both, for example one that takes damage, and read it in [Pseudocode](pce:pseudo). What is missing in the second?
