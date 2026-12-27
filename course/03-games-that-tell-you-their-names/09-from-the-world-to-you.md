# From the world to you

- **Goal:** You know the way from the engine to your body in any Unreal game, and keep a value along it.
- **Needs:** health-by-its-name, the-treasure-moves
- **Game:** any
- **Minutes:** 15

## Why

Unity gives makers a lot of freedom: where the player hangs is up to them. **Unreal** is stricter. It was made for shooters, and its makers fixed once and for all how a match is built. That is why the same way leads to you in nearly every Unreal game:

```chain
the engine > the world > the game instance > LocalPlayers[0] > PlayerController > !Pawn
= Each step is a field with a name that Epic gave it, not the makers of the game.
```

- The **world** is the level with everything in it.
- The **game instance** lives from the start of the program to its end, across all levels.
- A **local player** is somebody who sits at this computer. Usually one.
- The **controller** is your will: it takes the keys and the mouse.
- The **pawn** is your body. When you die, the controller stays and gets a new body.

This separation of will and body is what you meet everywhere: get into a car, and the controller has another pawn. A bot is a pawn too, with a controller that belongs to the computer.

PCEngine goes this way by itself, and calls its end `me`. So `me.Health` is *the field Health of the body I have right now*, whichever that is.

What hangs on the body? Often the health doesn't lie in the pawn itself but in a **component**: a part that can be put on any body, such as "has health", "can swim", "carries things".

```object
BP_Hero (your body)
| Mesh | how it looks
| CharacterMovement | how it walks: MaxWalkSpeed, JumpZVelocity, GravityScale
!| HealthComponent | made by the makers of this game
= One body, many parts. CharacterMovement has the same name in nearly all Unreal games.
```

Names that begin with `BP_` or end in `_C` are **Blueprints**: classes that weren't written in C++ but drawn, with boxes and lines, in Unreal's editor. [Drawn, not written](lesson:drawn-not-written) is about them.

## Do

1. Open an Unreal game in which you play alone, and get to where you have a body.
2. Look at your own body in [Object](pce:inspect), and go from there to one of its parts.
3. Keep a value of your body or of one of its parts, so that its address begins with `@me.`

## Hints

1. *Games* says which of yours are made with Unreal. [Classes](pce:classes) shows your body when you look for the class whose name has *Player*, *Hero* or *Character* in it and ask for its live objects.
2. `CharacterMovement` is there almost always. In it is `MaxWalkSpeed`: how fast you may walk, 600 in many games. The unit is centimetres per second.
3. In [Values](pce:values), press *Add an address…* and type `me.CharacterMovement.MaxWalkSpeed`. Change it to twice as much, and walk.

## What happened

You wrote an address that you never searched for. It works because the makers of an engine once decided what things are called, and thousands of games have kept to it.

After a death, after a new level, after a restart: `me` is worked out anew each time. It is the pointer path of part 1, but with names instead of numbers. If an update moves a field, the name leads to the new place.

> In a game with others, the server decides how fast you may be. It sees you run too fast, and puts you back, or throws you out. In such a game this number in your computer is only a wish. More in part 6.

## Question

You get into a car. Which part of the way changes?

- [ ] The world → You are still in the same level.
- [ ] The controller → That is your will. It only steers something else now.
- [x] The pawn → Yes. And so `me.Health` is suddenly the health of the car, if it has one.

Why is `me.CharacterMovement` found in so many games?

- [x] It belongs to the engine, not to the game → Right, and that is why you know a hundred games when you know one.
- [ ] By chance → No chance: the class comes with Unreal.
- [ ] Because PCEngine puts it there → PCEngine only reads.

## On your own

What else is in `CharacterMovement`? Find the number for jumping, the one for gravity, and the one that says how well you can steer in the air. Try each alone before you change two at once.
