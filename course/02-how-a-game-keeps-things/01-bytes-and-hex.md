# Four bytes

- **Goal:** You read a number from its bytes, and write one into them.
- **Needs:** find-your-health
- **Game:** workshop
- **Room:** bytes
- **Minutes:** 10

## Why

One box of memory is a **byte**. It holds a number from 0 to 255, no more. That is too little for gold, so a game takes several boxes in a row: mostly four.

It works like the digits you know. In 347, the 3 counts a hundred times, the 4 ten times, the 7 once. With bytes, the first counts once, the second 256 times, the third 256 × 256 = 65,536 times. Note the order: **the smallest comes first**. It is the other way round than you write.

```bytes
!2C 00 00 00 : one byte in use = 44
= 2C is 44. The other three are empty.
---
2C !01 00 00 : 44 + 1 × 256 = 300
= The second byte counts 256 times.
---
2C 01 !01 00 : 44 + 256 + 65536 = 65836
= The third 65,536 times.
```

And what is `2C`? Bytes are written in **hexadecimal**, "hex" for short: sixteen digits instead of ten. After 9 come A for 10, B for 11, up to F for 15. So `2C` is 2 × 16 + 12 = 44. The reason is simple: a byte then always has exactly two digits, from `00` to `FF`, and a row of bytes is easy to look at.

You never have to work this out in your head. But you should recognise it: `64` in hex is 100, `FF` is 255, `100` is 256.

## Do

1. This room shows the four bytes of a lock, and the number that it wants. Find the lock's number in [Search](pce:search), right-click it and choose *Show in Memory*. [Memory](pce:hex) now shows the same bytes as the room.
2. Work out the bytes of the number that is wanted: the third counts 65,536 times, the second 256 times, the first once.
3. Type them over the old ones in *Memory*.

## Hints

1. Divide by 65,536 first: 70,000 contains it once. 4,464 are left. 256 goes into them 17 times, which is 11 in hex. 112 are left, which is 70 in hex.
2. The smallest comes first. 70,000 is `70 11 01 00`.
3. The calculator of Windows has a view called *Programmer*: type the number there and read its hex, for example `1 11 70`. Then write it from back to front: `70 11 01 00`.

## What happened

You wrote a number the way the game keeps it. *Values* and *Object* do that for you. But sooner or later you will look at bytes that nobody has explained, and then you know: four bytes with two or three zeros at the end are most likely a small whole number.

That is the first thing people learn to see in a hex view: `1E 00 00 00` is not noise, it is 30.

## Question

What number is `E8 03 00 00`? (E8 is 232.)

= 1000 | 1,000
232 + 3 × 256 = 1000. You will meet this one often: a thousand is a popular number in games.

And which is the byte for 255?

= FF | 0xFF
The biggest a single byte can hold: 15 × 16 + 15.

## On your own

Look at your health in any game in *Memory*. Which byte changes when you get hit?
