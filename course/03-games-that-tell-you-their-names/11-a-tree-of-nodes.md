# A tree of nodes

- **Goal:** You walk through a Godot game as if through folders, and win a fight that you couldn't lose any more.
- **Needs:** health-by-its-name
- **Game:** rpgdemo
- **Minutes:** 20

## Why

**Godot** is the third big engine. It is free and open, and more and more small games are made with it. It has an idea that makes things easy for you: *everything is a tree*.

```chain
root > Game > Combat > Combatants > Player > !Health
root > Game > Exploration > Grid > !Player
= Each step is a node. A node has a name, can do something, and can have others below it.
```

Each thing in the game is a **node**, and hangs below another. The hero is a node, below it hang its picture, its shape, its health. The makers build this tree in the editor, and it is still there while you play. You can ask for a node by its way, as you do for a file: `/root/Game/Exploration/Grid/Player`.

And there is a second one. Most Godot games are written in a language of its own, **GDScript**. It isn't turned into machine code. So the functions of the game can be read, often word by word, and even changed while it runs.

To try this you need a Godot game. The makers of Godot offer small finished ones to learn from. One is a tiny role-playing game: walk around, meet somebody, fight in turns.

## Do

1. Get Godot from https://godotengine.org (the normal version, not .NET), and the demo projects from https://github.com/godotengine/godot-demo-projects. Unpack both.
2. Start Godot, choose *Import*, and take the project in the folder `2d/role_playing_game`. Press F5: the game runs in its own window. Open it [here](pce:games). It has the name of your Godot.
3. Look at the class `health` in [Classes](pce:classes). What does somebody have who can be hurt?
4. Walk to the other figure and begin the fight. Now make sure that you can't lose: your life stays full, that of the other doesn't. Let the cheat run while you fight.

## Hints

1. The editor and the game are two programs of the same name. The game is the one that was started last. If you see classes such as *Grid* and *Combatant*, it is the right one.
2. In a fight there are two objects of `health`: *Find live objects* shows both. One has 10 at most, the other 7. Which one are you?
3. In *Classes*, open the live object of `health` in which `max_life` is 10. In *Object*, right-click `life`, keep it, and in [Values](pce:values) hold it at 10. Then fight.

## What happened

You held one number of one node. The other one is still built from the same class, and can still lose.

In [Cheats](pce:cheats) PCEngine offers more for this game, for example one line that holds the life of *everybody* at its most. Now you know why that would be a bad idea here: the fight would never end.

Look at `take_damage` too, by right-clicking it in *Classes*, *Read its code*. That isn't a translation of machine code: it is what somebody typed, with the names they chose.

> When a Godot game is sold, its scripts lie packed in a `.pck` beside the game or inside the `.exe`. Newer versions store them in a shortened form. PCEngine reads both.

## Question

What does `/root/Game/Exploration/Grid/Player` tell you?

- [ ] Where the file of the player lies → It looks like that, but this tree is in memory, not on the disk.
- [x] Which node hangs below which → Yes. The player hangs on the grid, the grid on the exploration, and so on up to the root.
- [ ] The class of the player → The class is on another sheet: the node *Player* here is a *Pawn*.

Why can the code of this game be read so well?

- [x] It is kept as text, or nearly so → Right. Machine code is only what runs it.
- [ ] Because the demo is free → Bought ones are kept the same way.
- [ ] PCEngine guesses the names → They come from the game.

## On your own

Change `take_damage` so that whoever is hurt loses three times as much. Right-click it, read its code, change the line, and apply it. The next hit counts. Then put it back.
