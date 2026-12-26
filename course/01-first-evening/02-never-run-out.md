# Never run out of ammo

- **Goal:** You keep a number where you want it, whatever the game does.
- **Needs:** find-your-health
- **Game:** practice
- **Minutes:** 4

## Why

You can type over a number that you found. The game doesn't notice: it reads the box, finds 30, and goes on with 30. But with the next shot it is 29.

PCEngine can **hold** a number. It then writes it back, many times a second, for as long as you like. The game still counts down, and the number jumps up again before you can blink.

```bytes
!1E 00 00 00 : Ammo = 30
= You hold 30.
---
!1D 00 00 00 : Ammo = 29
= You shoot. The game takes one away.
---
!1E 00 00 00 : Ammo = 30
= A moment later PCEngine writes your 30 back.
```

## Do

1. Find *Ammo* the way you found your health. Space shoots.
2. Keep it. It now stands in [Values](pce:values), below your health.
3. Click the lock beside it, then shoot as often as you like.

## Hints

1. A search for a new thing begins with *New search*. Otherwise you only search among the places that were left for your health.
2. In *Values*, every number has a lock on its left. Closed means held.
3. *New search*, type 30, *Search*. Shoot once, type 29, search again. Right-click what is left, *Keep this value*. In *Values*, click the lock beside *Ammo*.

## What happened

Holding is the simplest cheat there is, and it works in most games. It has a weakness: between two writes the game sees the lower number for a moment. For ammunition that is no problem. For health it is, when one hit takes everything: the game reads 0, decides that you are dead, and your 100 comes too late.

That is why the next lesson goes to where the number is changed, instead of repairing it afterwards.

## Question

You hold your health at 100. A dragon takes 500 at once, and you die. Why?

- [ ] The lock was open → It was closed. It just wasn't fast enough.
- [x] The game checked your health right after the hit, before it was written back → Exactly. Holding repairs afterwards; it doesn't prevent.
- [ ] 100 is too little for a hit of 500 → 1000 would survive one such hit, but the reason here is the moment in between.

## On your own

Hold a number in a game of yours: wood, money, time. Watch what happens when the game wants to *add* something while you hold it.
