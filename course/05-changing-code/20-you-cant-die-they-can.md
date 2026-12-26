# You can't die, they can

- **Goal:** You make a cheat for a real game that treats you and the others differently.
- **Needs:** health-in-a-real-game, only-you-are-safe
- **Game:** assaultcube
- **Minutes:** 8

## Why

The same code takes health from you and from the bots. Turned off, nobody dies any more, and the match gets boring. A cheat that looks at whose health it is does what you want.

You wrote that by hand for the practice game. For a real one, let PCEngine write it: it finds the code, looks for what makes you different, and offers two choices, one for you and one for everybody else.

```chain
A bot hits you > whose health? > !you > nothing is lost
= Lost by you: counts 0 times.
---
You hit a bot > whose health? > !somebody else > 10 times as much is lost
= Lost by others: counts 10 times.
```

## Do

1. In [Make a cheat](pce:make), type your health, get hit, and type the new number.
2. Choose *Never goes down* and *Everyone else loses 10× as much*, then *Watch it change* and get hit once more.
3. *Switch the cheat on*. Shoot a bot, and let them shoot you.

## Hints

1. Leave the bots at "medium" or worse, or you'll be dead before you have typed the number. *Ctrl+Alt+P* stops the game while you type.
2. The armour takes a part of the damage. That is normal, and has nothing to do with the cheat.
3. *Make a cheat*, type 100, *Find it*. Get hit, type the new number, *Narrow down*. *Never goes down*, *Everyone else loses 10× as much*, *Watch it change*, get hit, *Switch the cheat on*.

## What happened

In [Cheats](pce:cheats) there is now one line that begins with `steer`. In it stands how much of each loss and each gain counts, for you and for the others, and what the code looks like, so that it is found again in the next version.

You can change these numbers. 0.5 for you is half the damage: often more fun than none.

> Press *Check it* on it while a match runs, and see what PCEngine measures.

## Question

You set your own losses to 0. A bot kills you anyway, by a fall from a tower. Why?

- [ ] The cheat is off → Then shots would hurt as well.
- [x] Falling is done by other code, which your cheat doesn't sit in → Yes, that happens. Get hurt by it while *Watch it change* is waiting, and make a second cheat.
- [ ] Bots can go through cheats → No.
