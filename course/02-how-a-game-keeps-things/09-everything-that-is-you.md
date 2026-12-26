# Everything that is you

- **Goal:** You read the player object of a real game.
- **Needs:** health-in-a-real-game, make-your-weapon-stronger
- **Game:** assaultcube
- **Minutes:** 8

## Why

Your health doesn't stand alone. AssaultCube keeps everything about you in one object that is some thousand bytes long. That is why one find leads to twenty.

You don't have to understand all of it. Much of it is unknown, and stays so. You look for the fields that you need, and leave the rest.

```object
playerent, that is you
4 | where your eyes are | 3 numbers
28 | where your feet are | 3 numbers
34 | which way you look | 187.5
!EC | health | 100
F0 | armour | 0
128 | shots left, a row | one for each weapon
= What people found out about it so far. The offsets are hex.
```

## Do

1. Double-click your health in [Values](pce:values). It stands in an object called *playerent*: that is you.
2. Armour is right behind your health, 4 bytes further on.
3. Type 250 over it, and look at the game. It never gives more than 100 by itself.

## Hints

1. [Object](pce:inspect) opens at the field you came from. Offsets are on the left: health is at EC, so armour is at F0.
2. Two offsets in hex: EC + 4 = F0. After C come D, E, F, and then the next digit goes up.
3. Double-click *Health* in *Values*. Go one line further, to F0. Double-click its value, type 250, Enter.

## What happened

The game showed 250 armour, because it asks this place. Whether 250 is allowed was only checked when you pick armour up. Games check at the moment when something changes in the usual way, and not all the time.

> You now have a way to read a foreign object: change something in the game, and see which line changes. PCEngine marks lines that just changed.

## Question

You are at offset F0 and want the field 10 (hex) further on. What is its offset?

= 100 | 0x100
F0 + 10 = 100. In hex the 16 is carried over, like the ten in the numbers you are used to.

## On your own

Which line changes when you jump? When you duck? When you change your weapon? Give the ones you are sure of a name.
