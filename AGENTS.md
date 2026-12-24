# Working on OmniKami

A modular monolith in C# / .NET 10: one Windows app, separate modules, games as data.

| Folder | What lives there |
|---|---|
| `games/<id>/` | One folder per game. Data only. |
| `src/OmniKami.Games` | Reads and validates game folders |
| `src/OmniKami.Performance` | Frame rate, diagnosis, advice, game settings |
| `src/OmniKami.Mods` | Installing and removing mods |
| `src/OmniKami.Trophies` | Trophy tracking and guides |
| `src/OmniKami.Voice` | What the player says, as text, and text, out loud |
| `src/OmniKami.Reports` | What went wrong, and publishing it |
| `src/OmniKami.Assistant` | Questions for Claude, and its answers |
| `src/OmniKami.Updates` | Newer versions of OmniKami |
| `src/OmniKami.Windows` | PresentMon, AMD driver, Steam, gamepad |
| `src/OmniKami.App` | Screens. The only place where modules meet |
| `tools/OmniKami.Cli` | `omnikami` command |

Each module has a short `README.md` with what it offers and what it must not do. Read it before changing the module.

## Rules

- Performance, Mods, Trophies, Voice, Reports, Assistant and Updates know only Games, never each other. `tests/OmniKami.Architecture.Tests` checks it.
- No game names in `src/`. If a game needs something special, express it in its folder.
- Every change to the driver, a settings file or a game folder must be undoable: save the original to disk first.
- Game folders and downloaded mods are untrusted input.
- Text the player sees is in Spanish, and says what to do. Messages from Windows can follow after "Detalle técnico:". Code, comments and docs are in English.
- No tokens, keys or passwords in the repository, ever. The app asks for none: it reaches GitHub and Claude through the programs of their makers, where the player has signed in. The only one that it can keep is the player's own for Nexus Mods, put there by hand to try the search out. `NexusKey` keeps it encrypted, only `NexusSearch` sends it, only to `api.nexusmods.com`, and it never reaches a screen, a message, a report or Claude.
- Nexus lets nobody use personal keys in an app for everybody. Until it has registered OmniKami, without that key the search is not on the screen and asks nothing, even though Nexus would answer.
- The microphone is open only while the player talks to it, and what it hears is never kept. Only what they have seen and agreed to publish leaves the machine and, once they have turned the assistant on, what they ask with the lines of `Facts.Of` and `Proposals.Choices` and the ideas they have already seen. What they look for on Nexus Mods goes there, when they press the button. If you send more, say so on the screen where they agree, and rename `AssistantChoice.Agreed` so that everybody is asked again.
- A new version is only downloaded when the player presses the button, and only from the releases of this repository. Asking GitHub which ones there are says nothing about them.
- Claude has no tools and changes nothing. It gets words, never a file: no `@` reaches it, and it runs with `Claude.Quietly`. What it answers is untrusted input too: `Proposals.Read` takes a proposal whole or not at all, and only with what is on the list and allowed by `Advisor`.
- Talking changes nothing until the player presses a button that says what, except a limit that they have asked for.

## Adding a game

Follow [`docs/add-a-game.md`](docs/add-a-game.md). It is data only: do not touch `src/`.

## Commands

```
dotnet test                                                   # everything
dotnet test tests/OmniKami.Games.Tests                        # one module
dotnet run --project tools/OmniKami.Cli -- new-game <app-id>  # start a game folder
dotnet run --project tools/OmniKami.Cli -- check-game <id>    # check it
tools/smoke.ps1 <OmniKami.exe>                                # Windows: open it and close it
```
