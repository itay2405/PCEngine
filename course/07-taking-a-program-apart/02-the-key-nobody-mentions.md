# The key nobody mentions

- **Goal:** You find something in a game that nobody told you about.
- **Needs:** work-out-the-code
- **Game:** practice
- **Minutes:** 10

## Why

Makers leave keys for themselves in their games: to skip levels, to try out weapons. Mostly they are forgotten, sometimes switched off, seldom removed. The code that listens to the keyboard knows them all.

How do you get there? Along the calls. A function is called by others: **callers**. If you know a function that belongs to a key, then one of its callers is the one that listens.

```chain
!the function that asks for all keys > case C > Open the chest
= From the chest you go one step back, and see every other key as well.
```

A choice between many cases is called **switch** in most languages: "is it C? then this. Is it G? then that."

## Do

1. Put the cursor on the name of the function you just read and press X: that shows its callers. One of them is long: open it.
2. In [Pseudocode](pce:pseudo) you see a *switch* with a case for every key. Most of them are named at the bottom of the game's window.
3. Press the one that isn't.

## Hints

1. X works on names in [Code](pce:code) and *Pseudocode*. It is the same as *Show references*.
2. A key is a number: the letters have the numbers of their capital letters, A = 65 up to Z = 90. PCEngine often writes the letter beside it.
3. The keys at the bottom are Space, H, G, J, R, C, N, Q and E. In the switch there is also K.

## What happened

You read a part of the game that isn't mentioned anywhere, and found the cannon. In real games it is just the same: whole levels have been found that way, cut weapons, and a menu that only the makers knew.

## Question

You want to know which function gives out experience. You have found the text "Level up!". Which way do you go?

- [ ] Search for a function called Experience → Good if there are names. Often there are none.
- [x] To the code that uses the text, and from there to its callers → Yes: level up happens where experience is counted.
- [ ] Look at all functions one after the other → A game has tens of thousands.
