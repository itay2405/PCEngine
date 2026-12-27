# What the makers left behind

- **Goal:** You find the switches that the makers built for themselves, and use them.
- **Needs:** health-by-its-name
- **Game:** daggerfall
- **Minutes:** 12

## Why

Imagine you are making a dungeon. You want to see whether the last room works. Do you fight through all the others each time? Of course not. You build yourself a switch: *I can't die*. And one that takes you to the end, and one that gives you gold.

Nearly everybody who makes games does this. When the game is finished, these switches are hidden. Hidden, not taken out: that would be work, and might break something.

So before you write a cheat, ask: **is there one already?** What the makers built works better than most things you make yourself, because it goes the way the game itself goes.

These words are worth looking for:

| Word | What it often is |
|---|---|
| `cheat`, `debug`, `dev`, `test` | switches and whole menus |
| `god`, `invincible`, `invulnerable`, `immortal` | you can't be hurt |
| `console`, `command` | a line in which the makers typed orders |
| `noclip`, `fly`, `ghost` | through walls |
| `unlock`, `give`, `grant`, `add` | gets things |

## Do

1. Look for `console` in [Classes](pce:classes). One of them keeps a list of orders: a *database* of *commands*.
2. Look at its functions. One tells you whether an order exists, one carries it out.
3. The order for "you can't die" is called `tgm`: *toggle god mode*. Check that it exists. Then carry it out, from here.

## Hints

1. The class is `Wenzil.Console.ConsoleCommandsDatabase`. These functions belong to the class itself, not to an object: you needn't say on whom to call them.
2. Right-click `HasCommand`, *Call it…*, and answer with `tgm`. The function says true or false.
3. Right-click `ExecuteCommand`, *Call it…*. It takes two things: the order, and what goes with it. Answer with `tgm;null`. It says "Godmode enabled: True".

## What happened

You didn't change any number, nor any code. You asked the game to do what it can do anyway. It did it in its own way, with everything that belongs to it.

`null` means *nothing*: this order needs nothing to go with it.

This console has about a hundred orders. In the game itself it opens with the key left of 1, under Escape. Now you know that it is there. In other games there is often no key any more, or the window was taken out, and only the functions are left. Then calling them is the only way.

> *Always look here first* is the best advice in this part. Some of the best known cheats are nothing but switches that somebody found.

## Question

You find a field `debugMode`, switch it on, and nothing happens. What is most likely?

- [ ] PCEngine wrote it wrong → You can see in Values that it is on.
- [x] Nothing reads it any more, or only when the game starts → Yes. Ask which code reads it. Nobody? Then it is dead.
- [ ] The game noticed it → Then there would be no point in having such a switch.

## On your own

Look at the other functions of that class, and at what lists the orders. Find one that gives gold, or one that takes you to a place. Then look for `cheat` and `debug` in another game of yours.
