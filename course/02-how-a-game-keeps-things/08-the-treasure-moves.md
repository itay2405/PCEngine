# The coin in the chest in the cave

- **Goal:** You follow pointers by hand, step by step, and build a path from them.
- **Needs:** make-your-weapon-stronger, survive-a-new-world
- **Game:** workshop
- **Room:** pointers
- **Minutes:** 12

## Why

You have used a path that PCEngine found. Now you will see what it consists of, because you need this in every game that keeps moving things around: new level, new enemy, new weapon.

```object
A fixed place
!cave | in the file | -> Cave
Cave
4 | deep | 3
8 | chest | -> Chest
Chest
4 | heavy | 12.5
8 | coin | -> Coin
Coin
4 | worth | 73
= Read it like directions: go to the fixed place, there stands where the cave is; 8 further on stands where the chest is; 8 further on where the coin is; 4 further on what it is worth.
---
A fixed place
!cave | in the file | -> Cave
Cave
4 | deep | 3
8 | chest | -> Chest
Chest
4 | heavy | 12.5
8 | coin | -> Coin
Coin
!4 | worth | 41
= M was pressed: a new cave, a new chest, a new coin, all somewhere else. The four steps are still the same.
```

In [Values](pce:values) such a path is written with arrows: `Workshop64.exe+5348 > 8 > 8 > 4`. Each arrow means: *read the address that stands here, and go there.*

## Do

1. Find what the coin is worth. It changes when you press M. Then it is somewhere else, so search quickly, or find it by what [points](pce:refs) to it.
2. Find a path to it, and make sure that it survives M.
3. Hold it at 1000, and press M three times.

## Hints

1. A lonely number like 73 is found often. Search it, press M, and look which places are now 0: the game clears the old coin.
2. *Find pointer paths* needs the coin that is valid now. Beside each path in [Pointer paths](pce:paths) stands what it leads to. Press M, and look which ones show the new number: those are real, the others were luck.
3. Search the number, right-click it, *Keep this value*. Right-click that in *Values*, *Find pointer paths*. Press M, then *Keep the ones that still work* and type what the coin is worth now. Double-click the first that is left. Type 1000 in *Values* and close the lock. Then M, M, M, with a second between them.

## What happened

You held a **way**, not a place. With each M, PCEngine went from the file to the cave, to the chest, to the coin, and wrote 1000 into whatever it found there.

Nearly every cheat table for a game without names consists of such paths.

## Question

How many addresses does PCEngine have to read to follow `Workshop64.exe+5348 > 8 > 8 > 4`, before it reads the worth?

- [ ] One → That gives the cave. The coin is two steps further.
- [x] Three: cave, chest, coin → Yes, one for each arrow.
- [ ] Four → The last number is only added. What stands there is the worth itself.

What happens if one of the pointers on the way is empty, because no chest exists at the moment?

- [ ] The game crashes → Not from looking.
- [x] The path ends there, and the value shows nothing until it leads somewhere again → Right. In menus and loading screens that is normal.
- [ ] PCEngine writes to address 0 → It doesn't write where it can't get to.
