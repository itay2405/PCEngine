# Everything is a table

- **Goal:** You understand how Lua games keep things, and get rich by a name that you type.
- **Needs:** objects-that-walk-away
- **Game:** snkrx
- **Minutes:** 15

## Why

**Lua** is a small language that fits into other programs. Many games use it for their rules, and some are written in it from beginning to end. It knows only one way to put things together: the **table**.

```object
_G: the table of everything global
| gold | 3
| main | → a table: current, ...
| units | → a table: [1], [2], ...
!| gain_gold | → a function
= A name on the left, anything at all on the right.
```

A list is a table with 1, 2, 3 on the left. An object is a table. A class is a table. Even all global names together lie in a table, and it is called `_G`.

There is no plan here. In C# the class says: *health is a whole number, at 98*. In Lua a name can hold a number now and a text later, and new names can come at any time. So each value carries a mark that says what it is, and a table that becomes too full gets a new place in memory, with everything in it.

For your address this is worse than in the last lesson. For you it is easier, because everything can be reached by its name.

Our game is *SNKRX*: a snake of heroes that buys new members in a shop. Its maker has opened the source, and others keep a version of it that runs without Steam.

## Do

1. Get the game from [its page](https://github.com/Kastakin/SNKRX) (*Code*, *Download ZIP*), and LÖVE 11, the program that plays it, from [love2d.org](https://love2d.org). Unpack both.
2. Drag the folder of the game onto `love.exe`. Open it [here](pce:games): it is called *love*.
3. Begin a run, so that you stand in the shop. You have a little gold. Search for that number as in part 1, if you like. How far do you get?
4. Now by the name: keep `gold`, and buy whatever you want: a few hundred will do.

## Hints

1. Small whole numbers are everywhere, and Lua keeps numbers as decimals with 8 bytes. That makes searching slow going.
2. Above the list in [Classes](pce:classes) is a button `_G`. It opens the table of all globals in *Object*, and there you can look for a field.
3. In [Values](pce:values), press *Add an address…* and type `_G.gold`. Then double-click its value and make it 1000. The shop shows it as soon as it draws the number anew.

## What happened

You typed a name, and PCEngine looked it up in the table of globals, just as the game does it.

In Lua, functions are values in tables as well. That means you can *exchange* them. In [Cheats](pce:cheats) you see lines such as `gain("_G", "gold", 5)`, and in *Classes* you can read the source of every function, exactly as it was typed.

Games that only use Lua for their rules are half and half: the engine in C++, the rules in Lua. Then ask first which half your value belongs to. Usually it is the half that the makers changed most often: the rules.

## Question

Why does each value in Lua carry a mark that says what it is?

- [x] Because the name doesn't say it → Right. `gold` could be a text in the next moment.
- [ ] So that cheats don't work → Nobody thought of that.
- [ ] To save room → It costs room: 8 bytes more in many versions.

Where does a function `buy` live that isn't in any class?

- [ ] In the code of the exe → There is only the program that runs Lua.
- [x] In the table `_G`, under the name "buy" → Yes, like everything global.
- [ ] Nowhere, it has no address → Everything that is there has a place. It may only change.

## On your own

Find the class of the shop, and its function `gain_gold`. Right-click it, *Read and change it*, to see how it was written. Then let the game itself give you gold by calling it: right-click, *Call it…*. What is different from writing the number?
