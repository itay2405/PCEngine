# In disguise

- **Goal:** You find numbers that aren't kept the way they are shown.
- **Needs:** numbers-with-a-comma, find-where-you-stand
- **Game:** workshop
- **Room:** disguise
- **Minutes:** 12

## Why

What you see on the screen was worked out just before it was drawn. What the makers keep is what is practical for them. Three disguises are so common that you should always try them:

```object
Shown
money | 12.50
fuel | 42 %
time left | 0:59
Kept
money | in cents | 1250
fuel | from 0 to 1 | 0.42
time | when it ends | 81342770
= The same three things, as you see them and as they are kept.
```

**Multiplied.** Money in cents, speed in thousandths. Whole numbers are exact, so many games avoid commas and count in smaller pieces. Look for ten, a hundred or a thousand times as much.

**From 0 to 1.** Bars, volume, chances and percent are nearly always a float between 0 and 1. For 42 % look for something between 0.41 and 0.43.

**A point in time.** This one is mean. Many games don't count seconds down. They note *when* it will be over, and compare it with the clock. The kept number doesn't change at all while you watch the seconds run.

```plot
What you see: 5 4 3 2 1 0
What is kept: 905 905 905 905 905 905
The clock: 900 901 902 903 904 905
= Time left = 905 minus the clock. A search for "went down" throws the right one out in the first round.
```

## Do

1. Money: get 1000.00 or more. G earns a quarter.
2. Fuel: fill the tank to 100 %. F burns some.
3. Time: more than an hour. T gives five more seconds, and that is the only moment when the kept number changes.

## Hints

1. Money shows 12.50. Search 1250 as a whole number. The three stand right beside each other, so once you have the first, open it in [Object](pce:inspect) and look at its neighbours.
2. Fuel: an unknown value that goes down with F, or a float between 0.41 and 0.43. Time: a new unknown search, wait and choose *Didn't change*, press T and choose *Went up*.
3. Keep the money and open it in *Object*. The next four bytes are the fuel: write 1. The four after that are the time, in thousandths of a second: add 4,000,000 to what stands there.

## What happened

You no longer looked for what is shown, but thought about how somebody would have built it. That is most of this craft.

For time there is a rule: a wait that runs down is either a number that goes down, or a point in time that stays. If the first search finds nothing, try the second.

## Question

A buff lasts 30 seconds and shows how many are left. You looked for a value that goes down and found none. What do you look for now?

- [x] One that stays the same while it runs, and goes up when you take a new one → Right: the point in time when it ends.
- [ ] The number 30 → That may exist too, as the length of the buff. But it isn't what is left.
- [ ] Nothing, it is in the graphics card → What the game decides with is in memory.

A shop shows 19.99. Which search is a good first one?

- [ ] The text "19.99" → That finds what was drawn.
- [x] The whole number 1999, and the float 19.99 → Yes. *Any number* finds the second, the first you try yourself.
- [ ] Everything between 0 and 1 → That is for bars and percent.
