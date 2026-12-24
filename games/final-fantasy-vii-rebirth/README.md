# FINAL FANTASY VII REBIRTH

## Sources

- **Mods on Nexus:** [its page there](https://www.nexusmods.com/finalfantasy7rebirth/mods). The name of the section comes from the Vortex extension below, because Nexus refused to open.
- **Program name:** `ff7rebirth_.exe`, with an underscore, in `End/Binaries/Win64`, from the [Vortex extension for the game](https://github.com/ChemGuy1611/ChemBoy1-Vortex-Games/blob/HEAD/game-finalfantasy7rebirth/index.js), which calls it the real one. The `ff7rebirth.exe` in the game's main folder only starts it. The extension uses the same name for Epic.
- **Settings:** not mapped, on purpose. See "Good to know".
- **FSR in the menu:** added in [version 1.005](https://www.rpgsite.net/news/20516-final-fantasy-vii-rebirth-streamlined-progression-update-now-ps5-steam-download-fsr-upscaling-patch), 3 June 2026, the latest one found. [RPG Site](https://www.rpgsite.net/feature/20495-final-fantasy-vii-rebirth-switch-2-vs-ps5-full-game-xbox-rog-ally-steam-deck-ps5-pro-comparison) compared it with TAA, also on Steam Deck.
- **Dynamic resolution, 66 % and equal values:** [PC Gamer](https://www.pcgamer.com/hardware/final-fantasy-7-rebirth-pc-best-settings-performance-analysis/), January 2025, with a ROG Ally X (the previous model) at 17 W, 1080p and the Low preset. It used TAAU, because FSR did not exist yet.
- **Window mode, scaling steps and native FSR at 100 %:** [PCGamingWiki](https://www.pcgamingwiki.com/wiki/Final_Fantasy_VII_Rebirth). The steps are 33, 50, 66 and 100 %.
- **FSR 4.1 on this handheld:** [ASUS](https://rog.asus.com/articles/rog-ally/amd-fsr-upscaling-41-is-coming-to-the-rog-xbox-ally-x-and-x20-in-preview/). It works in games with FSR 3.1 or newer. PCGamingWiki lists FSR 4.1 for this one, and the [OptiScaler wiki](https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List) FSR 3.1.
- **30 FPS, font for low resolutions, and 50 to 100 % on a ROG Ally:** [RPG Site](https://www.rpgsite.net/feature/16756-final-fantasy-vii-rebirth-steam-deck-recommended-settings-full-game-performance-review-frame-rate), January 2025, on Steam Deck and on a ROG Ally with the Z1 Extreme.
- **Preparation of the shaders:** [Seasoned Gaming](https://seasonedgaming.com/2025/01/30/final-fantasy-7-rebirth-pc-performance-review/), which saw stutter again after a new driver.
- **Stutter that goes away on reload, and 60 FPS:** Digital Foundry, as told by [Multiplayer.it](https://multiplayer.it/notizie/la-versione-pc-di-final-fantasy-7-rebirth-ha-tanti-problemi-tecnici-secondo-digital-foundry.html). The original was not read.
- **Names of the options in Spanish:** [3DJuegos](https://www.3djuegos.com/juegos/final-fantasy-vii-rebirth/analisis/todo-que-pedia-pc-a-uno-mejores-rpg-2024-a-square-enix-le-cuesta-tratar-bien-a-fans-ordenador-analisis-final-fantasy-vii-rebirth), from before FSR.
- **FF7RebirthFix:** [its page](https://codeberg.org/Lyall/FF7RebirthFix) and the files inside version 0.0.13, 4 June 2026, made for 1.005.
- **Trophies:** names from Steam. How to get them, mostly from [PowerPyx](https://www.powerpyx.com/final-fantasy-7-vii-rebirth-trophy-guide-roadmap/); the source of each one is in `trophies.json`. Spanish names of chapters, quests and places from [EliteGuías](https://www.eliteguias.com/guias/f/ff7re/final-fantasy-vii-rebirth.php).

## Good to know

- **Why no settings are mapped.** There is a `GameUserSettings.ini` in `Documents/My Games/FINAL FANTASY VII REBIRTH/Saved/Config/WindowsNoEditor`, but the options of the menu seem to live in a binary file, `ff7rebirthdevice.sav`, next to the saved games. [This tool](https://github.com/Yelodress/LukeRossCleaner/blob/HEAD/LRCleaner.bat) deletes that file to reset the display settings. So every step sends the player to the menu.
- **Why `alwaysHas` has the upscaler.** All the presets scale the image by default, and OmniKami cannot read whether the player has turned it off. This stops it from recommending RSR on top. With minimum and maximum at 100 % nothing is scaled.
- **Two sources disagree about the dynamic resolution.** PC Gamer asks for equal values; RPG Site got rid of much of the stutter on a ROG Ally with 50 to 100 %. The first goes first because it also looks sharper.
- Before 1.005 the menu had only TAA, TAAU and DLSS. Older guides that say there is no FSR are out of date.
- Motion blur and depth of field [cannot be turned off](https://steamcommunity.com/app/2909400/discussions/0/597390757221949743) in the menu.
- Showing fewer characters is not in the recipes. RPG Site sets them to 2 on Steam Deck, but [PC Optimized Settings](https://pcoptimizedsettings.com/final-fantasy-7-rebirth-optimization-pc-graphics-settings-tested/) hardly saw a difference, even in towns.
- **No trophy can be missed.** Chapter select opens after the story, and Chapter 13 still has the whole open world. The parade, the card tournament and Loveless only exist in their chapters, but those can be replayed too.
- Version 1.005 also added help such as starting with a stronger team. [RPG Site](https://www.rpgsite.net/guide/20517-final-fantasy-vii-rebirth-streamlined-progression-head-start-achievements-trophies-block-setting) still got achievements with it on Xbox. It advises against setting all materia to the maximum level before getting "A Materia World".
- Tifa's Omnistrike has no name in the trophies, because no source ties it to its Spanish one. «Técnica secreta» is Unbridled Strength, from what EliteGuías [says that it does](https://www.eliteguias.com/guias/f/ff7re/final-fantasy-vii-rebirth_abece-combate.php).
- The game [does not use Denuvo](https://opencritic.com/news/10845/final-fantasy-7-rebirth-has-been-cracked-on-pc-torrents-swirling), which is copy protection, not anti-cheat.
- **Mods left out:**
  - [Glidepath](https://github.com/Simon3Sarkis/glidepath): the most promising one against stutter, and it lists this game as tested. But its download brings a program and the files of many games, which OmniKami cannot sort out. It is also weeks old, sets aside up to 1 GB of video memory, and was tested on a card with 24 GB.
  - [OptiScaler](https://github.com/optiscaler/OptiScaler/wiki/FINAL-FANTASY-VII-REBIRTH): the game already has FSR. Its own page warns of stutter and crashes when it pretends to be an NVIDIA card, and asks for a change by hand since 1.004.
  - FFVIIHook, Ultimate Engine Tweaks and Fantasy Optimizer: they are on Nexus, so their pages could not be read. The second one is an `Engine.ini` that goes in Documents, where OmniKami cannot install it.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`.
- How many FPS it gets. PC Gamer stayed below 25 on average with the previous Ally X at 17 W without scaling. [One owner of this handheld](https://www.neoteo.com/en/rog-xbox-ally-x-review-how-it-compares-with-the-original-ally-x) got 52 at 17 W and 58 at 25 W at 1080p, without saying which settings.
- How much it still stutters. In June 2026 RPG Site saw constant hitches on a ROG Ally even with everything at the minimum.
- FSR 4.1 in this game on this handheld, which FSR the game brings, and how the menu shows it in Spanish. PCGamingWiki places it with the anti-aliasing methods, whose Spanish name comes from 3DJuegos.
- Whether the game listens to `GameUserSettings.ini` for anything. To check it: change a value, open the game, close it and see whether it is still there and in the menu.
- What the shadows of FF7RebirthFix cost on this handheld, and which `Resolution` the game has without it.
- The Xbox app version. The Vortex extension puts its settings in `Config/WinGDK`, but builds the program's name from a pattern and marks other data as not checked on a real copy, so it is not in `otherVersions`.
- Whether the game has anti-cheat. No source says so either way.
- Whether setting materia to the maximum blocks "A Materia World" on Steam. RPG Site only tried Xbox.
- A bug that [a comment on PowerPyx](https://www.powerpyx.com/final-fantasy-7-vii-rebirth-trophy-guide-roadmap/) describes in the last quest, "Can't Stop Won't Stop", on PS5. It was not checked on PC.
