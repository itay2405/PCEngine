# A number that hides

- **Goal:** You find numbers that a game scrambles on purpose.
- **Needs:** find-your-health, numbers-in-disguise
- **Game:** practice
- **Minutes:** 8

## Why

Some makers don't want their money to be found. So before writing it down they mix it with a number that only they know: a **key**. When the game needs the money, it mixes again, and it is right.

The usual way is called **xor**: wherever the key has a bit set, that bit is turned round. Do it twice, and everything is as it was.

```object
Gems
you see | 5
the key | 1013904223
!in memory | 1013904218
= 5 can't be found anywhere. In memory stands what came out of the mixing.
---
Gems
you see | 6
the key | 1013904223
!in memory | 1013904217
= One more gem. The kept number even went down.
```

So neither "is exactly" nor "went up" helps. But something is always true: when the gems change, the kept number changes too. And if you know both numbers you saw, there is a key that explains both changes. PCEngine tries all the usual ways of mixing.

## Do

1. [Search for a hidden number](pce:search:A number the game hides) and type the gems you see.
2. Press J in the game and type the new number. Again, until one is left.
3. PCEngine says how it was hidden. Keep it, and type any number of gems you like.

## Hints

1. J finds one, two or three gems. Always type what the game shows, not what you expect.
2. If more than one is left after five rounds, change the number by more: press J several times before you search.
3. *A number the game hides*, type the gems, *Search*. J, type, search; J, type, search. Right-click what is left, *Keep this value*.

## What happened

PCEngine found the key by itself, and from now on mixes and unmixes for you: in *Values* you see 6, and you type 500, not 1013903915.

A simpler way around it is often to let the game do the work. Its own function for "earn gems" does the mixing. A cheat in the code, as in [Make it a cheat](lesson:make-it-a-cheat), doesn't care how the number is kept: five times as many earned is five times as many.

## Question

Why does "went up" not find a scrambled number that rises from 5 to 6?

- [ ] It does → Look at the picture: it went down.
- [x] After mixing, bigger can be smaller → Yes. Only "it changed" stays true.
- [ ] Scrambled numbers don't change → They do, with every gem.

Some games keep a second copy to notice changes. You change one of the two. What would a good cheat do?

- [ ] Change it more often → The other copy still disagrees.
- [x] Let the game's own code do the change, so that it writes both → Right. That is what part 10 is about.
- [ ] Give up → Never the answer in this course.
