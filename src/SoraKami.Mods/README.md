# Mods

Installs a mod into the game folder and takes it out again, leaving the game as it was. The ones that it did not put there, whether by hand or with Vortex, it takes out and gives back.

- **Offers:** `ModInstaller`. `Ask` says what the player should agree to before installing one, and `AskOut` before taking out one that is not from here; the screens only show it. `Found` tells apart the ones in the game (`FoundMods`), and what is taken out waits in a private folder (`Shelf`). `Places` works out where each file goes from the folders that the mod brings and the ones that the game has, and asks `Unreal` in the games made with it. When a download has the same file in several folders, `Versions` tells which files are of each, to put only one. `DownloadFinder` recognises the recommended ones in Downloads and says why another archive seems to be for another game.
- **Also offers:** `ModReleases`, which brings a recommended mod from GitHub or Codeberg, where its author publishes it, when the player asks for it. Only from the page that the game folder says, and only if it has the files that the folder says. Others have to be downloaded by the player.
- **Also offers:** `ModWish`, which tells what mod is asked for out loud and whether it is one of the recommended ones. Another way to ask is a word there and a line in its tests.
- **Also offers:** `NexusSearch`, which looks for mods on Nexus Mods with the player's own key. What comes back is untrusted: only text gets out, never what is for adults or does not say, and the address of the page is made here.
- **Knows:** Games.
- **Must not:** download any other mod, replace a game program, write outside the game folder, or delete what it did not put there. While Vortex is installed its mods are only for it, or it would put them back.
