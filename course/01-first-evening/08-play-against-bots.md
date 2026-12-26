# Play against bots

- **Goal:** You have a real shooter running, alone with bots, and PCEngine looks into it.
- **Game:** assaultcube
- **Minutes:** 8

## Why

The practice game was made to be easy. Real games weren't. So from here on you work in one: **AssaultCube**, a small shooter that is free, open source, and has been used for learning this for fifteen years.

A match against bots runs on your computer alone. Nobody else is in it, so nobody is cheated.

> Never use this in its online matches. Other people play there, and you would be banned. PCEngine only ticks these lessons off while you are alone with bots.

## Do

1. Get the game from [its own page](https://assault.cubers.net) and start it.
2. In its menu, switch off fullscreen under *Settings*, *Video*, so that both windows fit on the screen.
3. Then *Singleplayer*, *Bot Deathmatch*: how good they are, how many, and a map.
4. Choose it here under [Choose a game](pce:games). Escape in the game gives you the mouse back.

## Hints

1. This course was made with version 1.3. In another version the lessons work the same, but may not be ticked off.
2. AssaultCube is a 32-bit game. That means that its addresses are shorter; PCEngine sees it by itself.
3. Start AssaultCube, begin a bot match, press Escape, change to PCEngine, *Choose a game*, *ac_client*.

## What happened

PCEngine opened the game, saw that it is a program written in C++, and found names of its classes in it: `playerent` for a player, `botent` for a bot. The makers never meant to tell you. The names are left over from how C++ works, and you will meet them again and again.

## Question

Why bots, and not an empty map?

- [x] They shoot at you, so your health changes → And a number has to change to be found. They also have bodies, health and a place, like people.
- [ ] Bots are easier to find than walls → Perhaps, but that isn't what you need first.
- [ ] The game doesn't start without them → It does. You just wouldn't have much to look for.
