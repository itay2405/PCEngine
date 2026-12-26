# Fire as fast as you like

- **Goal:** You catch a number that exists only for the blink of an eye.
- **Needs:** health-in-a-real-game, numbers-in-disguise
- **Game:** assaultcube
- **Minutes:** 10

## Why

After a shot your gun waits. That wait is a number that counts down to 0, one for every gun, and gone in a blink. How do you search for something that lasts a tenth of a second?

You stop the game while it runs. *Ctrl+Alt+P* pauses any game, and searching goes on.

```plot
Still to wait: 0 0 120! 90 60 30 0 0
= You shoot, and the game sets it to 120 thousandths of a second. Then it counts down. If you stop right after the shot, it is bigger than 0, and stays so while you search.
```

## Do

1. Don't shoot. In [Search](pce:search), start a new one for a whole number that is exactly 0.
2. Hold the fire button and press *Ctrl+Alt+P*: the game stands still. Search for *Is bigger than* 0. Press the keys again and let go of the button.
3. Now it is 0 again. Repeat both until one that is yours stands at the top.
4. Keep it, make it 0 and press the lock. Then hold the fire button.

## Hints

1. The first search finds millions of zeros. That is all right: the second throws nearly all of them out.
2. Yours stands in the same object as your health. If its place begins like your health's and ends a little further on, it is the right one.
3. Zero: search *Is exactly* 0. Fire and pause: *Is bigger than* 0. Run on, let go: *Is exactly* 0. Twice more each. In *Object*, the waits of the weapons stand from 14C on, four bytes each.

## What happened

You held the wait at 0, and the gun never waits. It is the simplest way to a faster gun, and a gentle one: no code was changed.

Another way is to look for the length of the wait itself, the 120. It belongs to the *kind* of gun and not to you, so every bot with the same gun would fire faster too.

## Question

You want spells without a waiting time. Which search do you begin with, right after the start, without having cast anything?

- [x] Exactly 0, or an unknown value → Yes, nothing is waiting yet. Then cast, stop the game, and ask for bigger.
- [ ] 30, because the spell needs 30 seconds → That may be found too, but it is the length and not what is left.
- [ ] The name of the spell → That leads to its description.
