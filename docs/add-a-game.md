# Add a game

Any game already works without a folder: frame rate, driver options, mods and Steam trophies. A folder in `games/` adds what is specific to that game. **It is only data; you never need to touch `src/`.**

You need the .NET 10 SDK and a copy of this repository.

## 1. Create the folder

```
dotnet run --project tools/SoraKami.Cli -- new-game 3681010
```

The number is in the store address: `store.steampowered.com/app/3681010`. This writes the name and the list of trophies, and `steam-trophies.txt` with what each one asks for in English and Spanish, which is only for you. For a game that is not on Steam, copy the shape below by hand and leave `steamAppId` and `trophies.json` out.

## 2. Fill in `game.json`

Only `id`, `name` and `exe` are required. Everything else is optional: **a missing field is fine, a guessed one is not.**

```jsonc
{
  "$schema": "../../schemas/game.schema.json",
  "id": "my-game",                 // same as the folder
  "name": "My Game",
  "exe": "MyGame-Win64-Shipping.exe", // the running program, not the launcher
  "steamAppId": 123456,
  "nexusDomain": "mygame",         // from nexusmods.com/mygame/mods, if it is there
  "antiCheat": "unknown",          // "present" blocks mods; "none" only if a source says so: name it in README.md
  "settings": {
    "path": "%LOCALAPPDATA%/MyGame/Saved/Config/Windows/GameUserSettings.ini",
    "format": "ini",
    "options": {
      // common name        this game's name for it, and what it accepts
      "renderScale": { "key": "ScalabilityGroups/sg.ResolutionQuality", "min": 50, "max": 100 },
      "shadows":     { "key": "ScalabilityGroups/sg.ShadowQuality", "values": ["0", "1", "2", "3"] }
    }
  },
  "recipes": {
    "blurry": [
      {
        "title": "Sube la resolución interna",
        "why": "Por debajo del 70 % la imagen se ve borrosa en esta pantalla.",
        "set": { "renderScale": "75" },
        "source": "https://example.com/guide"
      }
    ]
  }
}
```

- **Common names** (`renderScale`, `shadows`, `upscaler`…) are the ones listed in [`schemas/game.schema.json`](../schemas/game.schema.json), each with its meaning. Map only those the game has.
- **Values** go exactly as the game writes them in its file, from lowest to highest, always as text. The player reads the usual words in Spanish (`LOW`, `MEDIUM`, `VERY_HIGH`…, also after a prefix that all of them share) and any other as it is.
- **`off`** is the value that turns an option off, and the player reads "no": write it whenever there is one. **`on`** is the one that turns it on, or the best of them.
- **Claude can propose** those values too, except for `preset`, `displayMode`, `hdr`, `frameCap` and `dynamicFps`. Of an option with `on` and `off`, only those two: the others may be for another graphics card. `frameGeneration` without `on` can only be turned off.
- SoraKami only changes keys that already exist in the player's file. It never adds new ones.
- **Keys** in an INI are `Section/Key`, and the last slash separates them: `/Script/MyGame.MySettings/bUseVSync` is right. Values packed inside another one, like `(bBlur=False,Grain=0)`, cannot be reached: explain those in a recipe instead.
- `%GAME%` is the folder of the exe. `..` is not allowed, nor are empty folder names or ones that end in a dot or a space.
- **Values** can only have letters, digits, spaces and `. _ + -`, because they are written into the file as they are. The app shows the player which file each piece of advice changes.
- Leave out what you do not know. `null` is refused.
- **Other stores:** if the Xbox app or Epic version has another program or another settings file, list it in `otherVersions`. Unreal games from the Xbox app usually end in `-WinGDK-Shipping.exe` and keep their settings in `Config/WinGDK`.
- **What cannot be turned off** goes in `alwaysHas`. A game that always scales or always sharpens its image needs `["upscaler"]` or `["sharpness"]` there, so that SoraKami does not do it twice.
- **Recipes** are ordered: put first what helps most and costs least. A step can set options (`set`), point to a mod (`mod`) or just explain (neither of them).
- `tested` stays out until somebody confirms it on the ROG Xbox Ally X.

### Finding the values

1. The game's page on [PCGamingWiki](https://www.pcgamingwiki.com) usually says where the settings file is.
2. Open the file, change one option in the game's menu, save and see which line changed.
3. **Then check it the other way round:** change the line by hand, start the game, close it, and see that your value is still there. Some games keep the real options in another file and overwrite this one. Do not map those options: tell the player which menu to use in a recipe.

**Without the game at hand**, these count as sources too: settings files that players have published, the author's notes of a mod for that game, and patch notes. For the program's name, Unreal games use `<Project>-Win64-Shipping.exe`. What you only saw in somebody's file goes in "Still to be confirmed".

## 3. Add mods, if there are good ones (`mods.json`)

Only mods that improve performance or image, from the author's own page. If the author publishes it on GitHub or Codeberg, give the page of the releases (`https://github.com/<who>/<what>/releases`): SoraKami brings it by itself when the player asks. From any other page the player downloads it, and SoraKami finds it.

```jsonc
{
  "$schema": "../../schemas/mods.schema.json",
  "mods": [
    {
      "id": "smooth",
      "name": "Smooth",
      "what": "Reparte mejor los fotogramas: menos tirones.",
      "url": "https://github.com/author/smooth/releases",
      "files": ["dinput8.dll", "smooth.ini"],
      "testedWith": "1.2",
      "risk": "Sin confirmar en la última versión.",
      "needs": { "frameGeneration": "OFF" }
    }
  ]
}
```

`files` are the main files, with the names that they end up with. If all of them go next to the program, write them without a folder. If not, write them all from the same folder of the game, like `bin/x64/smooth.asi` and `archive/pc/mod/smooth.archive`. They are used to recognise the download and to notice that two mods want the same file. At least one has to be the mod's own, like `smooth.ini` here: many mods come with a `dinput8.dll`, so that one alone says nothing. In a game made with Unreal, name `.pak`, `.ucas` and `.utoc` files without a folder: they go to `Content/Paks/~mods` by themselves.

## 4. Explain the trophies (`trophies.json`)

Steam already gives names, descriptions and percentages. Add what it does not say:

```jsonc
"ACH_012": {
  "name": "Collector",
  "how": "Reúne las 40 notas. El mapa las marca cuando limpias cada campamento.",
  "when": "Después de terminar el juego",
  "missable": false,
  "source": "https://example.com/trophies"
}
```

Use your own words: guides are somebody's work. If you do not know how to get one, leave it with just its name.

## 5. Write down the sources in `README.md`

Where each thing comes from, and what is still to be confirmed.

## 6. Check it

```
dotnet run --project tools/SoraKami.Cli -- check-game my-game
```

Each error says the file, the field and how to fix it. When it shows a ✓, open a pull request: GitHub runs the same check.

To see it in the app without building it, copy the folder to `%LOCALAPPDATA%\SoraKami\games\`.

## If you are an AI assistant

- Work only inside `games/<id>/`. If something does not fit the schema, say so instead of changing `src/` or `schemas/`.
- Every fact about the game needs a page that you have really read. Without one, leave the field out and list it in the folder's `README.md`.
- Texts for the player (`title`, `why`, `what`, `risk`, `how`, `when`) are in plain Spanish. Everything else is in English.
- Finish when `check-game` shows a ✓, and report what you could not confirm.
