# Your health in a real game

- **Goal:** You find your health in a game that wasn't made for learning.
- **Needs:** play-against-bots, is-it-the-real-one
- **Game:** assaultcube
- **Minutes:** 6

## Why

It works as in the practice game, only with far more memory: some hundred megabytes instead of a few. The first search finds tens of thousands of places instead of twenty. So you need a few more rounds, and you will meet copies.

Whole numbers that you see on the screen are mostly kept as whole numbers, exactly as they are shown. AssaultCube does that.

## Do

1. In [Search](pce:search), look for the health you see at the bottom left.
2. Let a bot hit you, and search for the new number. If you died, wait until you are back: then it is 100 again.
3. Keep the one that is left. Is there more than one? Change them, and see which one the game believes.

## Hints

1. To get hit calmly, let one bot find you and press Escape after the first hit. The match goes on, so be quick, or pause it with *Ctrl+Alt+P*.
2. *Ctrl+Alt+P* stops any game while PCEngine is attached. Searching goes on. The same keys let it run again.
3. Search 100. Get hit, press *Ctrl+Alt+P*, type your health, search, press the keys again. Three rounds are enough. Keep the place that is left and right-click its name to call it Health.

## What happened

The same question, asked more often. A game ten thousand times as big needs only a few rounds more, because every round throws out nearly everything.

## Question

A first search finds 60,000 places, the second 700, the third 9, the fourth still the same 9. What are they, most likely?

- [ ] Nine players with the same health → They would change at different moments.
- [x] The real number, and copies and records of it → Then test them: change one, and see whether it stays and whether the game believes it.
- [ ] Chance → Nine that went along three times by chance? Hardly.

## On your own

Find the ammunition of your rifle the same way, and the number of grenades.
