# See what belongs together

- **Goal:** You understand how a game works by watching when its numbers change.
- **Needs:** never-run-out
- **Game:** practice
- **Minutes:** 6

## Why

Numbers that change at the same moment usually come from the same event. If you see *when* they change, you learn how a game works before you have read a line of its code.

```plot
Ammo: 30 29! 28 27 26! 25
Gold: 250 250! 250 250 275! 275
= The second shot that is marked killed something. At the same moment gold went up.
```

[Timeline](pce:time) draws this for everything you have kept. You play, and afterwards you look back.

## Do

1. Keep both *Ammo* and *Gold*.
2. Open *Timeline*, then shoot an enemy until it dies.
3. Every shot is a step down in *Ammo*. Where does the step up in *Gold* fall?

## Hints

1. Space shoots, and hits the first enemy that is still alive. It takes several hits.
2. Both have to be in [Values](pce:values). Then they are in *Timeline* too, without doing anything.
3. Find and keep *Ammo* and *Gold*, open *Timeline*, and press Space about ten times.

## What happened

The step up in gold falls on the last shot: the reward is paid by the shot that kills, and not a moment later when the enemy falls over. So you know where to look: the code that kills also pays. Whoever stands there can change both.

## Question

You keep hunger, health and time. Every time hunger reaches 0, health goes down a little. What do you change so that you never starve?

- [ ] Health, by holding it → That works, but against everything else, too.
- [x] Hunger, so that it never goes down → Yes. It is the cause, health is only the result.
- [ ] Time, by stopping it → Then nothing at all happens any more.
