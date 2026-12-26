# Only you are safe

- **Goal:** You write four lines of your own that tell you from your enemies.
- **Needs:** turn-damage-off, make-your-weapon-stronger
- **Game:** practice
- **Minutes:** 15

## Why

The code that hurts you also hurts your enemies. To tell you apart, you need something that is different. Every object has something like that: a team, a number, a name.

When `HurtEntity` is called, the game says *whom* to hurt. In a 64-bit game the address of that object stands in a **register** called `rcx`. A register is a small box inside the processor; there are sixteen of them. So `[rcx+24]` means: the number that stands at offset 24 of whoever is being hurt.

```object
You
C | health | 100.0
!24 | team | 1
A ghoul
C | health | 60.0
!24 | team | 2
= The same plan, the same offsets. The team tells you apart.
```

Between the first line of the function and the rest you put a few lines of your own. This is called a **hook**: the game goes there, does what you say, and comes back.

## Do

1. Open your Player in [Object](pce:inspect) and compare it with an enemy: the number at 24 is 1 for you and 2 for them.
2. Go to HurtEntity in [Functions](pce:functions) and choose *Write a script that hooks this* on its first line.
3. Below *your code here* write these four lines, and switch it on:

```asm
cmp dword ptr [rcx+24],1
jne others
ret
others:
```

4. Press H, then shoot. You stay as you are, they don't.

## Hints

1. Read the lines aloud. *Compare* the team with 1. *Jump if not equal* to "others". *Return*: go back at once, without hurting anybody. "others:" is only a sign to jump to; from there the game goes on as always.
2. Numbers in these lines are hex, so 24 means the same as in *Object*.
3. In *Functions* type HurtEntity and double-click it. Right-click its first line, *Write a script that hooks this*. Put the four lines where it says *your code here*, and switch the script on. In the game press H, then Space a few times.

## What happened

Your four lines run at every hit, before anything is taken away. For you the function ends at once. For everybody else it goes on.

You wrote **assembler**, the language of the processor. Part 4 explains it from the beginning. For now it is enough that you could read four lines of it.

*Make a cheat* writes such code by itself. It looks for what is different, tests it, and puts it into one line. But now you know what that line does.

## Question

Which line has to change so that only your enemies are safe, and you are hurt?

- [ ] `ret` → That is what "nobody is hurt" looks like. The question is for whom.
- [x] `jne others` into `je others` → Right: jump if equal. Then you go on to be hurt, and they return.
- [ ] `others:` → It is only a name for a place.
