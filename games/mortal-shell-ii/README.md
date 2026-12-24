# Mortal Shell II

## Sources

- **Program name:** `MortalShell2-Win64-Shipping.exe`, in `MortalShell2\Binaries\Win64`, started by `MortalShell2.exe`. From two Steam threads about the released game: [one from launch week](https://steamcommunity.com/app/2584270/discussions/3/418424310691118576/) and [one with the full path, answered by a developer](https://steamcommunity.com/app/2584270/discussions/3/582805931178547334/).
- **Mods on Nexus:** the short name comes from the links on [PCGamingWiki](https://www.pcgamingwiki.com/wiki/Mortal_Shell_II). Nexus itself could not be opened.
- **What to turn off or lower on PC:** [Wccftech](https://wccftech.com/how-to/mortal-shell-ii-pc-performance-analysis-tuning-guide-how-to-get-best-experience-on-pc/), 28 August 2026, on an RTX 4090. Only what it says about which options are costly or look wrong is used, not its frame rates.
- **TSR and fog, dungeons too bright with low global illumination, 30 FPS limit:** [SteamDeckHQ](https://steamdeckhq.com/game-reviews/steam-deck/mortal-shell-2/), 17 August 2026, on Steam Deck. The app offers the limit below 40 real FPS: that figure is our choice, not a measurement on this handheld.
- **Sharpness at 0.1:** [TheGamer](https://www.thegamer.com/mortal-shell-2-pc-graphics-settings/).
- **FSR 4.1 on this handheld:** [ASUS](https://rog.asus.com/articles/rog-ally/amd-fsr-upscaling-41-is-coming-to-the-rog-xbox-ally-x-and-x20-in-preview/). It works in games with FSR 3.1 or newer, which this one has according to the [OptiScaler wiki](https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List).
- **Fewer hitches with each patch:** the developer's notes of [29 August](https://steamcommunity.com/games/2584270/announcements/detail/690892955941077485) (after preparing the shaders), [30 October](https://steamcommunity.com/games/2584270/announcements/detail/695402262914140168) (dungeon entrances) and [18 December 2026](https://steamcommunity.com/games/2584270/announcements/detail/485989418668130856) (when enemies first appear).
- **Trophies:** names from Steam. How to get them, from [PowerPyx](https://www.powerpyx.com/mortal-shell-2-trophy-guide-roadmap/) and [Eliteguias](https://www.eliteguias.com/guias/m/ms2/mortal-shell-ii.php); the source of each one is in `trophies.json`. Spanish names of characters, weapons and shells from the achievements on Steam, and of places and items from Eliteguias.

## Good to know

- **The settings file is not mapped.** The folder is `%LOCALAPPDATA%/MortalShell2/Saved/Config/Windows`, according to PCGamingWiki, but no published file with its keys was found. That is why every recipe sends the player to the game's menu.
- The names of the graphics options in the recipes are plain descriptions, because no source with the Spanish menu was found.
- The game offers TSR, DLSS and FSR, and all of them can be turned off. That is why there is no `alwaysHas`. It has no HDR.
- Wccftech and SteamDeckHQ wrote before most patches. The 29 August one fixed post-processing options that had no effect, and the 5 September one fixed fog that was too dense with low global illumination. The recipes about grain and fog say "if you still see it" for that reason.
- Wccftech saw reflections broken in Medium. They are left out of the recipes because it is not known whether that was fixed.
- Frame generation only starts after loading the game again, since the 29 August patch. Since 25 September there is a low latency option that uses Anti-Lag 2 on AMD.
- **No mods are included.**
  - OptiScaler: [its wiki](https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List) lists the game as working, but the game already has its own FSR 4, and no source shows what it would improve on this handheld.
  - [Ultimate Engine Tweaks](https://www.gamepressure.com/download/mortal-shell-2-ultimate-engine-tweaks-anti-stutters-more-perform/ze15800) only changes `Engine.ini`, in the settings folder, where SoraKami cannot install or remove it.
  - [Ultra+](https://theultraplace.com/games/mortalshell2/) is mostly for raising the graphics and needs two other tools.
- **Four trophies are marked as missable**, the same ones as PowerPyx. "Mid Summer?" and "No, You Still Can't Win" are in the prologue, which New Game+ skips. "Peter's Perfect Parry" and "Baghead" can be tried again in New Game+.
- "Feed Me" and "Ascension" have no `missable`: [Game8](https://game8.co/games/Mortal-Shell-2/archives/615538) lists them, or their characters, as easy to miss, and PowerPyx does not. They can be done until the player starts New Game+.
- **The Slayer Seal turns achievements off.** Eliteguias and other guides say that it is for the whole saved game; [Game8](https://game8.co/games/Mortal-Shell-2/archives/615360) says that taking it off is enough. The guide gives the safe advice: never equip it. Eliteguias itself recommends it against some bosses.
- Some guides say that one playthrough is not enough for every shell memory. That was before the 29 August patch, which made Glimpses unlimited.
- The game got new beacons, tarstones and lute songs after launch. Eliteguias says that the first ones added do not count for the trophies, but nothing was found about those of October, so the guides tell the player to get them all.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`, and no frame rates for this handheld could be read.
- The keys of `GameUserSettings.ini` and what each value does. A player in [a thread of the beta](https://steamcommunity.com/app/2584270/discussions/2/564785190210152745/) says that the game deletes an `Engine.ini` added by hand unless it is read-only, and [one about the released game](https://steamcommunity.com/app/2584270/discussions/0/418424310691112095/) also makes it read-only.
- FSR 4.1 in this game on this handheld.
- Whether the game shows its graphics menu on this handheld. SteamDeckHQ found it hidden on Steam Deck, with fixed settings at 30 FPS, and the recipes depend on that menu.
- Whether the game has anti-cheat. No source says so either way.
- Whether it is sold in other PC stores. Only the Steam version was found.
- Whether "Bring My Ova Back to Me" is fixed. On [25 September](https://steamcommunity.com/games/2584270/announcements/detail/675132895796397464) the developers promised it for the next update. On [16 November](https://steamcommunity.com/games/2584270/announcements/detail/675137336435016788) they fixed ova that could not be reached in one place, but no note names the achievement again. The one of [13 October](https://steamcommunity.com/games/2584270/announcements/detail/676260062267706786), right after the promise, only says that three more ova can be collected in the last dungeon in New Game+.
- Whether "So Fresh, So Clean" still fails for some players, as one comment on PowerPyx says.
- Whether the songs and the ten tarstones added in October count for "Heavy Metal" and "Stoned".
