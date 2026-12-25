<p align="center"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-night.png"><img width="150" src="docs/images/logo.png" alt="A handheld with the ears of a cat, who looks at you from its screen"></picture></p>

<h1 align="center">SoraKami</h1>

<p align="center">Make your games run well, mod them and finish their trophies, without leaving the sofa.<br>
For the ROG Xbox Ally X on Windows 11, with nothing but the gamepad.</p>

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/performance-night.png"><img src="docs/images/performance.png" alt="A game being measured and kept at a steady frame rate"></picture>

> **Early days.** It runs on Windows 11 and reads a real Radeon driver, but on the handheld it **has only been opened**: measuring and limiting a game there are still to be confirmed. Advice nobody has tried on it says so. The interface is in Spanish for now.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/widget-night.png"><img align="right" width="230" src="docs/images/widget.png" alt="The widget: frame rate, limit and advice in a panel on the right of the screen"></picture>
<picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/voice-night.png"><img align="right" width="230" src="docs/images/voice.png" alt="The same panel, asked to keep the game steady: what it would change, why, and a button to do it"></picture>

## A widget over your game

Hold **Menu + LB** for half a second and a panel slides over the right side of the game: how it runs, the limit, what to change, the trophy you are after with its guide, and somebody to ask. **B** takes you back to playing. Without a game open, the same buttons bring the whole window.

You choose what calls it: in *Ajustes*, at the top of the list of games, press *Llamarme jugando* and hold the buttons that you like. Or one of the back ones: give it a key in Armoury Crate, such as F9, and press it there. *Hablarme jugando* is for another one, which opens the panel already listening; it has none until you choose it. `Ctrl+Alt+Shift+O` always works. *Abrirme desde Game Bar* lets the widget in `widget/`, which is still being tried out and is not in the releases, open the panel with the Xbox button. The rest of the time SoraKami waits by the clock. It can start with Windows if you ask it to. In Xbox mode Windows makes programs wait until you go to the desktop, unless you choose *Start at log in* for them: a button takes you to the place. It has worked on the ROG Xbox Ally X, and once it has, SoraKami stops offering it. When it starts there it says so for a few seconds, because that mode has no clock to look by. And it is light or dark as Windows is.

Games in *exclusive* full screen cannot be covered. Borderless works.

## What it does

**Play.** Your games are on the first screen, and **X** opens the one you are on, whether it is from Steam or not.

**Performance.** Pick one of two buttons, as on a console. *Rendimiento* puts the frames first and goes for as many as the screen shows, up to 120. *Calidad* puts the image first, up to 60. SoraKami changes the graphics of the games it knows, with their own scaling and generated frames, and measures while you play. If the game cannot hold the limit, it settles on one it can really keep, and climbs back when things improve. With the game open the graphics have to wait until it is closed, and SoraKami can close it and open it again if you say so. On the ROG Xbox Ally X, *Ahorrar vatios* looks for the fewest watts with which the game still holds its limit, and tells you how many they are. If you go to something else, they come back until you return. The FPS and the watts that you choose with the battery are for the battery, and those with the charger, for the charger: it changes by itself when you plug it in. If you want more, *Más opciones* has the rest: any limit you like, each option by itself, and advice. Tell it what bothers you, *it looks blurry* or *it stutters*, and it answers with what to change and why: the game's own settings, RIS, RSR, AFMF, OptiScaler or Lossless Scaling. What it can change itself is one button away.

**Mods.** Press a button, or ask for it out loud, and SoraKami brings a recommended mod from the GitHub or Codeberg of its author. For others, look through Nexus Mods without leaving: the most liked, the newest, by name, with their pictures, what they say and their files. Those for adults only come out if you turn them on in *Ajustes*. Nexus wants the last button to be pressed on its own page, unless you pay for its Premium and connect your account in *Ajustes*. So that is where it takes you, and SoraKami puts it in the game as soon as the file arrives. If it brings code, it asks first. One from anywhere else it finds in Downloads. Then it checks it and puts each file where the game looks for it. If it brings several versions, you pick one. Removing it leaves the game as it was. The ones you had put by hand are recognised too: you can take them out, and SoraKami keeps them in case you want them back. Those of Vortex are left to Vortex, unless it is not there any more. It never runs anything that comes inside a mod, and refuses to touch games with anti-cheat.

**Trophies.** The ones that you already have on Steam are marked by themselves, from what Steam keeps on your machine: nobody has to sign in. Mark the rest, count what needs counting, and see what to go for next, with a short guide for each one. Hidden ones stay hidden until you ask.

**Say it.** *Ponlo a cuarenta. Va a tirones. Se ve borroso. Déjalo como estaba.* The widget understands those by itself, with the game behind and nobody else listening. A limit goes on at once if the driver is enough for it. For the rest it shows one idea at a time, what would change and why, and nothing happens until you press the button: the driver changes there and then, and the game's own settings when you close it. Open the panel again after a few minutes of play, the next time if it was a setting of the game, and it shows how it ran before and after and offers to take the change back. When it cannot know, as if you have unplugged the charger in between, it says that instead.

Anything else is for Claude, if you turn it on. *Why does it stutter? How do I get this trophy? Make it look better, even if it costs me some FPS.* It answers out loud and in writing, knowing which game it is, how it runs and which trophy you are looking at. It changes nothing: it can only propose, from the same list and under the same rules, and you say yes or no. It needs [Claude Code](https://code.claude.com/docs/en/setup) installed and signed in with your own account.

**Say what fails.** Press **Y** in the widget and tell it. When you go quiet it writes your words down, with what the game and the machine were doing at that moment, and gives you the game back. The list is waiting when you finish playing: correct them, put two together, and publish as issues here the ones you want. Your account, your folders, mail addresses and keys are taken out, and nothing is published that you have not read. Do read it: only you know what else says who you are.

| | | |
|---|---|---|
| <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/mods-night.png"><img src="docs/images/mods.png" alt="The mods for a game, with one that has just been downloaded"></picture> | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/trophies-night.png"><img src="docs/images/trophies.png" alt="The guide for a trophy"></picture> | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/reports-night.png"><img src="docs/images/reports.png" alt="Something that failed, ready to be published"></picture> |

## Any game, and adding one needs no code

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/library-night.png"><img align="right" width="420" src="docs/images/library.png" alt="The games on this machine"></picture>

Every game works from the start: limit, measuring, driver options, mods and trophies. A folder in [`games/`](games) adds the rest: its graphics options, tailored advice, recommended mods and trophy guides. It is only data, and [the guide](docs/add-a-game.md) is short enough to hand to an AI assistant.

## Everything can be undone

- The original is written to disk **before** the driver, a settings file or a game folder is touched. If the app or the machine dies, it is put back the next time.
- The driver goes back to how it was when the game closes.

## What leaves your machine

- **What you publish**, once you have read it and said yes. It goes with your own GitHub account, through the [GitHub CLI](https://cli.github.com); SoraKami never sees your key.
- **What you ask Claude**, only if you turn it on: what the two of you say, in writing, the name of the game, how it runs, its graphics settings and those of the AMD driver, which mod or other program stands in the way of any of them, the ideas you have already seen, and the trophy on that tab, unless it is hidden. It goes to Anthropic through your own Claude Code, which adds whose account it is, with its mail address, which installation it comes from and its kind of system. None of your files goes along, and turning it off forgets what was said. It counts against your own plan. SoraKami looks before each question, and if a key or an account that pays for what it uses would pay instead, it tells you before asking. If your plan runs out and you have let Claude go on with extra usage, it tells you as soon as that begins.
- **Never your voice.** It is turned into words here, on the processor, and the sound is not kept. The microphone is open only while the screen says so.
- **Which recommended mod you install**, to GitHub or Codeberg, because it is downloaded from there. Nothing says who you are.
- **What you look at on Nexus Mods**, only if you go in: the game, what you write, the mods that you open and the version of SoraKami. If you connect your Premium account, its key goes with each download, and only to Nexus. It is kept encrypted on your console.
- Without saying who you are, it asks Steam for the trophy list and for the picture of a game when Steam has not saved it here. The first time you want to talk, and if you agree, it downloads the 340 MB file that understands speech. Every few hours, while its window is open, it asks GitHub whether there is a newer SoraKami.

## Try it

Download `SoraKami.exe` from [Releases](https://github.com/sivvis-coding/sorakami/releases) and put it in a folder of its own: beside the files of a mod it does not start, because they would get into it too. Windows will warn that it does not know the author, because the program is not signed. To look around without touching anything, run `SoraKami.exe --demo`.

That is only the first time. When there is a newer version it says so on its first screen, and **Actualizar** does the rest: downloads it, checks that it has arrived whole and that it starts on your machine, closes and comes back as the new one. If anything fails, you keep the one you had.

To measure, Windows asks for a permission once. SoraKami explains it and adds your user to the *Performance Log Users* group. You have to sign out and in again afterwards.

## Build

Needs the .NET 10 SDK.

```
dotnet test
dotnet run --project src/SoraKami.App -- --demo
```

It is a modular monolith: one program made of modules that cannot reach into each other, and tests that make sure of it. [`AGENTS.md`](AGENTS.md) is the map.

## Contribute

Anybody can. Adding a game is the easiest way in, and it needs no code: [`CONTRIBUTING.md`](CONTRIBUTING.md) says how.

## Thanks

[PresentMon](https://github.com/GameTechDev/PresentMon) measures the frames, [Avalonia](https://avaloniaui.net) draws the screens and [SharpCompress](https://github.com/adamhathcock/sharpcompress) opens the mods. NVIDIA's [Parakeet](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) and [Silero](https://github.com/snakers4/silero-vad) understand speech, thanks to [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and [Whisper.net](https://github.com/sandrohanea/whisper.net). The typeface for machines without that of Windows is M PLUS 1. And the cat is Sora, who lives with the author. All of it, with its licences, in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

A personal project, not related to any other product called Omni, nor to ASUS, AMD, Valve, Anthropic or any game studio. [MIT](LICENSE) licensed.
