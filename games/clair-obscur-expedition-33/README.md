# Clair Obscur: Expedition 33

## Sources

- **Mods on Nexus:** [its page there](https://www.nexusmods.com/clairobscurexpedition33/mods).
- **Program name:** `SandFall-Win64-Shipping.exe` on Steam, from [RipperMoonKit](https://github.com/MoonTheRipper/RipperMoonKit/blob/HEAD/docs/clair-obscur-dlss-metalfx.md).
- **Settings file and keys:** real files published by players ([June 2025](https://github.com/Lenartov/Sandfall/blob/HEAD/Saved/Config/Windows/GameUserSettings.ini), [August 2025](https://github.com/kutan16/my-documents-saved-game-files), [December 2026](https://github.com/choukpop/choukpop-games-saves)).
- **Which settings survive a start of the game, `frameGeneration` 0 as "off", and no anti-cheat:** [Game-Setting-Aligner-Agent](https://github.com/ElyZeng/Game-Setting-Aligner-Agent/blob/HEAD/config_manager/profiles/clair-obscur-expedition-33.json), tested by its author on the Steam version in December 2026. The anti-cheat answer is a scan of the installed files.
- **TSR against XeSS, and the image filters in the menu:** [RPG Site](https://www.rpgsite.net/feature/17274-clair-obscur-expedition-33-steam-deck-recommended-settings-thank-you-update-performance-impressions), on Steam Deck.
- **Cost of shadows, effects and foliage:** [Switchblade Gaming](https://www.switchbladegaming.com/game-settings/expedition-33-pc-settings/), which quotes somebody else's test on an RTX 4090.
- **27-30 FPS on the ROG Xbox Ally X:** [Notebookcheck](https://www.notebookcheck.net/Asus-ROG-Xbox-Ally-X-Digital-Foundry-cautions-gamers-as-handheld-console-s-performance-is-reportedly-uninspiring.1103840.0.html), about a Digital Foundry test made before the handheld was released, and before patch 1.5.0.
- **FSR 4 and the second "Old Key":** [official notes of patch 1.5.0](https://steamcommunity.com/games/1903340/announcements/detail/491585297311596634).
- **ClairObscurFix:** [its page and release notes](https://codeberg.org/Lyall/ClairObscurFix). The file names come from its 0.0.15 download.
- **Trophies:** Spanish names of places and skills from Steam. How to get them, from [PowerPyx](https://www.powerpyx.com/clair-obscur-expedition-33-trophy-guide-roadmap/). [Push Square](https://www.pushsquare.com/guides/clair-obscur-expedition-33-trophy-guide-all-trophies-and-how-to-get-the-platinum) disagrees on two: it places Clea in the Endless Tower, not in Flying Manor, and "Back to Lumière" at the start of act 3, not at the end of act 2.

## Good to know

- **Do not map quality levels, V-Sync or the frame rate limit.** They are in the file (`sg.*Quality`, `bUseVSync`, `FrameRateLimit`), but in the Game-Setting-Aligner-Agent test the game overwrote them when it started with the ones in `SharedGameUserSettings.sav`, a binary file. That is why the recipes explain what to change in the menu instead of changing it.
- Motion blur, film grain, chromatic aberration and vignette are packed inside one long `SettingsData=(...)` value, which SoraKami cannot edit.
- The Xbox app version has another program (`SandFall-WinGDK-Shipping.exe`) and another settings folder (`Config/WinGDK`). Both are covered, but the options were only seen in files from the Steam one.
- The game always sharpens the image, and has no option for it. That is why `alwaysHas` includes it, and SoraKami does not add RIS on top. ClairObscurFix can lower it.
- In 1.5.6 some PCs crash when entering the Reacher or leaving the Manor. Until it is fixed, the studio recommends any Global Illumination below Epic.
- OptiScaler is not included: [its wiki](https://github.com/optiscaler/OptiScaler/wiki/Clair-Obscur-Expedition-33) reports flickering and black cutscenes with FSR 4, and the game has had its own FSR 4 since 1.5.0.
- [COExp33](https://github.com/ru-bem/COExp33-The-Definitive-Performance-Mod) is not included: it goes in the settings folder, not in the game's, and its author expects little gain on AMD.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`.
- Whether FSR 4 shows up on this handheld.
- Upscaler and its quality. Only `CurrentSelectedUpscaler=DLSS` was seen in real files; how the game writes TSR, FSR and XeSS, what each quality number means, and whether there is an "off" are unknown.
- All the values of `frameGeneration`. Players' files show 0 and 17; there may be more, and it is not known what 17 stands for.
- Resolution scale: `sg.ResolutionQuality` exists, but no source gives its limits or says whether it survives a start of the game.
- Window mode: `FullscreenMode` exists, but no source for what 0, 1 and 2 mean was read.
- HDR: `bUseHDRDisplayOutput` exists, but nobody has checked that it works.
- ClairObscurFix on 1.5.6. Its last version is from December 2025, for 1.5.0.
- "Overcharge" and "Professional": whether they can be missed for good. PowerPyx marks the second as missable and Push Square does not.
- "Endless": whether the bosses added to the tower in 1.5.0 count. Both guides are older.
- Names in quotes in the trophies, such as «Flying Manor», are in English because no source with the Spanish ones was found.
