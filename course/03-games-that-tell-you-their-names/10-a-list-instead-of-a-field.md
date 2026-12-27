# A list instead of a field

- **Goal:** You find a value that has no field of its own, because it lies in a list under a word.
- **Needs:** from-the-world-to-you, a-bag-that-grows
- **Game:** any
- **Minutes:** 15

## Why

You look at your body, go through all parts, and find no field `Health`. Not every game is made like the ones before. In big games there are fifty things that can go up and down: health, armour, hunger, cold, luck. Makers don't like to write fifty fields. They write **one list**:

```object
Stats: a list of 50
[0] | Name = Strength | Value = 12
[1] | Name = Luck | Value = 3
![2] | Name = Health | Value = 100
[3] | Name = Hunger | Value = 41.5
= Which one it is, says the word beside it, not its place.
```

What does that mean for you?

- Searching for the number works as always: memory doesn't care.
- But the third place is a bad address. If the makers add a stat, or the list is filled in a different order, the health is fourth, and your cheat makes you lucky for ever.
- The **word** beside it is the good address: `Stats[Health].Value`. Whoever goes by the word finds it wherever it lies.

You have met such lists already: they are arrays, or **maps**, in which a key leads to a value. They only have a word in each row.

Unreal has a ready-made system for this, called *Gameplay Abilities*. There each number is an *attribute* and has two values: the **base** and the **current** one. A potion that gives +20 for a minute changes only the current one. If you change that, the game works it out anew at the next chance, and your change is gone. Change the base, and it stays.

## Do

1. Open an Unreal game in which you play alone.
2. Find a list whose rows have a word or a key in them: ammunition by type, stats by name, things by number.
3. Keep a value of one row, in such a way that the address has `[` in it.

## Hints

1. Search for a number you see, as always. For a hit that belongs to you, [Search](pce:search) says whose it is, with the way that leads there.
2. In [Object](pce:inspect), fields that hold a list say so: *Array*, *Map*, and how many. A double-click opens it, and the rows show their words.
3. When the hit says something like `me.Inventory.Ammo[Shotgun].Count`, keep it: PCEngine writes that way into *Values*. Fields without a word get their number in the row instead, which holds only as long as the order stays.

## What happened

You know now three ways to say where something is, from bad to good:

| Address | Breaks when |
|---|---|
| `1F3A2B40` | the game starts anew |
| `me.Stats[2].Value` | the order changes |
| `me.Stats[Health].Value` | the makers rename it: hardly ever |

The same question comes up in every game: **what stays the same?** Whoever answers that well makes cheats that last. That is what part 8 is about.

## Question

Your cheat holds `Stats[2]`. After an update your luck is always 100, but you die. What happened?

- [ ] PCEngine is broken → It does what you told it: hold the third row.
- [x] The makers put something into the list before Health → Yes. The third row is another one now.
- [ ] The game noticed it → Then you wouldn't have endless luck.

You write 500 into the *current* value of an attribute, and a second later it is back at 100. What do you try?

- [x] The base value → Right. The current one is worked out from it.
- [ ] Writing faster → That works sometimes, but you are fighting the game instead of understanding it.
- [ ] Another game → You were nearly there!

## On your own

Does your game have a table of all weapons, with damage and price? Such tables are lists of rows as well. In Unreal they are called *DataTable*. Look for that word in [Classes](pce:classes).
