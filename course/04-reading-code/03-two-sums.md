# Two sums

- **Goal:** You read sums in code, with whole numbers and with numbers after a comma.
- **Needs:** moving-things, numbers-with-a-comma
- **Game:** workshop
- **Room:** sums
- **Minutes:** 10

## Why

The four kinds of sums look like what they are:

| Whole numbers | With a comma | |
|---|---|---|
| `add eax,5` | `addss xmm0,xmm1` | plus |
| `sub eax,5` | `subss xmm0,xmm1` | minus |
| `imul eax,ecx,5` | `mulss xmm0,xmm1` | times |
| `idiv ecx` | `divss xmm0,xmm1` | divided by |
| `inc eax`, `dec eax` | | one more, one less |

Numbers with a comma have registers of their own, `xmm0` to `xmm15`. The letters at the end say what is in them: `ss` is one float, `sd` is one double. So `movss` is a `mov` for a float, and when you see it, you know what kind of number you have.

Whole numbers may be written into the instruction itself: `sub eax,0x28` is "minus 40". For floats there is no room for that. They stand somewhere in the program, and the instruction only says where.

```chain
data: 1.5 > mulss xmm0,[data] > !xmm0 = force × 1.5
= Click such a line in Code: PCEngine shows what stands there.
```

## Do

1. Look at *Price* in [Code](pce:code), and work out what the number of pieces in the room costs.
2. Look at *Strike*. It takes a force and makes a damage out of it. Work that out too.
3. Add both results, type the sum in the room, and press Enter.

## Hints

1. *Price* has two sums. `0x19` is 25, `0x28` is 40. What a function answers stands in `eax` at the end.
2. *Strike* multiplies and then adds. What stands at the two places? Right-click the line, *Show references*, or simply read it in [Pseudocode](pce:pseudo).
3. Price is pieces × 25 − 40. Strike is force × 1.5 + 8. For 50 pieces and force 30: 1210 + 53 = 1263.

## What happened

You read two formulas of a program. In games they are the damage, the price, the experience for the next level.

And you know now what you would change: the 25 stands in the instruction itself, the 1.5 stands in memory. Careful with the second: other functions may use the same 1.5, because the compiler keeps equal numbers only once.

## Question

You change the number 1.5 in memory to 15, so that you strike harder. Suddenly the doors open too fast as well. Why?

- [ ] Doors have a damage, too → Hardly.
- [x] Another function used the same 1.5 → Yes. Better change the instruction, or put code of your own in between.
- [ ] The game has crashed → Then nothing would open.

What does `imul eax,ecx,0x64` do?

- [ ] Divides by 64 → Whatever has `mul` in its name is times. And 64 is hex here.
- [x] eax = ecx × 100 → Right: 0x64 is 100.
- [ ] Moves ecx to offset 64 → There are no brackets.
