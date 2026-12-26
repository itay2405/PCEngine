# Work out the code

- **Goal:** You understand a function so well that you can answer it.
- **Needs:** open-the-chest
- **Game:** practice
- **Minutes:** 12

## Why

Changing a decision opens this chest. Understanding it opens every chest like it, and without touching the game.

Somewhere the game takes the digits that you typed, does something with them, and compares the result. If you know what it does, you can go backwards: from the result to the digits.

```chain
your digits > × 2 > + 10 > is it 50?
= An example, not the solution. Backwards: 50 − 10 = 40, 40 ÷ 2 = 20. So 20 opens it.
```

Reading assembler line by line works, but it is slow. That is what [Pseudocode](pce:pseudo) is for: PCEngine translates the function into something that looks like a normal programming language.

## Do

1. Put the jump from the last lesson back, and press N in the game for a new world with a closed chest.
2. Read the same function in [Pseudocode](pce:pseudo). It does a sum with the digits you typed and compares the result.
3. Do the sum backwards, press C and type the right four digits.

## Hints

1. *Ctrl+Z* takes back your last change. In [Code](pce:code) a changed line is marked.
2. Look for the line that begins with `if`. In it stands what is compared with what. A clever compiler moves numbers around: `x * 3 - 1500 != 13314` may be written as `x * 3 != 14814`.
3. 13314 + 1500 = 14814. 14814 ÷ 3 = 4938. Press C and type 4938.

## What happened

You read a function, understood it, and answered it. That is what taking a program apart is really about; changing is only one thing you can do with it.

The compiler has rearranged the sum. That is normal: it cares about speed, not about how the maker wrote it. The result is always the same.

## Question

A function returns `(x ^ 0x55) + 3`, and wants 100. What is x? (`^` is xor. Undo the last step first.)

= 52 | 0x34
100 − 3 = 97. 97 xor 0x55 = 52. Xor undoes itself with the same key.
