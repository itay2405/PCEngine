# Step by step

- **Goal:** You walk through a function line by line and catch a number that is nowhere in memory.
- **Needs:** what-a-function-gets, three-questions
- **Game:** workshop
- **Room:** secret
- **Minutes:** 12

## Why

Some numbers are never kept. A game works them out, uses them, and forgets them. No search finds them, because they only exist in a register, for a millionth of a second.

But you can make this moment as long as you like. Once the game stands still, you let it go on one line at a time, and after each line you look at what has changed.

- *Step into* does one line. If it is a call, you land inside the called function.
- *Step over* does one line, and a whole call at once. Mostly you want this.
- *Step out* runs until this function has gone back to its caller.
- *Run to here*, in the menu of a line, runs until it gets there.

```chain
!mov edx,[seed] > imul eax,edx,41C6.. > ... > cmp eax,r9d
= You stand at the beginning. The marked line hasn't run yet: it is the next one.
---
mov edx,[seed] > ... > !cmp eax,r9d > sete al
= Now both numbers that are compared lie in registers: yours, and the right one.
```

## Do

1. Look at *Guess* in [Code](pce:code). It has one parameter: what you typed. At the end it is compared with something.
2. Stop the game at that comparison. Type any four digits in the room and press Enter.
3. Read both registers that are compared. One is your number, the other is the right one. *Run*, type it, Enter.

## Hints

1. Your number comes in `ecx`, and is moved to `r9d` soon, because `ecx` is needed for something else. Follow it.
2. The function is one long sum without a jump. You don't have to understand it. Go to its end: a `cmp` with `r9d`, and `sete al`, "write 1 if equal".
3. Right-click the line with `cmp`, *Stop the game here*. In the room type 1111, Enter. In [Registers](pce:registers), look at the two that stand in the line. The one that isn't 1111 is the answer: four digits, in the column *Means*. *Run*, take the stop away, type it, Enter.

## What happened

The program did the whole work for you, and you only read off the result. You didn't have to understand how it is worked out. Look for the place where something is compared, and you have the answer: this is how one gets past many a lock.

And if you do want to know how it is worked out, [Trace](pce:trace) writes down every line that runs, with what it changed.

## Question

You are at `call sub_1234`, and it doesn't interest you. What do you press?

- [ ] Step into → That leads you inside.
- [x] Step over → Right. It runs, and you stand behind it.
- [ ] Step out → That would leave the function you *are* in.

The marked line is `add eax,5`, and eax shows 10. What is in eax before the next step?

= 10 | ten
The marked line is the next one, it hasn't run yet. After the step it is 15.
