# Written as a programmer would

- **Goal:** You read pseudocode, and know when not to believe it.
- **Needs:** three-questions, what-a-function-gets
- **Game:** workshop
- **Room:** wish
- **Minutes:** 12

## Why

Twenty lines of assembler are often one line of a real language. [Pseudocode](pce:pseudo) translates back: jumps become `if` and `while`, registers become variables, offsets become fields.

What you need to be able to read it:

- `=` puts something in. `==` asks whether two things are equal, `!=` whether they are different.
- `&&` is "and", `||` is "or", `!` is "not".
- `a1->hp` is the field `hp` of the object that `a1` points to.
- `a % 7` is what is left over when you divide by 7. 17 % 7 is 3.
- `a & 15` keeps only the lowest four bits. That is the same as `a % 16`.
- `return` ends the function and gives an answer.
- `(float)a2` means: take `a2` as a number with a comma.

It is a **translation**, not the original. The names are invented unless the game still has them. And three things can be wrong:

- The kind of number. If only four bytes are moved, nobody knows whether it was a whole number, or a colour.
- Objects. `a1->int_C` is only "something at offset C", until you give it a name.
- Tricks of the compiler. `(uint)(x - 700) < 100` looks strange, but it is one question instead of two: is x between 700 and 799? Below 700 the result would be negative, and as a number without a sign a negative one is huge.

If something looks impossible, look at the instructions. They are always right.

## Do

1. Open *Wishes* in [Functions](pce:functions), then [Pseudocode](pce:pseudo). It takes a number and says yes or no.
2. Find the number to which it says yes. There is only one.
3. Type it in the room, Enter.

## Hints

1. The long `if` in front lists everything that leads to a no. So for a yes the opposite of each part has to be true.
2. From 700 to 799. Divided by 7 there have to be 3 left over. And the last line: the lowest four bits have to be 4, that is, divided by 16 there are 4 left over.
3. Divided by 16 with 4 left over: 708, 724, 740, 756, 772, 788. Of these divided by 7 with 3 left over: 708 leaves 1, 724 leaves 3. It is 724.

## What happened

You solved a function like a riddle. In [Code](pce:code) it is thirty lines, and in the middle stands a multiplication with `0x92492493`. That is the division by 7! Dividing is slow, so the compiler multiplies with a number that comes out the same. The pseudocode has recognised it.

## Question

What does `if (!(a1->flags & 4)) return;` mean?

- [ ] Ends if flags is 4 → `&` asks for a single bit, not for the whole number.
- [x] Ends if the bit with the value 4 isn't set → Right, the `!` turns it round.
- [ ] Sets the bit 4 → Nothing is put in anywhere: there is no `=`.

The pseudocode says `a1->int_C = 1120403456`. The value looks senseless. What could it be?

- [x] A number with a comma, read as a whole one → Yes: those bytes are 100.0. [Numbers in disguise](lesson:numbers-with-a-comma) had the same.
- [ ] A mistake in the game → The game writes it on purpose, sixty times a second.
- [ ] An address → For one in a 64-bit game it is rather small.
