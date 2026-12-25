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
| `src/SoraKami.Assistant` | Questions for Claude, and its answers |
| `src/SoraKami.Updates` | Newer versions of SoraKami |
| `src/SoraKami.Windows` | PresentMon, AMD driver, Steam, gamepad |
| `src/SoraKami.App` | Screens. The only place where modules meet |
| `tools/SoraKami.Cli` | `sorakami` command |
| `widget/` | The button of Game Bar that opens the panel. Built apart, by `widget.yml` |

Each module has a short `README.md` with what it offers and what it must not do. Read it before changing the module.

## Rules

- Performance, Mods, Trophies, Voice, Reports, Assistant and Updates know only Games, never each other. `tests/SoraKami.Architecture.Tests` checks it.
- No game names in `src/`. If a game needs something special, express it in its folder.
- Every change to the driver, a settings file or a game folder must be undoable: save the original to disk first.
- Game folders and downloaded mods are untrusted input.
- Text the player sees is in Spanish, and says what to do. Messages from Windows can follow after "Detalle técnico:". Code, comments and docs are in English.
- No tokens, keys or passwords in the repository, ever. The app asks for none and keeps none, except the one of Nexus that a player with Premium may put, as said below: it reaches GitHub and Claude through the programs of their makers, where the player has signed in, and Nexus Mods without saying who they are.
- Nexus Mods is only asked when the player goes in to look, one page at a time, and SoraKami says its name and version each time, as Nexus wants. Never go through its catalogue by yourself. The last button is the one of its page, and that is where the player presses it, unless they pay for Premium and have connected their account: only then may it be downloaded from here. That key is theirs. It is kept encrypted, sent to `api.nexusmods.com` and to nobody else, and never written in a report, a log or a test. Nexus [puts up with it](https://help.nexusmods.com/article/114-api-acceptable-use-policy) only while SoraKami is being tried out, so it does not go to `main` until Nexus has registered the app.
- Of mods, apart from what a Premium player presses on Nexus, only the recommended ones are downloaded, when the player presses the button or asks for one by its name, and only from the GitHub or Codeberg of their author, as the game folder says. Nothing goes into the game until they press yes, knowing which one it is and where it comes from. For one of Nexus that press is "Instalar" on its file: it goes in when it arrives, unless there is something to ask, as when it brings code.
- The microphone is open only while the player talks to it, and what it hears is never kept. Only what they have seen and agreed to publish leaves the machine and, once they have turned the assistant on, what they ask with the lines of `Facts.Of` and `Proposals.Choices` and the ideas they have already seen. What they look at on Nexus Mods goes there, once they go in. If you send more, say so on the screen where they agree, and rename `AssistantChoice.Agreed` so that everybody is asked again.
- A new version is only downloaded when the player presses the button, and only from the releases of this repository. Asking GitHub which ones there are says nothing about them.
- Claude has no tools and changes nothing. It gets words, never a file: no `@` reaches it, and it runs with `Claude.Quietly`. What it answers is untrusted input too: `Proposals.Read` takes a proposal whole or not at all, and only with what is on the list and allowed by `Advisor`.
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
