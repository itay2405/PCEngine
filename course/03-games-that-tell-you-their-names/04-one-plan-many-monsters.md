# One plan, many monsters

- **Goal:** You look into the monsters around you, and change one of them, then all.
- **Needs:** health-by-its-name
- **Game:** daggerfall
- **Minutes:** 12

## Why

You are one object of the class `PlayerEntity`. What about the rat over there? Its class is `EnemyEntity`, and there are dozens of them in this dungeon, all built from the same plan.

Now look at the numbers: your health lies at 98, that of the rat as well. No accident. Both classes are **built on** a third one:

```object
DaggerfallEntity (what everything alive has)
94 | maxHealth |
98 | currentHealth |
PlayerEntity: all of that, and
| godMode |
| goldPieces |
EnemyEntity: all of that, and
| mobileEnemy |
```

The makers wrote "has health, can lose it" only once. This is called **inheritance**: a class takes over everything from the one it is built on, and adds its own.

For you it means two things. What you learn about one of them holds for the others. And a cheat for the *shared* class hits everybody, you too. You know that problem from [Only you](lesson:only-you-are-safe).

## Do

1. Look for `EnemyEntity` in [Classes](pce:classes), and find its live objects. How many monsters are waiting for you?
2. The list says what each one is called and how healthy it is. Find the strongest one, and open it.
3. Keep the health it has now, and set it to 1.
4. That was one. Now all: make a cheat after which every monster here dies from one hit. It belongs in [Cheats](pce:cheats), and it has to be switched on.

## Hints

1. *Find live objects* is the button beside the name of the class. A double-click opens one in *Object*. There, *Find a field* finds `currentHealth`.
2. Right-click that line in *Object*, *Keep this value*, and change it in *Values*. For the second half go back to *Classes*: a field of a class has a menu too, and one of its lines is about *all* objects.
3. In *Classes*, type `currentHealth` into *Filter fields and functions* and right-click it: *In all of them*, *Never above…*, and type 1. The cheat is written and switched on. It is this line: `limit("DaggerfallWorkshop.Game.Entity.EnemyEntity", "currentHealth", 1)`.

## What happened

With one line you reached every monster, also those you haven't seen yet, and those that appear later. Compare that with searching: to change forty monsters in part 1, you would have had to find forty addresses.

The line says exactly what it does: *of every EnemyEntity, currentHealth never goes above 1*. And because it names `EnemyEntity` and not `DaggerfallEntity`, you are left out.

## Question

You write the same cheat for `DaggerfallEntity`. What happens?

- [ ] Nothing: there is no object of that class → There is no one that is *only* that. But everybody who is built on it counts.
- [x] You die from one hit as well → Yes. You are a DaggerfallEntity too.
- [ ] It is the same → It is not: one more is hit, and that is you.

Why does your health lie at 98, just like that of a rat?

- [x] Both classes take it over from the same one → Right. Its fields come first, so they lie at the same place in all of them.
- [ ] All games do that → Only when the makers built it that way.
- [ ] The rat is a copy of you → They have different fields after the shared ones.

## On your own

What else does a monster have? Look for its level, and for what it carries. Can you find out what a skeleton drops before you fight it?
