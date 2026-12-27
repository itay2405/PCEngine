# Objects that walk away

- **Goal:** You see an object move to another place while the game runs, and keep a value in a way that doesn't care.
- **Needs:** health-by-its-name, the-treasure-moves
- **Game:** thrive
- **Minutes:** 15

## Why

In C++ an object stays where it was made until it is thrown away. In **.NET**, the world of C#, it doesn't. There somebody goes round and tidies up: the **garbage collector**.

```object
Before
1000 | your cell |
1100 | (nobody needs this any more) |
!1200 | your species |
After the tidying
1000 | your cell |
!1100 | your species |
1200 | something new |
= The gap is gone. Your species moved, and nobody told you.
```

The programmer notices nothing: the collector moves the object *and* corrects everything that points to it. But your list of addresses isn't a part of the game. Nobody corrects it. You look at 1200, and there is something else now. If you write there, you change something you don't know.

This can happen many times a minute. An address you found by searching is good for a few seconds here.

There are two ways out:

- go to the object anew each time, by a way with names, beginning at something that stays: a **static** field. It belongs to the class, and there is only one.
- ask the runtime for a **handle**: a fixed place in which it always writes where the object is now. PCEngine takes one when there is no way with names.

You can see this in *Thrive*, a free game by volunteers: you begin as a single cell, and become a species. It is made with Godot, but written in C#.

## Do

1. Get Thrive from [its page](https://github.com/Revolutionary-Games/Thrive/releases), start a new game, and open it [here](pce:games).
2. Look at the top right in the game: your *population*. Find that number, by searching or by name.
3. Keep it by its **name**. Its address in [Values](pce:values) must begin with `@`.
4. Double-click the value: *Object* shows your species, and in its title the address it has at this moment. Write it down. Play for a few minutes, and look again.

## Hints

1. The class of the world is called `GameWorld`. It knows which species is yours.
2. In [Classes](pce:classes), choose `GameWorld`, right-click `PlayerSpecies`, *Show it in a living object*. A double-click leads to your species. `Population` is one of its fields.
3. In *Values*, press *Add an address…* and type `GameWorld.PlayerSpecies.Population`. That is the way: from the world to your species to the number.

## What happened

Sooner or later there is another address in the title: the collector was there. The number is still the right one, because PCEngine went along. Look with [Memory](pce:hex) at the address you wrote down, and you find something else there.

PCEngine doesn't write down where the object *is*, but how to *get there*, and goes there for each look. Where there is no way with names, it asks for a handle. In older tools you would now have to learn how to find the code that reads the number, and to steal the address there. That still works, and part 5 has shown you how. Here you don't need it.

> Unity games are written in C# too. Why did the address in Daggerfall stay good? Unity uses another collector, one that throws away but doesn't move.

## Question

In another tool you wrote down the address of your gold. Suddenly it shows 1,953,066,601. What do you do?

- [ ] Write the right number → You don't know what lies there now. The game may crash.
- [x] Forget it, and go by the name → Yes. The object is somewhere else, and that place belongs to somebody else.
- [ ] Wait until it comes back → It won't. Nothing goes back to an old place on purpose.

What does the collector do with an object that nothing points to any more?

- [x] It throws it away → Right. That is its real work. The moving only fills the gaps.
- [ ] It moves it to the end → Why keep what nobody can reach?
- [ ] It asks the game → It decides alone. That is what makes C# so comfortable.

## On your own

The makers of Thrive have left a menu of cheats in the game. Look for `CheatManager` in *Classes*. Its fields are static: you can switch them without any object. Then find out how the menu opens in the game itself.
