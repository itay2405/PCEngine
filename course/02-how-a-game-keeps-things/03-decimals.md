# After the decimal point

- **Goal:** You recognise numbers with digits after the decimal point, and search for them the right way.
- **Needs:** bytes-and-hex
- **Game:** workshop
- **Room:** floats
- **Minutes:** 8

## Why

Health is often not 92 but 91.6. Where you stand is always such a number, and so are speed, time, angles and damage. They are called **float**, because the point can float: the same four bytes can hold 0.0003 and 3,000,000.

They look quite different from whole numbers:

```bytes
64 00 00 00 : 100 as a whole number = 100
00 00 C8 42 : 100 as a float = 100.0
= The same amount, but not one byte the same. That is why a search has to know what it looks for.
---
00 00 80 3F : 1 as a float = 1.0
00 00 00 3F : a half = 0.5
00 00 20 41 : ten = 10.0
= These you will know by sight soon. Look at the last byte: small everyday numbers end with 3F, 40, 41, 42 or 43.
```

A float has about seven digits. That is why many numbers can't be exact: 0.1 is really 0.100000001. If a game shows 36.6, there may be 36.63 in memory, or 36.599998.

For more precision there is the **double**: eight bytes, fifteen digits. It is used for money, for big worlds and by scripts. In Lua and JavaScript nearly every number is one.

## Do

1. Find both numbers in this room. Up and Down change them a little. One is a float, the other a double.
2. Bring the heat to 451.5 and the weight to 0.25.

## Hints

1. With *Any number*, PCEngine tries whole numbers, floats and doubles at once, and allows for rounding. Type 36.6 as it is shown.
2. The weight takes eight bytes. If you found it as a float, it is another number that happens to look right: it won't change the room.
3. Search 36.6 with *Any number*, press Up in the room, search what it shows. Keep it and type 451.5. The same with 71.35 and *Double*, and type 0.25.

## What happened

A search that finds nothing is most often a search for the wrong kind. *Any number* takes that away from you, but it costs a little time in big games. If you know that a game counts health as a float, say so, and the search is faster and cleaner.

## Question

You see the bytes `00 00 A0 41` in the middle of a player object. What are they, most likely?

- [ ] The whole number 1,101,004,800 → It could be, but who counts to that in a game?
- [x] A float → Yes, 20.0. The last byte 41 and the zeros in front give it away.
- [ ] A text → 41 is an A, but alone behind three odd bytes it is no word.

A game shows health 92. You search for exactly 92 as a float and find nothing that goes along. What do you try?

- [ ] That game can't be cheated → It surely can.
- [x] Everything between 91 and 93 → Right: it may be 91.6. *Is between* does that, and *Any number* rounds by itself.
- [ ] 92.0 instead of 92 → For the computer that is the same.
