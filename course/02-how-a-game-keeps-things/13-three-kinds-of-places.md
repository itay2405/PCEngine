# Three kinds of places

- **Goal:** You look at an address and know what kind of place it is.
- **Needs:** the-treasure-moves
- **Game:** workshop
- **Room:** places
- **Minutes:** 9

## Why

Memory isn't one big heap of boxes. It is divided, and each part has its purpose. You can see it from an address if you know what to look for.

```object
The program's file
where | begins with its name | Workshop64.exe+...
holds | code, fixed numbers | always the same place
The heap
where | anywhere | 1AA5A38E774
holds | objects, lists, texts | new with every start
The stack
where | near the top | 5B167BFAF0
holds | notes of a function | for a moment
= The three kinds you will meet.
```

**The file.** The game's *.exe* and its *.dll* files are loaded into memory. In them is the code, and a few numbers that exist exactly once. They are the fixed places from which paths begin.

**The heap.** Whenever the game needs something new, an enemy, a list, a text, it gets a piece of the heap. Nearly everything that you look for is here.

**The stack.** Every function needs a place for notes while it works: where it was called from, what it just counted. These notes lie on top of each other like plates. As soon as the function is done, its plate is free, and the next one writes over it.

> An address on the stack is hardly ever worth keeping. In a moment something else stands there.

## Do

1. Three numbers, three kinds of places. Find all three. Space counts them up together, so you can search 11, 22 and 33, then 12, 23 and 34.
2. Look at the place of each in [Values](pce:values), and in the [Memory map](pce:map).
3. Set all three to 100.

## Hints

1. Begin with *New search* for each of them.
2. The one on the stack may look unusual, and the search may list it last. It is a real number all the same: in this program the function never ends, so its plate stays.
3. Search 11, press Space, search 12: keep the one at *Workshop64.exe+...*. The same with 23 and 34. Type 100 into all three.

## What happened

You saw all three kinds. From now on a look at the address tells you something: a name in front means fixed. Without a name it is heap or stack, and needs a path.

Parts of memory also have rules: code may be read and run, but not written. Numbers may be written, but not run. PCEngine changes the rule for a moment when you change code, and puts it back.

## Question

You find your health at `game.exe+3F2A10`, without any path. What does that tell you?

- [ ] Nothing special → It is worth a lot.
- [x] There is exactly one of it, and it will be there again after a restart → Yes. That is common in old and small games.
- [ ] It must be a copy → It may be. But the place doesn't say that.

A value sits on the stack. What do you do with it?

- [ ] Keep it, it is the real one → It is a note, made for a moment.
- [x] See which code wrote it, and where that code got it from → Right. The note came from somewhere.
- [ ] Look for a path to it → It would lead to whatever stands there next.
