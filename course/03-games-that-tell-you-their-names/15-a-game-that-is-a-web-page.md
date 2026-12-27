# A game that is a web page

- **Goal:** You read the game's own source while it runs, change one line, and feel the difference.
- **Needs:** everything-is-a-table
- **Game:** adarkroom
- **Minutes:** 15

## Why

Some games on your computer are web pages. They bring their own browser along, and the browser runs **JavaScript**. *RPG Maker MV* and *MZ* work like this, and many games about reading, clicking and waiting.

You recognise them by `nw.dll` or by a `resources` folder with `app.asar`. Such a game starts several programs of the same name: one for the window, one for the graphics, one for the page. The game is in the page.

In memory things are hard to find here: numbers are packed, objects move all the time, and the browser turns a function into machine code once, and later again, and better. But there is a door. Whoever makes web pages wants to look into them. So every browser has tools for developers, and PCEngine asks through the same door. It gets the names, the objects, and **the source itself**.

Our game is *A Dark Room*: a fire, a room, and a story you shouldn't know beforehand. It is free, and its source is open.

## Do

1. Get the game from [its page](https://github.com/doublespeakgames/adarkroom) (*Code*, *Download ZIP*) and the browser without a frame, NW.js, from [nwjs.io](https://nwjs.io) (the normal version for Windows). Unpack both.
2. In the game's folder there is a file `package.json`. Replace what is in it by this, so that NW.js knows where to begin:

```json
{ "name": "adarkroom", "main": "index.html" }
```

3. Drag the folder of the game onto `nw.exe`, and open it [here](pce:games). Light the fire, and stoke it until somebody comes. Soon after that you can gather wood.
4. Find the function that gathers wood, and read it. How much is it each time? Make it more.

## Hints

1. A place outside, a function that begins with "gather". [Classes](pce:classes) has both.
2. *Read and change it* shows the source. The line with `gatherAmt` says: with a cart it is 50, without one 10.
3. In *Classes* choose `Outside`, right-click `gatherWood`, *Read and change it*. Replace the 10 at the end of that line by 500 and press *Apply*. Then gather wood in the game.

## What happened

You changed the program itself, while it was running, in the language in which it was written. No assembler, no hook, nothing to work out.

You also see how the makers think. All numbers lie in one place, `State`, and are only touched through a manager with the short name `$SM`: `$SM.get`, `$SM.set`, `$SM.add`. A value like the wood is therefore `State.stores.wood`, and the clean way to more of it is to ask the manager. It also tells the screen that something is new.

> Not every game in a browser window is like this. If the makers used WebAssembly, the rules are machine code again, for a computer that doesn't exist. Part 12 is about such strange worlds.

## Question

You look for the wood with a search, find it, and it is somewhere else a second later. Why?

- [x] The browser has a collector that moves objects → Right, the same as in .NET. Go by the name.
- [ ] The game defends itself → It doesn't even know that you are there.
- [ ] The number was wrong → It was right, for a second.

What is the advantage of `$SM.set` over writing the number yourself?

- [ ] It is faster → A little slower, in fact.
- [x] The game learns about it → Yes: the screen is drawn anew, and whatever depends on it is worked out.
- [ ] There is none → Try both, and look at the screen.

## On your own

What do the functions of the other classes look like? Find out how often something happens to you in the forest, or what the trap has caught. This is part 3 finished: you have looked into six engines, and each time the question was the same. *What is it called, and how do I get there?*
