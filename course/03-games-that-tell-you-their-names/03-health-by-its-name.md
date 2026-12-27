# Health by its name

- **Goal:** You find your health without a single search, and keep it for good.
- **Needs:** a-dungeon-of-your-own
- **Game:** daggerfall
- **Minutes:** 10

## Why

In the first part, finding your health took a search, a hit, a search, another hit. And after a restart it lay somewhere else.

Here it has a name. The makers wrote a **class**: the plan for one kind of object. A class says which values such an object has, and in which order they lie. Each value in it is a **field**.

```object
PlayerEntity (the plan)
10 | entityBehaviour |
18 | career |
20 | name |
94 | maxHealth |
!98 | currentHealth |
= On the left: how far from the start of the object the field lies, in hex.
```

The plan is always the same. Only the object that is built from it gets a new place each time. So PCEngine needs two things to find your health: where *you* are, and "98 further". Both have names.

## Do

1. Open [Classes](pce:classes) and look for `PlayerEntity`. Several have that in their name. Which one is you?
2. Choose it. There are over a hundred fields: use the box above them.
3. Right-click the field for the health you have now, and keep its value.
4. Look at what [Values](pce:values) says about where it is. Then change it, and look at the red bar.

## Hints

1. Names have parts with points in between, from big to small. The part at the end is the class itself. `...Entity.PlayerEntity` ends with it, the others go on.
2. Type `health` into *Filter fields and functions*. There are three: the most you can have, what you have, and a limit.
3. Choose `DaggerfallWorkshop.Game.Entity.PlayerEntity`, type `health` in the box above the fields, right-click `currentHealth` and choose *Keep its value*.

## What happened

In *Values* there is no bare address but a way: `@DaggerfallWorkshop.Game.Entity.PlayerEntity.currentHealth`. When you start the game tomorrow, PCEngine goes this way again: it looks for the one player there is, and takes the field of that name. No search, no pointer path, no restart to try it.

Why didn't you have to say *which* player? Because there is only one object of this class. That is so in most games: many enemies, one player.

```chain
the class PlayerEntity > the one object of it > !currentHealth
```

An update of the game may move `currentHealth` from 98 to A0. The name stays. That is why names are worth more than numbers.

## Question

After an update the health lies at A0 instead of 98. What happens to the value you kept?

- [ ] It shows nonsense → It would if PCEngine had remembered the 98.
- [x] It still works → Yes. PCEngine remembered the name, and asks the game anew where that is.
- [ ] You have to search again → That was in part 1.

What is the difference between a class and an object?

- [x] The class is the plan, the object is what is built from it → Right. One plan, any number of objects.
- [ ] None, there are two words for it → There is one class `Rat`, and ten rats.
- [ ] An object is bigger → Each object has the size that its class says.

## On your own

Do the same with the magic, the tiredness and the money. What are they called here? Not every name is the first one you would think of.
