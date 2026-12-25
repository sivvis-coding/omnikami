# Stellar Blade

## Sources

- **Mods on Nexus:** [its page there](https://www.nexusmods.com/stellarblade/mods).
- **Program name:** `SB-Win64-Shipping.exe` on Steam, started by `SB.exe`, from the [Vortex extension for the game](https://github.com/ChemGuy1611/ChemBoy1-Vortex-Games/blob/HEAD/game-stellarblade/index.js).
- **Settings file and keys:** real files published by players ([September 2026](https://github.com/girixyz/savegames), [seven versions from January to December 2026](https://github.com/choukpop/choukpop-games-saves), [October 2026, on Wine](https://github.com/widmonstertony/macos-amd-dx12-research/tree/HEAD/workspace)).
- **Values:** the ones in those files. Their order, and `LOW` for FSR, `MEDIUM` for occlusion, fog, effects and depth of field, and `HIGH` for shadows, come from the [list of levels read from the game's own code](https://github.com/a5tronomy/SB/blob/HEAD/Source/SB/Public/ESBGameUserSettingsQuality.h), June 2025. `LOW` for frame generation, which is how it is turned on, is in four of the fifteen files. Chromatic aberration `OFF` is only written by [this tool](https://github.com/widmonstertony/mac-game-toolkit/blob/HEAD/stellar_blade_fix.py).
- **Frame rate limit:** the [list in the game's own code](https://github.com/a5tronomy/SB/blob/HEAD/Source/SB/Public/ESBFrameLimit.h) has the same seven steps that RPG Site saw in the menu. `FrameLimit_60` and `FrameLimit_240` are in the players' files. `FrameRateLimit`, further down in the same file, stays at 0 in all of them.
- **Display mode:** `FullscreenMode` is 0 in [one player's file](https://github.com/girixyz/savegames) and 1 in [another's](https://github.com/choukpop/choukpop-games-saves). On the ROG Xbox Ally X, 25 December 2026, SoraKami v0.2.1: with 0 the game minimises when the panel is called, 2 of 2 times, and with 1 the panel comes out over it at 60 FPS ([#14](https://github.com/sivvis-coding/omnikami/issues/14), [#11](https://github.com/sivvis-coding/omnikami/issues/11)). So 0 is exclusive and 1 is borderless. 2 should be a window, but nobody has tried it, so it is not among the values. Without borders the limit of AMD holds it worse: 35–46 FPS with 30, against 29–36 in exclusive ([#18](https://github.com/sivvis-coding/omnikami/issues/18)). `FrameLimit`, the limit of the game itself, does not depend on that.
- **Changes made by hand:** [one player](https://github.com/lmxxf/dlss5-on-amd-9070xt-porting/blob/HEAD/Development/history/README.md) corrected `AntiAliasing` in the file and the game used it, on Windows. Among the October 2026 files, a later one keeps the shadows and V-Sync proposed in an earlier one, and only the benchmark results change. That suggests the game ran and kept them, on Wine.
- **FSR modes, menu and hair on a small screen:** [RPG Site](https://www.rpgsite.net/feature/17699-stellar-blade-steam-deck-impressions-recommended-settings-pc-port-features-rog-ally-performance), on Steam Deck and ROG Ally.
- **ROG Ally X at 1080p and 45 FPS, blur at 720p:** [Shacknews](https://www.shacknews.com/article/144687/stellar-blade-pc-impressions). It is the previous model: low settings at 17 W, with some stutter, and medium ones at 25 W.
- **FSR 4.1 on this handheld:** [ASUS](https://rog.asus.com/articles/rog-ally/amd-fsr-upscaling-41-is-coming-to-the-rog-xbox-ally-x-and-x20-in-preview/). It works in games with FSR 3.1 or newer, which this one has according to the [OptiScaler wiki](https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List). AMD added the game to its FSR 4 list in driver 25.6.1, as told by [Wccftech](https://wccftech.com/amd-rolls-out-adrenalin-edition-25-6-1).
- **Image without FSR 3:** [GamingOnLinux](https://www.gamingonlinux.com/2025/06/stellar-blade-works-well-on-linux-steamos-steam-deck/). **With FSR 4:** [SteamDeckHQ](https://steamdeckhq.com/game-reviews/steam-deck/stellar-blade/). Both on Steam Deck.
- **Blur filters to turn off:** [DTGRE](https://www.dtgre.com/2025/06/stellar-blade-pc-performance-guide-max-fps-best-settings.html?m=1). Its FPS figures are not used, because it does not say how it got them.
- **Low settings for a handheld:** [Twisted Voxel](https://twistedvoxel.com/stellar-blade-best-settings-guide-pc-steam-deck/), on Steam Deck.
- **Stutter in the first minutes:** [Digit](https://www.digit.in/features/gaming/stellar-blade-pc-performance-review-rtx-5070-ti-5060-ti-rx-9060-xt-tested.html), on desktop graphics cards.
- **OptiScaler:** [its wiki page for this game](https://github.com/optiscaler/OptiScaler/wiki/Stellar-Blade), tested on an RX 9070 XT and an RTX 5070 Ti.
- **Trophies:** names and percentages from Steam. How to get them, mostly from [PowerPyx](https://www.powerpyx.com/stellar-blade-trophy-guide-roadmap/) and [Gamepressure](https://www.gamepressure.com/stellar-blade/trophies-achievements/z3113f8); the source of each one is in `trophies.json`. Spanish names of places, quests and items from [3DJuegos](https://www.3djuegos.com/juegos/stellar-blade/guias-y-trucos), which calls the skill Ambush «Agresión».
- **Folder of the saved games:** the same two sets of players' files.

## Good to know

- **The names in the file are not the ones in the menu.** Shadows have five levels in both, so `LOW` should be "very low" and `EXTENSION1` "very high". What each FSR level means is not known, so the recipes send the player to the menu for that.
- FSR can be turned off, and its sharpness goes down to 0. That is why there is no `alwaysHas`.
- Since patch 1.3.0, frame generation with FSR needs a restart of the game. [Patch 1.3.1](https://store.steampowered.com/news/app/3489700/view/1807966710805307) fixed it on some handhelds. RPG Site and Shacknews advise against it because of the input lag, and SoraKami only offers it from 40 real FPS.
- Motion blur has no key in the file. Textures have two, one for characters and one for the environment, and V-Sync has two that do not always agree, so none of them is mapped.
- Shacknews saw crashes on ROG Ally after putting the console to sleep with the game open.
- The file has a key for XeSS, but the menu does not offer it.
- Some pages place the settings in `Config/Windows` or in Documents. All the real files come from `WindowsNoEditor`.
- **Two kinds of stutter mods are left out.** Those that only change `Engine.ini`, such as [Ultimate Engine Tweaks](https://www.nexusmods.com/stellarblade/mods/1), go in the settings folder, where SoraKami cannot install or remove them. [This one](https://github.com/Simon3Sarkis/stellar-blade-traversal-stutter-fix) also leaves changes there. It was three weeks old, takes over 1 GB of memory, and had only been measured on one PC, with an RTX 4090.
- The game uses Denuvo Anti-Tamper, which is copy protection, not anti-cheat.
- The Epic version exists. The Vortex extension treats it like the Steam one, with the same program and settings folder.
- «Reflex Boost» and «Focus Boost» are in English in the trophies because no source with their Spanish names was found.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`. [ROG Ally Life](https://rogallylife.com/2025/12/12/stellar-blade-rog-xbox-ally-x/) has a page about this handheld, but it could not be opened, and neither could PCGamingWiki.
- FSR 4.1 in this game on this handheld.
- Whether the game keeps the changes made in the file. Next to the saved games there is a `StellarBladeSetting.sav` that might win over it, as happens with some options in Clair Obscur. To check it: apply a change, open the game and look at its menu.
- Whether Steam Cloud brings back the newer save after copying an older one by hand, which would undo the advice for the endings. If it does, the cloud has to be turned off for this game first.
- Whether the "Handheld PC" preset, or `UMPCMode` in the file, puts back changes made by hand. Shacknews says handhelds are locked to 720p, but it also tested a ROG Ally at 1080p, and GamingOnLinux says nothing is locked.
- Whether the game has anti-cheat. No good source says so either way.
- Render scale: the menu has it, but its key is in none of the files. `bUseDynamicResolution` is always `False`, and no menu option for it was found.
- Whether the game keeps `FullscreenMode` when SoraKami changes it in the file, and whether `PreferredFullscreenMode`, next to it, has a say.
- V-Sync, HDR, clutter density and lighting: their keys exist, but not which one is which in the menu, or what each value does.
- What film grain is called when it is on. All the files have it `OFF`.
- How much it stutters. [Wccftech](https://wccftech.com/stellar-blade-pc-is-a-very-solid-port-from-shift-up/) measured almost 12 % on a desktop PC; RPG Site and Digit hardly noticed any.
- Whether the trophies are the same on PC in every detail: most guides were written for PS5.
- Whether optional enemies count for "Naytiba Researcher" when they are first defeated in New Game+. [A comment on PowerPyx](https://www.powerpyx.com/stellar-blade-trophy-guide-roadmap/) says that Behemoth, Brute and Cocoon do not.
- Whether chests opened again in New Game+ count for "Box Hunter". Gamepressure says yes; [players on PowerPyx](https://www.powerpyx.com/stellar-blade-all-collectible-locations-guide/) say no.
