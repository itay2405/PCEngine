# Only one of them is you

- **Goal:** You find where you stand in a real game, and move yourself.
- **Needs:** find-where-you-stand, everything-that-is-you, is-it-the-real-one
- **Game:** assaultcube
- **Minutes:** 8

## Why

In a world with three dimensions, three numbers say where you are. Two for the ground, one for the height. They stand right beside each other, mostly as floats.

```draw
arrow 20 30 60 30 x
arrow 20 30 20 4 height
arrow 20 30 4 40 y
!dot 48 14 you
dash 48 14 48 30
dash 48 30 20 30
= Three numbers, one place.
```

And as with coins there are copies: where your eyes are, where your body was a moment ago, where the last picture showed you. Change a copy, and the game puts it straight back.

## Do

1. Open yourself in [Object](pce:inspect). The three decimals at 4 are where you are, but they are the copy: type over one and nothing happens.
2. Walk around and look further down for three that go along with them. The third differs, because it is the height of your feet, not of your eyes.
3. Keep the first of them. Add 10 to it, and you stand somewhere else. If you end up in a wall, take it back.

## Hints

1. Lines that just changed are marked. Stand still, look, walk one step, look again.
2. Look between 20 and 34. The first two are the same as those at 4, the third is a few units smaller.
3. They are at 28, 2C and 30. Right-click the line 28, *Keep this value*. Double-click its value and add 10.

## What happened

The game moves the feet, and works out the eyes from them for every picture. So the feet are real, and the eyes are a copy.

In [Cheats](pce:cheats) you can turn this into something useful: a line that remembers where you stand and another that puts you back there.

## Question

You set your height to 500, and a second later you are dead. What happened?

- [ ] The game noticed the cheat → It doesn't look.
- [x] You were up high, and fell → Yes. The number worked. Hold the height for a moment, or turn off falling damage first.
- [ ] The number was wrong → It was right: you went up.
