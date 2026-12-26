# Give me this

- **Goal:** You find out how a game numbers its things, and give yourself any of them.
- **Needs:** call-it-yourself, text
- **Game:** workshop
- **Room:** things
- **Minutes:** 12

## Why

For you a thing has a name: *Silver key*. For the game it mostly has a number. A **table** somewhere says which number belongs to which name, price and picture. Whoever finds this table knows everything there is, including what nobody has found yet.

And there is nearly always one function that everything goes through: chests, traders, rewards. It gets the number of the thing, and how many.

```chain
G: a coin on the ground > !AddThing(3, 1) > your bag
A chest > !AddThing(21, 1) > your bag
You > !AddThing(33, 1) > your bag
= One door for everything.
```

How do you find this function? With what you know already: look at who writes the number of coins, and go back to whoever called. Or stop there and read what was handed over.

## Do

1. Stop at *AddThing* and press G. Which number does the copper coin have?
2. Find the table: search the [Strings](pce:strings) for *Silver key*, and look at who uses this text. Beside each name stands its number.
3. Call *AddThing* yourself: one silver key, five healing potions.

## Hints

1. In the menu of the text choose *Show references*. It is used by a table, not by code: the address of the name stands in it, and just before it the number.
2. Open the place in the table in [Object](pce:inspect). Each entry takes 24 bytes, 18 in hex: number at 0, name at 8, price at 10. The next entry begins at 18.
3. The silver key is 33, the healing potion 21. *Functions*, AddThing, *Call it…*: `33 1`. Once more: `21 5`.

## What happened

You read a table that the makers wrote, and used their own function. That is why the bag shows the right names and nothing is broken.

In games that keep their names it is easier still: [Cheats](pce:cheats) knows many of these functions, and offers all things by name.

> Some things aren't meant for a bag: test items, or things of another chapter. A game may save them and not be able to load them any more. Keep a copy of your save.

## Question

You type a number that doesn't exist in the table. In this room nothing happens. Why?

- [x] AddThing looks it up first and stops if it finds nothing → Yes: `if (!thing) return;`. Not every game is that careful.
- [ ] PCEngine checks it → It doesn't know the table.
- [ ] The number is added to the bag, but invisible → Look at the function: it goes back before that.

You know that your sword is number 26, but not where the table is. How do you find it?

- [ ] Search for 26 → That stands in memory many thousands of times.
- [x] Search for the name as text and see what points to it → Right. A name is much rarer than a number.
- [ ] Read the whole program → You'll be done in a few years.
