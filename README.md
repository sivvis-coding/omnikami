<h1 align="center">OmniKami オムニカミ</h1>

<p align="center">Make your games run well, mod them and finish their trophies, without leaving the sofa.<br>
For the ROG Xbox Ally X on Windows 11, with nothing but the gamepad.</p>

![A game being measured and kept at a steady frame rate](docs/images/performance.png)

> **Early days.** It runs on Windows 11 and reads a real Radeon driver, but it **has not been tested on the handheld yet**. Advice nobody has tried on it says so. The interface is in Spanish for now.

<img align="right" width="230" src="docs/images/widget.png" alt="The widget: frame rate, limit and advice in a panel on the right of the screen">

## A widget over your game

Hold **View + Menu** for half a second and a panel slides over the right side of the game: how it runs, the limit, what to change, and the trophy you are after with its guide. **B** takes you back to playing.

It also answers to `Ctrl+Alt+Shift+O`, which Armoury Crate can put on one of the back buttons. The rest of the time OmniKami waits by the clock. It can start with Windows if you ask it to.

Games in *exclusive* full screen cannot be covered. Borderless works.

## What it does

**性能 Performance.** Pick 30, 40, 60, any other number or no limit. OmniKami measures the frames while you play. If the game cannot hold your choice, it settles on one it can really keep, and climbs back when things improve. Tell it what bothers you, *it looks blurry* or *it stutters*, and it answers with what to change and why: the game's own settings, RIS, RSR, AFMF, OptiScaler or Lossless Scaling. What it can change itself is one button away.

**改造 Mods.** Download a mod from its page and OmniKami finds it, checks it and installs it. Removing it leaves the game as it was. The ones you had put by hand are noticed too, and never removed. It never runs anything that comes inside a mod, and refuses to touch games with anti-cheat.

**実績 Trophies.** Mark what you have, count what needs counting, and see what to go for next, with a short guide for each one. Hidden ones stay hidden until you ask.

| | |
|---|---|
| ![The guide for a trophy](docs/images/trophies.png) | ![The games on this machine](docs/images/library.png) |

## Any game, and adding one needs no code

Every game works from the start: limit, measuring, driver options, mods and trophies. A folder in [`games/`](games) adds the rest: its graphics options, tailored advice, recommended mods and trophy guides. It is only data, and [the guide](docs/add-a-game.md) is short enough to hand to an AI assistant.

## Everything can be undone

- The original is written to disk **before** the driver, a settings file or a game folder is touched. If the app or the machine dies, it is put back the next time.
- The driver goes back to how it was when the game closes.
- Nothing leaves your machine. It only asks Steam for public things, without saying who you are: the trophy list, and the picture of a game when Steam has not saved it here.

## Try it

Download `OmniKami.exe` from [Releases](https://github.com/sivvis-coding/omnikami/releases). Windows will warn that it does not know the author, because the program is not signed. To look around without touching anything, run `OmniKami.exe --demo`.

To measure, Windows asks for a permission once. OmniKami explains it and adds your user to the *Performance Log Users* group. You have to sign out and in again afterwards.

## Build

Needs the .NET 10 SDK.

```
dotnet test
dotnet run --project src/OmniKami.App -- --demo
```

It is a modular monolith: one program made of modules that cannot reach into each other, and tests that make sure of it. [`AGENTS.md`](AGENTS.md) is the map.

## Thanks

[PresentMon](https://github.com/GameTechDev/PresentMon) measures the frames, [Avalonia](https://avaloniaui.net) draws the screens and [SharpCompress](https://github.com/adamhathcock/sharpcompress) opens the mods. Typefaces: Dela Gothic One, Zen Maru Gothic and DSEG.

A personal project, not related to any other product called Omni, nor to ASUS, AMD, Valve or any game studio. [MIT](LICENSE) licensed.
