# Make it a cheat

- **Goal:** You turn a number into a switch that you can turn on tomorrow, too.
- **Needs:** find-your-health
- **Game:** practice
- **Minutes:** 6

## Why

A number doesn't change by itself. Somewhere in the game there is a piece of code, a line of its program, that says: take the gold, add what was earned, write it back. There is often just one such place.

Whoever sits at that place decides. A cheat there can say: whatever is earned, count it five times. Whatever is lost, count it not at all. No number has to be written back again and again, and there is no moment in between.

```chain
You find gold > the game's code adds 10 > Gold = 260
= Without a cheat.
---
You find gold > !the cheat makes 50 out of 10 > Gold = 300
= With one: it sits in the code, before the number is written.
```

## Do

1. Open [Make a cheat](pce:make) and find *Gold*: type it, press G in the game, type the new number.
2. Choose *Rises 5× as fast*, then *Watch it change*, and press G in the game once more. Now PCEngine has seen the code.
3. *Switch the cheat on* and press G again. What you earn counts five times.

## Hints

1. *Make a cheat* leads you from step to step. Do only what it asks for next.
2. After *Watch it change* it waits for the game. It can't see the code while nothing happens, so press G in the game.
3. Type your gold, *Find it*. Press G, type the new gold, *Narrow down*. Choose *Rises 5× as fast*. Press *Watch it change*, then G in the game. Press *Switch the cheat on*, then G.

## What happened

PCEngine asked the processor to tell when somebody writes to your gold. You earned some, the processor stopped for a millionth of a second, and showed the instruction. From then on the cheat stands there.

The cheat is now one line in [Cheats](pce:cheats). It finds its place again when the game was closed, because it remembers what the code looks like and not where it was.

> **Is it on, or does it work?** Point at the cheat in *Cheats* and press *Check it*. PCEngine switches it on, watches the game, switches it off, and tells you what it saw.

## Question

Why is a cheat in the code better than a held number for gold that should rise five times as fast?

- [ ] It is faster to type → That isn't it. Holding can't do this at all.
- [x] A held number only knows where it should stay. The code knows how much was earned → Right. At that place the 10 still exists; afterwards there is only the sum.
- [ ] The game can't see it → It could, if it looked. This has nothing to do with hiding.

## On your own

Make one of these in a game of yours: money that is never spent, wood that rises ten times as fast. Then restart the game and switch it on again.
