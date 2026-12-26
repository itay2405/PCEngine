# To the brim

- **Goal:** You know how big a number can get, and what happens after that.
- **Needs:** bytes-and-hex
- **Game:** workshop
- **Room:** sizes
- **Minutes:** 8

## Why

A number has as many boxes as its makers gave it, and no more can fit in. With one byte the end is 255. What is 255 + 1? There is no room for the 1, so it falls away, and 0 is left. The number **runs over**, like the odometer of an old car.

```bytes
!FF : one byte = 255
= Full to the brim.
---
!00 : one byte = 0
= One more, and it begins again.
```

If a number may also be less than nothing, half of the space is used for that. Two bytes then go from −32,768 to 32,767. And after 32,767 comes −32,768.

```object
How far each one goes
1 | byte, from 0 | 255
1 | byte, with minus | 127
2 | from 0 | 65535
2 | with minus | 32767
4 | from 0 | 4294967295
4 | with minus | 2147483647
```

So 2,147,483,647 is the most that the usual whole number of a game can hold. If you give yourself that much gold and earn one more piece, you are deep in debt.

And a minus? The highest bit says it. −1 is `FF FF FF FF`: one more, and everything runs over to zero, which is exactly what −1 + 1 should be.

## Do

1. There are three jars. Find all three: each is a number, but they have different sizes.
2. Fill each to the brim: the first can hold nothing below 0, the other two can.
3. Then press Space once and look what one more does. Fill them again.

## Hints

1. The first jar shows 250. As a *Byte* you find it among many others: press Space, search 251. The three jars stand close together.
2. In [Object](pce:inspect) you can give each the right type: *Byte*, two bytes, four bytes. Then you type normal numbers.
3. The first: 255. The second: 32767. The third: 2147483647.

## What happened

You saw each one run over. Many famous mistakes in games are this one.

For you this means two things. Don't write the biggest number that is possible: 999,999 does the same and survives the next coin. And if a number suddenly is −32,768 or something near 65,535, you now know what happened.

## Question

A game keeps your level in one byte. You are level 255 and rise once more. What does it show, most likely?

- [ ] 256 → That needs a second byte, and there is none.
- [x] 0 → Yes. It ran over.
- [ ] 255, because it is full → Only if the makers thought of it and checked. Memory doesn't check.

You search for −1 as four bytes. Which bytes do you look for?

= FF FF FF FF | FFFFFFFF | 0xFFFFFFFF
All bits set. The same four bytes, read without a minus, are 4,294,967,295.
