# A weapon out of nothing

- **Goal:** You call the game's own functions, with things you give them, and one uses what the other made.
- **Needs:** what-the-makers-left-behind
- **Game:** daggerfall
- **Minutes:** 15

## Why

You want the best sword of the game. Could you write it into your bag, number by number? A sword is an object with forty fields: its picture, its weight, how worn it is, what it is worth. One wrong, and the game crashes when you open the bag.

But the game makes swords all the time, for every chest and every monster. So there is a function for it. **Let the game do it.** You only say what you want.

```chain
"Katana" and "Daedric" > CreateWeapon > !a new sword
a new sword > AddItem > !your bag
= Two functions. What the first one answers, the second one gets.
```

Functions of a game belong to two kinds:

- some belong to the **class** itself (*static*). You just call them, like the console in the last lesson.
- others belong to an **object**. "Add an item", but to whose bag? You have to say it.

## Do

1. Look for the class `ItemBuilder`, and in it for the function that makes a weapon. It wants to know which one, and of what material.
2. Call it. Ask for a katana, made by the Daedra. It answers with the address of a sword that didn't exist before.
3. That sword belongs to nobody. Find *your* bag: you are an object, and one of your fields is called `items`. Open what it leads to.
4. Give the sword to the bag, with its own function. Then look into your bag in the game.

## Hints

1. *Call it…* on `CreateWeapon` shows which words it knows. Put a `;` between the two.
2. The bag: in *Classes*, right-click `items` of `PlayerEntity`, *Show it in a living object*. A double-click on the line opens the bag itself. The button *Functions* above it shows what this one bag can do.
3. `CreateWeapon` gets `Katana;Daedric`. Then the bag's `AddItem`, *Call it…*. It wants three things: the sword, where to put it, and yes or no. The address of your sword stands there already, because it is the last thing that was made. Behind it write `Front` and `false`, so that it reads like `297FEB5EEA0;Front;false`.

## What happened

The game made that sword the way it makes all of them. It has the right weight, the right price, and it is saved with your game.

Why did the bag matter so much? There are more than fifty bags in this dungeon: one for each monster, and some that lie around. If you call `AddItem` without saying on which one, PCEngine asks you.

The game doesn't know that a cheat was involved. No number was forced. That is why called functions are often the cleanest way: the game keeps its own books.

*Front* and *Daedric* are words of an **enumeration**: a list in which each word stands for a number. In memory there is only the 9 for *Daedric*. PCEngine knows the list, because the game has it.

> Call such functions while the game runs normally, not in the middle of loading. PCEngine runs them on the game's own thread, between two pictures, so that nothing gets in each other's way.

## Question

`AddItem` belongs to an object. What happens if you call it on the bag of a monster?

- [ ] It doesn't work → A monster's bag is the same kind of object as yours.
- [x] The monster has the sword → Yes. And you get it when you beat the monster.
- [ ] You get the sword → The function only knows the bag that you called it on.

Why not simply write a 9 into the material of your old sword?

- [ ] That is not possible → It is, and part of it would work.
- [x] The name, the price and the damage are worked out when the sword is made → Right. You would have a sword that is half one thing and half the other.
- [ ] The 9 stands for something else → It stands for Daedric.

## On your own

`ItemBuilder` can do more: armour, clothes, potions, whole sets. And `DaggerfallUI` has a function `AddHUDText`: give it a text and a number of seconds.
