# What can go wrong

- **Goal:** You can't lose a save any more, and you know where cheating hurts others.
- **Game:** none
- **Minutes:** 6

## Why

Changing a running game is like working on an engine while it runs. Mostly it is fine. Three things can go wrong, and all three can be prevented.

**The game crashes.** You wrote into something that wasn't the number you meant, or a cheat changed code the game needed. Nothing on your computer is damaged: the game ends, and starts again as always. What you did since the last save is gone.

**The save is spoiled.** This one is worse, because it stays. A game writes down whatever it holds in memory. If you gave yourself item number 90000 and there is none, it may save that, and then fail to load it. So: a copy of the save before you begin.

**Other people are there.** In an online game a cheat takes something from people who wanted to play a fair game. It is also the quickest way to lose your account: games with a protection notice tools like this one, and a ban is usually for ever.

```draw
box 0 0 28 13 Alone, offline
box 36 0 28 13 With friends who know
box 72 0 28 13 Against strangers
text 3 16 yours to change
text 39 16 ask them first
text 76 16 leave it alone
```

> PCEngine warns you when a game has a protection against cheating, or when it is online. It doesn't stop you: it is your computer. But it contains nothing to hide from such a protection, and this course doesn't teach that.

## Do

1. Choose a game that you play alone, and find where it keeps its saves. Mostly that is a folder in *Documents*, *Saved Games*, or `%AppData%` (type that into the address line of the Explorer).
2. Copy the whole folder to another place, and write the date into its name.
3. Try it out: move the original aside, put the copy there, and start the game. Only a copy that was loaded once is a copy.

## Hints

1. On the page [PCGamingWiki](https://www.pcgamingwiki.com) nearly every game has a line "Save game data location".
2. Is the game on Steam? Then Steam may bring an old save back from its cloud. While you try things out, switch off *Steam Cloud* in the game's properties.
3. Close the game. Press the Windows key and R, type `%AppData%` and press Enter. One folder up are *Local* and *LocalLow*, where many games keep theirs. Copy the folder with the game's name.

## What happened

You now have a way back, and that is worth more than any care you could take. People who have one try more, and learn faster.

PCEngine has a way back of its own for what it changes in memory: everything goes back when you detach, and *Ctrl+Z* takes back the last change. But that is only for memory. What the game has written into its save stays there.

## Question

You gave yourself 2 billion gold. The game saved, and now it crashes whenever it loads. What helps?

- [ ] Detach PCEngine → The number isn't in memory any more, it is in the save.
- [x] The copy of the save from before → Yes, and nothing else as surely.
- [ ] Install the game again → That mostly leaves saves alone, and the broken one with them.

## More

- [PCGamingWiki](https://www.pcgamingwiki.com): where games keep their saves and settings
