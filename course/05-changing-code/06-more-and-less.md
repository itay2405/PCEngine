# More and less

- **Goal:** You double, halve and multiply, with whole numbers and with a comma.
- **Needs:** your-own-code-in-between, two-sums
- **Game:** workshop
- **Room:** forge
- **Minutes:** 15

## Why

With a hook you can make a number bigger or smaller on its way. These lines are nearly all you need:

| You want | Whole number in edx | With a comma in xmm1 |
|---|---|---|
| twice as much | `add edx,edx` | `addss xmm1,xmm1` |
| five times as much | `imul edx,edx,5` | `mulss xmm1,[five]` |
| half as much | `shr edx,1` | `mulss xmm1,[half]` |
| none at all | `xor edx,edx` | `xorps xmm1,xmm1` |
| a fixed amount | `mov edx,64` | `movss xmm1,[many]` |

Remember that numbers in a script are hex: `mov edx,64` is 100. If you want to write ordinary ones, put a `#` in front: `#100`.

A comma number can't stand in the instruction itself. You put it behind your code, and give the place a name:

```asm
mulss xmm1,[five]
jmp over
five:
dd (float)5.0
over:
```

The `jmp over` is important. Otherwise the processor would run on into your number and take it for an instruction.

> `shr edx,1` pushes all bits one place to the right, and that halves. It is right for numbers that aren't negative. For others there is `sar`.

## Do

1. *Hammer* gets its force in `xmm1`. Double it.
2. *Rest* gets the time in `edx`. Halve it.
3. *Reward* gets the coins in `edx`. Five times as many. Then one stroke with Space.

## Hints

1. Make one script for each function, and give each a name. Then you can switch them on and off one by one.
2. For twice as much you need no number of your own: add the register to itself.
3. In *Hammer*: `addss xmm1,xmm1`. In *Rest*: `shr edx,1`. In *Reward*: `imul edx,edx,5`. Each where it says *your code here*, on the first line of its function. All three on, then Space.

## What happened

These three are most of what trainers do: more damage, no waiting, more reward.

*Make a cheat* writes such code by itself when you choose *Rises 5× as fast*. The difference is that it hooks where the number is *written*, and you hooked where it is *handed over*. The second is cleaner, if you find the place: then whatever else the game does with the number, such as showing "+20", is right as well.

## Question

You double the damage at the beginning of `Hurt`. Now your enemies hit you twice as hard, too. What is missing?

- [ ] Half the damage for you as well → That would help, but who are "you" to this function?
- [x] A question whose health it is, before you double → Yes: compare, jump past your line if it is you. As in [Only you are safe](lesson:only-you-are-safe).
- [ ] A second script → It would sit in the same place.

What does `add edx,edx` do, three times in a row?

- [ ] Six times as much → It grows faster: 2, 4, …
- [x] Eight times as much → 2 × 2 × 2.
- [ ] Three times as much → Each line doubles what is there by then.
