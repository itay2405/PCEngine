# Your own code in between

- **Goal:** You put lines of your own into the middle of a game's code.
- **Needs:** what-a-function-gets, only-you-are-safe
- **Game:** workshop
- **Room:** toll
- **Minutes:** 15

## Why

Turning code off is easy. Often you want more: five times the money, half the waiting time. For that, new instructions have to go where there is no room: the lines stand close together, byte by byte.

The way out is a detour. You get some fresh memory from Windows, write your lines there, and in the game you only put a jump to it.

```draw
box 2 2 34 8 mov ecx,edx
!box 2 12 34 8 jmp to your code
box 2 22 34 8 mov eax,ecx
box 60 2 36 8 your lines
box 60 12 36 8 the lines that were replaced
box 60 22 36 8 jmp back
arrow 36 16 60 6 
arrow 60 26 36 26 
= This is a hook. The game goes there, does what you say, does what it always did, and comes back.
```

Four things have to be right, and all four are done for you by *Write a script that hooks this*:

- A jump takes **five bytes**. So whole instructions have to be moved until there is enough room. What is left over is filled with `nop`.
- The moved instructions have to run too, in your place.
- If something behind it still needs a register, you must not leave anything else in it. Use one that is about to be written anyway, or save it with `push` and `pop`.
- When you switch it off, the old bytes have to go back.

The script has two halves: under `[ENABLE]` stands what happens when you switch it on, under `[DISABLE]` how it is put back. `aobscanmodule` finds the place by its bytes, so that it also works after a restart. `alloc` gets the memory.

## Do

1. In [Code](pce:code), go to *Pay*. Its second value, the 3 coins, lies in `edx`.
2. Choose *Write a script that hooks this* on its first line. Where it says *your code here*, make 3 into 15.
3. Switch the script on, and press Space in the room: somebody crosses the bridge.

## Hints

1. `imul` multiplies. It wants to know where the result goes, what is multiplied, and by how much.
2. Your lines run before the old ones. So change `edx` before the coins are added.
3. Write `imul edx,edx,5` in place of the comment, and switch the script on. Space. In the till there are 15 more.

```asm
imul edx,edx,5
```

## What happened

One line of yours runs each time somebody pays. You didn't change the function *Refund*, so nobody gets five times as much back.

Read the finished script once more from top to bottom. It is the form in which most cheats of the last twenty years were written, in Cheat Engine too. PCEngine can read those tables.

## Question

You want to put a hook on a line, but it takes only two bytes. What happens?

- [ ] It doesn't work → A jump needs five, that is right. But there are lines behind it.
- [x] The next lines are moved as well, until there are five bytes or more → Yes. Look at the list under your code: all of them stand there.
- [ ] The jump is made shorter → A short jump of two bytes exists, but it only gets 127 bytes far.

When is that dangerous?

- [x] When some other jump of the game leads into the middle of the moved lines → Right. It would land in the middle of your jump. PCEngine warns you when it sees one.
- [ ] When the game saves → A save holds values, not code.
- [ ] Never → Sadly not.
