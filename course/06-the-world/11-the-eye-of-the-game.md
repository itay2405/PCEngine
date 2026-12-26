# The eye of the game

- **Goal:** You work out where on your screen a bot is, even behind a wall.
- **Needs:** find-the-camera, look-inside-a-bot
- **Game:** assaultcube
- **Minutes:** 10

## Why

To draw a bot on your screen, the game multiplies its place in the world by the sixteen numbers of the camera. Whoever has them can do the same sum.

What comes out are two numbers: how far right, how far down. And a third one that says how far away it is. If that one is below zero, the bot is behind you.

```chain
Where the bot stands: 3 numbers > !the camera: 16 numbers > 640 right, 312 down, 27 away
= World to screen. Nearly everything that is drawn over a game begins with this.
```

## Do

1. Open [Camera](pce:camera), look somewhere slanted in the match, and press *Find the camera*.
2. Turn around in the game, then press *I turned*. Again, until few are left.
3. Type the address of a bot's place, its object + 4, at the bottom of the panel: it says where on your screen that bot is, even behind a wall.

## Hints

1. Look slanted, not straight along a wall: then no number of the matrix is 0 by chance.
2. You get a bot's object from [Classes](pce:classes): *botent*, *Find live objects*. Copy its address and add 4.
3. Two rounds of *I turned* leave a handful. The one that stays the same after a restart begins with *ac_client.exe*. Click it, and type the bot's address with +4 behind it.

## What happened

You did what every map marker, name tag and radar does. The rest is drawing: put a name at 640, 312.

> This shows more than the game wants you to see. Against bots it is an exercise. Against people it takes the game away from them, and it is what most anti-cheats look for first.

## Question

For a bot you get: 640 right, 312 down, −15 away. Where is it?

- [ ] In the middle of the screen → Right and down fit, but look at the last one.
- [x] Behind you → Yes. Below zero means behind the camera, and the other two mean nothing then.
- [ ] Below the floor → Down is the second number, and that is on the screen.
