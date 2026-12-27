# Whose function is it?

- **Goal:** You change a function so that only you are hit by it, without writing any code.
- **Needs:** one-plan-many-monsters, a-weapon-out-of-nothing
- **Game:** daggerfall
- **Minutes:** 15

## Why

In part 1 you met the problem: turn the damage off, and nobody can be hurt any more. Later you will learn to ask in code "is this me?". But often the makers have asked already. You only have to find the place.

`DecreaseHealth` takes health away. It is written once, in the class that everybody is built on. At its end it calls `SetHealth`, and *that* one exists twice:

```object
DaggerfallEntity
| DecreaseHealth | calls SetHealth
PlayerEntity
!| SetHealth | the player's own
EnemyEntity
| SetHealth | the monsters' own
```

The makers needed that: when a monster has no health left, it falls over. When you have none left, a film plays. So each class got its own version. This is called **overriding**: the same name, but whose function runs depends on whose health it is.

```chain
DecreaseHealth > whose health? > !PlayerEntity.SetHealth
DecreaseHealth > whose health? > EnemyEntity.SetHealth
```

For you that is a gift. Change the one in `PlayerEntity`, and it is yours alone.

## Do

1. Save your game first.
2. Find `SetHealth` of `PlayerEntity`, and read its code. What does it do, and what does it answer? Do you find the god mode of the last lesson in it?
3. Make it do nothing. In the menu that line is grey: the function answers something, a number. There is another line for that.
4. Let a monster hit you. Then hit the monster. Only one of you may lose anything.

## Hints

1. Right-click the function: *Read its code* shows what it does, as a programmer would write it.
2. A function that has to answer can't just do nothing: whoever called it is waiting for a number. But it can always answer the same, without doing anything else.
3. In *Classes*, choose `PlayerEntity`, right-click `SetHealth`, *Always answer…*, and type 100. The function now answers 100 at once, and never gets to the line that changes the health.

## What happened

The damage still comes. `DecreaseHealth` works out what is left, and calls `SetHealth` with it. The monsters' version writes the number. Yours answers at once, and the number stays where it was.

But look at what else is gone: healing calls `SetHealth` too. You can't be healed any more. Each place that you change has its own side effects, and the question is always the same: **who else comes along here?** [Who uses it](pce:refs) and [Callers](pce:callers) tell you.

| Where | You | Monsters | Side effect |
|---|---|---|---|
| hold the number | safe | normal | a very strong hit can still kill you in between |
| `DecreaseHealth` does nothing | safe | safe | fights never end |
| your `SetHealth` always answers | safe | normal | healing doesn't work either |
| god mode of the makers | safe | normal | none: it was made for this |

Now you know why the last line of the table is worth looking for first.

## Question

In another game you want the *villagers* to be safe, and nobody else. There is a class `Villager`, built on `Creature`, but it has no `SetHealth` of its own: it uses that of `Creature`. What now?

- [ ] Change that of `Creature` → Then everybody who has no version of their own is safe.
- [x] The shared function has to ask who it is → Yes. That is what the lesson *You, not them* is about.
- [ ] It can't be done → It can, it only takes a little more.

## On your own

Which functions does `PlayerEntity` have in its own version, and `EnemyEntity` too? Each of them is a place where the makers have already told you and them apart.
