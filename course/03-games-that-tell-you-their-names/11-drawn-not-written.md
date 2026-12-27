# Drawn, not written

- **Goal:** You read a function that somebody drew with boxes and lines, and change it while the game runs.
- **Needs:** from-the-world-to-you
- **Game:** any
- **Minutes:** 15

## Why

In Unreal you can make a game without writing a line. You draw: a box for *when somebody touches the door*, a line to a box *has the key?*, and two lines from there, one for yes and one for no. Such a drawing is called a **Blueprint**.

```chain
Touched > Has the key? > !yes: open
Touched > Has the key? > no: play a sound
= On the screen of the makers these are boxes and lines. In the game they are small instructions, one after the other.
```

The people who invent the levels often draw, and the people who care about speed write C++. So Blueprints hold just what is interesting for you: *when does this door open? How much does this cost? How much does this potion heal?*

What happens to the drawing when the game is sold? It is turned into **bytecode**: small instructions, not for the processor but for a program inside Unreal, the *interpreter*, which reads them one by one and does what they say. You know two kinds of code now, and here is the third:

| | Runs directly | Names in it |
|---|---|---|
| C++, IL2CPP | yes, on the processor | few or none |
| Bytecode (Blueprints, GDScript, Lua, C# before Mono has turned it into machine code) | no, a program reads it | nearly all |

Because an interpreter has to *find* what it is told to use, the names must be in there. That is why PCEngine can turn bytecode back into something you can read. Compare that with machine code, where only numbers are left.

And changing it is easy as well. There is no processor to be careful with: the next time the interpreter comes by, it reads what you wrote.

## Do

1. Open an Unreal game in which you play alone, and get into a level.
2. In [Classes](pce:classes), look for something that was drawn: the names begin with `BP_` or end in `_C`. Choose one that stands for something near you: a door, a chest, a weapon, you.
3. Look at its functions, and read one. Can you say in one sentence what it does?
4. Find a number or a question in it. Change it, apply it, and go and see.

## Hints

1. Good words to look for: `Door`, `Chest`, `Pickup`, `Weapon`, `Trap`, `Shop`. Functions that begin with `Can`, `Is` or `Has` answer yes or no, and are short.
2. [Source](pce:source) shows the whole class as text. Not everything there can be changed: numbers, texts, comparisons and conditions can. PCEngine says so when something can't, and why.
3. Right-click a function that PCEngine offers *Read and change it* for. Take a line like `if (HasKey)`, make it `if (true)`, and press *Apply*. Or take a number, for example the seconds until something comes back, and halve it.

## What happened

You changed a rule of the game where its makers wrote it down. No address, no hook, no difference between 32 and 64 bit.

`if (true)` is the most useful change of all: a question that always gets a yes. For the opposite, write `//` in front of a line, and it is skipped.

Such a change is gone when the level loads the class anew. PCEngine watches for that and makes it again. When you close the game here, everything is as it was.

> A Blueprint often only *asks*, and the answer comes from C++: `if (CanAfford(Price))`. Then you see a name, but nothing behind it. You can still change what is done with the answer. Or you follow the name into the machine code. That is what part 4 is for.

## Question

Why are there still names in bytecode, but hardly any in machine code?

- [x] The interpreter looks things up by their name while the game runs → Yes. The processor only needs places, so there the names can go.
- [ ] The makers forgot to take them out → They can't take them out: nothing would work any more.
- [ ] Bytecode is newer → It is older than most games. It is about who reads it.

A chest opens only with a key. The function says `if (HasKey) { Open(); } else { Say("Locked"); }`. What is the smallest change?

- [ ] Take out `Say("Locked")` → Then the chest is locked, and doesn't tell you.
- [x] `if (true)` → Right. One word, and the rest stays as it is.
- [ ] Give yourself a key → Works as well, but then you need one for each chest.

## On your own

Which class decides how much things cost in your game? Type `Price` into *Search every script* in [Source](pce:source). And look at how the makers name their things: whoever knows that finds everything else faster.
