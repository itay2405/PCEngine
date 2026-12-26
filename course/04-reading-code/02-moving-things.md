# Moving things

- **Goal:** You read code that fetches a number out of an object.
- **Needs:** which-code-writes-it, everything-that-is-you
- **Game:** workshop
- **Room:** moves
- **Minutes:** 12

## Why

A processor can't do sums in memory the way you do on paper. It has a few boxes of its own, the **registers**, and first brings everything there. In a 64-bit program there are sixteen: `rax`, `rbx`, `rcx`, `rdx`, `rsi`, `rdi`, `rbp`, `rsp`, and `r8` to `r15`. Each holds eight bytes.

Often only half of one is needed. That half has a name of its own: `eax` is the lower four bytes of `rax`, `ecx` of `rcx`, `r8d` of `r8`. So when you see an `e` in front, you know: a number of four bytes.

The most common instruction of all is `mov`, "move", although it copies. **What is written comes from the right and goes to the left**, as in `a = b`.

```chain
Memory [rcx+4] = 3 > mov eax,[rcx+4] > !eax = 3
= Square brackets mean: not this number, but what stands at this address.
---
eax = 3 > add eax,2 > !eax = 5
= Now the sum is done in the register.
---
eax = 5 > mov [rcx+4],eax > !Memory [rcx+4] = 5
= And back. Read, reckon, write: nearly every change of a value looks like these three.
```

You know `[rcx+4]` already, only under another name: `rcx` is where an object begins, 4 is the offset of a field.

There can be more in the brackets. `[rcx+rax*4+10]` is a number in a **list**: the list begins at offset 10, each entry takes 4 bytes, and `rax` says which one. The whole sum in the brackets is done first, then the memory is read.

And then there is `lea`. It looks like a `mov` with brackets, but it doesn't read any memory: it only does the sum. `lea eax,[rcx+rcx*4]` is simply "five times ecx". Compilers love it.

> In *Code*, numbers stand as hex: `0xC` is 12. Click a line, and at the bottom stands in plain words what it does.

## Do

1. Open *Fetch* in [Functions](pce:functions) and look at it in [Code](pce:code). It has four lines.
2. Look into the shelf in [Object](pce:inspect), at the address that the room shows.
3. Work out which number Fetch brings, type it in the room, and press Enter.

## Hints

1. The first line reads the number at offset 4 of the shelf: which jar. The second line fetches that jar out of the list, which begins at offset 10 (hex). The third adds something.
2. `movsxd` is a `mov` that makes four bytes into eight, so that they can be used in brackets. Jar 0 stands at 10, jar 1 at 14, jar 2 at 18, jar 3 at 1C, jar 4 at 20, jar 5 at 24, jar 6 at 28.
3. Press *G* in PCEngine, type the shelf's address from the room, Enter, and open *Object*. Read the number at 4. Count that many jars on from offset 10, take the number there, and add 12.

## What happened

You did what the processor does: took an address, added an offset, read. In real games there are often three or four such steps after each other, `mov rax,[rcx+28]`, `mov rax,[rax+8]`, and that is a pointer path, written as code.

That is the reason why [What writes this?](lesson:which-code-writes-it) is worth so much: the instruction doesn't only say who, but also gives you the offset and the object.

## Question

What does `mov eax,[rcx+0xEC]` do?

- [ ] Writes eax to offset EC → That would be `mov [rcx+0xEC],eax`. The goal stands on the left.
- [x] Reads the number at offset EC of the object in rcx → Yes. In AssaultCube that would be somebody's health.
- [ ] Adds EC to rcx → The brackets do add, but then the memory is read.

And `lea eax,[rcx+rcx*2]`? What is in eax afterwards, when rcx is 7?

= 21 | 0x15
7 + 7 × 2. Nothing is read from memory.

## More

- [Intel's own list of instructions, searchable](https://www.felixcloutier.com/x86/)
