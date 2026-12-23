# Games

Reads the game folders in `games/` and turns them into validated `GameProfile` objects.

- **Offers:** `GameCatalog.Load`, `GameProfile`, `GameProfile.Generic` for games without a folder.
- **Knows:** nothing else. Every other module may use this one.
- **Must not:** touch the disk outside the folders it is given, or contain the name of any game.

Game folders come from anybody, so they are untrusted: every path and link is checked here, once.
