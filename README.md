![Rune Rails Metro Map](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/banner.jpg)

# Rune Rails Metro Map

A companion mod for [Balrond Rune Rails](https://thunderstore.io/c/valheim/p/Balrond/balrond_runerails/). It draws your rail network on the world map like a metro map: colored lines, named stations and live trains.

- **Map:** line colors, stations and moving trains on the world map and on boards you can build
- **Signs:** station name plaques, pillars, and ETA signs with real travel times
- **Destination mode:** choose a station on a Rail Map and a train takes you there without stops, also with changes between lines
- **Cart Remote:** stop the trains around you, or summon the nearest one
- **Carts:** stripes in the color of their line, your own logo, headlights and tail lights

![The rail network on the world map](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/world-map.jpg)

## Install

A mod manager installs everything that is needed. By hand: this mod needs BepInEx, [Jotunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/) and Balrond Rune Rails. Put `RuneRailsMetroMap.dll` in `BepInEx/plugins`. In multiplayer, install it on the server and on every player's game.

## Pieces

What each piece costs, and who may build it, is up to the [server](#server-rules). All pieces are in the Hammer (Misc, or the categories you choose in the settings) and in the Railway Hammer. They need a workbench nearby.

| Piece | Use | Alt + Use |
| --- | --- | --- |
| **Rail Line Marker** | Next line color | Direction: both ways, left, right |
| **Rail Station Marker** | Type the station name | Minor or major station |
| **Rail Ignore Track** | | |
| **Rail Map** 2x2, 4x4 and 8x8 m | Scan the world and rebuild the map. On a station: send a train there | White or world map background |
| **Rail Station Name Plaque** 0.5x2, 1x4, 2x8 and 4x16 m | White or black background | |
| **Rail Station Pillar** 0.5x4 m | White or black background | |
| **Rail ETA Sign** 1x2, 2x4, 3x6 and 4x8 m | Next line, at a station with several lines | White or black background |

| Rail Line Marker | Rail Station Marker | Rail Ignore Track |
| :---: | :---: | :---: |
| ![A line marker beside the track](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/line-marker.jpg) | ![A station marker with a station name](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/station-marker.jpg) | ![An ignore marker beside the track](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/ignore-marker.jpg) |

| Rail Map | Rail Station Name Plaque |
| :---: | :---: |
| ![A Rail Map board](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/rail-map.jpg) | ![A name plaque](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/name-plaque.jpg) |

| Rail Station Pillar | Rail ETA Sign |
| :---: | :---: |
| ![A station pillar](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/station-pillar.jpg) | ![An ETA sign with travel times](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/eta-sign.jpg) |

The markers snap to the end of a track piece. The pole stands 1.5 m to the side, with the sign parallel to the track. Rotate the piece to choose the side. While you place one, a red line shows the way from the snap point to the pole.

A station marker does not need a track. Placed anywhere else, it shows on the map right where it stands, so you can mark a station before the rails arrive.

While you place a map or a plaque, an example on its front shows which way it faces.

Tracks, line colors, stations, travel times and ignored tracks change only when someone uses a Rail Map. Trains move on their own.

**Rail Map.** Everything is scaled to fit, station names included. The top shows the system logo, the name of the nearest station marker and the time. The red pin is you. Point at a station and press Use or click to [send a train there](#destination-mode). Ctrl + Use [summons a train](#summoning-a-train). The world map background shows only what you have discovered yourself or from a cartography table.

**Rail Station Name Plaque.** Shows the [system logo](#system-logo), the name of the nearest station marker and a color dot for every line of that station, stacked like on the map. Until a Rail Map has been used, it shows the color of the line marker in range. The name grows with the plaque, and larger plaques can be read from farther away.

**Rail Station Pillar.** Half a metre wide and four metres tall, the same on all four sides: the system logo, a color ring for every line of the station, and the station name reading downwards. It snaps at the middle of its top and bottom.

**Rail ETA Sign.** Lists every station on the line of the nearest station marker, by direction, with the travel time by train. The arrows show which way the track runs as seen from the front of the sign. A station that can be reached both ways, on a loop for example, is listed only in the direction that gets there first. When the list is too long for the sign it turns its page every few seconds. The 1x2 sign shows three stations per direction at a time, the 2x4 sign seven, and larger signs more. At a station with several lines a sign shows the line of the closest track, so put each sign at its platform. Use picks another line by hand. See [Travel times](#travel-times).

Maps, plaques and ETA signs are 8 cm thick, have no border and snap at their four corners. The outer 30 cm or so stay empty, so you can frame them with poles or beams. Only the 0.5x2 plaque has no room for a frame.

**Rail Ignore Track.** Leaves a whole line of track off the map, with the trains on it. One marker is enough. Use it for rails that are not part of your network, such as those that move materials inside your base.

- **Rails of their own**, with no line markers and no stations, disappear completely, switches included.
- **Rails that are connected to your network** disappear from the marker to the next switch, line marker or station on each side. The rest of the network stays. Track beyond the gap needs its own line marker, unless it connects to the line another way.
- Use a Rail Map after placing or removing a marker.
- Trains on ignored track are not used for destination mode, and cannot be summoned to the network.

## Stations with several lines

A station belongs to every line whose track comes within the station search radius of its marker (20 m unless changed; on a server, the server's setting counts). One marker is enough for a large station with many platforms.

- With two or more lines, the map shows a stack of line colors to the right of the station icon.
- The station is a stop on each of its lines, on every track in range.
- If a line that only passes by counts too, move the marker away from it or make the radius smaller. Then use a Rail Map.

## How line colors spread

- A color leaves its marker in the direction of the arrows and runs until the next line marker.
- Where two colors run towards each other, they share the track between their markers side by side. Turn one of them around with Alt + Use if you want only one color there.
- To change color at one spot, put a marker there that points away from the old color, or two markers with opposite arrows.
- At a switch a color goes wherever a train could go without reversing. Two branches with their own colors therefore share the main line, but not each other.
- Track that no color runs into takes the color of the nearest switch, so one marker is enough for a simple network. Without any switch in reach it gets the default color.
- To color only a branch, put its marker just past the switch with the arrow pointing away from it.
- A Rune Rails crossing does not connect the two tracks that cross.

The order in which you build markers makes no difference.

## World map

Where stations are close together, their names move apart. Stations on one spot get a list of names, from north to south, and a thin line leads to names that had to move further away. If there is still no room, zoom in or point at the station.

The checkbox **Always Display Station Names** in the lower left corner of the large map applies to the world map and to Rail Maps. Without it, a name shows only while you point at its station.

The **Rail lines only** button below it hides all other icons until you press it again. The rail lines, stations, trains and your own arrow stay.

## Trains

Every train with a power cart gets one icon, parked trains included. If a train has several power carts, the icon sits on the one that is driving.

## Destination mode

Click a station on a Rail Map, or point at it and press Use, to send a train there without stops.

- **Which train:** the one with the fewest changes among all trains that stand within 40 m of the map. So at a station with several lines, the train of the right line goes, whichever map you use. Of equally good trains the one you sit in goes, and otherwise the nearest.
- **Departure:** the train leaves as soon as someone takes a seat. The engine's own lever works too. If nobody comes within a minute, the trip is dropped and the train goes back to its usual service. The time can be changed in the settings.
- **On the way:** the train skips all stop rails and stop signals and sets the switches it needs. They move back behind it. Obstacles, other carts, raised bridges and stopping the train by hand still stop it.
- **At the station:** as soon as the engine is within the station search radius of the marker, you get a message and stops count again. The train drives on to the next stop rail or active stop signal, so the station needs one, and it has to be inside that radius. Without one the train does not halt there.
- **To cancel**, choose the same station again before the train leaves. Summoning the train also cancels its trip.
- **A trip that gets stuck** ends by itself once the train has not moved for the time of the Transfer Departure Timer, 5 minutes unless changed.

**Changing trains.** Each train stays on its own line. If the station is on another line, the train goes to the nearest station where you can change, with as few changes in total as possible. When you arrive, a message names the line to change to, and a train of that line is sent on in the same way. It waits 5 minutes for you to take a seat, which can be changed in the settings. If no train of that line stands at the station yet, the next one that stops there within the same 5 minutes is used. This repeats until you reach the station you chose.

If a train of the right line is missing where you start, a message says so. If there is no way at all, it says "No route currently possible".

**Reversing.** At a Y-track the train can come in from one branch, stop on the shared track, and go back along the other branch. The engine then pushes its carts. This needs shared track beyond the switch that is at least as long as the train. A train that arrived with the engine pushing leaves the way it came when you start it next, unless you choose another destination.

## Cart Remote

A TV remote for one hand, made at a forge from 2 fine wood, 2 silver and 4 iron nails unless the server says otherwise.

- **Attack** stops every moving train that has a cart within 100 m, also one that only waits for a timer. A stopped train stays where it is until someone starts it. Timers and signals do not.
- **Secondary attack** (middle mouse button) summons a train.

### Summoning a train

Use the Cart Remote's secondary attack, or press Ctrl + Use on a Rail Map. It works in stations and anywhere else with track near you.

- **Which train:** the nearest one, along the track, on the line of the track that you stand closest to. It can be anywhere in the world.
- **How it comes:** a train up to 250 m away drives in by itself, if it can do so without turning around. Any other is moved to a stretch of track about 100 m away and drives in from there. It appears at least 60 m away from every player where the track allows it, never on a switch, crossing or bridge, and on the side it really was on if there is room. Cargo stays in its carts.
- **In a station**, which is the search radius of its marker, it halts at the stop rail closest to you. A signal that shows stop counts too if it is within 12 m of you.
- **Anywhere else**, and in a station without such a stop, it halts on the track closest to you, right beside you. It never halts on a switch, crossing or bridge.
- It then waits until someone starts it. From a Rail Map, the place of the map counts instead of yours. On the way it sets the switches it needs.
- **Never taken:** trains with a player aboard. The next one comes instead. If the train was on a trip in destination mode with nobody aboard, that trip is cancelled.
- A message says so when there is no track near you, when there is no train on the line, when all are in use, when one is already there or on its way, and when the track is blocked or too short for the train.

## Line colors on carts

![A train with stripes in the color of its line](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/cart-stripes.jpg)

Every train cart has a stripe around it in the color of the line it is on, and changes it on the way. Where several lines share the track, it is split into horizontal bands, one for each line. The [system logo](#system-logo) is in the middle of the stripe on both sides. On track without a line, or before a Rail Map has been used, carts look as they always do.

The stripes can also glow and light up the ground around the cart, each in its own color. Set how much with `Cart Stripes Emit Light`. Every cart then has a light for each of its lines, so lower it if long trains cost you frames.

## Smooth stops and starts

Trains slow down before they stop at a stop rail or stop signal, and speed up again when they leave it.

- **On the stop piece:** the engine brakes from full speed at the beginning of the piece to a standstill at its middle, where Rune Rails stops trains. When it starts, it is back at cruising speed at the end of the piece.
- **To make it gentler**, connect speed rails in slow mode directly to the stop piece. In front of it, braking begins at the first of them. Behind it, the train speeds up until the end of the last one. The more pieces, the smoother.
- A switch, a crossing or any other piece in between ends the row of slow speed rails.
- When the train does not have to stop, slow speed rails work as usual.

Turn it off with the setting Smooth Stops and Starts.

## Headlights

![Headlights of a power cart at night](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/headlights.jpg)

Power carts have two headlights on the end that leads the train. They are on from 6 PM to 6 AM, by the clock on the signs, also while the train is parked. In a train with several power carts, only the one that drives, or drove last, has them on.

**Tail lights.** While the headlights are on, the power cart at the other end of the train shows red lights instead. They get brighter while the train stands. Headlight Brightness counts for them too.

![Red tail lights at the end of a train](https://raw.githubusercontent.com/the-kingpun/RuneRailsMetroMap/main/docs/images/tail-lights.jpg)

A train with several power carts shows neither until it has been started once with this mod installed.

## Travel times

A Rail Map sends an imaginary train along the real track, both ways from every station, using the speed rules of Rune Rails: cruising speed, the bonus for long straight track, slopes, speed rails that boost or slow down, and the speed settings of the server. So a time can differ between the two directions.

- Times are in real minutes and seconds, rounded to 5 or 10 seconds.
- Waiting is not included: stops, signals, raised bridges and other trains.
- A train goes wherever the line's color goes without reversing, whichever way switches are set.
- After changing tracks, speed rails or Rune Rails settings, use a Rail Map to update the times.

## Settings

`BepInEx/config/runerails.metromap.cfg`

| Setting | Default | |
| --- | --- | --- |
| Enable | true | Turns the rail map overlay on or off |
| Always display station names | true | Same as the checkbox on the large map. Called `Always display station labels` in the file |
| Sign and Map Self-Illumination | 50 | 0 to 100. At 0, signs and maps are as bright as the day and dark at night. At 100 they always have the same medium brightness. Raise it if signs glow too much in bright places |
| Station name size on the main map | 100 | Percent, 50 to 300 |
| Station name size on Rail Maps | 100 | Percent, 50 to 300 |
| Main Map Station Icon Size | 100 | Percent, 50 to 300. Also for the corner map |
| Map Object Station Icon Size | 100 | Percent, 50 to 300 |
| Main Map Line Thickness | 100 | Percent, 50 to 300. Also for the corner map |
| Map Object Line Thickness | 100 | Percent, 50 to 300 |
| Line Color Stripe on Carts | true | Turns the stripes on carts on or off |
| Cart Stripes Emit Light | 0 | 0 to 100. How much the stripes glow and light up what is around them. 0 is off |
| System Logo on Carts | true | Turns the logo on the sides of carts on or off. It also works without the stripes |
| Headlights | true | Turns the [headlights](#headlights) of power carts on or off |
| Headlight Brightness | 50 | Percent, 0 to 100. Also for the red tail lights |
| Headlight Color | FFE6B3FF | Hex numbers for red, green, blue and alpha. Alpha does nothing |
| Headlight Beam Size | 60 | How wide the beam is, in degrees (10 to 120) |
| Smooth Stops and Starts | true | Trains [slow down before a stop and speed up after it](#smooth-stops-and-starts). On a server, the server's setting counts |
| Departure Timer | 1 | Minutes that a train waits for someone to take a seat in [destination mode](#destination-mode). On a server, the server's setting counts |
| Transfer Departure Timer | 5 | The same for the next train when you change lines. Also how long to look out for that train, and how long a train on a trip may stand still before the trip ends |
| Build menu categories | empty | Categories that show these pieces, with commas in between, such as `Transport, Decor`. A new name becomes a new category. Empty means Misc |
| Default color for undefined rail lines | #404040 | Hex color |
| Station search radius | 20 | On a server, the server's setting counts. How far, in metres, maps and signs look for station and line markers, and how close a line must come to a station to stop there (1 to 60) |
| Minor station icon, Major station icon, Train icon | empty | Path to your own image |
| System logo for light signs, System logo for dark signs | empty | Path to your own [logo](#system-logo). On a server, the server's setting counts |

**Icons:** PNG, square, transparent background, 128 x 128 pixels (64 to 256 works). Keep shapes bold: on the map they are shown at about 20 to 28 pixels. The path can be a full path or relative to `BepInEx/config`. The built-in icons are in the `icons` folder as a starting point.

### Server rules

These settings belong to the server. Every player gets them when joining, and only admins can change them, in the settings window in the game or in the server's file. In single player they are your own.

- **Server - Building materials:** what each piece and the Cart Remote cost, as in `FineWood:2, BronzeNails:2`. Items go by the names the game uses internally. Empty means free. A name that does not exist is left out, with a warning in the log. Removing a piece gives back what it costs now, not what it cost when it was built.
- **Server - Who may build:** a checkbox for each piece and for the Cart Remote.
- **Server - Who may use:** a checkbox each for naming stations, changing the color and direction of line markers, changing the background of signs and maps, updating the rail map, destination mode, stopping trains with the Cart Remote, and summoning trains.
- **Server - Full access:** players who may do all of this although ordinary players may not. Admins see a button here for everyone who is online. In the file, write IDs with a semicolon between them, as in `Steam_76561198000000000 = Bob`. These players cannot change settings.

The checkboxes are for ordinary players. Admins, players with full access and whoever hosts the world may always do everything. All boxes are checked at first.

The server itself checks updating the map, destination mode and summoning. Building, stopping, and changing markers and signs are checked by each player's copy of the mod, because the game lets players' computers change such things. That stops ordinary players, but not someone who tampers with their game.

### System logo

Station plaques, pillars, ETA signs, Rail Maps and carts show the logo of your rail system. There is one image for white signs and one for black signs. Rail Maps with the world map and carts use the one for black signs. The built-in ones are `logo_light.png` and `logo_dark.png` in the `icons` folder.

- PNG or JPG, up to 1 MB. 256 pixels tall is enough. It does not have to be square, but wide logos are shown smaller.
- If you set only one of the two, it is used on all signs.
- **On a server**, put the images on the server and set their paths in the server's settings file. Players get them when they join and need no files of their own. After a change, use a Rail Map: the server then reads its settings again and sends the new logo to everyone.

### Rail lines

In the game, open the settings window of [Configuration Manager](https://thunderstore.io/c/valheim/p/shudnal/ConfigurationManager/) and look under Rail lines. Each line has a name and a hex color. **Add line** adds one, **Up** changes the order in which a line marker cycles through them.

Without that window, edit the `Lines` entry in the settings file, with a semicolon between lines:

```
Lines = Red = #DA291C; Harbor Line = #00A3E0
```

Changed colors show right away. In multiplayer the server's list counts; edit its file, then use a Rail Map. Markers remember their line by name, so set the markers again after renaming a line.

## License

GPL-3.0, see the LICENSE file that comes with the mod. The source code is on [GitHub](https://github.com/the-kingpun/RuneRailsMetroMap). Rune Rails is made by Balrond and is not part of this mod.
