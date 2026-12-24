# Building from source

`dotnet build src -c Release -p:RefDir=<folder>` with a folder that holds copies of these files:

- from `valheim_Data/Managed`: `assembly_valheim.dll`, `assembly_utils.dll`, `assembly_guiutils.dll`, `gui_framework.dll`, `SoftReferenceableAssets.dll`, `Splatform.dll`, `Unity.InputSystem.dll`, `Unity.TextMeshPro.dll`, `netstandard.dll` and the `UnityEngine*.dll` files
- from `BepInEx/core`: `BepInEx.dll` and `0Harmony.dll`
- from Balrond Rune Rails 1.1.2: `BalrondRuneRails.dll`

`python3 tools/make_icons.py assets` draws the built-in icons and the wood texture.

`dotnet run --project tests` runs the map logic tests.

## Package for Thunderstore

The zip holds `manifest.json`, `icon.png` and `CHANGELOG.md` from the `thunderstore` folder, `README.md`, `LICENSE`, the built `RuneRailsMetroMap.dll` in `plugins`, and in `icons` the images `logo_dark.png`, `logo_light.png`, `station_major.png`, `station_minor.png` and `train.png` from `assets`. The version number is in the manifest, `src/RuneRailsMetroMap.csproj` and `src/Game/Plugin.cs`.

## Publish on Thunderstore

Publishing a GitHub release sends its zip to Thunderstore (`.github/workflows/publish.yml`). The zip is built beforehand, because GitHub does not have the game's files.

Set up once:

1. On the [service accounts page of the team](https://thunderstore.io/teams/KingpunMods/service-accounts), press **Add Service Account**, give it a nickname such as `github`, and copy the token. It is shown only once.
2. Add it as a [repository secret](https://github.com/the-kingpun/RuneRailsMetroMap/settings/secrets/actions/new) with the name `THUNDERSTORE_TOKEN`.
3. Press **Run workflow** on [the workflow's page](https://github.com/the-kingpun/RuneRailsMetroMap/actions/workflows/publish.yml). This only checks the token.

For every version:

1. Raise the version number, add it to `thunderstore/CHANGELOG.md`, build the zip and push.
2. [Draft a release](https://github.com/the-kingpun/RuneRailsMetroMap/releases/new) with the version as its tag, such as `1.0.2` or `v1.0.2`, and attach the zip.
3. Press **Publish release**.

Drafts and pre-releases are not sent. The upload is refused when the version in the zip differs from the tag or has no entry in the changelog. Versions that are already on Thunderstore, and 1.0.1 and older, are skipped.
