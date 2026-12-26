# Find your health

- **Goal:** You find the place in memory where a game keeps a number you can see.
- **Game:** practice
- **Minutes:** 5

## Why

While a game runs, everything it knows is in the computer's memory: your health, your gold, where you stand, how the level looks. Memory is one very long row of boxes. Each box has a number of its own, its **address**, the way houses in a street have one.

Your health is in one of those boxes. The game knows which, and you don't. But you can ask a question that only the right box answers correctly, again and again.

```plot
Your health: 100 100 92 92 81 81!
Some other 100: 100 100 100 100 100 100!
Another one: 100 100 92 92 92 92!
= In the beginning all three are 100. After the first hit, one is out. After the second, only one place still does what your health does.
```

First you ask: which boxes hold 100? Thousands may. Then you let the game change the number, and ask those same boxes: which of you hold 92 now? Most don't. Two or three rounds are usually enough.

## Do

1. The game at the bottom left says *Health* and a number. Open [Search](pce:search), type that number, and press *Search*.
2. Click into the game and press H: something hits you. Type the new number and search again.
3. When only a few are left, right-click the one that shows your health and choose *Keep this value*.

## Hints

1. The number must be the one you see right now. Hit once more? Then search for the new number, not for the one before.
2. If nothing is left, a number was mistyped. Press *New search* and begin again: it costs seconds.
3. Search 100. Press H in the game once. Search the number that is shown now. Press H again, and search again. One place is left: right-click it, *Keep this value*.

## What happened

You never had to know where the health is. You only had to know how it **behaves**, and that is true for nearly everything in this course.

It fails when the game shows something else than it keeps: 92 on the screen may be 91.6 in memory. PCEngine's *Any number* looks for those too. And some games keep a number in disguise; that has [a lesson of its own](lesson:a-number-that-hides).

## Question

After the first search 4,000 places are left, after the second still 300. What is the best thing to do?

- [ ] Search the same number once more → Nothing changed in between, so nearly all 300 would still answer yes. Only a change tells them apart.
- [x] Let the number change in the game, then search the new one → Right. Every change is a question that wrong places answer wrongly.
- [ ] Change all 300 and see what happens → That may well crash the game. 299 of them are something else.

## On your own

Take any game that you play alone and that shows a number: money, wood, points. Find it the same way. Don't change it yet.
