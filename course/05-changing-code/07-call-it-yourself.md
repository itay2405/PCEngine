# Call it yourself

- **Goal:** You make a function of the game run when you want, and know on which thread.
- **Needs:** what-a-function-gets
- **Game:** workshop
- **Room:** bell
- **Minutes:** 10

## Why

You want a horse. You could look for the list of your animals and write one into it: its place, its health, its picture, its saddle, everything in the right spot. Or you call the function with which the game itself gives horses. It knows what else belongs to it.

Whoever calls a function has to do what the game does: put the values into the right boxes, make room on the stack, call, and take the answer from `rax`. *Call it…* does that for you.

One thing remains, and it is the reason for most crashes with this: **on which thread?**

A program can do several things at the same time. Each of them is a **thread**: one draws, one plays the music, one loads. They all use the same memory. If two change the same list at the same moment, it breaks.

```chain
!Window thread > keys > the world > drawing > keys > the world > ...
Another > music > music > music
= Nearly everything in a game happens on one thread, one after the other.
---
Window thread > keys > !Give(horse) > the world > drawing
= So your call has to be put in between, on that same thread. Then nothing can come at the same time.
---
Window thread > keys > the world > drawing
A stranger > !Give(horse)
= A call from a new thread may work ten times and crash the eleventh time.
```

PCEngine puts the call on the thread to which the game's window belongs.

## Do

1. Find *Ring* in [Functions](pce:functions), and look at it in [Pseudocode](pce:pseudo). What does it take? What does it ask first?
2. Call it, so that the bell rings three times.

## Hints

1. It takes one number: how often. And it asks Windows on which thread it is running.
2. A right-click in *Functions* offers *Call it…*. PCEngine has read from the code what the function takes, and shows it.
3. *Functions*, type Ring, right-click, *Call it…*, type 3, Enter.

## What happened

You made something happen for which there is no key at all. Games are full of such functions: tests of the makers, rewards that never came, whole menus.

In games that keep their names, [Classes](pce:classes) lists the functions of each class, and calling them works in the same way.

It fails when a function expects something that isn't there: an open shop, a chosen enemy. Read before you call, and save before you try.

## Question

`GiveHorse(player, kind)`. What do you type for `player`?

- [ ] Your name → It wants an object, not a text.
- [x] The address of your player object → Yes, for example what you found with a pointer path.
- [ ] 1 → As an address this leads nowhere, and the game crashes.

Why does the game stand still for a moment if a called function takes long?

- [x] It runs on the thread that also draws → Right. While one thing runs there, nothing else does.
- [ ] PCEngine stops the game for it → It only puts the call in between.
- [ ] The function is broken → It is only slow.
