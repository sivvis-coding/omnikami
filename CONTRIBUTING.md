# Contributing

Thank you for wanting to help. English and Spanish are both fine in issues and pull requests.

## Add or improve a game

This is what helps most, and it needs no code: a game is a folder of data in [`games/`](games).

1. Follow [the guide](docs/add-a-game.md). You can hand it to an AI assistant, but read what it writes: you are the one who proposes it.
2. **Every fact needs a source** that you have read, written down in the folder's `README.md`. A missing field is fine, a guessed one is not.
3. Check it with `dotnet run --project tools/SoraKami.Cli -- check-game <id>`.
4. Open a pull request with only that game.

If you have a ROG Xbox Ally X, trying out what is still marked as unconfirmed is worth as much as a new game.

## Something fails

Open an [issue](https://github.com/sivvis-coding/omnikami/issues) with the game, the version of SoraKami, what you did and what happened. The widget can write it for you: press **Y** and tell it. Look for your name, folders and keys in what you paste, because issues are public.

## Change the code

- For anything larger than a fix, open an issue first, so that nobody works on something that does not fit.
- [`AGENTS.md`](AGENTS.md) is the map of the project and its rules. Each module has a `README.md` with what it must not do.
- You need the .NET 10 SDK. `dotnet test` has to pass, and a change in behaviour comes with its test. Most of it runs on Linux too; what touches Windows is only tested there.
- `dotnet run --project src/SoraKami.App -- --demo` opens the app with a pretend console, without touching yours.
- Do not copy code from other projects unless their licence allows it here, and say where it comes from.
- One thing in each pull request, against `main`.

## What will not be accepted

- Anything that gets around anti-cheat or copy protection, or helps to cheat online.
- Mods or files of a game inside this repository. We link to the author's page.
- Changes that cannot be undone, or that send something from the player's machine without asking.

## Licence

What you contribute is published under the [MIT licence](LICENSE) of the project.
