# Add a game

Any game already works without a folder: frame rate, driver options, mods and Steam trophies. A folder in `games/` adds what is specific to that game. **It is only data; you never need to touch `src/`.**

You need the .NET 10 SDK and a copy of this repository.

## 1. Create the folder

```
dotnet run --project tools/OmniKami.Cli -- new-game 3681010
```

The number is in the store address: `store.steampowered.com/app/3681010`. This writes the name and the list of trophies. For a game that is not on Steam, copy the shape below by hand and leave `steamAppId` and `trophies.json` out.

## 2. Fill in `game.json`

Only `id`, `name` and `exe` are required. Everything else is optional: **a missing field is fine, a guessed one is not.**

```jsonc
{
  "$schema": "../../schemas/game.schema.json",
  "id": "my-game",                 // same as the folder
  "name": "My Game",
  "exe": "MyGame-Win64-Shipping.exe", // the running program, not the launcher
  "steamAppId": 123456,
  "antiCheat": "unknown",          // "present" blocks mods; "none" needs a source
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
- **Values** go exactly as the game writes them in its file, from lowest to highest, always as text.
- OmniKami only changes keys that already exist in the player's file. It never adds new ones.
- `%GAME%` is the folder of the exe. `..` is not allowed.
- **Recipes** are ordered: put first what helps most and costs least. A step can set options (`set`), point to a mod (`mod`) or just explain (neither of them).
- `tested` stays out until somebody confirms it on the ROG Xbox Ally X.

### Finding the values

1. The game's page on [PCGamingWiki](https://www.pcgamingwiki.com) usually says where the settings file is.
2. Open the file, change one option in the game's menu, save and see which line changed.

## 3. Add mods, if there are good ones (`mods.json`)

Only mods that improve performance or image, from the author's own page. OmniKami does not download them: it opens the page and installs what the player downloads.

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

`files` are the main files as they end up in the game folder. They are used to recognise the download and to notice that two mods want the same file.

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
dotnet run --project tools/OmniKami.Cli -- check-game my-game
```

Each error says the file, the field and how to fix it. When it shows a ✓, open a pull request: GitHub runs the same check.

To see it in the app without building it, copy the folder to `%LOCALAPPDATA%\OmniKami\games\`.

## If you are an AI assistant

- Work only inside `games/<id>/`. If something does not fit the schema, say so instead of changing `src/` or `schemas/`.
- Every fact about the game needs a page that you have really read. Without one, leave the field out and list it in the folder's `README.md`.
- Texts for the player (`title`, `why`, `what`, `risk`, `how`, `when`) are in plain Spanish. Everything else is in English.
- Finish when `check-game` shows a ✓, and report what you could not confirm.
