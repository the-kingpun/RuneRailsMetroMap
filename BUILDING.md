# Building from source

`dotnet build src -c Release -p:RefDir=<folder>` with a folder that holds copies of these files:

- from `valheim_Data/Managed`: `assembly_valheim.dll`, `assembly_utils.dll`, `assembly_guiutils.dll`, `gui_framework.dll`, `SoftReferenceableAssets.dll`, `Splatform.dll`, `Unity.InputSystem.dll`, `Unity.TextMeshPro.dll`, `netstandard.dll` and the `UnityEngine*.dll` files
- from `BepInEx/core`: `BepInEx.dll` and `0Harmony.dll`
- from Balrond Rune Rails 1.1.2: `BalrondRuneRails.dll`

`python3 tools/make_icons.py assets` draws the built-in icons and the wood texture.

`dotnet run --project tests` runs the map logic tests.

## Package for Thunderstore

The zip holds `manifest.json`, `icon.png` and `CHANGELOG.md` from the `thunderstore` folder, `README.md`, `LICENSE`, the built `RuneRailsMetroMap.dll` in `plugins`, and in `icons` the images `logo_dark.png`, `logo_light.png`, `station_major.png`, `station_minor.png` and `train.png` from `assets`. The version number is in the manifest, `src/RuneRailsMetroMap.csproj` and `src/Game/Plugin.cs`.
