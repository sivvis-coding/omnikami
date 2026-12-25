# Performance

Turns frames into decisions: how the game runs, what limits it, which cap it can hold and what to change.

- **Offers:** `FrameStats`, `TargetKeeper`, `Diagnosis`, `Advisor`, `GameSettings`, and `IAmdDriver` for whoever talks to the driver. For changing a game by talking:
  - `Orders` understands a few phrases, and only when they are all that has been said. Another way to say one of them is a line there and another in its tests, with its opposite and what sounds like it and is not. Something new to ask for is also an `Order`, and `Tuning.Obey` in App has to do something with it.
  - `Proposals` says what can be changed and how it is now, checks what somebody asks for against that and the rules of `Advisor`, and puts it in words for the player. Another option of a game goes in `Option`, in `Names` and in the lists of the schemas, and the tests tell what is missing. Another one of the driver goes in `DriverState`, in the table of `Proposals` and in `Adlx`.
  - `Trial` compares how the game ran before a change and after, minute by minute: it is sure of a difference when it is larger than those from one minute to the next, and until then it says that it may be chance.
- **Knows:** Games.
- **Must not:** call Windows directly, or know about trophies or how a mod gets into a game. What a mod needs of its game comes in the game folder.

## The limit of the driver does not hold every game

Measured apart with PresentMon on a ROG Xbox Ally X, with v0.2.1, in the menus: Dead Cells ran at 104–119 FPS with a limit of 40, and Stellar Blade at 35–46 with 30, borderless, or 29–36 in exclusive full screen. **Why is not known.** Dead Cells presented as `Composed: Copy with GPU GDI`, and Lossless Scaling was open; nobody has tried without either. Until then `GameSession` only notices it: two windows in a row more than 15 % over the limit are a game that ignores it.
