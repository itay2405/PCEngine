# Find it after a restart

- **Goal:** Your list of values still works tomorrow, in a real game.
- **Needs:** health-in-a-real-game, survive-a-new-world
- **Game:** assaultcube
- **Minutes:** 5

## Why

Addresses are different every time a game starts. In the practice game you looked for a path by hand. PCEngine also does it by itself, in the background, as soon as you keep something: it looks for a way from a fixed place in the game's file to your value, and goes that way again next time.

You see whether it found one by the address in [Values](pce:values).

```chain
!0DF1C0EC
= A bare address. It is good until the game closes.
---
!ac_client.exe+18AC00 > +EC
= A way. The file is always there, at 18AC00 in it stands where you are, and EC further on is your health.
```

## Do

1. Look at your health in *Values*. Once a way is found, its place starts with *ac_client.exe*.
2. Close AssaultCube, start it again, and start a new match.
3. Open it here again. Your health is still in the list, and right.

## Hints

1. It takes a moment until a way is found. Point at the value to see its place.
2. No way after a minute? Right-click it, *Find pointer paths*, and use a short one that starts with *ac_client.exe*.
3. Keep your health, wait until its place starts with *ac_client.exe*, close the game, start it, begin a bot match, and choose it in PCEngine again.

## What happened

The list belongs to the game, not to one start of it. PCEngine keeps it, and works out every address anew.

The number after the file name, 18AC00, is the same on every computer that has this version of the game. That is how people share cheats: they share ways, not addresses.

## Question

Your friend has the same version of the game. You send `ac_client.exe+18AC00 > +EC`, and somebody else sends `0DF1C0EC`. Which one works for your friend?

- [ ] Both → The second is a place in *your* memory, today.
- [x] The first → It begins in the file that you both have.
- [ ] Neither, because the computers are different → The file is the same, and so is what stands where in it.
