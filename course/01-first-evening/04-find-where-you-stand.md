# Find where you stand

- **Goal:** You find a number that is shown nowhere, only by how it changes.
- **Needs:** find-your-health
- **Game:** practice
- **Minutes:** 6

## Why

No game writes on the screen: you stand at 143.7. But it has to know it, otherwise it couldn't draw you. So the number exists, and you know something about it: when you go right, it gets bigger. When you go left, it gets smaller. When you stand still, it stays.

That is enough. Instead of "which boxes hold 100", you ask "which boxes went up?".

```plot
Where you stand: 120 126! 132! 126! 126 120!
A clock: 11 12! 13! 14! 15 16!
Your health: 100 100! 100! 100! 100 100!
= Right, right, left, wait, left. Only one of the three goes along with every step.
```

## Do

1. In [Search](pce:search) begin a new search and choose [Position or height](pce:search:Position or height). Start it: PCEngine now remembers all of memory.
2. Press the right arrow in the game, then narrow with *Went up*. Press the left arrow, then *Went down*.
3. Also use standing still: do nothing, and choose *Didn't change*. Keep the value that follows you left and right.

## Hints

1. Click into the game before you press an arrow, or the arrow goes to PCEngine.
2. *Didn't change* throws out clocks and counters, which are most of what is left after two rounds.
3. New search, *Position or height*, *Search*. Right arrow twice, choose *Went up*, *Narrow*. Left arrow twice, *Went down*, *Narrow*. Wait, *Didn't change*, *Narrow*. Repeat until fewer than ten are left, then keep the one near 120 that goes along.

## What happened

You found an unseen number by asking for changes. The same way finds how high you are, how fast a car is, how hungry you are, how long a potion still lasts, and the bar of a boss that shows no number.

Positions come in threes: left and right, forward and back, up and down, right beside each other. Whoever has one has all three.

## Question

You look for how full an oxygen bar is. It has no number. What do you do first?

- [ ] Search for 100, because it is full → Perhaps it is 100. Or 1, or 255, or 6000. A guess that is wrong loses the right place for good.
- [x] Start with an unknown value, dive for a moment, and ask for what went down → Right. You don't need the number, only which way it goes.
- [ ] Look for the word "oxygen" → That finds the text on the screen, not the amount.

## On your own

Find your height in a 3D game: stand below some stairs, start, go up, *Went up*, go down, *Went down*. Then add 5 to it.
