# Turn damage off

- **Goal:** You make the game unable to hurt you.
- **Needs:** which-code-writes-it
- **Game:** practice
- **Minutes:** 7

## Why

You have stopped a leak. The same works for damage: one instruction takes it from your health, and if it does nothing, you lose nothing.

But there is a catch that is worth a lesson of its own. You and your enemies are built from the same plan, and mostly **the same code** hurts all of you. Turned off for you, it is turned off for everybody. You can't die, and neither can they.

```chain
A hit on you > !HurtEntity > your health
A hit on a ghoul > !HurtEntity > its health
= One function for all. That saves the makers work, and gives you some.
```

## Do

1. Right-click your kept health and choose *What writes this?*
2. Press H in the game. The instruction appears in [Access](pce:access).
3. Go to it, press Delete to turn it off, then press H again. Shoot a ghoul as well.

## Hints

1. If nothing appears, you aren't hit: click into the game first, then press H.
2. The code looks like `subss` and `movss`: take away, and write back. Turning off either is enough.
3. In *Access*, double-click the line. In [Code](pce:code) the instruction is marked. Press Delete. *Ctrl+Z* takes it back.

## What happened

Neither you nor the ghouls lose health. For many games that is good enough: turn it on when it gets tight, and off again.

The clean way is a cheat that looks at *whose* health it is. That comes in [Only you are safe](lesson:only-you-are-safe), and *Make a cheat* does it by itself when you choose what happens to everybody else.

## Question

After turning damage off, your enemies can't die either. What does that tell you?

- [ ] The cheat is broken → It does what you asked: no damage.
- [x] They are hurt by the same instruction as you → Exactly. So the code has to know whom it hurts, and that is where you can tell them apart.
- [ ] They have endless health → Their health is as before. It just isn't lowered.
