# What a function gets

- **Goal:** You stop a game at a function and read what it was given.
- **Needs:** three-questions
- **Game:** workshop
- **Room:** gift
- **Minutes:** 12

## Why

A **function** is a piece of code with a job: hurt somebody, open a door, give an item. Others **call** it, and hand it what it needs: whom, how much, from where. At the end, `ret` goes back to where it was called, and the answer lies in `rax`, or in `xmm0` if it is a decimal number.

In which box lies what? In 64-bit Windows everybody keeps to the same rule:

```object
What a function gets
rcx | first | an object, mostly
rdx | second | 
r8 | third | 
r9 | fourth | 
stack | all others | from rsp+28
xmm0..3 | decimals | instead, by their place
What it gives back
rax | the answer | 
xmm0 | a decimal | 
= Learn the first row by heart: rcx, rdx, r8, r9.
```

If the third value is a decimal number, it lies in `xmm2`, and `r8` stays empty.

In functions that belong to an object, `rcx` is that object: whoever is hurt, whoever gets something. So that is where you look first.

> In 32-bit games nearly everything lies on the stack instead: the first at `esp+4`, the second at `esp+8`. The object is often in `ecx`. More in [Who rang?](lesson:who-rang)

To see the values, you stop the game exactly there. Such a stop is called a **breakpoint**. The game stands still, in the middle of its work, and you can look at every register. Then you let it run on.

## Do

1. Go to *Give* in [Functions](pce:functions). Right-click its first line in *Code*, and choose *Stop the game here*.
2. Press G in the room. The game stops, and [Registers](pce:registers) shows what Give got: whom, what, how much, from whom.
3. Read how much it was. Then press *Run* at the top, so that the game goes on, type the number and press Enter.

## Hints

1. The four stand in the order in which the room names them: Give(who, what, amount, sender).
2. The amount is the third. The third is `r8`. Beside the hex number stands what it means in ordinary numbers.
3. Read R8 in *Registers*. Press *Run*. Take the stop away with the same menu entry, now called *Don't stop here*, click into the room, type the number, Enter.

## What happened

You read a number that is never shown and that no search would have found: it exists only for a moment, on its way.

It is one of the most useful moves of all. Whoever calls `Give` with number 28 in `rdx` has just told you what number a thing has. And if you know the numbers of all things, you can give yourself any of them: [Give me this](lesson:give-me-this).

## Question

`Heal(player, amount)` in a 64-bit game, and the amount is a decimal number. Where does it lie?

- [ ] rdx → There it would lie as a whole number.
- [x] xmm1 → Yes. It is the second, and a decimal.
- [ ] xmm0 → That would be the first. The place counts, not how many decimals there are.

While the game stands still at a breakpoint, it doesn't react to the mouse. What is wrong?

- [ ] It crashed → Look at the top of PCEngine: it says *Paused*.
- [x] Nothing. It stands in the middle of its work, until you press Run → Right. In a game with a clock or a server this can matter, because time goes on outside.
- [ ] The breakpoint is in the wrong place → It is where you put it.

## More

- [Microsoft about calls in 64-bit programs](https://learn.microsoft.com/cpp/build/x64-calling-convention)
