# Look inside a bot

- **Goal:** You use what you know about yourself for everybody else.
- **Needs:** everything-that-is-you
- **Game:** assaultcube
- **Minutes:** 7

## Why

Bots are built from the same plan as you. What you learned about your own object is true for every one of theirs, at the same distance from the beginning.

The game also has to know who is there. So it keeps a **list**: one pointer behind the other, and a number that says how many. Who has the list, has everybody.

```object
All who are there
how many | 5
0 | you | -> playerent
4 | the first bot | -> botent
8 | the second | -> botent
C | and so on | ...
playerent
EC | health | 100
botent
!EC | health | 64
= A pointer takes four bytes in a 32-bit game, so the entries are 4 apart.
```

## Do

1. Type *botent* in [Classes](pce:classes), pick it, and press *Find live objects*: those are the bots in this match.
2. Double-click one to open it. Your health was at EC, so theirs is too.
3. Keep it, and give it a name.

## Hints

1. A bot is there only while a match runs. If the list is empty, start one.
2. In [Object](pce:inspect), scroll to the offset EC, or press Ctrl+G and type it.
3. *Classes*, type botent, *Find live objects*, double-click the first. At EC, right-click, *Keep this value*, and call it Bot.

## What happened

You read another player's health without searching for it. If you like: write 1 over it, and one shot is enough.

This is the moment where cheats for "the others" become possible: go through the list, leave yourself out, do something with everybody else. PCEngine's [Cheats](pce:cheats) do exactly that when they say *others*.

## Question

In the list there is also yourself. How does a cheat know which one is you?

- [ ] You are always the first → In this game mostly, but nobody promised that.
- [x] The game keeps another pointer that always leads to you, and the cheat compares → Right. In AssaultCube that is `ac_client.exe+18AC00`.
- [ ] By the health → Two can have the same.
