# As if nothing had happened

- **Goal:** You can take back everything you changed, and know what stays.
- **Needs:** always-yes
- **Game:** workshop
- **Room:** asnew
- **Minutes:** 6

## Why

A good cheat can be switched off. That sounds easy, but it is the part that is forgotten most often. Before you change something, you have to know what was there.

PCEngine keeps that for you. Every changed line of code is written down with its old bytes. *Changes* at the top shows them all.

```object
What goes back by itself
Code | when you detach, or close PCEngine | yes
Hooks and their memory | the same | yes
Held values | they are let go | yes
What stays
A number you typed | the game goes on with it | until you change it
Anything the game has saved | on the disk | for good
= Code is only changed in memory. The game's files are never touched.
```

What if PCEngine itself is cut off, by a crash or a power cut? It writes down what it changes *before* it does so. When you open the game again, it finds the note and puts back what is still different.

And what if you close the game first? Then everything is gone anyway: next time its code comes fresh from the disk.

## Do

1. Change anything in *Quiet_*: turn a line off, or let it always answer 5.
2. Look at the room: it notices. Such a check is called a **checksum**. Part 10 is about how to deal with one.
3. Put everything back, so that the room says *as new*.

## Hints

1. *Ctrl+Z* takes back the last change, here as well.
2. A changed line is marked in *Code*, and its menu offers *Put back*.
3. *Functions*, Quiet_, right-click, *Make it do nothing*. The room says *changed*. Then *Ctrl+Z*.

## What happened

You left the program exactly as you found it, and a room that knows every byte agrees.

Get used to it when you try things out: change, look, put back, change something else. If you change five things at once and the game crashes, you don't know which one it was.

## Question

You typed 5000 gold, then you detached PCEngine. What does the game have?

- [ ] The old amount → Only code and held values go back.
- [x] 5000 → Yes. It is an ordinary number, and the game goes on with it.
- [ ] 0 → Nobody writes that.

You hooked a function and switched the script off. Why does PCEngine not throw the memory with your lines away at once?

- [ ] It forgets to → It does it a little later.
- [x] The game could still be in the middle of them → Right. A thread that comes back to memory that is gone crashes.
- [ ] So that you can switch it on again faster → A nice thought, but it is about safety.
