# FINAL FANTASY VII REMAKE INTERGRADE

## Sources

- **Mods on Nexus:** [its page there](https://www.nexusmods.com/finalfantasy7remake/mods).
- **Program name:** `ff7remake_.exe`, with an underscore, in `End/Binaries/Win64`, from [FFVIIHook](https://www.nexusmods.com/finalfantasy7remake/mods/74), which warns that the game brings two programs and that the other one is not the game. The [recipe of another handheld tool](https://github.com/Hooandee/panel-de-control/blob/HEAD/game-recipes/games/1462040.json) has the same path. On Epic it has the same name and folder, from [FF7 EpicHook](https://www.nexusmods.com/finalfantasy7remake/mods/2297).
- **Where the settings are:** in `ff7remakedevice.sav`, a binary file, described in [Materia's notes](https://github.com/EeK9X/Materia/blob/HEAD/docs/ingame-settings-sav.md), November 2026. The menu options come from there too.
- **Dynamic resolution, frame pacing, V-Sync and textures with little graphics memory:** [PCGamingWiki](https://www.pcgamingwiki.com/wiki/Final_Fantasy_VII_Remake_Intergrade). [Wccftech](https://wccftech.com/final-fantasy-vii-remake-intergrade-pc-update-1-001/) quotes the note of the 1.001 update about 90 FPS and above.
- **1080p on this handheld:** [Windows Central](https://www.windowscentral.com/gaming/xbox/ive-been-playing-final-fantasy-7-remake-on-xbox-its-officially-the-best-version), January 2026: ROG Xbox Ally X, high graphics, 30 to 50 FPS or more even in the lowest power mode. It is the Xbox version, not the Steam one.
- **Shadows on low:** [players' settings on rogally.games](https://rogally.games/game/final-fantasy-vii-remake-3030-49974), on the first ROG Ally with a Z1 Extreme: about 55 FPS at 1080p and 18 W.
- **Fewer characters:** the [Steam Deck setup](https://www.nexusmods.com/finalfantasy7remake/mods/1851) by the author of Stupidly Simple Optimizer.
- **DirectX 11:** [PC Gamer](https://www.pcgamer.com/final-fantasy-7-remake-stuttering-fix), December 2021.
- **Mods:** the page of [Luma](https://www.nexusmods.com/finalfantasy7remake/mods/1974) (3.1, December 2026) and the list of files that Nexus shows for its download.
- **Trophies:** names from Steam. How to get them, mostly from PowerPyx ([main game](https://www.powerpyx.com/final-fantasy-vii-remake-trophy-guide-roadmap/), [INTERmission](https://www.powerpyx.com/final-fantasy-vii-remake-intermission-yuffie-dlc-trophy-guide-roadmap/)); the source of each one is in `trophies.json`. Spanish names of quests, places, weapons and challenges from [Eliteguías](https://www.eliteguias.com/guias/f/ff7r/final-fantasy-vii-remake.php). It does not give the English ones: they are matched by place, order and description. «Steel Reaper» stays in English because its Spanish name could not be matched for certain.
- Nexus and PCGamingWiki were read through their public APIs, because their pages refuse automated visits.

## Good to know

- **There is no `settings`.** The game keeps its options in that binary file, which SoraKami cannot change. It does not read `Engine.ini` without FFVIIHook. All the recipes send the player to the menu, to Steam or to a mod.
- **Two programs.** `ff7remake.exe`, without the underscore, only starts the other one on Steam.
- The menu has few options: window mode, resolution, textures (high or low), shadows (high or low), 30, 60, 90 or 120 FPS, characters displayed and HDR. It has no FSR, and TAA is always on.
- Dynamic resolution has no switch, but it stops with the limit at 90 or 120. That is why it is not in `alwaysHas`.
- **Luma on Nexus is not the one on GitHub.** The [GitHub build](https://github.com/Filoppi/Luma-Framework/releases) needs ReShade and DirectX 11. The one on Nexus needs neither since version 3.
- Luma's page says that mods that change the game's settings "may conflict" with it. It is a warning in `risk`, not a `conflictsWith`, which would stop the player from installing both.
- **Mods left out:**
  - [Stupidly Simple Optimizer](https://www.nexusmods.com/finalfantasy7remake/mods/2054): it brings two files, `Z_Beta_4_P.pak` and `Z_Beta_4_Alt_P.pak`, and its author does not say whether both are meant to be there. SoraKami would install both.
  - [FFVIIHook](https://www.nexusmods.com/finalfantasy7remake/mods/74): by itself it improves nothing, and its `Engine.ini` goes in Documents, where SoraKami cannot install it. The same goes for the mods that are only an `Engine.ini`.
  - [Async Shader Compile](https://www.nexusmods.com/finalfantasy7remake/mods/2130): it is only a `d3d12.dll`, a name that many mods use.
  - [FF7RemakeFix](https://codeberg.org/Lyall/FF7RemakeFix): for ultrawide screens.
  - [Materia](https://github.com/EeK9X/Materia): a program of its own.
  - [OptiScaler](https://github.com/optiscaler/OptiScaler/wiki/FINAL-FANTASY-VII-REMAKE-INTERGRADE): it needs the GitHub build of Luma, and the one on Nexus already brings FSR.
- **No trophy can be missed for good**, says PowerPyx: chapter selection opens after the story. Many of them mean playing a chapter again, so their guides say when it is better not to skip them.
- Leaving a repeated chapter before the end loses what was done in it, except music discs and manuscripts, says [Eliteguías](https://www.eliteguias.com/guias/f/ff7r/final-fantasy-vii-remake_post-game.php).
- For the delta lock in chapter 7, PowerPyx says four times in a row and Eliteguías four in total. The guide only says four.
- Eliteguías puts the malboro in the chapter 16 simulator on one page and in chapter 17 on others. PowerPyx is clear that it is the one in chapter 17.

## Still to be confirmed

- Everything on the ROG Xbox Ally X itself with the Steam version. No step is marked as `tested`.
- Luma on this handheld, and whether Luma's FSR 4 works on its graphics.
- How to press Insert, which opens the menu of Luma, without a keyboard on the handheld.
- Whether "characters displayed" really eases the processor. It is offered in that case because PC Gamer saw the worst stutter where many characters gather.
- The name of the program in the Xbox version for PC. It is in `Content/End/Binaries/WinGDK`, but the sources do not agree on `ff7remake.exe` or `ff7remake_.exe`, so it is not in `otherVersions`.
- Whether the game has anti-cheat. No source says so either way.
- Whether "Master of Fate" asks for the INTERmission trophies on Steam. On PlayStation it does not.
- Whether the January 2026 aids (full HP and MP, 9999 damage) leave the achievements on in Steam. PowerPyx says so for PlayStation.
- Whether the letter for "Divine Gratitude" needs all 24 quests or only those in chapter 14. PowerPyx only knows that 24 is enough.
- The challenge against Weiss: whether it has to be on Hard.
- Whether the trophies are the same on PC in every detail: the guides were written for PlayStation.
