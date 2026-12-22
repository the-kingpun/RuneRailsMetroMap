# Rune Rails Metro Map

A companion mod for [Balrond Rune Rails](https://thunderstore.io/c/valheim/p/Balrond/balrond_runerails/). It draws your rail network on the world map like a metro map: colored lines, named stations and live trains.

**Test version 0.1.0.**

## Install

Needs BepInEx, [Jotunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/) and Balrond Rune Rails. Put `RuneRailsMetroMap.dll` in `BepInEx/plugins`. In multiplayer, install it on the server and on every player's game.

## Pieces

All three are in the Hammer (Misc) and in the Railway Hammer. They need a workbench nearby.

| Piece | Use | Alt + Use |
| --- | --- | --- |
| **Rail Line Marker** | Switch to the next line color | |
| **Rail Station Marker** | Type the station name | Switch between minor and major station |
| **Rail Map** (4 x 4 m board) | Scan the world and rebuild the map | Change size: 2, 4, 6 or 8 m |

The markers snap to the end of a track piece. The post stands 1.5 m to the side; rotate the piece to choose the side.

Tracks, line colors and stations change on the map only when someone uses a Rail Map. Trains move on their own.

## How line colors spread

- One line marker colors all track connected to it.
- To give a branch its own line, put another marker on the branch, a little past the switch. The branch changes color from the switch onwards.
- Two markers on the same stretch of track meet halfway.
- A Rune Rails crossing does not connect the two tracks that cross.
- Track with no marker anywhere on its network gets the default color.

## Trains

Every train with a power cart gets one icon, parked trains included. If a train has several power carts, the icon sits on the one that is driving.

## Settings

`BepInEx/config/runerails.metromap.cfg`

| Setting | Default | |
| --- | --- | --- |
| Enable | true | Turns the rail map overlay on or off |
| Always display station labels | true | When off, a name shows only while you point at the station |
| Default color for undefined rail lines | #404040 | Hex color |
| Minor station icon, Major station icon, Train icon | empty | Path to your own image |

**Icons:** PNG, square, transparent background, 128 x 128 pixels (64 to 256 works). Keep shapes bold: on the map they are shown at about 20 to 28 pixels. The path can be a full path or relative to `BepInEx/config`. The built-in icons are in the `icons` folder as a starting point.

**Rail lines:** `BepInEx/config/RuneRailsMetroMap.lines.txt`, one per row:

```
Red = #DA291C
Harbor Line = #00A3E0
```

New rows show up after the next use of a Rail Map. In multiplayer the server's file counts.

## Building from source

`dotnet build src -c Release -p:RefDir=<folder>` with a folder that holds these files from your own game and BepInEx: `assembly_valheim.dll`, `assembly_utils.dll`, `assembly_guiutils.dll`, the `UnityEngine*.dll` files, `BepInEx.dll` and `0Harmony.dll`.

Without the game at hand, `refstubs` holds signature-only stand-ins for the Valheim and Unity UI files. Build them with `dotnet build refstubs/valheim -c Release`, then use the DLLs from `refstubs/out` in place of the game's.

`dotnet run --project tests` runs the map logic tests.

## License

GPL-3.0, see [LICENSE](LICENSE).
