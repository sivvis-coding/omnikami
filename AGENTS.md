# Working on SoraKami

A modular monolith in C# / .NET 10: one Windows app, separate modules, games as data.

| Folder | What lives there |
|---|---|
| `games/<id>/` | One folder per game. Data only. |
| `src/SoraKami.Games` | Reads and validates game folders |
| `src/SoraKami.Performance` | Frame rate, diagnosis, advice, game settings |
| `src/SoraKami.Mods` | Installing and removing mods |
| `src/SoraKami.Trophies` | Trophy tracking and guides |
| `src/SoraKami.Voice` | What the player says, as text, and text, out loud |
| `src/SoraKami.Reports` | What went wrong, and publishing it |
| `src/SoraKami.Updates` | Newer versions of SoraKami |
| `src/SoraKami.Windows` | PresentMon, AMD driver, Steam, gamepad |
| `src/SoraKami.App` | Screens. The only place where modules meet |
| `tools/SoraKami.Cli` | `sorakami` command |

Each module has a short `README.md` with what it offers and what it must not do. Read it before changing the module.

## Rules

- Performance, Mods, Trophies, Voice, Reports and Updates know only Games, never each other. `tests/SoraKami.Architecture.Tests` checks it.
- No game names in `src/`. If a game needs something special, express it in its folder.
- Every change to the driver, a settings file or a game folder must be undoable: save the original to disk first.
- Game folders and downloaded mods are untrusted input.
- Text the player sees is in Spanish, and says what to do. Messages from Windows can follow after "Detalle técnico:". Code, comments and docs are in English.
- No tokens, keys or passwords in the repository, ever. The app asks for none: it reaches GitHub through its own program, where the player has signed in. The only one that it can keep is the player's own for Nexus Mods, put there by hand to try the search out. `NexusKey` keeps it encrypted, only `NexusSearch` sends it, only to `api.nexusmods.com`, and it never reaches a screen, a message or a report.
- Nexus lets nobody use personal keys in an app for everybody. Until it has registered SoraKami, without that key the search is not on the screen and asks nothing, even though Nexus would answer.
- The microphone is open only while the player talks to it, and what it hears is never kept. Only what they have seen and agreed to publish leaves the machine. What they look for on Nexus Mods goes there, when they press the button. If you send more, say so on the screen where they agree.
- A new version is only downloaded when the player presses the button, and only from the releases of this repository. Asking GitHub which ones there are says nothing about them.
- Talking changes nothing until the player presses a button that says what, except a limit that they have asked for.

## Adding a game

Follow [`docs/add-a-game.md`](docs/add-a-game.md). It is data only: do not touch `src/`.

## Commands

```
dotnet test                                                   # everything
dotnet test tests/SoraKami.Games.Tests                        # one module
dotnet run --project tools/SoraKami.Cli -- new-game <app-id>  # start a game folder
dotnet run --project tools/SoraKami.Cli -- check-game <id>    # check it
tools/smoke.ps1 <SoraKami.exe>                                # Windows: open it and close it
```
