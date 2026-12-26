# Is it really the number?

- **Goal:** You tell a real number from a copy that is only there to be drawn.
- **Needs:** find-your-health
- **Game:** workshop
- **Room:** copies
- **Minutes:** 7

## Why

You search, narrow down, and three places are left. All three show your coins, all three change together. That is normal: a game often keeps a number several times. One is the real one, which it calculates with. The others are **copies**: one for the text on the screen, one for a bar that slides slowly after it.

If you change a copy, the game overwrites it with the real one a moment later. Nothing is broken, but nothing is won either.

```object
Purse
!4 | coins | 250
Label on the screen
4 | shown | 250
8 | bar slides to | 250
= Before. The label is copied from the purse, many times a second.
---
Purse
!4 | coins | 250
Label on the screen
4 | shown | 9999
8 | bar slides to | 250
= You change the copy...
---
Purse
!4 | coins | 250
Label on the screen
4 | shown | 250
8 | bar slides to | 250
= ...and a moment later it is what the purse says.
```

So there is a simple test. Change it, and look twice: does it stay? And does the game **believe** it, that is, can you spend it?

## Do

1. Look for the coins in this room. G earns some, S spends some. Three places can be left.
2. Change them one after the other. Which one stays, and takes the other two along?
3. Bring the real one to 5000 or more.

## Hints

1. The three aren't of one kind. Two are whole numbers; the bar slides, so its number has digits after the decimal point. *Any number* finds both.
2. Keep all three and type 5000 into the first. If it jumps back within a second, it was a copy. Go on with the next.
3. Search the coins with *Any number*, press G, search again. Keep what is left. Type 5000 over each one until one of them stays and *Coins* in the room says 5000.

## What happened

The real one took the others along, because the copies are made from it all the time. That also shows a second way: ask who **writes** the copy. The code that does has just read the real one. You will do that in [Which code writes it](lesson:which-code-writes-it).

> *Check it* in *Cheats* knows this too. "Only a copy" means: the game keeps writing its own number over yours.

## Question

You changed your money to 9999. The screen shows 9999, but the shop says you can't pay. What is it?

- [x] A copy for the screen → Yes. It is shown, but the shop asks the real one.
- [ ] The shop is broken → Shops use the game's own number. You changed another one.
- [ ] The number is too big → Then the shop would act strangely, not say that you have too little.

You hold a copy, so that it always shows 9999. What do you have?

- [ ] Endless money → The real number still goes down with every purchase.
- [x] A nice number on the screen → That is all it is. Look for the one that takes the copy along.
- [ ] A crashed game → Unlikely. A text shows something wrong, nothing more.
