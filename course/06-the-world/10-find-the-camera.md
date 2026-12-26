# Find the camera

- **Goal:** You find the sixteen numbers through which a game looks at its world.
- **Needs:** find-where-you-stand
- **Game:** practice
- **Minutes:** 8

## Why

A monster stands somewhere in the world. Where is it on your screen? The game answers that for every single thing, sixty times a second, with a calculation. For it, it needs to know where the camera stands, which way it looks, and how wide it sees.

All of that fits into sixteen numbers, four rows of four. This is called a **matrix**. You don't have to be able to calculate with it. It is enough to know that it exists, and that it can be recognised: its numbers have rules that sixteen random ones don't follow. So PCEngine finds it without knowing one of them.

```draw
!dot 10 30
text 3 34 camera
line 10 30 78 2
line 10 30 78 48
box 52 12 1 24 
dot 74 22 monster
dash 10 30 74 22
!dot 52 24.8
text 47 38 your screen
= A line from the monster to the camera goes through the screen at one point. There it is drawn.
```

## Do

1. Open [Camera](pce:camera) and press *Find the camera*.
2. Press E in the game a few times, then press *I turned*.
3. One that is left stands at 120, 150, 60.

## Hints

1. After the first look there are several, because a game has cameras for shadows and mirrors, too, and copies of them.
2. *I turned* throws out all that stayed the same. If you haven't turned, there is a way to say that as well.
3. *Find the camera*, press E three times in the game, *I turned*. Q twice, *I turned*. The list says where each one stands.

## What happened

You found the eye of the game. With it you can work out for any place where it is on the screen, also behind a wall: the calculation doesn't know about walls. That is how names over enemies are drawn, and [the next lesson](lesson:the-eye-of-the-game) does it in a real game.

## Question

Why does this work without searching for a number that you know?

- [ ] The matrix always has the same numbers → They change with every turn of the head.
- [x] Its sixteen numbers belong together by fixed rules, and hardly anything else in memory follows them → Right. Shape can be searched for as well as value.
- [ ] It always stands at the same address → No.
