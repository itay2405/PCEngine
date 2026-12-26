# Three questions

- **Goal:** You read decisions in code, and know what makes them turn out one way or the other.
- **Needs:** moving-things
- **Game:** workshop
- **Room:** door
- **Minutes:** 12

## Why

"If your level is 40 or more" are two instructions. The first compares, the second jumps or doesn't.

- `cmp a,b` compares two numbers and remembers the result.
- A jump beginning with `j` looks at that result: `je` jumps if equal, `jne` if not equal, `jl` if less, `jg` if greater, `jle` and `jge` with "or equal". `jb` and `ja` mean the same as `jl` and `jg`, for numbers that are never below 0.
- `jmp` always jumps.
- `test eax,eax` is the usual way of asking "is it 0?". After it comes `je` or `jne`, also written as `jz` and `jnz`.

If it doesn't jump, the next line simply runs. That is why a jump in a program is often the **no**: "if less than 40, go to the end".

```draw
box 4 0 40 9 cmp level,40
arrow 24 9 24 17 not less
arrow 44 4 72 40 less
box 4 17 40 9 cmp key,1B7
arrow 24 26 24 34 equal
box 4 34 40 9 the badge?
arrow 24 43 24 51
box 4 51 40 9 yes
box 60 40 30 9 no
= Every no goes to the same place. Only who passes all the questions gets to the yes.
```

*Code* can draw this as a graph: green is the way when the jump is taken, red when it isn't.

## Do

1. Look at *MayPass* in [Code](pce:code), as a graph. Find the three questions.
2. Open the visitor in [Object](pce:inspect), at the address that the room shows.
3. Change the visitor until all three answers are yes. The function stays as it is.

## Hints

1. The first question is about the number at 4, the second about the one at 8. `0x28` is 40, and `0x1B7` is 439.
2. The third is about a single bit, as in [Eight answers](lesson:yes-and-no). `shr al,3` pushes the bits three places to the right, and `and al,1` keeps only the last one. So it asks for the bit with the value 8.
3. Write 40 at offset 4, 439 at offset 8, and 45 into the byte at offset C: it was 37, and 8 more is 45.

## What happened

You answered the questions of a function without changing it. In a game this is often the better way: the game believes that you *are* level 40, and everything else follows by itself.

The other way is to turn the questions off. You did that in [Open the chest](lesson:open-the-chest), and it comes again in [Always yes](lesson:always-yes).

## Question

`cmp dword ptr [rcx+4],0x28` and then `jl no`. You have exactly 40. What happens?

- [ ] It jumps to no → Less than 40 would. 40 isn't less than 40.
- [x] It goes on → Right. In the game's language it says: at least 40.
- [ ] It depends on the key → That is only the next question.

You see `test eax,eax`, then `je`. When does it jump?

- [x] When eax is 0 → Yes. This stands after nearly every call that answers with yes or no.
- [ ] When eax equals itself → It always does. `test` really asks whether anything is left when both are laid over each other.
- [ ] Never → It would be pointless then.
