# Nioh 3

## Sources

- **Mods on Nexus:** [its page there](https://www.nexusmods.com/nioh3/mods).
- **Settings file, names and values:** static analysis by the author of [Nioh-3-Engine](https://github.com/AhmxdNYC/Nioh-3-Engine/blob/HEAD/research/settings.md), made on game version 2.02.
- **Cost of each option:** the same document, and [Wccftech's tuning guide](https://wccftech.com/how-to/nioh-3-pc-graphics-tuning-guide-how-to-get-the-best-experience-on-pc/).
- **Dynamic resolution down to 25 % on a handheld:** [RPG Site](https://www.rpgsite.net/feature/19502-nioh-3-steam-deck-full-game-recommended-settings-rog-ally-ps5-performance).
- **Uneven motion below 120 FPS:** [nioh3fps](https://github.com/yogesh1239/nioh3fps).
- **OptiScaler:** [its wiki page for this game](https://github.com/optiscaler/OptiScaler/wiki/Nioh-3).
- **Trophies:** names and percentages from Steam. The source of each explanation is in `trophies.json`.

## Good to know

- The game only offers 30, 60 and 120 FPS, and lowers them by itself on slower screens: 60 needs at least 58 Hz, and 120 at least 118 Hz.
- It reads any missing or invalid value as the default one.
- Every mod that uses `dinput8.dll` excludes the others.
- [Nioh-3-Engine](https://github.com/AhmxdNYC/Nioh-3-Engine) is not recommended here: it brings its own installer and updater, and changes bosses, enemies and weapons besides performance.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No published measurements were found, so no step is marked as `tested`.
- That the settings names are the same in version 3.00.
- Whether the game has anti-cheat. No source says so either way.
- Nioh3Fix on version 3.00, and OptiScaler on this GPU.
- Bloody Insurrection trophies come from very few guides, because the DLC is recent.
