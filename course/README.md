# The lessons

Each lesson is one text file: `course/PART-name/NUMBER-id.md`. They come inside PCEngine, and *Learn* shows them. The plan and the bar are in [docs/COURSE.md](../docs/COURSE.md).

The **id** (the file's name without its number) is how progress is remembered. Don't change it. The number only gives the order.

## How a lesson is written

```markdown
# Title

- **Goal:** One sentence: what you can do afterwards.
- **Needs:** id, id
- **Game:** practice, workshop, assaultcube, any or none
- **Room:** the workshop's room, if it has one
- **Minutes:** 8

## Why
## Do
## Hints
## What happened
## Question
## On your own
## More
```

*Why, Do, Hints, What happened* and *Question* are needed. There are exactly three hints, and the third is the answer: somebody who follows it word by word gets there.

- `*Name*` for what stands on a button, in a menu or in a game. `**word**` for a new word where it is explained. `` `code` `` for code and bytes.
- `[Search](pce:search)` opens a panel, `[words](lesson:id)` a lesson, `https://` a page. `pce:search:A timer` also chooses what to look for.
- `> ` begins a remark. Lines that begin with `|` are a table, its first line the heading.

A question has choices, each with its reason, or an answer to type:

```markdown
What is 1E?
- [ ] 14 → That is E alone.
- [x] 30 → 16 + 14.

And 20 in hex?

= 32 | thirty-two
Two times sixteen.
```

## Pictures

They are drawn from text, in the colours of the user's theme. `---` begins the next step of a picture that moves, and `= ` a line below it.

| Word | What it draws |
|---|---|
| ` ```bytes ` | `64 00 00 00 : Health = 100 \| 1E 00 : Ammo = 30`. `!` points at a byte |
| ` ```object ` | a name, then `C \| health \| 100` for each field. `-> Name` as the value draws an arrow to that box. A fourth column marks a line from outside: `8 \| \| 30 \| rsp` |
| ` ```chain ` | `game.exe+10 > Player > !Health = 100` |
| ` ```plot ` | `Ammo: 30 29 28! 28` |
| ` ```draw ` | on a sheet 100 wide: `dot x y name`, `arrow x y x y name`, `dash …`, `line …`, `arc x y radius from to name`, `box x y width height name`, `text x y words` |

## How PCEngine knows that a task is done

Lessons in the workshop: the room judges itself (`practice/workshop.cpp`). All others have a line in `src/Ui/Tests.cs` that looks at the game. No line, and there is a button *I did it*. For practice and workshop lessons a check is needed, and a test of it in `src/SelfTest.Course.cs` or in the walk (`src/Ui/Shots.cs`), for a right answer and for a wrong one.

## Look at it

    build/dev/PCEngine.exe --selftest course 64              links, hints, questions, rooms
    build/dev/PCEngine.exe --shots build/looks looks-f       a picture of every lesson

Write plainly. One new idea in a lesson. Explain a word before you use it. Say when a method fails. In your own words: nothing is copied from other courses.
