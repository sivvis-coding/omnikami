# Mods

Installs a mod into the game folder and takes it out again, leaving the game as it was. The ones that it did not put there, whether by hand or with Vortex, it takes out and gives back.

- **Offers:** `ModInstaller`. `Ask` says what the player should agree to before installing one, and `AskOut` before taking out one that is not from here; the screens only show it. `Found` tells apart the ones in the game (`FoundMods`), and what is taken out waits in a private folder (`Shelf`). Everything goes next to the program, except in the games made with Unreal: what is known of those is all in `Unreal`. `DownloadFinder` recognises the recommended ones in Downloads and says why another archive seems to be for another game.
- **Knows:** Games.
- **Must not:** download anything, replace a game program, write outside the game folder, or delete what it did not put there. While Vortex is installed its mods are only for it, or it would put them back.
