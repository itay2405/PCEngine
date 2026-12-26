# A bag that grows

- **Goal:** You know how lists are built, and why their contents suddenly are somewhere else.
- **Needs:** the-treasure-moves
- **Game:** workshop
- **Room:** lists
- **Minutes:** 12

## Why

How many things will a player carry? Nobody knows beforehand. So games use lists that can **grow**. Nearly all are built the same way, whether in C++, C# or Unreal:

```object
Bag
8 | things | -> Row of things
10 | how many | 3
14 | room for | 4
Row of things
0 | Stone | 3
8 | Rope | 5
10 | Apple | 7
18 | empty | -
= Three parts: where the things are, how many there are, how many would fit. The bag itself never moves, the row does.
---
Bag
8 | things | -> A new, bigger row
10 | how many | 5
14 | room for | 8
A new, bigger row
0 | Stone | 3
8 | Rope | 5
10 | Apple | 7
18 | Lamp | 2
20 | Arrow | 4
= The fifth thing didn't fit. The game takes twice the room, carries everything over, and throws the old row away.
```

If you had kept the apples by their address, you now hold a place that belongs to nobody. So a way to something in a list goes through the bag: *bag, row, third thing*.

Finding a list is easy once you know this: look for a small number that says how many you have, with a slightly bigger one behind it, and a pointer in front.

## Do

1. Find the bag. It says how many things are in it, and the amount of each is a number, too.
2. Put things in with A until it has grown once. Look what happened to the row.
3. Then have 99 apples and 99 of the fifth thing.

## Hints

1. Search the apples, press A until there are five things, and search again: the place you had shows nonsense. Compare the pointer in the bag before and after.
2. Each entry takes eight bytes: which thing it is, and how many. The third entry begins 16 bytes after the row's beginning, in hex 10.
3. Press A twice. Now search the number of apples, and the number of arrows after it: it is 16 bytes further on. Write 99 into both.

## What happened

You saw a list move house. It happens in every game, whenever you pick up one thing too many, and it explains many cheats that "worked until yesterday".

There is also the **dictionary**: a list in which every entry has a key, like "gold" → 250. It looks up things by name instead of number. PCEngine writes both kinds the same way: `bag[2].amount`, `stats["gold"]`.

## Question

A list says: how many 8, room for 8. What happens with the ninth thing?

- [ ] It is thrown away → Only in a game with a real limit.
- [x] The game takes a bigger row and carries everything over → Right, and every address into the old row is worthless.
- [ ] It is written behind the row → That would overwrite something else. Exactly that is what the "room for" prevents.

You set "how many" from 3 to 100, with room for 4. What do you get?

- [ ] 97 new things → Nobody put them there.
- [x] Nonsense, and probably a crash → The game now reads 96 entries behind the row, where other things live.
- [ ] Nothing → It believes you, that is the problem.
