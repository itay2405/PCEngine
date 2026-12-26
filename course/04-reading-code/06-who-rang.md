# Who rang?

- **Goal:** You know what the stack is, and find out who called a function.
- **Needs:** what-a-function-gets
- **Game:** workshop
- **Room:** alarm
- **Minutes:** 12

## Why

When a function ends, the program goes on where it was called. How does it know where that was? It wrote it down, on the **stack**.

Think of a pile of notes. Before a call, the address of the next line is put on top. `ret` takes the top note, and goes there. If the called function calls another, one more note comes on top. So the pile always holds the whole way back.

```object
The stack
!rsp | way back to Round's caller | 7FF7..D98D
= Round is running. One note lies there: where Round was called.
---
The stack
!rsp | way back to Round | 7FF7..E9EE
8 | way back to Round's caller | 7FF7..D98D
= Round has called Watch3. A new note lies on top.
---
The stack
!rsp | way back to Watch3 | 7FF7..907D
8 | Watch3's own numbers | 14 17 20
60 | way back to Round | 7FF7..E9EE
68 | way back to Round's caller | 7FF7..D98D
= Watch3 has made room for itself, and called Alarm. From here you can read the whole way back.
---
The stack
!rsp | Watch3's own numbers | 14 17 20
58 | way back to Round | 7FF7..E9EE
60 | way back to Round's caller | 7FF7..D98D
= Alarm has ended: `ret` took the top note and went there. Watch3 goes on.
```

`rsp` always holds the address of the top note. The stack grows downwards: a new note lies at a *lower* address.

Functions also keep their own small things there, for as long as they run. `sub rsp,50` at the beginning makes room, `add rsp,50` at the end gives it back. That is why you find numbers at `[rsp+20]`, and why they are gone a moment later.

PCEngine reads the pile for you. [Callers](pce:callers) shows the whole way: who called this, who called that one, and so on.

## Do

1. Stop the game at the first line of *Alarm*.
2. Press G in the room. In [Callers](pce:callers), read who called. The names of the six are Watch1 to Watch6.
3. Press *Run*, type the number of the one who rang, and press Enter.

## Hints

1. *Alarm* itself stands at the top of the list, with "here" beside it. The next line called it.
2. At the first line of a function, the way back is the very top note. In [Stack](pce:stack) it is the first line.
3. *Functions*, Alarm, right-click its first line, *Stop the game here*. Press G. The second line in *Callers* says for example *Watch4+4D*: it was number 4. *Run*, 4, Enter.

## What happened

You went backwards through a program. From "something hurts me" you get to "an arrow hurts me", from there to "the archer shoots", and each step tells you more about the game.

This is also how a shared function can be told apart: `Hurt` is called for you, for enemies, for barrels. Who called it makes the difference.

## Question

Why can't a pointer path start on the stack?

- [ ] The stack is too small → One note would be enough.
- [x] What lies there belongs to functions that are running just now, and is overwritten all the time → Yes. A moment later something else lies there.
- [ ] Nobody may read it → You just did.

A function begins with `sub rsp,28` and has no `add rsp,28` before its `ret`. What would happen?

- [ ] Nothing → `ret` takes whatever lies on top.
- [x] It would go "back" to a wrong address, and the game would crash → Exactly. Keep that in mind when you write your own code: leave the stack as you found it.
- [ ] The function would run twice → It can't even get back once.
