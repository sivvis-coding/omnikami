# PRAGMATA

## Sources

- **Program name:** `PRAGMATA.exe`, from the [Vortex extension for the game](https://github.com/ChemGuy1611/ChemBoy1-Vortex-Games/blob/HEAD/game-pragmata/index.js), the [RenoDX metadata](https://github.com/clshortfuse/renodx/blob/HEAD/src/games/pragmata/metadata.json), which ties it to the Steam number of the released game, and [OptiScaler's list of games](https://github.com/optiscaler/OptiScaler/blob/HEAD/OptiScaler/misc/GameConfigs.cpp). The demo, Sketchbook, is another program: `PRAGMATA_SKETCHBOOK.exe`.
- **Mods on Nexus:** the name `pragmata` in the address comes from the links on [PCGamingWiki](https://www.pcgamingwiki.com/wiki/Pragmata). Nexus itself could not be opened.
- **This handheld at 1080p:** [NoobFeed](https://www.noobfeed.com/hardware/rog-xbox-ally-x-pragmata-1080p-fsr3-upscaling), on a ROG Xbox Ally X at 25 W: 40 to 65 FPS with FSR 3 in Performance. It is the only page found about this exact handheld, and it is badly written: it reads like the transcript of a video. "Light around the world to a minimum" is taken as global illumination. It also says that the Performance and Minimum presets use FSR 1, and the other two no upscaling.
- **FSR 1 against FSR 3, the 40 FPS limit and FSR 3 in Quality:** [Steam Deck HQ](https://steamdeckhq.com/game-reviews/pragmata/), on Steam Deck. It uses Quality in its settings for a better image, but saw no big change from Balanced alone, so that step comes late.
- **FSR 4.1 on this handheld:** [ASUS](https://rog.asus.com/articles/rog-ally/amd-fsr-upscaling-41-is-coming-to-the-rog-xbox-ally-x-and-x20-in-preview/). It works in games with FSR 3.1 or newer, which this one has according to the [OptiScaler wiki](https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List) and PCGamingWiki.
- **Ray tracing, and which cards get FSR 4 in the menu:** [Tom's Hardware](https://www.tomshardware.com/video-games/pc-gaming/pragmata-pc-performance-review), on desktop graphics cards.
- **Blur filters and the memory meter:** [Sportskeeda](https://tech.sportskeeda.com/gaming-news/pragmata-pc-optimization-guide-best-settings-visuals-performance). Its table shows that lens distortion and chromatic aberration are the same option. [Corsair](https://www.corsair.com/ww/en/explorer/gamer/gaming-pcs/best-settings-for-pragmata/) calls those filters a matter of taste.
- **Shadow cache:** [Showmetech](https://en.showmetech.com.br/pragmata-no-pc-benchmark-configuracoes-otimizadas/), which sums up the tests of BenchmarKing.
- **Frame rate limits in the menu:** 30, 60, 120 or none, from PCGamingWiki.
- **OptiScaler and REFramework:** [the wiki page for this game](https://github.com/optiscaler/OptiScaler/wiki/PRAGMATA), tested on an RX 9070 XT and an RTX 5070 Ti, and the [notes of REFramework](https://github.com/praydog/REFramework-nightly/releases). The files of `REFramework.zip` were read from the release of 23 December 2026.
- **Trophies:** names and percentages from Steam. How to get them, mostly from [PowerPyx](https://www.powerpyx.com/pragmata-trophy-guide-roadmap/), [Eliteguías](https://www.eliteguias.com/trucos/p/pragmata.php) and [Vandal](https://vandal.elespanol.com/guias/guia-pragmata-trucos-consejos-y-secretos); the main source of each one is in `trophies.json`. A few are from [Selphie1999](https://selphie1999gaming.com/game-guides/pragmata/pragmata-can-i-borrow-that-how-to-borrow-a-shield-from-an-enemy/) and Gamer Guides ([LunaDigger](https://www.gamerguides.com/pragmata/guide/trophies-and-achievements/guides/courage-in-desperation-trophy-achievement-guide)). `missable: false` comes from PowerPyx, which counts one missable trophy in all, and Gamer Guides, which counts none; Vandal says the same of every collectible. Spanish names of places, enemies and items are from Vandal and Eliteguías.

## Good to know

- **The settings are not mapped.** The file is `config.ini`, next to the program (PCGamingWiki and Vortex agree), so it would be `%GAME%/config.ini`. But no page shows what is inside. Only [Wccftech](https://wccftech.com/how-to/pragmata-how-to-solve-crashing-issues-on-pc/) names three lines, `FrameGeneration=On`, `PathTracing=On` and `Upscale Algorithm=DLSS`, without their section or the other values, and it does not even spell the file's name the same way twice. That is not enough to write in a player's file, so every recipe points to the game's menu.
- **It reacts to modified files.** The game has Denuvo, which is copy protection, and Capcom Anti-Tamper on top (PCGamingWiki). Neither is anti-cheat, and it is a game for one player. But that protection makes it crash with tools that load a DLL next to the program, unless REFramework is there to get around it. OptiScaler therefore needs REFramework, and both can stop working after each update of the game. [FineWine's notes](https://github.com/stoicswe/FineWine/blob/HEAD/docs/project-information/50-re-engine.md) saw the same: with one byte of its code changed in memory, it crashed after five minutes.
- Denuvo lets the game run on five different PCs a day (PCGamingWiki). [RPG Site](https://www.rpgsite.net/feature/20123-which-is-the-best-version-of-pragmata-ps5-pro-switch-2-xbox-series-x-ps5-steam-deck-and-pc-tested) had trouble with the DRM just by changing the Proton version on Steam Deck.
- REFramework is in `mods.json` only because OptiScaler does not work without it. It does nothing for the image.
- Upscaling can be turned off (Steam Deck HQ did). That is why there is no `alwaysHas`.
- FSR 4 in the menu is only for Radeon RX 9000. RPG Site had only FSR 1 and FSR 3 on handhelds.
- Tom's Hardware found plenty of artifacts in FSR 3 frame generation, on particles and see-through menus. NoobFeed liked it on this handheld. That is why it comes last, and only from 40 real FPS.
- Showmetech says that the game does not stutter while it prepares its effects or loads areas, so there is no recipe about it. The pages with "stutter fixes" found are from sellers of game boosters and were not used.
- The option names in the recipes are described, not quoted: no source with the menu in Spanish was found.
- There is no Xbox app version: the Vortex extension says so, and RPG Site says that it has no Play Anywhere.
- **"You're Not Getting Away That Easy" may be missable.** PowerPyx says it is, because Sweepers appear in few places and somewhat at random. [Gamer Guides](https://www.gamerguides.com/pragmata/guide/trophies-and-achievements/guides/trophy-and-achievement-roadmap) says that nothing is, and several players on PowerPyx made one come back by going to the Shelter and returning. `missable` is left out and the guide says to go for it at once.
- **"Can't Stop, Won't Stop" may be too.** Steam asks for it during the main story, and one player on PowerPyx did not get it in Unknown Signal but did in the next playthrough. Another was only missing the auto-hack ability. `missable` is left out and the guide says to check before the final boss.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`.
- What `config.ini` has inside: sections, keys and values, and whether the game keeps changes made by hand. With the file of one player, the settings could be mapped.
- FSR 4.1 in this game on this handheld.
- OptiScaler with the graphics of this handheld, and whether it adds anything to the FSR 4.1 of the console.
- Whether the game has anti-cheat. No source says so either way.
- Whether the game always sharpens its image. A mod on Nexus seems to turn that off, but its page could not be opened. If it does, `alwaysHas` needs `sharpness`.
- Mods 60 (more graphics options) and 94 (filters off) on Nexus, for the same reason.
- Which LMT make up each series for "Replicating Extraordinaire!". Steam asks for one series; Vandal says all 16.
- How many stamp boards there are: PowerPyx counts four and Vandal lists five. Both agree that the first one has 9 squares.
- When hide-and-seek becomes available: the guides say from the end of the Terra Dome to the Lunum Mines.
- Two Spanish names matched by their description: "Sobrecarga" for PowerPyx's Overdrive Protocol, used in the Sweeper guide, and "Amotinador" for the hacking node that confuses enemies, which the shield guide does not name.
- Whether the trophies are the same on PC in every detail: most guides were written for PS5.
