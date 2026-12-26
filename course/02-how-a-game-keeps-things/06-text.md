# The sign on the door

- **Goal:** You find and change text, and know why it is sometimes cut off.
- **Needs:** bytes-and-hex
- **Game:** workshop
- **Room:** text
- **Minutes:** 9

## Why

For a computer, letters are numbers too. There is a list that everybody agreed on: A is 65, in hex `41`, B is `42`, a small a is `61`, a space is `20`.

There are two ways to keep them. In the old one a letter takes **one byte**. In the other one it takes **two**, so that there is room for every script in the world: Windows, Unity and Unreal do that.

```bytes
4F 50 45 4E 00 : one byte a letter = OPEN
= OPEN, and a zero that says: the text ends here.
---
4F 00 50 00 45 00 4E 00 00 00 : two bytes a letter = OPEN
= The same with two bytes. For our letters the second one is 00, which makes it easy to recognise: every other byte is empty.
```

How does the game know where a text ends? Either by a **zero** behind it, or by a number beside it that says **how long** it is. Many do both. If you write a longer text and don't change that number, the end is missing. And if there is no room for it, you write over whatever stands behind it.

## Do

1. The sign on the door says CLOSED. Find it with a search for [text](pce:search:Text), and make it say OPENED.
2. Find the owner's name. It takes two bytes a letter. Write a name with more than five letters.
3. The new name is cut off. Find out why, and repair it.

## Hints

1. CLOSED and OPENED have the same length on purpose: nothing has to move. In [Memory](pce:hex), type over the letters on the right side.
2. How long the name is stands behind it, as an ordinary whole number: 5 for "Guest". There is room for 23 letters, so the number comes some bytes later.
3. Write Wanderer over Guest, two bytes a letter: `57 00 61 00 6E 00 64 00 65 00 72 00 65 00 72 00`. Then, 48 bytes after the beginning of the name, write 8 over the 5.

## What happened

You changed a text, and the number that belongs to it. In real games you will rarely want to change text. But you will often **look** for it, because words lead to code. Who finds "Not enough gold" has nearly found the place where the game decides that. That is [the lesson about the chest](lesson:open-the-chest).

## Question

You see `48 00 65 00 72 00 6F 00`. What is it?

- [ ] Four whole numbers: 72, 101, 114, 111 → You could read it so. But all four are letters.
- [x] The word "Hero", two bytes a letter → Yes: 48 is H, 65 is e, 72 is r, 6F is o.
- [ ] Two floats → They would have to end with something like 3F or 42.

A name has room for 12 letters, and you write 20. What can happen?

- [ ] The game shows only 12 → If you are lucky.
- [x] You write over what stands behind it, and the game may crash → Right. Memory has no walls between things.
- [ ] Windows doesn't allow it → Windows only guards whole pages of memory, not single texts.
