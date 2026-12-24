# Performance

Turns frames into decisions: how the game runs, what limits it, which cap it can hold and what to change.

- **Offers:** `FrameStats`, `TargetKeeper`, `Diagnosis`, `Advisor`, `GameSettings`, and `IAmdDriver` for whoever talks to the driver. For changing a game by talking:
  - `Orders` understands a few phrases, and only when they are all that has been said. A new one is a line there and another in its tests, with what sounds like it and is not.
  - `Proposals` says what can be changed and how it is now, checks what somebody asks for against that and the rules of `Advisor`, and puts it in words for the player.
  - `Trial` compares how the game ran before a change and after, minute by minute: a difference counts when it is larger than those from one minute to the next. No verdict is better than a wrong one.
- **Knows:** Games.
- **Must not:** call Windows directly, or know about mods and trophies.
