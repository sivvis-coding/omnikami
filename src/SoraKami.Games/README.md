# Games

Reads the game folders in `games/` and turns them into validated `GameProfile` objects.

- **Offers:** `GameCatalog.Load`, `GameProfile`, `GameProfile.Generic` for games without a folder.
- **Also offers**, because every module needs the same ones: `SafeFile` (files that survive a dead battery), `SafePath` (rules for names that come from strangers) `PlayerException` (a message ready for the player) and `Download` (big files whose hash is known beforehand).
- **Knows:** nothing else. Every other module may use this one.
- **Must not:** touch the disk outside the paths it is given, or the network except in `Download` with the address it is given, or contain the name of any game.

Game folders come from anybody, so they are untrusted: every path and link is checked here, once.
