# Find code without a value

- **Goal:** You find a function by what it does in the game, without any number to search for.
- **Needs:** which-code-writes-it
- **Game:** practice
- **Minutes:** 8

## Why

Opening a door, jumping, talking to somebody: some things have no number. But the code for it still has to run, and it runs **only** when it happens. That is enough.

PCEngine remembers which functions run while you play. Then you sort: what ran although nothing happened can't be it. What ran when it happened may be it.

```object
You play, but aren't hit
Draw | ran | out
Move | ran | out
Shoot | ran | out
Then you are hit
Draw | ran | -
!HurtEntity | ran | stays
Score | ran | stays
You play on
Score | ran | out
!HurtEntity | didn't | stays
= Two rounds of "it didn't happen" and one of "it happened" leave a handful out of thousands.
```

## Do

1. Open [What ran](pce:hunt) and press *Start*.
2. Shoot and look around in the game, but don't get hit. Then press *It didn't*.
3. Press H in the game, then *It happened*. A few functions are left, and one of them hurts you.

## Hints

1. In the round for *It didn't*, do everything else you can: shoot, walk, turn, find gold. Whatever you do there is thrown out.
2. Do the thing itself only once, and press *It happened* soon after.
3. *Start*. In the game: Space, arrows, Q, E, G. *It didn't*. In the game: H. *It happened*. Repeat both once if more than twenty are left.

## What happened

You narrowed down functions the way you narrowed down numbers. The first rounds throw out nearly everything, because most code of a game runs all the time.

It fails when the thing always runs, and only a number inside decides. "Am I hit?" may be asked sixty times a second. Then look for the place that is only reached with "yes", one function further.

## Question

You look for the code that opens a door. What do you do in the round where it must *not* happen?

- [ ] Stand still and wait → Then only what runs when standing still is thrown out. Walking, looking and the steps' sounds would all stay.
- [x] Walk to the door, look at it, do everything but open it → Yes. The more the two rounds are alike, the less is left.
- [ ] Open another door → That is the same code. You would throw out what you are looking for.
