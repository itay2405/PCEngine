# Survive a new world

- **Goal:** You find a value again after everything has moved.
- **Needs:** never-run-out
- **Game:** practice
- **Minutes:** 7

## Why

Addresses don't last. Whenever a game starts, or loads a level, it asks Windows for new memory, and gets it somewhere else. Your ammo is then at another address, and the old one belongs to nobody.

But the game itself has to find your ammo too. It begins at a place that never changes, inside its own file. There it has noted where the world is. In the world stands where the player is, in the player where the weapon is, and in the weapon is the ammo. A noted address is called a **pointer**. Following one after the other is a **path**.

```object
Practice64.exe
!g_world | always here | -> World
World
8 | player | -> Player
Player
28 | weapon | -> Rifle
Rifle
8 | ammo | 30
= Every box can be anywhere. The arrows still lead there, because the game keeps them right.
```

## Do

1. Right-click your kept ammo in [Values](pce:values) and choose *Find pointer paths*.
2. Use the first path.
3. Press N in the game: a new world, everything is somewhere else. If your ammo is still right, the path works.

## Hints

1. A search for paths looks through all pointers of the game. In this small one it takes a second, in a big one minutes.
2. Shorter paths are better: fewer steps that could change. That is why the first is the best guess. If it leads somewhere wrong after N, take one beside which the right number stands.
3. Right-click *Ammo* in *Values*, *Find pointer paths*. In *Pointer paths*, double-click the first line, so that the kept value uses it. Press N in the game.

## What happened

A path is not an address, but directions for getting there. After every restart PCEngine follows it anew.

PCEngine often does this without being asked: in *Values*, a value whose place starts with a file name has already got such a way. In games that tell their names it is even easier: there it says `Player.Weapon.Ammo`, and nobody searches for anything. That is part 3.

It breaks when the makers put something new in front of the ammo. Then the last step is wrong by a few bytes. Repairing that is part 8.

## Question

Your path starts at an address in the heap instead of in the game's file. What will happen after a restart?

- [ ] It works as before → Only the game's own file has places one can rely on. The heap is handed out anew.
- [x] It leads nowhere, because its beginning has moved → Right. A path is as good as its first step.
- [ ] The game crashes → No. PCEngine only looks, and finds nothing there.

## On your own

Find a way to something in a game of yours, close the game, start it again, and see whether it still leads there. Two restarts are a better test than one.
