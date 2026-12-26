# Things that belong together

- **Goal:** You find ten numbers through one, because they live in the same object.
- **Needs:** never-run-out, bytes-and-hex
- **Game:** practice
- **Minutes:** 8

## Why

Programmers don't scatter numbers around. Everything about a player belongs into one block: health, the most health, position, name, team. Such a block is an **object** (or a structure). In memory it is simply a row, one field behind the other, always in the same order.

So if you know one field, you know where the others are. How far a field is from the beginning is its **offset**, mostly written in hex.

```object
Player
0 | class | what it is
8 | id | 1
!C | health | 92.0
10 | most health | 100.0
14 | where: x | 120.0
18 | y | 150.0
28 | weapon | -> Rifle
Rifle
0 | class | what it is
8 | ammo | 30
!C | damage | 12
= Your health is at C, 12 bytes behind the beginning. The weapon is an object of its own, and the player only knows where it is.
```

At 28 there is no weapon, only its address. That is a **pointer**, eight bytes long in a 64-bit game. PCEngine shows it with an arrow, and you can follow it.

## Do

1. Double-click your kept health in [Values](pce:values): [Object](pce:inspect) shows the whole player around it.
2. Look for the pointer to *Rifle* and follow it.
3. Type a damage of 50 or more over the old one, then shoot.

## Hints

1. No health in the list any more? [Find it first](lesson:find-your-health).
2. In *Object*, each line has an offset, a value and a type. Pointers have the name of the thing they lead to. Double-click one to go there, and the arrow at the top left leads back.
3. Double-click *Health*, then the line with *Rifle*. In the rifle, damage stands right behind the ammo. Double-click its value, type 60, Enter. Shoot with Space.

## What happened

You never searched for the damage. A search would have been hard, because the game doesn't show it, and it never changes. You went from something that you could find to its neighbour.

That is the best trick of all: **find what is easy, and look around it.**

## Question

Health is at offset C, the most health at 10. The player's object begins at address 5000 (hex). Where is the most health?

= 5010 | 0x5010
Beginning plus offset.

An enemy is built from the same plan. Its object begins at 7000. Where is its health?

= 700C | 0x700C
The offsets are the same for everything that is built from the same plan. Remember this one: it is how cheats for all enemies begin.

## On your own

Keep the health in a game of yours, double-click it, and look around. What changes when you walk, when you shoot, when you change the weapon?
