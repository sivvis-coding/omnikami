# Path of Exile 2

**This is an online game, and an account can be lost.** That is why there is no `mods.json`, no `settings` in `game.json`, and `antiCheat` is `present`. Read the next section before adding any of them.

## What Grinding Gear Games says

- **Modifying the game:** its [Terms of Use](https://www.pathofexile.com/legal/terms-of-use-and-privacy-policy) cover both games. Clause 7(b) forbids to "Modify or adapt (including through third parties and third-party tools) the game client or its data, other than in the normal course of PoE gameplay as permitted in accordance with the Licence."
- **Programs like this one:** its [third-party policy](https://www.pathofexile.com/developer/docs) allows apps that run apart from the game ("While not encouraged, these are permitted"). About "Executable apps that interact with the game or game files" it says: "This behaviour is strictly against our Terms of Use (sections 7b, 7c, 7i). Creation or use of these type of applications will result in immediate account termination."
- **Anti-cheat:** the privacy policy on the same page as the terms, updated in November 2026, lists "Anti-cheat and security related information", with "running process list (PC only)" and "user behaviour and status that may be related to cheating software", used "to detect and observe cheating behaviours and consider restricting or banning access to the service".
- **The client notices changes to itself:** hotfix 0.1.1f, of March 2025, "Fixed Steam Deck and other Wine-based clients being incorrectly warned for modifying the client", as quoted by [GamingOnLinux](https://www.gamingonlinux.com/2025/03/path-of-exile-2-gets-a-fix-for-linux-steam-deck-being-detected-as-cheating). The original post was not opened.
- **Changing game files:** for a race in March 2025, [its staff announced](https://www.pathofexile.com/forum/view-thread/3732799) that players who got around the 16:9 limit "by modifying their game files will be disqualified from the event and their account will be banned for breaching our Terms of Use".
- **Editing the settings file by hand:** its official account [told players to do it](https://x.com/pathofexile/status/1908227562733797720) in April 2025: "You can try changing your renderer in the Documents\My Games\Path of Exile 2\poe2_production_Config.ini file", from `renderer_type=Vulkan` to `renderer_type=DirectX12`.
- **OptiScaler and ReShade:** no statement from the staff was found. Players [tell of a warning](https://www.pathofexile.com/forum/view-thread/3786781) after using OptiScaler, that threatens to close the account the next time: one at first hand in June 2025, one at second hand from July 2026, and another player who "just ran into this error" in November 2026. Others in the same thread used it without one.
- **Lossless Scaling:** asked about it in the first game's days, in January 2024, [a member of the staff](https://www.pathofexile.com/forum/view-thread/3485805) did not approve or forbid it: "we're unable to guarantee if a tool is allowed or would remain allowed in the future. If you're unsure if a tool falls within these guidelines, we'd suggest refraining from using such a tool."

## Why the settings are not mapped

Editing the file by hand is tolerated: the game writes it, and its makers have told players to change it. **A program that does it for the player is another matter.** The policy above bans apps that interact with "game files" and does not say whether the settings file is one of them. Until Grinding Gear Games says so, the recipes send the player to the game's own menu.

If that ever gets cleared up, this is what is known:

- The file is `%DOCUMENTS%/My Games/Path of Exile 2/poe2_production_Config.ini`, in INI format, according to the official message above. Graphics are in `[DISPLAY]`.
- Real files published by players: [December 2024](https://github.com/doitsujin/dxvk/issues/4530), [April 2025](https://github.com/cedws/dotfiles-esports-cafe/tree/HEAD/Documents/My%20Games/Path%20of%20Exile%202), [August 2025](https://github.com/kutan16/my-documents-saved-game-files), and [June 2026](https://github.com/jakeuj/poe-mac-config/blob/HEAD/poe2_production_Config.ini). **None is from 1.0.**

| Key in `[DISPLAY]` | Values seen in those files |
|---|---|
| `use_dynamic_resolution` | `true`, `false` |
| `dynamic_resolution_fps` | `60`, `120` |
| `shadow_type` | `Low`, `High` |
| `texture_quality` | `TextureQualityLow`, `TextureQualityHigh` |
| `upscale` | `NIS`, `DLSS`; neither FSR nor the value for off |
| `upscale_sharpness` | from `0` to `0.497` |
| `screenspace_effects` | `1`, `2` |
| `global_illumination_detail` | always `0`, even with everything else on high |
| `use_dynamic_particle_culling2` | `true`, `false` |
| `vsync` | `Off`, `Adaptive` |

- V-Sync may have changed its name: [a player on 1.0](https://github.com/ValveSoftware/Proton/issues/8296) writes `vsync_mode=Off`.
- The frame rate limit needs two keys, `framerate_limit` and `framerate_limit_enabled`, and the schema only has room for one.
- [poe2settings.com](https://poe2settings.com/guides/poe2-0-5-0-performance-guide) gives keys such as `render_scaling` and `streaming_cache_pool_size`. They are in none of the real files.

## Sources

- **Release date:** 11 December 2026, on [Steam](https://store.steampowered.com/app/2694490).
- **Program name:** `PathOfExileSteam.exe` on Steam, from [a tool that reads it in its Steam folder](https://github.com/Ehco/LocalExile2/blob/HEAD/scripts/re/poe2/pe2.py) (November 2026) and [a crash report from December 2026](https://github.com/ValveSoftware/Proton/issues/8296). `PathOfExile.exe` for the standalone client and `PathOfExile_KG.exe` for the one by Kakao Games, from [the tests of a companion app](https://github.com/navali-creations/hinekora/blob/HEAD/e2e/helpers/poe-process-fixture.ts) (July 2026).
- **FSR 4.1:** the [1.0.0 patch notes](https://pathofexile2.com/community/post/683): "Updated AMD FSR to version 4.1, though non-AMD GPUs will use 3.1.6."
- **NIS looking bad, 1080p on ROG Ally, stutter after loading, multithreading and culling, lighting with shadows only:** [RPG Site](https://www.rpgsite.net/feature/16659-path-exile-2-steam-deck-recommended-settings-asus-rog-ally-gameplay-impressions), from December 2024, on Steam Deck and ROG Ally at 25 W. It is two years old, but its author tested it himself.
- **Dynamic resolution making text hard to read, and 40 FPS:** only [PoE2 Path](https://poe2path.com/guides/poe2-steam-deck-guide/), from December 2026, on Steam Deck. Many of its figures come from other people.
- **Dynamic resolution when the GPU is the limit:** the [0.4.0 patch notes](https://www.pathofexile.com/forum/view-thread/3883495), December 2025: "When GPU bound, lowering render resolution or using Dynamic Resolution will improve performance."
- **Trophies:** names and percentages from Steam. How to get them, from [Output Lag](https://outputlag.com/guides/path-of-exile-2-trophy-guide-achievements-list-platinum/) and its other guides for 1.0. The trophy guide also says that none can be missed. They were compared with [Gamertag Mythras](https://gamertagmythras.com/blog/path-of-exile-2/path-of-exile-2-achievements-trophies). Spanish names of places, bosses and items from [PoE2DB](https://poe2db.tw/sp/).

## Good to know

- **The first Path of Exile also runs as `PathOfExileSteam.exe`**, and as `PathOfExile.exe` outside Steam. OmniKami recognises a game by its program, so it can take one for the other.
- **`present` does not mean Easy Anti-Cheat or BattlEye.** Grinding Gear Games says that it has anti-cheat functions, but names no product.
- `nexusDomain` is left out because nothing from there should be installed.
- The game's upscaler can be turned off, according to [a player on 1.0](https://github.com/ValveSoftware/Proton/issues/8296). It is in `alwaysHas` because the value for off is not known, and to avoid adding RSR on top of FSR 4.1.
- The names of the options in the recipes are descriptions, not the exact words in the Spanish menu, which were not found.
- The menu has its own sharpness option, according to RPG Site. OmniKami cannot see it here and may still suggest RIS: use only one of the two.
- Vulkan or DirectX 12: sources disagree about which one runs better on AMD, so there is no recipe. The official advice is to change to DirectX 12 if the game crashes on opening with Vulkan.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself. No step is marked as `tested`. [ROG Ally Life](https://rogallylife.com/2025/12/18/path-of-exile-2-rog-xbox-ally-x/) has a page about this handheld, but it could not be opened. Other pages only give estimates.
- Whether an app may change the settings file. Only Grinding Gear Games can answer that.
- The names of the program in the Epic version and in the Xbox app. The Xbox one keeps its settings in `poe2_production_XPA_Config.ini`, according to [one analysis of the program](https://github.com/Ali-Bueno/poe2-access/blob/HEAD/docs/research/game-distributions.md).
- Whether FSR 4.1 is really the one that runs on this GPU. The notes only say AMD.
- Whether version 1.0 still starts with NIS on this handheld.
- What Dynamic Culling removes. Its key talks about particles, and the recipe says effects for that reason.
- **"Archaeologist":** no explanation, because the sources disagree. Output Lag says that it is the temple opened with six beacons in Act 3; Sportskeeda, a place on the Atlas; and Gamertag Mythras, that nobody knows. PoE2DB gives the Lost Temple area level 65, that of the first maps.
- **"Forced Entry":** Output Lag believes that the Deserted Post at the end of "The Runeseeker" is the place. PoE2DB has that area in Act 4, and Steam's internal name for the trophy says Act 4 too.
- **"Master of the Atlas":** the final boss should be the Arbiter of Divinity. Output Lag and Gamertag Mythras both say that it is their own reading.
- Whether a map counts for the tier trophies as soon as its boss is dead.
