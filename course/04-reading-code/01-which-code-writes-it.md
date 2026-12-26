# Which code writes it?

- **Goal:** You find the one instruction that changes a number.
- **Needs:** numbers-with-a-comma, never-run-out
- **Game:** workshop
- **Room:** leak
- **Minutes:** 10

## Why

A number in memory never changes by itself. Something has to write it: an **instruction**, the smallest step a program can take. "Take 0.35 away from the water" is one or two of them.

Now you know where the water is. But who takes it? You could read the whole program, hundreds of thousands of instructions. Or you ask the processor. It has a few **watchpoints**: tell it an address, and it stops for a moment whenever somebody writes there, and says who.

```chain
Pump > turns
Filter > turns
!Drain > Water = 79.6
Valve > turns
= Four machines work all the time. Only one of them writes to the water, and the processor sees which.
```

This question, *what writes this?*, is the door between numbers and code. Everything in the next parts begins with it.

## Do

1. Find the water, and keep it. It has digits after the comma, and the room rounds it.
2. Right-click it in [Values](pce:values) and choose *What writes this?*. [Access](pce:access) lists who writes, and how often.
3. Turn off the instruction that takes the water away. All four machines have to go on turning: only the leak shall stop.

## Hints

1. The water goes down all the time. An unknown search with *Went down* finds it quickly, and Space fills it up again: *Went up*.
2. In *Access* there may be more than one: some only correct the number when it is above 100 or below 0. The one that counts up all the time is the leak.
3. Double-click the instruction with the highest count: *Code* shows it. Press Delete on the line that writes the water: it is then replaced by "do nothing". Press Space once to fill the tank.

## What happened

You turned off one single instruction. The machine still runs, it counts its turns, only the last step is missing. In code you now see `nop` there: "no operation". PCEngine put as many of them as there were bytes, so that nothing behind it moves.

If you had turned off the whole machine, its counter would stand still as well. In real games that is the difference between "you lose no health" and "you can't be hit, talked to, or saved any more".

## Question

*What writes this?* shows nothing at all, although the number changes on the screen. What is the most likely reason?

- [ ] The game has no code for it → Something changes it, so there is some.
- [x] You are watching a copy that is no longer used, or an address from before → Yes. Look first whether the kept value still changes.
- [ ] The processor is too slow → It notices every single write.

There are two instructions: A writes your health 60 times a second, B only when you are hit. Which one is the damage?

- [ ] A → That one probably only copies or limits it, whether you are hit or not.
- [x] B → Right. It comes exactly when the thing happens that you are looking for.
- [ ] Both → Turning off A could freeze the number, but A doesn't know anything about hits.

## On your own

Ask who writes your ammunition in a game of yours. Shoot, and look at the count: does it go up by one with each shot?
