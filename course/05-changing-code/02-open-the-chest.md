# Open the chest

- **Goal:** You find a decision by the words it leads to, and turn it round.
- **Needs:** which-code-writes-it, text
- **Game:** practice
- **Minutes:** 9

## Why

A game constantly decides: enough gold? The right key? The right code? In the program every decision looks alike. Two things are compared, and then a **jump** goes one way or the other.

```draw
box 34 0 32 9 is the code right?
arrow 44 9 22 20 no
arrow 56 9 78 20 yes
box 4 20 36 9 "Wrong code"
box 60 20 36 9 the chest opens
```

How do you find this place among a hundred thousand others? By the **words**. "Wrong code" appears on the screen only after a no. So the code that uses these words stands right behind the decision.

## Do

1. Press C in the game and type any four digits. It says *Wrong code*.
2. Find those words in [Strings](pce:strings) and double-click them: that shows the code that uses them.
3. Just above, a jump goes past them. Right-click it, choose *Always take this jump*, and try any code again.

## Hints

1. In *Strings*, type "Wrong" into the filter.
2. Look for a line above that begins with a j, like `je`: "jump if equal". Its arrow goes over the words to a place further down. That is the way of the right code.
3. *Strings*, type Wrong, double-click. Two or three lines above is `je`. Right-click it, *Always take this jump*. In the game press C and any four digits.

## What happened

`je` became `jmp`: from "jump if they are equal" to "jump". The comparison still takes place, but nobody asks for its result.

You will use this again and again, because words are everywhere: "Not enough money", "Inventory full", "Level 10 required". Each leads to a decision.

It fails when a game keeps its texts in language files. Then the code has only a number or a name for the text. Search for that instead.

## Question

You find "Not enough wood" and above it `jl`, "jump if less", which leads *to* these words. What do you change?

- [ ] Always take this jump → Then you never have enough wood.
- [x] Never take it → Right: here the jump leads to the no. Always look where the arrow goes.
- [ ] Change the text → A nicer no is still a no.
