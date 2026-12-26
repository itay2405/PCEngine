# Yes and no

- **Goal:** You change one answer among eight that share a byte.
- **Needs:** bytes-and-hex
- **Game:** workshop
- **Room:** bits
- **Minutes:** 9

## Why

Can the hero fly? That is a question with two answers. For one of them a game often takes a whole byte: 0 is no, 1 is yes.

But if there are many such questions, some games pack them. A byte consists of eight **bits**, and each bit is a switch of its own. So one byte answers eight questions. Such a switch is called a **flag**.

```object
The byte 4D
bit 0 | counts 1 | yes
bit 1 | counts 2 | no
bit 2 | counts 4 | yes
bit 3 | counts 8 | yes
bit 4 | counts 16 | no
bit 5 | counts 32 | no
bit 6 | counts 64 | yes
bit 7 | counts 128 | no
= 1 + 4 + 8 + 64 = 77, and that is 4D in hex.
---
The byte 6D
bit 0 | counts 1 | yes
bit 1 | counts 2 | no
bit 2 | counts 4 | yes
bit 3 | counts 8 | yes
bit 4 | counts 16 | no
!bit 5 | counts 32 | yes
bit 6 | counts 64 | yes
bit 7 | counts 128 | no
= One more switch: 32 more. 77 + 32 = 109, in hex 6D.
```

To switch one on, you add what it counts. To switch it off, you take it away. All others stay as they are.

## Do

1. In this room the hero has eight skills. S and W change two of them. Find the byte: it is shown at the bottom, but in hex.
2. Let the hero fly, without changing anything else.

## Hints

1. PCEngine takes hex if you write `0x` in front: search `0x4D` as a *Byte*. Press S, search `0x4C`. Press W, and so on.
2. The skills are in the order of the bits, beginning at the top left with bit 0. Flying is the sixth, so bit 5, and counts 32.
3. If the byte is `4D`, write `6D`. If you have changed something with S or W, add 32, in hex 20, to what is there now.

## What happened

You added a flag. Games are full of them: invulnerable, visible, on the ground, already talked to. In code you see them as `test al,20` or `if (flags & 0x20)`: "is the bit that counts 32 set?".

That is why it doesn't help to search for "invulnerable = 1" if a game packs its flags. Then you look for a byte that **changes** when you become invulnerable, and compare before and after.

## Question

A byte is `05`. You become poisoned, and it is `0D`. Which value belongs to the poison?

= 8 | 0x08 | 0x8 | bit 3
0D is 13, 05 is 5. The difference is 8: bit 3.

What happens to the other seven if you simply write 32 into the byte?

- [ ] Nothing, 32 is only bit 5 → Writing replaces the whole byte.
- [x] They are all switched off → Yes. That is why you add instead of write.
- [ ] They are all switched on → That would be FF.
