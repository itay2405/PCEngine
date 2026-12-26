# Always yes

- **Goal:** You make a function always give the answer that you want.
- **Needs:** three-questions, open-the-chest
- **Game:** workshop
- **Room:** guests
- **Minutes:** 8

## Why

Many questions of a game are functions of their own: *CanAfford*, *IsDead*, *HasKey*, *IsUnlocked*. They answer yes or no, and are asked in many places: when you click, when the button is drawn, when it is paid for.

You could look for each of these places and turn each jump round. But it is much easier to change the answer. It lies in `rax` when the function ends, and for yes or no only the lowest byte counts, which is called `al`. So the whole function can become two lines:

```chain
!mov al,1 > ret
= "Yes. Go back." Whatever stood behind it never runs again.
```

That is all that *Always answer…* does. For a number it is `mov eax,number`, and for a function that should do nothing it is only `ret`.

## Do

1. Look at *MayEnter* in [Pseudocode](pce:pseudo): what does it ask?
2. Make it always answer yes. In *Code* this is in the menu under *The whole function*.
3. Watch the room: twenty guests in a row have to come in.

## Hints

1. *Pseudocode* and *Functions* have the same choice in their menus.
2. *Always answer…* takes `yes`, `no`, a whole number like 5, or one with a comma like 5.0.
3. *Functions*, type MayEnter, right-click it, *Always answer…*, type yes, Enter.

## What happened

Six bytes, and every guest comes in. *Changes* at the top of PCEngine lists what is different from the original, and puts it back with a click. And PCEngine adds one instruction that counts, so that you can see whether the function is ever asked.

It fails when the function does more than answer. A `BuyItem` that answers "did it work?" also takes the money and puts the thing in your bag. If you replace it by "yes", the game believes that you bought it, and you have nothing. So always read first.

## Question

`GetPrice` answers with a number. You let it always answer 0. What may go wrong?

- [ ] Nothing, 0 is a number like any other → For buying, yes. But think of selling.
- [x] Your own things are worth 0 as well when you sell them → Often it is one and the same function for both.
- [ ] The game divides by the price and crashes → Possible, but rare.

Why don't you change `IsDead` to "always no"?

- [x] It also answers for your enemies → Yes: then nobody can die. You need somebody who looks who is asked about.
- [ ] It isn't a function → By its name it is one.
- [ ] A game never asks for that → It does all the time.
