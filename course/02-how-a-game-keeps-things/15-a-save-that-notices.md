# A save that notices

- **Goal:** You change a save file, although the game checks whether somebody did.
- **Needs:** text, what-can-go-wrong
- **Game:** workshop
- **Room:** save
- **Minutes:** 15

## Why

Numbers don't only live in memory. When a game saves, it writes them into a file. Changing a file has one big advantage: it needs no running tool. And one disadvantage: you have to understand how the file is built.

The best way to learn that is **comparing**. Save, change one single thing in the game, save again, and look what is different.

```object
First save
name | Hero
gold | 250
!check | 1628
Second save, after finding 10 gold
name | Hero
gold | 260
!check | 1629
= The gold is where you expect it. But something else changed as well.
```

This *check* is a **checksum**: a number that is worked out from everything else in the file. When loading, the game works it out again and compares. If you only change the gold, it doesn't fit any more, and the game says: damaged.

It is no lock. It was invented to notice errors of the disk. The recipe is in the game, so anybody who finds it can do the same sum.

Here the recipe is as simple as it can be: **add up the numbers of all letters** in front of the word *check*.

## Do

1. Press S in the room, and open the file that it names in the editor of Windows.
2. Change the gold to 100000 and press L. The save is damaged.
3. Work out the right sum, and write it in. You don't have to do it by hand: [Scripts](pce:script) can count for you.
4. Load it.

## Hints

1. For the word AB the sum is 65 + 66 = 131. The semicolons count too, and everything stands on one line. Leave no space and no empty line behind it.
2. In *Scripts*, make a new one in Lua. `string.byte` gives the number of a letter, and a loop adds them.
3. Copy these lines into a Lua script and run it. The number that it prints goes behind `check=`.

```lua
local s = "name=Hero;gold=100000;"
local sum = 0
for i = 1, #s do
  sum = sum + s:byte(i)
end
print(sum)
```

## What happened

The game accepted a save that you wrote. Real games do the same with other recipes. They are called CRC32, MD5 or SHA, and nearly every programming language knows them. Which one it is, you find in the code that says "damaged": just before it, the sum is worked out and compared.

Some games also **encrypt** or **compress** their saves. Then the file looks like noise. But the game has to undo that when it loads, so in memory everything stands in plain sight. That is why most people change the number in the running game, and then let the game save.

## Question

You change the gold in a save, and the game says "damaged". What do you look for?

- [ ] The place where the gold is written a second time → Possible, but then it would rather be the old gold again.
- [x] A number at the beginning or the end that changes with every save, whatever you did → Yes, that is how a checksum gives itself away.
- [ ] Another game → No.

What is the easiest way to change the gold in a save that is encrypted?

- [x] Change it in the running game, and save → The game does the encrypting for you.
- [ ] Break the encryption → Possible, and mostly much more work.
- [ ] Encrypted saves can't be changed → The game itself does it all the time.

## On your own

Look at the saves of a game you have. Some are plain text: JSON, XML or lines like `gold=250`. Make a copy, and change one number.
